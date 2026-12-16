import json
import urllib.error
import urllib.request

from inspect_guard_server import BASE, ROOT, NoRedirect, saved_sessions


def main():
    config = json.loads((ROOT / 'Assets/_Imported/weijun-game-project/Assets/Resources/ApiConfig.json').read_text(encoding='utf-8-sig'))
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), NoRedirect())
    report = {'readOnly': True, 'authenticated': False}
    for token, player in saved_sessions():
        headers = {'Authorization': 'Bearer ' + token, 'Accept': 'application/json',
                   'X-Client-Channel': 'DEFAULT', 'X-Client-Version-Code': str(config['clientVersionCode'])}
        request = urllib.request.Request(BASE + '/card-draw/current', headers=headers, method='GET')
        try:
            with opener.open(request, timeout=15) as response:
                body = json.load(response)
            report['code'] = body.get('code')
            if body.get('code') != 200:
                continue
            report['authenticated'] = True
            report['pool'] = body.get('data')
            schema_request = urllib.request.Request(BASE + '/v3/api-docs', headers=headers, method='GET')
            try:
                with opener.open(schema_request, timeout=15) as response:
                    schema = json.load(response)
                report['schemas'] = {key: value for key, value in schema.get('components', {}).get('schemas', {}).items()
                                     if any(term in key.lower() for term in ('carddraw', 'summon', 'pity'))}
                report['paths'] = {key: value for key, value in schema.get('paths', {}).items() if 'card-draw' in key}
            except (OSError, ValueError) as error:
                report['schemaError'] = type(error).__name__
            break
        except urllib.error.HTTPError as error:
            report['httpStatus'] = error.code
        except (OSError, ValueError) as error:
            report['errorType'] = type(error).__name__
    output = ROOT / 'outputs/summon-pity'
    output.mkdir(parents=True, exist_ok=True)
    (output / 'server-contract.json').write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding='utf-8')
    print(json.dumps(report, ensure_ascii=False, indent=2))


if __name__ == '__main__':
    main()
