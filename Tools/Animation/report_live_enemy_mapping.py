"""Join fresh Unity API responses to enemy animation resources and document coverage."""
import json
from pathlib import Path
import re

import yaml
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[2]
OUTPUT = ROOT / 'Docs/怪物动画/后端对应'
MAPPING = {
    'forest_moth': 'MinorMoth', 'fire_fox': 'MinorWolf',
    'forest_spider': 'MinorSpider', 'stone_golem': 'MinorStone',
    'fire_raider': 'Elite01', 'purple_mage': 'Elite04',
    'sword_guard': 'Elite02', 'twin_hound': 'Elite03',
}
SKILLS = {
    'raider_column_strike': (3, 'Elite01_Skill'),
    'mage_armor_mist': (4, 'Elite04_Skill'),
    'guard_blade_storm': (3, 'Elite02_Normal'),
    'hound_twin_fang': (3, 'Elite03_Skill'),
}


def load_asset(path):
    content = path.read_text(encoding='utf-8-sig')
    return yaml.safe_load(re.sub(r'^%.*\n|^--- !u!.*\n', '', content, flags=re.M))['MonoBehaviour']


def find_entry(entries, candidates):
    for candidate in candidates:
        for entry in entries:
            if str(candidate).lower() in [str(value).lower() for value in [entry['key']] + entry.get('keys', [])]:
                return entry
    return None


def preview(entries, enemies, stages):
    metas = {}
    for path in (ROOT / 'Assets/_Project/Art/AnimationLibrary').rglob('*.png.meta'):
        content = path.read_text(encoding='utf-8')
        match = re.search(r'^guid: (\w+)', content, re.M)
        if match:
            metas[match[1]] = path
    canvas = Image.new('RGB', (1440, 1000), '#172234')
    draw = ImageDraw.Draw(canvas)
    title_font = ImageFont.truetype('C:/Windows/Fonts/msyh.ttc', 27)
    font = ImageFont.truetype('C:/Windows/Fonts/msyh.ttc', 21)
    small = ImageFont.truetype('C:/Windows/Fonts/msyh.ttc', 16)
    draw.text((24, 18), '当前接口敌人 → 动画对应（待机帧）', font=title_font, fill='#f5eedf')
    for index, record in enumerate(sorted(enemies.values(), key=lambda value: value['enemyId'])):
        entry = next(item for item in entries if item['key'] == record['expectedAppearance'])
        idle = next(animation for animation in entry['animations'] if animation['action'] == 0 and not animation['archived'])
        frame = load_asset(ROOT / 'Assets/_Project/Resources' / (idle['resource'] + '.asset'))['frames'][0]
        meta_path = metas[frame['guid']]
        meta = yaml.safe_load(meta_path.read_text(encoding='utf-8'))['TextureImporter']
        sprite = next(sprite for sprite in meta['spriteSheet']['sprites'] if sprite['internalID'] == frame['fileID'])
        rect = sprite['rect']
        atlas = Image.open(meta_path.with_suffix('')).convert('RGBA')
        art = atlas.crop((rect['x'], atlas.height - rect['y'] - rect['height'], rect['x'] + rect['width'], atlas.height - rect['y']))
        art.thumbnail((300, 286), Image.Resampling.LANCZOS)
        left, top = 16 + index % 4 * 356, 70 + index // 4 * 455
        draw.rounded_rectangle((left, top, left + 338, top + 437), radius=14, fill='#29374b')
        draw.text((left + 16, top + 14), f"{record['enemyId']}  {record['name']}", font=font, fill='#fff1d5')
        canvas.paste(art, (left + (338 - art.width) // 2, top + 55 + (286 - art.height) // 2), art)
        draw.text((left + 16, top + 347), record['key'], font=small, fill='#d9e3f4')
        draw.text((left + 16, top + 374), '动画：' + entry['key'], font=font, fill='#a5dacc')
        used = [str(stage['stage']) for stage in stages if any(enemy['enemyId'] == record['enemyId'] for enemy in stage['slots'])]
        draw.text((left + 16, top + 407), '出现关卡：' + '、'.join(used), font=small, fill='#c9c5b9')
    draw.text((24, 981), '按素材完整范围等比展示；非实战站位与体型比例。', font=small, fill='#bcc9db')
    canvas.save(OUTPUT / '敌人与动画对应总览.jpg', quality=94)


def main():
    source = json.loads((ROOT / 'Builds/EnemyAnimationMapping/live-stages.json').read_text(encoding='utf-8'))
    before = load_asset(ROOT / 'Builds/EnemyAnimationMapping/catalog-before.asset')['entries']
    entries = load_asset(ROOT / 'Assets/_Project/Resources/BattleAnimationCatalog.asset')['entries']
    fixture = {'checkedAt': source['checkedAt'], 'baseUrl': source['baseUrl'], 'source': source['source'], 'stages': []}
    unique = {}
    stage_lines = []
    wrong_before = 0
    for response in source['responses'].values():
        assert response['httpStatus'] == 200 and response['body']['code'] == 200
        stage = response['body']['data']
        target_stage = {'stage': stage['stage'], 'name': stage['stage_name'], 'slots': []}
        labels = []
        for slot in stage['slots']:
            enemy = slot['enemy']
            if enemy is None:
                continue
            expected = MAPPING[enemy['combatant_key']]
            candidates = [enemy['model_key'], enemy['combatant_key'], enemy['icon'], enemy['combatant_name'], str(enemy['definition_id'])]
            resolved = find_entry(entries, candidates)
            assert resolved and resolved['key'] == expected, candidates
            for candidate in candidates:
                assert find_entry(entries, [candidate])['key'] == expected, candidate
            old = find_entry(before, candidates)
            old_key = old['key'] if old else 'Elite0' + str(1 + enemy['definition_id'] % 4)
            record = dict(slot=slot['slot_index'], enemyId=enemy['definition_id'], key=enemy['combatant_key'],
                          model=enemy['model_key'], icon=enemy['icon'], name=enemy['combatant_name'],
                          expectedAppearance=expected, previousAppearance=old_key, skills=[])
            for skill_slot in enemy['skill_slots']:
                skill = skill_slot['skill']
                action, sequence = SKILLS[skill['skill_key']]
                for identity in [skill['skill_key'], skill['skill_name']]:
                    binding = next(animation for animation in resolved['animations'] if not animation['archived']
                                   and animation['action'] == action and identity in animation['skillKeys'])
                    assert load_asset(ROOT / 'Assets/_Project/Resources' / (binding['resource'] + '.asset'))['sequenceId'] == sequence
                record['skills'].append(dict(key=skill['skill_key'], name=skill['skill_name'], action=action, expectedSequence=sequence))
            target_stage['slots'].append(record)
            unique[enemy['definition_id']] = record
            labels.append(f"槽 {slot['slot_index']}：{enemy['combatant_name']} → `{expected}`")
            wrong_before += old_key != expected
        fixture['stages'].append(target_stage)
        stage_lines.append(f"| {stage['stage']} | {stage['stage_name']} | {stage['enemy_count']} | {'；'.join(labels)} |")
    OUTPUT.mkdir(parents=True, exist_ok=True)
    (OUTPUT / '已返回关卡.json').write_text(json.dumps(fixture, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    lines = ['# 当前 Unity 接口敌人与动画对应', '',
             f"查询时间：{source['checkedAt']}。实际地址：`{source['baseUrl']}`。", '',
             '依据当前项目 API 地址解析规则及已有 Unity 登录态重新发起只读 GET 请求。使用的是查询时服务端实际响应，并非本地数据库、历史快照或正在运行的 Unity 内存抓包。未修改后端配置或玩家数据。', '',
             '读取 `/idle-adventure/config`、`/idle-adventure/skills`、`/idle-adventure/stage-rewards`；根据奖励列表返回的关卡编号，读取 `/idle-adventure/stages/1/enemies` 至 `/idle-adventure/stages/5/enemies`，均为 HTTP 200、业务码 200。', '',
             f"此次返回 5 关、8 种敌人、15 个占用槽位。调整前 {wrong_before} 个槽位的外观与本次对应关系不符；飞蛾、火狐和三种精英缺少明确标识，烈焰掠夺者还被旧映射指向四足小怪。", '',
             '## 敌人对应', '', '| 后端 ID | 后端名称 | 稳定编码 | 模型键 | 动画外观 |', '| --- | --- | --- | --- | --- |']
    for enemy_id, record in sorted(unique.items()):
        lines.append(f"| {enemy_id} | {record['name']} | `{record['key']}` | `{record['model']}` | `{record['expectedAppearance']}` |")
    lines += ['', '`MinorWolf` 是此前导入的火焰四足小怪资源目录旧名，本次绑定后端“火狐”；没有修改后端名称或重新制作动画。', '',
              'ID、稳定编码、模型键／图标键和中文名均可独立找到对应动画。稳定编码优先用于版本发布后的识别，数字 ID 作为当前版本补充。', '',
              '## 关卡编排', '', '| 关卡 | 返回名称 | 敌人数 | 槽位与动画 |', '| --- | --- | ---: | --- |'] + stage_lines
    lines += ['', '槽位沿用后端的 0–5：0/1/2 为前列上中下，3/4/5 为后列上中下。此次不调整敌人数值、编队和站位。', '',
              '## 技能对应', '', '| 敌人 | 后端技能 | 返回类型 | 动画序列 |', '| --- | --- | --- | --- |']
    for record in sorted(unique.values(), key=lambda value: value['enemyId']):
        for skill in record['skills']:
            lines.append(f"| {record['name']} | {skill['name']} / `{skill['key']}` | {'BUFF（敌方群体减益）' if skill['action'] == 4 else 'DAMAGE'} | `{skill['expectedSequence']}` |")
    lines += ['', '四种普通小怪的 `skill_slots` 均为空，沿用待机、普攻、受击和死亡，不导入小怪技能。', '',
              '持剑守卫沿用项目既定动作分工：`Elite02_Skill` 用于普攻，`Elite02_Normal` 用于技能；文件名是历史命名，不据此交换动作。紫袍法师“蚀甲迷雾”按 BUFF 动作登记现有法术序列，避免回退成普攻。受击速度、动作往返和攻击时间轴保持原设置。', '',
              '## 场景背景与核验', '',
              '五关返回的 `stage_presentation` 均为 null，没有下发场景背景资源键。当前关卡名称也未命中已有场景动画名称表，因此会使用 `BattleAnimations/Environment/BattleBackground` 默认动景。本次保留该行为，没有根据名称擅自指定新背景。', '',
              '原始响应：`Builds/EnemyAnimationMapping/live-reference.json`、`live-stages.json`。不含认证令牌。可复查的关卡映射：本目录 `已返回关卡.json`。', '',
              'Unity 校验菜单：`Tools > Battle > Validate Live Backend Enemy Mapping`；检查真实返回字段独立匹配、四种常规动作、四种精英技能、Sprite 和特效引用。结果：`Builds/EnemyAnimationMapping/unity-validation.json`。', '']
    (OUTPUT / '对应说明.md').write_text('\n'.join(lines), encoding='utf-8')
    preview(entries, unique, fixture['stages'])
    print(json.dumps({'stages': len(fixture['stages']), 'enemyTypes': len(unique), 'occupiedSlots': sum(len(stage['slots']) for stage in fixture['stages']), 'previousWrongSlots': wrong_before}, ensure_ascii=False))


if __name__ == '__main__':
    main()
