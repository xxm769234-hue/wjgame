# -*- coding: utf-8 -*-
"""v2 设计数据：正式基线（V173 快照）+ 本版建议。所有「建议」都标明落地方式：
CFG = 只需管理端配置；DEV = 需要后端/客户端开发；KEEP = 维持正式值。"""
import baseline as B

# ---------------------------------------------------------------- 物品
ITEMS = {int(r['item_id']): r for r in B.rows('item_config')}
KEY = {iid: r['item_key'] for iid, r in ITEMS.items()}
RES = ['gold', 'wood', 'stone', 'iron', 'wheat', 'meat', 'fish', 'bread', 'grilled_meat', 'grilled_fish', 'metal', 'purification_agent', 'diamond']
RES_NAME = {'gold': '金币', 'wood': '木材', 'stone': '石材', 'iron': '铁矿', 'wheat': '小麦', 'meat': '肉类', 'fish': '鱼类', 'bread': '面包',
            'grilled_meat': '烤肉', 'grilled_fish': '烤鱼', 'metal': '金属', 'purification_agent': '净化剂', 'diamond': '万能彩墨'}
ITEM_ID = {v: k for k, v in KEY.items()}

# ---------------------------------------------------------------- 建筑（正式 1~3 级 + 建议 4~5 级 + 建议新建筑 2016 采石场）
BCFG = {int(r['building_id']): r for r in B.rows('building_config')}
LEVELS = {}
for r in B.rows('building_level_config'):
    LEVELS[(int(r['building_id']), int(r['level']))] = dict(cost=(int(r['gold_cost']), int(r['wood_cost']), int(r['stone_cost']), int(r['iron_cost'])),
                                                             xp=int(r['experience_reward']), build=int(r['build_time']), recipe=int(r['default_recipe_id']),
                                                             storage=int(r['storage_capacity']), src='正式')
RECIPE = {int(r['recipe_id']): r for r in B.rows('building_recipe_config')}
R_OUT, R_IN = {}, {}
for r in B.rows('building_recipe_output'):
    R_OUT.setdefault(int(r['recipe_id']), []).append((KEY[int(r['item_id'])], int(r['amount'])))
for r in B.rows('building_recipe_input'):
    R_IN.setdefault(int(r['recipe_id']), []).append((KEY[int(r['item_id'])], int(r['amount'])))
for (bid, lv), d in LEVELS.items():
    rc = RECIPE[d['recipe']]
    d['cycle'] = int(rc['cycle_seconds'])
    d['storage'] = int(rc['storage_capacity'])
    d['out'] = R_OUT.get(d['recipe'], [])[0]
    d['inp'] = R_IN.get(d['recipe'], [None])[0]

# 建议：新建筑 2016 采石场（山地），CFG（新增建筑类型需后端枚举 QUARRY → DEV）
BCFG[2016] = dict(building_id='2016', name='采石场', need_land='MOUNTAIN', unlock_level='2', build_type='QUARRY', enabled='1',
                  prerequisite_building_id='', singleton_group_code='')
for lv, (cost, out, sto, bt, xp) in enumerate([((180, 120, 0, 0), 40, 400, 80, 0), ((330, 220, 40, 20), 70, 700, 140, 100), ((620, 400, 120, 60), 115, 1150, 220, 200)], 1):
    LEVELS[(2016, lv)] = dict(cost=cost, xp=xp, build=bt, recipe=None, storage=sto, cycle=180, out=('stone', out), inp=None, src='建议·新增')

# 建议：普通生产建筑开放 4、5 级（CFG：新增 building_level_config 与默认配方行）
UP_COST, UP_OUT, UP_TIME, UP_XP = 1.85, 1.55, 2.2, {4: 300, 5: 400}
for bid in sorted(BCFG):
    if (bid, 3) not in LEVELS or BCFG[bid].get('singleton_group_code'):
        continue
    for lv in (4, 5):
        p = LEVELS[(bid, lv - 1)]
        LEVELS[(bid, lv)] = dict(cost=tuple(int(round(c * UP_COST, -1)) for c in p['cost']), xp=UP_XP[lv], build=int(round(p['build'] * UP_TIME, -1)),
                                 recipe=None, storage=int(round(p['storage'] * UP_OUT, -1)), cycle=180,
                                 out=(p['out'][0], int(round(p['out'][1] * UP_OUT))), inp=(p['inp'][0], int(round(p['inp'][1] * UP_OUT))) if p['inp'] else None,
                                 src='建议·新增等级')


def max_level(bid):
    return max(lv for (b, lv) in LEVELS if b == bid)


TERRAIN_NAME = {'GRASSLAND': '草原', 'MOUNTAIN': '山地', 'FOREST': '森林', 'OCEAN': '海洋', 'SNOWFIELD': '雪原', 'VOLCANO': '火山', 'DESERT': '沙漠'}
PLACE = {}   # 地形 → 放置成本（取该地形已启用的地块）
for r in B.rows('land_config'):
    if r['enabled'] == '1':
        PLACE[r['land_type']] = dict(land_id=int(r['land_id']), cost=(int(r['gold_cost']), int(r['wood_cost']), int(r['stone_cost']), int(r['iron_cost'])),
                                     lv=int(r['unlock_level']), allow=r['allow_build_type'])

# ---------------------------------------------------------------- 地图坐标（正式，KEEP）
SLOTS = []
for r in B.rows('land_scene_slot_config'):
    SLOTS.append(dict(scene=int(r['scene_id']), x=int(r['position_x']), y=int(r['position_y']), lv=int(r['required_level']),
                      mode=r['unlock_mode'], price=int(r['cost_amount'] or 0)))

# ---------------------------------------------------------------- 玩家等级（正式，只可追加）
LEVEL_XP = {int(r['level']): int(r['required_total_experience']) for r in B.rows('player_level_config')}


def level_of(xp):
    return max(l for l, need in LEVEL_XP.items() if xp >= need)


# 任务（正式）与建议新增任务（CFG：现有目标类型 BUILDING_UPGRADE / BUILDING_COMPLETION，LIFETIME 成就可带 NPC 奖池）
TASKS_FORMAL = [  # code, 周期, 目标类型, 数量, 经验
    ('DAILY_BUILDING_UPGRADE', 'DAILY', 'BUILDING_UPGRADE', 1, 100),
    ('NEW_TASK_178667779(每日升级2)', 'DAILY', 'BUILDING_UPGRADE', 2, 200),
    ('NEW_TASK_178667783(每日升级3)', 'DAILY', 'BUILDING_UPGRADE', 3, 300),
    ('WEEKLY_BUILDING_UPGRADE', 'WEEKLY', 'BUILDING_UPGRADE', 3, 500),
    ('SCENE_CHEST_178667(每周建造2)', 'WEEKLY', 'BUILDING_COMPLETION', 2, 200),
]
TASKS_NEW = [   # code, 周期, 目标类型, 数量, 经验, 送角色, 金币
    ('DAILY_BUILD_1（建议）', 'DAILY', 'BUILDING_COMPLETION', 1, 100, None, 200),
    ('ACH_BUILD_3（建议·送岑岳）', 'LIFETIME', 'BUILDING_COMPLETION', 3, 200, 3003, 800),
    ('ACH_BUILD_8（建议·送漫画家）', 'LIFETIME', 'BUILDING_COMPLETION', 8, 300, 3001, 1500),
    ('ACH_BUILD_15（建议）', 'LIFETIME', 'BUILDING_COMPLETION', 15, 500, None, 3000),
    ('ACH_BUILD_25（建议）', 'LIFETIME', 'BUILDING_COMPLETION', 25, 800, None, 5000),
]

# ---------------------------------------------------------------- 角色与养成（正式）
NPC_CURVE = 1
EQ_CURVE = 2


def npc_gold(level_to):
    return B.GOLD_CURVE[(NPC_CURVE, level_to)]


def eq_gold(level_to):
    return B.GOLD_CURVE[(EQ_CURVE, level_to)]


BREAK_FORMAL = {}
for r in B.rows('npc_breakthrough_config'):
    BREAK_FORMAL[(int(r['npc_id']), int(r['target_level']))] = int(r['fragment_cost'])
# 建议：统一突破碎片（CFG）——所有角色 20/40/60/80/100 级消耗 5/10/20/30/50
BREAK_NEW = {20: 5, 40: 10, 60: 20, 80: 30, 100: 50}

# ---------------------------------------------------------------- 经济行为假设（全部可在参数页改）
ONLINE_H = 1.5          # 每日在线小时（第 1 天另算新手会话）
SESSIONS = 4            # 每日离线后回来收取次数（存储满仓按满额收取）
AFK_H = 20              # 每日实际计入的挂机小时（两次领取，每次上限 12 小时）
SALE_DAILY = {'wood': (10, 1), 'stone': (10, 2), 'iron': (10, 3)}   # 正式：每 10 个换 N 金，每日最多卖出 1000 个
SALE_LIMIT = 1000
STAMINA_DAY = 288

# =====================================================================================================
# v3 调整（2026-11-25 第二轮需求）：全部为管理端配置，不改代码
# =====================================================================================================
# 1) 装备部位特色化（装备属性规则 + 生成器，已有能力 CFG）。属性 = HALF_UP((基础 + 每级×(等级−1)) × 品质倍率)
GEAR_RULES_V3 = {
    'WEAPON': {'attack': (14, 2.6)},                                      # 武器：纯攻击
    'GLOVES': {'attack': (5, 1.0), 'speed': (0, 0.02)},                   # 手套：副攻击 + 少量速度
    'HELMET': {'health': (30, 7), 'defense': (1, 0.12)},                  # 头盔：生命 + 少量防御
    'ARMOR': {'health': (60, 14), 'defense': (2, 0.2)},                   # 护甲：主生命 + 少量防御
    'BOOTS': {'speed': (1, 0.06), 'health': (10, 2)},                     # 鞋子：主速度 + 少量生命
}
SLOT_NAME = {'WEAPON': '武器', 'HELMET': '头盔', 'ARMOR': '护甲', 'BOOTS': '鞋子', 'GLOVES': '手套'}


def _half_up(x):
    import math as _m
    return int(_m.floor(x + 0.5))


EQ_STATS_V3 = {}
for _eid, _e in B.EQUIP.items():
    _q = B.FORMAL_RULES['qualityMultipliers'][_e['quality']]
    _rule = GEAR_RULES_V3[_e['equipment_type']]
    for _lv in range(1, 101):
        _v = {k: _half_up((b + p * (_lv - 1)) * _q) for k, (b, p) in _rule.items()}
        EQ_STATS_V3[(_eid, _lv)] = (_v.get('health', 0), _v.get('attack', 0), _v.get('defense', 0), _v.get('speed', 0))

# 2) 防御整体压低（NPC 成长 CFG）：所有角色每级防御 × 0.5，避免同级对战大量保底 1 伤害
NPC_DEF_SCALE = 0.5
NPC_STATS_V3 = {(n, lv): (h, a, _half_up(d * NPC_DEF_SCALE), s) for (n, lv), (h, a, d, s) in B.NPC_STATS.items()}

# 3) 体力（关卡 stamina_cost + 模式 afk_acceleration_stamina_cost，CFG）
DAY_STAMINA = 288
STAGE_STAMINA = 15            # 288 / 15 = 19 次/天（≤ 20）
ACC_STAMINA = 36              # 288 / 36 = 8 次/天（7~8）
AFK_ACC_HOURS = 12            # 加速收益时长为正式固定 12 小时（改时长需开发，本版不改）

# 4) 每日任务给经验（替代首通经验；RESOURCE_COLLECT_COUNT / BUILDING_UPGRADE / BUILDING_COMPLETION 均为现有类型）
#    code, 名称, 目标类型, 目标物品, 次数, 经验, 金币
DAILY_TASKS_V3 = [
    ('DAILY_COLLECT_WHEAT', '每日收获小麦', 'RESOURCE_COLLECT_COUNT', 'wheat', 5, 150, 300),
    ('DAILY_COLLECT_WOOD', '每日收获木材', 'RESOURCE_COLLECT_COUNT', 'wood', 5, 150, 300),
    ('DAILY_COLLECT_STONE', '每日收获石材', 'RESOURCE_COLLECT_COUNT', 'stone', 5, 150, 300),
    ('DAILY_COLLECT_MEAT', '每日收获肉类', 'RESOURCE_COLLECT_COUNT', 'meat', 5, 150, 300),
    ('DAILY_BUILD_1', '每日建造 1 次', 'BUILDING_COMPLETION', None, 1, 150, 300),
]

# 5) 主线任务 = 永久成就链（LIFETIME + 固定奖励 player_task_reward_config，CFG；不送角色）
#    code, 名称, 目标类型, 次数, 经验, 金币, 彩墨
MAIN_QUESTS_V3 = [
    ('MAIN_BUILD_1', '主线·建造第 1 座建筑', 'BUILDING_COMPLETION', 1, 50, 300, 50),
    ('MAIN_BUILD_3', '主线·建造 3 座建筑', 'BUILDING_COMPLETION', 3, 100, 500, 100),
    ('MAIN_BUILD_5', '主线·建造 5 座建筑', 'BUILDING_COMPLETION', 5, 150, 800, 100),
    ('MAIN_SLOT_8', '主线·家园开辟 8 格', 'SCENE_SLOT_UNLOCK_COUNT', 8, 200, 1000, 150),
    ('MAIN_BUILD_8', '主线·建造 8 座建筑', 'BUILDING_COMPLETION', 8, 250, 1500, 100),
    ('MAIN_BUILD_12', '主线·建造 12 座建筑', 'BUILDING_COMPLETION', 12, 300, 2000, 100),
    ('MAIN_SLOT_16', '主线·家园开辟 16 格', 'SCENE_SLOT_UNLOCK_COUNT', 16, 400, 3000, 150),
    ('MAIN_BUILD_20', '主线·建造 20 座建筑', 'BUILDING_COMPLETION', 20, 500, 4000, 150),
    ('MAIN_SLOT_24', '主线·家园开辟 24 格', 'SCENE_SLOT_UNLOCK_COUNT', 24, 600, 5000, 200),
    ('MAIN_SLOT_32', '主线·家园开辟 32 格', 'SCENE_SLOT_UNLOCK_COUNT', 32, 800, 8000, 300),
]

# 6) 开服邮件（管理端奖励邮件活动，CFG）：发给开服时已注册玩家；开服后新注册玩家改由新手签到第 1 天补发同等奖励
LAUNCH_MAIL_V3 = {'diamond': 300, 'gold': 2000, 'bread': 10}

# 7) 新手签到 7 天（sign_in_plan 新手计划，CFG）
SIGNIN_V3 = {
    1: {'diamond': 100, 'gold': 1000},
    2: {'diamond': 150, 'bread': 10},
    3: {'gold': 3000, 'wood': 1000},
    4: {'diamond': 150, 'equipment': 4004},
    5: {'gold': 5000, 'stone': 1000},
    6: {'diamond': 200, 'equipment': 4005},
    7: {'diamond': 300, 'gold': 8000},
}

# 8) 召唤：普通池第 6 版，传说角色保底 10 抽（card_draw_pity_rule，现有单传说保底能力，CFG）
GACHA_PITY = 10
GACHA_FIVE = 450
GACHA_LEG_CANDIDATES = [3001, 400000, 3002]   # 传说候选（只放角色，资源/装备品质不得标传说）
# 每抽期望资源（非角色槽位按权重折算）
GACHA_POOL_V3 = [   # 名称, 类型, 资源键/ID, 数量, 权重
    ('金币', 'ITEM', 'gold', 800, 2400), ('木材', 'ITEM', 'wood', 500, 1200), ('石材', 'ITEM', 'stone', 400, 1000),
    ('铁矿', 'ITEM', 'iron', 200, 900), ('万能彩墨', 'ITEM', 'diamond', 30, 500),
    ('新手短剑', 'EQUIPMENT', 4001, 1, 700), ('新手头盔', 'EQUIPMENT', 4002, 1, 700), ('新手护甲', 'EQUIPMENT', 4003, 1, 700),
    ('沧祈碎片', 'ITEM', 'frag_3002', 2, 450), ('绮萝碎片', 'ITEM', 'frag_400000', 2, 450), ('岑岳碎片', 'ITEM', 'frag_3003', 2, 450),
    ('漫画家碎片', 'ITEM', 'frag_3001', 2, 400), ('岑岳（史诗）', 'NPC', 3003, 1, 100),
    ('漫画家（传说）', 'NPC', 3001, 1, 50), ('沧祈（传说）', 'NPC', 3002, 1, 50), ('绮萝（传说）', 'NPC', 400000, 1, 50),
]

# 9) 挂机收益（模式配置 CFG）：加速收益 = 挂机上限时长，不改代码就只能通过上限时长与每关增量控制
AFK_MAX_H_V3 = 6              # afk_max_seconds 43200 → 21600（自然挂机与加速都按 6 小时封顶）
AFK_BASE_V3 = 10              # afk_base_quantity 不变
AFK_PER_V3 = 1                # afk_quantity_per_stage 2 → 1
