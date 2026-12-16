import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def read_scene(path):
    text = path.read_text(encoding="utf-8-sig")
    blocks = {m.group(2): (m.group(1), m.group(3)) for m in re.finditer(
        r"^--- !u!(\d+) &(\d+)\r?\n(.*?)(?=^--- !u!|\Z)", text, re.M | re.S)}
    objects = {}
    transforms = {}
    for key, (kind, body) in blocks.items():
        if kind == "1":
            objects[key] = re.search(r"^  m_Name: (.*)$", body, re.M).group(1)
        if kind in ("4", "224"):
            transforms[key] = (re.search(r"m_GameObject: \{fileID: (\d+)", body).group(1),
                               re.search(r"m_Father: \{fileID: (\d+)", body).group(1))
    object_transforms = {value[0]: key for key, value in transforms.items()}

    def object_path(key):
        result = [objects.get(key, key)]
        tid = object_transforms.get(key)
        visited = set()
        while tid in transforms and tid not in visited:
            visited.add(tid)
            tid = transforms[tid][1]
            if tid in transforms:
                result.insert(0, objects.get(transforms[tid][0], "?"))
        return "/".join(result)

    result = []
    for key, (kind, body) in blocks.items():
        if kind != "114" or "m_Sprite:" not in body:
            continue
        color = re.search(r"m_Color: \{r: ([^,]+), g: ([^,]+), b: ([^,]+), a: ([^}]+)", body)
        if not color:
            continue
        rgba = list(map(float, color.groups()))
        if not (max(rgba[:3]) < .7 and 0 < rgba[3] < .98):
            continue
        go = re.search(r"m_GameObject: \{fileID: (\d+)", body).group(1)
        sprite = re.search(r"m_Sprite: (.*)", body).group(1)
        rect = blocks.get(object_transforms.get(go), ("", ""))[1]
        size = re.search(r"m_SizeDelta: (.*)", rect)
        result.append({"asset": path.relative_to(ROOT).as_posix(), "id": key,
                       "path": object_path(go), "color": rgba, "sprite": sprite,
                       "size": size.group(1) if size else "", "enabled": "m_Enabled: 1" in body})
    return result


if __name__ == "__main__":
    paths = list((ROOT / "Assets/_Project/Scenes").glob("*.unity"))
    paths += list((ROOT / "Assets/Resources/UI").glob("*.prefab"))
    paths += list((ROOT / "Assets/_Project/Prefabs").rglob("*.prefab"))
    rows = [row for path in paths for row in read_scene(path)]
    output = ROOT / "outputs/ui-backplate-audit"
    output.mkdir(parents=True, exist_ok=True)
    (output / "serialized-images.json").write_text(json.dumps(rows, ensure_ascii=False, indent=2), encoding="utf-8")
    for row in rows:
        print(Path(row["asset"]).name, row["path"], row["color"], row["sprite"], row["size"], "enabled=" + str(row["enabled"]))
    print("Candidate images:", len(rows))
