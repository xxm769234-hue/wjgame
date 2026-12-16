import argparse
import datetime
import json
import urllib.error
import urllib.request

from inspect_guard_server import BASE, ROOT, NoRedirect, saved_sessions


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--output", required=True)
    args = parser.parse_args()
    config = json.loads((ROOT / "Assets/_Imported/weijun-game-project/Assets/Resources/ApiConfig.json").read_text(encoding="utf-8-sig"))
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), NoRedirect())
    report = {"readOnly": True, "checkedAt": datetime.datetime.now(datetime.timezone.utc).isoformat(), "guides": []}
    for token, player in saved_sessions():
        request = urllib.request.Request(BASE + "/onboarding/guides", headers={
            "Authorization": "Bearer " + token, "Accept": "application/json",
            "X-Client-Channel": "DEFAULT", "X-Client-Version-Code": str(config["clientVersionCode"])}, method="GET")
        try:
            with opener.open(request, timeout=20) as response:
                body = json.load(response)
                report["httpStatus"] = response.status
            report["code"] = body.get("code")
            if report["code"] != 200:
                continue
            for guide in body.get("data") or []:
                item = {key: guide.get(key) for key in (
                    "guideCode", "guideVersion", "instanceId", "stateVersion", "status", "available")}
                step = guide.get("currentStep") or {}
                item["currentStep"] = {key: step.get(key) for key in (
                    "stepCode", "sequence", "actionKey", "completionType")}
                report["guides"].append(item)
            break
        except urllib.error.HTTPError as error:
            report["httpStatus"] = error.code
        except (OSError, ValueError) as error:
            report["errorType"] = type(error).__name__
    destination = ROOT / args.output
    destination.parent.mkdir(parents=True, exist_ok=True)
    destination.write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
    print(json.dumps(report, ensure_ascii=False))


if __name__ == "__main__":
    main()
