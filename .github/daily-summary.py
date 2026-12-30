import json, pathlib, collections
sets = collections.defaultdict(collections.Counter)
for path in pathlib.Path("data").glob("lane-*/*.json"):
    d=json.loads(path.read_text())
    seed,player,home=d["key"].split("-")[:3]
    c=sets[(path.parent.name.split("-")[1][:8], "review" if int(seed)<900 else "fresh")]
    def role(who): return "p." if who==player else "r."
    c["lives"]+=1
    for key,n in d["zero"].items():
        who,need=key.split()
        c[role(who)+need]+=n/60
    for who,n in d["meals"].items(): c[role(who)+"meals"]+=n
    for who,n in d["walk"].items(): c[role(who)+"walkH"]+=n[0]/60
    for r in d["work"]:
        if r["day"]>14: continue
        k=role(r["who"])
        c[k+"due"]+=1
        c[k+"on"]+=r["start"] is not None and r["start"]<=r["open"]+15
        c[k+"miss"]+=r["start"] is None
        c[k+"short"]+=r["end"] is not None and r["end"]<r["close"]-2
        c[k+"waitH"]+=r["wait"]/60
        if not r["start"] or k=="p." and r["start"]>r["open"]+15: print("LATE",d["key"],r)
    c.update(pay=d["pay"],visits=len(d["visits"]),dates=d["dates"],talks=len(d["talks"]),net=len(d["nets"]))
    for day,m,walking,still,ride,*_ in d["street"]:
        if 2<=day<=14 and (day-1)%7<5 and 420<=m<660:
            c["samples"]+=1
            c["moving"]+=walking
            c["foot"]+=walking+still
            c["empty"]+=not (walking+still+ride)
            c["emptyFoot"]+=not (walking+still)
    for day,m,out,event,*_ in d["talks"]:
        if out and not event and 2<=day<=14 and (day-1)%7<5 and 420<=m<660: c["streetTalks"]+=1
        if out and not event and 240<=m<660: c["morningTalks"]+=1
for key,c in sorted(sets.items()):
    for k in ("moving","foot","empty","emptyFoot"): c[k]/=c["samples"]
    c["streetTalks"]/=9*c["lives"]
    c["morningTalks"]/=14*c["lives"]
    print("RESULT",key,json.dumps({k:round(v,3) for k,v in sorted(c.items())}))
