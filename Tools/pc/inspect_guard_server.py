import argparse
import datetime
import json
import re
import urllib.error
import urllib.parse
import urllib.request
import winreg
from pathlib import Path


BASE = "https://api.shuyumengxing.com/api"
ROOT = Path(__file__).resolve().parents[2]


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, request, file_pointer, code, message, headers, new_url):
        return None


def saved_sessions():
    paths = ["Software\\ShuYuMengXing\\书屿梦行",
             "Software\\Unity\\UnityEditor\\DefaultCompany\\My project (2)"]
    seen = set()
    for path in paths:
        try:
            registry = winreg.OpenKey(winreg.HKEY_CURRENT_USER, path)
        except FileNotFoundError:
            continue
        with registry:
            values = {}
            for index in range(winreg.QueryInfoKey(registry)[1]):
                name, value, _ = winreg.EnumValue(registry, index)
                name = re.sub(r"_h\d+$", "", name)
                if name not in {"AuthToken", "PlayerId", "PlayerIdLong", "weijun.backend.token"}:
                    continue
                values[name] = value.rstrip(b"\0").decode("utf-8") if isinstance(value, bytes) else value
        token = values.get("AuthToken") or values.get("weijun.backend.token")
        player = values.get("PlayerIdLong") or values.get("PlayerId")
        if token and player and token not in seen:
            seen.add(token)
            yield token, int(player)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    config = json.loads((ROOT / "Assets/_Imported/weijun-game-project/Assets/Resources/ApiConfig.json").read_text(encoding="utf-8-sig"))
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), NoRedirect())
    report = {"checkedAt": datetime.datetime.now(datetime.timezone.utc).isoformat(), "baseUrl": BASE,
              "readOnly": True, "authenticated": False, "responses": {}}

    def fetch(path, token):
        request = urllib.request.Request(BASE + path, headers={"Authorization": "Bearer " + token,
            "Accept": "application/json", "X-Client-Channel": "DEFAULT",
            "X-Client-Version-Code": str(config["clientVersionCode"])}, method="GET")
        try:
            with opener.open(request, timeout=20) as response:
                body = json.load(response)
                return {"httpStatus": response.status, "body": body}
        except urllib.error.HTTPError as error:
            return {"httpStatus": error.code}
        except (OSError, ValueError) as error:
            return {"errorType": type(error).__name__}

    for token, player in saved_sessions():
        skills = fetch("/idle-adventure/skills", token)
        print(json.dumps({"request": "skills", "httpStatus": skills.get("httpStatus")}), flush=True)
        if skills.get("httpStatus") != 200 or skills.get("body", {}).get("code") != 200:
            report["lastAuthenticationCheck"] = {"httpStatus": skills.get("httpStatus"), "errorType": skills.get("errorType")}
            continue
        report["authenticated"] = True
        report["responses"]["skills"] = skills
        for name, path in (("buffPresets", "/idle-adventure/buff-presets"),
                           ("stage4", "/idle-adventure/stages/4/enemies"),
                           ("stage5", "/idle-adventure/stages/5/enemies"),
                           ("fieldBuffs", "/idle-adventure/field-buffs"),
                           ("progress", f"/idle-adventure/players/{player}/progress")):
            result = fetch(path, token)
            report["responses"][name] = result
            print(json.dumps({"request": name, "httpStatus": result.get("httpStatus")}), flush=True)
            if result.get("httpStatus") in (401, 403):
                break
        progress = report["responses"].get("progress", {}).get("body", {}).get("data") or {}
        session_key = progress.get("running_session_key") or progress.get("runningSessionKey")
        if session_key:
            result = fetch(f"/idle-adventure/players/{player}/sessions/" + urllib.parse.quote(session_key, safe=""), token)
            report["responses"]["session"] = result
            print(json.dumps({"request": "session", "httpStatus": result.get("httpStatus")}), flush=True)
        else:
            report["sessionUnavailable"] = "No running session key returned by the server progress endpoint."
        break
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
    print(json.dumps({"authenticated": report["authenticated"], "readOnly": True}))


if __name__ == "__main__":
    main()
