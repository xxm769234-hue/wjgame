import argparse
import hashlib
import json
import shutil
from pathlib import Path


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--baseline', type=Path, required=True)
    parser.add_argument('--build', type=Path, required=True)
    parser.add_argument('--reason', required=True)
    parser.add_argument('reports', nargs='+')
    args = parser.parse_args()
    baseline = {item['path']: item['sha256'] for item in json.loads((args.baseline / 'source-snapshot.json').read_text())}
    current = json.loads((args.build / 'source-snapshot.json').read_text())
    records = []
    for name in args.reports:
        if Path(name).name != name:
            raise ValueError('Report must be a filename')
        source = args.baseline / 'Checks' / name
        target = args.build / 'Checks' / name
        if target.exists():
            raise FileExistsError('Cannot overwrite current validation: ' + str(target))
        data = json.loads(source.read_text(encoding='utf-8'))
        if not data.get('passed'):
            raise ValueError('Cannot reuse unsuccessful validation: ' + name)
        records.append(dict(name=name, source=source.as_posix(), sha256=hashlib.sha256(source.read_bytes()).hexdigest(), reused=True))
    for record in records:
        shutil.copy2(record['source'], args.build / 'Checks' / record['name'])
    report = dict(baseline=args.baseline.as_posix(), reason=args.reason, reports=records,
                  changedRuntimeSources=[item['path'] for item in current if baseline.get(item['path']) != item['sha256']])
    (args.build / 'Checks/validation-provenance.json').write_text(json.dumps(report, indent=2), encoding='utf-8')
    print('Recorded historical provenance for', len(records), 'unchanged-module reports')


if __name__ == '__main__':
    main()
