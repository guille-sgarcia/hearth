"""The shower stall of the furnished homes, with a glass door that folds. Run from the repository root.

Its tray, water and rim are where Ash House's shower has them (build.py), 90 mm further back: the piece's own middle is the middle of
its footprint, and the room in front of the glass belongs to that. The door is four leaves on a track, so that it opens in the
quarter of a metre there is before a washbasin. Each leaf is a node of its own with its origin at its left edge: ShowerDoor,
ShowerDoor2, ShowerDoor3, ShowerDoor4 (game/src/Play/Fittings.cs turns them by turns out and back).
"""
from math import cos, sin, tau
from kit import Piece

BACK = -.09
HINGE, LEAF, FRONT = -.431, .212, .428
TILE, GROUT, CHINA, BRASS, DARK = 'f1ebdf', 'c9bfae', 'f7f4ec', 'b58a4c', '5b4630'


def make():
    p = Piece('Stall.kit')
    def b(m, col, x, y, z, *rest, **more): p.box(m, col, x, y, z+BACK, *rest, **more)
    def c(m, col, x, y, z, *rest): p.disc(m, col, x, y, z+BACK, *rest)
    china = p.material('BathPorcelain', .24)
    metal = p.material('BathBrass', .3, .72)
    tiles = p.material('BathTile', .38)
    rubber = p.material('Seal', .74)
    frost = p.material('Mist', .67, .025, .94)
    clear = p.material('Crystal', .16, .025, .17)

    def pane(x, z, width, side=False, low=.15):
        for lo, hi, mat, col in [(low, .5, clear, 'dfeae6'), (.5, 1.64, frost, 'dbe6e2'), (1.64, 2.02, clear, 'dfeae6')]:
            def corner(offset, y):
                point = (x, y, z+offset+BACK) if side else (x+offset, y, z+BACK)
                return point, (1, 0, 0) if side else (0, 0, 1), (offset, y), .86+.13*(y-lo)/(hi-lo)
            p.grid(mat, col, [[corner(a, y) for a in [-width/2, width/2]] for y in [lo, hi]], side)

    # The tray: four falls to the drain, small square tiles on it, a china curb round it.
    b(china, CHINA, 0, .032, 0, .98, .064, .92, .014)
    for i in range(4):
        def corner(j, r, y):
            x, z = (-1, 1, 1, -1)[j % 4], (1, 1, -1, -1)[j % 4]
            return (x*.45*r, y, z*.42*r+BACK), (0, 1, 0), (x*r, z*r), .86+.14*r
        p.grid(tiles, GROUT, [[corner(j, r, y) for j in [i, i+1]] for r, y in [(.07, .065), (1, .091)]], True)
    for i in range(7):
        for j in range(7):
            x, z = .126*(i-3), .118*(j-3)
            if abs(x) < .06 and abs(z) < .06: continue
            b(tiles, ['8fa9a6', 'a7bbb6', '9bb2ad'][(i*2+j*5) % 3], x, .065+.026*(max(abs(x)/.45, abs(z)/.42)-.07)/.93, z, .119, .008, .111)
    for s in [-1, 1]:
        b(china, CHINA, s*.463, .085, 0, .054, .092, .91, .012)
        b(china, CHINA, 0, .085, .433*s, .926, .092, .054, .012)
    c(metal, BRASS, 0, .068, 0, .045, .005, 24, True)
    for i in range(8):
        a = tau*i/8
        c(rubber, DARK, .029*cos(a), .073, .029*sin(a), .005, .001, 6, True)

    # A tiled wall behind, with a niche in it: long white tiles laid in bond, one course of green.
    b(tiles, GROUT, 0, 1.075, -.436, .92, 1.92, .028)
    course = .148
    for j in range(13):
        y = .187+j*course
        shift = .15 if j % 2 else 0
        x = -.455-shift
        while x < .45:
            lo, hi = max(x, -.455), min(x+.30, .455)
            x += .30
            if hi-lo < .03: continue
            if 6 <= j <= 7:
                # (Round the niche.)
                for a, e in ([(lo, min(hi, -.17))] if lo < -.17 else [])+([(max(lo, .17), hi)] if hi > .17 else []):
                    if e-a > .02: b(tiles, TILE, (a+e)/2, y, -.415, e-a-.004, course-.005, .018, .004)
                continue
            b(tiles, '7fa097' if j == 10 else (TILE, 'ece5d7', 'f4efe5')[(j*3+int(hi*40)) % 3], (lo+hi)/2, y, -.415, hi-lo-.004, course-.005, .018, .004)
    b(tiles, '7fa097', 0, 1.149, -.420, .338, .292, .004)
    for s in [-1, 1]:
        b(china, CHINA, s*.166, 1.149, -.411, .014, .296, .03, .004)
        b(china, CHINA, 0, 1.149+s*.146, -.409, .346, .014, .036, .004)
    for i, (x, col, h, r) in enumerate([(-.1, 'c98a54', .17, .026), (-.02, '4f7f78', .13, .03), (.075, 'f0e6d2', .15, .027)]):
        c(tiles, col, x, 1.01, -.386, r, h, 14, True)
        c(metal, BRASS, x, 1.01+h, -.386, .011, .03, 10, True)
        if i != 1: b(metal, BRASS, x+.012, 1.042+h, -.386, .032, .007, .012)

    # The frame, and the panes at the sides.
    for s in [-1, 1]:
        for z in [-.413, .418]:
            b(metal, BRASS, s*.456, 1.09, z, .03, 1.94, .034, .007)
            c(metal, 'd1a765', s*.456, 2.058, z, .02, .014, 12, True)
        for y in [.149, 2.035]:
            b(metal, BRASS, s*.456, y, .006, .026, .032, .82, .006)
        pane(s*.456, .006, .8, True)
        for y in [.51, 1.63]:
            b(metal, 'c79c5b', s*.456, y, 0, .012, .014, .79)
    # The track the leaves run in, above and below.
    for y, h in [(2.045, .05), (.139, .012)]:
        b(metal, BRASS, 0, y, .428, .9, h, .034, .005)

    # Mixer, riser and a rose overhead, its face where the water is drawn from.
    b(metal, BRASS, 0, .92, -.352, .30, .05, .07, .016)
    for s in [-1, 1]:
        c(metal, 'd1a765', s*.115, .92, -.34, .03, .07, 16)
        b(metal, BRASS, s*.115, .92, -.264, .012, .058, .012, .003)
    c(metal, BRASS, .0, .945, -.352, .012, .07, 12, True)
    p.tube(metal, BRASS, [(.215, .95, -.36+BACK), (.215, 1.4, -.36+BACK), (.215, 1.93, -.36+BACK), (.2, 2.0, -.345+BACK), (.14, 2.035, -.29+BACK), (.04, 2.05, -.19+BACK), (0, 2.045, -.155+BACK), (0, 2.015, -.15+BACK)], .011, 10)
    p.tube(metal, BRASS, [(.14, .92, -.352+BACK), (.2, .925, -.355+BACK), (.215, .96, -.36+BACK)], .011, 8)
    for y in [1.45, 1.86]:
        c(metal, BRASS, .215, y, -.405, .022, .04, 14)
    c(metal, BRASS, 0, 2.014, -.15, .1, .02, 32, True)
    c(metal, 'd1a765', 0, 2.03, -.15, .045, .014, 20, True)
    c(rubber, DARK, 0, 2.01, -.15, .09, .006, 28, True)

    # The door: each leaf from its left edge, shut in one line.
    for i in range(4):
        left = HINGE+i*LEAF
        p.hinge('ShowerDoor'+(str(i+1) if i else ''), (left, .14, FRONT+BACK))
        x = left+LEAF/2
        for side in [-1, 1]:
            b(metal, BRASS, x+side*(LEAF/2-.007), 1.09, FRONT, .011, 1.87, .018, .003)
        for y in [.158, 2.018]:
            b(metal, BRASS, x, y, FRONT, LEAF-.004, .02, .018)
        for y in [.51, 1.63]:
            b(metal, 'c79c5b', x, y, FRONT, LEAF-.024, .012, .01)
        pane(x, FRONT, LEAF-.02, low=.165)
        if i == 2:
            # (The pull is at the fold that runs in the track, in front of whoever comes to it.)
            for y in [.86, 1.16]: c(metal, BRASS, left+.02, y, FRONT+.006, .009, .03, 10)
            c(metal, 'd1a765', left+.02, .83, FRONT+.038, .011, .36, 12, True)
    p.save('public/models/props/bathroom/shower-stall.glb', dict(hearth_id='shower-stall', hearth_label='Shower stall', hearth_kind='bathroom', hearth_status='stylized'))


if __name__ == '__main__':
    make()
