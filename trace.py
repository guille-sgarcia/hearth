import sys,re,collections
C=collections.defaultdict(collections.Counter)
for f in sys.argv[1:]:
    for l in open(f):
        m=re.match(r'OUT TRACE (\d+) (\w+) (\S+) \| (.*?) \| (.*)$',l)
        if not m: continue
        seed,who,meta,text,read=m.groups()
        mist='mistaken' in meta
        k=(text+' / '+read)
        k=re.sub(r'<house>|on Cinder Green|near there|out on the lane|by <house>','<place>',k) if 0 else k
        C[k][('mist' if mist else who)]+=1
for k,c in sorted(C.items(),key=lambda x:-sum(x[1].values()))[:70]: print(dict(c),k[:200])
