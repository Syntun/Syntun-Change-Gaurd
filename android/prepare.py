import json
from pathlib import Path
import shutil
import subprocess
import sys
import urllib.request
from PIL import Image

root=Path(__file__).resolve().parent
desktop=root.parent/'desktop'
out=root/'generated'
model=out/'models/e5'
(model/'onnx').mkdir(parents=True,exist_ok=True)
subprocess.run([sys.executable,str(desktop/'backend/download_model.py')],check=True)
manifest=json.loads((desktop/'backend/model_manifest.json').read_text())
for item in manifest['files']:
    shutil.copy(desktop/'models'/item['local'],model/item['remote'])
for name in ['config.json','tokenizer_config.json']:
    urllib.request.urlretrieve(f"https://huggingface.co/{manifest['repository']}/resolve/{manifest['revision']}/{name}",model/name)
dist=root/'node_modules/@xenova/transformers/dist'
for p in [dist/'transformers.min.js',*dist.glob('*.wasm')]:
    shutil.copy(p,out)
assert (out/'ort-wasm-simd.wasm').is_file()
shutil.copy(desktop/'seed_topics.json',out)
shutil.copy(desktop/'release/MODEL-LICENSE.txt',model/'LICENSE.txt')
shutil.copy(dist.parent/'LICENSE',out/'TRANSFORMERS-LICENSE.txt')
(out/'version.json').write_text(json.dumps((desktop/'release/version.txt').read_text().strip()))
(root/'src/main/res/drawable').mkdir(parents=True,exist_ok=True)
with Image.open(desktop/'assets/Syntun.ico') as im:
    im.save(root/'src/main/res/drawable/syntun.png')
