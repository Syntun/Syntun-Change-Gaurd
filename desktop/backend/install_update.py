"""Run from an isolated copy of the bundled interpreter, outside the files being replaced."""
import ctypes
import hashlib
from pathlib import Path
import shutil
import subprocess
import sys
import time
import zipfile

EXE = 'SyntunChangeGuard.exe'
MANAGED = ('runtime', 'backend', 'network', 'models', 'seed_topics.json',
           'THIRD_PARTY.md', 'RUN_FA.txt', 'LICENSE.txt', EXE + '.config', EXE)


def unpack(work, expected):
    archive = work / 'release.zip'
    with archive.open('rb') as stream:
        if hashlib.file_digest(stream, 'sha256').hexdigest() != expected:
            raise ValueError('Checksum mismatch')
    stage = work / 'SyntunChangeGuard'
    with zipfile.ZipFile(archive) as package:
        for entry in package.infolist():
            parts = entry.filename.split('/')
            if (len(parts) < 2 or parts[0] != stage.name or parts[1] not in MANAGED
                    or any(p in ('.', '..', '') or ':' in p or '\\' in p for p in parts)):
                raise ValueError('Unexpected archive entry')
        package.extractall(work)
    if not all((stage / name).exists() for name in MANAGED):
        raise ValueError('Incomplete release')
    return stage


def replace(work, launch):
    root = work.parent
    stage = work / 'SyntunChangeGuard'
    backup = work / 'previous'
    backup.mkdir()
    moved = []
    installed = []
    try:
        for name in MANAGED:
            if (root / name).exists():
                (root / name).rename(backup / name)
                moved.append(name)
            (stage / name).rename(root / name)
            installed.append(name)
        launch(root)
    except Exception:
        for name in reversed(installed):
            (root / name).rename(stage / name)
        for name in reversed(moved):
            (backup / name).rename(root / name)
        raise


def restart(root):
    subprocess.Popen([str(root / EXE)], cwd=root)


def main():
    work = Path(__file__).resolve().parent
    if not work.name.startswith('.syntun-update-'):
        raise ValueError('Invalid staging folder')
    if sys.argv[1] == 'prepare':
        stage = unpack(work, sys.argv[2])
        subprocess.run([str(stage / 'runtime/python.exe'), 'backend/self_check.py'],
                       cwd=stage, timeout=180, check=True, creationflags=subprocess.CREATE_NO_WINDOW)
        return
    if sys.argv[1] != 'install':
        raise ValueError('Invalid command')
    kernel = ctypes.WinDLL('kernel32', use_last_error=True)
    kernel.OpenProcess.restype = ctypes.c_void_p
    handle = kernel.OpenProcess(0x100000, False, int(sys.argv[2]))
    if handle:
        try:
            if kernel.WaitForSingleObject(ctypes.c_void_p(handle), 60000) != 0:
                raise TimeoutError('Application still running')
        finally:
            kernel.CloseHandle(ctypes.c_void_p(handle))
    elif ctypes.get_last_error() != 87:
        raise OSError('Unable to verify application exit')
    time.sleep(1)
    replace(work, restart)
    shutil.rmtree(work / 'previous', ignore_errors=True)
    (work / 'release.zip').unlink(missing_ok=True)
    (work / 'complete').touch()


if __name__ == '__main__':
    try:
        main()
    except Exception as error:
        if len(sys.argv)>1 and sys.argv[1]=='install':
            ctypes.windll.user32.MessageBoxW(None, 'نصب انجام نشد. پوشهٔ بازیابی را نگه دارید.\n' +
                                            str(Path(__file__).parent) + '\n' + str(error), 'سینتون', 16)
        raise
