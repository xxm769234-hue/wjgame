import concurrent.futures
import json
import urllib.error
import urllib.request

from inspect_guard_server import BASE, ROOT, NoRedirect, saved_sessions


def main():
    config = json.loads((ROOT / 'Assets/_Imported/weijun-game-project/Assets/Resources/ApiConfig.json').read_text(encoding='utf-8-sig'))
    report = {'readOnly': True, 'authenticated': False, 'responses': {}}
    for token, player in saved_sessions():
        def fetch(entry):
            name, path = entry
            opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), NoRedirect())
            request = urllib.request.Request(BASE + path, headers={'Authorization': 'Bearer ' + token, 'Accept': 'application/json',
                'X-Client-Channel': 'DEFAULT', 'X-Client-Version-Code': str(config['clientVersionCode'])}, method='GET')
            try:
                with opener.open(request, timeout=20) as response:
                    return name, {'httpStatus': response.status, 'body': json.load(response)}
            except urllib.error.HTTPError as error:
                return name, {'httpStatus': error.code}
            except (OSError, ValueError) as error:
                return name, {'errorType': type(error).__name__}
        name, result = fetch(('pool', '/card-draw/current'))
        if result.get('body', {}).get('code') != 200:
            continue
        report['authenticated'] = True
        report['responses'][name] = result
        endpoints = [('reminders', '/onboarding/building-reminders'), ('stage70', '/idle-adventure/stage-rewards?stage=70'),
                     ('stage1', '/idle-adventure/stage-rewards?stage=1'), ('tasks', '/tasks'), ('warehouse', '/equipment/warehouse')]
        with concurrent.futures.ThreadPoolExecutor(max_workers=3) as executor:
            for name, result in executor.map(fetch, endpoints):
                report['responses'][name] = result
        break
    output = ROOT / 'outputs/reward-contracts'
    output.mkdir(parents=True, exist_ok=True)
    (output / 'server-contract.json').write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding='utf-8')
    print(json.dumps({'authenticated': report['authenticated'], 'readOnly': True,
        'results': {name: {'http': result.get('httpStatus'), 'code': result.get('body', {}).get('code'),
            'dataType': type(result.get('body', {}).get('data')).__name__} for name, result in report['responses'].items()}}))


if __name__ == '__main__':
    main()
