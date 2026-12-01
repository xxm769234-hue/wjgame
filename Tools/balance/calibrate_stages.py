# -*- coding: utf-8 -*-
"""校准 30 关敌人强度：以「目标通关日」当天典型账号的真实队伍（角色等级、装备强化、人数）为基准，
用 battle_sim 二分查找敌人倍率 k。普通关取可通关倍率的 85%（略低于当天实力，可提前打过），
卡点/首领关取 99%（当天刚好打过、前一天大概率打不过）。经济与关卡进度互相影响，迭代到稳定。"""
import json
import sys

import economy_sim as E
import stages_v2 as S
from battle_sim import Unit, SK, ENEMY_SKILLS, battle

TARGET_DAY = {1: 1, 2: 1, 3: 1, 4: 2, 5: 2, 6: 2, 7: 2, 8: 3, 9: 3, 10: 3, 11: 4, 12: 4, 13: 4, 14: 4, 15: 5, 16: 5, 17: 6, 18: 6, 19: 6, 20: 7,
              21: 8, 22: 8, 23: 8, 24: 9, 25: 10, 26: 11, 27: 11, 28: 12, 29: 12, 30: 14}
FACTOR = {'普通': 0.85, '卡点': 0.99, '首领': 0.99}


class Snap:
    """把仿真某天结束时的队伍状态包装成 team_units 可用的对象。"""
    def __init__(self, d):
        self.npcs = d['npcs']
        self.rules = 'v2'
        self.gear_of = {n: [list(g) for g in v] for n, v in d['gear_of'].items()}


ROUND_LIMIT = {'普通': 12, '卡点': 25, '首领': 25}


def win(snap, party, stage, T, k):
    fr = E.team_units(snap, party)
    en = [Unit(str(e[1]), 'E', e[0], e[3], e[4], e[5], e[6], [SK(x) for x in ENEMY_SKILLS[e[1]]]) for e in S.enemy_units_spec(stage, T, k)]
    r = battle(fr, en, 200)
    return r['win'] and r['rounds'] <= ROUND_LIMIT[E.stage_kind(stage)]


def calibrate(verbose=True):
    """逐关顺序校准：校准第 s 关时，前 s−1 关已定稿，第 s 关及以后设为打不过；
    仿真到目标日当天结束时取真实队伍，二分出可通关倍率。这样经济与关卡进度始终自洽、不会来回震荡。"""
    fixed, params = {}, {}
    wall = lambda st: S.enemy_units_spec(st, 1, 60.0)
    for s in range(1, 31):
        table = dict(fixed)
        for t in range(s, 31):
            table[t] = wall(t)
        tl = E.simulate(table, rules='v2', days=TARGET_DAY[s])
        d = tl[-1]
        snap = Snap(d)
        party = E.party_size(s - 1)
        team = sorted(snap.npcs, key=lambda n: [3002, 3003, 3001, 400000].index(n))[:party]
        T = sum(snap.npcs[n] for n in team) / len(team)
        lo, hi = 0.02, 8.0
        for _ in range(24):
            mid = (lo + hi) / 2
            if win(snap, party, s, T, mid):
                lo = mid
            else:
                hi = mid
        k = lo * FACTOR[E.stage_kind(s)]
        params[s] = (T, k)
        fixed[s] = S.enemy_units_spec(s, T, k)
        if verbose:
            print('第%d关 目标第%d天 队伍%s 强度等级%.1f 倍率%.3f' % (s, TARGET_DAY[s], d['npcs'], T, k), flush=True)
    tl = E.simulate(fixed, rules='v2')
    return fixed, params, tl


if __name__ == '__main__':
    sys.stdout.reconfigure(encoding='utf-8')
    table, params, tl = calibrate()
    got = {}
    for d in tl:
        for st, rnd in d['cleared']:
            got[st] = (d['day'], rnd)
    print('实际通关日', ' '.join('%d:%s' % (s, got.get(s, ('-',))[0]) for s in range(1, 31)))
    json.dump({'table': {str(k): v for k, v in table.items()}, 'params': {str(k): v for k, v in params.items()}},
              open('stages_v2_calibrated.json', 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    for d in tl:
        print(d['day'], 'Lv', d['level'], 'stage', d['stage'], d['cleared'], d['npcs'], 'gold', d['res']['gold'], 'afk', d['afk'])
