"""Median of the last four one-second GPU profile windows before each still."""
from pathlib import Path
import re
import statistics
import sys


def profiles(log):
    windows = []
    for line in log.splitlines():
        if line.startswith('GPU PROFILE (total '):
            windows.append({'total': float(line.split()[3].split('ms')[0])})
        elif windows and (match := re.fullmatch(r'\s*-(.+): ([0-9.]+)ms\s*', line)):
            key, value = match.groups()
            windows[-1][key] = windows[-1].get(key, 0) + float(value)
        elif line.startswith('Bench: stop '):
            if len(windows) < 5:
                raise ValueError('Not enough settled GPU profile windows')
            yield line.split()[2], windows[-4:]
            windows = []


def table(path):
    data = dict(profiles(path.read_text()))
    keys = {key for windows in data.values() for row in windows for key in row}
    costs = {key: [statistics.median(row.get(key, 0) for row in windows)
                   for windows in data.values()] for key in keys}
    print(path.name, *data.keys())
    for key in sorted(keys, key=lambda k: -sum(costs[k])):
        if max(costs[key]) >= .05:
            print(key, *(f'{n:.2f}' for n in costs[key]))


if __name__ == '__main__':
    for arg in sys.argv[1:]:
        table(Path(arg))
