import hashlib
from pathlib import Path
import tempfile
import unittest
import zipfile
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'backend'))
from install_update import MANAGED, unpack, replace


class UpdateTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.work = self.root / '.syntun-update-test'
        self.work.mkdir()
        self.archive = self.work / 'release.zip'
        with zipfile.ZipFile(self.archive, 'w') as package:
            for name in MANAGED:
                (self.root / name).write_text('old')
                package.writestr('SyntunChangeGuard/' + name, 'new')
        self.digest = hashlib.sha256(self.archive.read_bytes()).hexdigest()

    def test_bad_checksum(self):
        with self.assertRaises(ValueError):
            unpack(self.work, '0' * 64)
        self.assertFalse((self.work / 'SyntunChangeGuard').exists())

    def test_unsafe_path(self):
        with zipfile.ZipFile(self.archive, 'a') as package:
            package.writestr('SyntunChangeGuard/backend/../../bad', 'bad')
        with self.assertRaises(ValueError):
            unpack(self.work, hashlib.sha256(self.archive.read_bytes()).hexdigest())

    def test_preserve_unmanaged_files(self):
        (self.root / 'personal.txt').write_text('keep')
        unpack(self.work, self.digest)
        replace(self.work, lambda root: self.assertEqual(root, self.root))
        self.assertEqual((self.root / 'personal.txt').read_text(), 'keep')
        self.assertTrue(all((self.root / name).read_text() == 'new' for name in MANAGED))

    def test_restore_if_launch_fails(self):
        def fail(root):
            raise OSError('test launch failure')
        unpack(self.work, self.digest)
        with self.assertRaises(OSError):
            replace(self.work, fail)
        self.assertTrue(all((self.root / name).read_text() == 'old' for name in MANAGED))
