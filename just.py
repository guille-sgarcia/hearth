import re,sys,collections,statistics
rows=[]
for f in sys.argv[1:]:
    for l in open(f):
        m=re.match(r'OUT JUST (\d+) (\w+) (\w+) story (\d) best (\d+) innocent (\d+) (\w+) (\S+) arrests (\d+)/(\d+) heard (\d+) orders (\d+) refused (\d+) blocked (\d+) (.*)',l)
        if m: rows.append(m.groups())
        elif l.startswith('OUT JUST'): rows.append(('x',l.split()[2:]))
full=[r for r in rows if r[0]!='x']
print('lines',len(rows),'empty',sum(1 for r in rows if r[0]=='x' and 'empty' in r[1]),'unstaffed',sum(1 for r in rows if r[0]=='x' and 'unstaffed' in r[1]))
def people(s):
    out=[]
    for p in s.split(','):
        a=p.split(':')
        if len(a)<5: continue
        mo,ch,me=map(float,a[2].split('/'))
        out.append((a[0],float(a[1]),mo,ch,me,a[3],a[4]))
    return out
for how in ('patient','prompt','critic'):
    R=[r for r in full if r[6]==how]
    if not R: continue
    print('==',how,len(R))
    for kind in ('killing','attempt'):
        K=[r for r in R if r[1]==kind]
        c=collections.Counter(r[7] for r in K)
        print(kind,len(K),'provable',sum(int(r[4])>=60 for r in K),'right',c['right'],f"{100*c['right']/max(1,len(K)):.0f}%",'WRONG',c['WRONG'],dict(c),'wrongly arrested',sum(int(r[8])>0 for r in K),'of',sum(int(r[9])>0 for r in K),'blocked',sum(int(r[13]) for r in K))
    H=[]
    for r in R:
        for h in re.findall(r'\[(right|WRONG) (guilty|free) (\d+) day ([\d.]+) of (.*?)\]',r[14]): H.append((r[0],h[0],h[1],float(h[2]),people(h[4])))
    print('hearings',len(H),collections.Counter((h[1],h[2]) for h in H))
    gu=[h for h in H if h[2]=='guilty']
    def other(h):
        acc='DOER' if h[1]=='right' else None
        P=h[4]
        # accused: DOER if right, else the first charged
        me=next((p for p in P if (p[0]=='DOER' if acc else p[6]=='charged' and p[0]!='DOER')),None)
        return me,[p for p in P if p is not me]
    for m in (0,5,8,10,12,15,20,25,30):
        lose=[h for h in gu if h[1]=='right' and h[3]-max([p[1] for p in other(h)[1]],default=0)<m]
        save=[h for h in gu if h[1]=='WRONG' and h[3]-max([p[1] for p in other(h)[1]],default=0)<m]
        print('  margin',m,'right lost',len(lose),'wrong stopped',len(save))
    def vic(h): return any('V' in p[5] for p in other(h)[1]) and not (other(h)[0] and 'V' in other(h)[0][5])
    print('  victim saw another: right lost',sum(vic(h) and h[1]=='right' for h in gu),'wrong stopped',sum(vic(h) and h[1]=='WRONG' for h in gu))
    for h in gu:
        if h[1]=='WRONG': print('  WRONG',h[0],h[3],h[4])
    margins=sorted(h[3]-max([p[1] for p in other(h)[1]],default=0) for h in gu if h[1]=='right')
    if margins: print('  margins of right convictions: least',margins[:12],'median',statistics.median(margins))
