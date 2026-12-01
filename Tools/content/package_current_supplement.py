import argparse
import json
import shutil
import zipfile
from pathlib import Path

from verify_release import digest


ROOT = Path(__file__).resolve().parents[2]
SOURCE_FILES = (
    "Assets/_Project/Scripts/Networking/BackendModels.cs",
    "Assets/_Project/Scripts/Networking/BackendGameService.cs",
    "Assets/_Project/Scripts/Networking/BackendGameServiceFeatures.cs",
    "Assets/_Project/Scripts/Networking/LandPurchaseQuote.cs",
    "Assets/_Project/Scripts/Land/LandSlotController.cs",
    "Assets/_Project/Scripts/UI/LandSlotPurchasePanel.cs",
    "Assets/_Project/Scripts/UI/SimulationSceneSwitcher.cs",
    "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomePageUISceneSwitch.cs",
    "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomePageUIApiIntegration.cs",
    "Assets/Editor/GameContentBuild.cs",
    "Tools/content/prepare_release.py",
    "Tools/content/compile_check.py",
    "Tools/content/configure_current_release.py",
    "Tools/content/check_staged_sources.py",
    "Tools/content/prepare_verified_reexport.py",
    "Tools/content/ValidateLandPurchaseContract.cs",
    "Tools/content/ValidateCurrentRelease.cs",
    "Tools/content/ValidateLoadingOverlay.cs",
    "Tools/content/package_current_supplement.py",
    "Docs/微信当前工程补充发布.md",
    "Assets/_Project/Scripts/Content/GameContent.cs",
    "Assets/_Project/Scripts/Content/GameContentRunner.cs",
    "Assets/_Project/Scripts/Content/PageTurnTransition.cs",
    "Assets/_Project/Resources/Shaders/PageCurl.shader",
    "Assets/_Imported/weijun-game-project/Assets/Plugins/WeChatPlatformBridge.jslib",
    "Assets/_Imported/weijun-game-project/Assets/Scripts/WeChatPlatformBridge.cs",
    "Assets/_Imported/weijun-game-project/Assets/Scripts/GameBoot.cs",
    "Assets/_Imported/weijun-game-project/Assets/Scripts/Net/PlayerFeatureAccess.cs",
    "Assets/_Imported/weijun-game-project/Assets/Scripts/Net/RealtimePlatformBridge.cs",
    "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomePageUIRealtime.cs",
    "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomePageUI.cs",
    "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomePageBookLayout.cs",
)


def scene_bytes(catalog):
    bundles = {bundle["name"]: bundle for bundle in catalog["bundles"]}
    result = {}
    for scene in catalog["scenes"]:
        pending = [scene["bundle"]]
        pending.extend(asset["bundle"] for asset in catalog["assets"] if asset["group"] in scene["preloadGroups"])
        visited = set()
        while pending:
            name = pending.pop()
            if name in visited:
                continue
            visited.add(name)
            pending.extend(bundles[name]["dependencies"])
        result[scene["name"]] = {"bundleCount": len(visited), "bytes": sum(bundles[name]["size"] for name in visited)}
    return result


def archive_directory(directory, archive):
    with zipfile.ZipFile(archive, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as output:
        for path in sorted(directory.rglob("*")):
            if path.is_file():
                output.write(path, path.relative_to(directory).as_posix())


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("release", type=Path)
    parser.add_argument("baseline", type=Path)
    args = parser.parse_args()
    release = args.release.resolve()
    baseline = args.baseline.resolve()
    report = json.loads((release / "verified-split.json").read_text(encoding="utf-8"))
    validation = json.loads((release / "startup-validation.json").read_text(encoding="utf-8"))
    source_validation = json.loads((release.parent / "source-code-validation.json").read_text(encoding="utf-8"))
    if source_validation["unexpectedDifferences"]:
        raise SystemExit("Staged source differs from current Unity source")
    if not report["withinLimit"] or validation["serializedClientVersionCode"] < 10003:
        raise SystemExit("Release verification is incomplete")
    delta = release / "cos-supplement"
    delta.mkdir(exist_ok=False)
    entries = []
    reused = []
    for path in sorted((release / "cdn").rglob("*")):
        if not path.is_file():
            continue
        relative = path.relative_to(release / "cdn")
        checksum = digest(path)
        old = baseline / "cdn" / relative
        item = {"file": relative.as_posix(), "size": path.stat().st_size, "sha256": checksum}
        if old.is_file() and old.stat().st_size == path.stat().st_size and digest(old) == checksum:
            reused.append(item)
            continue
        if old.is_file() and path.suffix == ".bundle":
            raise ValueError("Immutable bundle filename collision: " + str(relative))
        target = delta / relative
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(path, target)
        item["action"] = "replace" if old.exists() else "add"
        entries.append(item)
    for item in entries:
        if digest(delta / item["file"]) != item["sha256"]:
            raise ValueError("Supplement copy failed: " + item["file"])
    old_catalog = json.loads((baseline / "cdn/catalog.json").read_text(encoding="utf-8-sig"))
    catalog = json.loads((release / "cdn/catalog.json").read_text(encoding="utf-8-sig"))
    archive = release / "COS-supplement.zip"
    archive_directory(delta, archive)
    source_archive = release / "Unity-source-supplement.zip"
    with zipfile.ZipFile(source_archive, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=9) as output:
        for relative in SOURCE_FILES:
            path = ROOT / relative
            output.write(path, relative)
            metadata = Path(str(path) + ".meta")
            if metadata.is_file():
                output.write(metadata, metadata.relative_to(ROOT).as_posix())
    result = {
        "buildLabel": release.parent.name,
        "contentVersion": catalog["contentVersion"],
        "clientVersionCode": validation["serializedClientVersionCode"],
        "baseline": str(baseline),
        "objectPath": report["objectPath"],
        "cloudBaselineVerified": False,
        "uploadFiles": len(entries),
        "uploadBytes": sum(item["size"] for item in entries),
        "reusedFiles": len(reused),
        "reusedBytes": sum(item["size"] for item in reused),
        "cosZipBytes": archive.stat().st_size,
        "cosZipSha256": digest(archive),
        "sourceZipBytes": source_archive.stat().st_size,
        "sourceZipSha256": digest(source_archive),
        "mainZipSha256": digest(release / "WeChat-minigame-under-30MB.zip"),
        "activeStartupFile": report["activeStartupFile"],
        "beforeSceneDownloads": scene_bytes(old_catalog),
        "afterSceneDownloads": scene_bytes(catalog),
        "files": entries,
        "reused": reused,
    }
    (release / "supplement-manifest.json").write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    old_home = result["beforeSceneDownloads"]["HomeScene"]["bytes"]
    new_home = result["afterSceneDownloads"]["HomeScene"]["bytes"]
    instructions = f"""# 当前工程补充发布：{release.parent.name}

本包从当前保存的 Unity 工程构建，客户端版本 {validation['serializedClientVersionCode']}。
主包目录 {report['wechatPackageBytes']:,} 字节，低于 30,000,000 字节；ZIP {report['wechatZipBytes']:,} 字节。
资源补充 {len(entries)} 个文件、{result['uploadBytes']:,} 字节；复用旧包 {len(reused)} 个文件。
首次进入主页需要的业务资源由 {old_home:,} 字节变为 {new_home:,} 字节，减少 {(1 - new_home / old_home):.1%}。
以上为资源目录依赖计算，不是手机网络测速；不包含启动数据。

## 1. 先补传 COS

Bucket：`shuyumengxing-assets-1443558543`，地域：`ap-guangzhou`。
打开 COS 的 `{report['objectPath']}`，上传 `cos-supplement` 文件夹里面的内容，保留其内部目录结构。
也可先解压 `COS-supplement.zip` 再上传，不能直接上传 ZIP。
不要额外加 `cos-supplement`、`cdn`、`Release-WeChat` 或 ZIP 文件名这一层目录。
例如 `.bundle` 文件放在 `{report['objectPath']}`，`bootstrap` 内文件放在 `{report['objectPath']}bootstrap/`。
本次启动文件：`{report['activeStartupFile']}`。
同名 `catalog.json`、`catalog.sha256` 覆盖。保留 COS 原有旧 `.bundle` 和旧启动文件，不要清空目录。
补充包按上一份本地发布结果比对；如果以前漏传旧资源，可使用本次 `cdn` 目录补齐完整资源。

## 2. 检查 CDN

启动文件完整地址：`{report['contentBaseUrl']}{report['activeStartupFile']}`。
上传完确认地址能下载；若 CDN 缓存了 404，刷新这个文件的完整 URL。
刷新 `{report['contentBaseUrl']}catalog.json` 和 `{report['contentBaseUrl']}catalog.sha256`。
带新哈希名称的资源不用删除旧文件；新主包内置了匹配本次资源的目录。

## 3. 更新微信开发者工具

新建项目并选择本目录下 `minigame`，AppID：`wxa0184e0ec91cd01d`。
或将 `WeChat-minigame-under-30MB.zip` 解压到新的空文件夹，再导入该文件夹。
不要把新 WASM 文件零散覆盖进旧主包。上传完 COS 后再编译、预览。
首次验证清除旧编译缓存；随后保留资源缓存测试第二次进入的速度。

## 4. 验收

检查请求头 `X-Client-Version-Code: {validation['serializedClientVersionCode']}`。
HTTP 基础地址：`https://api.shuyumengxing.com/api`。
WebSocket：`wss://api.shuyumengxing.com/api/ws/realtime`。
检查主页、安全区、经营入口、金币/钻石价格和余额，购买前确认货币；价格变化应先刷新并要求重新确认。
本地已完成编译、报价合同测试、构建、包体与文件哈希校验；云上传和真机验证需在你上传后完成。

## 源码

`Unity-source-supplement.zip` 是本轮及前轮下载、登录、主页修复涉及的源码和构建工具补充，已写回当前工程，无需再次覆盖。
它不是微信主包，也不上传 COS。当前工程本地调试 API 地址保持原值；发布副本使用正式 HTTPS/WSS 地址。
"""
    (release / "本次补充上传说明.md").write_text(instructions, encoding="utf-8")
    (release / "手动上传说明.md").write_text(instructions, encoding="utf-8")
    print(json.dumps({key: value for key, value in result.items() if key not in ("files", "reused")}, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
