"""Bake original corrective shapes on Hearth's CC0 MakeHuman cage. Run with Python + NumPy."""
import json
from pathlib import Path
import struct

import numpy as np

game = Path(__file__).resolve().parents[1]
data = (game.parent / 'public/models/human.bin').read_bytes()
size, = struct.unpack_from('<I', data, 12)
header = json.loads(data[16:16 + size])


def chunk(name, dtype):
    start, n = header['chunks'][name]
    start += 16 + (size + 3) // 4 * 4
    return np.frombuffer(data[start:start + n], dtype)


def mark(name):
    start, count = header['landmarks'][name]
    return chunk('landmarks', '<u2')[start:start + count]


joints = dict(zip(header['joints'], chunk('jointBase', '<f4').reshape(-1, 3) * 1000))
origin = (joints['eyeL'] + joints['eyeR']) / 2
rest = chunk('positions', '<f4').reshape(-1, 3) * 1000 - origin
x, y, z = rest.T
a = abs(x)
side = np.sign(x)


def ease(lo, hi, t):
    f = np.clip((t - lo) / (hi - lo), 0, 1)
    return f * f * (3 - 2 * f)


def dab(u, v, w, h):
    return np.exp(-((a - u) / w)**2 - ((y - v) / h)**2)


# Millimetres, centred between the globes. Positive z toward the viewer.
face = ease(-92, -18, z) * ease(-136, -103, y) * ease(76, 42, y)
lip = dab(0, -67, 26, 15) * ease(0, 18, z)
corner = dab(24, -67, 12, 10)
apple = dab(37, -26, 22, 19)
nose = dab(0, -35, 16, 17)
tip = nose * ease(22, 40, z)
chin = dab(0, -98, 33, 21)
jaw = dab(52, -70, 35, 45)
brow = dab(31, 18, 28, 13)


def shape(width, height, depth):
    return np.column_stack((side * width, height, depth)) * face[:, None]


# Keep a padded plane from cheek to upper lip, not the ridge of a muzzle.
# The lower lip rolls under the upper; define the two peaks of the bow.
def adult(male):
    tuck = (7.4 - male * 3.4) * dab(0, -68, 31, 20) * ease(-6, 16, z)
    pad = dab(24, -49, 15, 24) * ease(-6, 10, z)
    bow = dab(6, -62, 4, 6) - .55 * dab(0, -62, 3, 6)
    width = (-5.7 + 2.2 * male) * jaw - .05 * a * chin + .19 * a * dab(0, -67, 36, 16)
    width -= .085 * a * nose + .018 * a * apple
    height = (10 - 2 * male) * ease(-8, -102, y) - 1.6 * tip
    height += 2.6 * dab(0, -107, 17, 14)
    height += .5 * corner + .35 * bow - .19 * (y + 67) * lip
    depth = 2.25 * apple + 1.3 * pad - tuck + .36 * bow - .65 * dab(0, -73, 16, 6)
    depth -= (1 + 4 * male) * tip + (2.4 - male) * dab(0, -14, 12, 18)
    depth -= 1.8 * chin + 1.9 * male * brow
    return shape(width, height, depth)


# Additional growth key. Shorten the entire lower face, not only the nose;
# reduce projection below the orbit and bring the forehead out over it.
child = shape(-.105 * a * lip - .035 * a * dab(61, -30, 35, 51) - .03 * a * nose,
              14 * ease(-7, -98, y) - 1.4 * corner + 1.8 * dab(0, -104, 20, 17),
              -1.8 * tip - 3 * chin - .5 * lip + 3 * dab(0, 39, 55, 28))

# Lift out and back at the modiolus. Leave the middle of the lip mobile
# for speech. A smile lifts the apple of the cheek into the lower lid.
smile = shape(3.1 * corner + .07 * a * lip + .9 * apple,
              6.6 * corner + 2.8 * apple + 1.6 * dab(32, -6, 14, 6) + 1.5 * lip,
              -2.9 * corner - .85 * lip + 2.7 * apple)

# Round the helix without pulling in the cranium. Relax along actual edges.
tri = chunk('remap', '<u2')[chunk('index', '<u2')].reshape(-1, 3)
edges = np.stack((tri, np.roll(tri, 1, axis=1)), axis=-1).reshape(-1, 2)
u, v = np.unique(np.vstack((edges, edges[:, ::-1])), axis=0).T
ear = ease(64, 75, a) * ease(-50, -72, z) * ease(-125, -95, z) * ease(36, 15, y) * ease(-55, -40, y)
smooth = rest.copy()
for _ in range(5):
    avg = np.stack([np.bincount(u, axis[v], minlength=len(x)) for axis in smooth.T], axis=1)
    avg /= np.maximum(1, np.bincount(u, minlength=len(x)))[:, None]
    smooth += .45 * ear[:, None] * (avg - smooth)
rim = smooth - rest
rim[:, 0] -= side * ear * 2

# Sparse rows: welded id, then four signed xyz triples at 10 microns.
keys = np.hstack((adult(0) + rim, adult(1) + rim, child, smile))
packed = np.rint(keys * 100).astype('<i2')
ids = np.flatnonzero(packed.any(axis=1))
rows = np.column_stack((ids, packed[ids])).astype('<i2')
path = game / 'src/People/Form/sculpt.bin'
path.write_bytes(struct.pack('<4sII', b'SCP1', len(x), len(ids)) + rows.tobytes())
print(f'{len(ids)} of {len(x)} welded points, {path.stat().st_size} bytes')
