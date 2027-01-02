"""The kit's small machines and the bin, in the cream enamel and brass of the Rowan kitchen; the two chairs with padded
backs, the guitar of the study, and five things people hold.

Run from repo root: python3 -B art/fittings/appliances.py
"""
from math import sin, cos, pi, tau, copysign
from furn import (
    FurnPiece, write_contract, unit,
    BRASS, BRASS_DARK, BRASS_HI,
    WALNUT, WALNUT_LIGHT, WALNUT_DARK,
    OAK_LIGHT, WHITE,
)
from rooms import facing
from rowan import PAINT, PAINT_LOW, SEAM, IRON, bar

SOURCE = 'art/fittings/appliances.py'


def rod(p, m, tone, sections, axis='y', power=1.0, count=16, ends=True, shade=(.84, 1.0)):
    """A solid through cross-sections (along, half a, half b, middle a, middle b): round, or a rounded box below power 1.

    Along y the halves go with x and z, along z with x and y."""
    def place(t, a, b): return (a, t, b) if axis == 'y' else (a, b, t)
    def at(k, j):
        t, ha, hb, ca, cb = (tuple(sections[k]) + (0, 0))[:5]
        c, s = cos(tau * j / count), sin(tau * j / count)
        return place(t, ca + ha * copysign(abs(c) ** power, c), cb + hb * copysign(abs(s) ** power, s))
    def minus(a, b): return [i - q for i, q in zip(a, b)]
    low, high = min(s[0] for s in sections), max(s[0] for s in sections)
    rows = []
    for k in range(len(sections)):
        row = []
        t, ha, hb, ca, cb = (tuple(sections[k]) + (0, 0))[:5]
        middle = place(t, ca, cb)
        for j in range(count + 1):
            q = at(k, j)
            u, v = minus(at(k, j + 1), at(k, j - 1)), minus(at(min(k + 1, len(sections) - 1), j), at(max(k - 1, 0), j))
            n = (u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0])
            size = sum(i * i for i in n) ** .5
            out = minus(q, middle)
            n = tuple(i / size for i in n) if size > 1e-12 else place(1, 0, 0)
            if sum(i * o for i, o in zip(n, out)) < 0: n = tuple(-i for i in n)
            row.append((q, n, (j / count, t * 2), shade[0] + (shade[1] - shade[0]) * (t - low) / max(1e-6, high - low)))
        rows.append(row)
    facing(p, m, tone, rows)
    if ends:
        for k, way in ((0, -1), (len(sections) - 1, 1)):
            t, ha, hb, ca, cb = (tuple(sections[k]) + (0, 0))[:5]
            n = place(way, 0, 0) if axis == 'y' else (0, 0, way)
            facing(p, m, tone, [[(at(k, j), n, (j / count, 0), shade[way > 0]) for j in range(count + 1)],
                                [(place(t, ca, cb), n, (0, 0), shade[way > 0]) for j in range(count + 1)]])


def enamels(p):
    enamel = p.material('CaseEnamel', .40, base_color=PAINT)
    dark = p.material('CaseDark', .34, .15)
    brass = p.material('Brass', .29, .68, base_color=BRASS_HI)
    p.part(enamel, 'body')
    p.part(dark, 'none')
    return enamel, dark, brass


def clock(p, dark, brass, x, y, z, r):
    """A dial that says ten past ten."""
    p.turn(brass, BRASS_HI, x, y, z, [(r + .007, 0), (r + .007, .006), (r, .010)], 24)
    p.turn(dark, 'f3ead6', x, y, z + .005, [(r + .001, 0), (0, .0004)], 24)
    for k in range(12):
        a = tau * k / 12
        p.box(dark, IRON, x + .82 * r * sin(a), y + .82 * r * cos(a), z + .0060, .0026, r * .16, .0008, 0, -a)
    for a, long in ((1.05, .72), (-1.05, .50)):
        p.box(dark, IRON, x + .5 * long * r * sin(a), y + .5 * long * r * cos(a), z + .0066, .0036, long * r, .001, 0, -a)


def hood():
    """A cooker hood (0.77 x 0.48 x 0.67 m): a bell of cream enamel with a brass rail, and a copper flue."""
    p = FurnPiece('Hood.kit')
    b = p.box
    enamel, dark, brass = enamels(p)
    copper = p.material('HoodCopper', .32, .62, base_color='c9805a')
    p.part(copper, 'none')
    mid, back = .020, -.218
    # Every section keeps its back against the wall.
    bell = []
    for y, hw, d in ((.018, .386, .476), (.060, .386, .476), (.068, .380, .470), (.100, .342, .440), (.140, .288, .398), (.180, .232, .350), (.215, .186, .304), (.240, .166, .280)):
        bell.append((y, hw, d / 2, 0, back + d / 2))
    rod(p, enamel, PAINT, bell, power=.16, count=56, ends=False)
    rod(p, brass, BRASS_HI, [(.010, .384, .236, 0, mid), (.014, .390, .241, 0, mid), (.030, .390, .241, 0, mid), (.034, .386, .238, 0, mid)], power=.16, count=56, ends=False)
    rod(p, dark, IRON, [(.0105, .378, .230, 0, mid), (.0110, .340, .200, 0, mid)], power=.16, count=56, ends=False)
    b(dark, '3c3936', 0, .020, mid, .740, .008, .440)
    # Under it: two filters of brass slats, and a lamp at either end.
    for s in (-1, 1):
        b(brass, BRASS_DARK, s * .130, .013, mid, .240, .006, .300, .002)
        for k in range(9):
            b(dark, '2a2725', s * .130, .0095, mid - .120 + k * .030, .210, .002, .012)
        p.turned(brass, BRASS, s * .310, .006, mid, [(.030, 0), (.038, .004), (.038, .010)], count=20, close_bottom=False, close_top=False)
        p.turned(dark, 'f6ecd0', s * .310, .0075, mid, [(0, 0), (.022, .001), (.031, .005)], count=20, close_bottom=False, close_top=False)
    # A rail along the front, for a cloth; the switches.
    bar(p, brass, 0, .044, .262, .560, False, .0075, .030)
    b(enamel, WHITE, .170, .030, .292, .110, .070, .008, .003)
    b(dark, '7f9a90', .170, .010, .2965, .110, .010, .002)
    for k, x in enumerate((-.3250, .3250)):
        p.turn(brass, BRASS_HI, x, .047, .256, [(.016, 0), (.018, .004), (.016, .016), (0, .018)], 16)
    # The flue: a collar, a straight pipe with a seam and two bands, a plate at the ceiling.
    rod(p, copper, 'c9805a', [(.236, .176, .136, 0, back + .136), (.250, .176, .136, 0, back + .136), (.262, .150, .118, 0, back + .118), (.276, .138, .110, 0, back + .110), (.640, .138, .110, 0, back + .110)], power=.22, count=40, ends=False)
    rod(p, copper, 'd8946c', [(.640, .152, .118, 0, back + .118), (.646, .156, .120, 0, back + .120), (.668, .156, .120, 0, back + .120), (.670, .152, .118, 0, back + .118)], power=.22, count=40)
    for y in (.330, .590):
        rod(p, brass, BRASS, [(y - .010, .139, .111, 0, back + .111), (y - .007, .144, .114, 0, back + .114), (y + .007, .144, .114, 0, back + .114), (y + .010, .139, .111, 0, back + .111)], power=.22, count=40, ends=False)
        for x in (-.090, -.030, .030, .090):
            p.turn(brass, BRASS_HI, x, y, back + .2275, [(.0055, 0), (.004, .003), (0, .004)], 8)
    path = 'src/building/assets/hood.glb'
    p.save(path, dict(hearth_kind='prop'), lead=brass)
    write_contract(path, SOURCE, 'furniture', 'hood', contacts={'wall': [0, .340, back], 'flue': [0, .670, -.108]})


def microwave():
    """A microwave oven (0.46 x 0.37 x 0.30 m): a window with a rounded frame, a dial, a clock and a bar to pull."""
    p = FurnPiece('Heatbox.kit')
    b = p.box
    enamel, dark, brass = enamels(p)
    for i in (-1, 1):
        for j in (-1, 1):
            p.turned(dark, IRON, i * .185, 0, j * .130 - .002, [(.016, 0), (.019, .004), (.017, .022)], count=12)
    b(enamel, PAINT, 0, .160, -.008, .460, .280, .324, .022)
    b(dark, SEAM, 0, .160, .153, .436, .256, .010)
    z = .156
    # The door, its frame and its glass; a dish in the light behind it.
    for y, h in ((.266, .040), (.054, .040)):
        b(enamel, PAINT, -.066, y, z + .010, .292, h, .020, .008)
    for x, w in ((-.192, .040), (.060, .040)):
        b(enamel, PAINT, x, .160, z + .010, w, .252, .020, .008, upright=True)
    b(dark, '23292b', -.066, .160, z + .005, .226, .186, .006)
    b(dark, '39464a', -.066, .190, z + .0085, .200, .070, .001)
    rod(p, dark, '8fa3a3', [(.098, .060, .0012, -.066, z + .0092), (.104, .074, .0012, -.066, z + .0092), (.108, .078, .0012, -.066, z + .0092)], count=20, ends=False)
    bar(p, brass, .062, .160, z + .018, .150, True, .0080, .030)
    # The panel: a clock over two knobs, and a little lamp.
    b(enamel, PAINT, .156, .160, z + .010, .126, .252, .020, .008)
    clock(p, dark, brass, .156, .232, z + .020, .030)
    for k, (y, r, a) in enumerate(((.154, .024, .7), (.088, .020, -.5))):
        p.turn(dark, IRON, .156, y, z + .020, [(r + .008, 0), (r + .008, .002), (0, .0024)], 20)
        p.turn(brass, BRASS_HI, .156, y, z + .021, [(r - .002, 0), (r, .004), (r - .002, .018), (r - .007, .022), (0, .022)], 20)
        b(dark, IRON, .156 - .4 * r * sin(a), y + .4 * r * cos(a), z + .0435, .004, r * .75, .0016, 0, a)
    p.turn(dark, 'd9813a', .196, .054, z + .020, [(.006, 0), (.005, .003), (0, .004)], 10)
    # Slots in the sides and the back.
    for s in (-1, 1):
        for k in range(6):
            b(dark, SEAM, s * .2302, .220, -.110 + k * .022, .002, .050, .008)
    for k in range(7):
        b(dark, SEAM, -.090 + k * .030, .200, -.1702, .010, .080, .002)
    path = 'src/building/assets/microwave.glb'
    p.save(path, dict(hearth_kind='prop'), model_class='accessory', lead=brass)
    write_contract(path, SOURCE, 'accessory', 'microwave', contacts={'floor': [0, 0, 0], 'handle': [.062, .160, .204]})


def glazed_door(p, enamel, dark, brass, y, w, h, z, pane):
    """An oven's door: an enamel slab with a brass-framed window and its racks."""
    b = p.box
    b(enamel, PAINT, 0, y, z + .014, w, h, .034, .012)
    pw, ph, py = pane
    b(brass, BRASS, 0, py, z + .031, pw + .030, ph + .030, .010, .010)
    b(dark, '23292b', 0, py, z + .0365, pw, ph, .008, .004)
    b(dark, '39464a', 0, py + ph * .28, z + .0409, pw - .030, ph * .34, .001)
    for q in (-.18, .12):
        b(dark, '9a958a', 0, py + ph * q, z + .0412, pw - .030, .008, .002)


def wall_oven():
    """An oven at the height of the eyes (0.62 x 0.59 x 1.37 m): vents, a clock and knobs, the oven and a warming drawer."""
    p = FurnPiece('Oven.kit')
    b = p.box
    enamel, dark, brass = enamels(p)
    b(dark, IRON, 0, .040, -.010, .560, .080, .500)
    b(enamel, PAINT, 0, .725, -.010, .620, 1.290, .540, .018)
    b(dark, SEAM, 0, .725, .258, .584, 1.254, .010)
    z = .262
    b(enamel, PAINT, 0, 1.300, z + .012, .604, .116, .032, .012)
    for k in range(4):
        b(dark, SEAM, 0, 1.268 + k * .021, z + .0285, .420, .010, .003)
    b(enamel, PAINT, 0, 1.162, z + .012, .604, .140, .032, .012)
    clock(p, dark, brass, 0, 1.162, z + .028, .042)
    for x, a in ((-.220, .5), (-.125, 0), (.125, -.7), (.220, .3)):
        p.turn(dark, IRON, x, 1.162, z + .028, [(.032, 0), (.032, .003), (0, .0035)], 20)
        p.turn(brass, BRASS_HI, x, 1.162, z + .030, [(.023, 0), (.025, .004), (.023, .024), (.017, .029), (0, .029)], 20)
        b(dark, IRON, x - .010 * sin(a), 1.162 + .010 * cos(a), z + .0595, .005, .020, .002, 0, a)
    glazed_door(p, enamel, dark, brass, .772, .604, .616, z, (.400, .300, .760))
    bar(p, brass, 0, 1.020, z + .028, .460, False, .0115, .034)
    b(enamel, PAINT, 0, .272, z + .014, .604, .360, .034, .012)
    b(enamel, PAINT_LOW, 0, .250, z + .030, .500, .220, .006, .003)
    b(enamel, PAINT, 0, .250, z + .033, .480, .200, .008, .004)
    bar(p, brass, 0, .402, z + .028, .300, False, .0100, .034)
    p.turn(brass, BRASS_HI, .245, .402, z + .030, [(.020, 0), (.020, .004), (.014, .007), (0, .007)], 18)
    b(dark, SEAM, 0, .690, -.281, .500, 1.120, .004)
    for i in range(7):
        b(dark, '2c2723', 0, .300 + .13 * i, -.2835, .400, .030, .003)
    # Feet, and louvres high on either side.
    for s in (-1, 1):
        for zz in (-.200, .190):
            p.turned(dark, IRON, s * .255, 0, zz, [(.018, 0), (.022, .004), (.022, .010), (.014, .014), (.014, .060)], count=14)
        for k in range(5):
            b(dark, SEAM, s * .3102, 1.220 + k * .022, -.060, .003, .010, .220, .001)
    path = 'src/building/assets/wall-oven.glb'
    p.save(path, dict(hearth_kind='prop'), lead=brass)
    write_contract(path, SOURCE, 'furniture', 'wall-oven', contacts={'floor': [0, 0, 0], 'handle': [0, 1.020, .324]})


def dishwasher():
    """A dishwasher (0.60 x 0.59 x 0.88 m): a panelled door under a strip with a dial, lamps and a badge; its top is a worktop."""
    p = FurnPiece('Washer.kit')
    b = p.box
    enamel, dark, brass = enamels(p)
    for i in (-1, 1):
        for j in (-1, 1):
            p.turned(dark, IRON, i * .250, 0, j * .210 - .010, [(.018, 0), (.022, .004), (.016, .012), (.016, .050)], count=12)
    b(dark, IRON, 0, .068, -.020, .550, .060, .480)
    b(enamel, PAINT, 0, .470, -.008, .600, .780, .540, .016)
    b(dark, SEAM, 0, .470, .262, .564, .748, .010)
    b(enamel, PAINT, 0, .862, .002, .600, .036, .580, .014)
    z = .264
    b(enamel, PAINT, 0, .776, z + .010, .584, .112, .030, .012)
    p.turn(dark, IRON, .200, .776, z + .025, [(.036, 0), (.036, .003), (0, .0035)], 24)
    p.turn(brass, BRASS_HI, .200, .776, z + .027, [(.026, 0), (.028, .004), (.026, .010), (.018, .011)], 24)
    b(brass, BRASS_HI, .200, .776, z + .040, .012, .046, .014, .005, .5)
    for k in range(8):
        a = tau * k / 8
        b(dark, IRON, .200 + .044 * sin(a), .776 + .044 * cos(a), z + .0255, .0035, .009, .001, 0, -a)
    for k, tone in enumerate(('d9813a', '7fa36a', '7fa36a')):
        p.turn(brass, BRASS, .060 + k * .028, .776, z + .025, [(.009, 0), (.009, .003), (.007, .004)], 12)
        p.turn(dark, tone, .060 + k * .028, .776, z + .027, [(.0072, 0), (.005, .003), (0, .004)], 12)
    p.turn(brass, BRASS_HI, -.215, .776, z + .025, [(.026, 0), (.026, .004), (.021, .008), (0, .008)], 20)
    b(brass, BRASS, -.120, .776, z + .026, .110, .014, .004, .0018)
    # The door, framed as the cupboards beside it are, and a sunk kick below.
    y, h, w = .416, .588, .584
    b(enamel, PAINT_LOW, 0, y, z + .008, w - .020, h - .020, .016)
    for s in (-1, 1):
        b(enamel, PAINT, s * (w - .070) / 2, y, z + .012, .070, h, .032, .010, upright=True)
        b(enamel, PAINT, 0, y + s * (h - .070) / 2, z + .0115, w - .128, .070, .031, .010)
    b(enamel, PAINT, 0, y, z + .016, w - .164, h - .164, .016, .010)
    bar(p, brass, 0, .674, z + .026, .420, False, .0110, .038)
    for k in range(8):
        b(dark, SEAM, -.1925 + k * .055, .148, z + .0275, .030, .008, .003)
    # Its back: a plate, ribs, and the two hoses.
    b(dark, SEAM, 0, .470, -.280, .500, .680, .004)
    for k in range(6):
        b(dark, '2c2723', 0, .240 + .090 * k, -.2835, .420, .024, .004, .0015)
    for s in (-1, 1):
        p.tube(dark, '8d8a80', [(s * .180, .200, -.276), (s * .180, .190, -.292), (s * .190, .110, -.292), (s * .230, .060, -.290)], .010, 8)
    path = 'src/building/assets/dishwasher.glb'
    p.save(path, dict(hearth_kind='prop'), lead=brass)
    write_contract(path, SOURCE, 'furniture', 'dishwasher', contacts={'floor': [0, 0, 0], 'top': [0, .880, 0], 'handle': [0, .674, .328]})


def bin_():
    """A pedal bin (0.42 x 0.40 x 0.645 m) in sage enamel: a domed lid with a brass knob, hoops, and a tread."""
    p = FurnPiece('Bin.kit')
    enamel = p.material('BinEnamel', .42, base_color='8fa79a')
    dark = p.material('CaseDark', .5, .15)
    brass = p.material('Brass', .29, .68, base_color=BRASS_HI)
    p.part(enamel, 'body')
    p.part(dark, 'none')
    n, e = 40, .42
    rod(p, dark, IRON, [(0, .152, .138), (.006, .160, .145), (.050, .160, .145), (.056, .154, .140)], power=e, count=n)
    rod(p, enamel, '8fa79a', [(.050, .158, .143), (.056, .163, .147), (.300, .175, .158), (.552, .188, .170), (.560, .185, .167)], power=e, count=n, ends=False, shade=(.80, 1))
    for y, r in ((.088, .1655), (.500, .1865)):
        rod(p, brass, BRASS, [(y - .010, r - .002, r - .018), (y - .007, r + .003, r - .013), (y + .007, r + .0035, r - .0125), (y + .010, r - .001, r - .017)], power=e, count=n, ends=False)
    rod(p, dark, SEAM, [(.552, .180, .162), (.570, .180, .162)], power=e, count=n, ends=False)
    rod(p, enamel, '8fa79a', [(.566, .196, .178), (.570, .202, .184), (.584, .203, .185), (.594, .198, .180), (.608, .168, .152), (.618, .110, .100), (.621, .040, .036)], power=e, count=n, shade=(.9, 1))
    p.turned(brass, BRASS_HI, 0, .619, 0, [(.020, 0), (.013, .004), (.010, .010), (.018, .016), (.018, .021), (0, .026)], count=18)
    # The tread, its arm, and the hinge at the back.
    p.box(brass, BRASS_HI, 0, .030, .196, .096, .014, .050, .006)
    for k in range(3):
        p.box(dark, IRON, 0, .0375, .182 + k * .014, .076, .002, .006)
    p.box(brass, BRASS, 0, .028, .160, .026, .012, .050, .004)
    for s in (-1, 1):
        p.box(brass, BRASS, s * .070, .566, -.184, .030, .050, .012, .004)
    p.tube(brass, BRASS_HI, [(-.092, .580, -.192), (.092, .580, -.192)], .006, 8)
    # Handles at the sides.
    for s in (-1, 1):
        p.tube(brass, BRASS_HI, [(s * .180, .420, -.045), (s * .204, .412, -.042), (s * .208, .400, -.020), (s * .208, .400, .020), (s * .204, .412, .042), (s * .180, .420, .045)], .0065, 8)
    path = 'src/building/assets/bin.glb'
    p.save(path, dict(hearth_kind='prop'), model_class='accessory', lead=brass)
    write_contract(path, SOURCE, 'accessory', 'bin', contacts={'floor': [0, 0, 0], 'tread': [0, .037, .196]})


def host_chair():
    """The chair at the head of the table (0.54 x 0.50 x 0.99 m): a padded back in a walnut frame, and arms."""
    p = FurnPiece('host-chair')
    b = p.box
    wood = p.material('ChairWalnut', .44, relief='oak', diffuse='grain', base_color=WALNUT_LIGHT)
    cloth = p.material('ChairCloth', .9, relief='linen', base_color='b5644a')
    brass = p.material('Brass', .29, .68, base_color=BRASS_HI)
    p.part(wood, 'wood')
    p.part(cloth, 'cloth')
    lean = lambda y: -.190 - max(0, y - .44) * .105
    for s in (-1, 1):
        p.turned(wood, WALNUT, s * .222, 0, .205, [(.014, 0), (.019, .008), (.016, .060), (.023, .080), (.016, .098), (.024, .300), (.028, .360), (.019, .378), (.028, .392), (.028, .430)], count=16, shade_lo=.82)
        p.turned(brass, BRASS, s * .222, 0, .205, [(.0165, 0), (.0205, .004), (.0190, .028), (.0165, .032)], count=14)
        p.tube(wood, WALNUT, [(s * .206, .002, -.222), (s * .214, .220, -.200), (s * .218, .440, -.190), (s * .222, .700, lean(.700)), (s * .222, .930, lean(.930))], .0185, 12)
        p.turned(wood, WALNUT_LIGHT, s * .222, .926, lean(.930), [(.0185, 0), (.024, .008), (.020, .020), (.012, .028), (.019, .040), (.014, .054), (0, .060)], count=14)
        # An arm: a turned post, and a rest that swells to a scroll.
        p.turned(wood, WALNUT_LIGHT, s * .238, .452, .130, [(.015, 0), (.012, .020), (.019, .070), (.013, .120), (.018, .180), (.016, .200)], count=12)
        rod(p, wood, WALNUT_LIGHT, [(-.222, .014, .012, s * .226, .690), (-.120, .018, .0125, s * .238, .682), (.040, .023, .013, s * .245, .662), (.130, .025, .0135, s * .2445, .660), (.170, .0245, .017, s * .2445, .656), (.190, .018, .013, s * .2445, .652)], axis='z', count=14)
        p.tube(wood, WALNUT_LIGHT, [(s * .221, .180, .200), (s * .213, .180, -.202)], .011, 8)
    p.tube(wood, WALNUT_LIGHT, [(-.218, .180, 0), (.218, .180, 0)], .012, 8)
    for z in (.205, -.190):
        b(wood, WALNUT, 0, .410, z, .420, .056, .024, .008)
    for s in (-1, 1):
        b(wood, WALNUT, s * .222, .410, .008, .024, .056, .370, .008)
    b(wood, WALNUT_LIGHT, 0, .444, .010, .520, .024, .460, .010)
    p.cushion(cloth, 'b5644a', 0, .470, .018, .440, .044, .400, nu=16, nv=14, nw=4, dent=.004, crown=.004, crease=.001)
    p.welt_loop(cloth, '94503b', 0, .466, .018, .446, 0, .406, r_corner=.05, r_tube=.0065)
    # The back: a framed pad, nailed round with brass, under a crest that rises in the middle.
    tilt = pi / 2 - .105
    p.cushion(cloth, 'b5644a', 0, .715, lean(.715) + .014, .340, .058, .330, nu=16, nv=14, nw=4, dent=0, crown=.010, crease=.001, tilt=tilt, tufts=((-.38, -.34, .010), (.38, -.34, .010), (0, 0, .010), (-.38, .34, .010), (.38, .34, .010)))
    b(cloth, '94503b', 0, .715, lean(.715) - .014, .360, .350, .010, .004)
    for y, high, bow in ((.905, .070, .030), (.525, .042, 0)):
        n, rows = 14, []
        for dy, dz in ((-high / 2, -.012), (high / 2, -.012), (high / 2, .012), (-high / 2, .012), (-high / 2, -.012)):
            rows.append([(-.208 + .416 * i / n, y + dy + (bow * (1 - (2 * i / n - 1) ** 2) if dy > 0 else 0), lean(y) + dz) for i in range(n + 1)])
        for (r0, r1), normal in zip(zip(rows, rows[1:]), ((0, 0, -1), (0, 1, 0), (0, 0, 1), (0, -1, 0))):
            facing(p, wood, WALNUT_LIGHT, [[(q, normal, (q[0] * 2, q[1] * 2), .96) for q in r] for r in (r0, r1)])
    for s in (-1, 1):
        b(wood, WALNUT, s * .186, .715, lean(.715), .026, .360, .024, .008, upright=True)
        for k in range(9):
            y = .565 + k * .0375
            p.turn(brass, BRASS_HI, s * .168, y, lean(y) + .030, [(.0065, 0), (.005, .003), (0, .0042)], 8)
    path = 'public/models/props/dining/host-chair.glb'
    p.save(path, dict(hearth_id='host-chair', hearth_label='Host chair', hearth_kind='dining_prop'), lead=brass)
    write_contract(path, SOURCE, 'furniture', 'dining/host-chair', contacts={'floor': [0, 0, 0], 'seat': [0, .490, .018]})


def office_chair():
    """The study's swivel chair (0.58 x 0.58 x 0.90 m): buttoned leather on a walnut shell, five arms on castors."""
    p = FurnPiece('office-chair')
    b = p.box
    hide = p.material('ChairHide', .46, base_color='9a5330')
    wood = p.material('ChairWalnut', .44, relief='oak', diffuse='grain', base_color=WALNUT_LIGHT)
    dark = p.material('Rubber', .7)
    brass = p.material('Brass', .29, .68, base_color=BRASS_HI)
    p.part(hide, 'cloth')
    p.part(wood, 'wood')
    for k in range(5):
        a = tau * k / 5 + pi / 2
        c, s = cos(a), sin(a)
        def out(r, y, side=0): return (r * c - side * s, y, r * s + side * c)
        p.tube(wood, WALNUT, [out(.030, .104), out(.120, .098), out(.220, .078), out(.256, .066)], .0190, 12)
        p.tube(brass, BRASS, [out(.243, .071), out(.262, .0645)], .0215, 12)
        x, y, z = out(.262, .046)
        p.turned(brass, BRASS_HI, x, .044, z, [(.010, 0), (.010, .022)], count=10)
        # A pair of wheels in a hood.
        for side in (-1, 1):
            def ring(r, w): return [(tuple(u + v for u, v in zip(out(.262, .0265 + r * sin(tau * i / 14), w * side), (r * cos(tau * i / 14) * c, 0, r * cos(tau * i / 14) * s))),) for i in range(15)]
            for (r0, w0), (r1, w1), flat in (((.0265, .006), (.0265, .020), False), ((.0265, .020), (.020, .024), False), ((.020, .024), (0, .024), True)):
                rows = []
                for r, w in ((r0, w0), (r1, w1)):
                    row = []
                    for i, (q,) in enumerate(ring(r, w)):
                        t = tau * i / 14
                        n = (-side * s, 0, side * c) if flat else (cos(t) * c, sin(t), cos(t) * s)
                        row.append((q, n, (0, 0), .9))
                    rows.append(row)
                facing(p, dark, '2f2a28', rows)
    p.turned(wood, WALNUT, 0, .070, 0, [(.040, 0), (.052, .010), (.052, .050), (.036, .066)], count=20)
    p.turned(brass, BRASS, 0, .136, 0, [(.030, 0), (.033, .004), (.030, .012), (.021, .016), (.021, .140), (.030, .150), (.034, .176)], count=18)
    b(dark, '2f2a28', 0, .326, -.010, .220, .024, .190, .008)
    p.tube(brass, BRASS_HI, [(.090, .322, .020), (.190, .318, .050), (.226, .322, .060)], .0065, 8)
    p.turned(dark, '2f2a28', .232, .314, .062, [(.008, 0), (.011, .006), (.009, .014), (0, .016)], count=10)
    # The seat: a shell with a rounded edge, and a deep pad.
    b(wood, WALNUT, 0, .352, .000, .470, .030, .450, .014)
    p.cushion(hide, '9a5330', 0, .414, .004, .490, .088, .464, nu=18, nv=16, nw=5, dent=.008, crown=.006, crease=.0012)
    p.welt_loop(hide, '6e3a22', 0, .380, .004, .484, 0, .458, r_corner=.06, r_tube=.006)
    # The back stands on two flat brass springs, and follows one's own.
    lean = lambda y: -.212 - max(0, y - .50) * .16
    for s in (-1, 1):
        p.tube(brass, BRASS, [(s * .090, .335, -.090), (s * .090, .338, -.215), (s * .090, .380, -.262), (s * .090, .480, -.262), (s * .090, .640, lean(.64) - .038)], .0095, 10)
        # Arms: a walnut rest with a hide pad on a post from under the seat.
        p.tube(wood, WALNUT, [(s * .200, .350, .010), (s * .252, .366, .010), (s * .262, .430, .006), (s * .258, .606, -.004)], .0145, 10)
        rod(p, wood, WALNUT_LIGHT, [(-.140, .016, .010, s * .257, .618), (-.110, .026, .012, s * .257, .618), (.090, .028, .012, s * .257, .616), (.130, .024, .012, s * .257, .612), (.142, .014, .008, s * .257, .610)], axis='z', count=14)
        rod(p, hide, '9a5330', [(-.100, .012, .006, s * .257, .630), (-.085, .021, .011, s * .257, .632), (.080, .022, .011, s * .257, .630), (.100, .012, .006, s * .257, .628)], axis='z', count=12)
    tilt = pi / 2 - .16
    rod(p, wood, WALNUT, [(y, w, d, 0, lean(y) - .034) for y, w, d in ((.500, .180, .006), (.506, .200, .009), (.690, .208, .009), (.874, .200, .009), (.880, .180, .006))], power=.25, count=32)
    p.cushion(hide, '9a5330', 0, .692, lean(.692) + .008, .440, .082, .400, nu=20, nv=18, nw=5, dent=0, crown=.008, crease=.001, tilt=tilt,
              tufts=[(x, y, .012) for x, y in ((-.5, -.45), (0, -.45), (.5, -.45), (-.25, 0), (.25, 0), (-.5, .45), (0, .45), (.5, .45))])
    for x, y in ((-.5, -.45), (0, -.45), (.5, -.45), (-.25, 0), (.25, 0), (-.5, .45), (0, .45), (.5, .45)):
        h = .692 - y * .200
        p.turn(brass, BRASS_HI, x * .220, h, lean(h) + .0385, [(.0085, 0), (.007, .004), (0, .006)], 10)
    path = 'public/models/props/study/office-chair.glb'
    p.save(path, dict(hearth_id='office-chair', hearth_label='Office chair', hearth_kind='study'), lead=brass)
    write_contract(path, SOURCE, 'furniture', 'study/office-chair', contacts={'floor': [0, 0, 0], 'seat': [0, .455, .004]})


def guitar():
    """A guitar on its stand (0.42 x 0.47 x 1.08 m): a spruce top, walnut back and sides, a slotted head."""
    p = FurnPiece('guitar')
    b = p.box
    wood = p.material('GuitarWalnut', .34, relief='oak', diffuse='grain', base_color=WALNUT_LIGHT)
    top = p.material('GuitarSpruce', .30, relief='oak', diffuse='grain', base_color='dd9f58')
    dark = p.material('GuitarDark', .5)
    brass = p.material('Brass', .29, .68, base_color=BRASS_HI)
    p.part(wood, 'wood')
    p.part(top, 'wood')
    p.part(dark, 'none')
    lean, foot, low = .20, .165, .150
    def put(x, y, z):
        """From the guitar's own frame (y along the strings from the tail, z out of its top) to where it leans."""
        return (x, low + y * cos(lean) + z * sin(lean), foot - y * sin(lean) + z * cos(lean))
    def turnout(n): return (n[0], n[1] * cos(lean) + n[2] * sin(lean), -n[1] * sin(lean) + n[2] * cos(lean))
    def half(y):
        # Lower bout, waist and upper bout.
        t = y / .480
        if t <= 0 or t >= 1: return 0
        body = .186 * sin(pi * min(1, t / .62) ** .80) ** .62 if t < .62 else 0
        upper = .140 * sin(pi * (t - .30) / .70) ** .55 if t > .30 else 0
        blend = max(0, min(1, (t - .42) / .24))
        blend = blend * blend * (3 - 2 * blend)
        return body * (1 - blend) + upper * blend if t < .62 else upper * 1.0
    n = 40
    ys = [.480 * (.5 - .5 * cos(pi * k / n)) for k in range(n + 1)]
    edge = [(half(y), y) for y in ys] + [(-half(y), y) for y in reversed(ys)][1:]
    def sheet(m, tone, z, way, inset=0, shade=1):
        for s in (-1, 1):
            rows = [[(put(s * max(0, half(y) - inset) * q, y, z + way * .004 * (1 - q * q)), turnout((0, 0, way)), (s * half(y) * q * 2, y * 2), shade) for y in ys] for q in (0, .5, 1)]
            facing(p, m, tone, rows)
    sheet(top, 'dd9f58', .045, 1)
    sheet(wood, WALNUT, -.045, -1, 0, .8)
    def wall(m, tone, z0, z1, grow):
        rows = []
        for z in (z0, z1):
            row = []
            for i, (x, y) in enumerate(edge):
                (xa, ya), (xb, yb) = edge[i - 1 if i else -2], edge[i + 1 if i + 1 < len(edge) else 1]
                normal = unit((yb - ya, -(xb - xa), 0))
                if normal[0] * x + normal[1] * (y - .22) < 0: normal = (-normal[0], -normal[1], 0)
                row.append((put(x + grow * normal[0], y + grow * normal[1], z), turnout(normal), (i / 12, z * 2), .92))
            rows.append(row)
        facing(p, m, tone, rows)
    wall(wood, WALNUT_LIGHT, -.045, .045, 0)
    wall(dark, 'efe2c0', .037, .046, .0025)
    wall(dark, 'efe2c0', -.046, -.038, .0025)
    def lay(m, tone, x, y, z, w, h, d, r=0):
        """A box in the guitar's frame."""
        before = len(p.group.setdefault(m, ([], []))[0])
        b(m, tone, x, y, z, w, h, d, r)
        v = p.group[m][0]
        for i in range(before, len(v)):
            q, normal, uv, c = v[i]
            v[i] = (put(*q), turnout(normal), uv, c)
    def round_(m, tone, x, y, z, profile, count):
        before = len(p.group.setdefault(m, ([], []))[0])
        p.turn(m, tone, x, y, z, profile, count)
        v = p.group[m][0]
        for i in range(before, len(v)):
            q, normal, uv, c = v[i]
            v[i] = (put(*q), turnout(normal), uv, c)
    hole = .305
    round_(dark, 'efe2c0', 0, hole, .0485, [(.056, 0), (.056, .0010), (.040, .0012)], 32)
    round_(dark, '7a3b2a', 0, hole, .0490, [(.052, 0), (.052, .0010), (.044, .0012)], 32)
    round_(dark, '1d1713', 0, hole, .0502, [(.041, 0), (0, .0002)], 32)
    lay(dark, '2b1d16', 0, .125, .0530, .150, .030, .010, .004)
    lay(dark, 'efe2c0', 0, .130, .0590, .084, .005, .005)
    # The neck, its fingerboard with frets and dots, and the head with six tuners.
    lay(wood, WALNUT, 0, .640, .034, .050, .350, .024, .010)
    lay(wood, WALNUT_LIGHT, 0, .470, .020, .056, .050, .050, .012)
    lay(dark, '2b1d16', 0, .585, .0515, .054, .440, .010, .002)
    y = .800
    for k in range(14):
        y = .130 + (.805 - .130) * 2 ** (-(k + 1) / 12)
        lay(brass, BRASS_HI, 0, y, .0570, .052, .0028, .002)
        if k in (2, 4, 6, 8, 11):
            round_(dark, 'efe2c0', 0, y + .012, .0566, [(.0045, 0), (0, .0003)], 8)
    lay(dark, 'efe2c0', 0, .808, .0560, .054, .008, .012, .002)
    lay(wood, WALNUT, 0, .895, .034, .078, .165, .018, .007)
    lay(dark, '2b1d16', 0, .895, .0438, .066, .150, .003)
    for s in (-1, 1):
        for k in range(3):
            yy = .845 + k * .050
            round_(brass, BRASS_HI, s * .021, yy, .0450, [(.006, 0), (.006, .012), (0, .013)], 10)
            a = put(s * .039, yy, .034)
            p.tube(brass, BRASS, [a, put(s * .050, yy, .034)], .003, 6)
            lay(dark, 'efe2c0', s * .057, yy, .034, .016, .018, .008, .0035)
    for k in range(6):
        x0, x1 = (k - 2.5) * .0104, (k - 2.5) * .0076
        peg = .845 + (k if k < 3 else 5 - k) * .050
        p.tube(brass, 'e8dcc0', [put(x0, .130, .0620), put(x1, .808, .0625), put((-1 if k < 3 else 1) * .019, peg, .0560)], .0011, 4)
    # An A of walnut: two feet before, one behind, two padded rests and a fork for the neck.
    for s in (-1, 1):
        p.tube(wood, WALNUT, [(s * .070, .300, .010), (s * .130, .150, .110), (s * .195, .012, .215)], .012, 10)
        p.turned(dark, '2b1d16', s * .195, 0, .215, [(.012, 0), (.016, .004), (.015, .016), (.012, .022)], count=12)
        p.tube(wood, WALNUT_LIGHT, [(s * .118, .172, .090), (s * .112, .150, .150), (s * .110, .146, .225), (s * .110, .172, .246)], .0095, 8)
        p.tube(dark, '2b1d16', [(s * .111, .1475, .160), (s * .110, .1465, .218)], .0125, 10)
    p.tube(wood, WALNUT, [(-.100, .225, .060), (.100, .225, .060)], .010, 8)
    p.tube(wood, WALNUT, [(0, .700, -.085), (0, .300, -.085), (0, .012, -.200)], .012, 10)
    p.tube(wood, WALNUT, [(-.070, .300, .010), (0, .310, -.085), (.070, .300, .010)], .011, 8)
    p.turned(dark, '2b1d16', 0, 0, -.200, [(.012, 0), (.016, .004), (.015, .016), (.012, .022)], count=12)
    zz = put(0, .565, .018)
    p.tube(wood, WALNUT, [(0, .695, -.085), (0, zz[1], zz[2] - .030)], .011, 8)
    p.tube(dark, '2b1d16', [(-.040, zz[1] + .004, zz[2] + .030), (-.040, zz[1], zz[2] - .020), (.040, zz[1], zz[2] - .020), (.040, zz[1] + .004, zz[2] + .030)], .008, 8)
    path = 'public/models/props/study/guitar.glb'
    p.save(path, dict(hearth_id='guitar', hearth_label='Guitar', hearth_kind='study'), lead=brass)
    write_contract(path, SOURCE, 'furniture', 'study/guitar', contacts={'floor': [0, 0, 0]})


def held(p, stem, name, lead, contacts):
    path = f'public/models/props/acts/{stem}.glb'
    p.save(path, dict(hearth_id=name, hearth_kind='held'), model_class='held', lead=lead)
    write_contract(path, SOURCE, 'held', f'acts/{stem}', contacts=contacts)


def steel(p):
    m = p.material('ToolSteel', .24, .85, base_color='d6dad8')
    p.part(m, 'none')
    return m


def tools():
    """What people hold while they cook, eat, write and wash: each lies in the fist as the plain one did."""
    # A fork: a waisted handle with a rounded end, a neck, and four curved tines.
    p = FurnPiece('fork')
    m = steel(p)
    rod(p, m, 'd6dad8', [(-.112, .0100, .0011, 0, .0010), (-.100, .0112, .0013, 0, -.0004), (-.088, .0070, .0016, 0, -.0012), (-.076, .0032, .0019, 0, -.0006), (-.040, .0030, .0019), (.010, .0046, .0016), (.045, .0062, .0015), (.055, .0052, .0014), (.060, .0020, .0010)], count=14, shade=(.95, 1))
    for k in range(4):
        x = (k - 1.5) * .0060
        rod(p, m, 'd6dad8', [(-.142, .0006, .0005, x * .92, .0036), (-.136, .0013, .0008, x * .96, .0030), (-.120, .0017, .0010, x, .0014), (-.108, .0019, .0011, x, .0008)], count=8, shade=(1, 1))
    held(p, 'fork', 'fork', m, {'grip': [0, 0, 0], 'tip': [0, -.142, 0]})

    # A kitchen knife: a riveted walnut handle, a bolster, and a blade with a belly and a spine.
    p = FurnPiece('knife')
    m = steel(p)
    grip = p.material('KnifeHandle', .5, base_color='4a2c1e')
    p.part(grip, 'none')
    rod(p, grip, '4a2c1e', [(-.062, .0050, .0080, 0, -.0020), (-.059, .0078, .0118, 0, -.0022), (-.040, .0086, .0120, 0, -.0010), (-.005, .0080, .0106), (.030, .0084, .0122), (.046, .0078, .0118)], axis='z', power=.72, count=20, shade=(.95, 1))
    rod(p, m, 'c9cdca', [(.044, .0082, .0124), (.047, .0088, .0130), (.053, .0088, .0130), (.058, .0040, .0126)], axis='z', power=.72, count=20, shade=(1, 1))
    for z in (-.040, -.008, .024):
        for s in (-1, 1):
            q = [(r, h) for r, h in ((.0030, 0), (.0030, .0008), (0, .0012))]
            rows = [[((s * (.0078 + h), r * sin(tau * i / 10), z + r * cos(tau * i / 10)), (s, 0, 0), (0, 0), 1) for i in range(11)] for r, h in q]
            facing(p, m, 'e6e8e4', rows)
    steps = 12
    spine, belly = [], []
    for k in range(steps + 1):
        t = k / steps
        z = .054 + .178 * t
        spine.append((z, .0130 - .016 * max(0, t - .55) ** 1.6 * 1.9))
        belly.append((z, -.0300 + .0385 * max(0, t - .42) ** 2.0 * 1.0 / .58 ** 2 * .88))
    for s in (-1, 1):
        nx = unit((s, .05, 0))
        rows = [[((s * .0016, y, z), nx, (z, 1), 1) for z, y in spine],
                [((s * .0013, y0 + (y1 - y0) * .72, z), nx, (z, .3), 1) for (z, y0), (_, y1) in zip(spine, belly)]]
        facing(p, m, 'd6dad8', rows)
        edge = unit((s, -.10, 0))
        facing(p, m, 'eef1ef', [[((s * .0013, y0 + (y1 - y0) * .72, z), edge, (z, .3), 1) for (z, y0), (_, y1) in zip(spine, belly)],
                                [((0, y, z), edge, (z, 0), 1) for z, y in belly]])
    facing(p, m, 'd6dad8', [[((s * .0016, y, z), (0, 1, 0), (z, 0), 1) for z, y in spine] for s in (-1, 1)])
    (z, y0), (_, y1) = spine[0], belly[0]
    facing(p, m, 'c9cdca', [[((s * w, y, z), (0, 0, -1), (0, 0), .9) for s in (-1, 1)] for y, w in ((y0, .0016), (y1, .0003))])
    (z, y0), (_, y1) = spine[-1], belly[-1]
    facing(p, m, 'c9cdca', [[((s * w, y, z), (0, 0, 1), (0, 0), .9) for s in (-1, 1)] for y, w in ((y0, .0016), (y1, .0003))])
    held(p, 'knife', 'knife', m, {'grip': [0, 0, 0], 'tip': [0, .006, .232]})

    # A slotted turner: a handle with a hang hole's ring, a cranked neck, a blade with a turned-up rim.
    p = FurnPiece('turner')
    m = steel(p)
    grip = p.material('TurnerHandle', .5, base_color='6b3f28')
    p.part(grip, 'none')
    rod(p, grip, '6b3f28', [(-.060, .0060, .0050), (-.056, .0100, .0082), (-.030, .0110, .0090), (.010, .0092, .0078), (.045, .0104, .0086), (.058, .0074, .0062)], axis='z', count=18, shade=(.95, 1))
    rod(p, m, 'c9cdca', [(.055, .0078, .0066), (.060, .0080, .0068), (.068, .0050, .0040), (.074, .0042, .0022), (.190, .0044, .0018), (.206, .0070, .0015), (.222, .0160, .0010)], axis='z', count=14, shade=(1, 1))
    p.tube(m, 'd6dad8', [(.006 * cos(tau * k / 12), 0, -.0665 + .006 * sin(tau * k / 12)) for k in range(13)], .0016, 6)
    # (Bars and rims leave the slots open.)
    w, z0, z1 = .040, .214, .317
    p.box(m, 'd6dad8', 0, 0, z0 + .009, .060, .0024, .018, .0011)
    p.box(m, 'd6dad8', 0, 0, z1 - .010, 2 * w, .0024, .020, .0011)
    for k in range(6):
        x = (k - 2.5) * .01430
        p.box(m, 'd6dad8', x, 0, (z0 + z1) / 2, .0078 if abs(k - 2.5) < 2 else .0085, .0024, z1 - z0 - .030, .0011)
    for s in (-1, 1):
        p.box(m, 'd6dad8', s * (w - .0035), .0020, (z0 + z1) / 2 + .006, .0030, .0060, z1 - z0 - .022, .0013)
    held(p, 'turner', 'turner', m, {'grip': [0, 0, 0], 'tip': [0, 0, .317]})

    # A pen: a blue barrel with a brass band, a clip, a steel point and a button.
    p = FurnPiece('pen')
    m = steel(p)
    body = p.material('PenBarrel', .32, base_color='2f5f8c')
    brass = p.material('Brass', .29, .68, base_color=BRASS_HI)
    p.part(body, 'none')
    rod(p, body, '2f5f8c', [(-.052, .0032, .0032), (-.044, .0044, .0044), (-.010, .0050, .0050), (.010, .0050, .0050)], count=16, shade=(.95, 1))
    rod(p, body, '26507a', [(.0135, .0050, .0050), (.050, .0048, .0048), (.060, .0044, .0044)], count=16, shade=(.95, 1))
    rod(p, brass, BRASS_HI, [(.0090, .0049, .0049), (.0100, .0054, .0054), (.0135, .0054, .0054), (.0145, .0049, .0049)], count=16, shade=(1, 1))
    rod(p, brass, BRASS_HI, [(.0590, .0045, .0045), (.0600, .0049, .0049), (.0630, .0047, .0047), (.0640, .0026, .0026), (.0690, .0026, .0026), (.0700, .0018, .0018)], count=16, shade=(1, 1))
    rod(p, m, 'd6dad8', [(-.0730, .0004, .0004), (-.0700, .0008, .0008), (-.0680, .0013, .0013), (-.0560, .0026, .0026), (-.0520, .0033, .0033)], count=14, shade=(1, 1))
    p.tube(brass, BRASS, [(0, .060, .0044), (0, .0615, .0072), (0, .056, .0078), (0, .024, .0066), (0, .021, .0054)], .0010, 6)
    held(p, 'pen', 'pen', brass, {'grip': [0, 0, 0], 'tip': [0, -.073, 0]})

    # A toothbrush: a swelling handle with a waist and a white grip, and three rows of tufts.
    p = FurnPiece('toothbrush')
    body = p.material('BrushHandle', .36, base_color='2f8f8a')
    soft = p.material('BrushBristle', .8, base_color='f6f3ea')
    p.part(body, 'none')
    p.part(soft, 'none')
    rod(p, body, '2f8f8a', [(-.032, .0024, .0020), (-.029, .0046, .0036), (-.005, .0054, .0042), (.030, .0048, .0040), (.060, .0030, .0032), (.084, .0026, .0026), (.092, .0046, .0024), (.100, .0054, .0022), (.116, .0052, .0022), (.122, .0030, .0016), (.123, .0010, .0008)], axis='z', count=18, shade=(1, 1))
    rod(p, soft, 'f6f3ea', [(-.012, .0036, .0016, 0, .0032), (-.008, .0042, .0018, 0, .0034), (.020, .0038, .0018, 0, .0033), (.026, .0030, .0014, 0, .0030)], axis='z', count=12, shade=(1, 1))
    for i in range(3):
        for k in range(6):
            x, z = (i - 1) * .0032, .0965 + k * .0045
            long = .0130 if k in (0, 5) else .0118
            tone = '7fc4c0' if k in (0, 5) else 'f6f3ea'
            p.turned(soft, tone, x, -.0020 - long, z, [(.0015, 0), (.0017, .0010), (.0014, long)], count=6, shade_lo=1, shade_hi=.9, close_top=False)
    held(p, 'toothbrush', 'toothbrush', body, {'grip': [0, 0, 0], 'bristles': [0, -.014, .108]})


if __name__ == '__main__':
    hood()
    microwave()
    wall_oven()
    dishwasher()
    bin_()
    host_chair()
    office_chair()
    guitar()
    tools()
