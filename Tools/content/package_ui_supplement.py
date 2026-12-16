import argparse
import json
import re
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
    parser.add_argument("--loading-fix", action="store_true")
    parser.add_argument("--icon-fix", action="store_true")
    parser.add_argument("--text-fix", action="store_true")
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
    loading_checks = 0
    if args.cache_fix or args.loading_fix:
        loading_check = (release.parent / "unity-loading-check.log").read_text(encoding="utf-8-sig")
        loading_match = re.search(r"\[LoadingOverlayCheck\] PASS (\d+) checks", loading_check)
        if not loading_match or "return code 0" not in loading_check:
            raise ValueError("Loading UI validation did not pass")
        loading_checks = int(loading_match.group(1))
        if args.loading_fix and "custom fullscreen loading; real progress; local artwork; opaque coverage; retry; 5 screen shapes" not in loading_check:
            raise ValueError("Custom loading screen validation did not pass")
    if args.responsive_fix:
        responsive_check = (release.parent / "responsive-validation.log").read_text(encoding="utf-8-sig")
        if ("[HomeResponsiveLayoutCheck] PASS 5 screen shapes" not in responsive_check
                or "original background stretched edge-to-edge; no added backdrop" not in responsive_check
                or "nested modal size stable; full-screen shades block corner input" not in responsive_check
                or "return code 0" not in responsive_check):
            raise ValueError("Responsive layout validation did not pass")
    if args.icon_fix:
        icon_check = (release.parent / "responsive-validation.log").read_text(encoding="utf-8-sig")
        if (not args.responsive_fix or "[ScreenSpaceIconCheck] PASS" not in icon_check
                or "sprite replacement; rotated nonuniform parents; stable hit rectangles" not in icon_check):
            raise ValueError("Screen-space icon validation did not pass")
    if args.text_fix:
        text_check = (release.parent / "responsive-validation.log").read_text(encoding="utf-8-sig")
        if (not args.icon_fix or "[ScreenSpaceTextCheck] PASS" not in text_check
                or "dynamic text; repeated rebuild; alignment; unchanged rectangles" not in text_check):
            raise ValueError("Screen-space text validation did not pass")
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
                "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomePageModalBackdrop.cs",
                "Assets/_Imported/weijun-game-project/Assets/Scripts/WeChatPlatformBridge.cs",
                "Assets/_Imported/weijun-game-project/Assets/Plugins/WeChatPlatformBridge.jslib",
                "Tools/content/ValidateHomeResponsiveLayout.cs",
                "Tools/content/ValidateHomeBookLayout.cs",
                "Tools/content/tests/check_home_safe_area.cjs",
                "Tools/content/configure_current_release.py",
                "Docs/主页与弹窗屏幕适配修复.md",
            ))
        if args.loading_fix:
            source_files.extend((
                "Assets/_Project/Scripts/Content/ContentLoadingTheme.cs",
                "Assets/_Project/Resources/ContentLoadingTheme.asset",
                "Assets/Editor/GameContentBuild.cs",
                "Tools/content/verify_startup_config.py",
                "Docs/全屏资源加载界面.md",
            ))
        if args.icon_fix:
            source_files.extend((
                "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/ScreenSpaceIconAspect.cs",
                "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/HomePageBookView.cs",
                "Docs/主页图标比例修复.md",
            ))
        if args.text_fix:
            source_files.extend((
                "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/ScreenSpaceTextAspect.cs",
                "Tools/content/ValidateScreenSpaceText.cs",
                "Docs/主页文字比例修复.md",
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
        "loadingOverlayChecks": loading_checks,
        "customLoadingScreen": args.loading_fix,
        "responsiveLayoutFix": args.responsive_fix, "responsiveScreenShapes": 5 if args.responsive_fix else 0,
        "homeBackgroundMode": "stretch-original" if args.responsive_fix else None,
        "nestedModalLayoutFix": args.responsive_fix,
        "screenSpaceIconAspectFix": args.icon_fix,
        "screenSpaceTextAspectFix": args.text_fix,
        "cloudUploaded": False, "deviceRuntimeVerified": False,
    }
    (delivery / "supplement-manifest.json").write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    cloud_step = (
        f"1. 在 COS 桶 `{report['bucket']}` 中进入 `{report['objectPath']}bootstrap/`，"
        f"确认已经双击进入 bootstrap 子目录，再点击上传文件，选择本地 `{delta / 'bootstrap'}` 中的文件。"
        f"本次新增 {len(changed)} 个文件，合计 {sum(item['size'] for item in changed):,} 字节。"
        "不要上传到 20261127-01 上一层，不要再套 bootstrap 或 cos-supplement 文件夹，不要直接上传 ZIP。保留旧 bootstrap 文件。\n"
        f"2. 检查新启动文件：`{report['contentBaseUrl']}{report['activeStartupFile']}`。如曾缓存 404，刷新该 URL。"
        if changed else
        "1. 本次远端文件与上次发布完全相同，无需上传 COS 或刷新 CDN。"
    )
    title = "场景缓存读取优化（含任务滚动与面板切换修复）" if args.cache_fix else "任务滚动与面板切换修复"
    if args.responsive_fix:
        title = "多级弹窗与全屏遮罩修复（含主页拉伸、缓存、任务滚动修复）"
        shutil.copytree(release.parent / "layout-previews", delivery / "layout-previews")
    if args.loading_fix:
        title = "全屏资源加载页与自定义进度条（含此前界面修复）"
        shutil.copytree(release.parent / "loading-previews", delivery / "loading-previews")
    if args.icon_fix:
        title = "主页图标比例修复（含全屏加载、弹窗及此前界面修复）"
    if args.text_fix:
        title = "主页文字与图标比例修复（含全屏加载及此前界面修复）"
    cache_notes = """本次优先读取场景已有缓存，再下载缺失资源；加载界面区分本地读取和资源缺失。
缓存额度暂为 200 MB，尚未确认 AppID 的扩容额度。当前全部业务资源约 1.52 GB，不能承诺每次切换都免下载。
扩容需在微信后台实际获批，仅修改代码不等于开通容量。已获批时修改 content-config.js 的 BOOKDREAM_CACHE_STORAGE_MB 后重新编译。
验证缓存期间只清除编译缓存，不清除文件缓存或全部缓存。两次进入同一场景时比较控制台 [GameContent] Scene 日志中的 localBytes、missingBytes。
""" if args.cache_fix else ""
    layout_notes = """本次将原有完整主页背景按屏幕宽、高分别拉伸，铺满整个画面；书本与对应按钮、点击区域一起缩放。
已移除上版补加的木纹背景层，不留额外边框、不裁切原图。胶囊只影响附近按钮，不再缩小整页。
个人信息及其他主页面板继续按内容和安全区等比居中，打开、关闭不会累计缩小。
三级弹窗不再参与二级面板的尺寸计算，打开或关闭角色升级、装备、好友等弹窗时，底层面板大小和位置保持稳定。
各层半透明遮罩单独覆盖完整画布，包含安全区外的边缘；遮罩不改变弹窗内容尺寸，并阻止点击穿透到下层页面。
layout-previews 为 Unity 真实场景渲染预览，不是微信真机截图；其中示例昵称、余额等为场景初始文本，不代表线上玩家数据。
""" if args.responsive_fix else ""
    loading_notes = """资源准备期间显示完全遮住登录页面的加载页，沿用启动页背景、游戏 Logo 和项目 UI 美术。
自定义进度条按实际资源准备进度更新，场景打开阶段继续推进，场景就绪才显示 100%。界面仅显示简短状态，缓存容量信息保留在控制台日志。
加载页美术随启动资源打包，不依赖正在下载的场景资源；失败时可重试或返回登录。
loading-previews 是 Unity 场景渲染预览，展示模拟的 37% 进度及失败状态，不是真机下载截图。
""" if args.loading_fix else ""
    icon_notes = """主页原有书本背景继续按宽、高分别拉伸铺满屏幕。独立功能图标、货币图标与头像按原比例显示，避免被挤扁或拉宽。
图标修正只调整绘制网格；原有按钮位置和点击区域不变，头像圆形遮罩同步保持比例。运行时替换图标仍然生效。
""" if args.icon_fix else ""
    text_notes = """主页按钮名称、昵称、等级、货币数值等文字保持原始字形比例，背景继续拉伸铺满。
文字整体等比缩放，保留对齐方式、文字框与点击区域；动态昵称、余额及运行时新增的模式标题同样应用。
字体及字重沿用项目资源，文字 SDF 清晰度参数随显示缩放同步调整。
""" if args.text_fix else ""
    instructions = f"""# {title}

当前项目代码已修改，无需再次导入源码包。
修复任务列表从卡片和间隙拖动无响应；面板打开、关闭和内部切换立即生效；场景切换保留翻页。
{cache_notes}
{layout_notes}
{loading_notes}
{icon_notes}
{text_notes}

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
