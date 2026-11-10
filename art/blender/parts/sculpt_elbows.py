"""Sculpt Hearth's elbow in the middle of one full arm.

Original mesh. The arm hangs from the shoulder to the wrist. The elbow is
the middle of that one surface: olecranon, epicondyles, and a soft front
hollow. It is not a separate cap, and it is not a short bent tube.

Run:
  blender --background --python art/blender/parts/sculpt_elbows.py
  blender --background --python art/blender/parts/sculpt_elbows.py -- --preview
"""

from __future__ import annotations

import math
import os
import sys

import bpy
import bmesh
from mathutils import Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
GLB_PATH = os.path.join(ROOT, "public", "models", "parts", "elbows.glb")
PNG_PATH = "/cursor/stores/bc-0809c7d1-2fce-4d79-8b0b-aa14e1490bae/media/parts/elbows.png"

RADIAL = 120
ALONG = 300
CAP_STEPS = 10
SHOULDER_AXIAL = 0.046
WRIST_AXIAL = 0.012
FLEX = math.radians(13)
CARRY = math.radians(7)
BEND_RADIUS = 0.22
SHOULDER_STRAIGHT = 0.22
FORE_STRAIGHT = 0.23

PREVIEW = "--preview" in sys.argv
FAST = "--fast" in sys.argv


def fresh() -> None:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0


def clamp(value: float, low: float, high: float) -> float:
    return max(low, min(high, value))


def lerp_keys(keys: list[tuple[float, float]], s: float) -> float:
    if s <= keys[0][0]:
        return keys[0][1]
    if s >= keys[-1][0]:
        return keys[-1][1]
    for i in range(len(keys) - 1):
        s0, v0 = keys[i]
        s1, v1 = keys[i + 1]
        if s <= s1:
            span = s1 - s0 or 1.0
            u = clamp((s - s0) / span, 0.0, 1.0)
            u = u * u * (3.0 - 2.0 * u)
            return v0 + (v1 - v0) * u
    return keys[-1][1]


def gauss(x: float, mu: float, sigma: float) -> float:
    d = (x - mu) / sigma
    return math.exp(-0.5 * d * d)


def ang_gauss(theta: float, center: float, sigma: float) -> float:
    d = (theta - center + math.pi) % (2.0 * math.pi) - math.pi
    return math.exp(-0.5 * (d / sigma) ** 2)


def rotate_around(vector: Vector, axis: Vector, angle: float) -> Vector:
    axis = axis.normalized()
    c = math.cos(angle)
    s = math.sin(angle)
    return vector * c + axis.cross(vector) * s + axis * axis.dot(vector) * (1.0 - c)


def forearm_direction(flex: float, carry: float) -> Vector:
    """Hanging arm, a small bend toward the front (-Y), carried slightly out."""
    x = 0.0
    y = -math.sin(flex)
    z = -math.cos(flex)
    ca = math.cos(carry)
    sa = math.sin(carry)
    return Vector((x * ca - y * sa, x * sa + y * ca, z)).normalized()


def build_centerline() -> tuple[list[Vector], int]:
    """Shoulder to wrist, hanging. The elbow is the middle of the path."""
    upper = Vector((0.0, 0.0, -1.0))
    fore = forearm_direction(FLEX, CARRY)
    axis = upper.cross(fore)
    if axis.length < 1e-8:
        axis = Vector((1.0, 0.0, 0.0))
    axis.normalize()
    angle = upper.angle(fore)
    inward = axis.cross(upper).normalized()
    arc_start = Vector((0.0, 0.0, 0.02))
    arc_center = arc_start + inward * BEND_RADIUS
    outward0 = -inward

    n_upper = int(ALONG * 0.46)
    n_arc = int(ALONG * 0.12)
    n_fore = ALONG - n_upper - n_arc
    points: list[Vector] = []
    proximal = arc_start + Vector((0.0, 0.0, SHOULDER_STRAIGHT))
    for i in range(n_upper):
        points.append(proximal.lerp(arc_start, i / n_upper))
    for i in range(n_arc):
        a = angle * (i / (n_arc - 1))
        points.append(arc_center + rotate_around(outward0, axis, a) * BEND_RADIUS)
    arc_end = points[-1]
    for i in range(1, n_fore + 1):
        points.append(arc_end + fore * (FORE_STRAIGHT * i / n_fore))

    elbow_i = n_upper + n_arc // 2
    shift = points[elbow_i].copy()
    return [point - shift for point in points], elbow_i


def transport_frames(points: list[Vector]) -> list[tuple[Vector, Vector, Vector]]:
    frames = []
    anterior = Vector((0.0, -1.0, 0.0))
    count = len(points)
    for i in range(count):
        if i == 0:
            tangent = points[1] - points[0]
        elif i == count - 1:
            tangent = points[-1] - points[-2]
        else:
            tangent = points[i + 1] - points[i - 1]
        tangent.normalize()
        anterior = anterior - tangent * anterior.dot(tangent)
        if anterior.length < 1e-6:
            anterior = tangent.cross(Vector((1.0, 0.0, 0.0)))
        anterior.normalize()
        binormal = tangent.cross(anterior).normalized()
        frames.append((tangent, anterior.copy(), binormal))
    return frames


def section_radius(s: float, theta: float) -> float:
    """Soft life-sim section. s is metres from the elbow, negative toward the shoulder."""
    base = lerp_keys(
        [
            (-0.28, 0.062),
            (-0.22, 0.055),
            (-0.14, 0.047),
            (-0.06, 0.042),
            (0.00, 0.044),
            (0.07, 0.039),
            (0.15, 0.036),
            (0.22, 0.031),
            (0.27, 0.025),
        ],
        s,
    )
    ap = lerp_keys([(-0.24, 0.96), (-0.08, 1.0), (0.0, 1.04), (0.12, 0.96), (0.26, 0.9)], s)
    ml = lerp_keys([(-0.24, 1.08), (-0.08, 1.02), (0.0, 1.14), (0.1, 1.06), (0.26, 1.08)], s)
    c = math.cos(theta)
    sn = math.sin(theta)
    a = base * ap
    b = base * ml
    radius = (a * b) / math.sqrt((b * c) ** 2 + (a * sn) ** 2)

    # Deltoid: the shoulder, wider to the outside and a little forward.
    radius += 0.016 * gauss(s, -0.23, 0.04) * ang_gauss(theta, math.pi * 0.5, 0.75)
    radius += 0.008 * gauss(s, -0.21, 0.035) * ang_gauss(theta, 0.25, 0.6)
    # Quiet upper-arm volume. Life-sim arms stay smooth.
    radius += 0.004 * gauss(s, -0.12, 0.05) * ang_gauss(theta, 0.15, 0.7)
    radius += 0.0035 * gauss(s, -0.13, 0.055) * ang_gauss(theta, math.pi, 0.8)
    # Elbow. A round point on the back, wider condyles, a shallow front hollow.
    # The arm is hanging, so the hollow is not a deep bent-arm crease.
    radius += 0.005 * gauss(s, 0.008, 0.035) * ang_gauss(theta, math.pi, 0.9)
    radius += 0.012 * gauss(s, 0.012, 0.016) * ang_gauss(theta, math.pi, 0.42)
    radius += 0.007 * gauss(s, 0.0, 0.014) * ang_gauss(theta, math.pi * 0.5, 0.32)
    radius += 0.008 * gauss(s, 0.002, 0.015) * ang_gauss(theta, -math.pi * 0.5, 0.32)
    radius -= 0.004 * gauss(s, -0.004, 0.016) * ang_gauss(theta, 0.0, 0.5)
    # Forearm and the wrist bones at the end.
    radius += 0.0045 * gauss(s, 0.09, 0.05) * ang_gauss(theta, -0.7, 0.55)
    radius += 0.003 * gauss(s, 0.08, 0.05) * ang_gauss(theta, 1.15, 0.5)
    if s > 0.03:
        fade = clamp((s - 0.03) / 0.06, 0.0, 1.0) * (1.0 - clamp((s - 0.2) / 0.06, 0.0, 1.0))
        radius += 0.0024 * fade * ang_gauss(theta, math.pi * 0.96, 0.24)
    radius += 0.0022 * gauss(s, 0.245, 0.012) * ang_gauss(theta, math.pi * 0.5, 0.28)
    radius += 0.0026 * gauss(s, 0.248, 0.012) * ang_gauss(theta, -math.pi * 0.55, 0.26)
    return max(0.016, radius)


def ring_point(center: Vector, anterior: Vector, lateral: Vector, radius: float, theta: float) -> Vector:
    return center + anterior * (math.cos(theta) * radius) + lateral * (math.sin(theta) * radius)


def arm_points() -> tuple[list[list[Vector]], list[list[tuple[float, float]]], tuple[Vector, Vector], dict]:
    points, elbow_i = build_centerline()
    frames = transport_frames(points)
    count = len(points)
    arc_len = [0.0]
    for i in range(1, count):
        arc_len.append(arc_len[-1] + (points[i] - points[i - 1]).length)
    total = arc_len[-1] or 1.0

    rings: list[list[Vector]] = []
    uvs: list[list[tuple[float, float]]] = []

    def theta_of(j: int) -> float:
        return -math.pi * 0.5 + (2.0 * math.pi * j / RADIAL)

    def frame_at(i: int, s: float) -> tuple[Vector, Vector, Vector]:
        tangent, anterior, binormal = frames[i]
        lateral = -binormal
        twist = 0.0
        if s > 0.0:
            t = clamp(s / 0.18, 0.0, 1.0)
            t = t * t * (3.0 - 2.0 * t)
            twist = math.radians(10.0) * t
            anterior = rotate_around(anterior, tangent, twist)
            lateral = rotate_around(lateral, tangent, twist)
        return tangent, anterior, lateral

    def add_coords(coords: list[Vector], v: float) -> None:
        rings.append(coords)
        uvs.append([(j / RADIAL, v) for j in range(RADIAL)])

    def dome_ring(end, outward, anterior, lateral, s: float, phi: float, axial: float) -> list[Vector]:
        coords = []
        for j in range(RADIAL):
            theta = theta_of(j)
            radius = section_radius(s, theta)
            coords.append(
                end
                + outward * (axial * math.cos(phi))
                + anterior * (radius * math.sin(phi) * math.cos(theta))
                + lateral * (radius * math.sin(phi) * math.sin(theta))
            )
        return coords

    s_top = arc_len[0] - arc_len[elbow_i]
    t0, a0, l0 = frame_at(0, s_top)
    outward0 = -t0
    for k in range(1, CAP_STEPS):
        phi = math.pi * 0.5 * (k / CAP_STEPS)
        add_coords(dome_ring(points[0], outward0, a0, l0, s_top, phi, SHOULDER_AXIAL), 0.02 * k / CAP_STEPS)

    samples = []
    for i in range(count):
        s = arc_len[i] - arc_len[elbow_i]
        samples.append(s)
        _tangent, anterior, lateral = frame_at(i, s)
        coords = []
        for j in range(RADIAL):
            theta = theta_of(j)
            coords.append(ring_point(points[i], anterior, lateral, section_radius(s, theta), theta))
        add_coords(coords, 0.06 + 0.88 * (arc_len[i] / total))

    s_wrist = samples[-1]
    t1, a1, l1 = frame_at(count - 1, s_wrist)
    for k in range(1, CAP_STEPS):
        phi = math.pi * 0.5 * (1.0 - k / CAP_STEPS)
        add_coords(dome_ring(points[-1], t1, a1, l1, s_wrist, phi, WRIST_AXIAL), 0.95 + 0.04 * k / CAP_STEPS)

    stats = {
        "flex_deg": math.degrees(frames[0][0].angle(frames[-1][0])),
        "length": total,
        "elbow_along": arc_len[elbow_i] / total,
        "anterior_at_elbow": frames[elbow_i][1].copy(),
        "s_top": s_top,
        "s_wrist": s_wrist,
    }
    poles = (points[0] + outward0 * SHOULDER_AXIAL, points[-1] + t1 * WRIST_AXIAL)
    return rings, uvs, poles, stats


def mesh_from_rings(name: str, rings, uvs, poles) -> bpy.types.Object:
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")
    vert_uv: dict[bmesh.types.BMVert, tuple[float, float]] = {}
    grid: list[list[bmesh.types.BMVert]] = []
    for ring, uv_ring in zip(rings, uvs):
        row = []
        for co, uv in zip(ring, uv_ring):
            vert = bm.verts.new(co)
            vert_uv[vert] = uv
            row.append(vert)
        grid.append(row)

    def bridge(a: list, b: list) -> None:
        n = len(a)
        for j in range(n):
            j2 = (j + 1) % n
            face = bm.faces.new((a[j], a[j2], b[j2], b[j]))
            for loop, vert in zip(loops := list(face.loops), (a[j], a[j2], b[j2], b[j])):
                loop[uv_layer].uv = vert_uv[vert]

    for i in range(len(grid) - 1):
        bridge(grid[i], grid[i + 1])

    pole_prox = bm.verts.new(poles[0])
    pole_dist = bm.verts.new(poles[1])
    vert_uv[pole_prox] = (0.5, 0.0)
    vert_uv[pole_dist] = (0.5, 1.0)
    n = len(grid[0])
    for j in range(n):
        j2 = (j + 1) % n
        face = bm.faces.new((pole_prox, grid[0][j2], grid[0][j]))
        for loop in face.loops:
            loop[uv_layer].uv = vert_uv[loop.vert]
        face = bm.faces.new((pole_dist, grid[-1][j], grid[-1][j2]))
        for loop in face.loops:
            loop[uv_layer].uv = vert_uv[loop.vert]

    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    non_manifold = [e for e in bm.edges if not e.is_manifold]
    if non_manifold:
        raise RuntimeError(f"{name} has {len(non_manifold)} non-manifold edges")

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    mesh.validate(clean_customdata=False)
    for poly in mesh.polygons:
        poly.use_smooth = True
    return bpy.data.objects.new(name, mesh)


def mark(obj: bpy.types.Object, kind: str) -> None:
    obj["hearth_status"] = "stylized"
    obj["hearth_kind"] = kind
    obj["hearth_part"] = "elbows"
    obj["hearth_construction"] = "full-arm"
    obj["hearth_note"] = (
        "Original Hearth elbow in the middle of one full arm, shoulder to wrist, hanging down. "
        "Not a separate cap, and not an imported asset."
    )


def skin_material() -> bpy.types.Material:
    mat = bpy.data.materials.new("Skin")
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = (0.878, 0.659, 0.510, 1.0)
    bsdf.inputs["Roughness"].default_value = 0.56
    bsdf.inputs["Metallic"].default_value = 0.0
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.32
    elif "Specular" in bsdf.inputs:
        bsdf.inputs["Specular"].default_value = 0.32
    if "Subsurface Weight" in bsdf.inputs:
        bsdf.inputs["Subsurface Weight"].default_value = 0.08
    elif "Subsurface" in bsdf.inputs:
        bsdf.inputs["Subsurface"].default_value = 0.08
    if "Subsurface Radius" in bsdf.inputs:
        bsdf.inputs["Subsurface Radius"].default_value = (1.0, 0.42, 0.28)
    if "Subsurface Scale" in bsdf.inputs:
        bsdf.inputs["Subsurface Scale"].default_value = 0.007
    mat["hearth_status"] = "stylized"
    return mat


def link(obj: bpy.types.Object) -> bpy.types.Object:
    bpy.context.scene.collection.objects.link(obj)
    return obj


def build_arm() -> tuple[bpy.types.Object, dict]:
    root = bpy.data.objects.new("elbows", None)
    root.empty_display_type = "PLAIN_AXES"
    root.empty_display_size = 0.08
    mark(root, "character")
    link(root)

    rings, uvs, poles, stats = arm_points()
    arm = mesh_from_rings("arm", rings, uvs, poles)
    arm.data.materials.append(skin_material())
    mark(arm, "body")
    arm.parent = root
    link(arm)
    zs = [v.co.z for v in arm.data.vertices]
    print(
        f"arm flex={stats['flex_deg']:.1f}deg length={stats['length']:.3f}m "
        f"elbow_at={stats['elbow_along']:.2f} "
        f"z={min(zs):.3f}..{max(zs):.3f} "
        f"verts={len(arm.data.vertices)} polys={len(arm.data.polygons)} "
        f"anterior={tuple(round(c, 3) for c in stats['anterior_at_elbow'])}"
    )
    return root, stats


def bounds_of(root: bpy.types.Object) -> tuple[Vector, Vector]:
    lows = Vector((1e9, 1e9, 1e9))
    highs = Vector((-1e9, -1e9, -1e9))
    for obj in root.children_recursive:
        if obj.type != "MESH":
            continue
        for corner in obj.bound_box:
            world = obj.matrix_world @ Vector(corner)
            lows.x = min(lows.x, world.x)
            lows.y = min(lows.y, world.y)
            lows.z = min(lows.z, world.z)
            highs.x = max(highs.x, world.x)
            highs.y = max(highs.y, world.y)
            highs.z = max(highs.z, world.z)
    return lows, highs


def look_at(obj: bpy.types.Object, target: Vector) -> None:
    direction = target - obj.location
    obj.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()


def frame_camera(cam: bpy.types.Object, root: bpy.types.Object, view_dir: Vector) -> Vector:
    bpy.context.view_layer.update()
    corners = []
    for obj in root.children_recursive:
        if obj.type != "MESH":
            continue
        for corner in obj.bound_box:
            corners.append(obj.matrix_world @ Vector(corner))
    center = sum(corners, Vector()) / len(corners)
    scene = bpy.context.scene
    lens = cam.data.lens
    sensor = cam.data.sensor_width
    aspect = scene.render.resolution_x / scene.render.resolution_y
    fov_h = 2.0 * math.atan((sensor * 0.5) / lens)
    fov_v = 2.0 * math.atan(math.tan(fov_h * 0.5) / aspect)
    view_dir = view_dir.normalized()
    chosen = None
    for dist in (0.45, 0.6, 0.75, 0.9, 1.05, 1.25, 1.45, 1.7, 2.0, 2.4):
        cam.location = center + view_dir * dist
        look_at(cam, center)
        bpy.context.view_layer.update()
        inv = cam.matrix_world.inverted()
        fits = True
        for point in corners:
            local = inv @ point
            if local.z > -0.05:
                fits = False
                break
            limit_x = abs(local.z) * math.tan(fov_h * 0.5) * 0.9
            limit_y = abs(local.z) * math.tan(fov_v * 0.5) * 0.9
            if abs(local.x) > limit_x or abs(local.y) > limit_y:
                fits = False
                break
        if fits:
            chosen = dist
            break
    if chosen is None:
        cam.location = center + view_dir * 2.4
        look_at(cam, center)
        chosen = 2.4
    print(f"camera dist={chosen:.2f} center={tuple(round(c, 3) for c in center)}")
    return center


def add_light(name: str, location: Vector, energy: float, size: float, color: tuple[float, float, float], target: Vector) -> None:
    light = bpy.data.lights.new(name, "AREA")
    light.energy = energy
    light.shape = "DISK"
    light.size = size
    light.color = color
    obj = bpy.data.objects.new(name, light)
    obj.location = location
    link(obj)
    look_at(obj, target)


def studio(root: bpy.types.Object, preview: bool) -> bpy.types.Object:
    scene = bpy.context.scene
    bpy.context.view_layer.update()
    lows, highs = bounds_of(root)
    print("bounds", tuple(round(v, 3) for v in lows), tuple(round(v, 3) for v in highs))

    cam_data = bpy.data.cameras.new("camera")
    cam_data.lens = 80
    cam_data.sensor_width = 36
    cam_data.sensor_fit = "HORIZONTAL"
    cam = bpy.data.objects.new("camera", cam_data)
    scene.render.resolution_x = 960 if preview or FAST else 1200
    scene.render.resolution_y = 1280 if preview or FAST else 1680
    scene.render.resolution_percentage = 100
    # Level with the hanging arm, from the side and a little in front.
    view = Vector((1.05, -0.78, 0.04)).normalized()
    link(cam)
    center = frame_camera(cam, root, view)
    scene.camera = cam

    world = scene.world or bpy.data.worlds.new("studio")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes["Background"]
    bg.inputs["Color"].default_value = (1.0, 1.0, 1.0, 1.0)
    bg.inputs["Strength"].default_value = 1.0
    add_light("key", center + Vector((-0.4, -0.75, 0.4)), 14, 1.2, (1.0, 0.97, 0.93), center)
    add_light("rim", center + Vector((0.12, 0.85, 0.02)), 32, 0.5, (1.0, 0.97, 0.94), center)

    scene.render.film_transparent = False
    scene.render.image_settings.color_mode = "RGB"
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.exposure = 0.0
    if preview:
        scene.render.engine = "BLENDER_WORKBENCH"
        shading = scene.display.shading
        shading.light = "STUDIO"
        shading.color_type = "MATERIAL"
        shading.show_cavity = True
    else:
        scene.render.engine = "CYCLES"
        scene.cycles.device = "CPU"
        scene.cycles.samples = 28 if FAST else 80
        scene.cycles.use_denoising = True
        scene.cycles.caustics_reflective = False
        scene.cycles.caustics_refractive = False
        try:
            scene.cycles.denoiser = "OPENIMAGEDENOISE"
        except TypeError:
            pass
    return cam


def export_glb(root: bpy.types.Object) -> None:
    for obj in list(bpy.data.objects):
        if obj.type in {"LIGHT", "CAMERA"}:
            bpy.data.objects.remove(obj, do_unlink=True)
    os.makedirs(os.path.dirname(GLB_PATH), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    root.select_set(True)
    for child in root.children_recursive:
        child.select_set(True)
    bpy.context.view_layer.objects.active = root
    bpy.ops.export_scene.gltf(
        filepath=GLB_PATH,
        export_format="GLB",
        use_selection=True,
        export_apply=True,
        export_extras=True,
        export_yup=True,
        export_materials="EXPORT",
    )


def assert_part(root: bpy.types.Object, stats: dict) -> None:
    names = [obj.name for obj in bpy.data.objects if obj.type == "MESH"]
    if any("cap" in name.lower() for name in names):
        raise RuntimeError(f"elbow cap mesh was created: {names}")
    if names != ["arm"]:
        raise RuntimeError(f"expected one full arm, found {names}")
    polys = sum(len(obj.data.polygons) for obj in root.children_recursive if obj.type == "MESH")
    if polys < 30000:
        raise RuntimeError(f"expected a high-poly sculpt, found {polys} polygons")
    if stats["length"] < 0.42:
        raise RuntimeError(f"arm is {stats['length']:.3f}m, shorter than shoulder to wrist")
    if not (6.0 <= stats["flex_deg"] <= 24.0):
        raise RuntimeError(f"arm flexion {stats['flex_deg']:.1f} is not a hanging arm")
    if not (0.40 <= stats["elbow_along"] <= 0.60):
        raise RuntimeError(f"elbow is at {stats['elbow_along']:.2f} of the arm, not the middle")
    print(f"polys={polys} meshes={names}")


def main() -> None:
    fresh()
    root, stats = build_arm()
    assert_part(root, stats)
    cam = studio(root, PREVIEW)
    png = "/tmp/elbows-preview.png" if PREVIEW else "/tmp/elbows-beauty.png" if FAST else PNG_PATH
    os.makedirs(os.path.dirname(png), exist_ok=True)
    scene = bpy.context.scene
    scene.render.filepath = png
    bpy.ops.render.render(write_still=True)
    print("wrote", png)
    if PREVIEW:
        target = Vector((0.0, -0.01, 0.0))
        cam.data.type = "ORTHO"
        cam.data.ortho_scale = 0.62
        cam.location = target + Vector((1.4, 0.0, 0.0))
        look_at(cam, target)
        scene.render.filepath = "/tmp/elbows-side.png"
        bpy.ops.render.render(write_still=True)
        print("wrote /tmp/elbows-side.png")
    if not PREVIEW and not FAST:
        export_glb(root)
        print("wrote", GLB_PATH)
    print("HEARTH_ELBOWS_OK")


if __name__ == "__main__":
    main()
