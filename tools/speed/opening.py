from collections import defaultdict
from pathlib import Path
from sys import argv
p=Path(argv[1])
previous=None
totals=defaultdict(lambda:[0]*4)
peak=defaultdict(list)
for line in p.read_text().splitlines():
 if not line.startswith('FIRST '): continue
 _,name,i,*values=line.split()
 values=list(map(int,values))
 if previous:
  delta=[x-y for x,y in zip(values,previous)]
  totals[name]=[x+y for x,y in zip(totals[name],delta)]
  if sum(delta)>0:peak[name].append((sum(delta),int(i),delta))
 else:print('already compiled before first bench frame', values)
 previous=values
print('stop, draw, mesh, surface, specialization, peak (total, frame, categories)')
for name,vals in totals.items():print(name,*vals,sorted(peak[name],reverse=True)[:3])
