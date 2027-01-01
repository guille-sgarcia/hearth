"""The pieces a house has one of: the two desks, the open bookshelf, the basin vanity, the linen column, the larder and
the plain chair.

Joints are dark gaps of seven millimetres or more and edges rounds of eight: thinner ones come and go as dots from
where one plays (see rowan.py).

Run from repo root: python3 -B art/fittings/rooms.py
"""
from math import sin, cos, pi, tau, exp
from random import Random
from furn import (
    FurnPiece, write_contract, unit,
    BRASS, BRASS_DARK, BRASS_HI,
    WALNUT, WALNUT_LIGHT, WALNUT_DARK,
    OAK, OAK_LIGHT, OAK_DARK,
    WHITE, CREAM, LINEN,
)

SOURCE = 'art/fittings/rooms.py'
WALNUTS = (WALNUT_DARK, WALNUT, WALNUT_LIGHT)
OAKS = (OAK_DARK, OAK, OAK_LIGHT)
PAPER = 'f0e6cd'


def framed(p, m, tones, x, y, z, w, h, stile=.052, deep=.022, raised=True):
    """A door or an end: stiles and rails over a field in shade, and on it a raised panel. z is the back of it."""
    dark, mid, light = tones
    b = p.box
    b(m, dark, x, y, z + .005, w - .016, h - .016, .010)
    for s in (-1, 1):
        b(m, mid, x + s * (w - stile) / 2, y, z + deep / 2, stile, h, deep, .008, upright=True)
        b(m, mid, x, y + s * (h - stile) / 2, z + deep / 2 - .0005, w - 2 * stile + .010, stile, deep - .001, .008)
    if raised:
        b(m, light, x, y, z + .011, w - 2 * stile - .020, h - 2 * stile - .020, .014, .009, upright=True)


def drawer(p, m, tones, x, y, z, w, h, deep=.022):
    dark, mid, light = tones
    p.box(m, mid, x, y, z + deep / 2, w, h, deep, .008)
    if h > .07:
        p.box(m, light, x, y, z + deep - .003, w - .044, h - .044, .014, .008)


def knob(p, m, x, y, z, r=.0155):
    p.turn(m, BRASS_DARK, x, y, z, [(r + .002, 0), (r + .002, .003), (.0065, .005)], 12)
    p.turn(m, BRASS_HI, x, y, z + .004, [(.0065, 0), (.0065, .009), (r, .016), (r, .022), (r * .6, .027), (0, .028)], 12)


def square_leg(p, m, tones, x, z, top, wide, foot, brass=None):
    """A square leg that tapers below its block, on a brass shoe."""
    dark, mid, light = tones
    low = .045 if brass else 0
    rows, h = [], [low, top - .13, top - .115, top]
    half = [foot / 2, wide / 2 - .003, wide / 2, wide / 2]
    c = .22
    ring = [(-1, -1 + c), (-1, 1 - c), (-1 + c, 1), (1 - c, 1), (1, 1 - c), (1, -1 + c), (1 - c, -1), (-1 + c, -1)]
    for a, q in zip(ring, ring[1:] + ring[:1]):
        n = unit((a[0] + q[0], 0, a[1] + q[1]))
        p.grid(m, mid, [[((x + e[0] * r, y, z + e[1] * r), n, (y * 2, (e[0] + e[1]) * r * 2), .84 + .16 * (y / top)) for y, r in zip(h, half)] for e in (a, q)], True)
    if brass:
        p.turned(brass, BRASS, x, 0, z, [(foot * .46, 0), (foot * .56, .006), (foot * .62, .040), (foot * .70, .046)], count=12)


def facing(p, m, tone, rows):
    """A sheet whose corners know which way it looks: the triangles are wound to it."""
    def minus(a, c): return [q - t for q, t in zip(a, c)]
    votes = 0
    for upper, lower in zip(rows, rows[1:]):
        for i in range(1, len(upper)):
            (a, n, _, _), c, d = upper[i - 1], upper[i][0], lower[i - 1][0]
            u, v = minus(c, a), minus(d, a)
            votes += sum(q * t for q, t in zip(n, (u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0])))
    p.grid(m, tone, rows, votes < 0)


def leaf(p, m, tone, at, yaw, droop, size):
    """A pointed leaf, folded along its middle, seen from both sides."""
    c, s = cos(yaw), sin(yaw)
    def spot(along, side, up): return (at[0] + along * c - side * s, at[1] + up, at[2] + along * s + side * c)
    a, tip = spot(0, 0, 0), spot(size, 0, -droop * size)
    for side in (-1, 1):
        q = spot(size * .42, side * size * .36, size * .10 - droop * size * .3)
        n = unit((-side * -s * .35, 1, -side * c * .35))
        for face in (1, -1):
            facing(p, m, tone, [[(a, tuple(face * k for k in n), (0, 0), .86), (q, tuple(face * k for k in n), (1, 0), 1)],
                                [(tip, tuple(face * k for k in n), (0, 1), .95), (tip, tuple(face * k for k in n), (0, 1), .95)]])


def volumes(p, books, x0, x1, base, back, seed, tall=(.20, .29)):
    """A row of books from x0 to x1: a rounded spine with two bands, boards that stand over the leaves."""
    rng = Random(seed)
    dyes = ['8c3f33', '2f5560', 'c08a3c', '54683f', '6a4058', '34506e', 'a85f35', '3f5a4c', 'd8c49a', '7a2f35', '4d4a63', '9c7a3e']
    last, x = None, x0
    while x1 - x > .024:
        w = min(rng.uniform(.024, .050), x1 - x)
        h, d = rng.uniform(*tall), rng.uniform(.140, .185)
        dye = rng.choice([c for c in dyes if c != last])
        last, m = dye, x + w / 2
        shade = rng.uniform(.9, 1.0)
        front = back + d
        for s in (-1, 1):
            p.box(books, dye, m + s * (w / 2 - .0022), base + h / 2, back + d / 2 - .003, .0044, h, d - .006)
        p.box(books, PAPER, m, base + h / 2 - .003, back + d / 2 - .005, w - .008, h - .012, d - .012)
        def spine(y0, y1, tone, out):
            rows = []
            for y in (y0, y1):
                rows.append([((m + w / 2 * sin(a), y, front - .008 + out + .010 * cos(a)), (sin(a) * .8, 0, cos(a)), (.2, y), shade) for a in (-pi / 2, -.8, 0, .8, pi / 2)])
            p.grid(books, tone, rows)
        spine(base, base + h, dye, 0)
        band = rng.choice(('e4c47e', 'efe2c0', 'd9b25e'))
        spine(base + h * .80, base + h * .80 + .010, band, .0015)
        if rng.random() < .6:
            spine(base + h * .18, base + h * .18 + .010, band, .0015)
        if rng.random() < .5 and w > .030:
            spine(base + h * .46, base + h * .68, rng.choice(('2b2a2c', 'efe2c0', '5b2a26')), .0015)
        x += w + .0015
    return x


def lying(p, books, x, y, z, set_):
    """Books on their sides, each turned a little."""
    for dye, w, h, d, yaw in set_:
        p.book(books, books, dye, x, y, z, w, h, d, yaw, PAPER)
        y += h
    return y


def house_desk():
    """The desk of the player's first house (1.15 x 0.62 m, top at 0.65): a walnut kneehole table with three drawers."""
    p = FurnPiece('house_desk')
    b = p.box
    wood = p.material('DeskTimber', .46, relief='oak', diffuse='grain', base_color=WALNUT_LIGHT)
    brass = p.material('Brass', .29, .68, base_color=BRASS_HI)
    bits = p.material('DeskBits', .62)
    p.part(wood, 'wood')
    p.part(bits, 'none')
    mid, top = -.050, .650
    for s in (-1, 1):
        for z in (mid - .245, mid + .245):
            square_leg(p, wood, WALNUTS, s * .520, z, top - .026, .058, .034, brass)
        # The ends, and a drawer on either side of the knees.
        b(wood, WALNUT, s * .522, .560, mid, .022, .128, .440, .006)
        b(wood, WALNUT_DARK, s * .345, .560, mid, .310, .120, .470)
        drawer(p, wood, WALNUTS, s * .345, .560, mid + .234, .286, .116)
        p.cup_pull(brass, BRASS_HI, s * .345, .562, mid + .255, w=.086, h=.032, d=.022)
        b(wood, WALNUT, s * .192, .560, mid + .232, .018, .128, .030, .006)
    b(wood, WALNUT, 0, .560, mid - .250, .990, .128, .020, .006)
    b(wood, WALNUT_DARK, 0, .598, mid, .380, .044, .460)
    drawer(p, wood, WALNUTS, 0, .598, mid + .234, .356, .046)
    for s in (-1, 1):
        knob(p, brass, s * .085, .598, mid + .254, .011)
    # The top: two boards between clamped ends, with a rounded edge.
    b(wood, WALNUT_DARK, 0, top - .030, mid, 1.110, .010, .580)
    b(wood, WALNUT_LIGHT, 0, top - .013, mid, 1.150, .026, .620, .011)
    for s in (-1, 1):
        b(wood, WALNUT, s * .500, top - .0005, mid, .008, .002, .600)
    # A leather writing pad, and what has been left out: two books, a pot of pencils, a letter.
    b(bits, '5d3a30', -.060, top + .002, mid + .085, .460, .004, .320, .0015)
    b(bits, '7a4f3e', -.060, top + .003, mid + .085, .424, .004, .284, .0015)
    b(bits, 'f2ead6', -.110, top + .006, mid + .090, .150, .002, .210)
    for k in range(6):
        b(bits, '8b8f94', -.110 - .008 * (k % 2), top + .0073, mid + .020 + k * .024, .112 - .016 * (k % 3), .001, .008)
    lying(p, bits, .300, top, mid - .020, (('3a5f68', .215, .030, .155, .06), ('b0643a', .180, .026, .135, -.16)))
    p.turned(bits, '4f7d78', -.430, top, mid - .190, [(.030, 0), (.036, .006), (.036, .070), (.039, .086), (.033, .086), (.031, .020)], count=16, close_top=False)
    for k, (tone, a) in enumerate((('d9a23f', .4), ('b04a3a', 2.1), ('3f6b8c', 3.9), ('dcd2b8', 5.2))):
        x, z = -.430 + .012 * cos(a), mid - .190 + .012 * sin(a)
        p.tube(bits, tone, [(x, top + .012, z), (x + .016 * cos(a), top + .150 + .008 * k, z + .016 * sin(a))], .0045, 6)
    path = 'public/models/props/home/house-desk.glb'
    p.save(path, dict(hearth_kind='prop'), lead=brass)
    write_contract(path, SOURCE, 'furniture', 'home/house-desk', contacts={'floor': [0, 0, mid], 'top': [0, top, mid]})


def kit_desk():
    """The kit's writing desk (1.08 x 0.56 m, top at 0.74): a chest of three drawers, and a turned pair of legs."""
    p = FurnPiece('Desk.kit')
    b = p.box
    wood = p.material('DeskTimber', .46, relief='oak', diffuse='grain', base_color=OAK_LIGHT)
    brass = p.material('Brass', .29, .68, base_color=BRASS_HI)
    bits = p.material('DeskBits', .62)
    p.part(wood, 'wood')
    p.part(bits, 'none')
    top = .740
    b(wood, OAK_DARK, -.300, .030, -.012, .400, .060, .430)
    b(wood, OAK_DARK, -.300, .380, 0, .404, .650, .470)
    for s in (-1, 1):
        for z in (-.215, .215):
            b(wood, OAK, -.300 + s * .207, .386, z, .026, .654, .050, .008, upright=True)
        for y in (.092, .680):
            b(wood, OAK, -.300 + s * .207, y, 0, .024, .066, .390, .006)
        b(wood, OAK_LIGHT, -.300 + s * .205, .386, 0, .016, .500, .360, .008)
    b(wood, OAK, -.300, .074, .002, .440, .030, .492, .010)
    for y, h in ((.186, .190), (.388, .190), (.586, .184)):
        drawer(p, wood, OAKS, -.300, y, .232, .360, h)
        p.cup_pull(brass, BRASS_HI, -.300, y + .006, .254, w=.096, h=.034, d=.022)
    # The open side: two turned legs, a stretcher, and a rail under the top.
    for z in (-.220, .220):
        b(wood, OAK, .480, .645, z, .054, .140, .054, .008, upright=True)
        p.turned(wood, OAK_LIGHT, .480, 0, z, [(.016, 0), (.021, .010), (.018, .050), (.014, .066), (.021, .080), (.026, .300), (.029, .460), (.020, .510), (.029, .530), (.029, .545), (.019, .560), (.025, .580)], count=14, shade_lo=.82)
    p.turned(brass, BRASS, .480, 0, .220, [(.018, 0), (.0225, .004), (.0215, .030), (.0185, .034)], count=14)
    p.turned(brass, BRASS, .480, 0, -.220, [(.018, 0), (.0225, .004), (.0215, .030), (.0185, .034)], count=14)
    b(wood, OAK, .480, .180, 0, .024, .030, .420, .008)
    b(wood, OAK, .480, .672, 0, .022, .078, .400, .006)
    b(wood, OAK, .190, .672, -.222, .560, .078, .022, .006)
    b(wood, OAK_DARK, .190, .690, 0, .560, .036, .430)
    drawer(p, wood, OAKS, .183, .686, .214, .530, .050)
    for s in (-1, 1):
        knob(p, brass, .183 + s * .120, .686, .234, .011)
    b(wood, OAK_DARK, 0, .715, 0, 1.030, .010, .520)
    b(wood, OAK_LIGHT, 0, .728, 0, 1.080, .024, .560, .010)
    # A gallery along the back.
    b(wood, OAK, 0, .753, -.266, 1.050, .034, .020, .008)
    b(bits, '3f5d55', .080, .7412, .020, .520, .0036, .330, .0015)
    b(bits, '587a70', .080, .7422, .020, .484, .0036, .294, .0015)
    path = 'src/building/assets/desk.glb'
    p.save(path, dict(hearth_kind='prop'), lead=brass)
    write_contract(path, SOURCE, 'furniture', 'desk', contacts={'floor': [0, 0, 0], 'top': [0, top, 0]})


def bookshelf():
    """The open bookshelf of three houses and the shop (0.98 x 0.36 x 1.80 m): four bays of books and what stands among them."""
    p = FurnPiece('bookshelf')
    b = p.box
    wood = p.material('ShelfTimber', .48, relief='oak', diffuse='grain', base_color=OAK_LIGHT)
    brass = p.material('Brass', .29, .68, base_color=BRASS_HI)
    books = p.material('ShelfBooks', .78)
    p.part(wood, 'wood')
    p.part(books, 'none')
    b(wood, OAK_DARK, 0, .035, -.006, .930, .070, .320)
    b(wood, OAK, 0, .082, 0, .980, .026, .360, .010)
    b(wood, OAK_DARK, 0, .920, -.158, .900, 1.660, .012)
    for s in (-1, 1):
        b(wood, OAK, s * .450, .920, -.004, .034, 1.660, .324, .008, upright=True)
        # Each front post has a bead down its middle and a block at either end.
        b(wood, OAK_LIGHT, s * .450, .920, .160, .046, 1.650, .018, .008, upright=True)
        for y in (.136, 1.700):
            b(wood, OAK, s * .450, y, .166, .054, .082, .020, .008)
    levels = (.104, .520, .936, 1.330)
    for y in levels[1:]:
        b(wood, OAK_LIGHT, 0, y - .013, -.002, .872, .026, .312, .009)
    b(wood, OAK_DARK, 0, 1.738, 0, .900, .030, .316)
    b(wood, OAK, 0, 1.746, .150, .890, .040, .018, .008)
    b(wood, OAK, 0, 1.764, 0, .950, .020, .344, .008)
    b(wood, OAK_LIGHT, 0, 1.786, 0, .980, .028, .360, .012)
    back = -.090
    # From the floor up: big books and a box of papers; a full row; a row, a bowl and a picture; a row and a trailing plant.
    volumes(p, books, -.425, .090, levels[0], back, 11, (.26, .345))
    b(books, '8a6a45', .270, levels[0] + .085, .010, .270, .170, .220, .010)
    b(books, 'a07f55', .270, levels[0] + .160, .010, .284, .040, .234, .010)
    b(brass, BRASS_HI, .270, levels[0] + .080, .1215, .074, .034, .004, .0015)
    b(books, 'f0e6cd', .270, levels[0] + .080, .1235, .054, .020, .003)
    volumes(p, books, -.425, .180, levels[1], back, 5, (.235, .325))
    top = lying(p, books, .310, levels[1], .020, (('7a2f35', .225, .038, .165, .05), ('34506e', .205, .030, .150, -.10), ('c08a3c', .180, .028, .140, .12)))
    p.turned(books, '5f8f88', .310, top, .020, [(.022, 0), (.040, .010), (.046, .034), (.030, .062), (.018, .074), (.022, .086)], count=16)
    b(books, '6b4a2c', -.330, levels[2] + .100, -.030, .150, .195, .016, .006, .0)
    b(books, 'efe2c0', -.330, levels[2] + .100, -.020, .122, .167, .006)
    b(books, '86a7a6', -.330, levels[2] + .130, -.0165, .090, .070, .003)
    b(books, '6f8a50', -.330, levels[2] + .075, -.0165, .090, .046, .003)
    p.turn(books, 'e0b05a', -.305, levels[2] + .140, -.016, [(.012, 0), (.012, .002), (0, .0022)], 12)
    p.turned(books, 'd6c3a0', -.160, levels[2], .020, [(.034, 0), (.040, .008), (.070, .034), (.078, .052), (.073, .052), (.040, .016), (0, .014)], count=20)
    for k, tone in enumerate(('b04a3a', 'c98a35', '8a9a4a')):
        a = 2.1 * k
        p.turned(books, tone, -.160 + .028 * cos(a), levels[2] + .030, .020 + .028 * sin(a), [(.008, 0), (.026, .012), (.029, .028), (.020, .046), (0, .052)], count=12)
    volumes(p, books, -.040, .425, levels[2], back, 23, (.215, .305))
    volumes(p, books, -.425, .060, levels[3], back, 31, (.225, .315))
    # Two brass ends hold the upper row; the pot stands beside it.
    b(brass, BRASS, .070, levels[3] + .055, .020, .010, .110, .100, .004)
    b(brass, BRASS, .105, levels[3] + .005, .020, .070, .008, .100, .003)
    x, z, y = .285, .020, levels[3]
    p.turned(books, 'b8694a', x, y, z, [(.046, 0), (.062, .085), (.070, .088), (.070, .112), (.060, .112)], count=18, shade_lo=.8)
    p.turned(books, '4a3526', x, y + .100, z, [(.060, 0), (0, .004)], count=14, close_bottom=False)
    rng = Random(4)
    # A mound of leaves, and three stems that hang over the front of the shelf.
    greens = ('6f9450', '86aa5c', '5b8042', '78a052')
    for k in range(26):
        a, up = 2.4 * k, 1 - k / 26
        r = .018 + .050 * (1 - up)
        leaf(p, books, greens[k % 4], (x + r * cos(a), y + .116 + .070 * up, z + r * sin(a)), a + rng.uniform(-.3, .3), .25 + .7 * (1 - up), rng.uniform(.050, .068))
    for px, drop in ((-.055, .175), (.010, .250), (.060, .120)):
        path = [(x + px * .6, y + .118, z + .050), (x + px, y + .128, z + .090), (x + px * 1.15, y + .070, z + .135), (x + px * 1.2, y + .118 - drop, z + .150)]
        p.tube(books, '5c7a42', path, .004, 5)
        for j in range(7):
            t = .8 + 2.2 * j / 6
            i = min(2, int(t))
            q = tuple(u + (v - u) * (t - i) for u, v in zip(path[i], path[i + 1]))
            leaf(p, books, greens[(j + k) % 4], q, pi / 2 + (-1 if j % 2 else 1) * .9, .8, .040)
    path = 'public/models/props/living/bookshelf.glb'
    p.save(path, dict(hearth_id='bookshelf', hearth_kind='living'), lead=brass)
    write_contract(path, SOURCE, 'furniture', 'living/bookshelf', contacts={'floor': [0, 0, 0], 'top': [0, 1.8, 0]})


def vanity():
    """The basin vanity (1.06 x 0.57 m, slab at 0.90): an oval bowl let into stone over a framed oak cupboard."""
    p = FurnPiece('basin_vanity')
    b = p.box
    oak = p.material('VanityOak', .46, relief='oak', diffuse='grain', base_color=OAK_LIGHT)
    stone = p.material('WarmStone', .30, base_color='eee6d6')
    china = p.material('Porcelain', .16, base_color='f5f1e6')
    brass = p.material('Brass', .29, .68, base_color=BRASS_HI)
    water = p.material('BathWater', .08, 0, .55, base_color='9fc9c8')
    p.part(oak, 'wood')
    p.part(stone, 'none')
    p.part(china, 'body')
    p.part(water, 'none')
    back, face = -.270, .225
    mid, deep = (back + face) / 2, face - back
    b(oak, OAK_DARK, 0, .045, mid - .020, .940, .090, deep - .060)
    b(oak, OAK_DARK, 0, .420, mid, .980, .660, deep - .010)
    b(oak, OAK, 0, .100, mid + .004, 1.016, .030, deep + .028, .010)
    for s in (-1, 1):
        for z in (back + .030, face - .030):
            b(oak, OAK, s * .492, .462, z, .030, .700, .060, .008, upright=True)
        for y in (.150, .772):
            b(oak, OAK, s * .492, y, mid, .028, .074, deep - .110, .006)
        b(oak, OAK_LIGHT, s * .489, .462, mid, .018, .510, deep - .150, .009)
        b(oak, OAK, s * .484, .462, face + .006, .040, .700, .026, .008, upright=True)
    # A shallow drawer's front over each door; the plumbing is behind them.
    for s in (-1, 1):
        drawer(p, oak, OAKS, s * .231, .760, face, .448, .100)
        knob(p, brass, s * .231, .760, face + .024)
        framed(p, oak, OAKS, s * .231, .412, face, .448, .572, .058)
        b(brass, BRASS_DARK, s * .040, .470, face + .022, .020, .090, .004, .0015)
        knob(p, brass, s * .040, .484, face + .024)
        for y in (.210, .612):
            b(brass, BRASS, s * .459, y, face + .016, .012, .056, .016, .004)
    # The slab: cut round the bowl.
    w, z0, z1, top, n = .530, -.299, .270, .900, 48
    def oval(k, r, q=1.0):
        a = tau * k / n
        return r * .205 * cos(a), -.024 + r * .149 * sin(a) * q
    def outer(k):
        a = tau * k / n
        c, s = cos(a), sin(a)
        t = min((w / abs(c)) if abs(c) > 1e-6 else 9, ((z1 if s > 0 else -z0) / abs(s)) if abs(s) > 1e-6 else 9)
        return c * t, s * t
    flat = lambda q, y=top: (q[0], y, q[1])
    corners = [(w, z1), (-w, z1), (-w, z0), (w, z0)]
    rim = []
    for k in range(n + 1):
        q = outer(k)
        near = min(corners, key=lambda c: (c[0] - q[0]) ** 2 + (c[1] - q[1]) ** 2)
        # (The corner itself belongs to the slab: the nearest ray goes to it.)
        rays = min(range(n), key=lambda j: (outer(j)[0] - near[0]) ** 2 + (outer(j)[1] - near[1]) ** 2)
        rim.append(near if rays == k % n else q)
    inset = lambda q: (max(-w + .010, min(w - .010, q[0])), max(z0 + .010, min(z1 - .010, q[1])))
    up = (0, 1, 0)
    p.grid(stone, 'eee6d6', [[(flat(oval(k, 1.0)), up, (k / 8, 0), .97) for k in range(n + 1)],
                             [(flat(oval(k, 1.22)), up, (k / 8, .1), 1) for k in range(n + 1)],
                             [(flat(inset(q)), up, (k / 8, 1), 1) for k, q in enumerate(rim)]])
    b(stone, 'eee6d6', 0, top - .0275, (z0 + z1) / 2, 2 * w, .055, z1 - z0, .010)
    # (The box gives the slab its edge; its own top is under the cut one and is taken out below.)
    v, i = p.group[stone]
    keep = []
    for a in range(0, len(i), 3):
        t = [v[j] for j in i[a:a + 3]]
        big = max(q[0][0] for q in t) - min(q[0][0] for q in t) > .9 and max(q[0][2] for q in t) - min(q[0][2] for q in t) > .5
        if not (big and all(q[0][1] > top - .001 for q in t)):
            keep.extend(i[a:a + 3])
    p.group[stone] = (v, keep)
    b(stone, 'e6dcc8', 0, top + .049, z0 + .012, 2 * w - .020, .102, .024, .008)
    # The bowl: a rolled rim on the stone, and a wall that goes down to the waste.
    rows = []
    prof = [(1.10, top), (1.10, top + .006), (1.05, top + .011), (.99, top + .007), (.95, top - .012), (.88, top - .055), (.70, top - .100), (.40, top - .124), (.10, top - .130)]
    for k, (r, y) in enumerate(prof):
        r0, y0 = prof[max(0, k - 1)]
        r1, y1 = prof[min(len(prof) - 1, k + 1)]
        nr, ny = y1 - y0, -(r1 - r0) * .17
        row = []
        for j in range(n + 1):
            x, z = oval(j, r)
            a = tau * j / n
            row.append(((x, y, z), unit((nr * cos(a), ny, nr * sin(a))), (j / n, r), 1 - .22 * max(0, top - y) / .13))
        rows.append(row)
    p.grid(china, 'f5f1e6', rows, True)
    b(china, 'f5f1e6', 0, top - .140, -.024, .100, .030, .080, .010)
    p.grid(water, WHITE, [[((0, .842, -.024), up, (0, 0), 1) for j in range(25)],
                          [((.205 * .87 * cos(tau * j / 24), .842, -.024 + .149 * .87 * sin(tau * j / 24)), up, (j / 24, 1), 1) for j in range(25)]], True)
    p.turned(brass, BRASS, 0, top - .129, -.024, [(.022, 0), (.022, .004), (.014, .006)], count=14)
    # A swan-necked tap between two cross handles.
    z = -.222
    p.turned(brass, BRASS, 0, top, z, [(.030, 0), (.030, .005), (.020, .012), (.016, .030), (.0135, .050)], count=18)
    p.tube(brass, BRASS_HI, [(0, top + .040, z), (0, top + .095, z), (0, top + .122, z + .014), (0, top + .132, z + .045), (0, top + .124, z + .085), (0, top + .098, z + .108), (0, top + .076, z + .112)], .0105, 12)
    for s in (-1, 1):
        x = s * .100
        p.turned(brass, BRASS, x, top, z, [(.026, 0), (.026, .005), (.014, .012), (.012, .030), (.018, .038), (.018, .048), (0, .052)], count=14)
        for a, c in ((.056, .0125), (.0125, .056)):
            b(brass, BRASS_HI, x, top + .043, z, a, .0115, c, .0045)
    # Beside the bowl: a cake of soap in its dish, and a beaker.
    p.turned(china, 'f5f1e6', .360, top, -.100, [(.040, 0), (.052, .006), (.058, .016), (.052, .016), (.036, .008), (0, .007)], count=20)
    b(china, 'e9c4ae', .360, top + .018, -.100, .062, .022, .042, .009)
    p.turned(china, 'dfe8e2', -.380, top, -.130, [(.026, 0), (.030, .006), (.033, .090), (.029, .090), (.026, .010), (0, .010)], count=18)
    for tone, a in (('5f8f88', .9), ('c8694e', 2.5)):
        x, zz = -.380, -.130
        p.tube(china, tone, [(x - .010 * cos(a), top + .014, zz - .010 * sin(a)), (x + .024 * cos(a), top + .150, zz + .024 * sin(a))], .0045, 6)
        b(china, WHITE, x + .024 * cos(a), top + .152, zz + .024 * sin(a), .010, .026, .012, .003)
    path = 'public/models/props/bathroom/basin-vanity.glb'
    p.save(path, dict(hearth_id='basin-vanity', hearth_label='Basin vanity', hearth_kind='bathroom', hearth_mount='floor'), lead=brass)
    write_contract(path, SOURCE, 'furniture', 'bathroom/basin-vanity', contacts={'floor': [0, 0, 0], 'bowl': [0, .842, -.024], 'top': [.36, .9, .1]})


def linen_column():
    """0.50 x 0.40 x 1.20 m: a drawer, an open shelf of towels and a panelled door."""
    p = FurnPiece('linen_column')
    b = p.box
    oak = p.material('ColumnOak', .46, relief='oak', diffuse='grain', base_color=OAK_LIGHT)
    brass = p.material('Brass', .29, .68, base_color=BRASS_HI)
    towel = p.material('Towel', .95, relief='linen', base_color='eadfc9')
    p.part(oak, 'wood')
    p.part(towel, 'cloth')
    back, face, w = -.198, .158, .470
    mid, deep = (back + face) / 2, face - back
    for s in (-1, 1):
        for z in (back + .040, face - .036):
            p.turned(oak, OAK_DARK, s * .195, 0, z, [(.016, 0), (.022, .008), (.030, .036), (.024, .050), (.032, .060), (.032, .070)], count=14, shade_lo=.8)
        b(oak, OAK, s * (w / 2 - .014), .622, mid, .028, 1.090, deep, .008, upright=True)
        for y, h in ((.316, .400), (1.020, .190)):
            b(oak, OAK_LIGHT, s * (w / 2 + .001), y, mid, .012, h, deep - .110, .005, upright=True)
    b(oak, OAK, 0, .082, mid + .004, w + .024, .028, deep + .022, .010)
    b(oak, OAK_DARK, 0, .622, back + .010, w - .040, 1.080, .018)
    b(oak, OAK_DARK, 0, .310, mid - .006, w - .040, .420, deep - .030)
    b(oak, OAK_DARK, 0, 1.020, mid - .006, w - .040, .220, deep - .030)
    b(oak, OAK_LIGHT, 0, .540, mid + .006, w - .040, .028, deep, .009)
    b(oak, OAK, 0, .900, mid + .006, w - .040, .028, deep, .009)
    framed(p, oak, OAKS, 0, .311, face - .012, w - .050, .424, .056)
    drawer(p, oak, OAKS, 0, 1.030, face - .012, w - .050, .224)
    p.cup_pull(brass, BRASS_HI, 0, 1.034, face + .012, w=.100, h=.036, d=.024)
    knob(p, brass, .165, .350, face + .010)
    for y in (.170, .450):
        b(brass, BRASS, -.216, y, face + .004, .012, .052, .016, .004)
    b(oak, OAK, 0, 1.160, mid + .004, w + .004, .018, deep + .014, .006)
    b(oak, OAK_LIGHT, 0, 1.184, mid + .008, .500, .032, .396, .012)
    # Folded towels with their folds to the front, a pair of rolled ones on top, a sprig of lavender.
    y = .554
    for k, (tone, tall) in enumerate((('eadfc9', .046), ('8fa79a', .050), ('eadfc9', .042))):
        for half in (0, 1):
            b(towel, tone, -.085 + .004 * (k % 2), y + tall * (.25 + .5 * half), .010, .212 - .006 * k, tall * .5 - .002, .250, .010)
        b(towel, tone, -.085 + .004 * (k % 2), y + tall * .5, .120, .210 - .006 * k, tall - .002, .030, .014)
        y += tall + .001
    for x, h, tone in ((.085, .600, '8fa79a'), (.168, .600, 'eadfc9'), (.1265, .672, 'd9b9a2')):
        p.turn(towel, tone, x, h, -.110, [(0, 0), (.034, 0), (.0405, .008), (.0405, .232), (.034, .240)], 16)
        # The end shows the roll.
        for r0, r1, shade in ((.034, .024, .96), (.024, .015, .78), (.015, 0, .96)):
            p.grid(towel, tone, [[((x + r * cos(tau * i / 16), h + r * sin(tau * i / 16), .130 - .003 * (shade < .9)), (0, 0, 1), (r, i / 16), shade) for i in range(17)] for r in (r0, r1)])
    path = 'public/models/props/bathroom/linen-column.glb'
    p.save(path, dict(hearth_id='linen-column', hearth_label='Linen column', hearth_kind='bathroom', hearth_mount='floor'), lead=brass)
    write_contract(path, SOURCE, 'furniture', 'bathroom/linen-column', contacts={'floor': [0, 0, 0], 'top': [0, 1.2, 0]})


def larder():
    """The kit's larder (0.74 x 0.69 x 1.20 m): a cold shelf of stores over two doors with pierced zinc panels.

    The loaf on the board is its own node: the game shows it while there is food in the house.
    """
    p = FurnPiece('Larder.kit')
    b = p.box
    wood = p.material('LarderTimber', .48, relief='oak', diffuse='grain', base_color=OAK_LIGHT)
    zinc = p.material('LarderZinc', .42, .35, base_color='aab0aa')
    brass = p.material('Brass', .29, .68, base_color=BRASS_HI)
    stores = p.material('LarderStores', .42)
    p.part(wood, 'wood')
    p.part(zinc, 'none')
    p.part(stores, 'none')
    w, back, face = .690, -.325, .300
    deep, mid = face - back, (face + back) / 2
    for s in (-1, 1):
        for z in (back + .045, face - .040):
            b(wood, OAK_DARK, s * (w / 2 - .035), .040, z, .066, .080, .066, .010)
        b(wood, OAK, s * (w / 2 - .016), .620, mid, .032, 1.080, deep, .008, upright=True)
        for y0, y1 in ((.150, .600), (.760, 1.080)):
            b(wood, OAK_LIGHT, s * (w / 2 + .002), (y0 + y1) / 2, mid, .014, y1 - y0, deep - .130, .006, upright=True)
    b(wood, OAK, 0, .092, mid + .002, w + .020, .030, deep + .020, .010)
    b(wood, OAK_DARK, 0, .620, back + .012, w - .050, 1.080, .020)
    b(wood, OAK_DARK, 0, .372, mid - .010, w - .050, .540, deep - .040)
    # The two doors: a zinc panel in a frame, pierced with a star in a ring for the air.
    for s in (-1, 1):
        x, y, dw, dh = s * .1615, .376, .315, .530
        b(wood, OAK_DARK, x, y, face - .009, dw - .016, dh - .016, .010)
        for q in (-1, 1):
            b(wood, OAK, x + q * (dw - .054) / 2, y, face - .003, .054, dh, .024, .008, upright=True)
            b(wood, OAK, x, y + q * (dh - .054) / 2, face - .0035, dw - .098, .054, .023, .008)
        b(zinc, 'aab0aa', x, y, face - .002, dw - .112, dh - .112, .006, .002)
        front = face + .0012
        for cy in (y - .112, y + .112):
            for k in range(12):
                a = tau * k / 12
                p.turn(zinc, '3a3d3b', x + .074 * cos(a), cy + .074 * sin(a), front, [(.0085, 0), (0, .0003)], 8)
            for k in range(6):
                a = tau * k / 6 + tau / 12
                p.turn(zinc, '3a3d3b', x + .038 * cos(a), cy + .038 * sin(a), front, [(.0100, 0), (0, .0003)], 8)
            p.turn(zinc, '3a3d3b', x, cy, front, [(.011, 0), (0, .0003)], 8)
        for cy in (-.200, 0, .200):
            for q in (-1, 1):
                p.turn(zinc, '3a3d3b', x + q * .078, y + cy, front, [(.0075, 0), (0, .0003)], 8)
        b(brass, BRASS_DARK, s * .032, .470, face + .010, .022, .084, .004, .0015)
        knob(p, brass, s * .032, .482, face + .012)
        for cy in (.170, .582):
            b(brass, BRASS, s * .323, cy, face + .004, .012, .060, .018, .004)
    # A slate for the cold shelf, a rail along its front; a shelf above for the small things.
    b(wood, OAK, 0, .662, mid + .004, w - .040, .030, deep + .006, .009)
    b(stores, '59605f', 0, .684, mid + .010, w - .070, .016, deep - .040, .006)
    b(wood, OAK_DARK, 0, .930, back + .110, w - .056, .022, .190, .008)
    b(wood, OAK, 0, 1.110, face - .010, w - .050, .060, .020, .008)
    for k in range(5):
        p.turned(wood, OAK_LIGHT, (k - 2) * .130, 1.066, face - .010, [(0, 0), (.012, .006), (.014, .016), (.008, .024)], count=10)
    b(wood, OAK, 0, 1.146, mid + .006, w + .010, .020, deep + .024, .008)
    b(wood, OAK_LIGHT, 0, 1.180, mid + .010, .740, .044, .690, .014)
    shelf = .692
    # Milk, a dish of eggs, a cheese with a wedge out of it, a crock and two jars; behind them, on the upper shelf, preserves.
    for x, z in ((-.275, .110), (-.205, .150)):
        p.turned(stores, 'f4efe2', x, shelf, z, [(.028, 0), (.034, .006), (.034, .110), (.018, .150), (.016, .176)], count=14)
        p.turned(stores, 'b9c2bd', x, shelf + .172, z, [(.019, 0), (.020, .010), (.016, .014)], count=12)
    p.turned(stores, 'e7e0cf', -.240, shelf, -.040, [(.040, 0), (.072, .018), (.086, .040), (.080, .040), (.046, .016), (0, .014)], count=20)
    for k in range(5):
        a = tau * k / 5
        r = 0 if k == 4 else .040
        p.turned(stores, ('d9a987', 'ecd9c0')[k % 2], -.240 + r * cos(a), shelf + .016 + (.022 if k == 4 else 0), -.040 + r * sin(a), [(.006, 0), (.019, .010), (.0215, .022), (.015, .040), (0, .048)], count=10)
    b(stores, 'a46f45', .210, shelf + .009, .120, .230, .018, .200, .006)
    wheel, tall, y = .078, .062, shelf + .018
    def cheese(a, r, h): return (.210 + r * cos(a), y + h, .120 - r * sin(a))
    a0, a1, n = -1.15 + .35, -1.15 + tau - .35, 20
    turns = [a0 + (a1 - a0) * k / n for k in range(n + 1)]
    facing(p, stores, 'c9953f', [[(cheese(a, wheel, h), (cos(a), 0, -sin(a)), (a, h), .84 + 2 * h) for a in turns] for h in (0, tall)])
    facing(p, stores, 'dcae55', [[(cheese(a, r, tall), (0, 1, 0), (a, r), 1) for a in turns] for r in (wheel, 0)])
    for a, s in ((a0, 1), (a1, -1)):
        facing(p, stores, 'f0d58c', [[(cheese(a, r, h), (s * sin(a), 0, s * cos(a)), (r, h), 1) for r in (0, wheel)] for h in (0, tall)])
    for x, tone, h in ((-.250, '9c3f33', .110), (-.165, 'd39a3c', .120), (-.080, '5d7a46', .105), (.010, '7b3350', .115), (.100, 'd8c9a4', .120), (.190, 'b4602f', .105), (.268, '8a9a5a', .112)):
        z = back + .110
        p.turned(stores, tone, x, .941, z, [(.029, 0), (.034, .007), (.034, h - .024), (.027, h - .012)], count=12, shade_lo=.84)
        p.turned(stores, ('e7dcc2', 'a9584a')[int(x * 100) % 2], x, .941 + h - .013, z, [(.036, 0), (.031, .010), (.029, .016)], count=12)
    p.turned(stores, 'c8b79a', .215, shelf, -.130, [(.058, 0), (.072, .012), (.076, .100), (.066, .140), (.052, .158), (.060, .172)], count=18, shade_lo=.8)
    p.turned(stores, '5f7f86', .215, shelf + .072, -.130, [(.0766, 0), (.0766, .018)], count=18)

    b(stores, 'a46f45', -.010, shelf + .009, .115, .170, .018, .250, .006)
    p.hinge('Food.kit.loaf', (0, .710, .100))
    crust = p.material('LoafCrust', .8, base_color='b67a42')
    p.part(crust, 'none')
    def loaf(u, v):
        # Half an ellipsoid on a flat foot, cut across its back.
        long = .112 * (1 - .10 * (abs(v - .5) * 2) ** 2)
        x = -cos(pi * u)
        round_ = max(0, 1 - x * x) ** .42
        a = pi * v
        cut = sum(exp(-((x - q) / .07) ** 2) for q in (-.45, 0, .45)) * sin(a) ** 2
        return -.010 - .062 * round_ * cos(a), shelf + .018 + (.082 - .008 * cut) * round_ * sin(a) ** .8, .115 + x * long
    nu, nv, rows = 20, 10, []
    for j in range(nv + 1):
        row = []
        for i in range(nu + 1):
            u, v, e = i / nu, j / nv, .004
            c = loaf(u, v)
            du = [q - r for q, r in zip(loaf(min(1, u + e), v), loaf(max(0, u - e), v))]
            dv = [q - r for q, r in zip(loaf(u, min(1, v + e)), loaf(u, max(0, v - e)))]
            nrm = [du[1] * dv[2] - du[2] * dv[1], du[2] * dv[0] - du[0] * dv[2], du[0] * dv[1] - du[1] * dv[0]]
            size = sum(q * q for q in nrm) ** .5
            nrm = (0, 1, 0) if size < 1e-12 else tuple(q / size for q in nrm)
            row.append((c, nrm, (u, v), .86 + .14 * sin(pi * v)))
        rows.append(row)
    p.grid(crust, 'b67a42', rows)
    path = 'src/building/assets/larder.glb'
    p.save(path, dict(hearth_kind='prop'), lead=brass)
    write_contract(path, SOURCE, 'furniture', 'larder', contacts={'floor': [0, 0, 0], 'loaf': [0, .71, .115]})


def seat():
    """The kit's plain chair (0.46 x 0.42 x 0.92 m, cushion at 0.49). It looks along -z: its back stands at +z."""
    p = FurnPiece('Seat.kit')
    b = p.box
    wood = p.material('SeatTimber', .46, relief='oak', diffuse='grain', base_color=OAK_LIGHT)
    cloth = p.material('SeatCloth', .9, relief='linen', base_color='7f9a90')
    brass = p.material('Brass', .29, .68, base_color=BRASS_HI)
    p.part(wood, 'wood')
    p.part(cloth, 'cloth')
    lean = lambda y: .172 + max(0, y - .44) * .075
    for s in (-1, 1):
        p.turned(wood, OAK, s * .188, 0, -.168, [(.013, 0), (.0175, .008), (.0155, .060), (.021, .078), (.0155, .096), (.022, .300), (.024, .345), (.017, .362), (.024, .376), (.024, .425)], count=14, shade_lo=.82)
        p.turned(brass, BRASS, s * .188, 0, -.168, [(.0150, 0), (.0190, .004), (.0180, .026), (.0160, .029)], count=12)
        # The back posts are one with the back legs, and lean above the seat.
        p.tube(wood, OAK, [(s * .182, .002, .188), (s * .186, .220, .176), (s * .188, .440, .172), (s * .190, .660, lean(.660)), (s * .190, .850, lean(.850))], .0165, 12)
        p.turned(wood, OAK_LIGHT, s * .190, .846, lean(.850), [(.0165, 0), (.022, .008), (.019, .020), (.010, .030), (.017, .044), (.014, .060), (0, .068)], count=12)
        p.tube(wood, OAK_LIGHT, [(s * .187, .205, -.165), (s * .186, .205, .175)], .0105, 8)
    p.tube(wood, OAK_LIGHT, [(-.187, .140, -.166), (.187, .140, -.166)], .0105, 8)
    p.tube(wood, OAK_LIGHT, [(-.187, .205, .005), (0, .205, .005), (.187, .205, .005)], .0115, 8)
    for z in (-.168, .172):
        b(wood, OAK, 0, .402, z, .350, .052, .022, .008)
    for s in (-1, 1):
        b(wood, OAK, s * .190, .402, 0, .022, .052, .310, .008)
    b(wood, OAK_LIGHT, 0, .436, -.006, .460, .028, .408, .012)
    def rail(y, high, bow, tone, deep=.020):
        n, rows = 12, []
        ring = [(-deep / 2, -high / 2 + .008), (-deep / 2, high / 2 - .008), (-deep / 2 + .007, high / 2), (deep / 2 - .007, high / 2), (deep / 2, high / 2 - .008), (deep / 2, -high / 2 + .008), (deep / 2 - .007, -high / 2), (-deep / 2 + .007, -high / 2)]
        for (z0, h0), (z1, h1) in zip(ring, ring[1:] + ring[:1]):
            rows = []
            for dz, dy in ((z0, h0), (z1, h1)):
                row = []
                for i in range(n + 1):
                    x = -.192 + .384 * i / n
                    k = 1 - (x / .192) ** 2
                    crest = bow * k * (1 if dy > 0 else .25)
                    row.append(((x, y + dy + crest, lean(y) + dz + .016 * k), unit((0, z1 - z0, -(h1 - h0))), (x * 2, (dy + dz) * 2), .92 + .08 * (dy > 0)))
                rows.append(row)
            p.grid(wood, tone, rows, True)
    rail(.800, .084, .022, OAK_LIGHT)
    rail(.540, .044, .006, OAK)
    for k in range(5):
        x = (k - 2) * .066
        q = 1 - (x / .192) ** 2
        p.turned(wood, OAK_LIGHT, x, .556, lean(.66) + .016 * q + .002, [(.0085, 0), (.0110, .040), (.0140, .105), (.0110, .170), (.0085, .215)], count=10, shade_lo=.88, splay=(0, -.010))
    # A tied cushion: its crown is where one sits.
    p.cushion(cloth, '7f9a90', 0, .470, -.018, .400, .044, .350, nu=14, nv=12, nw=4, dent=.004, crown=.0, crease=.0015)
    p.welt_loop(cloth, '5f7a70', 0, .470, -.018, .402, 0, .352, r_corner=.05, r_tube=.0062)
    for s in (-1, 1):
        p.turned(cloth, '5f7a70', s * .176, .462, .166, [(.0, 0), (.012, .006), (.012, .016), (0, .022)], count=8)
        p.tube(cloth, '5f7a70', [(s * .176, .472, .176), (s * .200, .452, .196), (s * .206, .400, .194)], .0045, 6)
        p.tube(cloth, '5f7a70', [(s * .176, .472, .176), (s * .186, .440, .200), (s * .184, .385, .200)], .0045, 6)
    path = 'src/building/assets/seat.glb'
    p.save(path, dict(hearth_kind='prop'), lead=brass)
    write_contract(path, SOURCE, 'furniture', 'seat', contacts={'floor': [0, 0, 0], 'seat': [0, .490, 0]}, front='-Z')


if __name__ == '__main__':
    house_desk()
    kit_desk()
    bookshelf()
    vanity()
    linen_column()
    larder()
    seat()
