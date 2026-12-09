"""Local Persian impact reminder. No network calls, generated warnings or source scanning."""
import re
import unicodedata
from pathlib import Path


def normalize(text):
    text = unicodedata.normalize('NFKC', str(text)).lower()
    text = text.translate(str.maketrans({'ي': 'ی', 'ى': 'ی', 'ك': 'ک', 'ة': 'ه',
                                       '\u200c': ' ', '\u200d': '', '\ufeff': '', 'ـ': ''}))
    text = re.sub(r'[\u064b-\u065f\u0670]', '', text)
    return re.sub(r'\s+', ' ', text).strip()


def has_phrase(text, phrase):
    phrase = normalize(phrase)
    return bool(phrase and re.search(r'(?<!\w)' + re.escape(phrase) + r'(?!\w)', normalize(text)))


def chunks(text):
    # Keep every part, including the end of long descriptions. Some overlap preserves context.
    parts = re.split(r'[.!?؟؛;\n]+|\s+(?:اما|ولی|لیکن)\s+', text)
    result = []
    for part in parts:
        words = part.strip().split()
        for start in range(0, len(words), 60):
            value = ' '.join(words[start:start + 80])
            if value:
                result.append(value)
            if start + 80 >= len(words):
                break
    return result


def uncertain_clause(text):
    # A conservative reminder only. Never suppress a dependency based on guessed negation scope.
    value = normalize(text)
    return bool(re.search(
        r'(?<!\w)(?:نکرد\w*|نداد\w*|نشده\w*|نشد\w*|نمی\s*\w+|نیست\w*|ندارد|ندار\w*|بدون|نه)(?!\w)', value))


class Embedder:
    def __init__(self, folder):
        import numpy as np
        import onnxruntime as ort
        from tokenizers import Tokenizer
        self.np = np
        self.tokenizer = Tokenizer.from_file(str(Path(folder) / 'tokenizer.json'))
        self.tokenizer.enable_truncation(max_length=512)
        pad_id = self.tokenizer.token_to_id('<pad>')
        if pad_id is None:
            pad_id = self.tokenizer.token_to_id('[PAD]')
        if pad_id is None:
            raise ValueError('Tokenizer has no padding token')
        self.tokenizer.enable_padding(pad_id=pad_id, pad_token=self.tokenizer.id_to_token(pad_id))
        options = ort.SessionOptions()
        options.intra_op_num_threads = 2
        options.inter_op_num_threads = 1
        self.session = ort.InferenceSession(str(Path(folder) / 'model.onnx'),
                                            sess_options=options, providers=['CPUExecutionProvider'])
        self.input_names = {x.name for x in self.session.get_inputs()}
        self.cache = {}
        self.truncated = False

    def encode(self, texts):
        np = self.np
        keys = ['query: ' + normalize(t) for t in texts]
        missing = list(dict.fromkeys(k for k in keys if k not in self.cache))
        for offset in range(0, len(missing), 8):
            batch = missing[offset:offset + 8]
            encodings = self.tokenizer.encode_batch(batch)
            if any(e.overflowing for e in encodings):
                self.truncated = True
            ids = np.asarray([e.ids for e in encodings], dtype=np.int64)
            mask = np.asarray([e.attention_mask for e in encodings], dtype=np.int64)
            arrays = {'input_ids': ids, 'attention_mask': mask,
                      'token_type_ids': np.asarray([e.type_ids for e in encodings], dtype=np.int64)}
            outputs = self.session.run(None, {k: arrays[k] for k in self.input_names})
            hidden = outputs[0]
            if hidden.ndim != 3:
                raise ValueError('Unexpected ONNX output shape')
            pooled = (hidden * mask[..., None]).sum(axis=1) / mask.sum(axis=1, keepdims=True)
            pooled /= np.maximum(np.linalg.norm(pooled, axis=1, keepdims=True), 1e-12)
            for key, vector in zip(batch, pooled):
                self.cache[key] = vector
        result = np.stack([self.cache[k] for k in keys])
        if len(self.cache) > 5000:
            self.cache.clear()
        return result


class Engine:
    def __init__(self, model_folder):
        self.model_folder = Path(model_folder)
        self.embedder = None
        self.load_error = None

    def ensure_model(self):
        if self.embedder:
            return True
        if self.load_error:
            return False
        try:
            if not (self.model_folder / 'model.onnx').exists() or not (self.model_folder / 'tokenizer.json').exists():
                raise FileNotFoundError('Model files are missing. Run Setup.bat.')
            self.embedder = Embedder(self.model_folder)
            return True
        except Exception as exc:
            self.load_error = '{}: {}'.format(type(exc).__name__, str(exc))
            return False

    def analyze(self, text, topics, threshold=0.92, semantic=True):
        if not isinstance(text, str) or not text.strip():
            raise ValueError('متن تغییر را وارد کن.')
        if len(text) > 12000:
            raise ValueError('متن حداکثر می‌تواند ۱۲۰۰۰ نویسه داشته باشد؛ آن را به چند بررسی تقسیم کن.')
        if not 0.50 <= threshold <= 0.99:
            raise ValueError('آستانه باید بین ۰٫۵۰ و ۰٫۹۹ باشد.')
        if not isinstance(topics, list) or len(topics) > 500:
            raise ValueError('حداکثر ۵۰۰ موضوع پشتیبانی می‌شود.')
        active = [t for t in topics if t.get('enabled', True)]
        segments = chunks(text)
        if not segments:
            raise ValueError('متن باید شامل کلمه باشد.')
        available = semantic and self.ensure_model()
        notices = []
        if semantic and not available:
            notices.append('تشخیص مفهومی در دسترس نیست؛ فقط عبارت‌های ثبت‌شده بررسی شدند. Setup.bat را اجرا کن و برنامه را دوباره باز کن.')
        semantic_hits = {}
        if available and active:
            try:
                self.embedder.truncated = False
                sentences, owners = [], []
                for topic in active:
                    candidates = [topic['name']] + topic.get('examples', [])
                    for candidate in candidates:
                        if candidate.strip():
                            sentences.append(candidate)
                            owners.append(topic['id'])
                vectors = self.embedder.encode(sentences)
                query = self.embedder.encode(segments)
                scores = query @ vectors.T
                for column, owner in enumerate(owners):
                    row = int(scores[:, column].argmax())
                    score = float(scores[row, column])
                    previous = semantic_hits.get(owner)
                    if previous is None or score > previous['score']:
                        semantic_hits[owner] = {'score': score, 'evidence': segments[row],
                                                'example': sentences[column]}
                if self.embedder.truncated:
                    notices.append('بخشی از یک عبارت بسیار بلند از حد ۵۱۲ توکن گذشت؛ برای بررسی کامل‌تر عبارت‌های کوتاه‌تر وارد کن.')
            except Exception as exc:
                available = False
                semantic_hits.clear()
                self.load_error = '{}: {}'.format(type(exc).__name__, str(exc))
                notices.append('اجرای مدل مفهومی خطا داد؛ نتیجه فقط بر پایهٔ عبارت‌های ثبت‌شده است.')
        matches = []
        for topic in active:
            aliases = list(dict.fromkeys([topic['name']] + topic.get('aliases', [])))
            hits = [(segment, alias) for segment in segments for alias in aliases if has_phrase(segment, alias)]
            semantic_hit = semantic_hits.get(topic['id'])
            if not hits and not (semantic_hit and semantic_hit['score'] >= threshold):
                continue
            if hits:
                # Prefer a non-negated mention if there is one, but do not hide the rest.
                evidence, alias = sorted(hits, key=lambda x: uncertain_clause(x[0]))[0]
                kind = 'direct'
                example = alias
            else:
                evidence = semantic_hit['evidence']
                example = semantic_hit['example']
                kind = 'semantic'
            uncertain = uncertain_clause(evidence)
            matches.append({'topic_id': topic['id'], 'name': topic['name'], 'kind': kind,
                            'score': round(semantic_hit['score'], 4) if semantic_hit else None,
                            'evidence': evidence, 'example': example, 'uncertain': uncertain,
                            'warnings': topic.get('warnings', [])})
        matches.sort(key=lambda m: (m['uncertain'], m['kind'] != 'direct', -(m['score'] or 0)))
        # Merge identical text+area; keep all originating topics and strongest severity.
        warnings = {}
        rank = {'زیاد': 3, 'متوسط': 2, 'کم': 1}
        for match in matches:
            for warning in match['warnings']:
                key = (normalize(warning['text']), normalize(warning.get('area', '')))
                if key not in warnings:
                    warnings[key] = {'text': warning['text'], 'area': warning.get('area', ''),
                                     'severity': warning.get('severity', 'متوسط'), 'topics': [],
                                     'uncertain': True}
                item = warnings[key]
                if match['name'] not in item['topics']:
                    item['topics'].append(match['name'])
                item['uncertain'] = item['uncertain'] and match['uncertain']
                if rank.get(warning.get('severity'), 2) > rank.get(item['severity'], 2):
                    item['severity'] = warning['severity']
        warning_list = sorted(warnings.values(), key=lambda w: -rank.get(w['severity'], 2))
        if any(m['uncertain'] for m in matches):
            notices.append('در بعضی جمله‌ها نشانهٔ نفی یا ابهام دیده شد. هشدارها برای بازبینی نگه داشته شدند؛ تغییر قطعی فرض نشده است.')
        if not matches:
            notices.append('هشدار مرتبطی پیدا نشد. این نتیجه به معنی بی‌خطر بودن تغییر نیست.')
        return {'mode': 'semantic' if available else 'direct', 'matches': matches,
                'warnings': warning_list, 'notices': notices,
                'model_error': self.load_error if semantic and not available else None}
