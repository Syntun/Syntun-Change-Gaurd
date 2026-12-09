import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / 'backend'))
from engine import Engine, chunks, has_phrase, normalize


def make_topic(id='t', name='تفصیلی', aliases=None, warnings=None):
    return {'id': id, 'name': name, 'enabled': True, 'aliases': aliases or [],
            'examples': [], 'warnings': warnings or []}


class DirectTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.engine = Engine(self.temp.name)

    def tearDown(self):
        self.temp.cleanup()

    def test_persian_arabic_letters_and_halfspace(self):
        self.assertTrue(has_phrase('تفصيلي‌هاي شناور تغییر کرد', 'تفصیلی های شناور'))
        self.assertEqual(normalize('كُد'), 'کد')

    def test_identifier_does_not_match_inside_other_identifier(self):
        self.assertTrue(has_phrase('شرط MenuId را عوض کردم', 'MenuId'))
        self.assertFalse(has_phrase('PreviousMenuId را تغییر دادم', 'MenuId'))

    def test_multiple_changes_and_duplicate_warnings(self):
        warning = {'text': 'انتقال به سند را بررسی کن', 'area': 'سند', 'severity': 'کم'}
        high = dict(warning, severity='زیاد')
        topics = [make_topic('a', 'تفصیلی', warnings=[warning]),
                  make_topic('b', 'مالیات', warnings=[high])]
        result = self.engine.analyze('تفصیلی را اصلاح کردم. مالیات هم عوض شد.', topics, semantic=False)
        self.assertEqual(len(result['matches']), 2)
        self.assertEqual(len(result['warnings']), 1)
        self.assertEqual(result['warnings'][0]['severity'], 'زیاد')
        self.assertEqual(len(result['warnings'][0]['topics']), 2)

    def test_negated_mention_is_flagged_not_silently_removed(self):
        result = self.engine.analyze('تفصیلی را تغییر ندادم؛ فقط رنگ فرم عوض شد', [make_topic()], semantic=False)
        self.assertTrue(result['matches'][0]['uncertain'])

    def test_negation_in_other_clause_does_not_hide_change(self):
        result = self.engine.analyze('رنگ را تغییر ندادم اما تفصیلی اصلاح شد', [make_topic()], semantic=False)
        self.assertFalse(result['matches'][0]['uncertain'])

    def test_positive_mention_wins_when_topic_is_mentioned_twice(self):
        result = self.engine.analyze('تفصیلی دیروز تغییر نکرد. امروز تفصیلی اصلاح شد.', [make_topic()], semantic=False)
        self.assertFalse(result['matches'][0]['uncertain'])

    def test_no_forced_match_for_unrelated_text(self):
        result = self.engine.analyze('امروز باران می بارد', [make_topic()], semantic=False)
        self.assertEqual(result['matches'], [])
        self.assertIn('بی‌خطر', ' '.join(result['notices']))

    def test_disabled_topic_does_not_warn(self):
        topic = make_topic(); topic['enabled'] = False
        self.assertEqual(self.engine.analyze('تفصیلی', [topic], semantic=False)['matches'], [])

    def test_long_text_keeps_tail(self):
        text = ('متن دیگری ' * 500) + 'تفصیلی تغییر کرد'
        self.assertIn('تفصیلی', chunks(text)[-1])
        self.assertEqual(len(self.engine.analyze(text, [make_topic()], semantic=False)['matches']), 1)

    def test_model_missing_is_explicit(self):
        result = self.engine.analyze('تفصیلی', [make_topic()], semantic=True)
        self.assertEqual(result['mode'], 'direct')
        self.assertTrue(result['model_error'])
        self.assertTrue(any('مفهومی' in note for note in result['notices']))

    def test_invalid_input_rejected(self):
        for value in ['', ' ', 'x' * 12001]:
            with self.assertRaises(ValueError):
                self.engine.analyze(value, [])
        with self.assertRaises(ValueError):
            self.engine.analyze('تفصیلی', [make_topic()], threshold=.2)

    def test_manual_warning_is_verbatim(self):
        warning = {'text': 'متن دقیقِ هشدار من: A&B <test>', 'area': 'تست', 'severity': 'زیاد'}
        result = self.engine.analyze('تفصیلی', [make_topic(warnings=[warning])], semantic=False)
        self.assertEqual(result['warnings'][0]['text'], warning['text'])

    def test_worker_unicode_protocol_and_recovery(self):
        requests = [json.dumps({'op': 'analyze', 'text': 'تغییر در تفاصیل',
                               'topics': [make_topic(aliases=['تفاصیل'])], 'semantic': False}, ensure_ascii=False),
                    '{invalid json', json.dumps({'op': 'analyze', 'text': 'تفصیلی',
                               'topics': [make_topic()], 'semantic': False}, ensure_ascii=False)]
        process = subprocess.run([sys.executable, str(ROOT / 'backend/worker.py')],
                                 input='\n'.join(requests) + '\n', capture_output=True,
                                 encoding='utf-8', timeout=20)
        rows = [json.loads(line) for line in process.stdout.splitlines()]
        self.assertEqual(process.returncode, 0)
        self.assertEqual([row['ok'] for row in rows], [True, False, True])
        self.assertEqual(rows[0]['matches'][0]['name'], 'تفصیلی')


class SemanticTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.engine = Engine(ROOT / 'models')
        if not cls.engine.ensure_model():
            raise unittest.SkipTest('Semantic model unavailable: ' + cls.engine.load_error)
        cls.catalog = json.loads((ROOT / 'seed_topics.json').read_text('utf-8'))

    def test_semantic_without_literal_alias(self):
        text = 'امروز امکان انتخاب چند بُعد برای هر ردیف سند رو اضافه کردم.'
        topic = self.catalog['topics'][0]
        self.assertFalse(any(has_phrase(text, alias) for alias in [topic['name']] + topic['aliases']))
        result = self.engine.analyze(text, self.catalog['topics'], self.catalog['threshold'])
        self.assertEqual(result['mode'], 'semantic')
        self.assertTrue(any(m['topic_id'] == 'dimensions' and m['kind'] == 'semantic' for m in result['matches']))

    def test_no_semantic_alert_for_weather_or_button_color(self):
        for text in ['امروز هوا خیلی خوب است و به پارک رفتم.', 'رنگ دکمه خروج را آبی کردم.', 'فونت فرم ورود بزرگ تر شد']:
            result = self.engine.analyze(text, self.catalog['topics'], self.catalog['threshold'])
            self.assertEqual(result['matches'], [], text)

    def test_semantic_multi_topic_separate_clauses(self):
        result = self.engine.analyze('نوع داده یکی از فیلدهای پایگاه داده را از عدد به متن عوض کردم.\n'
                                    'امکان انتخاب چند بعد برای هر ردیف سند اضافه شد.',
                                    self.catalog['topics'], self.catalog['threshold'])
        self.assertTrue({'sql-structure', 'dimensions'} <= {m['topic_id'] for m in result['matches']})

    def test_cache_returns_same_results(self):
        text = 'امکان انتخاب چند بعد برای هر ردیف سند اضافه شد.'
        a = self.engine.analyze(text, self.catalog['topics'], self.catalog['threshold'])
        b = self.engine.analyze(text, self.catalog['topics'], self.catalog['threshold'])
        self.assertEqual(a['matches'], b['matches'])

    def test_edited_examples_are_used_immediately(self):
        import copy
        topics = copy.deepcopy(self.catalog['topics'])
        topics.append(make_topic('custom', 'آزمون موضوع سفارشی'))
        topics[-1]['examples'] = ['کنترل دسترسی کاربران به صفحه تنظیمات را عوض کردم']
        result = self.engine.analyze('کنترل دسترسی کاربران به صفحه تنظیمات را عوض کردم', topics, .98)
        self.assertTrue(any(m['topic_id'] == 'custom' for m in result['matches']))


if __name__ == '__main__':
    unittest.main(verbosity=2)
