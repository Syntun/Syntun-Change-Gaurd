"""Exercise the installed, signed APK through Android accessibility while offline."""
from pathlib import Path
import re
import subprocess
import time
import xml.etree.ElementTree as ET


def adb(*args):
    return subprocess.check_output(['adb', *map(str, args)], text=True, timeout=90)


def read_screen():
    # During WebView startup Android can briefly return a null accessibility root.
    adb('shell', 'rm', '-f', '/sdcard/screen.xml')
    try:
        adb('shell', 'uiautomator', 'dump', '/sdcard/screen.xml')
        return ET.fromstring(adb('exec-out', 'cat', '/sdcard/screen.xml'))
    except (ET.ParseError, subprocess.CalledProcessError):
        return ET.Element('hierarchy')


def labels(node):
    return node.get('text', ''), node.get('content-desc', '')


def tap(label):
    stop = time.monotonic() + 120
    while time.monotonic() < stop:
        for node in read_screen().iter('node'):
            if label in labels(node):
                left, top, right, bottom = map(int, re.findall(r'\d+', node.get('bounds')))
                adb('shell', 'input', 'tap', (left + right) // 2, (top + bottom) // 2)
                return
        time.sleep(1)
    raise RuntimeError('Missing control: ' + label)


adb('install', '-r', next(Path('dist').glob('*.apk')))
adb('shell', 'svc', 'wifi', 'disable')
adb('shell', 'svc', 'data', 'disable')
adb('shell', 'input', 'keyevent', 'KEYCODE_WAKEUP')
adb('shell', 'wm', 'dismiss-keyguard')
adb('shell', 'am', 'start', '-W', '-n', 'org.syntun.changeguard/org.syntun.guard.MainActivity')
try:
    tap('متن نمونه')
    tap('بررسی اثر تغییر')
    stop = time.monotonic() + 240
    while time.monotonic() < stop:
        screen = ' '.join(s for node in read_screen().iter('node') for s in labels(node))
        if 'مدل در دسترس نبود' in screen:
            raise RuntimeError('Offline semantic model failed')
        result = re.search(r'[1-9]\d* هشدار برای بازبینی', screen)
        if result:
            print('Offline check passed:', result.group())
            break
        time.sleep(2)
    else:
        raise RuntimeError('Persian semantic smoke test failed')
except Exception:
    print(ET.tostring(read_screen(), encoding='unicode')[:8000])
    print(adb('logcat', '-d', '-t', '200', 'chromium:I', 'AndroidRuntime:E', '*:S')[-3000:])
    raise
