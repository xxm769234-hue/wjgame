import argparse
import json
import re
import shutil
import zipfile
from pathlib import Path
from urllib.parse import urlsplit

from verify_release import digest, verify_remote


def validate_endpoint(value):
    if not value:
        return
    endpoint = urlsplit(value)
    if (endpoint.scheme != "https" or not endpoint.hostname or endpoint.username is not None
            or endpoint.password is not None or endpoint.query or endpoint.fragment
            or any(character.isspace() for character in value)):
        raise ValueError("Content CDN must be HTTPS without credentials, query, fragment or whitespace")


def read_endpoints(path):
    code = path.read_text(encoding="utf-8-sig")
    values = []
    for key in ("BOOKDREAM_BOOTSTRAP_BASE_URL", "BOOKDREAM_CONTENT_BASE_URL"):
        matches = re.findall(r"^GameGlobal\." + key + r'\s*=\s*("(?:[^"\\]|\\.)*")\s*;', code, re.M)
        if len(matches) != 1:
            raise ValueError("Expected one JSON string assignment for " + key)
        value = json.loads(matches[0])
        validate_endpoint(value)
        values.append(value)
    if bool(values[0]) != bool(values[1]):
        raise ValueError("Both bootstrap and business content URLs must be configured together")
    return values


def verify(release, app_id, profile_path=None):
    catalog, bundle_bytes = verify_remote(release)
    if any(bundle["size"] > 90_000_000 for bundle in catalog["bundles"]):
        raise ValueError("Remote bundle exceeds the 90 MB download safety budget")
    exported = release / "wechat-export/minigame"
    for filename in ("game.js", "game.json", "project.config.json", "content-config.js"):
        if not (exported / filename).is_file():
            raise ValueError("Missing converted minigame output: " + filename)
    project = json.loads((exported / "project.config.json").read_text(encoding="utf-8-sig"))
    if project.get("appid") != app_id or project.get("compileType") != "game":
        raise ValueError("WeChat AppID or project type mismatch")
    game = json.loads((exported / "game.json").read_text(encoding="utf-8-sig"))
    for subpackage in game.get("subpackages", game.get("subPackages", [])):
        path = (exported / subpackage["root"]).resolve()
        if not path.is_relative_to(exported.resolve()) or not path.is_dir():
            raise ValueError("Invalid or missing WeChat subpackage")
    code = (exported / "game.js").read_text(encoding="utf-8")
    if "import './content-config';" not in code or "DATA_CDN: GameGlobal.BOOKDREAM_BOOTSTRAP_BASE_URL" not in code:
        raise ValueError("External CDN configuration was not connected to the WeChat loader")
    deployment_path = release / "deployment-config.json"
    deployment = json.loads(deployment_path.read_text(encoding="utf-8")) if deployment_path.exists() else {}
    if profile_path is not None:
        profile = json.loads(profile_path.read_text(encoding="utf-8-sig"))
        if profile["contentVersion"] != catalog["contentVersion"] or profile["wechatAppId"] != app_id:
            raise ValueError("Release profile content version or AppID does not match this build")
        content_url = profile.get("cdnBaseUrl", "")
        validate_endpoint(content_url)
        content_url = content_url.rstrip("/") + "/" if content_url else ""
        object_path = profile["objectPrefix"].strip("/") + "/" + catalog["contentVersion"] + "/"
        if content_url and urlsplit(content_url).path != "/" + object_path:
            raise ValueError("CDN URL path does not match objectPrefix and contentVersion")
        bootstrap_url = content_url + "bootstrap" if content_url else ""
        cache_storage_mb = profile.get("wechatCacheStorageMB", 200)
        if type(cache_storage_mb) is not int or cache_storage_mb < 200:
            raise ValueError("wechatCacheStorageMB must be an integer of at least 200")
        config = ("GameGlobal.BOOKDREAM_BOOTSTRAP_BASE_URL = " + json.dumps(bootstrap_url) + ";\n"
                  + "GameGlobal.BOOKDREAM_CONTENT_BASE_URL = " + json.dumps(content_url) + ";\n"
                  + "GameGlobal.BOOKDREAM_CACHE_STORAGE_MB = " + json.dumps(cache_storage_mb) + ";\n"
                  + "if (typeof globalThis !== 'undefined') globalThis.BOOKDREAM_CONTENT_BASE_URL = GameGlobal.BOOKDREAM_CONTENT_BASE_URL;\n")
        for directory in (exported, release / "minigame"):
            directory.mkdir(exist_ok=True)
            (directory / "content-config.js").write_text(config, encoding="utf-8")
        deployment = {"contentVersion": catalog["contentVersion"], "appId": app_id,
                      "bucket": profile.get("bucket", ""), "region": profile.get("region", ""),
                      "objectPath": object_path, "contentBaseUrl": content_url, "bootstrapBaseUrl": bootstrap_url}
        deployment["wechatCacheStorageMB"] = cache_storage_mb
        deployment_path.write_text(json.dumps(deployment, indent=2), encoding="utf-8")
    wasm = list(exported.rglob("*.wasm.br"))
    if not wasm or any(path.stat().st_size == 0 for path in wasm):
        raise ValueError("Compressed WeChat WebAssembly output is missing")
    startup = release / "wechat-export/webgl"
    startup_files = list(startup.glob("*.webgl.data.unityweb.bin.txt"))
    if len(startup_files) != 1:
        raise ValueError("Expected exactly one remote startup data file")
    bootstrap = release / "cdn/bootstrap"
    bootstrap.mkdir(exist_ok=True)
    shutil.copy2(startup_files[0], bootstrap / startup_files[0].name)
    for directory in ("Assets", "StreamingAssets"):
        if (startup / directory).is_dir():
            shutil.copytree(startup / directory, bootstrap / directory, dirs_exist_ok=True)
    startup_entries = []
    for path in sorted(bootstrap.rglob("*")):
        if path.is_file():
            if path.stat().st_size >= 100_000_000:
                raise ValueError("Startup resource exceeds the WeChat single-download limit")
            startup_entries.append({"file": path.relative_to(release / "cdn").as_posix(),
                                    "size": path.stat().st_size, "sha256": digest(path)})
    minigame = release / "minigame"
    # Keep the operator's editable deployment configuration on ordinary re-verification.
    preserve_config = (minigame / "content-config.js").is_file()
    shutil.copytree(exported, minigame, dirs_exist_ok=True,
                    ignore=lambda directory, names: ["content-config.js"] if preserve_config and Path(directory) == exported else [])
    bootstrap_url, content_url = read_endpoints(minigame / "content-config.js")
    cache_config = (minigame / "content-config.js").read_text(encoding="utf-8-sig")
    cache_matches = re.findall(r"^GameGlobal\.BOOKDREAM_CACHE_STORAGE_MB\s*=\s*(\d+)\s*;", cache_config, re.M)
    cache_storage_mb = int(cache_matches[0]) if len(cache_matches) == 1 else deployment.get("wechatCacheStorageMB", 200)
    if cache_storage_mb < 200 or len(cache_matches) > 1:
        raise ValueError("Invalid WeChat file cache storage configuration")
    namespace_code = (minigame / "unity-namespace.js").read_text(encoding="utf-8-sig")
    if "BOOKDREAM_CACHE_STORAGE_MB" not in namespace_code and not re.search(r"maxStorage:\s*" + str(cache_storage_mb) + r"\s*,", namespace_code):
        raise ValueError("WeChat file cache setting is not connected to the SDK")
    endpoints_configured = bool(content_url and bootstrap_url)
    files = sorted(path for path in minigame.rglob("*") if path.is_file())
    package_bytes = sum(path.stat().st_size for path in files)
    if package_bytes > 30_000_000:
        raise ValueError("Minigame directory exceeds 30,000,000 bytes")
    archive = release / "WeChat-minigame-under-30MB.zip"
    with zipfile.ZipFile(archive, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=9) as output:
        for path in files:
            output.write(path, path.relative_to(minigame).as_posix())
    object_files = sorted(path for path in (release / "cdn").rglob("*") if path.is_file())
    report = {
        "contentVersion": catalog["contentVersion"],
        "appId": app_id,
        "wechatConverted": True,
        "wechatCacheStorageMB": cache_storage_mb,
        "wechatPackageBytes": package_bytes,
        "wechatZipBytes": archive.stat().st_size,
        "limitBytes": 30_000_000,
        "withinLimit": True,
        "objectStorageBytes": sum(path.stat().st_size for path in object_files),
        "businessBundleBytes": bundle_bytes,
        "remoteBundleCount": len(catalog["bundles"]),
        "largestRemoteBundleBytes": max(bundle["size"] for bundle in catalog["bundles"]),
        "resourceCount": len(catalog["assets"]),
        "remoteBundle30MBLimit": False,
        "remoteDownloadSafetyBudgetBytes": 90_000_000,
        "allRemoteBundleHashesVerified": True,
        "activeStartupFile": "bootstrap/" + startup_files[0].name,
        "startupResources": startup_entries,
        "cdnConfigured": endpoints_configured,
        "clientEndpointsConfigured": endpoints_configured,
        "contentBaseUrl": content_url,
        "bootstrapBaseUrl": bootstrap_url,
        "bucket": deployment.get("bucket", ""),
        "region": deployment.get("region", ""),
        "objectPath": deployment.get("objectPath", ""),
        "cloudResourcesVerified": False,
        "cloudUploaded": False,
        "devtoolsRuntimeVerified": False,
        "wechatUploadReady": False,
        "remainingSteps": ([] if endpoints_configured else ["Configure content-config.js"])
            + ["Upload resources to COS and verify CDN paths", "Enable Unity fast-adaptation capability for AppID", "Import and preview in WeChat Developer Tools"]
    }
    (release / "verified-split.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    object_path = deployment.get("objectPath", f"game-assets/webgl/{catalog['contentVersion']}/")
    configured_message = ("客户端的启动数据和业务资源 HTTPS 地址已填写，ZIP 已同步更新。云端文件是否可下载仍需上传后检查。"
                          if endpoints_configured else "两个资源地址尚未填写，当前包尚不能下载启动数据。")
    instructions = f"""# 书屿梦行：手动上传

这次只需要两部分：

- `minigame/`：导入微信开发者工具的游戏目录，共 {package_bytes:,} 字节（{package_bytes / 1_000_000:.3f} MB），小于 30 MB。`WeChat-minigame-under-30MB.zip` 是它的压缩副本。
- `cdn/`：上传腾讯云 COS 的资源，共 {report['objectStorageBytes']:,} 字节。保留文件名及 `bootstrap/` 子目录。不要把它放进微信代码包。

## 操作顺序

1. 打开腾讯云 COS 存储桶 `{deployment.get('bucket') or '待填写'}`，地域 `{deployment.get('region') or '待填写'}`。将 `cdn/` 下所有文件上传到 `{object_path}`，保留 `bootstrap/` 子目录，不额外套一层 `cdn/`。
2. `minigame/content-config.js` 的资源地址如下：

```javascript
GameGlobal.BOOKDREAM_BOOTSTRAP_BASE_URL = {json.dumps(bootstrap_url)};
GameGlobal.BOOKDREAM_CONTENT_BASE_URL = {json.dumps(content_url)};
```

{configured_message} 后续如手动修改该文件，运行校验脚本可更新 ZIP，已填写的配置会保留。

3. 在微信公众平台为 AppID `{app_id}` 开通“快适配”能力，配置 downloadFile 和 request 合法域名 `{('https://' + urlsplit(content_url).netloc) if content_url else '待填写'}`（域名处不带目录）。用稳定版微信开发者工具导入 `minigame/`，编译并真机预览后再上传。

后端 HTTP API 基础地址为 `https://api.shuyumengxing.com/api`，WebSocket 完整地址为 `wss://api.shuyumengxing.com/api/ws/realtime`。客户端接口路径使用 `/user/login`、`/ws/realtime` 等，不再添加 `/api`。微信后台 request 合法域名加入 `https://api.shuyumengxing.com`，socket 合法域名加入 `wss://api.shuyumengxing.com`，合法域名不带 `/api` 等路径。

## 已完成与待配置

官方微信 SDK 转换、包体大小检查和业务 Bundle SHA-256 校验已完成。{configured_message} 未执行云上传，也未通过微信开发者工具或真机运行验收。

`bundle-build/`、`wechat-export/`、日志及 Unity 工程都不需要上传。详细大小和校验信息见 `verified-split.json`。
"""
    (release / "手动上传说明.md").write_text(instructions, encoding="utf-8")
    return report


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("release", type=Path)
    parser.add_argument("--appid", required=True)
    parser.add_argument("--profile", type=Path, help="Apply this matching release profile to both exported configurations before packaging")
    args = parser.parse_args()
    print(json.dumps(verify(args.release, args.appid, args.profile), indent=2))


if __name__ == "__main__":
    main()
