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

    def wood(self, name='Timber', roughness=.62):
        # (With a white base the engine's importer would leave the paint off a textured surface.)
        return self.material(name, roughness, relief='oak', diffuse='grain', base_color='d2aa7a')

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
        """A cut head of greens: a heart and a frilled collar of leaves."""
        self.fruit(m, mix(color, 'e6efb4', .35), x, y + r * .28, z, r * .62, .95, 0, count=7, rings=4)
        n = 15
        rows = []
        for j, (reach, height, light) in enumerate(((.42, -.25, .5), (.86, .10, .8), (1.12, .52, 1.0))):
            row = []
            for i in range(n + 1):
                t = tau * i / n + seed
                # Five leaves of three points each, their middles turned up and out.
                leaf = 1 if i % 3 == 1 else -.55
                frill = 1 + .10 * leaf * (j / 2)
                rise = height + .09 * leaf * (j / 2)
                p = (x + r * reach * frill * cos(t), y + r * rise, z + r * reach * frill * sin(t))
                row.append((p, _safe_unit((cos(t) * .55, .8, sin(t) * .55)), (i / n, j / 2), light))
            rows.append(row)
        # Seen from above and, over the crate's rim, from below.
        self.grid(m, color, rows, reverse=True)
        self.grid(m, mix(color, '20361a', .3), [[(p, tuple(-c for c in q), uv, s * .8) for p, q, uv, s in row] for row in rows])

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
        for i in range(9):
            x = (i - 4) * .040
            lift = .006 * (i % 3)
            p.root(m, rng.choice(('d8712b', 'e07f35', 'c9641f')), put(x + rng.uniform(-.008, .008), h + .004 + lift, -.045),
                   put(x + rng.uniform(-.02, .02), h - .004 + lift, .135), .0175 * rng.uniform(.9, 1.1))
            for s in (-1, 0, 1):
                p.root(m, rng.choice(('5f8f3a', '4f7d31')), put(x, h + .008 + lift, -.044),
                       put(x + s * .024, h + .035 + .012 * (s == 0), -.135 - .01 * (i % 2)), .008, 4)


def market_stall(stem):
    """Counter 1.8 x 0.7 at 0.9 m, posts at +-0.86: the room it takes on the Green has not changed."""
    stripe, seed, goods = STALLS[stem]
    p = GreenPiece('MarketStall', seed)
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

    # Three crates, tipped to the buyer on a batten, each with its slate.
    names = 0
    for c, kind in enumerate(goods):
        x = -.56 + c * .50
        put = crate(p, wood, x, .934, .150, .445, .115, .335, mix(TIMBER_PALE, TIMBER, .35 * (c % 2)), .13)
        fill(p, goods_mat, kind, put, .425, .115, .315)
        a, b = put(.10, .050, .176), put(.10, .128, .184)
        board(goods_mat, '3a4442', a, b, .092, .007, .002, (0, 0, 1), .05)
        for k in range(2):
            u = put(.075 + .014 * k, .102 - .030 * k, .1885 - .003 * k)
            v = put(.118 + .010 * k, .104 - .030 * k, .1885 - .003 * k)
            board(goods_mat, 'e9e4d4', u, v, .002, .0055, .0008, (0, 1, 0), .02)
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
    p.tidy()
    path = f'src/building/assets/{stem}.glb'
    p.save(path, {}, model_class='street')
    write_contract(path, 'art/fittings/green.py', 'street', stem, {'floor': [0, 0, 0], 'counter': [0, .9, .47]})


MADE = {stem: market_stall for stem in STALLS}

if __name__ == '__main__':
    for name in sys.argv[1:] or MADE:
        MADE[name](name)
