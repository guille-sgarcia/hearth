"""The Bellows, the building alone. Run with python3 -B art/fittings/bellows.py. Plan: docs/swarm/CLUB.md, game/core/Sim/Town/ClubPlan.cs.

Metres; the origin is the middle of the plan (world x 45, z 11.3), the street at -Z. The view reads a part's place from
its name (ClubShell.cs): w_FACE_* an outside wall and what hangs on it, p_* a partition, roof_*, ceiling_*, floor_*,
door_*. A wall is a base to 0.85 and an upper with the windows, so that cut down to a stub it has no holes in it."""
import json
import struct
from math import cos, sin, atan2, hypot, tau
from random import Random
import bellows_sheet
from kit import ROOT, Piece, unit

p = Piece('floor_slab')
# (The lane draws a wall in its material's one colour; the paint in the corners only varies it up close.)
SIDING = p.material('club_siding', .8, base='8ba08d')
TRIM = p.material('club_trim', .5, base='efe7d3')
PLASTER = p.material('club_plaster', .92, base='e8dfca')
OAK = p.material('club_oak', .5, relief='oak')
GLASS = p.material('club_glass', .07, 0, .3)
# (Nothing is mirrored in it: a silvering with the light lying across it is painted on, one picture to a panel.)
MIRROR = p.material('club_mirror', .1, .25)
p.diffuse[MIRROR] = bellows_sheet.silver()
SLAB = p.material('club_slab', .92, base='a39d92')
RUBBER = p.material('club_rubber', .9, base='4a5154')
TILE = p.material('club_tile', .32, base='c9dbd4')
SHINGLE = p.material('club_shingle', .78, base='656d74')
# What hangs on the walls shares one painted sheet (bellows_sheet.py), so all of it is one draw more, and goes with its wall.
DECOR = p.material('club_decor', .78)
p.diffuse[DECOR] = bellows_sheet.png()
CREAM, WALL = 'efe7d3', 'e8dfca'
rng = Random(17)
moving = []


def node(name):
    moving.append(name)
    p.hinge(name, (0, 0, 0))


def put(m, colour, x0, x1, y0, y1, z0, z1, r=0):
    p.box(m, colour, (x0+x1)/2, (y0+y1)/2, (z0+z1)/2, x1-x0, y1-y0, z1-z0, r)


def on(face, m, colour, u0, u1, v0, v1, w0, w1, r=0):
    """On an outside wall: u along it (z on w and e, x on n and s), v up, w outward from its middle."""
    if face == 'w': put(m, colour, -4-w1, -4-w0, v0, v1, u0, u1, r)
    if face == 'e': put(m, colour, 4+w0, 4+w1, v0, v1, u0, u1, r)
    if face == 's': put(m, colour, u0, u1, v0, v1, -8.1-w1, -8.1-w0, r)
    if face == 'n': put(m, colour, u0, u1, v0, v1, 8.1+w0, 8.1+w1, r)


def board(face, colour, u0, u1, v0, v1):
    """One lapped board, leaning: its foot stands out over the one below. (A lip along the foot caught the lamps as a row of dashes.)"""
    out, axis = (-1 if face in 'ws' else 1), (0 if face in 'we' else 2)
    def lean(*at):
        at = list(at)
        at[axis] -= out*.02*at[1]/(v1-v0)
        return tuple(at), .9+.1*(at[1]/(v1-v0)+.5)
    middle, thick = out*((4 if axis == 0 else 8.1)+.092), .014
    if axis == 0: p.box(SIDING, colour, middle, (v0+v1)/2, (u0+u1)/2, thick, v1-v0, u1-u0, 0, 0, lean)
    else: p.box(SIDING, colour, (u0+u1)/2, (v0+v1)/2, middle, u1-u0, v1-v0, thick, 0, 0, lean)


def round_openings(u0, u1, v0, v1, holes, step=None):
    """The rectangle without its openings, in rows no higher than `step`."""
    cuts = {v0, v1} | {v for h in holes for v in h[2:] if v0 < v < v1}
    if step:
        k = 0
        while k*step < v1:
            if v0 < k*step < v1 and min(abs(k*step-c) for c in cuts) > .03: cuts.add(k*step)
            k += 1
    cuts = sorted(cuts)
    for a, b in zip(cuts, cuts[1:]):
        at = u0
        for h in sorted(h for h in holes if h[2] < b-1e-6 and h[3] > a+1e-6):
            if h[0] > at: yield at, h[0], a, b
            at = h[1]
        if at < u1: yield at, u1, a, b


WINDOWS = {'w': [(-7.3,-2.5,.86,2.65), (-.9,3.7,.86,2.65), (5.2,7.4,.86,2.65)],
           'e': [(-7.3,-2.5,1.75,2.65), (5.0,7.4,2.15,2.65)],
           'n': [(-3.5,-.5,.86,2.65), (.6,3.4,2.15,2.65)],
           's': [(-3.6,-1.2,.86,2.65), (1.2,3.6,.86,2.65)]}
DOOR = (-.75, .75, .05, 2.3)

# ---- floors, their tops at 0.074
put(SLAB, 'a39d92', -4.11, 4.11, 0, .06, -8.21, 8.21, .01)
put(SLAB, '8f897e', -1.1, 1.1, 0, .045, -8.75, -8.2, .012)
# (Under the boards and the mats it is dark: the pale slab showed through every joint as a row of white dots.)
node('floor_lounge')
put(OAK, '5e4129', -3.895, 3.895, .052, .066, -7.995, -1.7)
for i in range(18):
    x, z = -3.89+i*.4322, -7.99
    while z < -1.7-.01:
        end = min(-1.7, z+rng.choice((1.2, 1.6, 2.1, 2.6)))
        if -1.7-end < .5: end = -1.7
        put(OAK, rng.choice(('b98654','b07b4c','a5724a','c08f5c')), x, x+.429, .055, .074, z, end-.003)
        z = end
node('floor_gym')
put(RUBBER, '2c3032', -3.895, 3.895, .052, .066, -1.7, 4.5)
put(RUBBER, '2c3032', -3.895, -.1, .052, .066, 4.5, 7.995)
def rubber(x0, x1, z0, z1):
    n, m = round((x1-x0)/.97), round((z1-z0)/.97)
    a, b = (x1-x0)/n, (z1-z0)/m
    for i in range(n):
        for j in range(m):
            put(RUBBER, ('454b4e','4a5154','414749')[(i*2+j*3) % 3], x0+i*a, x0+(i+1)*a-.004, .055, .074, z0+j*b, z0+(j+1)*b-.004)
            for _ in range(3):
                u, v = x0+(i+rng.uniform(.1,.85))*a, z0+(j+rng.uniform(.1,.85))*b
                put(RUBBER, rng.choice(('6d8f8c','8a7a5c')), u, u+.022, .07, .0744, v, v+.016)
rubber(-3.89, 3.89, -1.7, 4.5); rubber(-3.89, -.1, 4.5, 7.99)
node('floor_tiles')
for i in range(13):
    for j in range(12): put(TILE, ('dfe7e0','d3dfd9')[(i+j) % 2] if (i, j) != (6, 5) else '8fb3ad', -.1+i*.3069, -.1+i*.3069+.302, .055, .074, 4.5+j*.2908, 4.5+j*.2908+.286)

# ---- outside walls
GREENS = ('8a9d8b','849786','90a391')
for face, ends in (('w',8.21),('e',8.21),('n',3.93),('s',3.93)):
    holes = WINDOWS[face]
    doors = [DOOR] if face == 's' else []
    for part, v0, v1, cut in (('base',.05,.85,doors), ('upper',.85,3.2,holes+doors)):
        node(f'w_{face}_{part}')
        for a, b, c, d in round_openings(-ends, ends, v0, v1, cut): on(face, SIDING, '6f8272', a, b, c, d, -.095, .085)
        for a, b, c, d in round_openings(-ends, ends, v0 if part == 'upper' else .2, v1, cut, .155):
            board(face, GREENS[round(c/.155) % 3], a, b, c, d)
    node(f'w_{face}_lining')
    for a, b, c, d in round_openings(-min(ends, 7.99), min(ends, 7.99), .074, 3.12, holes+doors): on(face, PLASTER, WALL, a, b, c, d, -.11, -.094)
    node(f'w_{face}_foot')
    for a, b, c, d in round_openings(-ends, ends, .05, .2, doors):
        on(face, TRIM, 'cfc6b2', a, b, .05, .19, .08, .118, .006)
        on(face, TRIM, CREAM, max(a, -7.99), min(b, 7.99), .074, .19, -.126, -.109, .005)
    node(f'w_{face}_glass')
    for a, b, c, d in holes: on(face, GLASS, 'd6e8ec', a+.04, b-.04, c+.04, d-.04, -.006, .006)
    node(f'w_{face}_bars')
    for a, b, c, d in holes:
        # Casings, a sloping sill on two blocks, a head with a drip; sashes and glazing bars.
        for u, s in ((a, -1), (b, 1)):
            on(face, TRIM, CREAM, min(u, u+s*.1), max(u, u+s*.1), c-.02, d+.02, .09, .13, .008)
            on(face, TRIM, CREAM, min(u, u-s*.035), max(u, u-s*.035), c, d, -.12, .1)
            on(face, TRIM, 'dcd2bb', u-s*.14-.04, u-s*.14+.04, c-.12, c-.035, .09, .135, .008)
        on(face, TRIM, CREAM, a-.14, b+.14, c-.045, c+.012, -.135, .17, .011)
        on(face, TRIM, CREAM, a-.13, b+.13, d, d+.11, .09, .135, .009)
        on(face, TRIM, CREAM, a-.16, b+.16, d+.105, d+.135, .09, .165, .009)
        on(face, TRIM, CREAM, a, b, d-.035, d, -.12, .1)
        n = max(1, round((b-a)/1.15))
        for k in range(1, n): on(face, TRIM, CREAM, a+(b-a)*k/n-.028, a+(b-a)*k/n+.028, c, d, -.045, .045, .008)
        if d-c > 1: on(face, TRIM, CREAM, a, b, 2.1, 2.145, -.04, .04)
        for v in (c, d-.05): on(face, TRIM, CREAM, a, b, v, v+.05, -.04, .04)
        # The inner casing.
        for u, s in ((a, -1), (b, 1)): on(face, TRIM, CREAM, min(u, u+s*.075), max(u, u+s*.075), c-.02, d+.02, -.128, -.108)
        on(face, TRIM, CREAM, a-.075, b+.075, d, d+.08, -.13, -.108)
    if face == 's':
        for s in (-1, 1): on(face, TRIM, CREAM, min(s*.75, s*.87), max(s*.75, s*.87), .06, 2.42, -.13, .135, .01)
        on(face, TRIM, CREAM, -.87, .87, 2.3, 2.42, -.13, .135, .01)
        on(face, TRIM, CREAM, -.92, .92, 2.415, 2.45, .09, .165, .009)
        on(face, TRIM, 'b9b0a0', -.75, .75, .058, .078, -.12, .13, .006)
    if face in 'ns':
        for x in (-4.09, 4.09): on(face, TRIM, CREAM, x-.075, x+.075, .05, 3.2, .04, .14, .012)
    else:
        for z in (-8.14, 8.14): on(face, TRIM, CREAM, z-.075, z+.075, .05, 3.2, .06, .14, .012)

def pane(wall, x, z0, z1):
    """A sheet of silvered glass looking toward -X, its edges ground."""
    put(MIRROR, 'ffffff', x, x+.016, .45, 2.25, z0, z1, .003)
    rows = p.group[MIRROR][0]
    for i in range(len(rows)-6*16, len(rows)):
        q, n, _, shade = rows[i]
        rows[i] = (q, n, ((q[2]-z0)/(z1-z0), (2.25-q[1])/1.8), shade)


node('w_e_mirror')
for i in range(5): pane('e', 3.868, -1.4+i*1.12, -1.4+i*1.12+1.1)
node('w_e_mirrorframe')
for y in (.41, 2.25): put(OAK, 'a5724a', 3.855, 3.892, y, y+.045, -1.45, 4.23, .008)
for z in (-1.45, 4.19): put(OAK, 'a5724a', 3.855, 3.892, .41, 2.295, z, z+.045, .008)

# ---- what hangs on the walls inside
def dab(colour, make, *a, **k):
    """Made in one colour of the sheet."""
    had = len(p.group.get(DECOR, ([], []))[0])
    make(*a, **k)
    at, rows = bellows_sheet.dab(colour), p.group[DECOR][0]
    for i in range(had, len(rows)): rows[i] = (*rows[i][:2], at, rows[i][3])


def hang(face, colour, u0, u1, v0, v1, w0, w1, r=0):
    """As `on`, but w counts from the plaster into the room."""
    dab(colour, on, face, DECOR, 'ffffff', u0, u1, v0, v1, -.109-w1, -.109-w0, r)


def sheet(face, name, u0, u1, v0, v1, w):
    """A picture from the sheet, flat, looking into the room."""
    x, left, n = (-3.891+w, u1, (1,0,0)) if face == 'w' else (3.891-w, u0, (-1,0,0))
    right = u0+u1-left
    a, b, c, d = bellows_sheet.part(name)
    p.grid(DECOR, 'ffffff', [[((x,v1,left),n,(a,c),1), ((x,v1,right),n,(b,c),1)], [((x,v0,left),n,(a,d),1), ((x,v0,right),n,(b,d),1)]], True)


def framed(face, name, u, v, wide, high, colour='7d5231', edge=.035):
    u0, u1, v0, v1 = u-wide/2, u+wide/2, v-high/2, v+high/2
    hang(face, 'efe7d3', u0, u1, v0, v1, 0, .012)
    for a, b in ((u0-edge, u0), (u1, u1+edge)): hang(face, colour, a, b, v0-edge, v1+edge, 0, .03, .007)
    for a, b in ((v0-edge, v0), (v1, v1+edge)): hang(face, colour, u0, u1, a, b, 0, .03, .007)
    sheet(face, name, u0, u1, v0, v1, .0135)


def pennants(face, u0, u1, count):
    """A sagging string of little flags over the windows."""
    s, n = (-1, (1,0,0)) if face == 'w' else (1, (-1,0,0))
    def line(t): return 2.99-.10*(1-(2*(t*3 % 1)-1)**2)
    def at(t, drop=0, out=.022): return (s*(3.891-out), line(t)-drop, u0+(u1-u0)*t)
    dab('6b4327', p.tube, DECOR, 'ffffff', [at(k/36) for k in range(37)], .005, 5)
    for i in range(count):
        a, b = (i+.12)/count, (i+.88)/count
        corners = [at(a, 0, .026), at(b, 0, .026), at((a+b)/2, .2, .032)]
        if face == 'e': corners.reverse()
        uv = bellows_sheet.dab(('b9503a','efe7d3','3f7476','d9a441')[i % 4])
        rows, index = p.group[DECOR]
        index.extend(len(rows)+k for k in range(3))
        rows.extend((q, n, uv, (1,1,1)) for q in corners)


node('w_e_pictures')
framed('e', 'harbour', -6.78, 1.33, .76, .5)
framed('e', 'orchard', -5.86, 1.33, .76, .5)
framed('e', 'bellows', -2.13, 1.96, .46, .58, '3b4146')
# A shelf of cups, jars and bottles behind the counter.
for v in (1.16, 1.46):
    hang('e', '8a5c37', -4.98, -3.12, v-.025, v, 0, .17, .006)
    for u in (-4.9, -4.05, -3.2): hang('e', '6b4327', u-.014, u+.014, v-.11, v-.025, 0, .12, .005)
for k in range(13):
    u, colour = -4.88+k*.1385, ('b9503a','efe7d3','3f7476','d9a441','efe7d3')[k*3 % 5]
    if k % 4 == 3: dab(colour, p.turn, DECOR, 'ffffff', 3.805, 1.46, u, [(0,0),(.034,0),(.036,.1),(.013,.14),(.013,.185),(0,.187)], 10, True)
    else: dab(colour, p.turn, DECOR, 'ffffff', 3.805, 1.46, u, [(0,0),(.03,0),(.037,.075),(.032,.075),(.027,.01),(0,.01)], 10, True)
    dab(('8a9d8b','d9a441','b9503a')[k % 3], p.turn, DECOR, 'ffffff', 3.8, 1.16, u, [(0,0),(.042,0),(.045,.01),(.045,.12),(.036,.135),(0,.135)], 10, True)
    dab('6b4327', p.turn, DECOR, 'ffffff', 3.8, 1.295, u, [(.034,0),(.034,.02),(0,.02)], 10, True)
pennants('e', -7.75, -1.95, 27)
node('w_e_clock')
hang('e', '3b4146', 1.39-.04, 1.39+.04, 2.68, 2.76, 0, .03)
for a, b, colour, w in ((.27, .222, '3f7476', .045), (.222, 0, 'efe7d3', .03)):
    # (A ring, and a face within it.)
    rows = [[((3.891-w, 2.72+q*cos(-k*tau/32), 1.39+q*sin(-k*tau/32)), (-1,0,0), (0,0), 1) for k in range(33)] for q in ((a, b) if b else (a, .001))]
    dab(colour, p.grid, DECOR, 'ffffff', rows)
rows = [[((3.891-w, 2.72+.27*cos(-k*tau/32), 1.39+.27*sin(-k*tau/32)), (0,cos(-k*tau/32),sin(-k*tau/32)), (0,0), 1) for k in range(33)] for w in (0, .045)]
dab('3b4146', p.grid, DECOR, 'ffffff', rows)
for k in range(12):
    a = k*tau/12
    dab('3b4146', p.box, DECOR, 'ffffff', 3.859, 2.72+.185*cos(a), 1.39+.185*sin(a), .004, .035 if k % 3 == 0 else .018, .03 if k % 3 == 0 else .014)
def hand(a, long, wide, x):
    c, s = cos(a), sin(a)
    q = [(x, 2.72+u*c-v*s, 1.39+u*s+v*c) for u, v in ((long,-wide*.5),(long,wide*.5),(-.03,-wide),(-.03,wide))]
    dab('b9503a' if wide < .007 else '2b2f33', p.grid, DECOR, 'ffffff', [[(q[0],(-1,0,0),(0,0),1),(q[1],(-1,0,0),(0,0),1)],[(q[2],(-1,0,0),(0,0),1),(q[3],(-1,0,0),(0,0),1)]], True)
hand(10.15/12*tau, .11, .012, 3.8565); hand(9/60*tau, .165, .009, 3.855)
node('w_w_pictures')
framed('w', 'lane', -2.13, 1.62, .46, .58, '3b4146')
framed('w', 'sail', -7.64, 1.74, .42, .53, '8a5c37')
pennants('w', -7.75, -1.95, 27)
framed('w', 'lift', 4.13, 1.52, .5, .72, '3b4146', .022)
framed('w', 'rest', 4.77, 1.52, .5, .72, '3b4146', .022)
# Towels to take, at the way in to the machines.
node('w_w_towels')
for u in (-1.57, -1.07): hang('w', '8a5c37', u-.012, u+.012, .86, 1.98, 0, .25, .006)
for v in (.9, 1.25, 1.6, 1.96): hang('w', 'a5724a', -1.56, -1.08, v-.012, v+.012, 0, .25, .006)
for row, v in enumerate((.912, 1.262, 1.612)):
    for side in range(2):
        for k in range(4-(row+side) % 2):
            a = -1.545+side*.235
            hang('w', ('efe7d3','b9503a','efe7d3','3f7476')[(k+row+side) % 4], a+.003*(k % 2), a+.215, v+k*.062, v+k*.062+.058, .02, .235-.006*(k % 2), .02)
hang('w', '3f7476', -1.56, -1.08, 1.985, 2.07, .1, .112, .003)

# ---- the sign: the name in cream on oak, the board's whole width (a small picture beside it could not be made out)
node('w_s_sign')
on('s', OAK, '7d5231', -1.42, 1.42, 2.66, 3.1, .11, .165, .014)
for v in (2.66, 3.07): on('s', OAK, 'b98654', -1.42, 1.42, v, v+.03, .15, .18, .008)
for u in (-1.42, 1.39): on('s', OAK, 'b98654', u, u+.03, 2.66, 3.1, .15, .18, .008)
node('w_s_mark')
LETTERS = {'T': [(0,1,.6,1),(.3,0,.3,1)], 'H': [(0,0,0,1),(.6,0,.6,1),(0,.5,.6,.5)], 'E': [(0,0,0,1),(0,1,.55,1),(0,.5,.45,.5),(0,0,.55,0)],
           'B': [(0,0,0,1),(0,1,.45,1),(0,.5,.5,.5),(0,0,.45,0),(.45,1,.55,.75),(.55,.75,.5,.5),(.5,.5,.6,.25),(.6,.25,.45,0)],
           'L': [(0,0,0,1),(0,0,.52,0)], 'O': [(.15,0,.5,0),(.5,0,.65,.25),(.65,.25,.65,.75),(.65,.75,.5,1),(.5,1,.15,1),(.15,1,0,.75),(0,.75,0,.25),(0,.25,.15,0)],
           'W': [(0,1,.2,0),(.2,0,.4,.7),(.4,.7,.6,0),(.6,0,.8,1)], 'S': [(.55,.85,.4,1),(.4,1,.15,1),(.15,1,0,.78),(0,.78,.55,.28),(.55,.28,.42,0),(.42,0,.15,0),(.15,0,0,.15)]}
at, tall = -1.09, .25
for ch in 'THE BELLOWS':
    # Whoever reads it stands in the street, so it runs toward -X.
    for a, b, c, d in LETTERS.get(ch, ()):
        x0, y0, x1, y1 = -(at+a*tall), 2.76+b*tall, -(at+c*tall), 2.76+d*tall
        p.box(TRIM, 'f6ecd2', (x0+x1)/2, (y0+y1)/2, -8.273, hypot(x1-x0, y1-y0)+.032, .034, .02, .004, atan2(y1-y0, x1-x0))
    at += (.95 if ch in 'OW' else .82 if ch != ' ' else .45)*tall

# ---- partitions, their feet and casings
SPLITS = {'lounge_w': (-3.89,-.61,.05,3.12,-1.81,-1.59), 'lounge_e': (1.81,3.89,.05,3.12,-1.81,-1.59), 'lounge_head': (-.61,1.81,2.4,3.12,-1.81,-1.59),
          'change_side': (-.21,.01,.05,3.12,4.39,7.99), 'change_w': (.01,.31,.05,3.12,4.39,4.61), 'change_e': (1.79,3.89,.05,3.12,4.39,4.61), 'change_head': (.31,1.79,2.3,3.12,4.39,4.61)}
for name, (x0, x1, y0, y1, z0, z1) in SPLITS.items():
    node('p_'+name)
    put(PLASTER, WALL, x0, x1, y0, y1, z0, z1, .008)
node('p_lounge_feet')
for x0, x1 in ((-3.89,-.6), (1.8,3.89)): put(TRIM, CREAM, x0, x1, .07, .19, -1.826, -1.574, .006)
node('p_change_feet')
put(TRIM, CREAM, -.226, .026, .07, .19, 4.374, 7.99, .006)
for x0, x1 in ((-.2,.32), (1.78,3.89)): put(TRIM, CREAM, x0, x1, .07, .19, 4.374, 4.626, .006)
# (Each lintel is a part of its own: cut down to a stub with its posts it would lie across the way.)
node('p_lounge_case')
for x in (-.61, 1.81): put(OAK, 'a5724a', x-.04, x+.04, .07, 2.44, -1.84, -1.56, .01)
node('p_lounge_lintel')
put(OAK, 'a5724a', -.68, 1.88, 2.36, 2.45, -1.85, -1.55, .012)
node('p_change_case')
for x in (.31, 1.79): put(TRIM, CREAM, x-.04, x+.04, .07, 2.34, 4.36, 4.64, .01)
node('p_change_lintel')
put(TRIM, CREAM, .24, 1.86, 2.26, 2.35, 4.35, 4.65, .012)
node('p_mats_mirror')
for i in range(3): pane('change', -.236, 4.7+i*1.1, 4.7+i*1.1+1.08)

# ---- over it
node('ceiling_slab')
put(PLASTER, 'f3ecdc', -3.89, 3.89, 3.12, 3.2, -7.99, 7.99, .004)
node('ceiling_beams')
for z in (-6.4, -4.7, -3.0): put(OAK, '8f623d', -3.88, 3.88, 3.0, 3.125, z-.06, z+.06, .012)
node('roof_eaves')
for x in (-4.3, 4.3): put(TRIM, CREAM, x-.03, x+.03, 3.17, 3.36, -8.43, 8.43, .01)
for z in (-8.4, 8.4): put(TRIM, CREAM, -4.33, 4.33, 3.17, 3.36, z-.03, z+.03, .01)
put(TRIM, 'ddd4bf', -4.29, 4.29, 3.195, 3.225, -8.39, 8.39, .004)
node('roof_main')
COURSES = 15
def edge(t): return 4.38-4.3*t, 8.48-4.05*t, 3.32+1.6*t
for k in range(COURSES):
    x0, z0, y0 = edge(k/COURSES)
    x1, z1, y1 = edge((k+1.12)/COURSES if k < COURSES-1 else 1)
    corners = [((-x0,-z0),(-x1,-z1)), ((x0,-z0),(x1,-z1)), ((x0,z0),(x1,z1)), ((-x0,z0),(-x1,z1))]
    for side in range(4):
        (a, A), (b, B) = corners[side], corners[(side+1) % 4]
        n = unit(((0,2.6,-1),(1.6,4.3,0),(0,2.6,1),(-1.6,4.3,0))[side])
        out = ((0,0,-1),(1,0,0),(0,0,1),(-1,0,0))[side]
        count = max(2, round((abs(b[0]-a[0])+abs(b[1]-a[1]))/.55))
        for i in range(count):
            def low(t): return (a[0]+(b[0]-a[0])*t, a[1]+(b[1]-a[1])*t)
            def high(t): return (A[0]+(B[0]-A[0])*t, A[1]+(B[1]-A[1])*t)
            t0, t1 = i/count, (i+1)/count
            shade = rng.uniform(.8, 1)
            q = [low(t0), low(t1), high(t0), high(t1)]
            lift, drop = y0+.028, y0-.012
            c = rng.choice(('5d6670','56606a','656d74','59626b'))
            p.grid(SHINGLE, c, [[((q[2][0],y1,q[2][1]),n,(t0*8,1),shade), ((q[3][0],y1,q[3][1]),n,(t1*8,1),shade)],
                                [((q[0][0],lift,q[0][1]),n,(t0*8,0),shade), ((q[1][0],lift,q[1][1]),n,(t1*8,0),shade)]])
            p.grid(SHINGLE, c, [[((q[0][0],lift,q[0][1]),out,(t0*8,0),.7), ((q[1][0],lift,q[1][1]),out,(t1*8,0),.7)],
                                [((q[0][0],drop,q[0][1]),out,(t0*8,0),.6), ((q[1][0],drop,q[1][1]),out,(t1*8,0),.6)]])
x1, z1, y1 = edge(1)
x0, z0, y0 = edge(0)
put(SHINGLE, '4d565f', -4.3, 4.3, 3.3, 3.32, -8.4, 8.4)
p.tube(SHINGLE, '4d565f', [(0,y1+.015,-z1-.05),(0,y1+.02,0),(0,y1+.015,z1+.05)], .075, 10)
for sx in (-1, 1):
    for sz in (-1, 1): p.tube(SHINGLE, '4d565f', [(sx*x0,y0+.035,sz*z0),(sx*(x0+x1)/2,(y0+y1)/2+.035,sz*(z0+z1)/2),(sx*x1*.5,y1+.02,sz*z1)], .05, 8)
# A lantern of slats at the ridge lets the warm air out.
node('roof_vent')
put(SIDING, '8a9d8b', -.42, .42, 4.72, 5.28, -.42, .42, .015)
for k in range(5):
    for s in (-1, 1):
        put(SIDING, '6f8272', -.33, .33, 4.95+k*.06, 4.985+k*.06, s*.425-.02, s*.425+.02)
        put(SIDING, '6f8272', s*.425-.02, s*.425+.02, 4.95+k*.06, 4.985+k*.06, -.33, .33)
def cap(x, y, z): return (x*(1-1.45*(y+.13)), y, z*(1-1.45*(y+.13))), 1
p.box(SHINGLE, '56606a', 0, 5.41, 0, 1.1, .26, 1.1, .02, 0, cap)

node('roof_porch')
put(OAK, '9b6a40', -1.35, 1.35, 2.46, 2.505, -9.12, -8.2, .012)
for i in range(9): put(OAK, ('a5724a','b07b4c')[i % 2], -1.33+i*.297, -1.33+i*.297+.285, 2.505, 2.53, -9.13, -8.21, .005)
for x in (-1.15, 1.15):
    put(OAK, '7d5231', x-.035, x+.035, 1.95, 2.46, -8.275, -8.2, .01)
    p.tube(OAK, '7d5231', [(x,2.0,-8.25),(x,2.15,-8.45),(x,2.35,-8.75),(x,2.46,-8.98)], .032, 8)

# ---- the door, hung at -0.75: two stiles, three rails, a brass-coloured pull
node('door_leaf')
for x0, x1 in ((-.745,-.62), (.605,.73)): put(OAK, '8a5c37', x0, x1, .08, 2.29, -8.13, -8.07, .008)
for y0, y1 in ((.08,.40), (1.02,1.12), (2.15,2.29)): put(OAK, '8a5c37', -.63, .615, y0, y1, -8.128, -8.072, .008)
for s in (-1, 1):
    put(OAK, 'a5724a', -.54, .52, .13, .35, -8.1+s*.03-.006, -8.1+s*.03+.006, .005)
    z = -8.1+s*.085
    p.tube(OAK, 'e0b56d', [(.66,.93,-8.1+s*.03),(.66,.95,z),(.66,1.12,z),(.66,1.33,z),(.66,1.35,-8.1+s*.03)], .013, 10)
node('door_pane')
for y0, y1 in ((.40,1.02), (1.12,2.15)): put(GLASS, 'd6e8ec', -.62, .605, y0, y1, -8.105, -8.095)


if __name__ == '__main__':
    path = 'public/models/shells/bellows-club.glb'
    # Each wall and floor draws in its base colour or tile. Only the shingles also appear
    # after another surface (on the vent), so Godot keeps their individual shades.
    for material in (SLAB, OAK, RUBBER, TILE, SIDING, PLASTER, TRIM, GLASS, MIRROR, DECOR):
        p.first(material)
    p.save(path, {'hearth_kind': 'floor'}, 'building')
    # The lane reads an untextured colour as it was picked on a screen (LaneMaterials), so it is written down that way.
    raw = (ROOT/path).read_bytes()
    n, = struct.unpack_from('<I', raw, 12)
    doc, rest = json.loads(raw[20:20+n]), raw[20+n:]
    for m in doc['materials']:
        pbr = m['pbrMetallicRoughness']
        if 'baseColorTexture' not in pbr: pbr['baseColorFactor'] = [v**(1/2.2) for v in pbr['baseColorFactor'][:3]]+pbr['baseColorFactor'][3:]
    meta = json.dumps(doc, separators=(',', ':')).encode()
    meta += b' '*(-len(meta) % 4)
    (ROOT/path).write_bytes(struct.pack('<4s4I', b'glTF', 2, 20+len(meta)+len(rest), len(meta), 0x4e4f534a)+meta+rest)
    (ROOT/path).with_suffix('.model.json').write_text(json.dumps({
        'class': 'building', 'source': 'art/fittings/bellows.py', 'stem': 'shells/bellows-club',
        'contacts': {'floor': [0,0,0], 'doorway': [0,.074,-8.1], 'door pull': [.66,1.12,-8.17]},
        'moving_parts': moving, 'far': 'HomeCopies'}, indent=2)+'\n')
