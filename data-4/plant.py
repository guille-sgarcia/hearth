import glob,re,collections
C=collections.Counter; D=collections.defaultdict
for rule,sel in(('with the rule',lambda f:'off' not in f),('without it',lambda f:'off' in f)):
    R={}
    for f in glob.glob('gh/lane-REVIEW_PLANT-*/lane.txt'):
        if not sel(f.split('/')[1]): continue
        for l in open(f):
            m=re.match(r'OUT PLANT (\d+) (\w+) (\w+) (\w+) (\w+) (\S+) day (\S+) arrested (\S*) laid (\w+) found (\w+) doer (\S*) means (\S*) framed (\S+) state (\w+) why (.*) did (.*)',l)
            if m: R[(m[1],m[4],m[5])]=m.groups()
    seeds={k[0] for k in R}; 
    can={s for s in seeds if (s,'plant','town') in R and R[(s,'plant','town')][8]=='True'}
    print('==',rule,'cases',len(seeds),'with somebody to lay it on',len(can))
    for kind in('killing','attempt'):
      for how in('town','resident'):
        for what in('nothing','plant','all'):
            c=[R[(s,what,how)] for s in can if (s,what,how) in R and R[(s,what,how)][1]==kind]
            w=C(re.sub(r'[A-Z][a-z]+( [A-Z][a-z]+)?','X',x[14]) for x in c if x[5]!='right')
            print(f"  {kind} {how:9}{what:8} {len(c):3} convicted {sum(x[5]=='right' for x in c):3}  WRONG {sum(x[5]=='WRONG' for x in c)} framed arrested {sum('FRAMED' in x[7] for x in c)} trace found {sum(x[9]=='True' for x in c)} | {dict(w.most_common(5))}")
print('== the same cases, rule against no rule')
def rd(off):
    R={}
    for f in glob.glob('gh/lane-REVIEW_PLANT-*/lane.txt'):
        if ('off' in f.split('/')[1])!=off: continue
        for l in open(f):
            m=re.match(r'OUT PLANT (\d+) (\w+) (\w+) (\w+) (\w+) (\S+) day (\S+) arrested (\S*) laid (\w+) .*',l)
            if m: R[(m[1],m[4],m[5])]=(m[6],m[9],l.strip())
    return R
a,b=rd(False),rd(True); S={k[0] for k in b if b[k][1]=='True'}&{k[0] for k in a if a[k][1]=='True'}
print(len(S))
for what in('nothing','plant','all'):
    for how in('town','resident'): print(what,how,'rule',C(a[(s,what,how)][0] for s in S if (s,what,how) in a),'no rule',C(b[(s,what,how)][0] for s in S if (s,what,how) in b))
for k,v in a.items():
    if v[0]=='WRONG' : print(v[2][:420]); print('   no rule:',b.get(k,('not run','',''))[2][:300])
for k,v in b.items():
    if v[0]=='WRONG': print('NO RULE',v[2][:300])
