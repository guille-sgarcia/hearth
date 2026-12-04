"""Sculpt Hearth's wrists as the joint between a forearm and a hanging hand.

Original mesh, built in this file. Nothing is imported.

Each side is one piece: distal forearm, a softer narrower wrist, and the
hand that hangs from it. The palm, thumb, and four fingers are attached.
The pose is the relaxed hang from the life-sim reference. Palms face -Y.

Blender orientation, Z-up. The object origin is the wrist.
  +Z  forearm
  -Z  fingertips
  -Y  palm
  +X  thumb side on the right wrist (mirrored on the left)
glTF export is Y-up, so the bone axis becomes +Y.

  blender --background --python art/blender/parts/sculpt_wrists.py
"""

from __future__ import annotations

import math
import os
import sys
import traceback

import bpy
import bmesh
import mathutils

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
GLB_PATH = os.path.join(ROOT, "public", "models", "parts", "wrists.glb")
PNG_PATH = os.environ.get(
    "WRIST_PNG",
    "/cursor/stores/bc-0809c7d1-2fce-4d79-8b0b-aa14e1490bae/media/parts/wrists.png",
)

SKIN = "#e0a882"
VOXEL = float(os.environ.get("WRIST_VOXEL", "0.00085"))

# z, half-width, half-depth. The wrist is the narrow waist between the
# forearm and the wider palm. Fingers are separate volumes welded on below.
ARM_KEYS = (
    (0.175, 0.0360, 0.0315),
    (0.130, 0.0345, 0.0300),
    (0.085, 0.0325, 0.0280),
    (0.048, 0.0295, 0.0250),
    (0.022, 0.0260, 0.0220),
    (0.006, 0.0242, 0.0204),
    (-0.010, 0.0285, 0.0188),
    (-0.028, 0.0365, 0.0178),
    (-0.044, 0.0410, 0.0172),
    (-0.056, 0.0375, 0.0160),
    (-0.068, 0.0310, 0.0142),
)

Vector = mathutils.Vector


def hex_color(value: str) -> tuple[float, float, float, float]:
    """sRGB hex as a linear Blender color, so the render matches the swatch."""
    value = value.lstrip("#")
    channels = []
    for i in (0, 2, 4):
        encoded = int(value[i : i + 2], 16) / 255
        if encoded <= 0.04045:
            channels.append(encoded / 12.92)
        else:
            channels.append(((encoded + 0.055) / 1.055) ** 2.4)
    return tuple(channels) + (1.0,)


def fresh() -> None:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0


def link(obj: bpy.types.Object) -> bpy.types.Object:
    bpy.context.scene.collection.objects.link(obj)
    return obj


def ang_dist(a: float, b: float) -> float:
    return (a - b + math.pi) % math.tau - math.pi


def sample_arm(z: float) -> tuple[float, float]:
    if z >= ARM_KEYS[0][0]:
        return ARM_KEYS[0][1], ARM_KEYS[0][2]
    if z <= ARM_KEYS[-1][0]:
        return ARM_KEYS[-1][1], ARM_KEYS[-1][2]
    for i in range(len(ARM_KEYS) - 1):
        z0, z1 = ARM_KEYS[i][0], ARM_KEYS[i + 1][0]
        if z1 <= z <= z0:
            t = (z0 - z) / (z0 - z1)
            rx = ARM_KEYS[i][1] + (ARM_KEYS[i + 1][1] - ARM_KEYS[i][1]) * t
            ry = ARM_KEYS[i][2] + (ARM_KEYS[i + 1][2] - ARM_KEYS[i][2]) * t
            return rx, ry
    return ARM_KEYS[-1][1], ARM_KEYS[-1][2]


def arm_xy(z: float, theta: float) -> tuple[float, float]:
    rx, ry = sample_arm(z)
    c = math.cos(theta)
    s = math.sin(theta)
    radius = (rx * ry) / math.sqrt((ry * c) ** 2 + (rx * s) ** 2)
    # Thumb-side palm swell, and a smaller pad on the little-finger side.
    radius += 0.0072 * math.exp(-0.5 * ((z + 0.030) / 0.020) ** 2) * math.exp(-0.5 * (ang_dist(theta, -0.85) / 0.62) ** 2)
    radius += 0.0038 * math.exp(-0.5 * ((z + 0.036) / 0.018) ** 2) * math.exp(-0.5 * (ang_dist(theta, -2.25) / 0.58) ** 2)
    # One soft crease where the palm meets the wrist.
    if s < -0.15:
        palm = ((-s - 0.15) / 0.85) ** 1.1
        radius -= 0.0024 * math.exp(-((z - 0.001) / 0.0065) ** 2) * palm
    radius += 0.0018 * math.exp(-0.5 * ((z - 0.010) / 0.009) ** 2) * math.exp(-0.5 * (ang_dist(theta, 0.22) / 0.38) ** 2)
    return radius * c, radius * s


def skin_material() -> bpy.types.Material:
    mat = bpy.data.materials.new("Skin")
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = hex_color(SKIN)
    bsdf.inputs["Roughness"].default_value = 0.52
    bsdf.inputs["Specular IOR Level"].default_value = 0.24
    bsdf.inputs["Subsurface Weight"].default_value = 0.06
    bsdf.inputs["Subsurface Scale"].default_value = 0.004
    bsdf.inputs["Subsurface Radius"].default_value = (1.0, 0.42, 0.28)
    mat["hearth_status"] = "stylized"
    return mat


def new_face(bm, uv_layer, corners) -> None:
    us = [c[1] for c in corners]
    if max(us) - min(us) > 0.5:
        fixed = []
        for vert, u, v in corners:
            if u < 0.5:
                u += 1.0
            fixed.append((vert, u, v))
        corners = fixed
    face = bm.faces.new(tuple(c[0] for c in corners))
    for loop, corner in zip(face.loops, corners):
        loop[uv_layer].uv = (corner[1], corner[2])


def bridge(bm, uv_layer, upper, lower) -> None:
    n = len(upper)
    for j in range(n):
        j2 = (j + 1) % n
        new_face(bm, uv_layer, (upper[j], lower[j], lower[j2], upper[j2]))


def force_outward(mesh: bpy.types.Mesh) -> None:
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bm.normal_update()
    center = sum((vert.co for vert in bm.verts), Vector()) / len(bm.verts)
    score = sum(vert.normal.dot(vert.co - center) for vert in bm.verts)
    if score < 0.0:
        for face in bm.faces:
            face.normal_flip()
        bm.to_mesh(mesh)
    bm.free()
    for poly in mesh.polygons:
        poly.use_smooth = True


def mesh_from_bm(bm: bmesh.types.BMesh, name: str) -> bpy.types.Mesh:
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    force_outward(mesh)
    return mesh


def ring_center(ring) -> Vector:
    return sum((corner[0].co for corner in ring), Vector()) / len(ring)


def add_dome(bm, uv_layer, ring, direction: Vector, height_scale: float, steps: int, pole_v: float, at_start: bool):
    """Round cap. height_scale is a fraction of the ring radius, so a forearm does not grow a spike."""
    center = ring_center(ring)
    offsets = [corner[0].co - center for corner in ring]
    mean_r = sum(offset.length for offset in offsets) / len(offsets)
    height = max(mean_r * height_scale, 0.0015)
    built = [ring]
    for step in range(1, steps):
        ang = (step / steps) * math.pi * 0.5
        lifted = center + direction * (height * math.sin(ang))
        scale = math.cos(ang)
        nxt = []
        for corner, offset in zip(ring, offsets):
            vert = bm.verts.new(lifted + offset * scale)
            nxt.append((vert, corner[1], pole_v))
        if at_start:
            bridge(bm, uv_layer, nxt, built[-1])
        else:
            bridge(bm, uv_layer, built[-1], nxt)
        built.append(nxt)
    pole = (bm.verts.new(center + direction * height), 0.5, pole_v)
    last = built[-1]
    n = len(last)
    for j in range(n):
        j2 = (j + 1) % n
        if at_start:
            new_face(bm, uv_layer, (pole, last[j2], last[j]))
        else:
            new_face(bm, uv_layer, (pole, last[j], last[j2]))


def add_closed_loft(bm, uv_layer, rings, v_of, start_dome: float, end_dome: float) -> None:
    """rings run from the start of the volume toward the end."""
    start = ring_center(rings[0])
    end = ring_center(rings[-1])
    start_dir = start - ring_center(rings[1])
    end_dir = end - ring_center(rings[-2])
    if start_dir.length < 1e-6:
        start_dir = Vector((0.0, 0.0, 1.0))
    if end_dir.length < 1e-6:
        end_dir = Vector((0.0, 0.0, -1.0))
    start_dir.normalize()
    end_dir.normalize()
    for i in range(len(rings) - 1):
        bridge(bm, uv_layer, rings[i], rings[i + 1])
    add_dome(bm, uv_layer, rings[0], start_dir, start_dome, 4, v_of(0.0), True)
    add_dome(bm, uv_layer, rings[-1], end_dir, end_dome, 4, v_of(1.0), False)


def build_arm_shell(side: str) -> bpy.types.Mesh:
    """Forearm, wrist, and palm as one closed volume. Fingers weld onto the palm."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")
    sign = 1.0 if side == "r" else -1.0
    count = 48
    around = 40
    z0 = ARM_KEYS[0][0]
    z1 = ARM_KEYS[-1][0]
    rings = []
    for i in range(count):
        t = i / (count - 1)
        z = z0 + (z1 - z0) * t
        ring = []
        for j in range(around):
            theta = j / around * math.tau
            x, y = arm_xy(z, theta)
            vert = bm.verts.new((sign * x, y, z))
            ring.append((vert, j / around, t))
        rings.append(ring)
    add_closed_loft(bm, uv_layer, rings, lambda v: v, 0.16, 0.28)
    return mesh_from_bm(bm, f"arm_{side}")


def resample_curve(points: list[Vector], radii: list[float], count: int) -> tuple[list[Vector], list[float]]:
    lengths = [(points[i + 1] - points[i]).length for i in range(len(points) - 1)]
    total = sum(lengths) or 1.0
    out_p: list[Vector] = []
    out_r: list[float] = []
    for i in range(count):
        dist = total * (i / (count - 1))
        walked = 0.0
        for seg, length in enumerate(lengths):
            if walked + length >= dist or seg == len(lengths) - 1:
                t = 0.0 if length < 1e-8 else min(1.0, max(0.0, (dist - walked) / length))
                out_p.append(points[seg].lerp(points[seg + 1], t))
                out_r.append(radii[seg] + (radii[seg + 1] - radii[seg]) * t)
                break
            walked += length
    return out_p, out_r


def curve_frames(points: list[Vector]) -> list[tuple[Vector, Vector, Vector]]:
    tangents = []
    for i in range(len(points)):
        if i == 0:
            tangent = points[1] - points[0]
        elif i == len(points) - 1:
            tangent = points[-1] - points[-2]
        else:
            tangent = points[i + 1] - points[i - 1]
        tangents.append(tangent.normalized())
    helper = Vector((0.0, 1.0, 0.0))
    if abs(tangents[0].dot(helper)) > 0.85:
        helper = Vector((1.0, 0.0, 0.0))
    normal = tangents[0].cross(helper).normalized()
    binormal = tangents[0].cross(normal).normalized()
    normal = binormal.cross(tangents[0]).normalized()
    frames = [(tangents[0], normal, binormal)]
    for i in range(1, len(points)):
        tangent = tangents[i]
        axis = frames[-1][0].cross(tangent)
        if axis.length < 1e-8:
            normal = frames[-1][1]
            binormal = frames[-1][2]
        else:
            axis.normalize()
            angle = frames[-1][0].angle(tangent)
            rotation = mathutils.Matrix.Rotation(angle, 3, axis)
            normal = (rotation @ frames[-1][1]).normalized()
            binormal = tangent.cross(normal).normalized()
            normal = binormal.cross(tangent).normalized()
        frames.append((tangent, normal, binormal))
    return frames


def build_digit(side: str, points: list[Vector], radii: list[float], name: str) -> bpy.types.Mesh:
    """Closed tube. The first point sits inside the palm so the weld has meat."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")
    sign = 1.0 if side == "r" else -1.0
    mirrored = [Vector((sign * p.x, p.y, p.z)) for p in points]
    count = 18
    around = 16
    samples, sample_r = resample_curve(mirrored, radii, count)
    frames = curve_frames(samples)
    rings = []
    for i, (center, radius, frame) in enumerate(zip(samples, sample_r, frames)):
        _tangent, normal, binormal = frame
        ring = []
        nail = i / (count - 1)
        for j in range(around):
            theta = j / around * math.tau
            offset = normal * math.cos(theta) + binormal * math.sin(theta)
            # Flatten the dorsal side of the fingertip into a soft nail.
            if nail > 0.84 and offset.y > 0.0:
                offset.y *= 1.0 - 0.18 * (nail - 0.84) / 0.16
            vert = bm.verts.new(center + offset * radius)
            ring.append((vert, j / around, nail))
        rings.append(ring)
    add_closed_loft(bm, uv_layer, rings, lambda v: v, 0.4, 0.92)
    return mesh_from_bm(bm, name)


def finger_plan() -> list[tuple[str, list[Vector], list[float]]]:
    """Relaxed hang. Fingers point down and curl a little toward the palm."""
    specs = (
        ("index", 0.026, 0.030, 0.074, 0.0078, 0.11),
        ("middle", 0.008, 0.008, 0.082, 0.0084, 0.15),
        ("ring", -0.011, -0.014, 0.076, 0.0076, 0.19),
        ("pinky", -0.029, -0.034, 0.060, 0.0065, 0.26),
    )
    digits = []
    for name, x0, x1, length, radius, curl in specs:
        bend = 0.06
        x, y, z = x0, -0.004, -0.040
        pts = [Vector((x, y, z))]
        rads = [radius * 1.05]
        for frac, rad_scale in ((0.40, 0.92), (0.34, 0.78), (0.26, 0.62)):
            seg = length * frac
            x += (x1 - x0) * frac
            y -= seg * math.sin(bend)
            z -= seg * math.cos(bend)
            bend += curl
            pts.append(Vector((x, y, z)))
            rads.append(radius * rad_scale)
        digits.append((name, pts, rads))
    digits.append(
        (
            "thumb",
            [
                Vector((0.022, -0.006, -0.016)),
                Vector((0.034, -0.010, -0.042)),
                Vector((0.038, -0.014, -0.068)),
                Vector((0.034, -0.018, -0.090)),
            ],
            [0.0104, 0.0094, 0.0083, 0.0072],
        )
    )
    return digits


def combine_meshes(meshes: list[bpy.types.Mesh], name: str) -> bpy.types.Mesh:
    bm = bmesh.new()
    for mesh in meshes:
        bm.from_mesh(mesh)
    combined = bpy.data.meshes.new(name)
    bm.to_mesh(combined)
    bm.free()
    for poly in combined.polygons:
        poly.use_smooth = True
    return combined


def weld(obj: bpy.types.Object) -> None:
    """Fuse the forearm, palm, and digits into one smooth hanging surface."""
    remesh = obj.modifiers.new("Weld", "REMESH")
    remesh.mode = "VOXEL"
    remesh.voxel_size = VOXEL
    remesh.adaptivity = 0.0
    remesh.use_smooth_shade = True
    smooth = obj.modifiers.new("Soften", "SMOOTH")
    smooth.factor = 0.45
    smooth.iterations = 12
    depsgraph = bpy.context.evaluated_depsgraph_get()
    baked = bpy.data.meshes.new_from_object(obj.evaluated_get(depsgraph), depsgraph=depsgraph)
    old = obj.data
    obj.modifiers.clear()
    baked.name = obj.name
    obj.data = baked
    bpy.data.meshes.remove(old)
    for poly in baked.polygons:
        poly.use_smooth = True


def build_wrist(side: str, mat: bpy.types.Material) -> bpy.types.Object:
    shells = [build_arm_shell(side)]
    for name, points, radii in finger_plan():
        shells.append(build_digit(side, points, radii, f"{name}_{side}"))
    mesh = combine_meshes(shells, f"wrist_{side}")
    for shell in shells:
        bpy.data.meshes.remove(shell)
    obj = bpy.data.objects.new(f"wrist_{side}", mesh)
    obj.data.materials.append(mat)
    obj.location = (0.115 if side == "r" else -0.115, 0.0, 0.0)
    obj["hearth_status"] = "stylized"
    obj["hearth_kind"] = "body"
    obj["hearth_part"] = "wrist"
    obj["hearth_side"] = side
    obj["hearth_note"] = "Original Hearth wrist. Distal forearm, wrist, and hanging hand are one mesh."
    return obj


def triangle_count(mesh: bpy.types.Mesh) -> int:
    mesh.calc_loop_triangles()
    return len(mesh.loop_triangles)


def check_wrist(obj: bpy.types.Object) -> None:
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    issues = sum(1 for edge in bm.edges if not edge.is_manifold)
    bm.free()
    tris = triangle_count(mesh)
    xs = [vert.co.x for vert in mesh.vertices]
    zs = [vert.co.z for vert in mesh.vertices]
    print(
        f"{obj.name} tris={tris} manifold_issues={issues} "
        f"x={min(xs):.3f}..{max(xs):.3f} z={min(zs):.3f}..{max(zs):.3f}"
    )
    if issues:
        raise SystemExit(f"{obj.name} is not a closed manifold")
    if tris < 40000:
        raise SystemExit(f"{obj.name} is not high poly ({tris} tris)")
    if min(zs) > -0.10 or max(zs) < 0.14:
        raise SystemExit(f"{obj.name} is missing the hanging forearm or the hand")
    if max(abs(x) for x in xs) < 0.045:
        raise SystemExit(f"{obj.name} hand is not wide enough to read")


def export_glb(path: str) -> None:
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.export_scene.gltf(
        filepath=path,
        export_format="GLB",
        export_apply=True,
        export_extras=True,
        export_yup=True,
        export_materials="EXPORT",
        use_selection=False,
    )


def aim(obj: bpy.types.Object, target: tuple[float, float, float]) -> None:
    direction = Vector(target) - obj.location
    obj.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()


def world_bounds(objects: list[bpy.types.Object]) -> tuple[Vector, Vector]:
    low = Vector((1e9, 1e9, 1e9))
    high = Vector((-1e9, -1e9, -1e9))
    for obj in objects:
        matrix = obj.matrix_world
        for corner in obj.bound_box:
            point = matrix @ Vector(corner)
            low.x, low.y, low.z = min(low.x, point.x), min(low.y, point.y), min(low.z, point.z)
            high.x, high.y, high.z = max(high.x, point.x), max(high.y, point.y), max(high.z, point.z)
    return low, high


def pose_and_render(wrists: list[bpy.types.Object]) -> None:
    """Both limbs hang straight down. A small turn shows the thumb and the palm."""
    wrists[0].rotation_euler = (0.0, 0.0, math.radians(-22))
    wrists[1].rotation_euler = (0.0, 0.0, math.radians(22))
    bpy.context.view_layer.update()
    low, high = world_bounds(wrists)
    center = (low + high) * 0.5
    size = high - low
    print(f"FRAME size=({size.x:.3f}, {size.y:.3f}, {size.z:.3f})")

    scene = bpy.context.scene
    engine = os.environ.get("WRIST_ENGINE", "CYCLES")
    scene.render.engine = engine
    if engine == "CYCLES":
        scene.cycles.device = "CPU"
        scene.cycles.samples = int(os.environ.get("WRIST_SAMPLES", "48"))
        scene.cycles.use_adaptive_sampling = True
        scene.cycles.adaptive_threshold = 0.03
        scene.cycles.use_denoising = False
    else:
        shading = scene.display.shading
        shading.light = "STUDIO"
        shading.color_type = "MATERIAL"
        shading.show_shadows = False
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    scene.view_settings.exposure = 0.0
    scene.render.resolution_x = int(os.environ.get("WRIST_W", "1500"))
    scene.render.resolution_y = int(os.environ.get("WRIST_H", "1600"))
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = False
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    scene.render.filepath = PNG_PATH

    world = bpy.data.worlds.new("Studio")
    scene.world = world
    world.use_nodes = True
    nodes = world.node_tree.nodes
    links = world.node_tree.links
    seen = nodes["Background"]
    seen.inputs["Color"].default_value = (1.0, 1.0, 1.0, 1.0)
    seen.inputs["Strength"].default_value = 1.0
    lit = nodes.new("ShaderNodeBackground")
    lit.inputs["Color"].default_value = (1.0, 0.99, 0.97, 1.0)
    lit.inputs["Strength"].default_value = 0.78
    mix = nodes.new("ShaderNodeMixShader")
    rays = nodes.new("ShaderNodeLightPath")
    links.new(rays.outputs["Is Camera Ray"], mix.inputs["Fac"])
    links.new(lit.outputs["Background"], mix.inputs[1])
    links.new(seen.outputs["Background"], mix.inputs[2])
    links.new(mix.outputs["Shader"], nodes["World Output"].inputs["Surface"])

    def add_light(name, loc, energy, size, color):
        light = bpy.data.lights.new(name, "AREA")
        light.energy = energy
        light.shape = "DISK"
        light.size = size
        light.color = color
        obj = bpy.data.objects.new(name, light)
        obj.location = loc
        link(obj)
        aim(obj, (center.x, center.y, center.z))

    add_light("key", (center.x + 0.22, center.y - 0.34, center.z + 0.16), 0.7, 0.55, (1.0, 0.97, 0.93))
    add_light("fill", (center.x - 0.26, center.y - 0.20, center.z - 0.02), 0.28, 0.6, (0.97, 0.98, 1.0))
    add_light("rim", (center.x, center.y + 0.28, center.z + 0.08), 0.4, 0.22, (1.0, 0.98, 0.95))

    aspect = scene.render.resolution_x / scene.render.resolution_y
    lens = 62.0
    sensor_w = 36.0
    sensor_h = sensor_w / aspect
    margin = 1.18
    dist_v = (size.z * 0.5 * margin) * lens / (sensor_h * 0.5)
    dist_h = (size.x * 0.5 * margin) * lens / (sensor_w * 0.5)
    distance = max(dist_v, dist_h, 0.4)
    cam_data = bpy.data.cameras.new("camera")
    cam_data.lens = lens
    cam_data.sensor_width = sensor_w
    cam = bpy.data.objects.new("camera", cam_data)
    link(cam)
    look = Vector((center.x, center.y, center.z - size.z * 0.02))
    cam.location = look + Vector((0.0, -distance, size.z * 0.06))
    cam.rotation_euler = (look - cam.location).to_track_quat("-Z", "Y").to_euler()
    scene.camera = cam

    os.makedirs(os.path.dirname(PNG_PATH), exist_ok=True)
    bpy.ops.render.render(write_still=True)
    print(f"WROTE {PNG_PATH}")


def main() -> None:
    fresh()
    mat = skin_material()
    root = bpy.data.objects.new("wrists", None)
    root.empty_display_type = "PLAIN_AXES"
    root.empty_display_size = 0.04
    root["hearth_status"] = "stylized"
    root["hearth_kind"] = "part"
    root["hearth_part"] = "wrists"
    root["hearth_note"] = "Original Hearth wrists. Each mesh hangs from the forearm through the wrist into the hand."
    link(root)

    wrists = []
    for side in ("r", "l"):
        obj = build_wrist(side, mat)
        obj.parent = root
        link(obj)
        weld(obj)
        if mat.name not in [slot.name for slot in obj.data.materials]:
            obj.data.materials.append(mat)
        check_wrist(obj)
        wrists.append(obj)

    export_glb(GLB_PATH)
    print(f"WROTE {GLB_PATH}")
    pose_and_render(wrists)


if __name__ == "__main__":
    try:
        main()
    except Exception:
        traceback.print_exc()
        sys.exit(1)
