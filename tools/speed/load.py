"""Aggregate external CPU use once a second without writing other projects' names or arguments."""
import os
from pathlib import Path
import sys
import time


def sample():
    counts = {}
    for f in Path('/proc').glob('[0-9]*/stat'):
        try:
            line = f.read_text()
            name = line[line.index('(')+1:line.rindex(')')]
            fields = line[line.rindex(')')+2:].split()
            if name in ('Hearth.x86_64', 'Xvfb-local'):
                continue
            build = False
            if name in ('dotnet', 'Godot', 'MSBuild', 'VBCSCompiler') or name.startswith(('Godot_v', 'Hearth.Core')):
                build = 'hearth' in os.readlink(f.parent / 'cwd').lower()
            counts[(f.parent.name, fields[19])] = (int(fields[11]) + int(fields[12]), build)
        except (OSError, ValueError, IndexError):
            pass
    return counts


before = sample()
start = time.monotonic()
print('epoch,external_cores,swarm_build_cores', flush=True)
while os.getppid() == int(sys.argv[1]):
    time.sleep(1)
    after = sample()
    now = time.monotonic()
    total = build = 0
    for key, (ticks, is_build) in after.items():
        delta = ticks - before.get(key, (ticks, False))[0]
        total += delta
        if is_build:
            build += delta
    unit = os.sysconf('SC_CLK_TCK') * (now - start)
    print(f'{time.time():.3f},{total/unit:.3f},{build/unit:.3f}', flush=True)
    before, start = after, now
