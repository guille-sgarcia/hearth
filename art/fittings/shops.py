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
    for x, z in ((1.05, -.25), (1.05, .85), (-1.45, .2)): s.pendant(x, z, 2.2, green)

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
    # Carry the brickwork up from the oven to the overhead part of the flue.
    throat = 2.2
    s.b('c27a5e', -.93, .93, 1.69, throat, 1.81, 2.59, 0, brick)
    def narrow(x, y, z):
        t = y/(CEILING-throat)+.5
        return (x*(1-.55*t), y, .39-(.39-z)*(1-.3*t)), 1
    # (It goes with the roof, or it hides the room from behind; the slab under it closes the oven then, the flue's mouth in it.)
    s.b('93503d', -.34, .34, 1.69, 1.702, 2.02, 2.46, .004); s.b('191a1b', -.27, .27, 1.7, 1.706, 2.08, 2.4)
    s.node('roof_breast')
    s.box(brick, 'c27a5e', 0, (CEILING+throat)/2, 2.2, 1.86, CEILING-throat, .78, 0, 0, narrow)
    s.group = s.groups['in_oven']
    # An iron door folded back flat against the brick, a thermometer, a log store under the hearth.
    s.turned('3a424a', -.77, 1.07, 1.585, .32, .38, .022, .08, .01, 'ShopMetal')
    s.pipe('a9b5ba', [(-.86, 1.0, 1.58), (-.86, 1.0, 1.545), (-.86, 1.14, 1.545), (-.86, 1.14, 1.58)], .009, 8)
    start = s.mark(); s.disc('ShopMetal', gold, 0, 0, 0, .075, .02, 20); s.disc('ShopPaint', 'f6f1e4', 0, 0, .02, .062, .003, 20); s.b('b23a2a', -.004, .004, 0, .05, .022, .026)
    s.move(start, (.68, 1.2, 1.62), pi)
    s.b('3b2416', -.55, .55, .2, .64, 1.61, 1.64)
    for j in range(3):
        for k in range(7-j):
            if (j, k) == (2, 3): continue
            x, y, r, z = -.45+k*.15+j*.075, .27+j*.13, .058+.004*((k*5+j*3) % 4), 1.545+.008*((k*3+j) % 4)
            s.pipe(('6f4629', '8a5c37', '54341f')[(j+k) % 3], [(x, y, z), (x, y, 1.66)], r, 9, 'ShopPaint')
            start = s.mark()
            s.lathe('3b2416', 0, 0, 0, [(r, 0), (r*.88, .002)], 9); s.lathe(('e0b56d', 'cf9a4d')[k % 2], 0, .002, 0, [(r*.88, 0), (r*.5, .001)], 9); s.lathe('b98654', 0, .003, 0, [(r*.5, 0), (0, .001)], 9)
            s.move(start, (x, y, z), 0, -pi/2)
    s.b('dcd2bb', -.62, .62, .64, .71, 1.56, 1.64, .008); s.b('dcd2bb', -.62, .62, .14, .2, 1.53, 1.64, .008)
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
        t = y/.32+.5
        return (x*(1-.2*t), y, .51-(.51-z)*(1-.62*t)), 1
    s.box(slate, '5f7f86', 0, 2.66, -Z-.58, 3.12, .32, 1.02, 0, 0, slope)
    for x in (-1.36, 1.36):
        s.b(white, x-.045, x+.045, 1.72, 2.42, -Z-.19, -Z-.1, .01)
        s.pipe(white, [(x, 1.78, -Z-.17), (x, 1.98, -Z-.3), (x, 2.22, -Z-.6), (x, 2.42, -Z-.86)], .035, 10, 'ShopPaint')
    # The name and the cross stand on the eave: the canopy is put away while it hides who is under it. Both are lit after dark.
    lit = eave_board(s, 'CLINIC', .29, 1.3, deep, white, .26)
    s.b('b23a2a', -1.12, -.68, 2.94, 3.38, -Z-.545, -Z-.505, .012)
    for a, b, c, d in ((-.155, .155, 3.112, 3.208), (-.048, .048, 3.005, 3.315)): s.b('ffe9bd', -.9+a, -.9+b, c, d, -Z-.56, -Z-.54, .006, lit)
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


SPINES = ('93301f', '2f5d50', '234a63', 'd79a22', '6b4a78', 'e0b56d', '7a4320', '47596a', 'dcd2bb', '5b1f1a', '3f7565', '346a86')


def books(s, x, y, z0, z1, high, out=1, deep=.17, full=1.):
    """A row of books along z, their backs to `out`: no two as thick or as tall, one leaning where the row ends."""
    z = z0
    while z < z0+(z1-z0)*full-.05:
        w, h = s.rng.uniform(.022, .05), high*s.rng.uniform(.7, .97)
        c = s.rng.choice(SPINES)
        d = deep*s.rng.uniform(.8, 1)
        s.b(c, x, x+out*d, y, y+h, z, z+w-.002)
        if w > .034: s.b('e0b56d' if c != 'e0b56d' else '74261c', x+out*d, x+out*(d+.0015), y+h*.72, y+h*.8, z+.003, z+w-.005)
        z += w
    if full < 1: s.turned(s.rng.choice(SPINES), x+out*deep*.45, y+high*.37, z+high*.14, deep*.85, high*.78, .03, 0, 0, 'ShopPaint', -.3)


def reading_room():
    """The lane's school and its library: a class of four before a board that wheels, books to borrow behind it."""
    s = Shop('reading-room', 31)
    brick, plaster = s.finish('Stone_reading-room', 'd8c49c'), s.finish('Inside_reading-room', 'd3ddd2')
    slate = s.finish('Roof_reading-room', '3e4c66')
    navy, white, brass, stone = '1b3245', 'f6f1e4', 'c9a15a', 'dcd2bb'
    s.ground('oak', .5, '8c8882')
    s.path()
    s.walls(brick, plaster, {'s': [(-2.75, -1.45, .8, 2.24), (1.45, 2.75, .8, 2.24)], 'w': [(-2.15, -1.05, 1.05, 2.15)],
                             'e': [(-1.9, -.7, 1.05, 2.15), (.75, 1.95, 1.05, 2.15)], 'n': [(-1.95, -1.05, 1.5, 2.15), (1.5, 2.5, 1.5, 2.15)]}, white, 'b2aea7', '6f4629', ('oak', .95, '6f4629'))
    s.doors(navy, '234a63', brass, '234a63')

    # ---- the front: stone at the corners and over the windows, a gabled hood on posts with a book in it, the name on the eave
    s.node('front_stone')
    for side in (-1, 1):
        for k in range(9):
            w = .34 if k % 2 else .22
            s.b(stone, side*3.33, side*(3.33-w), .3+k*.262, .3+k*.262+.235, -Z-.168, -Z-.1, .01)
        x = side*2.1
        for k in range(7):
            u = (k-3)*.215
            s.turned(stone, x+u, 2.42, -Z-.15, .2, .17, .07, 0, .008)
        s.b(white, x-.05, x+.05, 2.34, 2.55, -Z-.21, -Z-.1, .01)
    lit = eave_board(s, 'READING ROOM', .25, 1.62, navy, white)
    s.node('front_canopy')
    from math import atan2, hypot
    for side in (-1, 1):
        start = s.mark(); s.box(slate, '3e4c66', 0, 0, 0, hypot(1.42, .42)+.03, .06, 1.06, 0, side*-atan2(.42, 1.42)); s.move(start, (side*.71, 2.66, -Z-.6))
        start = s.mark(); s.box('ShopPaint', white, 0, 0, 0, hypot(1.42, .42)+.03, .1, .04, .008, side*-atan2(.42, 1.42)); s.move(start, (side*.71, 2.62, -Z-1.13))
        s.b(white, side*1.3-.05, side*1.3+.05, .05, 2.4, -Z-1.08, -Z-.98, .012); s.b(white, side*1.3-.08, side*1.3+.08, .0, .2, -Z-1.11, -Z-.95, .012); s.b(white, side*1.3-.075, side*1.3+.075, 2.3, 2.4, -Z-1.105, -Z-.955, .01)
        s.b(white, side*1.3-.04, side*1.3+.04, 2.38, 2.46, -Z-1.05, -Z-.1, .01)
    s.b(white, -1.36, 1.36, 2.38, 2.47, -Z-1.1, -Z-1.0, .012)
    for k in range(6): s.b('efe7d3', -1.1*(1-k/6), 1.1*(1-k/6), 2.47+k*.058, 2.47+(k+1)*.058, -Z-1.09, -Z-1.06)
    for side in (-1, 1):
        # An open book in the gable.
        start = s.mark(); s.b(navy, 0, side*.24, 0, .2, 0, .02, .004); s.b(white, side*.008, side*.225, .015, .19, -.012, 0, .004)
        for k in range(4): s.b('95a1ab', side*.04, side*(.19-.03*(k == 3)), .05+k*.032, .056+k*.032, -.014, -.012)
        s.move(start, (0, 2.53, -Z-1.115), side*.22)
    # ---- out front: books to take and to leave in a box on a post, a bench, squares chalked on the flags
    s.node('yard_books')
    s.b('8a5c37', -2.36, -2.28, 0, .98, -Z-.94, -Z-.86, .008)
    s.b(navy, -2.6, -2.04, .98, 1.4, -Z-1.08, -Z-.74, .01); s.b('191a1b', -2.56, -2.08, 1.02, 1.36, -Z-1.085, -Z-1.06)
    for side in (-1, 1): s.turned('b0564a', -2.32+side*.17, 1.46, -Z-.91, .38, .03, .46, 0, .008)
    start = s.mark(); books(s, 0, 0, 0, .46, .25, 1, .05); s.move(start, (-2.55, 1.03, -Z-1.045), pi/2)
    s.b(white, -2.58, -2.06, 1.34, 1.38, -Z-1.092, -Z-1.08); s.b(white, -2.335, -2.305, 1.0, 1.36, -Z-1.092, -Z-1.08)
    s.node('yard_bench')
    for k in range(4): s.b('@oak', 1.55, 2.9, .42, .45, -Z-.78+k*.1, -Z-.69+k*.1, .008)
    for k in range(2): s.b('@oak', 1.55, 2.9, .58+k*.13, .68+k*.13, -Z-.36, -Z-.33, .008)
    for x in (1.7, 2.75): s.pipe('3a424a', [(x, 0, -Z-.8), (x, .41, -Z-.76), (x, .41, -Z-.4), (x, .84, -Z-.31)], .018, 8); s.pipe('3a424a', [(x, 0, -Z-.3), (x, .41, -Z-.4)], .016, 6)
    s.node('path_chalk')
    for j, (n, two) in enumerate((('1', 0), ('2', 0), ('34', 1), ('5', 0), ('67', 1), ('8', 0))):
        z = -Z-1.3-j*.42
        for i, ch in enumerate(n):
            x = (i-.5)*-.44 if two else 0
            for a, b, c, d in ((-.2, .2, -.19, -.175), (-.2, .2, .175, .19), (-.2, -.185, -.19, .19), (.185, .2, -.19, .19)): s.b('f6f1e4' if j % 2 else 'f5dbe0', x+a, x+b, .022, .0245, z+c, z+d)
            start = s.mark(); s.words(ch, 0, -.07, 0, .14, 'f6f1e4', 0, 'ShopPaint', .13, .004); s.move(start, (x, .0235, z), pi, -pi/2)

    # ---- roof: hipped slate, a bell in a turret on the ridge
    s.node('roof_main')
    hip(s, slate, '3e4c66', white)
    s.node('roof_bell')
    s.b(white, -.42, .42, 3.66, 4.0, -.42, .42, .014); s.b(stone, -.47, .47, 3.98, 4.05, -.47, .47, .012)
    for x in (-.34, .34):
        for z in (-.34, .34): s.b(white, x-.05, x+.05, 4.04, 4.74, z-.05, z+.05, .01)
    s.b(white, -.47, .47, 4.72, 4.82, -.47, .47, .012)
    s.box(slate, '3e4c66', 0, 5.1, 0, 1.16, .56, 1.16, 0, 0, lambda x, y, z: ((x*(1-.92*(y/.56+.5)), y, z*(1-.92*(y/.56+.5))), 1))
    s.lathe(brass, 0, 4.24, 0, [(.2, 0), (.205, .015), (.17, .06), (.13, .14), (.12, .24), (.08, .3), (0, .31)], 20, 'ShopMetal'); s.loaf('3a424a', 0, 4.2, 0, .07, .07, .07, 0, 8, 'ShopMetal')
    s.pipe('3a424a', [(-.34, 4.58, 0), (.34, 4.58, 0)], .022, 8); s.pipe('3a424a', [(0, 5.34, 0), (0, 5.72, 0)], .012, 8); s.loaf(brass, 0, 5.68, 0, .08, .07, .08)
    s.node('roof_flue')
    s.pipe('3a424a', [(.55, 1.5, 2.3), (.55, 3.9, 2.3)], .07, 12); s.lathe('262c32', .55, 3.9, 2.3, [(.1, 0), (.1, .04), (.15, .07), (0, .17)], 14, 'ShopMetal')
    s.ceiling(s.finish('Ceiling_reading-room', 'f6f1e4'))
    s.node('ceiling_lamps')
    for x, z in ((1.75, -.725), (1.75, 1.275), (-1.95, .5)):
        s.pipe('3a424a', [(x, 2.43, z), (x, CEILING, z)], .01, 6); s.lathe(brass, x, 2.42, z, [(.07, 0), (.05, .05), (0, .06)], 14, 'ShopMetal')
        s.lathe('ffe9bd', x, 2.2, z, [(0, 0), (.09, .03), (.14, .1), (.125, .18), (.065, .225)], 18, lit)

    # ---- the class: a lectern, a board on wheels behind whoever teaches, four at two long desks
    s.node('in_lectern')
    s.b('6f4629', .53, .81, FLOOR, .14, .08, .52, .012); s.b('@walnut', .56, .78, .14, .98, .14, .46, .01); s.b('8a5c37', .775, .79, .24, .88, .18, .42, .006)
    start = s.mark(); s.b('6f4629', -.28, .28, -.018, .018, -.2, .2, .01); s.b('6f4629', -.28, .28, .018, .045, .17, .2, .006)
    s.b('f6f1e4', -.2, -.005, .019, .036, -.13, .15, .004); s.b('f6f1e4', .005, .2, .019, .036, -.13, .15, .004); s.face('form', (-.1, .038, .01), 0, .18, .26, 'ShopPaint', pi/2); s.face('form', (.1, .038, .01), 0, .18, .26, 'ShopPaint', pi/2)
    s.move(start, (.67, 1.04, .3), -pi/2, .28)
    s.node('goods_lectern')
    s.lathe(brass, .67, 1.12, .55, [(.035, 0), (.036, .006), (.028, .03), (.014, .045), (0, .046)], 14, 'ShopMetal'); s.pipe('6f4629', [(.67, 1.16, .55), (.67, 1.23, .55)], .011, 8, 'ShopPaint')
    s.node('in_board')
    for z in (-.33, 1.07):
        s.b('8a5c37', -1.03, -.97, .14, 1.98, z-.03, z+.03, .008); s.b('8a5c37', -1.12, -.88, .1, .15, z-.03, z+.03, .01)
        for x in (-1.09, -.91): s.lathe('2b2a29', x, FLOOR, z, [(0, 0), (.02, 0), (.026, .02), (.02, .04), (0, .045)], 10)
    s.b('8a5c37', -1.02, -.98, .2, .25, -.3, 1.04, .006)
    s.b('8a5c37', -1.03, -.97, .9, .96, -.3, 1.04, .008); s.b('8a5c37', -1.03, -.97, 1.86, 1.92, -.3, 1.04, .008); s.b('2c3f4f', -1.012, -.988, .94, 1.88, -.3, 1.04)
    s.b('a5724a', -.975, -.9, .89, .91, -.24, .98, .004)
    s.face('blackboard', (-.986, 1.41, .37), pi/2, 1.34, .9); s.face('lanemap', (-1.014, 1.41, .37), -pi/2, 1.1, .88)
    for k in range(4): s.pipe(('f6f1e4', 'f5d77c', 'e6a9b8', '8db9cb')[k], [(-.93, .917, -.1+k*.09), (-.93, .917, -.04+k*.09)], .006, 6, 'ShopPaint')
    s.b('6f4629', -.965, -.915, .91, .945, .7, .84, .006); s.b('47596a', -.965, -.915, .905, .915, .7, .84)
    for z0 in (-1.29, .71):
        s.node('in_desks' if z0 < 0 else 'in_desks_b')
        z1 = z0+1.13
        # Iron ends that hold the desk and the bench behind it, a shelf for what is not wanted, a slope to write on.
        for z in (z0+.08, z1-.08):
            s.pipe('2f5d50', [(1.52, FLOOR, z), (1.56, .36, z), (1.5, .62, z)], .018, 8, 'ShopPaint'); s.pipe('2f5d50', [(1.84, FLOOR, z), (1.74, .36, z), (1.8, .62, z)], .018, 8, 'ShopPaint')
            s.pipe('2f5d50', [(1.5, FLOOR+.015, z), (2.16, FLOOR+.015, z)], .016, 6, 'ShopPaint'); s.pipe('2f5d50', [(2.05, FLOOR, z), (2.05, .37, z)], .02, 8, 'ShopPaint'); s.pipe('2f5d50', [(1.95, .36, z), (2.14, .36, z), (2.18, .76, z)], .014, 6, 'ShopPaint')
        s.b('@oak', 1.5, 1.8, .47, .49, z0+.05, z1-.05, .004); s.b('@oak', 1.46, 1.475, .48, .64, z0+.04, z1-.04, .004)
        s.turned('@oak', 1.655, .655, (z0+z1)/2, .41, .026, z1-z0, 0, .008); s.b('8a5c37', 1.45, 1.52, .655, .682, z0, z1, .006)
        s.b('@oak', 1.9, 2.17, .372, .4, z0, z1, .01); s.b('@oak', 2.165, 2.19, .58, .76, z0, z1, .01)
        s.node('goods_desks' if z0 < 0 else 'goods_desks_b')
        for k, z in enumerate((z0+.205, z0+.925)):
            s.lathe('f6f1e4', 1.485, .682, z+.15, [(.024, 0), (.026, .004), (.02, .01), (.012, .008), (0, .006)], 12, 'ShopGloss'); s.lathe('1b3245', 1.485, .688, z+.15, [(.012, 0), (0, .001)], 8, 'ShopGloss')
            if (k+(z0 > 0)) % 2:
                # A slate in its frame, a pencil to it.
                s.turned('8a5c37', 1.665, .676, z, .22, .014, .3, .1, .004); s.turned('3a424a', 1.665, .684, z, .18, .002, .26, .1)
                start = s.mark(); s.words('ABC', 0, -.03, 0, .06, white, 0, 'ShopPaint', .12, .002); s.move(start, (1.665, .686, z), pi/2+.1, -pi/2)
            else:
                s.face('form', (1.665, .67, z), pi/2, .2, .28, 'ShopPaint', -pi/2); s.turned('f6f1e4', 1.665, .669, z, .29, .002, .21, 0)
                s.face('form', (1.665, .672, z), pi/2, .2, .28, 'ShopPaint', pi/2)
            s.pipe(('b23a2a', 'd79a22', '346a86')[k], [(1.56, .684, z-.19), (1.72, .684, z-.16)], .005, 6, 'ShopPaint')
            for j in range(2+k): s.turned(SPINES[(j*5+k*3+(z0 > 0)) % 12], 1.64, .5+j*.032, z+.05, .2, .028, .15, .15*(j-1))

    for name in ('in_desks', 'in_desks_b', 'goods_desks', 'goods_desks_b'): s.group = s.groups[name]; s.move({}, (-.06, 0, 0))

    # ---- along the west wall, the books; a ladder to the top of them
    s.node('in_shelves')
    for z0, z1 in ((-.28, .68), (.68, 1.64), (1.64, 2.56)):
        s.b('8a5c37', -3.06, -2.74, FLOOR, 2.14, z0, z0+.03, .004); s.b('8a5c37', -3.06, -2.74, FLOOR, 2.14, z1-.03, z1, .004)
        for y in (.16, .54, .9, 1.26, 1.62): s.b('@oak', -3.06, -2.75, y-.024, y, z0+.03, z1-.03, .004)
    s.b('6f4629', -3.07, -2.72, 2.12, 2.2, -.32, 2.58, .014); s.b('6f4629', -3.07, -2.745, FLOOR, .136, -.3, 2.56, .006); s.b('54341f', -3.06, -3.05, .1, 2.12, -.27, 2.55)
    for k, word in enumerate(('SEA', 'LAND', 'LIVES')): s.b(brass, -2.742, -2.732, 2.025, 2.105, .01+k*.96, .39+k*.96, .004, 'ShopMetal'); s.words(word, -2.731, 2.045, .2+k*.96, .045, navy, pi/2, 'ShopPaint', .17, .004)
    s.node('goods_books')
    for i, z0 in enumerate((-.25, .71, 1.67)):
        for j, y in enumerate((.16, .54, .9, 1.26, 1.62)): books(s, -3.03, y, z0+.01, z0+(.89 if i < 2 else .85), (.33, .31, .31, .31, .34)[j], 1, .2, 1 if (i*2+j) % 4 else .66)
    for k in range(3): s.b(('b0564a', '3f7565', 'd79a22')[k], -3.0, -2.8, 2.2+k*.035, 2.233+k*.035, .0+.01*k, .28)
    s.b('c4b596', -3.02, -2.78, 2.2, 2.38, 1.55, 1.95, .01); s.b('b0a184', -3.03, -2.77, 2.38, 2.42, 1.54, 1.96, .008); s.b(white, -2.782, -2.776, 2.25, 2.32, 1.68, 1.82)
    s.node('in_ladder')
    for z in (.9, 1.24): s.pipe('b98654', [(-2.62, FLOOR, z), (-2.72, 2.1, z)], .018, 8, 'ShopPaint')
    for k in range(6): s.b('@pine', -2.69+.016*(3-k), -2.62+.016*(3-k), .3+k*.3, .325+k*.3, .9, 1.24, .004)

    # ---- where books are lent: the drawers of cards, the stamp, what has come back, the world
    s.node('in_catalogue')
    s.b('@walnut', -2.4, -.6, .14, .92, 2.14, 2.57, .008); s.b('3b2416', -2.36, -.64, FLOOR, .14, 2.19, 2.55); s.b('6f4629', -2.43, -.57, .92, .96, 2.1, 2.58, .012)
    for j in range(4):
        for k in range(8):
            x, y = -2.38+k*.2225, .17+j*.185
            out = .12 if (j, k) == (3, 5) else 0
            s.b('a5724a', x+.006, x+.212, y, y+.172, 2.125-out, 2.15, .005); s.b(white, x+.06, x+.16, y+.09, y+.13, 2.121-out, 2.126-out)
            s.loaf(brass, x+.11, y+.035, 2.122-out, .026, .022, .03, 0, 6, 'ShopMetal')
            if out:
                for i in range(6): s.b(('f2d8ae', white)[i % 2], x+.02, x+.2, y+.12, y+.19+.01*(i % 2), 2.03+i*.016, 2.034+i*.016)
    s.node('goods_catalogue')
    for k in range(5): s.turned(SPINES[(k*5) % 12], -2.16+.01*(k % 2), .977+k*.034, 2.34, .24, .032, .17, .12*((k*3) % 3-1))
    for k in range(3): s.turned(SPINES[(k*5+2) % 12], -1.84, .977+k*.036, 2.38, .22, .034, .16, -.1*k)
    s.b('2f5d50', -1.56, -1.14, .96, .966, 2.16, 2.46, .002); s.face('form', (-1.4, .968, 2.3), pi, .18, .25, 'ShopPaint', pi/2)
    s.b('6f4629', -1.22, -1.14, .966, 1.0, 2.24, 2.32, .006); s.lathe('b23a2a', -1.18, 1.0, 2.28, [(.014, 0), (.012, .03), (.022, .05), (.016, .075), (0, .08)], 12)
    s.lathe('2f5d50', -1.02, .96, 2.44, [(.07, 0), (.075, .012), (.02, .03)], 16, 'ShopMetal'); s.pipe(brass, [(-1.02, .98, 2.44), (-1.02, 1.26, 2.44)], .01, 8); s.lathe('3f7565', -1.02, 1.22, 2.44, [(.12, 0), (.115, .03), (.05, .1), (0, .11)], 18, 'ShopGloss'); s.bulb(-1.02, 1.2, 2.44, .03)
    # The globe, its seas and its land.
    s.lathe('6f4629', -.76, .96, 2.36, [(.1, 0), (.105, .015), (.03, .035), (.018, .09), (0, .09)], 18); s.pipe(brass, [(-.76+.172*cos(t), 1.22+.172*sin(t), 2.36) for t in [-pi/2+k*pi/12 for k in range(13)]], .007, 6)
    s.lathe('5690ab', -.76, 1.07, 2.36, [(.15*sin(k*pi/10), .15-.15*cos(k*pi/10)) for k in range(11)], 22, 'ShopGloss')
    for k, (lat, lon, r) in enumerate(((.5, -1.7, .075), (-.2, -1.3, .055), (.3, -.4, .07), (.7, .6, .06), (-.3, .4, .05), (.4, 1.9, .08), (-.4, 2.6, .05), (.1, -2.6, .05))):
        start = s.mark(); s.loaf(('8fa64b', 'e3c98e', '6d8a3c')[k % 3], 0, 0, 0, r*1.5, .006, r*1.2, k, 9); s.move(start, (0, 0, 0), 0, 0)
        for group in s.group.values():
            for i in range(start.get('ShopPaint', 0) if group is s.group.get('ShopPaint') else len(group[0]), len(group[0])):
                (px, py, pz), n, uv = group[0][i]
                R = .15+py
                a, b = lon+px/.15/max(.3, cos(lat)), lat+pz/.15
                n = (cos(b)*cos(a), sin(b), cos(b)*sin(a))
                group[0][i] = (-.76+R*n[0], 1.22+R*n[1], 2.36+R*n[2]), n, uv

    # ---- a stove for the winter, its scuttle
    s.node('in_stove')
    for a in range(3): s.pipe('262c32', [(.55+.17*cos(a*tau/3+.5), FLOOR, 2.3+.17*sin(a*tau/3+.5)), (.55+.14*cos(a*tau/3+.5), .2, 2.3+.14*sin(a*tau/3+.5))], .02, 6)
    s.lathe('3a424a', .55, .18, 2.3, [(0, 0), (.17, 0), (.2, .03), (.2, .1), (.17, .13), (.18, .5), (.21, .54), (.21, .58), (.14, .64), (.07, .67), (.07, 1.32)], 20, 'ShopMetal')
    s.b('262c32', .46, .64, .38, .62, 2.095, 2.14, .01, 'ShopMetal'); fire = s.material('ShopGlowFire', .9, base='ff7a2e'); s.glow[fire] = 'ff6a1e'
    for k in range(4): s.b('ff7a2e', .48+k*.04, .5+k*.04, .42, .56, 2.088, 2.097, 0, fire)
    s.b('768390', .2, .9, FLOOR, FLOOR+.008, 1.99, 2.57, .003, 'ShopMetal')
    s.lathe('262c32', .17, FLOOR, 2.42, [(.08, 0), (.09, .01), (.12, .24), (.125, .25), (.1, .2), (0, .18)], 14, 'ShopMetal')
    for k in range(5): s.pipe('8a5c37', [(.13+.02*k, .2, 2.38+.03*(k % 3)), (.12+.03*k, .42, 2.36+.05*(k % 3))], .022, 7, 'ShopPaint')

    for name in ('in_lectern', 'goods_lectern'): s.group = s.groups[name]; s.move({}, (-.08, 0, 0))
    for name in ('in_stove', 'roof_flue'): s.group = s.groups[name]; s.move({}, (-.2, 0, 0))

    # ---- by the window, two chairs to read in; by the door, hooks and holes for what the pupils bring
    s.node('in_corner')
    for x, z, yaw in ((-2.68, -1.98, .9), (-1.72, -1.98, -.9)):
        start = s.mark()
        s.b('b0564a', -.27, .27, .2, .4, -.24, .28, .04); s.b('b0564a', -.25, .25, .38, .47, -.2, .28, .035); s.turned('b0564a', 0, .66, -.27, .54, .62, .13, 0, .045, 'ShopPaint', -.14)
        for d in (-1, 1):
            s.b('93301f', d*.27-.045, d*.27+.045, .2, .62, -.26, .26, .035)
            for q in (-.2, .22): s.b('6f4629', d*.25-.02, d*.25+.02, FLOOR, .21, q-.02, q+.02, .005)
        s.b('e8b93c', -.15, .15, .47, .58, -.2, -.08, .045)
        s.move(start, (x, 0, z), yaw)
    s.lathe('@oak', -2.2, .5, -1.55, [(0, 0), (.24, 0), (.25, .012), (.25, .025), (.24, .034), (0, .034)], 22); s.pipe('6f4629', [(-2.2, FLOOR, -1.55), (-2.2, .5, -1.55)], .022, 8, 'ShopPaint'); s.lathe('6f4629', -2.2, FLOOR, -1.55, [(.16, 0), (.15, .02), (.03, .05)], 16)
    s.node('goods_corner')
    for k in range(2): s.turned(SPINES[k*4+1], -2.28, .549+k*.03, -1.5, .2, .028, .14, .3*k)
    s.lathe('f6f1e4', -2.1, .534, -1.62, [(0, 0), (.02, 0), (.035, .05), (.03, .05), (.02, .02), (0, .02)], 12, 'ShopGloss')
    s.plant(-2.2, FLOOR, -2.32, 'c27a5e', .7, 14)
    s.node('in_cubbies')
    s.b('@pine', 1.42, 3.0, .46, .5, -2.57, -2.28, .008)
    for k in range(6): s.b('b98654', 1.43+k*.308, 1.455+k*.308, FLOOR, .46, -2.56, -2.29, .004)
    s.b('b98654', 1.43, 2.99, FLOOR, .1, -2.56, -2.29)
    s.node('goods_cubbies')
    for k, c in enumerate(('b23a2a', '346a86', 'd79a22', '3f7565', '6b4a78')):
        x = 1.6+k*.308
        if k % 2: s.b(c, x-.1, x+.1, .1, .34, -2.5, -2.32, .03); s.b('f6f1e4', x-.03, x+.03, .2, .24, -2.318, -2.314)
        else:
            for d in (-.06, .06): s.loaf(('2b2a29', '6f4629')[k//2 % 2], x+d, .1, -2.4, .085, .1, .22, 0, 8)
    s.b('b23a2a', 1.56, 1.8, .5, .74, -2.5, -2.36, .035); s.pipe('74261c', [(1.62, .74, -2.43), (1.64, .8, -2.43), (1.72, .8, -2.43), (1.74, .74, -2.43)], .008, 6, 'ShopPaint'); s.b('e8b93c', 1.66, 1.7, .6, .65, -2.362, -2.354)
    s.lathe('e07a5a', 2.3, .5, -2.43, [(.0, 0), (.06, .01), (.085, .06), (.06, .13), (0, .15)], 14); s.b('@towel', 2.62, 2.86, .5, .56, -2.54, -2.34, .012)
    # ---- on the walls: the lane drawn as a map, the letters, the hour, coats
    s.node('w_e_hung')
    s.b('6f4629', X-.135, X-.11, 1.12, 2.12, -.5, .56, .006); s.face('lanemap', (X-.138, 1.62, .03), -pi/2, .98, .92)
    for k, ch in enumerate('ABCDEFGHIJKLMNOP'):
        z = -2.28+k*.3
        s.b((white, 'f5dbe0', 'dcebe4', 'fbeeb8')[k % 4], X-.118, X-.112, 2.3, 2.5, z-.1, z+.1); s.words(ch, X-.12, 2.335, z, .13, ('b23a2a', '234a63', '2f5d50')[k % 3], -pi/2, 'ShopPaint', .15, .004)
    for a, b, c in ((2.13, 2.42, 'notices'),): s.b('8a5c37', X-.13, X-.11, 1.3, 1.62, a, b, .006); s.face(c, (X-.133, 1.46, (a+b)/2), -pi/2, .25, .28)
    s.b('6f4629', X-.14, X-.11, 1.42, 1.5, -2.5, -2.05, .006)
    for k in range(3): s.pipe(brass, [(X-.14, 1.46, -2.42+k*.14), (X-.2, 1.45, -2.42+k*.14), (X-.21, 1.48, -2.42+k*.14)], .006, 6)
    s.b('346a86', X-.24, X-.16, .98, 1.4, -2.48, -2.34, .03); s.b('b0564a', X-.24, X-.16, 1.06, 1.4, -2.2, -2.08, .03)
    s.node('w_w_hung')
    start = s.mark(); s.disc('ShopPaint', '6f4629', 0, 0, 0, .21, .05, 28); s.disc('ShopPaint', white, 0, 0, .05, .18, .002, 28); s.face('dial', (0, 0, .055), 0, .25, .25); s.move(start, (-X+.11, 1.9, -.66), pi/2)
    s.node('w_w_blind'); blind(s, 'w', -2.15, -1.05, 2.15)
    s.node('w_e_blind'); blind(s, 'e', -1.9, -.7, 2.15); blind(s, 'e', .75, 1.95, 2.15)
    s.node('goods_rugs')
    s.flat('coir', 0, -2.02, 1.3, .72, edge='2b2a29'); s.flat('rug', -1.95, .55, 1.16, 1.7, 0)
    s.write({'floor': [0, 0, -2.9], 'doorway': [0, FLOOR, -Z], 'lectern': [.42, 1.04, .3], 'cards': [-1.5, .96, 2.1], 'bench': [1.98, .4, -1.085], 'desk': [1.6, .67, -1.085]})


def veg(s, kind, x, y, z, w, d, seed=0):
    """A crate's worth of one thing, heaped."""
    n, m = max(2, round(w/.11)), max(2, round(d/.11))
    for i in range(n):
        for j in range(m):
            px, pz, k = x-w/2+w*(i+.5)/n, z-d/2+d*(j+.5)/m, (i*3+j*5+seed) % 7
            up = y+.016*(k % 3)
            if kind == 'tomato': s.loaf(('c9462f', 'd3482f', 'b23a2a')[k % 3], px, up, pz, .095, .08, .095, k, 7, 'ShopGloss'); s.turned('4f6e33', px, up+.082, pz, .035, .004, .035, k)
            elif kind == 'potato': s.loaf(('b98654', 'a5724a', 'cf9a4d')[k % 3], px, up, pz, .12, .07, .085, k, 7)
            elif kind == 'onion': s.lathe(('c17f3b', 'cf9a4d', 'a85c45')[k % 3], px, up, pz, [(.02, 0), (.046, .034), (.03, .066), (.007, .082), (0, .1)], 8)
            elif kind == 'apple': s.loaf(('8fa64b', 'c9462f', 'e8b93c')[k % 3], px, up, pz, .088, .08, .088, k, 7, 'ShopGloss'); s.pipe('54341f', [(px, up+.075, pz), (px+.008, up+.1, pz)], .004, 4, 'ShopPaint')


def greens(s, kind, x, y, z, k=0, yaw=0):
    start = s.mark()
    if kind == 'cabbage':
        s.loaf('8fa64b', 0, .01, 0, .19, .17, .19, k, 10)
        for a in range(6):
            q = s.mark(); s.loaf(('6d8a3c', '758a62')[a % 2], 0, 0, 0, .17, .022, .15, 0, 7); s.move(q, (.075*cos(a*tau/6), .07, .075*sin(a*tau/6)), -a*tau/6+pi/2, -1.0)
    elif kind == 'carrot':
        for a in range(5):
            u = (a-2)*.036
            s.pipe('e07a5a' if a % 2 else 'ff7a2e', [(u, .02+.012*(a % 2), .0), (u*.9, .02+.012*(a % 2), .1)], .019, 7, 'ShopPaint'); s.pipe('e07a5a', [(u*.9, .02+.012*(a % 2), .1), (u*.8, .016, .2)], .011, 6, 'ShopPaint')
            for b in (-1, 0, 1): s.pipe(('4f6e33', '6d8a3c')[b % 2], [(u, .024, .0), (u+b*.02, .05, -.09), (u+b*.045, .035, -.17)], .005, 4, 'ShopPaint')
    elif kind == 'leek':
        for a in range(4):
            u = (a-1.5)*.04
            s.pipe('f6f1e4', [(u, .022, .2), (u, .022, .02)], .018, 7, 'ShopPaint')
            for b in (-1, 0, 1): s.turned(('4f6e33', '8fa64b')[(a+b) % 2], u+b*.014, .025+.008*abs(b), -.12, .026, .005, .3, b*.16)
    s.move(start, (x, y, z), yaw)


def pot(s, x, y, z, r, h, colour, soup, lid=False, m='ShopMetal'):
    s.lathe(colour, x, y, z, [(0, 0), (r*.96, 0), (r, .012), (r, h-.01), (r*1.05, h), (r*.97, h), (r*.95, h*.84)], 24, m)
    for d in (-1, 1): s.pipe('3a424a', [(x+d*r, y+h*.72, z-.05), (x+d*(r+.05), y+h*.74, z-.045), (x+d*(r+.05), y+h*.74, z+.045), (x+d*r, y+h*.72, z+.05)], .01, 6)
    if lid: s.lathe(colour, x, y+h, z, [(r*1.03, 0), (r*.9, .02), (r*.3, .045), (0, .05)], 24, m); s.loaf('2b2a29', x, y+h+.045, z, .06, .04, .06, 0, 8); return
    s.lathe(soup, x, y+h*.83, z, [(r*.96, 0), (0, .004)], 24, 'ShopGloss')
    for k in range(9):
        a, q = k*2.4, r*(.25+.6*((k*5) % 7)/7)
        s.loaf(('e07a5a', '8fa64b', 'f5d77c', '4f6e33')[k % 4], x+q*cos(a), y+h*.83, z+q*sin(a), .045, .014, .035, a, 6)


def ellison_stall():
    """Where the lane buys its broth: pots on a range, a counter to the street side, what goes in the pots for sale."""
    s = Shop('ellison-stall', 47)
    siding, plaster = s.finish('Siding_ellison-stall', 'f4ead4', .8), s.finish('Inside_ellison-stall', 'f3e3bd')
    tile = s.finish('Roof_ellison-stall', 'c4533a')
    red, cream, teal, brass, iron = '8d3b35', 'f6f1e4', '3f7565', 'c9a15a', '3a424a'
    s.ground('chequer')
    s.path()
    s.walls(siding, plaster, {'s': [(-2.8, -1.4, .9, 2.02), (1.4, 2.8, .9, 2.02)], 'w': [(-2.2, -1.1, 1.05, 2.1)], 'e': [(-2.2, -.95, 1.05, 2.1)],
                              'n': [(.5, 1.5, 1.4, 2.1)]}, cream, '93503d', red, ('whitetile', 1.25, red))
    s.doors(red, '93301f', brass, '74261c')

    # ---- the front: an awning from end to end, shutters, crates and a barrow under it, a bowl that steams over the walk
    s.node('front_shutters')
    for x in (-2.8, 2.8, -1.4, 1.4):
        side = 1 if x in (2.8, -1.4) else -1
        a, b = sorted((x+side*.1, x+side*(.3 if abs(x) > 2 else .18)))
        s.b(teal, a, b, .86, 2.1, -Z-.165, -Z-.12, .008)
        for k in range(9): s.turned('5b8f7e', (a+b)/2, .97+k*.13, -Z-.168, b-a-.05, .09, .012, 0, 0, 'ShopPaint', .3)
    for a, b in ((-2.9, -1.3), (1.3, 2.9)):
        s.b('@oak', a, b, .8, .845, -Z-.44, -Z-.14, .01)
        for u in (a+.15, b-.15): s.b(red, u-.025, u+.025, .58, .8, -Z-.19, -Z-.11, .008); s.pipe(red, [(u, .6, -Z-.17), (u, .79, -Z-.4)], .016, 6, 'ShopPaint')
    for k in range(5): s.jar(1.5+k*.17, .845, -Z-.3, .05, .15+.02*(k % 2), ('8fa64b', 'c9462f', 'e8b93c', '5b1f1a')[k % 4], brass)
    s.basket(2.58, .845, -Z-.29, .3, .22, .09)
    for k in range(7): s.loaf(('f2d8ae', 'd9a561')[k % 3 == 0], 2.49+.06*(k % 4), .87+.03*(k//4), -Z-.33+.07*(k//4), .05, .062, .05, k, 7)
    for x, kind in ((-2.62, 'cabbage'), (-2.4, 'cabbage'), (-2.1, 'carrot'), (-1.84, 'carrot'), (-1.55, 'leek')): greens(s, kind, x, .846, -Z-.3, int(x*10), .1)
    lit = eave_board(s, 'ELLISON', .3, 1.42, red, cream, .22)
    # A bowl of it beside the name.
    start = s.mark(); s.lathe(cream, 0, 0, 0, [(.06, 0), (.07, .02), (.15, .09), (.175, .16), (.16, .16), (.0, .14)], 18, 'ShopGloss'); s.lathe(teal, 0, .1, 0, [(.158, 0), (.168, .03)], 18, 'ShopGloss'); s.move(start, (-1.05, 3.0, -Z-.58))
    for k in (-1, 0, 1): s.pipe('ffe9bd', [(-1.05+k*.07, 3.19, -Z-.52), (-1.08+k*.07, 3.23, -Z-.52), (-1.03+k*.07, 3.28, -Z-.52), (-1.06+k*.07, 3.34, -Z-.52)], .009, 6, lit)
    s.node('front_awning')
    n, a, b, run, drop = 18, -3.16, 3.16, .98, .36
    from math import atan2, hypot
    for k in range(n):
        u0, u1 = a+(b-a)*k/n, a+(b-a)*(k+1)/n
        c, mid = ('b23a2a', 'f6f1e4')[k % 2], (u0+u1)/2
        start = s.mark(); s.b(c, -(u1-u0)/2, (u1-u0)/2, -.008, .008, -hypot(run, drop)/2, hypot(run, drop)/2)
        s.move(start, (mid, 2.3, -Z-.12-run/2), 0, -atan2(drop, run))
        s.b(c, u0, u1, 1.97, 2.125, -Z-.12-run-.008, -Z-.12-run+.008); s.disc('ShopPaint', c, mid, 1.97, -Z-.12-run-.008, (u1-u0)/2, .016, 12)
    s.pipe(iron, [(a, 2.12, -Z-.1-run), (b, 2.12, -Z-.1-run)], .014, 6)
    for u in (a+.05, -1.2, 1.2, b-.05): s.pipe(iron, [(u, 1.8, -Z-.14), (u, 2.1, -Z-.12-run), (u, 2.44, -Z-.14)], .012, 6)
    s.node('yard_barrow')
    start = s.mark()
    for d in (-1, 1):
        s.pipe('8a5c37', [(-.5, .46, d*.24), (.3, .46, d*.24), (.95, .6, d*.24)], .022, 8, 'ShopPaint')
        s.pipe(red, [(-.18+.24*cos(t*tau/20), .262+.24*sin(t*tau/20), d*.33) for t in range(21)], .02, 7, 'ShopPaint'); s.lathe(iron, -.18, .25, d*.33-.03, [(.03, 0), (.03, .06)], 8)
        for t in range(8): s.pipe('93301f', [(-.18, .25, d*.33), (-.18+.24*cos(t*tau/8), .25+.24*sin(t*tau/8), d*.33)], .01, 5, 'ShopPaint')
        s.b('8a5c37', .25, .29, 0, .46, d*.22-.02, d*.22+.02, .004)
    s.pipe(iron, [(-.18, .25, -.36), (-.18, .25, .36)], .012, 6)
    s.b('@pine', -.52, .42, .47, .5, -.27, .27, .006)
    for d in (-1, 1): s.b('@pine', -.52, .42, .5, .63, d*.26-.01, d*.26+.01, .004); s.b('@pine', -.05+d*.46, -.03+d*.46, .5, .63, -.27, .27, .004)
    s.b('b98654', -.06, -.04, .5, .62, -.25, .25)
    s.b('a5724a', -.49, .39, .5, .56, -.25, .25); veg(s, 'apple', -.28, .55, 0, .38, .46, 1); veg(s, 'potato', .18, .55, 0, .38, .46, 3)
    s.move(start, (-2.25, 0, -Z-.9), .12)
    s.node('yard_barrel')
    s.lathe('@dark', 1.72, 0, -Z-.72, [(.19, 0), (.22, .02), (.255, .3), (.225, .58), (.2, .58), (.19, .5)], 18)
    for y in (.1, .44): s.lathe('a47a35', 1.72, y, -Z-.72, [(.238, 0), (.252, .006), (.252, .035), (.24, .04)], 18, 'ShopMetal')
    s.lathe('b98654', 1.72, .5, -Z-.72, [(.2, 0), (0, .01)], 14); veg(s, 'onion', 1.72, .51, -Z-.72, .27, .27)
    s.crate(2.42, 0, -Z-.68, .62, .24, .4, -.1); s.b('a5724a', 2.14, 2.7, .02, .17, -Z-.84, -Z-.52); veg(s, 'tomato', 2.42, .17, -Z-.68, .54, .32, 2)

    # ---- roof: round red tiles over a hip, the flue of the range with its cowl
    s.node('roof_main')
    hip(s, tile, 'c4533a', cream)
    s.node('roof_flue')
    s.b('b2aea7', -1.75, -1.05, 2.9, 3.62, 1.8, 2.3, .014); s.b(cream, -1.8, -1.0, 3.6, 3.68, 1.75, 2.35, .012)
    for x in (-1.58, -1.22): s.pipe(iron, [(x, 3.66, 2.05), (x, 4.2, 2.05)], .085, 14); s.lathe('262c32', x, 4.22, 2.05, [(.12, 0), (.16, .03), (.1, .1), (0, .14)], 16, 'ShopMetal')
    # The hood over the pots: from the room seen from above it would be all there is.
    s.node('roof_hood')
    def narrow(x, y, z):
        t = y/.30+.5
        return (x*(1-.45*t), y, .36-(.36-z)*(1-.4*t)), 1
    s.box('ShopMetal', 'b98654', -1.4, 2.41, 2.22, 1.96, .30, .72, 0, 0, narrow); s.b('a5724a', -2.4, -.4, 2.2, 2.27, 1.85, 2.59, .01, 'ShopMetal')
    s.ceiling(s.finish('Ceiling_ellison-stall', 'f6f1e4'))
    s.node('ceiling_beams')
    for z in (-1.3, 1.2): s.b('@dark', -X+.11, X-.11, CEILING-.12, CEILING, z-.06, z+.06, .01)
    for x, z in ((-2.05, -.45), (-.95, -.45), (1.4, .6), (2.1, -1.65)): s.pendant(x, z, 2.2, '8d3b35', .17)

    # ---- the counter, its keeper behind it and the street before
    s.node('in_counter')
    x0, x1, z0, z1 = -2.6, -.46, -.78, -.2
    s.b(teal, x0, x1, .13, .9, z0+.04, z1-.02, .01); s.b('2b2a29', x0+.05, x1-.05, FLOOR, .13, z0+.1, z1-.06)
    for k in range(5):
        a = x0+.05+k*.412
        s.b('5b8f7e', a, a+.385, .2, .84, z0+.022, z0+.045, .008); s.b(teal, a+.05, a+.335, .26, .78, z0+.012, z0+.03, .006)
    s.b('@butcher', x0-.03, x1+.03, .9, .95, z0-.03, z1+.02, .014)
    for k in range(3):
        a = x0+.12+k*.68
        s.b('a5724a', a, a+.6, .68, .85, z1-.025, z1-.005, .006); s.pipe(brass, [(a+.25, .76, z1-.005), (a+.26, .76, z1+.02), (a+.34, .76, z1+.02), (a+.35, .76, z1-.005)], .006, 6)
        s.b('191a1b', a, a+.6, .2, .64, z1-.024, z1-.012); s.b('@pine', a, a+.6, .4, .42, z1-.2, z1-.01)
    s.node('goods_counter')
    # A pot to serve from, sunk in the wood; bowls, a ladle; buns under a cover; the scales, a jar, the purse.
    pot(s, -1.5, .95, -.46, .19, .2, 'c17f3b', 'cf9a4d')
    s.pipe('a9b5ba', [(-1.42, 1.1, -.42), (-1.36, 1.26, -.36), (-1.28, 1.36, -.32), (-1.25, 1.33, -.3)], .008, 6)
    for k in range(6): s.lathe(('f6f1e4', 'dcebe4')[k % 2], -1.12, .95+k*.03, -.42, [(.035, 0), (.04, .008), (.08, .045), (.075, .046), (0, .02)], 16, 'ShopGloss')
    for k in range(4): s.lathe(('f6f1e4', '8ab3a3')[k % 2], -.9, .95+k*.03, -.5, [(.035, 0), (.04, .008), (.08, .045), (.075, .046), (0, .02)], 16, 'ShopGloss')
    s.b('6f4629', -2.2, -1.82, .95, .97, -.66, -.34, .006)
    for k in range(8): s.loaf('@bun', -2.13+.085*(k % 4), .97, -.58+.15*(k//4), .09, .06, .1, k, 8)
    for k in range(3): s.loaf('@bun', -2.09+.085*k, 1.02, -.51, .09, .055, .1, k, 8)
    s.b('b23a2a', -2.55, -2.31, .95, 1.03, -.62, -.38, .018, 'ShopGloss'); s.lathe('a9b5ba', -2.43, 1.05, -.5, [(0, 0), (.03, 0), (.13, .015), (.14, .03), (0, .022)], 18, 'ShopMetal')
    start = s.mark(); s.disc('ShopPaint', cream, 0, 0, 0, .034, .004, 16); s.move(start, (-2.43, .99, -.62), pi); veg(s, 'tomato', -2.43, 1.075, -.5, .15, .15)
    s.b('6f4629', -.76, -.52, .95, 1.03, -.44, -.26, .008); s.b('8a5c37', -.77, -.51, 1.03, 1.045, -.44, -.43); s.turned('8a5c37', -.64, 1.1, -.45, .25, .15, .018, 0, .006, 'ShopPaint', -.2)
    for k in range(7): s.lathe((brass, 'a9b5ba')[k % 2], -.72+.05*(k % 4), 1.03, -.39+.06*(k//4), [(.016, 0), (.016, .008+.004*(k % 3)), (0, .009+.004*(k % 3))], 9, 'ShopMetal')
    s.lathe(brass, -.6, .95, -.66, [(.04, 0), (.04, .008), (.034, .03), (.012, .042), (.008, .055), (0, .056)], 14, 'ShopMetal')
    s.jar(-.84, .95, -.68, .06, .2, 'c9462f', brass); s.jar(-1.0, .95, -.7, .05, .16, '8fa64b', brass)

    # ---- the range: iron and brass, four pots, a fire in it
    s.node('in_range')
    s.b('262c32', -2.34, -.46, .14, .86, 1.98, 2.58, .014, 'ShopMetal'); s.b('191a1b', -2.28, -.52, FLOOR, .14, 2.06, 2.55)
    s.b('3a424a', -2.37, -.43, .86, .91, 1.95, 2.585, .012, 'ShopMetal'); s.pipe(brass, [(-2.3, .8, 1.97), (-2.3, .8, 1.92), (-.5, .8, 1.92), (-.5, .8, 1.97)], .013, 8)
    for a, b in ((-2.28, -1.68), (-1.12, -.52)):
        s.b(iron, a, b, .24, .72, 1.955, 1.985, .012, 'ShopMetal'); s.pipe(brass, [(a+.12, .64, 1.955), (a+.13, .64, 1.915), (b-.13, .64, 1.915), (b-.12, .64, 1.955)], .01, 8)
        for u in (a+.03, b-.03): s.b(brass, u-.02, u+.02, .32, .36, 1.945, 1.96, .004, 'ShopMetal'); s.b(brass, u-.02, u+.02, .58, .62, 1.945, 1.96, .004, 'ShopMetal')
    fire = s.material('ShopGlowFire', .9, base='ff7a2e'); s.glow[fire] = 'ff6a1e'
    s.b(iron, -1.62, -1.18, .24, .72, 1.955, 1.985, .012, 'ShopMetal'); s.b('191a1b', -1.56, -1.24, .34, .6, 1.945, 1.957)
    for k in range(7): s.b('ff7a2e', -1.55+k*.046, -1.522+k*.046, .36, .44+.05*((k*3) % 4), 1.938, 1.947, 0, fire)
    for k in range(6): s.pipe(iron, [(-1.55+k*.06, .34, 1.935), (-1.55+k*.06, .6, 1.935)], .006, 5)
    s.b('@whitetile', -2.34, -.46, .91, 1.05, 2.572, 2.588)
    for x in (-2.05, -1.62, -1.18, -.75): s.lathe('191a1b', x, .91, 2.26, [(.17, 0), (.165, .008), (0, .008)], 20, 'ShopMetal')
    s.node('goods_range')
    pot(s, -2.02, .918, 2.26, .2, .34, 'a9b5ba', 'cf9a4d'); pot(s, -1.5, .918, 2.27, .22, .4, 'b98654', 'a5724a'); pot(s, -1.02, .918, 2.28, .17, .24, 'b23a2a', 'c9462f', False, 'ShopGloss'); pot(s, -.66, .918, 2.24, .13, .15, 'a9b5ba', 'cf9a4d', True)
    s.pipe('b98654', [(-2.0, 1.18, 2.24), (-1.9, 1.5, 2.1)], .011, 7, 'ShopPaint'); s.pipe('a9b5ba', [(-1.44, 1.2, 2.24), (-1.34, 1.52, 2.16)], .009, 6)
    s.b('@towel', -.98, -.72, .5, .815, 1.895, 1.907, .003)

    # What it burns, in a box in the corner.
    s.node('in_logs')
    s.b('@pine', -3.06, -2.48, FLOOR, .4, 1.88, 1.91, .004); s.b('@pine', -3.06, -2.48, FLOOR, .4, 2.53, 2.56, .004)
    for x in (-3.06, -2.51): s.b('@pine', x, x+.03, FLOOR, .4, 1.9, 2.54, .004)
    for j in range(4):
        for k in range(4-j % 2):
            x, y, r = -2.97+k*.135+(j % 2)*.065, .14+j*.105, .058+.005*((k*3+j) % 3)
            s.pipe(('6f4629', '8a5c37', '54341f')[(j+k) % 3], [(x, y, 1.93), (x, y, 2.5)], r, 8, 'ShopPaint')
            for z, way in ((1.93, pi), (2.5, 0)):
                start = s.mark(); s.lathe(('e0b56d', 'cf9a4d')[k % 2], 0, 0, 0, [(r, 0), (0, .002)], 8); s.move(start, (x, y, z), 0, pi/2 if z > 2 else -pi/2)

    # ---- the bench where what goes in the pots is cut, the menu over it
    s.node('in_bench')
    s.cabinet(-3.07, -2.62, FLOOR, .88, .22, 1.7, 'e', 3, cream, brass, .16); s.b('@butcher', -3.08, -2.58, .88, .93, .2, 1.72, .012)
    s.b('@oak', -3.08, -2.84, 1.33, 1.36, .22, 1.7, .006)
    for z in (.34, .96, 1.58): s.pipe(iron, [(-3.07, 1.18, z), (-3.0, 1.24, z), (-2.88, 1.33, z)], .009, 6)
    s.node('goods_bench')
    s.turned('b98654', -2.82, .942, .72, .34, .024, .5, .05, .006); greens(s, 'carrot', -2.86, .955, .58, 1, pi/2); greens(s, 'leek', -2.8, .955, .86, 2, pi/2)
    for k in range(9): s.lathe('ff7a2e', -2.72+.02*(k % 3), .955+.004*(k % 2), .66+.03*(k//3), [(.014, 0), (.013, .008), (0, .009)], 8)
    s.b('a9b5ba', -2.78, -2.74, .956, .96, .98, 1.16, 0, 'ShopMetal'); s.b('2b2a29', -2.775, -2.745, .955, .975, 1.16, 1.27, .005)
    for k in range(3): s.lathe(('f6f1e4', 'd9b8a0', '8db9cb')[k], -2.84, .93+k*.045, 1.48, [(.05, 0), (.15-.02*k, .07), (.16-.02*k, .08), (.13, .07)], 18, 'ShopGloss')
    for k in range(7): s.jar(-2.96, 1.36, .32+k*.2, .05, (.14, .17, .12)[k % 3], ('93301f', 'd79a22', '6d8a3c', '3b2416', 'e3c98e')[k % 5], ('8a5c37', brass)[k % 2])
    s.node('w_w_menu')
    s.b('6f4629', -X+.11, -X+.14, 1.6, 2.44, .48, 1.42, .008); s.face('broth', (-X+.143, 2.02, .95), pi/2, .86, .76)
    # What hangs to dry: strings of onions and garlic, bunches of herbs, and the ladles.
    s.node('w_w_hung')
    s.pipe('6f4629', [(-X+.2, 2.3, 1.56), (-X+.2, 2.3, 2.5)], .012, 6, 'ShopPaint')
    for z in (1.58, 2.48): s.pipe(iron, [(-X+.11, 2.3, z), (-X+.2, 2.3, z)], .008, 5)
    for i, z in enumerate((1.68, 1.9, 2.12, 2.34)):
        if i % 2:
            for k in range(7): s.turned(('758a62', '4f6e33', '8fa64b')[k % 3], -X+.2+.03*cos(k*2.4), 2.1, z+.03*sin(k*2.4), .016, .3, .016, k, 0, 'ShopPaint', .2*((k % 3)-1))
            s.b('b98654', -X+.17, -X+.23, 2.2, 2.215, z-.03, z+.03)
        else:
            s.pipe('b98654', [(-X+.2, 2.3, z), (-X+.2, 1.72, z)], .006, 5, 'ShopPaint')
            for k in range(8): s.loaf(('c17f3b', 'cf9a4d') [k % 2] if i == 0 else ('f6f1e4', 'e8dfca')[k % 2], -X+.2+.035*cos(k*2.4), 1.72+k*.065, z+.035*sin(k*2.4), .075, .07, .075, k, 7)

    # ---- for sale: a stand of crates in steps, preserves along the east wall, sacks
    s.node('in_stand')
    rows = ((.27, .58), (.6, .76), (.93, .58))
    for z, y in rows:
        s.b('8a5c37', .97, 1.83, y-.03, y, z-.16, z+.16, .006)
        for x in (1.0, 1.8): s.b('6f4629', x-.02, x+.02, FLOOR, y-.03, z-.03, z+.03, .004)
        for x in (1.19, 1.61): s.crate(x, y, z, .4, .13, .28)
    for x in (1.0, 1.8): s.b('6f4629', x-.015, x+.015, .16, .2, .2, 1.0, .004)
    s.b('@pine', .97, 1.83, .2, .23, .16, 1.04, .006)
    s.node('goods_stand')
    for j, (z, y) in enumerate(rows):
        for i, x in enumerate((1.19, 1.61)):
            kind = (('tomato', 'potato'), ('cabbage', 'onion'), ('carrot', 'apple'))[j][i]
            s.b('a5724a', x-.18, x+.18, y+.01, y+.07, z-.125, z+.125)
            if kind == 'cabbage':
                for a in (-.09, .09): greens(s, 'cabbage', x+a, y+.06, z, 1)
            elif kind == 'carrot':
                for a in (-.09, .09): greens(s, 'carrot', x+a, y+.07, z-.04, 1)
            else: veg(s, kind, x, y+.065, z, .34, .24, j)
            d, way = (1, 0) if j == 2 else (-1, pi)
            s.b(cream, x-.05, x+.05, y+.02, y+.085, z+d*.146, z+d*.152); s.words('1234'[(i+j) % 4], x, y+.033, z+d*.1535, .04, '74261c', way, 'ShopPaint', .16, .002)
    for x, kind in ((1.19, 'potato'), (1.61, 'apple')):
        s.basket(x, .23, .6, .38, .74, .16); s.b('a5724a', x-.16, x+.16, .24, .34, .27, .93); veg(s, kind, x, .335, .6, .3, .62, 2)
    s.node('in_pantry')
    s.shelf(2.74, 3.07, -.68, 1.68, (.42, .8, 1.16, 1.5, 1.84), '6f4629', '@oak', 'e', .04); s.b('6f4629', 2.71, 3.08, 1.84, 1.92, -.72, 1.72, .012); s.b('6f4629', 2.75, 3.05, FLOOR+.02, .1, -.66, 1.66)
    s.node('goods_pantry')
    for j, y in enumerate((.42, .8, 1.16, 1.5)):
        for k in range(12):
            z = -.55+k*.193
            kind = (j*2+k//3) % 4
            if kind == 0: s.jar(2.9+.06*(k % 2), y, z, .062, .2, ('c9462f', '8fa64b', 'd79a22')[k//3 % 3], brass)
            elif kind == 1: s.bottle(2.9+.05*(k % 2), y, z, .045, .27, ('2f5d50', '7a4320', 'c17f3b')[k//3 % 3], 'b23a2a')
            elif kind == 2: s.lathe(('b23a2a', '346a86', 'd79a22')[k//3 % 3], 2.91, y, z, [(.065, 0), (.07, .005), (.07, .15), (.065, .155), (0, .15)], 14, 'ShopGloss'); s.lathe(cream, 2.91, y+.045, z, [(.0715, 0), (.0715, .06)], 14)
            elif k % 3 == 0: s.basket(2.9, y, z+.19, .28, .5, .1); veg(s, ('onion', 'apple')[j % 2], 2.9, y+.04, z+.19, .22, .42, k)
    for k in range(4): s.crate(2.9, 1.92, -.38+k*.56, .28, .15, .42) if k % 2 else s.basket(2.9, 1.92, -.38+k*.56, .28, .44, .16)
    for z in (-.38, .74): veg(s, 'onion', 2.9, 1.97, z, .2, .36)
    for k in range(4): s.b(('d9b8a0', 'c4b596')[k % 2], 2.78, 3.02, FLOOR+.06, .3+.03*(k % 2), -.58+k*.56, -.14+k*.56, .02)
    s.node('goods_sacks')
    s.sack(1.7, FLOOR, 2.36, yaw=.1); s.crate(2.18, FLOOR, 2.32, .46, .3, .42, .06); s.b('a5724a', 1.98, 2.38, .1, .31, 2.14, 2.5); veg(s, 'onion', 2.18, .3, 2.32, .4, .36, 1); s.lathe('@dark', 2.62, FLOOR, 2.3, [(.17, 0), (.2, .02), (.225, .28), (.2, .54), (.18, .54), (.17, .46)], 18); s.lathe('b98654', 2.62, .54, 2.3, [(.18, 0), (0, .004)], 16)
    for y in (.16, .48): s.lathe('a47a35', 2.62, y, 2.3, [(.208, 0), (.222, .006), (.222, .03), (.21, .036)], 18, 'ShopMetal')
    greens(s, 'cabbage', 2.57, .55, 2.24, 2); greens(s, 'cabbage', 2.7, .55, 2.36, 4)
    # ---- a round table to eat at, a board along the other window with stools to it
    s.node('in_table')
    s.lathe('@oak', 2.1, .71, -1.62, [(0, 0), (.38, 0), (.39, .012), (.39, .028), (.375, .036), (0, .036)], 28); s.pipe(iron, [(2.1, .1, -1.62), (2.1, .71, -1.62)], .028, 10); s.lathe(iron, 2.1, FLOOR, -1.62, [(.24, 0), (.23, .02), (.04, .06)], 20, 'ShopMetal')
    for x, z in ((1.52, -1.62), (2.68, -1.62), (2.1, -1.2), (2.1, -2.04)): s.stool(x, z, '8a5c37', '@teal', .46)
    s.node('goods_table')
    for x, z in ((1.9, -1.56), (2.32, -1.7)):
        s.lathe(cream, x, .746, z, [(.035, 0), (.04, .008), (.085, .05), (.08, .051), (.07, .036)], 18, 'ShopGloss'); s.lathe('cf9a4d', x, .782, z, [(.071, 0), (0, .002)], 16, 'ShopGloss'); s.pipe('a9b5ba', [(x+.02, .785, z), (x+.11, .83, z-.05)], .005, 5)
        for k in range(3): s.loaf(('e07a5a', '8fa64b', 'f5d77c')[k], x+.035*cos(k*2.1), .783, z+.035*sin(k*2.1), .025, .008, .02, k, 6)
    s.loaf('@crust', 2.1, .746, -1.86, .2, .09, .11, .3, 10); s.lathe('8db9cb', 2.12, .746, -1.5, [(.03, 0), (.04, .03), (.035, .09), (.02, .11), (.026, .13), (.02, .13), (0, .1)], 14, 'ShopGloss')
    for k in range(4): s.pipe('4f6e33', [(2.12, .85, -1.5), (2.12+.05*cos(k*1.6), 1.02, -1.5+.05*sin(k*1.6))], .004, 4, 'ShopPaint'); s.loaf(('e8b93c', 'c9462f')[k % 2], 2.12+.05*cos(k*1.6), 1.0, -1.5+.05*sin(k*1.6), .05, .035, .05, k, 7)
    s.node('in_ledge')
    s.b('@oak', -2.95, -1.32, .84, .88, -2.57, -2.3, .01)
    for x in (-2.85, -2.13, -1.42): s.pipe(iron, [(x, .6, -2.57), (x, .83, -2.34)], .012, 6)
    for x in (-2.55, -1.75): s.stool(x, -2.36, '8a5c37', '@teal', .62)
    s.node('goods_ledge')
    s.lathe(cream, -2.2, .88, -2.44, [(.035, 0), (.04, .008), (.085, .05), (.08, .051), (0, .02)], 18, 'ShopGloss'); s.plant(-1.5, .88, -2.44, 'c27a5e', .26, 8); s.bottle(-2.75, .88, -2.46, .035, .2, '93301f', cream)
    s.node('goods_rugs')
    s.flat('coir', 0, -2.02, 1.3, .72, edge='2b2a29')
    s.node('w_e_hung')
    s.b('8a5c37', X-.14, X-.11, 1.98, 2.42, -.4, .1, .008); s.face('notices', (X-.143, 2.2, -.15), -pi/2, .44, .38); s.b('6f4629', X-.13, X-.11, 1.98, 2.42, .5, 1.1, .006); s.face('lanemap', (X-.133, 2.2, .8), -pi/2, .54, .38)
    s.node('w_w_curtains'); drape(s, 'w', -2.2, -1.1, 1.05, 1.55)
    s.node('w_e_curtains'); drape(s, 'e', -2.2, -.95, 1.05, 1.55)
    s.node('w_n_hung')
    for k in range(5):
        # Pans over the sacks.
        x = 1.72+k*.27
        s.pipe(iron, [(x, 2.16, Z-.12), (x, 2.15, Z-.17), (x, 2.1, Z-.17)], .006, 6)
        start = s.mark(); s.lathe(('b98654', 'a9b5ba')[k % 2], 0, 0, 0, [(0, 0), (.07, 0), (.1+.01*(k % 3), .05), (.11+.01*(k % 3), .055)], 16, 'ShopMetal'); s.move(start, (x, 1.88, Z-.185), 0, pi/2); s.pipe(iron, [(x, 1.98, Z-.17), (x, 2.13, Z-.165)], .008, 5)
    s.pipe(iron, [(1.6, 2.16, Z-.125), (2.92, 2.16, Z-.125)], .009, 6)
    s.write({'floor': [0, 0, -2.9], 'doorway': [0, FLOOR, -Z], 'counter': [-.6, .95, -.2], 'range': [-1.4, .91, 1.95], 'stand': [1.4, .5, .16], 'table': [2.1, .746, -1.62]})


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


def eave_board(s, text, size, half, ground, rim, shift=0, y=2.9, high=.52):
    """The name on a board that stands on the eave of a hipped roof, over the awning and the canopy, read from the
    pavement by day and lit after dark. Its brackets run back to the wall, which it goes with (WallCutaway)."""
    lit = s.material('ShopGlow', .4, base='ffe9bd'); s.glow[lit] = 'ffdf9f'
    s.node('front_sign')
    s.b(rim, -half, half, y, y+high, -Z-.49, -Z-.45, .014); s.b(ground, -half+.045, half-.045, y+.045, y+high-.045, -Z-.505, -Z-.48, .006)
    s.words(text, shift, y+(high-size)/2, -Z-.515, size, 'ffe9bd', pi, lit, .15, .026)
    for x in (-half+.18, half-.18):
        s.b(rim, x-.025, x+.025, 2.66, y+high-.06, -Z-.45, -Z-.42, .006); s.pipe('3a424a', [(x, y+high*.75, -Z-.43), (x, 2.84, -Z-.1)], .014, 6)
    return lit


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


SHOPS = {'bakery': bakery, 'clinic': clinic, 'reading-room': reading_room, 'ellison-stall': ellison_stall}
if __name__ == '__main__':
    for name in sys.argv[1:] or SHOPS: SHOPS[name]()
