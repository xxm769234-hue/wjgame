import argparse
import json
import sys
from collections import Counter
from pathlib import Path


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("release", type=Path)
    parser.add_argument("--modules", type=Path)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    if args.modules:
        sys.path.insert(0, str(args.modules.resolve()))
    import UnityPy
    from UnityPy.enums import TextureFormat

    catalog = json.loads((args.release / "cdn/catalog.json").read_text(encoding="utf-8-sig"))
    bundles = {bundle["name"]: bundle for bundle in catalog["bundles"]}
    home = next(scene for scene in catalog["scenes"] if scene["name"] == "HomeScene")

    def dependencies(names):
        selected = set()
        pending = list(names)
        while pending:
            name = pending.pop()
            if name in selected:
                continue
            selected.add(name)
            pending.extend(bundles[name]["dependencies"])
        return selected

    direct = dependencies([home["bundle"]])
    preloaded = dependencies([home["bundle"], *(asset["bundle"] for asset in catalog["assets"]
                                              if asset["group"] in home["preloadGroups"])])
    textures = []
    for name in sorted(preloaded):
        environment = UnityPy.load(str(args.release / "cdn" / bundles[name]["file"]))
        for reader in environment.objects:
            if reader.type.name != "Texture2D":
                continue
            texture = reader.read()
            textures.append({"bundle": name, "name": texture.m_Name, "width": texture.m_Width,
                             "height": texture.m_Height, "format": TextureFormat(texture.m_TextureFormat).name,
                             "readable": texture.m_IsReadable, "textureDataBytes": texture.m_CompleteImageSize,
                             "sceneDependency": name in direct})
        del environment
    scene_textures = [texture for texture in textures if texture["sceneDependency"]]
    result = {"measurement": "Serialized texture payload, not measured device RAM. Preload textures are potential loads, not all resident.",
              "homePreloadBundleBytes": sum(bundles[name]["size"] for name in preloaded),
              "homeSceneBundleBytes": sum(bundles[name]["size"] for name in direct),
              "homePreloadBundleCount": len(preloaded), "sceneTextureCount": len(scene_textures),
              "sceneTexturePayloadBytes": sum(texture["textureDataBytes"] for texture in scene_textures),
              "preloadTexturePayloadBytes": sum(texture["textureDataBytes"] for texture in textures),
              "formats": dict(Counter(texture["format"] for texture in textures)),
              "textures": sorted(textures, key=lambda texture: texture["textureDataBytes"], reverse=True)}
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(result, indent=2, ensure_ascii=False), encoding="utf-8")
    print(json.dumps({key: value for key, value in result.items() if key != "textures"}, ensure_ascii=False))


if __name__ == "__main__":
    main()
