import sys,re,statistics as st
# PHASE lines grouped by the MARK that follows; median ms of each phase over edit4-10 / undo / redo
for f in sys.argv[1:]:
    cur={};rows={}
    for l in open(f,errors='replace'):
        if l.startswith('PHASE'):
            _,n,v=l.rsplit(None,2)[0].split(None,1)[0],*[l.split()[1],l.split()[-1]]; cur[n]=cur.get(n,0)+float(v)
        elif l.startswith('DID'): cur['DID']=float(l.split()[-1])
        elif l.startswith('MARK'):
            m=re.match(r'MARK (\D+)(\d*) longest ([\d.]+)',l); k=m[1]; i=int(m[2] or 0); cur['longest']=float(m[3]); cur['f1']=float(l.split('first')[1].split()[1])
            cur['sum']=sum(v for a,v in cur.items() if a not in('DID','longest','f1'))
            rows.setdefault(k if k!='edit' else ('edit1-3' if i<4 else 'edit4-10'),[]).append(cur); cur={}
    print(f)
    for k,r in rows.items():
        names=[]
        for x in r:
            for n in x:
                if n not in names: names.append(n)
        print(f'  {k:9}',' '.join(f'{n} {st.median([x.get(n,0) for x in r]):.1f}' for n in names))
