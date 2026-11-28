"""Author Hearth's skin part and export it to glTF.

Original stylized body, built in Blender. The skin color is painted in the
shader from falloff and occlusion, then baked. No external textures.

Run:
  blender --background --python art/blender/parts/export_skin.py -- --draft
  blender --background --python art/blender/parts/export_skin.py
"""

from __future__ import annotations

import math
import os
import sys

import bpy
import bmesh
from mathutils import Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
GLB_PATH = os.path.join(ROOT, "public", "models", "parts", "skin.glb")
BLEND_PATH = os.path.join(ROOT, "art", "blender", "parts", "skin.blend")
FRAME_PATH = "/cursor/stores/bc-0809c7d1-2fce-4d79-8b0b-aa14e1490bae/media/parts/skin.png"
DRAFT_PATH = "/tmp/skin-draft.png"

VOXEL = 0.005
STATUS = "stylized"


def srgb(hex_color: str) -> tuple[float, float, float, float]:
    value = hex_color.lstrip("#")
    channels = [int(value[i : i + 2], 16) / 255 for i in (0, 2, 4)]

    def linear(channel: float) -> float:
        if channel <= 0.04045:
            return channel / 12.92
        return ((channel + 0.055) / 1.055) ** 2.4

    return tuple(linear(channel) for channel in channels) + (1.0,)


def fresh() -> None:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0


def link(obj: bpy.types.Object) -> bpy.types.Object:
    bpy.context.scene.collection.objects.link(obj)
    return obj


def activate(obj: bpy.types.Object) -> None:
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)


class Skeleton:
    def __init__(self) -> None:
        self.coords: list[Vector] = []
        self.radii: list[tuple[float, float]] = []
        self.edges: list[tuple[int, int]] = []

    def vert(self, co: tuple[float, float, float], radius: tuple[float, float]) -> int:
        self.coords.append(Vector(co))
        self.radii.append(radius)
        return len(self.coords) - 1

    def edge(self, start: int, end: int) -> None:
        self.edges.append((start, end))

    def to_object(self) -> bpy.types.Object:
        mesh = bpy.data.meshes.new("skin_body")
        mesh.from_pydata([tuple(co) for co in self.coords], self.edges, [])
        mesh.update()
        obj = bpy.data.objects.new("skin", mesh)
        link(obj)
        obj.modifiers.new("Skin", "SKIN")
        activate(obj)
        skin = mesh.skin_vertices[0].data
        for index, radius in enumerate(self.radii):
            skin[index].radius = radius
            skin[index].use_root = index == 0
        subsurf = obj.modifiers.new("Subsurf", "SUBSURF")
        subsurf.levels = 2
        subsurf.render_levels = 2
        bpy.ops.object.modifier_apply(modifier="Skin")
        bpy.ops.object.modifier_apply(modifier="Subsurf")
        return obj


def build_body() -> bpy.types.Object:
    """Relaxed standing body. -Y is the front. End vertices sit on the surface."""
    skeleton = Skeleton()
    pelvis = skeleton.vert((0.0, 0.0, 0.96), (0.158, 0.112))
    waist = skeleton.vert((0.0, 0.0, 1.12), (0.096, 0.078))
    ribs = skeleton.vert((0.0, -0.01, 1.26), (0.138, 0.108))
    chest = skeleton.vert((0.0, -0.016, 1.36), (0.158, 0.118))
    neck = skeleton.vert((0.0, -0.004, 1.46), (0.052, 0.048))
    neck_top = skeleton.vert((0.0, -0.008, 1.54), (0.046, 0.044))
    bust = skeleton.vert((0.0, -0.105, 1.30), (0.078, 0.055))
    seat = skeleton.vert((0.0, 0.09, 0.94), (0.095, 0.06))
    skeleton.edge(pelvis, waist)
    skeleton.edge(waist, ribs)
    skeleton.edge(ribs, chest)
    skeleton.edge(chest, neck)
    skeleton.edge(neck, neck_top)
    skeleton.edge(ribs, bust)
    skeleton.edge(pelvis, seat)

    for side in (1.0, -1.0):
        shoulder = skeleton.vert((side * 0.195, -0.005, 1.40), (0.066, 0.058))
        elbow = skeleton.vert((side * 0.248, -0.04, 1.16), (0.044, 0.040))
        wrist = skeleton.vert((side * 0.210, -0.06, 0.96), (0.030, 0.024))
        palm = skeleton.vert((side * 0.205, -0.078, 0.915), (0.034, 0.018))
        skeleton.edge(chest, shoulder)
        skeleton.edge(shoulder, elbow)
        skeleton.edge(elbow, wrist)
        skeleton.edge(wrist, palm)

        down = Vector((side * 0.02, -0.28, -1.0)).normalized()
        across = Vector((side, -0.04, 0.0))
        across = (across - down * across.dot(down)).normalized()
        palm_co = skeleton.coords[palm]
        for offset, length, radius in (
            (-0.042, 0.058, 0.0096),
            (-0.014, 0.064, 0.0100),
            (0.014, 0.060, 0.0094),
            (0.042, 0.052, 0.0086),
        ):
            knuckle_co = palm_co + down * 0.02 + across * offset
            bend = (down + across * (offset * 0.35) + Vector((0.0, -0.12, 0.0))).normalized()
            mid_co = knuckle_co + bend * (length * 0.55)
            tip_co = mid_co + (down * 0.85 + Vector((0.0, -0.08, 0.0))).normalized() * (length * 0.5)
            knuckle = skeleton.vert(tuple(knuckle_co), (radius * 1.05, radius * 0.9))
            mid = skeleton.vert(tuple(mid_co), (radius * 0.92, radius * 0.8))
            tip = skeleton.vert(tuple(tip_co), (radius * 0.75, radius * 0.68))
            skeleton.edge(palm, knuckle)
            skeleton.edge(knuckle, mid)
            skeleton.edge(mid, tip)

        thumb_base = palm_co - across * 0.028 + down * 0.006
        thumb_tip = thumb_base - across * 0.042 + down * 0.02 + Vector((0.0, -0.028, 0.0))
        thumb_a = skeleton.vert(tuple(thumb_base), (0.012, 0.010))
        thumb_b = skeleton.vert(tuple(thumb_tip), (0.010, 0.008))
        skeleton.edge(palm, thumb_a)
        skeleton.edge(thumb_a, thumb_b)

        hip = skeleton.vert((side * 0.100, 0.0, 0.88), (0.088, 0.082))
        thigh = skeleton.vert((side * 0.090, 0.005, 0.68), (0.080, 0.076))
        knee = skeleton.vert((side * 0.082, -0.02, 0.48), (0.050, 0.048))
        shin = skeleton.vert((side * 0.078, 0.02, 0.30), (0.055, 0.050))
        ankle = skeleton.vert((side * 0.074, 0.0, 0.09), (0.034, 0.032))
        instep = skeleton.vert((side * 0.076, -0.04, 0.045), (0.040, 0.026))
        ball = skeleton.vert((side * 0.078, -0.09, 0.026), (0.042, 0.020))
        toe = skeleton.vert((side * 0.080, -0.145, 0.014), (0.036, 0.014))
        heel = skeleton.vert((side * 0.072, 0.03, 0.02), (0.032, 0.022))
        skeleton.edge(pelvis, hip)
        skeleton.edge(hip, thigh)
        skeleton.edge(thigh, knee)
        skeleton.edge(knee, shin)
        skeleton.edge(shin, ankle)
        skeleton.edge(ankle, instep)
        skeleton.edge(instep, ball)
        skeleton.edge(ball, toe)
        skeleton.edge(ankle, heel)

    return skeleton.to_object()


def sculpt_head() -> bpy.types.Object:
    """Oval head with a brow, nose, lips, chin, and shallow eye sockets."""
    mesh = bpy.data.meshes.new("head")
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=56, v_segments=40, radius=1.0)
    for vert in bm.verts:
        x, y, z = vert.co.x, vert.co.y, vert.co.z
        x *= 0.80
        y *= 0.88
        z *= 1.08
        if z < -0.15:
            taper = min(1.0, (-z - 0.15) / 0.9)
            x *= 1.0 - 0.34 * taper * taper
        chin = math.exp(-((x / 0.16) ** 2) - ((z + 0.78) ** 2) / 0.045)
        y -= chin * 0.10
        z -= chin * 0.08
        cheek = math.exp(-((abs(x) - 0.36) ** 2) / 0.05 - ((z - 0.02) ** 2) / 0.06)
        if abs(x) > 0.001:
            x += math.copysign(cheek * 0.055, x)
        y -= cheek * 0.035
        front = max(0.0, min(1.0, -y * 1.15))
        nose = math.exp(-((x / 0.11) ** 2) - ((z - 0.02) ** 2) / 0.045)
        bridge = math.exp(-((x / 0.045) ** 2) - ((z - 0.16) ** 2) / 0.03)
        y -= (nose * 0.09 + bridge * 0.06) * front
        for nx in (-0.075, 0.075):
            nostril = math.exp(-((x - nx) ** 2) / 0.0016 - ((z + 0.02) ** 2) / 0.0012)
            y += nostril * 0.025 * front
        for sx in (-0.33, 0.33):
            socket = math.exp(-((x - sx) ** 2) / 0.028 - ((z - 0.18) ** 2) / 0.012)
            y += socket * 0.10 * front
        brow = math.exp(-((abs(x) - 0.30) ** 2) / 0.04 - ((z - 0.34) ** 2) / 0.008)
        y -= brow * 0.055 * front
        lip = math.exp(-((x / 0.22) ** 2) - ((z + 0.42) ** 2) / 0.0045)
        y -= lip * 0.06 * front
        line = math.exp(-((x / 0.16) ** 2) - ((z + 0.44) ** 2) / 0.00055)
        y += line * 0.028 * front
        vert.co.x, vert.co.y, vert.co.z = x, y, z
    bmesh.ops.scale(bm, vec=(0.124, 0.124, 0.124), verts=list(bm.verts))
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new("head", mesh)
    obj.location = (0.0, -0.012, 1.55)
    return link(obj)


def add_ear(side: float) -> bpy.types.Object:
    mesh = bpy.data.meshes.new(f"ear_{side}")
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=16, v_segments=12, radius=1.0)
    for vert in bm.verts:
        x, y, z = vert.co
        x *= 0.35
        y *= 0.55
        z *= 1.15
        bowl = math.exp(-(y * y) / 0.25 - (z * z) / 0.35)
        x += side * bowl * 0.18
        vert.co.x, vert.co.y, vert.co.z = x, y, z
    bmesh.ops.scale(bm, vec=(0.046, 0.046, 0.046), verts=list(bm.verts))
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new("ear", mesh)
    obj.location = (side * 0.108, 0.0, 1.54)
    obj.rotation_euler = (0.15, 0.0, side * -0.4)
    return link(obj)


def join_and_fuse(parts: list[bpy.types.Object]) -> bpy.types.Object:
    for obj in parts:
        close_mesh(obj)
    for obj in bpy.context.view_layer.objects:
        obj.select_set(False)
    for obj in parts:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    body = bpy.context.view_layer.objects.active
    body.name = "skin"
    close_mesh(body)
    remesh = body.modifiers.new("Remesh", "REMESH")
    remesh.mode = "VOXEL"
    remesh.voxel_size = VOXEL
    remesh.adaptivity = 0.0
    bpy.ops.object.modifier_apply(modifier="Remesh")
    smooth = body.modifiers.new("Smooth", "SMOOTH")
    smooth.factor = 0.2
    smooth.iterations = 2
    bpy.ops.object.modifier_apply(modifier="Smooth")
    mesh = body.data
    zs = [vertex.co.z for vertex in mesh.vertices]
    shift = min(zs)
    if abs(shift) > 1e-6:
        for vertex in mesh.vertices:
            vertex.co.z -= shift
    xs = [vertex.co.x for vertex in mesh.vertices]
    drift = (min(xs) + max(xs)) * 0.5
    if abs(drift) > 1e-4:
        for vertex in mesh.vertices:
            vertex.co.x -= drift
    mesh.update()
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.normals_make_consistent(inside=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    bpy.ops.object.shade_smooth()
    return body


def close_mesh(obj: bpy.types.Object) -> None:
    activate(obj)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.remove_doubles(threshold=0.0001)
    bpy.ops.mesh.fill_holes(sides=32)
    bpy.ops.mesh.normals_make_consistent(inside=False)
    bpy.ops.object.mode_set(mode="OBJECT")


def shape_features(obj: bpy.types.Object) -> None:
    """Restore nose, lips, and sockets on the head after the fuse."""
    mesh = obj.data
    zs = [vertex.co.z for vertex in mesh.vertices]
    top = max(zs)
    head = [vertex for vertex in mesh.vertices if vertex.co.z > top - 0.22]
    count = max(1, len(head))
    center = Vector((
        sum(vertex.co.x for vertex in head) / count,
        sum(vertex.co.y for vertex in head) / count,
        sum(vertex.co.z for vertex in head) / count,
    ))
    for vertex in head:
        local = vertex.co - center
        if local.length > 0.15:
            continue
        front = max(0.0, min(1.0, -local.y * 8.0))
        nose = math.exp(-((local.x / 0.016) ** 2) - ((local.z - 0.0) ** 2) / 0.0005)
        bridge = math.exp(-((local.x / 0.008) ** 2) - ((local.z - 0.028) ** 2) / 0.00035)
        vertex.co.y -= (nose * 0.008 + bridge * 0.006) * front
        for sx in (-0.034, 0.034):
            socket = math.exp(-((local.x - sx) ** 2) / 0.0005 - ((local.z - 0.018) ** 2) / 0.00025)
            vertex.co.y += socket * 0.011 * front
        brow = math.exp(-((abs(local.x) - 0.032) ** 2) / 0.0004 - ((local.z - 0.042) ** 2) / 0.00018)
        vertex.co.y -= brow * 0.005 * front
        lip = math.exp(-((local.x / 0.026) ** 2) - ((local.z + 0.05) ** 2) / 0.0002)
        vertex.co.y -= lip * 0.008 * front
        line = math.exp(-((local.x / 0.018) ** 2) - ((local.z + 0.052) ** 2) / 0.000035)
        vertex.co.y += line * 0.003 * front
        chin = math.exp(-((local.x / 0.018) ** 2) - ((local.z + 0.085) ** 2) / 0.0003)
        vertex.co.y -= chin * 0.005
    mesh.update()
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.normals_make_consistent(inside=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    bpy.ops.object.shade_smooth()


def mesh_report(obj: bpy.types.Object) -> dict[str, float]:
    mesh = obj.data
    xs = [vertex.co.x for vertex in mesh.vertices]
    ys = [vertex.co.y for vertex in mesh.vertices]
    zs = [vertex.co.z for vertex in mesh.vertices]
    top = max(zs)
    head = [vertex.co for vertex in mesh.vertices if vertex.co.z > top - 0.26]
    front = min(head, key=lambda co: co.y)
    report = {
        "verts": float(len(mesh.vertices)),
        "faces": float(len(mesh.polygons)),
        "min_x": min(xs),
        "max_x": max(xs),
        "min_y": min(ys),
        "max_y": max(ys),
        "min_z": min(zs),
        "max_z": max(zs),
        "front_x": front.x,
        "front_y": front.y,
        "front_z": front.z,
    }
    print(
        "skin mesh",
        f"verts={int(report['verts'])}",
        f"faces={int(report['faces'])}",
        f"size=({report['max_x'] - report['min_x']:.3f}, {report['max_y'] - report['min_y']:.3f}, {report['max_z'] - report['min_z']:.3f})",
        f"front=({front.x:.3f}, {front.y:.3f}, {front.z:.3f})",
    )
    for z0 in (0.0, 0.3, 0.6, 0.9, 1.2, 1.5):
        count = sum(1 for vertex in mesh.vertices if z0 <= vertex.co.z < z0 + 0.3)
        print(f"  z {z0:.1f} verts {count}")
    bm = bmesh.new()
    bm.from_mesh(mesh)
    boundary = sum(1 for edge in bm.edges if edge.is_boundary)
    bm.free()
    print("boundary edges", boundary)
    report["boundary"] = float(boundary)
    return report


def add_eyes(obj: bpy.types.Object) -> list[bpy.types.Object]:
    """Original eyes set into the sockets, just proud of the lid."""
    mesh = obj.data
    top = max(vertex.co.z for vertex in mesh.vertices)
    head = [vertex.co for vertex in mesh.vertices if vertex.co.z > top - 0.30]
    center = Vector((
        sum(co.x for co in head) / len(head),
        sum(co.y for co in head) / len(head),
        sum(co.z for co in head) / len(head),
    ))
    eyes: list[bpy.types.Object] = []
    white_mat = principled("EyeWhite", "#f6f8f8", 0.16, specular=0.5)
    iris_mat = principled("Iris", "#4f6d58", 0.22, specular=0.45)
    catch_mat = principled("Catch", "#fffaf6", 0.06, specular=0.2, emission="#fffaf6", emission_strength=1.1)
    for side, name in ((1.0, "l"), (-1.0, "r")):
        band = [
            co for co in head
            if abs((co.x - center.x) - side * 0.034) < 0.016 and abs((co.z - center.z) - 0.018) < 0.018
        ]
        if not band:
            spot = center + Vector((side * 0.034, -0.07, 0.018))
        else:
            spot = min(band, key=lambda co: co.y)
            spot = Vector((spot.x, spot.y - 0.004, spot.z))
        seated = Vector((spot.x, spot.y + 0.007, spot.z - 0.004))
        white = uv_sphere(f"eye_white_{name}", 0.0145, 24, 16)
        white.location = seated
        white.scale = (1.15, 0.5, 1.02)
        assign(white, white_mat)
        iris = uv_sphere(f"iris_{name}", 0.0072, 16, 12)
        iris.location = (seated.x, seated.y - 0.006, seated.z)
        assign(iris, iris_mat)
        catch = uv_sphere(f"catch_{name}", 0.0016, 8, 6)
        catch.location = (seated.x + side * 0.003, seated.y - 0.008, seated.z + 0.0035)
        assign(catch, catch_mat)
        eyes.extend((white, iris, catch))
    return eyes


def uv_sphere(name: str, radius: float, u: int, v: int) -> bpy.types.Object:
    mesh = bpy.data.meshes.new(name)
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=radius)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    for poly in mesh.polygons:
        poly.use_smooth = True
    return link(bpy.data.objects.new(name, mesh))


def principled(
    name: str,
    color: str,
    roughness: float,
    specular: float = 0.3,
    emission: str | None = None,
    emission_strength: float = 0.0,
) -> bpy.types.Material:
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = srgb(color)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = 0.0
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = specular
    if emission and "Emission Color" in bsdf.inputs:
        bsdf.inputs["Emission Color"].default_value = srgb(emission)
        bsdf.inputs["Emission Strength"].default_value = emission_strength
    mat["hearth_status"] = STATUS
    return mat


def assign(obj: bpy.types.Object, mat: bpy.types.Material) -> None:
    obj.data.materials.clear()
    obj.data.materials.append(mat)


def mark(obj: bpy.types.Object, kind: str) -> None:
    obj["hearth_status"] = STATUS
    obj["hearth_kind"] = kind
    obj["hearth_note"] = "Original stylized skin for Hearth. Soft shading, not a flat color."


def unwrap(obj: bpy.types.Object) -> None:
    activate(obj)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    try:
        bpy.ops.uv.smart_project(angle_limit=1.05, island_margin=0.012)
    except Exception as error:
        print("smart project failed", error)
        bpy.ops.uv.cube_project(cube_size=0.4)
    bpy.ops.object.mode_set(mode="OBJECT")


def _smooth(distance: float, radius: float) -> float:
    if distance >= radius:
        return 0.0
    t = 1.0 - distance / radius
    return t * t * (3.0 - 2.0 * t)


def paint_skin(obj: bpy.types.Object) -> None:
    """Broad soft color only: blush, lips, ears, nose, knees. No mesh-edge lines."""
    mesh = obj.data
    top = max(vertex.co.z for vertex in mesh.vertices)
    head = [vertex for vertex in mesh.vertices if vertex.co.z > top - 0.24]
    nose = min(head, key=lambda vertex: vertex.co.y).co
    cheek_l = Vector((nose.x + 0.04, nose.y + 0.01, nose.z - 0.01))
    cheek_r = Vector((nose.x - 0.04, nose.y + 0.01, nose.z - 0.01))
    lip = Vector((nose.x, nose.y + 0.002, nose.z - 0.04))
    base = srgb("#e8b497")[:3]
    blush = srgb("#e07a74")[:3]
    lip_color = srgb("#c85d58")[:3]
    light = srgb("#f6d0b6")[:3]
    ear = srgb("#e39286")[:3]
    pink = srgb("#e8a090")[:3]

    if "SkinColor" in mesh.color_attributes:
        mesh.color_attributes.remove(mesh.color_attributes["SkinColor"])
    layer = mesh.color_attributes.new("SkinColor", "FLOAT_COLOR", "POINT")
    mesh.color_attributes.active_color = layer
    for vertex in mesh.vertices:
        color = list(base)

        def mix(target: tuple[float, float, float], amount: float) -> None:
            for channel in range(3):
                color[channel] = color[channel] * (1.0 - amount) + target[channel] * amount

        mix(blush, _smooth((vertex.co - cheek_l).length, 0.07) * 0.85)
        mix(blush, _smooth((vertex.co - cheek_r).length, 0.07) * 0.85)
        mix(lip_color, _smooth((vertex.co - lip).length, 0.038) * 0.9)
        mix(light, _smooth((vertex.co - nose).length, 0.028) * 0.5)
        if abs(vertex.co.x) > 0.08 and vertex.co.z > top - 0.22:
            mix(ear, 0.6)
        if abs(vertex.co.x) > 0.16 and 0.78 < vertex.co.z < 0.96:
            mix(pink, 0.4)
        if 0.4 < vertex.co.z < 0.56 and abs(vertex.co.x) < 0.16:
            mix(pink, 0.22)
        layer.data[vertex.index].color = (color[0], color[1], color[2], 1.0)
    print("skin paint nose", tuple(round(value, 3) for value in nose))


def bake_images(obj: bpy.types.Object):
    paint_skin(obj)
    unwrap(obj)
    mat = bpy.data.materials.new("SkinBake")
    mat.use_nodes = True
    tree = mat.node_tree
    nodes = tree.nodes
    links = tree.links
    nodes.clear()
    output = nodes.new("ShaderNodeOutputMaterial")
    emission = nodes.new("ShaderNodeEmission")
    color_source = nodes.new("ShaderNodeVertexColor")
    color_source.layer_name = "SkinColor"
    links.new(color_source.outputs["Color"], emission.inputs["Color"])
    links.new(emission.outputs["Emission"], output.inputs["Surface"])
    assign(obj, mat)
    albedo = bpy.data.images.new("SkinAlbedo", width=2048, height=2048, alpha=False)
    albedo.colorspace_settings.name = "sRGB"
    image = nodes.new("ShaderNodeTexImage")
    image.image = albedo
    image.select = True
    nodes.active = image
    scene = bpy.context.scene
    scene.cycles.samples = 1
    scene.cycles.use_denoising = False
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.render.bake.margin = 16
    if hasattr(scene.render.bake, "margin_type"):
        scene.render.bake.margin_type = "EXTEND"
    scene.render.bake.use_clear = True
    activate(obj)
    bpy.ops.object.bake(type="EMIT")
    pixels = list(albedo.pixels)
    colored = [value for value in pixels[0::4] if value > 0.02]
    if len(colored) < 1000:
        raise RuntimeError("skin albedo bake is empty")
    mean = sum(colored) / len(colored)
    deviation = math.sqrt(sum((value - mean) ** 2 for value in colored) / len(colored))
    spread = max(colored) - min(colored)
    print(f"albedo texels={len(colored)} mean={mean:.4f} deviation={deviation:.4f} spread={spread:.4f}")
    if spread < 0.02:
        raise RuntimeError("skin albedo baked nearly flat")
    return albedo


def export_material(albedo) -> bpy.types.Material:
    mat = principled("Skin", "#ffffff", 0.62, specular=0.12, emission="#e8b497", emission_strength=0.006)
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    if "Sheen Weight" in bsdf.inputs:
        bsdf.inputs["Sheen Weight"].default_value = 0.04
        bsdf.inputs["Sheen Roughness"].default_value = 0.55
        if "Sheen Tint" in bsdf.inputs:
            bsdf.inputs["Sheen Tint"].default_value = srgb("#e0a090")
    if "IOR" in bsdf.inputs:
        bsdf.inputs["IOR"].default_value = 1.4
    tree = mat.node_tree
    color_node = tree.nodes.new("ShaderNodeTexImage")
    color_node.image = albedo
    color_node.extension = "EXTEND"
    tree.links.new(color_node.outputs["Color"], bsdf.inputs["Base Color"])
    mat["hearth_status"] = STATUS
    mat["hearth_part"] = "skin"
    return mat


def studio(target: bpy.types.Object, height: float) -> None:
    scene = bpy.context.scene
    world = bpy.data.worlds.new("Studio")
    scene.world = world
    world.use_nodes = True
    background = world.node_tree.nodes["Background"]
    background.inputs[0].default_value = (1.0, 1.0, 1.0, 1.0)
    background.inputs[1].default_value = 0.18

    key_data = bpy.data.lights.new("Key", "AREA")
    key_data.shape = "RECTANGLE"
    key_data.size = 1.35
    key_data.size_y = 1.8
    key_data.energy = 55
    key_data.color = (1.0, 0.95, 0.90)
    key = bpy.data.objects.new("Key", key_data)
    key.location = (0.7, -1.85, height * 1.05)
    link(key)
    look = key.constraints.new("TRACK_TO")
    look.target = target
    look.track_axis = "TRACK_NEGATIVE_Z"
    look.up_axis = "UP_Y"

    fill_data = bpy.data.lights.new("Fill", "AREA")
    fill_data.shape = "RECTANGLE"
    fill_data.size = 1.8
    fill_data.energy = 18
    fill_data.color = (0.93, 0.95, 1.0)
    fill = bpy.data.objects.new("Fill", fill_data)
    fill.location = (-1.15, -1.5, height * 0.72)
    link(fill)
    look = fill.constraints.new("TRACK_TO")
    look.target = target
    look.track_axis = "TRACK_NEGATIVE_Z"
    look.up_axis = "UP_Y"

    ground_mesh = bpy.data.meshes.new("ground")
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=4.0)
    bm.to_mesh(ground_mesh)
    bm.free()
    ground = bpy.data.objects.new("ground", ground_mesh)
    ground.location = (0.0, 0.0, -0.002)
    ground.is_shadow_catcher = True
    assign(ground, principled("Ground", "#ffffff", 1.0, specular=0.02))
    link(ground)

    cam_data = bpy.data.cameras.new("Camera")
    cam_data.lens = 62
    cam_data.sensor_width = 36
    cam_data.sensor_height = 24
    cam_data.sensor_fit = "VERTICAL"
    camera = bpy.data.objects.new("Camera", cam_data)
    scene.camera = camera
    link(camera)
    aim = bpy.data.objects.new("aim", None)
    aim.location = (0.0, 0.0, height * 0.50)
    link(aim)
    half = height * 0.54
    fov = 2 * math.atan(cam_data.sensor_height / (2 * cam_data.lens))
    distance = half / math.tan(fov / 2)
    direction = Vector((0.28, -1.0, 0.02)).normalized()
    camera.location = Vector((0.0, 0.0, height * 0.50)) + direction * distance
    track = camera.constraints.new("TRACK_TO")
    track.target = aim
    track.track_axis = "TRACK_NEGATIVE_Z"
    track.up_axis = "UP_Y"


def render_frame(path: str, width: int, height: int, samples: int) -> None:
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = samples
    scene.cycles.use_denoising = True
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    scene.view_settings.exposure = 0.0
    scene.render.resolution_x = width
    scene.render.resolution_y = height
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = True
    scene.use_nodes = True
    tree = scene.node_tree
    tree.nodes.clear()
    layers = tree.nodes.new("CompositorNodeRLayers")
    white = tree.nodes.new("CompositorNodeRGB")
    white.outputs[0].default_value = (1.0, 1.0, 1.0, 1.0)
    over = tree.nodes.new("CompositorNodeAlphaOver")
    over.inputs[0].default_value = 1.0
    composite = tree.nodes.new("CompositorNodeComposite")
    tree.links.new(white.outputs[0], over.inputs[1])
    tree.links.new(layers.outputs["Image"], over.inputs[2])
    tree.links.new(over.outputs["Image"], composite.inputs["Image"])
    scene.render.image_settings.file_format = "PNG"
    scene.render.filepath = path
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.render.render(write_still=True)
    print("wrote", path)


def export_glb(objects: list[bpy.types.Object]) -> None:
    os.makedirs(os.path.dirname(GLB_PATH), exist_ok=True)
    for obj in bpy.context.view_layer.objects:
        obj.select_set(False)
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    addon = None
    import addon_utils

    addon_utils.enable("io_scene_gltf2")
    bpy.ops.export_scene.gltf(
        filepath=GLB_PATH,
        export_format="GLB",
        use_selection=True,
        export_apply=True,
        export_extras=True,
        export_yup=True,
        export_materials="EXPORT",
        export_image_format="AUTO",
    )
    print("wrote", GLB_PATH)
    del addon


def save_blend() -> None:
    os.makedirs(os.path.dirname(BLEND_PATH), exist_ok=True)
    for image in bpy.data.images:
        if image.packed_file is None and image.source == "GENERATED":
            image.pack()
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_PATH)
    print("wrote", BLEND_PATH)


def main() -> None:
    draft = "--draft" in sys.argv
    fresh()
    body = build_body()
    head = sculpt_head()
    ears = [add_ear(1.0), add_ear(-1.0)]
    skin = join_and_fuse([body, head, *ears])
    activate(skin)
    shape_features(skin)
    mark(skin, "skin")
    report = mesh_report(skin)
    if report["boundary"] > 0:
        raise RuntimeError("skin mesh is not closed")
    eyes = add_eyes(skin)
    for eye in eyes:
        mark(eye, "eye")
    aim_height = report["max_z"]
    target = bpy.data.objects.new("light_target", None)
    target.location = (0.0, 0.0, aim_height * 0.62)
    link(target)
    studio(target, aim_height)

    if draft:
        assign(skin, principled("Skin", "#e7b396", 0.56, specular=0.28, emission="#e7b396", emission_strength=0.01))
        render_frame(DRAFT_PATH, 800, 1100, 24)
        return

    albedo = bake_images(skin)
    assign(skin, export_material(albedo))
    export_glb([skin, *eyes])
    save_blend()
    render_frame(FRAME_PATH, 1200, 1600, 72)


if __name__ == "__main__":
    main()
