"""The machines and furniture of the Bellows, and the training pieces for the home. Run with python3 -B art/fittings/gym.py.

Sizes and use points are those of docs/swarm/CLUB.md. +Z is where a piece is walked up to, so whoever trains faces -Z.
The parts that move are nodes of their own: Belt, Crank with PedalL and PedalR on it, Bag, Bar."""
import json
import struct
from math import cos, sin, tau, pi, radians
from random import Random
from kit import ROOT, Piece, tile, unit

IRON, RUBBER, STEEL = '3b4146', '2a2d30', 'b9c0c4'


def across(p, m, color, x, y, z, profile, count=24):
    """A turned part on an axle from side to side: (radius, x) pairs."""
    if isinstance(p, Lean): count = max(8, count*5//8) if max(a for a, _ in profile) < .1 else count*5//8
    for (a, b), (c, d) in zip(profile, profile[1:]):
        def ring(radius, h):
            return [((x+h, y+radius*cos(i*tau/count), z+radius*sin(i*tau/count)),
                     unit((a-c, (d-b)*cos(i*tau/count), (d-b)*sin(i*tau/count))), (i/count, h*2), 1) for i in range(count+1)]
        p.grid(m, color, [ring(a, b), ring(c, d)])


def rod(p, m, color, x, y, z, r, long, count=12, round_=.003):
    h = long/2
    across(p, m, color, x, y, z, [(0,-h),(r-round_,-h),(r,-h+round_),(r,h-round_),(r-round_,h),(0,h)], count)


class Lean(Piece):
    """For the home, where a house may have many pieces: at most 6,000 triangles. Small edges stay sharp and small rounds get fewer sides."""
    sharp = .052

    def box(self, m, color, x, y, z, w, h, d, r=0, **more):
        super().box(m, color, x, y, z, w, h, d, r if min(w, h, d) > self.sharp else 0, **more)

    def turn(self, m, color, x, y, z, profile, count=32, vertical=False):
        super().turn(m, color, x, y, z, profile, max(8, count*5//8) if max(a for a, _ in profile) < .1 else count, vertical)

    def tube(self, m, color, path, r=.009, count=8):
        super().tube(m, color, path, r, max(5, count*2//3))


def piece(path, name):
    return (Lean if '/home/' in path else Piece)(name)


class Tipped:
    """What is made inside is turned about the axis from side to side through (y, z): forward tips up."""
    def __init__(self, p, degrees, y, z):
        self.p, self.a, self.y, self.z = p, radians(degrees), y, z

    def __enter__(self):
        self.was = {m: len(v[0]) for m, v in self.p.group.items()}

    def __exit__(self, *_):
        c, s = cos(self.a), sin(self.a)
        for m, (vertices, _) in self.p.group.items():
            for i in range(self.was.get(m, 0), len(vertices)):
                (x, y, z), (nx, ny, nz), uv, col = vertices[i]
                y, z = y-self.y, z-self.z
                vertices[i] = ((x, self.y+y*c-z*s, self.z+y*s+z*c), (nx, ny*c-nz*s, ny*s+nz*c), uv, col)


def metals(p, steel=True):
    iron = p.material('GymIron', .52, .35)
    rubber = p.material('GymRubber', .86)
    return (iron, rubber, p.material('GymSteel', .24, .85)) if steel else (iron, rubber)


def ground(p):
    """Godot forgets the vertex paint of a mesh's first material, so that one keeps its lightest tone as its own colour."""
    # A material shared with a later surface keeps its corner paint, even on a moving part.
    painted = {m for group in p.groups.values() for m in list(group)[1:]}
    for m in {next(iter(group)) for group in p.groups.values() if group}:
        parts = [group[m][0] for group in p.groups.values() if m in group]
        if p.materials[m][3] != 'oak' and m not in p.diffuse and m not in p.base_colors:
            top = tuple(max(v[3][k] for part in parts for v in part) for k in range(3))
            p.set_base(m, top)
            if m in painted:
                for part in parts: part[:] = [(*v[:3], tuple(a/b if b else 0 for a, b in zip(v[3], top))) for v in part]
        if m not in painted: p.first(m)


def write(p, path, contacts, moving=(), on=()):
    """Save, hang the parts of `on` (child, parent) on their parent, and put the contract beside it."""
    ground(p)
    # Swatches can change the casing, wood and upholstery, leaving the fittings and loose items alone.
    colour = {'GymShell': 'body', 'gym_wood': 'wood', 'gym_cloth': 'cloth', 'gym_mat_cloth': 'cloth'}
    if p.name == 'ClubSofa': colour['GymTowel'] = 'cloth'
    for m in p.materials: p.part(m, colour.get(m, 'none'))
    where = f'public/models/{path}.glb'
    p.save(where, {'hearth_kind': 'prop'})
    if on:
        raw = (ROOT/where).read_bytes()
        n, = struct.unpack_from('<I', raw, 12)
        doc, rest = json.loads(raw[20:20+n]), raw[20+n:]
        ids = {node['name']: i for i, node in enumerate(doc['nodes'])}
        for child, parent in on:
            a, b = doc['nodes'][ids[child]], doc['nodes'][ids[parent]]
            a['translation'] = [u-v for u, v in zip(a['translation'], b['translation'])]
            b.setdefault('children', []).append(ids[child])
            doc['scenes'][0]['nodes'].remove(ids[child])
        meta = json.dumps(doc, separators=(',', ':')).encode()
        meta += b' '*(-len(meta) % 4)
        (ROOT/where).write_bytes(struct.pack('<4s4I', b'glTF', 2, 20+len(meta)+len(rest), len(meta), 0x4e4f534a)+meta+rest)
    contract = {'class': 'furniture', 'source': 'art/fittings/gym.py', 'stem': path.removeprefix('props/'),
                'contacts': contacts, 'far': 'HomeCopies'}
    if moving: contract['moving_parts'] = list(moving)
    (ROOT/where).with_suffix('.model.json').write_text(json.dumps(contract, indent=2)+'\n')


# ---- machines

def treadmill(path, wide, long, shell, light, grade):
    """Belt top at 0.18, 0.50 x 1.45; rails 0.34 out, 0.42 forward, 1.08 high. Plain folds, good has a hood, fine is in oak."""
    p = piece(path, 'Treadmill')
    iron, rubber, steel = metals(p) if grade else (*metals(p, False), 'GymIron')
    paint = p.material('GymShell', .38)
    if grade == 2: paint = p.material('gym_wood', .48, relief='oak'); del p.materials['GymShell']
    if isinstance(p, Lean): p.sharp = .022
    belt = p.material('GymBelt', .9)
    dark = p.material('GymScreen', .16) if len(p.materials) < 6 else rubber
    p.diffuse[belt] = tile(lambda x, y: bytes([54+(x*7+y*13) % 5 + (34 if y in (9, 10, 43, 44, 86, 87, 110) and 14 < x < 114 else 0) + (22 if x in (5, 6, 121, 122) else 0)]*3))
    w, back = wide/2, long/2
    # Side rails with a ribbed foot strip, cross members, levelling feet and rear roller caps.
    for s in (-1, 1):
        p.box(iron, IRON, s*(w-.075), .094, .055, .1, .1, long-.31, .014)
        p.box(rubber, '4a4f52', s*(w-.075), .150, .055, .082, .014, long-.36, .005)
        for i in range(9): p.box(rubber, '63696b', s*(w-.075), .158, -.52+i*.145, .068, .005, .018, .0015)
        for z in (back-.12, -back+.16): p.turn(rubber, RUBBER, s*(w-.075), 0, z, [(0,0),(.034,0),(.038,.008),(.038,.03),(.026,.046),(0,.046)], 16, True)
        across(p, steel, STEEL, s*(w-.076), .125, back-.055, [(0,-.052),(.047,-.052),(.055,-.044),(.055,.044),(.047,.052),(0,.052)], 24)
        p.box(iron, '2f3438', s*(w-.075), .1, back-.105, .104, .115, .07, .012)
    p.box(iron, '2b3033', 0, .075, .03, wide-.24, .05, long-.42, .008)
    for z in (-.35, .05, .45): p.box(iron, IRON, 0, .05, z, wide-.2, .035, .05, .006)
    rod(p, steel, STEEL, 0, .125, back-.06, .045, .5, 20)
    # Hood over the motor, stepped, with vents and a kick plate.
    c = shell if grade < 2 else '9a6a42'
    p.box(paint, c, 0, .13, -back+.18, wide-.02, .15, .33, .045)
    p.box(paint, light if grade < 2 else 'b98654', 0, .205, -back+.17, wide-.13, .05, .24, .022)
    for i in range(7): p.box(rubber, RUBBER, -.18+i*.06, .232, -back+.17, .034, .006, .15, .002)
    for x in (-w+.12, w-.12): p.box(steel, STEEL, x, .02, -back+.12, .1, .04, .09, .009)
    # Uprights lean toward the runner; handrails come back from them; the crossbar has the pulse grips.
    r = (.021, .025, .024)[grade]
    for s in (-1, 1):
        p.tube(iron, IRON, [(s*(w-.055), .10, -.72), (s*(w-.055), .42, -.665), (s*(w-.06), .80, -.59), (s*.355, 1.10, -.52), (s*.345, 1.19, -.515), (s*.335, 1.30, -.555)], r, 12)
        p.box(iron, '2f3438', s*(w-.055), .15, -.715, .075, .1, .11, .012)
        p.tube(steel, STEEL, [(s*.345, 1.13, -.51), (s*.34, 1.105, -.47), (s*.34, 1.08, -.40), (s*.34, 1.08, -.06), (s*.34, 1.055, -.005), (s*.345, 1.0, .02), (s*.36, .93, -.03), (s*(w-.065), .74, -.58)][:8 if grade else 6], .016, 10)
        p.tube(rubber, RUBBER, [(s*.34, 1.08, -.45), (s*.34, 1.08, -.40), (s*.34, 1.08, -.16), (s*.34, 1.08, -.12)], .0215, 12)
        for i in range(5): p.tube(rubber, '44494c', [(s*.34, 1.08, -.40+i*.05), (s*.34, 1.08, -.393+i*.05)], .0235, 12)
    p.tube(steel, STEEL, [(-.35, 1.09, -.5), (.35, 1.09, -.5)], .017, 10)
    # Console: a shelf for a bottle and a book, the screen, a round stop button on its cord.
    with Tipped(p, 24, 1.17, -.52):
        p.box(paint, c, 0, 1.29, -.52, .7 if grade else .56, .24, .07, .028)
        p.box(paint, light if grade < 2 else 'c39460', 0, 1.29, -.484, .62 if grade else .48, .185, .012, .005)
        p.box(dark, '16282c', 0, 1.315, -.476, (.26, .34, .42)[grade], (.08, .115, .12)[grade], .008, .003)
        for i in range((3, 5, 7)[grade]): p.box(dark, ('6fd0b4', 'e8b765', '6fd0b4')[i % 3], -.03*((3, 5, 7)[grade]-1)/1.0/1.3+i*.046, 1.30+.012*(i % 3), -.4715, .026, .02+.012*(i % 3), .003, .001)
        for i in range((4, 6, 6)[grade]): p.box(steel, STEEL, (i-(1.5 if grade == 0 else 2.5))*.055, 1.222, -.476, .036, .02, .01, .004)
        p.turn(dark, 'c2432f', .22 if grade else .19, 1.232, -.478, [(0,0),(.026,0),(.026,.008),(.021,.015),(0,.017)][::1], 18)
    p.box(paint, c, 0, 1.13, -.44, .5, .022, .1, .009)
    for x in (-.17, .17): p.turn(rubber, RUBBER, x, 1.135, -.44, [(0,0),(.043,0),(.043,.03),(.036,.03),(.034,.008),(0,.008)], 18, True)
    far = back-.045-1.45/2
    p.hinge('Belt', (0, .18, far))
    half, length = .25, 1.45
    rows = []
    # A flat run between two rollers: one picture for the whole length, so it can run.
    for k in range(7):
        a = k/6*pi/2
        rows.append((.18-.045*(1-cos(a)), far+length/2+.045*sin(a)-.045, (0, cos(a), sin(a))))
    rows = [(y, 2*far-z, (n[0], n[1], -n[2])) for y, z, n in reversed(rows)]+rows
    z0, z1 = rows[0][1], rows[-1][1]
    p.grid(belt, 'ffffff', [[((x, y, z), n, ((x+half)/.5, (z-z0)/(z1-z0)), 1) for x in (-half, -half/3, half/3, half)] for y, z, n in rows], True)
    p.grid(belt, '6a6e70', [[((x, .118, z), (0,-1,0), ((x+half)/.5, (z-z0)/(z1-z0)), 1) for x in (-half, half)] for z in (z0+.03, z1-.03)])
    write(p, path, {'floor': [0,0,0], 'feet': [0,.18,.1], 'left grip': [-.34,1.08,-.42], 'right grip': [.34,1.08,-.42]}, ['Belt'])


def bike():
    p = Piece('Bike')
    iron, rubber, steel = metals(p)
    paint = p.material('GymShell', .36)
    dark = p.material('GymScreen', .16)
    teal, pale = '2f6a6c', 'd9c9a4'
    for z, w in ((.5, .5), (-.5, .53)):
        p.box(iron, IRON, 0, .035, z, w, .055, .075, .016)
        for s in (-1, 1): p.box(rubber, RUBBER, s*(w/2-.035), .026, z, .072, .052, .088, .014)
    across(p, rubber, RUBBER, 0, .045, -.535, [(0,-.12),(.03,-.12),(.036,-.114),(.036,-.09),(.012,-.09),(.012,.09),(.036,.09),(.036,.114),(.03,.12),(0,.12)], 18)
    p.tube(paint, teal, [(0,.055,.5),(0,.075,.34),(0,.13,.05),(0,.155,-.12),(0,.11,-.36),(0,.055,-.5)], .036, 14)
    p.tube(paint, teal, [(0,.13,-.02),(0,.32,.06),(0,.56,.13),(0,.7,.17)], .032, 14)
    p.tube(paint, teal, [(0,.2,-.16),(0,.42,-.42),(0,.72,-.44),(0,.86,-.42)], .034, 14)
    p.tube(steel, STEEL, [(0,.68,.165),(0,.82,.21)], .021, 14)
    p.tube(steel, STEEL, [(0,.84,-.425),(0,1.0,-.41)], .02, 14)
    for y, z in ((.69,.168),(.845,-.424)):
        p.turn(iron, '2f3438', 0, y-.02, z, [(.026,0),(.041,0),(.041,.04),(.026,.04)], 16, True)
        rod(p, rubber, RUBBER, .055, y, z, .016, .035, 12)
    # The saddle: nose forward, wide at the back, on its rail.
    rows = []
    for i in range(13):
        t = i/12
        half = .026+.094*min(1, max(0, (t-.28)/.45))**1.3*(1 if t < .94 else .86)
        z, top = .22-.17+.31*t, .92+.012*cos(t*pi)-(.012 if t < .05 else 0)
        rows.append((z, max(.02, half), top))
    shape = [(-1,-.05),(-1.0,-.018),(-.82,-.003),(-.35,.0),(0,-.006),(.35,.0),(.82,-.003),(1.0,-.018),(1,-.05),(.6,-.062),(-.6,-.062),(-1,-.05)]
    grid = []
    for z, half, top in rows:
        ring = []
        for k, (a, b) in enumerate(shape):
            u, v = shape[max(0, k-1)], shape[min(len(shape)-1, k+1)]
            ring.append(((a*half, top+b, z), unit(((-(v[1]-u[1])), (v[0]-u[0])*half+1e-6, 0)), (a, z*2), 1))
        grid.append(ring)
    p.grid(rubber, '3a3431', grid, True)
    for z, half, top in (rows[0], rows[-1]):
        n = (0, 0, -1 if z < .1 else 1)
        ring = [((a*half, top+b, z), n, (a, b), 1) for a, b in shape]
        p.grid(rubber, '3a3431', [[((0, top-.03, z), n, (0, 0), 1)]*len(ring), ring], z < .1)
    p.tube(steel, STEEL, [(0,.835,.12),(0,.855,.2),(0,.855,.3)], .013, 10)
    p.box(iron, '2f3438', 0, .845, .21, .07, .03, .06, .008)
    # Flywheel in its guard, belt cover, brake knob.
    across(p, steel, 'aeb5b8', 0, .34, -.34, [(.06,-.02),(.185,-.02),(.195,-.034),(.232,-.034),(.24,-.026),(.24,.026),(.232,.034),(.195,.034),(.185,.02),(.06,.02)], 40)
    across(p, paint, pale, 0, .34, -.34, [(0,-.038),(.05,-.038),(.066,-.026),(.066,.026),(.05,.038),(0,.038)], 24)
    for i in range(5):
        a = i*tau/5+.3
        across(p, paint, teal, 0, .34+.125*cos(a), -.34+.125*sin(a), [(0,-.0225),(.03,-.0225),(.034,-.0185),(.034,.0185),(.03,.0225),(0,.0225)], 14)
    for s in (-1, 1): p.tube(iron, IRON, [(s*.05,.34,-.34),(s*.05,.44,-.42),(s*.02,.56,-.44)], .011, 8)
    p.box(paint, teal, .048, .32, -.14, .035, .13, .44, .016)
    across(p, paint, teal, .048, .3, -.08, [(0,-.02),(.098,-.02),(.108,-.01),(.108,.01),(.098,.02),(0,.02)], 28)
    across(p, paint, pale, .07, .3, -.08, [(0,-.004),(.055,-.004),(.06,.0),(.055,.004),(0,.004)], 24)
    p.turn(rubber, 'b8452f', 0, .6, -.44, [(0,-.0),(.021,.0),(.021,.024),(.014,.032),(0,.032)], 14)
    # Bars: two grips 0.21 out, 0.38 forward, 1.08 high; a reading screen; a bottle.
    p.tube(steel, STEEL, [(-.21,1.085,-.31),(-.21,1.08,-.38),(-.205,1.065,-.435),(-.15,1.02,-.45),(0,1.0,-.42),(.15,1.02,-.45),(.205,1.065,-.435),(.21,1.08,-.38),(.21,1.085,-.31)], .0135, 10)
    for s in (-1, 1): p.tube(rubber, RUBBER, [(s*.21,1.0855,-.3),(s*.21,1.085,-.31),(s*.21,1.08,-.38),(s*.2085,1.075,-.41)], .0195, 12)
    p.box(iron, '2f3438', 0, 1.02, -.42, .08, .06, .06, .012)
    p.tube(iron, IRON, [(0,1.0,-.42),(0,1.07,-.452),(0,1.13,-.475)], .017, 10)
    with Tipped(p, 28, 1.12, -.46):
        p.box(paint, teal, 0, 1.13, -.46, .23, .15, .04, .016)
        p.box(dark, '16282c', 0, 1.14, -.438, .17, .085, .006, .002)
        for i in range(4): p.box(dark, ('6fd0b4','e8b765')[i % 2], -.054+i*.036, 1.13+.008*(i % 2), -.4345, .022, .02+.016*(i % 2), .003, .001)
    p.turn(steel, 'a8c4cc', 0, .46, -.005+.07, [(0,0),(.03,0),(.034,.006),(.034,.13),(.02,.15),(.02,.17),(0,.17)], 16, True)
    p.hinge('Crank', (0, .3, -.08))
    rod(p, steel, STEEL, 0, .3, -.08, .017, .2, 14)
    for s in (-1, 1):
        p.box(steel, STEEL, s*.095, .3-s*.085, -.08, .018, .2, .034, .008)
        across(p, steel, STEEL, s*.095, .3, -.08, [(0,-.013),(.026,-.013),(.029,-.01),(.029,.01),(.026,.013),(0,.013)], 16)
    for s, name in ((-1, 'PedalL'), (1, 'PedalR')):
        y = .3-s*.17
        p.hinge(name, (s*.11, y, -.08))
        rod(p, steel, STEEL, s*.11, y, -.08, .008, .06, 10)
        p.box(rubber, RUBBER, s*.147, y, -.08, .082, .022, .1, .007)
        for z in (-.115, -.08, -.045): p.box(rubber, '565c5f', s*.147, y+.012, z, .07, .005, .012, .0015)
        p.tube(rubber, '4b3a30', [(s*.112,y+.01,-.12),(s*.114,y+.055,-.125),(s*.147,y+.072,-.127),(s*.18,y+.055,-.125),(s*.182,y+.01,-.12)], .007, 6)
    write(p, 'props/club/bike', {'floor': [0,0,0], 'saddle': [0,.92,.22], 'left grip': [-.21,1.08,-.38], 'right grip': [.21,1.08,-.38], 'pedal axle': [0,.3,-.08]},
          ['Crank','PedalL','PedalR'], [('PedalL','Crank'),('PedalR','Crank')])


def press(path, wide, pad, plate, grade, depth=.62):
    """Pad top at 0.44, head 0.42 forward. The bar waits at 0.95, 0.27 forward of the middle, on hooks beside the shoulders."""
    p = piece(path, 'WeightBench')
    iron, rubber, steel = metals(p) if grade else (*metals(p, False), 'GymIron')
    cloth = p.material('gym_cloth', .7)
    if isinstance(p, Lean): p.sharp = .0605
    wood = p.material('gym_wood', .48, relief='oak') if grade != 1 else None
    d = depth
    # A keel on two cross feet, cheeks under the pad.
    p.box(iron, IRON, 0, .29, .02, .07, .07, 2*d-.15, .012)
    for z, w in ((d-.09, .6), (-d+.13, 1.06)):
        p.box(iron, IRON, 0, .034, z, w, .056, .078, .014)
        for s in (-1, 1): p.box(rubber, RUBBER, s*(w/2-.04), .024, z, .085, .048, .092, .012)
        p.box(iron, IRON, 0, .16, z, .07, .23, .07, .01)
        for s in (-1, 1): p.box(iron, '4b5257', s*.052, .085, z, .05, .07, .02, .006)
    if grade == 2:
        for s in (-1, 1): p.box(wood, '9b6a40', s*.095, .325, .02, .035, .055, 2*d-.17, .012)
    for z in (.40, -.05, -.42): p.box(iron, '4b5257', 0, .335, z, .22, .02, .06, .006)
    # Two cushions with piping and buttons.
    for z, l in ((-.17, .86), (.46, .3)) if grade else ((-.02, 1.2),):
        p.box(cloth, pad, 0, .393, z, .29, .094, l, .034)
        p.box(rubber if grade else wood, '5a4a40' if grade else '9b6a40', 0, .351, z, .276, .014, l-.02, .006)
        for s in (-1, 1): p.tube(cloth, pad, [(s*.137,.418,z-l/2+.03),(s*.1405,.418,z),(s*.137,.418,z+l/2-.03)], .0045, 6)
        for i in range(int(l/.2)): p.turn(cloth, 'e0c9a0' if grade == 2 else pad, 0, .4385, z-l/2+.14+i*.2, [(.012,-.004),(.012,.0),(.009,.002),(0,.002)], 10, True)
    # Uprights with peg holes; hooks at the height of a stretched arm.
    for s in (-1, 1):
        p.box(iron, IRON, s*.5, .53, -.34, .06, .98, .07, .012)
        p.box(iron, IRON, s*.5, .034, -.27, .072, .056, .46, .014)
        for z in (-.07, -.47): p.box(rubber, RUBBER, s*.5, .022, z, .084, .044, .07, .01)
        p.tube(iron, '4b5257', [(s*.5,.07,-.1),(s*.5,.32,-.29)], .014, 8)
        for i in range(6): across(p, rubber, '16181a', s*.531, .28+i*.075, -.34, [(0,-.002),(.010,-.002),(.010,.0005),(0,.0005)], 10)
        p.box(steel, STEEL, s*.5, .925, -.285, .05, .018, .075, .006)
        p.box(steel, STEEL, s*.5, .953, -.247, .05, .065, .014, .005)
        p.box(iron, '4b5257', s*.5, 1.03, -.34, .068, .022, .078, .009)
        rod(p, rubber, 'a63f2c' if grade else RUBBER, s*.545, .88, -.34, .017, .035, 12)
        p.box(steel, STEEL, s*.53, .62, -.3, .012, .03, .1, .004)
    p.box(iron, IRON, 0, .13, -.41, .96, .05, .05, .01)
    if grade:
        # Spare plates on the pegs behind.
        for s in (-1, 1):
            rod(p, steel, STEEL, s*.57, .34, -.40, .012, .12, 10)
            across(p, rubber, plate, s*.585, .34, -.40, [(.014,-.016),(.095,-.016),(.105,-.008),(.105,.008),(.095,.016),(.014,.016)], 20)
    p.hinge('Bar', (0, .95, -.27))
    long = wide-.004
    rod(p, steel, STEEL, 0, .95, -.27, .014, long, 14)
    for s in (-1, 1):
        rod(p, steel, 'd4d8d8', s*(long/2-.13), .95, -.27, .022, .25, 16)
        across(p, steel, STEEL, s*.565, .95, -.27, [(0,-.012),(.032,-.012),(.036,-.008),(.036,.008),(.032,.012),(0,.012)], 20)
        for k in range(3): across(p, steel, '8b9295', s*(.36+k*.04), .95, -.27, [(.014,-.009),(.0148,-.007),(.0148,.007),(.014,.009)], 14)
        x = .60
        for size, thick, colour in (((.21,.044,plate),(.165,.034,RUBBER)) if grade else ((.17,.05,plate),)):
            c = s*(x+thick/2)
            h = thick/2
            across(p, rubber, colour, c, .95, -.27, [(.024,-h*.6),(.05,-h*.6),(.056,-h),(.07,-h),(.078,-h*.55),(size*.72,-h*.55),(size*.79,-h),(size-.008,-h),(size,-h+.008),(size,h-.008),(size-.008,h),(size*.79,h),(size*.72,h*.55),(.078,h*.55),(.07,h),(.056,h),(.05,h*.6),(.024,h*.6)], 24)
            across(p, steel, STEEL, c, .95, -.27, [(.022,-h*.7),(.034,-h*.7),(.034,h*.7),(.022,h*.7)], 16)
            x += thick+.004
        across(p, steel, 'c9a45c', s*(x+.012), .95, -.27, [(.022,-.012),(.031,-.012),(.034,-.008),(.034,.008),(.031,.012),(.022,.012)], 16)
        p.tube(steel, STEEL, [(s*(x+.012),.98,-.27),(s*(x+.012),1.01,-.262)], .005, 6)
    write(p, path, {'floor': [0,0,0], 'back': [0,.44,-.1], 'feet': [.26,0,.6], 'left grip': [-.4,.95,-.27], 'right grip': [.4,.95,-.27]}, ['Bar'])


def bell(p, rubber, steel, x, y, z, size, colour, angle=0):
    """A dumb-bell lying fore and aft on its shelf."""
    with Tipped(p, angle, y, z):
        p.turn(steel, STEEL, x, y, z-.065, [(.012,0),(.0155,.02),(.0165,.065),(.0155,.11),(.012,.13)], 10)
        for s in (-1, 1):
            c = z+s*.1
            p.turn(rubber, colour, x, y, c-.036, [(0,0),(size-.012,0),(size,.012),(size,.06),(size-.012,.072),(0,.072)], 8)
            p.turn(steel, 'c9ced0', x, y, c+(.036 if s > 0 else -.0375), [(0,0),(size*.45,0),(size*.45,.0015),(0,.0015)], 8)


def dumbbells():
    p = Piece('DumbbellRack')
    iron, rubber, steel = metals(p)
    oak = p.material('gym_wood', .5, relief='oak')
    for s in (-1, 1):
        p.box(iron, IRON, s*.76, .035, 0, .07, .055, .47, .014)
        for z in (-.2, .2): p.box(rubber, RUBBER, s*.76, .02, z, .08, .04, .07, .01)
        p.box(iron, IRON, s*.76, .48, -.13, .06, .86, .06, .011)
        p.tube(iron, IRON, [(s*.76,.06,.17),(s*.76,.36,.05),(s*.76,.44,-.08)], .015, 8)
        p.box(oak, '9b6a40', s*.76, .925, -.13, .078, .03, .085, .01)
    for y, z in ((.40, .04), (.74, -.03)):
        with Tipped(p, -14, y, z):
            for s in (-1, 1): p.box(iron, IRON, 0, y, z+s*.1, 1.5, .03, .045, .009)
            p.box(oak, '9b6a40', 0, y-.006, z+.135, 1.52, .05, .022, .008)
            for i in range(7): p.box(iron, '4b5257', -.72+i*.24, y, z, .02, .02, .2, .005)
    p.box(iron, IRON, 0, .13, -.13, 1.48, .045, .04, .009)
    for row, (y, z) in enumerate(((.40, .04), (.74, -.03))):
        for i in range(6):
            size = .066-.0035*i if row == 0 else .046-.0022*i
            bell(p, rubber, steel, -.6+i*.24, y+.015+size, z+.0, size, ('33383b','3d5a5c','7c3f33')[i//2], -14)
    write(p, 'props/club/dumbbells', {'floor': [0,0,0], 'grip': [0,.79,-.02]})


def pullup():
    p = Piece('PullUpBar')
    iron, rubber, steel = metals(p)
    pad = p.material('gym_cloth', .7)
    for s in (-1, 1):
        p.box(iron, IRON, s*.58, .034, 0, .075, .056, .93, .015)
        for z in (-.42, .42): p.box(rubber, RUBBER, s*.58, .023, z, .087, .046, .085, .013)
        p.box(iron, IRON, s*.58, 1.17, -.3, .07, 2.24, .07, .014)
        p.tube(iron, IRON, [(s*.58,.06,.34),(s*.58,.45,.02),(s*.58,.76,-.27)], .019, 10)
        p.tube(iron, IRON, [(s*.58,1.86,-.28),(s*.58,2.1,-.13),(s*.58,2.2,-.0)], .021, 10)
        p.box(iron, IRON, s*.58, 2.245, -.15, .06, .05, .36, .012)
        p.box(iron, '4b5257', s*.58, 2.31, -.3, .085, .04, .085, .013)
        for y in (.09, .62, 1.9): p.box(steel, STEEL, s*.62, y, -.3, .01, .06, .06, .003)
        across(p, steel, STEEL, s*.58, 2.2, 0, [(0,-.026),(.03,-.026),(.036,-.02),(.036,.02),(.03,.026),(0,.026)], 18)
    for y in (2.27, .13): p.box(iron, IRON, 0, y, -.3, 1.1, .06, .055, .012)
    p.box(iron, IRON, 0, 1.18, -.31, 1.1, .045, .045, .011)
    p.box(pad, '9e4334', 0, 1.18, -.268, .3, .42, .06, .026)
    p.box(rubber, '5a4a40', 0, 1.18, -.297, .29, .40, .012, .005)
    rod(p, steel, STEEL, 0, 2.2, 0, .017, 1.15, 16)
    for s in (-1, 1):
        across(p, rubber, RUBBER, s*.3, 2.2, 0, [(.017,-.085),(.021,-.085),(.024,-.08),(.024,.08),(.021,.085),(.017,.085)], 16)
        for k in range(7): across(p, rubber, '4a4f52', s*.3-.066+k*.022, 2.2, 0, [(.024,-.005),(.0255,-.003),(.0255,.003),(.024,.005)], 16)
    # A chalk bowl on its bracket.
    p.box(iron, IRON, .58, .98, -.225, .05, .03, .1, .008)
    p.turn(steel, STEEL, .58, .995, -.13, [(0,0),(.05,0),(.086,.03),(.092,.052),(.086,.052),(.05,.012),(0,.012)], 24, True)
    p.turn(pad, 'e8e2d2', .58, 1.012, -.13, [(.066,0),(.04,.016),(0,.022)], 18, True)
    write(p, 'props/club/pullup', {'floor': [0,0,0], 'left grip': [-.3,2.2,0], 'right grip': [.3,2.2,0]})


def punchbag():
    p = Piece('PunchBag')
    iron, rubber, steel = metals(p)
    hide = p.material('gym_cloth', .58)
    # The plate under the ceiling stays; everything below it swings from the shackle.
    p.box(iron, IRON, 0, 3.1, 0, .22, .03, .22, .009)
    for x in (-.08, .08):
        for z in (-.08, .08): p.turn(steel, STEEL, x, 3.073, z, [(0,0),(.011,0),(.013,.003),(.013,.012),(0,.012)], 8, True)
    p.box(iron, '4b5257', 0, 3.07, 0, .05, .045, .05, .01)
    p.box(rubber, RUBBER, 0, 3.083, 0, .16, .012, .16, .004)
    p.hinge('Bag', (0, 3.045, 0))
    def link(y, turned):
        c = [(.016*cos(k*tau/12)*(1), .030*sin(k*tau/12)) for k in range(13)]
        p.tube(steel, STEEL, [((a if not turned else 0), y+b, (a if turned else 0)) for a, b in c], .0052, 6)
    for i in range(21): link(3.03-i*.0487, i % 2)
    p.turn(steel, STEEL, 0, 2.015, 0, [(0,0),(.022,0),(.026,.006),(.026,.03),(.018,.042),(0,.042)], 16, True)
    for i in range(4):
        a = pi/4+i*pi/2
        for k in range(8):
            t, u = k/8, (k+1.18)/8
            def at(v, off=0): return ((.012+.128*v)*cos(a), 2.02-.36*v, (.012+.128*v)*sin(a))
            p.tube(steel, STEEL, [at(t), at((t+u)/2), at(u)], .0062 if k % 2 else .0085, 6)
        p.box(iron, '4b5257', .14*cos(a), 1.64, .14*sin(a), .03, .05, .03, .008)
    r = .178
    # The bag: seams, a stitched band at top and bottom, softened where it is hit.
    body = [(0,.55),(.12,.55),(.158,.562),(r,.60),(r+.002,.8)]+[(r-.004*sin((y-.8)/.6*pi), y) for y in (.9,1.0,1.1,1.2,1.3,1.4)]+[(r+.001,1.5),(r,1.6),(.166,1.642),(.13,1.652),(0,1.652)]
    p.turn(hide, '99402f', 0, 0, 0, body, 40, True)
    for y, h in ((.62,.075),(1.515,.085)):
        p.turn(hide, '3a2f2b', 0, y, 0, [(r-.002,0),(r+.004,.004),(r+.004,h-.004),(r-.002,h)], 40, True)
        p.turn(hide, 'c9a878', 0, y+h/2, 0, [(r+.0038,-.004),(r+.0065,0),(r+.0038,.004)], 40, True)
    for a in (pi*.75, -pi*.25): p.tube(hide, '7c3326', [((r+.001)*cos(a),y,(r+.001)*sin(a)) for y in (.7,.9,1.1,1.3,1.5)], .004, 6)
    with_label = [[((r+.0015)*sin(t), y, (r+.0015)*cos(t)) for t in (-.32,-.16,0,.16,.32)] for y in (1.27,1.42)]
    p.grid(hide, 'ead9ae', [[(q, unit((q[0],0,q[2])), (i/4,j), 1) for i, q in enumerate(row)] for j, row in enumerate(with_label)])
    write(p, 'props/club/punchbag', {'high blow': [0,1.3,.178], 'low blow': [0,.95,.178]}, ['Bag'])


# ---- the rooms

def desk():
    p = Piece('FrontDesk')
    oak = p.material('gym_wood', .48, relief='oak')
    iron = p.material('GymIron', .52, .35)
    cream = p.material('GymShell', .4)
    brass = p.material('GymBrass', .27, .75)
    cloth = p.material('GymTowel', .92, relief='linen')
    paper = p.material('GymPaper', .8)
    p.box(iron, '30353a', 0, .035, -.015, 1.7, .07, .46, .008)
    p.box(oak, '9b6a40', 0, .55, -.02, 1.75, .95, .49, .014)
    for i in range(13): p.box(oak, 'b07b4c' if i % 2 else 'a5724a', -.804+i*.134, .55, .235, .118, .88, .02, .007)
    for y in (.10, 1.0): p.box(oak, '7d5231', 0, y, .238, 1.77, .035, .03, .009)
    p.box(cream, 'efe6d2', 0, 1.045, 0, 1.8, .05, .6, .017)
    p.box(brass, 'c99c55', 0, 1.018, .262, 1.72, .012, .012, .004)
    # A pair of bellows in brass on the front.
    def leaf(x, y, z): return (x, y*(.62-2.6*x), z), 1
    p.box(brass, 'd0a45e', -.03, .62, .252, .2, .2, .014, .005, 0, leaf)
    p.box(oak, '6b4327', -.03, .62, .2595, .15, .13, .006, .002, 0, leaf)
    for k in range(3): p.box(brass, 'b98a48', -.075+k*.04, .62, .264, .007, .125-.026*k, .005, .002)
    p.box(brass, 'd0a45e', .12, .62, .252, .13, .03, .012, .005)
    for q in (-1, 1): p.box(oak, '6b4327', -.175, .62+q*.055, .252, .12, .026, .012, .005, -q*.12)
    # The visitors' book, a bell, towels, a pot of pencils, keys on hooks.
    for s in (-1, 1): p.box(paper, 'f2ecdc', .15+s*.088, 1.083, .06, .17, .018, .24, .006, s*-.04)
    p.box(paper, '7a3a2c', .15, 1.0735, .06, .37, .006, .255, .002)
    for k in range(7): p.box(paper, '98a3a4', .065, 1.0935, -.02+k*.024, .12, .001, .003)
    p.turn(brass, 'd6ab63', -.2, 1.07, .12, [(0,0),(.046,0),(.048,.008),(.04,.012),(.038,.024),(.03,.038),(.014,.047),(.006,.048),(.006,.058),(0,.06)], 24, True)
    for i in range(5): p.box(cloth, ('e6d6b4','cf8d63')[i % 2], -.62+.004*(i % 3), 1.095+i*.045, -.04, .31-.004*i, .043, .23, .017)
    p.turn(cream, '4f7a78', .52, 1.07, -.06, [(0,0),(.036,0),(.04,.01),(.04,.09),(.034,.09),(.034,.01),(0,.01)], 18, True)
    for k in range(5): p.tube(oak, ('c9543f','e0b55c','5a8a86','c9543f','3f4a55')[k], [(.52+.015*cos(k*1.3),1.08,-.06+.015*sin(k*1.3)),(.52+.032*cos(k*1.3),1.25-.01*k,-.06+.032*sin(k*1.3))], .004, 6)
    p.box(oak, '8a5c37', .74, 1.12, -.12, .2, .1, .05, .008)
    for k in range(4): p.tube(brass, 'd6ab63', [(.67+k*.046,1.145,-.093),(.67+k*.046,1.145,-.08),(.67+k*.046,1.135,-.078)], .003, 6); p.box(brass, 'c99c55', .67+k*.046, 1.105, -.082, .016, .045, .004, .0015)
    write(p, 'props/club/desk', {'floor': [0,0,0], 'counter': [0,1.07,.2]})


def bar():
    p = Piece('DrinksCounter')
    oak = p.material('gym_wood', .48, relief='oak')
    paint = p.material('GymShell', .46)
    steel = p.material('GymSteel', .22, .85)
    glass = p.material('GymGlass', .08, 0, .34)
    food = p.material('GymFood', .72)
    iron = p.material('GymIron', .52, .35)
    p.box(iron, '30353a', 0, .035, -.015, 1.7, .07, .46, .008)
    p.box(paint, '35676a', 0, .55, -.02, 1.75, .95, .49, .014)
    for x in (-.58, 0, .58):
        p.box(paint, '2b5558', x, .55, .228, .54, .84, .014, .005)
        for a, b, w, h in ((0,.40,.54,.05),(0,-.40,.54,.05),(-.245,0,.05,.84),(.245,0,.05,.84)): p.box(paint, '42797b', x+a, .55+b, .238, w, h, .02, .007)
        p.box(paint, '3b7072', x, .55, .236, .36, .66, .012, .005)
    p.box(oak, 'a87246', 0, 1.045, 0, 1.8, .05, .6, .017)
    p.tube(steel, 'c79a55', [(-.84,.18,.285),(.84,.18,.285)], .015, 10)
    for x in (-.8, 0, .8): p.box(steel, 'c79a55', x, .18, .262, .03, .045, .05, .008)
    # The urn, its tap over a tray.
    x, z = -.62, -.06
    for a in range(3): p.turn(steel, STEEL, x+.09*cos(a*tau/3), 1.07, z+.09*sin(a*tau/3), [(0,0),(.012,0),(.012,.03),(0,.03)], 8, True)
    p.turn(steel, 'c6cccd', x, 1.095, z, [(0,0),(.118,0),(.128,.012),(.128,.05),(.12,.058),(.12,.30),(.128,.31),(.124,.325),(.08,.36),(.03,.375),(.014,.38),(.022,.40),(.012,.415),(0,.417)], 32, True)
    p.tube(steel, STEEL, [(x,1.2,z+.115),(x,1.2,z+.165),(x,1.165,z+.172)], .011, 10)
    p.box(oak, '5c3b25', x, 1.225, z+.15, .012, .04, .014, .004)
    p.box(steel, '9aa1a4', x, 1.075, z+.2, .16, .012, .11, .004)
    # Glasses upside down, cups, a jug of lemon water.
    for i in range(6): p.turn(glass, 'd8ecee', -.4+(i % 3)*.085, 1.071, -.13+(i//3)*.085, [(.034,0),(.031,.1),(0,.1),(0,.097),(.028,.097),(.031,0),(.034,0)], 14, True)
    p.turn(glass, 'd8ecee', -.06, 1.071, -.06, [(0,0),(.056,0),(.062,.01),(.066,.12),(.052,.18),(.058,.215),(.054,.215),(.048,.18),(.061,.12),(.056,.014),(0,.014)], 20, True)
    p.tube(glass, 'd8ecee', [(-.0,1.25,-.06),(.045,1.24,-.06),(.05,1.17,-.06),(.006,1.13,-.06)], .007, 8)
    p.turn(food, 'e9d27a', -.06, 1.12, -.06, [(0,0),(.03,0),(.03,.006),(0,.006)], 14, True)
    # Fruit in a turned bowl; a cake with a slice gone under glass; oat bars on a board.
    p.turn(oak, '7d5231', .2, 1.07, -.02, [(0,0),(.05,0),(.052,.012),(.105,.05),(.12,.075),(.112,.075),(.09,.045),(0,.02)], 24, True)
    for i, (a, b, c, col) in enumerate(((-.05,.035,0,'d9793a'),(.04,.04,.045,'c9432f'),(.045,.035,-.04,'8fa548'),(-.015,.04,-.055,'d9793a'),(-.02,.04,.055,'e2b843'),(0,.085,0,'c9432f'))):
        r = .037
        p.turn(food, col, .2+a, 1.075+b, -.02+c, [(r*sin(k*pi/8), r-r*cos(k*pi/8)) for k in range(9)], 14, True)
    p.turn(steel, 'e6e2d6', .56, 1.07, -.05, [(0,0),(.06,0),(.02,.012),(.018,.045),(.13,.052),(.138,.06),(.13,.064),(0,.064)], 28, True)
    p.turn(food, '8a5230', .56, 1.134, -.05, [(0,0),(.094,0),(.098,.004),(.098,.03),(0,.03)], 28, True)
    p.turn(food, 'f0e2c4', .56, 1.164, -.05, [(.098,0),(.1,.004),(.1,.01),(0,.01)], 28, True)
    p.turn(food, '9c6038', .56, 1.174, -.05, [(.097,0),(.098,.028),(.09,.036),(0,.038)], 28, True)
    for k in range(8): p.turn(food, 'c9432f', .56+.07*cos(k*tau/8), 1.208, -.05+.07*sin(k*tau/8), [(.009,0),(.007,.008),(0,.011)], 8, True)
    p.turn(glass, 'd8ecee', .56, 1.134, -.05, [(.122,0),(.122,.09),(.10,.135),(.05,.158),(.008,.162),(.014,.18),(0,.188)], 28, True)
    p.box(oak, '6f4629', .34, 1.08, .16, .28, .02, .14, .007)
    for i in range(6): p.box(food, ('b98a4e','a87842')[i % 2], .24+(i % 3)*.1, 1.103+.026*(i//3), .15, .085, .026, .055, .008)
    write(p, 'props/club/bar', {'floor': [0,0,0], 'counter': [0,1.07,.25], 'tap': [-.62,1.2,.09]})


def lockers():
    p = Piece('Lockers')
    paint = p.material('GymShell', .42)
    steel = p.material('GymSteel', .28, .8)
    iron = p.material('GymIron', .52, .35)
    oak = p.material('gym_wood', .5, relief='oak')
    cloth = p.material('GymTowel', .92, relief='linen')
    p.box(iron, '30353a', 0, .05, -.03, 2.1, .1, .37, .008)
    p.box(paint, '2c5356', 0, .98, -.05, 2.18, 1.78, .38, .013)
    p.box(paint, '3f7476', 0, 1.875, -.045, 2.2, .045, .4, .012)
    for i in range(10):
        x, y = -.856+(i % 5)*.428, .56+(i//5)*.86
        colour = ('4f8a88','d8bd86','4f8a88','c6724c','4f8a88','4f8a88','c6724c','4f8a88','4f8a88','d8bd86')[i]
        p.box(paint, colour, x, y, .146, .41, .835, .022, .008)
        p.box(paint, '2c5356', x, y+.29, .1575, .22, .1, .003)
        for k in range(4): p.box(paint, colour, x, y+.262+k*.02, .162, .2, .009, .010)
        p.turn(steel, STEEL, x+.15, y, .157, [(0,0),(.026,0),(.029,.003),(.029,.006),(0,.006)], 16)
        p.box(steel, STEEL, x+.15, y, .172, .016, .062, .018, .006)
        p.box(steel, 'c9a45c', x-.1, y+.2, .1585, .06, .03, .004, .0015)
        for h in (-.3, .3): p.box(steel, STEEL, x-.203, y+h, .158, .012, .06, .014, .004)
    # A slatted bench along the foot, a towel left on it, a pair of shoes under it.
    for k in range(3): p.box(oak, 'a87246', 0, .45, .172+k*.031, 2.12, .024, .027, .008)
    for x in (-.95, 0, .95):
        p.box(iron, IRON, x, .22, .215, .04, .44, .035, .008)
        p.box(iron, IRON, x, .425, .2, .04, .025, .095, .007)
    p.box(cloth, 'e9d9b6', .5, .47, .2, .26, .035, .085, .014)
    p.box(cloth, 'cf8d63', .5, .455, .244, .24, .05, .009, .004)
    p.box(cloth, 'e9d9b6', .5, .39, .2455, .24, .12, .007, .003)
    for x in (-.52, -.41):
        p.box(cloth, 'f0eadb', x, .016, .19, .075, .032, .1, .012); p.box(cloth, 'c6724c', x, .052, .175, .068, .05, .07, .02)
    write(p, 'props/club/lockers', {'floor': [0,0,0], 'bench': [0,.46,.2], 'handle': [.15,.56,.17]})


def shower():
    p = Piece('ClubShower')
    enamel = p.material('GymShell', .3)
    glass = p.material('GymGlass', .08, 0, .28)
    steel = p.material('GymSteel', .2, .88)
    tiles = p.material('GymTile', .34)
    rubber = p.material('GymRubber', .86)
    # A closed tray with a rim and falls, a drain, duckboard strips to stand on.
    p.box(enamel, 'f1ecdf', 0, .025, 0, .95, .05, .95, .012)
    for s in (-1, 1):
        p.box(enamel, 'f1ecdf', s*.447, .055, 0, .056, .05, .95, .016)
        p.box(enamel, 'f1ecdf', 0, .055, s*.447, .95, .05, .056, .016)
    for i in range(7): p.box(rubber, '7b9a96', -.27+i*.09, .056, .02, .05, .013, .66, .005)
    p.turn(steel, STEEL, 0, .05, -.33, [(0,0),(.045,0),(.048,.004),(.044,.008),(0,.008)], 20, True)
    # Tiled back, one glazed row; side screens in steel; the shower column.
    p.box(tiles, 'd8d2c2', 0, 1.06, -.455, .93, 1.98, .024, .004)
    for r in range(12):
        for c in range(6):
            odd = r % 2
            w = .148
            x = -.385+c*.154
            p.box(tiles, 'c6724c' if r == 8 else ('e9f0ea','dfe9e4','e4ece6')[(c+2*r) % 3], x, .165+r*.16, -.441, w, .152, .009)
    for s in (-1, 1):
        p.box(glass, 'cfe6e4', s*.455, 1.05, .0, .009, 1.84, .86)
        for y in (.095, 1.985): p.box(steel, STEEL, s*.455, y, 0, .026, .03, .9, .007)
        for z in (-.435, .435): p.box(steel, STEEL, s*.455, 1.04, z, .026, 1.9, .026, .007)
        p.box(rubber, 'dfe9e4', s*.455, 1.25, .0, .011, .16, .84, .002)
    p.tube(steel, STEEL, [(-.455,2.0,.437),(.455,2.0,.437)], .013, 10)
    p.tube(steel, STEEL, [(.0,.98,-.42),(.0,1.9,-.42),(.0,2.02,-.39),(.0,2.06,-.3),(.0,2.055,-.16)], .012, 12)
    p.turn(steel, STEEL, 0, 2.022, -.15, [(0,0),(.092,0),(.1,.006),(.1,.014),(.05,.026),(.016,.036),(0,.036)], 28, True)
    for k in range(12): p.turn(rubber, '3b4146', .06*cos(k*tau/12), 2.0205, -.15+.06*sin(k*tau/12), [(0,0),(.005,0),(.005,.002)], 6, True)
    rod(p, steel, STEEL, 0, 1.0, -.41, .026, .24, 18)
    for s in (-1, 1): across(p, enamel, 'c6724c' if s < 0 else '4f8a88', s*.135, 1.0, -.41, [(0,-.02),(.026,-.02),(.031,-.014),(.031,.014),(.026,.02),(0,.02)], 16)
    p.box(steel, STEEL, .25, 1.2, -.39, .22, .012, .09, .004)
    p.turn(tiles, 'e2b843', .2, 1.206, -.39, [(0,0),(.026,0),(.028,.004),(.028,.10),(.012,.12),(.012,.14),(0,.14)], 14, True)
    p.box(tiles, '8ab0a8', .3, 1.222, -.39, .07, .03, .045, .012)
    write(p, 'props/club/shower', {'floor': [0,0,0], 'feet': [0,.06,0], 'tap': [.13,1.0,-.41]})


def sofa():
    p = Piece('ClubSofa')
    cloth = p.material('GymTowel', .9, relief='linen')
    oak = p.material('gym_wood', .48, relief='oak')
    dark = p.material('GymPiping', .8)
    for x in (-.42, .42):
        for z in (-.36, .36): p.turn(oak, '74492c', x, 0, z, [(0,0),(.015,0),(.018,.006),(.027,.10),(.027,.135),(0,.135)], 14, True)
    p.box(oak, '7d5231', 0, .155, 0, .98, .06, .86, .014)
    ochre, warm = 'c8924a', 'd6a45c'
    p.box(cloth, ochre, 0, .245, .0, .99, .13, .88, .035)
    p.box(cloth, ochre, 0, .53, -.35, .99, .66, .2, .06)
    p.box(cloth, warm, 0, .372, .06, .955, .145, .75, .055)
    with Tipped(p, 10, .44, -.24):
        p.box(cloth, warm, 0, .66, -.215, .94, .42, .15, .06)
        for x in (-.22, .22): p.turn(dark, '7a4f2c', x, .68, -.1405, [(.016,-.004),(.014,.003),(0,.005)], 12)
        p.tube(dark, '8d5f33', [(-.41,.852,-.158),(.41,.852,-.158)], .006, 8)
    p.tube(dark, '8d5f33', [(-.42,.429,.419),(0,.43,.42),(.42,.429,.419)], .0065, 8)
    p.tube(dark, '8d5f33', [(-.46,.30,.43),(0,.301,.4305),(.46,.30,.43)], .0065, 8)
    # Stitched channels across the seat and the back of the frame.
    for x in (-.32, -.16, 0, .16, .32): p.tube(dark, 'b88542', [(x,.442,-.2),(x,.4455,.05),(x,.442,.36)], .0045, 6)
    for s in (-1, 1): p.tube(dark, '8d5f33', [(s*.482,.3,-.4),(s*.485,.3,0),(s*.482,.3,.4)], .006, 6)
    for x in (-.3, 0, .3): p.box(oak, '7d5231', x, .5, -.452, .06, .5, .014, .005)
    # A cushion and a folded throw.
    with Tipped(p, 22, .45, -.1):
        p.box(cloth, '3f7476', -.3, .60, -.115, .34, .32, .1, .045, .16)
        p.box(cloth, 'ead9ae', -.3, .60, -.062, .2, .2, .012, .005, .16)
    p.box(cloth, 'a04c38', .33, .46, .12, .24, .02, .62, .009)
    p.box(cloth, 'a04c38', .33, .37, .44, .24, .2, .016, .007)
    for i in range(9): p.box(cloth, 'e2c79a', .225+i*.0262, .255, .441, .008, .045, .008, .003)
    write(p, 'props/club/sofa', {'floor': [0,0,0], 'seat': [0,.445,.05]})


def board():
    """The week's notices: cork in an oak frame on two feet, a tray for pencils and leaflets."""
    p = Piece('NoticeBoard')
    oak = p.material('gym_wood', .5, relief='oak')
    cork = p.material('GymCork', .95)
    paper = p.material('GymPaper', .82)
    brass = p.material('GymBrass', .27, .75)
    for s in (-1, 1):
        p.box(oak, '7d5231', s*.52, .035, .0, .07, .07, .36, .016)
        p.box(oak, '8a5c37', s*.52, .88, -.02, .055, 1.66, .055, .012)
        p.tube(oak, '7d5231', [(s*.52,.07,.14),(s*.52,.2,.06),(s*.52,.34,.0)], .016, 8)
        p.turn(oak, 'a5724a', s*.52, 1.705, -.02, [(0,0),(.03,0),(.034,.008),(.02,.02),(.032,.042),(.03,.062),(.014,.076),(0,.08)], 16, True)
    p.box(cork, 'bd8e5c', 0, 1.13, -.012, 1.0, .78, .026, .004)
    rng = Random(5)
    for _ in range(90): p.box(cork, rng.choice(('a87846','c99c68','946536')), rng.uniform(-.47,.47), rng.uniform(.77,1.49), .0012, .014, .010, .0016)
    for y in (.735, 1.525): p.box(oak, 'a5724a', 0, y, -.008, 1.0, .05, .05, .011)
    p.box(oak, '6b4327', 0, 1.605, -.008, .98, .11, .034, .01)
    for k, (a, w) in enumerate(((-.3,.1),(-.17,.12),(-.02,.14),(.14,.14),(.29,.12))): p.box(paper, 'f2e6c8', a, 1.605, .0105, w, .012 if k % 2 else .03, .004, .0015)
    p.box(oak, 'a5724a', 0, .70, .05, 1.0, .02, .12, .006)
    p.box(oak, '8a5c37', 0, .722, .108, 1.0, .036, .014, .005)
    # The notices: (x, y, wide, high, tilt, paper, heading), a pin at the head of each.
    for x, y, w, h, tilt, colour, head in ((-.27,1.22,.34,.44,0,'f4ecd8','b9503a'), (.06,1.34,.2,.26,-.05,'e9c877','3f4a55'), (.32,1.33,.22,.28,.06,'f4ecd8','3f7476'),
                                           (.05,1.0,.24,.3,.04,'cfe0da','3f7476'), (.33,.98,.2,.32,-.04,'e8b79c','7a3a2c'), (-.34,.87,.17,.15,.07,'e9c877','7a3a2c'), (-.14,.865,.15,.13,-.06,'f4ecd8','3f4a55')):
        c, s = cos(tilt), sin(tilt)
        def at(u, v): return x+u*c-v*s, y+u*s+v*c
        def curl(a, b, z): return (a, b, z+.014*max(0, -b/h-.25)), 1
        p.box(paper, colour, x, y, .006, w, h, .0025, 0, tilt, curl)
        a, b = at(0, h*.34); p.box(paper, head, a, b, .0085, w*.74, h*.11, .0014, 0, tilt)
        for k in range(max(2, int(h/.05))-1):
            a, b = at(-w*.06*(k % 2), h*.17-k*.042)
            if b > y-h*.36: p.box(paper, '8d8a80', a, b, .0085, w*(.74-.12*(k % 2)), .007, .0012, 0, tilt)
        a, b = at(0, h*.45); p.turn(brass, 'd6ab63', a, b, .007, [(0,0),(.009,0),(.011,.004),(.008,.011),(0,.013)], 12)
    # The week down the big sheet, the Thursday ringed: that is the club evening.
    for k in range(7): p.box(paper, 'b9503a' if k == 3 else '3f4a55', -.395, 1.31-k*.036, .0098, .03, .016, .002)
    p.tube(paper, 'c9432f', [(-.27+.155*cos(k*tau/24), 1.202+.021*sin(k*tau/24), .0105) for k in range(25)], .0026, 5)
    for k in range(4): p.tube(paper, ('c9543f','e0b55c','5a8a86','3f4a55')[k], [(.2+k*.03,.713,.05+.01*(k % 2)),(.34+k*.03,.713,.06+.012*(k % 3))], .0042, 6)
    for k in range(6): p.box(paper, ('f4ecd8','e9c877')[k // 3], -.3+k*.002, .7125+k*.004, .05, .16, .0032, .1, .001)
    write(p, 'props/club/board', {'floor': [0,0,0], 'notices': [0,1.13,.01]})


def cooler():
    """An enamel cabinet with a glass bottle on its head, a tap, a tray and a sleeve of cups."""
    p = Piece('WaterCooler')
    paint = p.material('GymShell', .36)
    steel = p.material('GymSteel', .22, .85)
    rubber = p.material('GymRubber', .86)
    # (Thin glass over water that is not clear: from afar the water is what is left of the bottle.)
    glass = p.material('GymGlass', .07, 0, .3)
    water = p.material('GymWater', .12)
    paper = p.material('GymPaper', .8)
    for x in (-.12, .12):
        for z in (-.12, .12): p.turn(rubber, RUBBER, x, 0, z, [(0,0),(.018,0),(.022,.006),(.022,.03),(0,.03)], 12, True)
    p.box(paint, '3f7476', 0, .25, -.005, .33, .44, .32, .026)
    p.box(paint, 'efe7d3', 0, .71, -.005, .33, .48, .32, .026)
    p.box(steel, STEEL, 0, .47, -.005, .334, .014, .324, .005)
    p.box(paint, '4f8a88', 0, .25, .158, .27, .36, .012, .005)
    p.turn(steel, STEEL, .1, .25, .163, [(0,0),(.014,0),(.016,.004),(.016,.016),(.011,.022),(0,.022)], 16)
    for k in range(5): p.box(rubber, '2b5558', 0, .12+k*.018, .1645, .18, .006, .002)
    p.box(rubber, '2f3438', 0, .70, .156, .2, .22, .008, .003)
    p.box(steel, '9aa1a4', 0, .60, .185, .17, .014, .075, .005)
    for k in range(6): p.box(rubber, RUBBER, -.06+k*.024, .608, .186, .008, .003, .055, .001)
    for s, c in ((-1, '4f8fb0'), (1, 'efe7d3')):
        p.tube(steel, STEEL, [(s*.045,.765,.155),(s*.045,.765,.19),(s*.045,.742,.197)], .009, 10)
        p.turn(steel, STEEL, s*.045, .775, .182, [(0,0),(.006,0),(.006,.014),(0,.014)], 8, True)
        p.box(paint, c, s*.045, .795, .188, .024, .012, .042, .005)
    # The collar, and the bottle upside down in it with the water standing nearly to the top.
    p.turn(paint, '3f7476', 0, .945, -.005, [(0,0),(.125,0),(.132,.008),(.132,.028),(.12,.038),(.07,.04),(.062,.03),(0,.03)], 32, True)
    wall = [(.045,.0),(.05,.03),(.075,.06),(.122,.085),(.134,.105)]
    for k in range(4): wall += [(.134,.13+k*.06),(.128,.14+k*.06),(.128,.15+k*.06),(.134,.16+k*.06)]
    wall += [(.134,.365),(.126,.385),(.1,.395),(0,.395)]
    p.turn(glass, 'cfe8ee', 0, .975, -.005, wall, 32, True)
    p.turn(water, '8fc4d6', 0, .98, -.005, [(0,.0),(.04,.0),(.045,.03),(.07,.063),(.117,.09),(.125,.11),(.125,.33),(0,.33)], 28, True)
    # Cups in a sleeve at the side, one over the other.
    p.tube(steel, STEEL, [(.165,.62,.02),(.2,.62,.02),(.2,.9,.02),(.165,.9,.02)], .005, 8)
    for k in range(9): p.turn(paper, 'f4ecd8', .205, .63+k*.022, .02, [(.022,0),(.032,.062),(.034,.064),(.034,.067),(.030,.066),(.02,.004)], 16, True)
    write(p, 'props/club/cooler', {'floor': [0,0,0], 'tap': [-.045,.742,.197], 'cups': [.205,.84,.02]})


def mat(path, wide, long, thick, body, edge, mark, grade):
    p = Piece('ExerciseMat')
    foam = p.material('gym_mat_cloth', .92, relief='linen')
    trim = p.material('GymEdge', .88)
    extra = p.material('gym_wood', .55, relief='oak') if grade == 1 else p.material('GymTowel', .92, relief='linen')
    w = .66
    ox = 0 if not grade else -(wide-w)/2
    # Quilted panels on one closed sheet, bound at the edge.
    p.box(foam, body, ox, thick*.4, 0, w, thick*.8, long, thick*.35)
    n, m = 3, 8
    pw, pl = (w-.07)/n, (long-.09)/m
    for i in range(n):
        for j in range(m): p.box(foam, body, ox-(w-.07)/2+pw*(i+.5), thick*.8, -(long-.09)/2+pl*(j+.5), pw-.006, thick*.4, pl-.006, thick*.19)
    for s in (-1, 1):
        p.box(trim, edge, ox+s*(w/2-.012), thick*.5, 0, .026, thick, long, thick*.4)
        p.box(trim, edge, ox, thick*.5, s*(long/2-.012), w, thick, .026, thick*.4)
    # Where the hands and the feet go.
    p.turn(trim, mark, ox, thick, -.2, [(.115,0),(.115,.0012),(.095,.0012),(.095,0)], 40, True)
    for s in (-1, 1):
        p.turn(trim, mark, ox+s*.18, thick, -.62, [(.045,0),(.045,.0012),(0,.0012)], 24, True)
        p.box(trim, mark, ox+s*.12, thick+.0002, .62, .07, .0016, .19, .0006)
    x = ox+w/2+(wide-w)/2+.002
    if grade == 1:
        p.box(extra, 'b98654', x, .04, -.55, .13, .08, .23, .012)
        p.box(extra, 'a5724a', x, .04, -.29, .13, .08, .23, .012)
        p.turn(trim, 'e2c79a', x, 0, .05, [(.03,0),(.056,.0),(.06,.006),(.06,.03),(.056,.036),(.03,.036),(.03,0)], 24, True)
    elif grade == 2:
        cork = p.material('gym_wood', .8, relief='oak')
        # A rolled blanket with straps and a pair of cork blocks.
        p.turn(extra, 'c98a5c', x, .062, -.62, [(0,0),(.05,0),(.058,.01),(.0585,.12),(.0585,.36),(.058,.47),(.05,.48),(0,.48)], 24)
        p.turn(extra, 'e9d9b6', x, .062, -.6, [(.0585,0),(.0635,.003),(.0635,.05),(.0585,.053)], 24)
        for z in (-.5, -.26): p.turn(trim, '4b3226', x, .062, z, [(.0585,0),(.063,.002),(.063,.024),(.0585,.026)], 24)
        for z in (.05, .31): p.box(cork, 'b28d62', x, .04, z, .115, .08, .22, .014)
    else:
        for s in (-1, 1): p.tube(extra, 'e2c79a', [(s*.2,thick*.98,long/2-.02),(s*.2,thick+.004,long/2-.05),(s*.2,thick*.98,long/2-.09)], .006, 6)
    write(p, path, {'floor': [0,0,0], 'body': [ox,thick,0]})


def everything():
    treadmill('props/club/treadmill', .85, 1.9, '2f6a6c', 'd9c9a4', 1)
    treadmill('props/home/treadmill-plain', .78, 1.76, '6d7a80', 'c6c4b8', 0)
    treadmill('props/home/treadmill-good', .82, 1.84, 'a5482f', 'e2cfa6', 1)
    treadmill('props/home/treadmill-fine', .88, 1.88, '9a6a42', 'b98654', 2)
    press('props/club/press', 1.9, '99402f', RUBBER, 1, .74)
    press('props/home/weights-plain', 1.58, '4d5a60', '55595a', 0)
    press('props/home/weights-good', 1.72, '3f5f77', RUBBER, 1)
    press('props/home/weights-fine', 1.88, '7a3a2c', '2f4a45', 2)
    board(); cooler()
    bike(); dumbbells(); pullup(); punchbag(); desk(); bar(); lockers(); shower(); sofa()
    mat('props/club/mat', .66, 1.8, .02, '3f7a77', '2b5558', 'e2c79a', 0)
    mat('props/home/mat-good', .84, 1.76, .02, 'b28d62', '4f7056', 'f0e2c4', 1)
    mat('props/home/mat-fine', .9, 1.78, .024, '6a4a63', 'c79a55', 'ead9ae', 2)


if __name__ == '__main__':
    everything()
