# -*- coding: utf-8 -*-
"""典型新号逐日经济与进度仿真（v2）。

输入全部来自 V173 正式快照 + design_v2 的建议项；输出逐日建筑等级、角色等级、装备强化、关卡进度与资源结余，
写入工作簿作为「计划」输入，账本页再用公式重算收支与结余（期初→收入→支出→期末）。
贪心策略：只花当前已有的资源（不会出现负余额），因此「卡住」表现为等待——资源或经验不够时当天不升级、关卡打不过就停。
"""
import copy
import math
import sys

import baseline as B
import design_v2 as D
from battle_sim import Unit, SK, NPC_SKILLS, ENEMY_SKILLS, battle

DAYS = 21
INPUT_RESERVE = {'iron': 2000}     # 玩家会保留建筑升级用铁，只把富余铁拿去炼金属
GEAR_METAL_PER_LEVEL = 4            # 建议 CFG：装备每升 1 级消耗金属 = 目标等级 × 4（equipment_upgrade_resource_cost_config）
CYCLES_ONLINE = lambda h: h * 3600 / 180

# 期望建筑组合：(建筑, 需要玩家等级) 按顺序建造，地块不足时等待
BUILD_ORDER = [(2001, 1), (2004, 1), (2002, 1), (2009, 2), (2016, 2), (2003, 2), (2006, 2), (2010, 2), (2005, 2),
               (2014, 2), (2012, 5), (2008, 4), (2011, 6), (2007, 4), (2008, 4), (2013, 3), (2001, 1), (2004, 1),
               (2008, 4), (2015, 4), (2002, 1), (2006, 2), (2008, 4), (2016, 2), (2003, 2), (2005, 2), (2009, 2),
               (2008, 4), (2004, 1), (2001, 1), (2014, 2), (2008, 4)]
TERRAIN = {2001: 'GRASSLAND', 2002: 'GRASSLAND', 2009: 'GRASSLAND', 2010: 'GRASSLAND', 2012: 'GRASSLAND', 2003: 'MOUNTAIN', 2011: 'MOUNTAIN',
           2016: 'MOUNTAIN', 2004: 'FOREST', 2005: 'FOREST', 2006: 'OCEAN', 2013: 'SNOWFIELD', 2007: 'VOLCANO', 2008: 'VOLCANO',
           2014: 'DESERT', 2015: 'DESERT'}

# 家园净化需求（按 V60/V79 文档的区块规则；需以 landSlotUnlockService 复核）：区块1 1格、区块2~3 各 2格、区块4~7 全部
HOME_PURIFY_BY_LEVEL = {1: 0, 5: 1, 10: 4, 15: 16}

# 关卡首通奖励中的装备与碎片（建议 CFG：stage_reward FIRST_CLEAR，奖励类型 EQUIPMENT/ITEM 已支持）
GEAR_DROPS = {3: [4001], 4: [4002], 6: [4003], 8: [4004], 10: [4005, 300002], 12: [300005], 14: [300009], 15: [300013, 4001],
              17: [300017, 4002], 20: [300000, 4003], 22: [300006], 24: [300010], 25: [300014, 4004], 27: [300018, 4005], 30: [300003]}
FRAG_DROPS = {10: 3, 15: 3, 20: 5, 25: 5, 30: 8}    # 首领/卡点首通：沧祈、绮萝、岑岳、漫画家碎片各 N（未拥有者可攒合成）


def stage_kind(s):
    return '首领' if s % 10 == 0 else '卡点' if s % 10 == 5 else '普通'


class Player:
    def __init__(self, starter):
        self.res = {k: 0 for k in D.RES}
        for r in B.rows('player_bootstrap_item_config'):
            self.res[D.KEY[int(r['item_id'])]] += int(r['quantity'])
        self.xp = 0
        self.buildings = []        # [bid, lv]
        self.builds_done = 0
        self.ach_done = set()
        self.npcs = {starter: 1}
        self.frags = {3002: 0, 3003: 0, 400000: 0, 3001: 0}
        self.gear_bag = []          # [eid, lv]
        self.stage = 0
        self.slots_open = 0
        self.purify_used = 0
        self.log = []
        self.upgrades_today = 0
        self.builds_today = 0
        self.work_h = 24.0           # 初始工作时间 86400 秒
        self.week_up = self.week_build = 0
        self.week_done = set()

    @property
    def level(self):
        return D.level_of(self.xp)

    def afford(self, cost):
        g, w, s, i = cost
        return self.res['gold'] >= g and self.res['wood'] >= w and self.res['stone'] >= s and self.res['iron'] >= i

    def pay(self, cost):
        for k, v in zip(('gold', 'wood', 'stone', 'iron'), cost):
            self.res[k] -= v


def home_slots(level):
    return sum(1 for s in D.SLOTS if s['scene'] == 1 and s['lv'] <= level)


def home_slot_price(index):
    ss = sorted([s for s in D.SLOTS if s['scene'] == 1], key=lambda s: (s['lv'], -s['x'], s['y']))
    return ss[index]


def _produce(p, online_h, sessions, coverage):
    cyc = CYCLES_ONLINE(online_h)
    produced = {k: 0.0 for k in D.RES}
    consumed = {k: 0.0 for k in D.RES}
    raw = [b for b in p.buildings if D.LEVELS[(b[0], b[1])]['inp'] is None]
    proc = [b for b in p.buildings if D.LEVELS[(b[0], b[1])]['inp'] is not None]
    for bid, lv in raw + proc:
        d = D.LEVELS[(bid, lv)]
        res, amt = d['out']
        full = (amt * cyc + d['storage'] * sessions) * coverage
        if d['inp']:
            ires, iamt = d['inp']
            avail = p.res[ires] + produced[ires] - consumed[ires] - INPUT_RESERVE.get(ires, 0)
            batches = max(0.0, min(full / amt, avail / iamt))
            consumed[ires] += batches * iamt
            full = batches * amt
        produced[res] += full
    return produced, consumed


def produce_day(p, online_h, sessions):
    """一天产出：在线按 180 秒周期满速，离线回来时每栋最多收取满仓量。
    全局工作时间：1 小时工作时间需要「建筑数」份燃料（自动续费每栋每小时 1 份）；当天产出的面包可当天用于续费。"""
    n = len(p.buildings)
    coverage = 1.0
    for _ in range(4):
        produced, consumed = _produce(p, online_h, sessions, coverage)
        if n == 0:
            break
        fuel_items = sum(p.res[k] + produced[k] - consumed[k] for k in ('bread', 'grilled_meat', 'grilled_fish'))
        hours = min(24.0, p.work_h + fuel_items / n)
        coverage = hours / 24.0
    produced, consumed = _produce(p, online_h, sessions, coverage)
    if n:
        need_h = 24.0 * coverage
        from_clock = min(p.work_h, need_h)
        p.work_h -= from_clock
        items = (need_h - from_clock) * n
        for k in ('bread', 'grilled_meat', 'grilled_fish'):
            avail = p.res[k] + produced[k] - consumed[k]
            t = min(avail, items)
            consumed[k] += t
            items -= t
    for k in D.RES:
        p.res[k] += int(produced[k]) - int(consumed[k])
    return produced, consumed, coverage


def team_units(p, party_size):
    owned = sorted(p.npcs, key=lambda n: [3002, 3003, 3001, 400000].index(n))[:party_size]
    slot_of = {3002: 0, 3003: 1, 3001: 2, 400000: 3}
    units = []
    for n in owned:
        hp, atk, df, spd = (D.NPC_STATS_V3 if p.rules == 'v2' else B.NPC_STATS)[(n, p.npcs[n])]
        for eid, lv in p.gear_of.get(n, []):
            h, a, dd, s = (D.EQ_STATS_V3 if p.rules == 'v2' else B.EQ_STATS)[(eid, lv)]
            hp += h; atk += a; df += dd; spd += s
        units.append(Unit(B.NPCS[n]['name'], 'F', slot_of[n], hp, atk, df, spd, [SK(k) for k in NPC_SKILLS[n]]))
    return units


def party_size(stage_cleared, rules='v2'):
    if rules == 'formal':
        return 3
    return 3 + (stage_cleared >= 6) + (stage_cleared >= 15)   # 第 5、6 人等新角色就绪后再开


def assign_gear(p):
    """把背包装备按品质优先分给队伍（输出位优先）。"""
    order = sorted(p.npcs, key=lambda n: [3002, 3003, 3001, 400000].index(n))
    p.gear_of = {n: [] for n in order}
    qrank = {'COMMON': 0, 'FINE': 1, 'EXCELLENT': 2, 'EPIC': 3, 'LEGENDARY': 4}
    bag = sorted(p.gear_bag, key=lambda g: (-qrank[B.EQUIP[g[0]]['quality']], -g[1]))
    for g in bag:
        typ = B.EQUIP[g[0]]['equipment_type']
        for n in order:
            if all(B.EQUIP[x[0]]['equipment_type'] != typ for x in p.gear_of[n]):
                p.gear_of[n].append(g)
                break


def simulate(enemy_table, rules='v2', starter=3002, days=DAYS, verbose=False):
    p = Player(starter)
    p.rules = rules
    p.gear_of = {}
    p.draws = 0
    p.pity = 0
    p.gacha_npcs = []
    p.slots_unlocked = 0
    p.main_done = set()
    timeline = []
    for day in range(1, days + 1):
        online = 1.0 if day == 1 else D.ONLINE_H
        sessions = 2 if day == 1 else D.SESSIONS
        p.upgrades_today = p.builds_today = 0
        start = copy.deepcopy(p.res)
        start_xp = p.xp
        prod = cons = None
        cov = 1.0
        afk = 0
        p.once_gold = p.once_dia = 0
        if rules == 'v2':
            gifts = []
            if day == 1:
                gifts.append(D.LAUNCH_MAIL_V3)
            if day in D.SIGNIN_V3:
                gifts.append(D.SIGNIN_V3[day])
            for g in gifts:
                for k, v in g.items():
                    if k == 'equipment':
                        p.gear_bag.append([v, 1])
                    else:
                        p.res[k] += v
                        if k == 'gold':
                            p.once_gold += v
                        if k == 'diamond':
                            p.once_dia += v
        if p.stage > 0:
            if rules == 'v2':
                afk = int((D.AFK_BASE_V3 + D.AFK_PER_V3 * p.stage) * 60 * min(D.AFK_H, D.SESSIONS * D.AFK_MAX_H_V3) * (1 if day > 1 else 0.4))
            else:
                afk = int((int(B.MODE['afk_base_quantity']) + int(B.MODE['afk_quantity_per_stage']) * p.stage) * 60 * (D.AFK_H if day > 1 else 8))
            p.res['gold'] += afk
        # 出售：保留 3000 木/石/铁，超出部分卖，受每日 1000 上限
        sale_gold = 0
        sold = {k: 0 for k in D.SALE_DAILY}
        for k, (lot, gold) in D.SALE_DAILY.items():
            q = min(D.SALE_LIMIT, max(0, p.res[k] - 500)) // lot * lot
            sold[k] += q
            p.res[k] -= q
            sale_gold += q // lot * gold
        p.res['gold'] += sale_gold
        spent = {k: 0 for k in ('gold', 'wood', 'stone', 'iron', 'diamond', 'purification_agent')}

        def spend(cost):
            p.pay(cost)
            for k, v in zip(('gold', 'wood', 'stone', 'iron'), cost):
                spent[k] += v

        done = set()
        task_xp = 0
        if day % 7 == 1:
            p.week_up = p.week_build = 0

        def settle_tasks():
            """任务一完成就结算（与正式任务系统一致：达成即可领取）。"""
            nonlocal task_xp
            u, bt = p.upgrades_today, p.builds_today
            p_week_up, p_week_build = p.week_up + u, p.week_build + bt
            awards = [('d1', u >= 1, 100, 0), ('d2', u >= 2, 200, 0), ('d3', u >= 3, 300, 0),
                      ('w3', p_week_up >= 3, 500, 0), ('w2', p_week_build >= 2, 200, 0)]
            if rules == 'v2':
                n_of = lambda key: sum(1 for b in p.buildings if D.LEVELS[(b[0], b[1])]['out'][0] == key)
                collects = sessions + 2
                for code, nm, typ, item, cnt, xp, gold in D.DAILY_TASKS_V3:
                    ok = (bt >= cnt) if typ == 'BUILDING_COMPLETION' else (n_of(item) * collects >= cnt and _round >= 8)
                    awards.append((code, ok, xp, gold))
            for key, ok, xp, gold in awards:
                wk = key.startswith('w')
                tag = (key, day // 7) if wk else key
                if ok and tag not in done and not (wk and tag in p.week_done):
                    done.add(tag)
                    if wk:
                        p.week_done.add(tag)
                    p.xp += xp
                    task_xp += xp
                    p.res['gold'] += gold
            if rules == 'v2':
                for code, nm, typ, n, xp, gold, dia in D.MAIN_QUESTS_V3:
                    have = p.builds_done if typ == 'BUILDING_COMPLETION' else len(p.buildings)
                    if code not in p.main_done and have >= n:
                        p.main_done.add(code)
                        p.xp += xp
                        task_xp += xp
                        p.res['gold'] += gold
                        p.res['diamond'] += dia
                        p.once_gold += gold
                        p.once_dia += dia

        _round = 0
        for _round in range(16):
            if _round == 8:
                prod, cons, cov = produce_day(p, online, sessions)
                for k, (lot, gold) in D.SALE_DAILY.items():
                    q = min(D.SALE_LIMIT - sold[k], max(0, p.res[k] - 500)) // lot * lot
                    sold[k] += q
                    p.res[k] -= q
                    sale_gold += q // lot * gold
                    p.res['gold'] += q // lot * gold
            settle_tasks()
            lvl = p.level
            # 开地 + 建造
            for bid, need in BUILD_ORDER[len(p.buildings):]:
                cfg = D.BCFG[bid]
                if lvl < max(need, int(cfg['unlock_level'])):
                    break
                if len(p.buildings) >= home_slots(lvl):
                    break
                slot = home_slot_price(len(p.buildings))
                price = slot['price'] if slot['mode'] == 'GOLD' else 0
                place = D.PLACE[TERRAIN[bid]]['cost']
                cost = D.LEVELS[(bid, 1)]['cost']
                total = (cost[0] + place[0] + price, cost[1] + place[1], cost[2] + place[2], cost[3] + place[3])
                if not p.afford(total):
                    break
                spend(total)
                p.buildings.append([bid, 1])
                p.builds_done += 1
                p.builds_today += 1
                settle_tasks()
            # 升级建筑：便宜的先升
            cands = sorted([b for b in p.buildings if b[1] < D.max_level(b[0])], key=lambda b: sum(D.LEVELS[(b[0], b[1] + 1)]['cost']))
            for b in cands:
                nxt = D.LEVELS[(b[0], b[1] + 1)]
                if rules == 'formal' and nxt['src'] != '正式':
                    continue
                if b[1] + 1 >= 4 and p.level < (10 if b[1] + 1 == 4 else 15):
                    continue
                if p.afford(nxt['cost']):
                    spend(nxt['cost'])
                    b[1] += 1
                    p.xp += nxt['xp']
                    p.upgrades_today += 1
                    settle_tasks()
        p.week_up += p.upgrades_today
        p.week_build += p.builds_today
        # 角色与装备养成：剩余金币 55% 角色、45% 装备
        assign_gear(p)
        budget = p.res['gold']
        npc_budget, eq_budget = int(budget * 0.55), int(budget * 0.45)
        team = sorted(p.npcs, key=lambda n: [3002, 3003, 3001, 400000].index(n))[:party_size(p.stage, rules)]
        changed = True
        while changed:
            changed = False
            for n in sorted(team, key=lambda n: p.npcs[n]):
                to = p.npcs[n] + 1
                if to > 100:
                    continue
                cost = D.npc_gold(to)
                if to in D.BREAK_NEW:
                    need = D.BREAK_NEW[to] if rules == 'v2' else B_FORMAL_BREAK(n, to)
                    if p.frags.get(n, 0) < need:
                        continue
                if cost <= npc_budget:
                    if to in D.BREAK_NEW:
                        p.frags[n] -= D.BREAK_NEW[to] if rules == 'v2' else B_FORMAL_BREAK(n, to)
                    npc_budget -= cost
                    p.res['gold'] -= cost
                    spent['gold'] += cost
                    p.npcs[n] = to
                    changed = True
        changed = True
        while changed:
            changed = False
            pieces = sorted([g for n in team for g in p.gear_of.get(n, [])], key=lambda g: g[1])
            for g in pieces:
                owner = [n for n in team if g in p.gear_of.get(n, [])][0]
                to = g[1] + 1
                if to > p.npcs[owner] or to > 100 or to in (20, 40, 60, 80):   # 装备突破需同名件，v2 暂不计
                    continue
                cost = D.eq_gold(to)
                metal = GEAR_METAL_PER_LEVEL * to if rules == 'v2' else 0
                if cost <= eq_budget and p.res['metal'] >= metal:
                    p.res['metal'] -= metal
                    eq_budget -= cost
                    p.res['gold'] -= cost
                    spent['gold'] += cost
                    g[1] = to
                    changed = True
        # 召唤：彩墨够五连就抽；每 GACHA_PITY 抽必得一名传说角色（保底），其余按奖池期望折算资源
        drew = 0
        if rules == 'v2':
            tw = sum(x[4] for x in D.GACHA_POOL_V3)
            while p.res['diamond'] >= D.GACHA_FIVE:
                p.res['diamond'] -= D.GACHA_FIVE
                spent['diamond'] += D.GACHA_FIVE
                for _ in range(5):
                    p.draws += 1
                    drew += 1
                    p.pity += 1
                    if p.pity >= D.GACHA_PITY:
                        p.pity = 0
                        cand = [n for n in D.GACHA_LEG_CANDIDATES if n not in p.npcs]
                        if cand:
                            p.npcs[cand[0]] = 1
                            p.gacha_npcs.append((day, p.draws, cand[0]))
                        else:
                            n = min(D.GACHA_LEG_CANDIDATES, key=lambda n: p.npcs[n])
                            p.frags[n] = p.frags.get(n, 0) + 20
                        continue
                    for nm, typ, key, q, w in D.GACHA_POOL_V3:
                        share = w / tw
                        if typ == 'ITEM':
                            if str(key).startswith('frag_'):
                                n = int(key[5:])
                                p.frags[n] = p.frags.get(n, 0) + q * share
                            else:
                                p.res[key] += q * share
                for k in ('gold', 'wood', 'stone', 'iron', 'diamond'):
                    p.res[k] = int(p.res[k])
        # 闯关：开放后逐关挑战，打不过就停；每次挑战（含失败）扣体力，剩余体力用于挂机加速
        cleared_today = []
        adv_open = (p.level >= 5) if rules == 'v2' else True
        stamina = (100 + 12 if day == 1 else D.DAY_STAMINA) if rules == 'v2' else 10 ** 6
        cost = D.STAGE_STAMINA if rules == 'v2' else 1
        while adv_open and p.stage + 1 in enemy_table and stamina >= cost:
            stamina -= cost
            assign_gear(p)
            fr = team_units(p, party_size(p.stage, rules))
            en = [Unit(str(e[1]), 'E', e[0], e[3], e[4], e[5], e[6], [SK(k) for k in ENEMY_SKILLS[e[1]]]) for e in enemy_table[p.stage + 1]]
            r = battle(fr, en, 200)
            if not r['win']:
                break
            p.stage += 1
            cleared_today.append((p.stage, r['rounds']))
            if rules == 'v2':
                for eid in GEAR_DROPS.get(p.stage, []):
                    p.gear_bag.append([eid, 1])
                for n in (3002, 3003, 3001, 400000):
                    p.frags[n] = p.frags.get(n, 0) + FRAG_DROPS.get(p.stage, 0)
                g, x, dia = FIRST_CLEAR(p.stage)
                p.res['gold'] += g
                p.res['diamond'] += dia
                p.once_gold += g
                p.once_dia += dia
            else:
                for item, q, scope in B.STAGE_REWARDS.get(p.stage, []):
                    p.res[D.KEY[item]] += q
        acc_n = acc_gold = 0
        if rules == 'v2' and adv_open and p.stage > 0:
            acc_n = stamina // D.ACC_STAMINA
            per = (D.AFK_BASE_V3 + D.AFK_PER_V3 * p.stage) * 60 * D.AFK_MAX_H_V3
            acc_gold = acc_n * per
            p.res['gold'] += acc_gold
            stamina -= acc_n * D.ACC_STAMINA
        timeline.append(dict(day=day, level=p.level, xp=p.xp, task_xp=task_xp, stage=p.stage, cleared=cleared_today,
                             npcs=dict(p.npcs), gear=sorted([tuple(g) for g in p.gear_bag]), gear_of={n: [tuple(g) for g in v] for n, v in p.gear_of.items()}, frags=dict(p.frags), buildings=[tuple(b) for b in p.buildings],
                             res=dict(p.res), start=start, afk=afk, sale=sale_gold, spent=spent, coverage=cov, upgrades=p.upgrades_today,
                             builds=p.builds_today, prod=prod, acc_n=acc_n, acc_gold=acc_gold, once_gold=p.once_gold, once_dia=p.once_dia, draws=p.draws, drew=drew, gacha_npcs=list(p.gacha_npcs), stamina_left=stamina if rules == 'v2' else 0))
        if verbose:
            print(day, 'Lv', p.level, 'xp', p.xp, 'stage', p.stage, cleared_today[-1:] if cleared_today else '', 'npcs', p.npcs,
                  'bld', len(p.buildings), 'avgLv %.1f' % (sum(b[1] for b in p.buildings) / max(1, len(p.buildings))),
                  'gold', p.res['gold'], 'afk', afk, 'gear', [g[1] for g in p.gear_bag][:6])
    return timeline


def B_FORMAL_BREAK(npc, to):
    from design_v2 import BREAK_FORMAL
    return BREAK_FORMAL.get((npc, to), 999)


def FIRST_CLEAR(stage):
    """建议首通奖励（FIRST_CLEAR 额外）：金币、经验（DEV，不计入）、彩墨。"""
    kind = stage_kind(stage)
    gold = 150 + 60 * stage
    dia = 100 if kind == '首领' else 30 if kind == '卡点' else 0
    return gold, 0, dia          # 首通不再给经验（改由每日任务提供）


if __name__ == '__main__':
    sys.stdout.reconfigure(encoding='utf-8')
    import stages_v2
    simulate(stages_v2.current_table(), rules='formal', verbose=True, days=4)
