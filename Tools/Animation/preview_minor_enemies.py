from bisect import bisect_right
from pathlib import Path
import json
import math
import re

from PIL import Image, ImageDraw, ImageFont
import yaml


ROOT = Path(__file__).resolve().parents[2]
CACHE = ROOT / "Temp/minor_enemy_import"
OUTPUT = ROOT / "Docs/怪物动画"
MONSTERS = [("MinorStone", "石头人"), ("MinorSpider", "紫黑蜘蛛"), ("MinorWolf", "熔岩狼"), ("MinorMoth", "四翼飞蛾")]
STAGES = [("Idle", "待机", 1.0), ("NormalAttack", "普攻", 1.3), ("Hit", "受击", 2.6), ("Death", "死亡", 1.2), ("Effect", "普攻特效", 0.9)]


def main():
    records = {record["key"]: record for record in json.loads((CACHE / "built.json").read_text(encoding="utf-8"))}
    font = ImageFont.truetype("C:/Windows/Fonts/msyh.ttc", 20)
    small = ImageFont.truetype("C:/Windows/Fonts/msyh.ttc", 16)
    images = {}
    sequences = {}
    for key, record in records.items():
        if record["action"] in ("Walk", "Move"):
            continue
        asset = ROOT / "Assets/_Project/Resources/BattleAnimations/Enemies/MinorEnemies" / record["monster"] / (key + ".asset")
        data = re.sub(r"^%.*\n|^--- !u!.*\n", "", asset.read_text(encoding="utf-8"), flags=re.MULTILINE)
        sequences[key] = yaml.safe_load(data)["MonoBehaviour"]
        for frame in range(record["frame_count"]):
            with Image.open(CACHE / "frames" / key / f"frame_{frame:04d}.png") as picture:
                images[key, frame] = picture.resize(tuple(round(value * 0.5) for value in picture.size), Image.Resampling.LANCZOS)
    background = Image.new("RGB", (1280, 400), "#192234")
    draw = ImageDraw.Draw(background)
    for column in range(4):
        for row in range(10):
            for tile in range(10):
                shade = "#2b3548" if (row + tile) % 2 else "#303c50"
                draw.rectangle((column * 320 + tile * 32, 82 + row * 24, column * 320 + tile * 32 + 31, 82 + row * 24 + 23), fill=shade)
        draw.text((column * 320 + 14, 48), MONSTERS[column][1], font=font, fill="#e9e2d2")
    draw.text((14, 10), "小怪导入预览 · 素材时间轴（不含游戏内位移和命中停顿）", font=font, fill="white")
    draw.text((14, 369), "移动 / 冲刺入库备用，保持当前战斗往返时间；四只怪物的受击均保留源视频原速。", font=small, fill="#bbc8db")
    timeline = []
    snapshots = []
    for action, label, seconds in STAGES:
        for tick in range(math.ceil(seconds * 25)):
            elapsed = tick / 25
            canvas = background.copy()
            draw = ImageDraw.Draw(canvas)
            for column, (monster, _) in enumerate(MONSTERS):
                key = monster + "_" + action
                missing = key not in records
                if missing:
                    key = monster + "_Idle"
                record = records[key]
                sequence = sequences[key]
                duration = sequence["playbackDuration"]
                moment = elapsed % duration if sequence["loop"] else min(elapsed, duration)
                times = sequence.get("frameTimes")
                frame = bisect_right(times, moment) - 1 if times else int(moment / duration * record["frame_count"])
                frame = min(record["frame_count"] - 1, max(0, frame))
                picture = images[key, frame]
                anchor = record["pivot"]
                position = (round(column * 320 + 160 - anchor[0] * 0.5), round(292 - anchor[1] * 0.5))
                if action == "Effect" and not missing:
                    first_bounds = images[key, 0].getbbox() or (0, 0, 1, 1)
                    position = (round(column * 320 + 160 - (first_bounds[0] + first_bounds[2]) * 0.5),
                                round(202 - (first_bounds[1] + first_bounds[3]) * 0.5))
                canvas.paste(picture, position, picture)
                caption = ("特效已在普攻帧内" if action == "Effect" else "待补：" + label) if missing else label
                draw.text((column * 320 + 14, 328), caption, font=small, fill="#e5d5b8")
                if action == "NormalAttack":
                    impact_time = times[sequence["impactFrames"][0]]
                    if impact_time <= elapsed < impact_time + 0.12:
                        draw.rectangle((column * 320 + 240, 45, column * 320 + 304, 72), fill="#c75a38")
                        draw.text((column * 320 + 248, 47), "命中", font=small, fill="white")
            timeline.append(canvas)
            if tick == (13 if action == "NormalAttack" else 6):
                snapshots.append(canvas)
    OUTPUT.mkdir(parents=True, exist_ok=True)
    timeline[0].save(OUTPUT / "小怪导入预览.gif", save_all=True, append_images=timeline[1:], duration=40, loop=0, optimize=True)
    contact = Image.new("RGB", (1280, 400 * len(snapshots)))
    for index, picture in enumerate(snapshots):
        contact.paste(picture, (0, index * 400))
    contact.save(OUTPUT / "小怪导入总览.jpg", quality=92)
    print("Saved animation preview and contact sheet")


if __name__ == "__main__":
    main()
