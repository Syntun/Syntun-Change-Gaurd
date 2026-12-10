"""Drive the installed release through Android accessibility while offline."""
import re
import subprocess
import time
import xml.etree.ElementTree as ET
from pathlib import Path

def adb(*args):
    return subprocess.check_output(['adb',*map(str,args)],text=True)

def tree():
    adb('shell','uiautomator','dump','/sdcard/screen.xml')
    return ET.fromstring(adb('exec-out','cat','/sdcard/screen.xml'))

def labels(n):return (n.get('text',''),n.get('content-desc',''))

def tap(label):
    stop=time.monotonic()+60
    while time.monotonic()<stop:
        for n in tree().iter('node'):
            if label in labels(n):
                x,y,a,b=map(int,re.findall(r'\d+',n.get('bounds')))
                adb('shell','input','tap',(x+a)//2,(y+b)//2);return
        time.sleep(1)
    raise RuntimeError(label)

adb('install','-r',next(Path('dist').glob('*.apk')))
adb('shell','svc','wifi','disable');adb('shell','svc','data','disable')
adb('shell','am','start','-n','org.syntun.changeguard/org.syntun.guard.MainActivity')
tap('متن نمونه');tap('بررسی اثر تغییر')
stop=time.monotonic()+240
while time.monotonic()<stop:
    all_text=' '.join(s for n in tree().iter('node') for s in labels(n))
    if 'مدل در دسترس نبود' in all_text:raise RuntimeError('Offline semantic model failed')
    if re.search(r'[1-9]\d* هشدار برای بازبینی',all_text):break
    time.sleep(2)
else:raise RuntimeError('Persian semantic smoke test failed')
