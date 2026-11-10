"""Sculpt Hearth's elbows into one continuous limb.

Original mesh. The elbow is the bend of the limb: olecranon, epicondyles,
and the inner crease are displacements of a single surface from the upper
arm through the forearm. It is not a separate cap, pad, or joint cover.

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

RADIAL = 112
ALONG = 200
CAP_STEPS = 9
CAP_AXIAL = 0.024
FLEX = math.radians(52)
CARRY = math.radians(11)
BEND_RADIUS = 0.058
UPPER_STRAIGHT = 0.078
FORE_STRAIGHT = 0.082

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
    """Straight-down arm, flexed toward the front (-Y), then carried laterally."""
    x = 0.0
    y = -math.sin(flex)
    z = -math.cos(flex)
    ca = math.cos(carry)
    sa = math.sin(carry)
    return Vector((x * ca - y * sa, x * sa + y * ca, z)).normalized()


def build_centerline(lat_sign: float) -> tuple[list[Vector], int]:
    """Upper arm, a filleted elbow bend, then forearm. One continuous path."""
    upper = Vector((0.0, 0.0, -1.0))
    fore = forearm_direction(FLEX, CARRY * lat_sign)
    axis = upper.cross(fore)
    if axis.length < 1e-8:
        axis = Vector((1.0, 0.0, 0.0))
    axis.normalize()
    angle = upper.angle(fore)
    inward = axis.cross(upper).normalized()
    arc_start = Vector((0.0, 0.0, 0.03))
    arc_center = arc_start + inward * BEND_RADIUS
    outward0 = -inward

    n_upper = ALONG // 5
    n_arc = ALONG // 2
    n_fore = ALONG - n_upper - n_arc
    points: list[Vector] = []
    proximal = arc_start + Vector((0.0, 0.0, UPPER_STRAIGHT))
    for i in range(n_upper):
        points.append(proximal.lerp(arc_start, i / n_upper))
    for i in range(n_arc):
        a = angle * (i / (n_arc - 1))
        radial = rotate_around(outward0, axis, a)
        points.append(arc_center + radial * BEND_RADIUS)
    arc_end = points[-1]
    for i in range(1, n_fore + 1):
        points.append(arc_end + fore * (FORE_STRAIGHT * i / n_fore))

    elbow_i = n_upper + n_arc // 2
    shift = points[elbow_i].copy()
    return [point - shift for point in points], elbow_i


def transport_frames(points: list[Vector]) -> list[tuple[Vector, Vector, Vector]]:
    """Tangent, anatomical anterior, and binormal. Anterior stays inside the bend."""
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


def section_radius(u: float, theta: float) -> float:
    """Soft life-sim section. u is 0 at the elbow, negative up the arm."""
    base = lerp_keys(
        [
            (-0.60, 0.050),
            (-0.30, 0.047),
            (-0.12, 0.044),
            (0.00, 0.046),
            (0.14, 0.042),
            (0.34, 0.039),
            (0.62, 0.036),
        ],
        u,
    )
    ap = lerp_keys([(-0.50, 1.0), (-0.12, 1.02), (0.0, 1.05), (0.22, 0.97), (0.55, 0.95)], u)
    ml = lerp_keys([(-0.50, 1.02), (-0.12, 1.05), (0.0, 1.13), (0.16, 1.07), (0.55, 1.04)], u)
    c = math.cos(theta)
    s = math.sin(theta)
    a = base * ap
    b = base * ml
    radius = (a * b) / math.sqrt((b * c) ** 2 + (a * s) ** 2)

    # Rounded olecranon. Localized enough to read in profile, soft enough for a life-sim arm.
    radius += 0.006 * gauss(u, 0.012, 0.08) * ang_gauss(theta, math.pi, 0.95)
    radius += 0.018 * gauss(u, 0.02, 0.032) * ang_gauss(theta, math.pi, 0.46)
    # Epicondyles widen the joint. Medial is a little fuller, as on a soft arm.
    radius += 0.0062 * gauss(u, 0.0, 0.034) * ang_gauss(theta, math.pi * 0.5, 0.34)
    radius += 0.0072 * gauss(u, 0.002, 0.036) * ang_gauss(theta, -math.pi * 0.5, 0.34)
    # One crease in the crook only. It fades before the sides so it is not a ring.
    radius -= 0.0046 * gauss(u, -0.006, 0.03) * ang_gauss(theta, 0.0, 0.44)
    radius += 0.0022 * gauss(u, -0.04, 0.016) * ang_gauss(theta, 0.02, 0.36)
    # Gentle, low muscle. Life-sim arms are smooth, not an anatomy cast.
    radius += 0.0042 * gauss(u, -0.30, 0.12) * ang_gauss(theta, 0.15, 0.72)
    radius += 0.0036 * gauss(u, -0.32, 0.13) * ang_gauss(theta, math.pi, 0.82)
    radius += 0.0048 * gauss(u, 0.22, 0.13) * ang_gauss(theta, -0.72, 0.55)
    radius += 0.0032 * gauss(u, 0.20, 0.12) * ang_gauss(theta, 1.15, 0.50)
    # A quiet ulna line leaving the olecranon along the back of the forearm.
    if u > 0.04:
        fade = clamp((u - 0.04) / 0.12, 0.0, 1.0) * (1.0 - clamp((u - 0.42) / 0.2, 0.0, 1.0))
        radius += 0.0026 * fade * ang_gauss(theta, math.pi * 0.96, 0.26)
    radius += 0.0005 * math.sin(theta * 2.0 + u * 5.0) * math.sin((u + 0.4) * math.pi)
    return max(0.018, radius)


def ring_point(
    center: Vector,
    anterior: Vector,
    lateral: Vector,
    radius: float,
    theta: float,
) -> Vector:
    return center + anterior * (math.cos(theta) * radius) + lateral * (math.sin(theta) * radius)


def limb_points(lat_sign: float) -> tuple[list[list[Vector]], list[list[tuple[float, float]]], Vector, dict]:
    """Rings from the proximal dome through the elbow to the distal dome."""
    points, elbow_i = build_centerline(lat_sign)
    frames = transport_frames(points)
    count = len(points)
    elbow_s = elbow_i / (count - 1)
    arc_len = [0.0]
    for i in range(1, count):
        arc_len.append(arc_len[-1] + (points[i] - points[i - 1]).length)
    total = arc_len[-1] or 1.0
    elbow_u_samples = []

    rings: list[list[Vector]] = []
    uvs: list[list[tuple[float, float]]] = []

    def theta_of(j: int) -> float:
        # Seam sits on the medial side, away from the crease and the point.
        return -math.pi * 0.5 + (2.0 * math.pi * j / RADIAL)

    def frame_at(i: int, u: float) -> tuple[Vector, Vector, Vector]:
        tangent, anterior, binormal = frames[i]
        lateral = -lat_sign * binormal
        twist = 0.0
        if u > 0.0:
            t = clamp(u / 0.36, 0.0, 1.0)
            t = t * t * (3.0 - 2.0 * t)
            twist = lat_sign * math.radians(12.0) * t
        if twist:
            anterior = rotate_around(anterior, tangent, twist)
            lateral = rotate_around(lateral, tangent, twist)
        return tangent, anterior, lateral

    def add_coords(coords: list[Vector], v: float) -> None:
        rings.append(coords)
        uvs.append([(j / RADIAL, v) for j in range(RADIAL)])

    def add_section(center: Vector, anterior: Vector, lateral: Vector, u: float, v: float) -> None:
        coords = []
        for j in range(RADIAL):
            theta = theta_of(j)
            coords.append(ring_point(center, anterior, lateral, section_radius(u, theta), theta))
        add_coords(coords, v)

    def dome_ring(end, outward, anterior, lateral, u: float, phi: float) -> list[Vector]:
        """A short rounded bevel on the cut end. Not a ball, and not the elbow."""
        coords = []
        for j in range(RADIAL):
            theta = theta_of(j)
            radius = section_radius(u, theta)
            coords.append(
                end
                + outward * (CAP_AXIAL * math.cos(phi))
                + anterior * (radius * math.sin(phi) * math.cos(theta))
                + lateral * (radius * math.sin(phi) * math.sin(theta))
            )
        return coords

    # Proximal dome, then the limb, then the distal dome. The dome is only the
    # rounded cut end of the limb, not an elbow cap.
    t0, a0, l0 = frame_at(0, -0.5)
    outward0 = -t0
    u_prox = (arc_len[0] - arc_len[elbow_i]) / total
    for k in range(1, CAP_STEPS):
        phi = math.pi * 0.5 * (k / CAP_STEPS)
        add_coords(dome_ring(points[0], outward0, a0, l0, u_prox, phi), 0.03 * k / CAP_STEPS)

    for i in range(count):
        u = (arc_len[i] - arc_len[elbow_i]) / total
        elbow_u_samples.append(u)
        _tangent, anterior, lateral = frame_at(i, u)
        add_section(points[i], anterior, lateral, u, 0.08 + 0.84 * (arc_len[i] / total))

    u_dist = elbow_u_samples[-1]
    t1, a1, l1 = frame_at(count - 1, u_dist)
    for k in range(1, CAP_STEPS):
        phi = math.pi * 0.5 * (1.0 - k / CAP_STEPS)
        add_coords(dome_ring(points[-1], t1, a1, l1, u_dist, phi), 0.94 + 0.05 * k / CAP_STEPS)

    stats = {
        "elbow_index": elbow_i,
        "flex_deg": math.degrees(frames[0][0].angle(frames[-1][0])),
        "length": total,
        "elbow_u": 0.0,
        "anterior_at_elbow": frames[elbow_i][1].copy(),
        "tangent_at_elbow": frames[elbow_i][0].copy(),
        "u_prox": u_prox,
        "u_dist": u_dist,
    }
    pole_prox = points[0] + outward0 * CAP_AXIAL
    pole_dist = points[-1] + t1 * CAP_AXIAL
    return rings, uvs, (pole_prox, pole_dist), stats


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
            loops = list(face.loops)
            for loop, vert in zip(loops, (a[j], a[j2], b[j2], b[j])):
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

    loose = [v for v in bm.verts if not v.link_faces]
    if loose:
        bmesh.ops.delete(bm, geom=loose, context="VERTS")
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
    obj = bpy.data.objects.new(name, mesh)
    return obj


def mark(obj: bpy.types.Object, kind: str) -> None:
    obj["hearth_status"] = "stylized"
    obj["hearth_kind"] = kind
    obj["hearth_part"] = "elbows"
    obj["hearth_construction"] = "continuous-limb"
    obj["hearth_note"] = (
        "Original Hearth elbow sculpted into one continuous limb. "
        "Not a separate cap, and not an imported asset."
    )


def skin_material() -> bpy.types.Material:
    mat = bpy.data.materials.new("Skin")
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    # Warm medium skin, close to the bare arms in the life-sim reference.
    # #e0a882, the Hearth skin tone. Soft, not waxy.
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


def build_limbs() -> tuple[bpy.types.Object, dict]:
    root = bpy.data.objects.new("elbows", None)
    root.empty_display_type = "PLAIN_AXES"
    root.empty_display_size = 0.06
    mark(root, "character")
    link(root)

    mat = skin_material()
    reports = {}
    for side, lat_sign, x in (("l", -1.0, -0.17), ("r", 1.0, 0.17)):
        rings, uvs, poles, stats = limb_points(lat_sign)
        name = f"limb_{side}"
        obj = mesh_from_rings(name, rings, uvs, poles)
        obj.location = (x, 0.0, 0.0)
        obj.data.materials.append(mat)
        mark(obj, "body")
        obj.parent = root
        link(obj)
        reports[side] = stats
        local = [Vector(v.co) for v in obj.data.vertices]
        near = [p for p in local if abs(p.z) < 0.03]
        front = min(near, key=lambda p: p.y)
        back = max(near, key=lambda p: p.y)
        print(
            f"  profile y front={front.y:.3f} back={back.y:.3f} span={back.y - front.y:.3f} "
            f"r_post={section_radius(0.018, math.pi):.3f} r_ant={section_radius(-0.006, 0.0):.3f}"
        )
        print(
            f"{name} flex={stats['flex_deg']:.1f}deg length={stats['length']:.3f}m "
            f"verts={len(obj.data.vertices)} polys={len(obj.data.polygons)} "
            f"anterior={tuple(round(c, 3) for c in stats['anterior_at_elbow'])}"
        )
    return root, reports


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
    """Place the camera so both limbs sit fully in frame, with a margin."""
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
    for dist in (0.35, 0.45, 0.55, 0.7, 0.85, 1.05, 1.25, 1.5, 1.8, 2.2):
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
            limit_x = abs(local.z) * math.tan(fov_h * 0.5) * 0.93
            limit_y = abs(local.z) * math.tan(fov_v * 0.5) * 0.93
            if abs(local.x) > limit_x or abs(local.y) > limit_y:
                fits = False
                break
        if fits:
            chosen = dist
            break
    if chosen is None:
        cam.location = center + view_dir * 2.2
        look_at(cam, center)
        chosen = 2.2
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
    cam_data.lens = 75
    cam_data.sensor_width = 36
    cam = bpy.data.objects.new("camera", cam_data)
    scene.render.resolution_x = 1280 if preview or FAST else 1600
    scene.render.resolution_y = 960 if preview or FAST else 1200
    scene.render.resolution_percentage = 100
    # Side-front, so the olecranon sits on the silhouette and the crook still shows.
    view = Vector((1.2, -0.82, 0.3)).normalized()
    link(cam)
    center = frame_camera(cam, root, view)
    scene.camera = cam

    world = bpy.data.worlds.new("studio") if scene.world is None else scene.world
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes["Background"]
    bg.inputs["Color"].default_value = (1.0, 1.0, 1.0, 1.0)
    bg.inputs["Strength"].default_value = 1.0

    # The white world is the fill, as in the reference photo. A soft key and a
    # small rim keep the crease and the olecranon from going flat.
    add_light("key", center + Vector((-0.55, -0.9, 0.75)), 16, 1.5, (1.0, 0.97, 0.93), center)
    add_light("rim", center + Vector((-0.05, 0.95, 0.18)), 42, 0.6, (1.0, 0.97, 0.94), center)

    scene.render.film_transparent = False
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
        scene.cycles.samples = 32 if FAST else 96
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


def assert_part(root: bpy.types.Object, reports: dict) -> None:
    names = [obj.name for obj in bpy.data.objects if obj.type == "MESH"]
    if any("cap" in name.lower() for name in names):
        raise RuntimeError(f"elbow cap mesh was created: {names}")
    if set(names) != {"limb_l", "limb_r"}:
        raise RuntimeError(f"expected two continuous limbs, found {names}")
    polys = sum(len(obj.data.polygons) for obj in root.children_recursive if obj.type == "MESH")
    if polys < 30000:
        raise RuntimeError(f"expected a high-poly sculpt, found {polys} polygons")
    for side, stats in reports.items():
        if stats["length"] < 0.16:
            raise RuntimeError(f"limb_{side} is {stats['length']:.3f}m, too short to be a limb")
        if not (25.0 <= stats["flex_deg"] <= 70.0):
            raise RuntimeError(f"limb_{side} flexion {stats['flex_deg']:.1f} is outside a relaxed bend")
        anterior = stats["anterior_at_elbow"]
        if anterior.y > -0.2 and anterior.z < 0.2:
            raise RuntimeError(f"elbow anterior drifted off the inside of the bend: {anterior}")
    print(f"polys={polys} meshes={names}")


def main() -> None:
    fresh()
    root, reports = build_limbs()
    assert_part(root, reports)
    cam = studio(root, PREVIEW)
    png = "/tmp/elbows-preview.png" if PREVIEW else "/tmp/elbows-beauty.png" if FAST else PNG_PATH
    os.makedirs(os.path.dirname(png), exist_ok=True)
    scene = bpy.context.scene
    scene.render.filepath = png
    bpy.ops.render.render(write_still=True)
    print("wrote", png)
    if PREVIEW:
        right = bpy.data.objects["limb_r"]
        left = bpy.data.objects["limb_l"]
        left.hide_render = True
        target = Vector((right.location.x, -0.02, 0.0))
        cam.data.type = "ORTHO"
        cam.data.ortho_scale = 0.34
        cam.location = target + Vector((1.2, 0.0, 0.0))
        look_at(cam, target)
        scene.render.filepath = "/tmp/elbows-side.png"
        bpy.ops.render.render(write_still=True)
        print("wrote /tmp/elbows-side.png")
        left.hide_render = False
    if not PREVIEW and not FAST:
        export_glb(root)
        print("wrote", GLB_PATH)
    print("HEARTH_ELBOWS_OK")


if __name__ == "__main__":
    main()
