#!/usr/bin/env python3
"""The tables of game/tools/crime-trial.sh. crime-trial.py FOLDER [ANOTHER FOLDER ...], each a run; put side by side by block of seeds."""
import collections
import glob
import re
import sys

PLAYERS = ("patient", "critic", "resident", "town")


def read(folder):
    just, opened, told = {}, {}, collections.Counter()
    for name in glob.glob(folder + "/*"):
        for line in open(name, errors="replace"):
            if m := re.search(r"OUT JUST (\d+) (killing|attempt) .*? (patient|critic|resident|town) (\S+) arrests (\d+)/(\d+) ", line):
                just[int(m[1]), m[3]] = (m[2], m[4], int(m[5]), int(m[6]))
            elif m := re.search(r"OPEN (\d+) (resident|town) (.*)", line):
                opened[int(m[1]), m[2]] = dict(part.split("=", 1) for part in m[3].split() if "=" in part)
            elif m := re.search(r"OUT ASK \d+ (doer|innocent) (saw|heard) \w+ \| (.*)", line):
                told[m[2], m[1], m[3].startswith("tells something")] += 1
    return just, opened, told


def share(part, whole):
    return f"{part}/{whole} {100 * part / max(1, whole):.0f}%"


for folder in sys.argv[1:]:
    just, opened, told = read(folder)
    print(f"== {folder}")
    for block in sorted({seed // 1000 for seed, _ in just} | {seed // 1000 for seed, _ in opened}):
        print(f"seeds {block}xxx, solved in 7 days (patient: 10)")
        for who in PLAYERS:
            rows = [row for (seed, by), row in just.items() if by == who and seed // 1000 == block]
            kind = lambda k: [row for row in rows if row[0] == k]
            right = lambda k: share(sum(row[1] == "right" for row in kind(k)), len(kind(k)))
            print(f"  {who:9} killings {right('killing'):>12}  attempts {right('attempt'):>12}  innocent: arrested {sum(r[2] for r in rows)}, CONVICTED {sum('WRONG' in r[1] for r in rows)}")
        for who in ("resident", "town"):
            rows = [row for (seed, by), row in opened.items() if by == who and seed // 1000 == block]
            by = lambda day: share(sum(0 <= float(row["solved"]) <= day for row in rows), len(rows))
            print(f"  {who:9} killings by day " + "  ".join(f"{day}: {by(day)}" for day in (7, 10, 14, 21)) + f"  CONVICTED {sum(row['right'] == 'False' for row in rows)}")
    for topic in ("saw", "heard"):
        print(f"  tells what they {topic}: " + ", ".join(f"{who} {share(told[topic, who, True], told[topic, who, True] + told[topic, who, False])}" for who in ("doer", "innocent")))
