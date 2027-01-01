"""The Rowan kitchen of two houses: the long counter, the stove and the tall fridge, in cream enamel and brass.

Every joint is a dark gap of seven millimetres or more and every edge a round of eight or more. The first ones had
bevels of two and three: from where one plays a pixel covers nine, so their lit edges came and went as dots.

Run from repo root: python3 -B art/fittings/rowan.py
"""
from math import sin, cos, tau
from furn import (
    FurnPiece, write_contract,
    BRASS, BRASS_DARK, BRASS_HI,
    OAK, OAK_LIGHT, OAK_DARK,
)

SOURCE = 'art/fittings/rowan.py'
PAINT, PAINT_LOW, SEAM = 'ece4d2', 'ddd3be', '4a4038'
IRON = '33302d'


def bar(p, m, x, y, z, length, upright=False, r=.0085, reach=.040):
    """A bar pull on two turned posts."""
    a, b = (-.5 * length, .5 * length)
    at = (lambda t, h: (x, y + t, z + h)) if upright else (lambda t, h: (x + t, y, z + h))
    p.tube(m, BRASS_HI, [at(a, reach), at(b, reach)], r, 10)
    for end in (a, b):
        p.turn(m, BRASS, *at(end, reach - r - .002)[:2], z + reach - r - .002, [(0, 0), (r + .003, .002), (r + .003, 2 * r + .002), (0, 2 * r + .004)], 10)
    for end in (a * .80, b * .80):
        q = at(end, 0)
        p.turn(m, BRASS, q[0], q[1], z, [(.016, 0), (.016, .004), (.007, .009), (.007, reach)], 10)


def front(p, m, x, y, z, w, h, stile=.058, deep=.022, slab=False):
    """A shaker door or a drawer's front: a frame of broad rounds over a sunk field. z is the back of it."""
    b = p.box
    if slab:
        b(m, PAINT, x, y, z + deep / 2, w, h, deep, .009)
        return
    b(m, PAINT_LOW, x, y, z + .005, w - .02, h - .02, .010)
    for s in (-1, 1):
        b(m, PAINT, x + s * (w - stile) / 2, y, z + deep / 2, stile, h, deep, .009, upright=True)
        b(m, PAINT, x, y + s * (h - stile) / 2, z + deep / 2 - .0005, w - 2 * stile + .012, stile, deep - .001, .009)


def counter():
    """1.86 x 0.68 m, worktop at 0.928: two doors, three drawers, two doors under a block of oak staves."""
    p = FurnPiece('rowan_counter')
    b = p.box
    paint = p.material('CounterPaint', .52, base_color=PAINT)
    block = p.material('CounterBlock', .50, relief='oak', diffuse='grain', base_color=OAK_LIGHT)
    dark = p.material('CounterSeam', .8)
    brass = p.material('Brass', .29, .68, base_color=BRASS_HI)
    p.part(paint, 'wood')
    p.part(block, 'none')
    p.part(dark, 'none')
    b(dark, SEAM, 0, .050, -.030, 1.70, .100, .500)
    b(paint, PAINT, 0, .490, -.029, 1.76, .780, .542, .010, upright=True)
    b(dark, SEAM, 0, .482, .245, 1.716, .742, .010)
    for s in (-1, 1):
        # The ends are framed too: an end stands free in one of the houses.
        for z in (-.262, .214):
            b(paint, PAINT, s * .884, .490, z, .018, .780, .062, .006, upright=True)
        for y in (.138, .842):
            b(paint, PAINT, s * .884, y, -.024, .017, .076, .420, .006)
    z = .250
    for s in (-1, 1):
        for k in (0, 1):
            x = s * (.852 - .1375 - k * .283)
            front(p, paint, x, .484, z, .275, .728)
            b(brass, BRASS_DARK, x + (.1375 - .030) * (1 if k == (s > 0) else -1), .700, z + .0235, .024, .050, .004)
            p.turn(brass, BRASS_HI, x + (.1375 - .030) * (1 if k == (s > 0) else -1), .700, z + .024, [(.006, 0), (.006, .012), (.0155, .019), (.0155, .025), (0, .032)], 12)
    for y, h in ((.244, .248), (.500, .248), (.740, .216)):
        front(p, paint, 0, y, z, .560, h, .046)
        bar(p, brass, 0, y, z + .010, .190)
    # Staves in two rows, each of its own tone, and a rounded front edge; the upstand goes along the wall.
    tones = (OAK_LIGHT, OAK, 'c8935a', OAK_LIGHT, 'bd8850')
    b(block, OAK_DARK, 0, .901, .010, 1.84, .050, .640)
    at, n = -.93, 0
    rows = ((-.276, .104), (-.172, .104), (-.068, .104), (.036, .104), (.140, .104), (.244, .104))
    for r, (z0, d) in enumerate(rows):
        x = -.926 - (.21 * r) % .37
        k = 0
        while x < .926:
            x1 = x + .37
            a, c = max(x, -.926), min(x1, .926)
            if c - a > .02:
                p.grid(block, tones[(r * 2 + k) % 5], [[((q, .928, w), (0, 1, 0), (w * 2, q * 2 + r * .37), 1) for q in (a, c)] for w in (z0, z0 + d)], True)
            x, k = x1, k + 1
    b(block, OAK, 0, .9045, .352, 1.86, .047, .016, .0078)
    b(block, OAK, 0, .9045, .340, 1.852, .0465, .012)
    for s in (-1, 1):
        b(block, OAK, s * .924, .9045, .018, .012, .047, .656, .0055)
    b(block, OAK_LIGHT, 0, .973, -.302, 1.86, .090, .026, .010)
    path = 'public/models/props/kitchen/counter.glb'
    p.save(path, dict(hearth_id='counter', hearth_kind='kitchen', hearth_line='rowan', hearth_label='Counter'), lead=brass)
    write_contract(path, SOURCE, 'furniture', 'kitchen/counter', contacts={'floor': [0, 0, 0], 'top': [0, .928, 0]})


def fridge():
    """0.78 x 0.76 x 1.76 m: two doors over a drawer, rounded like old enamel, with long brass bars."""
    p = FurnPiece('rowan_fridge')
    b = p.box
    enamel = p.material('FridgeEnamel', .40, base_color=PAINT)
    dark = p.material('FridgeSeam', .75)
    brass = p.material('Brass', .29, .68, base_color=BRASS_HI)
    p.part(enamel, 'body')
    p.part(dark, 'none')
    for i in (-1, 1):
        for j in (-1, 1):
            p.disc(dark, SEAM, i * .31, 0, j * .25 - .01, .028, .080, 12, True)
    b(dark, SEAM, 0, .078, .262, .70, .084, .030, .006)
    for i in range(16):
        b(brass, BRASS_DARK, (i - 7.5) * .041, .078, .279, .025, .046, .008, .003)
    b(enamel, PAINT, 0, .930, -.040, .78, 1.66, .640, .030)
    b(dark, SEAM, 0, .930, .280, .744, 1.620, .020)
    z = .288
    b(enamel, PAINT, 0, .372, z + .034, .768, .500, .068, .028)
    for s in (-1, 1):
        b(enamel, PAINT, s * .1945, 1.190, z + .034, .379, 1.112, .068, .028)
        bar(p, brass, s * .050, 1.180, z + .064, .62, True, .0105, .046)
        # A brass band at the foot of each door, and capped hinges on the top.
        b(brass, BRASS, s * .1945, .664, z + .069, .330, .012, .006, .0025)
        b(brass, BRASS, s * .335, 1.756, .292, .070, .020, .070, .008)
    bar(p, brass, 0, .545, z + .064, .40, False, .0105, .046)
    # A small oval badge, and what a house leaves on its door.
    p.turn(brass, BRASS_HI, -.1945, 1.660, z + .066, [(.030, 0), (.030, .005), (.024, .009), (0, .009)], 20)
    b(dark, 'f3e8c9', .215, 1.430, z + .070, .120, .155, .004, 0, -.07)
    for k in range(4):
        b(dark, '6b7470', .205 + .004 * k, 1.462 - k * .024, z + .0735, .074 - .010 * (k % 2), .008, .003, 0, -.07)
    p.turn(dark, 'b4604c', .222, 1.502, z + .070, [(.014, 0), (.014, .009), (0, .012)], 12)
    b(dark, '7f9a90', -.225, 1.400, z + .070, .130, .096, .004, 0, .10)
    b(dark, 'e4cf9a', -.225, 1.386, z + .0735, .104, .030, .003, 0, .10)
    p.turn(dark, 'd9a455', -.232, 1.446, z + .070, [(.014, 0), (.014, .009), (0, .012)], 12)
    # Its back: a grille of dark tubes on a plate.
    b(dark, SEAM, 0, .93, -.364, .66, 1.44, .012)
    for i in range(9):
        y, s = .34 + .145 * i, 1 - 2 * (i % 2)
        p.tube(dark, '2c2723', [(-s * .27, y, -.372), (s * .27, y, -.372), (s * .295, y + .025, -.372), (s * .295, y + .120, -.372)], .008, 8)
    path = 'public/models/props/kitchen/fridge.glb'
    p.save(path, dict(hearth_id='fridge', hearth_kind='kitchen', hearth_line='rowan', hearth_label='Fridge'), lead=brass)
    write_contract(path, SOURCE, 'furniture', 'kitchen/fridge', contacts={'floor': [0, 0, 0], 'handle': [.05, 1.18, .398]})


def stove():
    """0.74 x 0.69 m, pans at 0.898: four burners under iron grates, five brass knobs and a window in the oven door."""
    p = FurnPiece('rowan_stove')
    b = p.box
    enamel = p.material('StoveEnamel', .40, base_color=PAINT)
    iron = p.material('StoveIron', .58, .1)
    glass = p.material('StoveGlass', .14, .1, base_color='1d2426')
    brass = p.material('Brass', .29, .68, base_color=BRASS_HI)
    p.part(enamel, 'body')
    p.part(iron, 'none')
    p.part(glass, 'none')
    b(iron, IRON, 0, .045, -.020, .660, .090, .540)
    b(enamel, PAINT, 0, .470, -.022, .74, .790, .600, .016)
    b(iron, IRON, 0, .470, .278, .700, .730, .012)
    # The top: a dark pan with a raised enamel rim, a back panel with a shelf and a clock.
    b(enamel, PAINT, 0, .866, .010, .74, .024, .664, .011)
    b(iron, '24211f', 0, .880, .018, .652, .010, .500, .004)
    b(enamel, PAINT, 0, .962, -.306, .74, .196, .050, .018)
    b(brass, BRASS, 0, 1.046, -.268, .700, .010, .060, .004)
    for s in (-1, 1):
        b(brass, BRASS_DARK, s * .300, 1.020, -.276, .012, .050, .030)
    p.turn(brass, BRASS_HI, 0, .962, -.282, [(.040, 0), (.040, .008), (.033, .011)], 24)
    p.turn(iron, 'f3ead6', 0, .962, -.274, [(.0335, 0), (0, .0005)], 24)
    for angle, long in ((.6, .018), (2.4, .026)):
        b(iron, IRON, .5 * long * sin(angle), .962 + .5 * long * cos(angle), -.2725, .004, long, .002, 0, -angle)
    for i in (-1, 1):
        for j in (-1, 1):
            x, z = i * .165, .018 + j * .124
            r = .046 if i == j else .036
            p.turned(brass, BRASS, x, .884, z, [(r + .012, 0), (r + .008, .005), (r - .006, .006)], count=20, close_bottom=False)
            p.turned(iron, IRON, x, .886, z, [(r - .006, 0), (r - .006, .006), (r - .014, .009)], count=16, close_bottom=False)
    for i in (-1, 1):
        # A grate to each side: a frame and fingers to both burners.
        x = i * .165
        for s in (-1, 1):
            b(iron, IRON, x + s * .143, .892, .018, .013, .012, .480, .004)
            b(iron, IRON, x, .892, .018 + s * .234, .290, .012, .013, .004)
        b(iron, IRON, x, .892, .018, .290, .012, .013, .004)
        for j in (-1, 1):
            z = .018 + j * .124
            for k in range(4):
                u, v = cos(tau * k / 4), sin(tau * k / 4)
                b(iron, IRON, x + u * .090, .8925, z + v * .074, .011 + .088 * abs(u), .011, .011 + .064 * abs(v), .004)
    z = .284
    b(enamel, PAINT, 0, .778, z + .014, .724, .130, .036, .012)
    for k in range(5):
        x = (k - 2) * .138
        p.turn(iron, IRON, x, .778, z + .031, [(.030, 0), (.030, .004), (0, .0045)], 20)
        p.turn(brass, BRASS_HI, x, .778, z + .034, [(.022, 0), (.024, .004), (.022, .024), (.017, .029), (0, .029)], 20)
        angle = (0, .5, 0, -.5, 0)[k]
        b(iron, IRON, x - .009 * sin(angle), .778 + .009 * cos(angle), z + .0635, .005, .020, .002, 0, angle)
    b(enamel, PAINT, 0, .458, z + .014, .724, .488, .036, .014)
    b(brass, BRASS, 0, .420, z + .033, .400, .250, .010, .009)
    b(glass, '2a3336', 0, .420, z + .0385, .368, .218, .008, .004)
    for y in (.372, .440):
        b(iron, '8f8a80', 0, y, z + .0428, .330, .008, .002)
    bar(p, brass, 0, .630, z + .028, .520, False, .0115, .046)
    b(enamel, PAINT, 0, .140, z + .014, .724, .128, .036, .012)
    bar(p, brass, 0, .142, z + .028, .240, False, .009, .036)
    path = 'public/models/props/kitchen/stove.glb'
    p.save(path, dict(hearth_id='stove', hearth_kind='kitchen', hearth_line='rowan', hearth_label='Stove'), lead=brass)
    write_contract(path, SOURCE, 'furniture', 'kitchen/stove', contacts={'floor': [0, 0, 0], 'pan': [0, .898, .018]})


if __name__ == '__main__':
    counter()
    fridge()
    stove()
