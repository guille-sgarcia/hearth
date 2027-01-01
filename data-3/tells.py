import glob,re,collections
C=collections.Counter; D=collections.defaultdict
for kind in('TRACE','LATE'):
    T=D(C); H=D(C); cases=D(lambda:D(set)); n=0
    for f in glob.glob('gh/trial-*/trial.txt'):
        for l in open(f):
            m=re.match(r'OUT '+kind+r' (\d+) (\w+) (\S+) \| (.*)',l)
            if not m: continue
            n+=1; who=m[2]; p=m[3].split('/'); T[(p[0],p[1],p[2],p[3],p[5],m[4].strip()[:110])][who]+=1
            cases[m[4].strip()[:110]][who].add(m[1])
            if p[0]=='seen' and p[1]=='chance' and p[3]=='sight' and re.match(r'-?\d+$',p[4]):
                t=int(p[4]); b='a <-60' if t<-60 else 'b -60..-26' if t<-25 else 'c -25..-13' if t<-12 else 'd -12..-1' if t<0 else 'e 0' if t==0 else 'f 1..5' if t<6 else 'g 6..30' if t<=30 else 'h >30'; H[b][who]+=1
    print('=====',kind,n)
    for k,v in sorted(T.items(),key=lambda x:-sum(x[1].values())):
        if sum(v.values())>=8: print(f"{v['doer']:5}{v['innocent']:5}{v['nobody']:5}  {'/'.join(k[:5])} | {k[5]}")
    for b in sorted(H): print(b,dict(H[b]))
print('===== ASK')
A=D(C)
for f in glob.glob('gh/trial-*/trial.txt'):
    for l in open(f):
        m=re.match(r'OUT ASK (\d+) (\w+) (\w+) (\w+) \| (.*)',l)
        if m: A[(m[3],m[4],m[5].strip()[:100])][m[2]]+=1
tot=C()
for k,v in A.items(): tot.update(v)
print(tot)
for k,v in sorted(A.items(),key=lambda x:(x[0][0],-sum(x[1].values()))):
    if sum(v.values())>=4: print(f"{v['doer']:5}{v['innocent']:6}",k)
