"""What the workplaces of Cinder Lane are built from (shops.py): walls, windows, doors, roofs, counters, goods.

Metres. The origin is the middle of the plan on the ground, the street at -Z, the plan 6.4 by 5.4 as WorkSite has it.
The view reads a part's place from its name (WorkplaceShells.cs): w_FACE_* an outside wall and what hangs on it, front_*
what hangs on the street side, roof_*, ceiling_*, floor_*, path_*, door_l and door_r (and their glass), in_* what
stands in it, goods_* the small things on that. Everything but the big walls and roofs is painted from one sheet
(shop_atlas.py), so a whole workplace is drawn in a handful of surfaces."""
import json
import struct
from math import sin, cos, tau, hypot, atan2, sqrt
from random import Random

import shop_atlas
from kit import ROOT, Piece, unit, cross
from shop_atlas import LETTERS, WIDTH, SIZE, GUTTER

SHEET = shop_atlas.draw()
FLOOR, X, Z = .06, 3.2, 2.7
WALL = 2.72   # the top of the walls
CEILING = 2.56


class Shop(Piece):
    def __init__(self, name, seed):
        super().__init__('floor_slab')
        self.shop = name
        self.rng = Random(seed)
        self.parts = []
        self.glow = {}
        self.shade = 1
        for m, rough, metal in (('ShopPaint', .78, 0), ('ShopGloss', .28, 0), ('ShopMetal', .34, .6)):
            self.material(m, rough, metal)
        self.material('Glass_shop', .07, 0, .3)          # a window: it glows after dark
        self.material('ShopClear', .05, 0, .16, base='d6e8ec')   # a case or a cabinet: it does not

    def finish(self, name, colour, rough=.85):
        """One of the lane's own finishes, told by the material's name (Look/Finish.cs)."""
        return self.material(name, rough, base=colour)

    def node(self, name, pivot=(0, 0, 0)):
        self.parts.append(name)
        self.hinge(name, pivot)

    def grid(self, mat, colour, rows, reverse=False):
        vertices, indices = self.group.setdefault(mat, ([], []))
        where = lambda uv, shade: (0, 0)
        if mat in ('ShopPaint', 'ShopGloss', 'ShopMetal'):
            if colour[0] == '@':
                x, y, w, h, metres = shop_atlas.CELLS[colour[1:]]
                us, vs = [v[2][0] for r in rows for v in r], [v[2][1] for r in rows for v in r]
                # (A box counts two to the metre. What is longer than the cell is stretched to it.)
                wide, tall = max(1e-6, (max(us)-min(us))/2/metres/(w/h)), max(1e-6, (max(vs)-min(vs))/2/metres)
                share, part = min(1, wide), min(1, tall)
                u0, v0 = self.rng.uniform(0, 1-share), self.rng.uniform(0, 1-part)
                left, top, span, deep = x+GUTTER, y+GUTTER, w-2*GUTTER, h-2*GUTTER
                def where(uv, shade):
                    u, v = u0+share*(uv[0]-min(us))/max(1e-6, max(us)-min(us)), v0+part*(uv[1]-min(vs))/max(1e-6, max(vs)-min(vs))
                    return (left+u*span)/SIZE, (top+v*deep)/SIZE
            else:
                x, top, foot = shop_atlas.paint(colour)
                def where(uv, shade): return x, top+(foot-top)*max(0, min(1, (1-shade*self.shade)*2))
        start = len(vertices)
        for j, row in enumerate(rows):
            wide = len(row)
            for i, (p, n, uv, shade) in enumerate(row):
                vertices.append((p, n, where(uv, shade)))
                if i and j:
                    d = start+j*wide+i
                    a, b, c = d-wide-1, d-wide, d-1
                    indices.extend((a, c, b, b, c, d) if reverse else (a, b, c, b, d, c))

    # ---- shapes
    def box(self, m, colour, x, y, z, w, h, d, r=0, angle=0, warp=None, upright=False):
        """The kit's box where it is sharp, large or bent; else one with a single chamfer, at 44 triangles for 108."""
        half = w/2, h/2, d/2
        r = min(r, min(half)*.9)
        if not r or r > .014 or warp: return super().box(m, colour, x, y, z, w, h, d, r, angle, warp, upright)
        def put(p, n, uv):
            (a, b, c), (e, f, g) = p, n
            return ((x+a*cos(angle)-b*sin(angle), y+b*cos(angle)+a*sin(angle), z+c),
                    (e*cos(angle)-f*sin(angle), f*cos(angle)+e*sin(angle), g), uv, .88+.12*(p[1]/h+.5))
        def corner(signs, face):
            """Where this corner of this face is, drawn in from its edges."""
            return tuple(s*(t if k == face else t-r) for k, (s, t) in enumerate(zip(signs, half)))
        way = lambda face, sign: tuple(sign if k == face else 0 for k in range(3))
        def strip(points, out):
            """Four corners (the last may be left out) as it must lie to be seen from outside."""
            (a, _), (b, _), (c, _) = points[:3]
            n = cross(tuple(q-p for p, q in zip(a, b)), tuple(q-p for p, q in zip(a, c)))
            rows = [[put(*v, (0, 0)) for v in points[:2]], [put(*v, (0, 0)) for v in (points[2:] if len(points) == 4 else points[2:]*2)]]
            self.grid(m, colour, rows, sum(p*q for p, q in zip(n, out)) < 0)
        for face in range(3):
            u, v = (face+1) % 3, (face+2) % 3
            for sign in (-1, 1):
                rows = []
                for b in (-1, 1):
                    row = []
                    for a in (-1, 1):
                        signs = [0]*3
                        signs[face], signs[u], signs[v] = sign, a, b
                        p = corner(signs, face)
                        row.append(put(p, way(face, sign), tuple(t*2 for t in ((p[u], p[v]) if half[u] >= half[v] else (p[v], p[u])))))
                    rows.append(row)
                self.grid(m, colour, rows, sign < 0)
                for other in (-1, 1):
                    # The edge this face has with the next.
                    points = []
                    for at, k in ((-1, face), (1, face), (-1, u), (1, u)):
                        signs = [0]*3
                        signs[face], signs[u], signs[v] = sign, other, at
                        points.append((corner(signs, k), way(k, signs[k])))
                    strip(points, tuple(p+q for p, q in zip(way(face, sign), way(u, other))))
        for k in range(8):
            signs = [1 if k >> j & 1 else -1 for j in range(3)]
            strip([(corner(signs, f), way(f, signs[f])) for f in range(3)], signs)

    def b(self, colour, x0, x1, y0, y1, z0, z1, r=0, m='ShopPaint'):
        self.box(m, colour, (x0+x1)/2, (y0+y1)/2, (z0+z1)/2, abs(x1-x0), abs(y1-y0), abs(z1-z0), r)

    def turned(self, colour, x, y, z, w, h, d, yaw, r=0, m='ShopPaint', lean=0):
        """A box turned about the upright axis (and leant back by `lean`), its middle at (x, y, z)."""
        start = {k: len(v[0]) for k, v in self.group.items()}
        self.box(m, colour, 0, 0, 0, w, h, d, r)
        self.move(start, (x, y, z), yaw, lean)

    def move(self, start, by, yaw=0, lean=0):
        """Turn and carry off all that was added to this part since `start`."""
        for name, (vertices, _) in self.group.items():
            for i in range(start.get(name, 0), len(vertices)):
                p, n, uv = vertices[i]
                out = []
                for a, b, c in (p, n):
                    b, c = b*cos(lean)-c*sin(lean), c*cos(lean)+b*sin(lean)
                    out.append((a*cos(yaw)+c*sin(yaw), b, c*cos(yaw)-a*sin(yaw)))
                vertices[i] = tuple(a+b for a, b in zip(out[0], by)), out[1], uv

    def mark(self):
        return {k: len(v[0]) for k, v in self.group.items()}

    def face(self, cell, at, facing, w, h, m='ShopPaint', tilt=0):
        """A picture from the sheet, upright, `facing` the way it is looked at from (yaw: 0 is +Z); `tilt` lays it back."""
        right, up = (cos(facing), 0, -sin(facing)), (-sin(facing)*sin(tilt), cos(tilt), -cos(facing)*sin(tilt))
        n = cross(right, up)
        x, y, wide, tall, _ = shop_atlas.CELLS[cell]
        vertices, indices = self.group.setdefault(m, ([], []))
        k = len(vertices)
        for v in (0, 1):
            for u in (0, 1):
                p = tuple(a+r*(u-.5)*w+q*(v-.5)*h for a, r, q in zip(at, right, up))
                vertices.append((p, n, ((x+GUTTER+u*(wide-2*GUTTER))/SIZE, (y+GUTTER+(1-v)*(tall-2*GUTTER))/SIZE)))
        indices.extend((k, k+1, k+2, k+1, k+3, k+2))

    def top(self, cell, x0, x1, z0, z1, y, metres=1.):
        """A floor from the sheet, a cell at a time."""
        self._tiled(cell, x0, x1, z0, z1, metres, lambda a, b: (a, y, b), (0, 1, 0), False)

    def _tiled(self, cell, a0, a1, b0, b1, metres, at, n, flip, m='ShopPaint'):
        x, y, wide, tall, _ = shop_atlas.CELLS[cell]
        vertices, indices = self.group.setdefault(m, ([], []))
        a = a0
        while a < a1-1e-4:
            b, u = b0, min(metres, a1-a)
            while b < b1-1e-4:
                v = min(metres, b1-b)
                k = len(vertices)
                for p, q in ((0, 0), (1, 0), (0, 1), (1, 1)):
                    # (No gutter: the joints of the tiles must meet, and what runs over is a tile's as well.)
                    vertices.append((at(a+p*u, b+q*v), n, ((x+.6+p*u/metres*(wide-1.2))/SIZE, (y+.6+q*v/metres*(tall-1.2))/SIZE)))
                indices.extend((k, k+1, k+2, k+1, k+3, k+2) if flip else (k, k+2, k+1, k+1, k+2, k+3))
                b += v
            a += u

    def lathe(self, colour, x, y, z, profile, count=16, m='ShopPaint'):
        """(radius, height) from the foot up the outside."""
        for (a, b), (c, d) in zip(profile, profile[1:]):
            low, high = [], []
            for i in range(count+1):
                t = -i*tau/count
                slope = unit((d-b, a-c, 0)) if (a, b) != (c, d) else (1, 0, 0)
                n = (slope[0]*cos(t), slope[1], slope[0]*sin(t))
                low.append(((x+a*cos(t), y+b, z+a*sin(t)), n, (i/count*.6, 1-b*2), .9+.1*(b > 0)))
                high.append(((x+c*cos(t), y+d, z+c*sin(t)), n, (i/count*.6, 1-d*2), 1))
            self.grid(m, colour, [low, high])

    def lathe_along(self, m, colour, x, y, z, side, tilt, r, long):
        """A round tile lying down the slope of a roof that falls away to `side`."""
        d = (side*cos(tilt)*long, -sin(tilt)*long)
        self.tube(m, colour, [(x-d[0], y-d[1], z), (x+d[0]*.1, y+d[1]*.1, z)], r, 8)

    def loaf(self, colour, x, y, z, w, h, d, yaw=0, n=10, m='ShopPaint', blunt=.7):
        """A risen loaf: flat under, round over, blunt at the ends."""
        rows = []
        for j in range(4):
            v = j/3*tau/4
            ring = []
            for i in range(n+1):
                t = -i*tau/n
                c, s = cos(t), sin(t)
                px, pz = (abs(c)**blunt)*(1 if c > 0 else -1), (abs(s)**blunt)*(1 if s > 0 else -1)
                k, up = cos(v)**.55 if j < 3 else 0, sin(v)
                if j == 0: k = .9
                normal = unit((c*max(.05, cos(v))/w, max(.02, up)/h*(.8 if j else -.3), s*max(.05, cos(v))/d))
                ring.append(((px*k*w/2, h*up, pz*k*d/2), normal, (px*k*w, pz*k*d+1), .72+.28*up))
            rows.append(ring)
        start = self.mark()
        self.grid(m, colour, rows)
        self.move(start, (x, y, z), yaw)

    def pipe(self, colour, path, r=.012, count=8, m='ShopMetal'):
        self.tube(m, colour, path, r, count)

    def words(self, text, x, y, z, size, colour, facing=0, m='ShopPaint', r=.1, deep=.022):
        """Raised letters, their middle at x, read from the way they face (0: +Z; the street side is tau/2)."""
        wide = sum((WIDTH.get(c, .6)+.26)*size for c in text)-.26*size
        at, start = -wide/2, self.mark()
        for ch in text:
            ends = set()
            for a, b, c, d in LETTERS.get(ch, ()):
                x0, y0, x1, y1 = at+a*size, b*size, at+c*size, d*size
                # (Strokes that meet at an angle are joined by a round of their own width; what is small is not seen that near.)
                small = size < .1
                self.box(m, colour, (x0+x1)/2, (y0+y1)/2, 0, hypot(x1-x0, y1-y0)+(r*size if small else 0), r*size*1.1, deep, 0, atan2(y1-y0, x1-x0))
                if not small: ends |= {(x0, y0), (x1, y1)}
            for a, b in sorted(ends): self.turn(m, colour, a, b, -deep/2, [(r*size*.55, 0), (r*size*.55, deep), (0, deep)], 12)
            at += (WIDTH.get(ch, .6)+.26)*size
        self.move(start, (x, y, z), facing)

    # ---- the building
    def on(self, face, colour, u0, u1, v0, v1, w0, w1, r=0, m='ShopPaint'):
        """On an outside wall: u along it (z on w and e, x on n and s), v up, w outward from its middle."""
        if face == 'w': self.b(colour, -X-w1, -X-w0, v0, v1, u0, u1, r, m)
        if face == 'e': self.b(colour, X+w0, X+w1, v0, v1, u0, u1, r, m)
        if face == 's': self.b(colour, u0, u1, v0, v1, -Z-w1, -Z-w0, r, m)
        if face == 'n': self.b(colour, u0, u1, v0, v1, Z+w0, Z+w1, r, m)

    def lined(self, face, cell, v0, v1, holes, metres=.5):
        """The inside of an outside wall, tiled from the sheet."""
        end = Z-.11 if face in 'we' else X-.11
        sign = 1 if face in 'es' else -1
        for a, b, c, d in clear(-end, end, v0, v1, holes):
            if face in 'we':
                x, n = (X-.117)*(1 if face == 'e' else -1), (-1 if face == 'e' else 1, 0, 0)
                self._tiled(cell, a, b, -d, -c, metres, lambda p, q: (x, -q, p), n, face == 'w')
            else:
                z, n = (Z-.117)*(1 if face == 'n' else -1), (0, 0, -1 if face == 'n' else 1)
                self._tiled(cell, a, b, -d, -c, metres, lambda p, q: (p, -q, z), n, face == 'n')

    def walls(self, outside, inside, windows, trim, foot, skirt='dcd2bb', tile=None, split=.85, casing=.09):
        """All four, each a base up to `split` and an upper with the windows, so that cut down to a stub it has no holes in it."""
        door = (-1.06, 1.06, 0, 2.24)
        for face in 'wens':
            end = Z+.11 if face in 'we' else X-.11
            holes = windows.get(face, [])
            doors = [door] if face == 's' else []
            for part, v0, v1, cut in (('base', 0, split, doors), ('upper', split, WALL, holes+doors)):
                self.node(f'w_{face}_{part}')
                for a, b, c, d in clear(-end, end, v0, v1, cut): self.on(face, 'e8dfca', a, b, c, d, -.06, .11, 0, outside)
                inner = Z-.11 if face in 'we' else end
                for a, b, c, d in clear(-inner, inner, max(v0, FLOOR), min(v1, CEILING), cut): self.on(face, 'e8dfca', a, b, c, d, -.11, -.05, 0, inside)
                if part == 'base':
                    for a, b, c, d in clear(-end, end, 0, .3, doors): self.on(face, foot, a, b, 0, .3, .1, .15, .012)
                    for a, b, c, d in clear(-inner, inner, FLOOR, .2, doors): self.on(face, skirt, a, b, FLOOR, .2, -.135, -.1, .008)
                if tile and v0 < tile[1]: self.lined(face, tile[0], max(.2, v0), min(v1, tile[1]), cut)
            if tile:
                for a, b, c, d in clear(-inner, inner, tile[1], tile[1]+.04, holes+doors): self.on(face, tile[2], a, b, tile[1], tile[1]+.04, -.132, -.1, .006)
            if face in 'ns':
                for x in (-X, X): self.on(face, trim, x-.1, x+.1, 0, WALL, .06, .15, .01)
            else:
                for z in (-Z, Z): self.on(face, trim, z-.1, z+.1, 0, WALL, .06, .15, .01)
            if not holes: continue
            self.node(f'w_{face}_bars')
            for hole in holes: self.sash(face, hole, trim, casing)
            self.node(f'w_{face}_glass')
            for a, b, c, d in holes: self.on(face, 'd6e8ec', a+.03, b-.03, c+.03, d-.03, -.006, .006, 0, 'Glass_shop')
        self.node('w_s_case')
        for s in (-1, 1): self.b(trim, s*1.05, s*1.17, FLOOR-.06, 2.36, -Z-.158, -Z+.135, .01)
        self.b(trim, -1.17, 1.17, 2.24, 2.36, -Z-.158, -Z+.135, .01)
        self.b(trim, -1.24, 1.24, 2.35, 2.4, -Z-.2, -Z-.08, .01)
        self.b('8c8882', -1.05, 1.05, 0, FLOOR+.012, -Z-.16, -Z+.12, .006)

    def sash(self, face, hole, trim, wide=.09, bars=None):
        """Casings, a sloping sill, a head with a drip, the sashes and their bars, a board and a casing inside."""
        a, b, c, d = hole
        dark = 'b9b0a0'
        for u, s in ((a, -1), (b, 1)):
            self.on(face, trim, min(u, u+s*wide), max(u, u+s*wide), c-.02, d+.02, .1, .145, .008)
            self.on(face, trim, min(u, u-s*.03), max(u, u-s*.03), c, d, -.12, .11)
            self.on(face, trim, min(u, u+s*.07), max(u, u+s*.07), c-.02, d+.02, -.135, -.105)
        self.on(face, trim, a-.13, b+.13, c-.05, c+.01, .0, .19, .011)
        self.on(face, trim, a-.1, b+.1, c-.035, c+.01, -.2, .0, .011)
        self.on(face, trim, a-.13, b+.13, d, d+.1, .1, .15, .008)
        self.on(face, trim, a-.16, b+.16, d+.095, d+.125, .1, .18, .008)
        self.on(face, trim, a-.07, b+.07, d, d+.075, -.135, -.105)
        self.on(face, dark, a, b, d-.03, d, -.12, .1)
        n = bars or max(1, round((b-a)/.55))
        for k in range(n+1):
            u = a+(b-a)*k/n
            w = .03 if 0 < k < n else .05
            self.on(face, trim, max(a, u-w/1.4), min(b, u+w/1.4), c, d, -.035, .035)
        for v, w in ((c, .055), (d-.05, .05)): self.on(face, trim, a, b, v, v+w, -.035, .035)
        if d-c > .8: self.on(face, trim, a, b, d-.42, d-.385, -.03, .03)

    def doors(self, colour, rail, pull='c9a15a', panel=None):
        """A pair, half glazed, a pull on both sides of each."""
        for side, name in ((-1, 'door_l'), (1, 'door_r')):
            self.node(name, (side*1.045, 0, -Z))
            x = lambda u: side*(1.045-u)       # u from the hinge
            def part(c, u0, u1, y0, y1, w0, w1, r=0, m='ShopPaint'): self.b(c, min(x(u0), x(u1)), max(x(u0), x(u1)), y0, y1, -Z+w0, -Z+w1, r, m)
            for u0, u1 in ((.005, .13), (.91, 1.035)): part(colour, u0, u1, .085, 2.22, -.026, .026, .008)
            for y0, y1 in ((.085, .32), (.98, 1.1), (2.08, 2.22)): part(colour, .12, .92, y0, y1, -.024, .024, .008)
            part(panel or colour, .13, .91, .32, .98, -.009, .009)
            for w in (-1, 1): part(rail, .2, .84, .4, .9, w*.008, w*.02, .008)
            part(colour, .5, .54, 1.1, 2.08, -.016, .016)
            part(colour, .13, .91, 1.68, 1.715, -.016, .016)
            part(pull, .03, .1, .1, .28, -.03, .03, 0, 'ShopMetal')
            for w in (-1, 1):
                z = -Z+w*.026
                self.pipe(pull, [(x(.97), .93, z), (x(.97), .94, z+w*.05), (x(.97), 1.1, z+w*.055), (x(.97), 1.3, z+w*.05), (x(.97), 1.31, z)], .012, 8)
            self.node(name+'_glass', (side*1.045, 0, -Z))
            part('d6e8ec', .12, .92, 1.09, 2.09, -.004, .004, 0, 'Glass_shop')

    def ground(self, cell, metres=1., edge='8c8882'):
        self.hinge('floor_slab', (0, 0, 0))
        self.b(edge, -X-.05, X+.05, 0, .045, -Z-.05, Z+.05)
        self.top(cell, -X+.1, X-.1, -Z+.1, Z-.1, FLOOR, metres)

    def ceiling(self, paint, lights=()):
        self.node('ceiling_slab')
        self.b('f6f1e4', -X+.1, X-.1, CEILING, CEILING+.06, -Z+.1, Z-.1, 0, paint)

    def path(self):
        """Flags from the walk to the door, the grass between them."""
        m = self.finish('Path_shop', 'b3ab9c')
        self.node('path_front')
        self.b('b3ab9c', -1.3, 1.3, 0, .045, -Z-1.05, -Z-.05, .012, m)
        self.b('b3ab9c', -.85, .85, 0, .022, -Z-4.15, -Z-1.05, .01, m)

    # ---- what any of them may have in it
    def chair(self, x, z, yaw, colour='8a5c37', seat='@teal', high=.46):
        start = self.mark()
        for a in (-1, 1):
            self.b(colour, a*.19-.018, a*.19+.018, FLOOR, high-.03, .15, .186, .005)
            self.b(colour, a*.19-.018, a*.19+.018, FLOOR, .88, -.2, -.165, .006)
            self.b(colour, a*.19-.011, a*.19+.011, .2, .23, -.17, .16)
        self.b(colour, -.2, .2, high-.07, high-.03, -.19, .19, .006)
        self.b(seat, -.215, .215, high-.03, high+.015, -.19, .215, .018)
        self.b(colour, -.2, .2, .8, .88, -.205, -.17, .012)
        self.b(seat, -.17, .17, .56, .79, -.2, -.17, .012)
        self.move(start, (x, 0, z), yaw)

    def stool(self, x, z, colour='8a5c37', seat='@oak', high=.46, legs=True):
        self.lathe(seat, x, high-.045, z, [(0, 0), (.15, 0), (.17, .012), (.17, .035), (.155, .045), (0, .045)], 18)
        if legs:
            for k in range(4):
                c, s = cos(k*tau/4+.78), sin(k*tau/4+.78)
                self.pipe(colour, [(x+.11*c, high-.04, z+.11*s), (x+.165*c, FLOOR, z+.165*s)], .014, 6, 'ShopPaint')
            ring = [(x+.145*cos(k*tau/12), .2, z+.145*sin(k*tau/12)) for k in range(13)]
            self.pipe('c9a15a', ring, .007, 5)
        else:
            self.pipe('a9b5ba', [(x, .12, z), (x, high-.045, z)], .022, 10)
            for k in range(5):
                c, s = cos(k*tau/5), sin(k*tau/5)
                self.pipe('a9b5ba', [(x, .14, z), (x+.2*c, .1, z+.2*s)], .013, 6)
                self.lathe('2b2a29', x+.2*c, FLOOR, z+.2*s, [(0, 0), (.022, 0), (.026, .02), (.02, .04), (0, .045)], 8)

    def shelf(self, x0, x1, z0, z1, rows, colour='8a5c37', board='@oak', back=None, post=.035, foot=FLOOR):
        """Uprights, boards at each of `rows`, a back: along x or z, as it is longer."""
        high = rows[-1]
        for x in (x0, x1-post):
            for z in (z0, z1-post): self.b(colour, x, x+post, foot, high+.02, z, z+post, .005)
        for y in rows: self.b(board, x0+.004, x1-.004, y-.028, y, z0+.004, z1-.004, .006)
        if back in ('e', 'w'):
            x = x1-.012 if back == 'e' else x0
            self.b(colour, x, x+.012, foot+.05, high, z0+.01, z1-.01)
        if back == 'n': self.b(colour, x0+.01, x1-.01, foot+.05, high, z1-.012, z1)

    def cabinet(self, x0, x1, y0, y1, z0, z1, front, doors, colour, knob='c9a15a', drawer=.16, recess=True):
        """A carcase with drawers over doors on the `front` side (one of wens), `doors` of them."""
        self.b(colour, x0, x1, y0+.07, y1, z0, z1, .008)
        self.b('5d5952', x0+.03, x1-.03, y0, y0+.08, z0+.03, z1-.03)
        sides = front in 'we'
        a0, a1 = (z0, z1) if sides else (x0, x1)
        at = {'w': x0, 'e': x1, 's': z0, 'n': z1}[front]
        out = -1 if front in 'ws' else 1
        def part(c, a, b, y, yy, w0, w1, r=0, m='ShopPaint'):
            p, q = sorted((at+out*w0, at+out*w1))
            if sides: self.b(c, p, q, y, yy, a, b, r, m)
            else: self.b(c, a, b, y, yy, p, q, r, m)
        step = (a1-a0)/doors
        for k in range(doors):
            a, b = a0+k*step+.012, a0+(k+1)*step-.012
            low, high = y0+.1, y1-.03
            fronts = [(low, high-drawer-.02), (high-drawer, high)] if drawer else [(low, high)]
            for i, (y, yy) in enumerate(fronts):
                part(colour, a, b, y, yy, 0, .02, .006)
                if recess and yy-y > .25: part(colour, a+.06, b-.06, y+.06, yy-.06, .018, .026, .004)
                u = (a+b)/2 if i or not drawer and doors == 1 else (b-.06 if k % 2 == 0 else a+.06)
                v = (y+yy)/2 if i else yy-.09
                if sides: self.pipe(knob, [(at+out*.02, v, u-.035), (at+out*.045, v, u-.03), (at+out*.045, v, u+.03), (at+out*.02, v, u+.035)], .006, 6)
                else: self.pipe(knob, [(u-.035, v, at+out*.02), (u-.03, v, at+out*.045), (u+.03, v, at+out*.045), (u+.035, v, at+out*.02)], .006, 6)

    def jar(self, x, y, z, r=.05, h=.14, fill='e3c98e', lid='8a5c37', glass=True):
        self.lathe(fill, x, y, z, [(0, 0), (r*.92, 0), (r, .012), (r, h*.78), (r*.9, h*.8), (0, h*.8)], 10, 'ShopGloss')
        self.lathe(lid, x, y+h*.8, z, [(r*.86, 0), (r*.9, .004), (r*.9, h*.16), (r*.7, h*.2), (0, h*.2)], 10)

    def bottle(self, x, y, z, r, h, colour, cap='2b2a29', label='fbeeb8'):
        self.lathe(colour, x, y, z, [(r*.9, 0), (r, .006), (r, h*.62), (r*.42, h*.78), (r*.38, h*.9)], 9, 'ShopGloss')
        self.lathe(cap, x, y+h*.88, z, [(r*.44, 0), (r*.46, h*.1), (r*.3, h*.13), (0, h*.13)], 8)
        if label: self.lathe(label, x, y+h*.16, z, [(r*1.03, 0), (r*1.03, h*.32)], 9)

    def basket(self, x, y, z, w, d, h=.1, yaw=0):
        start = self.mark()
        self.b('6f4629', -w/2+.01, w/2-.01, 0, .012, -d/2+.01, d/2-.01)
        for s in (-1, 1):
            self.b('@wicker', -w/2, w/2, 0, h, s*(d/2-.008)-.008, s*(d/2-.008)+.008)
            self.b('@wicker', s*(w/2-.008)-.008, s*(w/2-.008)+.008, 0, h, -d/2, d/2)
        self.pipe('b98654', [(a*(w/2-.008), h, b*(d/2-.008)) for a, b in ((-1,-1),(1,-1),(1,1),(-1,1),(-1,-1))], .011, 5, 'ShopPaint')
        self.move(start, (x, y, z), yaw)

    def sack(self, x, y, z, w=.42, h=.62, d=.26, yaw=0):
        rows, n = [], 14
        for j, (v, k) in enumerate(((0, .86), (.06, 1), (.45, 1.05), (.8, .95), (.9, .62), (.94, .58), (1, .8))):
            ring = []
            for i in range(n+1):
                t = -i*tau/n
                c, s = cos(t), sin(t)
                px, pz = abs(c)**.55*(1 if c > 0 else -1), abs(s)**.55*(1 if s > 0 else -1)
                ring.append(((px*k*w/2, v*h, pz*k*d/2), unit((c/w, .1 if v > .5 else 0, s/d)), (px*k*w, 1-v), 1))
            rows.append(ring)
        start = self.mark()
        self.grid('ShopPaint', '@burlap', rows)
        self.b('a69477', -w*.27, w*.27, h*.9, h*.99, -d*.27, d*.27)
        self.face('burlap', (0, h*.43, -d/2*1.055), tau/2, w*.8, h*.62)
        self.move(start, (x, y, z), yaw)

    def crate(self, x, y, z, w, h, d, yaw=0):
        start = self.mark()
        self.b('6f4629', -w/2+.01, w/2-.01, 0, .02, -d/2+.01, d/2-.01)
        for j in range(3):
            v = h*(j+.08)/3
            for s in (-1, 1):
                self.b('@pine', -w/2, w/2, v, v+h/3.6, s*d/2-.008, s*d/2+.008, .003)
                self.b('@pine', s*w/2-.008, s*w/2+.008, v, v+h/3.6, -d/2, d/2, .003)
        for a in (-1, 1):
            for c in (-1, 1): self.b('b98654', a*(w/2-.025)-.015, a*(w/2-.025)+.015, 0, h, c*(d/2-.025)-.015, c*(d/2-.025)+.015)
        self.move(start, (x, y, z), yaw)

    def plant(self, x, y, z, pot='c27a5e', size=.5, n=11):
        r = size*.22
        self.lathe(pot, x, y, z, [(r*.68, 0), (r*.72, .01), (r*.95, r*1.35), (r*1.06, r*1.36), (r*1.06, r*1.62), (r*.94, r*1.62), (r*.9, r*1.45)], 16)
        self.lathe('@soil', x, y+r*1.46, z, [(r*.92, 0), (0, .01)], 12)
        for k in range(n):
            t, lean = k*2.4, .35+.65*(k % 4)/3
            tip, wide = size*(.95-.32*lean)*self.rng.uniform(.85, 1.1), size*.085
            rows = []
            for j in range(5):
                v = j/4
                out, up = r*.2+size*.52*lean*v**1.35, r*1.45+tip*(v-.38*lean*v*v)
                w = wide*sin((.08+.92*v)*3.05)**.8 if v < 1 else .002
                mid = (x+out*cos(t), y+up, z+out*sin(t))
                side = (-sin(t), 0, cos(t))
                n_ = unit((-cos(t)*(.25+v*lean), 1, -sin(t)*(.25+v*lean)))
                rows.append([(tuple(a+b*w*s for a, b in zip(mid, side)), n_, (s, v), .78+.22*v) for s in (-1, 1)])
            colour = self.rng.choice(('4f6e33', '6d8a3c', '35502a', '758a62'))
            self.grid('ShopPaint', colour, rows)
            self.grid('ShopPaint', '35502a', [[(p, tuple(-c for c in q), uv, sh) for p, q, uv, sh in row] for row in rows], True)

    def flowers(self, x, y, z, r, h, leaves, heads, colours, seed=0, green=('4f6e33', '6d8a3c', '8fa64b', '35502a')):
        """A clump: bent leaves round the foot, and stems over them with five petals each."""
        rng = Random(seed)
        for k in range(leaves):
            t, out, tip, wide = k*2.4+rng.uniform(-.3, .3), r*rng.uniform(.55, 1.1), h*rng.uniform(.5, .82), r*.2
            side, rows = (-sin(t)*wide, 0, cos(t)*wide), []
            for v, w in ((0, .5), (.55, 1), (1, .04)):
                mid = (x+out*v*v**.3*cos(t), y+tip*(v-.28*v*v), z+out*v*v**.3*sin(t))
                rows.append([(tuple(a+b*w*s for a, b in zip(mid, side)), unit((-.5*cos(t), 1, -.5*sin(t))), (s, v), .74+.26*v) for s in (-1, 1)])
            c = green[k % len(green)]
            self.grid('ShopPaint', c, rows); self.grid('ShopPaint', c, [[(p, tuple(-a for a in q), uv, sh*.85) for p, q, uv, sh in row] for row in rows], True)
        for k in range(heads):
            t, out = k*2.4+1.1, r*(.25+.6*((k*5) % 7)/7)
            hx, hy, hz = x+out*cos(t), y+h*rng.uniform(.78, 1.05), z+out*sin(t)
            self.pipe('6d8a3c', [(x+out*.3*cos(t), y, z+out*.3*sin(t)), (hx, hy, hz)], r*.018+.002, 3, 'ShopPaint')
            p, start, c = rng.uniform(.9, 1.2)*.036, self.mark(), colours[k % len(colours)]
            for j in range(5):
                a = j*tau/5
                u, w = (cos(a), sin(a)), (-sin(a), cos(a))
                at = lambda d, e, up: (u[0]*d+w[0]*e, up, u[1]*d+w[1]*e)
                row = [[(at(.15*p, -.2*p, .1*p), (0, 1, 0), (0, 0), .9), (at(.15*p, .2*p, .1*p), (0, 1, 0), (1, 0), .9)], [(at(p*.75, -.5*p, .42*p), (0, 1, 0), (0, 1), 1), (at(p*.75, .5*p, .42*p), (0, 1, 0), (1, 1), 1)], [(at(p*1.15, -.16*p, .36*p), (0, 1, 0), (0, 1), 1), (at(p*1.15, .16*p, .36*p), (0, 1, 0), (1, 1), 1)]]
                self.grid('ShopPaint', c, row); self.grid('ShopPaint', c, [[(q, n_, uv, .85) for q, n_, uv, _ in r_] for r_ in row], True)
            self.lathe('f5d77c' if c != 'f5d77c' else 'b98654', 0, .1*p, 0, [(.3*p, 0), (.22*p, .2*p), (0, .26*p)], 6)
            self.move(start, (hx, hy, hz), t, -.9 if sin(t) < .3 else -.3)

    def flat(self, cell, x, z, w, d, yaw=0, y=None, edge='74261c', high=.007):
        """A rug or a mat: a picture lying on the floor, a thin edge under it."""
        start = self.mark()
        self.b(edge, -w/2, w/2, 0, high, -d/2, d/2)
        self.face(cell, (0, high+.001, 0), tau/2, w, d, 'ShopPaint', tau/4)
        self.move(start, (x, FLOOR if y is None else y, z), yaw)

    def pendant(self, x, z, y, colour='2f5d50', r=.19):
        """A tin shade on its flex; the light itself is a socket of the lane's (WorkplaceShells.Lamps)."""
        self.pipe('2b2a29', [(x, y+.2, z), (x, CEILING, z)], .006, 6, 'ShopPaint')
        self.lathe('2b2a29', x, CEILING-.03, z, [(.05, 0), (.055, .03)], 12)
        self.lathe(colour, x, y, z, [(r, 0), (r*.98, .02), (r*.62, .12), (r*.3, .17), (r*.22, .22), (0, .225)], 20, 'ShopGloss')
        self.lathe('fbeeb8', x, y+.014, z, [(0, .12), (r*.55, .1), (r*.95, 0)], 20)
        self.bulb(x, y+.0, z, r*.34)

    def bulb(self, x, y, z, r):
        m = self.material('ShopGlow', .4, base='ffe9bd')
        self.glow[m] = 'ffdf9f'
        self.lathe('ffe9bd', x, y, z, [(0, 0), (r*.7, r*.25), (r, r*.9), (r*.6, r*1.7), (0, r*1.9)], 12, m)

    # ---- the file
    def write(self, contacts):
        """Like Piece.save, without paint in the corners: what has it is not drawn together with the rest of the lane."""
        path = f'public/models/shells/{self.shop}.glb'
        data = bytearray()
        g = dict(asset=dict(version='2.0', generator='Hearth fittings'), scene=0, scenes=[dict(nodes=[])], nodes=[], meshes=[], materials=[], accessors=[], bufferViews=[])
        def view(raw):
            start = len(data)
            data.extend(raw); data.extend(bytes(-len(data) % 4))
            g['bufferViews'].append(dict(buffer=0, byteOffset=start, byteLength=len(raw)))
            return len(g['bufferViews'])-1
        def accessor(values, kind, code, fmt):
            g['accessors'].append(dict(bufferView=view(struct.pack(f'<{len(values)*len(values[0])}{fmt}', *(c for row in values for c in row))), componentType=code, count=len(values), type=kind))
            if kind == 'VEC3': g['accessors'][-1].update(min=[min(c) for c in zip(*values)], max=[max(c) for c in zip(*values)])
            return len(g['accessors'])-1
        used = [m for m in self.materials if any(m in group for group in self.groups.values())]
        for name in used:
            rough, metal, alpha, _ = self.materials[name]
            # (The lane reads an untextured colour as it was picked on a screen, LaneMaterials, so it is written down that way.)
            base = [v**(1/2.2) for v in self.base_colors.get(name, (1, 1, 1))]
            pbr = dict(baseColorFactor=[*(round(v, 4) for v in base), alpha], metallicFactor=metal, roughnessFactor=rough)
            mat = dict(name=name, pbrMetallicRoughness=pbr)
            if alpha < 1: mat.update(alphaMode='BLEND', doubleSided=True)
            if name in self.glow: mat['emissiveFactor'] = [round((c/255)**2.2, 4) for c in bytes.fromhex(self.glow[name])]
            if name in ('ShopPaint', 'ShopGloss', 'ShopMetal'):
                if 'textures' not in g:
                    g['images'] = [dict(bufferView=view(SHEET), mimeType='image/png', name='shop-sheet')]
                    g['textures'] = [dict(source=0)]
                pbr['baseColorTexture'] = dict(index=0)
            g['materials'].append(mat)
        total = 0
        for name, group in self.groups.items():
            if not group: continue
            pivot, primitives = self.pivots[name], []
            for material, (vertices, indices) in group.items():
                vertices, indices = tidy(vertices, indices)
                pos, norm, uv = zip(*vertices)
                small = len(vertices) < 65535
                primitives.append(dict(attributes=dict(
                    POSITION=accessor([tuple(round(a-b, 5) for a, b in zip(p, pivot)) for p in pos], 'VEC3', 5126, 'f'),
                    NORMAL=accessor([unit(n) for n in norm], 'VEC3', 5126, 'f'), TEXCOORD_0=accessor(uv, 'VEC2', 5126, 'f')),
                    indices=accessor([(i,) for i in indices], 'SCALAR', 5123 if small else 5125, 'H' if small else 'I'), material=used.index(material)))
                total += len(indices)//3
            g['scenes'][0]['nodes'].append(len(g['nodes']))
            g['nodes'].append(dict(name=name, mesh=len(g['meshes']), translation=pivot))
            g['meshes'].append(dict(primitives=primitives))
        g['buffers'] = [dict(byteLength=len(data))]
        meta = json.dumps(g, separators=(',', ':')).encode()
        meta += b' '*(-len(meta) % 4)
        (ROOT/path).write_bytes(struct.pack('<4s4I', b'glTF', 2, 28+len(meta)+len(data), len(meta), 0x4e4f534a)+meta+struct.pack('<I4s', len(data), b'BIN\0')+data)
        (ROOT/path).with_suffix('.model.json').write_text(json.dumps({
            'class': 'building', 'source': 'art/fittings/shops.py', 'stem': f'shells/{self.shop}', 'contacts': contacts,
            'moving_parts': [n for n in self.groups if self.groups[n] and n != 'floor_slab'], 'far': 'HomeCopies'}, indent=2)+'\n')
        by = {n: sum(len(tidy(v, i)[1])//3 for v, i in group.values()) for n, group in self.groups.items() if group}
        print(path, total, 'triangles,', len(used), 'materials;', ', '.join(f'{n} {t}' for n, t in sorted(by.items(), key=lambda a: -a[1])[:8]))


def clear(u0, u1, v0, v1, holes):
    """The rectangle without its openings."""
    cuts = sorted({v0, v1} | {v for h in holes for v in h[2:] if v0 < v < v1})
    for a, b in zip(cuts, cuts[1:]):
        at = u0
        for h in sorted(h for h in holes if h[2] < b-1e-6 and h[3] > a+1e-6):
            if h[0] > at: yield at, min(h[0], u1), a, b
            at = max(at, h[1])
        if at < u1: yield at, u1, a, b


def tidy(vertices, indices):
    """Without the triangles that have no area (tips, poles), and what only they used."""
    keep = []
    for k in range(0, len(indices), 3):
        a, b, c = (vertices[i][0] for i in indices[k:k+3])
        n = cross(tuple(q-p for p, q in zip(a, b)), tuple(q-p for p, q in zip(a, c)))
        if sum(v*v for v in n) > 1e-17: keep.extend(indices[k:k+3])
    new = {old: i for i, old in enumerate(dict.fromkeys(keep))}
    return [vertices[old] for old in new], [new[i] for i in keep]
