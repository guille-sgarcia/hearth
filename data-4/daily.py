import re,glob,collections
C=collections.Counter; tot=C(); mis=C(); where=C(); days=collections.defaultdict(set); all_days=set(); hours=C(); ex=[]
for f in glob.glob('part/lane-REVIEW_DAILY*/lane.txt'):
    for l in open(f):
        m=re.match(r'OUT DAILY (\d+) (\d+) (\S+) mate (\S+) (\S+) at (\S+) job (\S+) me (\S+)',l)
        if not m: continue
        s,d,h,who,miss,at,job,me=m.groups(); tot[at]+=1; all_days.add((s,d,who))
        if miss!='-': mis[at]+=1; days[(s,d,who)].add(h); hours[h[:2]]+=1; ex.append((s,d,h,who,miss,at,job))
n=sum(tot.values()); k=sum(mis.values())
print('moments',n,'with the line',k,f'{100*k/n:.0f}%'); print('where they are then',dict(mis),'of',dict(tot))
print('days (per housemate) with the line at some time',len(days),'of',len(all_days)); print(sorted(hours.items()))
for e in ex[:14]: print(e)
