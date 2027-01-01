import glob,re,collections
S=collections.defaultdict(lambda:collections.defaultdict(set)); days=collections.Counter(); N=collections.Counter()
for f in glob.glob('gh/secrets-*/secrets.txt'):
    for l in open(f):
        p=l.rstrip('\n').split('\t'); N[p[0]]+=1
        if p[0]=='OUT SAID' and len(p)>=7: S[(p[4],p[6])][p[2]].add((p[1],p[3]))
        elif p[0] not in('OUT SAID','OUT NOTE') : 
            if N[p[0]]<4: print(l[:250].rstrip())
print(N)
who=collections.defaultdict(set)
for k,v in S.items():
    for w,s in v.items(): who[w]|=s
print({w:len(s) for w,s in who.items()})
nd=len(who['DOER']); no=len(who['other'])
R=[]
for k,v in S.items():
    d=len(v['DOER']); o=len(v['other']); R.append((d/nd-o/no,d,o,k))
R.sort(reverse=True)
print('-- more of the culprit'); 
for r in R[:30]: print(f"{r[1]:4}/{nd} {r[2]:5}/{no}",r[3][0],'|',r[3][1][:150])
print('-- only of the culprit');
for r in sorted(R,key=lambda r:-r[1]):
    if r[2]==0 and r[1]>=3: print(r[1],r[3][0],'|',r[3][1][:170])
print('-- less of the culprit')
for r in R[-15:]: print(f"{r[1]:4}/{nd} {r[2]:5}/{no}",r[3][0],'|',r[3][1][:150])
print('-- Walking / crime words')
for k,v in S.items():
    if re.search(r'walking|conscience|uneasy|plan',k[1],re.I) and len(v['DOER'])+len(v['other'])>3: print(len(v['DOER']),len(v['other']),k[0],'|',k[1][:130])
