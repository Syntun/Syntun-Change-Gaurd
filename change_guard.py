import re
import json
import unicodedata
from difflib import SequenceMatcher

TOPICS = {
    'tafsil': {
        'words': ['تفصیل', 'تفاصیل', 'تفصیلی', 'tafsil'],
        'concepts': [
            ['سطح', 'شناور'], ['سطوح', 'شناور'],
            ['ابعاد', 'حساب'], ['بعد', 'حسابداری']
        ],
        'impacts': [
            ('TAF-01', 3, 'بانک و مهاجرت'),
            ('TAF-02', 3, 'فرم سند حسابداری'),
            ('TAF-03', 2, 'خزانه داری'),
            ('TAF-04', 2, 'انبار'),
            ('TAF-05', 2, 'گزارش و مرور حساب'),
            ('TAF-06', 2, 'EF و SQL'),
            ('TAF-07', 1, 'مجوز و تنظیمات'),
            ('TAF-08', 2, 'آزمون رگرسیون'),
        ]
    }
}

TRANS = str.maketrans(
    'يك٠١٢٣٤٥٦٧٨٩۰۱۲۳۴۵۶۷۸۹',
    'یک01234567890123456789'
)

def normalize(text):
    text = unicodedata.normalize('NFKC', text or '')
    text = text.translate(TRANS).casefold()
    text = ''.join(c for c in text
                   if not unicodedata.combining(c))
    text = text.replace('\u200c', ' ')
    return ' '.join(text.split())

def has(text, term):
    return bool(re.search(
        r'(?<!\w)' + re.escape(normalize(term)) + r'(?!\w)',
        text
    ))

def diff_words(before, after):
    a, b = normalize(before).split(), normalize(after).split()
    return [dict(kind=tag, before=' '.join(a[i:j]),
                 after=' '.join(b[k:l]))
            for tag, i, j, k, l in
            SequenceMatcher(None, a, b, autojunk=False).get_opcodes()
            if tag != 'equal']

def analyze(description='', before=None, after=None):
    if (before is None) != (after is None):
        raise ValueError('Provide both before and after')
    diff = diff_words(before, after) if before is not None else []
    # Include changed fragments, not all unchanged sections.
    text = normalize(' '.join([description] + [
        part for d in diff for part in (d['before'], d['after'])
    ]))
    # Retain short before/after context when a real diff exists.
    if diff:
        text = normalize(' '.join([text, before, after]))
    review = any(has(text, p) for p in
                 ['تغییر نکند', 'بدون تغییر', 'تغییر نده', 'نباید'])
    review = review or '؟' in text or '?' in text
    topics, items = [], {}
    for key, rule in TOPICS.items():
        direct = [w for w in rule['words'] if has(text, w)]
        concept = [g for g in rule['concepts']
                   if all(has(text, w) for w in g)]
        if not (direct or concept):
            continue
        topics.append(dict(id=key,
            method='direct' if direct else 'conceptual_rule',
            score=1.0 if direct else 0.8,
            evidence=direct or concept))
        for item_id, severity, component in rule['impacts']:
            items[item_id] = dict(id=item_id, severity=severity,
                                  component=component, status='Pending')
    ordered = sorted(items.values(),
                     key=lambda x: (-x['severity'], x['id']))
    return dict(topics=topics, requires_review=review,
                diff=diff, checklist=ordered,
                checklist_ids=[x['id'] for x in ordered])

if __name__ == '__main__':
    result = analyze('تغییر در تفاصیل',
        'هر ردیف سند یک تفصیل شناور دارد',
        'هر ردیف سند تا ۲۰ سطح تفصیل شناور دارد')
    print(json.dumps(result, ensure_ascii=False, indent=2))
