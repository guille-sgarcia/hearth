"""Dining tables and chairs (Group 2): kit/table, home/table-{plain,good,fine},
dining/dining-chair, and home/chair-{plain,good,fine}.

Run from repo root: python3 -B art/fittings/dining.py
"""
from math import cos, sin, tau, pi
from furn import (
    FurnPiece, write_contract,
    BRASS, BRASS_DARK, BRASS_HI,
    OAK, OAK_LIGHT, OAK_DARK,
    WALNUT, WALNUT_LIGHT, WALNUT_DARK,
    PINE, PINE_LIGHT, PINE_DARK,
    WHITE, CREAM, INK,
)


def kit_table():
    """Ash House & kit dining table (1.12 x 0.760 x 0.70 m, top 0.760 m, 3 mats)."""
    p = FurnPiece('Table.kit')
    b = p.box

    wood = p.material('TableWood', 0.48, relief='oak', diffuse='grain', base_color=OAK_LIGHT)
    dark = p.material('TableDark', 0.50, relief='oak', diffuse='grain', base_color=OAK)
    brass = p.material('Brass', 0.28, 0.70, base_color=BRASS_HI)

    # --- Four turned tapered oak legs with brass ferrules (y = 0 .. 0.720) ---
    for sx in (-1, 1):
        for sz in (-1, 1):
            p.taper_leg(wood, OAK, sx * 0.488, 0.0, 0.720, sz * 0.280,
                        r_bot=0.018, r_top=0.030, brass_mat=brass, ferrule_h=0.040,
                        splay=(sx * 0.012, sz * 0.010), count=18)
            b(wood, OAK, sx * 0.488, 0.672, sz * 0.280, 0.060, 0.104, 0.060, 0.007)
            b(dark, OAK_DARK, sx * 0.452, 0.645, sz * 0.246, 0.042, 0.040, 0.042, 0.005)

    # --- Breadboard bevelled oak tabletop (4 planks + 2 breadboard ends, top at 0.760 m) ---
    b(dark, OAK_DARK, 0.0, 0.718, 0.0, 1.045, 0.020, 0.625, 0.004)
    for k in range(4):
        pz = -0.258 + k * 0.172
        b(wood, OAK_LIGHT if k % 2 == 0 else OAK, 0.0, 0.742, pz, 0.916, 0.036, 0.176, 0.007)
    for sx in (-1, 1):
        b(wood, OAK_LIGHT, sx * 0.506, 0.742, 0.0, 0.106, 0.036, 0.698, 0.010)

    # --- Moulded apron rails with two cutlery drawers on the long sides + brass knobs ---
    for sz in (-1, 1):
        b(dark, OAK_DARK, 0.0, 0.672, sz * 0.278, 0.940, 0.092, 0.030, 0.006)
        b(wood, OAK_LIGHT, 0.0, 0.672, sz * 0.296, 0.360, 0.064, 0.014, 0.005)
        p.knob_pull(brass, BRASS_HI, 0.0, 0.672, sz * 0.303 if sz > 0 else -0.326, r=0.013)
    for sx in (-1, 1):
        b(dark, OAK_DARK, sx * 0.486, 0.672, 0.0, 0.030, 0.092, 0.520, 0.006)
    # Hidden underside stiffening plate (closed bottom)
    b(dark, OAK_DARK, 0.0, 0.706, 0.0, 0.940, 0.018, 0.530)

    path = 'src/building/assets/table.glb'
    p.save(path, dict(hearth_kind='prop'), lead=brass)
    write_contract(
        path, 'art/fittings/dining.py', 'furniture', 'table',
        contacts={'floor': [0, 0, 0], 'top': [0, 0.760, 0]},
    )


def table_plain():
    """Grade 0 Plain table (HomeShelf: 1.10 x 0.70, top 0.750 m, 3000-5950 tris, 2 mats).

    Honest Scandinavian pine farmhouse dining table: plank-bevelled pine top, chamfered
    square-tapered legs, mortised apron rails with dark wood pegs and lower H-stretcher.
    """
    p = FurnPiece('table')
    b = p.box

    pine = p.material('pine_wood', 0.56, relief='oak', diffuse='grain', base_color=PINE_LIGHT)
    peg = p.material('iron_pegs', 0.46, 0.40, base_color='55483c')

    # Four chamfered square pine legs + pegged knee joints & corner braces
    for sx in (-1, 1):
        for sz in (-1, 1):
            b(pine, PINE, sx * 0.470, 0.358, sz * 0.272, 0.056, 0.716, 0.056, 0.009)
            b(peg, '4e4238', sx * 0.470, 0.006, sz * 0.272, 0.048, 0.012, 0.048, 0.003)
            b(peg, '55483c', sx * 0.500, 0.664, sz * 0.272, 0.006, 0.016, 0.016, 0.002)
            b(peg, '55483c', sx * 0.470, 0.664, sz * 0.302, 0.016, 0.016, 0.006, 0.002)
            b(pine, PINE_DARK, sx * 0.435, 0.640, sz * 0.238, 0.046, 0.042, 0.046, 0.005)

    # Plank-built pine tabletop (4 chamfered planks + 2 breadboard ends, top at 0.750 m)
    b(pine, PINE_DARK, 0.0, 0.710, 0.0, 1.020, 0.018, 0.620, 0.004)
    for k in range(4):
        pz = -0.258 + k * 0.172
        b(pine, PINE_LIGHT if k % 2 == 0 else PINE, 0.0, 0.733, pz, 0.906, 0.034, 0.176, 0.006)
    for sx in (-1, 1):
        b(pine, PINE_LIGHT, sx * 0.498, 0.733, 0.0, 0.100, 0.034, 0.696, 0.009)
        for sz in (-0.22, 0.0, 0.22):
            b(peg, '55483c', sx * 0.468, 0.749, sz, 0.012, 0.004, 0.012, 0.001)
    for sz in (-1, 1):
        b(pine, PINE, 0.0, 0.664, sz * 0.272, 0.900, 0.088, 0.030, 0.006)
    for sx in (-1, 1):
        b(pine, PINE, sx * 0.470, 0.664, 0.0, 0.030, 0.088, 0.500, 0.006)
        b(pine, PINE_DARK, sx * 0.470, 0.165, 0.0, 0.034, 0.042, 0.510, 0.006)
        b(peg, '55483c', sx * 0.498, 0.165, 0.0, 0.018, 0.022, 0.024, 0.003)
    # Central H-stretcher beam with pegged ends
    b(pine, PINE, 0.0, 0.165, 0.0, 0.920, 0.042, 0.044, 0.007)
    b(pine, PINE_DARK, 0.0, 0.698, 0.0, 0.910, 0.016, 0.510)  # closed underside

    path = 'public/models/props/home/table-plain.glb'
    p.save(path, {}, max_tris=5950)
    write_contract(
        path, 'art/fittings/dining.py', 'furniture', 'home/table-plain',
        contacts={'floor': [0, 0, 0], 'top': [0, 0.750, 0]},
    )


def table_good():
    """Grade 1 Good table (HomeShelf: 1.42 x 0.84, top 0.755 m, 3000-5950 tris, 4 mats).

    Warm oak dining table with turned tapered legs, brass ferrules, bevelled bullnose top,
    and a draped cream-linen table runner with woven terracotta & sage end stripes.
    """
    p = FurnPiece('table')
    b = p.box

    oak = p.material('oak_wood', 0.48, relief='oak', diffuse='grain', base_color=OAK_LIGHT)
    brass = p.material('brass', 0.28, 0.70, base_color=BRASS_HI)
    runner = p.material('runner_cloth', 0.88, relief='linen', base_color='efe6d4')
    stripe = p.material('runner_stripe_cloth', 0.86, relief='linen', base_color='a85c44')

    # Four turned tapered oak legs with brass ferrules (y = 0 .. 0.714)
    for sx in (-1, 1):
        for sz in (-1, 1):
            p.taper_leg(oak, OAK, sx * 0.618, 0.0, 0.714, sz * 0.340,
                        r_bot=0.018, r_top=0.031, brass_mat=brass, ferrule_h=0.042,
                        splay=(sx * 0.014, sz * 0.012), count=14)
            b(oak, OAK, sx * 0.618, 0.665, sz * 0.340, 0.062, 0.098, 0.062, 0.007)

    # Moulded oak tabletop (4 planks + 2 breadboard ends, top at 0.750 m) + shadow cove + apron rails
    b(oak, OAK_DARK, 0.0, 0.710, 0.0, 1.340, 0.020, 0.760, 0.004)
    for k in range(4):
        pz = -0.312 + k * 0.208
        b(oak, OAK_LIGHT if k % 2 == 0 else OAK, 0.0, 0.733, pz, 1.204, 0.034, 0.212, 0.007)
    for sx in (-1, 1):
        b(oak, OAK_LIGHT, sx * 0.652, 0.733, 0.0, 0.112, 0.034, 0.836, 0.011)
    for sz in (-1, 1):
        b(oak, OAK_DARK, 0.0, 0.664, sz * 0.338, 1.200, 0.090, 0.030, 0.006)
    for sx in (-1, 1):
        b(oak, OAK_DARK, sx * 0.616, 0.664, 0.0, 0.030, 0.090, 0.640, 0.006)
    b(oak, OAK_DARK, 0.0, 0.698, 0.0, 1.200, 0.016, 0.640)

    # Draped woven linen table runner (along X, hanging gracefully 15 cm over both ends!)
    b(runner, 'efe6d4', 0.0, 0.7525, 0.0, 1.422, 0.006, 0.340, 0.0025)
    for sx in (-1, 1):
        # Soft hanging end drape at x = ±0.711
        b(runner, 'e4d9c3', sx * 0.711, 0.668, 0.0, 0.008, 0.168, 0.340, 0.003)
        # Woven terracotta accent stripes near both hanging ends + across top ends
        for yy in (0.608, 0.630):
            b(stripe, 'a85c44', sx * 0.714, yy, 0.0, 0.006, 0.011, 0.338, 0.002)
        b(stripe, 'a85c44', sx * 0.575, 0.754, 0.0, 0.022, 0.004, 0.338)
        b(stripe, '628278', sx * 0.535, 0.754, 0.0, 0.012, 0.004, 0.338)

    path = 'public/models/props/home/table-good.glb'
    p.save(path, {}, max_tris=5950)
    write_contract(
        path, 'art/fittings/dining.py', 'furniture', 'home/table-good',
        contacts={'floor': [0, 0, 0], 'top': [0, 0.755, 0]},
    )


def table_fine():
    """Grade 2 Fine table (HomeShelf: 1.70 x 0.94, top 0.752 m, 3000-5950 tris, 3 mats).

    Heirloom dark walnut double-pedestal dining table: chamfered mitered top with warm
    inlay border & brass bead trim, twin turned walnut urn pedestals on splayed feet with
    brass sabots, joined by a carved walnut stretcher beam.
    """
    p = FurnPiece('table')
    b = p.box

    walnut = p.material('walnut_wood', 0.36, relief='oak', diffuse='grain', base_color=WALNUT_LIGHT)
    inlay = p.material('inlay_wood', 0.40, relief='oak', diffuse='grain', base_color='b67d50')
    brass = p.material('brass', 0.25, 0.76, base_color=BRASS_HI)

    # --- Grand chamfered walnut tabletop (top at 0.752 m) with inlaid light-wood border & brass trim ---
    b(walnut, WALNUT_DARK, 0.0, 0.706, 0.0, 1.600, 0.026, 0.840, 0.007)
    b(walnut, WALNUT, 0.0, 0.733, 0.0, 1.696, 0.038, 0.936, 0.014)
    # Recessed lighter burled-walnut inlay centre frame on tabletop
    b(inlay, 'a66d44', 0.0, 0.7505, 0.0, 1.460, 0.004, 0.710, 0.0015)
    b(walnut, WALNUT_LIGHT, 0.0, 0.7512, 0.0, 1.410, 0.003, 0.660, 0.001)
    # Perimeter brass inlay bead tucked under the bevelled top edge
    p.welt_loop(brass, BRASS_HI, 0.0, 0.718, 0.0, 1.656, 0.0, 0.896, r_corner=0.020, r_tube=0.0045, segs=2, count=5)

    # --- Moulded recessed apron + twin turned walnut urn pedestals + splayed brass-shod feet ---
    b(walnut, WALNUT_DARK, 0.0, 0.660, 0.0, 1.420, 0.072, 0.660, 0.008)
    for sx in (-1, 1):
        px = sx * 0.485
        # Turned baluster pedestal column (y = 0.09 .. 0.65)
        p.turned(walnut, WALNUT, px, 0.090, 0.0, [
            (0.088, 0.0), (0.094, 0.025), (0.072, 0.070), (0.056, 0.140),
            (0.078, 0.235), (0.084, 0.290), (0.068, 0.365), (0.048, 0.445),
            (0.060, 0.505), (0.092, 0.555),
        ], count=22, shade_lo=0.76)
        # Brass collar rings around pedestal waist & neck
        for yy, rad in ((0.225, 0.060), (0.535, 0.052)):
            p.turned(brass, BRASS_HI, px, yy, 0.0, [
                (rad - 0.003, 0.0), (rad + 0.004, 0.009), (rad - 0.003, 0.018),
            ], count=18, shade_lo=0.82, close_bottom=False, close_top=False)
        # Four splayed arched feet per pedestal with brass sabots resting on y = 0
        for sz in (-1, 1):
            for fx in (-1, 1):
                p.taper_leg(walnut, WALNUT_DARK, px + fx * 0.035, 0.0, 0.118, sz * 0.045,
                            r_bot=0.018, r_top=0.030, brass_mat=brass, ferrule_h=0.036,
                            splay=(fx * 0.135, sz * 0.265), count=10)
    # Sculpted central walnut stretcher joining both pedestals
    b(walnut, WALNUT_DARK, 0.0, 0.135, 0.0, 0.940, 0.052, 0.076, 0.010)
    p.tube(brass, BRASS_HI, [(-0.40, 0.162, 0.0), (0.40, 0.162, 0.0)], r=0.005, count=5)

    path = 'public/models/props/home/table-fine.glb'
    p.save(path, {}, max_tris=5950)
    write_contract(
        path, 'art/fittings/dining.py', 'furniture', 'home/table-fine',
        contacts={'floor': [0, 0, 0], 'top': [0, 0.752, 0]},
    )


def dining_chair():
    """Ash House Marlow two-tone dining chair (0.46 x 0.935 x 0.47 m, seat 0.460 m, 3 mats)."""
    p = FurnPiece('dining-chair')
    b = p.box

    walnut = p.material('Walnut', 0.44, relief='oak', diffuse='grain', base_color=WALNUT_LIGHT)
    oak = p.material('Oak', 0.48, relief='oak', diffuse='grain', base_color=OAK_LIGHT)
    brass = p.material('Brass', 0.28, 0.70, base_color=BRASS_HI)

    # --- Four turned splayed walnut legs with brass ferrules (y = 0 .. 0.435) ---
    for sx in (-1, 1):
        p.taper_leg(walnut, WALNUT, sx * 0.175, 0.0, 0.432, 0.168,
                    r_bot=0.014, r_top=0.022, brass_mat=brass, ferrule_h=0.032,
                    splay=(sx * 0.014, 0.016), count=14)
        p.taper_leg(walnut, WALNUT, sx * 0.175, 0.0, 0.432, -0.175,
                    r_bot=0.014, r_top=0.022, brass_mat=brass, ferrule_h=0.032,
                    splay=(sx * 0.014, -0.022), count=14)
        # Side leg stretchers
        p.tube(walnut, WALNUT_DARK, [
            (sx * 0.184, 0.170, 0.176), (sx * 0.184, 0.170, -0.188),
        ], r=0.011, count=8)
    # Cross H-stretcher + seat apron rails
    p.tube(walnut, WALNUT_DARK, [(-0.184, 0.170, -0.010), (0.184, 0.170, -0.010)], r=0.011, count=8)
    b(walnut, WALNUT_DARK, 0.0, 0.410, 0.0, 0.365, 0.044, 0.355, 0.006)

    # --- Contoured bevelled warm oak saddle seat (top at 0.460 m) ---
    p.cushion(oak, OAK_LIGHT, 0.0, 0.445, 0.005, 0.448, 0.038, 0.422,
              nu=18, nv=16, nw=4, dent=0.009, crown=0.004, crease=0.0,
              seed=0.0, seam_shade=0.86)

    # --- Swept walnut backrest stiles, 4 turned oak spindles & curved crest rail ---
    for sx in (-1, 1):
        p.tube(walnut, WALNUT, [
            (sx * 0.176, 0.430, -0.176), (sx * 0.184, 0.590, -0.200),
            (sx * 0.194, 0.760, -0.222), (sx * 0.202, 0.915, -0.238),
        ], r=0.017, count=12)
        p.turned(walnut, WALNUT_LIGHT, sx * 0.202, 0.905, -0.238, [
            (0.017, 0.0), (0.016, 0.014), (0.010, 0.025), (0.002, 0.029),
        ], count=12, shade_lo=0.86)
    # Lower backrest rail + 4 turned oak vertical spindles
    p.tube(walnut, WALNUT_DARK, [(-0.184, 0.545, -0.194), (0.184, 0.545, -0.194)], r=0.012, count=8)
    for k in range(4):
        sx = -0.114 + k * 0.076
        p.tube(oak, OAK, [
            (sx, 0.545, -0.194), (sx * 1.03, 0.705, -0.214), (sx * 1.06, 0.870, -0.230),
        ], r=0.0085, count=10)
    # Curved bevelled walnut crest rail crowning the chair (y = 0.855 .. 0.935)
    b(walnut, WALNUT_LIGHT, 0.0, 0.892, -0.232, 0.430, 0.078, 0.032, 0.011)

    path = 'public/models/props/dining/dining-chair.glb'
    p.save(path, dict(hearth_status='stylized', hearth_kind='dining', hearth_set='marlow'))
    write_contract(
        path, 'art/fittings/dining.py', 'furniture', 'dining/dining-chair',
        contacts={'floor': [0, 0, 0], 'seat': [0, 0.460, 0.01]},
    )


def chair_plain():
    """Grade 0 Plain chair (HomeShelf: 0.45 x 0.45, 3000-5950 tris, 2 mats).

    Honest Shaker pine ladder-back chair: chamfered tapered legs, perimeter stretchers,
    contoured bevelled pine seat (0.458 m), and 3 curved horizontal ladder slats.
    """
    p = FurnPiece('chair')
    b = p.box

    pine = p.material('pine_wood', 0.56, relief='oak', diffuse='grain', base_color=PINE_LIGHT)
    peg = p.material('peg_wood', 0.54, relief='oak', diffuse='grain', base_color=PINE_DARK)

    # Four chamfered pine legs + tall back stiles with turned Shaker acorn finials
    for sx in (-1, 1):
        b(pine, PINE, sx * 0.172, 0.215, 0.162, 0.038, 0.430, 0.038, 0.007)
        b(pine, PINE, sx * 0.172, 0.425, -0.172, 0.040, 0.850, 0.040, 0.008)
        p.turned(pine, PINE_LIGHT, sx * 0.172, 0.848, -0.172, [
            (0.018, 0.0), (0.012, 0.008), (0.017, 0.020), (0.010, 0.030), (0.002, 0.034),
        ], count=12, shade_lo=0.84)
        b(peg, PINE_DARK, sx * 0.172, 0.165, -0.005, 0.022, 0.028, 0.320, 0.005)
        b(peg, PINE_DARK, sx * 0.172, 0.255, -0.005, 0.018, 0.022, 0.320, 0.004)
        b(peg, PINE_DARK, sx * 0.172, 0.005, 0.162, 0.032, 0.010, 0.032, 0.002)
        b(peg, PINE_DARK, sx * 0.172, 0.005, -0.172, 0.032, 0.010, 0.032, 0.002)
    # Front & rear stretchers + seat frame apron
    b(peg, PINE_DARK, 0.0, 0.165, 0.162, 0.330, 0.028, 0.022, 0.005)
    b(peg, PINE_DARK, 0.0, 0.165, -0.172, 0.330, 0.028, 0.022, 0.005)
    b(pine, PINE_DARK, 0.0, 0.410, -0.005, 0.350, 0.044, 0.340, 0.006)
    # Contoured bevelled pine saddle seat (top 0.458 m)
    p.cushion(pine, PINE_LIGHT, 0.0, 0.442, 0.0, 0.422, 0.038, 0.395,
              nu=16, nv=14, nw=4, dent=0.009, crown=0.004, crease=0.0,
              seed=0.0, seam_shade=0.86)
    # Three bevelled horizontal Shaker ladder slats with mortise pegs
    for yy, hh in ((0.575, 0.058), (0.690, 0.064), (0.810, 0.074)):
        b(pine, PINE_LIGHT if yy > 0.8 else PINE, 0.0, yy, -0.174, 0.336, hh, 0.024, 0.007)
        for sx in (-1, 1):
            b(peg, PINE_DARK, sx * 0.172, yy, -0.151, 0.010, 0.010, 0.005, 0.002)

    path = 'public/models/props/home/chair-plain.glb'
    p.save(path, {}, max_tris=5950)
    write_contract(
        path, 'art/fittings/dining.py', 'furniture', 'home/chair-plain',
        contacts={'floor': [0, 0, 0], 'seat': [0, 0.458, 0.0]},
    )


def chair_good():
    """Grade 1 Good chair (HomeShelf: 0.46 x 0.50, 3000-5950 tris, 3 mats).

    Turned warm oak spindle-back dining chair with brass front ferrules, sculpted curved
    crest rail, 5 turned back spindles, and a plump piped sage-linen seat cushion (0.462 m).
    """
    p = FurnPiece('chair')
    b = p.box

    oak = p.material('oak_wood', 0.48, relief='oak', diffuse='grain', base_color=OAK_LIGHT)
    pad = p.material('pad_cloth', 0.88, relief='linen', base_color='6c877b')
    brass = p.material('brass', 0.28, 0.70, base_color=BRASS_HI)

    # Four splayed turned oak legs with brass front ferrules
    for sx in (-1, 1):
        p.taper_leg(oak, OAK, sx * 0.176, 0.0, 0.420, 0.172,
                    r_bot=0.014, r_top=0.022, brass_mat=brass, ferrule_h=0.032,
                    splay=(sx * 0.014, 0.016), count=16)
        p.taper_leg(oak, OAK, sx * 0.176, 0.0, 0.420, -0.176,
                    r_bot=0.014, r_top=0.022, brass_mat=brass, ferrule_h=0.032,
                    splay=(sx * 0.014, -0.024), count=16)
        p.tube(oak, OAK_DARK, [(sx * 0.184, 0.165, 0.178), (sx * 0.184, 0.165, -0.190)], r=0.010, count=9)
    p.tube(oak, OAK_DARK, [(-0.184, 0.165, -0.008), (0.184, 0.165, -0.008)], r=0.010, count=9)
    # Framed oak seat base
    b(oak, OAK_DARK, 0.0, 0.405, 0.0, 0.395, 0.044, 0.388, 0.008)

    # Plump piped sage-linen seat pad (top 0.462 m)
    p.cushion(pad, '6c877b', 0.0, 0.440, 0.006, 0.432, 0.056, 0.402,
              nu=16, nv=14, nw=4, dent=0.010, crown=0.011, crease=0.0025,
              seed=2.2, seam_shade=0.80)
    p.welt_loop(pad, '4e685c', 0.0, 0.440, 0.006, 0.426, 0.020, 0.396,
                r_corner=0.036, r_tube=0.005, segs=3, count=6)

    # Swept oak back stiles, 5 turned spindles & curved oak crest rail (y = 0.42 .. 0.94)
    for sx in (-1, 1):
        p.tube(oak, OAK, [
            (sx * 0.176, 0.420, -0.176), (sx * 0.186, 0.620, -0.212),
            (sx * 0.198, 0.800, -0.244), (sx * 0.204, 0.922, -0.262),
        ], r=0.016, count=12)
        p.turned(oak, OAK_LIGHT, sx * 0.204, 0.918, -0.262, [
            (0.016, 0.0), (0.015, 0.012), (0.009, 0.022), (0.002, 0.026),
        ], count=12, shade_lo=0.84)
    p.tube(oak, OAK_DARK, [(-0.184, 0.540, -0.198), (0.184, 0.540, -0.198)], r=0.011, count=9)
    for k in range(5):
        sx = -0.132 + k * 0.066
        p.tube(oak, OAK_LIGHT, [
            (sx, 0.540, -0.198), (sx * 1.03, 0.720, -0.228), (sx * 1.06, 0.885, -0.254),
        ], r=0.0085, count=10)
    b(oak, OAK_LIGHT, 0.0, 0.902, -0.258, 0.436, 0.074, 0.032, 0.012)

    path = 'public/models/props/home/chair-good.glb'
    p.save(path, {}, max_tris=5950)
    write_contract(
        path, 'art/fittings/dining.py', 'furniture', 'home/chair-good',
        contacts={'floor': [0, 0, 0], 'seat': [0, 0.462, 0.01]},
    )


def chair_fine():
    """Grade 2 Fine chair (HomeShelf: 0.48 x 0.52, 3000-5950 tris, 4 mats).

    Carved dark walnut heirloom dining chair with brass sabots, sculpted walnut backrest
    frame, deep button-tufted emerald-velvet upholstered back and lush piped velvet seat (0.465 m).
    """
    p = FurnPiece('chair')
    b, c = p.box, p.disc

    walnut = p.material('walnut_wood', 0.36, relief='oak', diffuse='grain', base_color=WALNUT_LIGHT)
    brass = p.material('brass', 0.26, 0.76, base_color=BRASS_HI)
    seat = p.material('seat_cloth', 0.82, relief='linen', base_color='326a68')
    back = p.material('back_cloth', 0.82, relief='linen', base_color='2d615f')

    # Four splayed turned walnut legs with tall brass sabots
    for sx in (-1, 1):
        p.taper_leg(walnut, WALNUT, sx * 0.184, 0.0, 0.415, 0.180,
                    r_bot=0.014, r_top=0.023, brass_mat=brass, ferrule_h=0.044,
                    splay=(sx * 0.016, 0.018), count=14)
        p.taper_leg(walnut, WALNUT, sx * 0.184, 0.0, 0.415, -0.182,
                    r_bot=0.014, r_top=0.023, brass_mat=brass, ferrule_h=0.044,
                    splay=(sx * 0.016, -0.032), count=14)
    # Moulded walnut seat rail + brass front accent strip
    b(walnut, WALNUT_DARK, 0.0, 0.398, 0.0, 0.422, 0.050, 0.415, 0.009)
    p.tube(brass, BRASS_HI, [(-0.185, 0.395, 0.210), (0.185, 0.395, 0.210)], r=0.0045, count=6)

    # Lush deep velvet seat cushion with sit-dent & welt piping (top 0.465 m)
    p.cushion(seat, '326a68', 0.0, 0.438, 0.008, 0.448, 0.068, 0.425,
              nu=15, nv=12, nw=4, dent=0.012, crown=0.014, crease=0.003,
              seed=3.3, seam_shade=0.76)
    p.welt_loop(back, '204c4b', 0.0, 0.438, 0.008, 0.440, 0.024, 0.418,
                r_corner=0.036, r_tube=0.005, segs=3, count=5)

    # Sculpted walnut side stiles & arched crest rail framing an upholstered velvet backrest
    for sx in (-1, 1):
        p.tube(walnut, WALNUT, [
            (sx * 0.186, 0.415, -0.182), (sx * 0.196, 0.625, -0.228),
            (sx * 0.204, 0.820, -0.268), (sx * 0.196, 0.960, -0.292),
        ], r=0.018, count=12)
    b(walnut, WALNUT_LIGHT, 0.0, 0.962, -0.290, 0.424, 0.056, 0.038, 0.014)
    # Brass medallion accent at center of walnut crest + corner rosettes
    c(brass, BRASS_HI, 0.0, 0.964, -0.269, 0.014, 0.006, 12)
    for sx in (-1, 1):
        c(brass, BRASS, sx * 0.196, 0.962, -0.270, 0.010, 0.005, 10)
    # Upholstered button-tufted velvet backrest pad with perimeter welt piping
    p.cushion(back, '2d615f', 0.0, 0.745, -0.244, 0.368, 0.062, 0.388,
              nu=14, nv=12, nw=4, dent=0.004, crown=0.013, crease=0.0025,
              tilt=1.38, seed=7.1, seam_shade=0.76,
              tufts=[(-0.26, -0.20, 0.012), (0.26, -0.20, 0.012), (0.0, 0.18, 0.012)])
    p.welt_loop(back, '1d4544', 0.0, 0.745, -0.244, 0.362, 0.022, 0.382,
                r_corner=0.032, r_tube=0.0048, tilt=1.38, segs=2, count=5)

    path = 'public/models/props/home/chair-fine.glb'
    p.save(path, {}, max_tris=5950)
    write_contract(
        path, 'art/fittings/dining.py', 'furniture', 'home/chair-fine',
        contacts={'floor': [0, 0, 0], 'seat': [0, 0.465, 0.01]},
    )


if __name__ == '__main__':
    kit_table()
    table_plain()
    table_good()
    table_fine()
    dining_chair()
    chair_plain()
    chair_good()
    chair_fine()
