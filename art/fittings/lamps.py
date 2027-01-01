"""Floor lamps (Group 2): decor/floor-lamp, living/floor-lamp (arc), bedroom/floor-lamp,
and graded HomeShelf lamp-plain, lamp-good, lamp-fine.

Run from repo root: python3 -B art/fittings/lamps.py
"""
from math import cos, sin, tau, pi
from furn import (
    FurnPiece, write_contract,
    BRASS, BRASS_DARK, BRASS_HI,
    OAK, OAK_LIGHT, OAK_DARK,
    WALNUT, WALNUT_LIGHT, WALNUT_DARK,
    WHITE, CREAM, INK,
)

MARBLE = 'ebe6dc'
MARBLE_VEIN = 'cfc9be'
IRON = '363c40'
IRON_HI = '4b5358'


def decor_floor_lamp():
    """Mid-century oak tripod floor lamp (0.39 x 1.50 m, accessory <= 3000 tris, 3 mats)."""
    p = FurnPiece('floor_lamp')

    wood = p.material('FloorLampWood', 0.48, relief='oak', diffuse='grain', base_color=OAK_LIGHT)
    brass = p.material('FloorLampBrass', 0.29, 0.68, base_color=BRASS_HI)
    shade = p.material('FloorShade', 0.76, relief='linen', emissive=(0.34, 0.25, 0.15), base_color='fff2d4')

    # Three splayed turned oak tripod legs meeting at a turned brass hub (y = 0 .. 1.18)
    for k in range(3):
        a = k * tau / 3.0 + pi / 6.0
        p.taper_leg(wood, OAK, 0.030 * cos(a), 0.0, 1.180, 0.030 * sin(a),
                    r_bot=0.013, r_top=0.019, brass_mat=brass, ferrule_h=0.038,
                    splay=(0.155 * cos(a), 0.155 * sin(a)), count=10)
    # Turned oak & brass tripod hub + central column stem + pull-chain
    p.turned(wood, OAK_DARK, 0.0, 1.145, 0.0, [
        (0.036, 0.0), (0.044, 0.012), (0.044, 0.036), (0.032, 0.050),
    ], count=18, shade_lo=0.78)
    p.turned(brass, BRASS, 0.0, 1.192, 0.0, [
        (0.030, 0.0), (0.020, 0.014), (0.015, 0.095), (0.022, 0.108),
        (0.022, 0.142), (0.014, 0.150),
    ], count=16, shade_lo=0.80)
    for s in (-1, 1):
        p.tube(brass, BRASS, [
            (0.0, 1.280, 0.0), (s * 0.064, 1.295, 0.0),
            (s * 0.074, 1.380, 0.0), (s * 0.044, 1.458, 0.0), (0.0, 1.468, 0.0),
        ], r=0.003, count=5)
    p.tube(brass, BRASS_HI, [
        (0.020, 1.305, 0.012), (0.040, 1.275, 0.022), (0.046, 1.215, 0.026),
    ], r=0.0022, count=5)
    p.turned(brass, BRASS_HI, 0.0, 1.468, 0.0, [
        (0.012, 0.0), (0.008, 0.008), (0.014, 0.020), (0.003, 0.032),
    ], count=12, shade_lo=0.84)
    # Inner glowing bulb + closed-wall warm linen drum shade (y = 1.245 .. 1.478)
    p.turned(shade, 'fff4d8', 0.0, 1.340, 0.0, [
        (0.012, 0.0), (0.026, 0.020), (0.030, 0.044), (0.018, 0.068), (0.002, 0.074),
    ], count=12, shade_lo=0.95)
    p.shade_drum(shade, 'f4ead4', 0.0, 1.245, 0.0,
                 r_bot=0.186, r_top=0.158, h=0.233, wall=0.007, count=34, pleats=0)

    path = 'public/models/props/decor/floor-lamp.glb'
    p.save(path, dict(hearth_status='stylized', hearth_kind='prop', hearth_room='decor', hearth_piece='floor-lamp'),
           model_class='accessory', lead=brass)
    write_contract(
        path, 'art/fittings/lamps.py', 'accessory', 'decor/floor-lamp',
        contacts={'floor': [0, 0, 0], 'switch': [0.046, 1.22, 0.026], 'light': [0, 1.3615, 0]},
    )


def living_arc_lamp():
    """Arched brass living-room floor lamp on marble cylinder base (0.40 x 1.60 x 1.00 m, 3 mats)."""
    p = FurnPiece('floor-lamp')

    marble = p.material('lamp_marble', 0.24, 0.02, base_color=MARBLE)
    brass = p.material('lamp_brass', 0.27, 0.72, base_color=BRASS_HI)
    linen = p.material('lamp_linen', 0.76, relief='linen', emissive=(0.34, 0.25, 0.15), base_color='fff2d4')

    # Heavy bevelled marble drum counterweight base at z = -0.32 (y = 0 .. 0.115)
    p.turned(marble, MARBLE, 0.0, 0.0, -0.32, [
        (0.165, 0.0), (0.176, 0.008), (0.178, 0.095), (0.170, 0.108), (0.155, 0.115),
    ], count=52, shade_lo=0.80)
    # Subtle darker marble vein band + brass collar socket + foot dimmer pedal
    p.turned(marble, MARBLE_VEIN, 0.0, 0.048, -0.32, [
        (0.177, 0.0), (0.179, 0.010), (0.177, 0.020),
    ], count=40, shade_lo=0.82, close_bottom=False, close_top=False)
    p.turned(brass, BRASS, 0.0, 0.114, -0.32, [
        (0.056, 0.0), (0.058, 0.012), (0.042, 0.024), (0.026, 0.052), (0.022, 0.090),
    ], count=24, shade_lo=0.80)
    p.turned(brass, BRASS_DARK, 0.135, 0.0, -0.145, [
        (0.032, 0.0), (0.034, 0.008), (0.028, 0.018), (0.016, 0.022),
    ], count=18, shade_lo=0.78)
    p.tube(brass, BRASS_DARK, [
        (0.0, 0.010, -0.15), (0.055, 0.008, -0.12), (0.115, 0.008, -0.135),
    ], r=0.004, count=6)

    # Graceful sweeping brass arch rising from z = -0.32 up to y = 1.595 and curving over +Z to z = +0.30
    arch = [
        (0.0, 0.18, -0.32), (0.0, 0.42, -0.32), (0.0, 0.68, -0.318), (0.0, 0.94, -0.308),
        (0.0, 1.15, -0.278), (0.0, 1.32, -0.225), (0.0, 1.45, -0.148), (0.0, 1.535, -0.055),
        (0.0, 1.582, 0.048), (0.0, 1.594, 0.148), (0.0, 1.572, 0.236), (0.0, 1.522, 0.292),
        (0.0, 1.462, 0.310), (0.0, 1.415, 0.310),
    ]
    p.tube(brass, BRASS, arch, r=0.013, count=22)
    # Decorative brass joint sleeves along the arch
    for yy, zz in ((0.76, -0.315), (1.42, 0.310)):
        p.turned(brass, BRASS_HI, 0.0, yy - 0.020, zz, [
            (0.018, 0.0), (0.020, 0.010), (0.020, 0.032), (0.018, 0.042),
        ], count=18, shade_lo=0.82)
    # Shade hanger cap + spider spokes + brass pull-chain at z = +0.31
    p.turned(brass, BRASS_HI, 0.0, 1.380, 0.310, [
        (0.026, 0.0), (0.032, 0.012), (0.024, 0.028), (0.018, 0.042),
    ], count=20, shade_lo=0.84)
    for k in range(3):
        a = k * tau / 3.0
        p.tube(brass, BRASS_DARK, [
            (0.0, 1.388, 0.310), (0.140 * cos(a), 1.388, 0.310 + 0.140 * sin(a)),
        ], r=0.003, count=6)
    p.tube(brass, BRASS_HI, [
        (0.018, 1.355, 0.310), (0.034, 1.320, 0.318), (0.038, 1.155, 0.320),
    ], r=0.0022, count=6)
    p.turned(brass, BRASS_HI, 0.038, 1.132, 0.320, [
        (0.002, 0.0), (0.008, 0.008), (0.006, 0.018), (0.003, 0.024),
    ], count=12, shade_lo=0.84)

    # Inner glowing bulb + generous suspended softly pleated linen drum shade (y = 1.180 .. 1.395)
    p.turned(linen, 'fff5dc', 0.0, 1.275, 0.310, [
        (0.010, 0.0), (0.030, 0.022), (0.038, 0.050), (0.026, 0.078), (0.014, 0.095),
    ], count=18, shade_lo=0.95)
    p.shade_drum(linen, 'f4ead4', 0.0, 1.180, 0.310,
                 r_bot=0.184, r_top=0.148, h=0.215, wall=0.008, count=48, pleats=24)

    path = 'public/models/props/living/floor-lamp.glb'
    p.save(path, dict(hearth_status='stylized', hearth_kind='prop', hearth_room='living', hearth_piece='floor-lamp'), lead=marble)
    write_contract(
        path, 'art/fittings/lamps.py', 'furniture', 'living/floor-lamp',
        contacts={'floor': [0, 0, -0.32], 'switch': [0.038, 1.145, 0.32]},
    )


def bedroom_floor_lamp():
    """Bedroom brass & oak reading floor lamp (0.44 x 1.48 m, accessory <= 3000 tris, 3 mats)."""
    p = FurnPiece('floor_lamp')

    wood = p.material('oak_wood', 0.48, relief='oak', diffuse='grain', base_color=OAK_LIGHT)
    brass = p.material('brass', 0.28, 0.70, base_color=BRASS_HI)
    shade = p.material('shade', 0.76, relief='linen', emissive=(0.34, 0.25, 0.15), base_color='fff2d4')

    # Weighted stepped oak & brass circular base (y = 0 .. 0.056)
    p.turned(wood, OAK, 0.0, 0.0, 0.0, [
        (0.142, 0.0), (0.148, 0.008), (0.146, 0.022), (0.128, 0.032), (0.118, 0.038),
    ], count=26, shade_lo=0.78)
    p.turned(brass, BRASS, 0.0, 0.036, 0.0, [
        (0.116, 0.0), (0.114, 0.010), (0.048, 0.020), (0.026, 0.034), (0.016, 0.064),
    ], count=22, shade_lo=0.80)
    # Slender brass column with mid turned oak grip sleeve (y = 0.095 .. 1.29)
    p.turned(brass, BRASS, 0.0, 0.095, 0.0, [
        (0.015, 0.0), (0.014, 0.42), (0.014, 0.85), (0.013, 1.18),
    ], count=14, shade_lo=0.80)
    p.turned(wood, OAK_LIGHT, 0.0, 0.62, 0.0, [
        (0.017, 0.0), (0.023, 0.025), (0.025, 0.12), (0.023, 0.215), (0.017, 0.24),
    ], count=18, shade_lo=0.82)
    # Decorative brass collar, harp, pull-chain & finial (y = 1.24 .. 1.482)
    p.turned(brass, BRASS_HI, 0.0, 1.24, 0.0, [
        (0.024, 0.0), (0.028, 0.010), (0.018, 0.024), (0.022, 0.056), (0.014, 0.068),
    ], count=16, shade_lo=0.82)
    for s in (-1, 1):
        p.tube(brass, BRASS, [
            (0.0, 1.268, 0.0), (s * 0.068, 1.285, 0.0),
            (s * 0.082, 1.365, 0.0), (s * 0.048, 1.438, 0.0), (0.0, 1.448, 0.0),
        ], r=0.003, count=5)
    p.tube(brass, BRASS_HI, [
        (0.020, 1.295, 0.012), (0.042, 1.265, 0.024), (0.048, 1.190, 0.028),
    ], r=0.0022, count=5)
    p.turned(brass, BRASS_HI, 0.0, 1.448, 0.0, [
        (0.012, 0.0), (0.008, 0.008), (0.014, 0.020), (0.003, 0.034),
    ], count=12, shade_lo=0.84)
    # Inner bulb + softly pleated warm oatmeal shade (y = 1.215 .. 1.454)
    p.turned(shade, 'fff4d8', 0.0, 1.310, 0.0, [
        (0.012, 0.0), (0.026, 0.020), (0.030, 0.046), (0.018, 0.070), (0.002, 0.076),
    ], count=12, shade_lo=0.95)
    p.shade_drum(shade, 'f3e8d2', 0.0, 1.215, 0.0,
                 r_bot=0.205, r_top=0.134, h=0.239, wall=0.007, count=34, pleats=18)

    path = 'public/models/props/bedroom/floor-lamp.glb'
    p.save(path, dict(hearth_status='stylized', hearth_kind='bedroom_prop', hearth_id='floor-lamp'),
           model_class='accessory', lead=brass)
    write_contract(
        path, 'art/fittings/lamps.py', 'accessory', 'bedroom/floor-lamp',
        contacts={'floor': [0, 0, 0], 'switch': [0.048, 1.195, 0.028]},
    )


def lamp_plain():
    """Grade 0 Plain floor lamp (HomeShelf: 0.40 x 0.40, 1.50 m, accessory <= 2950 tris, 2 mats).

    Honest black-iron pole floor lamp with stepped circular base, subtle iron collar & drum shade.
    """
    p = FurnPiece('lamp')

    iron = p.material('dark_iron', 0.42, 0.55, base_color=IRON_HI)
    shade = p.material('lamp_shade', 0.78, relief='linen', emissive=(0.34, 0.25, 0.15), base_color='fff2d4')

    # Weighted stepped matte-iron base + slender pole + socket + harp + finial
    p.turned(iron, IRON, 0.0, 0.0, 0.0, [
        (0.145, 0.0), (0.150, 0.007), (0.146, 0.018), (0.120, 0.028),
        (0.046, 0.036), (0.022, 0.052), (0.014, 0.085),
    ], count=26, shade_lo=0.76)
    p.turned(iron, IRON_HI, 0.0, 0.082, 0.0, [
        (0.014, 0.0), (0.013, 0.62), (0.016, 0.64), (0.013, 0.66), (0.012, 1.20),
    ], count=16, shade_lo=0.78)
    p.turned(iron, IRON, 0.0, 1.275, 0.0, [
        (0.022, 0.0), (0.024, 0.012), (0.018, 0.052), (0.012, 0.062),
    ], count=16, shade_lo=0.78)
    for s in (-1, 1):
        p.tube(iron, IRON_HI, [
            (0.0, 1.295, 0.0), (s * 0.064, 1.310, 0.0),
            (s * 0.074, 1.390, 0.0), (s * 0.044, 1.464, 0.0), (0.0, 1.474, 0.0),
        ], r=0.003, count=5)
    p.tube(iron, IRON_HI, [
        (0.018, 1.315, 0.010), (0.038, 1.290, 0.022), (0.042, 1.225, 0.024),
    ], r=0.0022, count=5)
    p.turned(iron, IRON_HI, 0.0, 1.474, 0.0, [
        (0.010, 0.0), (0.007, 0.008), (0.011, 0.018), (0.003, 0.026),
    ], count=12, shade_lo=0.82)
    # Inner glowing bulb + clean cylindrical drum linen shade (y = 1.245 .. 1.480)
    p.turned(shade, 'fff5dc', 0.0, 1.340, 0.0, [
        (0.012, 0.0), (0.026, 0.020), (0.030, 0.044), (0.018, 0.068), (0.002, 0.074),
    ], count=14, shade_lo=0.95)
    p.shade_drum(shade, 'f4ead4', 0.0, 1.245, 0.0,
                 r_bot=0.178, r_top=0.165, h=0.235, wall=0.007, count=36, pleats=0)

    path = 'public/models/props/home/lamp-plain.glb'
    p.save(path, {}, model_class='accessory', max_tris=2950)
    write_contract(
        path, 'art/fittings/lamps.py', 'accessory', 'home/lamp-plain',
        contacts={'floor': [0, 0, 0], 'switch': [0.042, 1.23, 0.024]},
    )


def lamp_good():
    """Grade 1 Good floor lamp (HomeShelf: 0.50 x 0.50, 1.58 m, furniture 3000-5950 tris, 4 mats).

    Turned oak spindle floor lamp with tripod feet, brass collars & pull-chain,
    and a softly pleated empire linen shade with darker woven trim bands.
    """
    p = FurnPiece('lamp')

    oak = p.material('oak_wood', 0.48, relief='oak', diffuse='grain', base_color=OAK_LIGHT)
    brass = p.material('brass', 0.28, 0.70, base_color=BRASS_HI)
    shade = p.material('lamp_shade', 0.76, relief='linen', emissive=(0.34, 0.25, 0.15), base_color='fff2d4')
    trim = p.material('shade_trim_cloth', 0.84, relief='linen', base_color='8f6344')

    # Three splayed turned oak feet meeting at a turned oak pedestal + tall turned oak column
    for k in range(3):
        a = k * tau / 3.0 + pi / 6.0
        p.taper_leg(oak, OAK, 0.055 * cos(a), 0.0, 0.145, 0.055 * sin(a),
                    r_bot=0.016, r_top=0.024, brass_mat=brass, ferrule_h=0.032,
                    splay=(0.140 * cos(a), 0.140 * sin(a)), count=12)
    p.turned(oak, OAK, 0.0, 0.095, 0.0, [
        (0.068, 0.0), (0.076, 0.022), (0.062, 0.068), (0.038, 0.115),
        (0.044, 0.155), (0.032, 0.210), (0.028, 0.60), (0.036, 0.64),
        (0.026, 0.68), (0.024, 1.12), (0.034, 1.16), (0.028, 1.20),
    ], count=24, shade_lo=0.78)
    # Brass collar bands, socket, harp, pull-chain & finial
    for yy, rad in ((0.22, 0.042), (0.73, 0.038), (1.29, 0.034)):
        p.turned(brass, BRASS, 0.0, yy, 0.0, [
            (rad - 0.004, 0.0), (rad + 0.002, 0.010), (rad - 0.004, 0.020),
        ], count=20, shade_lo=0.80, close_bottom=False, close_top=False)
    p.turned(brass, BRASS_HI, 0.0, 1.305, 0.0, [
        (0.028, 0.0), (0.020, 0.018), (0.024, 0.062), (0.015, 0.076),
    ], count=18, shade_lo=0.82)
    for s in (-1, 1):
        p.tube(brass, BRASS, [
            (0.0, 1.330, 0.0), (s * 0.078, 1.350, 0.0),
            (s * 0.092, 1.445, 0.0), (s * 0.056, 1.535, 0.0), (0.0, 1.546, 0.0),
        ], r=0.0034, count=6)
    p.tube(brass, BRASS_HI, [
        (0.022, 1.358, 0.014), (0.048, 1.320, 0.028), (0.056, 1.235, 0.032),
    ], r=0.0024, count=5)
    p.turned(brass, BRASS_HI, 0.056, 1.212, 0.032, [
        (0.002, 0.0), (0.008, 0.008), (0.006, 0.018), (0.003, 0.024),
    ], count=10, shade_lo=0.84)
    p.turned(brass, BRASS_HI, 0.0, 1.546, 0.0, [
        (0.014, 0.0), (0.009, 0.009), (0.016, 0.022), (0.014, 0.032), (0.003, 0.039),
    ], count=14, shade_lo=0.84)
    # Inner glowing bulb + pleated empire linen shade + woven trim rings
    p.turned(shade, 'fff5dc', 0.0, 1.390, 0.0, [
        (0.012, 0.0), (0.028, 0.022), (0.034, 0.050), (0.020, 0.076), (0.002, 0.082),
    ], count=14, shade_lo=0.95)
    p.shade_drum(shade, 'f4ead4', 0.0, 1.275, 0.0,
                 r_bot=0.228, r_top=0.148, h=0.275, wall=0.008, count=36, pleats=20)
    # Top and bottom woven contrast trim bands on shade
    p.tube(trim, '8f6344', [(0.230 * cos(i * tau / 32), 1.282, 0.230 * sin(i * tau / 32)) for i in range(33)], 0.006, 6)
    p.tube(trim, '8f6344', [(0.150 * cos(i * tau / 32), 1.544, 0.150 * sin(i * tau / 32)) for i in range(33)], 0.006, 6)

    path = 'public/models/props/home/lamp-good.glb'
    p.save(path, {}, max_tris=5950)
    write_contract(
        path, 'art/fittings/lamps.py', 'furniture', 'home/lamp-good',
        contacts={'floor': [0, 0, 0], 'switch': [0.056, 1.225, 0.032]},
    )


def lamp_fine():
    """Grade 2 Fine floor lamp (HomeShelf: 0.50 x 0.50, 1.76 m, furniture 3000-5950 tris, 3 mats).

    Heirloom sculpted marble plinth + fluted brass architectural column + twin curved brass
    arms holding warm glowing frosted alabaster-glass globes under a brass crown ring.
    """
    p = FurnPiece('lamp')

    marble = p.material('marble', 0.22, 0.02, base_color=MARBLE)
    brass = p.material('brass', 0.25, 0.78, base_color=BRASS_HI)
    glow = p.material('glow_bulb', 0.35, 0.02, emissive=(0.55, 0.42, 0.24), base_color='fff4db')

    # Stepped bevelled marble plinth base (y = 0 .. 0.125)
    p.turned(marble, MARBLE, 0.0, 0.0, 0.0, [
        (0.185, 0.0), (0.194, 0.010), (0.194, 0.048), (0.172, 0.062),
        (0.156, 0.072), (0.150, 0.108), (0.132, 0.124),
    ], count=32, shade_lo=0.78)
    p.turned(marble, MARBLE_VEIN, 0.0, 0.072, 0.0, [
        (0.153, 0.0), (0.156, 0.012), (0.153, 0.024),
    ], count=28, shade_lo=0.80, close_bottom=False, close_top=False)

    # Turned brass pedestal base, fluted architectural column & decorative urn collars (y = 0.12 .. 1.56)
    p.turned(brass, BRASS, 0.0, 0.122, 0.0, [
        (0.118, 0.0), (0.102, 0.018), (0.062, 0.048), (0.040, 0.095),
        (0.028, 0.145), (0.024, 0.72), (0.036, 0.76), (0.024, 0.80),
        (0.022, 1.32), (0.038, 1.36), (0.028, 1.42),
    ], count=24, shade_lo=0.78)
    # Four slender vertical brass flutes hugging the mid column
    for k in range(6):
        a = k * tau / 6.0
        p.tube(brass, BRASS_HI, [
            (0.025 * cos(a), 0.28, 0.025 * sin(a)),
            (0.023 * cos(a), 1.42, 0.023 * sin(a)),
        ], r=0.0045, count=5)

    # Three graceful curved brass candelabra arms supporting warm alabaster glowing globes
    for k in range(3):
        a = k * tau / 3.0 + pi / 6.0
        ca, sa = cos(a), sin(a)
        p.tube(brass, BRASS, [
            (0.0, 1.46, 0.0), (0.075 * ca, 1.47, 0.075 * sa),
            (0.135 * ca, 1.52, 0.135 * sa), (0.148 * ca, 1.585, 0.148 * sa),
        ], r=0.007, count=12)
        # Brass bobeche cup under each globe
        p.turned(brass, BRASS_HI, 0.148 * ca, 1.572, 0.148 * sa, [
            (0.018, 0.0), (0.042, 0.014), (0.048, 0.024), (0.038, 0.028),
        ], count=20, shade_lo=0.82)
        # Glowing frosted alabaster glass globe (radius 0.082 m, y = 1.595 .. 1.755)
        p.turned(glow, 'fff4db', 0.148 * ca, 1.592, 0.148 * sa, [
            (0.034, 0.0), (0.066, 0.022), (0.082, 0.056), (0.084, 0.086),
            (0.074, 0.120), (0.050, 0.146), (0.018, 0.160), (0.002, 0.164),
        ], count=28, shade_lo=0.90)
    # Central tall brass finial crowning the stem
    p.turned(brass, BRASS_HI, 0.0, 1.540, 0.0, [
        (0.026, 0.0), (0.016, 0.028), (0.024, 0.068), (0.018, 0.110), (0.004, 0.145),
    ], count=16, shade_lo=0.84)

    path = 'public/models/props/home/lamp-fine.glb'
    p.save(path, {}, max_tris=5950)
    write_contract(
        path, 'art/fittings/lamps.py', 'furniture', 'home/lamp-fine',
        contacts={'floor': [0, 0, 0], 'switch': [0, 1.15, 0.03]},
    )


if __name__ == '__main__':
    decor_floor_lamp()
    living_arc_lamp()
    bedroom_floor_lamp()
    lamp_plain()
    lamp_good()
    lamp_fine()
