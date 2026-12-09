"""The only application module that accesses the network. Pinned, verified files."""
import hashlib
import json
from pathlib import Path
import sys
import urllib.request

ROOT = Path(__file__).resolve().parents[1]


def sha256(path):
    h = hashlib.sha256()
    with path.open('rb') as f:
        for data in iter(lambda: f.read(1024 * 1024), b''):
            h.update(data)
    return h.hexdigest()


def main():
    manifest = json.loads((ROOT / 'backend/model_manifest.json').read_text('utf-8'))
    folder = ROOT / 'models'
    folder.mkdir(exist_ok=True)
    for spec in manifest['files']:
        target = folder / spec['local']
        if target.exists() and target.stat().st_size == spec['size'] and sha256(target) == spec['sha256']:
            print('Already verified: ' + spec['local'], flush=True)
            continue
        url = 'https://huggingface.co/{}/resolve/{}/{}'.format(
            manifest['repository'], manifest['revision'], spec['remote'])
        temp = target.with_suffix(target.suffix + '.partial')
        print('Downloading {} ({:.1f} MB)...'.format(spec['local'], spec['size'] / 1e6), flush=True)
        request = urllib.request.Request(url, headers={'User-Agent': 'SyntunChangeGuard/1.0'})
        with urllib.request.urlopen(request, timeout=90) as response, temp.open('wb') as output:
            count, last = 0, -1
            while True:
                block = response.read(1024 * 1024)
                if not block:
                    break
                output.write(block)
                count += len(block)
                percent = count * 100 // spec['size']
                if percent // 10 != last:
                    last = percent // 10
                    print('  {}%'.format(percent), flush=True)
        if temp.stat().st_size != spec['size'] or sha256(temp) != spec['sha256']:
            temp.unlink(missing_ok=True)
            raise RuntimeError('Download integrity check failed for ' + spec['local'])
        temp.replace(target)
        print('Verified: ' + spec['local'], flush=True)
    print('Model installation complete. Run Start.bat.', flush=True)


if __name__ == '__main__':
    try:
        main()
    except Exception as exc:
        print('Model download failed: ' + str(exc), file=sys.stderr)
        sys.exit(1)
