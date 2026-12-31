"""Time removed by one change, with full frames before and after both samples."""
import csv
import json
from pathlib import Path
from statistics import median, mean
import sys
from report import interval


def table(path):
    interval(path.with_suffix(''))
    data = json.loads(path.read_text())
    rows = data['stops']
    assert data['build'] == 'release' and data['window'] == '160x90'
    plant = rows[-1]['variant'] in ('plant-none', 'leaf-none')
    grouped = rows[-1]['variant'] in ('lamp-guard', 'm60-fxaa', 'lamp-guard-avatar-base', 'lamp-guard-study-base', 'lamp-guard-final-after')
    lamps = rows[-1]['variant'] == 'lamp-none'
    trial = grouped or lamps or plant or rows[-1]['variant'] == 'm60'
    if trial:
        assert len(rows) in (4, 8, 16, 20, 24, 28)
    else:
        assert len(rows) == 45 and rows[-1]['variant'] == 'auto'
    phases = []
    with open(str(path)+'.stages.csv') as f:
        for e in csv.DictReader(f):
            if e['stage'] == 'bench':
                phases.append(0.)
            phases[-1] += float(e['cpu'])
    assert len(phases) == sum(r['frames'] for r in rows)
    start = 0
    for r in rows:
        r['cpu'] = median(phases[start:start+r['frames']])
        start += r['frames']
    print(path.name)
    with path.with_suffix('.cpu').open() as f:
        load = list(csv.DictReader(f))
    print('external', round(mean(float(s['external_cores']) for s in load), 2),
          'swarm build peak', max(float(s['swarm_build_cores']) for s in load))
    keys = ['gpu_ms','cpu','frame_ms_p50','frame_ms_p99','draws','triangles','shadow_triangles','video_mb']
    print('variant', *keys)
    for name in (sorted({r['variant'] for r in rows}) if grouped else ['lamp-none'] if lamps else ['plant-none'] if plant else ['full', 'm60' if trial else 'auto']):
        group = [r for r in rows if r['variant']==name]
        if not group: continue
        print(name, *(round(median(r[k] for r in group), 3) for k in keys),
              'scale', group[-1]['min_scale'], group[-1]['max_scale'], group[-1]['scale'])
    print('isolated savings', *keys)
    for i in range(0, len(rows)-1, 4):
        a,b,c,d = rows[i:i+4]
        assert a['variant'] == d['variant'] and b['variant'] == c['variant']
        if b['variant'] == 'shadows' and max(b['shadow_draws'], c['shadow_draws']) >= min(a['shadow_draws'], d['shadow_draws']):
            print('shadows invalid, draw count unchanged')
            continue
        print(b['variant'], *(round((a[k]+d[k]-b[k]-c[k])/2, 3) for k in keys),
              'GPU pairs', round(a['gpu_ms']-b['gpu_ms'], 3), round(d['gpu_ms']-c['gpu_ms'], 3))


if __name__ == '__main__':
    for arg in sys.argv[1:]:
        table(Path(arg))
