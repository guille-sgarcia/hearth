"""Living-room Group 1 fittings: table-lamp, kit sofa, living sofa, graded sofas
(plain/good/fine), armchair, coffee-table.

Run from repo root: python3 -B art/fittings/living.py
"""
from math import cos, sin, tau, pi
from furn import (
    FurnPiece, write_contract,
    BRASS, BRASS_DARK, BRASS_HI,
    OAK, OAK_LIGHT, OAK_DARK,
    WALNUT, WALNUT_LIGHT, WALNUT_DARK,
    PINE, PINE_LIGHT, PINE_DARK,
    WHITE, CREAM, LINEN, INK,
)


def table_lamp():
    """Tall living-room ceramic baluster table lamp (0.30 x 0.776 m, accessory class, 3 mats)."""
    p = FurnPiece('table-lamp')

    glaze = p.material('tl_glaze', 0.22, 0.02, base_color='5b7e79')
    brass = p.material('tl_brass', 0.29, 0.68, base_color=BRASS_HI)
    linen = p.material('tl_linen', 0.76, relief='linen', emissive=(0.34, 0.25, 0.15), base_color='fff2d2')

    # --- Heavy stepped brass plinth foot (y = 0 .. 0.044) ---
    p.turned(brass, BRASS, 0.0, 0.0, 0.0, [
        (0.088, 0.0), (0.092, 0.008), (0.090, 0.018),
        (0.078, 0.026), (0.072, 0.036), (0.066, 0.044),
    ], count=26, shade_lo=0.76)

    # --- Tall sculpted celadon-sage glazed ceramic baluster body (y = 0.042 .. 0.495) ---
    p.turned(glaze, '5b7e79', 0.0, 0.042, 0.0, [
        (0.062, 0.0), (0.072, 0.028), (0.096, 0.085), (0.118, 0.165),
        (0.123, 0.230), (0.115, 0.295), (0.092, 0.352), (0.056, 0.398),
        (0.040, 0.422), (0.046, 0.440), (0.036, 0.453),
    ], count=28, shade_lo=0.76)
    # Two subtle glazed collar bands catching light on the belly and shoulder
    for yy, rad in ((0.270, 0.124), (0.420, 0.078)):
        p.turned(glaze, '486662', 0.0, yy, 0.0, [
            (rad - 0.003, 0.0), (rad + 0.002, 0.007), (rad - 0.003, 0.014),
        ], count=24, shade_lo=0.80, close_bottom=False, close_top=False)

    # --- Brass neck stem, socket, twin harp arms, pull-chain and finial (y = 0.492 .. 0.776) ---
    p.turned(brass, BRASS, 0.0, 0.492, 0.0, [
        (0.038, 0.0), (0.042, 0.010), (0.024, 0.022), (0.016, 0.058),
        (0.022, 0.068), (0.022, 0.106), (0.015, 0.114),
    ], count=18, shade_lo=0.80)
    for s in (-1, 1):
        p.tube(brass, BRASS, [
            (0.0, 0.530, 0.0),
            (s * 0.060, 0.546, 0.0),
            (s * 0.076, 0.635, 0.0),
            (s * 0.048, 0.720, 0.0),
            (0.0, 0.736, 0.0),
        ], r=0.0034, count=6)
    for k in range(3):
        a = k * tau / 3.0 + 0.4
        p.tube(brass, BRASS_DARK, [
            (0.0, 0.734, 0.0),
            (0.116 * cos(a), 0.734, 0.116 * sin(a)),
        ], r=0.0026, count=5)
    # Brass pull-chain & drop
    p.tube(brass, BRASS_HI, [
        (0.020, 0.576, 0.012),
        (0.038, 0.550, 0.024),
        (0.044, 0.486, 0.028),
    ], r=0.0022, count=5)
    p.turned(brass, BRASS_HI, 0.044, 0.464, 0.028, [
        (0.002, 0.0), (0.007, 0.008), (0.006, 0.018), (0.003, 0.023),
    ], count=10, shade_lo=0.84)
    # Finial (y = 0.736 .. 0.776)
    p.turned(brass, BRASS_HI, 0.0, 0.736, 0.0, [
        (0.014, 0.0), (0.009, 0.009), (0.016, 0.022),
        (0.014, 0.033), (0.004, 0.040),
    ], count=14, shade_lo=0.84)

    # --- Inner warm glowing bulb ---
    p.turned(linen, 'fff2d2', 0.0, 0.602, 0.0, [
        (0.012, 0.0), (0.026, 0.020), (0.032, 0.044),
        (0.024, 0.066), (0.010, 0.076), (0.001, 0.080),
    ], count=14, shade_lo=0.96)

    # --- Closed-wall tailored tapered linen drum shade (y = 0.535 .. 0.742) ---
    p.shade_drum(linen, 'f2e8d4', 0.0, 0.535, 0.0,
                 r_bot=0.149, r_top=0.122, h=0.207, wall=0.007, count=36, pleats=0)

    path = 'public/models/props/living/table-lamp.glb'
    p.save(path, dict(hearth_status='stylized', hearth_kind='prop', hearth_room='living', hearth_piece='table-lamp'),
           model_class='accessory')
    write_contract(
        path, 'art/fittings/living.py', 'accessory', 'living/table-lamp',
        contacts={'floor': [0, 0, 0], 'switch': [0.044, 0.475, 0.028]},
    )


def kit_sofa():
    """Kit sofa (Ash loft & city-lounge): 1.70 x 0.85 x 0.804 m, +Z front, seat top ~0.445 m."""
    p = FurnPiece('Sofa.kit')
    b = p.box

    wood = p.material('SofaWood', 0.48, relief='oak', diffuse='grain', base_color=OAK_LIGHT)
    cloth = p.material('SofaCloth', 0.88, relief='linen')
    pipe = p.material('SofaPipe', 0.80, relief='linen', base_color='7d3e33')
    brass = p.material('Brass', 0.29, 0.68, base_color=BRASS_HI)

    TERR = 'ad6252'
    TERR_DEEP = '8d4b3e'
    TERR_LIGHT = 'bd7362'
    PIPE_COL = '7d3e33'

    # --- Four turned tapered oak legs with brass ferrules (y = 0 .. 0.13) ---
    for sx in (-1, 1):
        for sz in (-1, 1):
            p.taper_leg(wood, OAK, sx * 0.735, 0.0, 0.132, sz * 0.315,
                        r_bot=0.018, r_top=0.028, brass_mat=brass, ferrule_h=0.032,
                        splay=(sx * 0.014, sz * 0.012), count=14)

    # --- Exposed oak plinth rail & closed upholstered seat deck (y = 0.125 .. 0.292) ---
    b(wood, OAK_DARK, 0.0, 0.145, 0.0, 1.56, 0.042, 0.71, 0.008)
    b(wood, OAK, 0.0, 0.150, 0.358, 1.56, 0.036, 0.026, 0.006)  # proud front oak apron
    # Closed upholstered deck box
    b(cloth, TERR_DEEP, 0.0, 0.228, 0.01, 1.60, 0.136, 0.76, 0.024)
    # Corded welt along lower front deck seam
    p.tube(pipe, PIPE_COL, [
        (-0.78, 0.174, 0.388), (0.78, 0.174, 0.388),
    ], r=0.007, count=6)
    p.tube(pipe, PIPE_COL, [
        (-0.68, 0.294, 0.386), (0.68, 0.294, 0.386),
    ], r=0.007, count=6)

    # --- Solid closed upholstered back shell (y = 0.16 .. 0.74, z = -0.405 .. -0.23) ---
    b(cloth, TERR_DEEP, 0.0, 0.455, -0.320, 1.63, 0.565, 0.172, 0.036)
    # Soft back top rail cap
    b(cloth, TERR, 0.0, 0.720, -0.316, 1.61, 0.068, 0.164, 0.028)
    # Back decorative stitched panel seam
    p.tube(pipe, PIPE_COL, [
        (-0.76, 0.735, -0.394), (0.76, 0.735, -0.394),
    ], r=0.006, count=6)

    # --- Two sculpted rolled arms (x = ±0.654 .. ±0.846) ---
    for s in (-1, 1):
        p.rolled_arm(cloth, TERR, s * 0.654, 0.165, -0.395, 0.400,
                     width=0.180, height=0.455, roll_r=0.096, side=s, nu=12, nv=8)
        # Front arm corded piping ring
        cx = s * (0.654 + 0.180 - 0.096 * 0.88)
        cy = 0.165 + 0.455 - 0.096
        arc = [(cx + s * 0.086 * cos(k * pi * 1.15 / 12), cy + 0.086 * sin(k * pi * 1.15 / 12), 0.404)
               for k in range(13)]
        p.tube(pipe, PIPE_COL, arc, r=0.0065, count=6)

    # --- Two plush seat cushions with sit-dents, soft creases & corded welt piping ---
    # Seat crown ~0.448 m, sit-dent ~0.432 m
    for idx, s in enumerate((-1, 1)):
        cx = s * 0.333
        p.cushion(cloth, TERR_LIGHT, cx, 0.366, 0.075, 0.662, 0.158, 0.680,
                  nu=16, nv=14, nw=5, dent=0.017, crown=0.014, crease=0.004,
                  seed=1.2 + idx * 2.3, seam_shade=0.78)
        p.welt_loop(pipe, PIPE_COL, cx, 0.366, 0.075, 0.654, 0.060, 0.670,
                    r_corner=0.048, r_tube=0.0065, count=5)
        p.welt_loop(pipe, PIPE_COL, cx, 0.366, 0.075, 0.654, -0.058, 0.670,
                    r_corner=0.048, r_tube=0.0055, count=5)

    # --- Two deep tufted back cushions leaning gently against back rail ---
    for idx, s in enumerate((-1, 1)):
        cx = s * 0.332
        p.cushion(cloth, TERR, cx, 0.610, -0.175, 0.654, 0.160, 0.388,
                  nu=14, nv=10, nw=4, dent=0.006, crown=0.018, crease=0.004,
                  tilt=1.34, seed=4.1 + idx * 1.9, seam_shade=0.76,
                  tufts=[(-0.32, 0.0, 0.016), (0.32, 0.0, 0.016)])
        p.welt_loop(pipe, PIPE_COL, cx, 0.610, -0.175, 0.646, 0.056, 0.380,
                    r_corner=0.045, r_tube=0.006, tilt=1.34, count=5)

    # --- Two warm accent corner throw pillows ---
    p.cushion(cloth, 'e2c997', -0.535, 0.545, -0.055, 0.310, 0.105, 0.295,
              nu=10, nv=10, nw=4, dent=0.004, crown=0.014, crease=0.004,
              tilt=1.18, seed=7.2, seam_shade=0.80, pinch=0.88)
    p.cushion(cloth, 'd8b982', 0.540, 0.538, -0.050, 0.295, 0.102, 0.285,
              nu=10, nv=10, nw=4, dent=0.004, crown=0.013, crease=0.004,
              tilt=1.22, seed=9.4, seam_shade=0.80, pinch=0.88)

    path = 'src/building/assets/sofa.glb'
    p.save(path, {})
    write_contract(
        path, 'art/fittings/living.py', 'furniture', 'sofa',
        contacts={'floor': [0, 0, 0], 'seat': [0, 0.445, 0.08]},
    )


def living_sofa():
    """Three-seater living sofa (2.16 x 0.90 x 0.78 m, +Z front, seat top ~0.435 m)."""
    p = FurnPiece('sofa')
    b = p.box

    wood = p.material('sofa_wood', 0.48, relief='oak', diffuse='grain', base_color=WALNUT_LIGHT)
    cloth = p.material('sofa_cloth', 0.88, relief='linen')
    welt = p.material('sofa_welt', 0.82, relief='linen', base_color='455950')
    brass = p.material('sofa_brass', 0.29, 0.68, base_color=BRASS_HI)

    SAGE = '6c8478'
    SAGE_DEEP = '53685e'
    SAGE_LIGHT = '7c9588'
    WELT_COL = '455950'

    # --- Five turned tapered walnut-oak legs with brass ferrules (4 corners + center support) ---
    leg_pos = [(-0.96, -0.34), (0.96, -0.34), (-0.96, 0.34), (0.96, 0.34), (0.0, -0.32)]
    for lx, lz in leg_pos:
        p.taper_leg(wood, WALNUT, lx, 0.0, 0.138, lz,
                    r_bot=0.017, r_top=0.026, brass_mat=brass, ferrule_h=0.032,
                    splay=(0.012 if lx > 0 else -0.012 if lx < 0 else 0.0,
                           0.010 if lz > 0 else -0.010), count=14)

    # --- Recessed solid walnut plinth apron + closed seat deck (y = 0.128 .. 0.282) ---
    b(wood, WALNUT_DARK, 0.0, 0.150, 0.0, 2.02, 0.044, 0.76, 0.008)
    b(wood, WALNUT_LIGHT, 0.0, 0.152, 0.382, 2.02, 0.038, 0.022, 0.006)
    b(cloth, SAGE_DEEP, 0.0, 0.224, 0.01, 2.04, 0.122, 0.80, 0.022)
    p.tube(welt, WELT_COL, [(-1.00, 0.172, 0.408), (1.00, 0.172, 0.408)], r=0.0065, count=6)

    # --- Solid closed upholstered back shell (y = 0.16 .. 0.72, z = -0.442 .. -0.26) ---
    b(cloth, SAGE_DEEP, 0.0, 0.442, -0.352, 2.08, 0.545, 0.178, 0.036)
    b(cloth, SAGE, 0.0, 0.698, -0.348, 2.06, 0.064, 0.168, 0.026)

    # --- Two tailored rounded track/rolled arms (x = ±0.874 .. ±1.068) ---
    for s in (-1, 1):
        p.rolled_arm(cloth, SAGE, s * 0.874, 0.165, -0.434, 0.432,
                     width=0.190, height=0.450, roll_r=0.093, side=s, nu=12, nv=8)
        cx = s * (0.874 + 0.190 - 0.093 * 0.88)
        cy = 0.165 + 0.450 - 0.093
        arc = [(cx + s * 0.084 * cos(k * pi * 1.15 / 12), cy + 0.084 * sin(k * pi * 1.15 / 12), 0.436)
               for k in range(13)]
        p.tube(welt, WELT_COL, arc, r=0.0065, count=5)

    # --- Three individual seat cushions with varied sit-dents & full perimeter welt piping ---
    for idx, cx in enumerate((-0.586, 0.0, 0.586)):
        dent_v = 0.018 if idx == 1 else 0.014
        p.cushion(cloth, SAGE_LIGHT, cx, 0.356, 0.078, 0.582, 0.156, 0.720,
                  nu=14, nv=12, nw=4, dent=dent_v, crown=0.014, crease=0.0038,
                  seed=2.1 + idx * 2.7, seam_shade=0.77)
        p.welt_loop(welt, WELT_COL, cx, 0.356, 0.078, 0.576, 0.058, 0.710,
                    r_corner=0.044, r_tube=0.006, count=5)

    # --- Three sculpted back cushions with subtle tilt & center dimples ---
    for idx, cx in enumerate((-0.584, 0.0, 0.584)):
        p.cushion(cloth, SAGE, cx, 0.592, -0.195, 0.576, 0.154, 0.370,
                  nu=12, nv=10, nw=4, dent=0.006, crown=0.016, crease=0.0035,
                  tilt=1.34, seed=5.5 + idx * 1.7, seam_shade=0.76,
                  tufts=[(0.0, 0.0, 0.014)])
        p.welt_loop(welt, WELT_COL, cx, 0.592, -0.195, 0.568, 0.054, 0.362,
                    r_corner=0.042, r_tube=0.0055, tilt=1.34, count=5)

    # --- Two warm oatmeal & terracotta throw pillows tucked into corners ---
    p.cushion(cloth, 'e4d2b0', -0.755, 0.525, -0.055, 0.320, 0.105, 0.300,
              nu=10, nv=10, nw=4, dent=0.004, crown=0.014, crease=0.004,
              tilt=1.18, seed=8.1, seam_shade=0.80, pinch=0.88)
    p.cushion(cloth, 'c57b5b', 0.760, 0.520, -0.048, 0.305, 0.102, 0.290,
              nu=10, nv=10, nw=4, dent=0.004, crown=0.013, crease=0.004,
              tilt=1.22, seed=10.3, seam_shade=0.80, pinch=0.88)

    path = 'public/models/props/living/sofa.glb'
    p.save(path, dict(hearth_status='stylized', hearth_kind='prop', hearth_room='living', hearth_piece='sofa'))
    write_contract(
        path, 'art/fittings/living.py', 'furniture', 'living/sofa',
        contacts={'floor': [0, 0, 0], 'seat': [0, 0.435, 0.08]},
    )


def sofa_plain():
    """Grade 0 Plain sofa (HomeShelf: 1.70 x 0.82, 3000-6000 tris, 3 mats).

    Honest Scandinavian open-frame pine joinery: chamfered square-tapered posts,
    wide bevelled plank armrests, slatted back, exposed seat rails, two tailored slate-sage cushions.
    """
    p = FurnPiece('sofa')
    b = p.box

    pine = p.material('pine_wood', 0.56, relief='oak', diffuse='grain', base_color=PINE_LIGHT)
    seat = p.material('seat_cloth', 0.90, relief='linen', base_color='6a827c')
    back = p.material('back_cloth', 0.90, relief='linen', base_color='617873')

    SLATE = '6a827c'
    SLATE_BACK = '617873'

    # --- Honest chamfered pine corner posts (y = 0 .. 0.60 front, 0 .. 0.79 back) ---
    for sx in (-1, 1):
        b(pine, PINE, sx * 0.798, 0.300, 0.340, 0.058, 0.600, 0.058, 0.008)
        b(pine, PINE, sx * 0.798, 0.395, -0.340, 0.058, 0.790, 0.058, 0.008)
        # Wide bevelled plank armrests overhanging the posts slightly
        b(pine, PINE_LIGHT, sx * 0.798, 0.608, 0.0, 0.098, 0.036, 0.796, 0.010)
        # Side frame lower & mid rails
        b(pine, PINE_DARK, sx * 0.798, 0.220, 0.0, 0.034, 0.088, 0.660, 0.006)
        b(pine, PINE, sx * 0.798, 0.410, 0.0, 0.028, 0.056, 0.660, 0.005)
        # Pegged mortise accents
        for pz in (-0.340, 0.340):
            b(pine, PINE_DARK, sx * 0.830, 0.220, pz, 0.008, 0.020, 0.020, 0.002)

    # --- Front & rear apron rails + slatted backrest + solid seat deck ---
    b(pine, PINE, 0.0, 0.222, 0.340, 1.56, 0.112, 0.038, 0.007)
    b(pine, PINE_DARK, 0.0, 0.222, -0.340, 1.56, 0.112, 0.038, 0.007)
    # Three horizontal back slats with shadow gaps
    for yy in (0.435, 0.580, 0.725):
        b(pine, PINE_LIGHT if yy > 0.7 else PINE, 0.0, yy, -0.346, 1.56, 0.086, 0.032, 0.007)
    # Seat deck slats & closed bottom support panel
    b(pine, PINE_DARK, 0.0, 0.258, 0.0, 1.54, 0.024, 0.660, 0.004)
    for k in range(5):
        b(pine, PINE, 0.0, 0.278, -0.25 + k * 0.125, 1.54, 0.018, 0.072, 0.004)

    # --- Two honest tailored linen seat cushions (top ~0.438 m) ---
    for idx, s in enumerate((-1, 1)):
        p.cushion(seat, SLATE, s * 0.376, 0.360, 0.025, 0.746, 0.152, 0.650,
                  nu=12, nv=10, nw=4, dent=0.014, crown=0.012, crease=0.003,
                  seed=1.0 + idx * 2.0, seam_shade=0.80)

    # --- Two leaning back cushions ---
    for idx, s in enumerate((-1, 1)):
        p.cushion(back, SLATE_BACK, s * 0.376, 0.625, -0.215, 0.742, 0.145, 0.400,
                  nu=12, nv=8, nw=4, dent=0.005, crown=0.015, crease=0.003,
                  tilt=1.34, seed=3.5 + idx * 1.8, seam_shade=0.78)

    path = 'public/models/props/home/sofa-plain.glb'
    p.save(path, {}, max_tris=5950)
    write_contract(
        path, 'art/fittings/living.py', 'furniture', 'home/sofa-plain',
        contacts={'floor': [0, 0, 0], 'seat': [0, 0.438, 0.03]},
    )


def sofa_good():
    """Grade 1 Good sofa (HomeShelf: 2.00 x 0.88, 3000-6000 tris, 5 mats).

    Fully upholstered warm terracotta linen sofa on turned tapered oak legs, generous
    rolled arms, loose plush cushions with sit-dents, and two oatmeal throw pillows.
    """
    p = FurnPiece('sofa')
    b = p.box

    oak = p.material('oak_wood', 0.49, relief='oak', diffuse='grain', base_color=OAK_LIGHT)
    body = p.material('body_cloth', 0.89, relief='linen', base_color='9f5a42')
    seat = p.material('seat_cloth', 0.88, relief='linen', base_color='b0694f')
    back = p.material('back_cloth', 0.88, relief='linen', base_color='b0694f')
    accent = p.material('accent_cloth', 0.86, relief='linen', base_color='dfd0b0')

    RUST = '9f5a42'
    RUST_DEEP = '834632'
    RUST_HI = 'b0694f'
    OAT = 'dfd0b0'

    # --- Four turned tapered oak legs (y = 0 .. 0.132) ---
    for sx in (-1, 1):
        for sz in (-1, 1):
            p.taper_leg(oak, OAK, sx * 0.875, 0.0, 0.132, sz * 0.335,
                        r_bot=0.018, r_top=0.029, splay=(sx * 0.012, sz * 0.010), count=12)

    # --- Recessed oak base rail + closed upholstered body & back ---
    b(oak, OAK_DARK, 0.0, 0.136, 0.0, 1.84, 0.032, 0.72, 0.006)
    b(body, RUST_DEEP, 0.0, 0.214, 0.01, 1.88, 0.136, 0.80, 0.026)
    b(body, RUST_DEEP, 0.0, 0.460, -0.340, 1.92, 0.565, 0.175, 0.036)
    b(body, RUST, 0.0, 0.728, -0.336, 1.90, 0.064, 0.165, 0.026)

    # --- Two plush rolled upholstered arms (x = ±0.784 .. ±0.986) ---
    for s in (-1, 1):
        p.rolled_arm(body, RUST, s * 0.784, 0.150, -0.422, 0.418,
                     width=0.196, height=0.465, roll_r=0.102, side=s, nu=10, nv=6)

    # --- Two wide loose seat cushions with sit-dents & welt seams (top ~0.442 m) ---
    for idx, s in enumerate((-1, 1)):
        cx = s * 0.398
        p.cushion(seat, RUST_HI, cx, 0.360, 0.068, 0.788, 0.162, 0.700,
                  nu=12, nv=10, nw=4, dent=0.017, crown=0.015, crease=0.004,
                  seed=2.2 + idx * 2.5, seam_shade=0.77)

    # --- Two full sculpted back cushions ---
    for idx, s in enumerate((-1, 1)):
        cx = s * 0.398
        p.cushion(back, RUST_HI, cx, 0.620, -0.205, 0.782, 0.160, 0.420,
                  nu=12, nv=8, nw=4, dent=0.006, crown=0.017, crease=0.004,
                  tilt=1.33, seed=5.1 + idx * 1.9, seam_shade=0.76,
                  tufts=[(-0.28, 0.0, 0.014), (0.28, 0.0, 0.014)])

    # --- Two oatmeal-cream corner throw pillows ---
    for idx, s in enumerate((-1, 1)):
        p.cushion(accent, OAT, s * 0.620, 0.560, -0.055, 0.355, 0.112, 0.335,
                  nu=10, nv=8, nw=3, dent=0.005, crown=0.015, crease=0.004,
                  tilt=1.16, seed=8.3 + idx * 1.7, seam_shade=0.80, pinch=0.88)

    path = 'public/models/props/home/sofa-good.glb'
    p.save(path, {}, max_tris=5950)
    write_contract(
        path, 'art/fittings/living.py', 'furniture', 'home/sofa-good',
        contacts={'floor': [0, 0, 0], 'seat': [0, 0.442, 0.07]},
    )


def sofa_fine():
    """Grade 2 Fine sofa (HomeShelf: 2.16 x 0.90, 3000-6000 tris, 6 mats).

    Deep emerald-teal heirloom salon sofa on a stepped walnut plinth with brass-capped legs,
    brass front trim rail, scrolled arms with walnut rosettes & brass medallions,
    11-channel vertically fluted back, piped cushions, mustard bolster & cream throw pillow.
    """
    p = FurnPiece('sofa')
    b, c = p.box, p.disc

    walnut = p.material('walnut_wood', 0.38, relief='oak', diffuse='grain', base_color=WALNUT_LIGHT)
    brass = p.material('brass', 0.28, 0.72, base_color=BRASS_HI)
    body = p.material('body_cloth', 0.84, relief='linen', base_color='2e6261')
    seat = p.material('seat_cloth', 0.84, relief='linen', base_color='397371')
    back = p.material('back_cloth', 0.84, relief='linen', base_color='397371')
    accent = p.material('accent_cloth', 0.86, relief='linen')

    TEAL = '2e6261'
    TEAL_DEEP = '224c4c'
    TEAL_HI = '397371'

    # --- Five turned walnut legs with tall brass feet ---
    for lx, lz in ((-0.97, -0.35), (0.0, -0.35), (0.97, -0.35), (-0.97, 0.35), (0.97, 0.35)):
        p.taper_leg(walnut, WALNUT, lx, 0.0, 0.145, lz,
                    r_bot=0.015, r_top=0.025, brass_mat=brass, ferrule_h=0.048, count=10)

    # --- Moulded dark walnut plinth & brass inlay bar (y = 0.14 .. 0.215) ---
    b(walnut, WALNUT_DARK, 0.0, 0.168, 0.0, 2.09, 0.056, 0.85, 0.012)
    b(walnut, WALNUT_LIGHT, 0.0, 0.196, 0.0, 2.05, 0.026, 0.82, 0.008)
    p.tube(brass, BRASS, [(-0.92, 0.184, 0.428), (0.92, 0.184, 0.428)], r=0.0055, count=6)

    # --- Closed upholstered deck & solid rear back shell ---
    b(body, TEAL_DEEP, 0.0, 0.252, 0.0, 2.03, 0.106, 0.80, 0.022)
    b(body, TEAL_DEEP, 0.0, 0.515, -0.365, 1.98, 0.585, 0.130, 0.028)

    # --- 11-channel deep vertically fluted tufted backrest (distinct Fine silhouette!) ---
    for k in range(11):
        cx = -0.825 + k * 0.165
        col = TEAL_HI if k % 2 == 0 else TEAL
        b(back, col, cx, 0.560, -0.282, 0.160, 0.585, 0.130, 0.048)

    # --- Scrolled arms with carved walnut front rosettes & brass medallions ---
    for s in (-1, 1):
        p.rolled_arm(body, TEAL, s * 0.874, 0.205, -0.415, 0.410,
                     width=0.184, height=0.440, roll_r=0.098, side=s, nu=10, nv=6)
        rx = s * (0.874 + 0.184 - 0.098 * 0.88)
        ry = 0.205 + 0.440 - 0.098
        c(walnut, WALNUT_LIGHT, rx, ry, 0.414, 0.060, 0.014, 16)
        c(brass, BRASS_HI, rx, ry, 0.428, 0.020, 0.008, 12)

    # --- Two deep lush seat cushions with sit-dents (top ~0.452 m) ---
    for idx, s in enumerate((-1, 1)):
        cx = s * 0.442
        p.cushion(seat, TEAL_HI, cx, 0.374, 0.072, 0.878, 0.156, 0.675,
                  nu=12, nv=10, nw=3, dent=0.016, crown=0.014, crease=0.0035,
                  seed=4.4 + idx * 2.1, seam_shade=0.76)

    # --- Mustard-velvet horizontal cylindrical bolster (left) + pale cream throw pillow (right) ---
    # Both share 'accent_cloth' with distinct vertex colours to stay within 6 materials.
    p.bolster_x(accent, 'd49e40', -0.60, 0.520, -0.080, length=0.44, radius=0.078, count=16)
    p.cushion(accent, 'eadec8', 0.640, 0.585, -0.095, 0.375, 0.118, 0.360,
              nu=10, nv=8, nw=3, dent=0.005, crown=0.015, crease=0.004,
              tilt=1.18, seed=11.2, seam_shade=0.80, pinch=0.88)

    path = 'public/models/props/home/sofa-fine.glb'
    p.save(path, {}, max_tris=5950)
    write_contract(
        path, 'art/fittings/living.py', 'furniture', 'home/sofa-fine',
        contacts={'floor': [0, 0, 0], 'seat': [0, 0.452, 0.07]},
    )


def armchair():
    """Fireside club armchair (4 lane homes + Furnish shelf): 0.90 x 0.87 x 0.74 m, seat ~0.44 m."""
    p = FurnPiece('armchair')
    b = p.box

    wood = p.material('armchair_wood', 0.48, relief='oak', diffuse='grain', base_color=OAK_LIGHT)
    cloth = p.material('armchair_cloth', 0.88, relief='linen')
    welt = p.material('armchair_welt', 0.80, relief='linen', base_color='8f682f')
    brass = p.material('armchair_brass', 0.29, 0.68, base_color=BRASS_HI)

    OCHRE = 'cfa052'
    OCHRE_DEEP = 'aa7d39'
    OCHRE_HI = 'dfb364'
    WELT_COL = '8f682f'

    # --- Four splayed turned oak legs with brass ferrules (y = 0 .. 0.175) ---
    for sx in (-1, 1):
        for sz in (-1, 1):
            p.taper_leg(wood, OAK, sx * 0.338, 0.0, 0.176, sz * 0.330,
                        r_bot=0.017, r_top=0.027, brass_mat=brass, ferrule_h=0.036,
                        splay=(sx * 0.020, sz * 0.018), count=14)

    # --- Moulded oak base apron rail (y = 0.165 .. 0.205) ---
    b(wood, OAK_DARK, 0.0, 0.184, 0.0, 0.745, 0.042, 0.735, 0.008)
    b(wood, OAK_LIGHT, 0.0, 0.186, 0.368, 0.745, 0.034, 0.020, 0.006)

    # --- Closed upholstered seat deck & curved back shell ---
    b(cloth, OCHRE_DEEP, 0.0, 0.248, 0.010, 0.790, 0.106, 0.765, 0.024)
    b(cloth, OCHRE_DEEP, 0.0, 0.460, -0.345, 0.825, 0.505, 0.174, 0.038)
    b(cloth, OCHRE, 0.0, 0.702, -0.338, 0.805, 0.068, 0.166, 0.030)
    # Corded welt across rear back crest & lower front deck
    p.tube(welt, WELT_COL, [(-0.37, 0.718, -0.422), (0.37, 0.718, -0.422)], r=0.006, count=6)
    p.tube(welt, WELT_COL, [(-0.38, 0.206, 0.394), (0.38, 0.206, 0.394)], r=0.0065, count=6)

    # --- Two enveloping rolled club arms (x = ±0.274 .. ±0.445) ---
    for s in (-1, 1):
        p.rolled_arm(cloth, OCHRE, s * 0.274, 0.195, -0.418, 0.412,
                     width=0.162, height=0.395, roll_r=0.084, side=s, nu=12, nv=8)
        cx = s * (0.274 + 0.162 - 0.084 * 0.88)
        cy = 0.195 + 0.395 - 0.084
        arc = [(cx + s * 0.076 * cos(k * pi * 1.15 / 12), cy + 0.076 * sin(k * pi * 1.15 / 12), 0.416)
               for k in range(13)]
        p.tube(welt, WELT_COL, arc, r=0.006, count=6)

    # --- Plump boxed seat cushion with welcoming sit-dent & full welt piping (top ~0.442 m) ---
    p.cushion(cloth, OCHRE_HI, 0.0, 0.362, 0.078, 0.564, 0.164, 0.690,
              nu=18, nv=16, nw=5, dent=0.019, crown=0.016, crease=0.0042,
              seed=3.4, seam_shade=0.77)
    p.welt_loop(welt, WELT_COL, 0.0, 0.362, 0.078, 0.556, 0.062, 0.680,
                r_corner=0.046, r_tube=0.0065, count=6)
    p.welt_loop(welt, WELT_COL, 0.0, 0.362, 0.078, 0.556, -0.058, 0.680,
                r_corner=0.046, r_tube=0.0055, count=5)

    # --- Plush tufted backrest cushion + cozy cream lumbar pillow ---
    p.cushion(cloth, OCHRE, 0.0, 0.578, -0.185, 0.556, 0.156, 0.360,
              nu=14, nv=12, nw=4, dent=0.006, crown=0.018, crease=0.0038,
              tilt=1.32, seed=6.7, seam_shade=0.76,
              tufts=[(-0.28, 0.02, 0.015), (0.28, 0.02, 0.015)])
    p.welt_loop(welt, WELT_COL, 0.0, 0.578, -0.185, 0.548, 0.056, 0.352,
                r_corner=0.044, r_tube=0.006, tilt=1.32, count=5)
    # Soft cream woven lumbar pillow tucked into the seat
    p.cushion(cloth, 'e8dcc4', 0.02, 0.486, -0.058, 0.370, 0.098, 0.185,
              nu=12, nv=8, nw=4, dent=0.005, crown=0.012, crease=0.0035,
              tilt=1.18, seed=9.1, seam_shade=0.80, pinch=0.88)

    path = 'public/models/props/living/armchair.glb'
    p.save(path, dict(hearth_status='stylized', hearth_kind='prop', hearth_room='living', hearth_piece='armchair'))
    write_contract(
        path, 'art/fittings/living.py', 'furniture', 'living/armchair',
        contacts={'floor': [0, 0, 0], 'seat': [0, 0.442, 0.08]},
    )


def coffee_table():
    """Living coffee table (1.32 x 0.72 m, wood top 0.464 m, dish top 0.50 m, 6 mats)."""
    p = FurnPiece('coffee-table')
    b = p.box

    wood = p.material('coffee_wood', 0.48, relief='oak', diffuse='grain', base_color=OAK_LIGHT)
    shelf = p.material('coffee_shelf', 0.50, relief='oak', diffuse='grain', base_color=OAK_LIGHT)
    brass = p.material('coffee_brass', 0.29, 0.68, base_color=BRASS_HI)
    book = p.material('coffee_book', 0.68, relief='linen')
    page = p.material('coffee_page', 0.80, base_color=CREAM)
    dish = p.material('coffee_dish', 0.22, 0.02)

    # --- Four turned tapered oak legs with brass ferrules (y = 0 .. 0.432) ---
    for sx in (-1, 1):
        for sz in (-1, 1):
            p.taper_leg(wood, OAK, sx * 0.588, 0.0, 0.432, sz * 0.292,
                        r_bot=0.018, r_top=0.029, brass_mat=brass, ferrule_h=0.036,
                        splay=(sx * 0.010, sz * 0.008), count=14)
            # Corner mortised knee block under apron
            b(wood, OAK, sx * 0.588, 0.382, sz * 0.292, 0.056, 0.100, 0.056, 0.007)

    # --- Bevelled breadboard tabletop (top at 0.464 m) + recessed shadow cove ---
    b(wood, OAK_DARK, 0.0, 0.426, 0.0, 1.240, 0.022, 0.640, 0.005)
    b(wood, OAK_LIGHT, 0.0, 0.448, 0.0, 1.318, 0.032, 0.718, 0.010)
    # Breadboard end seams & subtle plank grooves
    for sx in (-1, 1):
        b(wood, OAK_DARK, sx * 0.545, 0.463, 0.0, 0.004, 0.003, 0.696)
    for sz in (-0.16, 0.16):
        b(wood, OAK_DARK, 0.0, 0.463, sz, 1.086, 0.003, 0.004)

    # --- Moulded apron rails with two recessed front drawers & brass cup pulls ---
    b(wood, OAK_DARK, 0.0, 0.376, 0.0, 1.180, 0.088, 0.584, 0.005)  # solid closed under-case
    for sx in (-1, 1):
        b(wood, OAK, sx * 0.586, 0.376, 0.0, 0.030, 0.090, 0.540, 0.006)
        # Framed front drawer face + dark reveal shadow behind + brass cup pull
        dx = sx * 0.278
        b(wood, OAK_DARK, dx, 0.376, 0.285, 0.512, 0.076, 0.016)
        b(wood, OAK_LIGHT, dx, 0.376, 0.299, 0.494, 0.064, 0.018, 0.006)
        b(wood, OAK, dx, 0.376, 0.309, 0.440, 0.040, 0.006, 0.003)
        p.cup_pull(brass, BRASS, dx, 0.378, 0.312, w=0.066, h=0.022, d=0.016)
    # Matching framed rear apron panels (so back view is finished too!)
    for sx in (-1, 1):
        b(wood, OAK, sx * 0.278, 0.376, -0.295, 0.494, 0.064, 0.016, 0.005)

    # --- Slatted framed lower shelf (y = 0.136 .. 0.168) ---
    for sz in (-1, 1):
        b(shelf, OAK_DARK, 0.0, 0.150, sz * 0.286, 1.180, 0.028, 0.036, 0.006)
    for sx in (-1, 1):
        b(shelf, OAK_DARK, sx * 0.576, 0.150, 0.0, 0.036, 0.028, 0.560, 0.006)
    # Solid lower shelf slats (close spacing so it feels substantial and catches light)
    for k in range(6):
        sz = -0.225 + k * 0.090
        b(shelf, OAK if k % 2 == 0 else OAK_LIGHT, 0.0, 0.154, sz, 1.140, 0.018, 0.074, 0.004)
    # Closed thin shadow-rail beneath centre slats for clean underside strength
    b(shelf, OAK_DARK, 0.0, 0.142, 0.0, 1.120, 0.010, 0.480, 0.002)

    # --- Lived-in tabletop & lower-shelf accents (leaving centre clear for Mount="top" items) ---
    # Two art books stacked casually on left side of tabletop
    p.book(book, page, '3a5c63', -0.345, 0.464, 0.045, 0.255, 0.024, 0.188, yaw=0.14)
    p.book(book, page, 'a85f48', -0.328, 0.488, 0.032, 0.215, 0.018, 0.156, yaw=-0.11)
    # Large folio on the lower shelf
    p.book(book, page, '5e735c', 0.240, 0.163, 0.020, 0.275, 0.028, 0.205, yaw=-0.08)
    p.book(book, page, 'b68a4d', 0.255, 0.191, 0.010, 0.220, 0.020, 0.168, yaw=0.18)

    # Shallow turned glazed stoneware catch-all bowl (reaching y = 0.500 m) + small cup & saucer
    p.turned(dish, 'd9ceb8', 0.255, 0.464, -0.085, [
        (0.056, 0.0), (0.062, 0.005), (0.084, 0.016), (0.095, 0.030),
        (0.094, 0.036), (0.086, 0.036), (0.074, 0.020), (0.050, 0.012), (0.004, 0.011),
    ], count=24, shade_lo=0.78)
    # Small sage-glazed teacup resting on a saucer beside the bowl
    p.turned(dish, 'e8e0cf', 0.435, 0.464, 0.065, [
        (0.038, 0.0), (0.056, 0.006), (0.062, 0.012),
        (0.056, 0.013), (0.036, 0.006), (0.003, 0.006),
    ], count=18, shade_lo=0.82)
    p.turned(dish, '587a74', 0.435, 0.470, 0.065, [
        (0.024, 0.0), (0.032, 0.012), (0.035, 0.028), (0.034, 0.030),
        (0.030, 0.030), (0.026, 0.012), (0.003, 0.008),
    ], count=18, shade_lo=0.80)

    path = 'public/models/props/living/coffee-table.glb'
    p.save(path, dict(hearth_status='stylized', hearth_kind='prop', hearth_room='living', hearth_piece='coffee-table'))
    write_contract(
        path, 'art/fittings/living.py', 'furniture', 'living/coffee-table',
        contacts={'floor': [0, 0, 0], 'top': [0, 0.464, 0]},
    )


if __name__ == '__main__':
    table_lamp()
    kit_sofa()
    living_sofa()
    sofa_plain()
    sofa_good()
    sofa_fine()
    armchair()
    coffee_table()
