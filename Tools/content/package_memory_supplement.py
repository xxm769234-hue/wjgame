import argparse
import json
import shutil
import zipfile
from pathlib import Path

from package_current_supplement import archive_directory, scene_bytes
from verify_release import digest


ROOT = Path(__file__).resolve().parents[2]
SOURCES = (
    "Assets/Editor/GameContentBuild.cs",
    "Assets/_Project/Scripts/Content/GameContent.cs",
    "Assets/_Project/Scripts/Content/PageTurnTransition.cs",
    "Assets/_Imported/weijun-game-project/Assets/Scripts/UI/ProjectSpriteRegistry.cs",
    "Assets/_Imported/weijun-game-project/Assets/Editor/ProjectSpriteRegistryBuilder.cs",
    "Tools/content/GameContentWeChatRuntime.cs",
    "Tools/content/release-profile.json",
    "Tools/content/prepare_memory_rebuild.py",
    "Tools/content/package_memory_supplement.py",
    "Tools/content/AuditMobileMemory.cs",
    "Tools/content/ValidateMobileMemory.cs",
    "Tools/content/audit_bundle_memory.py",
    "Tools/content/tests/check_content_downloads.py",
    "Tools/content/tests/ContentDownloadHarness.cs",
    "Docs/微信登录后内存峰值修复.md",
)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("release", type=Path)
    parser.add_argument("baseline", type=Path)
    parser.add_argument("delivery", type=Path)
    args = parser.parse_args()
    release, baseline, delivery = args.release.resolve(), args.baseline.resolve(), args.delivery.resolve()
    report = json.loads((release / "verified-split.json").read_text(encoding="utf-8"))
    startup = json.loads((release / "startup-validation.json").read_text(encoding="utf-8"))
    source = json.loads((release.parent / "source-code-validation.json").read_text(encoding="utf-8"))
    compilation = json.loads((release.parent / "Compile/result.json").read_text(encoding="utf-8"))
    before = json.loads((release.parent / "bundle-memory-before.json").read_text(encoding="utf-8"))
    after = json.loads((release.parent / "bundle-memory-after.json").read_text(encoding="utf-8"))
    if not report["withinLimit"] or source["unexpectedDifferences"] or startup["serializedClientVersionCode"] < 10005:
        raise SystemExit("Release verification incomplete")
    if len(compilation) != 5 or any(item["exitCode"] for item in compilation) or not (release.parent / "build-complete.txt").is_file():
        raise SystemExit("Compilation or Unity validation incomplete")
    if after["sceneTexturePayloadBytes"] >= before["sceneTexturePayloadBytes"] or after["homePreloadBundleBytes"] >= before["homePreloadBundleBytes"]:
        raise SystemExit("Memory/download regression")
    delivery.mkdir(parents=True, exist_ok=False)
    shutil.copytree(release / "minigame", delivery / "minigame")
    shutil.copy2(release / "WeChat-minigame-under-30MB.zip", delivery)
    delta = delivery / "cos-supplement"
    delta.mkdir()
    changed, reused = [], []
    for path in sorted((release / "cdn").rglob("*")):
        if not path.is_file():
            continue
        relative = path.relative_to(release / "cdn")
        old = baseline / "cdn" / relative
        item = {"file": relative.as_posix(), "size": path.stat().st_size, "sha256": digest(path)}
        if old.is_file() and old.stat().st_size == item["size"] and digest(old) == item["sha256"]:
            reused.append(item)
            continue
        if old.exists() and path.suffix == ".bundle":
            raise SystemExit("Immutable bundle name collision")
        target = delta / relative
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(path, target)
        if digest(target) != item["sha256"]:
            raise SystemExit("Copy verification failed")
        changed.append(item)
    archive_directory(delta, delivery / "COS-supplement.zip")
    shutil.copytree(release / "cdn", delivery / "COS-full-if-needed")
    with zipfile.ZipFile(delivery / "Unity-source-supplement.zip", "w", zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
        for relative in SOURCES:
            path = ROOT / relative
            archive.write(path, relative)
            metadata = Path(str(path) + ".meta")
            if metadata.is_file():
                archive.write(metadata, metadata.relative_to(ROOT).as_posix())
    for name in ("verified-split.json", "startup-validation.json"):
        shutil.copy2(release / name, delivery)
    for name in ("bundle-memory-before.json", "bundle-memory-after.json", "mobile-memory-audit.json", "source-code-validation.json"):
        shutil.copy2(release.parent / name, delivery)
    shutil.copy2(release.parent / "Compile/result.json", delivery / "compilation-result.json")
    shutil.copy2(release.parent / "build-complete.txt", delivery)
    result = {"mainBytes": report["wechatPackageBytes"], "mainZipBytes": report["wechatZipBytes"],
              "startup": report["activeStartupFile"], "objectPath": report["objectPath"],
              "uploadBytes": sum(item["size"] for item in changed), "uploadFiles": len(changed),
              "reusedFiles": len(reused), "cloudBaselineVerified": False, "phoneVerified": False,
              "beforeHomeDownloadBytes": before["homePreloadBundleBytes"], "afterHomeDownloadBytes": after["homePreloadBundleBytes"],
              "beforeSceneTexturePayloadBytes": before["sceneTexturePayloadBytes"], "afterSceneTexturePayloadBytes": after["sceneTexturePayloadBytes"],
              "files": changed, "reused": reused}
    (delivery / "supplement-manifest.json").write_text(json.dumps(result, indent=2, ensure_ascii=False), encoding="utf-8")
    startup_url = report["contentBaseUrl"] + report["activeStartupFile"]
    instructions = f"""# 微信登录后内存修复包

固定目录：{delivery}
主包目录 {report['wechatPackageBytes']:,} 字节，低于 30,000,000 字节；ZIP {report['wechatZipBytes']:,} 字节。
资源补充 {len(changed)} 个文件、{result['uploadBytes']:,} 字节；其大小不受主包 30 MB 限制。
本包包含此前背景铺满、图标和字体比例、全屏遮罩、加载界面、任务拖动修复，以及本次内存优化。

## 1. 先上传 COS 补充资源

Bucket：shuyumengxing-assets-1443558543；地域：ap-guangzhou。
打开目录：{report['objectPath']}
上传 cos-supplement 文件夹里面的全部内容，保留 bootstrap 子目录。
也可解压 COS-supplement.zip 后上传；不要把 ZIP 本身当作游戏资源上传。
不要额外增加 cos-supplement、COS-full-if-needed、cdn 或压缩包名称这一层目录。
本次必须更新业务 .bundle 文件，不能只更新 bootstrap。
同名 catalog.json、catalog.sha256 覆盖；已有旧 .bundle 和旧 bootstrap 文件保留。
补充按本地 TextFix 包比对；若过去资源没传齐，改为上传 COS-full-if-needed 内全部内容到同一个目标目录。

文件对应关系：
- cos-supplement/*.bundle → {report['objectPath']}*.bundle
- cos-supplement/catalog.json → {report['objectPath']}catalog.json
- cos-supplement/bootstrap/* → {report['objectPath']}bootstrap/*

## 2. 核对启动文件与 CDN

完整地址：{startup_url}
上传后此地址应可下载，不应返回 404。若已缓存 404，刷新这个完整 URL。
刷新 {report['contentBaseUrl']}catalog.json 和 catalog.sha256。
新哈希资源不用覆盖旧哈希文件，旧客户端仍可能使用它们。

## 3. 再更新微信开发者工具

导入本目录 minigame，AppID：wxa0184e0ec91cd01d。
或者将 WeChat-minigame-under-30MB.zip 解压到新的空文件夹，再导入。
使用完整新主包，不要只覆盖 game.js 或某一个 WASM。
确认 COS 上传完成后再编译、扫码预览；第二次测试保留资源缓存。

## 4. 真机复测

先测微信登录并等待进入主页，再打开任务、背包、角色，切换经营/战斗并返回主页。
观察是否仍出现内存提示、图标缺失、字形拉伸或灰黑遮罩未铺满。
如仍退出，提供手机型号、微信版本、退出时刻和最后几条 [GameContentMemory] 日志；不要发送 token。
日志会记录 Unity 分配/保留内存及 ASTC 支持情况，不能代表微信进程全部内存。

## 本地测量

主页预加载下载依赖：{before['homePreloadBundleBytes'] / 1e6:.1f} MB → {after['homePreloadBundleBytes'] / 1e6:.1f} MB。
主页依赖包中序列化贴图数据：{before['sceneTexturePayloadBytes'] / 1e6:.1f} MB → {after['sceneTexturePayloadBytes'] / 1e6:.1f} MB。
以上不是手机实测 RAM；资源包可能包含未实例化的图片，也不包含微信/GPU 全部开销。
字体图集和原图布局比例保留，小图采样尺寸降低。ASTC 不受支持的设备可能回退解压，仍需要在问题手机上验证。
本地已生成并验证发布文件；未代上传 COS/CDN，未在你的手机上验证。

Unity-source-supplement.zip 是本次新增/修改源码补充，已经写入当前项目；不要上传 COS 或微信。
发布副本包含当前源码，正式接口仍为 https://api.shuyumengxing.com/api，WebSocket 为 wss://api.shuyumengxing.com/api/ws/realtime。
"""
    (delivery / "先读我-上传与真机复测.md").write_text(instructions, encoding="utf-8")
    print(json.dumps({key: value for key, value in result.items() if key not in ("files", "reused")}, indent=2, ensure_ascii=False))


if __name__ == "__main__":
    main()
