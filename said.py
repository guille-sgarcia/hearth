import sys,re,collections
# (who,shape) -> lanes; find shapes said of the doer in >=k lanes and of others rarely
D=collections.defaultdict(set);O=collections.defaultdict(set);ex={};lanes=set();pop=collections.Counter()
for f in sys.argv[1:]:
    for l in open(f):
        if not l.startswith('OUT SAID\t'): continue
        a=l.rstrip('\n').split('\t')
        if len(a)<8: continue
        _,seed,who,pid,where,when,shape,text=a[:8]
        lanes.add(seed)
        where2=re.sub(r'\[\d+\]','',where)
        k=(where2,shape)
        (D if who=='DOER' else O)[k].add((seed,pid))
        if who=='DOER': ex.setdefault(k,(seed,when,text))
print('lanes',len(lanes),'shapes doer',len(D),'others',len(O))
out=[]
for k,s in D.items():
    n=len({x[0] for x in s}); o=len(O.get(k,()))
    if n>=2 and o<=n*0.5: out.append((n,o,k))
out.sort(key=lambda x:(-x[0]+x[1]))
for n,o,k in out[:int(1e3)]: print(n,o,k[0],'|',k[1][:170],'|',ex[k][2][:110])
