"""Build the portable Windows x64 distribution from pinned runtime files."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import urllib.request
import zipfile

ROOT = Path(__file__).resolve().parents[1]
RELEASE = ROOT / 'release'
PYTHON_ZIP = 'python-3.12.10-embed-amd64.zip'
PYTHON_URL = 'https://www.python.org/ftp/python/3.12.10/' + PYTHON_ZIP
PYTHON_SHA = '4acbed6dd1c744b0376e3b1cf57ce906f9dc9e95e68824584c8099a63025a3c3'


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def cached(path, url, expected):
    if path.exists() and digest(path) == expected:
        return path
    path.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile(dir=path.parent, delete=False) as out:
        partial = Path(out.name)
    try:
        urllib.request.urlretrieve(url, partial)
        if digest(partial) != expected:
            raise ValueError(f'SHA-256 mismatch for {path.name}')
        partial.replace(path)
    finally:
        partial.unlink(missing_ok=True)
    return path


def build(exe, output, cache, stage):
    runtime = stage / 'runtime'
    with zipfile.ZipFile(cached(cache / PYTHON_ZIP, PYTHON_URL, PYTHON_SHA)) as archive:
        archive.extractall(runtime)
    (runtime / 'python312._pth').write_text(
        'python312.zip\n.\nLib/site-packages\n../backend\nimport site\n', encoding='ascii')
    specs = json.loads((RELEASE / 'win64-wheels.json').read_text('utf-8'))
    wheels = [cached(cache / 'wheels' / spec['name'], spec['url'], spec['sha256']) for spec in specs]
    packages = runtime / 'Lib/site-packages'
    subprocess.run([sys.executable, '-m', 'pip', 'install', '--disable-pip-version-check',
                    '--no-index', '--no-deps', '--no-compile', '--only-binary=:all:',
                    '--platform', 'win_amd64', '--python-version', '3.12', '--implementation',
                    'cp', '--abi', 'cp312', '--target', str(packages), *map(str, wheels)], check=True)
    # Only importable modules and vendor notices are needed by the embedded interpreter.
    for scripts in ('bin', 'Scripts'):
        shutil.rmtree(packages / scripts, ignore_errors=True)
    for record in packages.glob('*.dist-info/direct_url.json'):
        record.unlink()
    shutil.copy2(exe, stage / 'SyntunChangeGuard.exe')
    shutil.copy2(str(exe) + '.config', stage / 'SyntunChangeGuard.exe.config')
    for name in ('LICENSE.txt', 'THIRD_PARTY.md', 'seed_topics.json'):
        shutil.copy2(ROOT / name, stage)
    shutil.copy2(RELEASE / 'RUN_FA.txt', stage)
    shutil.copytree(ROOT / 'network', stage / 'network')
    shutil.copytree(ROOT / 'backend', stage / 'backend',
                    ignore=shutil.ignore_patterns('__pycache__', '*.pyc'))
    (stage / 'models').mkdir()
    shutil.copy2(RELEASE / 'MODEL-LICENSE.txt', stage / 'models/LICENSE.txt')
    for spec in json.loads((ROOT / 'backend/model_manifest.json').read_text('utf-8'))['files']:
        model = ROOT / 'models' / spec['local']
        if model.stat().st_size != spec['size'] or digest(model) != spec['sha256']:
            raise ValueError(f'Model verification failed for {model.name}')
        shutil.copy2(model, stage / 'models')
    version = (RELEASE / 'version.txt').read_text().strip()
    output.mkdir(parents=True, exist_ok=True)
    zip_path = output / f'SyntunChangeGuard-{version}-win-x64.zip'
    with zipfile.ZipFile(zip_path, 'w', zipfile.ZIP_DEFLATED, compresslevel=5) as archive:
        for path in sorted(stage.rglob('*')):
            if path.is_file():
                archive.write(path, 'SyntunChangeGuard/' + path.relative_to(stage).as_posix())
    (output / (zip_path.name + '.sha256')).write_text(
        f'{digest(zip_path)}  {zip_path.name}\n', encoding='ascii')
    print(zip_path)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--exe', type=Path, required=True)
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--cache', type=Path, required=True)
    args = parser.parse_args()
    with tempfile.TemporaryDirectory() as work:
        build(args.exe.resolve(), args.output.resolve(), args.cache.resolve(), Path(work))
