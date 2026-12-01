import argparse
import json
import re
from collections import Counter
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]
GUID = re.compile(r"guid: ([0-9a-f]{32})")
SERIALIZED = {".asset", ".prefab", ".unity", ".mat", ".controller", ".anim", ".overridecontroller", ".spriteatlas"}


def audit(root):
    assets = root / "Assets"
    files = {path.relative_to(root).as_posix(): path for path in assets.rglob("*") if path.is_file() and path.suffix != ".meta"}
    guids = {}
    for key, path in files.items():
        meta = path.with_name(path.name + ".meta")
        if meta.exists():
            match = GUID.search(meta.read_text(encoding="utf-8-sig", errors="replace")[:512])
            if match:
                guids[match.group(1)] = key
    dependencies = {}
    for key, path in files.items():
        if path.suffix in SERIALIZED:
            dependencies[key] = {guids[value] for value in GUID.findall(path.read_text(encoding="utf-8-sig", errors="replace")) if value in guids}

    def closure(roots):
        found = set(roots)
        pending = list(roots)
        while pending:
            for dependency in dependencies.get(pending.pop(), ()):
                if dependency not in found:
                    found.add(dependency)
                    pending.append(dependency)
        return found

    resources = [key for key in files if "/Resources/" in key and "/Editor/" not in key]
    launch = closure(["Assets/_Project/Scenes/Launch.unity"])
    included = closure(resources)
    extensions = Counter()
    for key, path in files.items():
        extensions[path.suffix] += path.stat().st_size

    def largest(keys):
        return [{"path": key, "sourceBytes": files[key].stat().st_size}
                for key in sorted(keys, key=lambda value: files[value].stat().st_size, reverse=True)[:40] if key in files]

    return {
        "measurement": "Source file sizes and YAML GUID references only; not a Unity BuildReport or compressed upload size.",
        "sourceBytesByExtension": dict(extensions.most_common()),
        "resourcesCount": len(resources),
        "resourcesSourceBytes": sum(files[key].stat().st_size for key in resources),
        "resourcesWithDependenciesSourceBytes": sum(files[key].stat().st_size for key in included),
        "launchDependencyCount": len(launch),
        "launchDependencies": sorted(launch),
        "largestLaunchDependencies": largest(launch),
        "largestResourcesDependencies": largest(included),
    }


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", type=Path, default=ROOT)
    parser.add_argument("--output", type=Path, default=ROOT / "Builds/Content/source-audit.json")
    args = parser.parse_args()
    report = audit(args.project)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
    print(json.dumps({key: value for key, value in report.items() if not isinstance(value, list)}, ensure_ascii=True, indent=2))
    print(str(args.output))


if __name__ == "__main__":
    main()
