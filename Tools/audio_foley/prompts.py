# -*- coding: utf-8 -*-
"""每段攻击动画的 Foley 声音描述（英文、简短：声音来源 + 材质 + 动作）。依据渲染出的画面与特效编写。"""

NEG = 'music, speech, narration, singing, voices, background chatter, crowd, distortion, clipping, ambience noise'

PROMPTS = {
    # 剑士：钢剑挥砍 + 剑气
    'Swordsman_NormalAttack_02': 'Two fast steel sword slashes, sharp blade whooshes with a bright wind arc, a hard metallic hit and spark crackle on the second strike, cloth flutter, dry close recording.',
    'Swordsman_SkillAttack_03': 'A spinning steel sword combo, three powerful sweeping blade whooshes with heavy wind arcs, a sharp metallic impact and spark burst at the end, cloth flutter, dry close recording.',
    'Swordsman_SkillAttack_01': 'A long sword combo: quick steel slashes, a charged piercing thrust with a crackling energy beam, a leap and a huge final crescent slash whoosh with a heavy impact, cloth flutter, dry close recording.',
    # 炼金术士：魔法弹 + 爆炸 / 法阵增益
    'Alchemist_NormalAttack_01': 'A small magic orb is thrown with a light whoosh, it flies and hits with a bright magical pop, then a soft purple smoke burst and fizzing sparkles, dry close recording.',
    'Alchemist_Buff_01': 'A glowing magic circle forms overhead with a rising shimmering hum, soft twinkling sparkles falling, gentle chime, dry close recording.',
    'Alchemist_Buff_02': 'A purple magic circle opens on the ground with a deep swelling whoosh, a column of bubbling magical smoke rises and hisses, fizzing potion sparkles, dry close recording.',
    # 刺客：双匕首、暗影突袭
    'Assassin_NormalAttack_01': 'Quick double dagger slashes, light sharp blade swishes, a short metallic stab hit, nimble footstep and cloth rustle, dry close recording.',
    'Assassin_SkillAttack_01': 'A shadow assassin dashes forward with a dark rushing whoosh, a violent purple energy slash tears through the target, sharp blade hit, quick shadowy swish back, dry close recording.',
    'Assassin_Buff_01': 'Dark purple shadow energy gathers around twin daggers with a low crackling hum and soft whispering wind, a short blade ring, dry close recording.',
    # 苍祈：星辉法术、冰晶长枪、陨星
    'Cangqi_NormalAttack_01': 'A bright blue star spell charges with a twinkling shimmer, fires as a fast energy bolt whoosh, hits with a crystalline magic burst and ringing sparkle, dry close recording.',
    'Cangqi_SkillAttack_01': 'Ice crystal shards gather in the air with sharp glassy shimmering, form a giant ice spear, it launches with a fast piercing whoosh and shatters on impact with a loud crystal crack, dry close recording.',
    'Cangqi_SkillAttack_02': 'A mage summons falling meteors, rising magical hum, several heavy meteor whooshes and big fiery explosions with deep booms and rock debris, dry close recording.',
    # 牧师：粉色光弹 / 花瓣祝福
    'Priest_NormalAttack_01': 'A holy light orb charges with a soft bright chime, a pink light arrow shoots with a quick airy whoosh and pops on the target with a sparkling burst, dry close recording.',
    'Priest_Buff_01': 'A blooming lotus of holy light opens with a warm rising shimmer, soft bell chimes and gentle magical sparkles, dry close recording.',
    'Priest_Buff_02': 'Rose petals swirl upward with a gentle magical breeze, soft twinkling chimes and a warm healing shimmer, dry close recording.',
    # 精英怪
    'Elite01_Normal': 'A fireball is flung with a whooshing flame, it flies and explodes on the target with a fiery burst and crackling embers, dry close recording.',
    'Elite01_Skill': 'A pillar of fire erupts from the ground with a roaring whoosh, sustained crackling flames and a deep fiery rumble, dry close recording.',
    'Elite02_Normal': 'A stone warrior swings a heavy lava blade sideways, a deep heavy whoosh, a molten blade projectile flies and strikes with a hard rocky impact and sizzling sparks, dry close recording.',
    'Elite02_Skill': 'A heavy vertical lava sword slash releases a crescent of molten energy, a deep whoosh and a roaring fiery wave that crashes into the target with a heavy impact and sizzling embers, dry close recording.',
    'Elite03_Normal': 'A fiery beast lunges and slashes with its claws, a feral growl, a quick swipe whoosh and a sharp claw scratch impact, dry close recording.',
    'Elite03_Skill': 'A fiery beast roars and breathes a blast of flame, a big roaring fire whoosh, crackling burning flames hitting the target, dry close recording.',
    'Elite04_Normal': 'A dark sorcerer fires a small violet magic missile, a short eerie whoosh and a dark magical impact pop, dry close recording.',
    'Elite04_Skill': 'A dark sorcerer channels violet energy, an eerie rising hum, a glowing rune seal forms around the target with metallic clanks and a deep magical pulse, dry close recording.',
    # 普通怪
    'MinorStone_NormalAttack': 'A small rock creature punches, a grunt-less heavy swing whoosh and a dull stone thud impact with crumbling pebbles, dry close recording.',
    'MinorSpider_NormalAttack': 'A giant spider lunges and bites, skittering legs on the ground, a quick hiss and a wet chitinous bite impact, dry close recording.',
    'MinorWolf_NormalAttack': 'A fiery wolf snarls and pounces, quick paw steps, a claw swipe whoosh with a flaming streak and a sharp bite impact, dry close recording.',
    'MinorMoth_NormalAttack': 'A large moth flutters its wings rapidly, a soft papery wing flap whoosh and a buzzing electric zap on the target, dry close recording.',
}


# 剑士第二版：强调「砍中敌人」——钢刃破空后狠狠斩入目标（金属碰撞 + 肉体劈砍闷响），去掉风声铺底
NEG_SWORD = NEG + ', wind noise, ambient hum, drone, footsteps, rain, water'
PROMPTS_SWORD_V2 = {
    'Swordsman_NormalAttack_02': 'Close sword combat foley. Two separate sword strikes: each is a fast sharp steel blade swish that ends in a hard brutal hit cutting into an armored enemy, a heavy metallic slash impact with a meaty chop thud, short and punchy, silence between strikes, dry close recording.',
    'Swordsman_SkillAttack_03': 'Close sword combat foley. Three powerful sword slashes: two quick spinning steel swishes each slamming into an enemy with a sharp metal clang and meaty slice, then a big heavy final slash with a loud steel impact, crunchy hit and short spark crackle, dry close recording.',
    'Swordsman_SkillAttack_01': 'Close sword combat foley. Fast steel sword slash hitting an enemy with a sharp metallic cut, then a piercing sword thrust with a crackling energy blast hitting hard, then a jump and a huge final downward slash with a heavy brutal steel impact and spark burst, dry close recording.',
}
