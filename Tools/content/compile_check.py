import argparse
import json
import subprocess
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]
ASSEMBLIES = ("BookDream.Content", "WeijunGameProject", "Assembly-CSharp", "WeijunGameProject.Editor", "Assembly-CSharp-Editor")


def owner(path):
    editor = "Editor" in path.relative_to(ROOT / "Assets").parts
    for folder in (path.parent, *path.parent.parents):
        definitions = list(folder.glob("*.asmdef"))
        if definitions:
            return json.loads(definitions[0].read_text(encoding="utf-8-sig"))["name"]
        if folder == ROOT / "Assets":
            return "Assembly-CSharp-Editor" if editor else "Assembly-CSharp"


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--output", type=Path, default=ROOT / "Builds/Content/Compile")
    parser.add_argument("--editor-data", type=Path)
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    if args.editor_data:
        editor = args.editor_data
    else:
        instance = json.loads((ROOT / "Library/EditorInstance.json").read_text(encoding="utf-8-sig"))
        editor = Path(instance["app_contents_path"])
    candidates = list((ROOT / "Library/Bee/artifacts").glob("*/Assembly-CSharp.rsp"))
    artifacts = max(candidates, key=lambda path: path.stat().st_mtime).parent
    sources = {name: [] for name in ASSEMBLIES}
    for source in (ROOT / "Assets").rglob("*.cs"):
        assembly = owner(source)
        if assembly in sources:
            sources[assembly].append(source.relative_to(ROOT).as_posix())
    results = []
    for assembly in ASSEMBLIES:
        template = artifacts / (assembly + ".rsp")
        if not template.exists() and assembly == "BookDream.Content":
            template = artifacts / "WeijunGameProject.rsp"
        arguments = template.read_text(encoding="utf-8-sig").splitlines()
        arguments = [argument for argument in arguments if not (argument.strip('"').startswith("Assets/") and argument.strip('"').endswith(".cs"))]
        arguments.extend('"' + source + '"' for source in sorted(sources[assembly]))
        if assembly != "BookDream.Content":
            arguments.append('-r:"' + (args.output / "BookDream.Content.ref.dll").as_posix() + '"')
        for index, argument in enumerate(arguments):
            if argument.startswith("-out:"):
                arguments[index] = '-out:"' + (args.output / (assembly + ".dll")).as_posix() + '"'
            elif argument.startswith("-refout:"):
                arguments[index] = '-refout:"' + (args.output / (assembly + ".ref.dll")).as_posix() + '"'
            elif argument.startswith("-r:"):
                for dependency in ASSEMBLIES:
                    original = (artifacts / (dependency + ".ref.dll")).relative_to(ROOT).as_posix()
                    arguments[index] = arguments[index].replace(original, (args.output / (dependency + ".ref.dll")).as_posix())
        response = args.output / (assembly + ".rsp")
        response.write_text("\n".join(arguments) + "\n", encoding="utf-8")
        command = [str(editor / "NetCoreRuntime/dotnet.exe"), "exec", str(editor / "DotNetSdkRoslyn/csc.dll"), "/noconfig", "@" + str(response)]
        extra = artifacts / (assembly + ".rsp2")
        if extra.exists():
            command.append("@" + str(extra))
        result = subprocess.run(command, cwd=ROOT, capture_output=True, text=True, encoding="utf-8", errors="replace")
        (args.output / (assembly + ".log")).write_text(result.stdout + result.stderr, encoding="utf-8")
        results.append({"assembly": assembly, "exitCode": result.returncode, "sources": len(sources[assembly])})
        print(json.dumps(results[-1]), flush=True)
        if result.returncode:
            print(result.stdout + result.stderr, flush=True)
            break
    (args.output / "result.json").write_text(json.dumps(results, indent=2), encoding="utf-8")
    raise SystemExit(0 if len(results) == len(ASSEMBLIES) and all(result["exitCode"] == 0 for result in results) else 1)


if __name__ == "__main__":
    main()
