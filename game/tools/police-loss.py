"""Read the detailed xUnit output of PoliceMixedTests and emit one CSV row per matched case."""
import csv
import sys

columns = ('outcome', 'all_read', 'actual', 'hearing', 'officer_clear', 'shift_samples',
           'walking_samples', 'orders', 'found', 'ended_on_order', 'blocked_samples',
           'moved_samples', 'most_ordered', 'traces')


def audit(text):
    score, perfect, actual, hearing, cleared, notes, ended, blocked, moved, repeat, *wrong = text.split('|')
    outcome, worked, walking, orders, found = score.split(':')
    return [outcome, perfect, actual, hearing, cleared, worked, walking, orders,
            found, ended, blocked, moved, repeat, notes, *wrong]


rows = {}
for line in sys.stdin:
    if ' FILE ' not in line:
        continue
    seed, kind, place, way, minute, seen, *arms, elapsed = line.split(' FILE ')[1].split()
    assert int(seed) not in rows, seed
    rows[int(seed)] = [seed, kind, place, way, minute, seen, *(value for arm in arms for value in audit(arm))]
assert rows, 'Use --logger "console;verbosity=detailed"'
roles = ('careful', 'resident')
if len(arms) == 3:
    roles += ('hasty',)
    columns += ('wrong_charges',)
writer = csv.writer(sys.stdout, lineterminator='\n')
writer.writerow(['seed', 'kind', 'place', 'method', 'minute', 'seen',
                 *(role + '_' + col for role in roles for col in columns)])
writer.writerows(rows[key] for key in sorted(rows))
