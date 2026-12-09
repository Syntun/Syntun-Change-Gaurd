# test_change_guard.py
import unittest
from change_guard import analyze

class ChangeTests(unittest.TestCase):
    def test_direct(self):
        r = analyze('تغییر در تفاصیل')
        self.assertEqual(r['topics'][0]['method'], 'direct')
        self.assertEqual(len(r['checklist']), 8)
    def test_concept(self):
        r = analyze('تعداد سطوح شناور را زیاد کن')
        self.assertEqual(r['topics'][0]['method'], 'conceptual_rule')
    def test_normalize(self):
        self.assertTrue(analyze('تغيير در تفصيل')['topics'])
    def test_unrelated(self):
        self.assertFalse(analyze('تغییر رنگ دکمه')['topics'])
    def test_negation(self):
        self.assertTrue(analyze('تفاصیل نباید تغییر کند')['requires_review'])
    def test_same(self):
        self.assertFalse(analyze('', 'تفصیل', 'تفصیل')['checklist'])
    def test_number(self):
        r = analyze('', '۱ سطح شناور', '۲۰ سطح شناور')
        self.assertTrue(r['diff'] and r['topics'])
    def test_removal(self):
        self.assertTrue(analyze('', 'تفصیل', 'حساب')['topics'])
    def test_unique(self):
        self.assertEqual(len(analyze('تفاصیل تفاصیل')['checklist']), 8)
    def test_invalid(self):
        with self.assertRaises(ValueError):
            analyze(before='تفصیل')

if __name__ == '__main__':
    unittest.main()
