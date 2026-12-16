import json
import datetime
import urllib.error
import urllib.request
from decimal import Decimal

from inspect_guard_server import BASE, ROOT, NoRedirect, saved_sessions


def main():
    config = json.loads((ROOT / 'Assets/_Imported/weijun-game-project/Assets/Resources/ApiConfig.json').read_text(encoding='utf-8-sig'))
    report = {'checkedAt': datetime.datetime.now(datetime.timezone.utc).isoformat(), 'readOnly': True, 'authenticated': False, 'stageCount': 0, 'firstClearPools': 0,
              'firstClearChancePools': [], 'firstClearGuaranteedPools': 0, 'lastHttpStatus': None}
    for token, player in saved_sessions():
        request = urllib.request.Request(BASE + '/idle-adventure/stage-rewards', headers={
            'Authorization': 'Bearer ' + token, 'Accept': 'application/json',
            'X-Client-Channel': 'DEFAULT', 'X-Client-Version-Code': str(config['clientVersionCode'])}, method='GET')
        opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), NoRedirect())
        try:
            with opener.open(request, timeout=20) as response:
                report['lastHttpStatus'] = response.status
                body = json.load(response, parse_float=Decimal)
        except urllib.error.HTTPError as error:
            report['lastHttpStatus'] = error.code
            continue
        except (OSError, ValueError) as error:
            report['errorType'] = type(error).__name__
            continue
        if body.get('code') != 200 or not isinstance(body.get('data'), list):
            continue
        report['authenticated'] = True
        report['stageCount'] = len(body['data'])
        report['stage10'] = next((stage for stage in body['data'] if stage.get('stage') == 10), None)
        npc_request = urllib.request.Request(BASE + '/npc/catalog', headers=dict(request.header_items()), method='GET')
        try:
            with opener.open(npc_request, timeout=20) as response:
                catalog = json.load(response)
                report['npcCatalogHttpStatus'] = response.status
                report['moyuan'] = [npc for npc in catalog.get('data') or [] if npc.get('npcCode') == 'moyuan' or npc.get('npcId') == 400004]
        except (OSError, ValueError) as error:
            report['npcCatalogErrorType'] = type(error).__name__
        report['hasRandomPoolField'] = any('random_pools' in stage for stage in body['data'])
        for stage in body['data']:
            for pool in stage.get('random_pools') or []:
                if pool.get('grant_scope') != 'FIRST_CLEAR':
                    continue
                report['firstClearPools'] += 1
                candidates = [reward for reward in pool.get('rewards') or [] if int(reward.get('probability_units') or 0) > 0]
                if len(candidates) == 1 and candidates[0].get('probability_units') == 100000000:
                    report['firstClearGuaranteedPools'] += 1
                else:
                    report['firstClearChancePools'].append({'stage': stage.get('stage'), 'pool': pool.get('pool_key'),
                        'candidates': [{'name': reward.get('reward_name'), 'probability': str(reward.get('probability_percent'))} for reward in candidates]})
        break
    output = ROOT / 'outputs/reward-contracts/stage-reward-rules.json'
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_text(json.dumps(report, ensure_ascii=False, indent=2, default=str), encoding='utf-8')
    print(json.dumps({key: report.get(key) for key in ('authenticated', 'lastHttpStatus', 'stageCount', 'stage10', 'moyuan')}, ensure_ascii=True, default=str))


if __name__ == '__main__':
    main()
