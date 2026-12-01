# -*- coding: utf-8 -*-
"""关卡：正式 5 关（第 5 版 ACTIVE）+ 建议 30 关敌人编队生成与校准。"""
import baseline as B

# 敌人模板：相对参考角色（沧祈 3002 正式成长）在「强度等级 T」时的属性比例；速度为绝对值
TEMPLATES = {
    16114: dict(name='森林史莱姆', hp=0.70, atk=0.60, df=0.30, spd=9),
    16113: dict(name='烈焰掠夺者', hp=0.75, atk=0.80, df=0.40, spd=13),
    16115: dict(name='岩石守卫', hp=1.25, atk=0.62, df=0.70, spd=8),
}
ELITE_HP = 2.4     # 首领关精英：岩石守卫模板生命 ×2.4、攻击 ×1.25
ELITE_ATK = 1.25

# 每关编队（槽位 0~2 前排、3~5 后排）
def lineup(stage):
    ch = (stage - 1) // 10 + 1
    i = (stage - 1) % 10 + 1
    if i == 10:      # 首领：精英岩石守卫居中 + 两侧
        side = {1: 16114, 2: 16113, 3: 16115}[ch]
        return [(1, 16115, True), (0, side, False), (2, side, False), (4, 16113, False)][: 3 + (ch >= 2)]
    main = {1: 16114, 2: 16113, 3: 16115}[ch]
    sub = {1: 16113, 2: 16114, 3: 16113}[ch]
    n = 2 + (i >= 3) + (i >= 6) + (ch >= 2 and i >= 8)
    slots = [(0, main, False), (1, main, False), (3, sub, False), (2, main, False), (4, sub, False)]
    if i == 5:   # 卡点：多一名岩石守卫在前排
        slots = [(0, 16115, False), (1, main, False), (2, main, False), (3, sub, False), (4, sub, False)]
        n = min(5, n + 1)
    return slots[:n]


def ref_stats(T):
    T = max(1, min(100, int(round(T))))
    import design_v2 as D
    return D.NPC_STATS_V3[(3002, T)]


def enemy_units_spec(stage, T, k):
    hp0, atk0, df0, _ = ref_stats(T)
    out = []
    for slot, eid, elite in lineup(stage):
        t = TEMPLATES[eid]
        hp = hp0 * t['hp'] * k * (ELITE_HP if elite else 1)
        atk = atk0 * t['atk'] * k * (ELITE_ATK if elite else 1)
        df = df0 * t['df'] * min(1.0, k)     # 防御不随倍率放大，避免压到保底 1 伤害、战斗拖长
        out.append((slot, eid, int(round(T)), int(round(hp)), int(round(atk)), int(round(df)), t['spd'] + int(T) // 10))
    return out


def current_table():
    return {s: v for s, v in B.STAGE_ENEMIES.items()}
