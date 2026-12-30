"""Compare three interleaved exported tours and one live trace per side."""
import csv
import json
from pathlib import Path
from statistics import median
import sys

STOPS = ['street', 'ash', 'people', 'rain', 'night']
KEYS = ['frame_ms_p50', 'frame_ms_p99', 'gpu_ms', 'draws', 'triangles', 'video_mb']


def read(stem, quality):
    data = json.loads(stem.with_suffix('.json').read_text())
    if (data['picture'] != quality or data['window'] != '1920x1080'
            or data['build'] != 'release' or data['software']
            or '1050 Ti' not in data['adapter']
            or [r['stop'] for r in data['stops']] != STOPS
            or any(r['frames'] != 300 or any(not 0 < r[k] < float('inf') for k in KEYS)
                   for r in data['stops'])):
        raise ValueError(f'Invalid release tour {stem}')
    return data


def interval(stem):
    lines = stem.with_suffix('.load').read_text().splitlines()
    if len(lines) != 6 or lines[0] != 'OK' or lines[4] != 'OK':
        raise ValueError(f'Disturbed run {stem}')
    print(stem.name, stem.parent.name, lines[1], '->', lines[5])
    return int(lines[2]), int(lines[3])


def play(folder, n):
    stem = folder / f'medium-play-{n}'
    interval(stem)
    with stem.with_suffix('.csv').open() as f:
        frames = list(csv.DictReader(f))
    if float(frames[-1]['seconds']) < 200 or 'FAIL ' in stem.with_suffix('.log').read_text():
        raise ValueError(f'Incomplete play {folder}')
    slow = [f for f in frames if float(f['wall_ms']) > 30]
    print(folder.name, 'Medium Auto', len(frames), 'frames, >30ms', len(slow),
          'with GC', sum(float(f['gc_ms']) > 0 for f in slow),
          'with draw compiles', sum(int(f['draw_compiles']) > 0 for f in slow),
          'GPU >30ms', sum(float(f['gpu_ms']) > 30 for f in slow))
    return len(slow)


def compare(root):
    failures = []
    for quality in ['low', 'medium', 'high']:
        runs = []
        for n in range(1, 4):
            stems = [root / side / f'{quality}-{n}' for side in 'AB']
            times = [interval(s) for s in stems]
            if max(t[1] for t in times) - min(t[0] for t in times) > 1800:
                raise ValueError('Pair more than 30 minutes apart')
            runs.append([read(s, quality) for s in stems])
        print(quality, 'base -> branch', *KEYS)
        for i, name in enumerate(STOPS):
            a, b = [[median(pair[j]['stops'][i][k] for pair in runs) for k in KEYS]
                    for j in range(2)]
            print(name, *(f'{x:g}->{y:g}' for x, y in zip(a, b)),
                  f'{b[0]/a[0]-1:+.2%}', 'target missed' if b[0] > 1000/(30 if quality == 'high' else 60)
                  or b[1] > 2*b[0] else 'target met')
            if quality != 'high' and b[0] > 1.03*a[0]:
                failures.append(f'{quality} {name} p50')
    a, b = [sum(play(root / side, n) for n in range(1, 4)) for side in 'AB']
    if b > a:
        failures.append(f'{b-a} additional frames over 30 ms')
    print('FAIL' if failures else 'PASS', *failures)
    return int(bool(failures))


if __name__ == '__main__':
    sys.exit(compare(Path(sys.argv[1])))
