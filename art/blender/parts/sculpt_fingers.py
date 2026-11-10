"""Sculpt four original Hearth fingers and export a glTF part.

The mesh is generated in Blender. Nothing is imported. The pose is a relaxed
open rest: the digits are separated, softly curled, and blunt at the tips,
in the proportion of a stylized life-sim hand.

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
from mathutils.bvhtree import BVHTree

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
GLB_PATH = os.path.join(ROOT, "public", "models", "parts", "fingers.glb")
FRAME_PATH = "/cursor/stores/bc-0809c7d1-2fce-4d79-8b0b-aa14e1490bae/media/parts/fingers.png"

RADIAL = 80
SHAFT = 168
BASE_RINGS = 16
TIP_RINGS = 18
EXPO = 0.84
MIN_GAP = 0.0030
BASE_CAP_DEPTH = 0.40
TIP_CAP_DEPTH = 0.92

# Soft life-sim taper. Knuckles are low rises, not beads.
WIDTH_KEYS = (
    (0.00, 1.08),
    (0.16, 0.90),
    (0.43, 1.06),
    (0.56, 0.86),
    (0.73, 1.00),
    (0.86, 0.88),
    (1.00, 0.84),
)
THICK_KEYS = (
    (0.00, 1.04),
    (0.16, 0.90),
    (0.43, 1.03),
    (0.56, 0.86),
    (0.73, 0.98),
    (0.86, 0.90),
    (1.00, 0.86),
)

# name, length, width, thick, spread, roll, yaw, flex (s, sigma, degrees), nail, taper
FINGERS = (
    {
        "name": "Index",
        "length": 0.0445,
        "width": 0.0087,
        "thick": 0.0075,
        "spread": 4.2,
        "roll": 7.0,
        "yaw": 2.5,
        "flex": ((0.18, 0.075, 10.0), (0.48, 0.055, 16.0), (0.76, 0.048, 6.0)),
        "nail": (0.78, 0.962, 0.66, 0.00038),
        "taper": 0.02,
    },
    {
        "name": "Middle",
        "length": 0.0500,
        "width": 0.0091,
        "thick": 0.0079,
        "spread": 0.8,
        "roll": 1.5,
        "yaw": 0.4,
        "flex": ((0.18, 0.075, 8.0), (0.48, 0.055, 14.0), (0.76, 0.048, 5.0)),
        "nail": (0.77, 0.964, 0.70, 0.00040),
        "taper": 0.00,
    },
    {
        "name": "Ring",
        "length": 0.0468,
        "width": 0.0085,
        "thick": 0.0074,
        "spread": -4.5,
        "roll": -4.0,
        "yaw": -1.6,
        "flex": ((0.18, 0.075, 11.0), (0.48, 0.055, 18.0), (0.76, 0.048, 7.0)),
        "nail": (0.785, 0.958, 0.64, 0.00036),
        "taper": 0.03,
    },
    {
        "name": "Pinky",
        "length": 0.0368,
        "width": 0.0071,
        "thick": 0.0063,
        "spread": -11.0,
        "roll": -8.0,
        "yaw": -3.0,
        "flex": ((0.18, 0.078, 14.0), (0.48, 0.055, 24.0), (0.76, 0.048, 10.0)),
        "nail": (0.80, 0.952, 0.55, 0.00030),
        "taper": 0.07,
    },
)

CREASES = ((0.20, 0.028, 0.00034), (0.50, 0.022, 0.00046), (0.78, 0.020, 0.00034))
DORSAL = ((0.48, 0.016, 0.00040), (0.76, 0.015, 0.00030))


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
    """sRGB hex as a linear shader color. The bytes are the intended display color."""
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
    set_socket(bsdf, ("Subsurface Weight", "Subsurface"), 0.0)
    set_socket(bsdf, ("Subsurface Radius",), (1.0, 0.4, 0.25))
    set_socket(bsdf, ("Subsurface Scale",), 0.0014)
    set_socket(bsdf, ("Subsurface IOR",), 1.4)
    mat["hearth_role"] = "skin"
    return mat


def nail_material() -> bpy.types.Material:
    mat = bpy.data.materials.new("Nail")
    mat.use_nodes = True
    mat.diffuse_color = hex_color("#f3d2c2")
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    set_socket(bsdf, ("Base Color",), hex_color("#f0c4ae"))
    set_socket(bsdf, ("Roughness",), 0.34)
    set_socket(bsdf, ("Specular IOR Level", "Specular"), 0.4)
    set_socket(bsdf, ("Coat Weight",), 0.04)
    set_socket(bsdf, ("Coat Roughness",), 0.22)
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
    """Dorsal normal stays toward world up. Roll tilts the nail toward the hand."""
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


def profile(theta: float, half_w: float, half_t: float) -> tuple[float, float]:
    cosine = math.cos(theta)
    sine = math.sin(theta)
    bx = math.copysign(abs(cosine) ** EXPO, cosine) * half_w
    nz = math.copysign(abs(sine) ** EXPO, sine) * half_t
    return bx, nz


def nail_weight(s: float, theta: float, nail: tuple[float, float, float, float]) -> float:
    s0, s1, half_angle, _lift = nail
    if s < s0 - 0.04 or s > s1 + 0.03:
        return 0.0
    angle = abs(theta - math.pi * 0.5)
    angle = min(angle, math.tau - angle)
    u = (s - s0) / (s1 - s0)
    u = (u - 0.5) / 0.5
    v = angle / half_angle
    radius = math.sqrt(u * u + v * v)
    if radius >= 1.22:
        return 0.0
    if radius <= 1.0:
        return smoothstep(1.0, 0.62, radius)
    # Shallow fold just outside the nail, continuous with the plate.
    return -0.42 * math.sin((radius - 1.0) / 0.22 * math.pi)


def displacement(s: float, theta: float, nail: tuple[float, float, float, float]) -> tuple[float, float]:
    if s < 0.0 or s > 1.0:
        return 0.0, 0.0
    palm = max(0.0, -math.sin(theta))
    back = max(0.0, math.sin(theta))
    offset = 0.0
    for center, sigma, depth in CREASES:
        z = (s - center) / sigma
        offset -= depth * math.exp(-0.5 * z * z) * palm
    for center, sigma, depth in DORSAL:
        z = (s - center) / sigma
        offset -= depth * math.exp(-0.5 * z * z) * back
    weight = nail_weight(s, theta, nail)
    offset += nail[3] * weight
    return offset, weight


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
    spec: dict,
    shift: float,
) -> list[tuple[Vector, float, float]]:
    nail = spec["nail"]
    row = []
    for j in range(RADIAL):
        theta = math.tau * j / RADIAL
        bx, nz = profile(theta, half_w, half_t)
        bx *= 1.0 + 0.025 * math.cos(theta)
        if 0.0 <= s <= 1.0:
            palm = max(0.0, -math.sin(theta))
            pad = 0.03 + 0.08 * smoothstep(0.62, 0.94, s)
            nz -= abs(nz) * pad * palm
        weight_s = s
        if nz > 0.0 and 0.0 <= s <= 1.0:
            plate = nail_weight(s, theta, nail)
            if plate > 0.0:
                plane = half_t * 0.9
                nz += (plane - nz) * plate * 0.38
        along_offset, weight = displacement(weight_s, theta, nail)
        point = (
            center
            + tangent * along
            + lateral * bx
            + dorsal * (nz - shift)
            + dorsal * along_offset
        )
        row.append((point, s, theta, weight))
    return row


def build_rows(spec: dict) -> list[list[tuple]]:
    points = centerline(spec)
    orient = frames(points, math.radians(spec["roll"]))
    base_t, base_b, base_n = orient[0]
    tip_t, tip_b, tip_n = orient[-1]
    base_w, base_th = radii(spec, 0.0)
    tip_w, tip_th = radii(spec, 1.0)
    rows: list[list[tuple]] = []

    pole = points[0] - base_t * (base_th * BASE_CAP_DEPTH)
    rows.append([(pole, -1.0, 0.0, 0.0)])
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
                -math.sin(phi) * base_th * BASE_CAP_DEPTH,
                spec,
                0.0,
            )
        )

    for i in range(SHAFT + 1):
        s = i / SHAFT
        half_w, half_t = radii(spec, s)
        rows.append(new_ring(points[i], *orient[i], half_w, half_t, s, 0.0, spec, 0.0))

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
                math.sin(phi) * tip_th * TIP_CAP_DEPTH,
                spec,
                math.sin(phi) * tip_th * 0.14,
            )
        )
    tip_pole = points[-1] + tip_t * (tip_th * TIP_CAP_DEPTH) - tip_n * (tip_th * 0.14)
    rows.append([(tip_pole, 2.0, 0.0, 0.0)])
    return rows


def rows_to_object(spec: dict, skin: bpy.types.Material, nail: bpy.types.Material) -> bpy.types.Object:
    rows = build_rows(spec)
    mesh = bpy.data.meshes.new(f"Hearth.Finger.{spec['name']}")
    bm = bmesh.new()
    table: list[list[bmesh.types.BMVert]] = []
    for row in rows:
        table.append([bm.verts.new(item[0]) for item in row])
    bm.verts.ensure_lookup_table()

    def add(indices: tuple[tuple[int, int], ...], material: int) -> None:
        verts = [table[i][j] for i, j in indices]
        try:
            face = bm.faces.new(verts)
        except ValueError:
            return
        face.smooth = True
        face.material_index = material

    radial = RADIAL
    first = table[1]
    for j in range(radial):
        add(((0, 0), (1, j), (1, (j + 1) % radial)), 0)
    for r in range(1, len(rows) - 2):
        for j in range(radial):
            j2 = (j + 1) % radial
            weights = [rows[r][j][3], rows[r][j2][3], rows[r + 1][j2][3], rows[r + 1][j][3]]
            material = 1 if min(weights) > 0.55 else 0
            add(((r, j), (r, j2), (r + 1, j2), (r + 1, j)), material)
    last = len(rows) - 1
    prev = last - 1
    for j in range(radial):
        add(((last, 0), (prev, (j + 1) % radial), (prev, j)), 0)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    if signed_volume(bm) < 0.0:
        bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    mesh.validate(clean_customdata=False)
    mesh.update()

    obj = bpy.data.objects.new(mesh.name, mesh)
    mesh.materials.append(skin)
    mesh.materials.append(nail)
    for poly in mesh.polygons:
        poly.use_smooth = True
    obj["hearth_status"] = "stylized"
    obj["hearth_kind"] = "finger"
    obj["hearth_digit"] = spec["name"].lower()
    obj["hearth_pose"] = "relaxed"
    obj["hearth_length_m"] = spec["length"]
    obj["hearth_note"] = "Original Hearth finger. Separated, relaxed, high poly. Not a placeholder."
    return obj


def signed_volume(bm: bmesh.types.BMesh) -> float:
    volume = 0.0
    for face in bm.faces:
        verts = face.verts
        origin = verts[0].co
        for i in range(1, len(verts) - 1):
            volume += origin.dot(verts[i].co.cross(verts[i + 1].co))
    return volume / 6.0


def mesh_report(obj: bpy.types.Object) -> dict:
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bm.verts.ensure_lookup_table()
    bm.edges.ensure_lookup_table()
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
    nonmanifold = sum(1 for edge in bm.edges if len(edge.link_faces) != 2)
    loose = sum(1 for vert in bm.verts if not vert.link_faces)
    degenerate = sum(1 for face in bm.faces if face.calc_area() < 1e-12)
    volume = signed_volume(bm)
    bm.free()
    return {
        "name": obj.name,
        "verts": len(mesh.vertices),
        "faces": len(mesh.polygons),
        "worst_spike": worst,
        "worst_at": tuple(round(v, 5) for v in worst_at),
        "nonmanifold": nonmanifold,
        "loose": loose,
        "degenerate": degenerate,
        "volume": volume,
        "median_edge": median,
    }


def world_bvh(obj: bpy.types.Object) -> tuple[BVHTree, list[Vector]]:
    mesh = obj.data
    verts = [obj.matrix_world @ vert.co for vert in mesh.vertices]
    polys = [poly.vertices[:] for poly in mesh.polygons]
    return BVHTree.FromPolygons(verts, polys), verts


def signed_gap(a: bpy.types.Object, b: bpy.types.Object) -> float:
    tree, _ = world_bvh(b)
    _, verts = world_bvh(a)
    worst = 1e9
    for vert in verts:
        hit = tree.find_nearest(vert)
        if hit is None or hit[0] is None:
            continue
        location, normal, _index, dist = hit
        signed = dist if (vert - location).dot(normal) >= 0.0 else -dist
        worst = min(worst, signed)
    return worst


def place(objects: list[bpy.types.Object]) -> None:
    cursor = 0.0
    centers = []
    for spec, obj in zip(FINGERS, objects):
        half = spec["width"] * 0.5 * 1.12
        if centers:
            cursor += half
        centers.append(cursor)
        cursor += half + MIN_GAP
    middle = centers[1]
    for spec, obj, center in zip(FINGERS, objects, centers):
        x = center - middle
        arch = (x / 0.02) ** 2
        obj.location = (x, -0.0011 * arch, -0.0024 * arch)
        obj.rotation_euler = (0.0, 0.0, math.radians(spec["spread"]))


def enforce_gaps(objects: list[bpy.types.Object]) -> list[float]:
    gaps = []
    for _ in range(8):
        bpy.context.view_layer.update()
        gaps = [signed_gap(a, b) for a, b in zip(objects, objects[1:])]
        if min(gaps) >= MIN_GAP:
            return gaps
        for pair, gap in enumerate(gaps):
            if gap < MIN_GAP:
                objects[pair + 1].location.x += (MIN_GAP - gap) + 0.00035
    bpy.context.view_layer.update()
    return [signed_gap(a, b) for a, b in zip(objects, objects[1:])]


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
    view = Vector((-0.14, -0.36, 0.92)).normalized()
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
        dist *= span / 0.86
        if abs(span - 0.86) < 0.035:
            break
    cam.location = center + view * dist
    look_at(cam, center + Vector((0.0, 0.004, -0.001)))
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


def render_frame(objects: list[bpy.types.Object], center: Vector) -> None:
    scene = bpy.context.scene
    preview = os.environ.get("HEARTH_FINGER_PREVIEW") == "1"
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 16 if preview else 144
    scene.cycles.use_adaptive_sampling = True
    scene.cycles.adaptive_threshold = 0.05 if preview else 0.015
    scene.cycles.seed = 4
    scene.cycles.use_denoising = False
    try:
        denoiser_names = {item.identifier for item in scene.cycles.bl_rna.properties["denoiser"].enum_items}
        if "OPENIMAGEDENOISE" in denoiser_names:
            scene.cycles.use_denoising = True
            scene.cycles.denoiser = "OPENIMAGEDENOISE"
    except (KeyError, TypeError):
        scene.cycles.use_denoising = False
    scene.cycles.max_bounces = 6
    scene.cycles.diffuse_bounces = 3
    scene.cycles.glossy_bounces = 2
    scene.cycles.caustics_reflective = False
    scene.cycles.caustics_refractive = False
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    scene.view_settings.exposure = 0.0
    scene.view_settings.gamma = 1.0
    scene.render.resolution_x = 800 if preview else 1600
    scene.render.resolution_y = 600 if preview else 1200
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = False
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    scene.render.filepath = FRAME_PATH

    cam_data = bpy.data.cameras.new("Frame")
    cam_data.lens = 90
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


def validate(objects: list[bpy.types.Object], gaps: list[float]) -> None:
    problems = []
    if len(objects) != 4:
        problems.append(f"expected 4 fingers, found {len(objects)}")
    if any(gap < MIN_GAP for gap in gaps):
        problems.append(f"fingers closer than {MIN_GAP:.4f} m: {gaps}")
    for obj in objects:
        report = mesh_report(obj)
        nails = sum(1 for poly in obj.data.polygons if poly.material_index == 1)
        print(
            f"{report['name']}: verts={report['verts']} faces={report['faces']} nails={nails} "
            f"spike={report['worst_spike']:.2f} at {report['worst_at']} "
            f"nonmanifold={report['nonmanifold']} loose={report['loose']} "
            f"degenerate={report['degenerate']} volume={report['volume']:.6e} "
            f"edge={report['median_edge']:.5f}"
        )
        if report["verts"] < 8000:
            problems.append(f"{obj.name} is not high poly ({report['verts']} verts)")
        if report["nonmanifold"] or report["loose"] or report["degenerate"]:
            problems.append(f"{obj.name} topology is not a closed shell")
        if report["volume"] <= 0.0:
            problems.append(f"{obj.name} has inward normals")
        if report["worst_spike"] > 3.5:
            problems.append(f"{obj.name} has a spike ratio {report['worst_spike']:.2f}")
    print("gaps_m", [round(gap, 5) for gap in gaps])
    if problems:
        raise RuntimeError("; ".join(problems))


def main() -> None:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0

    skin = skin_material()
    nail = nail_material()
    objects = []
    for spec in FINGERS:
        obj = rows_to_object(spec, skin, nail)
        scene.collection.objects.link(obj)
        objects.append(obj)
    place(objects)
    gaps = enforce_gaps(objects)
    validate(objects, gaps)

    root = bpy.data.objects.new("Hearth.Fingers", None)
    root.empty_display_type = "PLAIN_AXES"
    root.empty_display_size = 0.02
    root["hearth_status"] = "stylized"
    root["hearth_kind"] = "fingers"
    root["hearth_pose"] = "relaxed"
    root["hearth_count"] = 4
    root["hearth_note"] = "Four original fingers, separated and relaxed. Authored in Blender."
    scene.collection.objects.link(root)
    bpy.context.view_layer.update()
    for obj in objects:
        world = obj.matrix_world.copy()
        obj.parent = root
        obj.matrix_world = world

    shade_world()
    render_frame(objects, Vector((0.0, 0.02, 0.0)))
    export_glb(root, objects)
    print(f"wrote {GLB_PATH}")
    print(f"wrote {FRAME_PATH}")


if __name__ == "__main__":
    try:
        main()
    except Exception:
        traceback.print_exc()
        sys.exit(1)
