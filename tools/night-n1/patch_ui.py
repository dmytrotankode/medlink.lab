import io, sys
root = r'C:\__MEDLINK___\LABA_N1\src'

def rep(rel, pairs, allow_missing=False):
    p = root + '\\' + rel
    s = io.open(p, encoding='utf-8').read()
    for a, b in pairs:
        if a not in s:
            if allow_missing: continue
            print('MISSING', rel, a[:70]); sys.exit(1)
        s = s.replace(a, b)
    io.open(p, 'w', encoding='utf-8', newline='').write(s)

web = 'MedLink.LIS.Web\\src\\pages\\laboratory\\'
rep(web + 'validation\\ValidationPanic.vue', [
    ("$tr('Валідація та паніка')", "$tr('Валідація та критичні значення')"),
    ("панічні значення та CITO-дзвінки", "критичні значення та сповіщення лікаря"),
    ("$tr('Паніка без дзвінка ({0})', [pending.length])", "$tr('Критичні без сповіщення ({0})', [pending.length])"),
    ("<!-- Паніка без дзвінка -->", "<!-- Критичні без сповіщення -->"),
])
rep(web + 'workstation\\LabWorkstation.vue', [
    ("$tr('Паніка {0}', [summary.panic || 0])", "$tr('Критичні {0}', [summary.panic || 0])"),
    ("_tr('ПАНІКА: {0} = {1} {2} — потрібен дзвінок лікарю',", "_tr('Критичне значення: {0} = {1} {2} — сповістіть лікаря',"),
    ("actions: [{ label: _tr('Паніка'), color: 'white'", "actions: [{ label: _tr('Відкрити'), color: 'white'"),
])
for f in ['lab_analytics_quality.json', 'lab_processes.json', 'lab_quality_staff.json']:
    rep('MedLink.Guide\\Seed\\' + f, [("Паніка без дзвінка", "Критичні без сповіщення"), ("Валідація та паніка", "Валідація та критичні значення")], allow_missing=True)
print('OK')
