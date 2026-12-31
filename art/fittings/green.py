"""Things that stand on Cinder Green and in the front gardens. Metres, front along +Z.

python3 -B art/fittings/green.py [NAME ...]
"""
import random
import sys
from math import sin, cos, pi, tau, exp
from furn import FurnPiece, write_contract, _safe_unit, _sub
from kit import cross

TIMBER, TIMBER_DARK, TIMBER_PALE = '95653f', '6c4a30', 'b1855a'
CANVAS, IRON = 'f1e8d3', '3b4143'


def mix(a, b, t):
    return ''.join(f'{round(int(a[i:i+2], 16) * (1 - t) + int(b[i:i+2], 16) * t):02x}' for i in (0, 2, 4))


class GreenPiece(FurnPiece):
    """Boards, hung cloth and produce at a street thing's budget."""

    def __init__(self, name, seed):
        super().__init__(name)
        self.rng = random.Random(seed)

    def tidy(self):
        """Drop faces without area (the poles of round things), turn each face to the side its normals look to, and
        share the corners that are the same."""
        for group in self.groups.values():
            for m, (vertices, indices) in group.items():
                kept, place, ids = [], {}, []
                for k in range(0, len(indices), 3):
                    tri = indices[k:k + 3]
                    a, b, c = (vertices[i][0] for i in tri)
                    face = cross(_sub(b, a), _sub(c, a))
                    if sum(v * v for v in face) < 1e-16:
                        continue
                    if sum(f * sum(vertices[i][1][k] for i in tri) for k, f in enumerate(face)) < 0:
                        tri = tri[::-1]
                    for i in tri:
                        key = tuple(tuple(round(v, 5) for v in part) for part in vertices[i])
                        if key not in place:
                            place[key] = len(kept)
                            kept.append(vertices[i])
                        ids.append(place[key])
                group[m] = (kept, ids)

    def wood(self, name='Timber', roughness=.62, base='d2aa7a'):
        # (The engine's importer drops the corner colours of a mesh's first surface: there the base colour is all there is.)
        return self.material(name, roughness, relief='oak', diffuse='grain', base_color=base)

    def first(self, m):
        """Make this material the mesh's first surface: one whose base colour says it all (see wood)."""
        for name, group in self.groups.items():
            if m in group:
                self.groups[name] = {m: group.pop(m), **group}

    def board(self, m, color, a, b, w, h, c=.006, up=(0, 1, 0), vary=.10, worn=.0, shade=None):
        """A sawn board from a to b, w across and h thick, its long edges eased: 28 triangles.

        The faces keep flat normals and the eased edges turn between them, so a small chamfer catches light like a
        round one. Grain runs along the board; every board has its own piece of the tile and its own tone.
        """
        along = _safe_unit(_sub(b, a))
        if abs(sum(p * q for p, q in zip(along, up))) > .98:
            up = (0, 0, 1)
        side = _safe_unit(cross(up, along))
        top = cross(along, side)
        c = min(c, w * .45, h * .45)
        x, y = w / 2, h / 2
        tone = 1 - self.rng.random() * vary
        off = self.rng.random(), self.rng.random()
        long = sum((q - p) ** 2 for p, q in zip(a, b)) ** .5
        faces = [(1, 0), (0, 1), (-1, 0), (0, -1)]
        corners = [[(x, -y + c), (x, y - c)], [(x - c, y), (-x + c, y)],
                   [(-x, y - c), (-x, -y + c)], [(-x + c, -y), (x - c, -y)]]

        def at(end, s, t):
            return tuple(o + s * p + t * q for o, p, q in zip(end, side, top))

        def turn(n):
            return tuple(n[0] * p + n[1] * q for p, q in zip(side, top))

        def strip(p, q, np, nq, light, slide):
            rows = []
            for end, u in ((a, 0), (b, long)):
                row = []
                for (s, t), n, v in ((p, np, 0), (q, nq, ((p[0] - q[0]) ** 2 + (p[1] - q[1]) ** 2) ** .5)):
                    pos = at(end, s, t)
                    row.append((pos, turn(n), (u * 2 + off[0], (v + slide) * 2 + off[1]),
                                tone * light * (shade(pos) if shade else 1)))
                rows.append(row)
            self.grid(m, color, rows, reverse=True)

        for k in range(4):
            n, after = faces[k], faces[(k + 1) % 4]
            strip(*corners[k], n, n, (1, 1, .97, .84)[k], k * .13)
            # The eased edge is a little paler: hands and weather polish it.
            strip(corners[k][1], corners[(k + 1) % 4][0], n, after, 1.0 + worn, k * .13 + .1)
        ring = [p for pair in corners for p in pair]
        for end, n, back in ((a, tuple(-v for v in along), False), (b, along, True)):
            centre = (tuple(end), n, (off[0], off[1]), tone * .72 * (shade(end) if shade else 1))
            edge = [(at(end, *p), n, (p[0] * 2, p[1] * 2), tone * .72 * (shade(at(end, *p)) if shade else 1))
                    for p in ring + ring[:1]]
            # Two rows make a fan without a degenerate half.
            self.fan(m, color, centre, edge, back)

    def fan(self, m, color, centre, edge, back=False):
        """A flat cap: one corner in the middle and the ring round it."""
        self.grid(m, color, [[centre]])
        vertices, indices = self.group[m]
        middle = len(vertices) - 1
        self.grid(m, color, [edge])
        first = middle + 1
        for i in range(len(edge) - 1):
            tri = (middle, first + i, first + i + 1)
            indices.extend(tri if back else tri[::-1])

    def cloth(self, m, color, at, nu, nv, thick=.004, shade=None, lining=.82, hem=()):
        """A sheet at(u, v), u and v from 0 to 1, with a face, a lining and turned hems where named (u0 u1 v0 v1)."""
        def point(u, v):
            e = .004
            du = _sub(at(min(1, u + e), v), at(max(0, u - e), v))
            dv = _sub(at(u, min(1, v + e)), at(u, max(0, v - e)))
            return at(u, v), _safe_unit(cross(dv, du))

        def row(us, vs, side):
            out = []
            for u, v in zip(us, vs):
                p, n = point(u, v)
                out.append((tuple(a + side * thick / 2 * b for a, b in zip(p, n)), tuple(side * b for b in n),
                            (p[0] * 2, (p[1] + p[2]) * 2), (shade(u, v) if shade else 1) * (1 if side > 0 else lining)))
            return out

        for side in (1, -1):
            self.grid(m, color, [row([i / nu for i in range(nu + 1)], [j / nv] * (nu + 1), side) for j in range(nv + 1)],
                      reverse=side > 0)
        for name in hem:
            n = nu if name[0] == 'v' else nv
            ts = [i / n for i in range(n + 1)]
            fixed = [float(name[1])] * (n + 1)
            us, vs = (ts, fixed) if name[0] == 'v' else (fixed, ts)
            inward = .01 if name[1] == '0' else -.01
            out = [_safe_unit(_sub(at(u, v), at(u + inward, v) if name[0] == 'u' else at(u, v + inward))) for u, v in zip(us, vs)]
            self.grid(m, color, [[(q, o, uv, s) for (q, _, uv, s), o in zip(row(us, vs, side), out)] for side in (1, -1)])

    def fruit(self, m, color, x, y, z, r, tall=.92, dimple=.16, lean=(0, 0), count=8, rings=5, blush=None):
        """A round fruit with its stalk hollow; darker below, where the next one lies against it."""
        rows = []
        for j in range(rings + 1):
            a = pi * j / rings
            row = []
            for i in range(count + 1):
                t = tau * i / count
                n = (sin(a) * cos(t), -cos(a), sin(a) * sin(t))
                h = -cos(a) * r * tall - (dimple * r * exp(-((pi - a) / .55) ** 2))
                p = [sin(a) * cos(t) * r, h, sin(a) * sin(t) * r]
                p = [p[0] + lean[0] * h, p[1], p[2] + lean[1] * h]
                row.append(((x + p[0], y + p[1], z + p[2]), n, (i / count, j / rings), .52 + .48 * (j / rings) ** .7))
            rows.append(row)
        self.grid(m, color, rows)

    def leafy(self, m, color, x, y, z, r, seed):
        """A cut head of greens: a heart, and a collar of round leaves whose lips curl over."""
        # The heart: leaves folded over each other, each edge a paler line winding up to the middle.
        heart = []
        for j, (reach, height) in enumerate(((.78, .02), (.80, .40), (.55, .76), (.12, .80))):
            row = []
            for i in range(9):
                t = tau * i / 8 + seed + j * .45
                fold = 1 if i % 2 else -1
                q = r * reach * (1 + .10 * fold)
                row.append(((x + q * cos(t), y + r * (height + .05 * fold), z + q * sin(t)),
                            _safe_unit((cos(t + .25 * fold) * (1 - j * .25), .35 + j * .4, sin(t + .25 * fold) * (1 - j * .25))),
                            (i / 8, j / 3), (.56, .80, .96, .84)[j] + .12 * fold))
            heart.append(row)
        self.grid(m, mix(color, 'dfeaa6', .30), heart)
        n, bands = 16, 2

        def at(t, j):
            # Four leaves side by side, each a soft wave that grows toward its lip and turns down over the edge.
            reach, height = ((.66, -.10), (1.12, .30), (1.20, .16))[j]
            leaf = cos(4 * (t - seed)) * j / bands
            ruffle = cos(8 * (t - seed)) * (j == 1)
            far = r * reach * (1 + .08 * leaf)
            return x + far * cos(t), y + r * (height + .11 * leaf + .06 * ruffle), z + far * sin(t)

        rows = []
        for j in range(bands + 1):
            row = []
            for i in range(n + 1):
                t = tau * i / n + seed
                round_ = _sub(at(t + .1, j), at(t - .1, j))
                out = _sub(at(t, min(bands, j + 1)), at(t, max(0, j - 1)))
                row.append((at(t, j), _safe_unit(cross(round_, out)), (i / n, j / bands), (.52, .98, 1.04)[j] + .05 * cos(4 * (t - seed)) * j / bands))
            rows.append(row)
        if rows[1][0][1][1] < 0:
            rows = [[(q, tuple(-c for c in v), uv, l) for q, v, uv, l in row] for row in rows]
        self.grid(m, color, rows, reverse=True)
        # The lip's underside, seen over the crate's rim.
        self.grid(m, mix(color, '20361a', .3), [[(q, tuple(-c for c in v), uv, l * .8) for q, v, uv, l in row] for row in rows[1:]])

    def root(self, m, color, a, b, r, count=6):
        """A carrot or parsnip from its crown a to its tip b."""
        axis = _safe_unit(_sub(b, a))
        u = _safe_unit(cross((0, 1, 0), axis), (1, 0, 0))
        v = cross(axis, u)
        rows = []
        for t, f in ((0, .30), (.05, .92), (.45, .72), (1, .06)):
            c = [p + (q - p) * t for p, q in zip(a, b)]
            row = []
            for i in range(count + 1):
                g = tau * i / count
                n = [p * cos(g) + q * sin(g) for p, q in zip(u, v)]
                row.append((tuple(p + r * f * q for p, q in zip(c, n)), tuple(n), (i / count, t), .72 + .28 * max(0, n[1])))
            rows.append(row)
        self.grid(m, color, rows)

    def leaf(self, m, color, a, b, w):
        """One leaf from its stalk a to its tip b, folded a little along the rib, seen from both sides."""
        along = _safe_unit(_sub(b, a))
        side = _safe_unit(cross(along, (0, .3, 1)), (1, 0, 0))
        face = _safe_unit(cross(side, along))
        mid = [p + (q - p) * .45 for p, q in zip(a, b)]
        wing = [tuple(c + s * w / 2 * u + .12 * w * f for c, u, f in zip(mid, side, face)) for s in (-1, 1)]
        for sign in (1, -1):
            n = tuple(sign * v for v in face)
            for v in wing:
                self.grid(m, color, [[(a, n, (0, 0), .8), (v, n, (0, 1), 1)], [(b, n, (1, 0), 1.05), (b, n, (1, 0), 1.05)]])

    def bolt(self, m, x, y, z, facing=1, r=.011):
        """A domed coach bolt on a face that looks along z."""
        rows = []
        for rad, d, nz in ((r, 0, .2), (r * .8, .006, .75)):
            rows.append([((x + rad * cos(facing * i * tau / 6), y + rad * sin(facing * i * tau / 6), z + facing * d),
                          _safe_unit((cos(facing * i * tau / 6), sin(facing * i * tau / 6), facing * nz * 2)), (i / 6, d), 1)
                         for i in range(7)])
        self.grid(m, IRON, rows)
        self.fan(m, IRON, ((x, y, z + facing * .008), (0, 0, facing), (0, 0), 1), rows[1], True)


def crate(p, wood, x, y, z, w, h, d, tone=TIMBER_PALE, tilt=0., slats=2):
    """A slatted field crate, open at the top; tilt lowers its front. Returns the placing of a point inside it."""
    def put(a, b, c):
        return x + a, y + b * cos(tilt) - c * sin(tilt), z + b * sin(tilt) + c * cos(tilt)

    up = (0, cos(tilt), sin(tilt))
    ahead = (0, -sin(tilt), cos(tilt))
    t, gap = .010, .012
    tall = (h - gap * (slats - 1)) / slats
    dark = lambda v: .93
    for s in range(slats):
        mid = s * (tall + gap) + tall / 2
        for side in (-1, 1):
            p.board(wood, tone, put(-w / 2, mid, side * (d / 2 - t / 2)), put(w / 2, mid, side * (d / 2 - t / 2)), t, tall, .003, up, .16, .06)
            p.board(wood, tone, put(side * (w / 2 - t / 2), mid, -d / 2 + t), put(side * (w / 2 - t / 2), mid, d / 2 - t), t, tall, .003, up, .16, .06)
    for a in (-1, 1):
        for b in (-1, 1):
            # Corner posts stand a finger above the slats, so that crates stack.
            at = a * (w / 2 - t - .011), b * (d / 2 - t - .011)
            p.board(wood, mix(tone, TIMBER_DARK, .25), put(at[0], .002, at[1]), put(at[0], h + .014, at[1]), .022, .022, .004, ahead, .1)
    p.board(wood, mix(tone, TIMBER_DARK, .55), put(-w / 2 + t, .008, 0), put(w / 2 - t, .008, 0), d - t * 2, .010, .002, up, .1, 0, dark)
    return put


# What lies in the three crates of each stall, left to right.
STALLS = {
    'market-stall': ('b9472f', 5, ('tomato', 'lettuce', 'carrot')),
    'market-stall-orchard': ('33715a', 11, ('apple', 'pear', 'plum')),
    'market-stall-garden': ('c48f33', 23, ('squash', 'beet', 'apple')),
}


def fill(p, m, kind, put, w, h, d):
    rng = p.rng
    round_ones = {
        'tomato': (.047, .84, .20, ('c23a26', 'd04a2c', 'b8331f')), 'apple': (.047, .92, .24, ('b8372c', 'c9553a', 'cf9a45')),
        'pear': (.044, 1.28, .05, ('b9b04a', 'c9b956', 'a7a144')), 'plum': (.043, 1.06, .12, ('5b2f4f', '6c3a5c', '4a2743')),
        'squash': (.060, .66, .34, ('d98a2e', 'cf7424', 'e0a042')), 'beet': (.048, .95, .02, ('7a2745', '8b2f50', '6a203a')),
    }
    # A cloth lines the crate, so that no gap shows its floor.
    lined = {'lettuce': '4f6b34', 'carrot': '6b5a3a'}.get(kind, '6d5334')
    rows = [[(put(u * (w - .012), h - .046 + .012 * (1 - 4 * u * u) * (1 - 4 * v * v), v * (d - .012)), (0, 1, .05), (u, v), .62 + .2 * (1 - 4 * u * u))
             for u in (-.5, -.25, 0, .25, .5)] for v in (-.5, 0, .5)]
    p.grid(m, lined, rows)
    if kind in round_ones:
        r, tall, dimple, tones = round_ones[kind]
        cols = round((w - .02) / (r * 2.0))
        rows = round((d - .02) / (r * 1.85))
        for j in range(rows):
            for i in range(cols):
                # Rows lie in each other's gaps and heap toward the middle.
                u = (i + .5 + (.20 if j % 2 else -.20)) / cols - .5
                v = (j + .5) / rows - .5
                heap = .030 * (1 - 3.2 * u * u) * (1 - 2.4 * v * v)
                at = put(u * (w - .03), h - r * .55 + heap + rng.uniform(-.004, .004), v * (d - .03))
                size = r * rng.uniform(.93, 1.05)
                p.fruit(m, rng.choice(tones), *at, size, tall, dimple, (rng.uniform(-.25, .25), rng.uniform(-.25, .25)),
                        count=7, rings=4)
                if kind in ('tomato', 'apple', 'pear', 'squash') and (i + 2 * j) % 3 == 0:
                    top = (at[0], at[1] + size * tall * .82, at[2])
                    p.root(m, '55703a' if kind == 'tomato' else '6a4a2c', top, (top[0] + .007, top[1] + .020, top[2] - .005), .0035, 4)
    elif kind == 'lettuce':
        for i in range(3):
            for j in range(2):
                p.leafy(m, rng.choice(('7fa646', '6b9a3f', '94b356')), *put((i - 1) * .130 + (j - .5) * .03, h - .012, (j - .5) * .150),
                        .078 * rng.uniform(.95, 1.07), rng.random() * tau)
    elif kind == 'carrot':
        # Pulled by the handful and laid down anyhow: no two point the same way or are as long.
        for i in range(9):
            x = (i - 4) * .040 + rng.uniform(-.012, .012)
            lift = (.002, .013, .007)[i % 3] + rng.uniform(-.002, .004)
            turn, long, back = rng.uniform(-.34, .34), rng.uniform(.125, .195), -.050 + rng.uniform(-.018, .026)
            x -= sin(turn) * .05
            def along(d, up, side=0):
                return put(x + sin(turn) * d + side * cos(turn), up, back + cos(turn) * d - side * sin(turn))
            p.root(m, rng.choice(('d8712b', 'e07f35', 'c9641f')), along(0, h + .004 + lift),
                   along(long, h - .006 + lift + rng.uniform(-.004, .006)), .0175 * rng.uniform(.80, 1.16))
            for s in (-1, 1) if i == 4 else (-1, 0, 1):
                p.root(m, rng.choice(('5f8f3a', '4f7d31')), along(.001, h + .008 + lift),
                       along(-rng.uniform(.065, .100), h + .024 + .014 * (s == 0) + rng.uniform(-.004, .010), s * .026 + rng.uniform(-.008, .008)), .008, 4)


def stand(name, stripe, seed):
    """The frame every stall shares. Counter 1.8 x 0.7 at 0.9 m, posts at +-0.86: the room it takes on the Green (MarketStalls.cs)."""
    p = GreenPiece(name, seed)
    wood = p.wood()
    canvas = p.material('Canvas', .88, relief='linen')
    iron = p.material('Iron', .44, .55)
    goods_mat = p.material('Produce', .46)
    board, rng = p.board, p.rng
    foot = lambda v: .70 + .30 * min(1, v[1] / .35)

    # The frame: shod posts, rails let into them, knee braces and bolts.
    front, back = .46, -.30
    high = {front: 2.045, back: 2.225}
    for x in (-.86, .86):
        for z in (front, back):
            board(wood, TIMBER, (x, .035, z), (x, high[z], z), .062, .062, .009, (0, 0, 1), .08, .10, foot)
            board(iron, IRON, (x, 0, z), (x, .075, z), .078, .078, .012, (0, 0, 1), 0, .2)
        # A rafter over each pair of posts, running past them to carry the awning's edge.
        board(wood, TIMBER_DARK, (x, 2.315, back - .13), (x, 2.069, front + .16), .040, .055, .007, (0, 1, 0), .08, .08)
        board(wood, TIMBER_DARK, (x, .80, back + .031), (x, .80, front - .031), .030, .075, .005, (0, 1, 0))
        board(wood, TIMBER_DARK, (x, .20, back + .031), (x, .20, front - .031), .030, .055, .005, (0, 1, 0), .1, 0, foot)
        s = 1 if x > 0 else -1
        board(wood, TIMBER, (x - s * .012, 1.70, front), (x - s * .30, 1.955, front), .030, .040, .006, (0, 0, 1), .1, .08)
        board(wood, TIMBER, (x - s * .012, 1.86, back), (x - s * .30, 2.125, back), .030, .040, .006, (0, 0, 1), .1, .08)
        for y in (1.995, .80):
            p.bolt(iron, x, y, front + .031)
        for y in (2.17, .80, .20):
            p.bolt(iron, x, y, back - .031, -1)
    for z, y in ((front, 1.99), (back, 2.17)):
        board(wood, TIMBER, (-.83, y, z), (.83, y, z), .036, .066, .007, (0, 1, 0), .08, .08)
    board(wood, TIMBER_DARK, (0, 2.315, back - .13), (0, 2.069, front + .16), .030, .045, .006, (0, 1, 0))
    for z in (front - .012, back + .004):
        board(wood, TIMBER_DARK, (-.83, .815, z), (.83, .815, z), .028, .085, .005, (0, 1, 0))

    # The counter: four boards with open joints and a rounded nosing where people lean.
    for i in range(4):
        z = -.114 + i * .1615
        board(wood, mix(TIMBER, TIMBER_PALE, .35 + .2 * (i % 2)), (-.90, .884, z), (.90, .884, z), .156, .032, .007, (0, 1, 0), .14, .10)
    board(wood, TIMBER, (-.905, .872, .485), (.905, .872, .485), .030, .056, .013, (0, 1, 0), .05, .14)
    # The shelf below, seen from the seller's side.
    for i in range(4):
        z = -.19 + i * .165
        board(wood, TIMBER_DARK, (-.84, .236, z), (.84, .236, z), .125, .018, .004, (0, 1, 0), .18, 0, lambda v: .84)

    # The skirt hangs from the counter in soft pleats; its hem has a painted band.
    def skirt(u, v):
        fold = .010 * (.35 + .65 * v) * sin(u * tau * 8.5 + .5 * sin(u * 9)) + .004 * sin(u * tau * 21) * v
        return -.822 + 1.644 * u, .835 - .725 * v, .492 + fold - .010 * v
    hang = lambda v0, v1: (lambda u, v: skirt(u, v0 + (v1 - v0) * v))
    pleat = lambda u, v: .86 + .14 * sin(u * tau * 8.5 + .5 * sin(u * 9))
    p.cloth(canvas, CANVAS, hang(0, .80), 34, 2, shade=lambda u, v: pleat(u, v) * (.80 + .20 * min(1, v * 3)))
    p.cloth(canvas, stripe, hang(.80, .93), 34, 1, shade=pleat)
    p.cloth(canvas, CANVAS, hang(.93, 1), 34, 1, shade=pleat, hem=('v1',))

    # The awning: one sheet sewn of eight strips, sagging between the rafters.
    wide, strips = 2.02, 8
    def roof(x, t):
        z = -.45 + 1.085 * t
        between = abs(sin(pi * x / .86)) if abs(x) < .86 else .25 * (abs(x) - .86) / .15
        sag = .030 * between * (.25 + .75 * sin(pi * t))
        return x, 2.362 - .238 * t - sag, z
    for i in range(strips):
        x0 = -wide / 2 + wide * i / strips
        step = wide / strips
        color = stripe if i % 2 == 0 else CANVAS
        faded = lambda u, v: .97 + .03 * cos(u * pi * 2)
        ends = (('u0',) if i == 0 else ()) + (('u1',) if i == strips - 1 else ())
        p.cloth(canvas, color, lambda u, v, x0=x0: roof(x0 + step * u, v), 3, 6, .005, faded, .70, ends)

        # A scalloped valance, each strip cut to a tongue, blown a little.
        def tongue(u, v, x0=x0, i=i):
            x, y, z = roof(x0 + step * u, 1)
            cut = .105 + .068 * (max(0, 1 - (2 * u - 1) ** 2)) ** .5
            return x, y - cut * v, z + .010 + .016 * v * sin(i * 1.9 + u * 2.2) + .008 * v
        p.cloth(canvas, color, tongue, 6, 2, .005, lambda u, v: .90 + .10 * v, .74, ('v1',))
        def tail(u, v, x0=x0):
            x, y, z = roof(x0 + step * u, 0)
            return x, y - .085 * v, z - .006 * v
        p.cloth(canvas, color, lambda u, v: tail(1 - u, v), 3, 1, .005, None, .74, ('v1',))
    # A cord in the seam above the valance, and lashings round the posts.
    p.tube(canvas, 'd9c69c', [(lambda q: (q[0], q[1] + .004, q[2] + .008))(roof(-wide / 2 + wide * i / 16, 1)) for i in range(17)], .008, 5)
    for x in (-.86, .86):
        for k in range(2):
            y = 1.900 - k * .018
            p.tube(canvas, 'd9c69c', [(x + .040 * cos(a * pi / 4 + pi / 4) * 1.10, y + .002 * a, front + .040 * sin(a * pi / 4 + pi / 4) * 1.10) for a in range(9)], .0075, 4)
        s = 1 if x > 0 else -1
        p.tube(canvas, 'd9c69c', [(x + s * .044, 1.90, front + .02), (x + s * .062, 1.98, front + .09), (x + s * .075, 2.072, front + .162)], .006, 5)

    return p, wood, canvas, iron, goods_mat


def finish(p, stem):
    p.tidy()
    path = f'src/building/assets/{stem}.glb'
    p.save(path, {}, model_class='street')
    write_contract(path, 'art/fittings/green.py', 'street', stem, {'floor': [0, 0, 0], 'counter': [0, .9, .47]})


def slate(p, m, put, x):
    """A little chalked price board, hung where put(x, 0, 0) is."""
    p.board(m, '3a4442', put(x, .050, .176), put(x, .128, .184), .092, .007, .002, (0, 0, 1), .05)
    for k in range(2):
        u = put(x - .025 + .014 * k, .102 - .030 * k, .1885 - .003 * k)
        v = put(x + .018 + .010 * k, .104 - .030 * k, .1885 - .003 * k)
        p.board(m, 'e9e4d4', u, v, .002, .0055, .0008, (0, 1, 0), .02)


def market_stall(stem):
    stripe, seed, goods = STALLS[stem]
    p, wood, canvas, iron, goods_mat = stand('MarketStall', stripe, seed)
    board, rng = p.board, p.rng
    back, front = -.30, .46
    # Three crates, tipped to the buyer on a batten, each with its slate.
    for c, kind in enumerate(goods):
        x = -.56 + c * .50
        put = crate(p, wood, x, .934, .150, .445, .115, .335, mix(TIMBER_PALE, TIMBER, .35 * (c % 2)), .13)
        fill(p, goods_mat, kind, put, .425, .115, .315)
        slate(p, goods_mat, put, .10)
    board(wood, TIMBER_DARK, (-.80, .925, .005), (.70, .925, .005), .030, .046, .005, (0, 1, 0))

    # A spring balance with its pan hangs at the free end of the counter.
    x, z = .775, .215
    board(iron, IRON, (x, 2.055, back + .02), (x, 1.918, front - .02), .018, .030, .004, (0, 1, 0), 0)
    p.tube(iron, '8c8f8a', [(x, 1.972, z), (x, 1.745, z)], .0045, 5)
    p.turn(iron, 'c9a35a', x, 1.665, z - .021, [(0, 0), (.080, 0), (.086, .010), (.086, .034), (.078, .042), (.074, .036)], 16)
    p.disc(goods_mat, 'f3ecd9', x, 1.665, z + .012, .074, .003, 16)
    board(goods_mat, 'a5342a', (x, 1.655, z + .017), (x + .035, 1.708, z + .017), .008, .003, .001, (0, 0, 1), 0)
    for i in range(3):
        a = i * tau / 3 + .5
        p.tube(iron, '8c8f8a', [(x, 1.583, z), (x + .118 * cos(a), 1.315, z + .118 * sin(a))], .0032, 4)
    p.turned(iron, 'c9a35a', x, 1.262, z, [(0, 0), (.062, .006), (.108, .030), (.126, .054), (.121, .055), (.102, .034), (.058, .011), (0, .007)],
             16, .82, 1, False, False)

    # Behind: a spare crate and a filled sack on the ground.
    put = crate(p, wood, -.42, .246, .07, .46, .20, .34, TIMBER)
    for i in range(5):
        p.fruit(goods_mat, rng.choice(('b98a5a', 'a87a4b', 'c49a68')), *put((i - 2) * .078, .185 + .012 * (i % 2), .05 * (-1) ** i), .047, .8, .03, count=7, rings=4)
    p.turned(canvas, 'b79a6b', .38, .246, .02, [(.105, 0), (.150, .030), (.166, .110), (.152, .215), (.112, .285), (.128, .325), (.120, .330), (.096, .292), (0, .285)],
             12, .66, 1, True, False)
    finish(p, stem)


def cask(p, wood, iron, x, y, z, r, long, standing=False, count=18):
    """An oak cask with its heads let in and four hoops; lying, it faces along z."""
    half = long / 2
    belly = [(r * (.80 + .20 * cos(pi / 2 * t * .92)), t * half) for t in (-1, -.72, -.36, 0, .36, .72, 1)]
    hoops = [(-.90, .055), (-.52, .055), (.52, .055), (.90, .055)]

    def ring(rad, d, n, light):
        row = []
        for i in range(count + 1):
            t = tau * i / count
            # Every stave has its own tone and a dark joint beside it.
            tone = light * (.90 + .12 * ((i * 7) % 5) / 4)
            u, v = cos(t), sin(t)
            q = (x + rad * u, y + d, z - rad * v) if standing else (x + rad * u, y + rad * v, z + d)
            m = (n[0] * u, n[1], -n[0] * v) if standing else (n[0] * u, n[0] * v, n[1])
            shade = .78 + .22 * max(0, m[1]) if not standing else .80 + .20 * min(1, (d + half) / half)
            row.append((q, _safe_unit(m), (u * rad * 2, v * rad * 2) if n[1] in (-1, 1) and n[0] <= 0 else (d * 2, i / count * 2), tone * shade))
        return row

    p.grid(wood, 'a0703f', [ring(a, d, (1, .35 * d / half), 1) for a, d in belly])
    for end in (-1, 1):
        rim, d = belly[0 if end < 0 else -1]
        p.grid(wood, 'b98d58', [ring(rim, d, (.2, end), 1), ring(rim - .014, d, (-.4, end), .95), ring(rim - .016, d - end * .020, (-.6, end), .55)])
        p.fan(wood, 'b1804a', (((x, y + d - end * .020, z) if standing else (x, y, z + d - end * .020)), (0, end, 0) if standing else (0, 0, end), (0, 0), .95),
              ring(rim - .016, d - end * .020, (0, end), .86))
    for t, w in hoops:
        rad = r * (.80 + .20 * cos(pi / 2 * t * .92)) + .003
        w *= half
        p.grid(iron, '4a4b48', [ring(rad, t * half - w, (1, -.5), .9), ring(rad, t * half + w, (1, .5), 1)])


def jug(p, m, x, y, z, h, color, yaw, tilt=0):
    """A stoneware cider jug: salt-glazed brown shoulder over a pale body, a cork and one ear."""
    pale = 'd8c7a3'
    p.turned(m, pale, x, y, z, [(h * .24, 0), (h * .275, h * .03), (h * .285, h * .30), (h * .28, h * .48)], 11, .72, 1, False, False)
    p.turned(m, color, x, y, z, [(h * .28, h * .48), (h * .25, h * .66), (h * .15, h * .80), (h * .085, h * .87), (h * .085, h * .94), (h * .105, h * .96), (h * .10, h), (h * .06, h)],
             11, .86, 1, False, False)
    p.turned(m, 'b98f5c', x, y, z, [(h * .062, h * .97), (h * .066, h * 1.06), (0, h * 1.065)], 7, .9, 1, False, False)
    u, v = cos(yaw), sin(yaw)
    p.tube(m, color, [(x + u * h * a, y + h * b, z + v * h * a) for a, b in ((.09, .91), (.17, .945), (.235, .89), (.25, .78), (.225, .69))], h * .030, 5)


def mug(p, m, x, y, z, color, yaw, full=False):
    """A stoneware mug, some already poured."""
    p.turned(m, color, x, y, z, [(.034, 0), (.039, .006), (.040, .050), (.0385, .098), (.0355, .101), (.0345, .096), (.0345, .088 if full else .030)], 10, .80, 1, False, False)
    d = .086 if full else .030
    p.turned(m, 'c98a2e' if full else mix(color, '3a2a1c', .55), x, y, z, [(.0345, d), (.020, d + (.003 if full else 0)), (0, d + (.004 if full else 0))], 10, .95, 1, False, False)
    u, v = cos(yaw), sin(yaw)
    p.tube(m, color, [(x + u * a, y + b, z + v * a) for a, b in ((.037, .082), (.060, .080), (.068, .055), (.058, .030), (.037, .024))], .0055, 4)


def cider_stall(stem):
    """The orchard's own stall on a cider afternoon: the cask on its cradle, jugs to take home and mugs to drink here."""
    p, wood, canvas, iron, goods = stand('CiderStall', '9c5a2c', 31)
    board, rng = p.board, p.rng
    top = .900
    # The cask lies on two chocks, its tap over the edge of the counter and a pail's room below it.
    x, z, r = -.50, .150, .185
    y = top + .040 + r * .94
    for d in (-.13, .13):
        board(wood, TIMBER_DARK, (x - .150, top + .024, z + d), (x + .150, top + .024, z + d), .044, .048, .006, (0, 1, 0), .1, .1)
        for s in (-1, 1):
            board(wood, TIMBER_DARK, (x + s * .105, top + .046, z + d), (x + s * .172, top + .100, z + d), .040, .034, .006, (0, 0, 1), .1, .1)
    cask(p, wood, iron, x, y, z, r, .47)
    face = z + .235 - .020
    p.turn(iron, 'c39a50', x, y - .095, face, [(.019, 0), (.019, .010), (.011, .014), (.011, .070), (.015, .074), (.015, .088), (0, .092)], 10)
    p.tube(iron, 'c39a50', [(x, y - .095, face + .078), (x, y - .128, face + .082), (x, y - .142, face + .084)], .0085, 6)
    p.tube(iron, 'c39a50', [(x, y - .095, face + .050), (x, y - .062, face + .050)], .005, 5)
    board(wood, TIMBER_DARK, (x - .028, y - .058, face + .050), (x + .028, y - .058, face + .050), .013, .013, .003, (0, 1, 0), 0, .1)
    p.turned(wood, '8a5f36', x, y + r - .004, z, [(.020, 0), (.017, .022), (0, .024)], 8, .9, 1, False, False)

    # Jugs in a row at the back, the last two still in their crate; mugs in front, three of them poured.
    for i, (jx, h, tone) in enumerate(((-.150, .270, '7a4a26'), (.015, .235, '8a5a30'), (.165, .275, '6d4122'))):
        jug(p, goods, jx, top, -.030 + .02 * (i % 2), h, tone, -.5 + 1.1 * i)
    for i in range(6):
        mug(p, goods, -.200 + .098 * i + rng.uniform(-.008, .008), top, .340 + .062 * (i % 2) + rng.uniform(-.008, .008),
            ('c9b489', '8f6236', 'b8a27a')[i % 3], rng.uniform(-.6, .9), i in (1, 2, 4))
    # Windfalls to eat with it.
    put = crate(p, wood, .560, .934, .150, .445, .115, .335, TIMBER_PALE, .13)
    fill(p, goods, 'apple', put, .425, .115, .315)
    slate(p, goods, put, .10)
    board(wood, TIMBER_DARK, (.33, .925, .005), (.79, .925, .005), .030, .046, .005, (0, 1, 0))
    # A bough of the orchard tied under the awning.
    for k in range(9):
        a = -.62 + .155 * k
        for s in (-1, 1):
            q = (a, 1.985 - .02 * cos(k * 1.3), .505)
            t = (a + .085 * s * cos(k * .9 + s), 1.985 + rng.uniform(-.075, .03), .515 + rng.uniform(.0, .03))
            p.leaf(goods, rng.choice(('5f7d3a', '6f8c42', '4f6d33')), q, t, .042)
        if k % 2:
            p.fruit(goods, rng.choice(('b8372c', 'c9553a')), a, 1.945, .525, .034, .92, .2, count=7, rings=4)
    # Behind, on the shelf: a cask standing for the afternoon's second half, and empties.
    cask(p, wood, iron, -.45, .246 + .20, .055, .150, .40, True, 12)
    jug(p, goods, .02, .246, .06, .25, '7a4a26', 2.2)
    finish(p, stem)


MADE = {stem: market_stall for stem in STALLS} | {'cider-stall': cider_stall}

if __name__ == '__main__':
    for name in sys.argv[1:] or MADE:
        MADE[name](name)
