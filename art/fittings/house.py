"""What the lane's houses came with, and the kit's pieces after them: the bed, the cupboards, the pantry,
the rugs by the front doors and the record player.

Run from repo root: python3 -B art/fittings/house.py
"""
from math import sin, cos, pi, exp
from furn import (
    FurnPiece, write_contract, unit,
    BRASS, BRASS_DARK, BRASS_HI,
    WALNUT, WALNUT_LIGHT, WALNUT_DARK,
    OAK, OAK_LIGHT, OAK_DARK,
    WHITE, CREAM, LINEN,
)
from bedroom import quilt_normal

SOURCE = 'art/fittings/house.py'


def bowed(p, m, color, x0, x1, n, middle, high, z, deep, r, shade=1.0):
    """A rail along x with rounded edges whose middle line rises and falls with x. Its ends are let into the posts."""
    h, d = high / 2, deep / 2
    ring = [(-d, -h + r), (-d, h - r), (-d + r, h), (d - r, h), (d, h - r), (d, -h + r), (d - r, -h), (-d + r, -h)]
    for a, b in zip(ring, ring[1:] + ring[:1]):
        rows = []
        for dz, dy in (a, b):
            row = []
            for i in range(n + 1):
                x = x0 + (x1 - x0) * i / n
                up = (middle(x + .01) - middle(x - .01)) / .02
                normal = unit((-up * (b[0] - a[0]), b[0] - a[0], -(b[1] - a[1])))
                row.append(((x, middle(x) + dy, z + dz), normal, (x * 2, (dy + dz) * 2), shade * (.88 + .12 * (dy / h * .5 + .5))))
            rows.append(row)
        p.grid(m, color, rows, True)


def panelled(p, wood, tones, x, y, z, w, h, stile=.05, mullion=False, r=.004):
    """A framed door or side: stiles and rails proud of a raised panel, the joint in shade. z is the back of the frame."""
    dark, mid, light = tones
    b = p.box
    b(wood, dark, x, y, z + .005, w - .012, h - .012, .010)
    for s in (-1, 1):
        b(wood, mid, x + s * (w - stile) / 2, y, z + .011, stile, h, .022, r, upright=True)
        b(wood, mid, x, y + s * (h - stile * 1.15) / 2, z + .0105, w - stile * 2 + .004, stile * 1.15, .019)
    inner_w, inner_h = w - stile * 2, h - stile * 2.3
    fields = [(0, inner_h)]
    if mullion:
        b(wood, mid, x, y + inner_h * .18, z + .0105, inner_w + .004, stile, .019)
        fields = [(-inner_h * .5 + inner_h * .34 - stile * .25, inner_h * .68 - stile * .5),
                  (inner_h * .5 - inner_h * .16 + stile * .25, inner_h * .32 - stile * .5)]
    for dy, fh in fields:
        b(wood, light, x, y + dy, z + .012, inner_w - .026, fh - .026, .011, .005, upright=True)


def drape(p, cloth, tone, at, nu, nv, paint, uv):
    """A cloth laid over the bed: its upper face, and the turned-under hem at both sides, so that it is closed."""
    rows = []
    for j in range(nv + 1):
        row = []
        for i in range(nu + 1):
            a, t = -1 + 2 * i / nu, j / nv
            row.append((at(a, t), quilt_normal(at, a, t, nu, nv), (a * uv[0], t * uv[1]), paint(a, t)))
        rows.append(row)
    p.grid(cloth, tone, rows, True)
    for s in (-1, 1):
        edge = [at(s, j / nv) for j in range(nv + 1)]
        p.grid(cloth, tone, [[(q, (s, -.3, 0), (0, j / nv), .66) for j, q in enumerate(edge)],
                             [((q[0] - s * .05, q[1] + .012, q[2]), (0, -1, 0), (.1, j / nv), .6) for j, q in enumerate(edge)]], s < 0)


def bed():
    """The bed of six of the lane's houses and of the building kit (1.14 x 1.71 m, sheet at 0.50, cover at 0.55).

    A spindle bed in walnut: square posts on brass-shod feet with turned caps, a bowed top rail over nine spindles,
    a corded mattress, two pillows, a brick-red channelled cover turned back to its linen and a knitted throw.
    A swatch dyes the cover. The sheets and the undyed wool of the throw go with any of them.
    """
    p = FurnPiece('Bed.kit')
    b, c = p.box, p.disc
    wood = p.material('BedTimber', .46, relief='oak', diffuse='grain', base_color=WALNUT_LIGHT)
    linen = p.material('BedSheet', .9, relief='linen', base_color=WHITE)
    cover = p.material('BedCover', .86, relief='linen', base_color='b4604c')
    throw = p.material('BedThrow', .92, relief='linen', base_color='cdbf9f')
    brass = p.material('Brass', .29, .68, base_color=BRASS_HI)
    p.part(linen, 'none')
    p.part(cover, 'cloth')
    p.part(throw, 'none')

    px, head, foot = .533, -.818, .798
    for s in (-1, 1):
        for z, h in ((head, 1.045), (foot, .505)):
            p.turned(brass, BRASS, s * px, 0, z, [(.022, 0), (.026, .006), (.030, .046)], count=10, shade_lo=.78)
            b(wood, WALNUT, s * px, .046 + (h - .046) / 2, z, .068, h - .046, .068, .009, upright=True)
            p.turned(wood, WALNUT_LIGHT, s * px, h, z, [(.030, 0), (.034, .010), (.022, .020), (.031, .044), (.024, .062), (.004, .071)], count=12, shade_lo=.84)
        b(wood, WALNUT_DARK, s * .522, .295, -.01, .034, .125, 1.56)
        b(wood, WALNUT_LIGHT, s * .530, .352, -.01, .040, .022, 1.56, .005)
    b(wood, WALNUT_DARK, 0, .300, -.01, 1.02, .022, 1.56)

    # The head: a bowed rail, a straight one, and spindles between them. The foot is the same, low.
    arch = lambda x: .955 + .070 * cos(pi * x / 1.05)
    bowed(p, wood, WALNUT_LIGHT, -.505, .505, 14, arch, .074, head, .042, .010)
    b(wood, WALNUT, 0, .560, head, 1.0, .060, .036, .007)
    b(wood, WALNUT_DARK, 0, .335, head, 1.0, .13, .030)
    for i in range(9):
        x = (i - 4) * .108
        top = arch(x) - .03
        p.turned(wood, WALNUT, x, .585, head, [(.009, 0), (.014, (top - .585) * .42), (.014, (top - .585) * .58), (.009, top - .585)], count=6, shade_lo=.86, close_bottom=False, close_top=False)
    low = lambda x: .440 + .030 * cos(pi * x / 1.05)
    bowed(p, wood, WALNUT_LIGHT, -.505, .505, 10, low, .056, foot, .040, .009)
    b(wood, WALNUT_DARK, 0, .262, foot, 1.0, .10, .030)
    for i in range(9):
        x = (i - 4) * .108
        top = low(x) - .02
        p.turned(wood, WALNUT, x, .300, foot, [(.009, 0), (.013, (top - .3) / 2), (.009, top - .3)], count=6, shade_lo=.84, close_bottom=False, close_top=False)

    # The mattress, its two cords, and the pillows.
    # (A little less than its cover all round, or its corners come through where somebody lies.)
    b(linen, CREAM, 0, .402, -.024, .975, .188, 1.500, .055)
    for y in (.345, .468):
        x, z, r = .490, .752, .055
        path = [(sx * (x - r) + r * cos(t), y, -.024 + sz * (z - r) + r * sin(t)) for sx, sz, t0 in ((1, 1, 0), (-1, 1, pi / 2), (-1, -1, pi), (1, -1, pi * 1.5))
                for t in (t0, t0 + pi / 4, t0 + pi / 2)]
        p.tube(linen, LINEN, path + path[:1], .006, 4)
    for s in (-1, 1):
        p.cushion(linen, WHITE, s * .247, .562, -.610, .462, .128, .310, nu=10, nv=7, nw=2, dent=.008, crown=.018,
                  crease=.0035, tilt=-.22, seed=1.9 + s, seam_shade=.80, pinch=.85)

    # The cover, with its linen turned back over the top edge.
    def lie(a, t):
        x, z = a * .548, -.335 + t * 1.095
        side, end = max(0, (abs(a) - .87) / .13), max(0, (t - .93) / .07)
        channel = (.5 + .5 * cos(6 * pi * a)) ** 3
        y = .552 + .006 * sin(12 * x + 3 * z) + .004 * sin(21 * z + 5 * x) - .007 * channel - max(.115 * side ** 2, .038 * end ** 2)
        return x, y, z
    columns = 24
    drape(p, cover, 'b4604c', lie, columns, 14,
          lambda a, t: max(.62, .99 - .12 * (.5 + .5 * cos(6 * pi * a)) ** 3 - .8 * max(0, abs(a) - .86)), (1.1, 1.3))
    # (The piping stands a little proud. The cover has to be higher, longer and wider than what lies on it: whoever gets
    # in lifts all that is within its box, and what is not stays behind under them.)
    p.tube(cover, 'c67a64', [(x, y + .007, z) for x, y, z in (lie(-1 + i / 9, 0) for i in range(19))], .015, 6)
    # Use the same columns for the folds, hems and piping. A coarser layer cuts across
    # the steep roll at the sides and lets flecks of the quilt through the wool.
    across = [-1 + 2 * i / columns for i in range(columns + 1)]

    def turned_back(a, t):
        x, y, z = lie(a, .012 + t * .150)
        return x, y + .011 + .004 * sin(pi * t), z
    drape(p, linen, WHITE, turned_back, columns, 2, lambda a, t: .96 - .10 * abs(2 * t - 1), (1.1, .25))
    p.tube(linen, LINEN, [turned_back(a, 1) for a in across], .005, 4)

    # A knitted throw across the foot, two ribs to its border.
    def knit(a, t):
        x, y, z = lie(a, .665 + t * .225)
        # (The ribs run out towards the sides, or the hem would be a saw.)
        return x, y + .009 + .0035 * min(1, 4 * (1 - abs(a))) * cos(2 * pi * 5 * t), z
    drape(p, throw, 'cdbf9f', knit, columns, 10, lambda a, t: .88 + .11 * cos(2 * pi * 5 * t), (1.3, .5))
    for t in (0, 1):
        p.tube(throw, 'e4d8bc', [knit(a, t) for a in across], .006, 5)

    path = 'src/building/assets/bed.glb'
    p.save(path, dict(hearth_kind='prop'), lead=linen)
    write_contract(path, SOURCE, 'furniture', 'bed',
                   contacts={'floor': [0, 0, 0], 'mattress': [0, .5, 0], 'pillow': [.247, .62, -.61]})


def crockery(p, ware, wide, back, front, low, high, wood):
    """Shelves of dishes, the fuller side behind the leaf that opens (+X): plates, bowls, cups and a jug, some in blue."""
    b = p.box
    z = (back + front) / 2
    n = max(2, round((high - low) / .27))
    step = (high - low) / n
    white, blue, clay = 'f0ebdf', '5f7f93', 'b9714f'

    def plates(x, y, r, tones):
        for k, tone in enumerate(tones):
            p.turned(ware, tone, x, y + k * .011, z, [(r * .55, 0), (r * .62, .003), (r, .011), (r * .96, .015)], count=16, shade_lo=.86)

    def bowls(x, y, r, tones):
        for k, tone in enumerate(tones):
            p.turned(ware, tone, x, y + k * .020, z + .01, [(r * .45, 0), (r * .5, .006), (r * .9, .036), (r, .058), (r * .94, .058)], count=14, shade_lo=.8)

    def cup(x, y, tone, dz=0):
        p.turned(ware, tone, x, y, z + dz, [(.024, 0), (.033, .008), (.037, .066), (.033, .066)], count=12, shade_lo=.82)
        p.tube(ware, tone, [(x + .034, y + .054, z + dz), (x + .056, y + .046, z + dz), (x + .056, y + .024, z + dz), (x + .033, y + .016, z + dz)], .005, 6)

    for i in range(n):
        y = low + i * step
        if i:
            b(wood, WALNUT, 0, y - .008, z, wide, .016, front - back - .010)
        kind = i % 4
        if kind == 0:
            plates(.115, y, .098, (white, white, blue, white, white, blue))
            bowls(-.120, y, .080, (clay, clay))
        elif kind == 1:
            bowls(.085, y, .066, (white, blue, white))
            cup(.205, y, blue, .03)
            cup(.190, y, white, -.07)
            plates(-.120, y, .090, (blue, white, white))
        elif kind == 2:
            for k, (x, dz, tone) in enumerate(((.060, .04, white), (.150, .04, clay), (.240, .04, white), (.100, -.06, blue), (.195, -.06, white))):
                cup(x, y, tone, dz)
            p.turned(ware, '7f9a90', -.120, y, z, [(.040, 0), (.060, .030), (.056, .090), (.036, .124), (.044, .150), (.038, .150)], count=14, shade_lo=.8)
        else:
            p.turned(ware, white, .110, y, z, [(.050, 0), (.078, .020), (.088, .070), (.066, .100), (.030, .116), (.012, .122), (.014, .138)], count=16, shade_lo=.82)
            p.turned(ware, 'd9a455', .225, y, z, [(.036, 0), (.040, .010), (.040, .110), (.032, .124), (.034, .140)], count=12, shade_lo=.84)
            bowls(-.120, y, .085, (white, white))


def cabinet(p, wood, brass, ware, w, d, h, drawers=True):
    """A two-door press: bracket feet, a panelled case, doors on brass hinges, and a stepped cornice. Front at +Z."""
    b, c = p.box, p.disc
    tones = (WALNUT_DARK, WALNUT, WALNUT_LIGHT)
    back, face = -d / 2, d / 2 - .034
    deep, mid = face - back, (face + back) / 2
    foot = .085
    for s in (-1, 1):
        # Bracket feet: a block at the corner and a curved ear to either side of it.
        for z in (back + .035, face - .016):
            b(wood, WALNUT_DARK, s * (w / 2 - .035), foot / 2, z, .070, foot, .070 if z < 0 else .050, .008 if z > 0 else 0)
        b(wood, WALNUT_DARK, s * (w / 2 - .095), foot * .68, face, .060, foot * .62, .022)
        b(wood, WALNUT_DARK, s * (w / 2 - .145), foot * .84, face, .050, foot * .32, .020)
    b(wood, WALNUT_DARK, 0, foot + .020, mid, w, .044, deep + .022, .008)
    top = h - .066
    base = foot + .040
    tall = (.190 if h > 1.3 else .135) if drawers else 0
    room = base + .012 + (tall + .024 if drawers else 0)
    if room > base + .02:
        b(wood, WALNUT_DARK, 0, (base + room) / 2, mid, w - .030, room - base, deep - .006)
    # Above the drawers there is a room: its back, two sides, its ceiling, and the shelves with the dishes.
    b(wood, WALNUT_DARK, 0, (room + top) / 2, back + .012, w - .030, top - room, .018)
    for s in (-1, 1):
        b(wood, WALNUT_DARK, s * (w / 2 - .024), (room + top) / 2, mid, .018, top - room, deep - .006)
    b(wood, WALNUT_DARK, 0, top - .009, mid, w - .030, .018, deep - .006)
    b(wood, WALNUT, 0, room + .004, mid, w - .060, .008, deep - .030)
    crockery(p, ware, w - .066, back + .030, face - .016, room + .008, top - .018, wood)
    # Sides: a frame round two sunk fields, as on the doors.
    for s in (-1, 1):
        x = s * (w / 2 - .012)
        for z in (back + .028, face - .028):
            b(wood, WALNUT, x, (base + top) / 2, z, .018, top - base, .056, .004, upright=False)
        for y in (base + .035, base + (top - base) * .48, top - .035):
            b(wood, WALNUT, x, y, mid, .016, .064, deep - .106)
    # The cornice: a cove, a shelf and a lip, each wider than the one below.
    b(wood, WALNUT, 0, top + .009, mid + .004, w - .006, .022, deep + .016)
    b(wood, WALNUT_DARK, 0, top + .027, mid + .007, w + .016, .018, deep + .030, .005)
    b(wood, WALNUT_LIGHT, 0, h - .015, mid + .010, w + .040, .030, deep + .046, .010)
    low = base + .012
    if drawers:
        for s in (-1, 1):
            x, y, dw = s * (w - .050) / 4, low + tall / 2, (w - .050) / 2 - .008
            b(wood, WALNUT, x, y, face + .008, dw, tall, .020, .004)
            b(wood, WALNUT_LIGHT, x, y, face + .016, dw - .044, tall - .044, .010, .004)
            p.cup_pull(brass, BRASS_HI, x, y + .004, face + .021, w=.070, h=.026, d=.018)
        low += tall + .012
        b(wood, WALNUT_DARK, 0, low, face + .006, w - .044, .014, .018)
        low += .012
    high = top - .010
    door = (w - .050) / 2 - .003
    for s in (-1, 1):
        x = s * (door / 2 + .0025)
        if s > 0:
            # The leaf one takes a dish from behind: node DoorLow, hung on +X as a fridge's is (cold.py).
            p.hinge('DoorLow', (door + .0025, (low + high) / 2, face + .010))
        panelled(p, wood, tones, x, (low + high) / 2, face - .002, door, high - low, .048, mullion=h > 1.3)
        y = low + (high - low) * .46
        b(brass, BRASS_DARK, s * .026, y, face + .022, .020, .070, .004)
        c(brass, BRASS_HI, s * .026, y + .012, face + .023, .006, .012, 10)
        p.turn(brass, BRASS_HI, s * .026, y + .012, face + .033, [(.006, 0), (.0135, .006), (.0135, .012), (.007, .018), (0, .019)], 12)
        for yy in (low + .085, high - .085):
            p.turned(brass, BRASS, s * (door + .006), yy - .028, face + .018, [(.0045, 0), (.006, .003), (.006, .053), (.0045, .056)], count=8)


def cupboards():
    """The press of six houses (1.505 m: what stands on it stands at that height) and the kit's low one (1.10 m)."""
    for path, name, stem, (w, d, h) in (
            ('public/models/props/home/house-cupboard.glb', 'house_cupboard', 'home/house-cupboard', (.740, .525, 1.505)),
            ('src/building/assets/cupboard.glb', 'Cupboard.kit', 'cupboard', (.690, .420, 1.1015))):
        p = FurnPiece(name)
        wood = p.material('CupTimber', .46, relief='oak', diffuse='grain', base_color=WALNUT_LIGHT)
        brass = p.material('Brass', .29, .68, base_color=BRASS_HI)
        ware = p.material('CupWare', .34)
        p.part(wood, 'wood')
        p.part(ware, 'none')
        cabinet(p, wood, brass, ware, w, d, h)
        p.fixed()
        p.save(path, dict(hearth_kind='prop'), lead=brass)
        write_contract(path, SOURCE, 'furniture', stem, contacts={'floor': [0, 0, 0], 'top': [0, h, 0]}, moving=['DoorLow'])


def dresser():
    """The dresser of seven houses (1.28 x 0.54 x 0.875 m): six drawers between turned feet and a moulded top."""
    p = FurnPiece('dresser')
    b = p.box
    wood = p.material('DresserOak', .46, relief='oak', diffuse='grain', base_color=OAK_LIGHT)
    brass = p.material('Brass', .29, .68, base_color=BRASS_HI)
    p.part(wood, 'wood')
    w, back, face = 1.220, -.245, .222
    deep, mid = face - back, (face + back) / 2
    for s in (-1, 1):
        for z in (back + .050, face - .050):
            p.turned(wood, OAK_DARK, s * (w / 2 - .060), 0, z, [(.020, 0), (.026, .010), (.034, .050), (.040, .085), (.030, .108), (.042, .122), (.042, .136)], count=14, shade_lo=.8)
    b(wood, OAK_DARK, 0, .156, mid, w + .010, .044, deep + .014, .010)
    b(wood, OAK_DARK, 0, .500, mid - .004, w - .030, .660, deep - .014)
    # Framed ends, close on the case.
    for s in (-1, 1):
        x = s * (w / 2 - .012)
        for z in (back + .030, face - .030):
            b(wood, OAK, x, .506, z, .026, .664, .060, .006, upright=True)
        for y in (.212, .506, .802):
            b(wood, OAK, x, y, mid, .024, .070, deep - .110)
        for y in (.359, .654):
            b(wood, OAK_LIGHT, x - s * .004, y, mid, .016, .190, deep - .150, .007)
    for x in (-w / 2 + .022, 0, w / 2 - .022):
        b(wood, OAK, x, .506, face - .004, .044, .664, .022, .006, upright=True)
    for y, h in ((.279, .186), (.487, .186), (.708, .208)):
        for s in (-1, 1):
            x, dw = s * (w - .044) / 4, (w - .132) / 2 - .012
            b(wood, OAK, x, y, face + .006, dw, h, .024, .008)
            b(wood, OAK_LIGHT, x, y, face + .015, dw - .070, h - .070, .014, .008)
            for side in (-1, 1):
                p.cup_pull(brass, BRASS_HI, x + side * .140, y + .002, face + .022, w=.080, h=.030, d=.020)
    b(wood, OAK, 0, .838, mid + .006, w + .012, .020, deep + .024)
    b(wood, OAK_LIGHT, 0, .860, 0, 1.280, .030, .540, .012)
    path = 'public/models/props/bedroom/dresser.glb'
    p.save(path, dict(hearth_id='dresser', hearth_kind='bedroom_prop'), lead=brass)
    write_contract(path, SOURCE, 'furniture', 'bedroom/dresser', contacts={'floor': [0, 0, 0], 'top': [0, .875, 0]})


def pantry():
    """The kit's pantry (0.82 x 0.59 x 1.54 m): an open shelf of stores between panelled doors below and a pair above.

    The loaf on the board is its own node: the game shows it while there is food in the house.
    """
    p = FurnPiece('Pantry.kit')
    b, c = p.box, p.disc
    wood = p.material('PantryTimber', .48, relief='oak', diffuse='grain', base_color=OAK_LIGHT)
    brass = p.material('Brass', .29, .68, base_color=BRASS_HI)
    stores = p.material('PantryStores', .42)
    p.part(wood, 'wood')
    p.part(stores, 'none')
    w, back, face = .770, -.275, .252
    deep, mid = face - back, (face + back) / 2
    tones = (OAK_DARK, OAK, OAK_LIGHT)

    b(wood, OAK_DARK, 0, .040, mid - .012, w - .050, .080, deep - .050)
    b(wood, OAK, 0, .092, mid, w + .012, .028, deep + .020, .008)
    for s in (-1, 1):
        b(wood, OAK, s * (w / 2 - .014), .795, mid, .028, 1.390, deep, .006, upright=True)
        for y0, y1 in ((.150, .600), (.690, 1.430)):
            b(wood, OAK_LIGHT, s * (w / 2 + .001), (y0 + y1) / 2, mid, .010, y1 - y0, deep - .130)
    b(wood, OAK_DARK, 0, .795, back + .010, w - .050, 1.390, .018)
    # Shut below and above; the shelf between is open to the back.
    b(wood, OAK_DARK, 0, .372, mid - .004, w - .054, .540, deep - .030)
    b(wood, OAK_DARK, 0, 1.240, mid - .004, w - .054, .480, deep - .030)
    b(wood, OAK_LIGHT, 0, .660, mid + .010, w - .050, .030, deep - .002, .006)
    b(wood, OAK, 0, 1.000, mid + .008, w - .050, .026, deep - .002, .006)
    # A scalloped valance over the opening: five small arches.
    for i in range(5):
        b(wood, OAK_LIGHT, (i - 2) * .142, .980 - .007 * (i % 2), face - .006, .144, .030 + .014 * (i % 2), .016)
    for y0, y1, grip in ((.116, .636, .500), (1.022, 1.470, 1.110)):
        door = (w - .062) / 2
        for s in (-1, 1):
            panelled(p, wood, tones, s * (door / 2 + .002), (y0 + y1) / 2, face - .012, door, y1 - y0, .046, r=.004 if y0 > 1 else 0)
            p.turn(brass, BRASS_HI, s * .025, grip, face + .008, [(.005, 0), (.005, .010), (.0125, .016), (.0125, .021), (0, .028)], 10)
            for y in (y0 + .07, y1 - .07):
                b(brass, BRASS, s * (door + .005), y, face + .008, .010, .048, .010)
    b(wood, OAK, 0, 1.484, mid + .004, w - .004, .024, deep + .014)
    b(wood, OAK_DARK, 0, 1.503, mid + .006, w + .014, .016, deep + .026)
    b(wood, OAK_LIGHT, 0, 1.526, mid + .009, w + .040, .032, deep + .044, .010)

    # Stores: a stoneware crock, three jars of dry goods with brass lids, folded cloth, and the bread board.
    shelf = .675
    p.turned(stores, 'c8b79a', -.285, shelf, -.030, [(.050, 0), (.062, .012), (.066, .090), (.060, .120), (.046, .136), (.050, .148)], count=16, shade_lo=.8)
    p.turned(stores, '5f7f86', -.285, shelf + .060, -.030, [(.0672, 0), (.0672, .016)], count=16)
    for x, z, h, tone in ((-.165, -.060, .150, 'b98345'), (-.080, -.085, .120, 'e6dbc0'), (.205, -.090, .165, '8e4f36'), (.290, -.060, .125, 'd9c08c')):
        p.turned(stores, tone, x, shelf, z, [(.032, 0), (.038, .008), (.038, h - .022), (.030, h - .008)], count=10, shade_lo=.84)
        p.turned(brass, BRASS, x, shelf + h - .010, z, [(.034, 0), (.034, .018), (.029, .022)], count=10)
        b(stores, CREAM, x, shelf + h * .42, z + .0375, .036, .034, .004)
    b(stores, 'a46f45', .030, shelf + .010, .085, .300, .020, .190, .006)
    c(stores, '6d4528', .158, shelf + .0205, .085, .010, .001, 10, True)
    for k, tone in enumerate(('dcd3bf', '7f9a90', 'dcd3bf')):
        b(stores, tone, .285, shelf + .012 + k * .021, .095, .130 - k * .004, .020, .150, .006)

    p.hinge('Food.kit.loaf', (0, .700, -.040))
    crust = p.material('LoafCrust', .8, base_color='b67a42')
    p.part(crust, 'none')
    def loaf(u, v):
        # Half an ellipsoid on a flat foot, three cuts across its back.
        long = .118 * (1 - .10 * (abs(v - .5) * 2) ** 2)
        x = -cos(pi * u)
        round_ = max(0, 1 - x * x) ** .42
        a = pi * v
        cut = sum(exp(-((x - q) / .07) ** 2) for q in (-.45, 0, .45)) * sin(a) ** 2
        return x * long + .020, shelf + .019 + (.088 - .008 * cut) * round_ * sin(a) ** .8, .085 - .062 * round_ * cos(a)
    rows = []
    for j in range(9):
        row = []
        for i in range(15):
            u, v = .004 + .992 * i / 14, j / 8
            at = loaf(u, v)
            e = 1e-3
            du = [q - r for q, r in zip(loaf(min(1, u + e), v), loaf(max(0, u - e), v))]
            dv = [q - r for q, r in zip(loaf(u, min(1, v + e)), loaf(u, max(0, v - e)))]
            n = (du[2] * dv[1] - du[1] * dv[2], du[0] * dv[2] - du[2] * dv[0], du[1] * dv[0] - du[0] * dv[1])
            size = sum(q * q for q in n) ** .5
            n = tuple(q / size for q in n) if size > 1e-12 else (0, 1, 0)
            row.append((at, n if sum(a * b for a, b in zip(n, (at[0] - .02, at[1] - shelf - .04, at[2] - .085))) >= 0 else tuple(-q for q in n), (u, v), 1))
        rows.append(row)
    p.grid(crust, 'b67a42', rows)
    p.grid(crust, 'b67a42', [[(rows[0][i][0], (0, -1, 0), (0, 0), 1), (rows[-1][i][0], (0, -1, 0), (0, 1), 1)] for i in range(15)])
    # Three cuts, floury where the crust has opened.
    from math import acos
    for q in (-.45, 0, .45):
        p.tube(stores, 'e9cf9f', [loaf(acos(-(q + lean)) / pi, v) for v, lean in ((.24, -.10), (.37, -.05), (.5, 0), (.63, .05), (.76, .10))], .0055, 5)

    path = 'src/building/assets/pantry.glb'
    p.save(path, dict(hearth_kind='prop'), lead=brass)
    write_contract(path, SOURCE, 'furniture', 'pantry', contacts={'floor': [0, 0, 0], 'shelf': [0, .675, .1]})
    moving(path, 'Food.kit.loaf')


def moving(path, *names):
    """Name the nodes the game shows, hides or turns by themselves."""
    import json
    from kit import ROOT
    file = (ROOT / path).with_suffix('.model.json')
    doc = json.loads(file.read_text())
    doc['moving_parts'] = list(names)
    file.write_text(json.dumps(doc, indent=2) + '\n')


def record_player():
    """The record player of four houses, sold as the radio (0.72 x 0.40 x 0.29 m). Its front is at -Z.

    A walnut case on turned feet: two woven grilles between a lit-up dial and its three knobs, and on the deck above
    a record on its platter, a tone arm on its rest and two small switches.
    """
    p = FurnPiece('Stereo')
    b, c = p.box, p.disc
    wood = p.material('StereoWalnut', .40, relief='oak', diffuse='grain', base_color=WALNUT_LIGHT)
    brass = p.material('Brass', .29, .68, base_color=BRASS_HI)
    parts = p.material('StereoParts', .50)
    p.part(wood, 'wood')
    p.part(parts, 'none')
    for sx in (-1, 1):
        for sz in (-1, 1):
            p.turned(brass, BRASS, sx * .300, 0, sz * .092, [(.011, 0), (.016, .020)], count=8)
            p.turned(wood, WALNUT, sx * .300, .020, sz * .092, [(.016, 0), (.024, .030)], count=8)
    # The case: a mitred shell round a sunk front.
    b(wood, WALNUT, 0, .058, 0, .716, .022, .276, .005)
    for s in (-1, 1):
        b(wood, WALNUT, s * .347, .197, 0, .022, .262, .276, .006, upright=True)
    b(wood, WALNUT_DARK, 0, .197, -.010, .676, .262, .244)
    b(wood, WALNUT_LIGHT, 0, .334, 0, .720, .020, .282, .007)
    # Two grilles of woven cloth, each behind five fine bars.
    for s in (-1, 1):
        b(parts, 'b59a6c', s * .222, .198, .114, .218, .226, .008)
        for k in range(7):
            b(parts, 'd3bb8c' if k % 2 else '8f774f', s * .222, .107 + k * .030, .1185, .214, .014, .003)
        for k in range(5):
            b(wood, WALNUT_LIGHT, s * .222 + (k - 2) * .043, .198, .124, .007, .226, .010)
        for y in (.080, .316):
            b(wood, WALNUT, s * .222, y, .124, .226, .012, .014)
    # The dial: an ivory scale with its marks and a red pointer, in a brass frame.
    b(wood, WALNUT, 0, .198, .114, .206, .240, .010)
    b(brass, BRASS, 0, .258, .121, .178, .082, .008)
    b(parts, 'f3e6c4', 0, .258, .1245, .160, .064, .005)
    for k in range(9):
        b(parts, '5a4a36', (k - 4) * .0168, .271, .1274, .0018, .016 if k % 4 == 0 else .009, .0008)
    for k in range(3):
        b(parts, '5a4a36', (k - 1) * .050, .245, .1274, .030, .0035, .0008)
    b(parts, 'b5402c', .024, .258, .1278, .0028, .056, .0012)
    for x, r in ((-.062, .017), (0, .024), (.062, .017)):
        c(brass, BRASS_DARK, x, .142, .118, r * 1.2, .003, 10)
        p.turn(parts, 'eadfc4', x, .142, .121, [(r, 0), (r, .010), (r * .84, .015), (0, .0155)], 10)
        b(brass, BRASS, x, .142 + r * .5, .1368, .003, r * .7, .002)
    # The deck.
    b(parts, '3b3834', 0, .346, 0, .660, .006, .232)
    p.turned(brass, BRASS, -.105, .347, 0, [(.108, 0), (.109, .004), (.107, .010)], count=20)
    groove = [(.103, 0), (.103, .003)] + [(.103 - k * .0125, .003 + .0012 * (k % 2)) for k in range(1, 5)] + [(.034, .003)]
    p.turned(parts, '211f22', -.105, .357, 0, groove, count=20, shade_lo=.9, close_top=False)
    p.turned(parts, 'bf5a38', -.105, .3602, 0, [(.034, 0), (.033, .0006)], count=16, shade_lo=.95, close_bottom=False)
    c(brass, BRASS_HI, -.105, .3600, 0, .0035, .012, 8, True)
    c(brass, BRASS_DARK, .090, .349, -.066, .022, .010, 12, True)
    c(brass, BRASS, .090, .359, -.066, .012, .018, 10, True)
    p.tube(brass, BRASS_HI, [(.090, .373, -.100), (.090, .373, -.066), (.088, .374, 0), (.070, .372, .052), (.052, .370, .078)], .0042, 5)
    b(parts, 'eadfc4', .048, .367, .084, .014, .010, .024)
    b(brass, BRASS_DARK, .090, .371, -.108, .020, .016, .018)
    b(wood, WALNUT, .235, .353, 0, .130, .010, .190)
    for z, tone in ((-.050, 'eadfc4'), (0, 'eadfc4'), (.050, 'b5402c')):
        p.turned(parts, tone, .235, .358, z, [(.017, 0), (.017, .008), (.013, .012)], count=10)
    # Behind: a pressed back with its slots.
    b(parts, '6b5846', 0, .197, -.134, .640, .236, .006)
    for k in range(5):
        b(parts, '2a2420', 0, .140 + k * .020, -.1375, .300, .007, .002)
    p.turn(parts, '2a2420', .240, .120, -.1375, [(0, 0), (.010, 0), (.010, -.004), (0, -.004)], 10)

    # The houses and the shop know it with its front at -Z.
    for group in p.groups.values():
        for vertices, _ in group.values():
            for i, ((x, y, z), (nx, ny, nz), uv, paint) in enumerate(vertices):
                vertices[i] = ((-x, y, -z), (-nx, ny, -nz), uv, paint)
    path = 'src/building/assets/stereo.glb'
    p.save(path, dict(hearth_kind='prop'), model_class='accessory', lead=brass)
    write_contract(path, SOURCE, 'accessory', 'stereo', contacts={'floor': [0, 0, 0], 'dial': [0, .258, -.128]}, front='-Z')


def rug(name, w, d, tones, figure, knot=.050):
    """A flat-woven rug, its figure drawn in knots of five centimetres (knot), with a rolled hem and knotted fringes.

    tones: the letters of the figure and their colours. figure(i, j, across, along) gives the letter of a knot, counted
    from the middle, so that it comes out the same to all four corners.
    """
    p = FurnPiece(f'house_rug_{name}')
    fringe = p.material('RugFringe', .92, relief='linen', base_color='e9dcc0')
    weave = p.material('RugWeave', .90, relief='linen')
    p.part(fringe, 'none')
    p.part(weave, 'cloth')
    long = w - .100
    nx, nz = round(long / knot), round(d / knot)
    sx, sz, top = long / nx, d / nz, .0125
    letters = [[figure(int(abs(i + .5 - nx / 2)), int(abs(j + .5 - nz / 2)), nx // 2, nz // 2) for j in range(nz)] for i in range(nx)]

    def runs(lines):
        # Runs of one colour are one face: (line, from, to, letter).
        found = []
        for n, line in enumerate(lines):
            at = 0
            while at < len(line):
                end = at
                while end < len(line) and line[end] == line[at]:
                    end += 1
                found.append((n, at, end, line[at]))
                at = end
        return found

    along, across = runs(list(zip(*letters))), runs(letters)
    for n, at, end, letter in min(along, across, key=len):
        i0, i1, j0, j1 = (at, end, n, n + 1) if len(along) <= len(across) else (n, n + 1, at, end)
        # (Every other thread lies a shade darker.)
        p.grid(weave, tones[letter], [[((x, top, z), (0, 1, 0), (x * 2, z * 2), .91 if n % 2 else .97) for x in (i0 * sx - long / 2, i1 * sx - long / 2)]
                                      for z in (j0 * sz - d / 2, j1 * sz - d / 2)], True)
    # (Backed with jute, which no swatch colours.)
    p.grid(fringe, 'e9dcc0', [[((x, .002, z), (0, -1, 0), (x * 2, z * 2), .9) for x in (-long / 2, long / 2)] for z in (-d / 2, d / 2)])
    # The hem is rolled all round.
    x, z, r = long / 2, d / 2, .012
    path = [(sx_ * (x - r) + r * cos(t), .0085, sz_ * (z - r) + r * sin(t)) for sx_, sz_, t0 in ((1, 1, 0), (-1, 1, pi / 2), (-1, -1, pi), (1, -1, pi * 1.5)) for t in (t0, t0 + pi / 2)]
    p.tube(weave, tones['hem'], path + path[:1], .0085, 6)
    n = round(d / (knot + .002))
    for s in (-1, 1):
        for k in range(n):
            at = -d / 2 + (k + .5) * d / n
            lean = .010 * sin(k * 2.4 + s)
            rows = []
            for t, radius in ((0, .006), (.25, .0085), (1, .0105)):
                row = []
                for q in range(6):
                    a = 2 * pi * q / 5
                    row.append(((s * (long / 2 + t * .050), max(.0015, .009 - .0035 * t + radius * .55 * sin(a)), at + lean * t + radius * cos(a)),
                                unit((.1 * s, sin(a), cos(a))), (t * .1, q / 5), .84 + .16 * (sin(a) * .5 + .5)))
                rows.append(row)
            p.grid(fringe, 'e9dcc0', rows, s > 0)
    path = f'public/models/props/home/house-rug-{name}.glb'
    p.save(path, dict(hearth_kind='dressing'), model_class='accessory', lead=fringe)
    write_contract(path, SOURCE, 'accessory', f'home/house-rug-{name}', contacts={'floor': [0, .0015, 0], 'middle': [0, top, 0]})


def rugs():
    """The rugs inside the front doors. They were one brick-red slab in every house; now there are three, and Ash's great one."""
    def border(i, j, a, b):
        edge = min(a - i, b - j)
        return 'e' if edge <= 1 else 'l' if edge == 2 else None

    def medallions(i, j, a, b):
        if found := border(i, j, a, b):
            return found if found == 'l' else 'e' if (i + j) % 4 else 'g'
        u = i if i <= a // 3 else abs(i - 2 * a // 3)
        ring = u + j
        return 'l' if ring in (4, 5) else 'd' if ring < 3 else 'g' if ring in (3, 8) else 'f'

    def bands(i, j, a, b):
        if a - i <= 1:
            return 'e'
        k = i % 9
        if k in (0, 8):
            return 'l'
        if k in (1, 7):
            return 'g'
        return 'd' if abs(k - 4) + abs(j % 8 - 4) == 2 else 'g' if k == 4 and j % 8 == 4 else 'f'

    def steps(i, j, a, b):
        if found := border(i, j, a, b):
            return found
        k = (i + j * 2) % 16
        return 'd' if k < 3 else 'g' if k in (3, 15) else 'e' if k in (8, 9) else 'f'

    def great(i, j, a, b):
        edge = min(a - i, b - j)
        if edge <= 1:
            return 'e'
        if edge <= 5:
            return 'l' if edge in (2, 5) else 'd' if (i + j) % 6 < 3 else 'g'
        ring = i * 2 // 3 + j
        return 'l' if ring in (6, 13) else 'd' if ring < 4 else 'g' if ring in (4, 5, 14) else 'd' if 9 <= ring <= 10 else 'f'

    rug('brick', 2.60, 1.45, dict(f='b8503f', e='7f3430', l='eedfc0', d='35505c', g='d39a52', hem='7f3430'), medallions)
    rug('indigo', 2.60, 1.45, dict(f='3f5f78', e='2c4257', l='ece0c6', d='c06a45', g='8fb0b0', hem='2c4257'), bands)
    rug('moss', 2.60, 1.45, dict(f='738a68', e='4e6450', l='eee2c4', d='a9523f', g='d6a557', hem='4e6450'), steps)
    rug('great', 3.40, 2.40, dict(f='8c3d45', e='5d2a33', l='f0e2c4', d='40616a', g='cf9650', hem='5d2a33'), great, .070)


if __name__ == '__main__':
    bed()
    cupboards()
    dresser()
    pantry()
    record_player()
    rugs()
