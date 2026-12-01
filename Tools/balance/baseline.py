# -*- coding: utf-8 -*-
"""读取 V173 正式配置快照（Docs/数值设计/基线_V173_20261125）。"""
import csv
import json
import os

ROOT = os.path.join(os.path.dirname(__file__), '..', '..', 'Docs', '数值设计', '基线_V173_20261125')


def rows(name):
    with open(os.path.join(ROOT, name + '.csv'), encoding='utf-8-sig') as f:
        return list(csv.DictReader(f))


ACTIVE_MODE = '5'
NPC_STATS = {}
for r in rows('npc_level_attribute_config'):
    NPC_STATS[(int(r['npc_id']), int(r['level']))] = (int(r['health']), int(r['attack']), int(r['defense']), int(r['speed']))
EQ_STATS = {}
for r in rows('equipment_level_attribute_config'):
    EQ_STATS[(int(r['equipment_id']), int(r['level']))] = (int(r['health_bonus']), int(r['attack_bonus']), int(r['defense_bonus']), int(r['speed_bonus']))
EQUIP = {int(r['equipment_id']): r for r in rows('equipment_config')}
NPCS = {int(r['npc_id']): r for r in rows('npc_config')}
GOLD_CURVE = {}
for r in rows('upgrade_gold_curve_level'):
    GOLD_CURVE[(int(r['curve_id']), int(r['target_level']))] = int(r['gold_cost'])
STAGE_ENEMIES = {}
for r in rows('idle_adventure_stage_enemy_config'):
    if r['mode_config_id'] == ACTIVE_MODE:
        STAGE_ENEMIES.setdefault(int(r['stage']), []).append(
            (int(r['slot_index']), int(r['enemy_id']), int(r['level']), int(r['health']), int(r['attack']), int(r['defense']), int(r['speed'])))
STAGE_REWARDS = {}
for r in rows('idle_adventure_stage_reward_config'):
    if r['mode_config_id'] == ACTIVE_MODE:
        STAGE_REWARDS.setdefault(int(r['stage']), []).append((int(r['item_id']), int(r['quantity']), r['grant_scope']))
MODE = [r for r in rows('idle_adventure_mode_config') if r['mode_config_id' if 'mode_config_id' in r else 'id'] == ACTIVE_MODE][0]
FORMAL_RULES = json.load(open(os.path.join(ROOT, 'equipment_formal_rules.json'), encoding='utf-8'))

# 品质：稳定编码 → 当前展示名
QUALITY_NAME = {'COMMON': '普通', 'FINE': '优秀', 'EXCELLENT': '稀有', 'EPIC': '史诗', 'LEGENDARY': '传说'}
SLOT_SET = {'COMMON': [4001, 4002, 4003, 4004, 4005]}
for q in ('FINE', 'EXCELLENT', 'EPIC', 'LEGENDARY'):
    SLOT_SET[q] = {}
for eid, r in EQUIP.items():
    if r['quality'] != 'COMMON':
        SLOT_SET[r['quality']][r['equipment_type']] = eid


def gear_ids(quality, slots=('WEAPON', 'HELMET', 'ARMOR', 'BOOTS', 'GLOVES')):
    if quality == 'COMMON':
        m = {EQUIP[e]['equipment_type']: e for e in SLOT_SET['COMMON']}
    else:
        m = SLOT_SET[quality]
    return [m[s] for s in slots if s in m]
