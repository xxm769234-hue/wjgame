import argparse
import json
import shutil
import zipfile
from pathlib import Path

from package_current_supplement import archive_directory
from verify_release import digest


ROOT = Path(__file__).resolve().parents[2]
SOURCE_FILES = (
    "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomePageScenePanel.cs",
    "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomePageUIScenePanels.cs",
    "Assets/_Imported/weijun-game-project/Assets/Editor/HomePageScenePanelsBuilder.cs",
    "Tools/content/ValidateTaskPanelInteraction.cs",
    "Tools/content/package_ui_supplement.py",
    "Docs/任务滚动与面板切换修复.md",
)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("release", type=Path)
    parser.add_argument("baseline", type=Path)
    parser.add_argument("delivery", type=Path)
    parser.add_argument("--cache-fix", action="store_true")
    parser.add_argument("--responsive-fix", action="store_true")
    args = parser.parse_args()
    release = args.release.resolve()
    baseline = args.baseline.resolve()
    delivery = args.delivery.resolve()
    report = json.loads((release / "verified-split.json").read_text(encoding="utf-8"))
    validation = json.loads((release / "startup-validation.json").read_text(encoding="utf-8"))
    sources = json.loads((release.parent / "source-code-validation.json").read_text(encoding="utf-8"))
    compilation = json.loads((release.parent / "Compile/result.json").read_text(encoding="utf-8"))
    interaction = (release.parent / "interaction-validation.log").read_text(encoding="utf-8-sig")
    if sources["unexpectedDifferences"] or len(compilation) != 5 or any(item["exitCode"] for item in compilation):
        raise ValueError("Source synchronization or compilation validation failed")
    if "[TaskPanelInteractionCheck] PASS:" not in interaction or "return code 0" not in interaction:
        raise ValueError("Task interaction validation did not pass")
    if args.cache_fix and "Content download checks passed: 18" not in (release.parent / "content-downloads.log").read_text(encoding="utf-8"):
        raise ValueError("Cache loading regression checks did not pass")
    if args.cache_fix:
        loading_check = (release.parent / "unity-loading-check.log").read_text(encoding="utf-8-sig")
        if "[LoadingOverlayCheck] PASS 8 checks" not in loading_check or "return code 0" not in loading_check:
            raise ValueError("Loading UI validation did not pass")
    if args.responsive_fix:
        responsive_check = (release.parent / "responsive-validation.log").read_text(encoding="utf-8-sig")
        if "[HomeResponsiveLayoutCheck] PASS 5 screen shapes" not in responsive_check or "return code 0" not in responsive_check:
            raise ValueError("Responsive layout validation did not pass")
    if not report["withinLimit"] or report["wechatPackageBytes"] > 30_000_000:
        raise ValueError("Main package size validation failed")
    if digest(release / "cdn/catalog.json") != digest(baseline / "cdn/catalog.json"):
        raise ValueError("This code-only supplement requires an unchanged business resource catalog")
    delivery.mkdir(parents=True, exist_ok=False)
    shutil.copytree(release / "minigame", delivery / "minigame")
    shutil.copy2(release / "WeChat-minigame-under-30MB.zip", delivery)
    delta = delivery / "cos-supplement"
    delta.mkdir()
    changed = []
    reused = 0
    for path in sorted((release / "cdn").rglob("*")):
        if not path.is_file():
            continue
        relative = path.relative_to(release / "cdn")
        if path.name.endswith(".webgl.data.unityweb.bin.txt") and relative.as_posix() != report["activeStartupFile"]:
            continue
        old = baseline / "cdn" / relative
        checksum = digest(path)
        if old.is_file() and digest(old) == checksum:
            reused += 1
            continue
        if old.is_file():
            raise ValueError("Unexpected changed remote filename: " + relative.as_posix())
        if relative.parts[0] != "bootstrap":
            raise ValueError("Unexpected business resource change: " + relative.as_posix())
        target = delta / relative
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(path, target)
        if digest(target) != checksum:
            raise ValueError("Supplement copy failed")
        changed.append({"file": relative.as_posix(), "size": path.stat().st_size, "sha256": checksum})
    if changed:
        archive_directory(delta, delivery / "COS-supplement.zip")
    with zipfile.ZipFile(delivery / "Unity-source-supplement.zip", "w", zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
        source_files = list(SOURCE_FILES)
        if args.cache_fix:
            source_files.extend((
                "Assets/_Project/Scripts/Content/GameContent.cs",
                "Assets/_Project/Scripts/Content/GameContentRunner.cs",
                "Assets/_Project/Plugins/WebGL/BookDreamContent.jslib",
                "Tools/content/GameContentWeChatBuild.cs",
                "Tools/content/ValidateLoadingOverlay.cs",
                "Tools/content/verify_wechat_release.py",
                "Tools/content/release-profile.json",
                "Tools/content/tests/ContentDownloadHarness.cs",
                "Tools/content/tests/check_content_downloads.py",
                "Tools/content/tests/check_content_cache_bridge.cjs",
                "Docs/场景资源缓存排查与优化.md",
            ))
        if args.responsive_fix:
            source_files.extend((
                "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomePageBookLayout.cs",
                "Assets/_Imported/weijun-game-project/Assets/Scripts/WeChatPlatformBridge.cs",
                "Assets/_Imported/weijun-game-project/Assets/Plugins/WeChatPlatformBridge.jslib",
                "Tools/content/ValidateHomeResponsiveLayout.cs",
                "Tools/content/ValidateHomeBookLayout.cs",
                "Tools/content/tests/check_home_safe_area.cjs",
                "Tools/content/configure_current_release.py",
                "Docs/主页与弹窗屏幕适配修复.md",
            ))
        for relative in source_files:
            path = ROOT / relative
            archive.write(path, relative)
            metadata = Path(str(path) + ".meta")
            if metadata.is_file():
                archive.write(metadata, metadata.relative_to(ROOT).as_posix())
    for name in ("verified-split.json", "startup-validation.json", "deployment-config.json"):
        shutil.copy2(release / name, delivery / name)
    artifacts = []
    for archive_path in sorted(delivery.glob("*.zip")):
        with zipfile.ZipFile(archive_path) as archive:
            if archive.testzip() is not None:
                raise ValueError("Archive CRC verification failed: " + archive_path.name)
        artifacts.append({"file": archive_path.name, "size": archive_path.stat().st_size, "sha256": digest(archive_path)})
    for path in (release / "minigame").rglob("*"):
        if path.is_file() and digest(path) != digest(delivery / "minigame" / path.relative_to(release / "minigame")):
            raise ValueError("Delivered main package differs from verified build")
    manifest = {
        "baseline": str(baseline), "release": str(release), "delivery": str(delivery),
        "clientVersionCode": validation["serializedClientVersionCode"],
        "mainPackageBytes": report["wechatPackageBytes"], "uploadFiles": changed,
        "reusedRemoteFiles": reused, "catalogUnchanged": True,
        "activeStartupFile": report["activeStartupFile"], "archives": artifacts,
        "localInteractionValidated": True, "compiledAssemblies": len(compilation),
        "sourceFilesCompared": sources["sourceFilesCompared"],
        "cacheLoadingFix": args.cache_fix, "wechatCacheStorageMB": report.get("wechatCacheStorageMB", 200),
        "cacheRegressionChecks": 18 if args.cache_fix else 0,
        "loadingOverlayChecks": 8 if args.cache_fix else 0,
        "responsiveLayoutFix": args.responsive_fix, "responsiveScreenShapes": 5 if args.responsive_fix else 0,
        "cloudUploaded": False, "deviceRuntimeVerified": False,
    }
    (delivery / "supplement-manifest.json").write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    cloud_step = (
        f"1. 将 `cos-supplement` 内的 `bootstrap` 文件夹合并上传到 COS 的 `{report['objectPath']}`。"
        f"本次新增 {len(changed)} 个文件，合计 {sum(item['size'] for item in changed):,} 字节。"
        "不要多套 cos-supplement 这一层，不要直接上传 ZIP。保留旧 bootstrap 文件。\n"
        f"2. 检查新启动文件：`{report['contentBaseUrl']}{report['activeStartupFile']}`。如曾缓存 404，刷新该 URL。"
        if changed else
        "1. 本次远端文件与上次发布完全相同，无需上传 COS 或刷新 CDN。"
    )
    title = "场景缓存读取优化（含任务滚动与面板切换修复）" if args.cache_fix else "任务滚动与面板切换修复"
    if args.responsive_fix:
        title = "主页与弹窗适配修复（含缓存、任务滚动与面板切换修复）"
        shutil.copytree(release.parent / "layout-previews", delivery / "layout-previews")
    cache_notes = """本次优先读取场景已有缓存，再下载缺失资源；加载界面区分本地读取和资源缺失。
缓存额度暂为 200 MB，尚未确认 AppID 的扩容额度。当前全部业务资源约 1.52 GB，不能承诺每次切换都免下载。
扩容需在微信后台实际获批，仅修改代码不等于开通容量。已获批时修改 content-config.js 的 BOOKDREAM_CACHE_STORAGE_MB 后重新编译。
验证缓存期间只清除编译缓存，不清除文件缓存或全部缓存。两次进入同一场景时比较控制台 [GameContent] Scene 日志中的 localBytes、missingBytes。
""" if args.cache_fix else ""
    layout_notes = """本次主页按完整画布等比适配，桌面背景铺满；胶囊只影响附近按钮，不再缩小整页。
个人信息及其他主页面板按内容和安全区等比居中，打开、关闭不会累计缩小。宽屏保持书本比例，多余区域显示桌面。
layout-previews 为 Unity 真实场景渲染预览，不是微信真机截图；其中示例昵称、余额等为场景初始文本，不代表线上玩家数据。
""" if args.responsive_fix else ""
    instructions = f"""# {title}

当前项目代码已修改，无需再次导入源码包。
修复任务列表从卡片和间隙拖动无响应；面板打开、关闭和内部切换立即生效；场景切换保留翻页。
{cache_notes}
{layout_notes}

## 更新步骤

{cloud_step}

随后在微信开发者工具导入 `{delivery / 'minigame'}`，AppID 为 `wxa0184e0ec91cd01d`。
也可将 `WeChat-minigame-under-30MB.zip` 解压到空目录后导入。不要将新旧代码包混合覆盖。
清除编译缓存并重新编译、预览。主包目录 {report['wechatPackageBytes']:,} 字节，低于 30 MB。

本次是相对于 `{baseline}` 的补充包，要求此前对应资源已上传。
业务图片、场景 Bundle 和 catalog 均未变化，无需重传。无需删除旧资源或清空 COS。
`Unity-source-supplement.zip` 仅为本次源码补充，不上传 COS，也不导入微信开发者工具。

## 检查

- 选择任务较多的分类，在卡片文字区、空白间隔和按钮上向上拖动，列表应滚动。
- 单击可领取任务的按钮仍正常；拖动时不应误触领取。
- 来回切换任务分类、角色、装备、商店等面板，应立即切换，不出现翻页。
- 从主页进入其他场景时仍保留翻页。

HTTP：`https://api.shuyumengxing.com/api`；WebSocket：`wss://api.shuyumengxing.com/api/ws/realtime`。
本地已检查真实场景的 UGUI 事件、编译、微信转换、文件哈希及 ZIP CRC。云上传与微信真机验收尚未执行。
"""
    (delivery / "本次补充上传说明.md").write_text(instructions, encoding="utf-8")
    print(json.dumps(manifest, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
