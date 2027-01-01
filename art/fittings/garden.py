"""Seats, beds and small things of the front gardens and the Green. Metres, front along +Z.

python3 -B art/fittings/garden.py [NAME ...]
"""
import sys
from math import sin, cos, pi, tau
from furn import write_contract, _safe_unit, _sub
from green import GreenPiece, mix, TIMBER, TIMBER_DARK, TIMBER_PALE, IRON
from kit import cross


class GardenPiece(GreenPiece):
    def paint(self, name='Painted', roughness=.5):
        """One finish for everything that is not wood or cloth: its colours are in its corners, so it is one draw."""
        return self.material(name, roughness)

    def sweep(self, m, color, path, w, h, side=(1, 0, 0), count=8, square=.62, shade=None, ends=True):
        """A bar with soft corners along a path that bends in the plane across side; w along side, h across."""
        rows = []
        for i, q in enumerate(path):
            along = _safe_unit(_sub(path[min(i + 1, len(path) - 1)], path[max(i - 1, 0)]))
            up = _safe_unit(cross(along, side))
            row = []
            for k in range(count + 1):
                t = tau * (k + .5) / count
                a, b = (abs(f) ** square * (1 if f > 0 else -1) for f in (cos(t), sin(t)))
                n = _safe_unit(tuple(cos(t) * s / w + sin(t) * u / h for s, u in zip(side, up)))
                row.append((tuple(c + a * w / 2 * s + b * h / 2 * u for c, s, u in zip(q, side, up)), n, (i * .1, k / count),
                            (shade(q) if shade else 1) * (.86 + .14 * max(0, n[1]))))
            rows.append(row)
        self.grid(m, color, rows)
        if ends:
            for row, q, other in ((rows[0], path[0], path[1]), (rows[-1], path[-1], path[-2])):
                n = _safe_unit(_sub(q, other))
                self.fan(m, color, (tuple(q), n, (0, 0), .9), [(v, n, uv, s) for v, _, uv, s in row])

    def loft(self, m, color, rings, count=20, shade=None):
        """Rounded boxes one above the other: (y, width, depth, corner) from the bottom to the top, about x = z = 0."""
        per = count // 4

        def at(ring):
            y, w, d, r = ring[:4]
            z = ring[4] if len(ring) > 4 else 0
            out = []
            for q in range(4):
                sx, sz = ((1, 1), (-1, 1), (-1, -1), (1, -1))[q]
                for i in range(per):
                    t = pi / 2 * (q + i / (per - 1))
                    out.append(((sx * (w / 2 - r) + r * cos(t), y, z + sz * (d / 2 - r) + r * sin(t)), (cos(t), sin(t))))
            return out + out[:1]
        loops = [at(r) for r in rings]
        rows = []
        for j, loop in enumerate(loops):
            row = []
            for i, (q, (c, s)) in enumerate(loop):
                below, above = loops[max(0, j - 1)][i][0], loops[min(len(loops) - 1, j + 1)][i][0]
                rise = above[1] - below[1]
                run = (above[0] - below[0]) * c + (above[2] - below[2]) * s
                row.append((q, _safe_unit((c * rise, -run, s * rise), (c, 0, s)), (i / count, q[1]), shade(q) if shade else 1))
            rows.append(row)
        self.grid(m, color, rows)
        return rows

    def lid(self, m, color, row, y, up=1, shade=1):
        """Close a loft's ring with a flat face."""
        middle = [sum(v[0][k] for v in row[:-1]) / (len(row) - 1) for k in range(3)]
        n = (0, up, 0)
        self.fan(m, color, ((middle[0], y, middle[2]), n, (0, 0), shade), [(v[0], n, (v[0][0], v[0][2]), shade * v[3]) for v in row])

    def under(self, m, color, y, points):
        """The side that lies on the ground."""
        n = (0, -1, 0)
        ring = [((x, y, z), n, (x, z), .5) for x, z in points]
        self.fan(m, color, ((0, y, 0), n, (0, 0), .5), ring + ring[:1])

    def soil(self, m, w, d, y, heap, seed=0):
        """Raked earth, a little higher along its middle."""
        rows = []
        nx, nz = max(4, round(w / .11)), max(3, round(d / .11))
        for j in range(nz + 1):
            row = []
            for i in range(nx + 1):
                x, z = (i / nx - .5) * w, (j / nz - .5) * d
                inside = (1 - (2 * i / nx - 1) ** 8) * (1 - (2 * j / nz - 1) ** 4)
                bump = (.010 * sin(i * 2.3 + j * 1.1 + seed) + .008 * sin(j * 3.1 + seed)) * inside
                row.append(((x, y + heap * inside + bump, z), _safe_unit((-.9 * sin(i * 2.3 + seed) * .3, 1, -.3 * cos(j * 3.1 + seed))), (x * 2, z * 2),
                            .72 + .28 * inside + bump * 9))
            rows.append(row)
        self.grid(m, '4a3527', rows, reverse=True)

    def plant(self, m, x, y, z, tall, bloom=None, green='5f8a3f', leaves=5, lean=0, size=.05):
        """A bedding plant: a stem, leaves up it, and a flower of folded petals or none yet."""
        rng = self.rng
        a = rng.random() * tau
        top = (x + sin(a) * lean, y + tall, z + cos(a) * lean)
        for i in range(leaves):
            t = a + i * 2.4
            h = .10 + .55 * i / leaves
            root = tuple(p + (q - p) * h for p, q in zip((x, y, z), top))
            long = size * rng.uniform(1.2, 1.7) * (1.1 - .4 * h)
            self.leaf(m, mix(green, ('86a84e', '3f6b34')[i % 2], rng.uniform(.0, .45)), root,
                      (root[0] + sin(t) * long, root[1] + long * rng.uniform(.25, .7), root[2] + cos(t) * long), long * .62)
        if bloom is None:
            return
        self.tube(m, mix(green, '3f6b34', .3), [(x, y, z), tuple((p + q) / 2 + .004 for p, q in zip((x, y, z), top)), top], .0035, 3)
        # Six petals cupped round a heart: one ring that waves, shaded into its middle.
        n = 12
        r = size * rng.uniform(.52, .66)
        rows = []
        for reach, h, light in ((.16, .18, .62), (.72, .30, .96), (1.05, .62, 1.08)):
            rows.append([((top[0] + r * reach * (1 + .16 * cos(6 * t) * reach) * cos(t + a), top[1] + r * (h + .10 * cos(6 * t) * reach), top[2] + r * reach * (1 + .16 * cos(6 * t) * reach) * sin(t + a)),
                          _safe_unit((-cos(t + a) * .35, .9, -sin(t + a) * .35)), (t, h), light) for t in (tau * i / n for i in range(n + 1))])
        self.grid(m, bloom, rows, reverse=True)
        self.grid(m, mix(bloom, '2a3020', .18), [[(q, tuple(-v for v in nn), uv, s * .86) for q, nn, uv, s in row] for row in rows[1:]])
        self.grid(m, mix(bloom, '3a3a1c', .3), [[(q, tuple(-v for v in nn), uv, s) for q, nn, uv, s in row] for row in rows[:2]])
        self.fruit(m, 'd9a63a', top[0], top[1] + r * .22, top[2], r * .24, .7, 0, count=5, rings=2)


def finish(p, stem, contacts, model_class='garden'):
    p.tidy()
    path = f'src/building/assets/{stem}.glb'
    p.save(path, {}, model_class=model_class)
    write_contract(path, 'art/fittings/garden.py', model_class, stem, contacts)


def park_bench(stem):
    """Cast ends and oak slats. The seat and the back are where the old bench had them."""
    p = GardenPiece('Bench', 41)
    wood, iron = p.wood('BenchWood'), p.material('BenchDark', .46, .5, base_color='121415')
    board = p.board
    for x in (-.50, .50):
        # One casting: the back leg runs up into the back, the front leg curls into the arm.
        back = [(x, .022, -.215), (x, .10, -.198), (x, .24, -.166), (x, .40, -.146), (x, .52, -.150), (x, .68, -.176), (x, .805, -.205)]
        p.sweep(iron, IRON, back, .034, .030)
        front = [(x, .022, .198), (x, .11, .180), (x, .24, .172), (x, .37, .184), (x, .50, .208), (x, .600, .203), (x, .645, .165), (x, .652, .09), (x, .640, -.02), (x, .632, -.10), (x, .628, -.166)]
        p.sweep(iron, IRON, front, .032, .026)
        p.sweep(iron, IRON, [(x, .406, -.147), (x, .412, -.06), (x, .415, .05), (x, .410, .180)], .030, .024)
        p.sweep(iron, IRON, [(x, .368, -.148), (x, .29, -.085), (x, .25, .01), (x, .29, .105), (x, .368, .180)], .020, .016, count=6)
        # A scroll fills the arm.
        p.sweep(iron, IRON, [(x, .555 + .046 * cos(t) * (1 - k * .05), .108 + .046 * sin(t) * (1 - k * .05)) for k, t in ((k, k * tau / 8 + .6) for k in range(10))], .016, .012, count=6)
        for z in (-.215, .198):
            p.sweep(iron, IRON, [(x, .012, z - .034), (x, .012, z + .034)], .058, .022)
        for y, z in ((.555, -.143), (.640, -.156), (.725, -.170), (.810, -.187)):
            p.bolt(iron, x, y, z + .011, 1, .010)
    p.tube(iron, IRON, [(-.50, .25, .01), (.50, .25, .01)], .009, 6)
    # People sit at .44 (Placing.ContactHeight), so the slats' tops are at .45. They follow a shallow dip, the front one rounded over for the back of the knee.
    for i, (z, y, tip) in enumerate(((.190, .4235, .32), (.122, .437, .08), (.052, .437, .0), (-.018, .434, -.05), (-.088, .430, -.07))):
        board(wood, mix(TIMBER, TIMBER_PALE, .25 + .15 * (i % 3)), (-.60, y, z), (.60, y, z), .061, .026, .007, (0, 1, tip), .14, .10)
    for i, (z, y) in enumerate(((-.143, .555), (-.156, .640), (-.170, .725), (-.187, .810))):
        board(wood, mix(TIMBER, TIMBER_PALE, .25 + .15 * ((i + 1) % 3)), (-.60, y, z), (.60, y, z), .064, .024, .007, (0, .18, 1), .14, .10)
    p.first(iron)
    finish(p, stem, {'floor': [0, 0, 0], 'seat': [0, .45, .03]})


def slat_seat(stem, name, half, back, front, high, tone, finish_name, arch, seed):
    """A jointed garden bench: turned-out back posts, broad arms and upright slats under a shaped top rail."""
    p = GardenPiece(name, seed)
    wood = p.material(finish_name, .55, relief='oak', diffuse=None if arch else 'grain', base_color='efece3' if arch else 'b98a5c')
    iron = p.paint('Fixing', .45)
    board = p.board
    dark = mix(tone, '4a3a2c', .10 if arch else .25)
    foot = lambda v: .74 + .26 * min(1, v[1] / .22)
    lean = -.055
    for x in (-half + .03, half - .03):
        s = 1 if x > 0 else -1
        board(wood, tone, (x, .004, front - .035), (x, .640, front - .035), .054, .054, .008, (0, 0, 1), .06, .08, foot)
        board(wood, tone, (x, .004, back + .085), (x, .450, back + .085), .054, .054, .008, (0, 0, 1), .06, .08, foot)
        board(wood, tone, (x, .440, back + .085), (x, high - .035, back + .085 + lean), .054, .050, .008, (0, .1, 1), .06, .08)
        # Broad arms, dished at the front where the hand rests.
        board(wood, tone, (x + s * .004, .655, front + .005), (x + s * .004, .655, back + .080), .078, .028, .010, (0, 1, 0), .05, .12)
        for y, w in ((.395, .075), (.165, .042)):
            board(wood, dark, (x, y, back + .085), (x, y, front - .035), .028, w, .005, (0, 1, 0), .08, .0, foot)
        for y in (.395, .165):
            p.bolt(iron, x, y, front - .008, 1, .008)
        # A wedged tenon shows on the outside.
        board(wood, dark, (x + s * .022, .395, front - .035), (x + s * .034, .395, front - .035), .030, .040, .004, (0, 1, 0), 0)
    board(wood, dark, (-half + .05, .395, front - .040), (half - .05, .395, front - .040), .028, .080, .006, (0, 1, 0), .06, .06)
    board(wood, dark, (-half + .05, .395, back + .085), (half - .05, .395, back + .085), .028, .080, .006, (0, 1, 0), .06)
    board(wood, dark, (-half + .05, .165, (front + back) / 2 + .02), (half - .05, .165, (front + back) / 2 + .02), .040, .030, .006, (0, 1, 0), .06, .0, foot)
    n = 5
    span = front + .008 - (back + .115)
    for i in range(n):
        z = back + .115 + span * (i + .5) / n
        y = .449 - .006 * sin(pi * (i + .5) / n)
        board(wood, tone, (-half + (.0 if i < n - 1 else -.004), y, z), (half - (.0 if i < n - 1 else -.004), y, z), span / n - .012, .022, .006, (0, 1, .10 if i == n - 1 else 0), .08, .10)
    # Lower back rail, upright slats, and the top rail in one bent piece.
    at = lambda y: back + .085 + lean * (y - .44) / (high - .035 - .44)
    board(wood, dark, (-half + .05, .535, at(.535)), (half - .05, .535, at(.535)), .044, .026, .005, (0, .1, 1), .06, .05)
    rise = (lambda x: .060 * cos(pi / 2 * x / half) ** 1.2) if arch else (lambda x: .0)
    slats = 9 if arch else 11
    for i in range(slats):
        x = (i - (slats - 1) / 2) * (2 * half - .13) / slats
        top = high - .085 + rise(x)
        board(wood, tone, (x, .548, at(.548)), (x, top, at(top)), .046 if arch else .040, .016, .004, (0, .1, 1), .08, .08)
    m = 10 if arch else 2
    path = [(-half + .004 + (2 * half - .008) * i / m, high - .055 + rise(-half + 2 * half * i / m), at(high - .055)) for i in range(m + 1)]
    p.sweep(wood, tone, path, .030, .070, (0, .1, .995), 10, .45)
    finish(p, stem, {'floor': [0, 0, 0], 'seat': [0, .46, .03]})


def patio_table(stem):
    """Slatted top in a mitred frame on splayed legs, for supper outside."""
    p = GardenPiece('PatioTable', 51)
    wood, iron = p.wood('PatioWood', base='b98a5c'), p.paint('Fixing', .45)
    board = p.board
    tone = mix(TIMBER, TIMBER_PALE, .45)
    foot = lambda v: .74 + .26 * min(1, v[1] / .25)
    top = .728
    for z in (-.316, .316):
        board(wood, tone, (-.59, top - .002, z), (.59, top - .002, z), .068, .028, .009, (0, 1, 0), .06, .12)
    for x in (-.556, .556):
        board(wood, tone, (x, top - .002, -.280), (x, top - .002, .280), .068, .028, .009, (0, 1, 0), .06, .12)
    for i in range(8):
        z = (i - 3.5) * .0695
        board(wood, mix(tone, TIMBER_PALE, .35 * (i % 2)), (-.520, top - .003, z), (.520, top - .003, z), .060, .020, .005, (0, 1, 0), .16, .08)
    for z in (-.265, .265):
        board(wood, TIMBER_DARK, (-.49, .672, z), (.49, .672, z), .024, .078, .005, (0, 1, 0), .06)
    for x in (-.485, 0, .485):
        board(wood, TIMBER_DARK, (x, .672, -.255), (x, .672, .255), .024, .078, .005, (0, 1, 0), .06)
    for x in (-1, 1):
        for z in (-1, 1):
            board(wood, tone, (x * .535, .002, z * .300), (x * .460, .712, z * .238), .056, .056, .009, (0, 0, 1), .06, .08, foot)
            p.bolt(iron, x * .470, .672, z * .278, z, .009)
        board(wood, TIMBER_DARK, (x * .515, .200, -.275), (x * .515, .200, .275), .026, .046, .005, (0, 1, 0), .06, 0, foot)
    board(wood, TIMBER_DARK, (-.505, .200, 0), (.505, .200, 0), .046, .026, .005, (0, 1, 0), .06, .05, foot)
    # The braces that keep it from racking.
    for x in (-1, 1):
        board(wood, TIMBER_DARK, (x * .490, .215, 0), (x * .215, .640, 0), .036, .024, .005, (1, 0, 0), .06, .05)
    finish(p, stem, {'floor': [0, 0, 0], 'top': [0, .74, 0]})


def mailbox(stem):
    """A letterbox on a braced post. Its door is on the street side (-Z), the flag on its right."""
    p = GardenPiece('Mailbox', 61)
    wood, paint = p.wood(base='a5784f'), p.paint(roughness=.38)
    board = p.board
    foot = lambda v: .66 + .34 * min(1, v[1] / .28)
    cream, trim, red = 'efe7d3', '3d5a4c', 'c03a2c'
    board(wood, TIMBER, (0, 0, .015), (0, 1.050, .015), .090, .090, .012, (0, 0, 1), .05, .10, foot)
    board(wood, TIMBER, (0, 1.026, .075), (0, 1.026, -.205), .080, .044, .008, (0, 1, 0), .05, .10)
    board(wood, TIMBER_DARK, (0, .780, -.030), (0, 1.004, -.170), .042, .038, .007, (1, 0, 0), .05, .08)
    board(wood, TIMBER_PALE, (0, 1.054, -.085), (0, 1.054, .070), .230, .016, .004, (0, 1, 0), .05, .06)
    board(wood, TIMBER_PALE, (0, 1.054, -.240), (0, 1.054, -.085), .230, .016, .004, (0, 1, 0), .05, .06)
    # The box: an arched sheet, rolled at its front edge.
    w, low, side = .110, 1.063, 1.225

    def arch(grow=0):
        out = [(-w - grow, low - grow * .3), (-w - grow, (low + side) / 2), (-w - grow, side)]
        out += [((w + grow) * -cos(pi * i / 10), side + (w + grow) * sin(pi * i / 10)) for i in range(1, 10)]
        return out + [(w + grow, side), (w + grow, (low + side) / 2), (w + grow, low - grow * .3)]

    def normal(q):
        return _safe_unit((q[0], max(0, q[1] - side), 0))

    def hull(color, zs, light=1):
        p.grid(paint, color, [[((q[0], q[1], z), _safe_unit(tuple(a + b for a, b in zip(normal(q), (0, 0, tilt)))), (z, i / 14), light * (.80 + .20 * min(1, (q[1] - low) / .1)))
                               for i, q in enumerate(arch(grow))] for z, grow, tilt in zs])
    hull(cream, ((.070, -.004, .5), (.066, 0, .2), (-.225, 0, 0)))
    hull(trim, ((-.206, 0, .8), (-.208, .005, .3), (-.228, .005, -.3), (-.230, 0, -.9)))
    back = [((q[0], q[1], .070), (0, 0, 1), q, .86) for q in arch(-.004)]
    p.fan(paint, cream, ((0, 1.19, .070), (0, 0, 1), (0, 0), .9), back + back[:1])
    # The door stands in a shadow line, pressed into a raised field, with a pull and a hinge below.
    for grow, z, color, light in ((-.003, -.231, trim, .62), (-.008, -.240, cream, 1)):
        ring = [((q[0], q[1], z), (0, 0, -1), q, light) for q in arch(grow)]
        p.fan(paint, color, ((0, 1.19, z), (0, 0, -1), (0, 0), light), ring + ring[:1])
    p.grid(paint, cream, [[((q[0], q[1], z), _safe_unit((q[0], q[1] - 1.19, -.03)), (0, 0), light) for q in arch(-.008)] for z, light in ((-.231, .7), (-.240, 1))])
    p.grid(paint, cream, [[((q[0] * k, 1.19 + (q[1] - 1.19) * k, z), _safe_unit((q[0] * t, (q[1] - 1.19) * t, -.05)), (0, 0), light) for q in arch(-.008)]
                          for k, z, t, light in ((.80, -.2405, 0, .88), (.76, -.245, .6, 1.04), (.70, -.246, 0, 1))])
    ring = [((q[0] * .70, 1.19 + (q[1] - 1.19) * .70, -.246), (0, 0, -1), q, 1) for q in arch(-.008)]
    p.fan(paint, cream, ((0, 1.19, -.246), (0, 0, -1), (0, 0), 1), ring + ring[:1])
    p.tube(paint, 'c39a50', [(-.030, 1.268, -.244), (-.026, 1.268, -.262), (0, 1.268, -.268), (.026, 1.268, -.262), (.030, 1.268, -.244)], .0055, 6)
    p.tube(paint, IRON, [(-.085, 1.066, -.240), (.085, 1.066, -.240)], .0065, 6)
    # The flag on its pivot, raised: there is post.
    p.tube(paint, IRON, [(w - .002, 1.190, -.080), (w + .014, 1.190, -.080)], .015, 10)
    p.sweep(paint, red, [(w + .012, 1.185, -.080), (w + .012, 1.300, -.080), (w + .012, 1.375, -.080)], .006, .016, count=6)
    board(paint, red, (w + .012, 1.350, -.078), (w + .012, 1.350, -.165), .005, .062, .002, (0, 1, 0), 0, .06)
    finish(p, stem, {'floor': [0, 0, 0], 'door': [0, 1.19, -.24]})


def curb_bin(stem):
    """A wheeled bin of moulded plastic: lid lip, ribs, grip and axle. Its colours are in its corners, so it is one draw and its tyres another."""
    p = GardenPiece('CurbBin', 71)
    rubber = p.material('Rubber', .8, base_color='0b0c0c')
    m = p.paint('Plastic', .52)
    green, deep, black = '2f6247', '244c38', '222625'
    worn = lambda q: .74 + .26 * min(1, max(0, q[1] - .05) / .30)
    # The tub widens upward and turns out into a rim.
    body = [(.085, .355, .330, .050, .010), (.095, .375, .350, .055, .010), (.60, .435, .405, .055, .004), (.885, .468, .436, .055, 0),
            (.900, .500, .468, .062, 0), (.932, .504, .472, .062, 0), (.938, .494, .462, .058, 0)]
    rows = p.loft(m, green, body, 24, worn)
    p.lid(m, deep, rows[0], .085, -1, .5)
    # Pressed panels front and sides.
    for x in (-.115, 0, .115):
        p.sweep(m, mix(green, '6f9a7c', .10), [(x * .86, .17, -.167), (x * .95, .50, -.190), (x, .80, -.211)], .030, .014, count=6)
    for s in (-1, 1):
        for z in (-.09, .05):
            p.sweep(m, mix(green, '6f9a7c', .10), [(s * .190, .19, z), (s * .208, .50, z), (s * .225, .80, z)], .030, .014, (0, 0, 1), 6)
    # The lid: a shallow crown with a deep lip, higher at its hinge.
    lid = [(.930, .522, .498, .066, -.004), (.936, .532, .508, .070, -.004), (.968, .530, .506, .070, -.004), (.982, .506, .482, .070, -.002),
           (1.000, .400, .376, .080, .004), (1.006, .180, .160, .060, .010)]
    rows = p.loft(m, mix(deep, green, .5), lid, 24)
    p.lid(m, mix(deep, green, .5), rows[-1], 1.007)
    p.lid(m, deep, rows[0], .930, -1, .4)
    p.sweep(m, deep, [(-.090, .960, -.262), (-.060, .952, -.272), (.060, .952, -.272), (.090, .960, -.262)], .022, .020, (0, 1, 0), 8)
    # Hinge lugs and the grip along the back.
    for x in (-.165, .165):
        p.sweep(m, deep, [(x, .860, .225), (x, .950, .250), (x, 1.000, .272)], .040, .034, (1, 0, 0), 8)
    p.tube(m, deep, [(-.205, .985, .268), (.205, .985, .268)], .0145, 10)
    # Axle, wheels with a moulded hub, and the foot it stands on when it is not tipped.
    p.tube(rubber, black, [(-.235, .095, .185), (.235, .095, .185)], .011, 8)
    for s in (-1, 1):
        x = s * .222
        prof = [(0, .012), (.030, .014), (.034, .006), (.060, .006), (.064, .020), (.084, .020), (.093, .012), (.095, 0), (.093, -.012), (.084, -.020), (0, -.020)]
        rows = []
        for j, (r, d) in enumerate(prof):
            a, b = prof[max(0, j - 1)], prof[min(len(prof) - 1, j + 1)]
            nr, nd = -(b[1] - a[1]), b[0] - a[0]
            rows.append([((x + s * d, .095 + r * cos(t), .185 + r * sin(t)), _safe_unit((s * nd, nr * cos(t), nr * sin(t)), (s, 0, 0)), (0, 0), .8 if j in (2, 3) else 1) for t in (tau * i / 18 for i in range(19))])
        for a, b, mat, color in ((0, 4, m, '5a615d'), (3, 11, rubber, black)):
            p.grid(mat, color, rows[a:b])
    for x in (-.115, .115):
        p.loft(m, deep, [(0, .070, .060, .014, -.130), (.012, .078, .068, .016, -.130), (.100, .090, .080, .018, -.125)], 16, worn)
        vertices, _ = p.group[m]
        for k in range(len(vertices) - 3 * 17, len(vertices)):
            q, n, uv, c = vertices[k]
            vertices[k] = ((q[0] + x, q[1], q[2]), n, uv, c)
    # The number the street knows it by.
    board = p.board
    board(m, 'e8e4d6', (-.046, .700, -.2115), (.046, .700, -.2115), .006, .066, .002, (0, 1, 0), 0)
    p.first(rubber)
    finish(p, stem, {'floor': [0, 0, 0], 'grip': [0, .985, .268]})


def boxed(p, wood, w, d, h, courses, tone):
    """A raised bed's frame: boards lapped at posts that stand a little proud."""
    each = h / courses
    p.under(wood, TIMBER_DARK, .002, [(x * (w / 2 - .003), z * (d / 2 - .003)) for x, z in ((-1, -1), (1, -1), (1, 1), (-1, 1))])
    dirt = lambda v: .62 + .38 * min(1, v[1] / .14)
    for c in range(courses):
        y = each * (c + .5)
        for z in (-1, 1):
            p.board(wood, tone, (-w / 2 + .012, y, z * (d / 2 - .014)), (w / 2 - .012, y, z * (d / 2 - .014)), .024, each - .005, .005, (0, 1, 0), .18, .10, dirt)
        for x in (-1, 1):
            p.board(wood, tone, (x * (w / 2 - .014), y, -d / 2 + .028), (x * (w / 2 - .014), y, d / 2 - .028), .024, each - .005, .005, (0, 1, 0), .18, .10, dirt)
    for x in (-1, 1):
        for z in (-1, 1):
            p.board(wood, mix(tone, TIMBER_DARK, .4), (x * (w / 2 - .044), .0, z * (d / 2 - .044)), (x * (w / 2 - .044), h + .022, z * (d / 2 - .044)), .044, .044, .007, (0, 0, 1), .1, .12, dirt)


def planting_bed(stem):
    """A raised bed on planting day: a row set out along a string, a row of lettuces, and the trowel still in the earth."""
    p = GardenPiece('PlantingBed', 81)
    wood, things = p.wood(base='a87b50'), p.paint('Growing', .72)
    rng = p.rng
    boxed(p, wood, 1.6, .8, .22, 2, mix(TIMBER, TIMBER_PALE, .3))
    p.soil(things, 1.55, .75, .178, .026, 1.3)
    for i in range(6):
        p.plant(things, -.60 + .235 * i + rng.uniform(-.015, .015), .196, .175 + rng.uniform(-.012, .012), .085, None, '6d9a45', 6, .008, .052)
    for i in range(5):
        x = -.56 + .235 * i
        p.leafy(things, ('7fa646', '6b9a3f')[i % 2], x, .212, -.045, .058, rng.random() * tau)
    for i in range(7):
        p.plant(things, -.62 + .195 * i, .192, -.235 + rng.uniform(-.01, .01), .055, None, '86a84e', 4, .004, .034)
    # The string line on its two pegs, and a label for each row.
    for x in (-.70, .70):
        p.board(wood, TIMBER_PALE, (x, .170, .070), (x, .305, .070), .016, .016, .003, (0, 0, 1), .05)
    p.tube(things, 'e4dac0', [(-.70, .280, .070), (0, .272, .070), (.70, .280, .070)], .0028, 4)
    for z in (.175, -.045, -.235):
        p.board(things, 'ece5d2', (-.715, .185, z), (-.722, .275, z + .008), .034, .004, .001, (1, 0, 0), .04)
    # The trowel, left standing.
    p.sweep(things, '7f8a8c', [(.560, .180, .095), (.572, .235, .100), (.585, .285, .104)], .030, .009, count=8, square=1)
    p.sweep(wood, TIMBER_PALE, [(.585, .285, .104), (.597, .335, .108), (.610, .395, .112)], .022, .022, count=8, square=1)
    finish(p, stem, {'floor': [0, 0, 0]})


def flower_bed(stem):
    """The planter under a front window: painted boards, and three sorts of flowers in a loose order."""
    p = GardenPiece('FlowerBed', 91)
    wood, things = p.wood('BedTimber', base='9c7048'), p.paint('Growing', .72)
    rng = p.rng
    w, d, h = 1.70, .48, .20
    boxed(p, wood, w, d, h, 2, TIMBER)
    # A capping rail with mitred corners, where a watering can is set down.
    for z in (-1, 1):
        p.board(wood, mix(TIMBER, TIMBER_PALE, .4), (-w / 2, h + .010, z * (d / 2 - .020)), (w / 2, h + .010, z * (d / 2 - .020)), .040, .020, .006, (0, 1, 0), .1, .12)
    for x in (-1, 1):
        p.board(wood, mix(TIMBER, TIMBER_PALE, .4), (x * (w / 2 - .020), h + .010, -d / 2 + .040), (x * (w / 2 - .020), h + .010, d / 2 - .040), .040, .020, .006, (0, 1, 0), .1, .12)
    p.soil(things, 1.65, .43, .165, .020, .4)
    tones = ('d4536a', 'e3b03b', 'f3efe2', '8053a6')
    for i in range(17):
        x = -.73 + 1.46 * i / 16 + rng.uniform(-.02, .02)
        z = (.105, -.10, .0)[i % 3] + rng.uniform(-.02, .02)
        back = z < -.05
        p.plant(things, x, .180, z, (.155 if back else .100) * rng.uniform(.88, 1.12), tones[(i * 3 + i // 5) % 4], ('5f8a3f', '557f3d', '6f9648')[i % 3], 6, .018, .076)
    # Leaves of what has not flowered yet close the gaps.
    for i in range(16):
        p.plant(things, -.69 + 1.38 * i / 15, .176, (-.02, .13, -.13, .06)[i % 4], .050, None, ('6f9648', '557f3d')[i % 2], 4, .006, .062)
    finish(p, stem, {'floor': [0, 0, 0]})


def garden_lantern(stem):
    """A post with a bent iron arm and a ribbed paper lantern on it, hung toward the front."""
    p = GardenPiece('GardenLantern', 101)
    wood, iron = p.wood(base='86613f'), p.paint('Iron', .45)
    paper = p.material('Paper', .8)
    foot = lambda v: .68 + .32 * min(1, v[1] / .3)
    p.board(wood, TIMBER_DARK, (0, 0, 0), (0, 1.62, 0), .050, .050, .010, (0, 0, 1), .05, .10, foot)
    p.turned(wood, TIMBER_DARK, 0, 1.62, 0, [(.032, 0), (.034, .012), (.020, .030), (.023, .044), (.014, .060), (0, .064)], 8, .85, 1, False, False)
    for a in range(4):
        t = a * pi / 2 + pi / 4
        p.board(wood, TIMBER_DARK, (sin(t) * .19, .014, cos(t) * .19), (0, .22, 0), .026, .034, .005, (0, 1, 0), .05, .05, foot)
    p.sweep(iron, IRON, [(0, 1.44, .026), (0, 1.60, .032)] + [(0, 1.735 + .100 * sin(t), .137 - .100 * cos(t)) for t in (pi * k / 7 for k in range(8))] + [(0, 1.715, .229), (0, 1.722, .216)], .014, .012, count=6)
    p.sweep(iron, IRON, [(0, 1.42, .030), (0, 1.47, .030)], .058, .010, count=6)
    x, z, mid = 0, .235, 1.560
    p.tube(iron, IRON, [(x, 1.720, z), (x, 1.690, z)], .003, 4)
    # The paper swells between its hoops.
    prof, hoops = [], 6
    for i in range(hoops * 2 + 1):
        t = -1 + i / hoops
        r = .138 * max(.0, 1 - (t * .86) ** 2) ** .5 * (1 if i % 2 else .962)
        prof.append((r, mid + t * .130))
    count = 14
    rows = []
    for i, (r, y) in enumerate(prof):
        a, b = prof[max(0, i - 1)], prof[min(len(prof) - 1, i + 1)]
        rows.append([((x + r * cos(t), y, z + r * sin(t)), _safe_unit((cos(t) * (b[1] - a[1]), a[0] - b[0], sin(t) * (b[1] - a[1]))), (0, i), 1.0 if i % 2 else .80) for t in (tau * k / count for k in range(count + 1))])
    p.grid(paper, 'ffffff', rows)
    for y, s in ((mid - .130, -1), (mid + .130, 1)):
        p.turned(iron, IRON, x, y - .010, z, [(.070, 0), (.076, .004), (.076, .016), (.068, .020), (0, .020)] if s > 0 else [(0, 0), (.068, 0), (.076, .004), (.076, .016), (.070, .020)], 12, .9, 1, False, False)
    p.tube(iron, 'c33f2e', [(x, mid - .140, z), (x, mid - .175, z)], .004, 4)
    p.turned(iron, 'c33f2e', x, mid - .245, z, [(.016, 0), (.012, .045), (.007, .068), (0, .076)], 7, .75, 1, False, False)
    finish(p, stem, {'floor': [0, 0, 0], 'light': [x, mid, z]})


BLANKETS = {
    'picnic-blanket': ('b8463f', 'f0e4cf', 111), 'picnic-blanket-blue': ('3d6b8c', 'e9e6da', 112),
    'picnic-blanket-gold': ('d2a540', 'f2ead3', 113), 'picnic-blanket-green': ('4f7f50', 'ece7d2', 114),
}


def picnic_blanket(stem):
    """A woven blanket with a check border and a turned corner, the hamper open on it and lunch half laid."""
    color, pale, seed = BLANKETS[stem]
    p = GardenPiece('PicnicBlanket', seed)
    fringe, things = p.material('Fringe', .95, base_color=pale), p.paint('Lunch', .72)
    rng = p.rng
    w, d, nx, nz = 1.3, 1.0, 16, 12
    phase = rng.random() * tau

    def at(i, j):
        x, z = (i / nx - .5) * w, (j / nz - .5) * d
        y = .012 + .005 * sin(x * 7 + z * 4 + phase) + .004 * sin(z * 11 - x * 3 + phase)
        # One corner has been kicked over.
        k = (i / nx + j / nz) - 1.76
        if k > 0:
            x, z, y = x - k * 1.12, z - k * .86, y + .030 * min(1, k * 14) + .012 * k
        return x, y, z
    check = lambda i, j: min(i, nx - 1 - i, j, nz - 1 - j)
    for j in range(nz):
        for i in range(nx):
            ring = check(i, j)
            tone = color if ring in (0, 2) or (ring > 2 and (i + j) % 2 == 0) else pale if ring == 1 else mix(color, pale, .42)
            over = (i + .5) / nx + (j + .5) / nz > 1.76
            cell = [[(at(a, b), (0, 1, 0), (at(a, b)[0] * 2, at(a, b)[2] * 2), rng.uniform(.95, 1.0) * (.86 if over else 1)) for a in (i, i + 1)] for b in (j, j + 1)]
            p.grid(things, tone, cell, reverse=True)
    p.under(fringe, pale, .003, [(-w / 2, -d / 2), (w / 2, -d / 2), (w / 2, .26 * d), (.26 * w, d / 2), (-w / 2, d / 2)])
    # A knotted fringe at the two short ends.
    for s, i in ((-1, 0), (1, nx)):
        for k in range(0, 2 * nz + 1):
            if s > 0 and k > 2 * nz * .74:
                continue
            a, b = at(i, k // 2), at(i, min(nz, k // 2 + 1))
            q = [(u + v) / 2 if k % 2 else u for u, v in zip(a, b)]
            p.board(fringe, pale, q, (q[0] + s * .034, .004, q[2] + rng.uniform(-.008, .008)), .010, .005, .001, (0, 1, 0), .1)

    # The hamper: woven bands over a rounded box, a rim, two hinged lids, one open, and a hooped handle.
    hx, hz = .30, .10
    first = len(p.group.get(things, ([], []))[0])
    cane, cane_dark = 'b58a4e', '8a6334'
    rings, bands = [], 7
    for k in range(bands * 2 + 1):
        t = k / (bands * 2)
        rings.append((.006 + .168 * t, .270 + .036 * t + (.007 if k % 2 else 0), .186 + .034 * t + (.007 if k % 2 else 0), .030))
    rows = p.loft(things, cane, rings, 24)
    # Over one stake, under the next.
    vertices, _ = p.group[things]
    for k in range(len(vertices) - len(rings) * 25, len(vertices)):
        q, n, uv, c = vertices[k]
        n_ = (k - (len(vertices) - len(rings) * 25))
        shade = 1.06 if (n_ % 25 + (n_ // 25) // 2) % 2 else .74
        vertices[k] = (q, n, uv, tuple(v * shade for v in c) if isinstance(c, tuple) else c * shade)
    p.loft(things, cane_dark, [(.168, .304, .218, .032), (.172, .322, .236, .036), (.186, .322, .236, .036), (.190, .300, .214, .030), (.176, .292, .206, .028)], 24)
    p.fan(things, 'e9dfc8', ((0, .172, 0), (0, 1, 0), (0, 0), .9), [((.146 * cos(t), .160 + .012 * sin(3 * t), .103 * sin(t)), (0, 1, 0), (0, 0), .8) for t in (tau * i / 12 for i in range(13))])
    p.board(things, cane, (-.080, .196, -.112), (-.080, .196, .112), .146, .012, .004, (0, 1, 0), .02, .1)
    p.board(things, cane, (.030, .205, .0), (.078, .325, .0), .222, .012, .004, (1, -.4, 0), .02, .1)
    p.sweep(things, cane_dark, [(0, .175 + .185 * sin(t), .118 * cos(t)) for t in (pi * i / 10 for i in range(11))], .020, .011, (1, 0, 0), 6)
    for z in (-.062, .062):
        p.board(things, '7a4a2a', (-.1555, .206, z), (-.1625, .120, z), .018, .005, .001, (1, 0, 0), .02)
    # A cloth hangs out of it, and the neck of a bottle.
    p.turned(things, '3f6149', .072, .110, -.052, [(.028, 0), (.028, .110), (.012, .150), (.0105, .195), (.013, .198), (.013, .210), (0, .211)], 9, .8, 1, False, False)
    vertices, _ = p.group[things]
    c, s = cos(.35), sin(.35)
    for k in range(first, len(vertices)):
        q, n, uv, col = vertices[k]
        vertices[k] = ((hx + q[0] * c + q[2] * s, q[1] + .012, hz - q[0] * s + q[2] * c), (n[0] * c + n[2] * s, n[1], -n[0] * s + n[2] * c), uv, col)

    # Two plates, a loaf on its board, and fruit.
    for x, z, extra in ((-.26, -.20, 0), (-.34, .17, 1)):
        p.turned(things, 'f1ede2', x, .014, z, [(.040, 0), (.052, .004), (.082, .014), (.086, .017), (.081, .018), (.050, .009), (0, .008)], 18, .85, 1, False, False)
        p.turned(things, mix(color, '30363a', .2), x, .0142, z, [(.0795, .0182), (.076, .0172)], 18, 1, 1, False, False)
        if extra:
            for i in range(3):
                t = i * tau / 3
                p.fruit(things, ('b8372c', 'c9553a', '8aa040')[i], x + .032 * cos(t), .052, z + .032 * sin(t), .029, .92, .2, count=7, rings=4)
        else:
            p.board(things, 'e7cf98', (x - .045, .034, z - .012), (x + .045, .034, z - .012), .060, .020, .006, (0, 1, 0), 0)
            p.board(things, 'c98f45', (x - .048, .049, z - .012), (x + .048, .049, z - .012), .066, .010, .004, (0, 1, 0), 0)
    p.board(things, '9a6d3f', (-.10, .024, .28), (.14, .024, .28), .130, .014, .005, (0, 1, 0), 0, .1)
    rows = []
    for i, x in enumerate((-.085, -.072, -.040, 0, .040, .072, .085)):
        r = (.012, .030, .038, .040, .038, .030, .012)[i]
        rows.append([((x, .034 + r * .80 * max(-.1, sin(t)) + .004, .28 + r * cos(t)), _safe_unit(((i - 3) * .12, sin(t), cos(t))), (0, 0), (1.12 if i % 2 and .8 < t < 2.4 else .90)) for t in (pi * k / 8 - .1 for k in range(9))])
    p.grid(things, 'c98d48', rows)
    for x, z in ((-.05, -.24), (.05, -.30)):
        p.turned(things, 'cfd9d2', x, .013, z, [(.024, 0), (.027, .004), (.031, .070), (.029, .071), (.026, .010), (0, .009)], 10, .85, 1, False, False)
    p.first(fringe)
    finish(p, stem, {'floor': [0, 0, 0]})


def planter(stem):
    """A thrown clay pot of summer flowers, for either side of a front door."""
    p = GardenPiece('Planter', 151)
    earth, paint = p.material('Soil', .95, base_color='4a3527'), p.paint('Planted', .72)
    p.part(earth, 'none')
    p.part(paint, 'none')
    rng = p.rng
    p.turned(earth, '4a3527', 0, .296, 0, [(.180, 0), (.120, .014), (.050, .020), (0, .022)], 16, 1, 1, False, False)
    clay, pale = 'b3694a', 'c98a68'
    p.turned(paint, mix(clay, '5d4a3c', .25), 0, 0, 0, [(.158, 0), (.190, .006), (.198, .020), (.192, .030), (.184, .022), (.120, .021)], 24, .62, .92, False, False)
    p.turned(paint, clay, 0, .020, 0, [(.128, 0), (.134, .006), (.150, .100), (.166, .195), (.172, .236), (.176, .240)], 24, .66, 1, False, False)
    p.turned(paint, pale, 0, .256, 0, [(.176, -.002), (.196, .000), (.203, .008), (.205, .040), (.212, .046), (.214, .058), (.206, .068), (.190, .068), (.182, .058), (.179, .030)], 24, .74, 1, False, False)
    # Two rings pressed into the clay while it turned.
    for y, r in ((.118, .1535), (.132, .1560)):
        p.turned(paint, mix(clay, pale, .5), 0, y, 0, [(r, 0), (r + .004, .003), (r + .004, .006), (r + .001, .009)], 24, .9, 1, False, False)
    top = .312
    for k, (tall, bloom) in enumerate(((.300, 'e06a55'), (.265, 'f0e6d8'), (.280, 'e06a55'), (.250, 'e7a13f'))):
        t = k * tau / 4 + .5
        r = 0 if k == 0 else .070
        p.plant(paint, r * cos(t), top, r * sin(t), tall, bloom, '5b8a45', 7, .030, .062)
    for k in range(7):
        t = k * tau / 7 + .2
        p.plant(paint, .125 * cos(t), top - .004, .125 * sin(t), rng.uniform(.130, .190), ('f0e6d8', 'd95f6e', 'e7a13f', 'e06a55')[k % 4], '6f9a4c', 6, .045, .054)
    for k in range(9):
        t = k * tau / 9 + .45
        r = (.055, .135, .105)[k % 3]
        p.plant(paint, r * cos(t), top - .006, r * sin(t), rng.uniform(.10, .17), None, ('6f9a4c', '55823f')[k % 2], 8, .055, .066)
    # Ivy spills over the rim: a runner with its leaves in pairs.
    for k in range(5):
        t = k * tau / 5 + .75
        drop = rng.uniform(.10, .19)
        run = [(.150, .310), (.196, .336), (.226, .310), (.226, .310 - drop * .5), (.216, .310 - drop)]
        path = [(r * cos(t + i * .05), y, r * sin(t + i * .05)) for i, (r, y) in enumerate(run)]
        p.tube(paint, '4a6b38', path, .0032, 3)
        for i in range(1, 5):
            x, y, z = path[i]
            for side in (-1, 1):
                a = t + side * .9
                size = .050 - .005 * i
                p.leaf(paint, ('5f8c48', '7ba35a')[(i + (side > 0)) % 2], (x, y, z), (x + cos(a) * size, y - .012 * i, z + sin(a) * size), size * .8)
    finish(p, stem, {'floor': [0, 0, 0], 'soil': [0, .31, 0]})


def yard_grill(stem):
    """A half-barrel charcoal grill on a timber trolley. The cook stands at -Z, so the lid is hinged on the other side."""
    p = GardenPiece('YardGrill', 161)
    iron, paint, wood = p.material('BenchDark', .5, .4, base_color='1c1f20'), p.paint('GrillPaint', .42), p.wood('GrillWood')
    enamel = p.paint('GrillEnamel', .36)
    # (A swatch is for the barrel and its lid: the grate, the trolley and its timber stay as they are.)
    for m, word in ((iron, 'none'), (paint, 'none'), (wood, 'none'), (enamel, 'body')):
        p.part(m, word)
    red, deep, steel = '9c3b2c', '6d2a22', 'b9beba'
    # Legs: two frames of square tube, a shelf of slats between them.
    for x in (-.235, .235):
        for z in (-.150, .150):
            p.sweep(iron, IRON, [(x, .012 if x > 0 else .060, z), (x, .30, z), (x, .560, z * .92)], .026, .026)
        p.sweep(iron, IRON, [(x, .215, -.150), (x, .215, .150)], .022, .022, (0, 1, 0))
        p.sweep(iron, IRON, [(x, .548, -.138), (x, .548, .138)], .022, .022, (0, 1, 0))
    for i in range(5):
        z = (i - 2) * .064
        p.board(wood, mix(TIMBER, TIMBER_PALE, .2 + .2 * (i % 3)), (-.265, .236, z), (.265, .236, z), .056, .018, .004, (0, 1, 0), .08, .08)
    # The wheels, on the side the handle is not.
    p.tube(iron, IRON, [(-.235, .062, -.185), (-.235, .062, .185)], .008, 6)
    for s in (-1, 1):
        z = s * .182
        prof = [(0, .010), (.020, .012), (.024, .005), (.044, .005), (.047, .014), (.058, .013), (.062, 0), (.058, -.013), (0, -.013)]
        rows = []
        for j, (r, d) in enumerate(prof):
            a, b = prof[max(0, j - 1)], prof[min(len(prof) - 1, j + 1)]
            rows.append([((-.235 + r * cos(t), .062 + r * sin(t), z + s * d), _safe_unit((-(b[1] - a[1]) * cos(t), -(b[1] - a[1]) * sin(t), s * (b[0] - a[0])), (0, 0, s)), (0, 0), 1) for t in (tau * i / 16 for i in range(17))])
        p.grid(paint, '8b8f8a', rows[:4])
        p.grid(paint, '2b2d2d', rows[3:])

    def shell(mat, color, radius, cy, cz, turn, half, light, seen=1, n=14):
        """Half a barrel along X, open toward turn; seen = 1 outside, -1 inside."""
        rows = []
        for x in (-half, -half + .006, half - .006, half) if seen > 0 else (-half, half):
            edge = seen > 0 and abs(x) == half
            r = radius - (.006 if edge else 0)
            row = []
            for i in range(n + 1):
                t = turn + pi / 2 + pi * i / n
                c, d = cos(t), sin(t)
                row.append(((x, cy + r * d, cz + r * c), _safe_unit(((1 if x > 0 else -1) * (.9 if edge else 0), seen * d, seen * c)), (x, i / n), light(i / n)))
            rows.append(row)
        p.grid(mat, color, rows)

    def end(mat, color, radius, cy, cz, turn, x, face, light, n=14):
        ring = [((x, cy + radius * sin(t), cz + radius * cos(t)), (face, 0, 0), (0, 0), light) for t in (turn + pi / 2 + pi * i / n for i in range(n + 1))]
        p.fan(mat, color, ((x, cy, cz), (face, 0, 0), (0, 0), light), ring + ring[:1])
    half, radius, cy = .262, .180, .735
    # The trough: open upward. Its ends, its soot inside, a rolled lip.
    shell(enamel, red, radius, cy, 0, pi / 2, half, lambda t: .66 + .34 * abs(2 * t - 1))
    shell(paint, '2a2624', radius - .008, cy, 0, pi / 2, half - .006, lambda t: .7 + .3 * abs(2 * t - 1), -1)
    for s in (-1, 1):
        end(enamel, red, radius - .006, cy, 0, pi / 2, s * half, s, .86)
        end(paint, '2a2624', radius - .008, cy, 0, pi / 2, s * (half - .008), -s, .8)
    lip = [(-half, -radius), (half, -radius), (half, radius), (-half, radius)]
    p.tube(enamel, deep, [(x, cy + .002, z) for x, z in lip + lip[:1]], .0075, 6)
    # Charcoal, grey on top, some of it alight, under the bars.
    for i in range(7):
        for j in range(4):
            x, z = (i - 3) * .068 + p.rng.uniform(-.012, .012), (j - 1.5) * .070 + p.rng.uniform(-.012, .012)
            p.fruit(paint, ('3a3533', '8d8680', 'c2532b', '4a4441')[(i * 3 + j * 5) % 4], x, cy - .055 + p.rng.uniform(-.01, .008), z, .034, .72, 0, (.2, .1), 5, 3)
    for i in range(15):
        x = (i - 7) * .0345
        p.tube(iron, IRON, [(x, cy + .004, -radius + .004), (x, cy + .004, radius - .004)], .0038, 4)
    for z in (-.10, .10):
        p.tube(iron, IRON, [(-half + .01, cy - .002, z), (half - .01, cy - .002, z)], .0045, 4)
    # The lid, thrown back on its hinges, open toward the cook.
    ly, lz, turn = cy + .186, .128, pi * 1.06
    shell(enamel, red, radius, ly, lz, turn, half, lambda t: .78 + .22 * sin(pi * t))
    shell(paint, '37302d', radius - .008, ly, lz, turn, half - .006, lambda t: .72 + .2 * sin(pi * t), -1)
    for s in (-1, 1):
        end(enamel, red, radius - .006, ly, lz, turn, s * half, s, .9)
        end(paint, '37302d', radius - .008, ly, lz, turn, s * (half - .008), -s, .8)
    rim = [(ly + radius * sin(turn + a), lz + radius * cos(turn + a)) for a in (pi / 2, 3 * pi / 2)]
    p.tube(enamel, deep, [(-half, *rim[0]), (half, *rim[0]), (half, *rim[1]), (-half, *rim[1]), (-half, *rim[0])], .0075, 6)
    for x in (-.17, .17):
        p.sweep(iron, IRON, [(x, cy - .03, radius + .004), (x, cy + .012, radius + .012), (x, cy + .050, radius + .010)], .034, .010)
    # A thermometer and the lid's handle, now at the back.
    grip = [(ly + (radius + d) * sin(turn + pi), lz + (radius + d) * cos(turn + pi)) for d in (-.002, .036)]
    for x in (-.11, .11):
        p.tube(paint, steel, [(x, *grip[0]), (x, *grip[1])], .006, 6)
    p.board(wood, TIMBER, (-.135, *grip[1]), (.135, *grip[1]), .026, .022, .007, (0, 1, 0), .08, .08)
    # A side board to work on, with tongs on its hooks, and a vent in the other end.
    for i in range(3):
        x = half + .022 + i * .046
        p.board(wood, mix(TIMBER, TIMBER_PALE, .3 + .2 * (i % 2)), (x, cy - .012, -.150), (x, cy - .012, .150), .042, .018, .004, (0, 1, 0), .08, .08)
    for z in (-.105, .105):
        p.sweep(iron, IRON, [(half - .002, cy - .100, z), (half + .060, cy - .050, z), (half + .125, cy - .026, z)], .020, .012, (0, 0, 1))
    p.tube(paint, steel, [(half + .138, cy - .004, -.060), (half + .142, cy - .020, -.060), (half + .144, cy - .250, -.050), (half + .144, cy - .268, -.050)], .0045, 5)
    p.tube(paint, steel, [(half + .138, cy - .004, -.076), (half + .142, cy - .020, -.076), (half + .144, cy - .250, -.090), (half + .144, cy - .268, -.082)], .0045, 5)
    # A bag of charcoal on the shelf.
    bag = [(.246, .190, .150, .03), (.260, .204, .164, .035), (.350, .200, .160, .035), (.420, .182, .130, .03), (.446, .186, .060, .02), (.462, .190, .040, .015)]
    rows = p.loft(paint, 'c9a97c', bag, 16, lambda q: .74 + .26 * min(1, (q[1] - .246) / .08))
    p.lid(paint, 'a88960', rows[-1], .462)
    p.board(paint, '3d5a4c', (-.070, .335, -.0835), (.070, .335, -.0835), .003, .090, .001, (0, 1, 0), 0)
    # Its middle, side board included, stands where the old grill's did.
    for vertices, _ in p.groups[p.name].values():
        vertices[:] = [((q[0] - .07, *q[1:]), *rest) for q, *rest in vertices]
    finish(p, stem, {'floor': [0, 0, 0], 'grate': [-.07, cy + .008, 0], 'use': [-.07, cy, -radius]})


MADE = {
    'planter': planter,
    'grill': yard_grill,
    'bench': park_bench,
    'yard-bench': lambda s: slat_seat(s, 'YardBench', .59, -.21, .21, .86, 'efece3', 'YardPaint', True, 43),
    'garden-bench': lambda s: slat_seat(s, 'GardenBench', .68, -.25, .25, .92, mix(TIMBER, TIMBER_PALE, .5), 'GardenTeak', False, 47),
    'patio-table': patio_table, 'mailbox': mailbox, 'curb-bin': curb_bin, 'planting-bed': planting_bed, 'flower-bed': flower_bed,
    'garden-lantern': garden_lantern, **{stem: picnic_blanket for stem in BLANKETS},
}

if __name__ == '__main__':
    for name in sys.argv[1:] or MADE:
        MADE[name](name)
