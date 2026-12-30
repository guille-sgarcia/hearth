"""Join each sampled wall interval with its main-thread execution phases."""
from collections import defaultdict
import csv
from pathlib import Path
import sys
from report import interval


def read(stem):
    interval(stem)
    stop = 'ash-home' if stem.name.startswith('medium-home-') else 'twelve'
    frames_path = stem.with_suffix(f'.json.medium.{stop}.csv')
    if not frames_path.exists():
        frames_path = stem.with_suffix('.json.medium.twelve.0.csv')
    with frames_path.open() as f:
        frames = list(csv.DictReader(f))
    costs = defaultdict(lambda: defaultdict(lambda: [0.] * 5))
    with stem.with_suffix('.json.stages.csv').open() as f:
        for r in csv.DictReader(f):
            totals = costs[int(r['frame'])][r['stage']]
            for i, key in enumerate(('wall', 'cpu', 'runnable', 'read_bytes', 'write_bytes')):
                totals[i] += float(r[key])
    if len(costs) != len(frames):
        raise ValueError('Phase samples do not match frames')
    for i, r in enumerate(frames):
        yield float(r['wall']), str(stem), i, r, costs[i]


def summary(folder):
    frames = []
    for side, n in [('A',1), ('B',1), ('B',2), ('A',2)]:
        samples = list(read(folder / side / f'medium-trace-{n}'))
        print(side, n, len(samples), 'frames, over 100ms', sum(x[0] > 100 for x in samples))
        frames.extend(samples)
    for ms, stem, i, row, stages in sorted(frames, reverse=True)[:5]:
        wall, cpu, ready, read_bytes, written = map(sum, zip(*stages.values()))
        print(stem, i, row, 'total', round(wall, 2), 'cpu', round(cpu, 2),
              'runnable', round(ready, 2), 'residual', round(wall-cpu-ready, 2),
              'disk bytes', read_bytes, written)
        for name, (elapsed, run, delay, _, _) in sorted(stages.items(), key=lambda x: -x[1][0])[:6]:
            print(f'  {name:<20} {elapsed:8.2f}  CPU {run:7.2f}  ready {delay:7.2f}  residual {elapsed-run-delay:7.2f}')


if __name__ == '__main__':
    summary(Path(sys.argv[1]))
