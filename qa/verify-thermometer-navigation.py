"""Read-only UI exercise against the isolated TALI test app, emulator only."""
import json
import re
import subprocess
import time
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / 'artifacts'
ADB = ['C:/Program Files (x86)/Android/android-sdk/platform-tools/adb.exe', '-s', 'emulator-5582']
checks = []

def adb(*args):
    return subprocess.run(ADB + list(args), check=True, capture_output=True).stdout

def read_ui():
    for _ in range(4):
        time.sleep(1)
        result = adb('shell', 'uiautomator', 'dump', '/data/local/tmp/thermometer-check.xml')
        if b'dumped' not in result:
            continue
        xml = adb('shell', 'cat', '/data/local/tmp/thermometer-check.xml')
        tree = ET.fromstring(xml)
        assert any(n.get('package') == 'com.tali.synctest' for n in tree.iter('node')), 'Wrong app'
        (OUT / 'thermometer-native-check.xml').write_bytes(xml)
        return list(tree.iter('node'))
    raise RuntimeError('Emulator UI unavailable')

def tap(nodes, predicate):
    node = next(n for n in nodes if predicate(n))
    x1, y1, x2, y2 = map(int, re.findall(r'\d+', node.get('bounds')))
    assert y2 > y1 and x2 > x1, 'Control outside viewport'
    adb('shell', 'input', 'tap', str((x1+x2)//2), str((y1+y2)//2))
    time.sleep(1)
    return read_ui()

def desc(value):
    return lambda n: n.get('content-desc') == value

def text(value):
    return lambda n: n.get('text') == value

def check(name, condition):
    assert condition, name
    checks.append(name)
    print('PASS: ' + name, flush=True)

def shot(name):
    adb('shell', 'screencap', '-p', '/data/local/tmp/thermometer-check.png')
    adb('pull', '/data/local/tmp/thermometer-check.png', str(OUT / name))

ui = read_ui()
check('Income card opens complete thermometer', any(text('Balance del período')(n) for n in ui))
ui = tap(ui, desc('Reportes'))
check('Dashboard keeps monthly cards without full chart', any('Ingresos de este mes:' in n.get('content-desc', '') for n in ui) and not any(text('Balance del período')(n) for n in ui))
ui = tap(ui, lambda n: n.get('content-desc', '').startswith('Egresos de este mes:'))
check('Expense card opens monthly thermometer', any(desc('Mes, seleccionado')(n) for n in ui))
ui = tap(ui, desc('Reportes'))
ui = tap(ui, desc('Termómetro'))
check('Bottom tab opens thermometer', any(text('Balance del período')(n) for n in ui))

for label, date_range in [('Día', '10/12/2026 — 10/12/2026'), ('Semana', '07/12/2026 — 13/12/2026'), ('Año', '01/01/2026 — 31/12/2026'), ('Historial', '01/01/2026 — 31/12/2026'), ('Mes', '01/12/2026 — 31/12/2026')]:
    ui = tap(ui, text(label))
    check('Period selection: ' + label, any(desc(label + ', seleccionado')(n) for n in ui) and any(text(date_range)(n) for n in ui))

ui = tap(ui, desc('Período siguiente'))
check('Next period changes calendar month', any(text('01/01/2027 — 31/01/2027')(n) for n in ui))
adb('shell', 'input', 'swipe', '540', '1800', '540', '1000', '400')
ui = read_ui()
check('Empty month explains missing movements', any(text('Sin movimientos en este período')(n) for n in ui))
adb('shell', 'input', 'swipe', '540', '500', '540', '1850', '400')
ui = tap(read_ui(), text('Ir al actual'))
check('Current period restores this month', any(text('01/12/2026 — 31/12/2026')(n) for n in ui))
shot('thermometer-detail.png')
adb('shell', 'input', 'swipe', '540', '1850', '540', '850', '450')
ui = read_ui()
shot('thermometer-chart.png')
for _ in range(3):
    if any(text('Ver detalle por fecha')(n) and int(re.findall(r'\d+', n.get('bounds'))[3]) > int(re.findall(r'\d+', n.get('bounds'))[1]) for n in ui):
        break
    adb('shell', 'input', 'swipe', '540', '1750', '540', '1050', '350')
    ui = read_ui()
ui = tap(ui, text('Ver detalle por fecha'))
check('Numeric detail expands', any(text('Ver menos detalle')(n) for n in ui))
ui = tap(ui, text('Ver menos detalle'))
check('Numeric detail collapses', any(text('Ver detalle por fecha')(n) for n in ui))
ui = tap(ui, desc('Reportes'))
check('Returning preserves monthly dashboard totals', any('Ingresos de este mes: $ 30.' in n.get('content-desc', '') for n in ui) and any('Egresos de este mes: $ 0.' in n.get('content-desc', '') for n in ui))
shot('thermometer-dashboard.png')
ui = tap(ui, desc('Termómetro'))
(OUT / 'thermometer-navigation-result.json').write_text(json.dumps({'app': 'com.tali.synctest', 'emulator': 'emulator-5582', 'checks': checks, 'passed': len(checks)}, ensure_ascii=False, indent=2), encoding='utf-8')
