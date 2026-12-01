"""Rowan kitchen props. Each builder fills one Prop and returns it.

Front is -Y. Floor-standing pieces sit on z = 0. The pendant's origin is its canopy.
"""

from __future__ import annotations

import math

import bmesh
from mathutils import Vector

from lib import (
    DOOR_T,
    Prop,
    arc_points,
    bar_handle,
    bezier,
    boolean_diff,
    box,
    cone_between,
    crown,
    cup_pull,
    cylinder,
    extrude,
    knob,
    lathe,
    move,
    pull_vertical,
    shaker,
    sphere,
    torus,
    tube,
    xform,
)


def _y(front: float, thick: float = DOOR_T) -> float:
    """Thickness center for an overlay door whose back sits just inside the carcass front."""
    return front + 0.001 - thick / 2


def _knob_at(bm, info, cx, cz, w, side=1.0, scale=1.0):
    knob(bm, cx + side * (w / 2 - info["stile"] * 0.58), info["front"], cz, scale)


def build_base_cabinet():
    p = Prop("base-cabinet", "Base cabinet")
    paint = p.part("paint", bevel=0.0032)
    oak = p.part("oak", bevel=0.0024)
    brass = p.part("brass")
    box(paint, 0.78, 0.56, 0.772, (0, 0.008, 0.486))
    box(paint, 0.76, 0.50, 0.10, (0, 0.045, 0.05))
    box(oak, 0.82, 0.62, 0.024, (0, -0.014, 0.878))
    info = shaker(paint, 0, _y(-0.272), 0.478, 0.74, 0.73)
    _knob_at(brass, info, 0, 0.478, 0.74)
    return p


def build_wall_cabinet():
    p = Prop("wall-cabinet", "Wall cabinet")
    paint = p.part("paint", bevel=0.003)
    brass = p.part("brass")
    box(paint, 0.90, 0.33, 0.70, (0, 0.006, 0.37))
    crown(paint, 0.90, -0.159, 0.72)
    box(paint, 0.90, 0.33, 0.02, (0, 0.006, 0.012))
    for side in (-1, 1):
        info = shaker(paint, side * 0.222, _y(-0.159), 0.38, 0.42, 0.62)
        _knob_at(brass, info, side * 0.222, 0.38, 0.42, side=-side)
    return p


def build_glass_cabinet():
    p = Prop("glass-cabinet", "Glass cabinet")
    paint = p.part("paint", bevel=0.0026)
    brass = p.part("brass")
    glass = p.part("glass_clear")
    ceramic = p.part("ceramic", bevel=0.0015)
    # Open carcass so the shelves read through the doors.
    box(paint, 0.76, 0.016, 0.76, (0, 0.155, 0.42))
    box(paint, 0.016, 0.32, 0.76, (-0.372, 0.0, 0.42))
    box(paint, 0.016, 0.32, 0.76, (0.372, 0.0, 0.42))
    box(paint, 0.78, 0.34, 0.02, (0, 0.0, 0.80))
    box(paint, 0.78, 0.34, 0.02, (0, 0.0, 0.03))
    box(paint, 0.74, 0.28, 0.014, (0, -0.01, 0.40))
    crown(paint, 0.80, -0.17, 0.81)
    for side in (-1, 1):
        info = shaker(paint, side * 0.188, _y(-0.17), 0.43, 0.355, 0.66, stile=0.04, panel=False)
        _knob_at(brass, info, side * 0.188, 0.43, 0.355, side=-side, scale=0.85)
        box(glass, 0.26, 0.008, 0.55, (side * 0.188, info["front"] + 0.012, 0.43))
        box(paint, 0.012, 0.01, 0.55, (side * 0.188, info["front"] + 0.004, 0.43))
        box(paint, 0.26, 0.01, 0.012, (side * 0.188, info["front"] + 0.004, 0.43))
    for index, radius in enumerate((0.105, 0.098, 0.09)):
        cylinder(ceramic, radius, 0.012, (-0.12 + index * 0.012, -0.02, 0.414 + index * 0.014), segments=20)
    bowl = lathe(
        ceramic,
        [
            (0.0, 0.0),
            (0.01, 0.03),
            (0.035, 0.055),
            (0.05, 0.05),
            (0.03, 0.0),
        ],
        segments=16,
    )
    move(bowl, (0.16, 0.0, 0.407))
    return p


def build_drawer_stack():
    p = Prop("drawer-stack", "Drawer stack")
    paint = p.part("paint", bevel=0.003)
    oak = p.part("oak", bevel=0.0024)
    brass = p.part("brass")
    box(paint, 0.58, 0.56, 0.772, (0, 0.008, 0.486))
    box(paint, 0.56, 0.50, 0.10, (0, 0.045, 0.05))
    box(oak, 0.62, 0.62, 0.024, (0, -0.014, 0.878))
    heights = [0.14, 0.16, 0.19, 0.22]
    z = 0.112
    for height in heights:
        info = shaker(paint, 0, _y(-0.272), z + height / 2, 0.54, height - 0.008, stile=0.038)
        cup_pull(brass, 0, info["front"], z + height / 2, radius=0.032, tube_r=0.006)
        z += height
    return p


def build_counter():
    p = Prop("counter", "Counter")
    paint = p.part("paint", bevel=0.003)
    stone = p.part("stone", bevel=0.0045, segments=2)
    brass = p.part("brass")
    box(paint, 1.76, 0.58, 0.78, (0, 0.01, 0.49))
    box(paint, 1.72, 0.50, 0.10, (0, 0.05, 0.05))
    box(stone, 1.86, 0.68, 0.046, (0, -0.02, 0.905))
    box(stone, 1.86, 0.02, 0.10, (0, 0.30, 0.968))
    bay_w = 0.54
    gap = 0.016
    centers = [-bay_w - gap, 0.0, bay_w + gap]
    front = -0.28
    for index, cx in enumerate(centers):
        if index == 1:
            z = 0.118
            for height in (0.22, 0.24, 0.28):
                info = shaker(paint, cx, _y(front), z + height / 2, bay_w - 0.01, height - 0.008, stile=0.04)
                cup_pull(brass, cx, info["front"], z + height / 2 + 0.01, radius=0.034)
                z += height
        else:
            info = shaker(paint, cx, _y(front), 0.49, bay_w - 0.012, 0.72)
            _knob_at(brass, info, cx, 0.64, bay_w - 0.012)
    return p


def build_island():
    p = Prop("island", "Island")
    paint = p.part("paint", bevel=0.0032)
    stone = p.part("stone", bevel=0.005, segments=2)
    oak = p.part("oak", bevel=0.002)
    brass = p.part("brass")
    sage = p.part("sage")
    # Seating overhang is toward -Y. Feet and a curved bracket keep it off the floor.
    box(stone, 1.62, 0.98, 0.05, (0, 0.0, 0.885))
    box(paint, 1.28, 0.58, 0.72, (0, 0.16, 0.50))
    for side in (-1, 1):
        info = shaker(paint, side * 0.30, _y(-0.13), 0.52, 0.56, 0.58)
        _knob_at(brass, info, side * 0.30, 0.62, 0.56, side=-side)
    foot_profile = [
        (0.00, 0.0),
        (0.012, 0.055),
        (0.028, 0.062),
        (0.055, 0.032),
        (0.09, 0.026),
        (0.105, 0.036),
        (0.115, 0.0),
    ]
    for x in (-0.56, 0.56):
        for y in (-0.08, 0.38):
            move(lathe(oak, foot_profile, segments=16), (x, y, 0))
    for x in (-0.42, 0.42):
        tube(oak, arc_points((x, -0.14, 0.84), 0.22, math.pi, math.pi * 1.5, 10, plane="YZ"), 0.026, segments=8)
    cylinder(brass, 0.007, 0.22, (0.55, -0.30, 0.62), axis="X", segments=10)
    _ribbon(
        sage,
        [
            (0.55, -0.30, 0.62),
            (0.55, -0.36, 0.48),
            (0.55, -0.40, 0.32),
            (0.55, -0.34, 0.18),
        ],
        0.16,
        0.005,
        width_axis=(1.0, 0.0, 0.0),
    )
    return p


def _ribbon(bm, points, width, thick, width_axis=(1.0, 0.0, 0.0)):
    """A thin hanging cloth. points run down the centerline."""
    pts = [Vector(p) for p in points]
    side = Vector(width_axis)
    if side.length < 1e-6:
        side = Vector((1.0, 0.0, 0.0))
    side.normalize()
    created_rings = []
    for index, point in enumerate(pts):
        if index == 0:
            tangent = (pts[1] - pts[0]).normalized()
        elif index == len(pts) - 1:
            tangent = (pts[-1] - pts[-2]).normalized()
        else:
            tangent = (pts[index + 1] - pts[index - 1]).normalized()
        normal = tangent.cross(side)
        if normal.length < 1e-4:
            normal = Vector((0.0, 1.0, 0.0))
        normal.normalize()
        created_rings.append(
            [
                bm.verts.new(point + side * (-width * 0.5) + normal * (-thick * 0.5)),
                bm.verts.new(point + side * (width * 0.5) + normal * (-thick * 0.5)),
                bm.verts.new(point + side * (width * 0.5) + normal * (thick * 0.5)),
                bm.verts.new(point + side * (-width * 0.5) + normal * (thick * 0.5)),
            ]
        )
    for i in range(len(created_rings) - 1):
        a, b = created_rings[i], created_rings[i + 1]
        for j in range(4):
            k = (j + 1) % 4
            bm.faces.new((a[j], a[k], b[k], b[j]))
    bm.faces.new(tuple(created_rings[0]))
    bm.faces.new(tuple(reversed(created_rings[-1])))


def build_sink():
    p = Prop("sink", "Sink")
    ceramic = p.part("ceramic", bevel=0.0035, segments=2)
    iron = p.part("iron")
    brass = p.part("brass")
    box(ceramic, 0.78, 0.52, 0.22, (0, 0, 0.11))
    cut = bmesh.new()
    # Deep basin. The cutter stops short of the front so the apron stays solid.
    box(cut, 0.64, 0.34, 0.32, (0.0, 0.04, 0.18))
    boolean_diff(ceramic, cut)
    cylinder(p.part("cavity"), 0.055, 0.008, (0, 0.04, 0.032), segments=20)
    torus(brass, 0.05, 0.005, (0, 0.04, 0.04), major_segments=20, minor_segments=6)
    return p


def build_faucet():
    p = Prop("faucet", "Faucet")
    brass = p.part("brass")
    cylinder(brass, 0.038, 0.012, (0, 0.0, 0.006), segments=20)
    cylinder(brass, 0.012, 0.03, (0, 0.0, 0.024), segments=12)
    spout = bezier((0, 0.0, 0.04), (0, 0.0, 0.38), (0, -0.20, 0.34), 14)
    spout.append(spout[-1] + Vector((0, -0.01, -0.06)))
    tube(brass, spout, 0.011, segments=12)
    sphere(brass, 0.012, spout[-1], u=12, v=8)
    for side in (-1, 1):
        cylinder(brass, 0.012, 0.016, (side * 0.055, 0.0, 0.012), segments=14)
        lever = cylinder(brass, 0.005, 0.05, (side * 0.055, 0.0, 0.028), axis="X", segments=8)
        xform(lever, rotation=(0, math.radians(side * 28), 0), pivot=(side * 0.055, 0.0, 0.02))
    return p


def _burner(iron, brass, x, y, z):
    torus(iron, 0.058, 0.0045, (x, y, z), major_segments=22, minor_segments=6)
    box(iron, 0.108, 0.007, 0.004, (x, y, z + 0.004))
    box(iron, 0.007, 0.108, 0.004, (x, y, z + 0.004))
    cylinder(brass, 0.016, 0.008, (x, y, z - 0.002), segments=12)


def build_stove():
    p = Prop("stove", "Stove")
    enamel = p.part("enamel", bevel=0.0036, segments=2)
    iron = p.part("iron")
    cook = p.part("cooktop")
    brass = p.part("brass")
    glass = p.part("glass_dark")
    cavity = p.part("cavity")
    box(enamel, 0.74, 0.64, 0.78, (0, 0.015, 0.47))
    box(enamel, 0.70, 0.56, 0.08, (0, 0.04, 0.04))
    box(cook, 0.66, 0.50, 0.018, (0, -0.02, 0.875))
    box(enamel, 0.74, 0.04, 0.18, (0, 0.30, 0.97))
    box(brass, 0.62, 0.012, 0.012, (0, 0.318, 1.04))
    info = shaker(enamel, 0, _y(-0.305), 0.40, 0.64, 0.42, stile=0.045)
    box(cavity, 0.36, 0.02, 0.22, (0, info["front"] + 0.02, 0.40))
    box(glass, 0.34, 0.008, 0.20, (0, info["front"] + 0.008, 0.40))
    bar_handle(brass, -0.22, 0.22, info["front"], 0.56, radius=0.008, reach=0.02)
    # Warmer drawer under the oven door.
    drawer = shaker(enamel, 0, _y(-0.305), 0.145, 0.64, 0.12, stile=0.032)
    bar_handle(brass, -0.12, 0.12, drawer["front"], 0.145, radius=0.006, reach=0.016)
    for i, x in enumerate((-0.24, -0.12, 0.0, 0.12, 0.24)):
        cylinder(brass, 0.016, 0.014, (x, -0.318, 0.72), axis="Y", segments=14)
        cylinder(iron, 0.004, 0.01, (x, -0.332, 0.72 + 0.008), axis="Y", segments=8)
    for x in (-0.16, 0.16):
        for y in (-0.14, 0.08):
            _burner(iron, brass, x, y, 0.892)
    return p


def build_oven():
    p = Prop("oven", "Wall oven")
    enamel = p.part("enamel", bevel=0.0032, segments=2)
    brass = p.part("brass")
    glass = p.part("glass_dark")
    cavity = p.part("cavity")
    iron = p.part("iron")
    box(enamel, 0.64, 0.56, 0.70, (0, 0.02, 0.38))
    box(enamel, 0.70, 0.03, 0.78, (0, -0.255, 0.40))
    info = shaker(enamel, 0, _y(-0.27), 0.36, 0.58, 0.50, stile=0.04)
    box(cavity, 0.40, 0.02, 0.32, (0, info["front"] + 0.02, 0.34))
    box(glass, 0.38, 0.008, 0.30, (0, info["front"] + 0.008, 0.34))
    bar_handle(brass, -0.20, 0.20, info["front"], 0.58, radius=0.008, reach=0.02)
    box(iron, 0.64, 0.02, 0.07, (0, -0.28, 0.70))
    for x in (-0.16, 0.0, 0.16):
        cylinder(brass, 0.016, 0.016, (x, -0.30, 0.70), axis="Y", segments=14)
        cylinder(iron, 0.0035, 0.01, (x, -0.314, 0.708), axis="Y", segments=8)
    return p


def build_range_hood():
    p = Prop("range-hood", "Range hood")
    enamel = p.part("enamel", bevel=0.0035, segments=2)
    brass = p.part("brass")
    iron = p.part("iron")
    # Chimney over a tapered canopy. Slats sit on the front slope so they read from above.
    _frustum(enamel, 0.90, 0.52, 0.40, 0.30, 0.0, 0.36)
    box(enamel, 0.30, 0.24, 0.62, (0, 0.02, 0.67))
    box(brass, 0.44, 0.33, 0.012, (0, 0.01, 0.355))
    for t in (0.22, 0.38, 0.54, 0.70):
        z = 0.06 + t * 0.20
        half = 0.32 - t * 0.14
        y = -0.24 + t * 0.07
        box(iron, half * 2, 0.01, 0.01, (0, y, z))
    cylinder(brass, 0.01, 0.008, (-0.08, -0.30, 0.08), axis="Y", segments=10)
    cylinder(brass, 0.01, 0.008, (0.08, -0.30, 0.08), axis="Y", segments=10)
    return p


def _frustum(bm, wb, db, wt, dt, zb, zt):
    from mathutils import Vector

    bottom, top = [], []
    for x, y in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
        bottom.append(bm.verts.new((x * wb / 2, y * db / 2, zb)))
        top.append(bm.verts.new((x * wt / 2, y * dt / 2, zt)))
    for i in range(4):
        j = (i + 1) % 4
        bm.faces.new((bottom[i], bottom[j], top[j], top[i]))
    bm.faces.new(tuple(reversed(bottom)))
    bm.faces.new(tuple(top))
    del Vector


def build_fridge():
    p = Prop("fridge", "Fridge")
    enamel = p.part("enamel", bevel=0.004, segments=2)
    brass = p.part("brass")
    iron = p.part("iron")
    box(enamel, 0.78, 0.70, 1.68, (0, 0.01, 0.92))
    box(iron, 0.74, 0.64, 0.06, (0, 0.02, 0.03))
    for side in (-1, 1):
        info = shaker(enamel, side * 0.188, _y(-0.34), 1.18, 0.355, 1.05, stile=0.05)
        pull_vertical(brass, side * 0.045, info["front"], 0.82, 1.55, radius=0.009, reach=0.026)
    drawer = shaker(enamel, 0, _y(-0.34), 0.30, 0.70, 0.36, stile=0.045)
    bar_handle(brass, -0.18, 0.18, drawer["front"], 0.42, radius=0.009, reach=0.022)
    box(iron, 0.012, 0.008, 1.02, (0, -0.332, 1.18))
    return p


def build_dishwasher():
    p = Prop("dishwasher", "Dishwasher")
    paint = p.part("paint", bevel=0.003)
    brass = p.part("brass")
    iron = p.part("iron")
    box(paint, 0.598, 0.58, 0.78, (0, 0.01, 0.49))
    box(paint, 0.58, 0.52, 0.10, (0, 0.04, 0.05))
    info = shaker(paint, 0, _y(-0.28), 0.49, 0.56, 0.70, stile=0.048)
    bar_handle(brass, -0.18, 0.18, info["front"], 0.78, radius=0.007, reach=0.018)
    box(iron, 0.56, 0.012, 0.02, (0, info["front"] - 0.002, 0.855))
    for x in (-0.12, 0.0, 0.12):
        sphere(brass, 0.005, (x, info["front"] - 0.012, 0.855), u=8, v=6)
    return p


def build_microwave():
    p = Prop("microwave", "Microwave")
    body = p.part("enamel", bevel=0.011, segments=3)
    trim = p.part("enamel", bevel=0.0015)
    glass = p.part("glass_dark")
    cavity = p.part("cavity")
    brass = p.part("brass")
    iron = p.part("iron")
    rubber = p.part("rubber")
    box(body, 0.52, 0.38, 0.30, (0, 0, 0.165))
    box(cavity, 0.30, 0.012, 0.20, (-0.04, -0.18, 0.165))
    box(glass, 0.28, 0.01, 0.18, (-0.04, -0.198, 0.165))
    box(trim, 0.018, 0.012, 0.22, (0.12, -0.20, 0.165))
    pull_vertical(brass, 0.10, -0.205, 0.10, 0.24, radius=0.007, reach=0.016)
    box(iron, 0.10, 0.01, 0.22, (0.19, -0.19, 0.16))
    cylinder(brass, 0.016, 0.012, (0.19, -0.21, 0.22), axis="Y", segments=14)
    cylinder(brass, 0.012, 0.012, (0.19, -0.21, 0.16), axis="Y", segments=12)
    for z in (0.10, 0.125, 0.075):
        sphere(trim, 0.006, (0.19, -0.205, z), u=8, v=6)
    for x in (-0.18, 0.18):
        cylinder(rubber, 0.016, 0.008, (x, 0.10, 0.004), segments=10)
        cylinder(rubber, 0.016, 0.008, (x, -0.10, 0.004), segments=10)
    return p


def build_pantry():
    p = Prop("pantry", "Pantry")
    paint = p.part("paint", bevel=0.0032)
    brass = p.part("brass")
    box(paint, 0.74, 0.58, 1.78, (0, 0.01, 0.99))
    box(paint, 0.70, 0.50, 0.10, (0, 0.05, 0.05))
    crown(paint, 0.76, -0.28, 1.88)
    for side in (-1, 1):
        upper = shaker(paint, side * 0.175, _y(-0.28), 1.48, 0.33, 0.58)
        _knob_at(brass, upper, side * 0.175, 1.48, 0.33, side=-side)
        lower = shaker(paint, side * 0.175, _y(-0.28), 0.58, 0.33, 0.78)
        _knob_at(brass, lower, side * 0.175, 0.58, 0.33, side=-side)
    for z in (1.02, 1.16):
        drawer = shaker(paint, 0, _y(-0.28), z, 0.66, 0.12, stile=0.036)
        cup_pull(brass, 0, drawer["front"], z, radius=0.04)
    return p


def build_table():
    p = Prop("table", "Table")
    oak = p.part("oak", bevel=0.0045, segments=2)
    legs = p.part("oak")
    box(oak, 1.46, 0.86, 0.045, (0, 0, 0.735))
    box(oak, 1.22, 0.02, 0.08, (0, -0.34, 0.67))
    box(oak, 1.22, 0.02, 0.08, (0, 0.34, 0.67))
    box(oak, 0.02, 0.66, 0.08, (-0.60, 0, 0.67))
    box(oak, 0.02, 0.66, 0.08, (0.60, 0, 0.67))
    profile = [
        (0.00, 0.0),
        (0.012, 0.05),
        (0.03, 0.058),
        (0.05, 0.034),
        (0.16, 0.026),
        (0.22, 0.04),
        (0.27, 0.022),
        (0.55, 0.020),
        (0.59, 0.036),
        (0.64, 0.024),
        (0.69, 0.032),
        (0.70, 0.0),
    ]
    for x in (-0.58, 0.58):
        for y in (-0.32, 0.32):
            move(lathe(legs, profile, segments=16), (x, y, 0))
        cylinder(legs, 0.012, 0.64, (x, 0, 0.18), axis="Y", segments=10)
    cylinder(legs, 0.012, 1.16, (0, 0, 0.18), axis="X", segments=10)
    return p


def build_chair_spindle():
    p = Prop("chair-spindle", "Spindle chair")
    oak = p.part("oak")
    seat = lathe(
        oak,
        [
            (0.40, 0.0),
            (0.412, 0.06),
            (0.43, 0.16),
            (0.455, 0.20),
            (0.475, 0.205),
            (0.458, 0.12),
            (0.448, 0.0),
        ],
        segments=28,
    )
    xform(seat, scale=(1.02, 0.88, 1))
    posts = []
    for x in (-0.15, 0.15):
        for y, splay in ((-0.13, -0.18), (0.12, 0.17)):
            cone_between(oak, (x * 1.15, splay, 0.0), (x, y, 0.43), 0.014, 0.018, segments=10)
    # Side and back stretchers follow the splay.
    for x in (-0.15, 0.15):
        cone_between(oak, (x * 1.12, -0.16, 0.16), (x * 1.04, 0.15, 0.16), 0.008, 0.008, segments=8)
    cone_between(oak, (-0.16, 0.15, 0.16), (0.16, 0.15, 0.16), 0.008, 0.008, segments=8)
    bow = arc_points((0, 0.145, 0.60), 0.25, math.radians(32), math.radians(148), 16, plane="XZ")
    tube(oak, bow, 0.011, segments=8)
    for index, point in enumerate(bow[::2]):
        cone_between(oak, (point[0] * 0.72, 0.09, 0.47), point, 0.006, 0.008 if index in (0, 8) else 0.005, segments=8)
    for point in (bow[0], bow[-1]):
        cone_between(oak, (point[0] * 0.78, 0.11, 0.46), point, 0.012, 0.014, segments=10)
    del posts
    return p


def build_chair_cushion():
    p = Prop("chair-cushion", "Cushion chair")
    walnut = p.part("walnut", bevel=0.002)
    linen = p.part("linen", bevel=0.016, segments=3)
    for x in (-0.16, 0.16):
        cone_between(walnut, (x * 1.08, -0.16, 0.0), (x, -0.14, 0.44), 0.014, 0.016, segments=10)
        cone_between(walnut, (x * 1.06, 0.18, 0.0), (x, 0.17, 0.86), 0.015, 0.016, segments=10)
    box(walnut, 0.34, 0.02, 0.02, (0, -0.14, 0.44))
    box(walnut, 0.34, 0.02, 0.02, (0, 0.16, 0.44))
    box(linen, 0.42, 0.42, 0.07, (0, 0.0, 0.50))
    box(linen, 0.32, 0.045, 0.26, (0, 0.17, 0.66))
    bow = arc_points((0, 0.17, 0.70), 0.20, math.radians(28), math.radians(152), 12, plane="XZ")
    tube(walnut, bow, 0.012, segments=8)
    return p


def build_stool():
    p = Prop("stool", "Stool")
    oak = p.part("oak")
    walnut = p.part("walnut")
    brass = p.part("brass")
    seat = lathe(
        oak,
        [
            (0.58, 0.0),
            (0.59, 0.08),
            (0.61, 0.16),
            (0.645, 0.175),
            (0.655, 0.16),
            (0.64, 0.0),
        ],
        segments=28,
    )
    for i in range(4):
        angle = math.radians(45 + 90 * i)
        top = (math.cos(angle) * 0.10, math.sin(angle) * 0.10, 0.60)
        foot = (math.cos(angle) * 0.16, math.sin(angle) * 0.16, 0.0)
        cone_between(walnut, foot, top, 0.014, 0.016, segments=10)
    torus(brass, 0.125, 0.007, (0, 0, 0.20), major_segments=28, minor_segments=8)
    return p


def build_pendant():
    p = Prop("pendant", "Pendant")
    brass = p.part("brass")
    cord = p.part("cord")
    glass = p.part("glass_amber")
    bulb = p.part("bulb")
    cylinder(brass, 0.055, 0.014, (0, 0, -0.007), segments=20)
    sphere(brass, 0.018, (0, 0, -0.02), u=12, v=8)
    # Collar is the 1.8 cm brass cylinder at z=-0.52. The cord used to stop 3 cm above it.
    cylinder(cord, 0.0045, 0.504, (0, 0, -0.272), segments=8)
    lathe(
        glass,
        [
            (-0.80, 0.0),
            (-0.785, 0.10),
            (-0.74, 0.155),
            (-0.64, 0.145),
            (-0.56, 0.08),
            (-0.52, 0.035),
            (-0.505, 0.0),
        ],
        segments=40,
    )
    cylinder(brass, 0.028, 0.018, (0, 0, -0.52), segments=14)
    sphere(bulb, 0.03, (0, 0, -0.66), u=16, v=12)
    # Glass bottom was at z=-0.80. Lift the whole lamp so a floor placement stands the shade on z=0.
    for part in p.parts:
        for vert in part.bm.verts:
            vert.co.z += 0.80
    return p


def build_canisters():
    p = Prop("canisters", "Canisters")
    ceramic = p.part("ceramic", bevel=0.0012)
    oak = p.part("oak", bevel=0.001)
    brass = p.part("brass")
    profile = [
        (0.0, 0.0),
        (0.006, 0.046),
        (0.04, 0.052),
        (0.11, 0.058),
        (0.15, 0.048),
        (0.162, 0.044),
        (0.168, 0.0),
    ]
    for index, scale in enumerate((0.78, 1.0, 1.22)):
        x = (index - 1) * 0.14
        verts = lathe(ceramic, profile, segments=20)
        xform(verts, scale=(1, 1, scale), translate=(x, 0, 0))
        lid_z = 0.168 * scale
        cylinder(oak, 0.05, 0.014, (x, 0, lid_z + 0.004), segments=18)
        sphere(brass, 0.01, (x, 0, lid_z + 0.018), u=10, v=8)
    return p


def build_cutting_board():
    p = Prop("cutting-board", "Cutting board")
    oak = p.part("oak", bevel=0.0028, segments=2)
    walnut = p.part("walnut", bevel=0.0015)
    iron = p.part("iron")
    profile = [(-0.16, -0.12), (0.14, -0.12), (0.18, -0.05)]
    for i in range(9):
        angle = -math.pi / 2 + math.pi * i / 8
        profile.append((0.255 + math.cos(angle) * 0.05, math.sin(angle) * 0.05))
    profile += [(0.18, 0.05), (0.14, 0.12), (-0.16, 0.12)]
    extrude(oak, profile, "Z", 0.0, 0.016)
    cut = bmesh.new()
    cylinder(cut, 0.012, 0.06, (0.27, 0, 0.008), segments=14)
    boolean_diff(oak, cut)
    blade = box(iron, 0.16, 0.018, 0.003, (0.04, -0.01, 0.022))
    handle = box(walnut, 0.09, 0.016, 0.01, (-0.08, -0.01, 0.024))
    xform(blade + handle, rotation=(0, 0, math.radians(18)), pivot=(0.0, 0.0, 0.02))
    return p


def build_fruit_bowl():
    p = Prop("fruit-bowl", "Fruit bowl")
    ceramic = p.part("ceramic", bevel=0.001)
    apple = p.part("apple")
    pear = p.part("pear")
    lemon = p.part("lemon")
    orange = p.part("orange")
    leaf = p.part("leaf")
    walnut = p.part("walnut")
    lathe(
        ceramic,
        [
            (0.00, 0.0),
            (0.012, 0.045),
            (0.022, 0.052),
            (0.048, 0.028),
            (0.065, 0.08),
            (0.10, 0.14),
            (0.135, 0.162),
            (0.145, 0.15),
            (0.12, 0.11),
            (0.08, 0.045),
            (0.062, 0.0),
        ],
        segments=28,
    )
    fruits = [
        (apple, (0.02, -0.02, 0.16), (0.055, 0.055, 0.05)),
        (apple, (-0.05, 0.03, 0.15), (0.048, 0.05, 0.046)),
        (orange, (0.05, 0.045, 0.145), (0.046, 0.046, 0.044)),
        (lemon, (-0.02, -0.06, 0.145), (0.032, 0.032, 0.048)),
        (pear, (0.0, 0.01, 0.20), (0.04, 0.04, 0.055)),
    ]
    for mat, center, scale in fruits:
        sphere(mat, 1.0, center, u=16, v=12, scale=scale)
        cylinder(walnut, 0.003, 0.016, (center[0], center[1], center[2] + scale[2] + 0.004), segments=6)
    sphere(leaf, 1.0, (0.03, 0.02, 0.22), u=8, v=6, scale=(0.03, 0.012, 0.012))
    sphere(leaf, 1.0, (-0.01, 0.035, 0.21), u=8, v=6, scale=(0.026, 0.01, 0.014))
    return p


def build_kettle():
    p = Prop("kettle", "Kettle")
    enamel = p.part("enamel", bevel=0.002)
    brass = p.part("brass")
    lathe(
        enamel,
        [
            (0.00, 0.0),
            (0.012, 0.07),
            (0.05, 0.09),
            (0.10, 0.095),
            (0.14, 0.07),
            (0.155, 0.04),
            (0.16, 0.0),
        ],
        segments=24,
    )
    lid = lathe(
        enamel,
        [
            (0.145, 0.0),
            (0.15, 0.045),
            (0.168, 0.04),
            (0.175, 0.0),
        ],
        segments=20,
    )
    del lid
    sphere(brass, 0.012, (0, 0, 0.182), u=12, v=8)
    spout = bezier((0, 0.0, 0.08), (0, -0.15, 0.10), (0, -0.22, 0.145), 14)
    tube(brass, spout, 0.016, segments=10)
    handle = bezier((-0.09, 0, 0.09), (0, 0, 0.30), (0.09, 0, 0.09), 16)
    tube(brass, handle, 0.009, segments=8)
    return p


def build_toaster():
    p = Prop("toaster", "Toaster")
    enamel = p.part("enamel", bevel=0.01, segments=3)
    cavity = p.part("cavity")
    brass = p.part("brass")
    iron = p.part("iron")
    rubber = p.part("rubber")
    box(enamel, 0.30, 0.18, 0.18, (0, 0, 0.10))
    for x in (-0.045, 0.045):
        cut = bmesh.new()
        box(cut, 0.02, 0.09, 0.14, (x, 0, 0.16))
        boolean_diff(enamel, cut)
        box(cavity, 0.016, 0.08, 0.01, (x, 0, 0.188))
    cylinder(brass, 0.014, 0.012, (0.0, -0.10, 0.05), axis="Y", segments=12)
    # Side lever.
    cylinder(iron, 0.006, 0.07, (0.162, 0, 0.10), axis="Z", segments=8)
    box(brass, 0.012, 0.02, 0.016, (0.168, 0, 0.07))
    cylinder(brass, 0.016, 0.01, (-0.155, 0, 0.11), axis="X", segments=14)
    for x in (-0.10, 0.10):
        cylinder(rubber, 0.012, 0.006, (x, 0.05, 0.003), segments=8)
        cylinder(rubber, 0.012, 0.006, (x, -0.05, 0.003), segments=8)
    return p


def build_saucepan():
    p = Prop("saucepan", "Saucepan")
    copper = p.part("copper")
    oak = p.part("oak", bevel=0.0015)
    brass = p.part("brass")
    cylinder(copper, 0.09, 0.09, (0, 0, 0.055), radius2=0.098, segments=24)
    torus(copper, 0.098, 0.006, (0, 0, 0.10), major_segments=24, minor_segments=6)
    box(copper, 0.04, 0.012, 0.008, (0.11, 0, 0.07))
    box(oak, 0.16, 0.02, 0.012, (0.20, 0, 0.078))
    cylinder(brass, 0.008, 0.016, (0.275, 0, 0.078), axis="X", segments=8)
    torus(copper, 0.02, 0.004, (-0.09, 0, 0.07), axis="Y", major_segments=14, minor_segments=6)
    lid = lathe(
        copper,
        [
            (0.105, 0.0),
            (0.11, 0.085),
            (0.125, 0.04),
            (0.13, 0.0),
        ],
        segments=20,
    )
    del lid
    sphere(brass, 0.012, (0, 0, 0.138), u=12, v=8)
    return p


def build_bread_box():
    p = Prop("bread-box", "Bread box")
    oak = p.part("oak", bevel=0.0022)
    cavity = p.part("cavity")
    loaf = p.part("loaf", bevel=0.004, segments=2)
    brass = p.part("brass")
    box(oak, 0.42, 0.28, 0.16, (0, 0, 0.08))
    cut = bmesh.new()
    box(cut, 0.36, 0.22, 0.16, (0, -0.005, 0.14))
    boolean_diff(oak, cut)
    box(cavity, 0.34, 0.20, 0.08, (0, -0.005, 0.10))
    sphere(loaf, 1.0, (0, -0.01, 0.10), u=16, v=10, scale=(0.11, 0.07, 0.045))
    lid = box(oak, 0.43, 0.29, 0.016, (0, 0, 0.172))
    xform(lid, rotation=(-math.radians(56), 0, 0), pivot=(0, 0.145, 0.164))
    cylinder(brass, 0.01, 0.04, (-0.16, 0.145, 0.164), axis="X", segments=10)
    cylinder(brass, 0.01, 0.04, (0.16, 0.145, 0.164), axis="X", segments=10)
    box(brass, 0.03, 0.012, 0.02, (0, -0.15, 0.20))
    return p


def build_dish_rack():
    p = Prop("dish-rack", "Dish rack")
    oak = p.part("oak", bevel=0.0016)
    ceramic = p.part("ceramic", bevel=0.001)
    walnut = p.part("walnut")
    profile = [(-0.12, 0.015), (0.12, 0.015), (0.12, 0.16), (0.05, 0.22), (-0.05, 0.22), (-0.12, 0.16)]
    for x in (-0.18, 0.18):
        extrude(oak, profile, "X", x - 0.008, x + 0.008)
    box(oak, 0.36, 0.24, 0.012, (0, 0, 0.012))
    for y in (-0.07, -0.02, 0.03, 0.08):
        cylinder(walnut, 0.005, 0.36, (0, y, 0.09), axis="X", segments=8)
    for index, x in enumerate((-0.08, -0.02, 0.05)):
        plate = cylinder(ceramic, 0.095, 0.008, (0, 0, 0), axis="Y", segments=22)
        xform(plate, rotation=(math.radians(-18), 0, math.radians(-8)), translate=(x, -0.02 + index * 0.01, 0.12))
    cup = lathe(
        ceramic,
        [
            (0.0, 0.0),
            (0.004, 0.028),
            (0.05, 0.032),
            (0.07, 0.038),
            (0.055, 0.02),
            (0.02, 0.0),
        ],
        segments=14,
    )
    xform(cup, rotation=(math.radians(72), 0.3, 0.4), translate=(0.10, 0.02, 0.07))
    return p


def build_utensil_crock():
    p = Prop("utensil-crock", "Spoon crock")
    ceramic = p.part("ceramic", bevel=0.0012)
    oak = p.part("oak")
    lathe(
        ceramic,
        [
            (0.0, 0.0),
            (0.008, 0.055),
            (0.04, 0.06),
            (0.12, 0.07),
            (0.15, 0.062),
            (0.145, 0.045),
            (0.08, 0.0),
        ],
        segments=22,
    )
    for tip, head in (
        ((-0.015, -0.01, 0.09), (-0.045, -0.05, 0.24)),
        ((0.0, 0.012, 0.09), (0.015, 0.055, 0.26)),
        ((0.016, -0.008, 0.09), (0.055, -0.02, 0.23)),
        ((-0.008, 0.016, 0.09), (-0.02, 0.06, 0.22)),
    ):
        cone_between(oak, tip, head, 0.005, 0.0065, segments=6)
        sphere(oak, 0.015, head, u=10, v=8, scale=(1.0, 0.58, 1.15))
    return p


CATALOG = [
    build_base_cabinet,
    build_wall_cabinet,
    build_glass_cabinet,
    build_drawer_stack,
    build_counter,
    build_island,
    build_sink,
    build_faucet,
    build_stove,
    build_oven,
    build_range_hood,
    build_fridge,
    build_dishwasher,
    build_microwave,
    build_pantry,
    build_table,
    build_chair_spindle,
    build_chair_cushion,
    build_stool,
    build_pendant,
    build_canisters,
    build_cutting_board,
    build_fruit_bowl,
    build_kettle,
    build_toaster,
    build_saucepan,
    build_bread_box,
    build_dish_rack,
    build_utensil_crock,
]
