"""Shared living-room and bedroom furniture helpers built on kit.py.

Extends kit.Piece without modifying kit.py:
- emissiveFactor for warm glowing lamp shades
- baseColorFactor for materials whose colour must survive vertex-colour-free views (e.g. DuvetView)
- neutral 128x128 directional wood grain diffuse tile so pale pine, golden oak and dark walnut
  all keep crisp wood grain in direct sun
- organic cushion, pillow, piping, rolled-arm, turned-leg, panel and closed-shade builders
"""
import json
import struct
import zlib
from math import cos, sin, exp, tau, sqrt, pi, copysign
from pathlib import Path

from paint import extras as swatch_word
from kit import Piece, ROOT, cross, tile as kit_tile, unit

BRASS = 'dfb065'
BRASS_DARK = 'b4833e'
BRASS_HI = 'f1cb84'
OAK = 'a96c43'
OAK_LIGHT = 'bf8154'
OAK_DARK = '76472c'
WALNUT = '6b412c'
WALNUT_LIGHT = '855339'
WALNUT_DARK = '45271a'
PINE = 'd6a870'
PINE_LIGHT = 'e4bc88'
PINE_DARK = 'a67948'
WHITE = 'f4efe4'
CREAM = 'ebe2cf'
LINEN = 'e3d8c2'
INK = '2c363c'


def grain_tile():
    """128x128 seamless neutral directional wood grain diffuse tile (256 texels/m).

    Mean brightness ~0.88 so any wood colour in vertex paint (pine, oak, walnut) keeps
    visible wood grain in direct sun without capping pale woods.
    """
    def chunk(name, data):
        return struct.pack('>I', len(data)) + name + data + struct.pack('>I', zlib.crc32(name + data))

    def pixel(x, y):
        u, v = tau * x / 128, tau * y / 128
        grain = 30 * v + 1.9 * sin(u + 2.0 * sin(v)) + 0.7 * cos(3 * u + 7 * v)
        d = int(14 * cos(grain) + 9 * sin(8 * v + sin(u)) + 5 * sin(51 * v))
        r = max(160, min(252, 228 + d))
        g = max(155, min(248, 223 + d))
        b = max(148, min(242, 215 + d))
        return bytes((r, g, b))

    raw = b''.join(b'\0' + b''.join(pixel(x, y) for x in range(128)) for y in range(128))
    return (b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', 128, 128, 8, 2, 0, 0, 0))
            + chunk(b'IDAT', zlib.compress(raw, 9)) + chunk(b'IEND', b''))


def _hex_linear(hex_col):
    if isinstance(hex_col, tuple): return hex_col  # (Linear already: Piece.settle.)
    return tuple((v / 255.0) ** 2.2 for v in bytes.fromhex(hex_col))


def _sub(a, b):
    return (a[0] - b[0], a[1] - b[1], a[2] - b[2])


def _safe_unit(v, fallback=(0.0, 1.0, 0.0)):
    n = sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2])
    return (v[0] / n, v[1] / n, v[2] / n) if n > 1e-9 else fallback


class FurnPiece(Piece):
    """Subclass of kit.Piece adding emissive, baseColorFactor and neutral wood grain."""

    def __init__(self, name, sideways=False):
        super().__init__(name, sideways)
        self._mat_extra = {}
        self.markers = {}  # Empty nodes, such as where somebody sits: name to place.

    def material(self, name, roughness, metal=0, opacity=1, relief=None,
                 emissive=None, base_color=None, diffuse=None):
        self.materials[name] = (roughness, metal, opacity, relief)
        self._mat_extra[name] = dict(
            emissive=emissive,
            base_color=base_color,
            diffuse=diffuse,
        )
        return name

    def grid(self, mat, color, rows, reverse=False):
        vertices, indices = self.group.setdefault(mat, ([], []))
        rgb = _hex_linear(color)
        extra = self._mat_extra.get(mat, {})
        if extra.get('diffuse') == 'heartwood':
            rgb = tuple(min(1.0, (v / 163.0) ** 2.2) for v in [bytes.fromhex(color)[0]] * 3)
        elif extra.get('base_color'):
            bc = _hex_linear(extra['base_color'])
            rgb = tuple(min(1.0, c / max(b, 1e-4)) for c, b in zip(rgb, bc))
        start = len(vertices)
        for j, row in enumerate(rows):
            width = len(row)
            for i, (p, n, uv, shade) in enumerate(row):
                vertices.append((p, _safe_unit(n), uv, tuple(min(1.0, max(0.0, c * shade)) for c in rgb)))
                if i and j:
                    d = start + j * width + i
                    a, b, c = d - width - 1, d - width, d - 1
                    indices.extend((a, c, b, b, c, d) if reverse else (a, b, c, b, d, c))

    def base_of(self, m):
        base = self._mat_extra[m].get('base_color')
        return _hex_linear(base) if base else (1, 1, 1)

    def set_base(self, m, rgb):
        self._mat_extra[m]['base_color'] = rgb

    def box_rot_y(self, m, color, x, y, z, w, h, d, r=0, yaw=0, shade_scale=1.0):
        """Bevelled box rotated around local Y (useful for angled books, trays, splayed parts)."""
        half = [w / 2, h / 2, d / 2]
        r = min(r, min(half) * 0.98)
        cy, sy = cos(yaw), sin(yaw)

        def rot(p):
            return (p[0] * cy + p[2] * sy, p[1], -p[0] * sy + p[2] * cy)

        for axis in range(3):
            u, v = (axis + 1) % 3, (axis + 2) % 3
            def cuts(k):
                t = half[k]
                return [-t, -t + r, t - r, t] if r else [-t, t]
            for sign in (-1, 1):
                def pt(a, b):
                    p = [0.0, 0.0, 0.0]
                    p[axis], p[u], p[v] = sign * half[axis], a, b
                    n = [0.0, 0.0, 0.0]
                    n[axis] = float(sign)
                    if r:
                        q = [max(-t + r, min(t - r, c)) for c, t in zip(p, half)]
                        n = list(_safe_unit([c - e for c, e in zip(p, q)]))
                        p = [e + r * f for e, f in zip(q, n)]
                    uv = (a, b) if half[u] >= half[v] else (b, a)
                    shade = (0.86 + 0.14 * (p[1] / max(h, 1e-4) + 0.5)) * shade_scale
                    rp = rot(p)
                    return ((x + rp[0], y + rp[1], z + rp[2]), rot(n), (uv[0] * 2, uv[1] * 2), shade)
                self.grid(m, color, [[pt(a, b) for a in cuts(u)] for b in cuts(v)], sign < 0)

    def turned(self, m, color, x, y0, z, profile, count=24, shade_lo=0.78, shade_hi=1.0,
               close_bottom=True, close_top=True, splay=(0.0, 0.0)):
        """Smooth-normal vertical lathe around Y. Profile is list of (radius, y_rel) bottom->top."""
        pts = list(profile)
        h_span = max(1e-4, max(p[1] for p in pts) - min(p[1] for p in pts))
        y_min = min(p[1] for p in pts)
        sx, sz = splay

        def pos_at(r, h, t):
            frac = (h - y_min) / h_span
            cx = x + sx * (1.0 - frac)
            cz = z + sz * (1.0 - frac)
            return (cx + r * cos(t), y0 + h, cz - r * sin(t))

        # Smooth averaged radial normals along the curved profile.
        seg_n = []
        for (r0, h0), (r1, h1) in zip(pts, pts[1:]):
            dr, dh = r1 - r0, h1 - h0
            seg_n.append(_safe_unit((dh, -dr, 0.0), (1.0, 0.0, 0.0)))
        vert_n = []
        for k in range(len(pts)):
            if k == 0:
                vert_n.append(seg_n[0])
            elif k == len(pts) - 1:
                vert_n.append(seg_n[-1])
            else:
                a, b = seg_n[k - 1], seg_n[k]
                # Keep crisp corners when segment angle > 55 deg, blend otherwise.
                if a[0] * b[0] + a[1] * b[1] > 0.55:
                    vert_n.append(_safe_unit((a[0] + b[0], a[1] + b[1], 0.0), b))
                else:
                    vert_n.append(None)  # signal hard corner

        # Build continuous smooth runs split only at hard corners.
        run_start = 0
        def emit_run(i0, i1):
            rows = []
            for k in range(i0, i1 + 1):
                r, h = pts[k]
                if k == i0:
                    nr, nh = seg_n[i0][0], seg_n[i0][1]
                elif k == i1:
                    nr, nh = seg_n[i1 - 1][0], seg_n[i1 - 1][1]
                else:
                    nr, nh = vert_n[k][0], vert_n[k][1]
                frac = (h - y_min) / h_span
                sh = shade_lo + (shade_hi - shade_lo) * (0.25 + 0.75 * frac)
                row = []
                for i in range(count + 1):
                    t = i * tau / count
                    p = pos_at(r, h, t)
                    n = _safe_unit((nr * cos(t), nh, -nr * sin(t)))
                    row.append((p, n, (i / count, h * 2.0), sh))
                rows.append(row)
            self.grid(m, color, rows)

        for k in range(1, len(pts) - 1):
            if vert_n[k] is None:
                emit_run(run_start, k)
                run_start = k
        emit_run(run_start, len(pts) - 1)

        if close_bottom and pts[0][0] > 1e-5:
            r, h = pts[0]
            c_pt = pos_at(0.0, h, 0.0)
            row0 = [(c_pt, (0.0, -1.0, 0.0), (0.5, 0.5), shade_lo) for _ in range(count + 1)]
            row1 = [(pos_at(r, h, i * tau / count), (0.0, -1.0, 0.0), (i / count, 0.0), shade_lo)
                    for i in range(count + 1)]
            self.grid(m, color, [row0, row1])
        if close_top and pts[-1][0] > 1e-5:
            r, h = pts[-1]
            c_pt = pos_at(0.0, h, 0.0)
            row0 = [(pos_at(r, h, i * tau / count), (0.0, 1.0, 0.0), (i / count, 1.0), shade_hi)
                    for i in range(count + 1)]
            row1 = [(c_pt, (0.0, 1.0, 0.0), (0.5, 0.5), shade_hi) for _ in range(count + 1)]
            self.grid(m, color, [row0, row1])

    def taper_leg(self, wood_mat, wood_col, x, y0, y1, z, r_bot, r_top,
                  brass_mat=None, brass_col=BRASS, ferrule_h=0.036,
                  splay=(0.0, 0.0), count=14):
        """Turned tapered furniture leg with optional brass ferrule foot cap."""
        h = y1 - y0
        if brass_mat and ferrule_h > 0.005:
            fh = min(ferrule_h, h * 0.45)
            r_mid = r_bot + (r_top - r_bot) * (fh / h)
            sx, sz = splay
            fx, fz = sx * (1.0 - fh / h), sz * (1.0 - fh / h)
            self.turned(brass_mat, brass_col, x + fx, y0, z + fz, [
                (r_bot * 0.85, 0.0),
                (r_bot, 0.005),
                (r_mid * 1.03, fh - 0.004),
                (r_mid * 1.06, fh),
            ], count=count, shade_lo=0.76, splay=(sx - fx, sz - fz))
            self.turned(wood_mat, wood_col, x, y0 + fh, z, [
                (r_mid, 0.0),
                (r_mid + (r_top - r_mid) * 0.55, (h - fh) * 0.55),
                (r_top * 0.96, (h - fh) * 0.88),
                (r_top * 1.05, (h - fh) * 0.94),
                (r_top, h - fh),
            ], count=count, shade_lo=0.80, splay=(fx, fz))
        else:
            self.turned(wood_mat, wood_col, x, y0, z, [
                (r_bot * 0.82, 0.0),
                (r_bot, 0.006),
                (r_bot + (r_top - r_bot) * 0.5, h * 0.5),
                (r_top * 0.97, h * 0.88),
                (r_top * 1.04, h * 0.94),
                (r_top, h),
            ], count=count, shade_lo=0.78, splay=splay)

    def cushion(self, m, color, x, y, z, w, h, d,
                nu=18, nv=14, nw=6,
                dent=0.015, crown=0.014, crease=0.0035,
                tilt=0.0, seed=0.0, seam_shade=0.80, pinch=0.0,
                tufts=()):
        """Closed plush cushion with sit-dent, corner fullness, creases and smooth normals.

        Built as a closed superellipsoid-like pillow mesh (top, bottom, and boxed sides all
        parameterized smoothly) so light wraps softly over linen relief and every vertical
        column has both upward and downward outward faces.
        """
        hw, hh, hd = w / 2.0, h / 2.0, d / 2.0
        ct, st = cos(tilt), sin(tilt)

        def rot_x(px, py, pz):
            return (px, py * ct - pz * st, py * st + pz * ct)

        def eval_pt(u, v, s):
            """Map u in [-1,1], v in [-1,1], s in [-1,1] (surface height param) to (pos, shade)."""
            # Rounded rectangular footprint with subtle organic side swell.
            au, av = abs(u), abs(v)
            # Corner rounding radius factor
            cu = max(0.0, (au - 0.78) / 0.22)
            cv = max(0.0, (av - 0.78) / 0.22)
            corner = sqrt(cu * cu + cv * cv)
            round_pull = 1.0 - 0.055 * max(0.0, corner - 1.0 + 0.35) ** 2 if corner > 0.65 else 1.0
            # Side boxing swell
            side_swell = (1.0 - s * s) * 0.022
            px = u * hw * (round_pull + side_swell * (1.0 - 0.4 * av * av))
            pz = v * hd * (round_pull + side_swell * (1.0 - 0.4 * au * au))

            # Vertical profile: superellipse edge transition
            edge_u = 1.0 - (au ** 6)
            edge_v = 1.0 - (av ** 6)
            dome = max(0.0, edge_u * edge_v)
            if pinch > 0.0:
                # Throw / sleeping pillow: sharper tapered rim toward the stitched seam
                thick = max(0.08, (1.0 - 0.82 * (au ** 2.4)) * (1.0 - 0.82 * (av ** 2.4)))
                py = s * hh * (0.16 + 0.84 * (thick ** 0.55))
            else:
                # Boxed upholstery cushion with rounded top/bottom welt edges
                py = s * hh * (0.58 + 0.42 * (dome ** 0.38))

            # Upper-surface fullness, ergonomic sit-dent, subtle folds and optional button tufts
            top_w = max(0.0, s)
            if top_w > 0.0:
                loft = crown * sin(pi * (0.5 + 0.5 * u)) * sin(pi * (0.5 + 0.5 * v))
                # Sit-dent slightly forward of centre (v ~ +0.08)
                du, dv = u / 0.58, (v - 0.06) / 0.58
                dip = dent * exp(-(du * du + dv * dv) * 1.45)
                # Subtle organic linen creases radiating softly across the seat
                fold = crease * (
                    sin(6.5 * u + 3.2 * v + seed * 2.1) * cos(4.1 * v - 1.7 * u + seed)
                    + 0.45 * sin(13.0 * u - 9.0 * v + seed * 3.7)
                ) * (0.35 + 0.65 * dome)
                tuft_dip = 0.0
                for tu, tv, td in tufts:
                    dd = ((u - tu) / 0.14) ** 2 + ((v - tv) / 0.18) ** 2
                    tuft_dip += td * exp(-dd * 2.2)
                py += top_w * (loft - dip + fold - tuft_dip)

            # Soft ambient shading: darker near bottom, welt seams, sit-dent and tufts
            seam_prox = max(au, av) ** 4
            sh = 0.80 + 0.20 * (0.5 + 0.5 * s)
            sh *= 1.0 - (1.0 - seam_shade) * 0.55 * seam_prox
            if top_w > 0.0:
                du, dv = u / 0.58, (v - 0.06) / 0.58
                sh -= 0.085 * top_w * exp(-(du * du + dv * dv) * 1.6) * (dent / 0.015 if dent else 0.0)
                for tu, tv, td in tufts:
                    dd = ((u - tu) / 0.13) ** 2 + ((v - tv) / 0.16) ** 2
                    sh -= 0.24 * top_w * exp(-dd * 2.4)
            rx, ry, rz = rot_x(px, py, pz)
            return (x + rx, y + ry, z + rz), max(0.55, min(1.0, sh))

        # Parameterize the closed cushion as a single latitude/longitude-like ring stack
        # from bottom centre -> bottom edge -> side boxing -> top edge -> top centre.
        # Actually, two clean cap grids (top & bottom) + a 4-sided boxing belt with matched
        # boundary rings gives crisp UVs, zero pole pinching, and exact closed seams!
        us = [-1.0 + 2.0 * i / nu for i in range(nu + 1)]
        vs = [-1.0 + 2.0 * j / nv for j in range(nv + 1)]

        # 1. Top cap (s = +1 at interior, tapering to s = +0.62 at boundary)
        def cap_s(u, v, sign):
            r = max(abs(u), abs(v))
            t = max(0.0, (r - 0.82) / 0.18)
            return sign * (1.0 - 0.36 * t * t)

        def emit_cap(sign):
            rows = []
            for j, v in enumerate(vs):
                row = []
                for i, u in enumerate(us):
                    s = cap_s(u, v, sign)
                    p, sh = eval_pt(u, v, s)
                    du = 0.015
                    p_u1, _ = eval_pt(min(1.0, u + du), v, cap_s(min(1.0, u + du), v, sign))
                    p_u0, _ = eval_pt(max(-1.0, u - du), v, cap_s(max(-1.0, u - du), v, sign))
                    p_v1, _ = eval_pt(u, min(1.0, v + du), cap_s(u, min(1.0, v + du), sign))
                    p_v0, _ = eval_pt(u, max(-1.0, v - du), cap_s(u, max(-1.0, v - du), sign))
                    tu = _sub(p_u1, p_u0)
                    tv = _sub(p_v1, p_v0)
                    n = _safe_unit(cross(tv, tu) if sign > 0 else cross(tu, tv), (0.0, sign, 0.0))
                    row.append((p, n, (u * w, v * d), sh))
                rows.append(row)
            self.grid(m, color, rows, reverse=(sign > 0))

        emit_cap(1.0)
        emit_cap(-1.0)

        # 2. Side boxing ring connecting bottom cap edge (s = -0.64) to top cap edge (s = +0.64)
        # Perimeter path counter-clockwise in (u, v) so outward normals face away from centre.
        perim = []
        for i in range(nu):
            perim.append((us[i], 1.0))
        for j in range(nv, 0, -1):
            perim.append((1.0, vs[j]))
        for i in range(nu, 0, -1):
            perim.append((us[i], -1.0))
        for j in range(nv):
            perim.append((-1.0, vs[j]))
        perim.append(perim[0])

        ss = [-0.64 + 1.28 * k / nw for k in range(nw + 1)]
        belt_rows = []
        for k, s in enumerate(ss):
            row = []
            for idx, (u, v) in enumerate(perim):
                p, sh = eval_pt(u, v, s)
                # Neighbours along perimeter and vertical s for smooth outward normal
                u_p, v_p = perim[(idx - 1) % (len(perim) - 1)]
                u_n, v_n = perim[(idx + 1) % (len(perim) - 1)]
                p_prev, _ = eval_pt(u_p, v_p, s)
                p_next, _ = eval_pt(u_n, v_n, s)
                s_lo = max(-0.98, s - 0.08)
                s_hi = min(0.98, s + 0.08)
                p_lo, _ = eval_pt(u, v, s_lo)
                p_hi, _ = eval_pt(u, v, s_hi)
                t_along = _sub(p_next, p_prev)
                t_up = _sub(p_hi, p_lo)
                n = _safe_unit(cross(t_along, t_up), (u, 0.0, v))
                row.append((p, n, (idx / max(1, len(perim) - 1) * (w + d) * 2.0, s * h), sh * 0.94))
            belt_rows.append(row)
        self.grid(m, color, belt_rows, reverse=False)

    def welt_loop(self, m, color, x, y, z, w, y_off, d, r_corner=0.04, r_tube=0.007,
                  tilt=0.0, segs=3, count=6):
        """Continuous corded welt piping around a rounded rectangle at local height y_off."""
        hw, hd = w / 2.0, d / 2.0
        rc = min(r_corner, hw * 0.45, hd * 0.45)
        ct, st = cos(tilt), sin(tilt)
        corners = [
            (hw - rc, hd - rc, 0.0),
            (-(hw - rc), hd - rc, pi * 0.5),
            (-(hw - rc), -(hd - rc), pi),
            (hw - rc, -(hd - rc), pi * 1.5),
        ]
        path = []
        for cx, cz, a0 in corners:
            for k in range(segs + 1):
                a = a0 + (pi * 0.5) * k / segs
                px = cx + rc * cos(a)
                pz = cz + rc * sin(a)
                py = y_off
                rx, ry, rz = px, py * ct - pz * st, py * st + pz * ct
                path.append((x + rx, y + ry, z + rz))
        path.append(path[0])
        self.tube(m, color, path, r=r_tube, count=count)

    def rolled_arm(self, m, color, x_inner, y_base, z_back, z_front, width, height,
                   roll_r, side=1, nu=14, nv=10):
        """Closed sculpted rolled sofa/armchair arm running along Z from z_back to z_front.

        side = +1 for right (+X) arm, -1 for left (-X) arm.
        The cross-section rises cleanly on the outside, curls smoothly over the roll,
        and tucks back down to the seat deck on the inside.
        """
        # Cross-section loop in (lx, ly) where lx=0 is inner deck edge and lx=width is outer face.
        w, h, rr = width, height, min(roll_r, width * 0.62, height * 0.48)
        cx = w - rr * 0.88
        cy = h - rr
        loop = [
            (0.0, 0.0),
            (w * 0.96, 0.0),
            (w, h * 0.32),
            (w * 1.02, cy - rr * 0.15),
        ]
        # Over the top roll from outer (angle 0) through top (pi/2) to inner tuck (pi*1.12)
        for k in range(nu + 1):
            a = k * (pi * 1.12) / nu
            loop.append((cx + rr * cos(a), cy + rr * sin(a)))
        loop.append((0.0, h * 0.42))
        loop.append((0.0, 0.0))

        z_len = z_front - z_back
        zs = [z_back + z_len * j / nv for j in range(nv + 1)]

        def pt(lx, ly, zz):
            # Gentle taper at very front & back for soft upholstered ends
            u = (zz - z_back) / max(1e-4, z_len)
            end_soft = 1.0 - 0.04 * ((2.0 * u - 1.0) ** 6)
            wx = x_inner + side * lx * end_soft
            wy = y_base + ly * (0.97 + 0.03 * end_soft)
            return (wx, wy, zz)

        rows = []
        for zz in zs:
            row = []
            for idx, (lx, ly) in enumerate(loop):
                p = pt(lx, ly, zz)
                lx0, ly0 = loop[(idx - 1) % (len(loop) - 1)]
                lx1, ly1 = loop[(idx + 1) % (len(loop) - 1)]
                tx = side * (lx1 - lx0)
                ty = ly1 - ly0
                # Outward normal in XY plane (d_loop x +Z for right arm, +Z x d_loop for left arm)
                n = _safe_unit((ty, -tx, 0.0) if side > 0 else (-ty, tx, 0.0))
                sh = 0.78 + 0.22 * (ly / max(h, 1e-4))
                row.append((p, n, (zz * 2.0, idx / len(loop)), sh))
            rows.append(row)
        self.grid(m, color, rows, reverse=(side < 0))

        # Closed front and back end caps (fan from cross-section centroid)
        mx = sum(a for a, _ in loop[:-1]) / (len(loop) - 1)
        my = sum(b for _, b in loop[:-1]) / (len(loop) - 1)
        for zz, nz, rev in [(z_front, 1.0, side < 0), (z_back, -1.0, side > 0)]:
            mid = pt(mx, my, zz + nz * 0.014)
            ring = []
            c_row = []
            for idx, (lx, ly) in enumerate(loop):
                p = pt(lx, ly, zz)
                n = _safe_unit((side * (lx - mx) * 0.35, (ly - my) * 0.35, nz))
                sh = 0.78 + 0.20 * (ly / max(h, 1e-4))
                ring.append((p, n, (lx * 2.0, ly * 2.0), sh))
                c_row.append((mid, (0.0, 0.0, nz), (mx * 2.0, my * 2.0), 0.92))
            self.grid(m, color, [ring, c_row], reverse=rev)

    def cup_pull(self, m, color, x, y, z, w=0.064, h=0.024, d=0.018):
        """Traditional brass cup drawer pull with backplate and rivets."""
        self.box(m, BRASS_DARK, x, y, z + 0.002, w, h, 0.004, 0.002)
        self.box(m, color, x, y + h * 0.14, z + d * 0.45, w * 0.74, h * 0.56, d * 0.82, 0.006)
        for s in (-1, 1):
            self.disc(m, BRASS_HI, x + s * w * 0.41, y, z + 0.004, 0.0035, 0.003, 8)

    def knob_pull(self, m, color, x, y, z, r=0.014):
        """Turned brass drawer knob with circular backplate."""
        self.disc(m, BRASS_DARK, x, y, z, r * 1.15, 0.004, 14)
        self.turn(m, color, x, y, z + 0.003, [
            (r * 0.42, 0.0), (r * 0.40, 0.009), (r * 0.95, 0.015),
            (r, 0.020), (r * 0.72, 0.025), (0.0, 0.026),
        ], count=14)

    def bolster_x(self, m, color, x, y, z, length, radius, count=16):
        """Horizontal cylindrical bolster pillow aligned along X with pleated rounded ends."""
        hl = length / 2.0
        profile = [
            (0.0, -hl), (radius * 0.78, -hl + 0.008), (radius * 0.98, -hl + 0.032),
            (radius, 0.0), (radius * 0.98, hl - 0.032), (radius * 0.78, hl - 0.008), (0.0, hl),
        ]
        for (a, b), (c, d) in zip(profile, profile[1:]):
            def ring(rad, along):
                row = []
                for i in range(count + 1):
                    t = i * tau / count
                    p = (x + along, y + rad * sin(t), z + rad * cos(t))
                    n = _safe_unit((a - c, (d - b) * sin(t), (d - b) * cos(t)))
                    sh = 0.80 + 0.20 * (0.5 + 0.5 * sin(t))
                    row.append((p, n, (i / count, along * 2.0), sh))
                return row
            self.grid(m, color, [ring(a, b), ring(c, d)], reverse=True)

    def book(self, mat_cover, mat_page, col_cover, x, y_bot, z, w, h, d, yaw=0.0, page_col=CREAM):
        """Hardback book lying flat: overhanging boards, spine, recessed page block."""
        cy, sy = cos(yaw), sin(yaw)
        # Page block slightly inset on 3 edges
        self.box_rot_y(mat_page, page_col, x + 0.003 * cy, y_bot + h / 2.0, z - 0.003 * sy,
                       w - 0.010, h - 0.007, d - 0.012, 0.001, yaw)
        # Bottom & top cover boards
        for dy in (0.0022, h - 0.0022):
            self.box_rot_y(mat_cover, col_cover, x, y_bot + dy, z, w, 0.0044, d, 0.0015, yaw)
        # Spine along -X edge of book
        sx = x - (w / 2.0 - 0.003) * cy
        sz = z + (w / 2.0 - 0.003) * sy
        self.box_rot_y(mat_cover, col_cover, sx, y_bot + h / 2.0, sz, 0.008, h, d, 0.003, yaw, shade_scale=0.90)

    def shade_drum(self, m, color, x, y0, z, r_bot, r_top, h, wall=0.007, count=36, pleats=0):
        """Closed-wall tapered drum or pleated lampshade with rolled top & bottom trim."""
        pts = [
            (r_bot - wall, 0.004),
            (r_bot - wall * 0.5, 0.0),
            (r_bot + 0.002, 0.003),
            (r_bot, 0.012),
            (r_top, h - 0.012),
            (r_top + 0.002, h - 0.003),
            (r_top - wall * 0.5, h),
            (r_top - wall, h - 0.004),
            (r_bot - wall, 0.004),
        ]
        if not pleats:
            self.turned(m, color, x, y0, z, pts, count=count, shade_lo=0.86, shade_hi=1.0,
                        close_bottom=False, close_top=False)
            return
        # Pleated drum: build explicit closed ring rows so pleats catch warm light
        rows = []
        n_ang = max(count, pleats * 2)
        for idx, (r_base, yy) in enumerate(pts):
            outer = 2 <= idx <= 5
            row = []
            for i in range(n_ang + 1):
                t = i * tau / n_ang
                pleat = 0.0045 * cos(pleats * t) if outer else 0.0
                r = r_base + pleat
                p = (x + r * cos(t), y0 + yy, z - r * sin(t))
                # Approximate normal
                r0, y0p = pts[(idx - 1) % (len(pts) - 1)]
                r1, y1p = pts[(idx + 1) % (len(pts) - 1)]
                nr, ny = y1p - y0p, -(r1 - r0)
                ang_off = -0.35 * sin(pleats * t) if outer else 0.0
                n = _safe_unit((nr * cos(t) - ang_off * sin(t), ny, -nr * sin(t) - ang_off * cos(t)))
                sh = (0.86 + 0.14 * (yy / max(h, 1e-4))) * (1.0 - 0.06 * (1.0 - cos(pleats * t)) if outer else 0.94)
                row.append((p, n, (i / n_ang * 2.0, yy * 2.0), sh))
            rows.append(row)
        self.grid(m, color, rows)

    def stretch_height(self, factor):
        """Stretch about the foot, applying the inverse scale to the normals."""
        for group in self.groups.values():
            for vertices, _ in group.values():
                for i, ((x, y, z), (a, b, c), uv, color) in enumerate(vertices):
                    vertices[i] = ((x, y * factor, z), _safe_unit((a, b / factor, c)), uv, color)

    def save(self, path, extras, model_class='furniture', max_tris=None, lead=None):
        self.settle(lead)
        data = bytearray()
        g = dict(asset=dict(version='2.0', generator='Hearth fittings'), scene=0,
                 scenes=[dict(nodes=[])], nodes=[], meshes=[], materials=[], accessors=[], bufferViews=[])

        def view(raw):
            start = len(data)
            data.extend(raw)
            data.extend(bytes(-len(data) % 4))
            g['bufferViews'].append(dict(buffer=0, byteOffset=start, byteLength=len(raw)))
            return len(g['bufferViews']) - 1

        def accessor(values, size):
            fmt = 'H' if size == 1 else 'f'
            raw = struct.pack('<' + str(len(values) * size) + fmt, *(c for row in values for c in row))
            desc = dict(bufferView=view(raw), componentType=5123 if size == 1 else 5126,
                        count=len(values), type='SCALAR' if size == 1 else 'VEC' + str(size))
            if size == 3:
                desc.update(min=list(map(min, zip(*values))), max=list(map(max, zip(*values))))
            g['accessors'].append(desc)
            return len(g['accessors']) - 1

        textures = {}
        def get_tex(key, png_bytes):
            if key not in textures:
                textures[key] = len(textures)
                g.setdefault('images', []).append(dict(bufferView=view(png_bytes), mimeType='image/png', name=key))
                g.setdefault('textures', []).append(dict(source=textures[key]))
            return textures[key]

        for name, (rough, metal, alpha, kind) in self.materials.items():
            extra = self._mat_extra.get(name, {})
            bc = list(_hex_linear(extra['base_color'])) + [alpha] if extra.get('base_color') else [1.0, 1.0, 1.0, alpha]
            mat = dict(name=name, pbrMetallicRoughness=dict(
                baseColorFactor=bc, metallicFactor=metal, roughnessFactor=rough), **swatch_word(name, self.parts, model_class))
            if alpha < 1:
                mat.update(alphaMode='BLEND', doubleSided=True)
            if extra.get('emissive'):
                mat['emissiveFactor'] = list(extra['emissive'])
            if kind:
                mat['normalTexture'] = dict(index=get_tex(kind, kit_tile(kind)))
            diff = extra.get('diffuse')
            if diff == 'grain':
                mat['pbrMetallicRoughness']['baseColorTexture'] = dict(index=get_tex('grain', grain_tile()))
            elif diff in ('heartwood', 'quilt'):
                mat['pbrMetallicRoughness']['baseColorTexture'] = dict(index=get_tex(diff, kit_tile(diff)))
            g['materials'].append(mat)

        def orient(p):
            return (p[2], p[1], -p[0]) if self.sideways else p

        total = 0
        for name, group in self.groups.items():
            pivot = self.pivots[name]
            primitives = []
            for material, (vertices, indices) in group.items():
                pos, norm, uv, color = zip(*vertices)
                xyz = [orient(tuple(a - b for a, b in zip(p, pivot))) for p in pos]
                attributes = dict(
                    POSITION=accessor(xyz, 3),
                    NORMAL=accessor(list(map(orient, norm)), 3),
                    TEXCOORD_0=accessor(uv, 2),
                    COLOR_0=accessor(color, 3),
                )
                primitives.append(dict(
                    attributes=attributes,
                    indices=accessor([(i,) for i in indices], 1),
                    material=list(self.materials).index(material),
                ))
                total += len(indices) // 3
            g['scenes'][0]['nodes'].append(len(g['nodes']))
            g['nodes'].append(dict(name=name, mesh=len(g['meshes']), translation=pivot,
                                   extras=extras if name == self.name else {}))
            g['meshes'].append(dict(primitives=primitives))

        for name, place in self.markers.items():
            g['scenes'][0]['nodes'].append(len(g['nodes']))
            g['nodes'].append(dict(name=name, translation=place))

        from standard import LIMITS
        minimum, maximum, cap, _ = LIMITS[model_class]
        if max_tris is not None:
            maximum = min(maximum, max_tris)
        if not minimum <= total <= maximum or len(self.materials) > cap:
            raise ValueError((path, total, len(self.materials), (minimum, maximum, cap)))
        g['buffers'] = [dict(byteLength=len(data))]
        meta = json.dumps(g, separators=(',', ':')).encode()
        meta += b' ' * (-len(meta) % 4)
        (ROOT / path).write_bytes(
            struct.pack('<4s4I', b'glTF', 2, 28 + len(meta) + len(data), len(meta), 0x4e4f534a)
            + meta + struct.pack('<I4s', len(data), b'BIN\0') + data
        )
        print(f'{path}: {total} tris, {len(self.materials)} mats, {len(textures)} tiles')
        return total


def write_contract(path, source, model_class, stem, contacts, front='+Z', moving=()):
    """Write the .model.json sidecar beside the GLB. moving: the nodes that turn on a hinge."""
    doc = {
        'class': model_class,
        'source': source,
        'contacts': contacts,
        'far': 'HomeCopies',
        'stem': stem,
    }
    doc['front'] = front
    if moving:
        doc['moving_parts'] = list(moving)
    sidecar = (ROOT / path).with_suffix('.model.json')
    sidecar.write_text(json.dumps(doc, indent=2) + '\n')
