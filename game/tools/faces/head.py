"""The MakeHuman asset (models/human.bin) in numpy, and a clay render of a head: what the face sculpting looks through."""
import json, struct, os, ctypes, subprocess
import numpy as np
np.seterr(all='ignore')
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__)); GAME = os.path.dirname(os.path.dirname(HERE))

class Asset:
    def __init__(s, path=GAME + '/models/human.bin'):
        b = open(path, 'rb').read(); n = struct.unpack('<I', b[12:16])[0]; h = json.loads(b[16:16 + n]); o = 16 + (n + 3) // 4 * 4
        T = dict(positions='f4', remap='u2', uvs='f4', region='u1', index='u2', skinIndex='u1', skinWeight='u1', jointBase='f4', targetIndex='u2', targetDelta='i2', targetJoints='f4', landmarks='u2')
        c = {k: np.frombuffer(b, '<' + t if t[0] != 'u' or t != 'u1' else t, offset=o + h['chunks'][k][0], count=h['chunks'][k][1] // np.dtype(t).itemsize) for k, t in T.items()}
        s.h = h; s.P = c['positions'].reshape(-1, 3).astype('f8'); s.remap = c['remap'].astype(int); s.tri = s.remap[c['index'].astype(int)].reshape(-1, 3); s.triR = c['index'].astype(int).reshape(-1, 3)
        s.region = c['region']; s.regions = h['regions']; s.si = c['skinIndex'].reshape(-1, 4); s.sw = c['skinWeight'].reshape(-1, 4) / 255.
        s.joints = {n: i for i, n in enumerate(h['joints'])}; s.J = c['jointBase'].reshape(-1, 3).astype('f8'); s.ti = c['targetIndex'].astype(int); s.td = c['targetDelta'].reshape(-1, 3); s.tj = c['targetJoints'].reshape(len(h['targets']), -1, 3)
        s.targets = {t['name']: (i, t) for i, t in enumerate(h['targets'])}
        s.lm = {k: c['landmarks'][v[0]:v[0] + v[1]].astype(int) for k, v in h['landmarks'].items()}
        s.head = (s.sw * (s.si == h['bones'].index('head'))).sum(1)
        ok = np.zeros(len(s.P), bool); ok[s.remap[np.isin(s.region, [s.regions.index('head'), s.regions.index('body')])]] = True
        inside = np.zeros(len(s.P), bool); inside[s.remap[~np.isin(s.region, [s.regions.index('head'), s.regions.index('body')])]] = True
        s.skin = ok & ~inside; s.inside = inside
        reg = s.region[s.triR[:, 0]]; s.skinTri = s.tri[np.isin(reg, [s.regions.index('head'), s.regions.index('body')])]
    def morph(s, weights):
        P = s.P.copy(); J = s.J.copy()
        for n, w in weights.items():
            i, t = s.targets[n]; a, k = t['offset'], t['count']; np.add.at(P, s.ti[a:a + k], s.td[a:a + k] * (w * t['scale'])); J += s.tj[i] * w
        return P, J
    def neighbours(s):
        if not hasattr(s, '_nb'):
            import scipy.sparse as sp
            e = np.vstack([s.tri[:, [0, 1]], s.tri[:, [1, 2]], s.tri[:, [2, 0]]]); n = len(s.P); A = sp.coo_matrix((np.ones(len(e) * 2), (np.r_[e[:, 0], e[:, 1]], np.r_[e[:, 1], e[:, 0]])), (n, n)).tocsr(); A.data[:] = 1
            s._nb = sp.diags(1 / np.maximum(1, A.sum(1).A1 if hasattr(A.sum(1), 'A1') else np.asarray(A.sum(1)).ravel())) @ A
        return s._nb

def normals(P, tri):
    N = np.zeros_like(P); n = np.cross(P[tri[:, 1]] - P[tri[:, 0]], P[tri[:, 2]] - P[tri[:, 0]])
    for i in range(3): np.add.at(N, tri[:, i], n)
    return N / np.maximum(1e-12, np.linalg.norm(N, axis=1))[:, None]

_lib = None
def lib():
    global _lib
    if _lib is None:
        so = '/tmp/hearth-raster.so'
        if not os.path.exists(so): subprocess.check_call(['cc', '-O3', '-shared', '-fPIC', '-o', so, HERE + '/raster.c'])
        _lib = ctypes.CDLL(so)
    return _lib

def sphere(c, r, iris=0.0059, n=40):
    u, v = np.meshgrid(np.linspace(0, np.pi, n), np.linspace(0, 2 * np.pi, n), indexing='ij'); d = np.stack([np.sin(u) * np.cos(v), np.sin(u) * np.sin(v), np.cos(u)], -1).reshape(-1, 3)
    i = np.arange((n - 1) * n).reshape(n - 1, n)[:, :-1].ravel(); t = np.vstack([np.c_[i, i + n, i + 1], np.c_[i + 1, i + n, i + n + 1]]); rho = np.hypot(d[:, 0], d[:, 1]) * r; f = d[:, 2] > 0
    col = np.where((f & (rho < iris * .42))[:, None], [.03] * 3, np.where((f & (rho < iris))[:, None], [.25, .36, .30], [.86, .84, .82])); return c + d * r, t, d, col

def clay(a, P, J, yaw=0, size=420, rise=0.02, dist=1.06, fov=24, at=None, iris=0.0059, paint=None, lips=True):
    """A head in soft grey light. yaw as the Studio's: the camera goes round to the person's left."""
    eyeL, eyeR = J[a.joints['eyeL']], J[a.joints['eyeR']]; r = np.linalg.norm(J[a.joints['eyeTopL']] - eyeL)
    c = (eyeL + eyeR) / 2 + [0, -0.028, -0.03] if at is None else at
    N = normals(P, a.tri); col = np.tile([.80, .62, .52], (len(P), 1)) if paint is None else paint
    V, T, n, C = [P], [a.skinTri], [N], [col]; o = len(P)
    for e in (eyeL, eyeR):
        v, t, m, k = sphere(e, r, iris, 64); V.append(v); T.append(t + o); n.append(m); C.append(k); o += len(v)
    V, T, n, C = map(np.vstack, (V, T, n, C))
    eye = c + dist * np.array([np.sin(yaw), rise, np.cos(yaw)]); f = c - eye; f /= np.linalg.norm(f); right = np.cross(f, [0, 1, 0]); right /= np.linalg.norm(right); up = np.cross(right, f)
    d = V - eye; z = d @ f; s2 = size * 2; k = s2 / 2 / np.tan(np.radians(fov / 2)); xy = np.stack([s2 / 2 + d @ right / z * k, s2 / 2 - d @ up / z * k, z], 1).astype('f4')
    at_ = np.hstack([n, C]).astype('f4'); zb = np.full(s2 * s2, 1e9, 'f4'); out = np.zeros((s2 * s2, 6), 'f4'); T = np.ascontiguousarray(T, 'i4')
    lib().raster(s2, s2, len(T), T.ctypes.data_as(ctypes.c_void_p), xy.ctypes.data_as(ctypes.c_void_p), 6, at_.ctypes.data_as(ctypes.c_void_p), zb.ctypes.data_as(ctypes.c_void_p), out.ctypes.data_as(ctypes.c_void_p))
    nn = out[:, :3]; nn = nn / np.maximum(1e-6, np.linalg.norm(nn, axis=1))[:, None]
    def L(v): v = np.array(v, float); return v / np.linalg.norm(v)
    key = np.clip((nn @ L([.45, .55, .75]) + .25) / 1.25, 0, 1); fill = np.clip((nn @ L([-.8, .1, .5]) + .3) / 1.3, 0, 1); sky = .5 + .5 * nn[:, 1]
    lit = .92 * key + .22 * fill + .22 * sky; img = np.clip(out[:, 3:] * lit[:, None], 0, 1) ** .8; img[zb > 1e8] = [.70, .71, .72]
    # ambient shade from depth: hollows read
    from scipy.ndimage import gaussian_filter
    Z = zb.reshape(s2, s2).copy(); m = Z < 1e8; Z[~m] = np.median(Z[m]) + .1; ao = np.clip((gaussian_filter(Z, 10) - Z) * -28, 0, .45); img = img.reshape(s2, s2, 3) * (1 - ao * m)[..., None]
    return Image.fromarray((np.clip(img, 0, 1) * 255).astype('u1')).resize((size, size), Image.LANCZOS)

def row(ims):
    r = Image.new('RGB', (sum(i.width for i in ims), ims[0].height)); x = 0
    for i in ims: r.paste(i, (x, 0)); x += i.width
    return r
def col(ims):
    r = Image.new('RGB', (ims[0].width, sum(i.height for i in ims))); y = 0
    for i in ims: r.paste(i, (0, y)); y += i.height
    return r
