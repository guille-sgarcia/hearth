"""The one sheet every workplace shares (shopkit.py): 1024 x 1024, drawn here, no photographs.

The top eighth holds the plain paints, each a strip that runs from lit (top) to shaded (foot). Below it are 7 rows of 8
cells of 128 pixels, half a metre each unless CELLS says otherwise. Neighbours in a row are alike, as they run together far off."""
import struct
import zlib
from math import sin, cos, pi, hypot, atan2
from random import Random

SIZE, CELL, GUTTER = 1024, 128, 3
# The paints. A colour that is not here is drawn with the nearest.
PAINTS = '''
f6f1e4 efe7d3 e8dfca dcd2bb cfc6b2 b9b0a0 9c9488 7c766c 5d5952 403d39 2b2a29 191a1b ffffff e9eef0 cfd8db a9b5ba
f4e3bd ecd09a e0b56d cf9a4d b98654 a5724a 8a5c37 6f4629 54341f 3b2416 f2d8ae d9a561 c17f3b 9a5a28 7a4320 4d2a16
c9462f b23a2a 93301f 74261c e07a5a f0a58a 5b1f1a f7d9cb e8b93c d79a22 f5d77c fbeeb8 8fa64b 6d8a3c 4f6e33 35502a
2f5d50 3f7565 5b8f7e 8ab3a3 b5d0c4 dcebe4 24473f 173029 234a63 346a86 5690ab 8db9cb c3dde6 1b3245 2c3f4f 47596a
6b4a78 8d6a9a b596c0 4a3054 d8c5dc c56d84 e6a9b8 f5dbe0 d3482f ff7a2e ffb04a ffe08a 3d4a3c 5d6b56 84907a aab39f
5b6670 768390 95a1ab b6bfc6 d6dbde 3a424a 262c32 c9a15a a47a35 7a5826 e3c98e 4b3b2b 695743 87745c a69477 c4b596
c7d3cd 9fb5ad 7d9a92 e5ece8 f0f4f2 b7c6d2 8fa2b5 6a7d94 a8b89a c8d4b8 dfe6d2 758a62 b0564a d98d7f 8d3b35 ead2c8
b86950 c27a5e a85c45 cf8c70 93503d d9b8a0 e9d8c4 806a58 66605a 4e4a46 8c8882 b2aea7 d1cdc4 3f5a4c 628a74 9bbfa4'''.split()
assert len(PAINTS) == 128 == len(set(PAINTS))
CELLS = {}


def rgb(c):
    return tuple(bytes.fromhex(c))


def paint(c):
    """The strip (left, right, top, foot) of the nearest paint, in UV."""
    r = rgb(c)
    i = PAINTS.index(c) if c in PAINTS else min(range(128), key=lambda k: sum((a-b)**2 for a, b in zip(r, rgb(PAINTS[k]))))
    x, y = i % 64*16+8, i//64*64
    return x/SIZE, (y+5)/SIZE, (y+59)/SIZE


class Sheet:
    def __init__(self):
        self.data = bytearray(SIZE*SIZE*3)
        self.at = 0, 0
        self.w = CELL

    def px(self, x, y, c):
        if 0 <= x < self.w and 0 <= y < CELL:
            i = ((self.at[1]+y)*SIZE+self.at[0]+x)*3
            self.data[i:i+3] = bytes(min(255, max(0, int(v))) for v in c)

    def get(self, x, y):
        i = ((self.at[1]+y)*SIZE+self.at[0]+x)*3
        return self.data[i:i+3]

    def rect(self, x, y, w, h, c):
        c = rgb(c) if isinstance(c, str) else c
        for j in range(max(0, int(y)), min(CELL, int(y+h))):
            for i in range(max(0, int(x)), min(self.w, int(x+w))): self.px(i, j, c)

    def disc(self, x, y, r, c, squash=1.):
        c = rgb(c) if isinstance(c, str) else c
        for j in range(int(y-r*squash)-1, int(y+r*squash)+2):
            for i in range(int(x-r)-1, int(x+r)+2):
                if hypot(i-x, (j-y)/squash) <= r: self.px(i, j, c)

    def line(self, x0, y0, x1, y1, c, r=1.):
        n = int(max(abs(x1-x0), abs(y1-y0))*1.5)+1
        for k in range(n+1): self.disc(x0+(x1-x0)*k/n, y0+(y1-y0)*k/n, r, c)

    def text(self, x, y, size, words, c, r=.8, gap=.26):
        for ch in words:
            for a, b, d, e in LETTERS.get(ch, ()):
                self.line(x+a*size, y+(1-b)*size, x+d*size, y+(1-e)*size, c, r)
            x += (WIDTH.get(ch, .6)+gap)*size
        return x

    def each(self, f):
        for y in range(CELL):
            for x in range(self.w): self.px(x, y, f(x, y))


# Strokes in a box one high.
LETTERS = {
    'A': [(0,0,.32,1),(.32,1,.64,0),(.12,.36,.52,.36)], 'B': [(0,0,0,1),(0,1,.45,1),(.45,1,.55,.76),(.55,.76,.42,.53),(0,.53,.42,.53),(.42,.53,.6,.27),(.6,.27,.45,0),(.45,0,0,0)],
    'C': [(.58,.82,.42,1),(.42,1,.16,1),(.16,1,0,.76),(0,.76,0,.24),(0,.24,.16,0),(.16,0,.42,0),(.42,0,.58,.18)],
    'D': [(0,0,0,1),(0,1,.36,1),(.36,1,.6,.74),(.6,.74,.6,.26),(.6,.26,.36,0),(.36,0,0,0)], 'E': [(0,0,0,1),(0,1,.54,1),(0,.52,.44,.52),(0,0,.54,0)],
    'F': [(0,0,0,1),(0,1,.54,1),(0,.52,.42,.52)], 'G': [(.58,.82,.42,1),(.42,1,.16,1),(.16,1,0,.76),(0,.76,0,.24),(0,.24,.16,0),(.16,0,.42,0),(.42,0,.6,.2),(.6,.2,.6,.46),(.6,.46,.36,.46)],
    'H': [(0,0,0,1),(.6,0,.6,1),(0,.52,.6,.52)], 'I': [(.06,0,.06,1)], 'J': [(.44,1,.44,.2),(.44,.2,.3,0),(.3,0,.12,0),(.12,0,0,.18)],
    'K': [(0,0,0,1),(.56,1,0,.4),(.18,.58,.58,0)], 'L': [(0,0,0,1),(0,0,.5,0)], 'M': [(0,0,.06,1),(.06,1,.36,.3),(.36,.3,.66,1),(.66,1,.72,0)],
    'N': [(0,0,0,1),(0,1,.6,0),(.6,0,.6,1)], 'O': [(.18,0,.46,0),(.46,0,.64,.26),(.64,.26,.64,.74),(.64,.74,.46,1),(.46,1,.18,1),(.18,1,0,.74),(0,.74,0,.26),(0,.26,.18,0)],
    'P': [(0,0,0,1),(0,1,.42,1),(.42,1,.58,.76),(.58,.76,.42,.48),(.42,.48,0,.48)], 'R': [(0,0,0,1),(0,1,.42,1),(.42,1,.58,.76),(.58,.76,.42,.5),(.42,.5,0,.5),(.26,.5,.58,0)],
    'S': [(.54,.84,.4,1),(.4,1,.15,1),(.15,1,.01,.8),(.01,.8,.08,.6),(.08,.6,.48,.42),(.48,.42,.56,.22),(.56,.22,.42,0),(.42,0,.14,0),(.14,0,0,.16)],
    'T': [(0,1,.62,1),(.31,0,.31,1)], 'U': [(0,1,0,.24),(0,.24,.16,0),(.16,0,.44,0),(.44,0,.6,.24),(.6,.24,.6,1)], 'V': [(0,1,.31,0),(.31,0,.62,1)],
    'W': [(0,1,.2,0),(.2,0,.42,.72),(.42,.72,.64,0),(.64,0,.84,1)], 'Y': [(0,1,.3,.5),(.6,1,.3,.5),(.3,.5,.3,0)], 'Z': [(0,1,.56,1),(.56,1,0,0),(0,0,.56,0)],
    '1': [(.05,.8,.2,1),(.2,1,.2,0)], '2': [(0,.8,.14,1),(.14,1,.42,1),(.42,1,.54,.76),(.54,.76,0,0),(0,0,.56,0)], '3': [(0,1,.5,1),(.5,1,.24,.58),(.24,.58,.54,.3),(.54,.3,.36,0),(.36,0,0,.1)],
    '4': [(.4,0,.4,1),(.4,1,0,.3),(0,.3,.56,.3)], '5': [(.5,1,.06,1),(.06,1,.02,.56),(.02,.56,.4,.6),(.4,.6,.54,.3),(.54,.3,.36,0),(.36,0,0,.08)], '-': [(.05,.5,.4,.5)],
    '0': [(.16,0,.4,0),(.4,0,.54,.26),(.54,.26,.54,.74),(.54,.74,.4,1),(.4,1,.16,1),(.16,1,0,.74),(0,.74,0,.26),(0,.26,.16,0)], '7': [(0,1,.54,1),(.54,1,.18,0)],
    '6': [(.5,.9,.32,1),(.32,1,.12,.86),(.12,.86,0,.5),(0,.5,0,.24),(0,.24,.15,0),(.15,0,.4,0),(.4,0,.54,.28),(.54,.28,.4,.54),(.4,.54,.14,.54),(.14,.54,0,.34)],
    '8': [(.14,.54,.02,.76),(.02,.76,.15,1),(.15,1,.4,1),(.4,1,.53,.76),(.53,.76,.41,.54),(.41,.54,.14,.54),(.14,.54,0,.28),(0,.28,.14,0),(.14,0,.41,0),(.41,0,.55,.28),(.55,.28,.41,.54)],
    '9': [(.04,.1,.22,0),(.22,0,.42,.14),(.42,.14,.54,.5),(.54,.5,.54,.76),(.54,.76,.39,1),(.39,1,.14,1),(.14,1,0,.72),(0,.72,.14,.46),(.14,.46,.4,.46),(.4,.46,.54,.66)]}
WIDTH = {'W': .84, 'M': .72, 'I': .12, '1': .28, ' ': .34, 'O': .64, 'A': .64, '-': .45, 'L': .5, 'J': .44}


def mix(a, b, t):
    return tuple(p+(q-p)*t for p, q in zip(a, b))


def draw():
    s = Sheet()
    rng = Random(4)
    for i, c in enumerate(PAINTS):
        for y in range(64):
            k = 1-.5*max(0, min(1, (y-5)/54))
            # (Shade is warm: less is lost of the red than of the blue.)
            row = bytes(min(255, int(v*k**p)) for v, p in zip(rgb(c), (.92, 1, 1.05)))*16
            at = ((i//64*64+y)*SIZE+i % 64*16)*3
            s.data[at:at+48] = row
    spot = [0]

    def cell(name, metres=.5, wide=1):
        if spot[0] % 8+wide > 8: spot[0] += 8-spot[0] % 8
        x, y = spot[0] % 8*CELL, CELL+spot[0]//8*CELL
        spot[0] += wide
        assert y < SIZE, name
        s.at, s.w = (x, y), CELL*wide
        CELLS[name] = (x, y, CELL*wide, CELL, metres)

    def noise(n, period=128):
        """Smooth, tiling, -1..1: few waves, so it costs little to draw."""
        waves = [(rng.randint(-n, n), rng.randint(-n, n), rng.uniform(0, 2*pi)) for _ in range(5)]
        return lambda x, y: sum(sin((a*x+b*y)*2*pi/period+c) for a, b, c in waves)/3.2

    def timber(name, base, dark, planks, joint=.45, metres=.5):
        cell(name, metres)
        waves, a, b = noise(3), rgb(base), rgb(dark)
        tones = [rng.uniform(0, .42) for _ in range(planks)]
        shift = [rng.randint(0, 127) for _ in range(planks)]
        tall = 128/planks
        def f(x, y):
            k = min(planks-1, int(y/tall))
            u, v = x+shift[k], y-k*tall
            # Long lines that wander with the board, closer toward its edges.
            g = sin((v*.62+5*sin(u*2*pi/128+k)+3*waves(u, y))*.95)*.5+sin(v*2.7+2*waves(u, k*31))*.28
            t = tones[k]+.17*g+.1*waves(u*3 % 128, y)
            col = mix(a, b, max(0, min(1, t+.15)))
            return mix(col, (18, 10, 5), joint) if planks > 1 and v < 1.4 else col
        s.each(f)
    timber('oak', 'c69560', '8f5d33', 4)
    timber('board', 'cf9f68', '99683c', 1)
    timber('pine', 'dfbd86', 'b28650', 3)
    timber('walnut', '7d5434', '452a18', 4)
    timber('dark', '6f4a2e', '3b2415', 1)
    timber('butcher', 'dcb37a', 'a8773f', 9, .22)
    cell('wicker', .25)
    def weave(x, y):
        i, j = x//16, y//8
        u, v = x % 16/16, y % 8/8
        k = (.55+.45*sin(pi*u)*sin(pi*v)) if (i+j) % 2 else (.5+.35*sin(pi*v))
        return mix((74, 44, 20), (214, 165, 97), k)
    s.each(weave)
    cell('burlap', .5)
    n = noise(4)
    s.each(lambda x, y: mix((206, 178, 128), (164, 132, 84), .35+.22*((x ^ y) & 1)+.2*((x//2+y//2) % 2)+.16*n(x, y)))
    s.text(20, 34, 24, 'FLOUR', (92, 52, 32), 1.7, .22)
    s.line(18, 68, 110, 68, (92, 52, 32), 1)
    for k in range(7):
        for d in (-1, 1): s.line(64, 112-k*5, 64+d*9, 106-k*5, (92, 52, 32), 1.2)
    s.line(64, 120, 64, 78, (92, 52, 32), .9)

    # ---- bread and cakes
    def crust(name, light, dark, flour, cuts):
        cell(name, .3)
        n, m, a, b = noise(5), noise(13), rgb(light), rgb(dark)
        def f(x, y):
            t = .45+.3*n(x, y)+.12*m(x, y)
            col = mix(a, b, max(0, min(1, t)))
            k = (x+6*sin(y*.1)) % 32 if cuts else 99
            if k < 7: col = mix((246, 222, 172), col, abs(k-3.5)/3.5*.6)
            return mix(col, (250, 241, 222), flour*max(0, m(x+40, y)+n(y, x)*.6))
        s.each(f)
    crust('crust', 'dc9a4c', 'a45f26', .45, True)
    crust('bun', 'd98f3e', 'ae6526', .05, False)
    crust('rye', '8a5730', '55321c', .55, True)
    cell('tart', .25)
    s.each(lambda x, y: (224, 176, 104))
    s.disc(64, 64, 62, 'd19a52'); s.disc(64, 64, 55, 'f3d78f')
    for ring, count, c in ((46, 14, 'b3273a'), (31, 9, '3c4a8a'), (17, 5, 'd8402f'), (0, 1, '6d8a3c')):
        for k in range(count):
            x, y = 64+ring*cos(k*2*pi/count), 64+ring*sin(k*2*pi/count)
            s.disc(x, y, 8.5, mix(rgb(c), (0, 0, 0), .25)); s.disc(x-1, y-1, 7, c); s.disc(x-3, y-3, 1.8, mix(rgb(c), (255, 255, 255), .6))
    cell('cake', .25)
    for y, h, c in ((0, 20, 'f7ecd6'), (20, 30, 'e0ab62'), (50, 9, 'c23b4b'), (59, 6, 'f7ecd6'), (65, 30, 'dca55c'), (95, 9, 'c23b4b'), (104, 24, 'd9a05a')): s.rect(0, y, 128, h, c)
    for _ in range(260): s.px(rng.randrange(128), rng.choice((rng.randint(22, 48), rng.randint(67, 93), rng.randint(106, 126))), (176, 118, 58))
    for k in range(16): s.disc(k*8+4, 19, 4.4, 'f7ecd6')
    cell('icing', .25)
    s.each(lambda x, y: mix((250, 234, 226), (228, 168, 176), .5+.5*sin(x*.196)*sin(y*.196)))
    for k in range(70): s.line(*(lambda a, b, t: (a, b, a+4*cos(t), b+4*sin(t)))(rng.randint(4, 124), rng.randint(4, 124), rng.uniform(0, 3)), rng.choice(('c9462f','5690ab','e8b93c','6d8a3c')), .9)
    cell('dough', .5)
    n, m = noise(3), noise(9)
    s.each(lambda x, y: mix((246, 232, 202), (226, 203, 160), .4+.35*n(x, y)+.15*m(x, y)))
    cell('ember', .5)
    n, m = noise(5), noise(14)
    def ember(x, y):
        h = max(0, min(1, .5+.45*n(x, y)+.25*m(x, y)+(y-70)/120))
        return mix((38, 16, 10), (226, 74, 18), h*1.6) if h < .62 else mix((226, 74, 18), (255, 214, 110), (h-.62)*2.6)
    s.each(ember)

    # ---- floors, walls
    def tiles(name, n_, colours, joint, metres, gap=1.6, pick=None):
        cell(name, metres)
        size = 128/n_
        blot = noise(4)
        tone = {(i, j): rng.uniform(-9, 9) for i in range(n_) for j in range(n_)}
        def f(x, y):
            i, j = int(x/size), int(y/size)
            u, v = x-i*size, y-j*size
            if u < gap or v < gap: return rgb(joint)
            c = rgb(colours[(pick(i, j) if pick else i+j) % len(colours)])
            lip = 10 if u < gap+1.4 or v < gap+1.4 else -9 if u > size-1.6 or v > size-1.6 else 0
            return tuple(p+tone[i, j]+lip+5*blot(x, y) for p in c)
        s.each(f)
    tiles('terracotta', 4, ('c98a66','bd7a57','c48360'), '8d6a55', 1., pick=lambda i, j: i*3+j*5+i*j)
    tiles('chequer', 4, ('efe6d2','6f8f84'), 'b7ab97', 1.)
    tiles('whitetile', 4, ('f4f1e8',), 'c9c4b8', .5, 1.8)
    tiles('sagetile', 4, ('a9c4b8',), 'dfe6df', .5, 1.8)
    tiles('lino', 2, ('d5ddd2','cad4c9'), 'c0cabf', 1., 1.)
    for i in range(3):
        for j in range(3): s.disc(i*64, j*64, 7, '7fa396')
    cell('setts', 1.)
    n = noise(4)
    def setts(x, y):
        j = y//32
        u, v = (x+16*(j % 2)) % 32, y % 32
        return (118, 110, 98) if u < 2 or v < 2 else tuple(c+8*n(x, y)+(7 if u < 5 or v < 5 else 0)+((x+16*(j % 2))//32*13+j*7) % 17-8 for c in (182, 172, 156))
    s.each(setts)
    cell('marble', .5)
    n = noise(3)
    s.each(lambda x, y: mix((238, 236, 231), (176, 176, 178), max(0, 1-abs(sin((x+y*.6)*.049+1.9*n(x, y)))*7)*.7))
    cell('steel', .5)
    lines = [rng.uniform(-9, 9) for _ in range(128)]
    s.each(lambda x, y: (188+lines[y]+3*sin(x*.05), 195+lines[y]+3*sin(x*.05), 199+lines[y]+3*sin(x*.05)))

    # ---- cloth
    def cloth(name, f, metres=.5):
        cell(name, metres)
        s.each(lambda x, y: tuple(c*(.93+.07*((x+y) % 2)) for c in f(x, y)))
    cloth('awning', lambda x, y: rgb('b8402f') if x//32 % 2 else rgb('f5ead2'), 1.)
    cloth('awninggreen', lambda x, y: rgb('3f7565') if x//32 % 2 else rgb('f2ecdc'), 1.)
    cloth('towel', lambda x, y: rgb('346a86') if y % 42 in (4, 5, 6, 7, 10, 11) else rgb('f4f0e6'))
    cloth('gingham', lambda x, y: mix(rgb('f6f1e4'), rgb('b23a2a'), .42*((x//12 % 2)+(y//12 % 2))))
    cloth('curtain', lambda x, y: mix(rgb('b9d2c6'), rgb('7fa797'), .5+.42*sin(x*2*pi/25.6)))
    cloth('teal', lambda x, y: tuple(c+5*((x//3+y//3) % 2) for c in rgb('3f7f7a')))

    # ---- papers
    def paper(name, ground='f5eedc', metres=.5, wide=1):
        cell(name, metres, wide)
        s.rect(0, 0, s.w, 128, ground)
    paper('menu', '28332f', 1., 2)
    n = noise(3)
    s.each(lambda x, y: tuple(c+6*n(x, y) for c in (41, 52, 48)))
    chalk, warm = (236, 232, 218), (240, 199, 116)
    s.text(66, 8, 18, 'TODAY', warm, 1.4); s.line(20, 34, 236, 34, chalk, .7)
    for k, (word, price) in enumerate((('COTTAGE LOAF', '3'), ('RYE', '4'), ('BUNS', '1'), ('PEAR TART', '5'), ('SEED CAKE', '4'))):
        s.text(20, 43+k*16, 9, word, chalk, .7, .34); s.text(222, 43+k*16, 9, price, warm, .8)
        for d in range(150, 214, 7): s.px(d, 51+k*16, chalk)
    paper('eyechart', 'fbf8ef', .5)
    for row, (size, words) in enumerate(((26, 'E'), (18, 'F P'), (13, 'T O Z'), (9, 'L P E D'), (7, 'P E C F D'), (5, 'E D F C Z P'))):
        wide = sum((WIDTH.get(c, .6)+.26)*size for c in words)-.26*size
        s.text(64-wide/2, (5, 37, 60, 78, 92, 104)[row], size, words, (26, 28, 30), max(.6, size*.075))
    s.rect(14, 114, 100, 2, 'b23a2a'); s.rect(14, 119, 100, 2, '3f7565')
    paper('body', 'f2e7cf', .5)
    s.rect(4, 4, 120, 15, '346a86'); s.text(36, 7, 8, 'THE BODY', (246, 241, 228), .8)
    skin, bone = 'd98d7f', 'f6f1e4'
    s.disc(64, 33, 9, skin); s.rect(52, 42, 24, 36, skin)
    for d in (-1, 1):
        s.line(64+d*12, 46, 64+d*26, 76, skin, 3.6); s.line(64+d*6, 78, 64+d*9, 120, skin, 4.6)
        s.line(64+d*12, 46, 64+d*26, 76, bone, .9); s.line(64+d*6, 78, 64+d*9, 120, bone, 1.1)
    s.line(64, 42, 64, 78, bone, 1.2)
    for k in range(5): s.line(55, 47+k*5, 73, 47+k*5, bone, .8)
    s.disc(60, 52, 3.6, 'b23a2a')
    for k in range(6): s.rect(88 if k % 2 else 8, 32+k*14, 30, 2, '47596a'); s.rect(88 if k % 2 else 8, 36+k*14, 20, 1, '95a1ab')
    paper('handwash', 'e5ece8', .5)
    s.rect(0, 0, 128, 24, '3f7565'); s.text(10, 6, 11, 'WASH HANDS', (246, 241, 228), 1)
    for k in range(6):
        x, y = 23+k % 3*41, 48+k//3*46
        s.disc(x, y, 16, 'ffffff'); s.disc(x-3, y+2, 6, 'd98d7f'); s.disc(x+4, y+1, 6, 'e6a9b8'); s.disc(x+(k-2)*2, y-8, 3, '5690ab')
    paper('wheat', 'f2dfb4', .5)
    s.disc(64, 50, 36, 'e0a53c')
    for d in (-22, 0, 22):
        s.line(64+d, 118, 64+d*.7, 30, '7a5826', 1.2)
        for k in range(8):
            for e in (-1, 1): s.disc(64+d*(1-.3*(1-k/8))+e*4, 32+k*7, 3.4, 'a47a35')
    s.text(25, 108, 13, 'BREAD', rgb('74261c'), 1.6)
    paper('calendar', 'fbf8ef', .5)
    s.rect(0, 0, 128, 34, 'b23a2a'); s.text(34, 10, 15, 'LANE', (246, 241, 228), 1.4)
    for k in range(30): s.rect(8+k % 7*16.5, 44+k//7*16, 11, 10, 'e8b93c' if k == 17 else 'dcd2bb')
    paper('leaflets', 'dcd2bb', .5)
    for j in range(3):
        for i in range(4):
            s.rect(3+i*32, 3+j*43, 27, 35, rng.choice(('3f7565','b0564a','346a86','d79a22','8ab3a3'))); s.rect(7+i*32, 8+j*43, 19, 5, 'fbf8ef')
            for k in range(3): s.rect(7+i*32, 20+j*43+k*5, 14+k, 2, 'f5dbe0')
            s.rect(0, 36+j*43, 128, 4, '87745c')
    paper('form', 'fffdf6', .3)
    s.rect(8, 8, 60, 8, '47596a')
    for k in range(10): s.rect(8, 24+k*10, 70+(k*37) % 44, 2, '95a1ab')
    s.rect(94, 6, 22, 22, 'b0564a')
    paper('tickets', 'f6f1e4', .25)
    for j in range(4):
        s.rect(0, j*32, 128, 3, '74261c'); s.text(12, j*32+9, 15, ('RYE 4','BUN 1','TART 5','LOAF 3')[j], (60, 30, 22), 1.3)
    cell('bottles', .5)
    s.rect(0, 0, 128, 128, 'e5ece8')
    for j in range(3):
        x = 2
        while x < 120:
            w, h, c = rng.randint(8, 15), rng.randint(20, 34), rng.choice(('7a4320','8a5c37','2f5d50','e9eef0','346a86','b5d0c4','c17f3b'))
            s.rect(x, 39+j*42-h, w, h, c); s.rect(x+w*.28, 36+j*42-h-3, w*.45, 6, '403d39'); s.rect(x, 39+j*42-h*.62, w, h*.36, 'fbf8ef'); s.rect(x+2, 39+j*42-h*.5, w-4, 1, 'b0564a')
            x += w+rng.randint(1, 4)
        s.rect(0, 39+j*42, 128, 3, '9fb5ad')
    cell('spines', .5)
    for j in range(2):
        x = 0
        while x < 128:
            w, h, c = rng.randint(5, 12), rng.randint(44, 58), rng.choice(('93301f','2f5d50','234a63','d79a22','6b4a78','e0cfa6','7a4320','47596a'))
            s.rect(x, 62+j*64-h, w, h, c); s.rect(x, 62+j*64-h, 1, h, '191a1b')
            for k in (.18, .74): s.rect(x+1, 62+j*64-h*(1-k), w-1, 2, 'e0b56d')
            x += w
        s.rect(0, 62+j*64, 128, 2, '3b2416')
    cell('keys', .25)
    s.rect(0, 0, 128, 128, '3b2416')
    for j in range(4):
        for i in range(5): s.disc(15+i*24.5, 17+j*31, 10, 'a47a35'); s.disc(15+i*24.5, 16+j*31, 8, 'f6f1e4' if i < 4 else 'b23a2a'); s.rect(13+i*24.5, 13+j*31, 4, 7, '2b2a29' if i < 4 else 'f6f1e4')
    cell('dial', .3)
    s.rect(0, 0, 128, 128, 'f6f1e4')
    for k in range(60): s.disc(64+54*cos(k*pi/30), 64+54*sin(k*pi/30), 3 if k % 5 == 0 else 1, '2b2a29')
    s.line(64, 64, 64+26*cos(-.6), 64+26*sin(-.6), '2b2a29', 2.6); s.line(64, 64, 64+42*cos(-2.2), 64+42*sin(-2.2), '2b2a29', 1.8); s.disc(64, 64, 4, 'b23a2a')
    cell('soil', .3)
    n = noise(11)
    s.each(lambda x, y: mix((84, 58, 38), (46, 30, 20), .5+.5*n(x, y)))
    cell('leaf', .3)
    n = noise(6)
    s.each(lambda x, y: mix((104, 142, 66), (52, 92, 46), .5+.4*n(x, y)+(.25 if abs(y-64) < 3 else 0)))

    cell('rug', 1.)
    def rug(x, y):
        e = min(x, y, 127-x, 127-y)
        if e < 4: return rgb('e8dfca')
        if e < 11: return rgb('74261c')
        if e < 14: return rgb('e8dfca')
        # Stepped diamonds on navy, their edges cut as a loom cuts them.
        u, v = (x//3*3+1.5) % 64-32, (y//3*3+1.5) % 64-32
        d = abs(u)+abs(v)
        c = 'e8dfca' if d < 6 else 'b23a2a' if d < 16 else 'e8dfca' if d < 20 else '234a63' if d < 27 else 'd79a22' if d < 30 else '1b3245'
        return tuple(k*(.9+.1*(y % 2)) for k in rgb(c))
    s.each(rug)
    cell('coir', .5)
    n = noise(12)
    s.each(lambda x, y: mix((134, 98, 58), (96, 66, 38), .5+.3*n(x, y)+.25*((x ^ y) & 1)))
    cell('notices', .6)
    n = noise(12)
    s.each(lambda x, y: mix((196, 148, 96), (164, 116, 70), .5+.5*n(x, y)))
    for x, y, w, h, c, pin in ((6, 8, 40, 54, 'fffdf6', 'b23a2a'), (54, 6, 30, 38, 'f5d77c', '2f5d50'), (92, 10, 30, 30, 'c3dde6', 'b23a2a'), (54, 52, 42, 30, 'ead2c8', '234a63'), (8, 72, 32, 46, 'c8d4b8', 'b23a2a'), (48, 90, 34, 30, 'fffdf6', '2f5d50'), (102, 50, 20, 66, 'fbf8ef', 'd79a22')):
        s.rect(x+2, y+2, w, h, '7a5826'); s.rect(x, y, w, h, c); s.rect(x+4, y+7, w*.6, 3, '47596a')
        for k in range(int((h-16)/5)): s.rect(x+4, y+14+k*5, w-8-(k*7) % 9, 1, '768390')
        s.disc(x+w/2, y+2, 2.4, pin)

    # ---- the school's: a board that has been written on, the lane as a map; what the stall has on today
    paper('blackboard', '2c3a35', 1., 2)
    n, m = noise(3), noise(9)
    # (Wiped with a dry cloth, in long strokes.)
    s.each(lambda x, y: tuple(c+5*n(x, y)+4*m(x//3, y)+6*max(0, sin(x*.05+y*.11+2*n(y, x))) for c in (43, 57, 52)))
    s.text(14, 9, 15, 'TIDE TABLES', warm, 1.3); s.line(14, 30, 138, 30, chalk, .7)
    for k, (day, high, low) in enumerate((('MON', '6 12', '12 40'), ('TUE', '7 05', '13 31'), ('WED', '7 58', '14 22'))):
        s.text(14, 40+k*17, 10, day, chalk, .75, .34); s.text(58, 40+k*17, 10, high, chalk, .75, .3); s.text(102, 40+k*17, 10, low, chalk, .75, .3)
    for x in (50, 94): s.line(x, 36, x, 88, (168, 176, 168), .5)
    # The moon draws the water: what the figures come from.
    s.disc(196, 46, 20, (96, 128, 138)); s.disc(196, 46, 14, (52, 84, 98))
    for k in range(40): s.px(196+int(26*cos(k*pi/20)), 46+int(17*sin(k*pi/20)), chalk)
    s.disc(236, 24, 7, warm); s.line(228, 29, 214, 37, chalk, .6)
    for k in range(60): s.disc(14+k*2, 106+6*sin(k*.32), .9, (132, 178, 196))
    s.text(150, 92, 13, '7 - 3', chalk, .9); s.text(212, 92, 13, '4', warm, 1.1); s.line(150, 114, 226, 114, chalk, .6)
    for y in (96, 101): s.line(194, y, 202, y, chalk, .8)
    paper('lanemap', 'e9dcbc', 1.)
    n, m = noise(3), noise(7)
    def chart(x, y):
        h = y-92-9*sin(x*.05)-6*n(x, y)
        land = mix((214, 205, 160), (172, 186, 134), .5+.5*m(x, y))
        return mix((120, 166, 178), (160, 198, 202), min(1, max(0, 1-h/16))) if h > 0 else (122, 104, 78) if h > -1.6 else land
    s.each(chart)
    s.line(4, 52, 123, 46, 'f6f1e4', 2.6); s.line(64, 49, 72, 92, 'f6f1e4', 1.8)
    for k in range(9): s.rect(8+k*13, 37-k*.5, 7, 7, ('b0564a', '346a86', '3f7565', 'd79a22')[k % 4]); s.rect(10+k*13, 58-k*.5, 7, 6, ('8a5c37', 'b0564a', '47596a')[k % 3])
    for k in range(14): s.disc(9+(k*37) % 112, 14+(k*23) % 16, 3, '628a74')
    for a, b, c, d in ((0, 0, 128, 3), (0, 125, 128, 3), (0, 0, 3, 128), (125, 0, 3, 128)): s.rect(a, b, c, d, '6f4629')
    s.disc(108, 110, 9, 'e9dcbc'); s.line(108, 103, 108, 117, '74261c', .9); s.line(101, 110, 115, 110, '74261c', .9)
    paper('broth', '28332f', .6)
    n = noise(3)
    s.each(lambda x, y: tuple(c+6*n(x, y) for c in (45, 50, 46)))
    s.text(16, 9, 20, 'BROTH', warm, 1.6); s.line(14, 35, 114, 35, chalk, .7)
    for k, (word, price) in enumerate((('BOWL', '3'), ('PIE', '4'), ('PICKLE', '1'), ('EGG', '1'))):
        s.text(14, 43+k*15, 9.5, word, chalk, .8, .34); s.text(104, 43+k*15, 9.5, price, warm, .9)
    s.line(44, 108, 84, 108, chalk, 1.1)
    for k in range(13): s.disc(46+k*3, 108+9*sin(k*pi/12), 1, chalk)
    for k in range(3): s.line(54+k*10, 103, 56+k*10, 100, chalk, .7)

    def chunk(key, data):
        return struct.pack('>I', len(data))+key+data+struct.pack('>I', zlib.crc32(key+data))
    raw = b''.join(b'\0'+bytes(s.data[y*SIZE*3:(y+1)*SIZE*3]) for y in range(SIZE))
    return b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR', struct.pack('>2I5B', SIZE, SIZE, 8, 2, 0, 0, 0))+chunk(b'IDAT', zlib.compress(raw, 9))+chunk(b'IEND', b'')


if __name__ == '__main__':
    import sys
    from pathlib import Path
    Path(sys.argv[1]).write_bytes(draw())
    print(len(CELLS), 'cells')
