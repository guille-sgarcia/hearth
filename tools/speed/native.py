from collections import Counter, defaultdict
import csv
import json
from pathlib import Path
from statistics import median,mean
import sys
from hitches import read

source = Path(sys.argv[1])
for path in [source] if source.is_file() else sorted(source.glob('medium-*.json')):
    stem = path.with_suffix('')
    rows = list(read(stem))
    data = json.loads(path.read_text())
    stop = data['stops'][0]
    print(data['window'], *(stop[k] for k in ['frame_ms_p50','frame_ms_p99','gpu_ms','draws','triangles','shadow_triangles','over100','worst']))
    with open(str(path)+'.resources.csv') as f:
        resources=list(csv.DictReader(f))
    samples=defaultdict(Counter)
    with open(str(path)+'.native.csv') as f:
        for s in csv.DictReader(f):
            samples[int(s['frame'])][Path(s['module']).name]+=1
    with stem.with_suffix('.cpu').open() as f:
        loads=list(csv.DictReader(f))
    print('external',round(mean(float(x['external_cores']) for x in loads),2),'build',max(float(x['swarm_build_cores']) for x in loads))
    print('median CPU, runnable, draw CPU',*(round(median(sum(s[k] for s in r[4].values()) for r in rows),2) for k in [1,2]),round(median(r[4]['draw'][1] for r in rows),2))
    print('modules per frame',[(k,round(v/len(rows),2)) for k,v in sum(samples.values(),Counter()).most_common(6)])
    for ms,_,i,r,stages in sorted(rows,reverse=True)[:5]:
        print(i,round(ms,1),'draw',list(map(lambda x:round(x,1),stages['draw'][:3])),samples[i].most_common(3),'resource deltas',[int(resources[i][k])-int(resources[max(i-1,0)][k]) for k in ['texture','buffer','pipelines']])
