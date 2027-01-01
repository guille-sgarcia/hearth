"""The workplaces of Cinder Lane, one building each. Run with python3 -B art/fittings/shops.py [name].

Where people walk is Tools in game/core/Sim/Workplaces.cs (and src/sim/workplaces.ts); where they stand to their work is
game/core/Sim/Work/WorkSpots.cs. What is moved here moves there."""
import sys
from math import sin, cos, tau, pi

from shopkit import Shop, FLOOR, X, Z, WALL, CEILING


def gable(s, paint, colour, board, eave=.42, rise=1.42, front=-Z-.05, back=Z+.38, n=26):
    """A roof with its ridge running back from the street, a row of round tiles along each eave."""
    wide, low = X+eave, WALL-.06
    from math import atan2, hypot
    long, tilt = hypot(wide, rise), atan2(rise, wide)
    for side in (-1, 1):
        start = s.mark()
        s.box(paint, colour, 0, 0, 0, long+.04, .07, back-front, .02, side*-tilt)
        s.move(start, (side*wide/2, low+rise/2+.05, (front+back)/2))
        step = (back-front)/n
        for k in range(n):
            z = front+(k+.5)*step
            s.lathe_along(paint, colour, side*(wide+.03), low+.035, z, side, tilt, .075, .16)
        s.b(board, side*(wide-.03)-.016, side*(wide-.03)+.016, low-.13, low+.05, front+.02, back-.02, .006)
        s.b('dcd2bb', min(side*(X+.1), side*(wide-.03)), max(side*(X+.1), side*(wide-.03)), low-.06, low-.04, front+.02, back-.02)
    # The ridge, in lengths that overlap.
    k, z = 0, front-.02
    while z < back:
        s.pipe(colour, [(0, low+rise+.07, z), (0, low+rise+.085, z+.36)], .085, 10, paint)
        z += .33; k += 1
    return low


def gable_end(s, face_z, paint, colour, trim, low, rise=1.42, eave=.42):
    """The wall under the back gable, and its barge boards."""
    steps = 9
    for k in range(steps):
        t = k/steps
        half = (X+.11)*(1-t)
        s.b(colour, -half, half, WALL-.02+(rise-.12)*t, WALL-.02+(rise-.12)*(t+1/steps)+.004, face_z-.11, face_z+.11, 0, paint)
    from math import atan2, hypot
    wide = X+eave
    for side in (-1, 1):
        start = s.mark()
        s.box('ShopPaint', trim, 0, 0, 0, hypot(wide, rise)+.02, .17, .035, .008, side*-atan2(rise, wide))
        s.move(start, (side*wide/2, low+rise/2-.03, face_z+.36))


def bakery():
    s = Shop('bakery', 11)
    brick, plaster = s.finish('Stone_bakery', 'c27a5e'), s.finish('Inside_bakery', 'f2dfc0')
    tile = s.finish('Roof_bakery', 'b9583a')
    green, cream, gold = '2f5d50', 'efe7d3', 'e0b56d'
    s.ground('terracotta')
    s.path()
    s.walls(brick, plaster, {'s': [(-2.95, -1.4, .78, 2.18), (1.4, 2.95, .78, 2.18)], 'w': [(-2.1, -1.2, 1.0, 2.05), (1.5, 2.3, 1.3, 2.05)],
                             'e': [(-2.1, -.9, 1.0, 2.05)], 'n': [(1.75, 2.75, 1.45, 2.1)]}, cream, 'b2aea7', '8a5c37', ('whitetile', 1.3, green))
    s.doors(green, green, panel='24473f')

    # ---- the front: a painted shopfront, a stepped brick gable over it with the name, an awning
    s.node('front_shop')
    for a, b in ((-3.06, -1.24), (1.24, 3.06)):
        for u in (a, b-.13):
            s.b(green, u, u+.13, 0, 2.42, -Z-.21, -Z-.1, .012)
            s.b('24473f', u+.03, u+.1, .42, 2.2, -Z-.222, -Z-.2, .006)
            s.b(green, u-.02, u+.15, 0, .2, -Z-.235, -Z-.1, .012)
        s.b(green, a+.13, b-.13, .08, .72, -Z-.16, -Z-.1, .008)
        for k in range(2):
            u = a+.2+k*.72
            s.b('24473f', u, u+.66, .18, .62, -Z-.172, -Z-.155)
            s.b(green, u+.05, u+.61, .23, .57, -Z-.185, -Z-.168, .008)
        s.b(cream, a+.06, b-.06, .71, .77, -Z-.27, -Z-.1, .014)
    s.b(green, -3.1, 3.1, 2.4, 2.86, -Z-.2, -Z-.1, .012)
    s.b('24473f', -3.0, 3.0, 2.45, 2.79, -Z-.214, -Z-.19, .008)
    s.b(cream, -3.18, 3.18, 2.86, 2.95, -Z-.3, -Z-.1, .02)
    s.b(green, -3.14, 3.14, 2.81, 2.87, -Z-.25, -Z-.1, .012)
    for k in range(22): s.b(cream, -3.05+k*.2865, -2.97+k*.2865, 2.8, 2.865, -Z-.275, -Z-.2)
    s.words('BAKERY', 0, 2.515, -Z-.222, .22, 'f5d77c', pi, 'ShopPaint', .15, .026)
    for side in (-1, 1):
        # Two ears of wheat beside the name.
        s.pipe(gold, [(side*.98, 2.5, -Z-.225), (side*1.12, 2.6, -Z-.225), (side*1.2, 2.74, -Z-.225)], .007, 6, 'ShopPaint')
        for k in range(5):
            for e in (-1, 1): s.loaf('e8b93c', side*(1.06+k*.032)+e*.022, 2.545+k*.036, -Z-.235, .034, .02, .05, 0, 6)
    for a, b, h in ((-3.31, 3.31, 3.3), (-2.6, 2.6, 3.7), (-1.75, 1.75, 4.1), (-.8, .8, 4.42)):
        low = {3.3: WALL, 3.7: 3.3, 4.1: 3.7, 4.42: 4.1}[h]
        s.b('c27a5e', a, b, low, h, -Z-.11, -Z+.11, 0, brick)
        for u, v in ((a, a+.5) if a < -3 else (a, a+.9), (b-.5, b) if b > 3 else (b-.9, b)) if h < 4.4 else ((a, b),):
            s.b(cream, u-.05 if u == a else u, v+.05 if v == b else v, h, h+.085, -Z-.17, -Z+.17, .016)
    for side in (-1, 1): s.lathe(cream, side*3.14, 3.385, -Z, [(.1, 0), (.1, .05), (.05, .09), (.11, .2), (.13, .29), (.09, .38), (0, .42)], 14)
    # A round plaque with a loaf on it.
    start = s.mark()
    s.disc('ShopPaint', cream, 0, 0, 0, .33, .05, 28); s.disc('ShopPaint', green, 0, 0, .05, .28, .012, 28)
    s.move(start, (0, 3.68, -Z-.1), pi)
    s.loaf('@crust', 0, 3.58, -Z-.16, .42, .2, .09, 0, 12)
    for k in range(3):
        x = -.11+k*.11
        s.pipe('f2d8ae', [(x-.028, 3.625, -Z-.248), (x-.01, 3.66, -Z-.247), (x+.012, 3.7, -Z-.236), (x+.022, 3.73, -Z-.215)], .011, 6, 'ShopPaint')

    s.node('front_awning')
    for a, b in ((-3.0, -1.3), (1.3, 3.0)):
        n = 8
        for k in range(n):
            u0, u1 = a+(b-a)*k/n, a+(b-a)*(k+1)/n
            c = ('b23a2a', 'f6f1e4')[k % 2]
            mid, slope = (u0+u1)/2, .5
            start = s.mark()
            s.b(c, -(u1-u0)/2, (u1-u0)/2, -.008, .008, -.43, .43, 0)
            s.move(start, (mid, 2.17, -Z-.56), 0, -slope)
            s.b(c, u0, u1, 1.82, 1.965, -Z-.952, -Z-.936)
            s.disc('ShopPaint', c, mid, 1.82, -Z-.952, (u1-u0)/2, .016, 12)
        for u in (a+.03, b-.03): s.pipe('2b2a29', [(u, 1.9, -Z-.16), (u, 1.95, -Z-.93), (u, 2.36, -Z-.2)], .011, 6)

    # The sign that hangs out over the walk: a pretzel in an iron ring.
    s.node('front_sign')
    sx = -3.2
    s.pipe('2b2a29', [(sx, 2.62, -Z-.1), (sx, 2.62, -Z-.86)], .014, 8)
    s.pipe('2b2a29', [(sx, 2.3, -Z-.12), (sx, 2.42, -Z-.3), (sx, 2.6, -Z-.52)], .011, 8)
    s.pipe('2b2a29', [(sx, 2.3+.235*sin(k*tau/24)-.03, -Z-.58+.235*cos(k*tau/24)) for k in range(25)], .012, 8)
    # From one end over the other, round the two bows, and back across it.
    half = [(.0, -.155, 0), (.06, -.15, 0), (.125, -.115, 0), (.158, -.045, 0), (.152, .04, 0), (.11, .1, 0), (.055, .105, 0), (.02, .07, .02), (-.005, .02, .026), (-.045, -.035, .03), (-.08, -.085, .034), (-.1, -.125, .034)]
    for d in (-1, 1): s.pipe('c17f3b', [(sx+(w if d > 0 else -w*.4), 2.265-v, -Z-.58+d*u) for u, v, w in half], .025, 9, 'ShopPaint')
    s.loaf('c17f3b', sx, 2.39, -Z-.58, .066, .055, .15, 0, 10)
    for k in range(16):
        u, v, _ = half[1+k % 5]
        s.b('f6f1e4', sx+(.024 if k % 2 else -.032), sx+(.032 if k % 2 else -.024), 2.262-v+.01*(k % 3-1), 2.27-v+.01*(k % 3-1), -Z-.58+(1 if k % 4 < 2 else -1)*u-.004, -Z-.58+(1 if k % 4 < 2 else -1)*u+.004)
    for z in (-Z-.46, -Z-.7): s.pipe('2b2a29', [(sx, 2.49, z), (sx, 2.62, z)], .006, 6)

    # ---- out by the door: a tub of flowers either side, a board with the prices
    s.node('yard_tubs')
    for x in (-1.72, 1.72):
        s.lathe('@dark', x, 0, -Z-.52, [(.17, 0), (.2, .02), (.235, .2), (.22, .4), (.2, .4), (.19, .33)], 18)
        for y in (.09, .3): s.lathe('a47a35', x, y, -Z-.52, [(.222, 0), (.238, .006), (.238, .03), (.222, .036)], 18, 'ShopMetal')
        s.lathe('@soil', x, .34, -Z-.52, [(.2, 0), (0, .02)], 14)
        s.flowers(x, .34, -Z-.52, .25, .34, 26, 15, ('c9462f', 'e07a5a', 'f5d77c'), 5 if x > 0 else 9)
    start = s.mark()
    for d in (-1, 1):
        s.turned('8a5c37', 0, .43, d*.14, .56, .86, .03, 0, .008, 'ShopPaint', d*-.3)
        s.turned('2b2a29', 0, .46, d*.152, .47, .66, .024, 0, 0, 'ShopPaint', d*-.3)
    s.face('tickets', (0, .47, -.172), pi, .4, .5, 'ShopPaint', .3)
    s.move(start, (-2.35, 0, -Z-.75), -.35)

    # ---- roof
    s.node('roof_main')
    low = gable(s, tile, 'b9583a', cream)
    s.node('roof_end')
    gable_end(s, Z, brick, 'c27a5e', cream, low)
    s.node('roof_chimney')
    s.b('c27a5e', -.36, .36, 3.1, 4.95, 1.72, 2.3, 0, brick)
    s.b(cream, -.42, .42, 4.86, 4.96, 1.66, 2.36, .016)
    s.b('93503d', -.4, .4, 4.55, 4.63, 1.68, 2.34, .01)
    for x in (-.17, .17): s.lathe('c27a5e', x, 4.95, 2.01, [(.1, 0), (.1, .05), (.08, .08), (.09, .3), (.1, .31), (.075, .34), (.065, .1)], 14)
    s.ceiling(s.finish('Ceiling_bakery', 'f6f1e4'))
    s.node('ceiling_beams')
    for z in (-1.6, .1, 1.5): s.b('@dark', -X+.11, X-.11, CEILING-.12, CEILING, z-.06, z+.06, .01)
    for x, z in ((1.05, -.25), (1.05, .85), (-1.45, .2)): s.pendant(x, z, 1.92, green)

    # ---- the oven: brick, an arched mouth with the fire behind it, its breast narrowing to the flue
    s.node('in_oven')
    s.b('c27a5e', -.95, .95, FLOOR, .84, 1.62, 2.59, 0, brick)
    s.b('93503d', -.95, .95, .84, 1.62, 1.95, 2.59, 0, brick)
    for a, b in ((-.95, -.42), (.42, .95)): s.b('c27a5e', a, b, .84, 1.62, 1.62, 1.97, 0, brick)
    s.b('c27a5e', -.42, .42, 1.36, 1.62, 1.62, 1.97, 0, brick)
    s.b('dcd2bb', -1.0, 1.0, .8, .87, 1.53, 1.66, .012)
    s.b('2b2a29', -.42, .42, .86, .875, 1.62, 1.97)
    # Black with soot within, the fire its own light (WorkplaceShells has the lamp before it).
    fire = s.material('ShopGlowFire', .9, base='ff7a2e'); s.glow[fire] = 'ff6a1e'
    s.b('191a1b', -.42, .42, .87, 1.37, 1.93, 1.95); s.b('191a1b', -.421, -.405, .87, 1.36, 1.66, 1.94); s.b('191a1b', .405, .421, .87, 1.36, 1.66, 1.94)
    s.b('191a1b', -.42, .42, 1.34, 1.361, 1.64, 1.94); s.face('ember', (0, .88, 1.8), pi, .8, .28, 'ShopPaint', pi/2)
    for k in range(5): s.turned('3b2416', -.24+k*.12, .915+.05*(k % 2), 1.83, .34, .06, .06, .4+k*.8, .012)
    for k in range(9): s.loaf('ff7a2e', -.3+k*.075, .878, 1.77+.05*((k*3) % 4), .07, .03, .06, k, 6, fire)
    for k, (x, h) in enumerate(((-.25, .17), (-.13, .27), (-.02, .2), (.08, .31), (.18, .22), (.28, .14))):
        z = 1.84+.03*(k % 2)
        s.lathe('ff7a2e', x, .9, z, [(.0, 0), (.032, .03), (.036, .07), (.022, h*.55), (.009, h*.8), (0, h)], 7, fire)
    # The arch, in voussoirs, and the spandrels it leaves.
    for k in range(11):
        t = pi*(k+.5)/11
        start = s.mark()
        s.box('ShopPaint', ('cf8c70', 'b86950', 'c27a5e')[k % 3], 0, 0, 0, .155, .112, .09, .008, t)
        s.move(start, (.475*cos(t), 1.06+.44*sin(t), 1.6))
        if .84 > .42*abs(cos(t)) and sin(t) < .97:
            x = .42*cos(t)
            s.b('93503d', min(x, .42 if x > 0 else -.42), max(x, .42 if x > 0 else -.42), 1.06+.4*sin(t)-.06, 1.37, 1.625, 1.66)
    for d in (-1, 1): s.b('cf8c70', d*.475-.078, d*.475+.078, .87, 1.06, 1.555, 1.645, .008)
    s.b('dcd2bb', -1.02, 1.02, 1.62, 1.69, 1.53, 2.59, .014)
    def narrow(x, y, z):
        t = y/(CEILING-1.69)+.5
        return (x*(1-.55*t), y, .39-(.39-z)*(1-.3*t)), 1
    s.box(brick, 'c27a5e', 0, (CEILING+1.69)/2, 2.2, 1.86, CEILING-1.69, .78, 0, 0, narrow)
    # An iron door folded back, a thermometer, a log store under the hearth.
    s.turned('3a424a', -.64, 1.07, 1.5, .36, .38, .022, .5, .01, 'ShopMetal')
    s.pipe('a9b5ba', [(-.66, 1.0, 1.47), (-.66, 1.0, 1.42), (-.66, 1.14, 1.42), (-.66, 1.14, 1.47)], .009, 8)
    start = s.mark(); s.disc('ShopMetal', gold, 0, 0, 0, .075, .02, 20); s.disc('ShopPaint', 'f6f1e4', 0, 0, .02, .062, .003, 20); s.b('b23a2a', -.004, .004, 0, .05, .022, .026)
    s.move(start, (.68, 1.2, 1.62), pi)
    s.b('3b2416', -.55, .55, .2, .64, 1.61, 1.64)
    for j in range(3):
        for k in range(7-j):
            if (j, k) == (2, 3): continue
            x, y, r, z = -.45+k*.15+j*.075, .27+j*.13, .058+.004*((k*5+j*3) % 4), 1.47+.012*((k*3+j) % 4)
            s.pipe(('6f4629', '8a5c37', '54341f')[(j+k) % 3], [(x, y, z), (x, y, 1.66)], r, 9, 'ShopPaint')
            start = s.mark()
            s.lathe('3b2416', 0, 0, 0, [(r, 0), (r*.88, .002)], 9); s.lathe(('e0b56d', 'cf9a4d')[k % 2], 0, .002, 0, [(r*.88, 0), (r*.5, .001)], 9); s.lathe('b98654', 0, .003, 0, [(r*.5, 0), (0, .001)], 9)
            s.move(start, (x, y, z), 0, -pi/2)
    s.b('dcd2bb', -.62, .62, .64, .71, 1.56, 1.64, .008); s.b('dcd2bb', -.62, .62, .14, .2, 1.45, 1.64, .008)
    # Two peels stood against its side, a brush.
    for x, z, blade in ((1.1, 2.3, .26), (1.28, 2.32, .2)):
        s.pipe('b98654', [(x, FLOOR, z), (x+.03, 1.5, z+.2)], .014, 8, 'ShopPaint')
        s.turned('@board', x+.035, 1.66, z+.22, .018, .38, blade, 0, .006, 'ShopPaint', .13)
    # What is baked and cooling on the shelf over the mouth.
    for k in range(6): s.loaf('@crust', -.75+k*.3, 1.69, 1.67, .24, .12, .16, .15*(k % 3-1), 10)

    # ---- the bench the baker stands at, from its west side
    s.node('in_bench')
    s.b('@butcher', .78, 1.52, .86, .92, -.8, 1.3, .014)
    for z in (-.7, .25, 1.2):
        for x in (.86, 1.44): s.b(green, x-.04, x+.04, FLOOR, .86, z-.04, z+.04, .008)
    s.b(green, .84, 1.46, .74, .86, -.74, 1.24, .006)
    for k in range(3):
        z = -.42+k*.62
        s.b('3f7565', .826, .846, .75, .85, z-.24, z+.24, .006)
        s.pipe('c9a15a', [(.826, .8, z-.05), (.8, .8, z-.045), (.8, .8, z+.045), (.826, .8, z+.05)], .006, 6)
    s.b('@pine', .84, 1.46, .26, .29, -.74, 1.24, .006)
    s.node('goods_bench')
    s.face('dough', (1.1, .923, .3), pi/2, .62, .46, 'ShopPaint', pi/2)            # flour dusted over the boards
    s.loaf('@dough', 1.0, .922, .3, .3, .1, .26, .3, 12)
    for k in range(6): s.loaf('@dough', 1.3+.11*(k % 2), .922, .02+k//2*.15, .1, .055, .1, k, 9)
    s.pipe('b98654', [(.95, .955, .62), (1.25, .955, .7)], .032, 12, 'ShopPaint')
    for a, b in (((.95, .62), (.87, .6)), ((1.25, .7), (1.33, .72))): s.pipe('8a5c37', [(a[0], .955, a[1]), (b[0], .955, b[1])], .014, 8, 'ShopPaint')
    s.lathe('e9eef0', 1.28, .92, -.42, [(.07, 0), (.08, .01), (.15, .09), (.17, .125), (.16, .13), (.14, .09), (.0, .03)], 20, 'ShopGloss')
    s.loaf('f6f1e4', 1.28, .96, -.42, .25, .07, .25, 0, 10)
    s.pipe('a9b5ba', [(1.28, .99, -.42), (1.17, 1.16, -.5)], .008, 6)
    # Scales with a loaf tin on the pan.
    s.b('b23a2a', .93, 1.15, .92, 1.0, -.68, -.44, .018, 'ShopGloss')
    s.lathe('a9b5ba', 1.04, 1.02, -.56, [(.0, 0), (.03, 0), (.12, .015), (.13, .03), (.0, .022)], 18, 'ShopMetal')
    s.pipe('a9b5ba', [(1.04, .99, -.56), (1.04, 1.03, -.56)], .016, 8)
    start = s.mark(); s.disc('ShopPaint', 'f6f1e4', 0, 0, 0, .034, .004, 16); s.move(start, (.93, .958, -.56), -pi/2)
    for k in range(3):
        y, z = .92, .98+k*.11
        s.b('5b6670', 1.3, 1.5, y, y+.075, z-.045, z+.045, .008, 'ShopMetal'); s.loaf('@dough', 1.4, y+.05, z, .18, .05, .075, 0, 9)
    s.b('@towel', .8, .99, .921, .935, .95, 1.2, .004); s.b('@towel', .768, .785, .62, .93, 1.0, 1.16, .003)
    for k, x in enumerate((.98, 1.3)):
        s.b('5b6670', x-.13, x+.17, .29+.0, .33, -.55+k*.7, -.1+k*.7, .006, 'ShopMetal')
        for j in range(6): s.loaf('@bun', x-.05+.13*(j % 2), .325, -.47+k*.7+j//2*.14, .1, .06, .1, j, 8)
    s.sack(1.15, .29, .98, .4, .34, .26, 1.3)

    # ---- the counter: glass over oak, cakes on two shelves, the till at its far end
    s.node('in_counter')
    x0, x1, z0, z1 = -1.9, -1.3, -.65, 1.28
    s.cabinet(x0, x1, FLOOR, .5, z0, z1, 'e', 4, green, '24473f', 0)
    s.b('efe7d3', x0-.02, x1+.02, .5, .535, z0-.02, z1+.02, .012)
    s.b('@marble', x0-.03, x1+.035, 1.14, 1.18, z0-.03, z1+.03, .012, 'ShopGloss')
    for z in (z0+.02, .42, z1-.04):
        for x in (x0+.01, x1-.03): s.b('c9a15a', x, x+.02, .535, 1.14, z, z+.02, 0, 'ShopMetal')
    s.b('dcd2bb', x0+.02, x1-.02, .82, .835, z0+.02, z1-.02, .004)
    s.b('6f4629', x0, x0+.015, .535, 1.14, z0+.02, z1-.02)
    s.node('in_case')
    s.b('d6e8ec', x1-.012, x1-.004, .54, 1.14, z0+.02, z1-.03, 0, 'ShopClear')
    for z in (z0+.008, z1-.016): s.b('d6e8ec', x0+.02, x1-.01, .54, 1.14, z, z+.008, 0, 'ShopClear')
    s.node('goods_counter')
    for i, z in enumerate((-.46, -.17, .12, .41, .7, .99)):
        for j, y in enumerate((.537, .837)):
            x, kind = -1.54, (i*2+j*3) % 6
            s.lathe('f6f1e4', x, y, z, [(.0, 0), (.06, 0), (.13, .012), (.135, .018), (0, .014)], 18, 'ShopGloss')
            if kind == 0:
                s.lathe('@crust', x, y+.014, z, [(.09, 0), (.115, .035), (.105, .04)], 18); s.face('tart', (x, y+.053, z), pi/2, .21, .21, 'ShopGloss', pi/2)
            elif kind == 1:
                s.lathe('@cake', x, y+.014, z, [(.1, 0), (.1, .11)], 20); s.lathe('f7d9cb', x, y+.12, z, [(.1, 0), (.103, .008), (.09, .018), (0, .018)], 20)
                for k in range(8): s.loaf('c9462f', x+.072*cos(k*tau/8), y+.137, z+.072*sin(k*tau/8), .024, .02, .024, 0, 6)
            elif kind == 2:
                for k in range(6): s.loaf('@bun', x-.055+.055*(k % 3), y+.015, z-.045+.09*(k//3), .06, .045, .085, .4*(k % 2), 8)
            elif kind == 3:
                for k in range(5): s.lathe('@crust', x+.06*cos(k*tau/5), y+.014, z+.06*sin(k*tau/5), [(.026, 0), (.036, .04)], 9); s.loaf(('e6a9b8', 'fbeeb8', '8a5c37')[k % 3], x+.06*cos(k*tau/5), y+.052, z+.06*sin(k*tau/5), .08, .035, .08, 0, 8)
            elif kind == 4:
                for k in range(7): s.lathe(('d9a561', '8a5c37')[k % 2], x+(0 if k == 6 else .075*cos(k*tau/6)), y+.014, z+(0 if k == 6 else .075*sin(k*tau/6)), [(.034, 0), (.036, .008), (.03, .016), (0, .018)], 10)
            else:
                for k in range(4): s.pipe('c17f3b', [(x-.07+.045*k, y+.03, z-.07), (x-.055+.045*k, y+.05, z-.03), (x-.05+.045*k, y+.052, z+.03), (x-.065+.045*k, y+.03, z+.07)], .02, 7, 'ShopPaint')
            s.turned('f6f1e4', x1-.05, y+.035, z, .004, .045, .075, 0, 0)
    # The till: a brass drum of keys, a paper roll; a pile of bags, a bell, a cake under glass.
    s.b('6f4629', -1.84, -1.42, 1.18, 1.27, .86, 1.22, .01); s.b('8a5c37', -1.85, -1.835, 1.195, 1.255, .89, 1.19, .004); s.loaf('c9a15a', -1.85, 1.21, 1.04, .03, .03, .04, 0, 8, 'ShopMetal')
    s.b('a47a35', -1.66, -1.44, 1.27, 1.5, .88, 1.2, .014, 'ShopMetal')
    # Its keys on a bank that curves up to the drum, three rows of them.
    bank = [(-1.83, 1.27), (-1.825, 1.31), (-1.8, 1.355), (-1.765, 1.39), (-1.72, 1.415), (-1.66, 1.43)]
    for (xa, ya), (xb, yb) in zip(bank, bank[1:]): s.b('a47a35', xa, -1.64, ya-.005, yb, .89, 1.19, 0, 'ShopMetal')
    for j, (xa, ya) in enumerate(((-1.815, 1.335), (-1.775, 1.382), (-1.725, 1.42))):
        for k in range(6):
            s.pipe('2b2a29', [(xa+.012, ya-.012, .925+k*.046), (xa-.012, ya+.018, .925+k*.046)], .004, 4)
            s.lathe(('f6f1e4', 'f6f1e4', 'b23a2a')[j if k == 5 else 0], xa-.013, ya+.016, .925+k*.046, [(.015, 0), (.015, .006), (0, .008)], 9)
    s.b('c9a15a', -1.6, -1.46, 1.5, 1.6, .93, 1.15, .012, 'ShopMetal'); s.b('f6f1e4', -1.459, -1.454, 1.52, 1.58, .96, 1.12); s.b('2b2a29', -1.455, -1.452, 1.53, 1.57, 1.0, 1.05)
    for k in range(3): s.b('c9a15a', -1.441, -1.434, 1.3+k*.06, 1.33+k*.06, .92, 1.16, .003, 'ShopMetal')
    s.pipe('a9b5ba', [(-1.55, 1.38, 1.2), (-1.55, 1.38, 1.235), (-1.62, 1.44, 1.24)], .007, 6); s.loaf('6f4629', -1.62, 1.43, 1.24, .03, .04, .03)
    for k in range(5): s.b(('d9b8a0', 'c4b596')[k % 2], -1.8, -1.58, 1.18+k*.006, 1.186+k*.006, .55+k*.004, .8+k*.004)
    s.lathe('c9a15a', -1.41, 1.18, .5, [(.04, 0), (.04, .008), (.034, .03), (.012, .042), (.008, .055), (0, .056)], 14, 'ShopMetal')
    for z, kind in ((-.44, 'cake'), (.04, 'bun')):
        s.lathe('efe7d3', -1.58, 1.18, z, [(.07, 0), (.06, .012), (.02, .03), (.02, .1), (.14, .125), (.155, .135), (0, .135)], 20, 'ShopGloss')
        if kind == 'cake':
            s.lathe('@cake', -1.58, 1.315, z, [(.115, 0), (.115, .1)], 20); s.lathe('@icing', -1.58, 1.414, z, [(.115, 0), (.119, .008), (.1, .022), (0, .024)], 20)
        else:
            for k in range(9): s.loaf('@bun', -1.58+(.085*cos(k*tau/6) if k < 6 else .04*cos(k*tau/3)), 1.315+(.045 if k > 5 else 0), z+(.085*sin(k*tau/6) if k < 6 else .04*sin(k*tau/3)), .085, .055, .085, k, 8)

    # ---- bread on the wall behind it
    # (Clear of the oven and of the table for two, so the baker gets behind it from either end.)
    for name in ('in_counter', 'in_case', 'goods_counter'): s.group = s.groups[name]; s.move({}, (0, 0, -.4))
    s.node('in_racks')
    s.shelf(-3.06, -2.72, -.95, 1.35, (.34, .78, 1.2, 1.62, 2.02), '6f4629', '@oak', 'w', .04)
    s.b('6f4629', -3.06, -2.68, 2.02, 2.1, -.99, 1.39, .014)
    s.node('goods_racks')
    for j, y in enumerate((.34, .78, 1.2, 1.62)):
        for k in range(4):
            z = -.66+k*.575
            s.basket(-2.88, y, z, .28, .5, .09)
            if (j+k) % 4 == 0:
                for i in range(5): s.loaf('@crust', -2.86, y+.03, z-.18+i*.09, .09, .36, .08, .05, 8, 'ShopPaint', .8)
            elif (j+k) % 4 == 1:
                for i in range(4): s.loaf('@rye', -2.88, y+.04, z-.17+i*.115, .24, .12, .13, .1*(i % 2), 9)
            elif (j+k) % 4 == 2:
                for i in range(8): s.loaf('@bun', -2.94+.11*(i % 2), y+.04+.05*(i//6), z-.16+.11*(i//2 % 4), .11, .075, .11, i, 8)
            else:
                for i in range(3): s.loaf('@crust', -2.88, y+.04, z-.15+i*.16, .23, .15, .18, i*.4, 10)
            s.b('f6f1e4', -2.725, -2.718, y+.02, y+.075, z-.06, z+.06)
    s.node('w_w_menu')
    s.b('6f4629', -X+.11, -X+.15, 2.12, 2.5, -.8, 1.2, .01)
    s.face('menu', (-X+.153, 2.31, .2), pi/2, 1.9, .34)

    # ---- the working side: jars and tins along the east wall, the mixer, sacks by the oven
    s.node('in_store')
    s.cabinet(2.62, 3.07, FLOOR, .88, -.55, 1.5, 'w', 4, cream, 'a47a35', .16)
    s.b('@oak', 2.58, 3.08, .88, .92, -.58, 1.53, .012)
    for y in (1.42, 1.82): 
        s.b('@oak', 2.8, 3.08, y-.03, y, -.5, 1.45, .008)
        for z in (-.38, .48, 1.33): s.pipe('2b2a29', [(3.07, y-.2, z), (3.0, y-.14, z), (2.86, y-.032, z)], .009, 6)
    s.node('goods_store')
    for k in range(8): s.jar(2.94, 1.42, -.38+k*.245, .065, (.2, .17, .23)[k % 3], ('e3c98e', '8a5c37', 'f6f1e4', 'c17f3b', '5b1f1a')[k % 5], ('a47a35', '8a5c37')[k % 2])
    for k in range(6): s.lathe(('b23a2a', '346a86', 'd79a22', '2f5d50')[k % 4], 2.94, 1.82, -.34+k*.33, [(.08, 0), (.085, .01), (.085, .19), (.07, .2), (.07, .22), (0, .225)], 14, 'ShopGloss')
    for k in range(3): s.lathe(('e9eef0', 'd9b8a0', '8db9cb')[k], 2.86, .92+k*.045, -.08, [(.05, 0), (.15-.02*k, .07), (.16-.02*k, .08), (.13, .07)], 18, 'ShopGloss')
    s.lathe('a9b5ba', 2.88, .92, .72, [(.13, 0), (.135, .01), (.135, .24), (.14, .25), (.125, .25), (.125, .02)], 20, 'ShopMetal')
    for k in range(5): s.pipe(('8a5c37', 'a9b5ba')[k % 2], [(2.88, 1.0, .72), (2.88+.07*cos(k*1.3), 1.34+.04*(k % 3), .72+.07*sin(k*1.3))], .009, 6, 'ShopPaint')
    # An enamel sink let into the worktop, a brass tap over it; an urn for the coffee, its cups by it.
    for a, b, c, d in ((2.66, 2.99, .12, .15), (2.66, 2.99, .47, .5), (2.66, 2.69, .15, .47), (2.96, 2.99, .15, .47)): s.b('f6f1e4', a, b, .9, .945, c, d, .01, 'ShopGloss')
    s.b('b7c6d2', 2.69, 2.96, .921, .924, .15, .47, 0, 'ShopGloss'); s.lathe('3a424a', 2.82, .924, .31, [(.02, 0), (0, .002)], 10, 'ShopMetal')
    s.pipe('c9a15a', [(3.06, 1.16, .31), (3.0, 1.16, .31), (2.96, 1.24, .31), (2.9, 1.27, .31), (2.85, 1.24, .31), (2.84, 1.17, .31)], .012, 8)
    for z in (.24, .38): s.pipe('c9a15a', [(3.06, 1.14, z), (3.0, 1.14, z)], .01, 6); s.lathe('f6f1e4', 2.995, 1.145, z, [(.022, 0), (.022, .014), (0, .018)], 8, 'ShopGloss')
    s.b('@towel', 2.645, 2.66, .74, .95, .2, .36, .004); s.b('@towel', 2.645, 2.7, .945, .952, .2, .36, .002)
    s.lathe('c9a15a', 2.88, .92, 1.14, [(.09, 0), (.1, .01), (.07, .03), (.07, .06), (.105, .08), (.115, .2), (.105, .34), (.11, .345), (.07, .39), (.02, .41), (.02, .43), (0, .44)], 20, 'ShopMetal')
    s.lathe('2f5d50', 2.88, 1.05, 1.14, [(.1165, 0), (.1165, .12)], 20, 'ShopGloss'); s.pipe('a9b5ba', [(2.78, 1.03, 1.14), (2.73, 1.03, 1.14), (2.725, 1.0, 1.14)], .01, 6); s.b('6f4629', 2.735, 2.75, 1.035, 1.07, 1.125, 1.155, .004)
    for k in range(4):
        x, z = 2.72+.11*(k % 2), 1.34+.1*(k//2)
        s.lathe('f6f1e4', x, .92, z, [(.024, 0), (.036, .055), (.031, .055), (.02, .012), (0, .01)], 12, 'ShopGloss'); s.pipe('f6f1e4', [(x-.034, .965, z), (x-.052, .955, z), (x-.03, .935, z)], .005, 5, 'ShopGloss')
    s.b('b23a2a', 2.66, 2.98, .92, 1.1, -.5, -.3, .03, 'ShopGloss')                 # the bread bin
    s.node('in_mixer')
    s.b('dcebe4', 2.35, 2.95, FLOOR, .18, 1.86, 2.5, .03, 'ShopGloss'); s.b('b5d0c4', 2.68, 2.92, .18, 1.16, 2.02, 2.36, .04, 'ShopGloss')
    s.b('b5d0c4', 2.32, 2.94, 1.1, 1.4, 2.0, 2.38, .07, 'ShopGloss'); s.b('a9b5ba', 2.5, 2.7, .46, .52, 2.08, 2.3, .01, 'ShopMetal')
    s.lathe('a9b5ba', 2.5, .5, 2.19, [(.0, 0), (.1, 0), (.2, .09), (.23, .22), (.24, .4), (.25, .41), (.225, .4), (.2, .1)], 24, 'ShopMetal')
    s.pipe('a9b5ba', [(2.5, 1.12, 2.19), (2.5, .95, 2.19), (2.42, .82, 2.19), (2.45, .68, 2.19), (2.55, .7, 2.19)], .018, 8)
    s.loaf('@dough', 2.5, .66, 2.19, .38, .14, .38, 0, 12); s.lathe('b23a2a', 2.305, 1.24, 2.19, [(.03, 0), (.03, .02), (0, .02)], 12)
    s.node('goods_sacks')
    s.sack(1.6, FLOOR, 2.3, yaw=.15); s.sack(2.02, FLOOR, 2.36, yaw=-.12); s.sack(1.78, FLOOR+.0, 1.98, .4, .5, .26, .35)
    # A rack of trays gone cool, on wheels.
    s.node('in_trolley')
    for x in (-2.42, -1.78):
        for z in (2.06, 2.5):
            s.b('a9b5ba', x-.014, x+.014, .14, 1.78, z-.014, z+.014, 0, 'ShopMetal')
            s.lathe('2b2a29', x, FLOOR, z, [(0, 0), (.025, .0), (.03, .03), (.025, .07), (0, .08)], 8)
    for k in range(7): s.b('768390', -2.41, -1.79, .28+k*.23, .295+k*.23, 2.05, 2.51, .004, 'ShopMetal')
    s.node('goods_trolley')
    for k in range(7):
        for i in range(4 if k % 2 else 6):
            if k % 2: s.loaf('@crust', -2.32+i*.15, .296+k*.23, 2.28, .12, .1, .36, .04, 9)
            else: s.loaf('@bun', -2.3+.2*(i % 3), .296+k*.23, 2.17+.2*(i//3), .14, .08, .14, i, 8)

    # ---- by the windows: cakes to be seen from the street, a table for two
    s.node('in_window')
    s.b('@oak', 1.42, 2.95, .6, .64, -2.56, -2.06, .01)
    for x in (1.5, 2.86):
        for z in (-2.5, -2.13): s.b(green, x-.03, x+.03, FLOOR, .6, z-.03, z+.03, .006)
    s.b('@gingham', 1.4, 2.97, .44, .646, -2.07, -2.05); s.b('@gingham', 1.41, 2.96, .641, .647, -2.56, -2.05)
    s.node('goods_window')
    for x, h in ((1.7, .16), (2.2, .26), (2.68, .16)):
        s.lathe('f6f1e4', x, .645, -2.32, [(.07, 0), (.03, .02), (.02, h-.02), (.16, h), (.165, h+.01), (0, h+.01)], 20, 'ShopGloss')
    s.lathe('@cake', 2.2, .915, -2.32, [(.13, 0), (.13, .12)], 22); s.lathe('@icing', 2.2, 1.034, -2.32, [(.13, 0), (.135, .01), (.11, .028), (0, .03)], 22)
    for k in range(9): s.loaf('b23a2a', 2.2+.1*cos(k*tau/9), 1.06, -2.32+.1*sin(k*tau/9), .034, .028, .034, 0, 7)
    for k in range(7): s.loaf('@bun', 1.7+(.085*cos(k*tau/6) if k < 6 else 0), .815+(.04 if k == 6 else 0), -2.32+(.085*sin(k*tau/6) if k < 6 else 0), .1, .065, .1, k, 9)
    s.lathe('@crust', 2.68, .815, -2.32, [(.13, 0), (.15, .04), (.14, .045)], 20); s.face('tart', (2.68, .862, -2.32), pi, .28, .28, 'ShopGloss', pi/2)
    for k in range(3): s.loaf('@crust', 1.56+k*.47, .646, -2.14, .27, .14, .16, .3-.3*k, 10)
    s.node('in_table')
    s.lathe('@oak', -2.2, .7, -2.12, [(0, 0), (.3, 0), (.31, .012), (.31, .028), (.295, .036), (0, .036)], 26)
    s.pipe('2b2a29', [(-2.2, .1, -2.12), (-2.2, .7, -2.12)], .025, 10)
    for k in range(4): s.pipe('2b2a29', [(-2.2, .2, -2.12), (-2.2+.12*cos(k*tau/4+.78), .16, -2.12+.12*sin(k*tau/4+.78)), (-2.2+.24*cos(k*tau/4+.78), FLOOR+.01, -2.12+.24*sin(k*tau/4+.78))], .014, 7)
    s.chair(-2.76, -2.12, pi/2, '6f4629', '@gingham'); s.chair(-1.64, -2.12, -pi/2, '6f4629', '@gingham')
    s.node('goods_table')
    for x, z in ((-2.32, -2.04), (-2.07, -2.22)):
        s.lathe('f6f1e4', x, .737, z, [(0, 0), (.04, 0), (.075, .01), (0, .008)], 16, 'ShopGloss'); s.lathe('b5d0c4', x, .745, z, [(.022, 0), (.035, .055), (.03, .055), (.02, .03), (0, .03)], 14, 'ShopGloss')
    s.plant(-2.2, .737, -2.1, 'f6f1e4', .2, 7)
    # Rugs lie flat and are walked over (goods_ has no collision).
    s.node('goods_rugs')
    s.flat('coir', 0, -2.02, 1.3, .72, edge='2b2a29')
    for k, c in enumerate(('74261c', 'e8dfca', '2f5d50', 'e8dfca', 'd79a22', '74261c')): s.lathe(c, -2.2, FLOOR+k*.0012, -2.02, [(.78-k*.12, 0), (.77-k*.12, .005), (0, .0055)], 32)
    # Half curtains on brass rods, what the baker hangs up.
    s.node('w_w_curtains'); drape(s, 'w', -2.1, -1.2, 1.0, 1.5)
    s.node('w_e_curtains'); drape(s, 'e', -2.1, -.9, 1.0, 1.5)
    s.b('6f4629', X-.14, X-.11, 1.72, 1.8, -.86, -.62, .006)
    for z in (-.8, -.68): s.pipe('c9a15a', [(X-.14, 1.76, z), (X-.2, 1.755, z), (X-.21, 1.785, z)], .006, 6)
    s.b('f6f1e4', X-.2, X-.17, 1.08, 1.5, -.92, -.66, .01); s.b('f6f1e4', X-.195, X-.175, 1.5, 1.68, -.86, -.72, .008); s.b('dcd2bb', X-.208, X-.198, 1.16, 1.3, -.87, -.71, .004)
    s.pipe('f6f1e4', [(X-.185, 1.68, -.86), (X-.2, 1.77, -.8), (X-.185, 1.68, -.72)], .006, 5, 'ShopPaint'); s.loaf('f6f1e4', X-.2, 1.7, -.66, .12, .13, .2, 0, 10)
    s.node('w_n_hung')
    s.b('6f4629', 1.18, 1.62, 1.5, 2.06, Z-.145, Z-.11, .008); s.face('wheat', (1.4, 1.78, Z-.148), pi, .38, .5)
    start = s.mark(); s.disc('ShopPaint', '6f4629', 0, 0, 0, .19, .04, 28); s.disc('ShopPaint', 'f6f1e4', 0, 0, .04, .165, .002, 28); s.face('dial', (0, 0, .045), 0, .23, .23)
    s.move(start, (-1.4, 2.0, Z-.11), pi)
    for k in range(5):
        # Tins and a colander on hooks.
        x = -2.95+k*.27
        s.pipe('2b2a29', [(x, 1.99, Z-.12), (x, 1.98, Z-.17), (x, 1.94, Z-.17)], .006, 6)
        start = s.mark(); s.lathe(('a9b5ba', 'c9a15a')[k % 2], 0, 0, 0, [(0, 0), (.06, .0), (.09+.012*(k % 3), .05), (.1+.012*(k % 3), .055)], 16, 'ShopMetal')
        s.move(start, (x, 1.84, Z-.185), 0, pi/2)
    s.pipe('2b2a29', [(-3.05, 1.99, Z-.125), (-1.78, 1.99, Z-.125)], .009, 6)
    s.write({'floor': [0, 0, -2.9], 'doorway': [0, FLOOR, -Z], 'bench edge': [.78, .92, .3], 'counter': [-1.3, 1.18, -.2], 'oven mouth': [0, .87, 1.6]})


def clinic():
    s = Shop('clinic', 23)
    siding, plaster = s.finish('Siding_clinic', 'e9eef0', .8), s.finish('Inside_clinic', 'f0f4f2')
    slate = s.finish('Roof_clinic', '5f7f86')
    sage, white, deep, steel = '9bbfa4', 'f6f1e4', '3f7565', 'a9b5ba'
    s.ground('lino')
    s.path()
    s.walls(siding, plaster, {'s': [(-2.75, -1.55, .95, 2.1), (1.55, 2.75, .95, 2.1)], 'w': [(-.1, 1.2, 1.25, 2.1)], 'e': [(-1.9, -.5, 1.0, 2.1)],
                              'n': [(-2.2, -1.2, 1.5, 2.1), (1.15, 1.75, 1.2, 2.1)]}, white, '8c8882', 'b6bfc6', ('sagetile', 1.2, white))
    s.doors(deep, deep, steel, '2f5d50')

    # ---- the front: a hipped porch on brackets with the lit cross, the name on a white board, window boxes
    s.node('front_name')
    s.b('c9a15a', 1.24, 1.46, 1.3, 1.62, -Z-.19, -Z-.15, .006, 'ShopMetal'); s.face('form', (1.35, 1.46, -Z-.192), pi, .18, .27)
    s.b(deep, -1.48, -1.24, 1.38, 1.56, -Z-.17, -Z-.15, .006)
    for k, word in enumerate(('OPEN', '8 - 4')): s.words(word, -1.36, 1.485-k*.075, -Z-.172, .045, white, pi, 'ShopPaint', .16, .008)
    s.node('front_boxes')
    for a, b in ((-2.85, -1.45), (1.45, 2.85)):
        s.b(deep, a, b, .62, .84, -Z-.4, -Z-.15, .016); s.b(white, a+.03, b-.03, .8, .85, -Z-.415, -Z-.14, .01)
        for u in (a+.2, b-.2): s.b(deep, u-.03, u+.03, .46, .64, -Z-.34, -Z-.11, .01)
        s.b('5b4632', a+.05, b-.05, .84, .853, -Z-.39, -Z-.165)
        for k in range(8): s.flowers(a+.12+k*(b-a-.24)/7, .845, -Z-.28+.03*(k % 2), .13, .24, 9, 4, ('b596c0', 'f6f1e4', 'e6a9b8'), k+int(a*10))
        for k in range(5):
            # What trails over the front edge.
            u, l = a+.2+k*(b-a-.4)/4, .2+.05*(k*3 % 4)
            s.pipe('4f6e33', [(u, .85, -Z-.36), (u+.01, .87, -Z-.42), (u+.02, .8, -Z-.44), (u+.015, .86-l, -Z-.435)], .004, 4, 'ShopPaint')
            for j in range(5): s.turned(('6d8a3c', '4f6e33')[j % 2], u+.02+.016*(j % 2*2-1), .83-j*l*.19, -Z-.447, .034, .026, .004, .5*(j % 2*2-1))
    s.node('front_canopy')
    s.b(white, -1.5, 1.5, 2.42, 2.5, -Z-1.02, -Z-.1, .014)
    s.b('dcd2bb', -1.45, 1.45, 2.4, 2.425, -Z-.98, -Z-.11)
    def slope(x, y, z):
        t = y/.62+.5
        return (x*(1-.3*t), y, .51-(.51-z)*(1-.62*t)), 1
    s.box(slate, '5f7f86', 0, 2.81, -Z-.58, 3.12, .62, 1.02, 0, 0, slope)
    # The name along its edge, between the cross and the lamp over it.
    s.b(deep, -1.42, 1.42, 2.46, 2.94, -Z-1.14, -Z-1.02, .014); s.b(white, -1.37, 1.37, 2.51, 2.89, -Z-1.152, -Z-1.13, .006)
    s.words('CLINIC', -.2, 2.585, -Z-1.158, .23, deep, pi, 'ShopPaint', .15, .024)
    for x in (-1.36, 1.36):
        s.b(white, x-.045, x+.045, 1.72, 2.42, -Z-.19, -Z-.1, .01)
        s.pipe(white, [(x, 1.78, -Z-.17), (x, 1.98, -Z-.3), (x, 2.22, -Z-.6), (x, 2.42, -Z-.86)], .035, 10, 'ShopPaint')
    # The cross, its own light after dark.
    lit = s.material('ShopGlow', .4, base='ffe9bd'); s.glow[lit] = 'ffdf9f'
    s.b('b23a2a', .9, 1.3, 2.5, 2.9, -Z-1.18, -Z-1.13, .012)
    for a, b, c, d in ((-.14, .14, 2.655, 2.745), (-.045, .045, 2.56, 2.84)): s.b('ffe9bd', 1.1+a, 1.1+b, c, d, -Z-1.195, -Z-1.17, .006, lit)
    s.node('yard_rail')
    # A rail up to the step, a bench under the window to wait on, a boot scraper.
    for z in (-Z-1.35, -Z-.35): s.pipe(steel, [(1.42, 0, z), (1.42, .88, z)], .02, 10)
    s.pipe(steel, [(1.42, .7, -Z-1.5), (1.42, .88, -Z-1.35), (1.42, .88, -Z-.35), (1.42, .88, -Z-.2)], .022, 10)
    for k in range(4): s.b('@oak', -2.85, -1.5, .42, .45, -Z-.78+k*.1, -Z-.69+k*.1, .008)
    for x in (-2.7, -1.65):
        s.pipe('3a424a', [(x, 0, -Z-.8), (x, .4, -Z-.76), (x, .41, -Z-.42), (x, 0, -Z-.38)], .018, 8); s.pipe('3a424a', [(x, .05, -Z-.78), (x, .05, -Z-.4)], .012, 6)

    # ---- roof: hipped, a small vent on the ridge
    s.node('roof_main')
    hip(s, slate, '5f7f86', white)
    s.node('roof_vent')
    s.b(white, -.3, .3, 3.72, 4.14, -.3, .3, .014)
    for k in range(4):
        for d in (-1, 1): s.b('b6bfc6', -.22, .22, 3.84+k*.065, 3.865+k*.065, d*.305-.014, d*.305+.014); s.b('b6bfc6', d*.305-.014, d*.305+.014, 3.84+k*.065, 3.865+k*.065, -.22, .22)
    s.box(slate, '5f7f86', 0, 4.28, 0, .92, .3, .92, 0, 0, lambda x, y, z: ((x*(1-.85*(y/.3+.5)), y, z*(1-.85*(y/.3+.5))), 1))
    s.pipe(steel, [(0, 4.42, 0), (0, 4.8, 0)], .012, 8); s.loaf('c9a15a', 0, 4.78, 0, .08, .07, .08)
    s.ceiling(s.finish('Ceiling_clinic', 'f6f1e4'))
    s.node('ceiling_lamps')
    for x, z in ((.55, .3), (-1.7, .3)):
        s.lathe(steel, x, CEILING-.05, z, [(.25, 0), (.27, .012), (.27, .05)], 28, 'ShopMetal'); s.lathe('fbeeb8', x, CEILING-.052, z, [(0, -.03), (.16, -.02), (.24, .004)], 28, lit)

    # ---- the desk: whoever is on shift sits at its west side, the patient at its end
    s.node('in_desk')
    s.b('@board', .72, 1.42, .71, .75, -.42, 1.02, .012); s.b('6f4629', .74, 1.4, .68, .71, -.4, 1.0)
    for z0, z1 in ((-.38, .0), (.62, .98)): s.cabinet(.84, 1.38, FLOOR, .68, z0, z1, 'w', 1, 'b98654', 'a47a35', .2)
    s.b('a5724a', 1.34, 1.37, .25, .68, 0, .62)
    s.node('goods_desk')
    s.b('2f5d50', .8, 1.18, .751, .756, .08, .56, .002); s.face('form', (.96, .758, .32), -pi/2, .2, .28, 'ShopPaint', pi/2)
    s.face('form', (1.3, .753, .74), -pi/2, .2, .28, 'ShopPaint', pi/2)
    s.pipe('234a63', [(.9, .765, .5), (1.03, .768, .53)], .006, 6, 'ShopGloss')
    for k in range(4): s.b(('b0564a', '346a86', 'd79a22', '3f7565')[k], 1.14, 1.37, .75+k*.03, .778+k*.03, .8+.01*k, .98, .004)
    s.lathe('2b2a29', 1.28, .75, -.2, [(.07, 0), (.075, .015), (.015, .03)], 16); s.pipe('c9a15a', [(1.28, .77, -.2), (1.28, 1.08, -.2), (1.2, 1.16, -.16), (1.1, 1.15, -.1)], .008, 8)
    s.lathe(deep, 1.08, 1.06, -.09, [(.1, 0), (.095, .03), (.045, .09), (0, .1)], 18, 'ShopGloss'); s.bulb(1.08, 1.05, -.09, .028)
    s.b('2b2a29', 1.16, 1.34, .75, .83, .0, .2, .02, 'ShopGloss'); s.pipe('2b2a29', [(1.25, .87, -.01), (1.25, .89, .05), (1.25, .89, .15), (1.25, .87, .21)], .018, 8, 'ShopGloss')
    s.lathe('f6f1e4', .88, .75, -.28, [(.03, 0), (.036, .08), (.03, .08), (.028, .02), (0, .02)], 14, 'ShopGloss')
    for k in range(4): s.pipe(('b23a2a', '234a63', 'd79a22', '2b2a29')[k], [(.88, .78, -.28), (.88+.02*cos(k*1.6), .9, -.28+.02*sin(k*1.6))], .004, 5, 'ShopPaint')
    s.node('in_seats')
    # (A little under the desk's edge, where whoever sits on it has their knees.)
    s.stool(.4, .3, steel, '@teal', .47, False)
    s.chair(1.08, -.86, 0, '8a5c37', '@teal')
    for name in ('in_desk', 'goods_desk', 'in_seats'): s.group = s.groups[name]; s.move({}, (0, 0, .15))
    # A scale to stand on, with its rod, by the door side of the desk.
    s.node('in_scales')
    start = s.mark()
    s.b('e9eef0', 1.68, 2.04, FLOOR, .15, 2.06, 2.5, .016, 'ShopGloss'); s.b('2b2a29', 1.71, 2.01, .15, .156, 2.09, 2.36)
    s.b(white, 1.82, 1.9, .15, 1.45, 2.42, 2.49, .012, 'ShopGloss'); s.b(steel, 1.64, 2.08, 1.4, 1.47, 2.4, 2.47, .008, 'ShopMetal'); s.b('b23a2a', 1.92, 1.97, 1.38, 1.49, 2.385, 2.41, .006)
    s.b(steel, 1.85, 1.87, 1.45, 2.05, 2.45, 2.47, 0, 'ShopMetal'); s.b(steel, 1.84, 1.88, 1.78, 1.8, 2.16, 2.46, .004, 'ShopMetal')
    s.b('234a63', 1.845, 1.875, 1.5, 2.04, 2.44, 2.451)
    for k in range(11): s.b('f6f1e4', 1.847, 1.873 if k % 5 == 0 else 1.862, 1.53+k*.048, 1.535+k*.048, 2.437, 2.441)
    s.move(start, (.26, 0, 0))

    # ---- the couch along the west wall, a curtain on a rail round it
    s.node('in_couch')
    x0, x1, z0, z1 = -3.02, -2.32, -.72, 1.3
    for x in (x0+.06, x1-.06):
        for z in (z0+.1, z1-.1): s.pipe(steel, [(x, FLOOR, z), (x, .56, z)], .02, 10); s.lathe('2b2a29', x, FLOOR, z, [(.03, 0), (.03, .03), (.02, .04)], 10)
        s.pipe(steel, [(x, .2, z0+.1), (x, .2, z1-.1)], .012, 8)
    s.b(steel, x0+.03, x1-.03, .54, .6, z0+.04, z1-.04, .01, 'ShopMetal')
    s.b('@teal', x0, x1, .6, .7, z0, z1, .035)
    s.turned('@teal', (x0+x1)/2, .78, z1-.27, .7, .09, .58, 0, .035, 'ShopPaint', -.35)
    s.b('f0f4f2', x0+.09, x1-.09, .7, .706, z0+.0, z1-.5); s.b('f0f4f2', x0+.09, x1-.09, .5, .705, z0-.008, z0-.002)
    start = s.mark(); s.loaf('f6f1e4', 0, 0, 0, .46, .11, .3, 0, 12); s.move(start, ((x0+x1)/2, .842, z1-.25), 0, -.35)
    s.b('c3dde6', x0+.04, x1-.04, .705, .74, z0+.06, z0+.36, .014); s.b('8db9cb', x0+.04, x1-.04, .74, .765, z0+.08, z0+.34, .012)
    s.b('a9b5ba', -2.2, -1.88, .2, .24, .0, .5, .01, 'ShopMetal')                       # the step up to it
    for z in (.04, .46):
        for x in (-2.17, -1.91): s.pipe(steel, [(x, FLOOR, z), (x, .2, z)], .012, 8)
    # Its curtain is drawn back to the wall, on a rail that the wall holds.
    s.node('w_w_curtain')
    s.pipe(steel, [(-3.08, 2.16, -1.02), (-2.3, 2.16, -1.02), (-2.14, 2.16, -.94), (-2.08, 2.16, -.78), (-2.08, 2.16, 1.3), (-2.14, 2.16, 1.46), (-2.3, 2.16, 1.54), (-3.08, 2.16, 1.54)], .012, 8)
    for z in (-1.02, 1.54): s.lathe(steel, -3.05, 2.13, z, [(.03, 0), (.035, .01), (.035, .05), (.03, .06)], 12, 'ShopMetal'); s.pipe(steel, [(-3.08, 2.4, z), (-2.5, 2.17, z)], .007, 6)
    fold(s, '@curtain', [(-3.06, -1.02), (-2.8, -1.02)], .3, 2.12, 6, .05)
    for k in range(7): s.pipe('c9a15a', [(-3.05+k*.04, 2.16+.02*cos(t*tau/8), -1.02+.02*sin(t*tau/8)) for t in range(9)], .003, 4)
    s.pipe('3f7565', [(-3.07, 1.12, -1.02), (-2.93, 1.08, -1.1), (-2.79, 1.1, -1.02), (-2.93, 1.08, -.94), (-3.07, 1.12, -1.02)], .012, 6, 'ShopPaint')
    s.node('w_w_hung')
    s.b('6f4629', -X+.11, -X+.135, 1.4, 2.05, -2.43, -1.97, .006); s.face('body', (-X+.138, 1.725, -2.2), pi/2, .42, .6)
    s.b('2b2a29', -X+.11, -X+.135, 1.5, 1.9, -.68, -.38, .006); s.b('fffdf6', -X+.134, -X+.138, 1.53, 1.87, -.65, -.41); s.face('form', (-X+.14, 1.7, -.53), pi/2, .16, .24)
    # A lamp on a jointed arm over the couch.
    s.b(steel, -X+.11, -X+.15, 1.62, 1.82, 1.36, 1.46, .008, 'ShopMetal')
    s.pipe(steel, [(-X+.15, 1.74, 1.41), (-X+.22, 1.76, 1.38), (-2.84, 1.98, 1.14), (-2.62, 1.82, .88)], .013, 8); s.lathe('2b2a29', -2.84, 1.955, 1.14, [(.03, 0), (.03, .05), (0, .055)], 12)
    start = s.mark(); s.lathe('e9eef0', 0, 0, 0, [(.15, 0), (.145, .02), (.1, .08), (.04, .12), (0, .125)], 22, 'ShopGloss'); s.lathe('fbeeb8', 0, .012, 0, [(0, .03), (.09, .02), (.143, 0)], 22); s.pipe('2b2a29', [(.15, .03, 0), (.21, .02, 0)], .009, 6)
    s.move(start, (-2.6, 1.7, .86), 0, .2)
    s.b(white, -X+.11, -X+.17, 1.3, 1.5, 1.72, 1.96, .01); s.pipe('2b2a29', [(-X+.17, 1.4, 1.84), (-X+.24, 1.2, 1.8), (-X+.2, 1.0, 1.88), (-X+.17, 1.32, 1.9)], .008, 6, 'ShopPaint')
    start = s.mark(); s.disc('ShopMetal', steel, 0, 0, 0, .09, .03, 22); s.disc('ShopPaint', 'f6f1e4', 0, 0, .03, .078, .002, 22); s.b('b23a2a', -.004, .004, 0, .06, .032, .036)
    s.move(start, (-X+.17, 1.64, 1.84), pi/2)

    # ---- along the back: the sink and its counter, the glazed cabinet with the medicines
    s.node('in_counter')
    s.cabinet(-2.5, .62, FLOOR, .86, 2.1, 2.58, 's', 6, 'dcebe4', steel, .16)
    s.b('f0f4f2', -2.53, .65, .86, .9, 2.06, 2.59, .012, 'ShopGloss'); s.b('f0f4f2', -2.53, .65, .9, 1.0, 2.565, 2.59, .004, 'ShopGloss')
    s.b('768390', -1.98, -1.42, .885, .904, 2.14, 2.5, .01, 'ShopMetal'); s.b('5b6670', -1.94, -1.46, .9, .906, 2.18, 2.46, 0, 'ShopMetal')
    s.pipe(steel, [(-1.7, .9, 2.53), (-1.7, 1.16, 2.53), (-1.7, 1.2, 2.47), (-1.7, 1.18, 2.36), (-1.7, 1.12, 2.35)], .014, 10)
    for x in (-1.82, -1.58): s.lathe(steel, x, .9, 2.52, [(.02, 0), (.02, .05), (.035, .055), (.035, .07), (0, .075)], 10, 'ShopMetal')
    s.node('goods_counter')
    for k in range(4): s.jar(-1.12+k*.17, .9, 2.45, .06, .17+.02*(k % 2), ('f6f1e4', 'e9eef0', 'ead2c8', 'b5d0c4')[k], steel)
    s.b(steel, -.45, -.05, .9, .915, 2.2, 2.48, .005, 'ShopMetal')
    for k in range(5): s.pipe(steel, [(-.41+k*.075, .925, 2.25), (-.41+k*.075, .925, 2.42)], .006, 6)
    s.bottle(-2.15, .9, 2.44, .04, .2, 'c17f3b'); s.bottle(-2.28, .9, 2.47, .035, .16, '346a86'); s.bottle(-1.3, .9, 2.5, .03, .17, 'e9eef0', '3f7565')
    for k in range(3): s.b('f6f1e4', .12, .42, .9+k*.05, .945+k*.05, 2.2, 2.46, .016)
    s.b('@towel', -2.42, -2.26, .9, .96, 2.18, 2.4, .014)
    # A pan under the sink's end for what is thrown away.
    s.lathe('f6f1e4', .9, FLOOR, 2.34, [(.12, 0), (.14, .01), (.14, .36), (.145, .37), (.13, .4), (.0, .43)], 20, 'ShopGloss'); s.pipe('2b2a29', [(.9, .09, 2.19), (.9, .08, 2.12)], .016, 8)
    # Who came and what ailed them: a drawer of cards left open.
    s.node('in_files')
    s.b('5d6b56', 1.1, 1.56, FLOOR, 1.12, 2.16, 2.57, .01, 'ShopGloss')
    for k in range(4):
        y, out = .1+k*.255, .16 if k == 2 else 0
        s.b('84907a', 1.12, 1.54, y, y+.235, 2.14-out, 2.17, .006, 'ShopGloss'); s.b('f6f1e4', 1.27, 1.39, y+.13, y+.18, 2.136-out, 2.14-out); s.pipe(steel, [(1.27, y+.07, 2.14-out), (1.28, y+.065, 2.115-out), (1.38, y+.065, 2.115-out), (1.39, y+.07, 2.14-out)], .006, 6)
        if out:
            for j in range(7): s.b(('f2d8ae', 'ead2c8', 'c8d4b8')[j % 3], 1.14, 1.52, y+.1, y+.25+.012*(j % 2), 2.0+j*.02, 2.004+j*.02)
    s.node('in_cabinet')
    c0, c1, d0, d1 = 2.42, 3.07, .15, 1.55
    s.cabinet(c0, c1-.0, FLOOR, .8, d0, d1, 'w', 3, 'f0f4f2', steel, 0)
    s.b('f0f4f2', c1-.02, c1, .8, 2.0, d0, d1); s.b('f0f4f2', c0+.12, c1, 1.98, 2.04, d0-.02, d1+.02, .012)
    for z in (d0, d1-.03): s.b('f0f4f2', c0+.14, c1, .8, 2.0, z, z+.03, .005)
    for z in (d0+.46, d0+.92): s.b('f0f4f2', c0+.14, c0+.165, .8, 2.0, z-.015, z+.015)
    for y in (1.16, 1.5, 1.8): s.b('dcebe4', c0+.17, c1-.02, y-.015, y, d0+.03, d1-.03)
    s.b('dcebe4', c0+.2, c1-.06, .9, 1.9, d0-.006, d0+.002, .004); s.b('dcebe4', c0+.08, c1-.06, .18, .72, d0-.006, d0+.002, .004)
    s.node('goods_store')
    for k, (z, w, c) in enumerate(((.36, .3, '9bbfa4'), (.7, .26, 'd9b8a0'))): s.b(c, 2.66, 3.0, 2.04, 2.2+.03*k, z-w/2, z+w/2, .008); s.b(c, 2.65, 3.01, 2.2+.03*k, 2.24+.03*k, z-w/2-.01, z+w/2+.01, .008); s.b('f6f1e4', 2.648, 2.652, 2.09, 2.15, z-.05, z+.05)
    s.basket(2.83, 2.04, 1.22, .34, .5, .16)
    for k in range(5): s.pipe(('f6f1e4', 'c3dde6', 'ead2c8')[k % 3], [(2.7+.13*(k % 3), 2.11+.07*(k//3), 1.04), (2.7+.13*(k % 3), 2.11+.07*(k//3), 1.4)], .055, 9, 'ShopPaint')
    s.node('in_panes')
    s.b('d6e8ec', c0+.15, c0+.156, .82, 1.97, d0+.03, d1-.03, 0, 'ShopClear')
    s.node('goods_cabinet')
    for j, y in enumerate((.8, 1.16, 1.5)):
        for k in range(9):
            z = d0+.1+k*.15
            r, h = (.034, .045, .03)[(j+k) % 3], (.15, .2, .24, .17)[(j*2+k) % 4]
            s.bottle(2.72+.1*((k+j) % 2), y, z, r, h, ('7a4320', '2f5d50', 'e9eef0', '346a86', 'c17f3b', 'b5d0c4')[(j*5+k) % 6], ('2b2a29', 'f6f1e4')[k % 2])
    for k in range(5): s.b(('b23a2a', 'f6f1e4', '8db9cb')[k % 3], 2.66, 2.9, 1.8, 1.86+.03*(k % 2), d0+.14+k*.26, d0+.34+k*.26, .006)
    s.node('w_n_hung')
    s.b('6f4629', .0, .5, 1.36, 2.0, Z-.14, Z-.11, .006); s.face('eyechart', (.25, 1.68, Z-.143), pi, .45, .6)
    s.b(white, -.95, -.35, 1.45, 2.02, Z-.27, Z-.11, .012); s.b('b23a2a', -.7, -.6, 1.63, 1.85, Z-.278, Z-.268); s.b('b23a2a', -.76, -.54, 1.69, 1.79, Z-.278, Z-.268)
    s.face('handwash', (-2.52, 1.75, Z-.118), pi, .4, .4)
    start = s.mark(); s.disc('ShopMetal', steel, 0, 0, 0, .18, .04, 28); s.disc('ShopPaint', 'f6f1e4', 0, 0, .04, .16, .002, 28); s.face('dial', (0, 0, .045), 0, .225, .225)
    s.move(start, (.78, 2.0, Z-.11), pi)

    # ---- where people wait, either side of the door
    s.node('in_waiting')
    for z in (-2.2, -1.62, -1.04): s.chair(2.82, z, -pi/2, '8a5c37', '@teal')
    s.b('@oak', 1.62, 2.22, .4, .43, -2.5, -2.12, .01)
    for x in (1.68, 2.16):
        for z in (-2.45, -2.17): s.b('8a5c37', x-.02, x+.02, FLOOR, .4, z-.02, z+.02, .005)
    s.node('goods_waiting')
    for k in range(3): s.turned(('b0564a', '346a86', 'd79a22')[k], 1.82+.03*k, .436+k*.008, -2.32, .2, .007, .27, .3*k-.2)
    s.lathe('8db9cb', 2.1, .43, -2.3, [(.03, 0), (.045, .03), (.04, .1), (.025, .13), (.03, .15), (.024, .15), (.02, .1)], 14, 'ShopGloss')
    for k in range(5): s.pipe('4f6e33', [(2.1, .5, -2.3), (2.1+.05*cos(k*1.25), .74, -2.3+.05*sin(k*1.25))], .004, 5, 'ShopPaint'); s.loaf(('f6f1e4', 'f5d77c')[k % 2], 2.1+.05*cos(k*1.25), .72, -2.3+.05*sin(k*1.25), .055, .035, .055, k, 7)
    s.plant(-2.62, FLOOR, -2.14, 'f0f4f2', .78, 17)
    s.node('in_leaflets')
    s.b('8a5c37', -3.08, -2.9, FLOOR, 1.62, -1.72, -1.12, .01)
    s.face('leaflets', (-2.897, 1.18, -1.42), pi/2, .54, .74); s.b('@oak', -2.902, -2.89, .12, .74, -1.68, -1.16, .006)
    # A wheeled chair kept by the wall.
    s.node('in_wheelchair')
    wheel(s, 2.69, -.28, -pi/2)
    # By the couch: a trolley with what is wanted there, a stand for a drip.
    s.node('in_trolley')
    for x in (-2.19, -1.81):
        for z in (.76, 1.19):
            s.pipe(steel, [(x, .1, z), (x, .9, z)], .011, 8); s.lathe('2b2a29', x, FLOOR, z, [(0, 0), (.022, 0), (.028, .025), (.02, .05), (0, .055)], 8)
    for y in (.3, .8):
        s.b(steel, -2.2, -1.8, y, y+.014, .75, 1.2, .004, 'ShopMetal')
        for a, b, c, d in ((-2.2, -1.8, .75, .758), (-2.2, -1.8, 1.192, 1.2), (-2.2, -2.192, .75, 1.2), (-1.808, -1.8, .75, 1.2)): s.b('cfd8db', a, b, y, y+.04, c, d, 0, 'ShopMetal')
    s.pipe(steel, [(-2.19, .9, 1.19), (-2.19, .95, 1.24), (-1.81, .95, 1.24), (-1.81, .9, 1.19)], .011, 8)
    s.pipe(steel, [(-2.85, .1, 1.68), (-2.85, 1.95, 1.68)], .012, 8); s.pipe(steel, [(-2.97, 1.93, 1.68), (-2.96, 1.96, 1.68), (-2.85, 1.95, 1.68), (-2.74, 1.96, 1.68), (-2.73, 1.93, 1.68)], .007, 6)
    for k in range(5): s.pipe(steel, [(-2.85, .12, 1.68), (-2.85+.19*cos(k*tau/5), .08, 1.68+.19*sin(k*tau/5))], .011, 6)
    s.node('goods_trolley')
    s.b('d6e8ec', -2.8, -2.68, 1.62, 1.86, 1.665, 1.695, .012, 'ShopGloss'); s.b('f6f1e4', -2.775, -2.705, 1.68, 1.77, 1.661, 1.665); s.pipe('e9eef0', [(-2.74, 1.62, 1.68), (-2.74, 1.4, 1.66), (-2.8, 1.15, 1.63), (-2.84, 1.3, 1.66)], .004, 5, 'ShopGloss')
    s.lathe('e9eef0', -2.08, .814, .88, [(.05, 0), (.085, .03), (.09, .035), (.075, .03), (0, .008)], 16, 'ShopGloss')
    s.bottle(-1.9, .814, .84, .032, .16, 'c17f3b'); s.bottle(-1.9, .814, .94, .028, .13, '2f5d50')
    for k in range(4): s.pipe(('f6f1e4', 'ead2c8')[k % 2], [(-2.13+.07*(k % 2), .842+.05*(k//2), 1.04), (-2.13+.07*(k % 2), .842+.05*(k//2), 1.11)], .027, 10, 'ShopPaint')
    for k in range(3): s.b('c3dde6', -2.0, -1.84, .814+k*.016, .828+k*.016, 1.02, 1.16, .005)
    s.b('f6f1e4', -2.16, -1.98, .314, .42, .8, 1.14, .01); s.b('b23a2a', -2.09, -2.05, .419, .422, .91, 1.03); s.b('b23a2a', -2.13, -2.01, .419, .422, .95, .99); s.lathe('8db9cb', -1.9, .314, .98, [(.05, 0), (.06, .12), (.055, .12), (.045, .02), (0, .015)], 14, 'ShopGloss')
    # Listening to hearts, left on the corner of the desk.
    s.node('goods_listen')
    s.pipe('2b2a29', [(.82, .76, .98), (.84, .76, 1.08), (.92, .76, 1.12), (1.0, .762, 1.05), (.97, .764, .95), (1.03, .765, .87)], .007, 6, 'ShopPaint')
    for d in (-1, 1): s.pipe(steel, [(1.03, .766, .87), (1.045+d*.03, .768, .82), (1.045+d*.035, .768, .77), (1.045+d*.015, .768, .735)], .004, 5)
    s.lathe(steel, .82, .752, .96, [(.024, 0), (.024, .008), (.014, .016), (0, .018)], 14, 'ShopMetal')
    s.node('goods_rugs')
    s.flat('rug', 1.93, -1.66, 1.16, 1.5); s.flat('coir', 0, -2.02, 1.3, .72, edge='2b2a29')
    for k in range(24):
        for d in (-1, 1): s.b('e8dfca', 1.37+k*.0482, 1.382+k*.0482, FLOOR, FLOOR+.003, -1.66+d*.75-.03, -1.66+d*.75+.03)
    # Blinds a third of the way down; what is going on, pinned up by the waiting chairs.
    s.node('w_w_blind'); blind(s, 'w', -.1, 1.2, 2.1)
    s.node('w_e_hung'); blind(s, 'e', -1.9, -.5, 2.1)
    s.b('8a5c37', X-.14, X-.11, 1.42, 1.94, -.33, .11, .008); s.face('notices', (X-.143, 1.68, -.11), -pi/2, .4, .47)
    s.write({'floor': [0, 0, -2.9], 'doorway': [0, FLOOR, -Z], 'stool': [.4, .47, .45], 'desk edge': [.72, .75, .45], 'couch': [-2.67, .7, .2], 'patient chair': [1.08, .46, -.71]})


def hip(s, paint, colour, board, eave=.42, rise=1.12):
    from kit import unit, cross
    wide, deep, low = X+eave, Z+eave, WALL-.04
    ridge = wide-deep
    corners = [(-wide, -deep), (wide, -deep), (wide, deep), (-wide, deep)]
    ends = [(-ridge, 0), (ridge, 0), (ridge, 0), (-ridge, 0)]
    for i in range(4):
        a, b, c, d = corners[i], corners[(i+1) % 4], ends[i], ends[(i+1) % 4]
        p = [(a[0], low, a[1]), (b[0], low, b[1]), (c[0], low+rise, c[1]), (d[0], low+rise, d[1])]
        n = cross(tuple(v-u for u, v in zip(p[0], p[2])), tuple(v-u for u, v in zip(p[0], p[1])))
        n = unit(n if n[1] > 0 else tuple(-v for v in n))
        for lift, sign in ((.05, 1), (0, -1)):
            rows = [[((q[0], q[1]+lift, q[2]), tuple(sign*v for v in n), (k, j), 1) for k, q in enumerate(row)] for j, row in enumerate(((p[0], p[1]), (p[2], p[3])))]
            s.grid(paint, colour, rows, sign > 0)
        s.pipe(colour, [(a[0], low+.07, a[1]), ((a[0]+c[0])/2, low+rise/2+.07, (a[1]+c[1])/2), (c[0], low+rise+.07, c[1])], .06, 8, paint)
    s.pipe(colour, [(-ridge-.05, low+rise+.07, 0), (ridge+.05, low+rise+.07, 0)], .07, 10, paint)
    for d in (-1, 1):
        s.b(board, -wide, wide, low-.13, low+.045, d*deep-.02, d*deep+.02, .008); s.b(board, d*wide-.02, d*wide+.02, low-.13, low+.045, -deep, deep, .008)
        # Gutters, and a pipe down at the back corners.
        s.pipe('a9b5ba', [(-wide-.05, low+.0, d*(deep+.06)), (wide+.05, low+.0, d*(deep+.06))], .045, 8, 'ShopPaint')
        s.pipe('a9b5ba', [(d*(wide-.1), low, deep+.06), (d*(X+.06), low-.28, Z+.2), (d*(X+.06), .1, Z+.2)], .035, 8, 'ShopPaint')
    s.b('dcd2bb', -wide+.02, wide-.02, low-.03, low-.01, -deep+.02, deep-.02)


def drape(s, face, a, b, low, high):
    """Two half curtains on a brass rod, inside a window of the w or e wall."""
    d = 1 if face == 'e' else -1
    x, m = d*(X-.185), (a+b)/2
    s.pipe('c9a15a', [(x, high+.012, a-.06), (x, high+.012, b+.06)], .007, 6)
    for z in (a-.06, b+.06): s.loaf('c9a15a', x, high, z, .022, .026, .022, 0, 6, 'ShopMetal')
    for p, q in ((a-.03, m-.02), (m+.02, b+.03)): fold(s, '@gingham', [(x, p), (x, q)], low+.03, high+.02, 5, .016)


def blind(s, face, a, b, top):
    d = 1 if face == 'e' else -1
    x = d*(X-.16)
    s.pipe('efe7d3', [(x, top-.02, a-.03), (x, top-.02, b+.03)], .026, 10, 'ShopPaint'); s.b('efe7d3', x-.002, x+.002, top-.33, top-.02, a-.01, b+.01)
    s.b('dcd2bb', x-.007, x+.007, top-.345, top-.325, a-.01, b+.01, .003); s.pipe('f6f1e4', [(x, top-.34, (a+b)/2), (x, top-.43, (a+b)/2)], .002, 4, 'ShopPaint'); s.loaf('f6f1e4', x, top-.45, (a+b)/2, .018, .024, .018, 0, 6)


def fold(s, cell, line, low, high, n, deep=.035):
    """A curtain in folds along a line on the plan."""
    from kit import unit
    (x0, z0), (x1, z1) = line
    for side in (1, -1):
        rows = []
        long = max(.01, ((x1-x0)**2+(z1-z0)**2)**.5)
        ux, uz = (x1-x0)/long, (z1-z0)/long
        for v in (0, .5, 1):
            y, row = low+(high-low)*v, []
            for k in range(n*6+1):
                t = k/(n*6)
                # (Pinched at the top, fuller at the hem, no two folds alike.)
                size = deep*(1.15-.5*v)*(.8+.2*sin(t*n*2.1+1))
                w = size*sin(t*n*tau)+side*.003
                slope = size*n*tau*cos(t*n*tau)/long
                normal = unit((side*(-uz-slope*ux), 0, side*(ux-slope*uz)))
                row.append(((x0+ux*long*t-uz*w, y, z0+uz*long*t+ux*w), normal, (t*long*2, y*2), .86+.14*sin(t*n*tau)*side))
            rows.append(row)
        s.grid('ShopPaint', cell, rows, side < 0)


def wheel(s, x, z, yaw):
    start = s.mark()
    for d in (-1, 1):
        for r, k in ((.28, .016),): s.pipe('2b2a29', [(d*.27, FLOOR+r+.014+r*sin(t*tau/24), -.05+r*cos(t*tau/24)) for t in range(25)], k, 7, 'ShopPaint')
        s.pipe('a9b5ba', [(d*.3, FLOOR+.294+.24*sin(t*tau/24), -.05+.24*cos(t*tau/24)) for t in range(25)], .006, 5)
        for t in range(8): s.pipe('a9b5ba', [(d*.27, FLOOR+.294, -.05), (d*.27, FLOOR+.294+.27*sin(t*tau/8), -.05+.27*cos(t*tau/8))], .004, 4)
        s.pipe('2b2a29', [(d*.2, FLOOR+.07+.055*sin(t*tau/12), .33+.055*cos(t*tau/12)) for t in range(13)], .014, 6, 'ShopPaint')
        s.pipe('a9b5ba', [(d*.22, .14, .33), (d*.22, .46, .22), (d*.22, .47, -.2), (d*.22, .94, -.26), (d*.22, .96, -.38)], .012, 8)
        s.pipe('a9b5ba', [(d*.22, .47, .2), (d*.22, .68, .2), (d*.22, .68, -.22)], .012, 8); s.b('2b2a29', d*.22-.025, d*.22+.025, .68, .71, -.16, .18, .01)
        s.pipe('a9b5ba', [(d*.17, .46, .22), (d*.15, .14, .36)], .01, 6); s.b('5b6670', d*.1-.06, d*.1+.06, .13, .145, .29, .42, .005)
    s.b('@teal', -.21, .21, .47, .52, -.2, .23, .018); s.turned('@teal', 0, .76, -.235, .4, .4, .035, 0, .015, 'ShopPaint', -.1)
    s.move(start, (x, 0, z), yaw)


SHOPS = {'bakery': bakery, 'clinic': clinic}
if __name__ == '__main__':
    for name in sys.argv[1:] or SHOPS: SHOPS[name]()
