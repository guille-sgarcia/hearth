from collections import defaultdict, Counter
from pathlib import Path
import statistics as st
import sys
from paired import external
from report import interval
p=Path(sys.argv[1])
interval(p)
print('outside cores',round(external(p),3))
rows=defaultdict(list)
muted={}
for line in p.with_suffix('.log').read_text().splitlines():
 if line.startswith('MUTE '):
  _,v,n=line.split()
  muted[v]=n
 if line.startswith('MAP '):
  _,i,v,f,d,t=line.split()
  rows[int(i),v].append((int(d),int(t)))
print('run group muted frames with-shadows median-draws median-triangles min max')
for (i,v),pairs in rows.items():
 d,t=zip(*pairs)
 print(i,v,muted.get(v[5:]),len(d),sum(x>0 for x in d),st.median(d),st.median(t),min(t),max(t))
