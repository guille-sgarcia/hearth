"""Sculpt a Hearth palm and export it as the fingers part.

Index, middle, ring, and pinky grow out of one palm, with a thumb on the
radial side. The digits are separated along their length, curled in a
relaxed rest, and finished with short nails. The mesh is generated in
Blender. Nothing is imported.

Run:
  blender --background --python art/blender/parts/sculpt_fingers.py
"""

from __future__ import annotations

import math
import os
import sys
import traceback

import bmesh
import bpy
from mathutils import Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
GLB_PATH = os.path.join(ROOT, "public", "models", "parts", "fingers.glb")
FRAME_PATH = "/cursor/stores/bc-0809c7d1-2fce-4d79-8b0b-aa14e1490bae/media/parts/fingers.png"

RADIAL = 48
SHAFT = 96
BASE_RINGS = 10
TIP_RINGS = 14
EXPO = 0.8
VOXEL = 0.00034
PALM_RADIAL = 64
PALM_RINGS = 40

WIDTH_KEYS = (
    (0.00, 1.12),
    (0.18, 0.94),
    (0.45, 1.03),
    (0.60, 0.90),
    (0.76, 0.98),
    (0.90, 0.90),
    (1.00, 0.84),
)
THICK_KEYS = (
    (0.00, 1.06),
    (0.18, 0.92),
    (0.45, 1.01),
    (0.60, 0.88),
    (0.76, 0.96),
    (0.90, 0.90),
    (1.00, 0.86),
)

# Roots sit inside the palm. +X is the pinky side, +Y runs toward the fingertips, +Z is dorsal.
FINGERS = (
    {
        "name": "Index",
        "length": 0.046,
        "width": 0.0082,
        "thick": 0.0068,
        "spread": 8.0,
        "roll": 6.0,
        "yaw": 2.0,
        "root": (-0.0158, 0.0430, 0.0022),
        "flex": ((0.16, 0.07, 16.0), (0.48, 0.055, 32.0), (0.76, 0.045, 12.0)),
        "nail": (0.74, 0.955, 0.72, 0.00055),
        "taper": 0.02,
    },
    {
        "name": "Middle",
        "length": 0.052,
        "width": 0.0086,
        "thick": 0.0072,
        "spread": 2.0,
        "roll": 1.5,
        "yaw": 0.4,
        "root": (-0.0052, 0.0455, 0.0030),
        "flex": ((0.16, 0.07, 14.0), (0.48, 0.055, 28.0), (0.76, 0.045, 10.0)),
        "nail": (0.73, 0.958, 0.76, 0.00058),
        "taper": 0.0,
    },
    {
        "name": "Ring",
        "length": 0.048,
        "width": 0.0080,
        "thick": 0.0066,
        "spread": -4.5,
        "roll": -3.5,
        "yaw": -1.4,
        "root": (0.0054, 0.0440, 0.0024),
        "flex": ((0.16, 0.07, 18.0), (0.48, 0.055, 34.0), (0.76, 0.045, 12.0)),
        "nail": (0.745, 0.954, 0.70, 0.00052),
        "taper": 0.03,
    },
    {
        "name": "Pinky",
        "length": 0.037,
        "width": 0.0068,
        "thick": 0.0058,
        "spread": -9.0,
        "roll": -6.0,
        "yaw": -2.0,
        "root": (0.0146, 0.0415, 0.0014),
        "flex": ((0.16, 0.075, 18.0), (0.48, 0.055, 36.0), (0.76, 0.045, 14.0)),
        "nail": (0.76, 0.95, 0.62, 0.00042),
        "taper": 0.06,
    },
    {
        "name": "Thumb",
        "length": 0.034,
        "width": 0.0102,
        "thick": 0.0084,
        "spread": 0.0,
        "roll": 8.0,
        "yaw": -6.0,
        "root": (-0.0145, 0.020, -0.0015),
        "aim": (-0.72, 0.58, -0.32),
        "flex": ((0.22, 0.09, 18.0), (0.64, 0.07, 24.0), (0.78, 0.05, 8.0)),
        "nail": (0.70, 0.94, 0.78, 0.0005),
        "taper": 0.05,
    },
)

CREASES = ((0.46, 0.028, 0.00042), (0.74, 0.024, 0.00032))


def smoothstep(edge0: float, edge1: float, value: float) -> float:
    if edge1 == edge0:
        return 1.0 if value >= edge1 else 0.0
    t = min(1.0, max(0.0, (value - edge0) / (edge1 - edge0)))
    return t * t * (3.0 - 2.0 * t)


def monotone_slopes(keys: tuple[tuple[float, float], ...]) -> list[float]:
    xs = [key[0] for key in keys]
    ys = [key[1] for key in keys]
    count = len(xs)
    secant = [(ys[i + 1] - ys[i]) / (xs[i + 1] - xs[i]) for i in range(count - 1)]
    slopes = [0.0] * count
    for i in range(1, count - 1):
        if secant[i - 1] * secant[i] > 0.0:
            slopes[i] = 0.5 * (secant[i - 1] + secant[i])
    for i in range(count - 1):
        if abs(secant[i]) < 1e-12:
            slopes[i] = 0.0
            slopes[i + 1] = 0.0
            continue
        left = slopes[i] / secant[i]
        right = slopes[i + 1] / secant[i]
        hyp = left * left + right * right
        if hyp > 9.0:
            scale = 3.0 / math.sqrt(hyp)
            slopes[i] = scale * left * secant[i]
            slopes[i + 1] = scale * right * secant[i]
    return slopes


WIDTH_SLOPES = monotone_slopes(WIDTH_KEYS)
THICK_SLOPES = monotone_slopes(THICK_KEYS)


def sample_curve(keys: tuple[tuple[float, float], ...], slopes: list[float], s: float) -> float:
    if s <= keys[0][0]:
        return keys[0][1]
    if s >= keys[-1][0]:
        return keys[-1][1]
    for i in range(len(keys) - 1):
        s0, y0 = keys[i]
        s1, y1 = keys[i + 1]
        if s0 <= s <= s1:
            span = s1 - s0
            t = (s - s0) / span
            t2 = t * t
            t3 = t2 * t
            h00 = 2.0 * t3 - 3.0 * t2 + 1.0
            h10 = t3 - 2.0 * t2 + t
            h01 = -2.0 * t3 + 3.0 * t2
            h11 = t3 - t2
            return h00 * y0 + h10 * span * slopes[i] + h01 * y1 + h11 * span * slopes[i + 1]
    return keys[-1][1]


def srgb_channel(channel: float) -> float:
    if channel <= 0.04045:
        return channel / 12.92
    return ((channel + 0.055) / 1.055) ** 2.4


def hex_color(value: str) -> tuple[float, float, float, float]:
    value = value.lstrip("#")
    return tuple(srgb_channel(int(value[i : i + 2], 16) / 255.0) for i in (0, 2, 4)) + (1.0,)


def set_socket(node: bpy.types.Node, names: tuple[str, ...], value) -> None:
    for name in names:
        socket = node.inputs.get(name)
        if socket is not None:
            socket.default_value = value
            return


def skin_material() -> bpy.types.Material:
    mat = bpy.data.materials.new("Skin")
    mat.use_nodes = True
    mat.diffuse_color = hex_color("#e0a882")
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    set_socket(bsdf, ("Base Color",), hex_color("#e0a882"))
    set_socket(bsdf, ("Roughness",), 0.48)
    set_socket(bsdf, ("Specular IOR Level", "Specular"), 0.28)
    mat["hearth_role"] = "skin"
    return mat


def nail_material() -> bpy.types.Material:
    mat = bpy.data.materials.new("Nail")
    mat.use_nodes = True
    mat.diffuse_color = hex_color("#f3d0be")
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    set_socket(bsdf, ("Base Color",), hex_color("#f3d0be"))
    set_socket(bsdf, ("Roughness",), 0.32)
    set_socket(bsdf, ("Specular IOR Level", "Specular"), 0.38)
    set_socket(bsdf, ("Coat Weight",), 0.05)
    set_socket(bsdf, ("Coat Roughness",), 0.24)
    mat["hearth_role"] = "nail"
    return mat


def pitch_samples(flex: tuple, steps: int) -> list[float]:
    raw = []
    for i in range(steps + 1):
        s = i / steps
        density = 0.0
        for center, sigma, degrees in flex:
            angle = math.radians(degrees)
            z = (s - center) / sigma
            density += angle * math.exp(-0.5 * z * z) / (sigma * math.sqrt(2.0 * math.pi))
        raw.append(density)
    total = 0.0
    acc = [0.0]
    for i in range(steps):
        total += 0.5 * (raw[i] + raw[i + 1]) / steps
        acc.append(total)
    target = sum(math.radians(degrees) for _, _, degrees in flex)
    scale = target / total if total > 1e-8 else 1.0
    return [value * scale for value in acc]


def centerline(spec: dict) -> list[Vector]:
    steps = SHAFT
    pitch = pitch_samples(spec["flex"], steps)
    yaw_total = math.radians(spec["yaw"])
    length = spec["length"]
    points = []
    pos = Vector((0.0, 0.0, 0.0))
    for i in range(steps + 1):
        points.append(pos.copy())
        if i == steps:
            break
        s = i / steps
        eased = s * s * (3.0 - 2.0 * s)
        yaw = yaw_total * eased
        heading = pitch[i]
        step = length / steps
        pos.x += math.sin(yaw) * math.cos(heading) * step
        pos.y += math.cos(yaw) * math.cos(heading) * step
        pos.z += -math.sin(heading) * step
    return points


def frames(points: list[Vector], roll: float) -> list[tuple[Vector, Vector, Vector]]:
    up = Vector((0.0, 0.0, 1.0))
    built = []
    count = len(points)
    for i in range(count):
        if i == 0:
            tangent = points[1] - points[0]
        elif i == count - 1:
            tangent = points[-1] - points[-2]
        else:
            tangent = points[i + 1] - points[i - 1]
        tangent.normalize()
        lateral = tangent.cross(up)
        if lateral.length < 1e-6:
            lateral = tangent.cross(Vector((1.0, 0.0, 0.0)))
        lateral.normalize()
        dorsal = lateral.cross(tangent).normalized()
        cosine = math.cos(roll)
        sine = math.sin(roll)
        rolled_lateral = lateral * cosine - dorsal * sine
        rolled_dorsal = dorsal * cosine + lateral * sine
        rolled_lateral.normalize()
        rolled_dorsal = rolled_lateral.cross(tangent).normalized()
        built.append((tangent, rolled_lateral, rolled_dorsal))
    return built


def profile(theta: float, half_w: float, half_t: float, expo: float = EXPO) -> tuple[float, float]:
    cosine = math.cos(theta)
    sine = math.sin(theta)
    bx = math.copysign(abs(cosine) ** expo, cosine) * half_w
    nz = math.copysign(abs(sine) ** expo, sine) * half_t
    return bx, nz


def radii(spec: dict, s: float) -> tuple[float, float]:
    clamped = min(1.0, max(0.0, s))
    taper = 1.0 - spec["taper"] * smoothstep(0.45, 1.0, clamped)
    half_w = spec["width"] * 0.5 * sample_curve(WIDTH_KEYS, WIDTH_SLOPES, clamped) * taper
    half_t = spec["thick"] * 0.5 * sample_curve(THICK_KEYS, THICK_SLOPES, clamped) * taper
    return half_w, half_t


def new_ring(
    center: Vector,
    tangent: Vector,
    lateral: Vector,
    dorsal: Vector,
    half_w: float,
    half_t: float,
    s: float,
    along: float,
) -> list[Vector]:
    row = []
    for j in range(RADIAL):
        theta = math.tau * j / RADIAL
        bx, nz = profile(theta, half_w, half_t)
        if 0.0 <= s <= 1.0:
            palm = max(0.0, -math.sin(theta))
            pad = 0.04 + 0.10 * smoothstep(0.62, 0.94, s)
            nz -= abs(nz) * pad * palm
        row.append(center + tangent * along + lateral * bx + dorsal * nz)
    return row


def build_finger(spec: dict) -> bpy.types.Object:
    points = centerline(spec)
    orient = frames(points, math.radians(spec["roll"]))
    base_t, base_b, base_n = orient[0]
    tip_t, tip_b, tip_n = orient[-1]
    base_w, base_th = radii(spec, 0.0)
    tip_w, tip_th = radii(spec, 1.0)
    rows: list[list[Vector]] = []

    pole = points[0] - base_t * (base_th * 0.55)
    rows.append([pole])
    for i in range(1, BASE_RINGS):
        phi = math.pi * 0.5 * (1.0 - i / BASE_RINGS)
        rows.append(
            new_ring(
                points[0],
                base_t,
                base_b,
                base_n,
                base_w * math.cos(phi),
                base_th * math.cos(phi),
                -0.01,
                -math.sin(phi) * base_th * 0.55,
            )
        )
    for i in range(SHAFT + 1):
        s = i / SHAFT
        half_w, half_t = radii(spec, s)
        rows.append(new_ring(points[i], *orient[i], half_w, half_t, s, 0.0))
    for i in range(1, TIP_RINGS):
        phi = math.pi * 0.5 * (i / TIP_RINGS)
        rows.append(
            new_ring(
                points[-1],
                tip_t,
                tip_b,
                tip_n,
                tip_w * math.cos(phi),
                tip_th * math.cos(phi),
                1.01,
                math.sin(phi) * tip_th * 0.96,
            )
        )
    rows.append([points[-1] + tip_t * (tip_th * 0.96) - tip_n * (tip_th * 0.12)])
    return rows_to_object(f"Hearth.Finger.{spec['name']}", rows, RADIAL)


def palm_dims(t: float) -> tuple[Vector, float, float]:
    t = min(1.0, max(0.0, t))
    width = 0.024 + 0.026 * smoothstep(0.14, 0.78, t)
    thick = 0.012 + 0.003 * smoothstep(0.16, 0.7, t)
    center = Vector((0.0, 0.001 + t * 0.048, 0.0005 * math.sin(t * math.pi)))
    return center, width * 0.5, thick * 0.5


def shape_palm(bx: float, nz: float, t: float) -> tuple[float, float]:
    if nz < 0.0:
        span = min(1.0, abs(bx) / 0.024)
        nz += 0.0017 * math.sin(math.pi * t) * (1.0 - span * span)
        radial = math.exp(-0.5 * ((bx + 0.009) / 0.007) ** 2)
        ulnar = math.exp(-0.5 * ((bx - 0.010) / 0.008) ** 2)
        nz -= 0.0023 * radial * math.exp(-0.5 * ((t - 0.42) / 0.15) ** 2)
        nz -= 0.0014 * ulnar * math.exp(-0.5 * ((t - 0.58) / 0.16) ** 2)
    if nz > 0.0:
        nz -= 0.0014 * (bx / 0.022) ** 2
    if nz > 0.0 and t > 0.72:
        for kx, amp in ((-0.0158, 0.00115), (-0.0052, 0.00135), (0.0054, 0.0012), (0.0148, 0.0009)):
            along = math.exp(-0.5 * ((t - 0.9) / 0.045) ** 2)
            across = math.exp(-0.5 * ((bx - kx) / 0.0042) ** 2)
            nz += amp * along * across
    return bx, nz


def palm_ring(t: float, along: float, scale: float) -> list[Vector]:
    center, half_w, half_t = palm_dims(t)
    ring = []
    for j in range(PALM_RADIAL):
        theta = math.tau * j / PALM_RADIAL
        bx, nz = profile(theta, half_w * scale, half_t * scale, 1.0)
        bx, nz = shape_palm(bx / max(scale, 1e-4), nz / max(scale, 1e-4), t)
        bx *= scale
        nz *= scale
        ring.append(center + Vector((bx, along, nz)))
    return ring


def build_palm() -> bpy.types.Object:
    rows: list[list[Vector]] = []
    _, base_w, base_th = palm_dims(0.0)
    _, tip_w, tip_th = palm_dims(1.0)
    wrist_center, _, _ = palm_dims(0.0)
    tip_center, _, _ = palm_dims(1.0)
    rows.append([wrist_center + Vector((0.0, -base_th * 0.62, 0.0))])
    for i in range(1, 12):
        phi = math.pi * 0.5 * (1.0 - i / 12)
        rows.append(palm_ring(0.0, -math.sin(phi) * base_th * 0.62, math.cos(phi)))
    for i in range(PALM_RINGS + 1):
        rows.append(palm_ring(i / PALM_RINGS, 0.0, 1.0))
    for i in range(1, 12):
        phi = math.pi * 0.5 * (i / 12)
        rows.append(palm_ring(1.0, math.sin(phi) * tip_th * 0.5, math.cos(phi)))
    rows.append([tip_center + Vector((0.0, tip_th * 0.5, 0.0))])
    # The unused widths keep the distal cap matched to the palm rather than a sphere of the wrist.
    _ = (base_w, tip_w)
    return rows_to_object("Hearth.Palm", rows, PALM_RADIAL)


def rows_to_object(name: str, rows: list[list[Vector]], radial: int) -> bpy.types.Object:
    mesh = bpy.data.meshes.new(name)
    bm = bmesh.new()
    table: list[list[bmesh.types.BMVert]] = []
    for row in rows:
        table.append([bm.verts.new(point) for point in row])
    bm.verts.ensure_lookup_table()

    def add(indices: tuple[tuple[int, int], ...]) -> None:
        try:
            face = bm.faces.new([table[i][j] for i, j in indices])
        except ValueError:
            return
        face.smooth = True

    for j in range(radial):
        add(((0, 0), (1, j), (1, (j + 1) % radial)))
    for r in range(1, len(rows) - 2):
        for j in range(radial):
            j2 = (j + 1) % radial
            add(((r, j), (r, j2), (r + 1, j2), (r + 1, j)))
    last = len(rows) - 1
    prev = last - 1
    for j in range(radial):
        add(((last, 0), (prev, (j + 1) % radial), (prev, j)))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    mesh.validate(clean_customdata=False)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    for poly in mesh.polygons:
        poly.use_smooth = True
    bpy.context.scene.collection.objects.link(obj)
    return obj


def place_finger(obj: bpy.types.Object, spec: dict) -> None:
    obj.location = spec["root"]
    if "aim" in spec:
        direction = Vector(spec["aim"]).normalized()
        obj.rotation_euler = direction.to_track_quat("Y", "Z").to_euler()
    else:
        obj.rotation_euler = (0.0, 0.0, math.radians(spec["spread"]))


def capture_finger(obj: bpy.types.Object, spec: dict) -> dict:
    points = centerline(spec)
    orient = frames(points, math.radians(spec["roll"]))
    matrix = obj.matrix_world
    rotation = matrix.to_3x3()
    samples = []
    for i, point in enumerate(points):
        samples.append(
            (
                matrix @ point,
                (rotation @ orient[i][0]).normalized(),
                (rotation @ orient[i][1]).normalized(),
                (rotation @ orient[i][2]).normalized(),
                i / SHAFT,
            )
        )
    return {"name": spec["name"], "nail": spec["nail"], "width": spec["width"], "samples": samples}


def combine(objects: list[bpy.types.Object], skin: bpy.types.Material) -> bpy.types.Object:
    bm = bmesh.new()
    for obj in objects:
        part = bmesh.new()
        part.from_mesh(obj.data)
        part.transform(obj.matrix_world)
        mapping = {vert: bm.verts.new(vert.co) for vert in part.verts}
        bm.verts.ensure_lookup_table()
        for face in part.faces:
            try:
                created = bm.faces.new([mapping[vert] for vert in face.verts])
                created.smooth = True
            except ValueError:
                pass
        part.free()
    mesh = bpy.data.meshes.new("Hearth.Fingers")
    bm.to_mesh(mesh)
    bm.free()
    for obj in objects:
        bpy.data.objects.remove(obj, do_unlink=True)
    hand = bpy.data.objects.new("Hearth.Fingers", mesh)
    mesh.materials.append(skin)
    bpy.context.scene.collection.objects.link(hand)
    return hand


def apply_modifiers(obj: bpy.types.Object) -> None:
    bpy.context.view_layer.update()
    depsgraph = bpy.context.evaluated_depsgraph_get()
    eval_obj = obj.evaluated_get(depsgraph)
    new_mesh = bpy.data.meshes.new_from_object(eval_obj, depsgraph=depsgraph)
    old = obj.data
    materials = [mat for mat in old.materials]
    obj.modifiers.clear()
    obj.data = new_mesh
    new_mesh.name = old.name
    for mat in materials:
        if mat is not None:
            new_mesh.materials.append(mat)
    bpy.data.meshes.remove(old)


def fuse(hand: bpy.types.Object) -> None:
    remesh = hand.modifiers.new("Fuse", "REMESH")
    remesh.mode = "VOXEL"
    remesh.voxel_size = VOXEL
    remesh.adaptivity = 0.0
    if hasattr(remesh, "use_smooth_shade"):
        remesh.use_smooth_shade = True
    if hasattr(remesh, "use_remove_disconnected"):
        remesh.use_remove_disconnected = False
    smooth = hand.modifiers.new("Ease", "SMOOTH")
    smooth.factor = 0.45
    smooth.iterations = 5
    apply_modifiers(hand)
    for poly in hand.data.polygons:
        poly.use_smooth = True


def sculpt_surface(hand: bpy.types.Object, packs: list[dict], nail: bpy.types.Material) -> list[float]:
    mesh = hand.data
    weights = [0.0] * len(mesh.vertices)
    for index, vert in enumerate(mesh.vertices):
        co = vert.co
        best_d = 1e9
        best_i = 0
        best_pack = None
        for pack in packs:
            samples = pack["samples"]
            for sample_index in range(0, len(samples), 3):
                dist = (co - samples[sample_index][0]).length_squared
                if dist < best_d:
                    best_d = dist
                    best_i = sample_index
                    best_pack = pack
        samples = best_pack["samples"]
        start = max(0, best_i - 4)
        end = min(len(samples) - 1, best_i + 4)
        best_d = 1e9
        chosen = start
        for sample_index in range(start, end + 1):
            dist = (co - samples[sample_index][0]).length_squared
            if dist < best_d:
                best_d = dist
                chosen = sample_index
        point, _tangent, lateral, dorsal, s = samples[chosen]
        offset = co - point
        radial = (offset - samples[chosen][1] * offset.dot(samples[chosen][1])).length
        limit = best_pack["width"] * 0.72
        if radial > limit or s < 0.12:
            continue
        dorsal_comp = offset.dot(dorsal)
        side = offset.dot(lateral)
        for center, sigma, depth in CREASES:
            band = math.exp(-0.5 * ((s - center) / sigma) ** 2)
            if dorsal_comp < 0.0:
                vert.co += dorsal * depth * band * min(1.0, -dorsal_comp / 0.0015)
            elif dorsal_comp > 0.0:
                vert.co -= dorsal * depth * 0.55 * band * min(1.0, dorsal_comp / 0.0015)
        s0, s1, half_angle, lift = best_pack["nail"]
        if s0 - 0.04 <= s <= s1 + 0.03 and dorsal_comp > 0.0:
            angle = math.atan2(abs(side), dorsal_comp)
            u = ((s - s0) / (s1 - s0) - 0.5) / 0.5
            v = angle / half_angle
            radius = math.sqrt(u * u + v * v)
            if radius < 1.2:
                if radius <= 1.0:
                    weight = smoothstep(1.0, 0.55, radius)
                else:
                    weight = -0.4 * math.sin((radius - 1.0) / 0.2 * math.pi)
                weights[index] = weight
                vert.co += dorsal * lift * weight
    mesh.materials.append(nail)
    for poly in mesh.polygons:
        poly.use_smooth = True
        if sum(weights[i] for i in poly.vertices) / len(poly.vertices) > 0.45:
            poly.material_index = 1
    mesh.update()
    return weights


def signed_volume(bm: bmesh.types.BMesh) -> float:
    volume = 0.0
    for face in bm.faces:
        verts = face.verts
        origin = verts[0].co
        for i in range(1, len(verts) - 1):
            volume += origin.dot(verts[i].co.cross(verts[i + 1].co))
    return volume / 6.0


def island_count(bm: bmesh.types.BMesh) -> int:
    seen: set[int] = set()
    islands = 0
    for face in bm.faces:
        if face.index in seen:
            continue
        islands += 1
        stack = [face]
        seen.add(face.index)
        while stack:
            current = stack.pop()
            for edge in current.edges:
                for neighbor in edge.link_faces:
                    if neighbor.index not in seen:
                        seen.add(neighbor.index)
                        stack.append(neighbor)
    return islands


def mesh_report(obj: bpy.types.Object) -> dict:
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.verts.ensure_lookup_table()
    bm.edges.ensure_lookup_table()
    bm.faces.ensure_lookup_table()
    lengths = sorted(edge.calc_length() for edge in bm.edges)
    median = lengths[len(lengths) // 2] if lengths else 1.0
    worst = 0.0
    worst_at = Vector()
    for vert in bm.verts:
        if not vert.link_edges:
            continue
        center = Vector()
        for edge in vert.link_edges:
            center += edge.other_vert(vert).co
        center /= len(vert.link_edges)
        ratio = (vert.co - center).length / median
        if ratio > worst:
            worst = ratio
            worst_at = vert.co.copy()
    report = {
        "verts": len(bm.verts),
        "faces": len(bm.faces),
        "worst_spike": worst,
        "worst_at": tuple(round(v, 5) for v in worst_at),
        "nonmanifold": sum(1 for edge in bm.edges if len(edge.link_faces) != 2),
        "loose": sum(1 for vert in bm.verts if not vert.link_faces),
        "degenerate": sum(1 for face in bm.faces if face.calc_area() < 1e-12),
        "volume": signed_volume(bm),
        "islands": island_count(bm),
        "median_edge": median,
    }
    bm.free()
    return report


def validate(obj: bpy.types.Object) -> None:
    report = mesh_report(obj)
    nails = sum(1 for poly in obj.data.polygons if poly.material_index == 1)
    print(
        f"hand: verts={report['verts']} faces={report['faces']} nails={nails} "
        f"islands={report['islands']} spike={report['worst_spike']:.2f} at {report['worst_at']} "
        f"nonmanifold={report['nonmanifold']} loose={report['loose']} "
        f"degenerate={report['degenerate']} volume={report['volume']:.6e} edge={report['median_edge']:.5f}"
    )
    problems = []
    if report["verts"] < 20000:
        problems.append(f"hand is not high poly ({report['verts']} verts)")
    if report["islands"] != 1:
        problems.append(f"fingers are not attached ({report['islands']} shells)")
    if report["nonmanifold"] or report["loose"] or report["degenerate"]:
        problems.append("topology is not a closed shell")
    if report["volume"] <= 0.0:
        problems.append("inward normals")
    if report["worst_spike"] > 4.0:
        problems.append(f"spike ratio {report['worst_spike']:.2f}")
    if nails < 80:
        problems.append(f"nails did not land ({nails} faces)")
    if problems:
        raise RuntimeError("; ".join(problems))


def look_at(obj: bpy.types.Object, target: Vector) -> None:
    direction = target - obj.location
    obj.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()


def project(cam: bpy.types.Object, point: Vector, aspect: float) -> tuple[float, float] | None:
    local = cam.matrix_world.inverted() @ point
    depth = -local.z
    if depth < 1e-5:
        return None
    sensor_w = cam.data.sensor_width
    sensor_h = sensor_w / aspect
    x = (local.x / depth) * cam.data.lens / (sensor_w * 0.5)
    y = (local.y / depth) * cam.data.lens / (sensor_h * 0.5)
    return x, y


def frame_camera(cam: bpy.types.Object, objects: list[bpy.types.Object]) -> Vector:
    corners = []
    for obj in objects:
        for corner in obj.bound_box:
            corners.append(obj.matrix_world @ Vector(corner))
    center = sum(corners, Vector()) / len(corners)
    # From the index side and above the wrist, so the palm, the curl, and the nails are in one view.
    view = Vector((-0.26, -0.32, 0.91)).normalized()
    dist = max((corner - center).length for corner in corners) * 4.0
    aspect = bpy.context.scene.render.resolution_x / bpy.context.scene.render.resolution_y
    for _ in range(10):
        cam.location = center + view * dist
        look_at(cam, center)
        bpy.context.view_layer.update()
        projected = [project(cam, corner, aspect) for corner in corners]
        if any(item is None for item in projected):
            dist *= 1.35
            continue
        span = max(max(abs(item[0]), abs(item[1])) for item in projected)
        if span < 1e-4:
            break
        dist *= span / 0.90
        if abs(span - 0.90) < 0.03:
            break
    cam.location = center + view * dist
    look_at(cam, center + Vector((0.002, 0.008, 0.0)))
    bpy.context.view_layer.update()
    return center


def add_sun(name: str, location: Vector, energy: float, angle: float, color: tuple[float, float, float], target: Vector) -> None:
    light = bpy.data.lights.new(name, "SUN")
    light.energy = energy
    light.angle = math.radians(angle)
    light.color = color
    obj = bpy.data.objects.new(name, light)
    bpy.context.scene.collection.objects.link(obj)
    obj.location = location
    look_at(obj, target)


def composite_backdrop() -> None:
    scene = bpy.context.scene
    scene.render.film_transparent = True
    scene.use_nodes = True
    tree = scene.node_tree
    tree.nodes.clear()
    layers = tree.nodes.new("CompositorNodeRLayers")
    plate = tree.nodes.new("CompositorNodeRGB")
    plate.outputs[0].default_value = (0.94, 0.925, 0.905, 1.0)
    over = tree.nodes.new("CompositorNodeAlphaOver")
    over.inputs[0].default_value = 1.0
    out = tree.nodes.new("CompositorNodeComposite")
    tree.links.new(plate.outputs[0], over.inputs[1])
    tree.links.new(layers.outputs["Image"], over.inputs[2])
    tree.links.new(over.outputs["Image"], out.inputs["Image"])


def shade_world() -> None:
    world = bpy.data.worlds.new("Studio")
    bpy.context.scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes["Background"]
    bg.inputs["Color"].default_value = (1.0, 0.97, 0.93, 1.0)
    bg.inputs["Strength"].default_value = 0.34


def render_frame(objects: list[bpy.types.Object]) -> None:
    scene = bpy.context.scene
    preview = os.environ.get("HEARTH_FINGER_PREVIEW") == "1"
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 16 if preview else 128
    scene.cycles.use_adaptive_sampling = True
    scene.cycles.adaptive_threshold = 0.05 if preview else 0.02
    scene.cycles.seed = 4
    scene.cycles.use_denoising = False
    scene.cycles.max_bounces = 6
    scene.cycles.diffuse_bounces = 3
    scene.cycles.glossy_bounces = 2
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    scene.view_settings.exposure = 0.0
    scene.render.resolution_x = 900 if preview else 1600
    scene.render.resolution_y = 700 if preview else 1200
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = False
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    scene.render.filepath = FRAME_PATH

    cam_data = bpy.data.cameras.new("Frame")
    cam_data.lens = 85
    cam_data.sensor_width = 36
    cam_data.sensor_fit = "HORIZONTAL"
    cam_data.clip_start = 0.005
    cam_data.clip_end = 20
    cam = bpy.data.objects.new("FrameCamera", cam_data)
    scene.collection.objects.link(cam)
    scene.camera = cam
    center = frame_camera(cam, objects)
    to_cam = (cam.location - center).normalized()
    up = Vector((0.0, 0.0, 1.0))
    right = to_cam.cross(up).normalized()
    add_sun("Key", center + to_cam * 0.22 - right * 0.10 + up * 0.08, 0.62, 18.0, (1.0, 0.96, 0.92), center)
    add_sun("Fill", center + to_cam * 0.20 + right * 0.16 + up * 0.02, 0.22, 40.0, (0.93, 0.96, 1.0), center)
    add_sun("Rim", center - to_cam * 0.05 + up * 0.12, 0.28, 22.0, (1.0, 0.98, 0.96), center)
    composite_backdrop()
    os.makedirs(os.path.dirname(FRAME_PATH), exist_ok=True)
    bpy.ops.render.render(write_still=True)


def export_glb(root: bpy.types.Object, objects: list[bpy.types.Object]) -> None:
    os.makedirs(os.path.dirname(GLB_PATH), exist_ok=True)
    for obj in bpy.context.view_layer.objects:
        obj.select_set(False)
    root.select_set(True)
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = root
    import addon_utils

    addon_utils.enable("io_scene_gltf2")
    kwargs = {
        "filepath": GLB_PATH,
        "export_format": "GLB",
        "use_selection": True,
        "export_apply": True,
        "export_extras": True,
        "export_yup": True,
        "export_materials": "EXPORT",
        "export_cameras": False,
        "export_lights": False,
        "export_normals": True,
    }
    valid = {prop.identifier for prop in bpy.ops.export_scene.gltf.get_rna_type().properties}
    bpy.ops.export_scene.gltf(**{key: value for key, value in kwargs.items() if key in valid or key == "filepath"})


def main() -> None:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0

    skin = skin_material()
    nail = nail_material()
    fingers = []
    for spec in FINGERS:
        obj = build_finger(spec)
        place_finger(obj, spec)
        fingers.append(obj)
    palm = build_palm()
    bpy.context.view_layer.update()
    packs = [capture_finger(obj, spec) for obj, spec in zip(fingers, FINGERS)]
    hand = combine([palm, *fingers], skin)
    fuse(hand)
    sculpt_surface(hand, packs, nail)
    hand["hearth_status"] = "stylized"
    hand["hearth_kind"] = "fingers"
    hand["hearth_pose"] = "relaxed"
    hand["hearth_palm"] = "attached"
    hand["hearth_count"] = 5
    hand["hearth_note"] = "Palm with four fingers and a thumb, nails on, relaxed curl. Original Blender sculpt."
    validate(hand)

    root = bpy.data.objects.new("Hearth.Fingers", None)
    root.empty_display_type = "PLAIN_AXES"
    root.empty_display_size = 0.02
    root["hearth_status"] = "stylized"
    root["hearth_kind"] = "fingers"
    root["hearth_pose"] = "relaxed"
    root["hearth_palm"] = "attached"
    root["hearth_count"] = 5
    root["hearth_note"] = "Palm with four relaxed fingers and a thumb. Authored in Blender."
    scene.collection.objects.link(root)
    bpy.context.view_layer.update()
    world = hand.matrix_world.copy()
    hand.parent = root
    hand.matrix_world = world

    shade_world()
    render_frame([hand])
    export_glb(root, [hand])
    print(f"wrote {GLB_PATH}")
    print(f"wrote {FRAME_PATH}")


if __name__ == "__main__":
    try:
        main()
    except Exception:
        traceback.print_exc()
        sys.exit(1)
