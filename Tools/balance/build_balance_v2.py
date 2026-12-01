# -*- coding: utf-8 -*-
"""书屿梦行 数值表 v2 生成器（以 V173 正式配置快照为基线，按《现状证据与旧版差异》72 项意见修订）。

用法：python build_balance_v2.py [输出路径]
依赖：baseline.py（快照读取）、design_v2.py（建议项）、economy_sim.py / battle_sim.py（仿真）、stages_v2_calibrated.json（关卡校准结果）。
"""
import json
import os
import sys

from openpyxl import Workbook
from openpyxl.comments import Comment
from openpyxl.styles import Alignment, Border, Font, PatternFill, Side
from openpyxl.utils import get_column_letter
from openpyxl.workbook.defined_name import DefinedName

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import baseline as B
import design_v2 as D
import economy_sim as E
import stages_v2 as S
from review_items import ITEMS as REVIEW

OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join('Docs', '数值设计', '书屿梦行_数值表_v2.xlsx')
CAL = json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'stages_v2_calibrated.json'), encoding='utf-8'))
TABLE = {int(k): [tuple(x) for x in v] for k, v in CAL['table'].items()}

FONT = 'Arial'
F_BASE = Font(name=FONT, size=10)
F_INPUT = Font(name=FONT, size=10, color='0000FF')
F_LINK = Font(name=FONT, size=10, color='008000')
F_SIM = Font(name=FONT, size=10, color='7030A0')
F_HEAD = Font(name=FONT, size=10, bold=True, color='FFFFFF')
F_TITLE = Font(name=FONT, size=14, bold=True)
F_SUB = Font(name=FONT, size=11, bold=True)
F_NOTE = Font(name=FONT, size=9, italic=True, color='666666')
F_BOLD = Font(name=FONT, size=10, bold=True)
FILL_HEAD = PatternFill('solid', fgColor='3B4A5A')
FILL_KEY = PatternFill('solid', fgColor='FFFF00')
FILL_NEW = PatternFill('solid', fgColor='E2EFDA')     # 建议新增
FILL_DEV = PatternFill('solid', fgColor='FCE4D6')     # 需开发
FILL_WARN = PatternFill('solid', fgColor='F8CBAD')
FILL_ALT = PatternFill('solid', fgColor='F2F2F2')
THIN = Side(style='thin', color='BFBFBF')
BOX = Border(left=THIN, right=THIN, top=THIN, bottom=THIN)
CENTER = Alignment(horizontal='center', vertical='center', wrap_text=True)
LEFT = Alignment(horizontal='left', vertical='center', wrap_text=True)
NUM, NUM1, NUM2, PCT = '#,##0', '#,##0.0', '0.00', '0.0%'

wb = Workbook()
wb.remove(wb.active)
SRC = '来源：V173 快照 2026-11-25 16:23:59（基线_V173_20261125）'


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
    ws.row_dimensions[row].height = 32


def put(ws, row, col, value, kind='calc', fmt=None, align=CENTER, fill=None):
    c = ws.cell(row=row, column=col, value=value)
    c.font = {'calc': F_BASE, 'input': F_INPUT, 'link': F_LINK, 'sim': F_SIM, 'note': F_NOTE, 'bold': F_BOLD}[kind]
    c.alignment, c.border = align, BOX
    if fmt:
        c.number_format = fmt
    if fill:
        c.fill = fill
    return c


def name(nm, ref):
    wb.defined_names[nm] = DefinedName(nm, attr_text=ref)


def note(ws, row, text, col=1):
    c = ws.cell(row=row, column=col, value=text)
    c.font = F_NOTE
    c.alignment = Alignment(horizontal='left', vertical='top', wrap_text=False)


# ===================================================================== 仿真（v2 建议 + 正式对照）
TL = E.simulate(TABLE, rules='v2', starter=3002)
TL_F = E.simulate(TABLE, rules='v2', starter=400000)
TL_FORMAL = E.simulate(S.current_table(), rules='formal', starter=3002, days=7)
CLEAR_DAY, CLEAR_ROUNDS = {}, {}
for d in TL:
    for st, rnd in d['cleared']:
        CLEAR_DAY[st], CLEAR_ROUNDS[st] = d['day'], rnd
CLEAR_DAY_F = {}
for d in TL_F:
    for st, rnd in d['cleared']:
        CLEAR_DAY_F[st] = d['day']

# ===================================================================== 说明
ws = sheet('说明', [4, 120])
title(ws, '书屿梦行 · 数值设计 v2（基于 V173 正式配置修订）', '本版以 2026-11-25 的正式配置快照为基线，逐项处理《现状证据与旧版差异》的 72 项意见；v1 只作参考，不再沿用。')
lines = [
    ('这一版改了什么', ''),
    ('', '1. 基线：全部「正式」数据来自 V173 只读快照（44 张配置表，2026-11-25 16:23:59），原样存于 Docs/数值设计/基线_V173_20261125。'),
    ('', '2. 每个数值都分三类：正式（现网值，不改）、建议（只需管理端配置）、需开发（必须改代码，未开发前不计入预算）。'),
    ('', '3. 节奏不再靠手填速率：用「典型新号逐日仿真」按正式规则（180 秒周期、满仓上限、燃料、任务、挂机、出售上限）推算每天的等级、建筑、角色与资源。'),
    ('', '4. 闯关难度不再用抽象战力：用按后端战斗引擎复现的战斗仿真（攻减防保底 1、速度出手、前排目标、技能冷却、绮萝治疗）逐关校准敌人属性。'),
    ('', '5. 资源改为逐日账本：期初 → 各来源收入 → 支出 → 期末，次日期初 = 前日期末，所有资源（含金属、净化剂、彩墨、食品）都入账。'),
    ('', ''),
    ('设计目标（与你的需求对应）', ''),
    ('', '· 闯关稍后开放：玩家 5 级开放（第 1 天新手会话内到达），之前只做模拟经营。'),
    ('', '· 装备在闯关两三关后开放：首通第 3 关送新手短剑，同时开放装备与基础强化。'),
    ('', '· 适当卡关：每章第 5 关为卡点、第 10 关为首领，目标是「当天刚好打过、前一天打不过」；普通关可提前打过。'),
    ('', '· 资源曲线合理：账本无负余额（只花已有资源），等待由仿真自然产生；关卡耗尽（约第 14 天）后金币开始堆积，需要第 4 章或新消耗。'),
    ('', '· 品质差异：装备品质倍率沿用已发布的 1/1.15/1.35/1.65/2；部位按特色重新分配属性（见下）。'),
    ('', ''),
    ('第二轮调整（2026-11-25）', ''),
    ('', '1. 装备部位特色化：武器纯攻击、手套副攻击+少量速度、头盔生命+少量防御、护甲主生命、鞋子主速度。用装备属性规则生成器重新生成（配置）。'),
    ('', '2. 防御整体压低：角色每级防御 × 0.5、装备防御很少、敌人防御比例下调，避免频繁保底 1 伤害（配置）。'),
    ('', '3. 首通不再给经验，改为每日任务给经验与金币：收获小麦/木材/石材/肉类各 5 次、每日建造 1 次（现有任务类型，配置）。'),
    ('', '4. 取消任务赠送角色；改为召唤保底：传说角色 10 抽保底，玩家在第 5 关（第 2 天）前凑满 900 彩墨（奖励与彩墨页校验）。'),
    ('', '5. 新增开服邮件、主线任务（永久成就链，固定奖励）、新手 7 天签到，全部为现有系统配置。'),
    ('', '6. 体力：每关 15 体力（每日最多 19 次）；挂机加速 36 体力（每日最多 8 次）；挂机上限 12→6 小时、每关挂机增量 2→1，控制加速产出。'),
    ('', '7. 除闯关 5 级开放、装备第 3 关开放、上阵人数随关卡开放这三个功能门槛外，本轮所有改动都不需要改代码。'),
    ('', ''),
    ('页签', ''),
    ('', '审查对照：72 项意见逐条的处理结果。  现状问题：本次仿真新发现的现网问题（含 P0 刷资源漏洞）。  落地清单：每项改动的配置表、字段、旧值→新值、落地方式。'),
    ('', '参数：仿真行为假设（在线时长、回来次数、挂机小时）与建议项开关。  物品对照：稳定键、展示名、品质编码。'),
    ('', '功能解锁 / 玩家等级 / 经验来源 / 建筑 / 地块 / 角色 / 装备 / 闯关 / 体力与挂机 / 召唤：各模块的正式值与建议值。'),
    ('', '逐日账本：典型新号前 21 天的资源滚存（男主沧祈开局）。  进度对照：男主、女主开局与正式规则下的进度对比。'),
    ('', ''),
    ('颜色', '蓝字 = 可改输入；黑字 = 公式；紫字 = 仿真结果（Tools/balance/economy_sim.py、battle_sim.py 计算）；绿底 = 建议新增；橙底 = 需开发；黄底 = 关键假设。'),
    ('仿真边界', '战斗仿真按 V173 工作区源码复现；快照未含 buff 与属性克制配置，战意类增伤按 +15%/3 回合、破甲按防御 −5/2 回合假设，未计克制。经济仿真为确定性典型路径，不含随机抽卡收益。结论需在真实服务端用测试号复核。'),
    ('重新生成', '改 Tools/balance 下的设计脚本后运行：python Tools/balance/calibrate_stages.py（重新校准关卡）→ python Tools/balance/build_balance_v2.py（重建本表）。'),
]
for i, (a, b) in enumerate(lines, 4):
    ws.cell(row=i, column=1, value=a).font = F_SUB
    c = ws.cell(row=i, column=2, value=b)
    c.font, c.alignment = F_BASE, LEFT

# ===================================================================== 审查对照
ws = sheet('审查对照', [6, 6, 30, 11, 100])
title(ws, '72 项审查意见处理结果', '对应《书屿梦行_现状证据与旧版差异_20261125》完整修改清单的编号。')
header(ws, 3, ['编号', '级别', '问题', '状态', '本版处理'])
FILL_STATUS = {'已修正': None, '部分修正': FILL_KEY, '改为开发项': FILL_DEV, '保留候选': FILL_NEW, '需决策': FILL_WARN}
for i, (no, lv, prob, status, act) in enumerate(REVIEW):
    r = 4 + i
    put(ws, r, 1, no)
    put(ws, r, 2, lv, fill=FILL_WARN if lv == 'P0' else None)
    put(ws, r, 3, prob, align=LEFT)
    put(ws, r, 4, status, fill=FILL_STATUS.get(status))
    put(ws, r, 5, act, align=LEFT)
    ws.row_dimensions[r].height = 30
r = 4 + len(REVIEW) + 1
put(ws, r, 3, '合计', 'bold')
for j, st in enumerate(['已修正', '部分修正', '改为开发项', '保留候选']):
    put(ws, r + 1 + j, 3, st)
    put(ws, r + 1 + j, 4, '=COUNTIF($D$4:$D$%d,C%d)' % (3 + len(REVIEW), r + 1 + j))
ws.freeze_panes = 'A4'

# ===================================================================== 参数
ws = sheet('参数', [30, 12, 10, 80])
title(ws, '参数：仿真行为假设与建议倍率', '蓝字为输入。改动后需重跑仿真脚本才会更新紫字结果（公式部分即时更新）。')
header(ws, 3, ['参数', '数值', '单位', '说明'])
PARAMS = [
    ('玩家行为（仿真假设）', None),
    ('ONLINE_H', '每日在线时长', D.ONLINE_H, '小时', '第 2 天起；第 1 天新手会话按 1 小时', True),
    ('SESSIONS', '每日离线回来次数', D.SESSIONS, '次', '每次回来，每栋建筑最多收取一仓（正式满仓 10~80 分钟）', True),
    ('AFK_H', '每日计入挂机小时', D.AFK_H, '小时', '正式挂机上限 12 小时/次，按每天领 2 次、计 20 小时', True),
    ('正式规则（快照，勿改）', None),
    ('CYCLE_S', '生产周期', 180, '秒', '44 条配方均为 180 秒'),
    ('START_WORK_H', '开局工作时间', 24, '小时', 'initial_work_seconds 86400'),
    ('AFK_BASE', '挂机金币基础', int(B.MODE['afk_base_quantity']), '金/分钟', 'afk_base_quantity'),
    ('AFK_PER', '挂机金币每关', int(B.MODE['afk_quantity_per_stage']), '金/分钟', 'afk_quantity_per_stage'),
    ('AFK_CAP_H', '挂机累计上限', int(B.MODE['afk_max_seconds']) // 3600, '小时', 'afk_max_seconds 43200'),
    ('AFK_ACC_COST', '挂机加速体力', int(B.MODE['afk_acceleration_stamina_cost']), '体力', '正式 1 体力，收益 = 12 小时挂机（现网漏洞，见现状问题）'),
    ('STAM_MAX', '体力上限', int(B.MODE['max_stamina']), '点', ''),
    ('STAM_REC_S', '体力恢复间隔', int(B.MODE['recovery_interval_seconds']), '秒', '每 300 秒 1 点 = 288 点/天'),
    ('G_SINGLE', '单抽价格', 100, '彩墨', 'card_draw_option SINGLE'),
    ('G_FIVE', '五连价格', 450, '彩墨', 'card_draw_option FIVE'),
    ('建议值', None),
    ('ST_STAM_NEW', '建议每关体力', D.STAGE_STAMINA, '体力', '正式 1；288/天 ÷ 15 = 19 次挑战/天（≤ 20 次）', True),
    ('AFK_ACC_NEW', '建议挂机加速体力', D.ACC_STAMINA, '体力', '正式 1；288/天 ÷ 36 = 8 次/天（7~8 次）', True),
    ('AFK_CAP_H_NEW', '建议挂机上限时长', D.AFK_MAX_H_V3, '小时', 'afk_max_seconds 43200 → 21600；加速收益 = 挂机上限，所以加速一次 = 6 小时', True),
    ('AFK_PER_NEW', '建议挂机金币每关', D.AFK_PER_V3, '金/分钟', 'afk_quantity_per_stage 2 → 1'),
    ('GEAR_METAL', '装备每级金属', E.GEAR_METAL_PER_LEVEL, '个/级', '升到 L 级消耗金属 = L × 此值（equipment_upgrade_resource_cost_config）'),
    ('G_PITY_LEG', '传说保底', D.GACHA_PITY, '抽', '现有单传说保底能力，当前普通池未配置；10 抽 = 2 次五连 900 彩墨', True),
    ('G_RATE_LEG', '传说角色总概率（建议池）', 0.015, '比例', ''),
]
r = 4
for it in PARAMS:
    if it[1] is None:
        ws.cell(row=r, column=1, value=it[0]).font = F_SUB
        r += 1
        continue
    key, label, val, unit, desc = it[:5]
    put(ws, r, 1, label, align=LEFT)
    c = put(ws, r, 2, val, 'input', PCT if unit == '比例' else (NUM1 if isinstance(val, float) else NUM))
    if len(it) > 5:
        c.fill = FILL_KEY
    put(ws, r, 3, unit)
    put(ws, r, 4, desc, 'note', align=LEFT)
    ws.cell(row=r, column=1).comment = Comment('公式名：' + key, 'balance')
    name(key, "'参数'!$B$%d" % r)
    r += 1

# ===================================================================== 物品对照
ws = sheet('物品对照', [10, 26, 14, 14, 12, 12, 60])
title(ws, '物品与品质对照（稳定键不变，只统一展示名）', SRC)
header(ws, 3, ['物品ID', '稳定键 item_key', '展示名', '类型', '品质编码', '品质展示名', '说明'])
for i, (iid, r0) in enumerate(sorted(D.ITEMS.items())):
    rr = 4 + i
    put(ws, rr, 1, iid)
    put(ws, rr, 2, r0['item_key'], align=LEFT)
    put(ws, rr, 3, r0['name'])
    put(ws, rr, 4, r0['item_type'])
    put(ws, rr, 5, r0['quality'])
    put(ws, rr, 6, B.QUALITY_NAME.get(r0['quality'], ''))
    put(ws, rr, 7, r0['description'], 'note', align=LEFT)
rr = 5 + len(D.ITEMS)
ws.cell(row=rr, column=1, value='品质编码对照（注意 FINE=优秀、EXCELLENT=稀有）').font = F_SUB
header(ws, rr + 1, ['编码', '展示名', '装备品质倍率（已发布）'])
for j, q in enumerate(['COMMON', 'FINE', 'EXCELLENT', 'EPIC', 'LEGENDARY']):
    put(ws, rr + 2 + j, 1, q)
    put(ws, rr + 2 + j, 2, B.QUALITY_NAME[q])
    put(ws, rr + 2 + j, 3, B.FORMAL_RULES['qualityMultipliers'][q], fmt=NUM2)
name('EQ_QMULT', "'物品对照'!$C$%d:$C$%d" % (rr + 2, rr + 6))

# ===================================================================== 建筑
ws = sheet('建筑', [13, 8, 9, 8, 9, 11, 7, 11, 13, 8, 8, 8, 8, 9, 7, 8, 10, 9, 10, 9, 9, 10, 11, 11, 11, 30])
title(ws, '建筑：正式 1~3 级 + 建议 4~5 级 + 建议新建筑采石场', '每小时 = 每周期产出 × 3600 / 周期；满仓分钟 = 存储 / 每周期 × 周期 / 60；每日 = 在线周期数 × 每周期 + 回来次数 × 存储（参数页）。' + SRC)
BH = ['建筑', '建筑ID', '地形', '解锁等级', '前置', '单例组', '等级', '来源', '落地方式', '金币', '木材', '石材', '铁矿', '建造秒', '经验',
      '周期秒', '产出资源', '每周期产出', '每小时产出', '投入资源', '每周期投入', '存储上限', '满仓分钟', '每日产出(典型)', '温泉回本(小时)', '说明']
header(ws, 3, BH)
rr = 4
BROW = {}
for bid in sorted(D.BCFG):
    cfg = D.BCFG[bid]
    lvls = sorted(lv for (b, lv) in D.LEVELS if b == bid)
    first = rr
    for lv in lvls:
        d = D.LEVELS[(bid, lv)]
        src = d['src']
        fill = FILL_NEW if src != '正式' else (FILL_ALT if lv % 2 == 0 else None)
        land = 'CFG' if src == '正式' else ('DEV+CFG' if bid == 2016 else 'CFG')
        put(ws, rr, 1, cfg['name'] if lv == lvls[0] else '', align=LEFT, fill=fill)
        put(ws, rr, 2, bid if lv == lvls[0] else '', fill=fill)
        put(ws, rr, 3, D.TERRAIN_NAME[cfg['need_land']] if lv == lvls[0] else '', fill=fill)
        put(ws, rr, 4, int(cfg['unlock_level']) if lv == lvls[0] else '', fill=fill)
        put(ws, rr, 5, cfg['prerequisite_building_id'] if lv == lvls[0] else '', fill=fill)
        put(ws, rr, 6, cfg['singleton_group_code'] if lv == lvls[0] else '', fill=fill)
        put(ws, rr, 7, lv, fill=fill)
        put(ws, rr, 8, src, fill=fill)
        put(ws, rr, 9, '正式' if src == '正式' else land, fill=FILL_DEV if land.startswith('DEV') else fill)
        for j, v in enumerate(d['cost']):
            put(ws, rr, 10 + j, v, 'calc' if src == '正式' else 'input', NUM, fill=fill)
        put(ws, rr, 14, d['build'], 'calc' if src == '正式' else 'input', NUM, fill=fill)
        put(ws, rr, 15, d['xp'], 'calc' if src == '正式' else 'input', NUM, fill=fill)
        put(ws, rr, 16, d['cycle'], fill=fill)
        put(ws, rr, 17, D.RES_NAME[d['out'][0]], fill=fill)
        put(ws, rr, 18, d['out'][1], 'calc' if src == '正式' else 'input', NUM, fill=fill)
        put(ws, rr, 19, '=R%d*3600/P%d' % (rr, rr), fmt=NUM, fill=fill)
        put(ws, rr, 20, D.RES_NAME[d['inp'][0]] if d['inp'] else '-', fill=fill)
        put(ws, rr, 21, d['inp'][1] if d['inp'] else 0, 'calc' if src == '正式' else 'input', NUM, fill=fill)
        put(ws, rr, 22, d['storage'], 'calc' if src == '正式' else 'input', NUM, fill=fill)
        put(ws, rr, 23, '=V%d/R%d*P%d/60' % (rr, rr, rr), fmt=NUM1, fill=fill)
        put(ws, rr, 24, '=R%d*ONLINE_H*3600/P%d+V%d*SESSIONS' % (rr, rr, rr), fmt=NUM, fill=fill)
        if bid == 2008:
            put(ws, rr, 25, '=SUM(J%d:J%d)/S%d' % (first, rr, rr), fmt=NUM1, fill=fill)
        else:
            put(ws, rr, 25, '-', fill=fill)
        txt = ''
        if bid == 2016 and lv == 1:
            txt = '你要求的山地石材建筑。与砂石场 2014（沙漠，60/周期）区别：山地与矿场、彩墨矿共用地形，产量略低、1 级不耗石材，适合开局。新建筑类型需后端枚举 QUARRY。'
        elif bid == 2014 and lv == 1:
            txt = '正式已有石材来源（沙漠地块放置免费、1 级）。'
        elif bid == 2005 and lv == 1:
            txt = '正式：无投入、产木材（伐木场的进阶）。'
        elif bid in (2007, 2015) and lv == 1:
            txt = '每周期吃 100 铁：会吃光升级用铁，玩家需保留储备（见现状问题）。'
        elif bid == 2011 and lv == 1:
            txt = '满仓 10 个：收入取决于收取次数。'
        elif bid == 2012 and lv == 1:
            txt = '满仓 20 个（30 分钟满）。'
        elif src == '建议·新增等级' and lv == 4:
            txt = '造价 ×1.85、产出与存储 ×1.55、时长 ×2.2；经验 300/400。逐级玩家门槛（10/15 级）为可选开发。'
        put(ws, rr, 26, txt, 'note', align=LEFT, fill=fill)
        BROW[(bid, lv)] = rr
        rr += 1
BLAST = rr - 1
note(ws, BLAST + 2, '说明：正式 1 级农场 60 小麦/周期 = 1,200/小时，但满仓 500 只需 25 分钟。离线收益由满仓上限决定，因此「每日产出」主要取决于回来次数，不是在线时长。')
note(ws, BLAST + 3, '木材、石材、铁矿在正式产能下很快过剩（出售每日各 1,000 个上限），金币才是真正约束；本版不改正式产能，金属增加装备升级用途。')
ws.freeze_panes = 'C4'

# ===================================================================== 地块
ws = sheet('地块', [9, 6, 6, 10, 10, 10, 30])
title(ws, '地块：64 个正式坐标（维持不变）与放置地形成本', '解锁坐标、净化、放置地形、建造建筑是四笔独立成本。' + SRC)
header(ws, 3, ['场景', 'x', 'y', '所需等级', '收费模式', '价格(金)', '说明'])
for i, s0 in enumerate(sorted(D.SLOTS, key=lambda s: (s['scene'], s['lv'], s['x'], s['y']))):
    rr = 4 + i
    put(ws, rr, 1, '家园' if s0['scene'] == 1 else '森林')
    put(ws, rr, 2, s0['x'])
    put(ws, rr, 3, s0['y'])
    put(ws, rr, 4, s0['lv'])
    put(ws, rr, 5, s0['mode'])
    put(ws, rr, 6, s0['price'], fmt=NUM)
    put(ws, rr, 7, '新手引导坐标（必须 1 级免费）' if s0['scene'] == 1 and s0['lv'] == 1 else '', 'note', align=LEFT)
SL = 3 + len(D.SLOTS)
name('SLOT_SCENE', "'地块'!$A$4:$A$%d" % SL)
name('SLOT_LV', "'地块'!$D$4:$D$%d" % SL)
name('SLOT_PRICE', "'地块'!$F$4:$F$%d" % SL)
c0 = 9
ws.cell(row=3, column=c0, value='汇总').font = F_SUB
header(ws, 4, ['场景', '到达等级', '可用格数', '累计金币'], col=c0)
for j, (sc, lv) in enumerate([('家园', 1), ('家园', 5), ('家园', 10), ('家园', 15), ('森林', 20), ('森林', 25), ('森林', 30), ('森林', 35), ('森林', 40)]):
    rr = 5 + j
    put(ws, rr, c0, sc)
    put(ws, rr, c0 + 1, lv)
    put(ws, rr, c0 + 2, '=COUNTIFS(SLOT_SCENE,I%d,SLOT_LV,"<="&J%d)' % (rr, rr))
    put(ws, rr, c0 + 3, '=SUMIFS(SLOT_PRICE,SLOT_SCENE,I%d,SLOT_LV,"<="&J%d)' % (rr, rr), fmt=NUM)
for col, w in zip('IJKL', (9, 10, 10, 12)):
    ws.column_dimensions[col].width = w
ws.cell(row=16, column=c0, value='放置地形成本（land_config 启用项）').font = F_SUB
header(ws, 17, ['地形', 'landId', '金币', '木材', '石材', '铁矿', '放置等级', '允许建筑'], col=c0)
for j, (t, pc) in enumerate(D.PLACE.items()):
    rr = 18 + j
    put(ws, rr, c0, D.TERRAIN_NAME[t])
    put(ws, rr, c0 + 1, pc['land_id'])
    for k in range(4):
        put(ws, rr, c0 + 2 + k, pc['cost'][k], fmt=NUM)
    put(ws, rr, c0 + 6, pc['lv'])
    put(ws, rr, c0 + 7, pc['allow'], 'note', align=LEFT)
for col, w in zip('MNOP', (8, 8, 9, 40)):
    ws.column_dimensions[col].width = w
note(ws, 27, '净化：快照只有「每次净化 1 个净化剂」（land_map_business_policy）；哪些格需要净化在 landSlotUnlockService（未收录），本表按 V60/V79 文档的区块规则估算，需复核。', c0)
note(ws, 28, '本版不改地块收费：家园 8 免费格（4 格 1 级、4 格 5 级）、16 格 10 级 1,000 金、8 格 15 级 1,000 金；森林 8 免费格、24 格 2,000 金。', c0)

# ===================================================================== 玩家等级
ws = sheet('玩家等级', [7, 14, 14, 12, 12, 12, 44])
title(ws, '玩家等级：正式曲线（已发布 1~100 级，只能末尾追加，不能修改）', '累计经验 = 50 × L × (L−1)。到达日为仿真结果。' + SRC)
header(ws, 3, ['等级', '累计经验(正式)', '本级所需', '到达日·男主', '到达日·女主', '到达日·正式规则', '本级解锁'])
reach = {}
for d in TL:
    for lv in range(1, d['level'] + 1):
        reach.setdefault(lv, d['day'])
reach_f = {}
for d in TL_F:
    for lv in range(1, d['level'] + 1):
        reach_f.setdefault(lv, d['day'])
reach_formal = {}
for d in TL_FORMAL:
    for lv in range(1, d['level'] + 1):
        reach_formal.setdefault(lv, d['day'])
UNL = {1: '家园（4 格）；农场、牧场、伐木场、沙漠地块', 2: '矿场、采石场（建议）、渔场、面包坊、烧烤摊、木材加工厂、砂石场', 3: '雪原地块、雪松林场',
       4: '火山地块、温泉、金属加工厂、矿冶窑', 5: '家园 +4 免费格；净化剂工坊；闯关（建议·需开发门槛）', 6: '万能彩墨矿场', 10: '家园 +8 格（1,000 金）；建筑 4 级（建议）',
       15: '家园 +16 格（1,000 金）；建筑 5 级（建议）', 20: '森林场景 8 免费格', 25: '森林 +8 免费格', 30: '森林 +8 格（2,000 金）'}
for lv in range(1, 41):
    rr = 3 + lv
    put(ws, rr, 1, lv)
    put(ws, rr, 2, D.LEVEL_XP[lv], fmt=NUM)
    put(ws, rr, 3, '=IF(A%d=1,0,B%d-B%d)' % (rr, rr, rr - 1), fmt=NUM)
    put(ws, rr, 4, reach.get(lv, '>21'), 'sim')
    put(ws, rr, 5, reach_f.get(lv, '>21'), 'sim')
    put(ws, rr, 6, reach_formal.get(lv, '>7（停滞）'), 'sim')
    put(ws, rr, 7, UNL.get(lv, ''), align=LEFT)
name('LV_XP', "'玩家等级'!$B$4:$B$43")
note(ws, 45, '正式规则（现有任务、建筑只到 3 级）下升级明显放缓：第 3~6 天停在 9 级、第 7 天 12 级，经验只剩升级类任务；v2 靠「建筑 4~5 级 + 建造类任务」补足经验，不改已发布门槛。')

# ===================================================================== 经验来源
ws = sheet('经验来源', [30, 10, 24, 10, 8, 9, 9, 9, 12, 42])
title(ws, '经验与任务奖励（首通不再给经验，改由每日任务提供）', '每日任务、主线任务都用现有任务系统（目标类型 RESOURCE_COLLECT_COUNT / BUILDING_UPGRADE / BUILDING_COMPLETION / SCENE_SLOT_UNLOCK_COUNT），只需配置。')
header(ws, 3, ['任务', '周期', '目标类型', '目标物品', '数量', '经验', '金币', '彩墨', '落地方式', '说明'])
rows_x = []
for code, per, typ, n, xp in D.TASKS_FORMAL:
    rows_x.append((code, per, typ, '-', n, xp, 0, 0, '正式', ''))
for code, nm, typ, item, cnt, xp, gold in D.DAILY_TASKS_V3:
    rows_x.append((nm + '（' + code + '）', 'DAILY', typ, D.RES_NAME.get(item, '-') if item else '-', cnt, xp, gold, 0, 'CFG',
                   '收获次数按「产出该物品的不同建筑 × 收取次数」累计' if typ == 'RESOURCE_COLLECT_COUNT' else ''))
for code, nm, typ, n, xp, gold, dia in D.MAIN_QUESTS_V3:
    rows_x.append((nm + '（' + code + '）', 'LIFETIME', typ, '-', n, xp, gold, dia, 'CFG', '主线 = 永久成就链，固定奖励（player_task_reward_config）'))
rows_x.append(('建筑升级经验（正式 2 级 100、3 级 200）', '每次', 'UPGRADE', '-', 1, 100, 0, 0, '正式', '初次建造不发经验'))
rows_x.append(('建筑升级经验（建议 4 级 300、5 级 400）', '每次', 'UPGRADE', '-', 1, 300, 0, 0, 'CFG', '新增等级行 experience_reward'))
rows_x.append(('关卡首通经验', '-', '-', '-', 0, 0, 0, 0, '取消', '按需求改为每日任务给经验，不需开发'))
for i, x in enumerate(rows_x):
    rr = 4 + i
    fill = FILL_NEW if x[8] == 'CFG' else None
    for j, v in enumerate(x):
        put(ws, rr, 1 + j, v, 'input' if j in (5, 6, 7) and x[8] == 'CFG' else 'calc', NUM if j in (4, 5, 6, 7) else None, align=LEFT if j in (0, 9) else CENTER, fill=fill)
last_x = 3 + len(rows_x)
rr = last_x + 2
ws.cell(row=rr, column=1, value='经验池估算（公式）').font = F_SUB
header(ws, rr + 1, ['项目', '数值', '说明'])
calc = [('每日任务经验合计（正式+建议）', '=SUMIFS(F4:F%d,B4:B%d,"DAILY")' % (last_x, last_x), '全部完成时'),
        ('每日任务金币合计（建议）', '=SUMIFS(G4:G%d,B4:B%d,"DAILY")' % (last_x, last_x), ''),
        ('每周任务经验（正式）', '=SUMIFS(F4:F%d,B4:B%d,"WEEKLY")' % (last_x, last_x), ''),
        ('主线任务经验合计', '=SUMIFS(F4:F%d,B4:B%d,"LIFETIME")' % (last_x, last_x), '一次性'),
        ('主线任务金币合计', '=SUMIFS(G4:G%d,B4:B%d,"LIFETIME")' % (last_x, last_x), '一次性'),
        ('主线任务彩墨合计', '=SUMIFS(H4:H%d,B4:B%d,"LIFETIME")' % (last_x, last_x), '一次性'),
        ('20 级所需（正式）', '=INDEX(LV_XP,20)', '')]
for j, (a, f, n_) in enumerate(calc):
    put(ws, rr + 2 + j, 1, a, align=LEFT)
    put(ws, rr + 2 + j, 2, f, fmt=NUM)
    put(ws, rr + 2 + j, 3, n_, 'note', align=LEFT)
ws.column_dimensions['C'].width = 24

# ===================================================================== 奖励与彩墨
ws = sheet('奖励与彩墨', [8, 14, 12, 12, 12, 12, 12, 12, 12, 12, 46])
title(ws, '开服邮件、新手签到、主线奖励与「第 5 关前抽出一名角色」校验', '传说角色保底 10 抽（2 次五连 = 900 彩墨）。保底为现有能力（card_draw_pity_rule，目标 LEGENDARY），奖池中只有角色标为传说品质。')
ws['A3'] = '开服邮件（管理端奖励邮件活动；开服后注册的新玩家改由新手签到第 1 天补发）'
ws['A3'].font = F_SUB
header(ws, 4, ['奖励', '数量'])
for j, (k, v) in enumerate(D.LAUNCH_MAIL_V3.items()):
    put(ws, 5 + j, 1, D.RES_NAME.get(k, k))
    put(ws, 5 + j, 2, v, 'input', NUM, fill=FILL_NEW)
r0 = 6 + len(D.LAUNCH_MAIL_V3)
ws.cell(row=r0, column=1, value='新手签到 7 天（sign_in_plan 新手计划，奖励可为物品/装备）').font = F_SUB
header(ws, r0 + 1, ['第几天', '万能彩墨', '金币', '木材', '石材', '面包', '装备'])
for j, dday in enumerate(range(1, 8)):
    g = D.SIGNIN_V3[dday]
    rr = r0 + 2 + j
    put(ws, rr, 1, dday)
    for k, key in enumerate(('diamond', 'gold', 'wood', 'stone', 'bread')):
        put(ws, rr, 2 + k, g.get(key, 0), 'input', NUM, fill=FILL_NEW)
    put(ws, rr, 7, B.EQUIP[g['equipment']]['name'] if 'equipment' in g else '-', fill=FILL_NEW)
rs = r0 + 9
put(ws, rs, 1, '合计', 'bold')
for k in range(5):
    col = get_column_letter(2 + k)
    put(ws, rs, 2 + k, '=SUM(%s%d:%s%d)' % (col, r0 + 2, col, r0 + 8), fmt=NUM)
r1 = rs + 2
ws.cell(row=r1, column=1, value='逐日彩墨与抽卡（仿真，男主开局）').font = F_SUB
header(ws, r1 + 1, ['天', '当天一次性彩墨', '其中签到/邮件/主线/首通', '当天抽数', '累计抽数', '期末彩墨', '保底得角色', '当天通关', '是否已过第5关', '', '说明'])
first_pity = None
for i, d in enumerate(TL[:10]):
    rr = r1 + 2 + i
    put(ws, rr, 1, d['day'])
    put(ws, rr, 2, d['once_dia'], 'sim', NUM)
    put(ws, rr, 3, '开局100' if d['day'] == 1 else '', 'note')
    put(ws, rr, 4, d['drew'], 'sim')
    put(ws, rr, 5, d['draws'], 'sim')
    put(ws, rr, 6, d['res']['diamond'], 'sim', NUM)
    got = [B.NPCS[n]['name'] for dd, dr, n in d['gacha_npcs'] if dd == d['day']]
    put(ws, rr, 7, '、'.join(got) or '-', 'sim')
    if got and first_pity is None:
        first_pity = d['day']
    put(ws, rr, 8, (('%d~%d' % (d['cleared'][0][0], d['cleared'][-1][0])) if d['cleared'] else '-'), 'sim')
    put(ws, rr, 9, '是' if d['stage'] >= 5 else '否', 'sim')
rv = r1 + 13
s5 = CLEAR_DAY.get(5)
ok = first_pity is not None and s5 is not None and first_pity <= s5
put(ws, rv, 1, '校验', 'bold')
put(ws, rv, 2, '首个保底角色：第%s天；第 5 关首通：第%s天（同一天时抽卡在挑战之前）→ %s' % (first_pity, s5, '满足' if ok else '不满足'), 'bold', align=LEFT,
    fill=FILL_NEW if ok else FILL_WARN)
ws.merge_cells(start_row=rv, start_column=2, end_row=rv, end_column=11)
note(ws, rv + 1, '第 1~2 天彩墨：开局 100 + 开服邮件 300 + 签到 100/150 + 主线 50~150 ≈ 900，正好凑满 2 次五连触发 10 抽保底。随机出货只会更早，不会更晚。')
note(ws, rv + 2, '保底只放传说「角色」：奖池中金币/彩墨等资源的品质快照不能标为 LEGENDARY，否则保底可能给资源。传说候选：漫画家、绮萝、沧祈（男号可借此获得治疗）。')

# ===================================================================== 功能解锁
ws = sheet('功能解锁', [6, 24, 26, 18, 12, 50])
title(ws, '功能解锁顺序', '「服务端条件」是建议的权威门槛（需开发统一校验）；「仿真到达」为典型男主账号的实际到达日。')
header(ws, 3, ['顺序', '功能', '服务端条件（建议）', '现状', '仿真到达', '设计说明'])
lv_day = lambda lv: reach.get(lv, '-')
st_day = lambda s: CLEAR_DAY.get(s, '-')
UNLOCK = [
    ('家园、农场、伐木场、牧场', '玩家 1 级', '正式', lv_day(1), '新手引导坐标 4 格免费'),
    ('矿场、采石场、面包坊、烧烤摊、渔场', '玩家 2 级', '正式（采石场为建议）', lv_day(2), '面包坊尽早建：开局 24 小时工作时间用完后要靠面包续费'),
    ('召唤', '开局即可', '正式', '1', '开局 100 + 开服邮件 + 签到 + 主线彩墨，第 2 天前凑满 10 抽触发传说角色保底（见奖励与彩墨页）'),
    ('火山：温泉、金属加工厂', '玩家 4 级', '正式', lv_day(4), '温泉是闯关前唯一的稳定金币来源'),
    ('闯关 / 编队 / 挂机', '玩家 5 级', '需开发（现无门槛）', lv_day(5), '需求：闯关稍后开放。第 1 天新手会话内可到达'),
    ('装备 + 基础强化', '首通第 3 关（送新手短剑）', '需开发门槛；首通奖励为 CFG', st_day(3), '需求：闯关两三关后开放装备；强化与装备同时开放，避免关卡依赖未开放能力'),
    ('上阵第 4 人', '首通第 6 关', '需开发（现为 3 人起、最多 6）', st_day(6), '角色来自召唤保底，不再用任务赠送'),
    ('彩墨矿场', '玩家 6 级', '正式', lv_day(6), ''),
    ('建筑 4 级', '玩家 10 级', '等级行 CFG；逐级门槛可选开发', lv_day(10), ''),
    ('角色突破（20 级）', '角色 19→20 级', '正式（碎片数建议统一）', '-', '男主沧祈正式需 20 碎片，来源不足会卡在 19 级'),
    ('上阵第 5 人', '首通第 15 关', '需开发', st_day(15), '需要先有第 5 名可获取角色'),
    ('建筑 5 级', '玩家 15 级', '等级行 CFG；逐级门槛可选开发', lv_day(15), ''),
    ('森林场景', '玩家 20 级', '正式', lv_day(20), ''),
    ('对战（PVP）', '-', '预留未开放', '-', '不计入任何奖励'),
]
for i, u in enumerate(UNLOCK):
    rr = 4 + i
    fill = FILL_DEV if '需开发' in u[2] else FILL_NEW if '建议' in u[2] else None
    put(ws, rr, 1, i + 1)
    put(ws, rr, 2, u[0], align=LEFT)
    put(ws, rr, 3, u[1], align=LEFT)
    put(ws, rr, 4, u[2], fill=fill)
    put(ws, rr, 5, u[3] if u[3] == '-' else ('第%s天' % u[3]), 'sim')
    put(ws, rr, 6, u[4], 'note', align=LEFT)
note(ws, 22, '新手主线（沿用现有可信事实状态机扩展）：选性别 → 领开服邮件/签到 → 家园 → 放草原 → 建农场 → 建伐木场/牧场 → 召唤（五连）→ 建面包坊 → 升到 5 级 → 闯关首战 → 第 3 关后穿装备并强化 → 结束。已满足条件的步骤自动跳过。')

# ===================================================================== 角色
ws = sheet('角色', [9, 10, 9, 8, 10, 11, 8, 8, 8, 8, 8, 8, 8, 8, 8, 8, 40])
title(ws, '角色：正式 7 名角色、第 5 版技能、成长与突破（建议：所有角色每级防御 × 0.5）', '防御压低后同级对战不再大量出现保底 1 伤害；生命、攻击、速度不变（NPC 成长配置 CFG）。' + SRC)
header(ws, 3, ['NPC ID', '名称', '品质', '可获取', '属性', '生产加成', '1级生命', '1级攻击', '1级防御(建议)', '1级速度', '20级生命', '20级攻击', '20级防御(正式)', '20级防御(建议)', '60级攻击', '首选位置', '技能（第 5 版）'])
SKN = {r['id']: r for r in B.rows('idle_adventure_skill_config') if r['mode_config_id'] == '5'}
NSK = {}
for r in B.rows('idle_adventure_npc_skill_config'):
    if r['mode_config_id'] == '5':
        NSK.setdefault(int(r['npc_id']), []).append((int(r['slot_index']), SKN[r['skill_id']]))
for i, (nid, r0) in enumerate(sorted(B.NPCS.items())):
    rr = 4 + i
    st = lambda lv, k: B.NPC_STATS[(nid, lv)][k]
    put(ws, rr, 1, nid)
    put(ws, rr, 2, r0['name'])
    put(ws, rr, 3, B.QUALITY_NAME[r0['quality']])
    put(ws, rr, 4, '是' if r0['obtainable'] == '1' else '否', fill=FILL_WARN if r0['obtainable'] != '1' else None)
    put(ws, rr, 5, r0['combat_attribute'])
    put(ws, rr, 6, float(r0['produce_bonus_rate']), fmt=PCT)
    v3 = lambda lv, k: D.NPC_STATS_V3[(nid, lv)][k]
    for j, (lv, k, src) in enumerate([(1, 0, 'f'), (1, 1, 'f'), (1, 2, 'n'), (1, 3, 'f'), (20, 0, 'f'), (20, 1, 'f'), (20, 2, 'f'), (20, 2, 'n'), (60, 1, 'f')]):
        val = st(lv, k) if src == 'f' else v3(lv, k)
        put(ws, rr, 7 + j, val, fmt=NUM, fill=FILL_NEW if src == 'n' else (FILL_WARN if (k == 3 and val >= 100) else None))
    pos = {3002: '前排输出', 3003: '前排输出', 3001: '前排单体', 400000: '后排治疗'}.get(nid, '未就绪')
    put(ws, rr, 16, pos)
    sk = '；'.join('%s(%s %s 冷却%s%s)' % (s['display_name'], s['effect_type'], s['target_mode'], s['cooldown_rounds'],
                                       (' ×%s' % s['damage_multiplier']) if s['effect_type'] == 'DAMAGE' else (' 治疗%s' % s['heal_multiplier'] if s['effect_type'] == 'HEAL' else ''))
                  for _, s in sorted(NSK.get(nid, [])))
    put(ws, rr, 17, sk, 'note', align=LEFT)
    ws.row_dimensions[rr].height = 30
note(ws, 12, '400001 砚衡、400002 铃珂、400003 朔影：属性为占位（速度 100 起，每级 +1，远超其他角色的 10~14），且不可获取、部分无美术，开放前必须重配。')
note(ws, 13, '初始角色：男 3002 沧祈、女 400000 绮萝（player_gender_starter_policy）。绮萝两个技能都是治疗，伤害来自普攻。')
ws.cell(row=15, column=1, value='突破碎片（target_level = 20 表示 19→20 级时消耗）').font = F_SUB
header(ws, 16, ['NPC ID', '名称', '碎片物品', '20级(正式)', '40级', '60级', '80级', '100级', '20级(建议)', '40级', '60级', '80级', '100级', '落地'])
for i, nid in enumerate(sorted(B.NPCS)):
    rr = 17 + i
    put(ws, rr, 1, nid)
    put(ws, rr, 2, B.NPCS[nid]['name'])
    put(ws, rr, 3, B.NPCS[nid]['fragment_item_id'])
    for j, tl in enumerate((20, 40, 60, 80, 100)):
        put(ws, rr, 4 + j, D.BREAK_FORMAL.get((nid, tl), '-'), fmt=NUM)
        put(ws, rr, 9 + j, D.BREAK_NEW[tl], 'input', NUM, fill=FILL_NEW)
    put(ws, rr, 14, 'CFG')
note(ws, 25, '正式碎片两套口径：漫画家/沧祈/岑岳 20/40/80/120/200，绮萝等 1/2/3/4/5。男主沧祈 20 级突破需 20 碎片，来源只有重复获得（1% 概率）→ 实际卡在 19 级。建议统一 5/10/20/30/50，并由首领/卡点首通发碎片（见闯关页）。')
ws.cell(row=27, column=1, value='升级金币（正式曲线 NPC_COMMON_V1，升到目标等级）').font = F_SUB
header(ws, 28, ['目标等级', '本级金币', '累计金币', '装备曲线本级', '装备累计(单件)'])
for j, lv in enumerate(range(2, 101)):
    rr = 29 + j
    put(ws, rr, 1, lv)
    put(ws, rr, 2, D.npc_gold(lv), fmt=NUM)
    put(ws, rr, 3, '=SUM($B$29:B%d)' % rr, fmt=NUM)
    put(ws, rr, 4, D.eq_gold(lv), fmt=NUM)
    put(ws, rr, 5, '=SUM($D$29:D%d)' % rr, fmt=NUM)
ws.freeze_panes = 'C4'

# ===================================================================== 装备
ws = sheet('装备', [10, 18, 10, 10, 9, 9, 9, 9, 9, 9, 9, 9, 40])
title(ws, '装备：部位特色化（建议）与已发布规则对照', '单件属性 = 四舍五入((基础 + 每级 × (等级−1)) × 品质倍率)。用管理端「装备属性规则 + 生成器」重新生成 25 件 × 100 级成长即可，不改代码。')
header(ws, 3, ['部位', '属性', '正式基础', '正式每级', '建议基础', '建议每级', '20级(普通)', '50级(普通)', '50级(传说)', '定位'])
POS = {'WEAPON': '主攻击', 'GLOVES': '副攻击 + 少量速度', 'HELMET': '生命 + 少量防御', 'ARMOR': '主生命', 'BOOTS': '主速度 + 少量生命'}
KEYMAP = {'health': 'healthBonus', 'attack': 'attackBonus', 'defense': 'defenseBonus', 'speed': 'speedBonus'}
LAB = {'health': '生命', 'attack': '攻击', 'defense': '防御', 'speed': '速度'}
rr = 4
for slot in ('WEAPON', 'GLOVES', 'HELMET', 'ARMOR', 'BOOTS'):
    attrs = [a for a in ('attack', 'health', 'defense', 'speed')
             if a in D.GEAR_RULES_V3[slot] or B.FORMAL_RULES['slots'][slot][KEYMAP[a]]['base'] or B.FORMAL_RULES['slots'][slot][KEYMAP[a]]['perLevel']]
    for k, a in enumerate(attrs):
        fr = B.FORMAL_RULES['slots'][slot][KEYMAP[a]]
        nb, npl = D.GEAR_RULES_V3[slot].get(a, (0, 0))
        put(ws, rr, 1, D.SLOT_NAME[slot] if k == 0 else '')
        put(ws, rr, 2, LAB[a])
        put(ws, rr, 3, fr['base'])
        put(ws, rr, 4, fr['perLevel'])
        put(ws, rr, 5, nb, 'input', fill=FILL_NEW)
        put(ws, rr, 6, npl, 'input', fill=FILL_NEW)
        put(ws, rr, 7, '=ROUND((E%d+F%d*19)*1,0)' % (rr, rr), fmt=NUM)
        put(ws, rr, 8, '=ROUND((E%d+F%d*49)*1,0)' % (rr, rr), fmt=NUM)
        put(ws, rr, 9, '=ROUND((E%d+F%d*49)*INDEX(EQ_QMULT,5),0)' % (rr, rr), fmt=NUM)
        put(ws, rr, 10, POS[slot] if k == 0 else '', align=LEFT)
        rr += 1
note(ws, rr, '防御只放在头盔/护甲且数值很低：装备不再大量堆防御，配合角色防御 × 0.5，避免保底 1 伤害。鞋子是唯一的主速度部位（50 级传说约 +8 速度，角色基础速度 10~16），速度决定出手先后。')
rr += 2
ws.cell(row=rr, column=1, value='25 件装备（建议规则下的属性）与关卡首通掉落').font = F_SUB
header(ws, rr + 1, ['装备ID', '名称', '部位', '品质', '1级攻击', '1级生命', '1级防御', '1级速度', '20级攻击', '20级生命', '20级速度', '首通掉落', '说明'])
drop_of = {}
for st, ids in E.GEAR_DROPS.items():
    for eid in ids:
        drop_of.setdefault(eid, []).append(st)
for k, (eid, _sd) in enumerate(D.SIGNIN_V3.items()):
    pass
sign_eq = {g['equipment']: d for d, g in D.SIGNIN_V3.items() if 'equipment' in g}
r1 = rr + 2
for i, (eid, e) in enumerate(sorted(B.EQUIP.items())):
    r2 = r1 + i
    s1, s20 = D.EQ_STATS_V3[(eid, 1)], D.EQ_STATS_V3[(eid, 20)]
    put(ws, r2, 1, eid)
    put(ws, r2, 2, e['name'], align=LEFT, fill=FILL_WARN if e['name'].startswith('测试') else None)
    put(ws, r2, 3, D.SLOT_NAME[e['equipment_type']])
    put(ws, r2, 4, B.QUALITY_NAME[e['quality']])
    for j, v in enumerate((s1[1], s1[0], s1[2], s1[3], s20[1], s20[0], s20[3])):
        put(ws, r2, 5 + j, v, fmt=NUM)
    src = ['第%d关' % s for s in drop_of.get(eid, [])] + (['签到第%d天' % sign_eq[eid]] if eid in sign_eq else [])
    put(ws, r2, 12, '、'.join(src) or '-', fill=FILL_NEW if src else None)
    put(ws, r2, 13, '名称为测试占位，上线前改名/补美术' if e['name'].startswith('测试') else '', 'note', align=LEFT)
r3 = r1 + len(B.EQUIP) + 1
note(ws, r3, '突破（正式）：20/40/60/80/100 级各需 1/2/3/4/5 件同名装备。同名件来源只有召唤池（短剑/头盔/护甲）与金币商店，仿真中装备停在 19 级 → 需决策：增加同名件来源或降低 20 级突破消耗。')
note(ws, r3 + 1, '建议 CFG：装备升级每级消耗金属 = 目标等级 × 4（equipment_upgrade_resource_cost_config）；当前该表只有 4 条测试行。')

# ===================================================================== 闯关
ws = sheet('闯关', [6, 7, 13, 6, 7, 9, 9, 9, 9, 9, 9, 8, 8, 9, 9, 9, 9, 9, 9, 9, 40])
title(ws, '闯关：正式 5 关（对照）+ 建议 30 关（战斗仿真校准）', '敌人属性 = 参考角色（沧祈正式成长）在「强度等级」时的属性 × 模板比例 × 倍率；防御不随倍率放大，避免压到保底 1 伤害。')
ws.cell(row=3, column=1, value='正式第 5 版（ACTIVE）现有 5 关').font = F_SUB
header(ws, 4, ['关卡', '槽位', '敌人ID', '等级', '生命', '攻击', '防御', '速度', '每次奖励'])
rr = 5
for st in range(1, 6):
    rew = '、'.join('%s×%d' % (D.RES_NAME[D.KEY[i]], q) for i, q, sc in B.STAGE_REWARDS[st])
    for k, e in enumerate(B.STAGE_ENEMIES[st]):
        put(ws, rr, 1, st if k == 0 else '')
        for j, v in enumerate(e):
            put(ws, rr, 2 + j, v)
        put(ws, rr, 9, rew if k == 0 else '', align=LEFT)
        rr += 1
note(ws, rr, '正式 5 关都很简单：男主单人 9 级、两人 5 级即可通过第 5 关；女主绮萝单人可过但要 200+ 回合（伤害只靠普攻）。每关 1 体力，奖励均为 EVERY_CLEAR（第 5 关每次 500 金 + 2 彩墨，可刷）。')
rr += 2
ws.cell(row=rr, column=1, value='建议 30 关（新模式版本配置，旧 5 关数据保留历史版本）').font = F_SUB
header(ws, rr + 1, ['关卡', '类型', '名称', '目标日', '仿真通关日', '女主通关日', '回合数', '强度等级', '倍率', '敌人数', '总生命', '平均攻击', '平均防御', '每次金币', '首通额外金币', '首通彩墨', '首通碎片(各)', '首通装备', '体力', '挂机金币/分', '编队（槽位:敌人ID[精英]）'])
import calibrate_stages as CS
NAMES = {1: ['林地入口', '林地深处', '苔藓小径', '史莱姆巢穴', '藤蔓迷宫', '古树空地', '迷雾林', '猎人营地', '林地边缘', '岩石守卫'],
         2: ['烈焰边境', '灼热营地', '熔岩裂谷', '火焰哨塔', '焦土平原', '炎息峡谷', '掠夺者营', '火山脚下', '熔炉入口', '熔炉统领'],
         3: ['岩石要塞', '碎石阶梯', '守卫长廊', '铁壁城门', '岩心矿道', '石像大厅', '王座之前', '要塞深处', '岩心祭坛', '岩石之王']}
r0 = rr + 2
for st in range(1, 31):
    r2 = r0 + st - 1
    kind = E.stage_kind(st)
    T, k = CAL['params'][str(st)]
    en = TABLE[st]
    g, xp, dia = E.FIRST_CLEAR(st)
    fill = FILL_WARN if kind == '首领' else FILL_KEY if kind == '卡点' else None
    put(ws, r2, 1, st, fill=fill)
    put(ws, r2, 2, kind, fill=fill)
    put(ws, r2, 3, NAMES[(st - 1) // 10 + 1][(st - 1) % 10], fill=fill)
    put(ws, r2, 4, CS.TARGET_DAY[st], 'input', fill=fill)
    put(ws, r2, 5, CLEAR_DAY.get(st, '-'), 'sim', fill=fill)
    put(ws, r2, 6, CLEAR_DAY_F.get(st, '-'), 'sim', fill=fill)
    put(ws, r2, 7, CLEAR_ROUNDS.get(st, '-'), 'sim', fill=fill)
    put(ws, r2, 8, round(T, 1), 'sim', NUM1, fill=fill)
    put(ws, r2, 9, round(k, 3), 'sim', '0.000', fill=fill)
    put(ws, r2, 10, len(en), fill=fill)
    put(ws, r2, 11, sum(e[3] for e in en), fmt=NUM, fill=fill)
    put(ws, r2, 12, round(sum(e[4] for e in en) / len(en)), fmt=NUM, fill=fill)
    put(ws, r2, 13, round(sum(e[5] for e in en) / len(en)), fmt=NUM, fill=fill)
    put(ws, r2, 14, '=20+4*A%d' % r2, fmt=NUM, fill=fill)
    put(ws, r2, 15, g, 'input', NUM, fill=fill)
    put(ws, r2, 16, dia, 'input', NUM, fill=fill)
    put(ws, r2, 17, E.FRAG_DROPS.get(st, 0), 'input', NUM, fill=fill)
    put(ws, r2, 18, '、'.join(B.EQUIP[x]['name'] for x in E.GEAR_DROPS.get(st, [])) or '-', align=LEFT, fill=fill)
    put(ws, r2, 19, '=ST_STAM_NEW', 'link', fill=fill)
    put(ws, r2, 20, '=AFK_BASE+AFK_PER*A%d' % r2, fmt=NUM, fill=fill)
    lay = ' '.join('%d:%d%s' % (e[0], e[1], '[精英]' if (e[3] > 2 * min(x[3] for x in en) and E.stage_kind(st) == '首领') else '') for e in en)
    put(ws, r2, 21, lay, 'note', align=LEFT, fill=fill)
rl = r0 + 29
name('ST_NO', "'闯关'!$A$%d:$A$%d" % (r0, rl))
name('ST_FGOLD', "'闯关'!$O$%d:$O$%d" % (r0, rl))
name('ST_FDIA', "'闯关'!$P$%d:$P$%d" % (r0, rl))
put(ws, rl + 1, 3, '合计', 'bold')
put(ws, rl + 1, 15, '=SUM(O%d:O%d)' % (r0, rl), fmt=NUM)
put(ws, rl + 1, 16, '=SUM(P%d:P%d)' % (r0, rl), fmt=NUM)
note(ws, rl + 3, '敌人逐槽位属性见下表。敌人 ID 复用现有 16114 森林史莱姆（强力一击）、16113 烈焰掠夺者（粉碎打击）、16115 岩石守卫（战意集中）；首领为精英岩石守卫（生命 ×2.4、攻击 ×1.25）。')
note(ws, rl + 4, '奖励配置：每次 = EVERY_CLEAR，首通额外 = FIRST_CLEAR（首次实得两者之和）。首通不给经验（改由每日任务提供）。卡点/首领倍率取当天刚好能过的 99%，普通关取 85%；敌人防御按角色防御 × 0.5 后的成长计算。')
note(ws, rl + 5, '战斗回合上限：普通关 12、卡点/首领 25（每回合 0.75 秒）。第 30 关后挂机按最高关线性增长，第 4 章起建议改为分段增长。')
rr = rl + 7
ws.cell(row=rr, column=1, value='30 关敌人明细').font = F_SUB
header(ws, rr + 1, ['关卡', '槽位', '敌人ID', '名称', '等级', '生命', '攻击', '防御', '速度', '技能'])
r2 = rr + 2
for st in range(1, 31):
    for k, e in enumerate(TABLE[st]):
        put(ws, r2, 1, st if k == 0 else '')
        put(ws, r2, 2, e[0])
        put(ws, r2, 3, e[1])
        put(ws, r2, 4, S.TEMPLATES[e[1]]['name'])
        for j, v in enumerate(e[2:]):
            put(ws, r2, 5 + j, v, fmt=NUM)
        put(ws, r2, 10, '、'.join(E.ENEMY_SKILLS[e[1]] if hasattr(E, 'ENEMY_SKILLS') else []), 'note')
        r2 += 1
ws.freeze_panes = 'D%d' % (r0)

# ===================================================================== 体力与挂机
ws = sheet('体力与挂机', [38, 14, 14, 62])
title(ws, '体力与挂机：正式 vs 建议（全部为模式与关卡配置，不改代码）', '正式：进关就扣本关体力，胜负都不退；继续/重试再扣。挂机加速消耗体力，直接发「挂机上限时长」的挂机收益。')
header(ws, 3, ['项目', '正式', '建议', '说明'])
rows_s = [
    ('每日自然体力', '=86400/STAM_REC_S', '=86400/STAM_REC_S', '不溢出时；上限 100，回满 8 小时 20 分'),
    ('每关体力', 1, '=ST_STAM_NEW', 'idle_adventure_stage_config.stamina_cost'),
    ('每日最多挑战次数（全部体力）', '=INT(B4/B5)', '=INT(C4/C5)', '需求：每日最多 20 次'),
    ('挂机加速体力', '=AFK_ACC_COST', '=AFK_ACC_NEW', 'afk_acceleration_stamina_cost'),
    ('每日最多加速次数（全部体力）', '=INT(B4/B7)', '=INT(C4/C7)', '需求：一天全部体力只能加速 7~8 次'),
    ('挂机上限 / 一次加速收益时长', '=AFK_CAP_H', '=AFK_CAP_H_NEW', '加速收益固定等于挂机上限（改成独立时长需开发，本版不改）'),
    ('挂机金币/分（第 10 关）', '=AFK_BASE+AFK_PER*10', '=AFK_BASE+AFK_PER_NEW*10', ''),
    ('一次加速收益（第 10 关）', '=B10*60*B9', '=C10*60*C9', ''),
    ('每日加速金币上限（第 10 关）', '=B8*B11', '=C8*C11', '全部体力都用来加速时'),
    ('每日自然挂机金币（第 10 关，计 20 小时）', '=B10*60*AFK_H', '=C10*60*AFK_H', '对照'),
    ('加速上限 / 自然挂机', '=B12/B13', '=C12/C13', '正式约 200 倍；建议约 2.4 倍'),
    ('第 5 关重复刷（每次奖励金币）', 500, '=20+4*5', '正式 500 金 + 2 彩墨/次（EVERY_CLEAR）'),
    ('每日刷第 5 关金币上限', '=B15*B6', '=C15*C6', ''),
    ('每日刷第 5 关彩墨上限', '=2*B6', 0, '建议彩墨只放首通'),
]
for i, (a, b, c, n_) in enumerate(rows_s):
    rr = 4 + i
    put(ws, rr, 1, a, align=LEFT)
    put(ws, rr, 2, b, fmt=NUM2 if i == 10 else NUM, fill=FILL_WARN if i in (8, 10, 12, 13) else None)
    put(ws, rr, 3, c, fmt=NUM2 if i == 10 else NUM, fill=FILL_NEW)
    put(ws, rr, 4, n_, 'note', align=LEFT)
note(ws, 19, '体力在挑战与加速之间共用：仿真中玩家先打关卡（每天 0~5 次），剩余体力全部加速，所以加速是中后期最大的金币来源（逐日账本「挂机+加速」列）。')
note(ws, 20, '不改代码的前提下，加速收益只能通过「挂机上限时长」与「每关挂机增量」控制；若希望加速只给 2 小时而自然挂机仍可攒 12 小时，需要开发独立的加速时长字段。')

# ===================================================================== 召唤
ws = sheet('召唤', [12, 22, 12, 12, 12, 12, 40])
title(ws, '召唤：正式普通池第 5 版与建议', '概率 = 权重 / 总权重。含保底均值 = (1 − (1 − p)^N) / p（固定概率、硬保底、出货清零的单计数模型）。')
header(ws, 3, ['槽位', '奖励', '类型', '数量', '权重', '概率', '说明'])
pool = [r for r in B.rows('card_draw_reward_config') if r['pool_id'] == '5']
for i, r0 in enumerate(pool):
    rr = 4 + i
    nm = r0['reward_name_snapshot']
    if r0['reward_type'] == 'NPC':
        nm = B.NPCS[int(r0['npc_id'])]['name'] + '（快照名 %s）' % r0['reward_name_snapshot']
    put(ws, rr, 1, int(r0['slot_no']))
    put(ws, rr, 2, nm, align=LEFT)
    put(ws, rr, 3, r0['reward_type'])
    put(ws, rr, 4, int(r0['reward_amount']), fmt=NUM)
    put(ws, rr, 5, int(r0['weight']), fmt=NUM)
    put(ws, rr, 6, '=E%d/SUM($E$4:$E$%d)' % (rr, 3 + len(pool)), fmt='0.00%')
    put(ws, rr, 7, '奖池快照仍用旧名「%s」，请更新' % r0['reward_name_snapshot'] if r0['reward_type'] == 'NPC' or 'field' in r0['reward_key'] else '', 'note', align=LEFT)
rr = 5 + len(pool)
ws.cell(row=rr, column=1, value='保底与期望（公式）').font = F_SUB
header(ws, rr + 1, ['项目', '数值', '说明'])
pr = [('正式：抽到任一角色概率', '=SUMIF(C4:C%d,"NPC",F4:F%d)' % (3 + len(pool), 3 + len(pool)), '仅漫画家、沧祈两名'),
      ('正式：抽到 1 名角色的平均抽数', '=1/B%d' % (rr + 2), '无保底'),
      ('建议：传说角色总概率', '=G_RATE_LEG', ''),
      ('建议：传说保底抽数', '=G_PITY_LEG', '现有能力，配置即可；10 抽必得传说角色'),
      ('含保底的传说平均抽数', '=(1-(1-B%d)^B%d)/B%d' % (rr + 4, rr + 5, rr + 4), '基础概率 + 10 抽保底'),
      ('含保底平均所需彩墨（单抽）', '=B%d*G_SINGLE' % (rr + 6), ''),
      ('五连折合单价', '=G_FIVE/5', '正式 90 彩墨/抽')]
for j, (a, f, n_) in enumerate(pr):
    put(ws, rr + 2 + j, 1, a, align=LEFT)
    put(ws, rr + 2 + j, 2, f, fmt=NUM2 if j in (1, 4, 6) else ('0.00%' if j in (0, 2) else NUM))
    put(ws, rr + 2 + j, 3, n_, 'note', align=LEFT)
ws.column_dimensions['A'].width = 30
r4 = rr + 10
ws.cell(row=r4, column=1, value='建议普通池第 6 版（CFG，权重）').font = F_SUB
header(ws, r4 + 1, ['槽位', '奖励', '类型', '数量', '权重', '概率', '说明'])
NEWPOOL = [('金币', 'ITEM', 800, 2400, ''), ('木材', 'ITEM', 500, 1200, ''), ('石材', 'ITEM', 400, 1000, ''), ('铁矿', 'ITEM', 200, 900, ''),
           ('万能彩墨', 'ITEM', 30, 500, ''), ('新手短剑', 'EQUIPMENT', 1, 700, '同名件用于装备突破'), ('新手头盔', 'EQUIPMENT', 1, 700, ''),
           ('新手护甲', 'EQUIPMENT', 1, 700, ''), ('沧祈碎片', 'ITEM', 2, 450, '男主突破'), ('绮萝碎片', 'ITEM', 2, 450, '女主突破 / 男号攒合成'),
           ('岑岳碎片', 'ITEM', 2, 450, ''), ('漫画家碎片', 'ITEM', 2, 400, ''), ('岑岳（史诗）', 'NPC', 1, 100, ''),
           ('漫画家（传说）', 'NPC', 1, 50, ''), ('沧祈（传说）', 'NPC', 1, 50, ''), ('绮萝（传说）', 'NPC', 1, 50, '让男号也能获得治疗')]
for i, x in enumerate(NEWPOOL):
    r5 = r4 + 2 + i
    put(ws, r5, 1, i + 1, fill=FILL_NEW)
    put(ws, r5, 2, x[0], align=LEFT, fill=FILL_NEW)
    put(ws, r5, 3, x[1], fill=FILL_NEW)
    put(ws, r5, 4, x[2], 'input', NUM, fill=FILL_NEW)
    put(ws, r5, 5, x[3], 'input', NUM, fill=FILL_NEW)
    put(ws, r5, 6, '=E%d/SUM($E$%d:$E$%d)' % (r5, r4 + 2, r4 + 1 + len(NEWPOOL)), fmt='0.00%', fill=FILL_NEW)
    put(ws, r5, 7, x[4], 'note', align=LEFT, fill=FILL_NEW)
r6 = r4 + 2 + len(NEWPOOL)
put(ws, r6, 2, '传说角色合计', 'bold')
put(ws, r6, 6, '=SUMIFS(F%d:F%d,C%d:C%d,"NPC")-F%d' % (r4 + 2, r6 - 1, r4 + 2, r6 - 1, r4 + 14), fmt='0.00%')
note(ws, r6 + 2, '史诗+传说双保底、每日免费抽、引导固定抽需开发；免费抽次数不折算成彩墨收入。只把 obtainable=1 的角色放入奖池。')

# ===================================================================== 逐日账本
ws = sheet('逐日账本', [6] + [10] * 40)
title(ws, '逐日账本：典型新号（男主沧祈）前 21 天', '期初 = 前一天期末；期末 = 期初 + 收入合计 − 支出（公式）。各来源收入、支出为仿真结果（紫字），校验列 = 公式期末 − 仿真期末，应为 0。')
RS = ['gold', 'wood', 'stone', 'iron', 'metal', 'bread', 'purification_agent', 'diamond']
# 金币账：期初、建筑产出、挂机、出售、任务与首通（其他）、支出、期末
cols = ['天', '玩家等级', '累计经验', '最高关卡', '当天通关', '建筑数', '建筑平均等级', '沧祈等级', '岑岳等级', '漫画家等级', '装备平均强化', '燃料覆盖率',
        '金币期初', '金币·温泉', '金币·挂机+加速', '金币·出售', '金币·任务/邮件/签到/首通/召唤', '金币支出', '金币期末', '金币校验']
for r_ in ('wood', 'stone', 'iron', 'metal', 'diamond'):
    cols += [D.RES_NAME[r_] + '期初', D.RES_NAME[r_] + '收入', D.RES_NAME[r_] + '支出', D.RES_NAME[r_] + '期末']
header(ws, 3, cols)
prev = None
for i, d in enumerate(TL):
    rr = 4 + i
    put(ws, rr, 1, d['day'])
    put(ws, rr, 2, d['level'], 'sim')
    put(ws, rr, 3, d['xp'], 'sim', NUM)
    put(ws, rr, 4, d['stage'], 'sim')
    put(ws, rr, 5, (('%d~%d' % (d['cleared'][0][0], d['cleared'][-1][0])) if d['cleared'] else '-'), 'sim')
    put(ws, rr, 6, len(d['buildings']), 'sim')
    put(ws, rr, 7, round(sum(b[1] for b in d['buildings']) / max(1, len(d['buildings'])), 2), 'sim', NUM2)
    put(ws, rr, 8, d['npcs'].get(3002, 0), 'sim')
    put(ws, rr, 9, d['npcs'].get(3003, 0), 'sim')
    put(ws, rr, 10, d['npcs'].get(3001, 0), 'sim')
    gl = [g[1] for g in d['gear']]
    put(ws, rr, 11, round(sum(gl) / len(gl), 1) if gl else 0, 'sim', NUM1)
    put(ws, rr, 12, round(d['coverage'], 3), 'sim', PCT)
    st = d['start']
    prodg = int(d['prod']['gold']) if d['prod'] else 0
    afk = d['afk'] + d.get('acc_gold', 0)
    sale = d['sale']
    end = d['res']['gold']
    spent = d['spent']['gold']
    other = end - st['gold'] - prodg - afk - sale + spent
    put(ws, rr, 13, st['gold'] if i == 0 else '=S%d' % (rr - 1), 'sim' if i == 0 else 'calc', NUM)
    put(ws, rr, 14, prodg, 'sim', NUM)
    put(ws, rr, 15, afk, 'sim', NUM)
    put(ws, rr, 16, sale, 'sim', NUM)
    put(ws, rr, 17, other, 'sim', NUM)
    put(ws, rr, 18, spent, 'sim', NUM)
    put(ws, rr, 19, '=M%d+N%d+O%d+P%d+Q%d-R%d' % (rr, rr, rr, rr, rr, rr), fmt=NUM)
    put(ws, rr, 20, '=S%d-%d' % (rr, end), fmt=NUM)
    c = 21
    for r_ in ('wood', 'stone', 'iron', 'metal', 'diamond'):
        s0 = st[r_]
        e0 = d['res'][r_]
        sp = d['spent'].get(r_, 0)
        inc = e0 - s0 + sp
        L = lambda k: get_column_letter(c + k)
        put(ws, rr, c, s0 if i == 0 else '=%s%d' % (L(3), rr - 1), 'sim' if i == 0 else 'calc', NUM)
        put(ws, rr, c + 1, inc, 'sim', NUM)
        put(ws, rr, c + 2, sp, 'sim', NUM)
        put(ws, rr, c + 3, '=%s%d+%s%d-%s%d' % (L(0), rr, L(1), rr, L(2), rr), fmt=NUM)
        c += 4
last = 3 + len(TL)
put(ws, last + 1, 1, '最小', 'bold')
put(ws, last + 1, 19, '=MIN(S4:S%d)' % last, fmt=NUM)
put(ws, last + 1, 20, '=SUMPRODUCT(ABS(T4:T%d))' % last, fmt=NUM)
note(ws, last + 3, '读法：金币是真正的约束——木石铁在正式产能下很快过剩（只在出售上限内变现）。第 6~7、9 天金币被养成吃空后等待挂机收入，就是设计中的「小卡」；第 14 天打完 30 关后金币开始堆积，需要后续内容。')
note(ws, last + 4, '「金币·任务/邮件/签到/首通/召唤」= 任务、开服邮件、签到、首通与召唤期望金币（期末反推）。木石铁的收入为产出净额（已扣出售）。彩墨支出 = 召唤五连。')
ws.freeze_panes = 'B4'

# ===================================================================== 进度对照
ws = sheet('进度对照', [8, 12, 12, 12, 12, 12, 12, 50])
title(ws, '进度对照：v2 男主 / v2 女主 / 正式规则（男主）', '均为仿真结果。正式规则：现有 5 关、无闯关门槛、建筑只到 3 级、现有任务。')
header(ws, 3, ['天', 'v2男主等级', 'v2男主关卡', 'v2女主等级', 'v2女主关卡', '正式等级', '正式关卡', '说明'])
for i in range(21):
    rr = 4 + i
    put(ws, rr, 1, i + 1)
    put(ws, rr, 2, TL[i]['level'], 'sim')
    put(ws, rr, 3, TL[i]['stage'], 'sim')
    put(ws, rr, 4, TL_F[i]['level'], 'sim')
    put(ws, rr, 5, TL_F[i]['stage'], 'sim')
    put(ws, rr, 6, TL_FORMAL[i]['level'] if i < len(TL_FORMAL) else '-', 'sim')
    put(ws, rr, 7, TL_FORMAL[i]['stage'] if i < len(TL_FORMAL) else '-', 'sim')
note(ws, 26, '正式规则：第 3~6 天停在 9 级（建筑 3 级封顶、10 级前没有新地，经验只剩升级任务），关卡只有 5 关。')
note(ws, 27, '女主（绮萝治疗 + 岑岳 + 漫画家）比男主快约 4 天打完 30 关：治疗让队伍在卡点/首领关撑得更久。关卡按较慢的男主路径校准，两边都不会卡死；若要拉平，可降低绮萝治疗比例或给男主补一名治疗/坦克来源。')

# ===================================================================== 现状问题
ws = sheet('现状问题', [5, 8, 30, 70, 50])
title(ws, '现状问题（本次仿真新发现，基于 V173 正式配置）', '级别：P0 = 上线前必须处理。')
header(ws, 3, ['#', '级别', '问题', '依据', '建议'])
ISS = [
    ('P0', '挂机加速可无限刷金币', '1 体力加速 = 12 小时挂机收益（第 5 关 14,400 金）；每天 288 体力，理论每天 400 万金以上（体力与挂机页公式）。', '加速改 36 体力（每日最多 8 次）、挂机上限改 6 小时、每关增量改 1，全部为配置；配好前先关闭加速。'),
    ('P0', '第 5 关可刷金币与彩墨', '每次通关（EVERY_CLEAR）500 金 + 2 彩墨，只要 1 体力；每天可刷 144,000 金 + 576 彩墨。', '彩墨改为首通（FIRST_CLEAR）；每次奖励降到 20 + 4 × 关卡金币；每关 15 体力。'),
    ('P1', '正式规则下玩家等级增长停滞', '建筑只到 3 级、10 级前没有新地，经验来源只剩「升级」类任务：仿真第 3~6 天停在 9 级（进度对照页）。', '开放建筑 4~5 级（配置）+ 建造类任务给经验（现有目标类型）。'),
    ('P0', '男主 20 级突破卡碎片', '沧祈/岑岳/漫画家 20 级突破需 20 个专属碎片，来源只有重复获得（约 1%）与奖池漫画家碎片 ×1；绮萝只需 1 个，两套口径。', '突破碎片统一为 5/10/20/30/50；首领/卡点首通发碎片；奖池加入角色碎片。'),
    ('P1', '开局 24 小时后可能全线停产', '工作时间用完后每小时需「建筑数」份燃料；如果没建面包坊或没囤面包，所有建筑（包括面包坊）都停，只能用金币商店买面包（500 金 2 个）。', '新手引导第 2 级必建面包坊；工作时间低于 6 小时时客户端提醒；或保底续费不停产（需开发）。'),
    ('P1', '装备突破同名件来源不足', '20 级突破需 1 件同名装备，同名来源只有奖池（3 种）与商店（2 种）；仿真中装备停在 19 级。', '需决策：首通发同名件、商店补齐 5 部位，或把 20 级突破改为金属消耗。'),
    ('P1', '男号最多只有 3 名可获取角色', '可获取角色：漫画家、沧祈、岑岳、绮萝；奖池只有漫画家、沧祈，男号拿不到绮萝；上阵 6 格用不满。', '奖池加入绮萝；新角色（砚衡、铃珂、朔影）重配属性与美术后再开放；上阵第 5、6 人等角色就绪后再开。'),
    ('P1', '三名新角色属性为占位', '砚衡、铃珂、朔影速度 100 起（其他角色 10~14），开放后必定先手。', '按职业重做成长后再设 obtainable=1；防御同样 × 0.5。'),
    ('P1', '优秀~传说装备名为「测试」', '300002~300020 名称为「测试优秀武器」等，无美术。', '改名并补美术后再放入掉落/奖池。'),
    ('P1', '金属加工厂会吃光铁矿', '每周期吃 100 铁，自动生产时会把升级用铁吃光；金属目前没有用途（装备材料表只有 4 条测试行）。', '装备升级消耗金属（配置）；加工厂默认投料可选或保留储备（需开发）。'),
    ('P2', '奖池快照仍是旧角色名', '奖池第 5 版槽位显示「田园管家」「工坊监工」。', '刷新奖励快照名称。'),
    ('P1', '第 9 天起金币开始堆积', '角色受碎片突破限制、装备停在 19 级（同名件不足）后，金币没有去处；30 关在第 14 天打完（逐日账本）。', '补装备同名件来源或改金属突破；第 4 章与新消耗（建筑 6 级、森林场景）。'),
]
for i, (lv, a, b_, c_) in enumerate(ISS):
    rr = 4 + i
    put(ws, rr, 1, i + 1)
    put(ws, rr, 2, lv, fill=FILL_WARN if lv == 'P0' else None)
    put(ws, rr, 3, a, align=LEFT)
    put(ws, rr, 4, b_, align=LEFT)
    put(ws, rr, 5, c_, align=LEFT)
    ws.row_dimensions[rr].height = 44

# ===================================================================== 落地清单
ws = sheet('落地清单', [5, 34, 30, 26, 26, 10, 8, 40])
title(ws, '落地清单：配置表 / 字段 / 旧值 → 新值', 'CFG = 管理端草稿、校验、预览差异后由管理员发布；DEV = 需要开发。建议顺序：物品 → 建筑/配方 → 任务 → 成长/突破 → 关卡/掉落 → 奖池 → 功能门槛。')
header(ws, 3, ['#', '改动', '配置表 / 模块', '旧值', '新值', '方式', '顺序', '说明'])
CH = [
    ('关闭挂机加速（先止损，配齐下面两项后再开）', 'idle_adventure_mode_config.afk_acceleration_enabled', '1', '0 → 配好后 1', 'CFG', 1, '现网 1 体力换 12 小时'),
    ('挂机加速体力', 'idle_adventure_mode_config.afk_acceleration_stamina_cost', '1', '36', 'CFG', 1, '每日最多 8 次'),
    ('挂机上限 / 每关增量', 'idle_adventure_mode_config.afk_max_seconds / afk_quantity_per_stage', '43200 / 2', '21600 / 1', 'CFG', 1, '加速一次 = 6 小时收益'),
    ('第 5 关彩墨改首通', 'idle_adventure_stage_reward_config', 'EVERY_CLEAR 2 彩墨', 'FIRST_CLEAR', 'CFG', 1, ''),
    ('装备部位属性规则', '装备属性规则 + 生成器（25 件 × 100 级）', '见装备页「正式」', '见装备页「建议」', 'CFG', 2, '已有生成器，生成后预览差异再发布'),
    ('角色防御 × 0.5', 'npc_level_attribute_config（NPC 成长）', '正式成长', '每级防御 × 0.5', 'CFG', 2, '生命/攻击/速度不变'),
    ('建筑 4~5 级', 'building_level_config + 默认配方', '最高 3 级', '最高 5 级（见建筑页）', 'CFG', 2, '模型键、外观需补'),
    ('采石场 2016', 'building_config / 地形允许列表', '无', '山地、2 级解锁', 'DEV+CFG', 2, '新建筑类型枚举 QUARRY；不做则用正式砂石场'),
    ('每日任务给经验', 'player_task_config / player_task_reward_config', '3 个每日升级任务', '+5 个每日任务（见经验来源页）', 'CFG', 3, 'RESOURCE_COLLECT_COUNT 等现有类型'),
    ('主线任务', 'player_task_config（LIFETIME）+ 固定奖励', '2 个场景成就', '10 档主线成就', 'CFG', 3, '不送角色'),
    ('新手签到 7 天', 'sign_in_plan / sign_in_reward_config', '现有新手计划', '见奖励与彩墨页', 'CFG', 3, '新版本只影响新绑定玩家'),
    ('开服邮件', '管理端奖励邮件活动', '无', '300 彩墨 + 2000 金 + 10 面包', 'CFG', 3, '开服后注册的玩家由签到第 1 天补齐'),
    ('突破碎片统一', 'npc_breakthrough_config', '20/40/80/120/200 与 1~5 两套', '5/10/20/30/50', 'CFG', 4, '存量玩家已突破的不受影响'),
    ('装备升级金属', 'equipment_upgrade_resource_cost_config', '4 条测试行', '每级金属 = 目标等级 × 4', 'CFG', 4, '先清理测试行'),
    ('新 30 关', 'idle_adventure 新模式版本（关卡/敌人/奖励）', '5 关', '30 关（见闯关页）', 'CFG', 5, '旧会话按旧版本结算'),
    ('每关体力', 'idle_adventure_stage_config.stamina_cost', '1', '15', 'CFG', 5, '每日最多 19 次'),
    ('首通装备/碎片/彩墨', 'stage_reward FIRST_CLEAR', '无', '见闯关页（不含经验）', 'CFG', 5, ''),
    ('奖池第 6 版', 'card_draw_pool / reward', '第 5 版（资源为主）', '见召唤页', 'CFG', 6, '只有角色标传说品质'),
    ('传说保底 10 抽', 'card_draw_pity_rule', '0 条', 'LEGENDARY 10 抽', 'CFG', 6, '现有单保底能力'),
    ('闯关 5 级开放', '功能门槛（服务端）', '无门槛', '玩家 5 级', 'DEV', 7, '必须开发：现在任何等级都能进'),
    ('装备在第 3 关后开放', '功能门槛（服务端）', '无门槛', '首通第 3 关', 'DEV', 7, '必须开发'),
    ('上阵人数随关卡开放', '功能门槛（服务端）', '3 人起，最多 6', '第 6、15 关各 +1', 'DEV', 7, '可选：不做则固定 3 人起'),
]
for i, x in enumerate(CH):
    rr = 4 + i
    fill = FILL_DEV if x[4].startswith('DEV') else FILL_NEW
    put(ws, rr, 1, i + 1)
    for j, v in enumerate(x):
        put(ws, rr, 2 + j, v, align=LEFT if j in (0, 1, 2, 3, 6) else CENTER, fill=fill if j == 4 else None)
note(ws, 5 + len(CH), '未纳入本表的系统（需另行对账）：签到/补签、广告、充值、好友体力、商店限购、NPC 合成与碎片出售、立即完成费率（V172/V173）。')

order = ['说明', '审查对照', '现状问题', '落地清单', '参数', '物品对照', '功能解锁', '玩家等级', '经验来源', '奖励与彩墨', '建筑', '地块', '角色', '装备', '闯关', '体力与挂机', '召唤', '逐日账本', '进度对照']
wb._sheets = [wb[n] for n in order]
os.makedirs(os.path.dirname(OUT) or '.', exist_ok=True)
wb.save(OUT)
print('saved', OUT)
