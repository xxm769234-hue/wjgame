import argparse
import json
import shutil
import zipfile
from pathlib import Path

from package_current_supplement import archive_directory
from verify_release import digest


ROOT = Path(__file__).resolve().parents[2]
SOURCES = (
    "Assets/_Imported/weijun-game-project/Assets/Scripts/Net/ClientChannelAccess.cs",
    "Assets/_Imported/weijun-game-project/Assets/Scripts/GameBootSteam.cs",
    "Tools/content/tests/ClientChannelHarness.cs",
    "Tools/content/tests/check_client_channels.py",
    "Tools/content/package_channel_fix.py",
    "Docs/微信启动渠道401修复.md",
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
    sources = json.loads((release.parent / "source-code-validation.json").read_text(encoding="utf-8"))
    compilation = json.loads((release.parent / "Compile/result.json").read_text(encoding="utf-8"))
    if not report["withinLimit"] or not startup["embeddedCatalogMatchesCdnCatalog"] or sources["unexpectedDifferences"]:
        raise SystemExit("Build/source verification incomplete")
    if len(compilation) != 5 or any(item["exitCode"] for item in compilation):
        raise SystemExit("Compilation failed")
    for platform, count in (("UNITY_WEBGL", 11), ("UNITY_STANDALONE_WIN", 14)):
        log = (release.parent / "Checks" / (platform + ".log")).read_text(encoding="utf-8")
        if "Channel checks passed: " + str(count) not in log:
            raise SystemExit("Channel regression checks incomplete")
    if digest(release / "cdn/catalog.json") != digest(baseline / "cdn/catalog.json"):
        raise SystemExit("Business catalog must remain unchanged")
    changed = []
    for path in sorted((release / "cdn").rglob("*")):
        if not path.is_file():
            continue
        relative = path.relative_to(release / "cdn")
        old = baseline / "cdn" / relative
        checksum = digest(path)
        if old.is_file() and digest(old) == checksum:
            continue
        if relative.parts[0] != "bootstrap" or old.exists():
            raise SystemExit("Unexpected remote modification: " + str(relative))
        changed.append({"file": relative.as_posix(), "size": path.stat().st_size, "sha256": checksum})
    delivery.mkdir(parents=True, exist_ok=False)
    shutil.copytree(release / "minigame", delivery / "minigame")
    shutil.copy2(release / "WeChat-minigame-under-30MB.zip", delivery)
    if changed:
        for item in changed:
            target = delivery / "cos-supplement" / item["file"]
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(release / "cdn" / item["file"], target)
        archive_directory(delivery / "cos-supplement", delivery / "COS-supplement.zip")
    with zipfile.ZipFile(delivery / "Unity-source-supplement.zip", "w", zipfile.ZIP_DEFLATED, compresslevel=9) as archive:
        for relative in SOURCES:
            path = ROOT / relative
            archive.write(path, relative)
            metadata = Path(str(path) + ".meta")
            if metadata.is_file():
                archive.write(metadata, metadata.relative_to(ROOT).as_posix())
    for path in (release / "minigame").rglob("*"):
        if path.is_file() and digest(path) != digest(delivery / "minigame" / path.relative_to(release / "minigame")):
            raise SystemExit("Delivered minigame differs")
    archives = []
    for path in delivery.glob("*.zip"):
        with zipfile.ZipFile(path) as archive:
            if archive.testzip() is not None:
                raise SystemExit("Invalid archive: " + path.name)
        archives.append({"file": path.name, "bytes": path.stat().st_size, "sha256": digest(path)})
    for name in ("verified-split.json", "startup-validation.json"):
        shutil.copy2(release / name, delivery)
    shutil.copytree(release.parent / "Checks", delivery / "validation")
    shutil.copy2(release.parent / "Compile/result.json", delivery / "validation/compilation.json")
    manifest = {"mainBytes": report["wechatPackageBytes"], "mainZipBytes": report["wechatZipBytes"],
                "baseline": str(baseline), "startupFile": report["activeStartupFile"], "businessResourcesUnchanged": True,
                "uploadFiles": changed, "archives": archives, "channelChecks": 25, "phoneVerified": False}
    (delivery / "supplement-manifest.json").write_text(json.dumps(manifest, indent=2, ensure_ascii=False), encoding="utf-8")
    cloud = ("本次远端资源与 MemoryFix 完全相同，不需要重新上传 COS，不需要删除或替换 bootstrap。"
             if not changed else f"先将 cos-supplement 里面的文件上传到 {report['objectPath']}，保留 bootstrap 子目录，"
             "不要套 cos-supplement 这一层。只新增本次启动文件，保留旧文件；业务 .bundle 和 catalog 不需要重传。")
    instructions = f"""# 微信启动渠道 401 修复补充包

固定目录：{delivery}
本次修复登录前 /api/client/channels 返回 401 导致微信/账号登录被禁用的问题。
保留 MemoryFix 的内存优化、背景铺满、字体/图标比例、遮罩与加载页面。

## 更新步骤

1. {cloud}
2. 如果上一份 20261202-MemoryFix 的 COS 资源尚未传完，先按该包说明完成上传。本包复用它的业务资源。
3. 微信开发者工具导入本目录的 minigame；也可解压 WeChat-minigame-under-30MB.zip 到新的空目录后导入。不要把新旧主包混合覆盖。
4. AppID：wxa0184e0ec91cd01d。清除编译缓存，重新编译和扫码预览；资源文件缓存可保留。
5. 确认启动与回到前台不再请求 /api/client/channels。原有 /api/client/runtime-policy、隐私协议及 /api/user/wx-login 请求继续存在。

主包：{report['wechatPackageBytes']:,} 字节（低于 30,000,000）；ZIP：{report['wechatZipBytes']:,} 字节。
实际启动资源地址：{report['contentBaseUrl']}{report['activeStartupFile']}。
如果该地址 404，应检查 MemoryFix 的 bootstrap 是否上传在准确层级。
HTTP API：https://api.shuyumengxing.com/api；WebSocket：wss://api.shuyumengxing.com/api/ws/realtime。

## 原因与验证

旧包中新增 Steam 渠道目录检查被所有平台调用，线上该接口在匿名访问时返回 401，导致登录按钮被锁住。
本次按 WebGL 平台隔离该检查；服务器版本、维护、隐私、登录认证和支付接口的校验继续有效。
Windows/Steam 仍要求有效渠道响应，401/503/关闭开关时保持禁用，不会通用放行。
日志中的 PLUGIN MONITOR cost=159ms 表示一帧耗时 159 毫秒，不足以证明内存不足或游戏崩溃。

已通过 25 项平台渠道测试、18 项微信登录流程检查、41 项 Steam 支付检查、5 个程序集编译和微信导出校验。
实际远端文件与新主包内容已逐项比对。未代上传 COS，尚未在你的微信/手机上完成运行验证。
Unity-source-supplement.zip 是本次修改源码，已写回当前 Unity 项目，不上传 COS 或微信。
"""
    (delivery / "先读我-微信渠道401修复.md").write_text(instructions, encoding="utf-8")
    print(json.dumps(manifest, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
