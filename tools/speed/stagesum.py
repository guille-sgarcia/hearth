import csv, json, sys, statistics as st
from collections import defaultdict
p=sys.argv[1]
rows=json.load(open(p))['stops']
frames=[]
for e in csv.DictReader(open(p+'.stages.csv')):
 if e['stage']=='bench':frames.append(defaultdict(float))
 for k in ['wall','cpu','runnable']: frames[-1][e['stage']+'_'+k]+=float(e[k])
res=list(csv.DictReader(open(p+'.resources.csv')))
base=0
for i,r in enumerate(rows):
 s=frames[base:base+r['frames']]
 x=list(csv.DictReader(open(p+'.medium.'+r['stop']+'.'+str(i)+'.csv')))
 print(i,r['variant'],'cpu',round(st.median(sum(v for k,v in f.items() if k.endswith('_cpu')) for f in s),2),'longest stages',sorted(((round(st.median(f[k] for f in s),2),k) for k in s[0] if k.endswith('_wall')),reverse=True)[:4])
 for j in sorted(range(len(x)),key=lambda j:-float(x[j]['wall']))[:2]:
  if float(x[j]['wall'])>30:
   print(x[j],*(round(s[j]['draw_'+k],2) for k in ['wall','cpu','runnable']),[int(res[base+j][k])-int(res[base+j-1][k]) for k in ['texture','buffer','pipelines']])
 base+=r['frames']
