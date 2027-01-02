"""The painted sheet of the Bellows: pictures, posters and plain colours in one texture, drawn here (bellows.py hangs them)."""
import struct
import zlib
from math import cos, sin, tau, hypot

SIZE = 512
DABS = ('b9503a', 'efe7d3', '3f7476', 'd9a441', '7d5231', '8a5c37', 'a5724a', '6b4327', '3b4146', '2b2f33', '8a9d8b', 'c8924a')
PARTS = {'harbour': (4, 40, 190, 124), 'orchard': (202, 40, 190, 124), 'lane': (4, 172, 116, 146), 'sail': (128, 172, 116, 146),
         'bellows': (252, 172, 116, 146), 'lift': (4, 326, 122, 176), 'rest': (134, 326, 122, 176)}


def dab(colour):
    i = DABS.index(colour)
    return (i*40+20)/SIZE, 18/SIZE


def part(name):
    """Left, right, top, bottom."""
    x, y, w, h = PARTS[name]
    return (x+.5)/SIZE, (x+w-.5)/SIZE, (y+.5)/SIZE, (y+h-.5)/SIZE


FONT = {'A': '0111010001111111000110001', 'B': '1111010001111101000111110', 'C': '0111110000100001000001111', 'D': '1111010001100011000111110', 'E': '1111110000111101000011111',
        'F': '1111110000111101000010000', 'G': '0111110000101111000101111', 'H': '1000110001111111000110001', 'I': '1111100100001000010011111', 'L': '1000010000100001000011111',
        'N': '1000111001101011001110001', 'O': '0111010001100011000101110', 'R': '1111010001111101001010001', 'S': '0111110000011100000111110', 'T': '1111100100001000010000100',
        'U': '1000110001100011000101110', 'W': '1000110001101011101110001', 'Y': '1000101010001000010000100', ' ': '0'*25}


class Sheet:
    def __init__(self): self.rows = [bytearray((239, 231, 211))*SIZE for _ in range(SIZE)]

    def area(self, name): self.x, self.y, self.w, self.h = PARTS[name]

    def fill(self, colour, inside, box=None):
        """Every dot of the picture (or of a box in it) for which inside(u, v) holds; u across and v down, in dots."""
        rgb = bytes.fromhex(colour)
        a, b, c, d = box or (0, 0, self.w, self.h)
        for v in range(max(0, int(b)), min(self.h, int(d)+1)):
            row = self.rows[self.y+v]
            for u in range(max(0, int(a)), min(self.w, int(c)+1)):
                if inside(u+.5, v+.5): row[(self.x+u)*3:(self.x+u)*3+3] = rgb

    def rect(self, colour, a, b, c, d): self.fill(colour, lambda u, v: a <= u < c and b <= v < d, (a, b, c, d))

    def disc(self, colour, x, y, r, q=None):
        q = q or r
        self.fill(colour, lambda u, v: ((u-x)/r)**2+((v-y)/q)**2 <= 1, (x-r, y-q, x+r, y+q))

    def poly(self, colour, *at):
        def inside(u, v):
            hit = False
            for (a, b), (c, d) in zip(at, at[1:]+at[:1]):
                if (b > v) != (d > v) and u < (c-a)*(v-b)/(d-b)+a: hit = not hit
            return hit
        self.fill(colour, inside, (min(a for a, _ in at), min(b for _, b in at), max(a for a, _ in at), max(b for _, b in at)))

    def line(self, colour, wide, *at):
        for (a, b), (c, d) in zip(at, at[1:]):
            span = max(1e-6, (c-a)**2+(d-b)**2)
            def inside(u, v):
                t = max(0, min(1, ((u-a)*(c-a)+(v-b)*(d-b))/span))
                return hypot(u-a-t*(c-a), v-b-t*(d-b)) <= wide/2
            self.fill(colour, inside, (min(a, c)-wide, min(b, d)-wide, max(a, c)+wide, max(b, d)+wide))

    def words(self, colour, text, y, size):
        """Across the middle."""
        x = (self.w-(len(text)*6-1)*size)/2
        for ch in text:
            for k, on in enumerate(FONT[ch]):
                if on == '1': self.rect(colour, x+k % 5*size, y+k//5*size, x+(k % 5+1)*size, y+(k//5+1)*size)
            x += 6*size


def draw():
    s = Sheet()
    for i, colour in enumerate(DABS):
        s.x, s.y, s.w, s.h = i*40, 0, 40, 36
        s.rect(colour, 0, 0, 40, 36)
    # The harbour at dusk.
    s.area('harbour')
    for k, c in enumerate(('e6b56a', 'e9a862', 'e2945a', 'cf7c55')): s.rect(c, 0, k*18, s.w, 72)
    s.disc('f6dfa6', 128, 62, 17)
    s.fill('7c6a72', lambda u, v: v > 58-9*sin(u/23)-5*sin(u/9), (0, 36, s.w, 72))
    s.rect('35676a', 0, 72, s.w, s.h)
    for k in range(9): s.rect('e9a862', 128-26+k*2.4, 76+k*5, 128+26-k*2.4, 78+k*5)
    for x, y, q in ((48, 92, 1), (92, 82, .6), (160, 88, .75)):
        s.poly('f3ead4', (x, y-46*q), (x, y-6*q), (x+24*q, y-6*q))
        s.poly('b9503a', (x-3*q, y-40*q), (x-3*q, y-6*q), (x-19*q, y-6*q))
        s.poly('5c3b25', (x-22*q, y-3*q), (x+26*q, y-3*q), (x+18*q, y+7*q), (x-14*q, y+7*q))
    s.rect('5c3b25', 0, 108, 34, 112)
    for x in (6, 18, 30): s.rect('5c3b25', x, 104, x+3, 124)
    # Orchard rows on the hills.
    s.area('orchard')
    s.rect('bcd3d2', 0, 0, s.w, s.h)
    s.disc('efe7d3', 50, 24, 24, 7); s.disc('efe7d3', 66, 20, 16, 8); s.disc('efe7d3', 146, 32, 22, 6)
    s.fill('8fae9a', lambda u, v: v > 52-10*sin(u/34+1)); s.fill('a9b968', lambda u, v: v > 70-8*sin(u/40+3.4)); s.fill('7f9a4c', lambda u, v: v > 92+6*sin(u/46))
    for row, (y, r, n) in enumerate(((74, 5, 12), (88, 8, 8), (108, 12, 5))):
        for k in range(n):
            x = (k+.5+.25*(row % 2))*s.w/n
            s.rect('5c3b25', x-r*.15, y, x+r*.15, y+r*1.3)
            s.disc('49683a', x, y-r*.3, r, r*.95); s.disc('628548', x-r*.2, y-r*.55, r*.65, r*.55)
            for a in range(5): s.disc('c9432f', x+r*.6*cos(a*1.9), y-r*.3+r*.55*sin(a*1.9), max(1, r*.13))
    # Houses of the lane, a little crooked.
    s.area('lane')
    s.rect('e3c98f', 0, 0, s.w, s.h)
    s.disc('f3ead4', 88, 28, 12)
    for x, w, top, wall, roof in ((6, 32, 62, 'b9503a', '4d565f'), (36, 26, 46, 'efe7d3', '7c3f33'), (60, 30, 66, '3f7476', '4d565f'), (88, 24, 54, 'd9a441', '7c3f33')):
        s.poly(roof, (x-3, top), (x+w/2, top-22), (x+w+3, top)); s.rect(wall, x, top, x+w, 118)
        s.rect(roof, x+w*.68, top-22, x+w*.68+5, top-6)
        for r in range(2):
            for c in range(2): s.rect('f6dfa6' if (r+c+x) % 3 else '2f4a45', x+4+c*(w-13), top+7+r*17, x+10+c*(w-13), top+16+r*17)
        s.rect('5c3b25', x+w/2-4, 102, x+w/2+4, 118)
    s.rect('8a8378', 0, 118, s.w, s.h); s.rect('c9bfa8', 0, 118, s.w, 122)
    # One boat, close to.
    s.area('sail')
    s.rect('a9c6c6', 0, 0, s.w, s.h); s.fill('2f5f66', lambda u, v: v > 104+3*sin(u/7)); s.fill('44807f', lambda u, v: v > 120+3*sin(u/9+1))
    s.poly('efe7d3', (60, 14), (60, 92), (98, 92)); s.poly('d9a441', (54, 24), (54, 92), (22, 92))
    s.line('5c3b25', 3, (57, 10), (57, 98)); s.poly('7c3f33', (18, 97), (102, 97), (88, 113), (32, 113))
    # The pair of bellows itself.
    s.area('bellows')
    s.rect('2f5558', 0, 0, s.w, s.h); s.fill('efe7d3', lambda u, v: 6 < u < s.w-6 and 6 < v < s.h-6 and not (9 < u < s.w-9 and 9 < v < s.h-9))
    s.poly('d9a441', (58, 26), (28, 62), (34, 92), (52, 106), (64, 106), (82, 92), (88, 62))
    s.poly('7d5231', (58, 36), (37, 63), (41, 87), (54, 98), (62, 98), (75, 87), (79, 63))
    for k in range(3): s.line('efe7d3', 2, (44+k*4, 70+k*9), (72-k*4, 70+k*9))
    s.disc('d9a441', 58, 56, 5); s.rect('d9a441', 53, 106, 63, 128); s.line('b9503a', 6, (44, 14), (52, 30)); s.line('b9503a', 6, (72, 14), (64, 30))
    # Two posters for the gym.
    s.area('lift')
    s.rect('d9a441', 0, 0, s.w, s.h); s.disc('efe7d3', 61, 88, 46)
    skin, dark = '9a5f3f', '2b2f33'
    s.line('3b4146', 4, (8, 50), (114, 50))
    for x in (16, 106): s.rect('b9503a', x-5, 32, x+5, 68)
    for x in (25, 97): s.rect('3b4146', x-3, 39, x+3, 61)
    for d in (-1, 1): s.line(skin, 8, (61+d*13, 90), (61+d*25, 71), (61+d*21, 51)); s.line(dark, 11, (61+d*6, 116), (61+d*17, 133)); s.line(skin, 8, (61+d*17, 133), (61+d*14, 152)); s.line('efe7d3', 7, (61+d*14, 153), (61+d*20, 153))
    s.poly('3f7476', (44, 86), (78, 86), (71, 118), (51, 118)); s.disc(skin, 61, 74, 9); s.fill(dark, lambda u, v: hypot(u-61, v-73) < 10 and v < 71, (50, 60, 72, 72))
    s.words('2b2f33', 'LIFT WELL', 10, 2); s.rect('b9503a', 20, 162, 102, 166)
    s.area('rest')
    s.rect('3f7476', 0, 0, s.w, s.h); s.disc('d9a441', 61, 74, 36)
    s.line(skin, 8, (61, 102), (40, 110), (30, 124)); s.line(skin, 8, (61, 102), (82, 110), (92, 124))
    s.line(dark, 13, (59, 130), (30, 140), (58, 146)); s.line(dark, 13, (63, 130), (92, 140), (64, 146))
    s.poly('efe7d3', (46, 96), (76, 96), (72, 134), (50, 134)); s.disc(skin, 61, 82, 10); s.fill('6b4327', lambda u, v: hypot(u-61, v-81) < 11 and v < 79, (48, 66, 74, 80)); s.disc('6b4327', 61, 69, 5)
    s.rect('b9503a', 14, 151, 108, 156); s.words('efe7d3', 'THEN REST', 14, 2)
    return s


def pack(wide, high, rows):
    def chunk(name, data): return struct.pack('>I', len(data))+name+data+struct.pack('>I', zlib.crc32(name+data))
    raw = b''.join(b'\0'+bytes(row) for row in rows)
    return b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR', struct.pack('>IIBBBBB', wide, high, 8, 2, 0, 0, 0))+chunk(b'IDAT', zlib.compress(raw, 9))+chunk(b'IEND', b'')


def png(): return pack(SIZE, SIZE, draw().rows)


def silver(wide=64, high=128):
    """Pale above, deeper below, and the light of a window lying across it."""
    rows = []
    for v in range(high):
        row = bytearray()
        for u in range(wide):
            t, s = v/high, (u/wide*.62+v/high)
            k = 1-.30*t+.13*(.38 < s < .60)+.08*(.66 < s < .72)-.05*(s > 1.2)
            row += bytes(max(0, min(255, round(c*k))) for c in (196, 212, 217))
        rows.append(row)
    return pack(wide, high, rows)


if __name__ == '__main__':
    import sys
    open(sys.argv[1], 'wb').write(png())
