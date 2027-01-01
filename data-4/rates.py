import re,glob,collections
def rd(v):
    R={}
    for f in glob.glob(f'gh/trial-{v}-*/trial.txt'):
        for l in open(f):
            m=re.match(r'OUT JUST (\d+) (\w+) (\w+) story . best (\d+) innocent (\d+) (\w+) (\S+) arrests (\d+)/(\d+) .*? SOLVED (\S+)',l)
            if m: R[(int(m[1]),m[6])]=dict(k=m[2],w=m[3],best=int(m[4]),e=m[7],r=m[7].startswith('right'),wrong='WRONG' in m[7],wh='[WRONG' in l,wa=int(m[8]),t=float(m[10]),l=l)
    return R
V={v:rd(v) for v in('old','mends','merge','new','norule')}
def show(name,sel,vs):
    print('==',name)
    for v in vs:
        R={k:x for k,x in V[v].items() if sel(k[0])}
        for a in('patient','critic','resident','town'):
            o=[]
            for t in('killing','attempt'):
                c=[x for k,x in R.items() if k[1]==a and x['k']==t]
                o.append(f"{t[:4]} {len(c):3}: "+' '.join(f"{100*sum(x['r'] and x['t']<=d for x in c)/max(1,len(c)):3.0f}%" for d in(7,10,14)))
            c=[x for k,x in R.items() if k[1]==a]
            print(f"{v:7}{a:9} d7/10/14 | {o[0]} | {o[1]} | wrong {sum(x['wrong'] for x in c)} innocents arrested {sum(x['wa']>0 for x in c)} provable>=60 {sum(x['best']>=60 and x['k']=='killing' for x in c)}")
show('981001-981360',lambda s:s<990000,V)
show('fresh 998001-998240',lambda s:s>998000,['new'])
def pair(a,b):
    K=[k for k in V[a] if k in V[b] and k[0]<990000]; same=[k for k in K if V[a][k]['k']==V[b][k]['k'] and V[a][k]['w']==V[b][k]['w'] and V[a][k]['best']==V[b][k]['best']]
    print(a,'->',b,'seeds in both',len(K)//4,'same kind, way and best',len(same)//4)
    for t in('killing','attempt'):
        for ar in('patient','critic','resident','town'):
            c=[k for k in same if k[1]==ar and V[a][k]['k']==t]
            f=lambda v,d:sum(V[v][k]['r'] and V[v][k]['t']<=d for k in c)
            print('   ',t,ar,len(c),'day7',f(a,7),f(b,7),'day14',f(a,14),f(b,14))
pair('old','mends'); pair('merge','new'); pair('new','norule'); pair('old','merge')
