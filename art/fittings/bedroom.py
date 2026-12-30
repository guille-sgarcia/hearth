"""Bedroom Group 1 fittings: single-bed, nightstand, bedside-lamp.

Run from repo root: python3 -B art/fittings/bedroom.py
"""
from math import cos, sin, exp, tau, pi
from furn import (
    FurnPiece, write_contract, cross, unit,
    BRASS, BRASS_DARK, BRASS_HI, OAK, OAK_LIGHT, OAK_DARK,
    WHITE, CREAM, LINEN, INK,
)


def single_bed():
    """Single bed (1.13 x 1.99 m, +Z front, headboard at -Z, mattress top ~0.58 m, duvet ~0.635 m)."""
    p = FurnPiece('single_bed')
    b, c = p.box, p.disc

    oak = p.material('oak_deep', 0.50, relief='oak', diffuse='grain', base_color=OAK_LIGHT)
    linen = p.material('linen', 0.90, relief='linen')
    # Put sage mid-tone in baseColorFactor so DuvetView (which drops vertex colours)
    # and HomeCopies both keep the duvet rich sage green.
    sage = p.material('sage', 0.86, relief='linen', base_color='678976')
    brass = p.material('brass', 0.29, 0.68, base_color=BRASS_HI)

    # --- Frame posts with brass ferrules, collars and turned finials ---
    px = 0.514
    for s in (-1, 1):
        for z, h in ((-0.949, 1.055), (0.949, 0.555)):
            # Brass foot ferrule resting on y = 0
            p.turned(brass, BRASS, s * px, 0.0, z, [
                (0.028, 0.0), (0.032, 0.008), (0.035, 0.044), (0.037, 0.048),
            ], count=14, shade_lo=0.76)
            # Tapered lower leg into chamfered square post
            p.turned(oak, OAK_DARK, s * px, 0.046, z, [
                (0.034, 0.0), (0.039, 0.14), (0.041, 0.19),
            ], count=14, shade_lo=0.80)
            b(oak, OAK, s * px, 0.22 + (h - 0.22) / 2.0, z, 0.076, h - 0.22, 0.076, 0.011)
            # Upper brass collar band + turned oak finial
            c(brass, BRASS, s * px, h - 0.024, z, 0.041, 0.014, 16, True)
            p.turned(oak, OAK_LIGHT, s * px, h, z, [
                (0.040, 0.0), (0.042, 0.010), (0.026, 0.020),
                (0.034, 0.036), (0.024, 0.050), (0.006, 0.057),
            ], count=16, shade_lo=0.86)
            # Brass corner bolt cap on outside of rail joint
            c(brass, BRASS_HI, s * px, 0.33, z + (0.037 if z > 0 else -0.041), 0.008, 0.004, 10)

    # --- Side rails, moulded lip, and solid under-mattress slat deck ---
    for s in (-1, 1):
        b(oak, OAK_DARK, s * 0.506, 0.315, 0.0, 0.054, 0.155, 1.845, 0.008)
        b(oak, OAK_LIGHT, s * 0.514, 0.388, 0.0, 0.062, 0.032, 1.845, 0.006)
        # Inner mattress ledger cleat
        b(oak, OAK_DARK, s * 0.466, 0.340, 0.0, 0.030, 0.045, 1.820, 0.004)
    # Solid closed under-mattress base board (matches mattress Z span [-0.89..+0.89])
    b(oak, OAK_DARK, 0.0, 0.348, 0.0, 0.990, 0.032, 1.776, 0.004)

    # --- Headboard (-Z): recessed Shaker panels + stepped cornice cap ---
    b(oak, OAK_DARK, 0.0, 0.675, -0.938, 0.995, 0.690, 0.034, 0.006)
    # Lower and upper cross-rails
    b(oak, OAK, 0.0, 0.320, -0.938, 0.995, 0.155, 0.056, 0.008)
    b(oak, OAK_LIGHT, 0.0, 0.410, -0.938, 1.005, 0.038, 0.064, 0.008)
    # Recessed inner stiles and 4 bevelled raised panels catching window light
    for i in range(4):
        cx = (i - 1.5) * 0.236
        b(oak, OAK, cx, 0.710, -0.916, 0.204, 0.500, 0.024, 0.008)
        b(oak, OAK_LIGHT, cx, 0.710, -0.903, 0.164, 0.448, 0.012, 0.005)
    # Stepped cornice cap & shadow cove at top of headboard (extends to -0.892 inside)
    b(oak, OAK_DARK, 0.0, 0.985, -0.928, 0.990, 0.024, 0.038, 0.004)
    b(oak, OAK_LIGHT, 0.0, 1.028, -0.934, 1.026, 0.062, 0.088, 0.014)

    # --- Footboard (+Z): mortised cleanly at +0.948 with a 3 cm sheet-tuck reveal behind mattress ---
    b(oak, OAK_DARK, 0.0, 0.385, 0.948, 0.995, 0.250, 0.026, 0.006)
    b(oak, OAK, 0.0, 0.295, 0.948, 0.995, 0.100, 0.040, 0.008)
    for i in range(4):
        cx = (i - 1.5) * 0.236
        b(oak, OAK, cx, 0.415, 0.936, 0.204, 0.175, 0.016, 0.006)
    b(oak, OAK_LIGHT, 0.0, 0.532, 0.948, 1.016, 0.048, 0.048, 0.010)

    # --- Mattress (linen, bare top = 0.556 m, z in [-0.888 .. +0.888]) ---
    b(linen, 'e6dcc4', 0.0, 0.460, 0.0, 0.996, 0.192, 1.776, 0.052)
    # Mattress border piping (top & bottom tape seams)
    p.welt_loop(linen, WHITE, 0.0, 0.460, 0.0, 0.992, 0.066, 1.770, r_corner=0.052, r_tube=0.006, count=6)
    p.welt_loop(linen, 'd4c6a8', 0.0, 0.460, 0.0, 0.992, -0.064, 1.770, r_corner=0.052, r_tube=0.005, count=5)

    # --- Sleeping pillow + warm accent cushion (strictly outside duvet Z box [-0.50..0.89]) ---
    # Main sleeping pillow: propped gently against headboard, head top ~0.694 m
    # Keep center crown highest (dent <= 0.004) so BedShape.Of centres the sleeper on the single bed.
    p.cushion(linen, WHITE, 0.0, 0.616, -0.695, 0.770, 0.136, 0.370,
              nu=12, nv=10, nw=4, dent=0.003, crown=0.016, crease=0.0035,
              tilt=-0.15, seed=1.3, seam_shade=0.80, pinch=0.85)
    p.welt_loop(linen, 'd9ceb6', 0.0, 0.616, -0.695, 0.768, 0.0, 0.368,
                r_corner=0.045, r_tube=0.0055, tilt=-0.15, count=5)
    # Cozy warm ochre-clay accent cushion leaning in front of pillow (strictly < -0.50)
    p.cushion(linen, 'c9935b', 0.0, 0.625, -0.600, 0.410, 0.094, 0.160,
              nu=10, nv=8, nw=3, dent=0.003, crown=0.011, crease=0.003,
              tilt=-0.42, seed=3.1, seam_shade=0.78, pinch=0.90)

    # --- Quilted Sage Duvet (separate 'sage' surface for Duvet.Of!) ---
    def quilt_pt(a, t):
        """a in [-1, 1] across width, t in [0, 1] from chest cuff (-0.495) to foot (+0.895)."""
        x = a * 0.532
        z = -0.495 + t * 1.390
        side = max(0.0, (abs(a) - 0.85) / 0.15)
        foot = max(0.0, (t - 0.92) / 0.08)
        # Organic uneven duvet folds + gentle channel quilting
        folds = (
            0.0090 * sin(14.5 * x + 3.4 * z + 0.6)
            + 0.0060 * sin(23.0 * z + 4.8 * x - 0.4)
            + 0.0032 * cos(35.0 * x - 11.0 * z)
        ) * (1.0 - 0.5 * side)
        channel = (0.5 + 0.5 * cos(7.0 * tau * a)) ** 4
        # Slightly raised turned-back cuff near t = 0..0.14
        cuff = 0.015 * exp(-((t - 0.055) / 0.055) ** 2) * (1.0 - 0.7 * side)
        y = 0.610 + folds + cuff - 0.013 * channel - max(0.085 * (side ** 2), 0.068 * (foot ** 2)) - 0.015 * (side ** 2) * (foot ** 2)
        return (x * (1.0 - 0.025 * side ** 3) + 0.005 * folds * side, y, z - 0.020 * foot ** 3)

    def quilt_sample(i, j, nu_q=44, nv_q=36):
        a = -1.0 + 2.0 * i / nu_q
        t = j / nv_q
        def delta(da, dt):
            p1 = quilt_pt(a + da, t + dt)
            p0 = quilt_pt(a - da, t - dt)
            return (p1[0] - p0[0], p1[1] - p0[1], p1[2] - p0[2])
        n = unit(cross(delta(0.0, 0.002), delta(0.002, 0.0)))
        channel = (0.5 + 0.5 * cos(7.0 * tau * a)) ** 4
        # Subtle woven horizontal accent stripe band near the foot (t in 0.70..0.82)
        band = 0.90 if (0.71 <= t <= 0.73 or 0.79 <= t <= 0.81) else (1.06 if 0.73 < t < 0.79 else 1.0)
        shade = (0.98 - 0.18 * channel - 0.18 * max(0.0, abs(a) - 0.82) * 5.0) * band
        return quilt_pt(a, t), n, (a * 1.1, t * 1.6), max(0.62, min(1.0, shade))

    nu_q, nv_q = 32, 26
    top_rows = [[quilt_sample(i, j, nu_q, nv_q) for i in range(nu_q + 1)] for j in range(nv_q + 1)]
    p.grid(sage, 'f2f4f0', top_rows, reverse=True)

    # Closed perimeter piping & tucked hem on all 4 edges (also closes overhangs from below)
    for s in (-1, 1):
        p.tube(sage, 'cfd8d0', [quilt_pt(s, j / nv_q) for j in range(nv_q + 1)], 0.011, 5)
    p.tube(sage, 'cfd8d0', [quilt_pt(-1.0 + 2.0 * i / nu_q, 1.0) for i in range(nu_q + 1)], 0.011, 5)
    # Plump turned-back chest cuff roll at z = -0.39
    p.tube(sage, 'ffffff', [quilt_pt(-1.0 + 2.0 * i / nu_q, 0.0) for i in range(nu_q + 1)], 0.018, 6)
    # Subtle folded underside return along overhanging side rims so no column is open below
    for s in (-1, 1):
        r_out = [(quilt_pt(s, j / nv_q), (s, -0.3, 0.0), (0.0, j / nv_q), 0.72) for j in range(nv_q + 1)]
        r_in = [((quilt_pt(s, j / nv_q)[0] - s * 0.055, quilt_pt(s, j / nv_q)[1] + 0.012, quilt_pt(s, j / nv_q)[2]),
                 (0.0, -1.0, 0.0), (0.1, j / nv_q), 0.65) for j in range(nv_q + 1)]
        p.grid(sage, 'cfd8d0', [r_out, r_in], reverse=(s > 0))

    path = 'public/models/props/bedroom/single-bed.glb'
    p.save(path, dict(hearth_status='stylized', hearth_kind='bedroom_prop', hearth_id='single-bed'))
    write_contract(
        path, 'art/fittings/bedroom.py', 'furniture', 'bedroom/single-bed',
        contacts={'floor': [0, 0, 0], 'mattress': [0, 0.58, 0], 'pillow': [0, 0.695, -0.68]},
    )


def nightstand():
    """Bedside table (0.55 x 0.46 m, top 0.586 m, +Z front, upper drawer + lower book shelf)."""
    p = FurnPiece('nightstand')
    b = p.box

    oak = p.material('oak', 0.49, relief='oak', diffuse='grain', base_color=OAK_LIGHT)
    brass = p.material('brass', 0.29, 0.68, base_color=BRASS_HI)
    pages = p.material('pages', 0.80, base_color=CREAM)
    cover = p.material('cover_navy', 0.66, relief='linen')

    # --- Four turned tapered legs with brass ferrules (y = 0 .. 0.556) ---
    for sx in (-1, 1):
        for sz in (-1, 1):
            p.taper_leg(oak, OAK, sx * 0.222, 0.0, 0.340, sz * 0.172,
                        r_bot=0.016, r_top=0.023, brass_mat=brass, ferrule_h=0.034,
                        splay=(sx * 0.010, sz * 0.008), count=14)
            # Corner stile running up the case to the top
            b(oak, OAK, sx * 0.224, 0.445, sz * 0.174, 0.044, 0.215, 0.044, 0.007)

    # --- Moulded overhanging tabletop (top exactly at 0.586 m) ---
    b(oak, OAK_DARK, 0.0, 0.552, 0.0, 0.506, 0.018, 0.404, 0.004)  # recessed shadow cove
    b(oak, OAK_LIGHT, 0.0, 0.571, 0.0, 0.548, 0.030, 0.440, 0.009)  # bevelled top plank
    # Subtle breadboard end grooves on tabletop
    for sx in (-1, 1):
        b(oak, OAK_DARK, sx * 0.210, 0.585, 0.0, 0.004, 0.003, 0.422)

    # --- Solid closed upper cabinet box (y = 0.338 .. 0.550) ---
    b(oak, OAK_DARK, 0.0, 0.444, -0.178, 0.468, 0.208, 0.028, 0.005)  # closed back panel
    b(oak, OAK_DARK, 0.0, 0.348, 0.0, 0.486, 0.028, 0.386, 0.006)     # closed underside & lower apron
    b(oak, OAK, 0.0, 0.342, 0.184, 0.440, 0.024, 0.024, 0.005)        # front lower divider rail
    b(oak, OAK, 0.0, 0.538, 0.184, 0.440, 0.022, 0.024, 0.005)        # front upper divider rail

    # Framed recessed side panels on left & right
    for sx in (-1, 1):
        b(oak, OAK_DARK, sx * 0.220, 0.444, 0.0, 0.022, 0.188, 0.340, 0.004)  # dark recess
        b(oak, OAK, sx * 0.232, 0.444, 0.0, 0.016, 0.136, 0.264, 0.006)       # raised inner panel
        for dy in (0.354, 0.534):
            b(oak, OAK, sx * 0.232, dy, 0.0, 0.028, 0.028, 0.348, 0.005)

    # --- Drawer reveal recess + bevelled drawer face + brass cup pull ---
    b(oak, OAK_DARK, 0.0, 0.442, 0.168, 0.418, 0.168, 0.024, 0.003)   # real dark recess behind drawer
    b(oak, OAK_LIGHT, 0.0, 0.442, 0.194, 0.404, 0.152, 0.024, 0.007)  # main bevelled drawer face
    b(oak, OAK, 0.0, 0.442, 0.207, 0.340, 0.098, 0.010, 0.004)        # inner raised panel bead
    p.cup_pull(brass, BRASS, 0.0, 0.446, 0.212, w=0.072, h=0.026, d=0.020)

    # --- Framed lower book shelf (y = 0.132 .. 0.160) ---
    b(oak, OAK_DARK, 0.0, 0.140, 0.0, 0.446, 0.016, 0.348, 0.004)
    b(oak, OAK, 0.0, 0.152, 0.0, 0.464, 0.022, 0.366, 0.006)
    for sx in (-1, 1):
        b(oak, OAK_DARK, sx * 0.220, 0.144, 0.0, 0.022, 0.024, 0.352, 0.004)
    for sz in (-1, 1):
        b(oak, OAK_DARK, 0.0, 0.144, sz * 0.170, 0.448, 0.024, 0.022, 0.004)

    # --- Varied bedside books resting on the lower shelf ---
    p.book(cover, pages, '2f445b', -0.045, 0.163, 0.012, 0.185, 0.028, 0.132, yaw=0.08)
    p.book(cover, pages, '7a423a', -0.032, 0.191, -0.002, 0.160, 0.024, 0.118, yaw=-0.16)
    p.book(cover, pages, '4b6659', 0.125, 0.163, -0.010, 0.138, 0.022, 0.108, yaw=0.28)

    path = 'public/models/props/bedroom/nightstand.glb'
    p.save(path, dict(hearth_status='stylized', hearth_kind='bedroom_prop', hearth_id='nightstand'))
    write_contract(
        path, 'art/fittings/bedroom.py', 'furniture', 'bedroom/nightstand',
        contacts={'floor': [0, 0, 0], 'top': [0, 0.586, 0], 'pull': [0, 0.446, 0.226]},
    )


def bedside_lamp():
    """Bedside table lamp (0.33 x 0.482 m, accessory class <= 3000 tris, 3 materials)."""
    p = FurnPiece('bedside_lamp')

    ceramic = p.material('ceramic', 0.24, 0.02, base_color='dfbe9b')
    brass = p.material('brass', 0.29, 0.68, base_color=BRASS_HI)
    shade = p.material('shade', 0.76, relief='linen', emissive=(0.34, 0.25, 0.15), base_color='fff3d4')

    # --- Stepped brass plinth foot (y = 0 .. 0.028) ---
    p.turned(brass, BRASS, 0.0, 0.0, 0.0, [
        (0.068, 0.0), (0.072, 0.006), (0.070, 0.015),
        (0.060, 0.021), (0.056, 0.028),
    ], count=24, shade_lo=0.76)

    # --- Turned glazed stoneware gourd base (y = 0.026 .. 0.256) ---
    p.turned(ceramic, 'dfbe9b', 0.0, 0.026, 0.0, [
        (0.052, 0.0), (0.066, 0.024), (0.082, 0.064), (0.086, 0.105),
        (0.082, 0.140), (0.068, 0.174), (0.044, 0.200), (0.032, 0.214),
        (0.036, 0.224), (0.026, 0.230),
    ], count=28, shade_lo=0.78)
    # Subtle glaze accent ring around shoulder
    p.turned(ceramic, 'c59a74', 0.0, 0.188, 0.0, [
        (0.068, 0.0), (0.072, 0.006), (0.067, 0.012),
    ], count=24, shade_lo=0.82, close_bottom=False, close_top=False)

    # --- Brass neck collar, socket, twin harp arms, pull-chain and top finial ---
    p.turned(brass, BRASS, 0.0, 0.254, 0.0, [
        (0.028, 0.0), (0.031, 0.009), (0.016, 0.018),
        (0.014, 0.044), (0.020, 0.052), (0.020, 0.084), (0.014, 0.090),
    ], count=18, shade_lo=0.80)
    # Twin brass harp arms supporting the shade spider
    for s in (-1, 1):
        p.tube(brass, BRASS, [
            (0.0, 0.278, 0.0),
            (s * 0.056, 0.292, 0.0),
            (s * 0.072, 0.365, 0.0),
            (s * 0.044, 0.436, 0.0),
            (0.0, 0.450, 0.0),
        ], r=0.0032, count=6)
    # Shade spider spokes
    for k in range(3):
        a = k * tau / 3.0 + 0.3
        p.tube(brass, BRASS_DARK, [
            (0.0, 0.448, 0.0),
            (0.106 * cos(a), 0.448, 0.106 * sin(a)),
        ], r=0.0025, count=5)
    # Delicate brass pull-chain with acorn drop hanging slightly outside collar
    p.tube(brass, BRASS_HI, [
        (0.018, 0.316, 0.012),
        (0.036, 0.295, 0.024),
        (0.042, 0.242, 0.028),
    ], r=0.0022, count=5)
    p.turned(brass, BRASS_HI, 0.042, 0.222, 0.028, [
        (0.002, 0.0), (0.007, 0.007), (0.006, 0.016), (0.003, 0.022),
    ], count=10, shade_lo=0.84)
    # Turned top finial crowning the lamp (y = 0.450 .. 0.482)
    p.turned(brass, BRASS_HI, 0.0, 0.450, 0.0, [
        (0.012, 0.0), (0.008, 0.008), (0.013, 0.018),
        (0.011, 0.027), (0.003, 0.032),
    ], count=14, shade_lo=0.84)

    # --- Warm glowing bulb inside the shade ---
    p.turned(shade, 'fff3d4', 0.0, 0.340, 0.0, [
        (0.012, 0.0), (0.024, 0.018), (0.030, 0.040),
        (0.024, 0.060), (0.010, 0.070), (0.001, 0.073),
    ], count=14, shade_lo=0.95)

    # --- Closed-wall softly pleated warm linen shade (y = 0.285 .. 0.458) ---
    p.shade_drum(shade, 'f3e8d2', 0.0, 0.285, 0.0,
                 r_bot=0.165, r_top=0.112, h=0.173, wall=0.007, count=36, pleats=18)

    path = 'public/models/props/bedroom/bedside-lamp.glb'
    p.save(path, dict(hearth_status='stylized', hearth_kind='bedroom_prop', hearth_id='bedside-lamp'),
           model_class='accessory')
    write_contract(
        path, 'art/fittings/bedroom.py', 'accessory', 'bedroom/bedside-lamp',
        contacts={'floor': [0, 0, 0], 'switch': [0.042, 0.232, 0.028]},
    )


if __name__ == '__main__':
    single_bed()
    nightstand()
    bedside_lamp()
