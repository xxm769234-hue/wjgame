# -*- coding: utf-8 -*-
"""闯关战斗简化仿真：按后端 IdleAdventureCombatEngine（V173 工作区源码）的规则复现。

已复现：
- 每回合按有效速度降序行动；同速我方先、再按槽位。
- 技能按槽位顺序取第一个冷却完毕且有合法目标的技能，否则普攻（倍率 1.0）。
- 伤害 = max(0, 攻 − 防) × 技能倍率 × (1 + 增伤合计)，向下取整后最低 1、不超过剩余生命。
- 单体目标：敌方前排（槽位 0~2）有人时只打前排，优先同一行，再按槽位。
- 目标模式 SINGLE / ALL / ORDERED_GROUPS（取第一个仍有存活目标的组）。
- 治疗 TARGET_MAX_HEALTH_RATE：目标最大生命 × 倍率；单体治疗选当前生命最低者；只对未满血目标施放。
- 冷却：施放后设为冷却回合数，每回合结束 −1；初始冷却 0（第 1 回合即可施放）。
- 回合上限 1000，到达判负。

近似（快照未含 buff 配置表，按旧版 V16 默认值假设，结论需真实引擎复核）：
- 「战意/强化」类增益：普通伤害 +15%，持续 3 回合；「破甲」类减益：防御 −5，持续 2 回合；同 buff 刷新不叠加。
- 未计属性克制（第 5 版克制关系不在快照内）。
"""
from dataclasses import dataclass, field

FOCUS = ('FOCUS', 0.15, 3)
ARMOR_BREAK = ('ARMOR_BREAK', 5, 2)


@dataclass
class Skill:
    key: str
    effect: str          # DAMAGE / HEAL / BUFF
    side: str            # OPPONENT / ALLY / SELF
    mode: str            # SINGLE / ALL / ORDERED_GROUPS
    cooldown: int
    mult: float = 0.0
    groups: tuple = ()
    heal_rate: float = 0.0
    buff: tuple = None   # 施加给目标的 buff
    remaining: int = 0


@dataclass
class Unit:
    name: str
    side: str
    slot: int
    hp: int
    atk: int
    df: int
    spd: int
    skills: list = field(default_factory=list)
    cur: int = 0
    buffs: dict = field(default_factory=dict)   # key -> [value, rounds]

    def __post_init__(self):
        self.cur = self.hp

    @property
    def alive(self):
        return self.cur > 0

    def eff_def(self):
        d = self.df - (self.buffs['ARMOR_BREAK'][0] if 'ARMOR_BREAK' in self.buffs else 0)
        return max(0, d)

    def dmg_bonus(self):
        return self.buffs['FOCUS'][0] if 'FOCUS' in self.buffs else 0.0


def SK(key):
    """第 5 版（ACTIVE）技能。"""
    table = {
        'crushing_blow_3002': Skill('crushing_blow_3002', 'DAMAGE', 'OPPONENT', 'ORDERED_GROUPS', 3, 1.5, ((0, 1, 2), (3, 4, 5))),
        'power_strike_3002': Skill('power_strike_3002', 'DAMAGE', 'OPPONENT', 'ALL', 2, 1.35),
        'crushing_blow_3003': Skill('crushing_blow_3003', 'DAMAGE', 'OPPONENT', 'ORDERED_GROUPS', 3, 1.5, ((0, 3), (1, 4), (2, 5))),
        'battle_focus_strike_3003': Skill('battle_focus_strike_3003', 'DAMAGE', 'OPPONENT', 'SINGLE', 3, 1.0),
        'battle_focus_3001': Skill('battle_focus_3001', 'BUFF', 'SELF', 'SINGLE', 3, buff=FOCUS),
        'power_strike_3001': Skill('power_strike_3001', 'DAMAGE', 'OPPONENT', 'SINGLE', 2, 1.35),
        'single_heal_qiluo': Skill('single_heal_qiluo', 'HEAL', 'ALLY', 'SINGLE', 2, heal_rate=0.30),
        'group_heal_qiluo': Skill('group_heal_qiluo', 'HEAL', 'ALLY', 'ALL', 4, heal_rate=0.30),
        # 敌方
        'power_strike': Skill('power_strike', 'DAMAGE', 'OPPONENT', 'SINGLE', 2, 1.35),
        'crushing_blow': Skill('crushing_blow', 'DAMAGE', 'OPPONENT', 'SINGLE', 3, 1.5),
        'battle_focus': Skill('battle_focus', 'BUFF', 'SELF', 'SINGLE', 3, buff=FOCUS),
        'armor_break': Skill('armor_break', 'BUFF', 'OPPONENT', 'SINGLE', 3, buff=ARMOR_BREAK),
    }
    s = table[key]
    return Skill(**{k: getattr(s, k) for k in s.__dataclass_fields__})


NPC_SKILLS = {
    3001: ['battle_focus_3001', 'power_strike_3001'],
    3002: ['crushing_blow_3002', 'power_strike_3002'],
    3003: ['crushing_blow_3003', 'battle_focus_strike_3003'],
    400000: ['single_heal_qiluo', 'group_heal_qiluo'],
}
ENEMY_SKILLS = {16114: ['power_strike'], 16113: ['crushing_blow'], 16115: ['battle_focus'],
                # 候选新敌人（复用现有技能）
                16116: ['armor_break'], 16117: ['crushing_blow'], 16118: ['power_strike']}


def row_priority(actor_row, target_row):
    # 与引擎 rowPriority 一致：同行优先，其次更靠前的行，最后更靠后的行
    if target_row == actor_row:
        return 0
    if target_row < actor_row:
        return actor_row - target_row
    return 10 + target_row - actor_row


def pick_single(actor, cands):
    front = [t for t in cands if t.slot < 3]
    pool = front if front else cands
    return min(pool, key=lambda t: (row_priority(actor.slot % 3, t.slot % 3), t.slot))


def targets_for(skill, actor, allies, foes):
    if skill.side == 'SELF':
        cands = [actor]
    elif skill.side == 'ALLY':
        cands = [u for u in allies if u.alive]
    else:
        cands = [u for u in foes if u.alive]
    if skill.effect == 'HEAL':
        cands = [u for u in cands if u.cur < u.hp]
    if skill.effect == 'BUFF':
        cands = [u for u in cands if skill.buff[0] not in u.buffs]
    if not cands:
        return []
    if skill.mode == 'SINGLE':
        if skill.effect == 'HEAL':
            return [min(cands, key=lambda t: (t.cur, 0 if t is actor else 1, 0 if t.slot >= 3 else 1, t.slot))]
        if skill.side == 'SELF':
            return [cands[0]]
        return [pick_single(actor, cands)]
    if skill.mode == 'ALL':
        return sorted(cands, key=lambda t: t.slot)
    if skill.mode == 'ORDERED_GROUPS':
        for g in skill.groups:
            sel = [t for t in cands if t.slot in g]
            if sel:
                return sel
    return []


def act(actor, allies, foes, log):
    for s in sorted(actor.skills, key=lambda s: actor.skills.index(s)):
        if s.remaining > 0:
            continue
        tg = targets_for(s, actor, allies, foes)
        if not tg:
            continue
        apply(actor, s, tg, log)
        s.remaining = s.cooldown
        return
    live = [u for u in foes if u.alive]
    if live:
        apply(actor, None, [pick_single(actor, live)], log)


def apply(actor, skill, targets, log):
    effect = skill.effect if skill else 'DAMAGE'
    mult = skill.mult if skill else 1.0
    for t in targets:
        if effect == 'DAMAGE':
            base = max(0, actor.atk - t.eff_def())
            d = int(base * mult * (1 + actor.dmg_bonus()))
            d = min(max(1, d), t.cur)
            t.cur -= d
            log['dmg_' + actor.side] += d
        elif effect == 'HEAL':
            h = min(int(t.hp * skill.heal_rate), t.hp - t.cur)
            t.cur += h
            log['heal_' + actor.side] += h
        elif effect == 'BUFF':
            k, v, r = skill.buff
            t.buffs[k] = [v, r]


def battle(friends, enemies, max_rounds=1000):
    log = {'dmg_F': 0, 'dmg_E': 0, 'heal_F': 0, 'heal_E': 0}
    for rnd in range(1, max_rounds + 1):
        order = sorted([u for u in friends + enemies if u.alive], key=lambda u: (-u.spd, 0 if u.side == 'F' else 1, u.slot))
        for u in order:
            if not u.alive:
                continue
            allies, foes = (friends, enemies) if u.side == 'F' else (enemies, friends)
            if not any(f.alive for f in foes):
                break
            act(u, allies, foes, log)
        for u in friends + enemies:
            for s in u.skills:
                if s.remaining > 0:
                    s.remaining -= 1
            for k in list(u.buffs):
                u.buffs[k][1] -= 1
                if u.buffs[k][1] <= 0:
                    del u.buffs[k]
        if not any(e.alive for e in enemies):
            return dict(win=True, rounds=rnd, alive=sum(f.alive for f in friends),
                        hp_left=sum(f.cur for f in friends) / max(1, sum(f.hp for f in friends)), **log)
        if not any(f.alive for f in friends):
            return dict(win=False, rounds=rnd, alive=0, hp_left=0.0,
                        enemy_hp_left=sum(e.cur for e in enemies) / max(1, sum(e.hp for e in enemies)), **log)
    return dict(win=False, rounds=max_rounds, alive=sum(f.alive for f in friends), hp_left=0.0, timeout=True, **log)
