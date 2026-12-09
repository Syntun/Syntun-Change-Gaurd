"""UTF-8 JSON Lines over redirected stdin/stdout. No listening port."""
import json
from pathlib import Path
import sys
from engine import Engine


def main():
    sys.stdin.reconfigure(encoding='utf-8')
    sys.stdout.reconfigure(encoding='utf-8')
    sys.stderr.reconfigure(encoding='utf-8')
    engine = Engine(Path(__file__).resolve().parents[1] / 'models')
    for line in sys.stdin:
        try:
            request = json.loads(line)
            if request.get('op') == 'status':
                ready = engine.ensure_model()
                response = {'ok': True, 'mode': 'semantic' if ready else 'direct', 'model_error': engine.load_error}
            elif request.get('op') == 'analyze':
                response = engine.analyze(request['text'], request['topics'],
                                          float(request.get('threshold', .92)), request.get('semantic', True))
                response['ok'] = True
            else:
                raise ValueError('Unknown operation')
        except Exception as exc:
            response = {'ok': False, 'error': str(exc)}
        print(json.dumps(response, ensure_ascii=False), flush=True)


if __name__ == '__main__':
    main()
