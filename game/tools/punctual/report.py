"""Summarise the observer's TSV files. Run python report.py DATA_DIR."""
import csv
import math
import sys
from collections import Counter, defaultdict
from pathlib import Path
from statistics import median


def rows(path):
    with path.open(encoding="utf-8-sig", newline="") as f:
        yield from csv.DictReader(f, delimiter="\t")


def kind(r):
    goal, name, clip = r["next"], r["label"], r["clip"]
    if r["action"] == "ride":
        return "bus"
    if goal in ("board", "arrive", "shift"):
        return "return" if r["target"] == "home" else "commute"
    if goal == "idle":
        if name == "Home for a meal":
            return "food"
        if name == "Home to sleep":
            return "bed"
        if name == "Walk to the Green":
            return "green"
        if name.startswith("To "):
            return "event"
        return "shop" if r["target"] else "wander"
    if goal in ("visit", "talk"):
        return goal
    if r["verb"] == "sleep":
        return "bed"
    if r["verb"] == "eat" or clip == "cook":
        return "food"
    if clip in ("rinse", "bathe", "soak", "toilet"):
        return "wash"
    if clip in ("wash", "dry", "water", "tidy", "clean", "repair"):
        return "chores"
    if clip in ("watch", "listen", "dance", "read", "call", "admire", "strum", "games"):
        return "leisure"
    return clip or goal or r["action"]


days = Counter()
minutes = defaultdict(Counter)
trips = defaultdict(Counter)
hours = defaultdict(lambda: defaultdict(list))
pairs = defaultdict(Counter)
wait = defaultdict(Counter)
late = defaultdict(Counter)
targets = defaultdict(Counter)


def walks(records, role, groups):
    prior = None
    for r in records:
        if r["action"] not in ("go", "ride"):
            continue
        k = kind(r)
        duration = r["end"] - r["start"]
        # A shortfall can be a changed mind, moving partner, reroute or failure.
        short = r["left"] > 2 and r["after"] not in ("end", "use", "talk", "shift", "ride", "linger")
        # Count only the returning leg, never both legs of an out-and-back.
        reverse = (k != "bus" and prior is not None and prior["meters"] >= 15 and r["meters"] >= 15
                   and r["start"] - prior["end"] <= 60
                   and math.hypot(r["ex"] - prior["x"], r["ez"] - prior["z"]) <= 5)
        if reverse:
            pairs[role][kind(prior), k] += duration
        for group in groups:
            minutes[group][k] += duration
        targets[role][r["target"] or r["label"] or k] += duration
        trips[role, k].update(n=1, mins=duration, dist=r["meters"], moving=min(duration, r["moving"]),
                              short=int(short), lost=short * duration, back=int(reverse),
                              retrace=reverse * duration, nearer=int(r["saving"] >= 5),
                              saving=r["saving"] if r["saving"] >= 5 else 0)
        prior = r if k != "bus" else None


def shift(h, records, groups):
    day = int(h["day"])
    if not 2 <= day <= 14:
        return
    opening = day * 1440 + int(h["open"])
    close = day * 1440 + int(h["close"])
    begun = next((r["start"] for r in records if r["action"] == "shift"
                  and r["target"] == h["job"] and opening - 180 <= r["start"] < close), None)
    for g in groups:
        hours[g]["scheduled"].append(opening)
        hours[g]["plan"].append(int(h["open"]) - float(h["wake"]))
    if begun is None:
        return
    morning = [r for r in records if opening - 540 <= r["end"] and r["start"] < begun]
    arrival = next((r["start"] for r in morning if r["action"] == "linger" and r["target"] == h["job"]
                    and r["end"] == begun), begun)
    departure = arrival
    for r in reversed(morning):
        if r["start"] >= arrival:
            continue
        if r["target"] != h["job"] or r["action"] not in ("go", "ride"):
            break
        departure = r["start"]
    # Context for a late start, never proof of causality. Identify the
    # last activity before the journey rather than the final leg of a ride.
    if begun - opening > 15:
        before = next((r for r in reversed(morning) if r["end"] <= departure
                       and r["action"] != "idle"), None)
        late[h["role"]][kind(before) if before else "no prior activity"] += 1
    wake = next((r["end"] for r in reversed(morning) if r["verb"] == "sleep"
                 and r["end"] <= departure and r["end"] - r["start"] >= 90), None)
    for g in groups:
        m = hours[g]
        m["start"].append(begun - opening)
        m["leave"].append(departure - opening)
        m["journey"].append(arrival - departure)
        if wake is not None:
            m["wake"].append(opening - wake)
            m["before"].append(departure - wake)
    if wake is not None:
        for r in morning:
            if wake <= r["start"] < departure:
                wait[h["role"]][r["action"], kind(r)] += r["end"] - r["start"]


def report(folder, unseen):
    checks = []
    for path in sorted(folder.glob("*.tsv")):
        home = path.stem.split("-")[-1]
        if home == "week" or (int(path.stem.split("-")[0]) > 100) != unseen:
            continue
        checks.append(list(map(float, path.with_suffix(".check").read_text().split()[1:])))
        agents = defaultdict(list)
        for r in rows(path):
            for f in ("start", "end", "x", "z", "ex", "ez", "meters", "moving", "left", "saving"):
                r[f] = float(r[f])
            agents[r["who"]].append(r)
        groups = {}
        for who, records in agents.items():
            role = records[0]["role"]
            groups[who] = [role, role + "/" + who, role + "/" + home]
            for g in groups[who]:
                days[g] += sum(r["end"] - r["start"] for r in records) / 1440
            for r in records:
                if r["action"] == "use" and r["verb"] == "eat" and r["clip"] in ("eat", "dish"):
                    trips[role, "meal"]["count"] += 1
            walks(records, role, groups[who])
        for h in rows(path.with_suffix(".hours")):
            shift(h, agents[h["who"]], groups[h["who"]])

    if not checks:
        return
    print("cohort", "additional" if unseen else "known", "lives", len(checks), "zeros",
          sum(min(row[:3]) <= 0 for row in checks))
    print("min hunger energy hygiene (medians), mean shift days net uses wages conversations visits dates outdoor morning meals/day packed/day")
    print(*(round((median(c) if i < 3 else sum(c)/len(c)), 3) for i, c in enumerate(zip(*checks))))
    for role in ("player", "resident"):
        print(role, "eating actions/day", round(trips.pop((role, "meal"))["count"]/days[role], 2),
              "returns", sum(t["back"] for (who, k), t in trips.items() if who == role))
    kinds = sorted({k for c in minutes.values() for k in c if k != "bus"})
    print("Mean minutes/day per person (bus excluded from walk)")
    print("group days walk bus", *kinds)
    for g, c in sorted(minutes.items()):
        print(g, round(days[g]), round((c.total() - c["bus"]) / days[g], 1),
              round(c["bus"] / days[g], 1), *(round(c[k] / days[g], 1) for k in kinds))
    print("role kind legs/day min/leg metres/leg moving% shortN shortMin/day backN backMin/day nearerN shorterMetres/day")
    for (role, k), t in sorted(trips.items()):
        n, d = t["n"], days[role]
        print(role, k, round(n/d, 2), round(t["mins"]/n, 1), round(t["dist"]/n, 1),
              round(t["moving"]*100/max(.01, t["mins"]), 1), t["short"], round(t["lost"]/d, 2),
              t["back"], round(t["retrace"]/d, 2), t["nearer"], round(t["saving"]/d, 2))
    print("Days 2-14. Medians in minutes. Wake lead positive before opening. Departure and start negative before opening.")
    print("group due worked byOpen+1 byOpen+6 byOpen+15 plannedLead sleptN wakeLead beforeTrip depart trip start")
    for g, m in sorted(hours.items()):
        print(g, len(m["scheduled"]), len(m["start"]), sum(t <= 1 for t in m["start"]),
              sum(t <= 6 for t in m["start"]), sum(t <= 15 for t in m["start"]), median(m["plan"]), len(m["wake"]),
              *(round(median(m[k]), 1) if m[k] else "-" for k in ("wake", "before", "leave", "journey", "start")))
    for role in sorted(targets):
        print(role, "before a trip starting work over 15 min late", late[role].most_common())
        for label, counts, divisor in (("morning min/shift", wait[role], len(hours[role]["wake"])),
                                        ("returns min/day", pairs[role], days[role]),
                                        ("targets min/day", targets[role], days[role])):
            print(role, label, [(k, round(t / max(1, divisor), 2)) for k, t in counts.most_common(15)])


if __name__ == "__main__":
    report(Path(sys.argv[1]), False)
    for data in (days, minutes, trips, hours, pairs, wait, late, targets):
        data.clear()
    report(Path(sys.argv[1]), True)
