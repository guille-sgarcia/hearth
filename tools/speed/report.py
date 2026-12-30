"""Compare four interleaved exported tours and twelve live traces per side."""
import csv
import json
from pathlib import Path
from statistics import median
import sys
from paired import capture, check, groups

STOPS = ['street', 'ash', 'people', 'rain', 'night']
KEYS = ['frame_ms_p50', 'frame_ms_p99', 'gpu_ms', 'draws', 'triangles', 'video_mb']


def interval(stem):
    lines = stem.with_suffix('.load').read_text().splitlines()
    if len(lines) != 6 or lines[0] != 'OK' or lines[4] != 'OK':
        raise ValueError(f'Disturbed run {stem}')
    print(stem.name, stem.parent.name, lines[1], '->', lines[5])
    return int(lines[2]), int(lines[3])


def play(folder, n):
    stem = folder / f'medium-play-{n}'
    with stem.with_suffix('.csv').open() as f:
        frames = list(csv.DictReader(f))
    if float(frames[-1]['seconds']) < 50 or 'FAIL ' in stem.with_suffix('.log').read_text():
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
        keys = KEYS + ['main_cpu_ms']
        for names in groups(quality):
            runs = {'A': [], 'B': []}
            quiet = True
            for first in (1, 3):
                stems = [root / side / f'{quality}-{names}-{first+offset}'
                         for side, offset in zip('ABBA', [0,0,1,1])]
                quiet &= check(stems, interval)
                for s in stems:
                    runs[s.parent.name].append(capture(s, names, quality, KEYS))
            print(quality, 'base -> branch', *keys, 'quiet' if quiet else 'wall times informational')
            for i, name in enumerate(names.split(',')):
                a, b = [[median(t[i][k] for t in runs[side]) for k in keys] for side in 'AB']
                print(name, *(f'{x:g}->{y:g}' for x, y in zip(a, b)),
                      f'GPU {b[2]/a[2]-1:+.2%}', 'fixed-scale target missed'
                      if b[0] > 1000/(30 if quality == 'high' else 60) or b[1] > 2*b[0]
                      else 'fixed-scale target met')
                if quality != 'high':
                    for k in ([0,2,6] if quiet else [2,6]):
                        if b[k] > 1.03*a[k]:
                            failures.append(f'{quality} {name} {keys[k]}')
    for first in range(1,13,2):
        stems = [root / side / f'medium-play-{first+offset}' for side, offset in zip('ABBA', [0,0,1,1])]
        quiet = check(stems, interval)
        a, b = [sum(play(root / side, n) for n in (first,first+1)) for side in 'AB']
        if b > a:
            failures.append(f'play {first}: {b-a} additional frames over 30 ms' if quiet
                            else f'play {first}: hitch increase needs a quiet repeat')
    print('FAIL' if failures else 'PASS', *failures)
    return int(bool(failures))


if __name__ == '__main__':
    sys.exit(compare(Path(sys.argv[1])))
