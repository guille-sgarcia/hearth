"""Sculpt Hearth's wrists: the join from forearm to hand.

Original mesh, built in this file. Nothing is imported.

The silhouette follows the life-sim reference. A smooth forearm narrows
through a soft wrist and opens into a wider, flatter palm heel. Forms stay
rounded and continuous, the way those arms read at a glance, with enough
density that the surface stays smooth up close.

Blender orientation, Z-up. The object origin is the wrist joint.
  +Z  elbow / forearm socket
  -Z  hand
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

AROUND = 128
ALONG = 96
SUBDIV = int(os.environ.get("WRIST_LEVEL", "1"))
SKIN = "#e0a882"

# z, rx, ry, dorsal flatten, palmar fullness. z decreases toward the hand.
# The waist is only a little narrower than the forearm. The palm is wider
# and flatter. That is the life-sim join, not a bony study.
KEYS = (
    (0.072, 0.0322, 0.0290, 0.012, 0.028),
    (0.052, 0.0316, 0.0282, 0.016, 0.020),
    (0.032, 0.0308, 0.0270, 0.014, 0.010),
    (0.014, 0.0302, 0.0258, 0.006, 0.002),
    (-0.004, 0.0304, 0.0246, 0.000, 0.006),
    (-0.022, 0.0316, 0.0234, 0.000, 0.010),
    (-0.040, 0.0332, 0.0226, 0.008, 0.008),
    (-0.056, 0.0346, 0.0220, 0.016, 0.002),
    (-0.068, 0.0340, 0.0216, 0.022, 0.000),
)

# name, z, theta, radius, amplitude, push direction.
# theta 0 is the thumb side, pi/2 the back, -pi/2 the palm.
LANDMARK_SPECS = (
    ("styloid_radial", 0.006, 0.16, 0.012, 0.0017, (1.0, 0.12, 0.05)),
    ("styloid_ulnar", -0.001, math.pi - 0.26, 0.010, 0.0012, (1.0, 0.18, 0.0)),
    ("thenar", -0.038, -1.00, 0.032, 0.0054, (0.40, -0.84, -0.08)),
    ("hypothenar", -0.044, -2.22, 0.024, 0.0032, (0.10, -0.90, -0.04)),
    ("thumb_shelf", -0.054, -0.46, 0.022, 0.0034, (0.70, -0.32, -0.16)),
    ("forearm_radial", 0.040, 0.46, 0.026, 0.0015, (0.85, 0.25, 0.0)),
)

PROX_CAP = 0.006
DIST_CAP = 0.0048
CAP_RINGS = 4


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


def sample_keys(z: float) -> tuple[float, float, float, float]:
    if z >= KEYS[0][0]:
        return KEYS[0][1:]
    if z <= KEYS[-1][0]:
        return KEYS[-1][1:]
    for i in range(len(KEYS) - 1):
        z0 = KEYS[i][0]
        z1 = KEYS[i + 1][0]
        if z1 <= z <= z0:
            t = (z0 - z) / (z0 - z1)
            return tuple(KEYS[i][k + 1] + (KEYS[i + 1][k + 1] - KEYS[i][k + 1]) * t for k in range(4))
    return KEYS[-1][1:]


def ellipse_radius(z: float, theta: float) -> float:
    rx, ry, dorsal_flat, palmar = sample_keys(z)
    c = math.cos(theta)
    s = math.sin(theta)
    radius = (rx * ry) / math.sqrt((ry * c) ** 2 + (rx * s) ** 2)
    if s > 0.0:
        radius *= 1.0 - dorsal_flat * s * s
    else:
        radius *= 1.0 + palmar * s * s
    return radius


def crease_depth(z: float, theta: float) -> float:
    """Soft palmar fold. Positive pulls the surface in."""
    s = math.sin(theta)
    if s > -0.12:
        return 0.0
    palm = ((-s - 0.12) / 0.88) ** 1.2
    mid = math.exp(-0.5 * (ang_dist(theta, -math.pi * 0.5) / 0.9) ** 2)
    mask = palm * (0.4 + 0.6 * mid)
    valley = math.exp(-((z + 0.004) / 0.0065) ** 2) * 0.00135
    lip = math.exp(-((z + 0.012) / 0.0045) ** 2) * 0.00045
    second = math.exp(-((z + 0.020) / 0.007) ** 2) * 0.00035
    return (valley + second - lip) * mask


def build_landmarks() -> list[tuple[float, float, float, float, float, float, float, float]]:
    items = []
    for _name, z, theta, radius, amp, direction in LANDMARK_SPECS:
        r = ellipse_radius(z, theta)
        dx, dy, dz = direction
        length = math.sqrt(dx * dx + dy * dy + dz * dz)
        items.append((r * math.cos(theta), r * math.sin(theta), z, dx / length, dy / length, dz / length, radius, amp))
    return items


LANDMARKS = build_landmarks()


def surface(z: float, theta: float) -> tuple[float, float, float]:
    radius = ellipse_radius(z, theta)
    x = radius * math.cos(theta)
    y = radius * math.sin(theta)
    depth = crease_depth(z, theta)
    x -= math.cos(theta) * depth
    y -= math.sin(theta) * depth
    z_push = 0.0
    for cx, cy, cz, dx, dy, dz, reach, amp in LANDMARKS:
        dist = math.sqrt((x - cx) ** 2 + (y - cy) ** 2 + (z - cz) ** 2) / reach
        if dist >= 1.0:
            continue
        w = (1.0 - dist * dist) ** 2
        x += dx * amp * w
        y += dy * amp * w
        z_push += dz * amp * w
    return x, y, z_push


def twist_at(z: float) -> float:
    """A little pronation through the wrist, so the palm settles inward."""
    if z >= 0.028:
        return 0.0
    if z <= -0.028:
        return -math.radians(5.0)
    t = (0.028 - z) / 0.056
    t = t * t * (3.0 - 2.0 * t)
    return -math.radians(5.0) * t


def center_at(z: float) -> tuple[float, float]:
    """The hand sits slightly toward the thumb, the forearm socket stays centered."""
    if z >= 0.018:
        return 0.0, 0.0
    t = min(1.0, (0.018 - z) / 0.064)
    t = t * t * (3.0 - 2.0 * t)
    return 0.0065 * t, -0.0025 * t


def flex_point(x: float, y: float, z: float) -> tuple[float, float, float]:
    """Relaxed palmar flexion, like a hand hanging at the side."""
    if z >= 0.010:
        return x, y, z
    t = min(1.0, (0.010 - z) / 0.050)
    t = t * t * (3.0 - 2.0 * t)
    ang = -math.radians(3.0) * t
    ca, sa = math.cos(ang), math.sin(ang)
    return x, y * ca - z * sa, y * sa + z * ca


def finalize(x: float, y: float, z: float, side: str, frame_z: float) -> tuple[float, float, float]:
    twist = twist_at(frame_z)
    ct, st = math.cos(twist), math.sin(twist)
    x, y = x * ct - y * st, x * st + y * ct
    cx, cy = center_at(frame_z)
    x += cx
    y += cy
    x, y, z = flex_point(x, y, z)
    if side == "l":
        x = -x
    return x, y, z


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


def add_ring(bm, z: float, frame_z: float, side: str, scale: float, v: float):
    ring = []
    for j in range(AROUND):
        theta = j / AROUND * math.tau
        x, y, z_push = surface(frame_z, theta)
        x = x * scale
        y = y * scale
        x, y, z_out = finalize(x, y, z + z_push * scale, side, frame_z)
        vert = bm.verts.new((x, y, z_out))
        ring.append((vert, j / AROUND, v))
    return ring


def seam_fix(corners):
    us = [c[1] for c in corners]
    if max(us) - min(us) <= 0.5:
        return corners
    fixed = []
    for vert, u, v in corners:
        if u < 0.5:
            u += 1.0
        fixed.append((vert, u, v))
    return fixed


def new_face(bm, uv_layer, corners) -> None:
    corners = seam_fix(corners)
    face = bm.faces.new(tuple(c[0] for c in corners))
    for loop, corner in zip(face.loops, corners):
        loop[uv_layer].uv = (corner[1], corner[2])


def bridge(bm, uv_layer, upper, lower) -> None:
    n = len(upper)
    for j in range(n):
        j2 = (j + 1) % n
        new_face(bm, uv_layer, (upper[j], lower[j], lower[j2], upper[j2]))


def fan(bm, uv_layer, pole, ring, positive_z: bool) -> None:
    n = len(ring)
    for j in range(n):
        j2 = (j + 1) % n
        if positive_z:
            new_face(bm, uv_layer, (pole, ring[j], ring[j2]))
        else:
            new_face(bm, uv_layer, (pole, ring[j2], ring[j]))


def cap_rings(bm, rim_z: float, direction: float, height: float, side: str, v0: float, v1: float):
    rings = []
    for k in range(1, CAP_RINGS):
        ang = (k / CAP_RINGS) * math.pi * 0.5
        z = rim_z + direction * math.sin(ang) * height
        v = v0 + (v1 - v0) * (k / CAP_RINGS)
        rings.append(add_ring(bm, z, rim_z, side, math.cos(ang), v))
    ang = math.pi * 0.5
    z = rim_z + direction * math.sin(ang) * height
    x, y, z_out = finalize(0.0, 0.0, z, side, rim_z)
    pole = (bm.verts.new((x, y, z_out)), 0.5, v1)
    return rings, pole


def build_wrist(side: str, mat: bpy.types.Material) -> bpy.types.Object:
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")
    z0 = KEYS[0][0]
    z1 = KEYS[-1][0]

    shaft = []
    for i in range(ALONG):
        t = i / (ALONG - 1)
        z = z0 + (z1 - z0) * t
        shaft.append(add_ring(bm, z, z, side, 1.0, 0.08 + 0.84 * t))

    prox_rings, prox_pole = cap_rings(bm, z0, 1.0, PROX_CAP, side, 0.08, 0.0)
    dist_rings, dist_pole = cap_rings(bm, z1, -1.0, DIST_CAP, side, 0.92, 1.0)

    fan(bm, uv_layer, prox_pole, prox_rings[-1], True)
    for i in range(len(prox_rings) - 1, 0, -1):
        bridge(bm, uv_layer, prox_rings[i], prox_rings[i - 1])
    bridge(bm, uv_layer, prox_rings[0], shaft[0])
    for i in range(len(shaft) - 1):
        bridge(bm, uv_layer, shaft[i], shaft[i + 1])
    bridge(bm, uv_layer, shaft[-1], dist_rings[0])
    for i in range(len(dist_rings) - 1):
        bridge(bm, uv_layer, dist_rings[i], dist_rings[i + 1])
    fan(bm, uv_layer, dist_pole, dist_rings[-1], False)

    mesh = bpy.data.meshes.new(f"wrist_{side}")
    bm.to_mesh(mesh)
    bm.free()
    for poly in mesh.polygons:
        poly.use_smooth = True
    obj = bpy.data.objects.new(f"wrist_{side}", mesh)
    obj.data.materials.append(mat)
    obj.location = (0.072 if side == "r" else -0.072, 0.0, 0.0)
    obj["hearth_status"] = "stylized"
    obj["hearth_kind"] = "body"
    obj["hearth_part"] = "wrist"
    obj["hearth_side"] = side
    obj["hearth_note"] = "Original Hearth wrist. Joins the forearm to the hand."
    return obj


def subdivide(obj: bpy.types.Object) -> None:
    mod = obj.modifiers.new("Dense", "SUBSURF")
    mod.levels = SUBDIV
    mod.render_levels = SUBDIV
    mod.quality = 3
    mod.use_limit_surface = True
    depsgraph = bpy.context.evaluated_depsgraph_get()
    baked = bpy.data.meshes.new_from_object(obj.evaluated_get(depsgraph), depsgraph=depsgraph)
    old = obj.data
    obj.modifiers.clear()
    baked.name = obj.name
    obj.data = baked
    bpy.data.meshes.remove(old)
    for poly in baked.polygons:
        poly.use_smooth = True


def enforce_outward(mesh: bpy.types.Mesh) -> float:
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bm.normal_update()

    def score_of() -> float:
        return sum(vert.normal.x * vert.co.x + vert.normal.y * vert.co.y for vert in bm.verts)

    score = score_of()
    if score < 0.0:
        for face in bm.faces:
            face.normal_flip()
        bm.normal_update()
        score = score_of()
        bm.to_mesh(mesh)
        for poly in mesh.polygons:
            poly.use_smooth = True
    bm.free()
    return score


def triangle_count(mesh: bpy.types.Mesh) -> int:
    mesh.calc_loop_triangles()
    return len(mesh.loop_triangles)


def check_wrist(obj: bpy.types.Object) -> None:
    mesh = obj.data
    issues = 0
    bm = bmesh.new()
    bm.from_mesh(mesh)
    for edge in bm.edges:
        if not edge.is_manifold:
            issues += 1
    bm.free()
    tris = triangle_count(mesh)
    score = enforce_outward(mesh)
    xs = [v.co.x for v in mesh.vertices]
    ys = [v.co.y for v in mesh.vertices]
    zs = [v.co.z for v in mesh.vertices]
    print(
        f"{obj.name} tris={tris} manifold_issues={issues} outward={score:.3f} "
        f"span=({max(xs) - min(xs):.3f}, {max(ys) - min(ys):.3f}, {max(zs) - min(zs):.3f})"
    )
    if issues:
        raise SystemExit(f"{obj.name} is not a closed manifold")
    if tris < 20000:
        raise SystemExit(f"{obj.name} is not high poly ({tris} tris)")
    if score <= 0.0:
        raise SystemExit(f"{obj.name} normals point inward")
    if not (0.10 < max(zs) - min(zs) < 0.20):
        raise SystemExit(f"{obj.name} length looks wrong")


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
    direction = mathutils.Vector(target) - obj.location
    obj.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()


def world_bounds(objects: list[bpy.types.Object]) -> tuple[mathutils.Vector, mathutils.Vector]:
    low = mathutils.Vector((1e9, 1e9, 1e9))
    high = mathutils.Vector((-1e9, -1e9, -1e9))
    for obj in objects:
        matrix = obj.matrix_world
        for corner in obj.bound_box:
            point = matrix @ mathutils.Vector(corner)
            low.x, low.y, low.z = min(low.x, point.x), min(low.y, point.y), min(low.z, point.z)
            high.x, high.y, high.z = max(high.x, point.x), max(high.y, point.y), max(high.z, point.z)
    return low, high


def pose_and_render(wrists: list[bpy.types.Object]) -> None:
    """Beauty frame on a light ground, in the spirit of the reference sheet.

    The right wrist turns to show the palm and the thumb-side swell.
    The left wrist turns to show the smoother back.
    """
    wrists[0].rotation_euler = (math.radians(6), math.radians(-4), math.radians(-26))
    wrists[1].rotation_euler = (math.radians(14), math.radians(6), math.radians(168))
    bpy.context.view_layer.update()

    low, _high = world_bounds(wrists)
    lift = 0.0 - low.z
    for obj in wrists:
        obj.location.z += lift
    bpy.context.view_layer.update()
    low, high = world_bounds(wrists)
    center = (low + high) * 0.5
    size = high - low

    scene = bpy.context.scene
    engine = os.environ.get("WRIST_ENGINE", "CYCLES")
    scene.render.engine = engine
    if engine == "CYCLES":
        scene.cycles.device = "CPU"
        scene.cycles.samples = int(os.environ.get("WRIST_SAMPLES", "64"))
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
    scene.render.resolution_x = int(os.environ.get("WRIST_W", "1600"))
    scene.render.resolution_y = int(os.environ.get("WRIST_H", "1200"))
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
    lit.inputs["Strength"].default_value = 0.82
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

    add_light("key", (center.x + 0.16, center.y - 0.22, center.z + 0.16), 0.55, 0.55, (1.0, 0.97, 0.93))
    add_light("fill", (center.x - 0.20, center.y - 0.12, center.z + 0.02), 0.22, 0.6, (0.97, 0.98, 1.0))
    add_light("rim", (center.x, center.y + 0.20, center.z + 0.10), 0.35, 0.24, (1.0, 0.98, 0.95))

    white = bpy.data.materials.new("Ground")
    white.use_nodes = True
    white.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.985, 0.982, 0.975, 1.0)
    white.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.9
    floor = bpy.data.objects.new("floor", bpy.data.meshes.new("floor"))
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=3.0)
    bm.to_mesh(floor.data)
    bm.free()
    floor.data.materials.append(white)
    floor.is_shadow_catcher = True
    link(floor)
    scene.render.film_transparent = True
    scene.use_nodes = True
    tree = scene.node_tree
    for node in list(tree.nodes):
        tree.nodes.remove(node)
    layers = tree.nodes.new("CompositorNodeRLayers")
    over = tree.nodes.new("CompositorNodeAlphaOver")
    over.inputs[1].default_value = (1.0, 1.0, 1.0, 1.0)
    composite = tree.nodes.new("CompositorNodeComposite")
    tree.links.new(layers.outputs["Image"], over.inputs[2])
    tree.links.new(over.outputs["Image"], composite.inputs["Image"])

    cam_data = bpy.data.cameras.new("camera")
    cam_data.lens = 72
    cam_data.sensor_width = 36
    cam = bpy.data.objects.new("camera", cam_data)
    link(cam)
    look = mathutils.Vector((center.x, center.y, center.z))
    cam.location = look + mathutils.Vector((0.02, -0.46, 0.035))
    direction = look - cam.location
    cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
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
    root["hearth_note"] = "Original Hearth wrists. Forearm socket at +Z, palm heel at -Z."
    link(root)

    wrists = []
    for side in ("r", "l"):
        obj = build_wrist(side, mat)
        obj.parent = root
        link(obj)
        subdivide(obj)
        check_wrist(obj)
        wrists.append(obj)

    for z in (0.050, 0.020, 0.004, -0.016, -0.040):
        widths = [ellipse_radius(z, theta) * 2 for theta in (0.0, math.pi * 0.5, math.pi, -math.pi * 0.5)]
        print(f"section z={z:+.3f} diameters thumb/back/ulnar/palm {widths[0]:.3f} {widths[1]:.3f} {widths[2]:.3f} {widths[3]:.3f}")

    export_glb(GLB_PATH)
    print(f"WROTE {GLB_PATH}")
    if os.environ.get("WRIST_CLAY") == "1":
        bsdf = mat.node_tree.nodes["Principled BSDF"]
        bsdf.inputs["Base Color"].default_value = hex_color("#c4beb6")
        bsdf.inputs["Roughness"].default_value = 0.62
        bsdf.inputs["Specular IOR Level"].default_value = 0.18
        bsdf.inputs["Subsurface Weight"].default_value = 0.0
    pose_and_render(wrists)


if __name__ == "__main__":
    try:
        main()
    except Exception:
        traceback.print_exc()
        sys.exit(1)
