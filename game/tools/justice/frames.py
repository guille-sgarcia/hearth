"""Make one play script for the household and case sheets. From the repository root:

export HEARTH_JUSTICE_SHEETS=$(mktemp -d)
dotnet run --project game/tools/justice/Justice.csproj -p:Game=/path/to/integrated/game -- "$HEARTH_JUSTICE_SHEETS/hearth-justice-views.json"
python3 game/tools/justice/frames.py "$HEARTH_JUSTICE_SHEETS"
"$GODOT" --path game --resolution 1280x720 -- --new --hour=12 --max-people=9 --passers=off --script="$HEARTH_JUSTICE_SHEETS/glass-review.txt"

The game needs a Debug build. F8 is only bound with the sample folder set.
"""
from pathlib import Path
import json
import sys

folder = Path(sys.argv[1])
game = Path(__file__).resolve().parents[2]
data = json.loads((folder / 'hearth-justice-views.json').read_text())
order = [key for key in data if key != 'empty']
order.append('options')
base = (game / 'scripts/glass-stories.txt').read_text().splitlines()
frames = []
for line in base:
    if line == 'first wait 1':
        continue
    frames.append(line.removeprefix('first '))
    if line == 'shot noon-family.png':
        frames.extend(['expect text You', 'expect text Soren', 'expect text Jonah'])
    if line == 'shot night-family.png':
        frames.append('expect text Jonah is feeding Otto')

def samples(light):
    result = ['hover empty', 'wait 16']
    for key in order:
        result.extend(['key F8', 'expect open Justice', 'wait 18', f'shot {light}-case-{key}.png'])
    result.extend(['key Escape', 'expect not open Justice'])
    return result

# The game ends the household fixture paused at noon with large text. Use the existing
# lighting and size transitions so the same world and portraits stay behind the glass.
at = frames.index('given hour 22')
frames[at:at] = ['key Space', 'expect held'] + samples('noon') + ['key Space', 'expect not held']
# Start the feed before the evening pause. Let Care and the mood system tick first.
at = frames.index('given need mira fun 76') + 1
frames[at:at] = ['given still mira', 'given hungry otto', 'given feeding jonah']
at = frames.index('given hour 12')
frames[at:at] = samples('night')
frames.extend(samples('large'))
(folder / 'glass-review.txt').write_text('\n'.join(frames) + '\n')
print(f'{len(frames)} steps, {len(order)} sample views')
