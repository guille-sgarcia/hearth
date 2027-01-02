"""The bathrooms of the seven houses: the arched mirror.

Run from repo root: python3 -B art/fittings/bathroom.py
"""
from math import sin, cos, pi, tau
from furn import FurnPiece, write_contract, BRASS, BRASS_DARK, BRASS_HI, WHITE

SOURCE = 'art/fittings/bathroom.py'
PORCELAIN = 'f1ece1'


def mirror():
    """0.58 x 0.92 m, to hang on a wall at its back: silvered glass, which shows the room, in a brass moulding."""
    p = FurnPiece('arched_mirror')
    brass = p.material('Brass', .29, .68, base_color=BRASS_HI)
    glass = p.material('MirrorSilver', .035, 1, base_color='e4ebea')
    p.part(glass, 'none')
    def arch(inset, n=18):
        r, y = .290 - inset, .630
        return [(-r, inset), (-r, .32)] + [(-r * cos(pi * k / n), y + r * sin(pi * k / n)) for k in range(n + 1)] + [(r, .32), (r, inset)]
    def ring(path, z, r, tone, count):
        p.tube(brass, tone, [(x, y, z) for x, y in path + path[:1]], r, count)
    ring(arch(.018), .017, .017, BRASS_HI, 10)
    ring(arch(.040), .016, .010, BRASS, 8)
    ring(arch(.054), .0165, .0055, BRASS_HI, 6)
    half = arch(.050)
    left = half[:len(half) // 2 + 1]
    # (Its bevelled border leans outwards by a few degrees, and catches the light apart from the rest.)
    inner = arch(.072)[:len(left)]
    p.grid(glass, WHITE, [[((s * abs(x) if abs(x) > 1e-6 else 0, y, .0155), (0, 0, 1), (x, y), 1) for s in (-1, 1)] for x, y in inner])
    for s in (-1, 1):
        lean = []
        for (x0, y0), (x1, y1) in zip(left, inner):
            dx, dy = x0 - x1, y0 - y1
            size = (dx * dx + dy * dy) ** .5
            n = (-s * .10 * dx / size * -1, .10 * dy / size, .995)
            lean.append([((-s * x0, y0, .0130), n, (x0, y0), 1), ((-s * x1, y1, .0155), n, (x1, y1), 1)])
        p.grid(glass, WHITE, lean, s > 0)
    (x0, y0), (x1, y1) = left[0], inner[0]
    p.grid(glass, WHITE, [[((x0, y0, .0130), (0, -.10, .995), (0, 0), 1), ((-x0, y0, .0130), (0, -.10, .995), (1, 0), 1)],
                          [((x1, y1, .0155), (0, -.10, .995), (0, .1), 1), ((-x1, y1, .0155), (0, -.10, .995), (1, .1), 1)]])
    p.box(brass, BRASS_DARK, 0, .330, .004, .520, .580, .006)
    path = 'public/models/props/bathroom/arched-mirror.glb'
    p.save(path, dict(hearth_id='arched-mirror', hearth_label='Arched mirror', hearth_kind='bathroom', hearth_mount='wall'), model_class='accessory', lead=brass)
    write_contract(path, SOURCE, 'accessory', 'bathroom/arched-mirror', contacts={'wall': [0, .46, 0]})


if __name__ == '__main__':
    mirror()
