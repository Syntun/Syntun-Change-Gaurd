import json
from pathlib import Path
import sys
from engine import Engine

root = Path(__file__).resolve().parents[1]
catalog = json.loads((root / 'seed_topics.json').read_text('utf-8'))
engine = Engine(root / 'models')
if not engine.ensure_model():
    print(engine.load_error, file=sys.stderr)
    sys.exit(1)
result = engine.analyze('امکان انتخاب چند بعد برای هر ردیف سند را اضافه کردم',
                        catalog['topics'], catalog['threshold'])
if not any(match['topic_id'] == 'dimensions' for match in result['matches']):
    print('Semantic self-check failed: expected dimension topic was not found.', file=sys.stderr)
    sys.exit(1)
print('OK: local semantic inference on a Persian sentence succeeded.')
