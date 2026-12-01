"""Read enemy/stage configuration from the current Unity API and saved session."""
import argparse
import datetime
import json
import os
from pathlib import Path
import re
import urllib.error
import urllib.request
import winreg

ROOT = Path(__file__).resolve().parents[2]
OUTPUT = ROOT / 'Builds/EnemyAnimationMapping'


def preferences():
    settings = (ROOT / 'ProjectSettings/ProjectSettings.asset').read_text(encoding='utf-8')
    company = re.search(r'^  companyName: (.+)$', settings, re.M)[1].strip()
    product = re.search(r'^  productName: (.+)$', settings, re.M)[1].strip()
    allowed = {'AuthToken', 'PlayerId', 'LoginState', 'ApiBaseUrlOverride',
               'weijun.backend.token', 'weijun.backend.playerId'}
    saved = {}
    with winreg.OpenKey(winreg.HKEY_CURRENT_USER, 'Software\\Unity\\UnityEditor\\' + company + '\\' + product) as registry:
        for index in range(winreg.QueryInfoKey(registry)[1]):
            name, value, value_type = winreg.EnumValue(registry, index)
            name = re.sub(r'_h\d+$', '', name)
            if name in allowed:
                saved[name] = value.rstrip(b'\0').decode('utf-8') if isinstance(value, bytes) else value
    return saved


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, request, file_pointer, code, message, headers, new_url):
        return None


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--stages', nargs='*', type=int)
    args = parser.parse_args()
    saved = preferences()
    config = json.loads((ROOT / 'Assets/_Imported/weijun-game-project/Assets/Resources/ApiConfig.json').read_text(encoding='utf-8-sig'))
    base = (saved.get('ApiBaseUrlOverride') or os.environ.get('WEIJUN_API_BASE_URL') or config['developmentBaseUrl']).rstrip('/')
    token = saved.get('AuthToken') or saved.get('weijun.backend.token')
    if not token:
        raise SystemExit('No saved Unity authenticated session; sign in through Launch first.')
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), NoRedirect())
    report = {'checkedAt': datetime.datetime.now(datetime.timezone(datetime.timedelta(hours=8))).isoformat(),
              'baseUrl': base, 'source': 'Fresh GET requests using the Unity project endpoint rules and saved session; not an in-memory network capture.',
              'responses': {}}
    endpoints = {'config': '/idle-adventure/config', 'skills': '/idle-adventure/skills', 'rewards': '/idle-adventure/stage-rewards'}
    if args.stages:
        endpoints = {f'stage_{stage}': f'/idle-adventure/stages/{stage}/enemies' for stage in args.stages}
    for name, path in endpoints.items():
        request = urllib.request.Request(base + path, headers={
            'Authorization': 'Bearer ' + token, 'Accept': 'application/json',
            'X-Client-Channel': config.get('clientChannel', 'DEFAULT'),
            'X-Client-Version-Code': str(config.get('clientVersionCode', 10001))}, method='GET')
        try:
            with opener.open(request, timeout=15) as response:
                payload = json.load(response)
                result = {'path': path, 'httpStatus': response.status, 'body': payload}
        except urllib.error.HTTPError as error:
            result = {'path': path, 'httpStatus': error.code, 'error': 'HTTP request rejected'}
        except Exception as error:
            result = {'path': path, 'errorType': type(error).__name__, 'error': str(error).replace(token, '[redacted]')}
        report['responses'][name] = result
        print(json.dumps({'endpoint': name, 'httpStatus': result.get('httpStatus'), 'code': result.get('body', {}).get('code'),
                          'error': result.get('error')}, ensure_ascii=False), flush=True)
        if result.get('httpStatus') in (401, 403):
            break
    OUTPUT.mkdir(parents=True, exist_ok=True)
    filename = 'live-stages.json' if args.stages else 'live-reference.json'
    (OUTPUT / filename).write_text(json.dumps(report, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')


if __name__ == '__main__':
    main()
