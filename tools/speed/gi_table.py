"""Cross-process comparisons for GI. Keep unreproducible stops out of the results."""
from pathlib import Path
import csv
import json
from statistics import mean, median
import sys
from report import interval


def read(path):
    interval(path.with_suffix(''))
    with path.with_suffix('.cpu').open() as f:
        samples = list(csv.DictReader(f))
    external = mean(float(s['external_cores']) for s in samples)
    build = max(float(s['swarm_build_cores']) for s in samples)
    print(f'external {external:.2f} build {build:.2f}')
    assert not build
    data = json.loads(path.read_text())
    assert data['build'] == 'release' and data['window'] == '160x90'
    cast = {}
    for line in path.with_suffix('.log').read_text().splitlines():
        if line.startswith('CAST '):
            _, i, variant, _, *counts = line.split()
            cast.setdefault(int(i), []).append(tuple(map(int, counts)))
    result = {}
    for i, row in enumerate(data['stops']):
        assert row['min_scale'] == row['max_scale'] == .6
        assert row['variant'] == ('lamp-guard4two' if 'giB' in path.name else 'lamp-guard')
        result[row['stop']] = row, cast[i]
    return result


if __name__ == '__main__':
    root = Path(sys.argv[1])
    runs = []
    for part in sys.argv[2:] or ('A3', 'B3', 'B4', 'A4'):
        tour = read(next(root.glob(f'medium-gi{part}-*,*.json')))
        # Clothing changes as umbrellas go away. Prefer an isolated night launch.
        isolated = root / f'medium-gi{part}-night.json'
        if isolated.exists():
            tour.update(read(isolated))
        runs.append(tour)
    assert len(runs) == 4
    for name in runs[0]:
        rows, cast = zip(*(run[name] for run in runs))
        print(name, cast[0][0])
        if any(len(c) != 2 for c in cast) or len({p for c in cast for p in c}) != 1:
            print('REJECT cast', cast)
            continue
        for key in ('frame_ms_p50', 'frame_ms_p99', 'gpu_ms', 'draws', 'triangles', 'shadow_triangles', 'video_mb', 'over30', 'worst'):
            a, b, c, d = (r[key] for r in rows)
            print(key, round(median([a, d]), 3), round(median([b, c]), 3), 'gains', round(a-b, 3), round(d-c, 3))
