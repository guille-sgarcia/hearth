import glob,re,collections
C=collections.Counter; D=collections.defaultdict
T=D(C); W=D(lambda:D(set)); case=D(list); Q=D(C)
for f in glob.glob('gh/trial-new-*/trial.txt'):
    for l in open(f):
        m=re.match(r'OUT LATE (\d+) (\w+) (\S+) \| ([^|]*)\|? ?(.*)',l)
        if not m: continue
        p=m[3].split('/'); k=(p[0],p[1],m[4].strip()[:90],m[5].strip()[:60]); T[k][m[2]]+=1; W[k][m[2]].add(p[2]); case[m[1]].append((m[2],p,m[4]))
        if p[0]=='seen' and p[1]=='chance' and re.match(r'-?\d+$',p[4]) and 'I saw <X>' in m[4] and 'about #' in m[4]: Q[int(p[4])//15][m[2]]+=1
print('cases',len(case))
for k,v in sorted(T.items(),key=lambda x:-sum(x[1].values())):
    if sum(v.values())>=10: print(f"{v['doer']:5}{v['innocent']:5}{v['nobody']:5}",{a:sorted(b) for a,b in W[k].items()} if k[0] in('print','trace','manner','quarrel') else '','|'.join(k))
sh=C()
for s,rows in case.items():
    ind=any('hand print' in r[2] for r in rows)
    for w,p,t in rows:
        if 'shoe print' in t: sh[(ind,w)]+=1
print('shoe prints (True: a hand print in the same case, so surely a house)',dict(sh))
print('quarters where only the culprit was seen',sum(v['doer'] for v in Q.values() if not v['innocent']),'of',sum(v['doer'] for v in Q.values()),'others',sum(v['innocent'] for v in Q.values()))
