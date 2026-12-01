"""Author Hearth's original living-room catalog and export binary glTF.

    blender --background --python art/blender/props/living/build_living.py -- --only=sofa

Designs are original. Nothing here is copied from a shipped life-sim mesh or name.
"""

from __future__ import annotations

import json
import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Quaternion, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import kit

SHOTS = "/tmp/living-shots"
CLAY = "#C4624E"
SAGE = "#7E947C"
OCHRE = "#D39A4A"
CREAM = "#F3E6D4"
INK = "#2C3A40"
LINEN = "#E7D5CC"
ROSE = "#C48B84"


def _bend(obj: bpy.types.Object, amp_x: float, amp_y: float = 0.0) -> None:
    verts = obj.data.vertices
    zs = [v.co.z for v in verts]
    z0, z1 = min(zs), max(zs)
    span = (z1 - z0) or 1.0
    for vert in verts:
        t = (vert.co.z - z0) / span
        vert.co.x += amp_x * math.sin(t * math.pi)
        vert.co.y += amp_y * math.sin(t * 2.1)
    obj.data.update()


def _flute(obj: bpy.types.Object, waves: int, amp: float) -> None:
    radii = [math.hypot(v.co.x, v.co.y) for v in obj.data.vertices]
    limit = max(radii) * 0.72
    for vert, radius in zip(obj.data.vertices, radii):
        if radius < limit:
            continue
        ang = math.atan2(vert.co.y, vert.co.x)
        bumped = radius + amp * math.sin(ang * waves)
        vert.co.x *= bumped / radius
        vert.co.y *= bumped / radius
    obj.data.update()


def _tuft(obj: bpy.types.Object, points: list[tuple[float, float]], depth: float) -> None:
    top = max(v.co.z for v in obj.data.vertices)
    for vert in obj.data.vertices:
        if vert.co.z < top * 0.35:
            continue
        for px, py in points:
            dist = math.hypot(vert.co.x - px, vert.co.y - py)
            if dist < 0.12:
                vert.co.z -= depth * (1.0 - dist / 0.12) ** 1.6
    obj.data.update()


def _bark(obj: bpy.types.Object) -> None:
    for vert in obj.data.vertices:
        radius = math.hypot(vert.co.x, vert.co.y)
        if radius < 0.015:
            continue
        ang = math.atan2(vert.co.y, vert.co.x)
        bump = 0.0045 * math.sin(ang * 7.0 + vert.co.z * 28.0)
        vert.co.x *= (radius + bump) / radius
        vert.co.y *= (radius + bump) / radius
    obj.data.update()


def _flatten_below(obj: bpy.types.Object, z: float) -> None:
    for vert in obj.data.vertices:
        if vert.co.z < z:
            vert.co.z = z
    obj.data.update()


def _oval(name: str, rx: float, ry: float, thick: float, mat, bevel: float = 0.006) -> bpy.types.Object:
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=48, radius1=1.0, radius2=1.0, depth=thick)
    bmesh.ops.scale(bm, vec=Vector((rx, ry, 1.0)), verts=list(bm.verts))
    kit.safe_bevel(bm, min(bevel, thick * 0.45), 2)
    return kit.to_object(name, bm, mat)


def _band(name: str, rx: float, ry: float, z0: float, z1: float, mat, shrink: float = 0.9) -> bpy.types.Object:
    segs = 40
    bm = bmesh.new()
    rings = {key: [] for key in ("ob", "ot", "ib", "it")}
    for i in range(segs):
        ang = i / segs * math.tau
        c, s = math.cos(ang), math.sin(ang)
        rings["ob"].append(bm.verts.new((c * rx, s * ry, z0)))
        rings["ot"].append(bm.verts.new((c * rx, s * ry, z1)))
        rings["ib"].append(bm.verts.new((c * rx * shrink, s * ry * shrink, z0)))
        rings["it"].append(bm.verts.new((c * rx * shrink, s * ry * shrink, z1)))
    for i in range(segs):
        j = (i + 1) % segs
        bm.faces.new((rings["ob"][i], rings["ob"][j], rings["ot"][j], rings["ot"][i]))
        bm.faces.new((rings["ib"][j], rings["ib"][i], rings["it"][i], rings["it"][j]))
        bm.faces.new((rings["ob"][i], rings["ib"][i], rings["ib"][j], rings["ob"][j]))
        bm.faces.new((rings["ot"][j], rings["it"][j], rings["it"][i], rings["ot"][i]))
    return kit.to_object(name, bm, mat)


def _leaf(name: str, mat, length: float, width: float) -> bpy.types.Object:
    bm = bmesh.new()
    steps = 8
    rings = []
    for i in range(steps):
        t = i / (steps - 1)
        half = math.sin(t * math.pi) ** 0.82 * width * (1.0 - 0.35 * t)
        z = t * length
        fold = half * 0.42
        rings.append(
            (
                bm.verts.new((-half, -fold, z)),
                bm.verts.new((0.0, 0.006, z + 0.004)),
                bm.verts.new((half, -fold, z)),
            )
        )
    for i in range(steps - 1):
        a, b, c = rings[i]
        d, e, f = rings[i + 1]
        bm.faces.new((a, b, e, d))
        bm.faces.new((b, c, f, e))
    obj = kit.to_object(name, bm, mat)
    kit.solidify(obj, 0.0016)
    return obj


def _sit(obj: bpy.types.Object, tilt=(0.0, 0.0, 0.0)) -> bpy.types.Object:
    if any(abs(v) > 1e-6 for v in tilt):
        obj.rotation_euler = tilt
        kit.apply_transforms(obj)
        kit.seat_on_floor(obj)
    return obj


def build_seating(name: str, *, width, depth, seats, arm, cloth, wood_tone, leg_h, back_h, pillow=False) -> bpy.types.Object:
    fabric = kit.fabric(f"{name}_cloth", cloth)
    welt = kit.fabric(f"{name}_welt", CREAM)
    timber = kit.wood(f"{name}_wood", wood_tone)
    brass = kit.metal(f"{name}_brass")
    parts: list = []
    deck_h = 0.11
    deck = kit.soft_box(f"{name}_deck", (width - 0.08, depth - 0.08, deck_h), fabric, bevel=0.018, segments=2)
    kit.put(deck, (0.0, 0.02, leg_h + deck_h * 0.5))
    parts.append(deck)

    back = kit.soft_box(f"{name}_back", (width - 0.28, 0.16, back_h), fabric, bevel=0.03, segments=3, crown=0.012)
    kit.put(back, (0.0, depth * 0.36, leg_h + deck_h + back_h * 0.42), rot=(math.radians(-8), 0.0, 0.0))
    parts.append(back)

    arm_reach = 0.30 if arm == "rolled" else 0.38
    if arm == "rolled":
        roll_r = 0.092
        roll_len = depth * 0.84
        for sign in (-1.0, 1.0):
            roll = kit.cylinder(f"{name}_roll{sign}", roll_r, roll_len, fabric, verts=28)
            kit.put(roll, (sign * (width * 0.5 - 0.10), 0.02, leg_h + 0.30), rot=(math.radians(90), 0.0, 0.0))
            cap = kit.sphere(f"{name}_cap{sign}", roll_r, fabric, 22, 14)
            kit.put(cap, (sign * (width * 0.5 - 0.10), -roll_len * 0.46, leg_h + 0.30))
            panel = kit.soft_box(f"{name}_arm{sign}", (0.15, depth * 0.72, 0.20), fabric, bevel=0.02, segments=2)
            kit.put(panel, (sign * (width * 0.5 - 0.10), 0.02, leg_h + 0.16))
            parts.extend((roll, cap, panel))
    else:
        for sign in (-1.0, 1.0):
            block = kit.soft_box(
                f"{name}_track{sign}",
                (0.15, depth * 0.94, back_h + 0.12),
                fabric,
                bevel=0.034,
                segments=3,
                crown=0.008,
            )
            kit.put(block, (sign * (width * 0.5 - 0.09), 0.0, leg_h + (back_h + 0.12) * 0.48))
            parts.append(block)

    inner = width - arm_reach
    gap = 0.018
    cush_w = (inner - gap * (seats - 1)) / seats
    cush_d = depth * 0.60
    cush_h = 0.15
    for i in range(seats):
        x = -inner * 0.5 + cush_w * 0.5 + i * (cush_w + gap)
        cush = kit.soft_box(f"{name}_seat{i}", (cush_w * 0.96, cush_d, cush_h), fabric, bevel=0.042, segments=3, crown=0.03)
        kit.put(cush, (x, -0.03, leg_h + deck_h + cush_h * 0.42))
        cord = kit.cord_rect(f"{name}_welt{i}", cush_w * 0.84, cush_d * 0.82, 0.008, welt)
        if cord:
            kit.put(cord, (x, -0.03, leg_h + deck_h + cush_h * 0.78))
            parts.append(cord)
        parts.append(cush)
        back_c = kit.soft_box(
            f"{name}_bc{i}",
            (cush_w * 0.94, 0.15, back_h * 0.72),
            fabric,
            bevel=0.038,
            segments=3,
            crown=0.02,
        )
        kit.put(
            back_c,
            (x, depth * 0.26, leg_h + deck_h + cush_h * 0.35 + back_h * 0.34),
            rot=(math.radians(-14), 0.0, 0.0),
        )
        parts.append(back_c)

    if pillow:
        extra = kit.soft_box(f"{name}_throw", (0.36, 0.12, 0.30), welt, bevel=0.04, segments=3, crown=0.02)
        kit.put(extra, (0.08, 0.02, leg_h + deck_h + 0.22), rot=(math.radians(-18), math.radians(8), math.radians(6)))
        parts.append(extra)

    inset_x = width * 0.5 - 0.13
    inset_y = depth * 0.5 - 0.12
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            leg = kit.cylinder(f"{name}_leg{sx}{sy}", 0.028, leg_h, timber, verts=12, radius_top=0.04)
            kit.put(leg, (sx * inset_x, sy * inset_y, leg_h * 0.5))
            cap = kit.cylinder(f"{name}_fer{sx}{sy}", 0.034, 0.014, brass, verts=14)
            kit.put(cap, (sx * inset_x, sy * inset_y, 0.007))
            parts.extend((leg, cap))
        if leg_h > 0.15:
            # Span the leg centers so each end is buried in a leg.
            rail = kit.soft_box(f"{name}_rail{sx}", (0.035, inset_y * 2 - 0.04, 0.028), timber, bevel=0.006, segments=1)
            kit.put(rail, (sx * inset_x, 0.0, leg_h * 0.38))
            parts.append(rail)
    return kit.unite(name, parts)


def build_pillow_square() -> bpy.types.Object:
    cloth = kit.fabric("sq_cloth", CLAY)
    welt = kit.fabric("sq_welt", CREAM)
    body = kit.soft_box("sq_body", (0.46, 0.46, 0.15), cloth, bevel=0.05, segments=4, crown=0.034)
    cord = kit.cord_rect("sq_cord", 0.40, 0.40, 0.009, welt)
    obj = kit.unite("pillow-square", [body, cord])
    return _sit(obj, (math.radians(12), math.radians(-10), math.radians(8)))


def build_pillow_lumbar() -> bpy.types.Object:
    cloth = kit.fabric("lum_cloth", SAGE)
    band_mat = kit.fabric("lum_band", CLAY)
    body = kit.soft_box("lum_body", (0.64, 0.26, 0.15), cloth, bevel=0.045, segments=3, crown=0.026)
    pts = [Vector((0.0, math.cos(a) * 0.115, math.sin(a) * 0.062)) for a in [i / 24 * math.tau for i in range(24)]]
    band = kit.tube("lum_band", pts, 0.012, band_mat, sides=8, cyclic=True)
    obj = kit.unite("pillow-lumbar", [body, band])
    return _sit(obj, (math.radians(8), math.radians(6), math.radians(-4)))


def build_pillow_round() -> bpy.types.Object:
    cloth = kit.fabric("rnd_cloth", CREAM)
    welt = kit.fabric("rnd_welt", CLAY)
    body = kit.sphere("rnd_body", 1.0, cloth, 32, 18)
    body.scale = (0.22, 0.22, 0.08)
    pts = [Vector((math.cos(a) * 0.20, math.sin(a) * 0.20, 0.0)) for a in [i / 28 * math.tau for i in range(28)]]
    cord = kit.tube("rnd_cord", pts, 0.01, welt, sides=8, cyclic=True)
    obj = kit.unite("pillow-round", [body, cord])
    return _sit(obj, (math.radians(18), math.radians(-8), 0.0))


def build_ottoman() -> bpy.types.Object:
    cloth = kit.fabric("ott_cloth", "#8C4E6A")
    timber = kit.wood("ott_wood", "walnut")
    brass = kit.metal("ott_brass")
    top = kit.soft_box("ott_top", (0.70, 0.50, 0.22), cloth, bevel=0.04, segments=3, crown=0.018)
    points = [(-0.15, -0.09), (0.15, -0.09), (-0.15, 0.09), (0.15, 0.09)]
    _tuft(top, points, 0.03)
    parts = [top]
    kit.put(top, (0.0, 0.0, 0.20))
    for px, py in points:
        button = kit.sphere(f"ott_btn{px}{py}", 0.014, brass, 12, 8)
        kit.put(button, (px, py, 0.305))
        parts.append(button)
    plinth = kit.soft_box("ott_plinth", (0.62, 0.42, 0.08), timber, bevel=0.01, segments=2)
    kit.put(plinth, (0.0, 0.0, 0.04))
    parts.append(plinth)
    cord = kit.cord_rect("ott_cord", 0.64, 0.44, 0.008, kit.fabric("ott_welt", CREAM))
    if cord:
        kit.put(cord, (0.0, 0.0, 0.28))
        parts.append(cord)
    return kit.unite("ottoman", parts)


def build_pouf() -> bpy.types.Object:
    leather = kit.pbr("pouf_leather", "#7A3E2A", roughness=0.68, metallic=0.0, specular=0.28)
    stitch = kit.pbr("pouf_stitch", "#3E2418", roughness=0.62, metallic=0.0)
    body = kit.cylinder("pouf_body", 0.30, 0.36, leather, verts=40)
    bm = bmesh.new()
    bm.from_mesh(body.data)
    kit.safe_bevel(bm, 0.045, 3)
    for vert in bm.verts:
        radius = math.hypot(vert.co.x, vert.co.y) / 0.30
        ang = math.atan2(vert.co.y, vert.co.x)
        if vert.co.z > 0:
            vert.co.z += 0.035 * max(0.0, 1.0 - radius * radius)
            vert.co.z -= 0.028 * abs(math.sin(ang * 6.0)) * max(0.0, vert.co.z) ** 1.2
        if vert.co.z < -0.08:
            vert.co.z = -0.08
    bm.to_mesh(body.data)
    bm.free()
    pts = [Vector((math.cos(a) * 0.305, math.sin(a) * 0.305, 0.02)) for a in [i / 36 * math.tau for i in range(36)]]
    band = kit.tube("pouf_band", pts, 0.014, stitch, sides=8, cyclic=True)
    top_pts = [Vector((math.cos(a) * 0.20, math.sin(a) * 0.20, 0.16)) for a in [i / 28 * math.tau for i in range(28)]]
    top_band = kit.tube("pouf_top_band", top_pts, 0.008, stitch, sides=7, cyclic=True)
    return kit.unite("pouf", [body, band, top_band])


def build_coffee_table() -> bpy.types.Object:
    timber = kit.wood("coffee_wood", "walnut")
    shelf_wood = kit.wood("coffee_shelf", "oak")
    page = kit.painted("coffee_page", CREAM, 0.7)
    cover = kit.fabric("coffee_book", INK)
    dish_mat = kit.ceramic("coffee_dish", "#F6EFE6")
    parts = []
    top = _oval("coffee_top", 0.64, 0.36, 0.04, timber, 0.008)
    kit.put(top, (0.0, 0.0, 0.44))
    apron = _band("coffee_apron", 0.66, 0.36, 0.36, 0.42, timber, 0.86)
    shelf = _oval("coffee_lower", 0.62, 0.34, 0.02, shelf_wood, 0.004)
    kit.put(shelf, (0.0, 0.0, 0.16))
    parts.extend((top, apron, shelf))
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            leg = kit.cylinder(f"coffee_leg{sx}{sy}", 0.022, 0.45, timber, verts=12, radius_top=0.03)
            kit.put(leg, (sx * 0.46, sy * 0.22, 0.225))
            parts.append(leg)
    book = kit.soft_box("coffee_book", (0.22, 0.16, 0.02), cover, bevel=0.002, segments=1)
    pages = kit.soft_box("coffee_pages", (0.20, 0.148, 0.012), page, bevel=0.001, segments=1)
    kit.put(book, (-0.16, -0.04, 0.475))
    kit.put(pages, (-0.16, -0.04, 0.468))
    dish = kit.lathe(
        "coffee_dish",
        [(0.0, 0.09), (0.012, 0.085), (0.028, 0.055), (0.04, 0.07)],
        dish_mat,
        28,
    )
    kit.put(dish, (0.16, 0.04, 0.46))
    parts.extend((book, pages, dish))
    return kit.unite("coffee-table", parts)


def build_side_table() -> bpy.types.Object:
    timber = kit.wood("side_wood", "oak")
    brass = kit.metal("side_brass")
    top = _oval("side_top", 0.24, 0.24, 0.03, timber, 0.007)
    _bend(top, 0.0)
    for vert in top.data.vertices:
        if vert.co.z > 0:
            radial = max(0.0, 1.0 - (vert.co.x / 0.24) ** 2 - (vert.co.y / 0.24) ** 2)
            vert.co.z += 0.006 * radial
    top.data.update()
    kit.put(top, (0.0, 0.0, 0.545))
    column = kit.cylinder("side_col", 0.055, 0.46, timber, verts=40)
    _flute(column, 14, 0.006)
    kit.put(column, (0.0, 0.0, 0.30))
    foot = _oval("side_foot", 0.16, 0.16, 0.035, timber, 0.006)
    kit.put(foot, (0.0, 0.0, 0.03))
    ring_a = kit.cylinder("side_ring_a", 0.064, 0.016, brass, verts=28)
    ring_b = kit.cylinder("side_ring_b", 0.07, 0.014, brass, verts=28)
    kit.put(ring_a, (0.0, 0.0, 0.50))
    kit.put(ring_b, (0.0, 0.0, 0.09))
    return kit.unite("side-table", [top, column, foot, ring_a, ring_b])


def _reed(obj: bpy.types.Object, amp: float = 0.0045) -> None:
    for vert in obj.data.vertices:
        if vert.co.y < -0.004:
            vert.co.y -= amp * (0.5 + 0.5 * math.sin(vert.co.x * 110.0))
    obj.data.update()


def build_media_console() -> bpy.types.Object:
    timber = kit.wood("console_wood", "walnut")
    dark = kit.wood("console_dark", "deep")
    brass = kit.metal("console_brass")
    parts = []
    top = kit.soft_box("console_top", (1.68, 0.46, 0.035), timber, bevel=0.006, segments=2)
    kit.put(top, (0.0, 0.0, 0.55))
    parts.append(top)
    for sign, label in ((-1.0, "l"), (1.0, "r")):
        box = kit.soft_box(f"console_box_{label}", (0.58, 0.40, 0.36), timber, bevel=0.008, segments=2)
        kit.put(box, (sign * 0.50, 0.01, 0.34))
        door = kit.soft_box(f"console_door_{label}", (0.52, 0.02, 0.32), timber, bevel=0.004, segments=1)
        _reed(door)
        kit.put(door, (sign * 0.50, -0.20, 0.34))
        pull = kit.cylinder(f"console_pull_{label}", 0.006, 0.12, brass, verts=10)
        kit.put(pull, (sign * 0.50 - sign * 0.16, -0.222, 0.34), rot=(0.0, math.radians(90), 0.0))
        parts.extend((box, door, pull))
    back = kit.soft_box("console_back", (0.40, 0.02, 0.30), dark, bevel=0.003, segments=1)
    kit.put(back, (0.0, 0.16, 0.34))
    mid = kit.soft_box("console_mid", (0.40, 0.36, 0.02), timber, bevel=0.003, segments=1)
    kit.put(mid, (0.0, 0.0, 0.34))
    parts.extend((back, mid))
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            leg = kit.cylinder(f"console_leg{sx}{sy}", 0.026, 0.16, timber, verts=12, radius_top=0.034)
            kit.put(leg, (sx * 0.74, sy * 0.16, 0.08))
            parts.append(leg)
    return kit.unite("media-console", parts)


def build_television() -> bpy.types.Object:
    bezel = kit.pbr("tv_bezel", "#241C18", roughness=0.55, metallic=0.04, specular=0.28)
    timber = kit.wood("tv_wood", "walnut")

    def pixel(x: int, y: int) -> tuple[float, float, float]:
        u, v = x / 319, y / 179
        r, g, b = 0.10, 0.22, 0.28
        if (u - 0.34) ** 2 + (v - 0.58) ** 2 < 0.07:
            r, g, b = 0.78, 0.42, 0.32
        if (u - 0.66) ** 2 * 1.2 + (v - 0.40) ** 2 < 0.05:
            r, g, b = 0.45, 0.58, 0.42
        if abs((u - 0.2) * 0.6 + (v - 0.15)) < 0.035 and 0.15 < u < 0.8:
            r, g, b = 0.93, 0.86, 0.74
        edge = min(u, v, 1 - u, 1 - v)
        if edge < 0.04:
            shade = edge / 0.04
            r, g, b = r * shade, g * shade, b * shade
        return (r, g, b)

    image = kit.new_image("tv_screen_tex", 320, 180, pixel)
    screen_mat = kit.textured("tv_screen", "#16303A", image, roughness=0.22, specular=0.45, emission="#D7E4EA", emission_strength=0.12)
    panel = kit.soft_box("tv_panel", (1.16, 0.05, 0.68), bezel, bevel=0.03, segments=3)
    kit.put(panel, (0.0, 0.0, 0.50))
    screen = kit.soft_box("tv_glass", (1.04, 0.012, 0.56), screen_mat, bevel=0.016, segments=2)
    kit.planar_uv(screen, 1.04, 0.56)
    # planar_uv uses XY; the screen's face is XZ because it's thin in Y. Rebuild a proper UV below.
    bm = bmesh.new()
    bm.from_mesh(screen.data)
    layer = bm.loops.layers.uv[0]
    for face in bm.faces:
        for loop in face.loops:
            co = loop.vert.co
            loop[layer].uv = (co.x / 1.04 + 0.5, co.z / 0.56 + 0.5)
    bm.to_mesh(screen.data)
    bm.free()
    screen["uv_locked"] = 1
    kit.put(screen, (0.0, -0.028, 0.50))
    neck = kit.soft_box("tv_neck", (0.11, 0.08, 0.16), timber, bevel=0.014, segments=2)
    kit.put(neck, (0.0, 0.01, 0.13))
    foot = _oval("tv_foot", 0.30, 0.13, 0.028, timber, 0.006)
    kit.put(foot, (0.0, 0.02, 0.04))
    return kit.unite("television", [panel, screen, neck, foot])


def build_bookshelf() -> bpy.types.Object:
    timber = kit.wood("shelf_wood", "oak")
    dark = kit.wood("shelf_back", "deep")
    page = kit.painted("shelf_page", "#F6F1E6", 0.72)
    covers = [kit.fabric(f"shelf_cover_{i}", color) for i, color in enumerate(
        ["#8C3E32", "#E7D3C4", "#2C3A40", "#7E947C", "#C47A3A", "#6B422C", "#D7C4A8", "#3E4F5C", "#A35648", "#E2C9A0"]
    )]
    parts = []
    for sign in (-1.0, 1.0):
        side = kit.soft_box(f"shelf_side{sign}", (0.028, 0.32, 1.72), timber, bevel=0.004, segments=1)
        kit.put(side, (sign * 0.45, 0.0, 0.90))
        parts.append(side)
    back = kit.soft_box("shelf_backpanel", (0.86, 0.012, 1.62), dark, bevel=0.002, segments=1)
    kit.put(back, (0.0, 0.15, 0.90))
    cornice = kit.soft_box("shelf_cornice", (0.98, 0.36, 0.04), timber, bevel=0.006, segments=1)
    kit.put(cornice, (0.0, -0.01, 1.78))
    plinth = kit.soft_box("shelf_plinth", (0.96, 0.34, 0.08), timber, bevel=0.006, segments=1)
    kit.put(plinth, (0.0, 0.0, 0.04))
    parts.extend((back, cornice, plinth))
    levels = [0.16, 0.52, 0.88, 1.24, 1.58]
    for i, z in enumerate(levels):
        board = kit.soft_box(f"shelf_board{i}", (0.88, 0.30, 0.022), timber, bevel=0.003, segments=1)
        kit.put(board, (0.0, 0.0, z))
        parts.append(board)
    rng = random.Random(4)
    plan = {0: 9, 1: 7, 3: 8}
    for level, count in plan.items():
        z = levels[level] + 0.012
        x = -0.38
        for n in range(count):
            w = 0.028 + rng.random() * 0.026
            h = 0.22 + rng.random() * 0.10
            d = 0.18 + rng.random() * 0.02
            if x + w > 0.40:
                break
            cover = covers[n % len(covers)]
            book = kit.soft_box(f"book_{level}_{n}", (w, d, h), cover, bevel=0.0012, segments=1)
            pages = kit.soft_box(f"pages_{level}_{n}", (w * 0.86, 0.004, h * 0.9), page, bevel=0.0004, segments=1)
            lean = (rng.random() - 0.5) * 0.12
            y = -0.02 + (0.03 if n % 4 == 0 else 0.0)
            cx = x + w * 0.5
            kit.put(book, (cx, y, z + h * 0.5), rot=(0.0, 0.0, lean))
            kit.put(pages, (cx, y - d * 0.5, z + h * 0.5), rot=(0.0, 0.0, lean))
            parts.extend((book, pages))
            x += w + 0.006
    bowl = kit.lathe("shelf_bowl", [(0.0, 0.07), (0.02, 0.075), (0.06, 0.05), (0.09, 0.055)], kit.ceramic("shelf_bowl_mat", "#F4E4D4"), 24)
    kit.put(bowl, (0.0, -0.02, levels[2] + 0.02))
    parts.append(bowl)
    return kit.unite("bookshelf", parts, uv_scale=1.6)


def build_floor_lamp() -> bpy.types.Object:
    stone = kit.stone("lamp_marble", "#E7E0D6")
    brass = kit.metal("lamp_brass")
    linen = kit.fabric("lamp_linen", "#F4E2C8", roughness=0.7)
    glow = kit.pbr("lamp_glow", "#FFC48A", roughness=0.4, emission="#FFB36A", emission_strength=2.2, specular=0.2)
    foot = _oval("fl_foot", 0.18, 0.18, 0.045, stone, 0.008)
    kit.put(foot, (0.0, 0.0, 0.03))
    pts = []
    for i in range(22):
        t = i / 21
        z = 0.07 + math.sin(t * math.pi * 0.5) * 1.46
        y = -(1.0 - math.cos(t * math.pi * 0.5)) * 0.62
        pts.append(Vector((0.0, y, z)))
    stem = kit.tube("fl_stem", pts, 0.011, brass, sides=10, cyclic=False)
    shade = kit.cylinder("fl_shade", 0.20, 0.28, linen, verts=32, radius_top=0.11)
    inner = kit.cylinder("fl_glow", 0.16, 0.18, glow, verts=24, radius_top=0.09)
    end = pts[-1]
    kit.put(shade, (end.x, end.y, end.z - 0.10))
    kit.put(inner, (end.x, end.y, end.z - 0.12))
    cup = kit.cylinder("fl_cup", 0.02, 0.03, brass, verts=12)
    kit.put(cup, (0.0, 0.0, 0.055))
    finial = kit.sphere("fl_finial", 0.016, brass, 12, 8)
    kit.put(finial, (end.x, end.y, end.z + 0.06))
    return kit.unite("floor-lamp", [foot, stem, shade, inner, cup, finial])


def build_table_lamp() -> bpy.types.Object:
    glaze = kit.ceramic("tl_glaze", "#F6EFE4", 0.2)
    linen = kit.fabric("tl_linen", "#F0D2BE", 0.68)
    brass = kit.metal("tl_brass")
    glow = kit.pbr("tl_glow", "#FFC48A", roughness=0.45, emission="#FFB36A", emission_strength=1.6)
    base = kit.lathe(
        "tl_base",
        [
            (0.00, 0.09),
            (0.02, 0.105),
            (0.045, 0.07),
            (0.09, 0.045),
            (0.18, 0.11),
            (0.28, 0.125),
            (0.36, 0.08),
            (0.42, 0.04),
            (0.47, 0.055),
            (0.50, 0.045),
        ],
        glaze,
        36,
    )
    shade = kit.cylinder("tl_shade", 0.15, 0.20, linen, verts=28, radius_top=0.08)
    inner = kit.cylinder("tl_inner", 0.12, 0.14, glow, verts=20, radius_top=0.065)
    kit.put(shade, (0.0, 0.0, 0.64))
    kit.put(inner, (0.0, 0.0, 0.63))
    finial = kit.sphere("tl_finial", 0.016, brass, 12, 8)
    kit.put(finial, (0.0, 0.0, 0.76))
    neck = kit.cylinder("tl_neck", 0.012, 0.04, brass, verts=10)
    kit.put(neck, (0.0, 0.0, 0.52))
    return kit.unite("table-lamp", [base, shade, inner, finial, neck])


def build_rug() -> bpy.types.Object:
    width, depth = 720, 480

    def pixel(x: int, y: int) -> tuple[float, float, float]:
        u, v = x / (width - 1), y / (depth - 1)
        cu, cv = u - 0.5, v - 0.5
        sand = (0.90, 0.80, 0.66)
        clay = (0.70, 0.32, 0.26)
        cream = (0.97, 0.93, 0.86)
        pine = (0.24, 0.38, 0.34)
        margin = min(u, v, 1 - u, 1 - v)
        if margin < 0.03:
            col = clay
        elif margin < 0.042:
            col = cream
        elif margin < 0.058:
            col = pine
        elif margin < 0.07:
            col = cream
        else:
            col = sand
            fx = (abs(cu) % 0.055) / 0.055 - 0.5
            fy = (abs(cv) % 0.075) / 0.075 - 0.5
            if abs(fx) + abs(fy) < 0.14:
                col = (0.84, 0.72, 0.58)
            diamond = abs(cu) / 0.15 + abs(cv) / 0.20
            if diamond < 1.0:
                col = clay if diamond > 0.8 else cream
                inner = abs(cu) / 0.085 + abs(cv) / 0.11
                if inner < 1.0:
                    col = pine if inner > 0.7 else (0.83, 0.50, 0.34)
                    if abs(cu) / 0.032 + abs(cv) / 0.042 < 1.0:
                        col = cream
            for sx, sy in ((-1, -1), (1, -1), (-1, 1), (1, 1)):
                dx, dy = cu - sx * 0.33, cv - sy * 0.28
                if abs(dx) + abs(dy) < 0.055:
                    col = pine
                if math.hypot(dx, dy) < 0.022:
                    col = clay
        grain = 0.012 * math.sin(x * 0.37 + y * 0.21)
        return tuple(c + grain for c in col)

    image = kit.new_image("rug_tex", width, depth, pixel)
    cloth = kit.textured("rug_cloth", "#E6CBA8", image, roughness=0.86, specular=0.18)
    fringe_mat = kit.fabric("rug_fringe", "#8C3E32", 0.8)
    body = kit.soft_box("rug_body", (2.40, 1.60, 0.016), cloth, bevel=0.004, segments=1)
    kit.planar_uv(body, 2.40, 1.60)
    parts = [body]
    for i in range(34):
        t = i / 33
        y = (t - 0.5) * 1.48
        for sign in (-1.0, 1.0):
            strand = kit.cylinder(f"fringe_{i}_{sign}", 0.0032, 0.055, fringe_mat, verts=5)
            kit.put(strand, (sign * 1.22, y, 0.02), rot=(math.radians(68 * sign), 0.0, 0.0))
            parts.append(strand)
    return kit.unite("rug", parts, uv_scale=1.0)


def _panel(name: str, width: float, height: float, cloth, hem, side: float) -> bpy.types.Object:
    cols, rows = 34, 46
    bm = bmesh.new()
    grid = []
    for j in range(rows):
        v = j / (rows - 1)
        row = []
        gather = 0.46 + 0.54 * (1.0 - v)
        for i in range(cols):
            u = i / (cols - 1)
            x = (u - 0.5) * width * gather
            wave = math.sin((u * 5.0 + v * 0.35) * math.tau)
            y = wave * 0.05 * (0.55 + 0.45 * math.sin(max(0.15, v) * math.pi))
            z = 0.02 + v * height
            pinch = math.exp(-((z - height * 0.40) ** 2) / (height * height * 0.01))
            outer = side * width * 0.48
            x = x * (1.0 - 0.75 * pinch) + outer * pinch
            y *= 1.0 - 0.8 * pinch
            row.append(bm.verts.new((x, y, z)))
        grid.append(row)
    for j in range(rows - 1):
        for i in range(cols - 1):
            bm.faces.new((grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]))
    obj = kit.to_object(name, bm, cloth)
    obj.data.materials.append(hem)
    kit.solidify(obj, 0.007)
    for poly in obj.data.polygons:
        zs = [obj.data.vertices[i].co.z for i in poly.vertices]
        if sum(zs) / len(zs) < height * 0.055:
            poly.material_index = 1
    return obj


def build_curtains() -> bpy.types.Object:
    cloth = kit.fabric("curtain_cloth", LINEN, 0.74)
    hem = kit.fabric("curtain_hem", ROSE, 0.74)
    brass = kit.metal("curtain_brass")
    height = 2.12
    parts = []
    for sign, label in ((-1.0, "l"), (1.0, "r")):
        panel = _panel(f"curtain_{label}", 0.92, height, cloth, hem, sign)
        kit.put(panel, (sign * 0.50, 0.0, 0.0))
        tie = kit.cylinder(f"curtain_tie_{label}", 0.018, 0.09, hem, verts=12)
        kit.put(tie, (sign * 0.78, 0.0, height * 0.40), rot=(0.0, math.radians(90), 0.0))
        parts.extend((panel, tie))
    rod = kit.cylinder("curtain_rod", 0.016, 2.20, brass, verts=16)
    kit.put(rod, (0.0, 0.02, height + 0.06), rot=(0.0, math.radians(90), 0.0))
    parts.append(rod)
    for sign in (-1.0, 1.0):
        finial = kit.lathe(
            f"curtain_finial_{sign}",
            [(0.0, 0.02), (0.03, 0.034), (0.07, 0.02), (0.09, 0.012)],
            brass,
            16,
        )
        kit.put(finial, (sign * 1.14, 0.02, height + 0.06), rot=(0.0, math.radians(90 * sign), 0.0))
        parts.append(finial)
        for n, u in enumerate((0.15, 0.32, 0.5, 0.68, 0.85)):
            ring = kit.cylinder(f"ring_{sign}_{n}", 0.026, 0.01, brass, verts=12)
            x = sign * (0.18 + u * 0.62)
            kit.put(ring, (x, 0.02, height + 0.06), rot=(0.0, math.radians(90), 0.0))
            parts.append(ring)
    return kit.unite("curtains", parts)


def build_plant() -> bpy.types.Object:
    pot_mat = kit.ceramic("plant_pot", "#E4D2C0", 0.28)
    soil = kit.painted("plant_soil", "#3A2A22", 0.92)
    leaf_a = kit.painted("plant_leaf", "#2A5A38", 0.62)
    leaf_b = kit.painted("plant_leaf_b", "#3E7044", 0.6)
    bark = kit.wood("plant_bark", "deep")
    pot = kit.lathe(
        "plant_pot",
        [(0.0, 0.09), (0.025, 0.11), (0.06, 0.10), (0.16, 0.16), (0.26, 0.15), (0.32, 0.125), (0.35, 0.15), (0.365, 0.14)],
        pot_mat,
        36,
    )
    dirt = kit.cylinder("plant_soil", 0.12, 0.02, soil, verts=24)
    kit.put(dirt, (0.0, 0.0, 0.33))
    trunk = kit.cylinder("plant_trunk", 0.03, 0.78, bark, verts=14, radius_top=0.012)
    _bend(trunk, 0.06, 0.03)
    kit.put(trunk, (0.0, 0.0, 0.72))
    parts = [pot, dirt, trunk]
    rng = random.Random(9)
    specs = [
        (Vector((0.04, 0.02, 0.70)), Vector((0.28, 0.10, 0.22))),
        (Vector((0.05, 0.0, 0.82)), Vector((-0.26, 0.14, 0.18))),
        (Vector((0.02, -0.02, 0.90)), Vector((0.10, -0.28, 0.16))),
        (Vector((0.06, 0.02, 1.00)), Vector((0.22, -0.06, 0.20))),
        (Vector((0.03, 0.0, 1.08)), Vector((-0.16, -0.12, 0.18))),
        (Vector((0.02, 0.01, 1.16)), Vector((0.05, 0.22, 0.16))),
    ]
    mats = (leaf_a, leaf_b)
    for b, (origin, direction) in enumerate(specs):
        length = direction.length
        branch = kit.cylinder(f"branch_{b}", 0.012, length, bark, verts=8, radius_top=0.004)
        mid = origin + direction * 0.5
        branch.location = mid
        branch.rotation_euler = direction.to_track_quat("Z", "Y").to_euler()
        parts.append(branch)
        for k in range(8):
            t = 0.3 + 0.65 * (k / 7)
            pos = origin + direction * t
            outward = Vector((pos.x, pos.y, 0.0))
            if outward.length < 0.05:
                outward = Vector((1.0, 0.2, 0.0))
            outward.normalize()
            aim = (outward * 0.75 + Vector((0.0, 0.0, 0.85)) + direction.normalized() * 0.25).normalized()
            twist = rng.uniform(-0.5, 0.5)
            quat = aim.to_track_quat("Z", "Y") @ Quaternion((0.0, 0.0, 1.0), twist)
            leaf = _leaf(f"leaf_{b}_{k}", mats[(b + k) % 2], 0.16 + rng.random() * 0.06, 0.055 + rng.random() * 0.02)
            leaf.location = pos
            leaf.rotation_euler = quat.to_euler()
            scale = 0.85 + rng.random() * 0.4
            leaf.scale = (scale, scale, scale)
            parts.append(leaf)
    return kit.unite("plant", parts)


def build_fireplace() -> bpy.types.Object:
    plaster = kit.painted("fire_plaster", "#F4EDE4", 0.62)
    stone = kit.stone("fire_stone", "#D9CBB8")
    brick_mat = kit.brick("fire_brick")
    soot = kit.painted("fire_soot", "#2A211C", 0.8)
    timber = kit.wood("fire_log", "deep")
    end = kit.painted("fire_end", "#E4C7A2", 0.7)
    brass = kit.metal("fire_brass")
    flame_mat = kit.pbr("fire_flame", "#FF7A32", roughness=0.45, emission="#FF6A24", emission_strength=1.5, specular=0.1)
    ember = kit.pbr("fire_ember", "#FF9A45", roughness=0.5, emission="#FF8A38", emission_strength=1.1)
    parts = []
    hearth = kit.soft_box("fire_hearth", (1.52, 0.78, 0.08), stone, bevel=0.01, segments=2)
    kit.put(hearth, (0.0, -0.08, 0.04))
    parts.append(hearth)
    for sign in (-1.0, 1.0):
        pier = kit.soft_box(f"fire_pier{sign}", (0.24, 0.40, 1.00), plaster, bevel=0.012, segments=2)
        kit.put(pier, (sign * 0.52, 0.02, 0.58))
        parts.append(pier)
    breast = kit.soft_box("fire_breast", (0.80, 0.40, 0.22), plaster, bevel=0.01, segments=2)
    kit.put(breast, (0.0, 0.02, 1.02))
    mantel = kit.soft_box("fire_mantel", (1.46, 0.52, 0.07), plaster, bevel=0.012, segments=2)
    kit.put(mantel, (0.0, -0.04, 1.16))
    lip = kit.soft_box("fire_lip", (1.20, 0.44, 0.035), plaster, bevel=0.006, segments=1)
    kit.put(lip, (0.0, 0.0, 1.10))
    parts.extend((breast, mantel, lip))
    inner = kit.soft_box("fire_back", (0.72, 0.04, 0.62), brick_mat, bevel=0.004, segments=1)
    kit.put(inner, (0.0, 0.16, 0.48))
    floor = kit.soft_box("fire_floor", (0.72, 0.30, 0.03), soot, bevel=0.002, segments=1)
    kit.put(floor, (0.0, 0.0, 0.12))
    parts.extend((inner, floor))
    for sign in (-1.0, 1.0):
        cheek = kit.soft_box(f"fire_cheek{sign}", (0.03, 0.26, 0.58), brick_mat, bevel=0.003, segments=1)
        kit.put(cheek, (sign * 0.34, 0.02, 0.46))
        parts.append(cheek)
        post = kit.cylinder(f"andiron_{sign}", 0.012, 0.22, brass, verts=10)
        kit.put(post, (sign * 0.22, -0.06, 0.24))
        foot = kit.sphere(f"andiron_foot_{sign}", 0.02, brass, 12, 8)
        kit.put(foot, (sign * 0.22, -0.10, 0.12))
        hook_pts = [Vector((sign * 0.22, -0.06 + math.sin(a) * 0.05, 0.34 + (1 - math.cos(a)) * 0.05)) for a in [i / 6 * math.pi for i in range(7)]]
        hook = kit.tube(f"andiron_hook_{sign}", hook_pts, 0.007, brass, sides=6)
        parts.extend((post, foot, hook))
    rest = kit.cylinder("andiron_rest", 0.01, 0.50, brass, verts=8)
    kit.put(rest, (0.0, -0.06, 0.20), rot=(0.0, math.radians(90), 0.0))
    parts.append(rest)
    for n, (z, rot) in enumerate(((0.18, 8), (0.24, -14), (0.22, 3))):
        log = kit.cylinder(f"log_{n}", 0.045, 0.46, timber, verts=16)
        _bark(log)
        kit.put(log, (0.0, 0.02, z), rot=(0.0, math.radians(90), math.radians(rot)))
        cap = kit.cylinder(f"logcap_{n}", 0.046, 0.012, end, verts=16)
        kit.put(cap, (0.22, 0.02, z), rot=(0.0, math.radians(90), 0.0))
        parts.extend((log, cap))
    for n, (x, z, sx, sz) in enumerate(((0.0, 0.32, 0.08, 0.16), (-0.08, 0.28, 0.05, 0.11), (0.09, 0.30, 0.045, 0.10))):
        flame = kit.lathe(
            f"flame_{n}",
            [(0.0, 0.01), (0.02, sx), (0.08, sx * 0.7), (sz, 0.004)],
            flame_mat if n == 0 else ember,
            12,
        )
        _bend(flame, 0.02 if n != 1 else -0.02)
        kit.put(flame, (x, -0.02, z))
        parts.append(flame)
    return kit.unite("fireplace", parts)


def build_media_wall() -> bpy.types.Object:
    timber = kit.wood("wall_wood", "walnut")
    oak = kit.wood("wall_oak", "oak")
    plaster = kit.painted("wall_rail", "#F4EDE4", 0.6)
    parts = []
    span = 2.16
    slat_w, gap = 0.046, 0.02
    step = slat_w + gap
    count = int(span / step)
    start = -((count - 1) * step) * 0.5
    for i in range(count):
        proud = 0.014 if i % 6 == 0 else 0.0
        slat = kit.soft_box(f"slat_{i}", (slat_w * 0.9, 0.038 + proud, 1.96), timber, bevel=0.006, segments=1)
        kit.put(slat, (start + i * step, -proud * 0.5, 1.02))
        parts.append(slat)
    for z, name in ((0.06, "toe"), (2.02, "cap")):
        rail = kit.soft_box(f"wall_{name}", (span + 0.04, 0.06, 0.05), plaster, bevel=0.006, segments=1)
        kit.put(rail, (0.0, -0.01, z))
        parts.append(rail)
    shelf = kit.soft_box("wall_shelf", (1.15, 0.22, 0.03), oak, bevel=0.005, segments=1)
    kit.put(shelf, (0.0, -0.08, 1.22))
    parts.append(shelf)
    for sign in (-1.0, 1.0):
        bracket = kit.soft_box(f"wall_br{sign}", (0.035, 0.16, 0.10), timber, bevel=0.006, segments=1)
        kit.put(bracket, (sign * 0.42, -0.04, 1.15))
        parts.append(bracket)
    bowl = kit.lathe("wall_bowl", [(0.0, 0.08), (0.03, 0.09), (0.07, 0.05)], kit.ceramic("wall_bowl_mat", "#F6EFE6"), 24)
    kit.put(bowl, (-0.22, -0.08, 1.25))
    book = kit.soft_box("wall_book", (0.18, 0.14, 0.025), kit.fabric("wall_book_cloth", INK), bevel=0.002, segments=1)
    kit.put(book, (0.22, -0.08, 1.25))
    parts.extend((bowl, book))
    return kit.unite("media-wall", parts, uv_scale=1.4)


def build_throw() -> bpy.types.Object:
    width, height = 160, 96

    def pixel(x: int, y: int) -> tuple[float, float, float]:
        bx = (x % 10) - 5
        by = (y % 8) - 4
        bump = math.exp(-(bx * bx + by * by) / 10.0)
        band = (x // 8) % 9 == 0
        base = (0.72, 0.36, 0.30) if band else (0.93, 0.86, 0.76)
        v = 0.86 + 0.16 * bump
        return tuple(c * v for c in base)

    image = kit.new_image("throw_tex", width, height, pixel)
    cloth = kit.textured("throw_cloth", CREAM, image, roughness=0.84, specular=0.16)
    parts = []
    for layer in range(4):
        cols, rows = 26, 16
        bm = bmesh.new()
        grid = []
        for j in range(rows):
            v = j / (rows - 1)
            row = []
            for i in range(cols):
                u = i / (cols - 1)
                x = (u - 0.5) * 0.62
                y = (v - 0.5) * 0.46
                z = 0.025 * layer + 0.012 * math.sin((u * 2.0 + layer) * math.tau) * math.sin(v * math.pi)
                z += 0.008 * math.sin(v * 3.0 + layer)
                row.append(bm.verts.new((x, y, z)))
            grid.append(row)
        for j in range(rows - 1):
            for i in range(cols - 1):
                bm.faces.new((grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]))
        sheet = kit.to_object(f"throw_layer_{layer}", bm, cloth)
        kit.solidify(sheet, 0.01)
        kit.put(sheet, (layer * 0.015, layer * -0.02, 0.0))
        parts.append(sheet)
    roll = kit.cylinder("throw_roll", 0.045, 0.46, cloth, verts=18)
    kit.put(roll, (0.34, 0.0, 0.05), rot=(math.radians(90), 0.0, 0.0))
    parts.append(roll)
    return kit.unite("throw", parts, uv_scale=3.0)


def build_frame() -> bpy.types.Object:
    timber = kit.wood("frame_wood", "walnut")
    brass = kit.metal("frame_brass")

    def pixel(x: int, y: int) -> tuple[float, float, float]:
        u, v = x / 255, y / 319
        col = (0.93, 0.86, 0.76)
        if (u - 0.40) ** 2 + (v - 0.62) ** 2 < 0.06:
            col = (0.74, 0.36, 0.28)
        if (u - 0.64) ** 2 * 1.3 + (v - 0.42) ** 2 < 0.045:
            col = (0.42, 0.52, 0.40)
        dist = math.hypot(u - 0.32, v - 0.30)
        if 0.16 < dist < 0.20:
            col = (0.24, 0.30, 0.34)
        if abs(u - 0.5) < 0.015 and 0.18 < v < 0.78:
            col = (0.86, 0.72, 0.48)
        return col

    image = kit.new_image("frame_art", 256, 320, pixel)
    art = kit.textured("frame_art_mat", CREAM, image, roughness=0.7, specular=0.2)
    back = kit.soft_box("frame_back", (0.60, 0.02, 0.76), timber, bevel=0.004, segments=1)
    canvas = kit.soft_box("frame_canvas", (0.46, 0.012, 0.60), art, bevel=0.002, segments=1)
    bm = bmesh.new()
    bm.from_mesh(canvas.data)
    layer = bm.loops.layers.uv.new("UVMap")
    for face in bm.faces:
        for loop in face.loops:
            co = loop.vert.co
            loop[layer].uv = (co.x / 0.46 + 0.5, co.z / 0.60 + 0.5)
    bm.to_mesh(canvas.data)
    bm.free()
    canvas["uv_locked"] = 1
    kit.put(canvas, (0.0, -0.014, 0.0))
    parts = [back, canvas]
    bars = [
        ("top", (0.64, 0.04, 0.055), (0.0, -0.02, 0.36)),
        ("bot", (0.64, 0.04, 0.055), (0.0, -0.02, -0.36)),
        ("left", (0.055, 0.04, 0.72), (-0.292, -0.02, 0.0)),
        ("right", (0.055, 0.04, 0.72), (0.292, -0.02, 0.0)),
    ]
    for label, size, loc in bars:
        bar = kit.soft_box(f"frame_{label}", size, timber, bevel=0.008, segments=2)
        kit.put(bar, loc)
        parts.append(bar)
        liner = kit.soft_box(f"frame_liner_{label}", (size[0] * 0.72, 0.012, size[2] * 0.45), brass, bevel=0.002, segments=1)
        kit.put(liner, (loc[0], loc[1] - 0.01, loc[2]))
        parts.append(liner)
    for sign in (-1.0, 1.0):
        leg = kit.cylinder(f"frame_leg_{sign}", 0.009, 0.36, timber, verts=8)
        kit.put(leg, (sign * 0.16, 0.12, 0.02), rot=(math.radians(22), 0.0, math.radians(8 * sign)))
        parts.append(leg)
    brace = kit.cylinder("frame_brace", 0.006, 0.22, timber, verts=6)
    kit.put(brace, (0.0, 0.16, 0.22), rot=(0.0, math.radians(90), 0.0))
    parts.append(brace)
    obj = kit.unite("picture-frame", parts)
    return _sit(obj, (math.radians(-12), 0.0, 0.0))


def builders() -> list[tuple[str, str, str, str, object]]:
    return [
        ("sofa", "sofa.glb", "Rolled sofa", "hero", lambda: build_seating("sofa", width=2.18, depth=0.92, seats=3, arm="rolled", cloth=CLAY, wood_tone="walnut", leg_h=0.13, back_h=0.58)),
        ("loveseat", "loveseat.glb", "Track loveseat", "hero", lambda: build_seating("loveseat", width=1.58, depth=0.88, seats=2, arm="track", cloth=SAGE, wood_tone="oak", leg_h=0.14, back_h=0.46)),
        ("armchair", "armchair.glb", "Club chair", "hero", lambda: build_seating("armchair", width=0.92, depth=0.90, seats=1, arm="rolled", cloth=OCHRE, wood_tone="walnut", leg_h=0.18, back_h=0.48, pillow=True)),
        ("ottoman", "ottoman.glb", "Tufted ottoman", "hero", build_ottoman),
        ("pillow-square", "pillow-square.glb", "Piped pillow", "hero", build_pillow_square),
        ("pillow-lumbar", "pillow-lumbar.glb", "Banded lumbar", "hero", build_pillow_lumbar),
        ("pillow-round", "pillow-round.glb", "Round pillow", "hero", build_pillow_round),
        ("pouf", "pouf.glb", "Stitched pouf", "hero", build_pouf),
        ("coffee-table", "coffee-table.glb", "Oval coffee table", "hero", build_coffee_table),
        ("side-table", "side-table.glb", "Fluted side table", "hero", build_side_table),
        ("media-console", "media-console.glb", "Reeded console", "hero", build_media_console),
        ("television", "television.glb", "Pane television", "front", build_television),
        ("bookshelf", "bookshelf.glb", "Open bookshelf", "hero", build_bookshelf),
        ("floor-lamp", "floor-lamp.glb", "Arc floor lamp", "tall", build_floor_lamp),
        ("table-lamp", "table-lamp.glb", "Gourd table lamp", "hero", build_table_lamp),
        ("rug", "rug.glb", "Medallion rug", "high", build_rug),
        ("curtains", "curtains.glb", "Tied curtains", "front", build_curtains),
        ("plant", "plant.glb", "Broadleaf plant", "hero", build_plant),
        ("fireplace", "fireplace.glb", "Mantel fireplace", "hero", build_fireplace),
        ("media-wall", "media-wall.glb", "Slat media wall", "front", build_media_wall),
        ("throw", "throw.glb", "Knit throw", "high", build_throw),
        ("picture-frame", "picture-frame.glb", "Framed study", "hero", build_frame),
    ]


def _args() -> tuple[set[str], bool]:
    extra = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    only: set[str] = set()
    render = True
    for token in extra:
        if token == "--norender":
            render = False
        elif token.startswith("--only="):
            only = {part.strip() for part in token.split("=", 1)[1].split(",") if part.strip()}
    return only, render


def main() -> None:
    only, do_render = _args()
    kit.fresh()
    manifest = []
    made: list[tuple[bpy.types.Object, str]] = []
    for stem, filename, label, view, builder in builders():
        if only and stem not in only:
            continue
        print("building", stem, flush=True)
        obj = builder()
        print(kit.mesh_stats(obj), flush=True)
        path = kit.export_glb(obj, filename)
        print("exported", path, flush=True)
        shot = os.path.join(SHOTS, f"{stem}.png")
        if do_render:
            kit.render_catalog(obj, shot, view)
            print("rendered", shot, flush=True)
        manifest.append({"file": shot, "label": label, "stem": stem})
        made.append((obj, filename))
    os.makedirs(SHOTS, exist_ok=True)
    with open(os.path.join(SHOTS, "manifest.json"), "w", encoding="utf-8") as handle:
        json.dump(manifest, handle, indent=2)
    if only:
        return
    for obj in bpy.data.objects:
        obj.hide_render = False
    cursor = 0.0
    for obj, _filename in made:
        low, high = kit.bounds(obj)
        width = max(0.4, high.x - low.x)
        obj.location.x = cursor
        cursor += width + 0.45
    bpy.ops.wm.save_as_mainfile(filepath=kit.BLEND_PATH)
    print("blend", kit.BLEND_PATH, flush=True)


if __name__ == "__main__":
    main()
