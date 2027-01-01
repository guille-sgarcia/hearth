import glob,re,collections
C=collections.Counter
case=collections.defaultdict(list)
for f in glob.glob('gh/trial-*/trial.txt'):
    for l in open(f):
        m=re.match(r'OUT LATE (\d+) (\w+) (\S+) \| ([^|]*)\|? ?(.*)',l)
        if m: case[m[1]].append((m[2],m[3].split('/'),m[4].strip(),m[5].strip()))
sh=C(); 
for s,rows in case.items():
    ind=any('hand print' in r[2] for r in rows)
    for r in rows:
        if 'shoe print' in r[2]: sh[('house (a hand print too)' if ind else 'no hand print',r[0])]+=1
print('shoe prints',dict(sh))
for name,test in(('old seeds',lambda s:int(s)<990000),('fresh',lambda s:int(s)>990000),('all',lambda s:True)):
    Q=collections.defaultdict(C)
    for s,rows in case.items():
        if not test(s): continue
        for w,p,t,r in rows:
            if p[0]=='seen' and p[1]=='chance' and re.match(r'-?\d+$',p[4]) and re.search('I saw <X>',t) and 'about #' in t and w!='nobody':
                q=int(p[4])//15; Q[q][w]+=1
    d=sum(v['doer'] for v in Q.values()); o=sum(v['innocent'] for v in Q.values())
    al=sum(v['doer'] for v in Q.values() if not v['innocent']); lo=sum(v['innocent'] for v in Q.values() if not v['doer'])
    far=sum(v['doer'] for q,v in Q.items() if q<-4 or q>=4); faro=sum(v['innocent'] for q,v in Q.items() if q<-4 or q>=4)
    print(name,'culprit',d,'others',o,'culprit in quarters with no other',al,'others in quarters with no culprit',lo,'| more than an hour off: ',far,faro)
    if name=='all':
        for q in sorted(Q): print(f"{q*15:6}..{q*15+14:4}  doer {Q[q]['doer']:4} others {Q[q]['innocent']:4}")
# best guess from the hour alone: pick in each case the named person by likelihood
