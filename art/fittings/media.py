"""Televisions & media consoles (Group 2): kit/television, living/television,
and graded HomeShelf tv-plain, tv-good, tv-fine.

Run from repo root: python3 -B art/fittings/media.py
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

BEZEL = '283036'
BEZEL_HI = '3c464e'
SCREEN = '1d2a34'
MARBLE = 'ece7dd'
STEEL = 'bcc6cc'


def kit_television():
    """Lane & kit television on mid-century walnut console (0.92 x 0.90 x 0.32 m, +Z front, 5 mats)."""
    p = FurnPiece('Television')
    b, c = p.box, p.disc

    walnut = p.material('WarmWalnut', 0.45, relief='oak', diffuse='grain', base_color=WALNUT_LIGHT)
    stand = p.material('WarmStand', 0.34, 0.55, base_color='626b72')
    bezel = p.material('DarkBezel', 0.32, 0.15, base_color=BEZEL_HI)
    screen = p.material('WarmPicture', 0.14, 0.08, emissive=(0.06, 0.08, 0.10), base_color='2a3c4a')
    brass = p.material('Brass', 0.28, 0.70, base_color=BRASS_HI)

    # --- Four splayed turned walnut legs with brass ferrules (y = 0 .. 0.155) ---
    for sx in (-1, 1):
        for sz in (-1, 1):
            p.taper_leg(walnut, WALNUT, sx * 0.395, 0.0, 0.155, sz * 0.112,
                        r_bot=0.014, r_top=0.022, brass_mat=brass, ferrule_h=0.032,
                        splay=(sx * 0.014, sz * 0.010), count=14)

    # --- Mid-century walnut media console (y = 0.150 .. 0.428) ---
    b(walnut, WALNUT_DARK, 0.0, 0.286, -0.008, 0.880, 0.256, 0.270, 0.008)
    b(walnut, WALNUT_LIGHT, 0.0, 0.414, -0.006, 0.916, 0.028, 0.292, 0.008)
    b(walnut, WALNUT, 0.0, 0.160, -0.006, 0.896, 0.024, 0.280, 0.006)
    # Recessed dark front cabinet cavity with left slatted door, center media cubby & right drawer
    b(bezel, '1a2024', 0.0, 0.286, 0.118, 0.836, 0.214, 0.024)
    # Left & right bevelled cabinet doors with brass knobs + subtle vertical flutes
    for s in (-1, 1):
        dx = s * 0.285
        b(walnut, WALNUT_LIGHT, dx, 0.286, 0.132, 0.260, 0.198, 0.016, 0.005)
        for k in range(3):
            b(walnut, WALNUT_DARK, dx + (k - 1) * 0.058, 0.286, 0.140, 0.008, 0.168, 0.004)
        p.knob_pull(brass, BRASS_HI, dx - s * 0.092, 0.286, 0.140, r=0.010)
    # Center open receiver shelf + slim audio/media box with brass dial
    b(walnut, WALNUT, 0.0, 0.286, 0.068, 0.270, 0.018, 0.130, 0.004)
    b(bezel, BEZEL_HI, 0.0, 0.222, 0.106, 0.236, 0.056, 0.050, 0.006)
    c(brass, BRASS_HI, 0.082, 0.222, 0.131, 0.012, 0.008, 12)
    for k in range(3):
        c(stand, STEEL, -0.082 + k * 0.026, 0.222, 0.131, 0.006, 0.005, 8)

    # --- Pedestal TV stand + slim bevelled television screen (y = 0.428 .. 0.900) ---
    b(stand, '555e65', 0.0, 0.436, -0.010, 0.340, 0.016, 0.150, 0.006)
    b(stand, '495259', 0.0, 0.478, -0.032, 0.088, 0.078, 0.036, 0.007)
    # Rear electronics housing & ventilation louver panel
    b(bezel, BEZEL, 0.0, 0.672, -0.044, 0.720, 0.340, 0.040, 0.012)
    for k in range(5):
        b(bezel, '1a2024', 0.0, 0.740 + k * 0.016, -0.064, 0.420, 0.006, 0.004)
    # Crisp bevelled outer bezel frame + recessed glossy dark screen facing +Z
    b(bezel, BEZEL_HI, 0.0, 0.684, -0.008, 0.864, 0.432, 0.034, 0.010)
    b(screen, '2a3c4a', 0.0, 0.688, 0.010, 0.816, 0.386, 0.006, 0.002)
    # Subtle lower speaker bar & warm standby LED
    b(stand, '4a5258', 0.0, 0.478, 0.011, 0.760, 0.016, 0.008, 0.003)
    c(brass, BRASS_HI, 0.375, 0.478, 0.015, 0.005, 0.003, 8)

    path = 'src/building/assets/television.glb'
    p.save(path, dict(hearth_kind='prop'))
    write_contract(
        path, 'art/fittings/media.py', 'furniture', 'television',
        contacts={'floor': [0, 0, 0], 'screen': [0, 0.688, 0.013]},
    )


def living_television():
    """Modern living-room oak media bench & wide thin-bezel TV (1.16 x 0.814 x 0.26 m, 4 mats)."""
    p = FurnPiece('television')
    b = p.box

    wood = p.material('tv_wood', 0.48, relief='oak', diffuse='grain', base_color=OAK_LIGHT)
    bezel = p.material('tv_bezel', 0.30, 0.18, base_color=BEZEL_HI)
    screen = p.material('tv_screen', 0.14, 0.08, emissive=(0.06, 0.08, 0.10), base_color='2a3c4a')
    brass = p.material('tv_brass', 0.28, 0.70, base_color=BRASS_HI)

    # Four splayed turned oak legs with brass ferrules (y = 0 .. 0.125)
    for sx in (-1, 1):
        for sz in (-1, 1):
            p.taper_leg(wood, OAK, sx * 0.515, 0.0, 0.125, sz * 0.086,
                        r_bot=0.013, r_top=0.020, brass_mat=brass, ferrule_h=0.030,
                        splay=(sx * 0.012, sz * 0.008), count=12)

    # Low wide oak media bench with framed side panels, two recessed drawers & brass cup pulls
    b(wood, OAK_DARK, 0.0, 0.220, -0.008, 1.120, 0.188, 0.220, 0.008)
    b(wood, OAK_LIGHT, 0.0, 0.312, -0.006, 1.156, 0.026, 0.240, 0.008)
    b(wood, OAK, 0.0, 0.134, -0.006, 1.132, 0.020, 0.228, 0.005)
    for s in (-1, 1):
        b(wood, OAK, s * 0.562, 0.220, -0.008, 0.012, 0.136, 0.172, 0.004)  # side panel bead
        dx = s * 0.365
        b(wood, OAK_DARK, dx, 0.218, 0.098, 0.355, 0.152, 0.016)
        b(wood, OAK_LIGHT, dx, 0.218, 0.108, 0.340, 0.138, 0.016, 0.005)
        b(wood, OAK, dx, 0.218, 0.117, 0.285, 0.092, 0.006, 0.003)
        p.cup_pull(brass, BRASS_HI, dx, 0.222, 0.120, w=0.062, h=0.020, d=0.012)
    # Center open soundbar / player shelf with media box & brass dial
    b(bezel, '1c2226', 0.0, 0.218, 0.096, 0.336, 0.148, 0.024)
    b(wood, OAK, 0.0, 0.220, 0.052, 0.330, 0.016, 0.100, 0.003)
    b(bezel, BEZEL_HI, 0.0, 0.172, 0.082, 0.260, 0.038, 0.060, 0.005)
    p.disc(brass, BRASS_HI, 0.095, 0.172, 0.112, 0.010, 0.006, 10)
    b(bezel, BEZEL_HI, 0.0, 0.336, 0.056, 0.560, 0.030, 0.044, 0.009)  # sleek soundbar
    for k in range(3):
        b(bezel, '1c2226', 0.0, 0.330 + k * 0.006, 0.078, 0.500, 0.003, 0.003)

    # Twin angled metal TV feet + wide thin-bezel screen + rear vent louvers (y = 0.325 .. 0.814)
    for s in (-1, 1):
        b(bezel, BEZEL_HI, s * 0.320, 0.358, -0.022, 0.022, 0.066, 0.135, 0.006)
        b(brass, BRASS, s * 0.320, 0.328, -0.022, 0.028, 0.008, 0.140, 0.003)
    b(bezel, BEZEL, 0.0, 0.585, -0.040, 0.920, 0.370, 0.034, 0.012)
    for k in range(4):
        b(bezel, '1a2024', 0.0, 0.650 + k * 0.018, -0.058, 0.520, 0.006, 0.004)
    b(bezel, BEZEL_HI, 0.0, 0.594, -0.012, 1.070, 0.440, 0.026, 0.008)
    b(screen, '2a3c4a', 0.0, 0.596, 0.003, 1.028, 0.402, 0.006, 0.002)

    path = 'public/models/props/living/television.glb'
    p.save(path, dict(hearth_status='stylized', hearth_kind='prop', hearth_room='living', hearth_piece='television'))
    write_contract(
        path, 'art/fittings/media.py', 'furniture', 'living/television',
        contacts={'floor': [0, 0, 0], 'screen': [0, 0.596, 0.006]},
    )


def tv_plain():
    """Grade 0 Plain television (HomeShelf: 0.68 x 0.44, 3000-5950 tris, 6 mats).

    Retro portable tangerine-case CRT television with curved ivory bezel, rotary dials,
    steel rabbit-ear antennas on an honest pine stand with a magazine on the lower shelf.
    """
    p = FurnPiece('tv')
    b, c = p.box, p.disc

    pine = p.material('pine_wood', 0.56, relief='oak', diffuse='grain', base_color=PINE_LIGHT)
    case = p.material('tangerine_case', 0.34, 0.04, base_color='d46b42')
    ivory = p.material('ivory_face', 0.38, 0.02, base_color='efe6d2')
    glass = p.material('dark_glass', 0.14, 0.08, emissive=(0.05, 0.07, 0.08), base_color='293842')
    steel = p.material('steel', 0.28, 0.72, base_color=STEEL)
    mag = p.material('magazine', 0.72, relief='linen')

    # --- Honest pine TV stand with pegged rails & lower shelf (y = 0 .. 0.545) ---
    for sx in (-1, 1):
        for sz in (-1, 1):
            b(pine, PINE, sx * 0.285, 0.265, sz * 0.165, 0.042, 0.530, 0.042, 0.007)
            c(steel, '424a50', sx * 0.285, 0.0, sz * 0.165, 0.018, 0.012, 10, True)
        b(pine, PINE_DARK, sx * 0.285, 0.492, 0.0, 0.024, 0.052, 0.310, 0.005)
        b(pine, PINE_DARK, sx * 0.285, 0.175, 0.0, 0.024, 0.026, 0.310, 0.004)
    b(pine, PINE_DARK, 0.0, 0.514, 0.0, 0.600, 0.014, 0.355, 0.004)
    b(pine, PINE_LIGHT, 0.0, 0.532, 0.0, 0.656, 0.028, 0.408, 0.008)
    b(pine, PINE, 0.0, 0.175, 0.0, 0.608, 0.022, 0.358, 0.006)
    for sz in (-1, 1):
        b(pine, PINE_DARK, 0.0, 0.492, sz * 0.165, 0.550, 0.052, 0.024, 0.005)
    # Magazine & folded TV guide resting on the lower shelf
    p.box_rot_y(mag, '3b6472', -0.06, 0.192, 0.01, 0.220, 0.010, 0.165, 0.003, yaw=0.14)
    p.box_rot_y(mag, 'e4c578', 0.04, 0.200, -0.01, 0.175, 0.008, 0.135, 0.003, yaw=-0.22)
    p.box_rot_y(mag, 'a95645', 0.17, 0.192, 0.04, 0.145, 0.012, 0.115, 0.003, yaw=0.35)

    # --- Retro tangerine CRT television shell (y = 0.546 .. 0.960) ---
    for sx in (-1, 1):
        for sz in (-1, 1):
            c(steel, '424a50', sx * 0.22, 0.546, sz * 0.13, 0.024, 0.014, 12, True)
    # Rounded rear CRT housing + cooling louvers + tangerine main shell + side grips
    b(case, 'bd5b35', 0.0, 0.745, -0.085, 0.480, 0.320, 0.180, 0.036)
    for k in range(4):
        b(steel, '3c464c', 0.0, 0.790 + k * 0.018, -0.176, 0.260, 0.006, 0.004)
    b(case, 'd46b42', 0.0, 0.752, 0.025, 0.576, 0.392, 0.265, 0.032)
    # Chrome top carry handle & recessed ivory front face + rounded CRT screen
    p.tube(steel, STEEL, [
        (-0.14, 0.946, 0.03), (-0.13, 0.985, 0.03), (0.13, 0.985, 0.03), (0.14, 0.946, 0.03),
    ], r=0.008, count=8)
    b(ivory, 'efe6d2', 0.0, 0.752, 0.156, 0.532, 0.348, 0.024, 0.014)
    b(glass, '293842', -0.052, 0.756, 0.169, 0.378, 0.296, 0.014, 0.012)
    # Right-hand control strip: two rotary tuning knobs + power button + speaker grille slits
    for yy in (0.858, 0.790):
        c(steel, '485258', 0.194, yy, 0.168, 0.024, 0.014, 16)
        c(ivory, 'f6f0e0', 0.194, yy, 0.182, 0.015, 0.005, 14)
        b(steel, '2c3438', 0.194, yy, 0.188, 0.004, 0.022, 0.003)
    c(case, 'a84528', 0.194, 0.742, 0.168, 0.011, 0.010, 10)
    for k in range(6):
        b(steel, '3c464c', 0.194, 0.610 + k * 0.020, 0.169, 0.072, 0.007, 0.004)
    # Twin steel rabbit-ear antennas crowning the set (y = 0.945 .. 1.130)
    c(steel, '4e585f', 0.0, 0.946, -0.030, 0.036, 0.016, 16, True)
    for s in (-1, 1):
        p.tube(steel, STEEL, [
            (s * 0.016, 0.960, -0.030), (s * 0.195, 1.122, -0.040),
        ], r=0.004, count=8)
        c(steel, STEEL, s * 0.195, 1.122, -0.040, 0.009, 0.009, 10, True)

    path = 'public/models/props/home/tv-plain.glb'
    p.save(path, {}, max_tris=5950)
    write_contract(
        path, 'art/fittings/media.py', 'furniture', 'home/tv-plain',
        contacts={'floor': [0, 0, 0], 'screen': [-0.052, 0.756, 0.176]},
    )


def tv_good():
    """Grade 1 Good television (HomeShelf: 1.24 x 0.44, 3000-5950 tris, 6 mats).

    Warm oak credenza with two bevelled drawers, brass cup pulls, books and a small potted
    plant beside a sleek bevelled flatscreen television.
    """
    p = FurnPiece('tv')
    b = p.box

    oak = p.material('oak_wood', 0.48, relief='oak', diffuse='grain', base_color=OAK_LIGHT)
    brass = p.material('brass', 0.28, 0.70, base_color=BRASS_HI)
    enamel = p.material('black_enamel', 0.30, 0.18, base_color=BEZEL_HI)
    glass = p.material('dark_glass', 0.14, 0.08, emissive=(0.06, 0.08, 0.10), base_color='2a3c4a')
    books = p.material('book_cover_blue', 0.72, relief='linen')
    leaf = p.material('leaf', 0.70, base_color='5c8056')

    # --- Four splayed turned oak legs with brass ferrules (y = 0 .. 0.16) ---
    for sx in (-1, 1):
        for sz in (-1, 1):
            p.taper_leg(oak, OAK, sx * 0.545, 0.0, 0.162, sz * 0.155,
                        r_bot=0.015, r_top=0.023, brass_mat=brass, ferrule_h=0.034,
                        splay=(sx * 0.014, sz * 0.010), count=10)

    # --- Framed oak credenza (y = 0.158 .. 0.520) ---
    b(oak, OAK_DARK, 0.0, 0.335, 0.0, 1.190, 0.335, 0.388, 0.008)
    b(oak, OAK_LIGHT, 0.0, 0.506, 0.0, 1.236, 0.030, 0.418, 0.009)
    # Two bevelled drawers on left & right + open center shelf with books
    for s in (-1, 1):
        dx = s * 0.388
        b(oak, OAK_DARK, dx, 0.335, 0.185, 0.378, 0.286, 0.018)
        b(oak, OAK_LIGHT, dx, 0.335, 0.198, 0.362, 0.268, 0.018, 0.006)
        p.cup_pull(brass, BRASS_HI, dx, 0.340, 0.208, w=0.068, h=0.022, d=0.016)
    # Center open cubby with stacked books
    b(enamel, '1c2226', 0.0, 0.335, 0.180, 0.364, 0.278, 0.028)
    b(oak, OAK, 0.0, 0.335, 0.110, 0.358, 0.018, 0.140, 0.004)
    p.box_rot_y(books, '39576f', -0.04, 0.222, 0.135, 0.210, 0.026, 0.145, 0.003, yaw=0.08)
    p.box_rot_y(books, 'a85d46', -0.02, 0.246, 0.130, 0.180, 0.022, 0.132, 0.003, yaw=-0.12)

    # --- Small terracotta-colored book/pot & leafy plant on right end of credenza ---
    p.turned(books, 'b86d4f', 0.495, 0.520, 0.045, [
        (0.048, 0.0), (0.060, 0.028), (0.066, 0.086), (0.060, 0.098), (0.048, 0.096),
    ], count=16, shade_lo=0.78)
    for k in range(5):
        a = k * tau / 5.0 + 0.3
        p.box_rot_y(leaf, '5c8056' if k % 2 == 0 else '486b45',
                    0.495 + 0.026 * cos(a), 0.650 + (k % 2) * 0.018, 0.045 + 0.026 * sin(a),
                    0.032, 0.105, 0.010, 0.004, yaw=a)

    # --- Sleek bevelled flatscreen television on brushed stand (y = 0.520 .. 1.145) ---
    b(enamel, '444d54', -0.075, 0.530, -0.020, 0.360, 0.020, 0.165, 0.006)
    b(enamel, '363e44', -0.075, 0.585, -0.042, 0.090, 0.096, 0.038, 0.007)
    b(enamel, BEZEL, -0.075, 0.855, -0.052, 0.860, 0.440, 0.038, 0.012)
    b(enamel, BEZEL_HI, -0.075, 0.868, -0.020, 0.996, 0.548, 0.030, 0.009)
    b(glass, '2a3c4a', -0.075, 0.870, -0.003, 0.950, 0.506, 0.006, 0.002)

    path = 'public/models/props/home/tv-good.glb'
    p.save(path, {}, max_tris=5950)
    write_contract(
        path, 'art/fittings/media.py', 'furniture', 'home/tv-good',
        contacts={'floor': [0, 0, 0], 'screen': [-0.075, 0.870, 0.0]},
    )


def tv_fine():
    """Grade 2 Fine television (HomeShelf: 1.84 x 0.50, 3000-5950 tris, 6 mats).

    Heirloom dark walnut & white-veined marble architectural media console with brass legs
    & inlay trim, woven acoustic speaker doors, celadon glazed vase, soundbar, and a grand
    cinema-width thin-bezel television.
    """
    p = FurnPiece('tv')
    b = p.box

    walnut = p.material('walnut_wood', 0.36, relief='oak', diffuse='grain', base_color=WALNUT_LIGHT)
    brass = p.material('brass', 0.25, 0.78, base_color=BRASS_HI)
    marble = p.material('marble', 0.22, 0.02, base_color=MARBLE)
    weave = p.material('speaker_weave', 0.86, relief='linen', base_color='c9bea8')
    vase = p.material('glazed_vase', 0.22, 0.02, base_color='4d7873')
    glass = p.material('dark_glass', 0.14, 0.10, emissive=(0.06, 0.08, 0.11), base_color='273744')

    # --- Six turned walnut legs with tall brass sabots (y = 0 .. 0.175) ---
    for lx in (-0.82, 0.0, 0.82):
        for sz in (-1, 1):
            p.taper_leg(walnut, WALNUT, lx, 0.0, 0.175, sz * 0.185,
                        r_bot=0.015, r_top=0.024, brass_mat=brass, ferrule_h=0.048, count=9)

    # --- Architectural dark walnut & marble media credenza (y = 0.170 .. 0.560) ---
    b(walnut, WALNUT_DARK, 0.0, 0.348, 0.0, 1.790, 0.350, 0.456, 0.010)
    # Thick bevelled white-veined marble top slab (y = 0.522 .. 0.560)
    b(marble, MARBLE, 0.0, 0.541, 0.0, 1.836, 0.038, 0.486, 0.011)
    # Brass plinth trim bar across entire front
    p.tube(brass, BRASS_HI, [(-0.88, 0.182, 0.232), (0.88, 0.182, 0.232)], r=0.006, count=5)
    # Twin woven acoustic speaker grille doors on left & right + walnut slatted center doors
    for s in (-1, 1):
        dx = s * 0.605
        b(walnut, WALNUT_LIGHT, dx, 0.352, 0.224, 0.535, 0.300, 0.018, 0.006)
        b(weave, 'c9bea8', dx, 0.352, 0.234, 0.478, 0.244, 0.008, 0.003)
        p.tube(brass, BRASS, [(dx - 0.24, 0.352, 0.239), (dx + 0.24, 0.352, 0.239)], r=0.004, count=4)
    # Two center walnut drawer fronts with sleek brass bar pulls
    for s in (-1, 1):
        dx = s * 0.155
        b(walnut, WALNUT_LIGHT, dx, 0.352, 0.228, 0.285, 0.296, 0.018, 0.006)
        p.tube(brass, BRASS_HI, [(dx - 0.055, 0.435, 0.244), (dx + 0.055, 0.435, 0.244)], r=0.005, count=5)

    # --- Sculpted celadon glazed ceramic vase & small brass catch-all bowl on right end ---
    p.turned(vase, '4d7873', 0.765, 0.560, 0.045, [
        (0.058, 0.0), (0.072, 0.032), (0.095, 0.115), (0.092, 0.185),
        (0.062, 0.245), (0.038, 0.285), (0.044, 0.305), (0.034, 0.312),
    ], count=30, shade_lo=0.78)
    p.turned(brass, BRASS_HI, 0.625, 0.560, 0.105, [
        (0.036, 0.0), (0.052, 0.014), (0.058, 0.030), (0.052, 0.032), (0.038, 0.014), (0.003, 0.012),
    ], count=22, shade_lo=0.80)
    # Sleek walnut & brass soundbar centered in front of the cinema TV
    b(walnut, WALNUT_DARK, -0.08, 0.586, 0.085, 0.880, 0.052, 0.074, 0.012)
    b(weave, 'b9ad97', -0.08, 0.586, 0.122, 0.840, 0.036, 0.008, 0.003)

    # --- Grand cinema thin-bezel television with brass accent stand & rear louvers (y = 0.560 .. 1.435) ---
    b(brass, BRASS_DARK, -0.08, 0.572, -0.055, 0.540, 0.022, 0.200, 0.006)
    b(walnut, WALNUT_DARK, -0.08, 0.640, -0.080, 0.120, 0.122, 0.048, 0.008)
    b(glass, '1b232a', -0.08, 1.045, -0.090, 1.240, 0.620, 0.044, 0.014)
    for k in range(5):
        b(walnut, WALNUT_DARK, -0.08, 1.150 + k * 0.022, -0.114, 0.720, 0.008, 0.004)
    b(brass, BRASS, -0.08, 1.055, -0.060, 1.410, 0.752, 0.028, 0.008)
    b(glass, '273744', -0.08, 1.056, -0.042, 1.376, 0.718, 0.010, 0.002)

    path = 'public/models/props/home/tv-fine.glb'
    p.save(path, {}, max_tris=5950)
    write_contract(
        path, 'art/fittings/media.py', 'furniture', 'home/tv-fine',
        contacts={'floor': [0, 0, 0], 'screen': [-0.08, 1.056, -0.036]},
    )


if __name__ == '__main__':
    kit_television()
    living_television()
    tv_plain()
    tv_good()
    tv_fine()
