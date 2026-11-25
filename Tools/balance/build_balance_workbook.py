# -*- coding: utf-8 -*-
"""书屿梦行 数值表 v1 生成器。

所有可调参数集中在「参数」页（蓝字），其余各页全部用公式引用参数计算；改参数即可整表联动。
现状数值来源：后端 sck（Flyway 迁移 V1-V104）与《weijun-game-project-接口文档.md》。
"""
import sys

from openpyxl import Workbook
from openpyxl.comments import Comment
from openpyxl.styles import Alignment, Border, Font, PatternFill, Side
from openpyxl.utils import get_column_letter
from openpyxl.workbook.defined_name import DefinedName

OUT = sys.argv[1] if len(sys.argv) > 1 else 'Docs/数值设计/书屿梦行_数值表_v1.xlsx'

FONT = 'Arial'
F_BASE = Font(name=FONT, size=10)
F_INPUT = Font(name=FONT, size=10, color='0000FF')
F_LINK = Font(name=FONT, size=10, color='008000')
F_HEAD = Font(name=FONT, size=10, bold=True, color='FFFFFF')
F_TITLE = Font(name=FONT, size=14, bold=True)
F_SUB = Font(name=FONT, size=11, bold=True)
F_NOTE = Font(name=FONT, size=9, italic=True, color='666666')
FILL_HEAD = PatternFill('solid', fgColor='3B4A5A')
FILL_KEY = PatternFill('solid', fgColor='FFFF00')
FILL_WALL = PatternFill('solid', fgColor='FCE4D6')
FILL_BOSS = PatternFill('solid', fgColor='F8CBAD')
FILL_ALT = PatternFill('solid', fgColor='F2F2F2')
THIN = Side(style='thin', color='BFBFBF')
BOX = Border(left=THIN, right=THIN, top=THIN, bottom=THIN)
CENTER = Alignment(horizontal='center', vertical='center', wrap_text=True)
LEFT = Alignment(horizontal='left', vertical='center', wrap_text=True)

wb = Workbook()
wb.remove(wb.active)


def sheet(name, widths):
    ws = wb.create_sheet(name)
    for i, w in enumerate(widths, 1):
        ws.column_dimensions[get_column_letter(i)].width = w
    ws.sheet_view.showGridLines = False
    return ws


def title(ws, text, sub=None):
    ws['A1'] = text
    ws['A1'].font = F_TITLE
    if sub:
        ws['A2'] = sub
        ws['A2'].font = F_NOTE


def header(ws, row, labels, col=1):
    for i, label in enumerate(labels):
        c = ws.cell(row=row, column=col + i, value=label)
        c.font, c.fill, c.alignment, c.border = F_HEAD, FILL_HEAD, CENTER, BOX
    ws.row_dimensions[row].height = 30


def put(ws, row, col, value, kind='calc', fmt=None, align=CENTER, fill=None):
    c = ws.cell(row=row, column=col, value=value)
    c.font = {'calc': F_BASE, 'input': F_INPUT, 'link': F_LINK, 'note': F_NOTE}[kind]
    c.alignment, c.border = align, BOX
    if fmt:
        c.number_format = fmt
    if fill:
        c.fill = fill
    return c


def name(nm, ref):
    wb.defined_names[nm] = DefinedName(nm, attr_text=ref)


NUM = '#,##0'
NUM1 = '#,##0.0'
NUM2 = '0.00'
PCT = '0.0%'

# =====================================================================================
# 说明
# =====================================================================================
ws = sheet('说明', [4, 110])
title(ws, '书屿梦行 · 数值设计 v1', '本表为设计稿：数值与解锁顺序的建议值，均可在「参数」页调整后整表联动。')
lines = [
    ('设计目标', ''),
    ('', '1. 前 30 分钟只做模拟经营（种田 → 采集 → 加工 → 召唤 → 角色入驻），玩家等级 5 级开放闯关；闯关通过第 3 关后开放装备。'),
    ('', '2. 资源曲线：每个阶段「攒够下一阶段所需资源的时间」≈「升到下一里程碑等级的时间」，两者比值落在 0.7~1.4 之间（见「资源曲线」页的节奏判断）。'),
    ('', '3. 适当卡关：每章第 5 关为卡点（难度 ×1.06）、第 10 关为首领（×1.15），其余关卡低于玩家预期战力；卡住时需要回到经营/升级补战力，约需 2~4 小时产出。'),
    ('', '4. 品质差异：同等级下 传说 = 普通的 1.70 倍属性（战力约 1.65 倍，速度不随品质放大），相邻品质差 12%~17%；装备品质差距更大（传说 2.1 倍），让抽卡与刷装备都有追求。'),
    ('', '5. 伤害公式改为比值减伤：伤害 = 攻击 × 技能倍率 × 攻击 / (攻击 + 防御 × K)，任何对局都不会出现 0 伤害拖到 1000 回合。'),
    ('', '6. 新增建筑「采石场」（山地，ID 建议 2016）：专产石材 50/90/150/233/361 每小时，玩家 2 级解锁，1 级不耗石材；矿场保持只产铁。山地格分布已按「采石场 + 矿场 + 钻石矿场」数量校验（资源曲线页「山地检查」）。'),
    ('', ''),
    ('页签说明', ''),
    ('', '参数：所有可调参数（蓝字 = 可改输入；黄底 = 关键假设）。'),
    ('', '功能解锁：功能/系统开放顺序与条件、是否需要新手引导。'),
    ('', '玩家等级：1~30 级经验曲线、升级奖励、预计到达时间、各级解锁内容。'),
    ('', '地块解锁：家园 8 个区块（32 格）与森林场景的等级门槛、价格、净化需求、地形分布。'),
    ('', '建筑：12 种建筑 × 5 级的造价、时长、产出、存储、回本时间。'),
    ('', '曲线明细 / 资源曲线：按玩家等级里程碑模拟每小时资源收入与阶段支出，判断资源节奏是否合理。'),
    ('', '角色：品质倍率、职业模板、1~60 级成长与升级金币、品质 × 等级战力对比。'),
    ('', '装备：5 部位基础属性、品质倍率、1~60 级强化成长与金币消耗、章节掉落品质。'),
    ('', '闯关：3 章 30 关的预期玩家战力、推荐战力、敌人属性、预计回合数与奖励。'),
    ('', '召唤：角色池品质概率、保底、每日钻石来源与每周抽数。'),
    ('', '现状问题：对照后端现有配置发现的问题与本表的处理方式。'),
    ('', ''),
    ('颜色约定', '蓝字 = 手填输入；黑字 = 公式；绿字 = 引用其他页；黄底 = 关键假设；浅橙底 = 卡点关；橙底 = 首领关。'),
    ('现状来源', '后端 sck 仓库 Flyway 迁移 V1-V104（本机检出 /d/weijun-game-project-branches/sck，提交 fa26baf）与《weijun-game-project-接口文档.md》。接口文档描述到 V157，V105 之后的配置（如砂石场、沙漠地块、按格定价）只在文档中，未见 SQL。'),
    ('落地方式', '后端各数值表（building_level_config、npc_level_attribute_config、idle_adventure_stage_enemy_config 等）均可经配置中心发布；本表各页列名尽量对应后端字段，便于导入。伤害公式与解锁门槛需要改代码，见「现状问题」页。'),
]
for i, (a, b) in enumerate(lines, 4):
    ws.cell(row=i, column=1, value=a).font = F_SUB
    c = ws.cell(row=i, column=2, value=b)
    c.font, c.alignment = F_BASE, LEFT

# =====================================================================================
# 参数
# =====================================================================================
ws = sheet('参数', [26, 14, 12, 70])
title(ws, '参数（全表唯一的手填区）', '蓝字可改；改动后其他页自动重算。黄底为最影响节奏的关键假设。')
header(ws, 3, ['参数', '数值', '单位', '说明 / 来源'])
P = [
    ('角色', None),
    ('C_HP', '基准生命（1级·普通·均衡）', 160, '点', '现状 100。按比值伤害调到「同战力 1v1 约 7 回合」：普通关 5~8 回合结束'),
    ('C_ATK', '基准攻击', 32, '点', '现状 20'),
    ('C_DEF', '基准防御', 16, '点', '现状 10'),
    ('C_SPD', '基准速度', 10, '点', '现状 10~14；速度只决定出手顺序，不随品质放大'),
    ('C_G', '每级成长率', 0.09, '比例', '属性 = 基准 × (1 + 成长率 × (等级-1))；60 级约 6.3 倍', True),
    ('C_BT', '每次突破加成', 0.08, '比例', '每 20 级突破一次，乘算'),
    ('C_BTLV', '突破间隔等级', 20, '级', '现状突破点 20/40/60/80/100'),
    ('C_CA', '升级金币系数 A', 10, '', '升到下一级金币 = C + A × 等级^B', True),
    ('C_CB', '升级金币指数 B', 1.6, '', ''),
    ('C_CC', '升级金币常数 C', 20, '', ''),
    ('C_MAXLV', '角色等级上限（v1）', 60, '级', '现状 100；v1 内容量只需 60'),
    ('装备', None),
    ('E_G', '强化每级成长', 0.10, '比例', '装备属性 = 部位基础 × 品质倍率 × (1 + 成长 × (强化等级-1))'),
    ('E_CA', '强化金币系数 A', 2.5, '', '强化到下一级金币 = C + A × 等级^B（单件）', True),
    ('E_CB', '强化金币指数 B', 1.6, '', ''),
    ('E_CC', '强化金币常数 C', 10, '', ''),
    ('E_STAGE', '装备开放关卡', 3, '关', '首通该关后开放装备（需求：闯关两三关后）', True),
    ('EQ_ENH_R', '预期装备强化/角色等级', 0.6, '比例', '模拟用：玩家装备平均强化等级 ≈ 角色等级 × 此值'),
    ('战力与伤害', None),
    ('PW_HP', '战力权重·生命', 0.5, '', '战力 = 生命×0.5 + 攻击×5 + 防御×4 + 速度×8'),
    ('PW_ATK', '战力权重·攻击', 5, '', ''),
    ('PW_DEF', '战力权重·防御', 4, '', ''),
    ('PW_SPD', '战力权重·速度', 8, '', ''),
    ('DMG_K', '防御系数 K', 1.0, '', '伤害 = 攻击 × 倍率 × 攻击/(攻击 + 防御×K)；攻防相等时打出 50%', True),
    ('建筑', None),
    ('B_COSTG', '4~5 级造价增长', 1.85, '倍/级', '1~3 级沿用现状造价；4、5 级在上一级基础上乘此倍数'),
    ('B_OUTG', '4~5 级产出增长', 1.55, '倍/级', '产出增长低于造价增长，回本时间逐级拉长'),
    ('B_TIMEG', '4~5 级建造时长增长', 2.2, '倍/级', ''),
    ('B_STOREH', '存储时长', 8, '小时', '存储上限 = 每小时产出 × 此值（离线一晚不溢出太多）'),
    ('B_PLANK4', '4 级额外板材', 40, '个', '4 级起消耗加工材料，给木材加工厂/金属加工厂用途'),
    ('B_METAL5', '5 级额外金属', 40, '个', ''),
    ('FUEL_PER_H', '每座建筑每小时燃料', 1, '份', '现状：1 份燃料 = 3600 秒，按活跃建筑数平摊'),
    ('玩家等级', None),
    ('XP_A', '升级经验系数 A', 60, '', '升到下一级经验 = A × 等级^B', True),
    ('XP_B', '升级经验指数 B', 1.6, '', '现状 100 × 等级（线性），后期过快、前期过慢'),
    ('LV_GOLD', '升级奖励金币系数', 300, '金/级', '升到 L 级奖励 L × 此值金币'),
    ('LV_WOOD', '升级奖励木材系数', 80, '木/级', '升到 L 级奖励 L × 此值'),
    ('LV_STONE', '升级奖励石材系数', 50, '石/级', ''),
    ('LV_IRON', '升级奖励铁矿系数', 25, '铁/级', ''),
    ('START_GOLD', '起始金币', 1000, '金', '现状 PLAYER_BOOTSTRAP（V74）'),
    ('START_WOOD', '起始木材', 500, '木', '现状'),
    ('START_STONE', '起始石材', 500, '石', '现状'),
    ('START_IRON', '起始铁矿', 300, '铁', '现状'),
    ('TASK_GOLD_H', '主线/日常任务金币', 800, '金/在线小时', '前期最主要的金币来源（闯关开放前）'),
    ('TASK_WOOD_H', '主线/日常任务木材', 300, '木/在线小时', ''),
    ('TASK_STONE_H', '主线/日常任务石材', 100, '石/在线小时', ''),
    ('TASK_IRON_H', '主线/日常任务铁矿', 100, '铁/在线小时', ''),
    ('SELL_SHARE', '富余原料出售比例', 0.5, '比例', '小麦/肉/鱼富余部分按 1/1.2/1.2 金出售'),
    ('LV_DIA', '升级奖励钻石', 20, '钻', '每级奖励；逢 5 级 ×5'),
    ('DAILY_H', '玩家每日在线', 1.5, '小时', '用于把累计在线小时换算成天数', True),
    ('闯关与挂机', None),
    ('ADV_LV', '闯关开放等级', 5, '级', '需求：闯关稍后开放', True),
    ('CL_A', '预期角色等级·常数', 2, '级', '预期角色等级 = 常数 + 斜率 × 关卡序号'),
    ('CL_B', '预期角色等级·斜率', 1.45, '级/关', ''),
    ('DIFF_START', '章节首关难度', 0.72, '倍', '敌方战力 / 玩家预期战力', True),
    ('DIFF_STEP', '章内每关难度递增', 0.02, '倍/关', ''),
    ('DIFF_WALL', '卡点关难度（每章第 5 关）', 1.06, '倍', '>1 表示需要额外成长才能通过', True),
    ('DIFF_BOSS', '首领关难度（每章第 10 关）', 1.15, '倍', '', True),
    ('ST_GOLD_A', '首通金币常数', 200, '金', '首通金币 = 常数 + 系数 × 关卡'),
    ('ST_GOLD_B', '首通金币系数', 60, '金/关', ''),
    ('ST_XP_A', '首通经验常数', 40, '经验', ''),
    ('ST_XP_B', '首通经验系数', 15, '经验/关', ''),
    ('ST_REP', '重复通关金币比例', 0.30, '比例', '重复通关金币 = 首通 × 此值'),
    ('ST_STAM', '每关体力', 6, '体力', '现状 1；上限 100、每 300 秒 +1 → 每小时约 2 次重复挑战'),
    ('AFK_BASE', '挂机金币·基础', 8, '金/分钟', '现状 10 + 2 × 最高关卡'),
    ('AFK_PER', '挂机金币·每关', 4, '金/分钟', ''),
    ('AFK_CAPH', '挂机累计上限', 12, '小时', '现状 12 小时'),
    ('地块', None),
    ('LAND_RAMP', '区块内逐格涨价', 0.15, '比例', '同一区块第 k 格价格 = 区块底价 × (1 + 此值 × k)'),
    ('召唤', None),
    ('G_COST1', '单抽钻石', 100, '钻', '现状 100'),
    ('G_COST10', '十连钻石', 900, '钻', '现状为五连 450；改十连九折'),
    ('G_PITY_EPIC', '史诗保底', 40, '抽', '40 抽内必出史诗及以上'),
    ('G_PITY_LEG', '传说保底', 100, '抽', '100 抽内必出传说'),
]
r = 4
for item in P:
    if item[1] is None:
        c = ws.cell(row=r, column=1, value=item[0])
        c.font = F_SUB
        r += 1
        continue
    key, label, value, unit, note = item[:5]
    put(ws, r, 1, label, align=LEFT)
    fmt = PCT if isinstance(value, float) and value < 1 and unit == '比例' else (NUM2 if isinstance(value, float) else NUM)
    c = put(ws, r, 2, value, 'input', fmt)
    if len(item) > 5:
        c.fill = FILL_KEY
    put(ws, r, 3, unit)
    put(ws, r, 4, note, 'note', align=LEFT)
    ws.cell(row=r, column=1).comment = Comment('公式名：' + key, 'balance')
    name(key, "'参数'!$B$%d" % r)
    r += 1

# =====================================================================================
# 角色
# =====================================================================================
ws = sheet('角色', [10, 11, 11, 11, 11, 11, 11, 11, 11, 11, 11, 11, 11, 11, 11, 11])
title(ws, '角色：品质、职业与等级成长', '属性 = 基准 × 职业系数 × 品质倍率 × 成长倍率；速度 = 基准 × 职业系数 + 每 10 级 +1。')
ws['A3'] = '品质倍率'
ws['A3'].font = F_SUB
header(ws, 4, ['品质', '后端代码', '属性倍率', '与上一档差', '重复转碎片', '突破所需碎片(每次)'])
QUAL = [('普通', 'COMMON', 1.00, 10, 10), ('精良', 'FINE', 1.12, 15, 15), ('优秀', 'EXCELLENT', 1.27, 20, 20),
        ('史诗', 'EPIC', 1.45, 30, 25), ('传说', 'LEGENDARY', 1.70, 50, 30)]
for i, (q, code, m, frag, need) in enumerate(QUAL):
    rr = 5 + i
    put(ws, rr, 1, q)
    put(ws, rr, 2, code)
    put(ws, rr, 3, m, 'input', NUM2)
    put(ws, rr, 4, '-' if i == 0 else '=C%d/C%d-1' % (rr, rr - 1), fmt=PCT)
    put(ws, rr, 5, frag, 'input')
    put(ws, rr, 6, need, 'input')
name('Q_MULT', "'角色'!$C$5:$C$9")
ws['H4'] = '说明：相邻品质差 12%~17%，传说约为普通 1.7 倍；高品质突破消耗的碎片更多，但重复抽到给的碎片也更多。'
ws['H4'].font = F_NOTE

ws['A11'] = '职业模板（v1 新增「职业」字段；现有 3 个角色按右侧对应）'
ws['A11'].font = F_SUB
header(ws, 12, ['职业', '生命×', '攻击×', '防御×', '速度×', '定位', '对应现有角色'])
ROLES = [('均衡', 1.00, 1.00, 1.00, 1.00, '无短板，新手主力', '3001 田园管家'),
         ('坚守', 1.45, 0.75, 1.45, 0.90, '前排承伤', '3003 资深管事'),
         ('输出', 0.85, 1.30, 0.80, 1.05, '后排主力伤害', '3002 工坊监工'),
         ('迅捷', 0.80, 1.15, 0.75, 1.35, '先手、收割', '（新角色）')]
for i, row in enumerate(ROLES):
    rr = 13 + i
    put(ws, rr, 1, row[0])
    for j in range(4):
        put(ws, rr, 2 + j, row[1 + j], 'input', NUM2)
    put(ws, rr, 6, row[5], align=LEFT)
    put(ws, rr, 7, row[6], align=LEFT)

ws['A18'] = '品质 × 职业 战力对比（同等级）'
ws['A18'].font = F_SUB
header(ws, 19, ['职业 \\ 等级', '品质', '1 级战力', '20 级战力', '40 级战力', '60 级战力', '对普通倍数'])
rr = 20
LV_TOP = 33           # 等级表起始行
for ri, role in enumerate(ROLES):
    for qi, q in enumerate(QUAL):
        put(ws, rr, 1, role[0] if qi == 0 else '')
        put(ws, rr, 2, q[0])
        for k, lv in enumerate([1, 20, 40, 60]):
            g = "INDEX($C$%d:$C$%d,%d)" % (LV_TOP + 1, LV_TOP + 60, lv)
            sp = "(C_SPD*$E$%d+INT((%d-1)/10))" % (13 + ri, lv)
            f = "=ROUND((C_HP*$B$%d*PW_HP+C_ATK*$C$%d*PW_ATK+C_DEF*$D$%d*PW_DEF)*$C$%d*%s+%s*PW_SPD,0)" % (13 + ri, 13 + ri, 13 + ri, 5 + qi, g, sp)
            put(ws, rr, 3 + k, f, fmt=NUM)
        put(ws, rr, 7, '=E%d/E%d' % (rr, rr - qi), fmt='0.00"×"')
        rr += 1
ws['I19'] = '读法：同职业同等级下，品质越高战力越高；但 40 级普通 > 20 级传说，等级与突破仍是主要成长线。'
ws['I19'].font = F_NOTE

ws['A%d' % (LV_TOP - 1)] = '等级成长表（均衡·普通为基准；后端 npc_level_attribute_config 按此 × 职业 × 品质 生成）'
ws['A%d' % (LV_TOP - 1)].font = F_SUB
header(ws, LV_TOP, ['等级', '突破次数', '成长倍率', '生命', '攻击', '防御', '速度', '战力', '升到下一级金币', '累计金币', '突破碎片', '传说战力', '传说/普通'])
for lv in range(1, 61):
    rr = LV_TOP + lv
    put(ws, rr, 1, lv)
    put(ws, rr, 2, '=INT((A%d-1)/C_BTLV)' % rr)
    put(ws, rr, 3, '=(1+C_G*(A%d-1))*(1+C_BT)^B%d' % (rr, rr), fmt='0.000')
    put(ws, rr, 4, '=ROUND(C_HP*C%d,0)' % rr, fmt=NUM)
    put(ws, rr, 5, '=ROUND(C_ATK*C%d,0)' % rr, fmt=NUM)
    put(ws, rr, 6, '=ROUND(C_DEF*C%d,0)' % rr, fmt=NUM)
    put(ws, rr, 7, '=C_SPD+INT((A%d-1)/10)' % rr)
    put(ws, rr, 8, '=ROUND(D%d*PW_HP+E%d*PW_ATK+F%d*PW_DEF+G%d*PW_SPD,0)' % (rr, rr, rr, rr), fmt=NUM)
    put(ws, rr, 9, '=IF(A%d>=C_MAXLV,0,ROUND(C_CC+C_CA*A%d^C_CB,-1))' % (rr, rr), fmt=NUM)
    put(ws, rr, 10, '=SUM($I$%d:I%d)-I%d' % (LV_TOP + 1, rr, rr), fmt=NUM)
    put(ws, rr, 11, '=IF(AND(MOD(A%d,C_BTLV)=0,A%d<C_MAXLV),"突破",""))' % (rr, rr) if False else
        '=IF(AND(MOD(A%d,C_BTLV)=0,A%d<C_MAXLV),"需突破","")' % (rr, rr))
    put(ws, rr, 12, '=ROUND((D%d*PW_HP+E%d*PW_ATK+F%d*PW_DEF)*INDEX(Q_MULT,5)+G%d*PW_SPD,0)' % (rr, rr, rr, rr), fmt=NUM)
    put(ws, rr, 13, '=L%d/H%d' % (rr, rr), fmt='0.00"×"')
name('CH_ATK', "'角色'!$E$%d:$E$%d" % (LV_TOP + 1, LV_TOP + 60))
name('CH_HP', "'角色'!$D$%d:$D$%d" % (LV_TOP + 1, LV_TOP + 60))
name('CH_DEF', "'角色'!$F$%d:$F$%d" % (LV_TOP + 1, LV_TOP + 60))
name('CH_POW', "'角色'!$H$%d:$H$%d" % (LV_TOP + 1, LV_TOP + 60))
name('CH_CUM', "'角色'!$J$%d:$J$%d" % (LV_TOP + 1, LV_TOP + 60))
ws.freeze_panes = 'B%d' % (LV_TOP + 1)

# =====================================================================================
# 装备
# =====================================================================================
ws = sheet('装备', [10, 11, 11, 11, 11, 12, 12, 12, 12, 12, 12, 12, 12])
title(ws, '装备：部位、品质与强化', '首通第 %s 关开放（参数 E_STAGE）；首通奖励直接送一件普通武器，引导穿戴。' % 3)
ws['A3'] = '部位基础属性（普通·强化 1 级）'
ws['A3'].font = F_SUB
header(ws, 4, ['部位', '生命', '攻击', '防御', '速度', '部位战力', '主要来源'])
SLOTS = [('武器', 0, 8, 0, 0, '闯关首通/掉落'), ('手套', 0, 4, 3, 0, '闯关掉落'), ('头盔', 40, 0, 4, 0, '闯关掉落'),
         ('护甲', 70, 0, 6, 0, '闯关掉落'), ('鞋子', 30, 0, 0, 1, '闯关掉落（唯一加速度的部位）')]
for i, s in enumerate(SLOTS):
    rr = 5 + i
    put(ws, rr, 1, s[0])
    for j in range(4):
        put(ws, rr, 2 + j, s[1 + j], 'input')
    put(ws, rr, 6, '=B%d*PW_HP+C%d*PW_ATK+D%d*PW_DEF+E%d*PW_SPD' % (rr, rr, rr, rr), fmt=NUM)
    put(ws, rr, 7, s[5], align=LEFT)
put(ws, 10, 1, '整套')
for j in range(5):
    col = get_column_letter(2 + j)
    put(ws, 10, 2 + j, '=SUM(%s5:%s9)' % (col, col), fmt=NUM)
name('EQ_SET_POW', "'装备'!$F$10")
name('EQ_SET_ATK', "'装备'!$C$10")
name('EQ_SET_HP', "'装备'!$B$10")
name('EQ_SET_DEF', "'装备'!$D$10")
ws['I4'] = '现状：5 个部位只按部位给属性、与品质无关，且没有部位加速度。v1 加入品质倍率，鞋子给速度。'
ws['I4'].font = F_NOTE

ws['A12'] = '装备品质'
ws['A12'].font = F_SUB
header(ws, 13, ['品质', '属性倍率', '强化上限', '与上一档差', '突破消耗同名件(每次)', '分解返还金币比例'])
EQ = [('普通', 1.00, 20, 1, 0.5), ('精良', 1.20, 30, 1, 0.6), ('优秀', 1.45, 40, 2, 0.7), ('史诗', 1.75, 50, 2, 0.8), ('传说', 2.10, 60, 3, 0.9)]
for i, e in enumerate(EQ):
    rr = 14 + i
    put(ws, rr, 1, e[0])
    put(ws, rr, 2, e[1], 'input', NUM2)
    put(ws, rr, 3, e[2], 'input')
    put(ws, rr, 4, '-' if i == 0 else '=B%d/B%d-1' % (rr, rr - 1), fmt=PCT)
    put(ws, rr, 5, e[3], 'input')
    put(ws, rr, 6, e[4], 'input', PCT)
name('EQ_MULT', "'装备'!$B$14:$B$18")
ws['H13'] = '装备品质差距（每档 17%~21%）大于角色（12%~17%）：刷装备是中后期稳定的追求线；低品质强化上限低，倒逼换装。'
ws['H13'].font = F_NOTE

ws['A20'] = '章节掉落品质（概率）'
ws['A20'].font = F_SUB
header(ws, 21, ['章节', '普通', '精良', '优秀', '史诗', '传说', '合计', '首领关保底'])
DROP = [('第1章', .70, .27, .03, 0, 0, '精良'), ('第2章', .35, .45, .17, .03, 0, '优秀'), ('第3章', .10, .40, .35, .13, .02, '史诗')]
for i, d in enumerate(DROP):
    rr = 22 + i
    put(ws, rr, 1, d[0])
    for j in range(5):
        put(ws, rr, 2 + j, d[1 + j], 'input', PCT)
    put(ws, rr, 7, '=SUM(B%d:F%d)' % (rr, rr), fmt=PCT)
    put(ws, rr, 8, d[6])

EQ_TOP = 27
ws['A%d' % (EQ_TOP - 1)] = '强化成长表（整套 5 件）'
ws['A%d' % (EQ_TOP - 1)].font = F_SUB
header(ws, EQ_TOP, ['强化等级', '成长倍率', '单件强化金币', '整套累计金币', '普通整套战力', '精良', '优秀', '史诗', '传说', '传说/普通'])
for lv in range(1, 61):
    rr = EQ_TOP + lv
    put(ws, rr, 1, lv)
    put(ws, rr, 2, '=1+E_G*(A%d-1)' % rr, fmt='0.00')
    put(ws, rr, 3, '=IF(A%d>=60,0,ROUND(E_CC+E_CA*A%d^E_CB,-1))' % (rr, rr), fmt=NUM)
    put(ws, rr, 4, '=5*(SUM($C$%d:C%d)-C%d)' % (EQ_TOP + 1, rr, rr), fmt=NUM)
    for k in range(5):
        put(ws, rr, 5 + k, '=IF(A%d>INDEX($C$14:$C$18,%d),"",ROUND(EQ_SET_POW*B%d*INDEX(EQ_MULT,%d),0))' % (rr, k + 1, rr, k + 1), fmt=NUM)
    put(ws, rr, 10, '=IF(I%d="","",I%d/E%d)' % (rr, rr, rr) if lv <= 20 else '', fmt='0.00"×"')
name('EQ_GROW', "'装备'!$B$%d:$B$%d" % (EQ_TOP + 1, EQ_TOP + 60))
name('EQ_CUM', "'装备'!$D$%d:$D$%d" % (EQ_TOP + 1, EQ_TOP + 60))
ws.freeze_panes = 'B%d' % (EQ_TOP + 1)

# =====================================================================================
# 功能解锁
# =====================================================================================
ws = sheet('功能解锁', [6, 18, 16, 10, 34, 12, 46])
title(ws, '功能解锁顺序', '经营先行 → 召唤/角色 → 5 级开放闯关 → 第 3 关后开放装备 → 关卡推进逐步开放上阵人数与高阶系统。')
header(ws, 3, ['顺序', '功能', '条件类型', '条件值', '解锁内容', '新手引导', '设计理由'])
UNLOCK = [
    ('家园地图 / 农场 / 伐木场', '玩家等级', 1, '区块0（4 格免费）、建造、收获', '主线引导', '第一次操作只学「放地块 → 建造 → 收获」'),
    ('牧场 / 采石场 / 矿场 / 面包坊', '玩家等级', 2, '区块1、燃料（面包）、日常任务', '主线引导', '面包坊引出燃料（工作时长）概念；采石场（山地）是石材的稳定来源，矿场产铁'),
    ('召唤', '玩家等级', 3, '角色池；引导赠送 100 钻完成首抽', '主线引导', '先有建筑再有角色，角色的第一个用途是入驻建筑加产出'),
    ('角色入驻 / 角色升级', '玩家等级', 3, '入驻 +产出；升级消耗金币', '主线引导', '升级立刻反映在产出上，建立「金币 → 角色」的循环'),
    ('渔场 / 烧烤摊 / 木材加工厂', '玩家等级', 4, '区块2、板材（4 级建筑材料）', '轻提示', '二级加工链；木材加工改为「木材 → 板材」'),
    ('闯关（第 1 章）/ 编队 / 挂机', '玩家等级', 5, '3 人上阵；挂机金币', '主线引导', '需求：闯关稍后开放。此时玩家已有 2~3 个角色和稳定产出'),
    ('装备', '首通关卡', 3, '首通送普通武器；穿戴、换装', '主线引导', '需求：闯关两三关后开放装备'),
    ('净化剂工坊', '玩家等级', 6, '区块3 起需要净化剂', '轻提示', '先给 1 级时间产出净化剂，再开需净化的区块（修正现状的进度断层）'),
    ('上阵第 4 人', '首通关卡', 6, '队伍 4 人', '轻提示', ''),
    ('区块3', '玩家等级', 7, '需净化剂 ×1/格', '轻提示', ''),
    ('钻石矿场 / 每日免费召唤', '玩家等级', 8, '钻石 1/小时，上限 10', '轻提示', '稳定的免费钻石来源'),
    ('第 2 章 / 装备强化 / 挂机加速', '首通关卡', 10, '强化消耗金币；挂机加速消耗体力', '轻提示', '首领关后奖励成长手段'),
    ('火山地块 / 金属加工厂 / 温泉', '玩家等级', 10, '区块4；建筑 4 级', '轻提示', '温泉提供建筑金币；金属用于 5 级建筑'),
    ('角色突破', '角色等级', 20, '消耗碎片', '轻提示', '第一个角色到 20 级时触发'),
    ('区块5', '玩家等级', 12, '', '无', ''),
    ('上阵第 5 人', '首通关卡', 15, '队伍 5 人', '轻提示', '卡点关后的奖励'),
    ('区块6 / 建筑 5 级', '玩家等级', 15, '可用钻石购买地块', '轻提示', ''),
    ('第 3 章 / 装备召唤', '首通关卡', 20, '装备池（钻石）', '轻提示', ''),
    ('区块7', '玩家等级', 16, '', '无', ''),
    ('上阵第 6 人', '首通关卡', 25, '队伍 6 人', '轻提示', ''),
    ('森林场景', '玩家等级', 18, '家园 32 格全开后进入', '轻提示', '现状：家园全开即解锁，补一个等级门槛'),
    ('对战（PVP）', '玩家等级', 20, '预留', '无', '现状显示「暂未开放」'),
]
for i, u in enumerate(UNLOCK):
    rr = 4 + i
    put(ws, rr, 1, i + 1)
    put(ws, rr, 2, u[0], align=LEFT)
    put(ws, rr, 3, u[1])
    put(ws, rr, 4, u[2], 'input')
    put(ws, rr, 5, u[3], align=LEFT)
    put(ws, rr, 6, u[4])
    put(ws, rr, 7, u[5], 'note', align=LEFT)
put(ws, 9, 4, '=ADV_LV', 'link')
put(ws, 10, 4, '=E_STAGE', 'link')
ws.cell(row=27, column=2, value='新手引导主线（对应 PlayerOnboardingManager）：选角 → 家园 → 放草地 → 建农场 → 完成 → 升到 3 级 → 首抽 → 角色入驻 → 升级角色 → 5 级进闯关 → 编队 → 首战 → 第 3 关后穿装备 → 结束').font = F_NOTE

# =====================================================================================
# 玩家等级
# =====================================================================================
ws = sheet('玩家等级', [7, 12, 12, 12, 12, 12, 12, 12, 10, 44])
title(ws, '玩家等级：经验曲线与节奏', '每小时经验为各阶段典型值（建造/升级/地块/首通/任务综合），用于估算到达时间。')
header(ws, 3, ['等级', '升到下一级经验', '累计经验', '阶段经验/小时', '本级用时(小时)', '累计在线(小时)', '预计第几天', '升级奖励金币', '升级奖励钻石', '本级解锁', '奖励木材', '奖励石材', '奖励铁矿'])
RATE = {1: 1800, 5: 2200, 10: 2600, 15: 3000, 20: 3400, 25: 3800}
unlock_by_lv = {}
for u in UNLOCK:
    if u[1] == '玩家等级':
        unlock_by_lv.setdefault(u[2], []).append(u[0])
for lv in range(1, 31):
    rr = 3 + lv
    put(ws, rr, 1, lv)
    put(ws, rr, 2, '=ROUND(XP_A*A%d^XP_B,-1)' % rr, fmt=NUM)
    put(ws, rr, 3, '=SUM($B$4:B%d)-B%d' % (rr, rr), fmt=NUM)
    rate = max(v for k, v in RATE.items() if k <= lv)
    put(ws, rr, 4, rate, 'input', NUM)
    put(ws, rr, 5, '=B%d/D%d' % (rr, rr), fmt=NUM2)
    put(ws, rr, 6, '=SUM($E$4:E%d)-E%d' % (rr, rr), fmt=NUM1)
    put(ws, rr, 7, '=1+INT(F%d/DAILY_H)' % rr)
    put(ws, rr, 8, '=IF(A%d=1,0,LV_GOLD*A%d)' % (rr, rr), fmt=NUM)
    put(ws, rr, 9, '=IF(A%d=1,0,LV_DIA*IF(MOD(A%d,5)=0,5,1))' % (rr, rr), fmt=NUM)
    txt = '、'.join(unlock_by_lv.get(lv, []))
    if lv == 5:
        txt = txt.replace('闯关（第 1 章）/ 编队 / 挂机', '闯关')
    put(ws, rr, 10, txt, align=LEFT)
    put(ws, rr, 11, '=IF(A%d=1,0,LV_WOOD*A%d)' % (rr, rr), fmt=NUM)
    put(ws, rr, 12, '=IF(A%d=1,0,LV_STONE*A%d)' % (rr, rr), fmt=NUM)
    put(ws, rr, 13, '=IF(A%d=1,0,LV_IRON*A%d)' % (rr, rr), fmt=NUM)
name('PL_LV', "'玩家等级'!$A$4:$A$33")
name('PL_CUMH', "'玩家等级'!$F$4:$F$33")
name('PL_GOLD', "'玩家等级'!$H$4:$H$33")
name('PL_DIA', "'玩家等级'!$I$4:$I$33")
name('PL_DAY', "'玩家等级'!$G$4:$G$33")
name('PL_WOOD', "'玩家等级'!$K$4:$K$33")
name('PL_STONE', "'玩家等级'!$L$4:$L$33")
name('PL_IRON', "'玩家等级'!$M$4:$M$33")
ws['O3'] = '目标节奏'
ws['O3'].font = F_SUB
TARGET = [('5 级（开闯关）', '首次在线 30~45 分钟'), ('10 级（火山/第2章）', '第 2~3 天'), ('15 级', '第 5~7 天'), ('18 级（森林）', '第 9~12 天'), ('20 级', '第 2 周')]
for i, (a, b) in enumerate(TARGET):
    ws.cell(row=4 + i, column=15, value=a).font = F_BASE
    ws.cell(row=4 + i, column=16, value=b).font = F_NOTE
ws.column_dimensions['O'].width = 20
ws.column_dimensions['P'].width = 22
for col in 'KLM':
    ws.column_dimensions[col].width = 10
ws.freeze_panes = 'B4'

# =====================================================================================
# 建筑
# =====================================================================================
ws = sheet('建筑', [16, 10, 7, 8, 9, 9, 9, 9, 9, 9, 10, 10, 11, 10, 11, 10, 11, 11, 11, 11, 11, 11, 11, 11, 12])
title(ws, '建筑：造价、产出与回本', '1~3 级沿用后端现状造价（蓝字）；4、5 级按参数增长。产出按每小时折算。')
BH = ['建筑', '后端ID', '等级', '解锁等级', '金币', '木材', '石材', '铁矿', '板材', '金属', '建造时长(秒)', '产出资源', '产出/小时', '消耗资源', '消耗/小时',
      '存储上限', '升级经验', '累计金币', '累计木材', '累计石材', '累计铁矿', '累计板材', '累计金属', '回本(小时)', '键']
header(ws, 3, BH)
# name, id, terrain, unlock lv, out res, in res, L1-3 costs (g,w,s,i), times, outs, ins, levels
BUILD = [
    ('农场', 2001, '草原', 1, '小麦', '', [(100, 50, 0, 0), (180, 100, 30, 0), (320, 180, 80, 20)], [30, 60, 120], [60, 100, 160], None),
    ('伐木场', 2004, '森林', 1, '木材', '', [(150, 60, 0, 0), (260, 130, 40, 0), (500, 240, 100, 20)], [60, 110, 190], [70, 120, 200], None),
    ('牧场', 2002, '草原', 2, '肉', '', [(120, 80, 0, 0), (220, 140, 40, 0), (420, 240, 100, 20)], [45, 90, 160], [80, 130, 210], None),
    ('采石场', 2016, '山地', 2, '石材', '', [(180, 120, 0, 0), (330, 220, 40, 20), (620, 400, 120, 60)], [80, 140, 220], [50, 90, 150], None),
    ('矿场', 2003, '山地', 2, '铁矿', '', [(200, 100, 0, 0), (360, 180, 60, 30), (680, 320, 140, 100)], [90, 150, 240], [30, 55, 95], None),
    ('面包坊', 2009, '草原', 2, '面包', '小麦', [(300, 160, 40, 0), (560, 280, 100, 20), (980, 480, 220, 60)], [90, 150, 240], [18, 30, 48], [36, 54, 78]),
    ('渔场', 2006, '海洋', 4, '鱼', '', [(220, 150, 0, 0), (400, 260, 80, 0), (760, 480, 180, 50)], [100, 180, 300], [120, 200, 330], None),
    ('烧烤摊', 2010, '草原', 4, '烤肉', '肉', [(360, 180, 50, 0), (650, 320, 120, 20), (1150, 560, 260, 70)], [100, 170, 270], [18, 30, 48], [36, 54, 78]),
    ('木材加工厂', 2005, '森林', 4, '板材', '木材', [(350, 200, 80, 0), (650, 360, 160, 40), (1200, 650, 320, 100)], [120, 210, 360], [30, 52, 85], [90, 150, 240]),
    ('金属加工厂', 2007, '火山', 10, '金属', '铁矿', [(600, 0, 300, 200), (1100, 0, 560, 360), (2000, 0, 1000, 700)], [180, 300, 480], [25, 45, 75], [50, 90, 150]),
    ('温泉', 2008, '火山', 10, '金币', '', [(450, 0, 200, 100), (850, 0, 380, 180), (1600, 0, 720, 320)], [150, 260, 420], [150, 260, 420], None),
    ('净化剂工坊', 2012, '草原', 6, '净化剂', '', [(1800, 1200, 500, 200)], [480], [2], None),
    ('钻石矿场', 2011, '山地', 8, '钻石', '', [(2500, 800, 1200, 600)], [600], [1], None),
]
LV_GATE = [None, 1, 1, 5, 10, 15]   # 建筑等级 → 所需玩家等级（下限）
VALUE = {'小麦': 1, '木材': 1.2, '肉': 1.2, '石材': 1.5, '铁矿': 2.2, '面包': 6, '鱼': 1.2, '烤肉': 7, '板材': 5, '金属': 9, '金币': 1, '净化剂': 300, '钻石': 60}
rr = 4
B_ROWS = {}
for b in BUILD:
    nm, bid, terr, ulv, outr, inr, costs, times, outs, ins = b
    maxlv = 1 if len(costs) == 1 else 5
    first = rr
    for lv in range(1, maxlv + 1):
        put(ws, rr, 1, nm if lv == 1 else '', align=LEFT)
        put(ws, rr, 2, bid if lv == 1 else '')
        put(ws, rr, 3, lv)
        put(ws, rr, 4, max(ulv, LV_GATE[lv]) if lv > 1 else ulv, 'input')
        if lv <= len(costs):
            for j in range(4):
                put(ws, rr, 5 + j, costs[lv - 1][j], 'input', NUM)
            put(ws, rr, 9, 0, 'input')
            put(ws, rr, 10, 0, 'input')
            put(ws, rr, 11, times[lv - 1], 'input', NUM)
            put(ws, rr, 13, outs[lv - 1], 'input', NUM)
            put(ws, rr, 15, ins[lv - 1] if ins else 0, 'input', NUM)
        else:
            for j in range(4):
                col = get_column_letter(5 + j)
                put(ws, rr, 5 + j, '=ROUND(%s%d*B_COSTG,-1)' % (col, rr - 1), fmt=NUM)
            put(ws, rr, 9, '=B_PLANK4' if lv == 4 else '=ROUND(I%d*B_COSTG,-1)' % (rr - 1), fmt=NUM)
            put(ws, rr, 10, 0 if lv == 4 else '=B_METAL5', fmt=NUM)
            put(ws, rr, 11, '=ROUND(K%d*B_TIMEG,-1)' % (rr - 1), fmt=NUM)
            put(ws, rr, 13, '=ROUND(M%d*B_OUTG,0)' % (rr - 1), fmt=NUM)
            put(ws, rr, 15, '=ROUND(O%d*B_OUTG,0)' % (rr - 1), fmt=NUM)
        put(ws, rr, 12, outr)
        put(ws, rr, 14, inr if inr else '-')
        put(ws, rr, 16, '=IF(M%d<5,10,ROUND(M%d*B_STOREH,-1))' % (rr, rr), fmt=NUM)
        put(ws, rr, 17, '=IF(C%d=1,50,60*C%d)' % (rr, rr), fmt=NUM)
        for j in range(6):
            col = get_column_letter(5 + j)
            put(ws, rr, 18 + j, '=SUM(%s$%d:%s%d)' % (col, first, col, rr), fmt=NUM)
        # 回本：本级造价折算价值 / 本级净产出价值增量
        vout, vin = VALUE.get(outr, 1), VALUE.get(inr, 0) if inr else 0
        put(ws, rr, 24, '=IFERROR((E%d+F%d*1.2+G%d*1.5+H%d*2.2+I%d*5+J%d*9)/((M%d-IF(C%d=1,0,M%d))*%s-(O%d-IF(C%d=1,0,O%d))*%s),"-")'
            % (rr, rr, rr, rr, rr, rr, rr, rr, rr - 1, vout, rr, rr, rr - 1, vin), fmt=NUM1)
        put(ws, rr, 25, '=$A$%d&"-"&C%d' % (first, rr), 'note')
        if lv % 2 == 0:
            for cc in range(1, 26):
                ws.cell(row=rr, column=cc).fill = FILL_ALT
        rr += 1
    B_ROWS[nm] = (first, rr - 1)
BLAST = rr - 1
name('BK', "'建筑'!$Y$4:$Y$%d" % BLAST)
for col, nm in [('M', 'B_OUT'), ('O', 'B_IN'), ('L', 'B_OUTR'), ('N', 'B_INR'), ('R', 'B_CG'), ('S', 'B_CW'), ('T', 'B_CS'), ('U', 'B_CI'), ('V', 'B_CP'), ('W', 'B_CM'), ('Q', 'B_XP')]:
    name(nm, "'建筑'!$%s$4:$%s$%d" % (col, col, BLAST))
ws.cell(row=BLAST + 2, column=1, value='说明：①新增采石场（山地，ID 建议 2016）专产石材；矿场保持现状只产铁（现状 V71 后全游戏没有石材产出）。采石场 1 级不耗石材，避免「造产石建筑先要石材」；②木材加工厂改为「木材 → 板材」（现状无输入凭空产木材）；③面包坊/烧烤摊产量下调，让燃料在 25 座以上建筑时开始紧张；④温泉金币 ×3.7，让火山地块值得解锁；⑤回本按资源估值折金：木 1.2、石 1.5、铁 2.2、板材 5、金属 9、面包 6、烤肉 7。').font = F_NOTE
ws.cell(row=BLAST + 3, column=1, value='建筑等级门槛：2 级不限，3 级需玩家 5 级，4 级需 10 级，5 级需 15 级；4 级起消耗板材、5 级起消耗金属，把加工链接进升级。').font = F_NOTE
ws.freeze_panes = 'D4'

# =====================================================================================
# 地块解锁
# =====================================================================================
ws = sheet('地块解锁', [9, 8, 9, 10, 12, 11, 10, 12, 10, 34])
title(ws, '地块解锁：家园 8 区块 × 4 格 + 森林场景', '区块需整体先解锁（等级门槛），区块内逐格购买、逐格涨价；格子需与已开格相邻（沿用现状）。')
header(ws, 3, ['场景', '区块', '格序', '需要等级', '付费方式', '金币价格', '净化剂', '可选钻石价', '地形', '设计说明'])
UNITS = [
    ('家园', 0, 1, '免费', 0, 0, 0, ['草原', '草原', '森林', '草原'], '新手引导区（后端约定 (6,0)(7,0)(6,1)(7,1) 免费 1 级）'),
    ('家园', 1, 2, '金币', 200, 0, 0, ['草原', '森林', '山地', '草原'], '牧场/采石场/面包坊落地'),
    ('家园', 2, 4, '金币', 400, 0, 0, ['山地', '海洋', '山地', '森林'], '渔场、矿场（铁）'),
    ('家园', 3, 7, '金币', 700, 1, 0, ['草原', '草原', '森林', '山地'], '首个需净化区块；净化剂工坊 6 级已开'),
    ('家园', 4, 10, '金币', 2200, 1, 0, ['火山', '火山', '山地', '草原'], '火山：金属加工厂、温泉'),
    ('家园', 5, 12, '金币', 3500, 1, 0, ['火山', '山地', '草原', '森林'], ''),
    ('家园', 6, 15, '金币/钻石', 5500, 1, 60, ['草原', '森林', '山地', '海洋'], '可用钻石跳过金币'),
    ('家园', 7, 16, '金币/钻石', 8000, 2, 90, ['火山', '山地', '海洋', '草原'], '家园收官'),
]
rr = 4
for u in UNITS:
    for k in range(4):
        put(ws, rr, 1, u[0])
        put(ws, rr, 2, u[1])
        put(ws, rr, 3, k + 1)
        put(ws, rr, 4, u[2], 'input')
        put(ws, rr, 5, u[3])
        put(ws, rr, 6, '=ROUND(%d*(1+LAND_RAMP*%d),-1)' % (u[4], k) if u[4] else 0, fmt=NUM)
        ws.cell(row=rr, column=6).comment = Comment('区块底价 %d' % u[4], 'balance') if k == 0 and u[4] else None
        put(ws, rr, 7, u[5], 'input')
        put(ws, rr, 8, '=ROUND(%d*(1+LAND_RAMP*%d),0)' % (u[6], k) if u[6] else '-', fmt=NUM)
        put(ws, rr, 9, u[7][k], 'input')
        put(ws, rr, 10, u[8] if k == 0 else '', 'note', align=LEFT)
        if u[1] % 2:
            for cc in range(1, 11):
                ws.cell(row=rr, column=cc).fill = FILL_ALT
        rr += 1
HOME_LAST = rr - 1
FOREST = [(18, 12000), (19, 15000), (21, 19000), (22, 23000), (24, 28000), (25, 34000), (27, 41000), (28, 50000)]
for i, (lv, price) in enumerate(FOREST):
    for k in range(4):
        put(ws, rr, 1, '森林')
        put(ws, rr, 2, i)
        put(ws, rr, 3, k + 1)
        put(ws, rr, 4, lv, 'input')
        put(ws, rr, 5, '金币+板材')
        put(ws, rr, 6, '=ROUND(%d*(1+LAND_RAMP*%d),-2)' % (price, k), fmt=NUM)
        put(ws, rr, 7, 1)
        put(ws, rr, 8, '-')
        put(ws, rr, 9, ['森林', '森林', '山地', '草原'][k])
        put(ws, rr, 10, '每格另需板材 %d' % (50 + 25 * i) if k == 0 else '', 'note', align=LEFT)
        rr += 1
LAND_LAST = rr - 1
name('LD_LV', "'地块解锁'!$D$4:$D$%d" % LAND_LAST)
name('LD_GOLD', "'地块解锁'!$F$4:$F$%d" % LAND_LAST)
name('LD_PUR', "'地块解锁'!$G$4:$G$%d" % LAND_LAST)
name('LD_TER', "'地块解锁'!$I$4:$I$%d" % LAND_LAST)
rr += 1
ws.cell(row=rr, column=1, value='汇总').font = F_SUB
header(ws, rr + 1, ['场景', '格数', '金币合计', '净化剂合计'])
put(ws, rr + 2, 1, '家园')
put(ws, rr + 2, 2, '=COUNTIF($A$4:$A$%d,"家园")' % LAND_LAST)
put(ws, rr + 2, 3, '=SUMIF($A$4:$A$%d,"家园",$F$4:$F$%d)' % (LAND_LAST, LAND_LAST), fmt=NUM)
put(ws, rr + 2, 4, '=SUMIF($A$4:$A$%d,"家园",$G$4:$G$%d)' % (LAND_LAST, LAND_LAST))
put(ws, rr + 3, 1, '森林')
put(ws, rr + 3, 2, '=COUNTIF($A$4:$A$%d,"森林")' % LAND_LAST)
put(ws, rr + 3, 3, '=SUMIF($A$4:$A$%d,"森林",$F$4:$F$%d)' % (LAND_LAST, LAND_LAST), fmt=NUM)
put(ws, rr + 3, 4, '=SUMIF($A$4:$A$%d,"森林",$G$4:$G$%d)' % (LAND_LAST, LAND_LAST))
ws.cell(row=rr + 5, column=1, value='现状对比：家园区块门槛 1/5/10/10/15/15/15/15、付费格统一 1000 金；森林 20~40 级、2000 金。v1 把门槛前移到 2/4/7 级，让前 2 小时每升 1~2 级就有新地可开，价格随区块递增。').font = F_NOTE
ws.freeze_panes = 'A4'

# =====================================================================================
# 闯关
# =====================================================================================
ws = sheet('闯关', [7, 7, 14, 9, 9, 9, 8, 9, 9, 9, 11, 12, 9, 12, 8, 12, 10, 10, 10, 10, 10, 10, 9, 9, 10, 8, 11, 30])
title(ws, '闯关：3 章 30 关', '敌方战力 = 玩家预期战力 × 难度系数；浅橙 = 卡点关、深橙 = 首领关。预计回合数用 v1 比值伤害估算。')
SH = ['章节', '关卡', '名称', '类型', '预期玩家等级', '预期角色等级', '上阵人数', '角色品质倍率', '装备强化', '装备品质倍率',
      '预期单人战力', '预期队伍战力', '难度系数', '推荐战力', '敌人数', '敌方单位战力', '敌单位生命', '敌单位攻击', '敌单位防御',
      '我方击杀回合', '敌方击杀回合', '首通金币', '首通经验', '首通钻石', '重复金币', '体力', '挂机金币/分', '敌人构成 / 备注']
header(ws, 3, SH)
NAMES = {1: ['林地入口', '林地深处', '苔藓小径', '史莱姆巢穴', '藤蔓迷宫', '古树空地', '迷雾林', '猎人营地', '林地边缘', '岩石守卫'],
         2: ['烈焰边境', '灼热营地', '熔岩裂谷', '火焰哨塔', '焦土平原', '炎息峡谷', '烈焰掠夺者营', '火山脚下', '熔炉入口', '熔炉统领'],
         3: ['岩石要塞', '碎石阶梯', '守卫长廊', '铁壁城门', '岩心矿道', '石像大厅', '巨岩王座前', '要塞深处', '岩心祭坛', '岩石之王']}
ENEMY = {1: '森林史莱姆为主，烈焰掠夺者少量', 2: '烈焰掠夺者为主；场地火焰（火系 +10%）', 3: '岩石守卫为主，高防御'}
for s in range(1, 31):
    rr = 3 + s
    ch = (s - 1) // 10 + 1
    idx = (s - 1) % 10 + 1
    kind = '首领' if idx == 10 else '卡点' if idx == 5 else '普通'
    put(ws, rr, 1, ch)
    put(ws, rr, 2, s)
    put(ws, rr, 3, NAMES[ch][idx - 1])
    put(ws, rr, 4, kind)
    put(ws, rr, 5, '=ROUND(ADV_LV+B%d*0.5,0)' % rr)
    put(ws, rr, 6, '=MIN(C_MAXLV,ROUND(CL_A+CL_B*B%d,0))' % rr)
    put(ws, rr, 7, '=3+(B%d>6)+(B%d>15)+(B%d>25)' % (rr, rr, rr))
    put(ws, rr, 8, '=CHOOSE(A%d,1.05,1.15,1.25)' % rr, fmt=NUM2)
    put(ws, rr, 9, '=IF(B%d<=E_STAGE,0,MAX(1,ROUND(F%d*EQ_ENH_R,0)))' % (rr, rr))
    put(ws, rr, 10, '=CHOOSE(A%d,1,1.2,1.45)' % rr, fmt=NUM2)
    put(ws, rr, 11, '=ROUND(INDEX(CH_POW,F%d)*H%d+IF(I%d=0,0,EQ_SET_POW*INDEX(EQ_GROW,I%d)*J%d),0)' % (rr, rr, rr, rr, rr), fmt=NUM)
    put(ws, rr, 12, '=K%d*G%d' % (rr, rr), fmt=NUM)
    put(ws, rr, 13, '=IF(D%d="首领",DIFF_BOSS,IF(D%d="卡点",DIFF_WALL,DIFF_START+DIFF_STEP*(MOD(B%d-1,10))))' % (rr, rr, rr), fmt='0.00')
    put(ws, rr, 14, '=ROUND(L%d*M%d,-1)' % (rr, rr), fmt=NUM)
    put(ws, rr, 15, '=IF(D%d="首领",3,MIN(5,2+INT((MOD(B%d-1,10))/3)))' % (rr, rr))
    put(ws, rr, 16, '=ROUND(N%d/O%d,0)' % (rr, rr), fmt=NUM)
    # 敌单位属性：按均衡模板把战力反推成属性（属性比例同角色基准）
    base = '(C_HP*PW_HP+C_ATK*PW_ATK+C_DEF*PW_DEF)'
    put(ws, rr, 17, '=ROUND(C_HP*P%d/%s*0.95,0)' % (rr, base), fmt=NUM)
    put(ws, rr, 18, '=ROUND(C_ATK*P%d/%s*0.95,0)' % (rr, base), fmt=NUM)
    put(ws, rr, 19, '=ROUND(C_DEF*P%d/%s*0.95,0)' % (rr, base), fmt=NUM)
    # 回合估算：我方每人每回合伤害 = 攻 × 攻/(攻+敌防×K)
    my_atk = '(INDEX(CH_ATK,F%d)*H%d+IF(I%d=0,0,EQ_SET_ATK*INDEX(EQ_GROW,I%d)*J%d))' % (rr, rr, rr, rr, rr)
    my_hp = '(INDEX(CH_HP,F%d)*H%d+IF(I%d=0,0,EQ_SET_HP*INDEX(EQ_GROW,I%d)*J%d))' % (rr, rr, rr, rr, rr)
    my_def = '(INDEX(CH_DEF,F%d)*H%d+IF(I%d=0,0,EQ_SET_DEF*INDEX(EQ_GROW,I%d)*J%d))' % (rr, rr, rr, rr, rr)
    put(ws, rr, 20, '=ROUNDUP(Q%d*O%d/(G%d*%s*%s/(%s+S%d*DMG_K)*1.1),0)' % (rr, rr, rr, my_atk, my_atk, my_atk, rr))
    put(ws, rr, 21, '=ROUNDUP(%s*G%d/(O%d*R%d*R%d/(R%d+%s*DMG_K)),0)' % (my_hp, rr, rr, rr, rr, rr, my_def))
    put(ws, rr, 22, '=ROUND(ST_GOLD_A+ST_GOLD_B*B%d,-1)' % rr, fmt=NUM)
    put(ws, rr, 23, '=ROUND(ST_XP_A+ST_XP_B*B%d,0)' % rr, fmt=NUM)
    put(ws, rr, 24, '=IF(D%d="首领",100,IF(D%d="卡点",30,10))' % (rr, rr), fmt=NUM)
    put(ws, rr, 25, '=ROUND(V%d*ST_REP,-1)' % rr, fmt=NUM)
    put(ws, rr, 26, '=ST_STAM', 'link')
    put(ws, rr, 27, '=AFK_BASE+AFK_PER*B%d' % rr, fmt=NUM)
    note = ENEMY[ch]
    if idx == 10:
        note = {1: '首领：精英·岩石守卫（单体，生命 ×2.2）+ 2 只史莱姆', 2: '首领：熔炉统领（精英）+ 2 名掠夺者', 3: '首领：岩石之王（精英，高防）+ 2 名守卫'}[ch]
    if s == 3:
        note += '；首通送普通武器 → 开放装备'
    put(ws, rr, 28, note, 'note', align=LEFT)
    fill = FILL_BOSS if kind == '首领' else FILL_WALL if kind == '卡点' else None
    if fill:
        for cc in range(1, 29):
            ws.cell(row=rr, column=cc).fill = fill
name('ST_NO', "'闯关'!$B$4:$B$33")
name('ST_CL', "'闯关'!$F$4:$F$33")
name('ST_TEAM', "'闯关'!$G$4:$G$33")
name('ST_EQ', "'闯关'!$I$4:$I$33")
name('ST_FGOLD', "'闯关'!$V$4:$V$33")
name('ST_FDIA', "'闯关'!$X$4:$X$33")
ws.cell(row=35, column=1, value='读法：我方击杀回合 = 敌方总血量 / 我方每回合输出；敌方击杀回合同理（未计技能与克制）。普通关我方约 3~6 回合获胜、敌方需更多回合；卡点/首领关两者接近甚至敌方更快，即「需要再养一养」。').font = F_NOTE
ws.cell(row=36, column=1, value='首领关敌人 = 1 名精英（承担约一半战力）+ 2 名小怪；表中「敌方单位战力」为平均值，精英实际按 ×2.2 配置。卡点关战力缺口约 6%：约等于角色多升 2 级或装备多强化 3 级；首领关缺口约 15%，需要升级 + 换装 + 一次突破或高品质角色。').font = F_NOTE
ws.freeze_panes = 'E4'

# =====================================================================================
# 召唤
# =====================================================================================
ws = sheet('召唤', [16, 12, 12, 12, 14, 44])
title(ws, '召唤：角色池与钻石来源', '现状召唤池把资源、装备、角色混在一起（角色仅 1.02%），v1 拆成角色池；资源奖励移到任务和关卡。')
header(ws, 3, ['品质', '概率', '期望每出1个需抽', '期望钻石', '保底', '说明'])
GR = [('普通', .45, ''), ('精良', .33, ''), ('优秀', .15, ''), ('史诗', .06, '=G_PITY_EPIC'), ('传说', .01, '=G_PITY_LEG')]
for i, g in enumerate(GR):
    rr = 4 + i
    put(ws, rr, 1, g[0])
    put(ws, rr, 2, g[1], 'input', PCT)
    put(ws, rr, 3, '=1/B%d' % rr, fmt=NUM1)
    put(ws, rr, 4, '=C%d*G_COST1' % rr, fmt=NUM)
    put(ws, rr, 5, g[2] if g[2] else '-', 'link' if g[2] else 'calc')
    put(ws, rr, 6, '史诗保底含传说' if i == 3 else '保底后计数清零' if i == 4 else '', 'note', align=LEFT)
put(ws, 9, 1, '合计')
put(ws, 9, 2, '=SUM(B4:B8)', fmt=PCT)
ws['A11'] = '每日钻石来源（中期，玩家 10~15 级）'
ws['A11'].font = F_SUB
header(ws, 12, ['来源', '钻石/天', '说明'])
DIA = [('每日任务', 60, '完成全部日常'), ('钻石矿场', 15, '1/小时、上限 10，按一天收 1.5 次'), ('闯关首通（摊平）', 25, '约每天推 2~3 关，普通 10 / 卡点 30 / 首领 100'),
       ('升级奖励（摊平）', 25, '约 2 天升 1 级'), ('每日免费单抽', '=G_COST1', '折算钻石')]
for i, d in enumerate(DIA):
    rr = 13 + i
    put(ws, rr, 1, d[0])
    put(ws, rr, 2, d[1], 'input' if not str(d[1]).startswith('=') else 'link', NUM)
    put(ws, rr, 3, d[2], 'note', align=LEFT)
put(ws, 18, 1, '合计/天')
put(ws, 18, 2, '=SUM(B13:B17)', fmt=NUM)
put(ws, 19, 1, '每周可抽')
put(ws, 19, 2, '=B18*7/G_COST1', fmt=NUM1)
put(ws, 20, 1, '每周期望史诗+')
put(ws, 20, 2, '=B19*(B7+B8)', fmt=NUM2)
put(ws, 21, 1, '传说期望周数')
put(ws, 21, 2, '=MIN(1/(B19*B8),G_PITY_LEG/B19)', fmt=NUM1)
ws['D19'] = '免费玩家每周约 15 抽：约 1 个史诗+，传说约 6~7 周一个（保底 100 抽兜底），品质追求线足够长。'
ws['D19'].font = F_NOTE
ws['A23'] = '新手：引导首抽固定出「精良·均衡」角色；1~5 级累计升级奖励 140 钻 + 首抽赠送 100 钻（现状起始 0 钻、单抽 100，首抽引导无法完成）。'
ws['A23'].font = F_NOTE

# =====================================================================================
# 曲线明细（资源模拟辅助）
# =====================================================================================
ws = sheet('曲线明细', [8, 14, 7, 7, 14] + [9] * 18)
title(ws, '曲线明细：每个里程碑的建筑配置（蓝字为假设，可改）', '数量 × 等级查「建筑」页得到每小时净产出与累计投入。燃料按每座建筑每小时 1 份计入面包消耗。')
RES = ['金币', '木材', '石材', '铁矿', '小麦', '肉', '鱼', '面包', '烤肉', '板材', '金属', '净化剂', '钻石']
CH = ['里程碑', '建筑', '数量', '等级', '键'] + ['净·' + x for x in RES] + ['投入金币', '投入木材', '投入石材', '投入铁矿', '投入板材']
header(ws, 3, CH)
MILES = [1, 3, 5, 7, 10, 12, 15, 18, 20]
SIMB = ['农场', '伐木场', '牧场', '采石场', '矿场', '面包坊', '渔场', '烧烤摊', '木材加工厂', '金属加工厂', '温泉', '净化剂工坊', '钻石矿场']
CFG = {   # 里程碑: {建筑: (数量, 等级)}
    1: {'农场': (1, 1), '伐木场': (1, 1)},
    3: {'农场': (2, 1), '伐木场': (1, 2), '牧场': (1, 1), '采石场': (1, 1), '面包坊': (1, 1)},
    5: {'农场': (2, 2), '伐木场': (2, 2), '牧场': (1, 2), '采石场': (1, 2), '矿场': (1, 1), '面包坊': (1, 1)},
    7: {'农场': (2, 2), '伐木场': (2, 2), '牧场': (1, 2), '采石场': (2, 2), '矿场': (1, 2), '面包坊': (1, 2), '渔场': (1, 1), '木材加工厂': (1, 1), '净化剂工坊': (1, 1)},
    10: {'农场': (3, 3), '伐木场': (2, 3), '牧场': (2, 2), '采石场': (2, 3), '矿场': (2, 2), '面包坊': (1, 3), '渔场': (1, 2), '烧烤摊': (1, 2), '木材加工厂': (1, 2), '净化剂工坊': (1, 1), '钻石矿场': (1, 1), '温泉': (1, 1), '金属加工厂': (1, 1)},
    12: {'农场': (3, 3), '伐木场': (3, 3), '牧场': (2, 3), '采石场': (3, 3), '矿场': (2, 3), '面包坊': (1, 3), '渔场': (1, 3), '烧烤摊': (1, 3), '木材加工厂': (1, 4), '净化剂工坊': (1, 1), '钻石矿场': (1, 1), '温泉': (2, 2), '金属加工厂': (1, 2)},
    15: {'农场': (3, 4), '伐木场': (3, 4), '牧场': (2, 3), '采石场': (2, 4), '矿场': (2, 4), '面包坊': (2, 3), '渔场': (2, 3), '烧烤摊': (1, 3), '木材加工厂': (2, 4), '净化剂工坊': (1, 1), '钻石矿场': (1, 1), '温泉': (2, 3), '金属加工厂': (1, 3)},
    18: {'农场': (3, 5), '伐木场': (4, 4), '牧场': (2, 4), '采石场': (3, 4), '矿场': (3, 4), '面包坊': (2, 4), '渔场': (2, 4), '烧烤摊': (2, 3), '木材加工厂': (2, 4), '净化剂工坊': (1, 1), '钻石矿场': (1, 1), '温泉': (3, 4), '金属加工厂': (1, 4)},
    20: {'农场': (3, 5), '伐木场': (4, 5), '牧场': (2, 5), '采石场': (3, 5), '矿场': (4, 5), '面包坊': (2, 4), '渔场': (2, 4), '烧烤摊': (2, 4), '木材加工厂': (2, 5), '净化剂工坊': (1, 1), '钻石矿场': (1, 1), '温泉': (3, 5), '金属加工厂': (1, 5)},
}
rr = 4
for m in MILES:
    for bn in SIMB:
        n, lv = CFG[m].get(bn, (0, 1))
        put(ws, rr, 1, m)
        put(ws, rr, 2, bn, align=LEFT)
        put(ws, rr, 3, n, 'input')
        put(ws, rr, 4, lv, 'input')
        put(ws, rr, 5, '=B%d&"-"&D%d' % (rr, rr), 'note')
        mt = 'MATCH(E%d,BK,0)' % rr
        for j, res in enumerate(RES):
            col = 6 + j
            f = '=C%d*(IF(INDEX(B_OUTR,%s)="%s",INDEX(B_OUT,%s),0)-IF(INDEX(B_INR,%s)="%s",INDEX(B_IN,%s),0))' % (rr, mt, res, mt, mt, res, mt)
            if res == '面包':
                f += '-C%d*FUEL_PER_H' % rr
            put(ws, rr, col, f, fmt=NUM)
        for j, nm in enumerate(['B_CG', 'B_CW', 'B_CS', 'B_CI', 'B_CP']):
            put(ws, rr, 19 + j, '=C%d*INDEX(%s,%s)' % (rr, nm, mt), fmt=NUM)
        if MILES.index(m) % 2:
            for cc in range(1, 24):
                ws.cell(row=rr, column=cc).fill = FILL_ALT
        rr += 1
CLAST = rr - 1
for j in range(len(CH)):
    col = get_column_letter(1 + j)
    name('CV_%d' % j, "'曲线明细'!$%s$4:$%s$%d" % (col, col, CLAST))
ws.freeze_panes = 'F4'

# =====================================================================================
# 资源曲线
# =====================================================================================
ws = sheet('资源曲线', [9, 8, 8, 8, 8, 11, 11, 9, 9, 9, 9, 9, 11, 10, 10, 10, 10, 9, 8, 10, 10, 11, 10, 10, 10, 9, 9, 9, 9, 9, 26])
title(ws, '资源曲线：每个里程碑阶段的收入 / 支出', '阶段 = 从上一里程碑升到本里程碑；收支比 = 阶段收入 / 阶段支出。目标 0.8~1.3：略紧（需要等一等产出、会小卡），但不会长时间卡死。')
RH = ['里程碑等级', '建筑数', '已开格数', '最高关卡', '上阵人数',
      '金币/时·建筑+出售', '金币/时·挂机', '木材/时', '石材/时', '铁矿/时', '板材/时', '燃料结余/时',
      '支出·金币', '支出·木材', '支出·石材', '支出·铁矿', '一次性金币',
      '在线小时', '跨越天数', '有效生产小时', '挂机小时',
      '收入·金币', '收入·木材', '收入·石材', '收入·铁矿',
      '收支比·金币', '收支比·木材', '收支比·石材', '收支比·铁矿', '最紧', '节奏判断', '已开山地格', '山地建筑数', '山地检查']
header(ws, 3, RH)
STAGE_AT = {1: 0, 3: 0, 5: 0, 7: 3, 10: 10, 12: 14, 15: 20, 18: 26, 20: 30}
for i, m in enumerate(MILES):
    rr = 4 + i
    prev = 'A%d' % (rr - 1) if i else '0'
    put(ws, rr, 1, m)
    put(ws, rr, 2, '=SUMIF(CV_0,A%d,CV_2)' % rr)
    put(ws, rr, 3, '=COUNTIF(LD_LV,"<="&A%d)' % rr)
    put(ws, rr, 4, STAGE_AT[m], 'input')
    put(ws, rr, 5, '=IF(D%d=0,0,INDEX(ST_TEAM,D%d))' % (rr, rr))
    sell = 'SELL_SHARE*(MAX(0,SUMIF(CV_0,A%d,CV_9))+1.2*MAX(0,SUMIF(CV_0,A%d,CV_10))+1.2*MAX(0,SUMIF(CV_0,A%d,CV_11)))' % (rr, rr, rr)
    put(ws, rr, 6, '=SUMIF(CV_0,A%d,CV_5)+%s' % (rr, sell), fmt=NUM)
    put(ws, rr, 7, '=IF(D%d=0,0,(AFK_BASE+AFK_PER*D%d)*60)' % (rr, rr), fmt=NUM)
    for j, cidx in enumerate([6, 7, 8, 14]):     # 木 石 铁 板材
        put(ws, rr, 8 + j, '=SUMIF(CV_0,A%d,CV_%d)' % (rr, cidx), fmt=NUM)
    put(ws, rr, 12, '=SUMIF(CV_0,A%d,CV_12)+SUMIF(CV_0,A%d,CV_13)*1.5' % (rr, rr), fmt=NUM)
    # 支出：建筑累计投入差 + 本阶段地块 + 角色升级 + 装备强化
    chr_now = 'IF(D%d=0,0,INDEX(CH_CUM,INDEX(ST_CL,D%d))*E%d)' % (rr, rr, rr)
    eq_now = 'IF(D%d=0,0,IF(INDEX(ST_EQ,D%d)=0,0,INDEX(EQ_CUM,INDEX(ST_EQ,D%d))*E%d))' % (rr, rr, rr, rr)
    if i:
        chr_prev = 'IF(D%d=0,0,INDEX(CH_CUM,INDEX(ST_CL,D%d))*E%d)' % (rr - 1, rr - 1, rr - 1)
        eq_prev = 'IF(D%d=0,0,IF(INDEX(ST_EQ,D%d)=0,0,INDEX(EQ_CUM,INDEX(ST_EQ,D%d))*E%d))' % (rr - 1, rr - 1, rr - 1, rr - 1)
        bprev = lambda c: '-SUMIF(CV_0,A%d,CV_%d)' % (rr - 1, c)
    else:
        chr_prev = eq_prev = '0'
        bprev = lambda c: ''
    land = 'SUMIFS(LD_GOLD,LD_LV,">"&%s,LD_LV,"<="&A%d)' % (prev, rr)
    put(ws, rr, 13, '=SUMIF(CV_0,A%d,CV_18)%s+%s+(%s-%s)+(%s-%s)' % (rr, bprev(18), land, chr_now, chr_prev, eq_now, eq_prev), fmt=NUM)
    for j, cidx in enumerate([19, 20, 21]):
        put(ws, rr, 14 + j, '=MAX(0,SUMIF(CV_0,A%d,CV_%d)%s)' % (rr, cidx, bprev(cidx)), fmt=NUM)
    fc_now = 'IF(D%d=0,0,SUMIFS(ST_FGOLD,ST_NO,"<="&D%d))' % (rr, rr)
    fc_prev = 'IF(D%d=0,0,SUMIFS(ST_FGOLD,ST_NO,"<="&D%d))' % (rr - 1, rr - 1) if i else '0'
    put(ws, rr, 17, '=SUMIFS(PL_GOLD,PL_LV,">"&%s,PL_LV,"<="&A%d)+(%s-%s)%s' % (prev, rr, fc_now, fc_prev, '' if i else '+START_GOLD'), fmt=NUM)
    # 时间
    put(ws, rr, 18, ('=INDEX(PL_CUMH,MATCH(A%d,PL_LV,0))-INDEX(PL_CUMH,MATCH(%s,PL_LV,0))' % (rr, prev)) if i else 0.2, fmt=NUM2)
    put(ws, rr, 19, ('=INDEX(PL_DAY,MATCH(A%d,PL_LV,0))-INDEX(PL_DAY,MATCH(%s,PL_LV,0))' % (rr, prev)) if i else 0)
    put(ws, rr, 20, '=R%d+S%d*B_STOREH' % (rr, rr), fmt=NUM1)
    put(ws, rr, 21, ('=IF(D%d=0,0,R%d+S%d*AFK_CAPH)' % (rr, rr, rr)), fmt=NUM1)
    # 收入：阶段内产出按上一里程碑与本里程碑的平均速率
    avg = lambda col: '((%s%d+%s)/2)' % (col, rr, ('%s%d' % (col, rr - 1)) if i else '0')
    put(ws, rr, 22, '=%s*T%d+%s*U%d+TASK_GOLD_H*R%d+Q%d' % (avg('F'), rr, avg('G'), rr, rr, rr), fmt=NUM)
    for j, (col, task, lvr, start) in enumerate([('H', 'TASK_WOOD_H', 'PL_WOOD', 'START_WOOD'), ('I', 'TASK_STONE_H', 'PL_STONE', 'START_STONE'), ('J', 'TASK_IRON_H', 'PL_IRON', 'START_IRON')]):
        once = 'SUMIFS(%s,PL_LV,">"&%s,PL_LV,"<="&A%d)%s' % (lvr, prev, rr, '' if i else '+' + start)
        put(ws, rr, 23 + j, '=MAX(0,%s*T%d)+%s*R%d+%s' % (avg(col), rr, task, rr, once), fmt=NUM)
    for j, (inc, sp) in enumerate([('V', 'M'), ('W', 'N'), ('X', 'O'), ('Y', 'P')]):
        put(ws, rr, 26 + j, '=IF(%s%d<=0,"-",%s%d/%s%d)' % (sp, rr, inc, rr, sp, rr), fmt='0.00')
    put(ws, rr, 30, '=MIN(Z%d:AC%d)' % (rr, rr), fmt='0.00')
    put(ws, rr, 32, '=COUNTIFS(LD_LV,"<="&A%d,LD_TER,"山地")' % rr)
    put(ws, rr, 33, '=SUMIFS(CV_2,CV_0,A%d,CV_1,"采石场")+SUMIFS(CV_2,CV_0,A%d,CV_1,"矿场")+SUMIFS(CV_2,CV_0,A%d,CV_1,"钻石矿场")' % (rr, rr, rr))
    put(ws, rr, 34, '=IF(AG%d>AF%d,"山地格不足","够用")' % (rr, rr))
    put(ws, rr, 31, '=IF(AD%d<0.6,"偏紧：会明显卡住",IF(AD%d<0.8,"略紧：需等产出",IF(AD%d<=1.3,"合理",IF(AD%d<=1.8,"略松","偏松：可提价/加消耗"))))' % (rr, rr, rr, rr), align=LEFT)
ws.cell(row=17, column=1, value='资源收入 = 平均产出 × 有效生产小时 + 任务资源 × 在线小时 + 升级奖励（首行另含起始资源）。').font = F_NOTE
ws.cell(row=15, column=1, value='说明：①有效生产小时 = 在线时间 + 跨越天数 × 存储时长（离线时建筑最多攒满 8 小时）；挂机小时 = 在线 + 跨越天数 × 12 小时上限。②阶段收入按上一里程碑与本里程碑产出速率的平均值估算。③支出含该阶段新建/升级建筑、地块、上阵角色升级与整套装备强化。④收支比 <1 的差额由「再多等一会儿/多挂一晚」补上，这就是设计上的轻度卡关。').font = F_NOTE
ws.cell(row=16, column=1, value='燃料结余 = 面包 + 烤肉×1.5 − 建筑数 × 1；结余为负时需要再建面包坊/烧烤摊，是自然的经营压力点。').font = F_NOTE
ws.freeze_panes = 'B4'

# =====================================================================================
# 现状问题
# =====================================================================================
ws = sheet('现状问题', [5, 20, 52, 52, 14])
title(ws, '现状问题清单（对照后端 V1-V104 配置）', '处理方式中「需改代码」的项目，单靠配置中心发布数值无法生效。')
header(ws, 3, ['#', '问题', '现状', '本表处理', '落地方式'])
ISS = [
    ('伤害会变成 0', '伤害 = max(0, 攻击-防御)。第 5 关岩石守卫防御 22，1 级田园管家攻击 20 → 0 伤害，战斗拖到 1000 回合判负。', '改为比值减伤：攻击×倍率×攻击/(攻击+防御×K)，永不为 0。', '需改代码（IdleAdventureCombatEngine）'),
    ('全游戏没有石材产出', 'V71 后矿场只产铁；石材只来自起始 500、召唤、广告、第 3 关。几乎所有升级都要石材。', '新增「采石场」（山地，ID 建议 2016，类型 QUARRY）：石材 50/90/150/233/361 每小时；1 级造价 180 金 + 120 木、不耗石材。矿场保持只产铁。', '配置（新增建筑 + 山地允许列表）'),
    ('木材加工厂凭空产木材', '无输入、产 120 木/小时，比伐木场（70）还多。', '改为 木材 90 → 板材 30（每小时），板材用于 4 级建筑和森林地块。', '配置 + 新增板材道具'),
    ('起始 0 钻石，首抽引导无法完成', '起始资源 1000 金/500 木/500 石/300 铁，单抽 100 钻。', '引导赠送 100 钻；每级升级奖励钻石。', '配置（PLAYER_BOOTSTRAP / 等级奖励）'),
    ('净化剂进度断层', '区块1 需 5 级且要净化，但净化剂工坊也是 5 级才开。', '净化剂工坊 6 级开放，区块3（7 级）起才需要净化。', '配置'),
    ('召唤池混入资源，角色仅 1.02%', '9 格权重池：金币/木/石/铁/食物占 87%，还有已删除的 food。', '拆出角色池：普通 45% / 精良 33% / 优秀 15% / 史诗 6% / 传说 1%，史诗 40 抽、传说 100 抽保底。', '配置 + 需加保底代码'),
    ('品质不影响属性', '5 个品质档已存在，但角色/装备属性只看等级与部位。', '角色品质倍率 1.00~1.70，装备 1.00~2.10。', '需改代码（属性计算乘品质）'),
    ('闯关、装备没有开放条件', '召唤、升级、装备、编队、闯关均无等级/关卡门槛，只靠新手引导顺序。', '闯关 5 级、装备首通第 3 关、上阵人数随关卡开放（见功能解锁页）。', '需改代码（功能开关）'),
    ('闯关内容量', '只有 1 章 5 关、3 种敌人，全部奖励为每次通关（无首通奖励）。', '3 章 30 关，首通奖励 + 重复奖励，首领关为精英怪。', '配置'),
    ('经验曲线前慢后快', '升级经验 = 100 × 等级（线性），而升级建筑只给 100~200 经验。', '经验 = 60 × 等级^1.6，并增加建造/地块/首通经验来源。', '配置'),
    ('温泉产出过低', '温泉 4 级解锁、40 金/小时，造价 450 金 + 200 石 + 100 铁，回本 20 小时以上。', '10 级火山解锁、150 金/小时，成为建筑金币主来源。', '配置'),
    ('雪原地块无可建建筑', '1007 雪原售价 250/100/100，但允许建筑列表为空。', 'v1 地块表不再分配雪原；或给雪原加专属建筑。', '配置'),
    ('客户端本地数值与服务端不一致', 'IdleAdventureDefaultModeConfig.asset 的属性、奖励、火焰场地、克制关系与服务端不同。', '只作为编辑器离线模拟用，按本表同步或标注「仅调试」。', '客户端配置'),
    ('后端分支落后于文档', '本机 sck 分支只到 V104，文档已到 V157（砂石场、沙漠、按格定价等只在文档中）。', '本表以 V104 为现状基准；落地前需确认线上实际版本。', '确认版本'),
]
for i, it in enumerate(ISS):
    rr = 4 + i
    put(ws, rr, 1, i + 1)
    put(ws, rr, 2, it[0], align=LEFT)
    put(ws, rr, 3, it[1], align=LEFT)
    put(ws, rr, 4, it[2], align=LEFT)
    put(ws, rr, 5, it[3], align=LEFT)
    ws.row_dimensions[rr].height = 42

order = ['说明', '参数', '功能解锁', '玩家等级', '地块解锁', '建筑', '资源曲线', '曲线明细', '角色', '装备', '闯关', '召唤', '现状问题']
wb._sheets = [wb[n] for n in order]
import os
os.makedirs(os.path.dirname(OUT), exist_ok=True)
wb.save(OUT)
print('saved', OUT)
