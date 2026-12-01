# -*- coding: utf-8 -*-
import sys
sys.stdout.reconfigure(encoding='utf-8')
sys.path.insert(0, '.')
import baseline as B
from battle_sim import Unit, SK, NPC_SKILLS, ENEMY_SKILLS, battle

SLOTS_FOR = {3002: 0, 3003: 1, 3001: 2, 400000: 3}


def friend(npc, lv, gear_q=None, gear_lv=1, slot=None):
    hp, atk, df, spd = B.NPC_STATS[(npc, lv)]
    if gear_q:
        for e in B.gear_ids(gear_q):
            h, a, d, s = B.EQ_STATS[(e, gear_lv)]
            hp += h; atk += a; df += d; spd += s
    return Unit(B.NPCS[npc]['name'], 'F', SLOTS_FOR[npc] if slot is None else slot, hp, atk, df, spd, [SK(k) for k in NPC_SKILLS[npc]])


def enemies(stage, table=None):
    out = []
    for slot, eid, lv, hp, atk, df, spd in (table or B.STAGE_ENEMIES)[stage]:
        out.append(Unit(str(eid), 'E', slot, hp, atk, df, spd, [SK(k) for k in ENEMY_SKILLS[eid]]))
    return out


def min_level(stage, team, gear_q=None, gear_ratio=0.0, table=None):
    for lv in range(1, 101):
        gl = max(1, int(lv * gear_ratio)) if gear_q else 1
        fr = [friend(n, lv, gear_q, gl) for n in team]
        r = battle(fr, enemies(stage, table))
        if r['win']:
            return lv, r
    return None, None


if __name__ == '__main__':
    teams = {'男主沧祈单人': [3002], '女主绮萝单人': [400000], '沧祈+岑岳': [3002, 3003], '绮萝+岑岳': [400000, 3003], '沧祈+岑岳+绮萝': [3002, 3003, 400000]}
    for st in range(1, 6):
        for name, team in teams.items():
            lv, r = min_level(st, team)
            lv2, r2 = min_level(st, team, 'COMMON', 1.0)
            print(st, name, '无装最低', lv, r and r['rounds'], '| 普通套(强化=角色级)最低', lv2, r2 and r2['rounds'])
