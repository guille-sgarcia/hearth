"""Sculpts Hearth's own heads over the MakeHuman base (CC0) and writes them as deltas. Run: python3 tools/faces/sculpt.py [--view]"""
import sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from head import *
np.seterr(all='ignore')
MM = 1e-3

def ease(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)

class Head:
    """A head being sculpted, in millimetres from the middle between the eyes (x to the person's left, y up, z ahead)."""
    def __init__(s, a, weights, size=1.089):
        s.a = a; P, J = a.morph(weights); s.size = size; s.o = (J[a.joints['eyeL']] + J[a.joints['eyeR']]) / 2; s.o[0] = 0
        s.P0 = (P - s.o) * size / MM; s.J0 = (J - s.o) * size / MM; s.P = s.P0.copy(); s.J = s.J0.copy()
        s.w = np.clip(a.head * 1.6 - .1, 0, 1)
        lip = a.lm['lipLoop']; s.mid = s.P[lip].mean(0)
        ring = np.full(len(P), 99); ring[lip] = 0; front = list(lip); inner = set(a.lm['mouthInterior'])
        nb = a.neighbours()
        for d in range(1, 30):
            nxt = []
            for v in front:
                for u in nb.indices[nb.indptr[v]:nb.indptr[v + 1]]:
                    if ring[u] == 99 and u not in inner: ring[u] = d; nxt.append(u)
            front = nxt
        s.ring = ring
        # which lip a vertex of the mouth goes with (told on the rest shape, where the two hardly touch)
        s.upper = s.P0[:, 1] > np.interp(np.abs(s.P0[:, 0]), *s.seam())
    def seam(s):
        l = s.P0[s.a.lm['lipLoop']]; x = np.abs(l[:, 0]); b = np.linspace(0, x.max(), 9); y = [l[np.abs(x - q) < 3.5, 1].mean() for q in b]; return b, y
    def joint(s, n): return s.J[s.a.joints[n]]
    def at(s, x, y, tol=2.0):
        """The front-most skin point near (x, y)."""
        i = np.where(s.a.skin & (s.w > .5) & (np.hypot(s.P[:, 0] - x, s.P[:, 1] - y) < tol))[0]; return s.P[i[np.argmax(s.P[i, 2])]] if len(i) else None
    def look(s, yaw=0, size=420, **k):
        return clay(s.a, s.P * MM, s.J * MM, yaw, size, at=np.array([0, -.012, -.03]), fov=17, **k)
    def three(s, size=420, **k): return row([s.look(y, size, **k) for y in (0, .72, 1.57)])

def landmarks(h):
    a = h.a; P = h.P; m = {}
    for n in ('eyeL', 'headTop', 'jaw', 'mouth', 'head', 'neck'): m[n] = h.joint(n)
    m['ballR'] = np.linalg.norm(h.joint('eyeTopL') - h.joint('eyeL'))
    l = P[a.lm['eyeLoopL']]; m['canthusIn'] = l[l[:, 0].argmin()]; m['canthusOut'] = l[l[:, 0].argmax()]; m['lidTop'] = l[l[:, 1].argmax()]; m['lidLow'] = l[l[:, 1].argmin()]
    f = a.skin & (h.w > .9) & (np.abs(P[:, 0]) < 1.5)
    def prof(y0, y1, best=np.argmax): i = np.where(f & (P[:, 1] < y1) & (P[:, 1] > y0))[0]; return P[i[best(P[i, 2])]]
    m['nasion'] = prof(-14, 12, np.argmin); m['noseTip'] = prof(-60, -20); m['subnasale'] = prof(m['mid'][1] + 8 if 'mid' in m else h.mid[1] + 8, m['noseTip'][1] - 3, np.argmin)
    m['seam'] = h.mid; m['lipUp'] = prof(h.mid[1] + 1, h.mid[1] + 9); m['lipLow'] = prof(h.mid[1] - 10, h.mid[1] - 1); m['chinFold'] = prof(h.mid[1] - 22, h.mid[1] - 9, np.argmin); m['chin'] = prof(h.mid[1] - 45, h.mid[1] - 18)
    c = P[a.lm['mouthCorners']]; m['corner'] = c[c[:, 0].argmax()]
    n = a.skin & (P[:, 2] > m['noseTip'][2] - 26) & (np.abs(P[:, 1] - m['noseTip'][1]) < 9) & (np.abs(P[:, 0]) < 26); i = np.where(n)[0]; m['ala'] = P[i[P[i, 0].argmax()]]
    b = P[a.lm['browL']]; m['browIn'] = b[b[:, 0].argmin()]; m['browOut'] = b[b[:, 0].argmax()]; m['browMid'] = b.mean(0)
    for n, y in (('faceW@eye', 0), ('faceW@cheek', -30), ('faceW@mouth', h.mid[1]), ('faceW@chin', h.mid[1] - 22), ('faceW@brow', 25), ('faceW@fore', 55)):
        i = a.skin & (h.w > .9) & (np.abs(P[:, 1] - y) < 2.5) & (P[:, 2] > h.joint('eyeL')[2] - 55); m[n] = P[i, 0].max()
    return m


# ---------------------------------------------------------------- the tools

def gauss(d): return np.exp(-d * d * 1.6)

class Tools(Head):
    def brush(s, at, r, move, mask=1, hard=0):
        """Move the skin round a point (and its mirror): at (x, y, z), r one radius or three, move (outward, up, ahead)."""
        r = np.broadcast_to(np.array(r, float), 3)
        for side in (1, -1) if at[0] != 0 else (0,):
            c = np.array([at[0] * (side or 1), at[1], at[2]]); d = np.sqrt((((s.P - c) / r) ** 2).sum(1)); w = gauss(np.maximum(0, d - hard)) * (d < 2.6 + hard) * s.w * mask
            s.P += w[:, None] * (np.array(move, float) * [side, 1, 1])
        return s
    def front(s, z0=-25, z1=5): return ease(z0, z1, s.P[:, 2])
    def widen(s, y, ry, k, z0=-60, z1=-10):
        """Scale the width of the face about a height (k over 1: broader)."""
        w = gauss((s.P[:, 1] - y) / ry) * s.w; s.P[:, 0] *= 1 + (k - 1) * w * ease(z0, z1, s.P[:, 2]); return s
    def eyes(s, k, out=0, up=0, back=None):
        """Bigger eyes, the ball and all: its front stays where it was, so nothing stares out; the skin beyond the lids eases back to its own."""
        for n in 'LR':
            c = s.joint('eye' + n).copy(); r = np.linalg.norm(s.joint('eyeTop' + n) - c); sx = np.sign(c[0])
            to = c + [sx * out, up, -(k - 1) * r * (.92 if back is None else back)]
            d = np.linalg.norm((s.P - c) * [1, 1.12, .9], axis=1); w = 1 - ease(r * 1.12, r * 2.5, d); w = np.where(s.w > .05, w, 0)
            s.P += w[:, None] * ((to - c) + (s.P - c) * (k - 1))
            for j in ('eye' + n, 'eyeTop' + n, 'eyeFront' + n): i = s.a.joints[j]; s.J[i] = to + (s.J[i] - c) * k
        return s
    def lids(s, upper=0, lower=0, tilt=0, arch=0):
        """The lids' edges over the ball: the upper raised at its crown, the lower dropped, the outer corner lifted; a rim stays a rim."""
        for n in 'LR':
            c = s.joint('eye' + n); r = np.linalg.norm(s.joint('eyeTop' + n) - c); l = s.P[s.a.lm['eyeLoop' + n]]; sx = np.sign(c[0])
            q = (s.P - c) * [sx, 1, 1]; e = (l - c) * [sx, 1, 1]; x0, x1 = e[:, 0].min(), e[:, 0].max(); u = np.clip((q[:, 0] - x0) / (x1 - x0), 0, 1); hump = np.sin(np.pi * u ** (1 - arch)) ** .8
            mid = np.interp(q[:, 0], [x0, x1], [e[e[:, 0].argmin(), 1], e[e[:, 0].argmax(), 1]]); near = (1 - ease(r * 1.05, r * 1.75, np.linalg.norm(q, axis=1))) * (q[:, 2] > 0) * (s.w > .05)
            top = ease(-.6, 1.2, q[:, 1] - mid); fall_up = 1 - ease(5, 15, q[:, 1] - mid); fall_dn = 1 - ease(4, 13, mid - q[:, 1])
            s.P[:, 1] += near * hump * (upper * top * fall_up - lower * (1 - top) * fall_dn) + near * tilt * ease(.35, 1, u)
        return s
    def fit(s, thick=1.0):
        """The lids lie on the ball: whatever skin is in it, or too near its face, comes out to a lid's thickness."""
        for n in 'LR':
            c = s.joint('eye' + n); r = np.linalg.norm(s.joint('eyeTop' + n) - c); d = s.P - c; l = np.linalg.norm(d, axis=1); hit = s.a.skin & (l < r + thick) & (d[:, 2] > -r * .3) & (s.w > .05)
            s.P[hit] = c + d[hit] * ((r + thick) / l[hit])[:, None]
        return s
    def smooth(s, mask, rounds=3, k=.5, taubin=True):
        A = s.a.neighbours(); m = (mask * s.w * s.a.skin)[:, None]
        for _ in range(rounds):
            s.P += (A @ s.P - s.P) * m * k
            if taubin: s.P -= (A @ s.P - s.P) * m * (k * 1.04)
        return s
    def fair(s, strength, lam=60):
        """Skin drawn smooth as one sheet: strength 0 to 1 a vertex (0 stays exactly). Lets go of dents that rounds of averaging only soften."""
        import scipy.sparse as sp; from scipy.sparse.linalg import spsolve
        A = s.a.neighbours(); i = np.where((strength > .01) & s.a.skin)[0]; n = len(s.P); m = np.full(n, -1); m[i] = np.arange(len(i)); W = strength[i]
        L = (sp.identity(n) - A).tocsr(); LL = (L @ L).tocsr()[i]; known = np.setdiff1d(np.arange(n), i)
        M = sp.diags(1 / (lam * W ** 2 + 1e-9)) + LL[:, i]; b = s.P[i] / (lam * W ** 2 + 1e-9)[:, None] - LL[:, known] @ s.P[known]
        s.P[i] = spsolve(M.tocsc(), b); return s
    def onto(s, centre, radii, mask):
        """Lay skin on a round form (an ellipsoid), a share of the way."""
        c, q = np.array(centre, float), np.array(radii, float); d = s.P - c; k = 1 / np.maximum(1e-6, np.sqrt(((d / q) ** 2).sum(1))); i = mask > 0
        s.P[i] += (d[i] * (k[i, None] - 1)) * mask[i, None]; return s
    def form(s, balls, mask, core=(0, -38, -42), k=9):
        """Lay skin on several round forms run together like clay (centre, radii each), along the way out from the head's core."""
        i = np.where(mask > .005)[0]; c = np.array(core, float); d = s.P[i] - c; far = np.linalg.norm(d, axis=1); d = d / far[:, None]
        def f(p):
            q = []
            for m, r in balls: e = (p - np.array(m, float)) / np.array(r, float); l = np.sqrt((e ** 2).sum(1)); q.append((l - 1) * np.min(r))
            q = np.array(q); return -k * np.log(np.exp(-q / k).sum(0)) + 0
        lo, hi = np.zeros(len(i)), np.full(len(i), 140.)
        for _ in range(40): t = (lo + hi) / 2; o = f(c + d * t[:, None]) > 0; hi = np.where(o, t, hi); lo = np.where(o, lo, t)
        s.P[i] += d * ((lo - far) * mask[i])[:, None]; return s
    def spread(s, known, d, free):
        """A move given on some of the skin, carried over the free skin beside it like a stretched sheet, to nothing at its far edge."""
        import scipy.sparse as sp; from scipy.sparse.linalg import spsolve
        A = s.a.neighbours(); L = (sp.identity(len(s.P)) - A).tocsr(); LL = (L @ L).tocsr(); i = np.where(free & ~known & s.a.skin)[0]; k = np.setdiff1d(np.arange(len(s.P)), i); v = np.where(known[:, None], d, 0)
        v[i] = spsolve(LL[i][:, i].tocsc(), -(LL[i][:, k] @ v[k])); return v
    def undereye(s, lam=160, low=-9):
        """The skin from the lower lid to the cheek as one plane: no bag, no ripple where the eye was made bigger."""
        x, y = np.abs(s.P[:, 0]), s.P[:, 1]; c = s.joint('eyeL'); r = np.linalg.norm(s.joint('eyeTopL') - c); e = np.minimum(*[np.linalg.norm(s.P - s.joint('eye' + n), axis=1) for n in 'LR'])
        return s.fair(np.exp(-((x - c[0]) / 17) ** 4 - ((y - c[1] - 1.45 * r) / (r * .75)) ** 4 * 0 - ((y - c[1] + 1.45 * r) / (r * .72)) ** 4) * ease(r + 2.2, r + 4.5, e) * (s.P[:, 2] > -12) * (y < c[1] + low) * .95, lam)
    def lipw(s, lo=0, hi=9): return ((s.ring <= hi) & (s.ring >= lo)).astype(float)

    def target(s, **by):
        """One of the base's own targets, as a finishing tool: name with _ for -, weight."""
        for n, w in by.items():
            i, t = s.a.targets[n.replace('_', '-')]; o, k = t['offset'], t['count']; np.add.at(s.P, s.a.ti[o:o + k], s.a.td[o:o + k] * (w * t['scale'] * s.size / MM)); s.J += s.a.tj[i] * w * s.size / MM
        return s
    def rest(s, corner=.9, back=.5, low=0, chin=.6):
        """The mouth at ease: its corners stand this far over the seam's middle and lie back a little; the lower lip up; the fold under it soft."""
        P, a = s.P, s.a; seam = P[a.lm['lipLoop']]; m = seam[np.abs(seam[:, 0]) < 10]; mid = m[m[:, 2] > m[:, 2].max() - 3.5, 1].mean(); c = P[a.lm['mouthCorners']]; cx = np.abs(c[:, 0]).max(); need = corner - (c[:, 1].mean() - mid)
        u = np.clip(np.abs(P[:, 0]) / cx, 0, 1.25); known = (s.ring <= 11) | a.inside & (np.hypot(P[:, 0], P[:, 1] - mid) < 42) & (P[:, 2] > -25); d = np.zeros_like(P)
        d[:, 1] = need * u ** 1.6; d[:, 2] = -back * u ** 2; d[a.inside] *= np.clip(1 - (6 - P[a.inside, 2]) / 40, 0, 1)[:, None]
        free = (s.w > .5) & (P[:, 2] > -40) & (np.abs(P[:, 1] - mid) < 30) & ~((np.abs(P[:, 0]) < 16) & (P[:, 1] > mid + 9)); s.P = P + np.where(known[:, None], d, 0) + s.spread(known, d, free) * ~known[:, None]
        if low: s.brush((0, mid - 6, 34), (17, 6, 11), (0, low, .2), s.lipw(1, 13) * ~s.upper)
        if chin: s.fair(chin * np.exp(-(np.abs(s.P[:, 0]) / 24) ** 4 - ((s.P[:, 1] - mid + 15) / 8) ** 2) * (s.ring > 9) * (s.P[:, 2] > -10), 40)
        return s

# ---------------------------------------------------------------- proportions: a smooth warp through named points

# Where the points are on the woman's base, in the front view (x, y); the man's are found by the same share of the way down the face.
FRONT = dict(hairline=(0, 88), forehead=(0, 55), glabella=(0, 17), nasion=(0, 3), bridge=(0, -14), tip=(0, -35), base=(0, -46), lipUp=(0, -58), lipLow=(0, -73), fold=(0, -82), chin=(0, -93), underchin=(0, -103),
    foreSide=(40, 55), browIn=(13, 15), browMid=(29, 18), browOut=(46, 12), bridgeSide=(8, -15), ala=(14, -40), infra=(29, -19), apple=(35, -32), fold2=(25, -50), corner=(24, -67), chinSide=(17, -95), jawFront=(33, -88))
SIDE = dict(temple=(28, -30), orbit=(3, -14), zygoma=(-14, -18), cheek=(-42, -18), jaw=(-70, -25), jawAngle=(-62, -52), parietal=(70, -70))
PINS = [(0, 113, -83), (0, 60, -170), (60, 40, -130), (0, -30, -165), (45, -110, -120), (0, -135, -60), (45, -125, -70), (72, -5, -78), (70, -35, -75), (0, -118, -30), (30, -112, -45)]
WY = [150, 17, 0, -35, -46, -66, -82, -93, -150]

from scipy.interpolate import PchipInterpolator
class Curves(Tools):
    """Proportions as curves down the face: how wide it is, how its heights are spaced, how its profile runs. Smooth by nature: nothing dents."""
    def curve(s, pts, y): k = sorted(pts); return PchipInterpolator(k, [pts[q] for q in k])(np.clip(y, k[0], k[-1]))
    def face(s, wide={}, high={}, ahead={}, half=30, back=(-95, -45)):
        """wide: {height: factor on the breadth}; high: {height: millimetres up}; ahead: {height: millimetres forward}, fading out half that far to the sides."""
        y = s.P[:, 1].copy(); f = s.w * ease(*back, s.P[:, 2])
        dx = (s.curve(wide, y) - 1) * f if wide else 0; dz = s.curve(ahead, y) * f * np.exp(-(s.P[:, 0] / half) ** 2) if ahead else 0; dy = s.curve(high, y) * f if high else 0
        s.P[:, 0] *= 1 + dx; s.P[:, 1] += dy; s.P[:, 2] += dz
        for e in 'LR':
            for q in ('eye', 'eyeTop', 'eyeFront'):
                i = s.a.joints[q + e]; c = s.J[s.a.joints['eye' + e]]; 
            c = s.J[s.a.joints['eye' + e]].copy(); mv = np.array([c[0] * ((s.curve(wide, c[1]) - 1) if wide else 0), s.curve(high, c[1]) if high else 0, 0])
            for q in ('eye', 'eyeTop', 'eyeFront'): s.J[s.a.joints[q + e]] += mv
        return s

class Warped(Curves):
    def __init__(s, a, weights, wy=None):
        super().__init__(a, weights); s.wy = wy or WY; s.pts = {}
        skin = np.where(a.skin & (s.w > .6))[0]; P = s.P
        for n, (x, y) in FRONT.items():
            y = np.interp(-y, [-q for q in WY], [-q for q in s.wy]) * -1; d = np.hypot(P[skin, 0] - x, P[skin, 1] - y); c = skin[d < 3.2]; s.pts[n] = c[np.argmax(P[c, 2] - 3 * np.hypot(P[c, 0] - x, P[c, 1] - y))]
        for n, (y, z) in SIDE.items():
            y = -np.interp(-y, [-q for q in WY], [-q for q in s.wy]); d = np.hypot(P[skin, 2] - z, P[skin, 1] - y); c = skin[(d < 5)]; s.pts[n] = c[np.argmax(P[c, 0] - 2 * np.hypot(P[c, 2] - z, P[c, 1] - y))]
    def warp(s, soft=13, **by):
        """Move named points by (outward, up, ahead) millimetres; everything between follows, smoothly; what is not named stays put as far as it can."""
        src, mv = [], []
        for n, v in s.pts.items():
            p = s.P[v]; m = np.array(by.get(n, (0, 0, 0)), float); mid = abs(FRONT.get(n, (1, 0))[0]) < 1e-6
            for sx in ((0,) if mid else (1, -1)): src.append([0, p[1], p[2]] if mid else [abs(p[0]) * sx, p[1], p[2]]); mv.append([0, m[1], m[2]] if mid else [m[0] * sx, m[1], m[2]])
        bad = set(by) - set(s.pts); assert not bad, bad
        for x, y, z in PINS:
            for sx in ((0,) if x == 0 else (1, -1)): src.append([x * sx, y, z]); mv.append([0, 0, 0])
        src, mv = np.array(src), np.array(mv); phi = lambda A, B: -np.sqrt(((A[:, None] - B[None]) ** 2).sum(-1) + soft ** 2)
        K = phi(src, src); n = len(src); L = np.block([[K, np.ones((n, 1))], [np.ones((1, n)), np.zeros((1, 1))]]) ; L[:n, :n] -= np.eye(n) * 1.0
        c = np.linalg.solve(L, np.vstack([mv, np.zeros((1, 3))]))
        def f(X): return phi(X, src) @ c[:n] + c[n]
        i = np.where(s.w > 0)[0]; s.P[i] += f(s.P[i]) * s.w[i, None]
        # the balls go with their sockets, whole
        for e in 'LR':
            k = [s.a.joints[q + e] for q in ('eye', 'eyeTop', 'eyeFront')]; s.J[k] += f(s.J[k[:1]])
        return s

def closed(male=0): return {'expr-jaw': -(0.12 + 0.13 * male)}
def show(name, heads, size=520, **k):
    f = os.path.expanduser('~/tower-work/out/people/' + name + '.png'); col([h.three(size, **k) for h in heads]).save(f)

def woman(a):
    h = Curves(a, {'race-female': 1, **closed()})
    # Shorter and finer below the nose, drawn in to a small chin; the forehead round.
    h.face(wide={120: 1, 40: 1, 0: 1.0, -30: .995, -66: .93, -95: .84, -115: .9, -150: 1}, high={120: 0, 10: 0, -20: .5, -46: 2.2, -66: 3.5, -93: 6.5, -110: 6, -150: 0},
        ahead={120: 0, 75: 1.5, 50: 2, 16: -.6, 0: 0, -46: 0, -82: .5, -95: 1.5, -112: 0}, half=34)
    h.eyes(1.16, out=.6, up=-.3).lids(upper=-.1, tilt=.7)
    # the brow at ease: its inner end up and smooth where the base draws it down in a frown
    h.brush((11, 13, 27), (11, 9, 12), (.6, 2.3, -.8)).brush((32, 15, 18), (17, 8, 14), (0, 2.6, -.4)); h.fair(.95 * np.exp(-(h.P[:, 0] / 27) ** 4 - ((h.P[:, 1] - 23) / 14) ** 4) * (h.P[:, 2] > 5), 200)
    # the tip of the nose drawn in and turned up, its wings narrower
    h.brush((0, -32, 42), (11, 10, 13), (0, 1.6, -2.6)).brush((13, -37, 28), (7, 8, 11), (-1.5, .6, 0)).brush((6, -14, 32), (6, 16, 10), (-.8, 0, 0))
    # apples of the cheeks
    h.brush((36, -26, 16), (20, 15, 18), (.4, 1.2, 1.8))
    # the lips' own planes, the corners level
    up, low = h.lipw(2, 13) * h.upper, h.lipw(2, 13) * ~h.upper
    h.brush((0, -55, 38), (15, 6, 10), (0, .6, .8), up).brush((0, -69, 34), (13, 6, 10), (0, -.5, 1.4), low).brush((23, -63, 18), (9, 7, 10), (.4, 2.9, .5))
    h.target(ear_wing_decr=.35, nose_nostrils_width_incr=.25)
    h.undereye(); h.rest(3.0, .4, chin=.5)
    h.fit(); return h

def man(a, h=None):
    h = Curves(a, {'race-male': 1, **closed(1)})
    # The lower face a little shorter, a square but not a heavy jaw, the brow's shelf drawn back off the eyes, a chin.
    h.face(wide={120: 1, 40: 1, 0: 1, -40: .985, -78: .945, -105: .905, -125: .94, -150: 1}, high={120: 0, 10: 0, -20: 0, -46: 1.6, -78: 3.2, -110: 9.2, -125: 8.6, -150: 0},
        ahead={120: 0, 70: 1, 45: 1, 18: -3, 0: -.6, -46: 0, -90: -1.0, -106: 3.6, -125: 0}, half=36)
    h.eyes(1.2, out=.4, up=.4).lids(upper=2.8, lower=.1, tilt=.4)
    h.brush((32, 15, 18), (17, 7, 14), (0, 3.4, -1.6)); h.brush((11, 12, 27), (10, 8, 12), (.4, 2.6, -.8)); h.fair(.8 * np.exp(-(h.P[:, 0] / 22) ** 2 - ((h.P[:, 1] - 19) / 11) ** 2) * (h.P[:, 2] > 5), 60)
    h.brush((0, -42, 42), (12, 11, 14), (0, 2, -2.4)).brush((14, -46, 28), (8, 9, 12), (-1.6, .6, 0))
    h.brush((38, -32, 14), (20, 16, 18), (0, 1, 1.6))
    up, low = h.lipw(2, 13) * h.upper, h.lipw(2, 13) * ~h.upper
    h.brush((0, -66, 38), (17, 6, 10), (0, .9, 1.6), up).brush((0, -82, 33), (15, 6, 10), (0, -.9, 1.8), low)
    # the corners level, and the skin beyond them without the base's pinch
    h.brush((25, -75, 16), (10, 7, 11), (.6, 8.2, 1.2)); my = h.P[a.lm['lipLoop'], 1].mean(); x = np.abs(h.P[:, 0])
    h.fair(np.exp(-((x - 33) / 9) ** 2 - ((h.P[:, 1] - my) / 12) ** 2) * (h.ring > 10) * (h.P[:, 2] > -20), 60)
    # no bag under the eye; the ears closer; the mouth at ease
    h.undereye(); h.target(ear_wing_decr=.4); h.rest(6.0, .8, low=.6, chin=.85)
    h.fit(1.1); return h

def child(a):
    """A small child's head beside the mean of the two grown ones: the brain's part is nearly grown, the face's is not."""
    w = {'race-female': .5, 'race-male': .5, **closed(.5)}; h = Curves(a, w); f, m = delta(woman(a)), delta(man(a))
    h.P += (f[0] + m[0]) / 2; h.J += (f[1] + m[1]) / 2; h.P1, h.J1 = h.P.copy(), h.J.copy()
    # The eyes come down the head and everything below them closes up; full cheeks; a brow that rounds forward.
    h.face(wide={125: 1.05, 70: 1.09, 30: 1.05, 0: 1.01, -30: 1.03, -55: 1.0, -72: .95, -95: .88, -120: .92, -150: 1}, high={125: 0, 70: -2, 20: -5, 0: -6, -20: -3, -40: 1.5, -58: 5, -72: 8, -98: 14, -118: 15, -150: 5},
        ahead={120: 0, 80: 4, 50: 6, 18: 3, 0: -2.5, -15: -3.5, -32: -4, -50: -2.5, -72: -2, -95: -3.5, -115: 0}, half=44, back=(-125, -55))
    h.eyes(1.13, out=.8, up=0).lids(upper=.7, lower=.4)
    # a button of a nose, wide apart from the eyes
    h.brush((0, -37, 38), (11, 9, 12), (0, .4, -1.0)).brush((0, -37, 36), (7, 7, 10), (0, 0, 1.6)).brush((13, -39, 25), (7, 7, 10), (-4.2, 1.6, -2.6)).brush((6, -18, 28), (7, 13, 10), (-1, 0, -.8))
    # round cheeks that sit low, soft into the mouth
    x, y, z = np.abs(h.P[:, 0]), h.P[:, 1], h.P[:, 2]
    my = y[a.lm['lipLoop']].mean()
    h.form([((23, -36, -36), (45, 40, 54)), ((-23, -36, -36), (45, 40, 54)), ((0, -66, -22), (38, 24, 40)), ((0, -40, -40), (62, 46, 58))], .92 * ease(15, 30, x + 3.2 * np.maximum(0, my - 9 - y)) * ease(-4, -36, y) * ease(-103, -84, y) * ease(-75, -48, z) * ease(12, 20, h.ring) * h.w * a.skin)
    # a small mouth, full in the middle
    my = h.P[a.lm['lipLoop'], 1].mean(); l = np.exp(-((h.P[:, 1] - my) / 13) ** 2) * ease(-8, 8, h.P[:, 2]) * h.w; h.P[:, 0] *= 1 - .15 * l
    h.brush((0, my + 7, 32), (10, 5, 9), (0, .4, 1.4), h.lipw(2, 13) * h.upper).brush((0, my - 6, 30), (9, 5, 9), (0, -.2, 1), h.lipw(2, 13) * ~h.upper)
    # skin like a balloon's: every plane of the cheeks and the jaw runs into the next
    x, y, z = np.abs(h.P[:, 0]), h.P[:, 1], h.P[:, 2]; soft = ease(10, 26, x) * ease(-4, -20, y + .5 * np.maximum(0, 46 - x) * -1 * 0) * ease(-125, -100, y) * ease(-90, -62, z) * (h.ring > 13) * ~((x < 50) & (y > -17))
    h.fair(np.maximum(soft * .8, .4 * (np.exp(-((y - 45) / 28) ** 2) * ease(-60, -20, z))), 160)
    e = np.minimum(*[np.linalg.norm(h.P - h.joint('eye' + n), axis=1) for n in 'LR'])
    h.fair(.85 * np.exp(-((np.abs(h.P[:, 0]) - 33) / 15) ** 2 - ((h.P[:, 1] + 22) / 7) ** 2) * (h.P[:, 2] > -15) * (e > 19.5), 120)
    # from the mouth out to the cheek without a crease
    my = h.P[a.lm['lipLoop'], 1].mean(); x = np.abs(h.P[:, 0]); h.fair(np.exp(-(np.maximum(0, x - 34) / 9) ** 2 - ((h.P[:, 1] - my + 4) / 15) ** 2) * ease(12, 17, h.ring) * (x > 9) * (h.P[:, 2] > -20) * .9, 160)
    h.undereye(); h.brush((11, 6, 27), (11, 9, 13), (.4, .9, .2)).brush((32, 12, 18), (17, 8, 14), (0, 2.0, .4)); h.fair(.9 * np.exp(-(h.P[:, 0] / 25) ** 4 - ((h.P[:, 1] - 17) / 13) ** 4) * (h.P[:, 2] > 5), 160)
    h.target(nose_nostrils_width_incr=.4, nose_nostrils_angle_down=.4); h.rest(2.8, .3, low=.3, chin=1)
    h.fit(.9); return h

def kinder(h, male):
    """The last hand on every grown head, whoever's: what was too much of a good thing is drawn half the way back toward a warm face, and what
    is a head's own stays its own (every measure keeps its place among the others). A long blank chin and upper lip close up, a pointed or
    a block of a chin comes nearer a round one, the cheek runs into the jaw as one plane, the lips are two soft rolls with a line between them
    that ends in corners, and the lower lid lets the iris be seen."""
    a = h.a
    def at(): m = marks(h); return m['seam'][1], m['chin'][1], m['subnasale'][1]
    my, cy, sy = at()
    up = min(3.2, .62 * max(0, (sy - my) - (15 if male else 14.5))); more = up + min(7.5, .74 * max(0, (my - cy) - (21 if male else 19)))
    h.face(high={120: 0, sy + 2: 0, my: up, cy: more, cy - 8: more, cy - 17: .62 * more, -150: 0})
    my, cy, sy = at(); skin = a.skin & (h.w > .8)
    # the mouth's breadth
    have = np.abs(h.P[a.lm['mouthCorners'], 0]).max(); cx = (22.4 if male else 20.2) + .5 * (have - (25.5 if male else 22)); h.P[:, 0] *= 1 + (cx / have - 1) * np.exp(-((h.P[:, 1] - my) / 14) ** 2) * ease(-16, 4, h.P[:, 2]) * h.w
    # the chin's front, and the jaw behind it from the ear down
    def broad(y, z): return np.abs(h.P[skin & (np.abs(h.P[:, 1] - y) < 3) & (h.P[:, 2] > z), 0]).max()
    y, z = h.P[:, 1], h.P[:, 2]; chin = broad(cy - 2, 5); to = (37 if male else 32) + .5 * (chin - (33 if male else 29)); under = 1 - ease(cy - 16, cy - 34, y)
    side = broad(cy, -60); jaw_ = 53.5 + .45 * (side - 49) if male else 48.5 + .5 * (side - 43); low = ease(my + 26, cy + 1, y)
    k = (max(to / chin, .94) - 1) * ease(-30, 0, z) + (np.clip(jaw_ / side, .95, 1.24 if male else 1.2) - 1) * (1 - ease(-30, 0, z)) * ease(-130, -40, z); h.P[:, 0] *= 1 + k * low * under * h.w
    def plane(strength, lam):
        """Smoothed in and out only: skin that slid along itself would pull at whatever part of another's face lies beside it."""
        was = h.P.copy(); n = normals(was, a.tri); h.fair(strength, lam); h.P = was + n * ((h.P - was) * n).sum(1)[:, None]
    # a man's jaw has a corner under the ear: where a face ran as a cone from the cheekbone to the chin it gets one, a square one keeps its own
    if male:
        x, y, z = np.abs(h.P[:, 0]), h.P[:, 1], h.P[:, 2]; have = broad(my - 8, -60); more = np.clip(.6 * (64.5 - have), 0, 6.5); line = my - 14 - .16 * (z + 30)
        h.P[:, 0] += np.sign(h.P[:, 0]) * more * np.exp(-((y - line) / 15) ** 2) * ease(-104, -66, z) * (1 - ease(-34, 2, z)) * ease(24, 40, x) * h.w
    x, y, z = np.abs(h.P[:, 0]), h.P[:, 1], h.P[:, 2]
    plane(.85 * ease(sy + 6, my + 2, y) * (1 - ease(cy - 8, cy - 24, y)) * ease(-84, -40, z) * ease(13, 20, h.ring) * ease(9, 19, x), 90)
    # the lips
    my = marks(h)['seam'][1]; U = lower(a) < .5; soft = ease(0, 5, h.ring) * (1 - ease(11, 17, h.ring)) * a.skin; u, l, up = U * soft, ~U * soft, np.abs(h.P[:, 0]) / cx
    # (Where the lower lip's inside stood before the upper lip it hid all but its rim: it goes back behind it, and the mouth's lining with it. In depth only, so a mouth opens as far as it did.)
    def mid(r, top): return h.P[(h.ring == r) & (np.abs(h.P[:, 0]) < 3) & (U == top) & a.skin].mean(0)
    over = np.clip((mid(3, False)[1] - mid(8, True)[1]) / 4, 0, 1); lining = a.inside & (np.abs(h.P[:, 1] - my) < 40) & (h.P[:, 1] < my + 14)
    h.P[:, 2] -= 5.4 * over * np.where(lining | (h.ring < 1), .55 * ease(-30, 24, h.P[:, 2]), a.skin * (h.ring < 12) * (1 - ease(5, 10, h.ring)) * (.55 + .45 * ease(0, 4, h.ring))) * ~U * (1 - ease(.45, 1.1, up)); h.P[:, 2] += 1.6 * over * a.skin * U * np.exp(-((h.ring - 9.5) / 2.5) ** 2) * (1 - ease(.5, 1, up))
    full = 1.55 if male else 1; h.brush((0, my + 6, 37), (16, 5, 13), (0, 1.5 * full, 1.9 * full), u).brush((6, my + 8, 36), (5.5, 3.6, 11), (0, .9, .5), u).brush((0, my - 6, 35), (13.5, 5.2, 13), (0, -1.1, 2.6), l)
    h.P[:, 2] -= 1.0 * np.exp(-((h.ring - 2) / 1.5) ** 2) * (h.ring < 6) * a.skin * (1 - ease(.7, 1, up))
    h.brush((cx + 1.5, my, 18), (6, 6, 10), (-.2, .3, -1.7)); x, y, z = np.abs(h.P[:, 0]), h.P[:, 1], h.P[:, 2]
    plane(.8 * ease(cx + 1, cx + 5, x) * (1 - ease(cx + 14, cx + 24, x)) * np.exp(-((y - my) / 11) ** 2) * (h.ring > 6) * (z > -20), 90); h.brush((0, my - 14.5, 29), (13, 4.2, 11), (0, .5, -1.5), (h.ring > 12).astype(float))
    # where the lips end the skin closes over them softly: the upper one ran on past the corner as a shelf, and its end stood up
    c = h.P[a.lm['mouthCorners']]; c = np.array([np.abs(c[:, 0]).max(), c[:, 1].mean(), c[:, 2].mean()]); sink = 1.5 if male else .6
    d = np.linalg.norm((np.c_[np.abs(h.P[:, 0]), h.P[:, 1:]] - c) * [1, 1.1, .5], axis=1); h.P[:, 1] -= sink * np.exp(-(d / 8) ** 2) * h.w
    d = np.linalg.norm((np.c_[np.abs(h.P[:, 0]), h.P[:, 1:]] - c - [3, -sink, 0]) * [1, 1.15, .5], axis=1); h.fair(.95 * np.exp(-(d / 8.5) ** 4) * ease(1.5, 6 + 9 * (1 - ease(cx - 9, cx - 1, np.abs(h.P[:, 0]))), h.ring), 220)
    # a short scooped nose is a button on a plate: it gets a bridge to stand on, and sides that run into the cheek
    m = marks(h); short = np.clip((35 - (m['nasion'][1] - m['noseTip'][1])) / 9, 0, 1)
    if short > 0:
        nose(h, root=1.5 * short, hump=2.6 * short, long=2.2 * short, wings=1 - .05 * short); m = marks(h); ty = m['noseTip'][1]; x, y, z = np.abs(h.P[:, 0]), h.P[:, 1], h.P[:, 2]
        h.fair(.75 * short * np.exp(-((x - 15) / 6.5) ** 2 - ((y - ty - 4) / 12) ** 2) * (z > 0) * (h.ring > 9), 40)
    h.lids(upper=.7, lower=1.3); return h.fit(1.05)

# ---------------------------------------------------------------- the residents: each one's own face over the frame's

def own(base, a, male, f):
    h = Curves(a, {'race-male' if male else 'race-female': 1, **closed(male)}); d = delta(base(a)); h.P += d[0]; h.J += d[1]; h.P1, h.J1 = h.P.copy(), h.J.copy(); f(h); h.rest(5.4 if male else 3.5, .4 if male else .2, chin=0); h.fit(1.05); return kinder(h, male)

def lips(h, up=(0, 0, 0), low=(0, 0, 0), wide=1.0):
    my = h.P[h.a.lm['lipLoop'], 1].mean(); u, l = h.lipw(2, 13) * h.upper, h.lipw(2, 13) * ~h.upper
    h.brush((0, my + 9, 36), (16, 6, 11), up, u).brush((0, my - 6, 34), (14, 6, 11), low, l)
    if wide != 1: h.P[:, 0] *= 1 + (wide - 1) * np.exp(-((h.P[:, 1] - my) / 15) ** 2) * ease(-12, 6, h.P[:, 2]) * h.w

def mira(h):
    # Heart-shaped: broad at the cheeks, a pointed little chin; a short nose, softly scooped, that turns up; wide-set, round eyes.
    h.face(wide={120: 1, 40: 1.01, 0: 1.02, -30: 1.045, -62: 1.0, -88: .93, -110: .96, -150: 1}, high={120: 0, 0: 0, -30: 1.5, -62: 1.5, -88: .5, -115: 0}, ahead={120: 0, 50: 1, 8: -1, -14: -3.2, -28: -1.2, -40: .4, -88: .8, -115: 0}, half=20)
    h.eyes(1.04, out=1.2).lids(upper=-.2, lower=.4)
    h.brush((0, -31, 40), (10, 9, 12), (0, 2.0, -.4)).brush((0, -15, 31), (7, 11, 10), (0, 0, -1.6)).brush((37, -28, 16), (18, 13, 17), (.8, .8, 2.4)); lips(h, (0, .5, .3), (0, -.2, .4), .97); h.target(nose_nostrils_angle_down=.35, nose_flaring_incr=.2)
def jonah(h):
    # Lean and open: a long narrow face that tapers, a fine straight nose, a wide mouth, a clear chin, eyes that slope down a little.
    h.face(wide={120: .98, 40: .975, 0: .965, -30: .955, -60: .935, -84: .93, -108: .965, -125: .96, -150: 1}, high={120: 2, 40: 1, 0: 0, -40: -1.5, -78: -1.2, -108: -1.6, -125: -1.6, -150: 0}, ahead={120: 0, 20: .4, 0: .6, -20: 1.2, -46: .8, -78: .3, -104: 3.2, -125: .6}, half=20)
    h.lids(upper=.1, tilt=-1.1); h.brush((6, -16, 32), (6, 18, 11), (-1.5, 0, .3)).brush((13, -46, 28), (8, 9, 12), (-2.2, .3, -.2)).brush((0, -42, 42), (9, 9, 12), (0, .8, -.6)); h.brush((47, -20, 3), (14, 9, 16), (1.2, .8, 1.2)).brush((44, -52, 2), (15, 14, 20), (-1.8, 0, -1.2))
    lips(h, (0, .5, .5), (0, -.3, .7), 1.13); h.brush((12, -108, 25), (9, 8, 10), (.5, 0, 1.0)); h.target(ear_wing_decr=.45, nose_point_width_decr=.35, ear_scale_decr=.2)
def nia(h):
    # High strong cheekbones and a long oval; almond eyes lifted at the corners, level brows; a broad soft nose; full lips.
    h.face(wide={120: .99, 40: .985, 0: 1, -22: 1.035, -45: .97, -66: .95, -95: .95, -115: .97, -150: 1}, high={120: 2, 30: 1.5, 0: 0, -46: -1, -66: -1.8, -95: -3.5, -115: -3, -150: 0}, ahead={120: 0, 55: 1.5, 8: -.4, -14: -1.8, -50: 1, -66: 1.8, -92: 0, -115: 0}, half=26)
    h.eyes(1.02, out=.9).lids(upper=.2, lower=-.1, tilt=2.0, arch=.10); h.brush((47, -17, 4), (15, 9, 16), (3.0, 2.0, 2.6)).brush((13, -36, 27), (8, 9, 12), (2.6, 0, 1)).brush((0, -33, 40), (11, 9, 12), (0, -.4, -1.2)).brush((45, -50, 0), (16, 13, 20), (-2.4, 0, -2.0))
    lips(h, (0, 1.0, 2.0), (0, -1.5, 2.5), 1.05); h.target(ear_wing_decr=.3, ear_lobe_decr=.8, ear_scale_decr=.2)
def hugo(h):
    # Fifty-two, broad and warm: a wide soft jaw, round cheeks, a big nose with a full tip, small kind eyes under a wide low brow, large ears that lie close.
    h.face(wide={120: 1.02, 40: 1.035, 0: 1.045, -30: 1.075, -55: 1.11, -78: 1.14, -105: 1.14, -125: 1.13, -150: 1.06}, high={120: -3, 40: -2, 0: 0, -46: -2.5, -78: -1, -108: 2.5, -125: 3, -150: 0}, ahead={120: 0, 20: 1.6, 0: .4, -14: 3.4, -28: 2.4, -46: 3.4, -78: -.6, -106: -1.8, -125: 2}, half=19)
    h.eyes(.96).lids(upper=-.5, lower=.2, tilt=-1.3); h.brush((32, 9, 17), (19, 6, 12), (.6, -.6, 2)); h.brush((14, -46, 28), (10, 9, 12), (3.4, -.4, 1.2)).brush((0, -45, 43), (13, 11, 13), (0, -1.2, 2.2)); h.brush((38, -33, 15), (19, 15, 18), (1.6, 1.0, 4.2)).brush((40, -72, 6), (16, 15, 19), (2.6, -1.0, 2.4)); lips(h, (0, .1, .2), (0, 0, .8), 1.0); h.target(ear_wing_decr=.3, eye_bag_incr=.45, eye_eyefold_down=.45, cheek_trans_down=.35, chin_jaw_drop_incr=.35, neck_double_incr=.25)
def adele(h):
    # Fine-boned: a narrow face, long straight nose, eyes set a little close and tilted, a composed small mouth.
    h.face(wide={120: .97, 40: .96, 0: .96, -30: .965, -66: .93, -95: .94, -115: .96, -150: 1}, high={120: 1, 0: 0, -46: -2.6, -66: -2.6, -95: -3, -115: -3, -150: 0}, ahead={120: 0, 0: 1.4, -20: 1.6, -46: 1, -66: .4, -95: 1.2, -115: 0}, half=20)
    h.eyes(1, out=-.8).lids(upper=-.5, tilt=1.6); h.brush((48, -18, 2), (14, 9, 16), (1.4, 1.2, 1.2)).brush((13, -38, 27), (8, 8, 11), (1.2, 0, .4)); lips(h, (0, .9, .9), (0, -.8, 1.2), .94)
def ren(h):
    # Soft and boyish: full cheeks, a low bridge and a small round nose, monolid eyes, a short chin.
    h.face(wide={120: 1.01, 40: 1.02, 0: 1.04, -40: 1.05, -78: 1.02, -105: .96, -125: .98, -150: 1}, high={120: 0, 0: 0, -46: 3, -78: 4, -108: 6.5, -125: 6, -150: 0}, ahead={120: 0, 18: -1.4, 0: -2.6, -16: -3.2, -46: -.6, -78: .6, -108: -1, -125: 0}, half=20)
    h.lids(upper=-1.0, tilt=1.5); h.brush((0, -40, 41), (11, 9, 12), (0, 1.4, -2.4)).brush((29, 9, 17), (16, 5, 12), (0, -.6, 1.6)).brush((38, -38, 14), (19, 15, 18), (.6, 0, 2.4)); lips(h, (0, .5, .6), (0, -.3, .6), .94)
def soren(h):
    # Weathered and square: a strong brow and jaw, deep-set eyes, a nose once broken, a long upper lip.
    h.face(wide={120: 1, 40: 1.01, 0: 1.0, -40: 1.0, -78: 1.045, -105: 1.07, -125: 1.05, -150: 1.02}, high={120: 0, 0: 0, -46: -.5, -78: -2.2, -108: -2.8, -125: -2.6, -150: 0}, ahead={120: 0, 40: -.5, 18: 2.6, 0: 0, -16: 2, -46: 1, -78: -.4, -106: 1.6, -125: 0}, half=26)
    h.lids(upper=-.7, tilt=-.4); h.brush((30, 13, 19), (18, 6, 12), (0, -1.2, 2)); h.brush((9, -18, 32), (6, 9, 9), (1.3, 0, 0)); h.brush((46, -20, 2), (15, 9, 16), (1.6, .4, 1.4)); lips(h, (0, -.4, -.5), (0, 0, -.2), 1.05)
def maren(h):
    # Open and motherly: a round full face, a broad smile, soft large eyes that turn down at the corners.
    h.face(wide={120: 1, 40: 1.01, 0: 1.02, -30: 1.035, -66: 1.05, -95: 1.05, -115: 1.03, -150: 1}, high={120: 0, 0: 0, -46: .6, -66: .5, -95: 1.5, -115: 1.5, -150: 0}, ahead={120: 0, 50: 1, 0: 0, -20: .4, -46: .6, -90: -.6, -115: 0}, half=24)
    h.eyes(1.02).lids(upper=.2, tilt=-1.6); h.brush((36, -36, 14), (20, 17, 18), (1, -.6, 2.8)).brush((0, -36, 41), (11, 9, 12), (0, -.6, 1)); lips(h, (0, .1, .2), (0, -.4, .7), 1.09)
def tess(h):
    # Small and bright: a short wide face, a snub nose, big eyes, a dimpled chin.
    h.face(wide={120: 1.01, 40: 1.02, 0: 1.03, -30: 1.03, -62: .99, -90: .95, -112: .97, -150: 1}, high={120: -2, 0: 0, -30: 2, -46: 3, -66: 4, -95: 6, -115: 5.5, -150: 0}, ahead={120: 0, 50: 1.6, 6: -1.4, -14: -2.4, -46: 0, -66: .8, -92: 0, -115: 0}, half=22)
    h.eyes(1.06, out=.4).lids(upper=.4, tilt=1.2); h.brush((0, -31, 40), (11, 9, 12), (0, 1.8, -.6)).brush((13, -34, 27), (8, 8, 11), (1.4, .4, .4)).brush((37, -30, 15), (18, 13, 17), (.6, .4, 1.8)); lips(h, (0, .8, .9), (0, -.7, 1), .98)

# Eight more nobody in the town has as their own: with the residents' they are what a made or a born person's face is put together from.
def f1(h):
    # Long and gentle: a high forehead, a long fine nose, heavy lids, a soft narrow chin.
    h.face(wide={120: .98, 40: .975, 0: .975, -30: .97, -66: .955, -95: .95, -115: .96, -150: 1}, high={120: 4, 40: 2.5, 0: 0, -46: -3.2, -66: -3.6, -95: -4.5, -115: -4, -150: 0}, ahead={120: 0, 55: 1.4, 5: 1.0, -18: 1.8, -40: 1.2, -66: 0, -95: .4, -115: 0}, half=20)
    h.lids(upper=-.6, lower=.2, tilt=-.8); h.brush((0, -34, 41), (10, 9, 12), (0, -1.2, .8)).brush((6, -16, 32), (6, 14, 10), (-.8, 0, .4)); lips(h, (0, .4, .4), (0, -.6, 1.0), 1.0)
def f2(h):
    # Round and merry: full low cheeks, a little round nose, wide eyes, a short chin, a small full mouth.
    h.face(wide={120: 1.0, 40: 1.01, 0: 1.03, -35: 1.065, -66: 1.05, -90: 1.0, -112: 1.0, -150: 1}, high={120: -2, 0: 0, -46: 2.2, -66: 3, -95: 5, -115: 5, -150: 0}, ahead={120: 0, 50: 1.2, 5: -1.4, -16: -2.4, -46: -.4, -90: -.8, -115: 0}, half=24)
    h.eyes(1.04, out=.8).lids(upper=.2, lower=.3, tilt=.2); h.brush((38, -36, 14), (20, 16, 18), (1.2, 0, 3.4)).brush((0, -34, 41), (10, 9, 12), (0, .8, -1.0)).brush((12, -36, 27), (8, 8, 11), (.8, .4, .6)); lips(h, (0, .8, 1.0), (0, -.8, 1.4), .92)
def f3(h):
    # Strong and square: a broad jaw, straight brows, a high-bridged nose, a wide firm mouth.
    h.face(wide={120: 1.0, 40: 1.0, 0: 1.01, -40: 1.02, -66: 1.055, -92: 1.09, -112: 1.06, -150: 1}, high={120: 0, 0: 0, -46: -.8, -66: -1, -95: -2, -115: -2, -150: 0}, ahead={120: 0, 20: .8, 2: 1.8, -18: 2.6, -44: .8, -66: 0, -95: 1.4, -115: 0}, half=22)
    h.lids(upper=-.2, tilt=.6); h.brush((46, -19, 4), (15, 9, 16), (1.6, .8, 1.4)).brush((13, -37, 27), (8, 8, 11), (1.0, 0, .4)); lips(h, (0, .1, .2), (0, -.4, .6), 1.08)
def f4(h):
    # Small-boned and wide-eyed: a pointed chin, hollows under the cheekbones, a low soft bridge, a full lower lip.
    h.face(wide={120: 1.0, 40: 1.01, 0: 1.01, -22: 1.02, -50: .955, -72: .92, -95: .90, -112: .94, -150: 1}, high={120: 0, 0: 0, -40: 1.2, -66: 1.2, -95: 1, -115: 1, -150: 0}, ahead={120: 0, 50: 1, 4: -1.8, -14: -2.6, -40: -.6, -66: .6, -92: 1, -115: 0}, half=22)
    h.eyes(1.05, out=.3).lids(upper=.3, lower=.3, tilt=2.2); h.brush((44, -18, 5), (15, 9, 16), (1.8, 1.4, 2.0)).brush((0, -33, 41), (10, 9, 12), (0, .6, -.8)); lips(h, (0, .5, .8), (0, -1.4, 2.2), .97)
def m1(h):
    # Round-faced and easy: full cheeks, a soft short jaw, a broad low nose, wide-open eyes.
    h.face(wide={120: 1.01, 40: 1.02, 0: 1.04, -40: 1.08, -78: 1.07, -105: 1.02, -125: 1.03, -150: 1.02}, high={120: -2, 0: 0, -46: 2, -78: 3, -108: 5, -125: 5, -150: 0}, ahead={120: 0, 18: -.6, 0: -1.6, -18: -2.2, -46: 0, -78: .4, -108: -.8, -125: 1}, half=22)
    h.eyes(1.03, out=.8).lids(upper=.3, tilt=.2); h.brush((38, -36, 14), (20, 16, 18), (1.0, 0, 3.2)).brush((14, -44, 27), (9, 9, 12), (2.6, .2, .8)).brush((0, -42, 42), (11, 9, 12), (0, .6, -.8)); lips(h, (0, .8, 1.4), (0, -.9, 1.6), .98)
def m2(h):
    # High-boned and long: hollow cheeks, a beaked fine nose, deep eyes tilted up, a narrow full mouth.
    h.face(wide={120: .99, 40: .98, 0: .985, -22: 1.01, -50: .95, -78: .94, -105: .97, -125: .97, -150: 1}, high={120: 3, 40: 1.5, 0: 0, -46: -2.5, -78: -3, -108: -4.5, -125: -4, -150: 0}, ahead={120: 0, 18: 1.2, 0: 1.4, -18: 3.6, -36: 2.2, -46: .8, -78: 0, -106: 1.6, -125: 0}, half=18)
    h.lids(upper=-.4, tilt=1.8); h.brush((47, -20, 3), (15, 9, 16), (2.4, 1.2, 2.2)).brush((44, -52, 0), (15, 14, 20), (-2.0, 0, -1.8)).brush((0, -44, 42), (9, 9, 12), (0, -1.4, .4)).brush((13, -45, 27), (8, 8, 11), (-1.0, 0, 0)); lips(h, (0, .7, 1.2), (0, -.8, 1.4), .93)
def m3(h):
    # Broad and open: a wide forehead, wide-set eyes, a full nose, full lips, a round chin.
    h.face(wide={120: 1.02, 40: 1.035, 0: 1.035, -40: 1.03, -78: 1.02, -105: 1.0, -125: 1.01, -150: 1}, high={120: 0, 0: 0, -46: -.4, -78: -.6, -108: -1, -125: -1, -150: 0}, ahead={120: 0, 50: 1.4, 18: 0, 0: -1.0, -16: -1.4, -46: 1.6, -78: 2.0, -106: 0, -125: 0}, half=26)
    h.eyes(1.02, out=1.4).lids(upper=.1, tilt=.8); h.brush((14, -44, 28), (10, 9, 12), (3.4, 0, 1.4)).brush((0, -42, 42), (12, 10, 12), (0, -.2, .2)).brush((46, -20, 4), (15, 9, 16), (1.6, .8, 1.4)); lips(h, (0, 1.3, 2.4), (0, -1.5, 2.8), 1.06)
def m4(h):
    # Neat and boyish: a short straight nose, an even oval, a light jaw with a small square chin.
    h.face(wide={120: .99, 40: .99, 0: .99, -40: .98, -78: .955, -105: .95, -125: .96, -150: 1}, high={120: 0, 0: 0, -46: 2.6, -78: 2.6, -108: 3, -125: 3, -150: 0}, ahead={120: 0, 40: .8, 18: -1, 0: -.6, -20: -.6, -46: -.4, -78: .4, -106: 1.8, -125: 0}, half=20)
    h.eyes(1.03).lids(upper=.2, tilt=.9); h.brush((0, -41, 42), (9, 9, 12), (0, 1.8, -1.6)).brush((13, -44, 27), (8, 8, 11), (-1.0, .4, 0)); lips(h, (0, .6, .8), (0, -.5, 1.0), .98)

# ---------------------------------------------------------------- noses and jaws of their own

def marks(h):
    """The few points a nose and a jaw are made from, on a head already changed."""
    P = h.P; f = h.a.skin & (h.w > .9) & (np.abs(P[:, 0]) < 3); my = P[h.a.lm['lipLoop'], 1]; my = my[np.abs(P[h.a.lm['lipLoop'], 0]) < 10].mean()
    def at(y0, y1, best): i = np.where(f & (P[:, 1] > y0) & (P[:, 1] < y1) & (P[:, 2] > -5))[0]; return P[i[best(P[i, 2])]].copy() if len(i) else np.array([0, (y0 + y1) / 2, 25.])
    m = dict(nasion=at(-12, 12, np.argmin), noseTip=at(my + 12, -16, np.argmax), seam=np.array([0, my, 0.])); m['subnasale'] = at(my + 6, m['noseTip'][1] - 3, np.argmin); m['lipUp'] = at(my + 1, my + 8, np.argmax); m['chin'] = at(my - 48, my - 17, np.argmax); return m

def nose(h, bridge=1.0, hump=0, root=0, tip=1.0, ball=0, out=0, lift=0, long=0, wings=1.0):
    """A nose by what one tells noses apart by. bridge, tip, wings: how broad (1 as it is); hump: the bridge's middle out or (below 0) scooped;
    root: how far it stands out between the eyes; ball: the tip laid on a round of this radius (0 leaves it); out, lift, long: the tip ahead,
    turned up, further down. Millimetres."""
    P, m = h.P, marks(h); ny, ty, by, tz = m['nasion'][1], m['noseTip'][1], m['subnasale'][1], m['noseTip'][2]; lip = m['lipUp'][1]
    x, y, z = np.abs(P[:, 0]), P[:, 1].copy(), P[:, 2]; u = (ny - y) / (ny - ty); side = np.exp(-(x / (15 + 5 * np.clip(u, 0, 1))) ** 4) * ease(-6, 8, z) * h.w * h.a.skin
    mid = ease(-.15, .2, u) * (1 - ease(.62, .92, u)); end = ease(.62, .92, u) * (1 - ease(1.18, 1.5, u)); core = np.exp(-(x / 11.5) ** 4)
    wing = np.exp(-((u - 1.02) / .30) ** 2) * ease(6, 11, x) * np.exp(-(x / 24) ** 6) * ease(-10, 6, z) * h.w * h.a.skin
    P[:, 0] *= 1 + ((bridge - 1) * mid * core + (tip - 1) * end * np.exp(-(x / 12) ** 4) * ease(tz - 24, tz - 10, z)) * side + (wings - 1) * wing
    ridge = np.exp(-(x / 9.0) ** 2)
    P[:, 2] += side * (hump * np.exp(-((u - .48) / .27) ** 2) * ridge + root * np.exp(-((u - .04) / .30) ** 2) * np.exp(-(x / 9) ** 2) + out * np.exp(-((u - 1) / .42) ** 2) * np.exp(-(x / 12) ** 2))
    # further down, the lip under it closes up; turned up, the tip rises and the wings' feet stay
    drop = np.where(u < 1.1, ease(.15, 1.0, u), 1 - ease(1.1, max(1.35, (ny - lip) / (ny - ty)), u)); P[:, 1] += -long * drop * np.exp(-(x / 21) ** 4) * ease(-8, 6, z) * h.w * h.a.skin
    P[:, 1] += lift * np.exp(-((u - 1.0) / .42) ** 2) * np.exp(-(x / 12) ** 2) * ease(tz - 30, tz - 4, z) * side; P[:, 2] -= .25 * max(0, lift) * np.exp(-((u - .75) / .25) ** 2) * np.exp(-(x / 9) ** 2) * side
    if ball:
        t = marks(h)['noseTip']; c = np.array([0, t[1] + .4, t[2] - ball]); d = np.linalg.norm((P - c) / [ball, ball, ball], axis=1); g = np.exp(-(np.abs(P[:, 0]) / (ball * .95)) ** 4 - ((P[:, 1] - c[1]) / (ball * .9)) ** 4) * ease(c[2] - 2, c[2] + ball * .45, P[:, 2]) * h.w * h.a.skin
        h.onto(c, (ball, ball * .96, ball), .72 * g)
    q = np.exp(-(np.abs(P[:, 0]) / 17) ** 4) * ease(-.3, .1, u) * (1 - ease(1.0, 1.2, u)) * h.w * (P[:, 2] > 0); h.smooth(q, 7, .45); return h

def jaw(h, wide=1.0, angle=1.0, chin=1.0, long=0, out=0, square=0, point=0):
    """A jaw: wide at the mouth's height, angle at its corners below the ears, chin's breadth; the chin longer, further out; its corners squared
    (millimetres out) or its middle drawn to a point (millimetres down)."""
    m = marks(h); cy, my = m['chin'][1], m['seam'][1]; k = lambda y: (y - my) / (cy - my); P = h.P; y = P[:, 1]; v = k(y); x = np.abs(P[:, 0]); f = h.w * ease(-100, -60, P[:, 2])
    low = ease(-.75, .35, v) * (1 - ease(1.9, 3.2, v)); back = ease(-18, -48, P[:, 2]); front = 1 - back
    P[:, 0] *= 1 + f * low * ((wide - 1) * front * (1 - .3 * ease(.3, 1.1, v)) + (angle - 1) * back)
    c = ease(.35, 1.15, v) * (1 - ease(1.7, 2.8, v)) * ease(-45, 0, P[:, 2]) * h.w; P[:, 0] *= 1 + (chin - 1) * .85 * c
    P[:, 1] -= long * ease(-.1, 1.0, v) * (1 - ease(2.4, 4.4, v)) * ease(-75, -15, P[:, 2]) * h.w
    x = np.abs(P[:, 0]); P[:, 2] += out * np.exp(-((v - 1.0) / .55) ** 2) * np.exp(-(x / 20) ** 2) * h.w * ease(-20, 0, P[:, 2])
    if square: m = marks(h); h.brush((15, m['chin'][1] - 3, m['chin'][2] - 5), (9, 9, 12), (square, -.35 * square, .5 * square))
    if point: m = marks(h); h.brush((0, m['chin'][1] - 6, m['chin'][2] - 3), (16, 12, 18), (0, -point, .2 * point))
    # (And the cheek runs into it as one plane.)
    P = h.P; v = k(P[:, 1]); x = np.abs(P[:, 0]); h.fair(.8 * ease(-.1, .5, v) * (1 - ease(2.2, 3.2, v)) * ease(-95, -60, P[:, 2]) * ease(13, 22, h.ring) * (ease(12, 24, x) if not square else ease(20, 30, x)), 60); return h

def apart(h, mm):
    """The eyes further from each other, or nearer: the balls, the lids and the brows over them."""
    return h.eyes(1, out=mm)

# Each resident as their own face says it, with the nose and the jaw nobody else has. (Their first shapes stay as they were: people made of
# their parts before this are what they were.)
def plus(f, n, j, eyes=0):
    def g(h): f(h); eyes and apart(h, eyes); nose(h, **n); jaw(h, **j)
    return g
OWN_W = {
    'mira+': plus(mira, dict(bridge=.74, hump=-2.4, tip=.86, ball=8.6, lift=3.2, long=-2.0, wings=.86), dict(wide=.95, angle=.93, chin=.72, point=2.4), .5),
    'nia+': plus(nia, dict(bridge=1.04, root=-1.0, hump=.6, tip=1.10, ball=11.5, out=-.8, wings=1.17), dict(wide=.95, angle=1.05, chin=.84, long=1.5, out=1.0)),
    'adele+': plus(adele, dict(bridge=.76, root=2.2, hump=2.6, tip=.76, out=1.4, lift=-1.6, long=2.4, wings=.84), dict(wide=.92, angle=.98, chin=.80, long=1.6, out=1.6), -.9),
    'maren+': plus(maren, dict(bridge=.88, hump=-.8, tip=1.08, ball=11.0, lift=.6, long=.6, wings=1.04), dict(wide=1.08, angle=.98, chin=1.14, long=-1.2, out=-1.0)),
    'tess+': plus(tess, dict(bridge=.90, hump=-2.0, root=-1.2, tip=.94, ball=9.4, lift=2.0, long=-2.6, wings=1.04), dict(wide=1.0, angle=.94, chin=.88, long=-1.8), .9)}
OWN_M = {
    'jonah+': plus(jonah, dict(bridge=.78, root=1.4, hump=.4, tip=.80, out=1.2, long=1.6, wings=.86), dict(wide=.93, angle=.92, chin=.84, long=3.0, out=1.4)),
    'hugo+': plus(hugo, dict(bridge=1.02, hump=2.8, tip=1.18, ball=13.0, out=2.0, lift=-1.6, long=2.4, wings=1.10), dict(wide=1.07, angle=1.04, chin=1.12, out=-1.4)),
    'ren+': plus(ren, dict(bridge=.86, root=-1.0, hump=-1.2, tip=.92, ball=9.6, lift=1.6, long=-2.2, wings=.94), dict(wide=.96, angle=.92, chin=.80, long=-1.0, point=1.0), .8),
    'soren+': plus(soren, dict(bridge=.92, root=2.0, hump=4.0, tip=.94, out=.6, lift=-1.0, long=1.4, wings=1.0), dict(wide=1.04, angle=1.10, chin=1.18, square=2.8, long=1.4, out=1.6), -.6)}
def _made(base, eyes, n, j): return plus(base, n, j, eyes)
# And ten more for people made from now on, the ends of what noses, jaws and the space between eyes are like.
NEW_W = {
    'g1': _made(f1, -1.2, dict(bridge=.76, root=2.0, hump=3.4, tip=.78, lift=-2.2, long=3.2, wings=.84, out=1.0), dict(wide=.90, angle=.92, chin=.74, long=2.6, point=1.4)),
    'g2': _made(f2, 1.6, dict(bridge=.94, root=-1.8, hump=-2.2, tip=1.0, ball=10.0, lift=2.6, long=-3.0, wings=1.06), dict(wide=1.07, angle=.96, chin=.92, long=-2.4, out=-1.2)),
    'g3': _made(f3, -.4, dict(bridge=.80, root=2.8, hump=1.2, tip=.88, out=1.6, long=1.0, wings=.92), dict(wide=1.05, angle=1.10, chin=1.18, square=2.0, out=1.2)),
    'g4': _made(f4, .8, dict(bridge=.72, hump=-3.0, tip=.80, ball=8.0, lift=3.6, long=-1.2, wings=.80), dict(wide=.90, angle=.90, chin=.66, point=3.0)),
    'g5': _made(nia, .6, dict(bridge=1.16, root=-1.6, hump=-.6, tip=1.18, ball=12.5, wings=1.26, out=-1.2), dict(wide=1.02, angle=1.04, chin=1.0, long=.6))}
NEW_M = {
    'h1': _made(m2, -1.0, dict(bridge=.80, root=2.0, hump=4.6, tip=.82, lift=-2.6, long=3.0, wings=.88, out=1.2), dict(wide=.91, angle=.95, chin=.82, long=3.2, out=.6)),
    'h2': _made(m1, 1.4, dict(bridge=1.0, root=-1.6, hump=-1.6, tip=1.06, ball=11.6, lift=2.0, long=-2.6, wings=1.10), dict(wide=1.06, angle=.98, chin=.96, long=-2.4, out=-1.6)),
    'h3': _made(m4, 0, dict(bridge=.78, root=1.6, hump=.2, tip=.80, out=1.8, wings=.84, long=.4), dict(wide=1.0, angle=1.08, chin=1.20, square=3.2, long=1.0, out=2.0)),
    'h4': _made(m3, .8, dict(bridge=1.18, root=-1.2, hump=.4, tip=1.20, ball=13.4, wings=1.24), dict(wide=1.05, angle=1.08, chin=1.06, long=.8)),
    'h5': _made(m4, .5, dict(bridge=.78, hump=-2.4, tip=.84, ball=8.8, lift=3.0, long=-1.6, wings=.86), dict(wide=.90, angle=.88, chin=.70, point=2.6, long=1.2))}

WOMEN, MEN = dict(mira=mira, nia=nia, adele=adele, maren=maren, tess=tess, f1=f1, f2=f2, f3=f3, f4=f4), dict(jonah=jonah, hugo=hugo, ren=ren, soren=soren, m1=m1, m2=m2, m3=m3, m4=m4)
def everyone(a): return {**{n: own(woman, a, 0, f) for n, f in WOMEN.items()}, **{n: own(man, a, 1, f) for n, f in MEN.items()}, **{n: own(woman, a, 0, f) for n, f in {**OWN_W, **NEW_W}.items()}, **{n: own(man, a, 1, f) for n, f in {**OWN_M, **NEW_M}.items()}}

def lower(a):
    """How far each point goes with the lower jaw, 0 to 1."""
    i, t = a.targets['expr-jaw']; o, k = t['offset'], t['count']; d = np.zeros(len(a.P)); np.add.at(d, a.ti[o:o + k], a.td[o:o + k, 1] * t['scale']); return ease(.15, .7, d / d.min())

def smiles(a, base):
    """Two shapes on a frame's own head. The smile: the corners go back and up into the cheek, both lips stretch thin and flat, the cheeks
    rise and the lower lids with them. The grin, over it: the upper lip is drawn up off the teeth, thinner still, and the lower one lets go."""
    h = base(a); P = h.P; lip = a.lm['lipLoop']; my = P[lip, 1].mean(); cx = np.abs(P[a.lm['mouthCorners'], 0]).max(); cy = P[a.lm['mouthCorners'], 1].mean()
    x = np.abs(P[:, 0]); u = np.clip(x / cx, 0, 1.25); s = np.sign(P[:, 0]); v_ = np.minimum(u, 1)
    # (Which lip a point goes with is told by what the jaw takes with it: behind the line the two overlap, and their heights say nothing.)
    U = 1 - lower(a); mid = lambda r, up: P[(h.ring == r) & (x < 3) & ((U > .5) == up) & (np.abs(P[:, 1] - my) < 25)]
    front = lambda up: max(range(3, 11), key=lambda r: (mid(r, up)[:, 1].mean() * (-1 if up else 1)) if len(mid(r, up)) else -999)
    ru, rl, re = front(True), front(False), 14; rs = (ru, rl); q = np.clip((h.ring - np.where(U > .5, ru, rl)) / (re - np.where(U > .5, ru, rl)), 0, 1); red = np.where(U > .5, mid(re, True)[:, 1].mean() - mid(ru, True)[:, 1].mean(), mid(rl, False)[:, 1].mean() - mid(re, False)[:, 1].mean()) * (1 - .55 * v_ ** 2)
    mouth = (h.ring <= re) | a.inside & (np.hypot(P[:, 0], P[:, 1] - my) < 45) & (P[:, 2] > -25); q = np.where(a.inside, 0, q)
    deep = np.where(a.inside, np.clip(1 - (10 - P[:, 2]) / 40, 0, 1), 1)[:, None]; plump = 4 * q * (1 - q)
    def sheet(d, points, low, top, wide=.5):
        """The mouth's own move carried over the cheeks, through the points given."""
        known = mouth.copy(); d = d.copy()
        for at, r, mv in points:
            for sx in (1, -1): k = a.skin & ~mouth & (np.linalg.norm(P - np.array(at) * [sx, 1, 1], axis=1) < r); known |= k; d[k] = np.array(mv) * [sx, 1, 1]
        loops = np.r_[a.lm['eyeLoopL'], a.lm['eyeLoopR']]
        for n in 'LR':
            c = h.joint('eye' + n); r = np.linalg.norm(h.joint('eyeTop' + n) - c); l = P[a.lm['eyeLoop' + n]]; x0, x1 = l[:, 0].min(), l[:, 0].max(); e = P - c; t = np.clip((P[:, 0] - x0) / (x1 - x0), 0, 1); line = np.interp(P[:, 0], [x0, x1], [l[l[:, 0].argmin(), 1], l[l[:, 0].argmax(), 1]])
            k = (np.linalg.norm(e, axis=1) < r * 1.32) & (e[:, 2] > 0) & (P[:, 1] < line - .3); known |= k; d[k] = np.c_[0 * t, low * np.sin(np.pi * t) ** .8, .3 * low * np.sin(np.pi * t)][k]
        free = (h.w > .5) & (P[:, 2] > -50) & (P[:, 1] < 4) & (P[:, 1] > my - 36) & ~((x < 13) & (P[:, 1] > my + 20)) & ~np.isin(np.arange(len(P)), loops)
        o = h.spread(known, d, free); o[mouth & a.inside] = d[mouth & a.inside]; return o
    ey = h.joint('eyeL')[1]; ch = (cy - ey) / -58.0
    # ---- the smile
    d = np.zeros_like(P); d[:, 0] = s * 6.6 * u; d[:, 1] = 7.0 * v_ ** 1.7 + 5 * (u - v_) - 1.0 + (U * -.30 + (1 - U) * .20) * red * q; d[:, 2] = -(5.2 * u ** 2 + .9) - 1.4 * plump * (1 - .5 * v_) + U * 2.0 * (1 - q) * (1 - v_ ** 2)
    one = sheet(d * deep, [((37, -26 * ch, 16), 6, (1.8, 6.0, 5.4)), ((32, -15 * ch, 14), 4, (.3, 3.2, 1.8)), ((55, -32 * ch, -8), 5, (1.4, 2.6, 1.4)), ((cx + 9, cy + 9, 14), 4, (5.4, 6.2, 1.6)), ((cx - 1, cy + 14, 26), 3, (2.6, 3.0, -1.2))], 2.3, 0)
    # ---- the grin over it
    lift = np.minimum(5.0, 2.4 + .40 * red); more = 1.35 if base is man else 1; arc = np.clip(1 - v_ ** 2.6, 0, 1); d = np.zeros_like(P)
    d[:, 0] = s * 2.4 * u; d[:, 1] = 1.6 * v_ ** 2 + U * (lift * (1 - q) + 2.2 * q) * arc - (1 - U) * (4.4 * (1 - q) + 3.5 * q) * more * np.clip(1 - v_ ** 2, 0, 1); d[:, 2] = -(2.2 * u ** 2) - (U * 1.0 + (1 - U) * .5) * arc - .5 * plump
    # (The lip keeps a little of its red facing forward: it is drawn over the teeth, never rolled under.)
    two = sheet(d * deep, [((37, -26 * ch, 16), 6, (.9, 2.6, 2.4)), ((32, -15 * ch, 14), 4, (.1, 1.4, .8)), ((cx + 9, cy + 9, 14), 4, (2.6, 2.6, 1.2)), ((cx - 1, cy + 14, 26), 3, (1.2, 1.4, -.8))], 1.0, 0)
    return h, one, two, rs

def smiling(a, h, one, two, rs, w=1, g=1, yaw=0, size=460):
    """Clay with the mouth's inside and the teeth in it, as the game makes them."""
    P = h.P + one * w + two * g; t = teeth(a, h, one, two, rs); inside = a.tri[np.isin(a.region[a.triR[:, 0]], [a.regions.index('mouth')])]
    n = len(P); V = np.vstack([P, t[0]]); tri = np.vstack([a.skinTri, inside, t[1] + n]); col = np.vstack([np.tile([.80, .62, .52], (n, 1)), t[2]]); col[:n][a.inside & (P[:, 1] < -30)] = [.16, .05, .05]
    U = 1 - lower(a); red = (h.ring >= np.where(U > .5, rs[0], rs[1]) - 3) & (h.ring < 14); col[:n][red] = [.72, .40, .36]
    class A: pass
    b = A(); b.__dict__.update(a.__dict__); b.tri = tri; b.skinTri = tri
    return clay(b, V * MM, h.J * MM, yaw, size, at=np.array([0, -.030, -.02]), fov=13, iris=.0069, paint=col)

def teeth(a, h, one, two, rs, n=57):
    """The upper row, fitted behind the lips as they are in the grin: along the inside of the upper lip's edge, down to a soft arc above the lower one."""
    P = h.P + one + two; cx = np.abs(P[a.lm['mouthCorners'], 0]).max(); U = 1 - lower(a); k = np.where((h.ring == rs[0]) & (U > .5))[0]; l = np.where((h.ring == rs[1]) & (U <= .5))[0]
    X = np.linspace(-.9, .9, n) * cx
    def line(v, x): o = np.argsort(P[v, 0]); return np.interp(x, P[v[o], 0], P[v[o], 1]), np.interp(x, P[v[o], 0], P[v[o], 2])
    yu, z = line(k, X); yl, _ = line(l, X); z0 = z[n // 2]; e = np.abs(X) / cx; z = np.minimum(z, z0 - (z0 - np.interp(.9 * cx, X, z)) * (e / .9) ** 2.2) - 1.9 - 1.5 * e ** 4
    tooth = np.abs(np.sin(np.linspace(0, 1, n) * np.pi * 8)); bottom = yu + (yl - yu) * .80 + .7 * (1 - tooth ** .5) * (1 - e); top = yu + 6
    V = np.concatenate([np.c_[X, top, z - .8], np.c_[X, (top + bottom) / 2, z], np.c_[X, bottom, z - .3]]); i = np.arange(n - 1); T = np.concatenate([np.c_[i, i + n, i + 1], np.c_[i + 1, i + n, i + n + 1], np.c_[i + n, i + 2 * n, i + n + 1], np.c_[i + n + 1, i + 2 * n, i + 2 * n + 1]])
    c = np.array([.95, .90, .80]) * ((.86 + .14 * tooth ** .35) * (1 - .45 * (e / .9) ** 3))[:, None]; return V, T, np.concatenate([c * .7, c * .95, c])

PARTS = ('face', 'eyes', 'nose', 'mouth', 'jaw')
def parts(a):
    """How much of each vertex belongs to each part of a face, summing to one: what lets a nose come from one face and a mouth from another without a seam."""
    f, m = woman(a), man(a); out = 0
    for h in (f, m):
        P, x = h.P, np.abs(h.P[:, 0]); y = P[:, 1]; e = h.joint('eyeL'); my = P[a.lm['lipLoop'], 1].mean(); tip = landmarks(h)['noseTip'][1]
        eyes = np.exp(-(np.maximum(0, np.abs(x - e[0] * .95) - 12) / 9) ** 2 - (np.maximum(0, np.abs(y - 5) - 11) / 6) ** 2) * ease(-55, -25, P[:, 2]) * 3
        nose = np.exp(-(x / 15) ** 4 - (np.maximum(0, np.abs(y - tip * .55) - abs(tip) * .55) / 7) ** 2) * ease(-15, 5, P[:, 2]) * 4
        mouth = np.exp(-(np.maximum(0, x - 20) / 9) ** 2 - (np.maximum(0, np.abs(y - my) - 8) / 6) ** 2) * ease(-40, -10, P[:, 2]) * 4; mouth[a.inside & (y < -25)] = 40; eyes[a.inside & (y > -15)] = 40
        jaw = ease(my + 8, my - 16, y) * 1.6; q = np.stack([np.full(len(P), .7), eyes, nose, mouth, jaw]); out = out + q / q.sum(0)
    A = a.neighbours(); out /= 2
    for _ in range(4): out = np.stack([.5 * q + .5 * (A @ q) for q in out])
    out[:, a.inside] = np.where(out[:, a.inside] == out[:, a.inside].max(0), 1, 0); return out / out.sum(0)
JOINT_PART = dict(eye=1, mouth=3, teeth=3, tongue=3, jaw=4)

def a_rings(a): return woman(a).ring

def pack(a, shapes, path=GAME + '/people/heads.bin'):
    """{name: (dP, dJ)} in millimetres of the drawn head, written in the asset's own metres."""
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, 'wb') as f:
        f.write(b'HEARTHHD' + struct.pack('<ii', len(shapes), len(a.J)))
        for n, (dP, dJ) in shapes.items():
            d = dP * MM / 1.089; i = np.where(np.abs(d).max(1) > 1e-6)[0]; k = np.abs(d).max() / 32000 + 1e-12
            f.write(n.encode().ljust(16, b'\0') + struct.pack('<if', len(i), k) + i.astype('<u2').tobytes() + np.round(d[i] / k).astype('<i2').tobytes() + (dJ * MM / 1.089).astype('<f4').tobytes())
        q = np.round(parts(a) * 255).astype('u1'); f.write(b'PART' + struct.pack('<ii', *q.shape) + q.tobytes())
        f.write(bytes(next((k for n, k in JOINT_PART.items() if j.startswith(n)), 0) for j in a.joints))
        h = a_rings(a); U = 1 - lower(a)
        for up in (1, 0): i = np.where((h == 3) & ((U > .5) == bool(up)))[0]; i = i[np.argsort(a.P[i, 0])]; f.write(b'LIPS' + struct.pack('<i', len(i)) + i.astype('<u2').tobytes())
    print(path, os.path.getsize(path) // 1024, 'KB', list(shapes))
def delta(h): return h.P - h.P0, h.J - h.J0

if __name__ == '__main__':
    a = Asset()
    if '--marks' in sys.argv:
        for g in ('female', 'male'): print(g); print('\n'.join(f'  {k:12} {np.round(v, 1)}' for k, v in landmarks(Head(a, {f"race-{g}": 1})).items()))
    if '--woman' in sys.argv: show('w', [Tools(a, {'race-female': 1, **closed()}), woman(a)], 560, iris=.0066)
    if '--all' in sys.argv: show('w', [woman(a), man(a), child(a)], 480, iris=.0069)
    if '--them' in sys.argv:
        e = everyone(a); f = os.path.expanduser('~/tower-work/out/people/them.png'); g = list(e.items())
        col([row([h.look(y, 330, iris=.0069) for n, h in g[i:i + 5]] + [Image.new('RGB', (330, 330))] * (5 - len(g[i:i + 5]))) for i in (0, 5) for y in (0, .72)]).save(f)
    if '--export' in sys.argv: 
        c = child(a); z = np.zeros_like(c.J); f, m = smiles(a, woman), smiles(a, man)
        pack(a, {'woman': delta(woman(a)), 'man': delta(man(a)), 'child': (c.P - c.P1, c.J - c.J1), 'smileF': (f[1], z), 'grinF': (f[2], z), 'smileM': (m[1], z), 'grinM': (m[2], z), **{n: (h.P - h.P1, h.J - h.J1) for n, h in everyone(a).items()}})
