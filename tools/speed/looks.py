"""Focused comparison for the wardrobe cast and cutaway Ash House."""
import csv
import json
from pathlib import Path
import sys
from report import interval, KEYS


def run(folder, n, stop):
    rows = []
    times = []
    for side in 'AB':
        stem = folder / side / f'low-{stop}-{n}'
        times.append(interval(stem))
        data = json.loads(stem.with_suffix('.json').read_text())
        if data['build'] != 'release' or data['window'] != '1920x1080' or '1050 Ti' not in data['adapter']:
            raise ValueError('Wrong build or display')
        rows.append(data['stops'])
    if max(t[1] for t in times) - min(t[0] for t in times) > 1800:
        raise ValueError('Tours are more than half an hour apart')
    if any(len(tour) != 3 for tour in rows):
        raise ValueError('Incomplete preset tour')
    print('preset stop', *KEYS, 'over30 over100 worst shadow_triangles')
    for i, (a, b) in enumerate(zip(*rows)):
        q = ['low', 'medium', 'high'][i]
        if any((r['preset'], r['stop'], r['frames']) != (q, stop, 240) for r in (a, b)):
            raise ValueError('Different stop, preset or sample size')
        keys = KEYS + ['over30', 'over100', 'worst', 'shadow_triangles']
        print(q, stop, *(f'{a[k]}->{b[k]}' for k in keys), f"{b[KEYS[0]]/a[KEYS[0]]-1:+.2%}")
        for side in 'AB':
            trace = folder / side / f'low-{stop}-{n}.json.{q}.{stop}.csv'
            with trace.open() as f:
                frames = list(csv.DictReader(f))
            if len(frames) != 240:
                raise ValueError('Incomplete frame trace')
            slow = [r for r in frames if float(r['wall']) > 100]
            if slow:
                print(side, 'over 100ms', len(slow), 'with GC', sum(float(r['gc']) > 0 for r in slow),
                      'compilation', sum(int(r['compiles']) > 0 for r in slow),
                      'figure arrivals', sum(int(r['builds']) > 0 for r in slow),
                      'worst', max(slow, key=lambda r: float(r['wall'])))


if __name__ == '__main__':
    for stop in sys.argv[3:] or ["twelve", "ash"]:
        run(Path(sys.argv[1]), int(sys.argv[2]), stop)
