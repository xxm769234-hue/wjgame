import sys
from openpyxl import load_workbook
wb = load_workbook(sys.argv[1], data_only=True)
wf = load_workbook(sys.argv[1])
errs, formulas, empty = {}, 0, []
for ws in wf.worksheets:
    wv = wb[ws.title]
    for row in ws.iter_rows():
        for c in row:
            if isinstance(c.value, str) and c.value.startswith('='):
                formulas += 1
                v = wv[c.coordinate].value
                if isinstance(v, str) and v.startswith('#'):
                    errs.setdefault(v, []).append(ws.title + '!' + c.coordinate)
                elif v is None:
                    empty.append(ws.title + '!' + c.coordinate)
print('formulas', formulas, 'errors', sum(len(v) for v in errs.values()), 'no-value', len(empty))
for k, v in errs.items():
    print(k, len(v), v[:12])
print('no-value sample', empty[:12])
