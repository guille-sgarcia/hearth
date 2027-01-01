"""The fridges of six houses: the plain one, the good one and the cream one of the Rowan kitchen.

Each is a case with a room in it. The doors are nodes of their own, DoorLow and DoorTop, hung on +X with the front toward
+Z, as on the kit's fridge (kitchen.py): whoever takes something to eat opens DoorLow.

Run from repo root: python3 -B art/fittings/cold.py
"""
from math import sin, cos, tau
from furn import FurnPiece, write_contract, BRASS, BRASS_DARK, BRASS_HI
from rowan import bar

SOURCE = 'art/fittings/cold.py'
LINER, GLASS, SEAM = 'f2f1ea', 'cfe0dd', '45423f'


def case(p, paint, inside, seam, tone, w, back, face, y0, y1, rooms, deep=.030):
    """Two sides, a back and the floors between the rooms, lined in white. rooms: (bottom, top) of each, from below."""
    b = p.box
    d, mid = face - back, (face + back) / 2
    b(paint, tone, 0, y1 - .019, mid, w, .038, d, .014)
    for s in (-1, 1):
        b(paint, tone, s * (w / 2 - deep / 2), (y0 + y1 - .036) / 2, mid, deep, y1 - y0 - .036, d, .009, upright=True)
    b(paint, tone, 0, (y0 + y1) / 2, back + .010, w - .04, y1 - y0 - .05, .020)
    wide = w - 2 * deep
    edges = [y0] + [q for pair in rooms for q in pair] + [y1 - .036]
    for low, high in zip(edges[::2], edges[1::2]):
        if high - low > .004:
            b(paint, tone, 0, (low + high) / 2, mid + .004, wide + .004, high - low, d - .012)
    for low, high in rooms:
        b(inside, LINER, 0, (low + high) / 2, back + .026, wide, high - low, .012)
        for s in (-1, 1):
            b(inside, LINER, s * (wide / 2 - .004), (low + high) / 2, mid + .004, .008, high - low, d - .050)
        b(inside, LINER, 0, low + .004, mid + .004, wide, .008, d - .050)
        b(inside, LINER, 0, high - .004, mid + .004, wide, .008, d - .050)
        # The seal the door shuts on.
        for s in (-1, 1):
            b(seam, SEAM, s * (wide / 2 + deep / 2 - .004), (low + high) / 2, face + .003, .016, high - low + .020, .010)


def shelf(p, inside, metal, y, wide, back, face):
    b = p.box
    # (It ends short of the racks in the door.)
    b(inside, GLASS, 0, y, (back + face - .054) / 2, wide - .018, .010, face - back - .124)
    b(metal, 'c9cccb', 0, y + .002, face - .088, wide - .018, .020, .012, .004)


def bottle(p, m, tone, cap, x, y, z, h, r=.030):
    p.turned(m, tone, x, y, z, [(r * .86, 0), (r, .010), (r, h * .58), (r * .46, h * .80), (r * .42, h * .93)], count=8, shade_lo=.84)
    p.disc(m, cap, x, y + h * .93, z, r * .52, h * .07, 8, True)


def jar(p, m, tone, x, y, z, h, r=.036, lid='c9a45c'):
    p.turned(m, tone, x, y, z, [(r * .9, 0), (r, .008), (r, h - .024), (r * .84, h - .012)], count=8, shade_lo=.84)
    p.disc(m, lid, x, y + h - .013, z, r * .92, .014, 8, True)


def heap(p, m, tones, x, y, z, r=.032):
    """Fruit in threes, each a small turned ball."""
    for i, tone in enumerate(tones):
        a = i * 2.4
        q = .055 * (i % 4 + 1) / 4 if i else 0
        up = .030 if i > 4 else 0
        p.turned(m, tone, x + q * 1.5 * cos(a), y + up, z + q * sin(a), [(r * .35, 0), (r * .86, r * .36), (r, r * .95), (r * .84, r * 1.5), (r * .3, r * 1.86)], count=8, shade_lo=.82)


def box_of(p, m, tone, band, x, y, z, w, h, d):
    p.box(m, tone, x, y + h / 2, z, w, h, d, .006)
    p.box(m, band, x, y + h * .55, z + d / 2 + .0005, w * .76, h * .34, .004)


def crisper(p, inside, metal, y, h, wide, back, face, z):
    b = p.box
    b(inside, 'd9e7e2', 0, y + h / 2, (back + face - .054) / 2, wide - .030, h, face - back - .134, .008)
    b(metal, 'c9cccb', 0, y + h * .74, face - .088, .20, .016, .016, .005)
    for k, (x, tone) in enumerate(((-.16, '7fa85a'), (-.05, '9cbf68'), (.07, 'd4703f'), (.17, '8fb262'))):
        b(inside, tone, x * wide / .6, y + h - .004, (back + face) / 2 - .02 * (k % 2), .085, .030, .16, .012, .3 * (k - 1.5))


def door(p, node, paint, inside, seam, tone, w, y0, y1, face, thick, racks=(), r=.020):
    """Hung on +X at the case's front; racks: heights of the shelves on its inside."""
    b = p.box
    gap = .012
    z = face + gap
    p.hinge(node, (w / 2 - .016, (y0 + y1) / 2, z + .004))
    b(paint, tone, 0, (y0 + y1) / 2, z + thick / 2, w, y1 - y0, thick, r, upright=True)
    b(inside, LINER, 0, (y0 + y1) / 2, z - .002, w - .100, y1 - y0 - .080, .012)
    drinks = (('5c7f4a', 'e2c266'), ('f4f1e6', '4f7ea8'), ('b9473c', 'f0e6cc'), ('e7a93f', '3f3a33'))
    for n, y in enumerate(racks):
        b(inside, LINER, 0, y, z - .038, w - .140, .016, .074)
        b(inside, GLASS, 0, y + .034, z - .072, w - .140, .052, .008)
        for k in range(4):
            tall = .215 - .026 * ((k + n) % 3)
            fill, cap = drinks[(k + 2 * n) % 4]
            bottle(p, inside, fill, cap, (k - 1.5) * (w - .22) / 3.4, y + .008, z - .037, tall, .027)
    return z + thick


def note(p, m, x, y, z, w, h, paper, pin, lines=0, angle=0.0):
    p.box(m, paper, x, y, z + .003, w, h, .004, 0, angle)
    for k in range(lines):
        p.box(m, '7b8280', x - .006 * (k % 2), y + h * .18 - k * .024, z + .0055, w * (.66 - .1 * (k % 2)), .008, .002, 0, angle)
    p.turn(m, pin, x, y + h / 2 - .012, z + .003, [(.014, 0), (.014, .009), (0, .012)], 12)


def coils(p, m, wide, y0, y1, back, n):
    for i in range(n):
        y = y0 + (y1 - y0) * i / n
        s = 1 - 2 * (i % 2)
        p.tube(m, '37322e', [(-s * wide, y, back - .010), (s * wide, y, back - .010), (s * (wide + .020), y + .022, back - .010), (s * (wide + .020), y + (y1 - y0) / n - .018, back - .010)], .009, 6)


def plain():
    """0.56 x 0.64 x 1.32 m: rounded doors in duck-egg enamel, chrome levers and two bands of trim."""
    p = FurnPiece('plain_fridge')
    b = p.box
    tone = '84acac'
    paint = p.material('FridgeEnamel', .32, base_color=tone)
    inside = p.material('FridgeInside', .42)
    seam = p.material('FridgeSeam', .8)
    metal = p.material('FridgeChrome', .30, .8, base_color='c9cccb')
    p.part(paint, 'body')
    for m in (inside, seam, metal):
        p.part(m, 'none')
    w, back, face = .560, -.290, .238
    for i in (-1, 1):
        for z in (back + .05, face - .03):
            p.disc(seam, SEAM, i * .225, 0, z, .024, .055, 12, True)
    rooms = ((.150, .930), (.962, 1.262))
    case(p, paint, inside, seam, tone, w, back, face, .050, 1.310, rooms)
    wide = w - .076
    for y in (.400, .655):
        shelf(p, inside, metal, y, wide, back, face)
    crisper(p, inside, metal, .160, .170, wide, back, face, 0)
    # Milk, butter, a covered dish, eggs, a cheese, and in the box at the top what is frozen.
    bottle(p, inside, 'f6f4ec', '4f7ea8', -.175, .406, -.02, .225, .034)
    bottle(p, inside, 'f6f4ec', '4f7ea8', -.100, .406, -.07, .225, .034)
    box_of(p, inside, 'f0c75e', 'c4583f', .030, .406, .03, .115, .055, .075)
    jar(p, inside, 'a8413a', .150, .406, -.01, .120)
    jar(p, inside, 'd9913f', .195, .406, -.10, .135)
    p.turned(inside, 'd9774f', -.115, .661, -.01, [(.060, 0), (.092, .012), (.096, .054), (.088, .060)], count=18, shade_lo=.82)
    p.turned(inside, 'f0e6cc', -.115, .719, -.01, [(.098, 0), (.098, .010), (.060, .026), (.016, .034), (.016, .050)], count=18)
    b(inside, 'cdb38a', .115, .685, .02, .175, .048, .105, .008)
    for k in range(10):
        p.turned(inside, 'f0dcc0', .047 + .034 * (k % 5), .700, -.004 + .046 * (k // 5), [(.012, 0), (.016, .014), (.006, .034)], count=6)
    box_of(p, inside, '86b3c9', 'f2f1ea', -.120, .972, -.03, .20, .075, .22)
    box_of(p, inside, 'dfe9ec', 'c4583f', .105, .972, -.02, .19, .110, .21)
    box_of(p, inside, '8fae6a', 'f2f1ea', -.115, 1.048, -.03, .18, .070, .20)
    coils(p, seam, .19, .34, 1.20, back, 6)
    # The joint follows the divider between the freezer and the fresh-food compartment.
    front = door(p, 'DoorLow', paint, inside, seam, tone, w, .066, .940, face, .056, (.300, .610), .022)
    for y in (.165, .135):
        b(metal, 'c9cccb', .020, y, front + .002, .420, .012, .008, .004)
    bar(p, metal, -.205, .785, front, .215, True, .0115, .044)
    for y in (.170, .850):
        b(metal, 'c9cccb', w / 2 - .004, y, front - .030, .018, .070, .040, .006)
    note(p, inside, .070, .800, front, .105, .135, 'edda93', 'bb4036', 3, .05)
    note(p, inside, .175, .700, front, .090, .070, 'f2ece0', '417677', 1, -.09)
    top = door(p, 'DoorTop', paint, inside, seam, tone, w, .952, 1.300, face, .056, (), .022)
    bar(p, metal, -.205, 1.090, top, .175, True, .0115, .044)
    b(metal, 'c9cccb', .020, 1.235, top + .002, .420, .012, .008, .004)
    b(metal, 'c9cccb', .130, 1.150, top + .002, .120, .026, .007, .003)
    b(metal, 'c9cccb', w / 2 - .004, 1.200, top - .030, .018, .070, .040, .006)
    p.fixed()
    path = 'public/models/props/home/fridge-plain.glb'
    p.save(path, dict(hearth_kind='prop'), lead=metal)
    write_contract(path, SOURCE, 'furniture', 'home/fridge-plain', contacts={'floor': [0, 0, 0], 'handle': [-.205, .785, front + .044]}, moving=['DoorLow', 'DoorTop'])


def good():
    """0.68 x 0.70 x 1.77 m: satin steel doors in a grey case, long bars, and a row of herbs on the top."""
    p = FurnPiece('good_fridge')
    b = p.box
    tone, steel = '66686b', 'c4c6c6'
    paint = p.material('FridgeCase', .46, base_color=tone)
    metal = p.material('FridgeSteel', .36, .72, base_color=steel)
    inside = p.material('FridgeInside', .42)
    seam = p.material('FridgeSeam', .7)
    herbs = p.material('FridgeHerbs', .8)
    p.part(paint, 'body')
    for m in (metal, inside, seam, herbs):
        p.part(m, 'none')
    w, back, face = .680, -.325, .252
    b(seam, SEAM, 0, .030, -.030, .600, .060, .520)
    for i in range(13):
        b(metal, steel, (i - 6) * .044, .034, .234, .026, .034, .008)
    rooms = ((.100, 1.160), (1.216, 1.718))
    case(p, paint, inside, seam, tone, w, back, face, .060, 1.770, rooms)
    wide = w - .076
    for y in (.400, .660, .915, 1.460):
        shelf(p, inside, metal, y, wide, back, face)
    crisper(p, inside, metal, .112, .215, wide, back, face, 0)
    for k, x in enumerate((-.225, -.145)):
        bottle(p, inside, 'f6f4ec', '4f7ea8', x, .406, -.03 - .05 * k, .225, .035)
    heap(p, inside, ('c9543f', 'd8623f', 'c24b3a', 'd8a23f', 'c9543f', 'd8623f'), .020, .406, -.01)
    jar(p, inside, 'a8413a', .165, .406, .02, .130)
    jar(p, inside, '6f8f4e', .235, .406, -.06, .150)
    p.turned(inside, '4f7f8c', -.155, .666, -.01, [(.066, 0), (.104, .014), (.110, .062), (.100, .068)], count=18, shade_lo=.82)
    p.turned(inside, 'f0e6cc', -.155, .732, -.01, [(.112, 0), (.112, .010), (.068, .028), (.018, .038), (.018, .056)], count=18)
    box_of(p, inside, 'f0c75e', 'c4583f', .050, .666, .02, .125, .060, .085)
    b(inside, 'e9c46a', .195, .702, -.02, .120, .072, .110, .010, .2)
    for k, tone_ in enumerate(('e6dbc0', 'b98345', '8e4f36', 'd9c08c')):
        jar(p, inside, tone_, -.215 + .095 * k, .921, -.05 + .05 * (k % 2), .125 + .015 * (k % 3))
    box_of(p, inside, 'cdb38a', '7f9a90', .205, .921, -.02, .130, .105, .150)
    box_of(p, inside, '86b3c9', 'f2f1ea', -.165, 1.226, -.03, .22, .085, .24)
    box_of(p, inside, 'dfe9ec', 'c4583f', .130, 1.226, -.02, .24, .130, .22)
    box_of(p, inside, '8fae6a', 'f2f1ea', -.165, 1.312, -.03, .20, .080, .22)
    box_of(p, inside, 'c98a62', 'f2f1ea', -.060, 1.466, -.03, .30, .090, .22)
    coils(p, seam, .24, .30, 1.60, back, 8)
    # Three pots of herbs on a tray: thyme, parsley, basil.
    b(herbs, '9f7a55', -.080, 1.783, -.020, .360, .018, .180, .006)
    for s in (-1, 1):
        b(herbs, '8a6746', -.080, 1.794, -.020 + s * .084, .360, .020, .012, .004)
    for k, (tone_, high) in enumerate((('5d8a50', .070), ('497244', .084), ('6f9a55', .062))):
        x = -.195 + .115 * k
        p.turned(herbs, 'ae6b4e', x, 1.792, -.020, [(.030, 0), (.041, .052), (.046, .053), (.046, .066), (.038, .067)], count=12, shade_lo=.8)
        for n in range(7):
            a = n * 2.4
            q = .010 + .0048 * n
            p.turned(herbs, tone_, x + q * cos(a), 1.850 + high * (1 - n / 9) * .62, -.020 + q * sin(a), [(.006, 0), (.023, .016), (.009, .042)], count=6, shade_lo=.7)
    low = door(p, 'DoorLow', metal, inside, seam, steel, w, .072, 1.182, face, .058, (.290, .580, .860), .018)
    bar(p, metal, -.270, .880, low, .470, True, .0125, .050)
    top = door(p, 'DoorTop', metal, inside, seam, steel, w, 1.196, 1.764, face, .058, (), .018)
    bar(p, metal, -.270, 1.400, low, .300, True, .0125, .050)
    b(seam, '2d2f32', .120, 1.690, top + .002, .130, .036, .007, .003)
    b(inside, '9fd0c8', .120, 1.690, top + .006, .060, .012, .002)
    p.fixed()
    path = 'public/models/props/home/fridge-good.glb'
    p.save(path, dict(hearth_kind='prop'), lead=metal)
    write_contract(path, SOURCE, 'furniture', 'home/fridge-good', contacts={'floor': [0, 0, 0], 'handle': [-.270, .990, low + .050]}, moving=['DoorLow', 'DoorTop'])


def cream():
    """0.78 x 0.77 x 1.77 m: two rounded doors in cream enamel with long brass bars and bands."""
    p = FurnPiece('rowan_fridge')
    b = p.box
    tone = 'ece4d2'
    paint = p.material('FridgeEnamel', .40, base_color=tone)
    inside = p.material('FridgeInside', .42)
    seam = p.material('FridgeSeam', .75)
    brass = p.material('Brass', .29, .68, base_color=BRASS_HI)
    p.part(paint, 'body')
    for m in (inside, seam, brass):
        p.part(m, 'none')
    w, back, face = .780, -.360, .276
    for i in (-1, 1):
        for j in (-1, 1):
            p.disc(seam, SEAM, i * .31, 0, j * .25 - .01, .028, .080, 12, True)
    b(seam, SEAM, 0, .070, .250, .700, .070, .020, .006)
    for i in range(16):
        b(brass, BRASS_DARK, (i - 7.5) * .041, .070, .262, .025, .040, .008)
    rooms = ((.140, 1.170), (1.226, 1.706))
    case(p, paint, inside, seam, tone, w, back, face, .100, 1.760, rooms, .034)
    wide = w - .084
    for y in (.430, .690, .940, 1.470):
        shelf(p, inside, brass, y, wide, back, face)
    crisper(p, inside, brass, .152, .205, wide, back, face, 0)
    for k, x in enumerate((-.270, -.185)):
        bottle(p, inside, 'f6f4ec', '4f7ea8', x, .436, -.03 - .04 * k, .230, .036)
    p.turned(inside, '5f7f86', .010, .436, -.02, [(.060, 0), (.100, .030), (.118, .070), (.110, .070), (.050, .030)], count=18, shade_lo=.82, close_top=False)
    heap(p, inside, ('e2c04a', 'e8cb5c', 'd9b23d', 'e2c04a', 'e8cb5c', 'd9b23d'), .010, .470, -.02, .030)
    jar(p, inside, 'a8413a', .200, .436, .02, .135)
    jar(p, inside, 'd9913f', .280, .436, -.06, .150)
    # A cake under a glass, half of it gone.
    p.turned(inside, 'f0e6cc', -.180, .696, -.02, [(.050, 0), (.040, .020), (.120, .030), (.124, .038)], count=18, shade_lo=.84)
    p.turned(inside, '8e4f36', -.180, .734, -.02, [(.088, 0), (.088, .062), (.080, .068)], count=18, shade_lo=.84)
    p.turned(inside, 'f6ead6', -.180, .800, -.02, [(.090, 0), (.090, .010), (.080, .018)], count=18)
    box_of(p, inside, 'f0c75e', 'c4583f', .050, .696, .03, .130, .060, .085)
    b(inside, 'e9c46a', .240, .734, -.02, .140, .078, .120, .010, .2)
    for k, tone_ in enumerate(('e6dbc0', 'b98345', '6f8f4e', '8e4f36')):
        jar(p, inside, tone_, -.275 + .100 * k, .946, -.05 + .05 * (k % 2), .125 + .015 * (k % 3))
    b(inside, 'cdb38a', .220, .972, .00, .200, .050, .120, .008)
    for k in range(12):
        p.turned(inside, 'f0dcc0', .137 + .033 * (k % 6), .990, -.024 + .046 * (k // 6), [(.012, 0), (.016, .014), (.006, .034)], count=6)
    box_of(p, inside, '86b3c9', 'f2f1ea', -.190, 1.236, -.03, .25, .085, .26)
    box_of(p, inside, 'dfe9ec', 'c4583f', .150, 1.236, -.02, .26, .130, .24)
    box_of(p, inside, '8fae6a', 'f2f1ea', -.190, 1.322, -.03, .22, .080, .24)
    box_of(p, inside, 'c98a62', 'f2f1ea', .060, 1.476, -.03, .34, .090, .24)
    coils(p, seam, .27, .34, 1.62, back, 8)
    low = door(p, 'DoorLow', paint, inside, seam, tone, .768, .112, 1.192, face, .066, (.330, .620, .900), .028)
    bar(p, brass, -.318, .900, low, .440, True, .0115, .046)
    b(brass, BRASS, 0, .170, low + .002, .640, .014, .008, .004)
    note(p, inside, .140, .930, low, .120, .155, 'f3e8c9', 'b4604c', 4, -.07)
    note(p, inside, -.080, 1.010, low, .130, .096, '7f9a90', 'd9a455', 0, .10)
    top = door(p, 'DoorTop', paint, inside, seam, tone, .768, 1.206, 1.752, face, .066, (), .028)
    bar(p, brass, -.318, 1.420, top, .300, True, .0115, .046)
    b(brass, BRASS, 0, 1.262, top + .002, .640, .014, .008, .004)
    p.turn(brass, BRASS_HI, .010, 1.620, top - .002, [(.034, 0), (.034, .007), (.027, .012), (0, .012)], 20)
    for node, y in (('DoorLow', .250), ('DoorLow', 1.060), ('DoorTop', 1.640)):
        p.group = p.groups[node]
        b(brass, BRASS, .386, y, face + .044, .014, .075, .044, .005)
    p.fixed()
    path = 'public/models/props/kitchen/fridge.glb'
    p.save(path, dict(hearth_id='fridge', hearth_kind='kitchen', hearth_line='rowan', hearth_label='Fridge'), lead=brass)
    write_contract(path, SOURCE, 'furniture', 'kitchen/fridge', contacts={'floor': [0, 0, 0], 'handle': [-.318, 1.000, top + .046]}, moving=['DoorLow', 'DoorTop'])


if __name__ == '__main__':
    plain()
    good()
    cream()
