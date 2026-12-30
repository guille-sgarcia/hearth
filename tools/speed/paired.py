"""Validate grouped ABBA captures, restoring the original five-stop order."""
import csv
import json
from statistics import mean, median


def groups(quality):
    return {'low':['street,ash,people,rain,night'],
            'medium':['street,ash,people','rain,night'],
            'high':['street,ash','people,rain','night']}[quality]


def external(stem):
    with stem.with_suffix('.cpu').open() as f:
        samples = list(csv.DictReader(f))
    if not samples or any(float(s['swarm_build_cores']) > 0 for s in samples):
        raise ValueError(f'Missing CPU samples or concurrent build at {stem}')
    return mean(float(s['external_cores']) for s in samples)


def check(stems, interval):
    times = [interval(s) for s in stems]
    if times[-1][1] - times[0][0] > 300 or any(a[1] > b[0] for a,b in zip(times,times[1:])):
        raise ValueError('ABBA interval or order invalid')
    loads = [external(s) for s in stems]
    print('ABBA external cores', *(round(n,2) for n in loads))
    if max(loads) > 1 or abs((loads[0]+loads[3]-loads[1]-loads[2])/2) > .25:
        raise ValueError('Uneven or excessive external CPU use')
    return max(loads) <= .25


def capture(stem, names, quality, keys):
    data = json.loads(stem.with_suffix('.json').read_text())
    rows = data['stops']
    if (data['picture'] != quality or data['window'] != '1920x1080'
            or data['build'] != 'release' or data['software'] or '1050 Ti' not in data['adapter']
            or [r['stop'] for r in rows] != names.split(',')
            or any(r['frames'] != 180 or any(not 0 < r[k] < float('inf') for k in keys) for r in rows)):
        raise ValueError(f'Invalid release tour {stem}')
    times = {r['stop']: [0.] * r['frames'] for r in rows}
    with stem.with_suffix('.json.stages.csv').open() as f:
        for e in csv.DictReader(f):
            times[e['stop']][int(e['frame'])] += float(e['cpu'])
    for r in rows:
        r['main_cpu_ms'] = median(times[r['stop']])
        if not r['main_cpu_ms'] > 0:
            raise ValueError(f'Missing CPU measurements {stem}')
    return rows
