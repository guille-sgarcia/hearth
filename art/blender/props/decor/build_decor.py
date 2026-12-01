"""Original Hearth decor, authored in Blender and exported to glTF.

    blender --background --python art/blender/props/decor/build_decor.py -- \\
        --out public/models/props/decor --tiles /tmp/hearth-decor-tiles

Room furniture (beds, sofas, kitchen appliances, toilets, dining tables) is
owned by other catalogs and is not built here.
"""

from __future__ import annotations

import json
import math
import os
import sys
import traceback

import bmesh
import bpy
import mathutils

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

from kit import (  # noqa: E402
    TAU,
    Vector,
    adopt,
    aim,
    bezier_tube,
    box_soft,
    clay,
    clear_scene,
    clock_face_image,
    disc,
    empty,
    enable_gltf,
    export_glb,
    freeze_tree,
    lathe,
    leaf,
    mesh_from_bmesh,
    painting,
    pbr,
    rug_image,
    select_tree,
    stripe_image,
    uv_planar,
    uv_sphere,
    weave_image,
    wood,
    world_bounds,
)

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", "..", ".."))
CATALOG: list[dict] = []


def piece(slug: str, label: str, mount: str):
    def wrap(fn):
        CATALOG.append({"slug": slug, "label": label, "mount": mount, "build": fn})
        return fn

    return wrap


def part(root, obj, loc=(0.0, 0.0, 0.0), rot=(0.0, 0.0, 0.0), scale=(1.0, 1.0, 1.0)):
    return adopt(obj, root, loc, rot, scale)


def spun(offset, rot):
    vec = Vector(offset)
    vec.rotate(mathutils.Euler(rot))
    return vec


def torus(name, major, minor, mat, major_seg=16, minor_seg=6):
    """Ring in the XY plane. bmesh has no create_torus in Blender 4.2."""
    bm = bmesh.new()
    rings = []
    for i in range(major_seg):
        angle = i / major_seg * TAU
        center = Vector((math.cos(angle) * major, math.sin(angle) * major, 0.0))
        radial = Vector((math.cos(angle), math.sin(angle), 0.0))
        ring = []
        for j in range(minor_seg):
            beta = j / minor_seg * TAU
            point = center + radial * (math.cos(beta) * minor) + Vector((0.0, 0.0, math.sin(beta) * minor))
            ring.append(bm.verts.new(point))
        rings.append(ring)
    for i in range(major_seg):
        nxt = (i + 1) % major_seg
        for j in range(minor_seg):
            jnx = (j + 1) % minor_seg
            bm.faces.new((rings[i][j], rings[nxt][j], rings[nxt][jnx], rings[i][jnx]))
    return mesh_from_bmesh(name, bm, mat)


def ribbon(name, points, width, mat):
    pts = [Vector(point) for point in points]
    bm = bmesh.new()
    left = []
    right = []
    for index, point in enumerate(pts):
        if index == 0:
            tangent = pts[1] - pts[0]
        elif index == len(pts) - 1:
            tangent = pts[-1] - pts[-2]
        else:
            tangent = pts[index + 1] - pts[index - 1]
        if tangent.length < 1e-6:
            tangent = Vector((0.0, 0.0, 1.0))
        tangent.normalize()
        side = tangent.cross(Vector((0.0, 0.0, 1.0)))
        if side.length < 1e-4:
            side = tangent.cross(Vector((0.0, 1.0, 0.0)))
        side.normalize()
        left.append(bm.verts.new(point + side * width * 0.5))
        right.append(bm.verts.new(point - side * width * 0.5))
    for index in range(len(pts) - 1):
        bm.faces.new((left[index], right[index], right[index + 1], left[index + 1]))
    obj = mesh_from_bmesh(name, bm, mat)
    mod = obj.modifiers.new("cloth", "SOLIDIFY")
    mod.thickness = 0.004
    mod.offset = 0.0
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.modifier_apply(modifier=mod.name)
    return obj


def blossom(root, name, loc, petal_mat, center_mat, scale=1.0):
    for index in range(5):
        angle = index * TAU / 5.0
        petal = uv_sphere(f"{name}_p{index}", 0.016 * scale, petal_mat, u=8, v=6, scale=(1.5, 0.42, 0.85))
        part(
            root,
            petal,
            (
                loc[0] + math.cos(angle) * 0.018 * scale,
                loc[1] + math.sin(angle) * 0.018 * scale,
                loc[2],
            ),
            rot=(0.4, 0.0, angle),
        )
    heart = uv_sphere(f"{name}_c", 0.008 * scale, center_mat, u=8, v=6)
    part(root, heart, loc)


def _last_width(t):
    if t < 0.12:
        return 0.55 + t * 2.0
    if t < 0.72:
        return 0.86 + 0.16 * math.sin((t - 0.12) * 4.2)
    unit = (t - 0.72) / 0.28
    return max(0.06, 0.96 * math.sqrt(max(0.0, 1.0 - unit * unit)))


def _upper(t, kind):
    if t < 0.04 or t > 0.98:
        return 0.0015
    bell = math.sin((t - 0.04) / 0.94 * math.pi)
    if kind == "loafer":
        height = 0.045 * bell
        return height * 0.32 if t < 0.2 else height
    height = 0.058 * bell
    return height * 0.5 if t < 0.16 else height


def shoe(root, name, loc, rot, leather, sole_mat, kind):
    length = 0.26 if kind == "loafer" else 0.275
    bm = bmesh.new()
    stations = 16
    rings = []
    for index in range(stations):
        t = index / (stations - 1)
        y = (t - 0.06) * length
        half = _last_width(t) * (0.05 if kind == "loafer" else 0.054)
        heel = 0.02 if (kind == "loafer" and t < 0.26) else 0.008
        if kind == "sneaker":
            heel = 0.018
        sole_top = heel + (0.014 if kind == "sneaker" else 0.008)
        upper = _upper(t, kind)
        lift = 0.008 * max(0.0, (t - 0.78) / 0.22)
        ring = [
            (0.0, y, lift),
            (-half * 0.55, y, lift + heel * 0.2),
            (-half, y, lift + sole_top),
            (-half * 0.84, y, lift + sole_top + upper * 0.62),
            (-half * 0.28, y, lift + sole_top + upper),
            (0.0, y, lift + sole_top + upper * 1.04),
            (half * 0.28, y, lift + sole_top + upper),
            (half * 0.84, y, lift + sole_top + upper * 0.62),
            (half, y, lift + sole_top),
            (half * 0.55, y, lift + heel * 0.2),
        ]
        rings.append([bm.verts.new(point) for point in ring])
    count = len(rings[0])
    for index in range(stations - 1):
        for jndex in range(count):
            nxt = (jndex + 1) % count
            face = bm.faces.new((rings[index][jndex], rings[index][nxt], rings[index + 1][nxt], rings[index + 1][jndex]))
            cz = sum(vert.co.z for vert in face.verts) / 4.0
            face.material_index = 1 if cz < 0.014 else 0
    heel_cap = bm.faces.new(list(reversed(rings[0])))
    heel_cap.material_index = 1
    toe_cap = bm.faces.new(rings[-1])
    toe_cap.material_index = 0
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    data = bpy.data.meshes.new(name)
    bm.to_mesh(data)
    bm.free()
    for poly in data.polygons:
        poly.use_smooth = True
    obj = bpy.data.objects.new(name, data)
    bpy.context.scene.collection.objects.link(obj)
    obj.data.materials.append(leather)
    obj.data.materials.append(sole_mat)
    part(root, obj, loc, rot)
    if kind == "sneaker":
        lace = pbr(name + "Lace", "#f4efe6", 0.6)
        for index, t in enumerate((0.42, 0.52, 0.62)):
            y = (t - 0.06) * length
            z = 0.018 + _upper(t, kind) + 0.004
            cord = poly_tube(
                f"{name}_lace{index}",
                [(-0.018, y, z), (0.0, y - 0.006, z + 0.004), (0.018, y, z)],
                0.0022,
                lace,
                bevel=2,
            )
            part(root, cord, loc, rot)
    else:
        strap_y = (0.48 - 0.06) * length
        strap_z = 0.016 + _upper(0.48, kind)
        strap = poly_tube(
            f"{name}_strap",
            [(-0.03, strap_y, strap_z), (0.0, strap_y - 0.004, strap_z + 0.004), (0.03, strap_y, strap_z)],
            0.004,
            leather,
            bevel=2,
        )
        part(root, strap, loc, rot)


def arch_points(half_w, spring, arch_r, y, z0, steps=16):
    """Rounded arch with filleted lower corners, sampled for a polyline tube."""
    radius = min(0.04, half_w * 0.28, max(0.012, (spring - z0) * 0.35))
    span = half_w - radius
    pts = []
    for index in range(5):
        pts.append((-span + (2 * span) * index / 4.0, y, z0))
    for index in range(1, 4):
        angle = -math.pi / 2 + index * (math.pi / 2) / 3.0
        pts.append((span + math.cos(angle) * radius, y, z0 + radius + math.sin(angle) * radius))
    pts.append((half_w, y, spring))
    for index in range(1, steps):
        angle = index * math.pi / steps
        pts.append((math.cos(angle) * half_w, y, spring + math.sin(angle) * arch_r))
    pts.append((-half_w, y, spring))
    pts.append((-half_w, y, z0 + radius))
    for index in range(1, 4):
        angle = math.pi + index * (math.pi / 2) / 3.0
        pts.append((-span + math.cos(angle) * radius, y, z0 + radius + math.sin(angle) * radius))
    return pts


def _chaikin(pts, closed, cuts):
    current = [Vector(point) for point in pts]
    for _ in range(cuts):
        nxt = []
        count = len(current)
        pairs = count if closed else count - 1
        for index in range(pairs):
            a = current[index]
            b = current[(index + 1) % count]
            if not closed and index == 0:
                nxt.append(a)
            nxt.append(a * 0.75 + b * 0.25)
            nxt.append(a * 0.25 + b * 0.75)
            if not closed and index == pairs - 1:
                nxt.append(b)
        current = nxt
    return current


def poly_tube(name, points, radius, mat, segs=8, closed=False, bevel=None, radii=None):
    """Tube that follows the given points without bezier overshoot."""
    pts = [Vector(point) for point in points]
    if closed and (pts[0] - pts[-1]).length < 1e-5:
        pts.pop()
    if len(pts) <= 8:
        pts = _chaikin(pts, closed, 2)
        if radii is not None and len(radii) != len(pts):
            radii = None
    count = len(pts)
    tangents = []
    for index, point in enumerate(pts):
        if closed:
            tangent = pts[(index + 1) % count] - pts[(index - 1) % count]
        elif index == 0:
            tangent = pts[1] - pts[0]
        elif index == count - 1:
            tangent = pts[-1] - pts[-2]
        else:
            tangent = pts[index + 1] - pts[index - 1]
        if tangent.length < 1e-8:
            tangent = Vector((0.0, 0.0, 1.0))
        tangents.append(tangent.normalized())
    normal = tangents[0].cross(Vector((0.0, 1.0, 0.0)))
    if normal.length < 1e-4:
        normal = tangents[0].cross(Vector((1.0, 0.0, 0.0)))
    normal.normalize()
    bm = bmesh.new()
    rings = []
    previous = tangents[0]
    for index, (point, tangent) in enumerate(zip(pts, tangents)):
        ring_radius = radius if not radii else radius * radii[min(index, len(radii) - 1)]
        axis = previous.cross(tangent)
        if axis.length > 1e-6 and previous.angle(tangent) > 1e-5:
            axis.normalize()
            normal.rotate(mathutils.Quaternion(axis, previous.angle(tangent)))
        normal = (normal - tangent * normal.dot(tangent))
        if normal.length < 1e-6:
            normal = tangent.cross(Vector((0.0, 0.0, 1.0)))
        normal.normalize()
        binormal = tangent.cross(normal).normalized()
        ring = []
        for seg in range(segs):
            angle = seg / segs * TAU
            ring.append(bm.verts.new(point + (normal * math.cos(angle) + binormal * math.sin(angle)) * ring_radius))
        rings.append(ring)
        previous = tangent
    pairs = count if closed else count - 1
    for index in range(pairs):
        nxt = (index + 1) % count
        for seg in range(segs):
            snx = (seg + 1) % segs
            bm.faces.new((rings[index][seg], rings[index][snx], rings[nxt][snx], rings[nxt][seg]))
    if not closed:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])
    return mesh_from_bmesh(name, bm, mat)


def ellipse_points(rx, ry, y, steps=42):
    return [(math.cos(index / steps * TAU) * rx, y, math.sin(index / steps * TAU) * ry) for index in range(steps)]


def seat(root, mount):
    low, high = world_bounds(root)
    if mount == "wall":
        delta = (-(low.x + high.x) * 0.5, -high.y, -(low.z + high.z) * 0.5)
    elif mount == "ceiling":
        delta = (-(low.x + high.x) * 0.5, -(low.y + high.y) * 0.5, -high.z)
    else:
        delta = (-(low.x + high.x) * 0.5, -(low.y + high.y) * 0.5, -low.z)
    for child in root.children:
        child.location.x += delta[0]
        child.location.y += delta[1]
        child.location.z += delta[2]


# --- catalog -----------------------------------------------------------------


@piece("wall-art", "Wall art", "wall")
def build_wall_art(root):
    frame_mat = wood("ArtFrame", "#6b432c", 0.48)
    paint = pbr("HarborPaint", "#f2b56a", 0.62, image=painting("HarborImg", "harbor"))
    half_w, spring, arch = 0.30, 0.62, 0.30
    frame = poly_tube("art_frame", arch_points(half_w, spring, arch, -0.02, 0.04), 0.016, frame_mat, bevel=3, closed=True)
    part(root, frame)
    liner = poly_tube("art_liner", arch_points(half_w - 0.028, spring, arch - 0.02, -0.03, 0.055, steps=12), 0.006, pbr("ArtLiner", "#e6d3b0", 0.4), bevel=2, closed=True)
    part(root, liner)
    bm = bmesh.new()
    cols, rows = 12, 16
    grid = []
    for i in range(rows):
        t = i / (rows - 1)
        z = 0.07 + t * (spring + arch - 0.12)
        if z <= spring:
            half = half_w - 0.05
        else:
            dz = z - spring
            half = math.sqrt(max(0.0, (half_w - 0.05) ** 2 - dz * dz))
        row = []
        for j in range(cols):
            s = j / (cols - 1)
            x = -half + s * half * 2
            bulge = math.sin(s * math.pi) * math.sin(t * math.pi) * 0.012
            row.append(bm.verts.new((x, -0.028 - bulge, z)))
        grid.append(row)
    for i in range(rows - 1):
        for j in range(cols - 1):
            bm.faces.new((grid[i][j], grid[i][j + 1], grid[i + 1][j + 1], grid[i + 1][j]))
    canvas = mesh_from_bmesh("art_canvas", bm, paint)
    uv_planar(canvas, "y")
    part(root, canvas)


@piece("floor-plant", "Floor plant", "floor")
def build_floor_plant(root):
    pot_mat = clay("Terracotta", "#c46a45", 0.48)
    soil_mat = pbr("Soil", "#4a3424", 0.9)
    saucer = lathe("saucer", [(0.0, 0.0), (0.004, 0.16), (0.016, 0.2), (0.028, 0.2), (0.038, 0.15)], pot_mat, steps=32)
    part(root, saucer)
    pot = lathe(
        "pot",
        [
            (0.02, 0.1),
            (0.04, 0.14),
            (0.055, 0.12),
            (0.1, 0.15),
            (0.26, 0.185),
            (0.36, 0.16),
            (0.4, 0.2),
            (0.42, 0.2),
            (0.41, 0.162),
            (0.28, 0.15),
            (0.12, 0.125),
        ],
        pot_mat,
        steps=36,
    )
    part(root, pot)
    part(root, disc("soil", 0.15, 0.4, soil_mat, segments=24))
    greens = (
        pbr("LeafA", "#2f6a3c", 0.5),
        pbr("LeafB", "#3f8a46", 0.48),
        pbr("LeafC", "#245833", 0.55),
    )
    stem = pbr("Stem", "#3c5a30", 0.55)
    placements = (
        (0.3, 1.05, 0.46, 0.2, 0.92),
        (1.5, 1.2, 0.4, 0.17, 0.72),
        (2.6, 0.9, 0.5, 0.21, 1.02),
        (3.7, 1.25, 0.36, 0.16, 0.64),
        (4.9, 1.0, 0.44, 0.19, 0.84),
        (5.8, 1.3, 0.34, 0.15, 0.58),
    )
    for index, (angle, pitch, length, width, height) in enumerate(placements):
        reach = 0.1 + (index % 3) * 0.02
        base = (math.cos(angle) * 0.025, math.sin(angle) * 0.025, 0.4)
        mid = (math.cos(angle) * reach, math.sin(angle) * reach, 0.42 + height * 0.45)
        tip = (math.cos(angle) * (reach + 0.04), math.sin(angle) * (reach + 0.02), height)
        part(root, poly_tube(f"stem_{index}", [base, mid, tip], 0.008, stem, bevel=3))
        frond = leaf(f"leaf_{index}", length, width, greens[index % 3], "broad", curl=0.1)
        part(root, frond, tip, rot=(pitch, 0.15, angle))


@piece("table-plant", "Table plant", "floor")
def build_table_plant(root):
    glaze = clay("Cachepot", "#f4efe4", 0.28)
    rim = clay("CacheRim", "#c46a45", 0.4)
    soil = pbr("SucculentSoil", "#5a4030", 0.85)
    pot = lathe(
        "cache",
        [(0.0, 0.055), (0.012, 0.07), (0.05, 0.078), (0.07, 0.072), (0.078, 0.084), (0.088, 0.084), (0.084, 0.066), (0.04, 0.06)],
        glaze,
        steps=32,
    )
    part(root, pot)
    part(root, lathe("cache_rim", [(0.082, 0.08), (0.092, 0.086), (0.098, 0.078)], rim, steps=28))
    part(root, disc("suc_soil", 0.062, 0.08, soil))
    leaf_mat = pbr("Succulent", "#7d9e86", 0.38)
    blush = pbr("SucculentTip", "#d7b0a4", 0.4)
    for index in range(8):
        angle = index * TAU / 8.0
        frond = uv_sphere(f"succ_{index}", 0.02, blush if index % 4 == 0 else leaf_mat, u=12, v=8, scale=(1.7, 0.55, 0.7))
        part(root, frond, (math.cos(angle) * 0.028, math.sin(angle) * 0.028, 0.09), rot=(0.7, 0.0, angle))
    for index in range(5):
        angle = index * TAU / 5.0 + 0.3
        frond = uv_sphere(f"succ_in_{index}", 0.014, leaf_mat, u=10, v=8, scale=(1.4, 0.6, 0.75))
        part(root, frond, (math.cos(angle) * 0.012, math.sin(angle) * 0.012, 0.1), rot=(1.0, 0.0, angle))


@piece("vase", "Vase", "floor")
def build_vase(root):
    body = clay("VaseGlaze", "#f4efe6", 0.24)
    band = pbr("VaseBand", "#2a4f78", 0.32, 0.08)
    profile = [
        (0.0, 0.048),
        (0.014, 0.064),
        (0.028, 0.046),
        (0.07, 0.072),
        (0.14, 0.096),
        (0.2, 0.078),
        (0.25, 0.042),
        (0.29, 0.03),
        (0.325, 0.046),
        (0.34, 0.042),
    ]
    part(root, lathe("vase_body", profile, body, steps=48, fill="bottom"))
    part(root, torus("vase_lip", 0.044, 0.0045, body, 32, 6), loc=(0.0, 0.0, 0.338))
    part(root, torus("vase_band", 0.09, 0.011, band, 40, 8), loc=(0.0, 0.0, 0.155))


def _round_spine(obj, depth):
    verts = obj.data.vertices
    half_z = max(abs(vert.co.z) for vert in verts) or 1.0
    for vert in verts:
        if vert.co.y < -depth * 0.2:
            along = vert.co.z / half_z
            vert.co.y -= 0.007 * (1.0 - along * along)


@piece("books-stack", "Books", "floor")
def build_books(root):
    page = pbr("PageEdge", "#f6efdf", 0.78)
    brass = pbr("SpineBrass", "#d4b36a", 0.32, 0.8)
    specs = [
        (0.04, 0.16, 0.23, "#6e2438"),
        (0.052, 0.155, 0.21, "#1a2c40"),
        (0.032, 0.165, 0.245, "#a34b32"),
        (0.046, 0.15, 0.2, "#2c4a38"),
        (0.036, 0.158, 0.22, "#a67c28"),
    ]
    cursor = -0.1
    for index, (sx, sy, sz, color) in enumerate(specs):
        cover_mat = pbr(f"Cover{index}", color, 0.52)
        loc = (cursor + sx * 0.5, 0.0, sz * 0.5)
        cover = box_soft(f"book_{index}", (sx, sy, sz), cover_mat, bevel=0.003, segments=2)
        _round_spine(cover, sy)
        part(root, cover, loc)
        part(root, box_soft(f"pages_{index}", (sx * 0.84, sy * 0.86, sz * 0.94), page, bevel=0.001, segments=1), (loc[0], loc[1] + sy * 0.045, loc[2]))
        for band_index, along in enumerate((0.3, 0.72)):
            part(
                root,
                box_soft(f"band_{index}_{band_index}", (sx * 0.7, 0.003, 0.008), brass, bevel=0.0),
                (loc[0], loc[1] - sy * 0.5 - 0.001, loc[2] + (along - 0.5) * sz),
            )
        cursor += sx + 0.008
    lean_rot = (0.0, 0.0, -0.38)
    lean_loc = Vector((cursor + 0.03, 0.0, 0.0))
    lean = box_soft("book_lean", (0.03, 0.17, 0.23), pbr("CoverLean", "#1f4a44", 0.5), bevel=0.003, segments=2)
    for vert in lean.data.vertices:
        vert.co.z += 0.115
    _round_spine(lean, 0.17)
    part(root, lean, loc=lean_loc, rot=lean_rot)
    label = box_soft("book_label", (0.016, 0.002, 0.07), pbr("BookLabel", "#f3e6c4", 0.5), bevel=0.0)
    part(root, label, loc=lean_loc + spun((0.0, -0.087, 0.12), lean_rot), rot=lean_rot)


@piece("candle", "Candle", "floor")
def build_candle(root):
    brass = pbr("CandleBrass", "#c6a15a", 0.32, 0.82)
    wax = clay("Wax", "#f3e2c0", 0.45)
    flame = pbr("Flame", "#ff9a3c", 0.4, emission="#ff8a2a", strength=3.5)
    core = pbr("FlameCore", "#ffe08a", 0.3, emission="#fff0c0", strength=6.0)
    part(root, lathe("foot", [(0.0, 0.0), (0.006, 0.05), (0.014, 0.052), (0.02, 0.02)], brass, steps=28, fill="bottom"))
    part(root, poly_tube("stem", [(0.0, 0.0, 0.02), (0.0, 0.0, 0.12)], 0.007, brass, segs=10))
    part(root, lathe("cup", [(0.0, 0.016), (0.012, 0.026), (0.028, 0.028), (0.034, 0.02)], brass, steps=24), loc=(0.0, 0.0, 0.11))
    part(root, poly_tube("taper", [(0.0, 0.0, 0.125), (0.0, 0.0, 0.27)], 0.011, wax, segs=12))
    part(root, uv_sphere("drip", 0.006, wax, u=10, v=8, scale=(0.65, 0.75, 1.7)), loc=(0.01, -0.003, 0.2))
    flame_mesh = uv_sphere("flame", 0.016, flame, u=12, v=10, scale=(0.5, 0.5, 1.35))
    for vert in flame_mesh.data.vertices:
        vert.co.z += 0.012
    part(root, flame_mesh, loc=(0.0, 0.0, 0.268))
    part(root, uv_sphere("flame_core", 0.006, core, u=8, v=6), loc=(0.0, 0.0, 0.278))


@piece("mantel-clock", "Clock", "floor")
def build_clock(root):
    case = wood("ClockCase", "#6b432c", 0.46)
    brass = pbr("ClockBrass", "#c6a15a", 0.3, 0.8)
    face_mat = pbr("ClockFace", "#f6efe2", 0.45, image=clock_face_image("ClockFaceImg"))
    ink = pbr("ClockHand", "#2a211c", 0.4, 0.2)
    half_w, spring = 0.13, 0.15
    part(root, poly_tube("clock_frame", arch_points(half_w, spring, half_w, -0.02, 0.035), 0.013, case, bevel=3, closed=True))
    face = disc("clock_face", 0.088, -0.028, face_mat, segments=40, normal="y")
    part(root, face, loc=(0.0, 0.0, spring))
    uv_planar(face, "y")
    part(root, torus("bezel", 0.09, 0.006, brass, 28, 6), loc=(0.0, -0.03, spring), rot=(math.pi / 2, 0.0, 0.0))
    for name, length, angle in (("hour", 0.045, 2.4), ("minute", 0.068, 0.5)):
        hand = box_soft(name, (0.006, 0.003, length), ink, bevel=0.001, segments=1)
        for vert in hand.data.vertices:
            vert.co.z += length * 0.35
        part(root, hand, loc=(0.0, -0.036, spring), rot=(0.0, angle, 0.0))
    part(root, uv_sphere("pin", 0.006, brass, u=10, v=8), loc=(0.0, -0.04, spring))
    part(root, poly_tube("pendulum_rod", [(0.0, -0.03, spring - 0.03), (0.0, -0.032, 0.07)], 0.0025, brass, bevel=2))
    part(root, torus("bob", 0.004, 0.005, brass, 12, 8), loc=(0.0, -0.034, 0.07), rot=(math.pi / 2, 0.0, 0.0))
    for sign in (-1, 1):
        part(
            root,
            poly_tube(
                f"foot_{sign}",
                [(sign * 0.09, -0.02, 0.04), (sign * 0.12, -0.03, 0.0), (sign * 0.06, -0.02, 0.0)],
                0.007,
                case,
                bevel=2,
            ),
        )


@piece("hall-mirror", "Hall mirror", "wall")
def build_mirror(root):
    frame = wood("MirrorFrame", "#6e4a30", 0.42)
    gilt = pbr("MirrorGilt", "#c6a15a", 0.28, 0.78)
    glass = pbr("MirrorGlass", "#d5dee6", 0.08, 0.95)
    part(root, poly_tube("mirror_outer", ellipse_points(0.26, 0.52, -0.02), 0.02, frame, bevel=3, closed=True))
    part(root, poly_tube("mirror_inner", ellipse_points(0.22, 0.47, -0.032), 0.007, gilt, bevel=2, closed=True))
    pane = disc("mirror_pane", 1.0, -0.03, glass, segments=48, normal="y")
    uv_planar(pane, "y")
    part(root, pane, scale=(0.21, 1.0, 0.45))
    part(root, torus("mirror_ring", 0.016, 0.0035, gilt, 14, 5), loc=(0.0, -0.02, 0.55), rot=(0.0, math.pi / 2, 0.0))


@piece("coat-rack", "Coat rack", "floor")
def build_coat_rack(root):
    timber = wood("RackWood", "#8a5a38", 0.5)
    felt = pbr("HatFelt", "#c4a06a", 0.72)
    band = pbr("HatBand", "#5c3a2c", 0.55)
    scarf_mat = pbr("Scarf", "#b85a42", 0.75)
    post = lathe(
        "post",
        [(0.1, 0.045), (0.14, 0.055), (0.18, 0.038), (0.4, 0.03), (1.2, 0.028), (1.28, 0.042), (1.36, 0.028), (1.5, 0.026), (1.58, 0.04), (1.62, 0.018)],
        timber,
        steps=24,
    )
    part(root, post)
    for index in range(3):
        angle = index * TAU / 3.0 + 0.4
        foot = (math.cos(angle) * 0.28, math.sin(angle) * 0.28, 0.0)
        knee = (math.cos(angle) * 0.16, math.sin(angle) * 0.16, 0.08)
        part(root, poly_tube(f"leg_{index}", [(0.0, 0.0, 0.16), knee, foot], 0.016, timber, bevel=3, radii=[1.0, 0.85, 1.15]))
    hooks = ((0.9, -0.4), (2.2, 0.5), (3.6, -0.2), (5.0, 0.6))
    for index, (angle, lift) in enumerate(hooks):
        tip = (math.cos(angle) * 0.16, math.sin(angle) * 0.16, 1.5 + lift * 0.02)
        mid = (math.cos(angle) * 0.08, math.sin(angle) * 0.08, 1.46)
        part(root, poly_tube(f"hook_{index}", [(math.cos(angle) * 0.03, math.sin(angle) * 0.03, 1.42), mid, tip, (tip[0] * 0.92, tip[1] * 0.92, tip[2] - 0.03)], 0.01, timber, bevel=3))
        part(root, uv_sphere(f"knob_{index}", 0.016, timber, u=10, v=8), loc=tip)
    crown = lathe("crown", [(0.0, 0.055), (0.02, 0.07), (0.08, 0.068), (0.11, 0.04)], felt, steps=24)
    part(root, crown, loc=(0.16, -0.12, 1.5), rot=(0.25, 0.2, 0.4))
    brim = lathe("brim", [(0.0, 0.06), (0.006, 0.09), (0.002, 0.12), (-0.008, 0.135)], felt, steps=28)
    part(root, brim, loc=(0.16, -0.12, 1.5), rot=(0.25, 0.2, 0.4))
    part(root, lathe("hatband", [(0.025, 0.072), (0.04, 0.074)], band, steps=20), loc=(0.16, -0.12, 1.5), rot=(0.25, 0.2, 0.4))
    scarf = ribbon(
        "scarf",
        [(0.02, -0.02, 1.38), (-0.02, -0.1, 1.28), (0.04, -0.14, 1.05), (-0.01, -0.12, 0.82), (0.03, -0.16, 0.62)],
        0.07,
        scarf_mat,
    )
    part(root, scarf)


@piece("shoe-rack", "Shoe rack", "floor")
def build_shoe_rack(root):
    timber = wood("ShoeWood", "#a87548", 0.5)
    dark = pbr("ShoeSole", "#3a2c24", 0.6)
    cognac = pbr("Cognac", "#a85a32", 0.48)
    chalk = pbr("ChalkShoe", "#f4efe6", 0.55)
    for sign in (-1, 1):
        path = [(sign * 0.3, -0.16, 0.0), (sign * 0.3, -0.1, 0.06), (sign * 0.3, 0.0, 0.24), (sign * 0.3, 0.1, 0.4), (sign * 0.3, 0.18, 0.2), (sign * 0.3, 0.22, 0.0)]
        part(root, poly_tube(f"rail_{sign}", path, 0.012, timber, bevel=3))
    for level, y, z in ((0, -0.04, 0.12), (1, 0.08, 0.28)):
        for index, offset in enumerate((-0.06, -0.02, 0.02, 0.06)):
            part(root, poly_tube(f"dowel_{level}_{index}", [(-0.3, y + offset, z), (0.3, y + offset, z)], 0.006, timber, bevel=2))
    shoe(root, "loafer_l", (-0.1, -0.05, 0.12), (0.0, 0.0, 0.15), cognac, dark, "loafer")
    shoe(root, "loafer_r", (0.1, -0.02, 0.12), (0.0, 0.0, -0.1), cognac, dark, "loafer")
    shoe(root, "sneaker_l", (-0.1, 0.08, 0.28), (0.0, 0.0, 0.2), chalk, dark, "sneaker")
    shoe(root, "sneaker_r", (0.12, 0.1, 0.28), (0.0, 0.0, -0.15), chalk, dark, "sneaker")


@piece("laundry-basket", "Laundry basket", "floor")
def build_laundry(root):
    reed = wood("Reed", "#c99555", 0.62)
    band = wood("BasketBand", "#8a5a38", 0.55)
    cloths = (pbr("LinenA", "#f4efe4", 0.8), pbr("LinenB", "#d98984", 0.78), pbr("LinenC", "#7f9a72", 0.78))
    body = lathe(
        "hamper",
        [(0.02, 0.16), (0.06, 0.175), (0.28, 0.2), (0.36, 0.19), (0.39, 0.215), (0.405, 0.2), (0.37, 0.175), (0.1, 0.15)],
        reed,
        steps=32,
    )
    part(root, body, scale=(1.22, 0.86, 1.0))
    for index in range(10):
        angle = index * TAU / 10.0
        x = math.cos(angle) * 0.2
        y = math.sin(angle) * 0.16
        part(root, poly_tube(f"rib_{index}", [(x * 0.9, y * 0.9, 0.05), (x, y, 0.22), (x * 1.05, y * 1.05, 0.38)], 0.005, band, bevel=2))
    part(root, torus("hamper_band", 0.2, 0.006, band, 28, 5), loc=(0.0, 0.0, 0.2), scale=(1.22, 0.86, 1.0))
    for sign, name in ((-1, "front"), (1, "back")):
        part(
            root,
            poly_tube(
                f"handle_{name}",
                [(0.12, sign * 0.16, 0.38), (0.16, sign * 0.24, 0.5), (-0.16, sign * 0.24, 0.5), (-0.12, sign * 0.16, 0.38)],
                0.008,
                band,
                bevel=3,
            ),
        )
    for index, (loc, scale) in enumerate((((0.04, -0.02, 0.42), (0.14, 0.1, 0.07)), ((-0.07, 0.03, 0.46), (0.11, 0.09, 0.06)), ((0.02, 0.0, 0.5), (0.09, 0.07, 0.05)))):
        part(root, uv_sphere(f"cloth_{index}", 1.0, cloths[index], u=16, v=10, scale=scale), loc=loc)


@piece("toy-chest", "Toy chest", "floor")
def build_toy_chest(root):
    paint = pbr("ChestPaint", "#c45a48", 0.5)
    cream = pbr("ChestPanel", "#f6efe2", 0.55)
    timber = wood("ChestWood", "#6b432c", 0.5)
    duck = pbr("Duck", "#f0c14a", 0.45)
    beak_mat = pbr("Beak", "#e07a32", 0.4)
    ball_mat = pbr("Ball", "#f4efe6", 0.4, image=stripe_image("BallStripe", ["#f4efe6", "#c45a48", "#f4efe6", "#2f4f73"]))
    body = box_soft("chest", (0.7, 0.4, 0.32), paint, bevel=0.016, segments=3)
    for vert in body.data.vertices:
        if vert.co.y < -0.08:
            vert.co.y -= 0.03 * (1.0 - (vert.co.x / 0.36) ** 2)
    part(root, body, loc=(0.0, 0.0, 0.2))
    panel = box_soft("panel", (0.42, 0.02, 0.16), cream, bevel=0.008, segments=2)
    part(root, panel, loc=(0.0, -0.21, 0.2))
    for index, (x, y) in enumerate(((-0.28, -0.14), (0.28, -0.14), (-0.28, 0.14), (0.28, 0.14))):
        foot = lathe(f"bun_{index}", [(0.0, 0.035), (0.02, 0.04), (0.055, 0.028), (0.07, 0.02)], timber, steps=16)
        part(root, foot, loc=(x, y, 0.0))
    bm = bmesh.new()
    segs_a, segs_x = 10, 8
    grid = []
    for i in range(segs_a + 1):
        t = i / segs_a
        y = -0.38 * t
        z = 0.16 * math.sin(t * math.pi)
        row = []
        for j in range(segs_x + 1):
            s = j / segs_x
            x = -0.33 + s * 0.66
            row.append(bm.verts.new((x, y, z + 0.01 * math.sin(s * math.pi))))
        grid.append(row)
    for i in range(segs_a):
        for j in range(segs_x):
            bm.faces.new((grid[i][j], grid[i][j + 1], grid[i + 1][j + 1], grid[i + 1][j]))
    lid = mesh_from_bmesh("lid", bm, paint)
    mod = lid.modifiers.new("lid_shell", "SOLIDIFY")
    mod.thickness = 0.012
    bpy.context.view_layer.objects.active = lid
    lid.select_set(True)
    bpy.ops.object.modifier_apply(modifier=mod.name)
    cutter = box_soft("chest_cut", (0.58, 0.28, 0.42), paint, bevel=0.0)
    cutter.location = (0.0, 0.0, 0.32)
    opening = body.modifiers.new("cavity", "BOOLEAN")
    opening.operation = "DIFFERENCE"
    opening.object = cutter
    opening.solver = "EXACT"
    bpy.ops.object.select_all(action="DESELECT")
    body.select_set(True)
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.modifier_apply(modifier=opening.name)
    bpy.data.objects.remove(cutter, do_unlink=True)
    part(root, lid, loc=(0.0, 0.18, 0.36), rot=(-1.05, 0.0, 0.0))
    for sign in (-1, 1):
        part(root, torus(f"rope_{sign}", 0.045, 0.007, timber, 14, 5), loc=(sign * 0.36, 0.0, 0.22), rot=(0.0, math.pi / 2, 0.0))
    part(root, uv_sphere("duck_body", 0.045, duck, u=14, v=10, scale=(0.9, 1.25, 0.75)), loc=(-0.06, 0.02, 0.16))
    part(root, uv_sphere("duck_head", 0.026, duck, u=12, v=8), loc=(-0.03, -0.02, 0.20))
    part(root, uv_sphere("duck_beak", 0.012, beak_mat, u=8, v=6, scale=(0.7, 1.5, 0.5)), loc=(-0.02, -0.045, 0.198))
    part(root, uv_sphere("toy_ball", 0.04, ball_mat, u=16, v=12), loc=(0.1, 0.04, 0.16))
    _uv_sphere_map(bpy.data.objects["toy_ball"])
    part(root, _star("toy_star", pbr("Star", "#f0c14a", 0.45)), loc=(-0.16, 0.05, 0.125), rot=(math.pi / 2, 0.2, 0.5))


def _uv_sphere_map(obj):
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    layer = bm.loops.layers.uv.new("UVMap")
    for face in bm.faces:
        for loop in face.loops:
            co = loop.vert.co.normalized()
            loop[layer].uv = (math.atan2(co.y, co.x) / TAU + 0.5, math.asin(max(-1.0, min(1.0, co.z))) / math.pi + 0.5)
    bm.to_mesh(mesh)
    bm.free()


def _star(name, mat, radius=0.04):
    bm = bmesh.new()
    front = []
    back = []
    for index in range(10):
        ring = radius if index % 2 == 0 else radius * 0.42
        angle = -math.pi / 2 + index * math.pi / 5
        x = math.cos(angle) * ring
        z = math.sin(angle) * ring
        front.append(bm.verts.new((x, -0.006, z)))
        back.append(bm.verts.new((x, 0.006, z)))
    bm.faces.new(front)
    bm.faces.new(list(reversed(back)))
    for index in range(10):
        nxt = (index + 1) % 10
        bm.faces.new((front[index], back[index], back[nxt], front[nxt]))
    return mesh_from_bmesh(name, bm, mat)


@piece("pet-bowl", "Pet bowl", "floor")
def build_pet_bowl(root):
    tray_mat = wood("BowlTray", "#a87548", 0.5)
    glaze = clay("BowlGlaze", "#f4efe4", 0.25)
    water = pbr("Water", "#6ea8c8", 0.08, 0.05)
    kibble = pbr("Kibble", "#c48a45", 0.6)
    bone_mat = pbr("Bone", "#f3ead7", 0.45)
    part(root, box_soft("tray", (0.4, 0.2, 0.012), tray_mat, bevel=0.004, segments=2), loc=(0.0, 0.0, 0.008))
    for index, x in enumerate((-0.09, 0.09)):
        bowl = lathe(
            f"bowl_{index}",
            [(0.0, 0.035), (0.012, 0.055), (0.035, 0.07), (0.05, 0.074), (0.058, 0.06), (0.03, 0.05)],
            glaze,
            steps=28,
        )
        part(root, bowl, loc=(x, 0.0, 0.012))
    part(root, disc("water", 0.05, 0.055, water, segments=20), loc=(-0.09, 0.0, 0.0))
    for index in range(10):
        angle = index * 1.3
        radius = 0.02 + (index % 3) * 0.008
        part(
            root,
            uv_sphere(f"kibble_{index}", 0.006, kibble, u=6, v=5),
            loc=(0.09 + math.cos(angle) * radius, math.sin(angle) * radius * 0.7, 0.05),
        )
    part(root, poly_tube("bone", [(-0.055, -0.13, 0.018), (0.0, -0.145, 0.026), (0.055, -0.13, 0.018)], 0.007, bone_mat, bevel=3, radii=[1.9, 0.55, 1.9]))


@piece("ceiling-light", "Ceiling light", "ceiling")
def build_ceiling(root):
    brass = pbr("PendantBrass", "#c6a15a", 0.3, 0.8)
    shade_mat = pbr("PendantShade", "#f6e2c4", 0.55, emission="#ffc891", strength=0.18)
    bulb_mat = pbr("Bulb", "#fff1d4", 0.2, emission="#ffd7a0", strength=6.0)
    part(root, lathe("canopy", [(0.0, 0.0), (-0.005, 0.06), (-0.02, 0.055), (-0.028, 0.02)], brass, steps=24))
    for index in range(9):
        link = torus(f"chain_{index}", 0.016, 0.0035, brass, 12, 5)
        rot = (math.pi / 2 if index % 2 == 0 else 0.0, 0.0, 0.0)
        part(root, link, loc=(0.0, 0.0, -0.04 - index * 0.024), rot=rot)
    shade = lathe(
        "shade",
        [(-0.02, 0.15), (-0.04, 0.145), (-0.16, 0.07), (-0.18, 0.055), (-0.175, 0.045), (-0.05, 0.12), (-0.03, 0.135)],
        shade_mat,
        steps=36,
    )
    part(root, shade, loc=(0.0, 0.0, -0.2))
    part(root, uv_sphere("bulb", 0.028, bulb_mat, u=14, v=10), loc=(0.0, 0.0, -0.28))
    part(root, lathe("finial", [(0.0, 0.01), (0.02, 0.014), (0.035, 0.004)], brass, steps=12), loc=(0.0, 0.0, -0.232))


@piece("wall-sconce", "Wall sconce", "wall")
def build_sconce(root):
    brass = pbr("SconceBrass", "#b8893e", 0.32, 0.78)
    shade_mat = pbr("SconceShade", "#f4e0c0", 0.55, emission="#ffc891", strength=0.18)
    bulb_mat = pbr("SconceBulb", "#fff1d4", 0.25, emission="#ffd7a0", strength=5.0)
    plate = disc("backplate", 0.055, -0.004, brass, segments=24, normal="y")
    part(root, plate)
    part(root, torus("plate_rim", 0.055, 0.005, brass, 20, 5), loc=(0.0, -0.006, 0.0), rot=(math.pi / 2, 0.0, 0.0))
    part(root, poly_tube("arm", [(0.0, -0.01, 0.0), (0.0, -0.08, 0.02), (0.0, -0.14, 0.08)], 0.008, brass, bevel=3))
    part(root, lathe("cup", [(0.0, 0.02), (0.015, 0.028), (0.03, 0.02)], brass, steps=16), loc=(0.0, -0.14, 0.08))
    shade = lathe("sconce_shade", [(0.0, 0.045), (0.01, 0.05), (0.07, 0.028), (0.085, 0.02), (0.07, 0.016), (0.015, 0.03)], shade_mat, steps=24)
    part(root, shade, loc=(0.0, -0.14, 0.1))
    part(root, uv_sphere("sconce_bulb", 0.016, bulb_mat, u=10, v=8), loc=(0.0, -0.14, 0.12))


@piece("rug-runner", "Rug runner", "floor")
def build_rug(root):
    cloth = pbr("Runner", "#8d3f3c", 0.82, image=rug_image("RunnerImg"))
    fringe_mat = pbr("Fringe", "#f3e6c8", 0.8)
    rug = box_soft("runner", (1.7, 0.62, 0.012), cloth, bevel=0.0)
    mesh = rug.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    layer = bm.loops.layers.uv.new("UVMap")
    xs = [vert.co.x for vert in bm.verts]
    ys = [vert.co.y for vert in bm.verts]
    minx, maxx = min(xs), max(xs)
    miny, maxy = min(ys), max(ys)
    for face in bm.faces:
        for loop in face.loops:
            co = loop.vert.co
            loop[layer].uv = ((co.y - miny) / (maxy - miny), (co.x - minx) / (maxx - minx))
    bm.to_mesh(mesh)
    bm.free()
    part(root, rug, loc=(0.0, 0.0, 0.006))
    bm = bmesh.new()
    for index in range(26):
        y = -0.27 + index * (0.54 / 25.0)
        for sign in (-1.0, 1.0):
            x0 = sign * 0.84
            x1 = sign * 0.98
            z = 0.004
            verts = [
                bm.verts.new((x0, y - 0.006, z)),
                bm.verts.new((x0, y + 0.006, z)),
                bm.verts.new((x1, y + 0.003, z)),
                bm.verts.new((x1, y - 0.003, z)),
            ]
            bm.faces.new(verts)
    part(root, mesh_from_bmesh("fringe", bm, fringe_mat))


@piece("sculpture", "Sculpture", "floor")
def build_sculpture(root):
    glaze = clay("BirdGlaze", "#f0e2cc", 0.3)
    wing_mat = clay("WingGlaze", "#c46a45", 0.35)
    beak_mat = pbr("BirdBeak", "#e07a32", 0.4)
    eye = pbr("BirdEye", "#2a211c", 0.3)
    timber = wood("Plinth", "#6b432c", 0.45)
    brass = pbr("PlinthRing", "#c6a15a", 0.3, 0.75)
    part(root, lathe("plinth", [(0.0, 0.09), (0.02, 0.1), (0.045, 0.09), (0.07, 0.045), (0.08, 0.04)], timber, steps=28))
    part(root, torus("plinth_ring", 0.07, 0.004, brass, 24, 5), loc=(0.0, 0.0, 0.055))
    part(root, uv_sphere("body", 0.055, glaze, u=18, v=12, scale=(0.85, 1.35, 0.72)), loc=(0.0, 0.0, 0.115))
    part(root, uv_sphere("head", 0.028, glaze, u=14, v=10), loc=(0.0, -0.07, 0.15))
    part(root, lathe("beak", [(0.0, 0.008), (0.02, 0.006), (0.04, 0.001)], beak_mat, steps=10, fill="ends"), loc=(0.0, -0.09, 0.145), rot=(math.pi / 2, 0.0, 0.0))
    part(root, uv_sphere("eye_l", 0.005, eye, u=8, v=6), loc=(-0.012, -0.09, 0.16))
    part(root, uv_sphere("eye_r", 0.005, eye, u=8, v=6), loc=(0.012, -0.09, 0.16))
    for sign, name in ((-1, "l"), (1, "r")):
        wing = uv_sphere(f"wing_{name}", 0.045, wing_mat, u=14, v=10, scale=(0.42, 1.2, 0.62))
        part(root, wing, loc=(sign * 0.05, 0.0, 0.125), rot=(0.35, sign * 0.35, sign * 0.9))
    tail = uv_sphere("tail", 0.032, wing_mat, u=12, v=8, scale=(0.55, 1.35, 0.4))
    part(root, tail, loc=(0.0, 0.075, 0.11), rot=(1.15, 0.0, 0.0))


@piece("window-box", "Window box", "wall")
def build_window_box(root):
    timber = wood("BoxWood", "#8a5a38", 0.52)
    metal = pbr("BracketIron", "#4a4038", 0.4, 0.45)
    soil = pbr("BoxSoil", "#3f3228", 0.9)
    leaf_mat = pbr("BoxLeaf", "#3e6a40", 0.55)
    petal = pbr("Geranium", "#d45368", 0.4)
    center = pbr("BloomCenter", "#f0c14a", 0.4)
    profile = [
        (-0.02, 0.05),
        (-0.18, 0.06),
        (-0.2, 0.16),
        (-0.17, 0.165),
        (-0.17, 0.09),
        (-0.04, 0.08),
        (-0.03, 0.15),
        (-0.012, 0.155),
    ]
    bm = bmesh.new()
    rings = []
    for step in range(2):
        x = -0.38 + step * 0.76
        rings.append([bm.verts.new((x, y, z)) for y, z in profile])
    count = len(profile)
    for jndex in range(count):
        nxt = (jndex + 1) % count
        bm.faces.new((rings[0][jndex], rings[0][nxt], rings[1][nxt], rings[1][jndex]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[1])
    part(root, mesh_from_bmesh("trough", bm, timber))
    for sign in (-1, 1):
        x = sign * 0.22
        part(root, poly_tube(f"bracket_{sign}", [(x, -0.12, 0.05), (x, -0.06, -0.01), (x, -0.02, -0.08), (x + sign * 0.02, 0.0, -0.14)], 0.009, metal, bevel=2))
        part(root, disc(f"plate_{sign}", 0.02, 0.0, metal, segments=12, normal="y"), loc=(x, 0.0, -0.1))
    part(root, box_soft("box_soil", (0.7, 0.12, 0.02), soil, bevel=0.0), loc=(-0.0, -0.1, 0.09))
    for index in range(8):
        x = -0.3 + index * 0.085
        blossom(root, f"bloom_{index}", (x, -0.1, 0.16 + (index % 3) * 0.012), petal, center, scale=0.9 + (index % 2) * 0.25)
        frond = uv_sphere(f"spill_{index}", 0.026, leaf_mat, u=10, v=8, scale=(0.55, 0.4, 1.15))
        part(root, frond, loc=(x, -0.2, 0.1), rot=(0.7, 0.0, (index - 4) * 0.12))


@piece("table-lamp", "Table lamp", "floor")
def build_table_lamp(root):
    ceramic = clay("LampCeramic", "#f4efe4", 0.28)
    brass = pbr("LampBrass", "#c6a15a", 0.3, 0.78)
    shade_mat = pbr("LampShade", "#f6e2c4", 0.6, emission="#ffc891", strength=0.16)
    bulb = pbr("LampBulb", "#fff1d4", 0.2, emission="#ffd7a0", strength=4.5)
    part(
        root,
        lathe(
            "lamp_base",
            [(0.0, 0.07), (0.015, 0.09), (0.04, 0.07), (0.1, 0.055), (0.16, 0.08), (0.2, 0.05), (0.23, 0.028), (0.25, 0.02)],
            ceramic,
            steps=32,
        ),
    )
    part(root, lathe("neck", [(0.24, 0.012), (0.29, 0.012), (0.3, 0.02)], brass, steps=16))
    shade = lathe(
        "empire",
        [(0.0, 0.11), (0.015, 0.115), (0.14, 0.06), (0.155, 0.05), (0.145, 0.042), (0.02, 0.095)],
        shade_mat,
        steps=32,
    )
    part(root, shade, loc=(0.0, 0.0, 0.3))
    part(root, uv_sphere("lamp_bulb", 0.022, bulb, u=12, v=8), loc=(0.0, 0.0, 0.36))
    part(root, lathe("lamp_finial", [(0.0, 0.052), (0.012, 0.046), (0.03, 0.016), (0.048, 0.004)], brass, steps=20), loc=(0.0, 0.0, 0.448))


@piece("floor-lamp", "Floor lamp", "floor")
def build_floor_lamp(root):
    timber = wood("FloorLampWood", "#6b432c", 0.5)
    brass = pbr("FloorLampBrass", "#c6a15a", 0.32, 0.7)
    shade_mat = pbr("FloorShade", "#f3e6d0", 0.62, emission="#ffc891", strength=0.16)
    bulb = pbr("FloorBulb", "#fff1d4", 0.2, emission="#ffd7a0", strength=4.0)
    for index in range(3):
        angle = index * TAU / 3.0
        foot = (math.cos(angle) * 0.22, math.sin(angle) * 0.22, 0.0)
        knee = (math.cos(angle) * 0.08, math.sin(angle) * 0.08, 0.18)
        part(root, poly_tube(f"lamp_leg_{index}", [foot, knee, (0.0, 0.0, 0.28)], 0.014, timber, bevel=3))
    part(root, uv_sphere("hub", 0.03, brass, u=12, v=8), loc=(0.0, 0.0, 0.28))
    part(root, poly_tube("lamp_stem", [(0.0, 0.0, 0.3), (0.0, 0.0, 1.15)], 0.012, timber, bevel=3))
    shade = lathe("drum", [(0.0, 0.16), (0.02, 0.165), (0.2, 0.14), (0.22, 0.13), (0.2, 0.12), (0.02, 0.145)], shade_mat, steps=32)
    part(root, shade, loc=(0.0, 0.0, 1.16))
    part(root, uv_sphere("floor_bulb", 0.03, bulb, u=12, v=8), loc=(0.0, 0.0, 1.26))


@piece("fruit-bowl", "Fruit bowl", "floor")
def build_fruit(root):
    bowl_mat = wood("FruitWood", "#a87548", 0.42)
    apple_mat = pbr("Apple", "#c4473a", 0.38)
    pear_mat = pbr("Pear", "#c6b04a", 0.4)
    lemon_mat = pbr("Lemon", "#e6c84a", 0.35)
    leaf_mat = pbr("FruitLeaf", "#3e6a40", 0.55)
    stem = pbr("FruitStem", "#5c3a2c", 0.6)
    part(root, lathe("fruit_bowl", [(0.0, 0.02), (0.02, 0.05), (0.04, 0.09), (0.07, 0.13), (0.09, 0.145), (0.1, 0.135), (0.06, 0.08)], bowl_mat, steps=32))
    for index, slot in enumerate(((-0.04, -0.02, 0.1), (0.035, 0.02, 0.1), (-0.01, 0.035, 0.12))):
        apple = uv_sphere(f"apple_{index}", 0.032, apple_mat, u=16, v=12)
        for vert in apple.data.vertices:
            if vert.co.z > 0.02:
                vert.co.z -= (vert.co.z - 0.015) * 0.35
        part(root, apple, loc=slot)
        part(root, poly_tube(f"apple_stem_{index}", [(slot[0], slot[1], slot[2] + 0.03), (slot[0] + 0.004, slot[1], slot[2] + 0.05)], 0.002, stem, bevel=2))
    pear = uv_sphere("pear", 0.03, pear_mat, u=16, v=12)
    for vert in pear.data.vertices:
        if vert.co.z > 0:
            pinch = 1.0 - 0.45 * (vert.co.z / 0.03)
            vert.co.x *= pinch
            vert.co.y *= pinch
            vert.co.z *= 1.35
    part(root, pear, loc=(0.02, -0.03, 0.11))
    lemon = uv_sphere("lemon", 0.026, lemon_mat, u=14, v=10, scale=(0.8, 0.8, 1.15))
    for vert in lemon.data.vertices:
        pinch = 1.0 - 0.35 * (abs(vert.co.z) / 0.03) ** 1.4
        vert.co.x *= pinch
        vert.co.y *= pinch
    part(root, lemon, loc=(-0.035, 0.02, 0.125))
    frond = leaf("fruit_leaf", 0.04, 0.016, leaf_mat, "trail", curl=0.04)
    part(root, frond, loc=(0.0, 0.0, 0.14))
    aim(frond, (0.2, -0.2, 0.4))


@piece("throw-pillow", "Throw pillow", "floor")
def build_pillow(root):
    cloth = pbr("PillowCloth", "#d36a58", 0.78)
    piping = pbr("Piping", "#f6efe4", 0.65)
    cushion = box_soft("cushion", (0.42, 0.42, 0.14), cloth, bevel=0.035, segments=3, sub=2)
    part(root, cushion, loc=(0.0, 0.0, 0.09))
    part(root, uv_sphere("button", 0.018, piping, u=10, v=8, scale=(1.0, 1.0, 0.35)), loc=(0.0, -0.01, 0.15))


@piece("hanging-planter", "Hanging planter", "ceiling")
def build_hanging(root):
    cord = pbr("Cord", "#e6d3b0", 0.7)
    pot_mat = clay("HangPot", "#f4efe4", 0.3)
    leaf_mat = pbr("Pothos", "#4f8a48", 0.55)
    deep = pbr("PothosDeep", "#2f5a38", 0.58)
    part(root, torus("hanger", 0.02, 0.003, pbr("HangerBrass", "#c6a15a", 0.3, 0.75), 14, 5))
    for index in range(3):
        angle = index * TAU / 3.0
        top = (math.cos(angle) * 0.02, math.sin(angle) * 0.02, -0.01)
        mid = (math.cos(angle) * 0.05, math.sin(angle) * 0.05, -0.16)
        low = (math.cos(angle) * 0.055, math.sin(angle) * 0.055, -0.28)
        part(root, poly_tube(f"cord_{index}", [top, mid, low], 0.003, cord, bevel=2))
    part(
        root,
        lathe("hang_pot", [(0.0, 0.04), (0.02, 0.055), (0.08, 0.07), (0.1, 0.062), (0.11, 0.075), (0.1, 0.055), (0.04, 0.045)], pot_mat, steps=28),
        loc=(0.0, 0.0, -0.38),
    )
    for index in range(6):
        angle = index * 1.05
        frond = leaf(f"trail_{index}", 0.16 + (index % 3) * 0.03, 0.06, deep if index % 2 else leaf_mat, "trail", curl=0.16)
        loc = (math.cos(angle) * 0.04, math.sin(angle) * 0.04, -0.3)
        part(root, frond, loc=loc)
        aim(frond, (math.cos(angle) * 0.3, math.sin(angle) * 0.3, -0.85))


@piece("watering-can", "Watering can", "floor")
def build_can(root):
    metal = pbr("CanMetal", "#d7d2c8", 0.28, 0.55)
    grip = pbr("CanGrip", "#6b432c", 0.55)
    body = lathe(
        "can_body",
        [(0.0, 0.07), (0.02, 0.09), (0.12, 0.1), (0.16, 0.08), (0.175, 0.05), (0.16, 0.045), (0.05, 0.06)],
        metal,
        steps=32,
    )
    part(root, body, scale=(1.0, 0.86, 1.0))
    part(root, lathe("can_lid", [(0.0, 0.0), (0.01, 0.05), (0.025, 0.045), (0.04, 0.012)], metal, steps=20), loc=(0.0, 0.0, 0.16))
    part(root, uv_sphere("can_knob", 0.012, grip, u=10, v=8), loc=(0.0, 0.0, 0.2))
    part(
        root,
        poly_tube(
            "spout",
            [(0.06, -0.04, 0.12), (0.12, -0.08, 0.14), (0.2, -0.12, 0.16)],
            0.012,
            metal,
            bevel=3,
            radii=[1.0, 0.85, 1.35],
        ),
    )
    part(root, torus("rose", 0.018, 0.003, metal, 12, 4), loc=(0.2, -0.12, 0.16), rot=(0.6, 0.4, 0.0))
    part(root, poly_tube("can_handle", [(-0.04, 0.0, 0.14), (-0.1, 0.0, 0.2), (-0.12, 0.0, 0.1), (-0.05, 0.0, 0.04)], 0.008, metal, bevel=3))


@piece("dog-bed", "Dog bed", "floor")
def build_dog_bed(root):
    bolster_mat = pbr("Bolster", "#c4846a", 0.75)
    cushion_mat = pbr("DogCushion", "#f3ead7", 0.8)
    ring = torus("bolster", 0.26, 0.055, bolster_mat, 28, 10)
    for vert in ring.data.vertices:
        vert.co.x *= 1.2
        vert.co.y *= 0.82
        vert.co.z *= 0.72
        vert.co.z += 0.04
    part(root, ring)
    part(root, uv_sphere("dog_cushion", 0.2, cushion_mat, u=20, v=12, scale=(1.15, 0.78, 0.28)), loc=(0.0, 0.0, 0.06))


@piece("photo-frame", "Photo frame", "floor")
def build_photo(root):
    frame_mat = wood("PhotoFrame", "#6b432c", 0.45)
    gilt = pbr("PhotoGilt", "#c6a15a", 0.32, 0.7)
    photo = pbr("Meadow", "#8eafd0", 0.55, image=painting("MeadowImg", "meadow"))
    part(root, poly_tube("photo_frame", arch_points(0.08, 0.12, 0.08, -0.008, 0.02), 0.007, frame_mat, bevel=2, closed=True))
    pane = disc("photo", 1.0, -0.012, photo, segments=28, normal="y")
    uv_planar(pane, "y")
    part(root, pane, loc=(0.0, 0.0, 0.1), scale=(0.062, 1.0, 0.09))
    part(root, poly_tube("photo_liner", arch_points(0.068, 0.12, 0.068, -0.012, 0.028, steps=8), 0.0025, gilt, bevel=2, closed=True))
    part(root, poly_tube("easel", [(0.0, 0.0, 0.03), (0.0, 0.04, 0.02), (0.0, 0.055, 0.0)], 0.004, frame_mat, bevel=2))


@piece("key-rack", "Key rack", "wall")
def build_keys(root):
    board = wood("KeyBoard", "#a87548", 0.5)
    brass = pbr("KeyBrass", "#c6a15a", 0.3, 0.8)
    part(root, poly_tube("plaque", arch_points(0.12, 0.08, 0.12, -0.008, 0.0, steps=8), 0.01, board, bevel=2, closed=True))
    for index, x in enumerate((-0.07, 0.0, 0.07)):
        part(root, poly_tube(f"keyhook_{index}", [(x, -0.01, 0.05), (x, -0.03, 0.04), (x, -0.045, 0.055)], 0.004, brass, bevel=2))
    for index, x in enumerate((-0.07, 0.07)):
        part(root, torus(f"bow_{index}", 0.012, 0.0025, brass, 12, 4), loc=(x, -0.03, 0.03), rot=(math.pi / 2, 0.0, 0.2 * index))
        part(root, poly_tube(f"shaft_{index}", [(x, -0.03, 0.018), (x + 0.004, -0.032, -0.01)], 0.0022, brass, bevel=2))


@piece("folded-throw", "Folded throw", "floor")
def build_throw(root):
    cloth = pbr("Throw", "#c46a45", 0.78, image=stripe_image("ThrowStripe", ["#c46a45", "#c46a45", "#f3e6c8", "#c46a45"]))
    length, depth, folds = 0.46, 0.32, 5
    bm = bmesh.new()
    nu, nv = 40, 10
    grid = []
    for i in range(nu):
        t = i / (nu - 1)
        x = (t - 0.5) * length
        wave = 0.02 * (1.0 - math.cos(t * folds * TAU))
        if t < 0.14:
            wave += 0.018 * math.sin((0.14 - t) / 0.14 * math.pi)
        row = []
        for j in range(nv):
            s = j / (nv - 1)
            y = (s - 0.5) * depth
            z = 0.025 + wave + 0.004 * math.sin(s * math.pi)
            row.append(bm.verts.new((x, y, z)))
        grid.append(row)
    for i in range(nu - 1):
        for j in range(nv - 1):
            bm.faces.new((grid[i][j], grid[i][j + 1], grid[i + 1][j + 1], grid[i + 1][j]))
    blanket = mesh_from_bmesh("throw", bm, cloth)
    uv_planar(blanket, "z")
    mod = blanket.modifiers.new("throw_shell", "SOLIDIFY")
    mod.thickness = 0.006
    bpy.context.view_layer.objects.active = blanket
    blanket.select_set(True)
    bpy.ops.object.modifier_apply(modifier=mod.name)
    part(root, blanket)


# --- studio and export -------------------------------------------------------


def look_at(obj, target):
    direction = Vector(target) - obj.location
    obj.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()


def studio(cam, center, mount, low, high):
    scene = bpy.context.scene
    world = scene.world or bpy.data.worlds.new("Studio")
    scene.world = world
    world.use_nodes = True
    background = world.node_tree.nodes.get("Background")
    background.inputs[0].default_value = (0.96, 0.92, 0.86, 1.0)
    background.inputs[1].default_value = 1.0
    plaster = pbr("StudioPlaster", "#f4eadc", 0.94)
    if mount == "wall":
        wall = box_soft("studio_wall", (4.2, 0.05, 4.2), plaster, bevel=0.0)
        wall.location = ((low.x + high.x) * 0.5, high.y + 0.08, (low.z + high.z) * 0.5)
    elif mount == "floor":
        floor = box_soft("studio_floor", (8.0, 8.0, 0.04), plaster, bevel=0.0)
        floor.location = (0.0, 0.0, low.z - 0.025)
    key = bpy.data.lights.new("key", "SUN")
    key.energy = 2.5
    key.color = (1.0, 0.9, 0.74)
    key.angle = math.radians(14)
    key_obj = bpy.data.objects.new("key", key)
    bpy.context.scene.collection.objects.link(key_obj)
    key_obj.location = center + Vector((-1.2, -1.4, 1.8))
    look_at(key_obj, center)
    fill = bpy.data.lights.new("fill", "SUN")
    fill.energy = 0.85
    fill.color = (1.0, 0.93, 0.84)
    fill.angle = math.radians(28)
    fill_obj = bpy.data.objects.new("fill", fill)
    bpy.context.scene.collection.objects.link(fill_obj)
    fill_obj.location = center + Vector((1.4, -0.6, 0.8))
    look_at(fill_obj, center)
    scene.camera = cam


def render_tile(path, samples):
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = samples
    scene.cycles.use_adaptive_sampling = True
    scene.cycles.adaptive_threshold = 0.02
    scene.cycles.use_denoising = True
    scene.cycles.max_bounces = 6
    scene.render.resolution_x = 480
    scene.render.resolution_y = 480
    scene.render.film_transparent = False
    scene.render.filepath = path
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    scene.view_settings.exposure = 0.0
    bpy.ops.render.render(write_still=True)


def build_one(item, out_dir, tile_dir, index, samples):
    clear_scene()
    enable_gltf()
    root = empty(item["slug"])
    root["hearth_mount"] = item["mount"]
    root["hearth_label"] = item["label"]
    item["build"](root)
    seat(root, item["mount"])
    freeze_tree(root)
    select_tree(root)
    export_glb(os.path.join(out_dir, item["slug"] + ".glb"))
    low, high = world_bounds(root)
    center = (low + high) * 0.5
    extent = high - low
    radius = max(extent.length * 0.5, max(extent.x, extent.y, extent.z) * 0.55, 0.05)
    cam_data = bpy.data.cameras.new("cam")
    cam_data.lens = 58
    cam = bpy.data.objects.new("cam", cam_data)
    bpy.context.scene.collection.objects.link(cam)
    if item["slug"] == "toy-chest":
        elevation = math.radians(58)
    elif item["mount"] == "ceiling":
        elevation = math.radians(-16)
    else:
        elevation = math.radians(26)
    azimuth = math.radians(34)
    direction = Vector(
        (
            math.sin(azimuth) * math.cos(elevation),
            -math.cos(azimuth) * math.cos(elevation),
            math.sin(elevation),
        )
    )
    distance = radius / math.tan(cam_data.angle * 0.5) * 1.32
    cam.location = center + direction * distance
    look_at(cam, center)
    studio(cam, center, item["mount"], low, high)
    tile = os.path.join(tile_dir, f"{index:02d}-{item['slug']}.png")
    render_tile(tile, samples)
    print(f"OK {item['slug']} bounds {tuple(round(v, 3) for v in extent)}", flush=True)
    return tile


def parse_args():
    raw = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    out = os.path.join(ROOT, "public", "models", "props", "decor")
    tiles = "/tmp/hearth-decor-tiles"
    only = None
    samples = 24
    index = 0
    while index < len(raw):
        if raw[index] == "--out":
            out = raw[index + 1]
            index += 2
        elif raw[index] == "--tiles":
            tiles = raw[index + 1]
            index += 2
        elif raw[index] == "--only":
            only = set(raw[index + 1].split(","))
            index += 2
        elif raw[index] == "--samples":
            samples = int(raw[index + 1])
            index += 2
        else:
            index += 1
    return out, tiles, only, samples


def main():
    out, tiles, only, samples = parse_args()
    os.makedirs(out, exist_ok=True)
    os.makedirs(tiles, exist_ok=True)
    chosen = [item for item in CATALOG if only is None or item["slug"] in only]
    index_entries = []
    failed = []
    for index, item in enumerate(CATALOG):
        if item not in chosen:
            continue
        print(f"BUILD {item['slug']}", flush=True)
        try:
            tile = build_one(item, out, tiles, index, samples)
            index_entries.append({"file": os.path.basename(tile), "label": item["label"], "slug": item["slug"]})
        except Exception:
            traceback.print_exc()
            failed.append(item["slug"])
    with open(os.path.join(tiles, "index.json"), "w", encoding="utf-8") as handle:
        json.dump(index_entries, handle, indent=2)
    print(f"BUILT {len(index_entries)} FAILED {failed}", flush=True)
    if failed:
        sys.exit(1)


if __name__ == "__main__":
    main()
