"""Summarize paired measurements only after checking cast, scale and load."""
import csv
import json
import sys
from pathlib import Path
from statistics import mean, median
from report import interval


def summarize(path):
    interval(path.with_suffix(''))
    data = json.loads(path.read_text())
    assert data['build'] == 'release' and data['window'] == '160x90'
    with path.with_suffix('.cpu').open() as f:
        load = list(csv.DictReader(f))
    external = mean(float(s['external_cores']) for s in load)
    builds = max(float(s['swarm_build_cores']) for s in load)
    print(f'external {external:.2f}, build peak {builds:.2f}')
    cast = {}
    for line in path.with_suffix('.log').read_text().splitlines():
        if line.startswith('CAST '):
            _, index, _, _, *counts = line.split()
            cast.setdefault(int(index), []).append(tuple(map(int, counts)))
    rows = data['stops']
    assert len(rows) in (12, 16)
    tests = [(2, 'medium', 'pair-all'), (8, 'low', 'pair-all')]
    if len(rows) == 16:
        tests.append((12, 'medium', 'pair-lamps'))
    for i, preset, variant in tests:
        samples = rows[i:i+4]
        assert [r['variant'] for r in samples] == ['pair-base', variant, variant, 'pair-base']
        scale = .6 if preset == 'medium' else .75
        people = [cast[j] for j in range(i, i+4)]
        print(samples[0]['stop'], preset, variant, people[0][0])
        if builds or any(len(c) != 2 for c in people) or len({p for c in people for p in c}) != 1:
            print('REJECT load or unequal cast', people)
            continue
        if any(r['preset'] != preset or r['min_scale'] != scale or r['max_scale'] != scale for r in samples):
            print('REJECT scale', [(r['preset'], r['min_scale'], r['max_scale']) for r in samples])
            continue
        for key in ('frame_ms_p50','frame_ms_p99','gpu_ms','draws','triangles','shadow_triangles','video_mb','over30','worst'):
            a,b,c,d = (r[key] for r in samples)
            print(key, round(median([a,d]),3), round(median([b,c]),3), 'gains', round(a-b,3), round(d-c,3))


if __name__ == '__main__':
    for arg in sys.argv[1:]:
        summarize(Path(arg))
