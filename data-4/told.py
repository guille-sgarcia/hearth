import re,glob,collections,math
C=collections.Counter; D=collections.defaultdict
P=D(list); T=[]
for f in glob.glob('gh/trial-new-*/trial.txt'):
    for l in open(f):
        m=re.match(r'OUT PERSON (\d+) (\w+) (n\d+) where=(\S+) saw=(\S+) heard=(\S+)',l)
        if m: P[m[1]].append(m.groups()[1:])
        m=re.match(r'OUT TOLD (\d+) (\w+) (n\d+) (\w+) of (\w+) (\S+) at (-?\d+) ([\d.]+) claims (\w+) was (\S+) so (\S+) \| (.*)',l)
        if m: T.append(m.groups())
print('cases',len(P),'people',sum(map(len,P.values())))
def rate(sel,name):
    a=C();
    for rows in P.values():
        for r in rows: a[(r[0],bool(sel(r)))]+=1
    d=a[('doer',True)]/(a[('doer',True)]+a[('doer',False)]); i=a[('innocent',True)]/(a[('innocent',True)]+a[('innocent',False)])
    print(f"{name:46} culprit {a[('doer',True)]:4}/{a[('doer',True)]+a[('doer',False)]} {100*d:3.0f}%  others {a[('innocent',True)]:4}/{a[('innocent',True)]+a[('innocent',False)]} {100*i:3.0f}%  ratio yes {d/max(i,1e-9):.2f} no {(1-d)/(1-i):.2f}")
n=lambda s:int(s.split(':')[0]) if s!='none' else 0
u=lambda s:s.endswith(':uneasy')
for name,s in (('saw: tells',lambda r:n(r[3])>0),('saw: tells two or more',lambda r:n(r[3])>1),('saw: tells three or more',lambda r:n(r[3])>2),('saw: uneasy',lambda r:u(r[3])),('heard: tells',lambda r:n(r[4])>0),('heard: uneasy',lambda r:u(r[4])),('where: home',lambda r:r[2].startswith('home')),('where: lost',lambda r:r[2].startswith('lost')),('where: uneasy',lambda r:u(r[2])),('where: uneasy and not home',lambda r:u(r[2]) and not r[2].startswith('home'))): rate(s,name)
# naive bayes, two halves
def feats(r,which):
    o=[]
    if 'saw' in which: o.append(('s',min(n(r[3]),3),u(r[3])))
    if 'sawT' in which: o.append(('s',n(r[3])>0))
    if 'heard' in which: o.append(('h',n(r[4])>0))
    if 'heardU' in which: o.append(('h',n(r[4])>0,u(r[4])))
    if 'where' in which: o.append(('w',r[2]))
    return o
S=sorted(P); base=sum(1/len(P[s]) for s in S)/len(S)
print(f'chance alone: {100*base:.1f}% on the culprit')
for which in(['sawT'],['heard'],['sawT','heard'],['saw'],['heardU'],['saw','heardU'],['where'],['saw','heardU','where']):
    post=0; top=0; N=0
    for part in(0,1):
        cnt={'doer':C(),'innocent':C()}; tot=C()
        for i,s in enumerate(S):
            if i%2==part: continue
            for r in P[s]:
                tot[r[0]]+=1
                for x in feats(r,which): cnt[r[0]][x]+=1
        for i,s in enumerate(S):
            if i%2!=part or not any(r[0]=='doer' for r in P[s]): continue
            w=[math.prod((cnt['doer'][x]+.5)/(tot['doer']+2)/((cnt['innocent'][x]+.5)/(tot['innocent']+2)) for x in feats(r,which)) for r in P[s]]
            z=sum(w); q=[a for a,r in zip(w,P[s]) if r[0]=='doer'][0]; post+=q/z; N+=1; top+=(q==max(w))/sum(a==max(w) for a in w)
    print(f"{'+'.join(which):22} mean weight on the culprit {100*post/N:.1f}%, best guess right {100*top/N:.1f}%  ({N})")
print('--- what is told, by whom')
K=D(C)
for s,side,num,topic,of,src,at,st,cl,was,so,text in T: K[(topic,src,text[:95])][side]+=1
dt=sum(t[1]=='doer' for t in T); it=len(T)-dt; print('told by culprit',dt,'by others',it)
for k,v in sorted(K.items(),key=lambda x:-sum(x[1].values())):
    if sum(v.values())>=6: print(f"{v['doer']:4} {100*v['doer']/dt:4.0f}% {v['innocent']:5} {100*v['innocent']/it:4.0f}%",k)
print('--- of whom'); 
X=C((t[1],t[4]) for t in T); print(X)
print('--- is it so (sight)'); print(C((t[1],t[10]) for t in T if t[5]=='sight'))
def band(t): t=int(t); return '<-60' if t<-60 else '-60..-26' if t<-25 else '-25..-11' if t<-10 else '-10..-1' if t<0 else '0..5' if t<6 else '6..30' if t<=30 else '>30'
B=D(C)
for t in T:
    if t[5]=='sight' and t[4]=='innocent': B[band(t[6])][t[1]]+=1
print('--- hour of a sighting of an innocent'); [print(b,dict(B[b])) for b in('<-60','-60..-26','-25..-11','-10..-1','0..5','6..30','>30') if b in B]
print('--- own sighting within a quarter of an hour of the deed, and what they say of themselves')
Q=C((t[1],t[8],t[9]) for t in T if t[5]=='sight' and abs(int(t[6]))<=15 and ('I saw' in t[11])); print(Q)
Q=C((t[1],'says home, was out' if t[8]=='home' and t[9]!='home' else 'fits') for t in T if t[5]=='sight' and abs(int(t[6]))<=15 and 'I saw' in t[11]); print(Q)
Q=C((t[1],'by the house' if 'by <house>' in t[11] or 'near there' in t[11] else 'lane' ) for t in T if t[5]=='sight' and t[4]=='innocent' and 'I saw' in t[11]); print(Q)
print('=== where, in detail')
W=D(C)
for rows in P.values():
    for r in rows: W[r[2]][r[0]]+=1
for k,v in sorted(W.items(),key=lambda x:-sum(x[1].values())): print(f"{k:16} culprit {v['doer']:4} {100*v['doer']/525:3.0f}%  others {v['innocent']:5} {100*v['innocent']/3784:3.0f}%")
def feats(r,which): return [('w',r[2].split(':')[0])] if which=='c' else [('u',u(r[2]))]
for which in('c','u'):
    post=0;N=0;top=0
    for part in(0,1):
        cnt={'doer':C(),'innocent':C()}; tot=C()
        for i,s in enumerate(S):
            if i%2==part: continue
            for r in P[s]:
                tot[r[0]]+=1
                for x in feats(r,which): cnt[r[0]][x]+=1
        for i,s in enumerate(S):
            if i%2!=part: continue
            w=[math.prod((cnt['doer'][x]+.5)/(tot['doer']+2)/((cnt['innocent'][x]+.5)/(tot['innocent']+2)) for x in feats(r,which)) for r in P[s]]
            q=[a for a,r in zip(w,P[s]) if r[0]=='doer'][0]; post+=q/sum(w);N+=1; top+=(q==max(w))/sum(a==max(w) for a in w)
    print('where, claim only' if which=='c' else 'where, uneasy only',f"{100*post/N:.1f}% top {100*top/N:.1f}%")
