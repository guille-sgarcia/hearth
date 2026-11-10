"""Original high-poly chest for a Hearth character.

Blender Z-up. The figure faces -Y and stands with its root at the origin.
This is the thorax only: waist taper, ribcage, chest, clavicles, shoulder
caps, and a short neck root. No arms, head, or hips.

The shape is a life-sim stylization — smooth volumes, a slim waist, rounded
shoulders — authored here as a new mesh. It is not an EA asset and it does
not copy a shipped character.

Run:
  blender --background --python art/blender/characters/sculpt_chest.py -- --frame /path/chest.png
"""

from __future__ import annotations

import math
import os
import sys

import bpy
import bmesh
import mathutils

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
GLB_PATH = os.path.join(ROOT, "public", "models", "parts", "chest.glb")

# z, half-width, front y, back y. Front is -Y. Waist through a short neck.
# Shoulder width eases into the neck. The bust curve is added in deform().
SILHOUETTE = (
    (0.978, 0.096, -0.068, 0.062),
    (1.025, 0.108, -0.076, 0.072),
    (1.075, 0.122, -0.082, 0.080),
    (1.125, 0.134, -0.086, 0.086),
    (1.175, 0.142, -0.088, 0.088),
    (1.220, 0.140, -0.084, 0.090),
    (1.255, 0.148, -0.078, 0.088),
    (1.282, 0.158, -0.072, 0.084),
    (1.305, 0.164, -0.068, 0.078),
    (1.328, 0.156, -0.064, 0.072),
    (1.352, 0.132, -0.058, 0.064),
    (1.376, 0.088, -0.052, 0.056),
    (1.402, 0.058, -0.046, 0.050),
    (1.432, 0.048, -0.043, 0.046),
    (1.455, 0.045, -0.041, 0.044),
)


def argv_after_dd() -> list[str]:
    if "--" in sys.argv:
        return sys.argv[sys.argv.index("--") + 1 :]
    return []


def hex_color(value: str) -> tuple[float, float, float, float]:
    value = value.lstrip("#")
    return tuple(int(value[i : i + 2], 16) / 255 for i in (0, 2, 4)) + (1.0,)


def smoothstep(edge0: float, edge1: float, x: float) -> float:
    if edge0 == edge1:
        return 0.0
    t = max(0.0, min(1.0, (x - edge0) / (edge1 - edge0)))
    return t * t * (3.0 - 2.0 * t)


def sample_silhouette(z: float) -> tuple[float, float, float]:
    keys = SILHOUETTE
    if z <= keys[0][0]:
        return keys[0][1], keys[0][2], keys[0][3]
    if z >= keys[-1][0]:
        return keys[-1][1], keys[-1][2], keys[-1][3]
    for i in range(len(keys) - 1):
        z0, w0, f0, b0 = keys[i]
        z1, w1, f1, b1 = keys[i + 1]
        if z0 <= z <= z1:
            t = smoothstep(z0, z1, z)
            return (
                w0 + (w1 - w0) * t,
                f0 + (f1 - f0) * t,
                b0 + (b1 - b0) * t,
            )
    return keys[-1][1], keys[-1][2], keys[-1][3]


def seg_distance(px: float, py: float, pz: float, a: tuple[float, float, float], b: tuple[float, float, float]) -> float:
    abx, aby, abz = b[0] - a[0], b[1] - a[1], b[2] - a[2]
    apx, apy, apz = px - a[0], py - a[1], pz - a[2]
    ab2 = abx * abx + aby * aby + abz * abz or 1.0
    t = max(0.0, min(1.0, (apx * abx + apy * aby + apz * abz) / ab2))
    dx, dy, dz = px - (a[0] + abx * t), py - (a[1] + aby * t), pz - (a[2] + abz * t)
    return math.sqrt(dx * dx + dy * dy + dz * dz)


def gauss(dx: float, dy: float, dz: float, sx: float, sy: float, sz: float) -> float:
    return math.exp(-((dx / sx) ** 2 + (dy / sy) ** 2 + (dz / sz) ** 2))


def bust_amount(z: float) -> float:
    """High chest. Longer slope above the fullest point, shorter tuck below."""
    center = 1.206
    span = 0.096 if z >= center else 0.080
    u = (z - center) / span
    if abs(u) >= 1.0:
        return 0.0
    t = 1.0 - u * u
    return 0.050 * t * t


def deform(x: float, y: float, z: float) -> tuple[float, float, float]:
    """Life-sim landmarks. Every weight is taken from the undeformed shell."""
    _half_w, front, back = sample_silhouette(z)
    span = max(1e-4, back - front)
    anterior = max(0.0, min(1.0, (back - y) / span))
    frontness = smoothstep(0.42, 0.82, anterior)
    backness = smoothstep(0.55, 0.15, anterior)
    dx = dy = dz = 0.0

    # One broad hill, stronger toward each side, so the profile is a curve
    # and the front still reads as two soft volumes.
    bust = bust_amount(z) * frontness
    if bust > 0.0:
        lobe = math.exp(-(((abs(x) - 0.066) / 0.058) ** 2))
        mask = 0.34 + 0.66 * lobe
        dy -= bust * mask
        dx += math.copysign(0.012 * lobe * (bust / 0.050), x) if x else 0.0

    for side in (-1.0, 1.0):
        ridge = seg_distance(
            x,
            y,
            z,
            (side * 0.010, -0.078, 1.330),
            (side * 0.155, -0.058, 1.348),
        )
        weight = math.exp(-((ridge / 0.018) ** 2)) * frontness
        dy -= 0.0035 * weight
        dz += 0.0012 * weight

    notch = gauss(x, 0.0, z - 1.352, 0.018, 1.0, 0.018)
    dy += 0.004 * notch * frontness

    if 1.05 < z < 1.36:
        spine = math.exp(-((x / 0.012) ** 2)) * backness
        dy -= 0.005 * spine
    for side in (-1.0, 1.0):
        scap = gauss(x - side * 0.068, 0.0, z - 1.290, 0.040, 1.0, 0.050)
        dy += 0.005 * scap * backness

    return x + dx, y + dy, z + dz


def build_chest(segments: int, rings: int) -> bpy.types.Object:
    mesh = bpy.data.meshes.new("chest")
    bm = bmesh.new()
    z0 = SILHOUETTE[0][0]
    z1 = SILHOUETTE[-1][0]
    rows: list[list[bmesh.types.BMVert]] = []
    for i in range(rings):
        t = i / (rings - 1)
        z = z0 + (z1 - z0) * t
        row = []
        for j in range(segments):
            angle = j / segments * math.tau
            half_w, front, back = sample_silhouette(z)
            center_y = (front + back) * 0.5
            ry_front = center_y - front
            ry_back = back - center_y
            s = math.sin(angle)
            blend = smoothstep(-1.0, 1.0, s)
            ry = ry_back + (ry_front - ry_back) * blend
            x = math.cos(angle) * half_w
            y = center_y - s * ry
            x, y, z_out = deform(x, y, z)
            row.append(bm.verts.new((x, y, z_out)))
        rows.append(row)

    for i, row in enumerate(rows[:6]):
        t = ((6 - i) / 6) ** 2
        for vert in row:
            vert.co.x *= 1.0 - 0.20 * t
            vert.co.y *= 1.0 - 0.14 * t
            vert.co.z += 0.007 * t

    for i in range(rings - 1):
        for j in range(segments):
            j2 = (j + 1) % segments
            bm.faces.new((rows[i][j], rows[i][j2], rows[i + 1][j2], rows[i + 1][j]))

    def cap(ring: list[bmesh.types.BMVert], z_bias: float, top: bool) -> None:
        acc = mathutils.Vector((0.0, 0.0, 0.0))
        for vert in ring:
            acc += vert.co
        acc /= len(ring)
        # Stay near the ring plane so the end reads as a waist or a neck, not a ball.
        pole = bm.verts.new((acc.x * 0.2, acc.y, acc.z + z_bias))
        for j in range(segments):
            j2 = (j + 1) % segments
            if top:
                bm.faces.new((pole, ring[j], ring[j2]))
            else:
                bm.faces.new((pole, ring[j2], ring[j]))

    cap(rows[0], 0.004, top=False)
    cap(rows[-1], -0.003, top=True)

    bmesh.ops.smooth_vert(
        bm,
        verts=list(bm.verts),
        factor=0.10,
        use_axis_x=True,
        use_axis_y=True,
        use_axis_z=True,
    )
    uv_layer = bm.loops.layers.uv.new("UVMap")
    for face in bm.faces:
        for loop in face.loops:
            co = loop.vert.co
            angle = math.atan2(-co.y, co.x)
            loop[uv_layer].uv = ((angle + math.pi) / math.tau, (co.z - z0) / (z1 - z0))

    bm.normal_update()
    front = min(bm.verts, key=lambda vert: vert.co.y)
    if front.normal.y > 0.0:
        bmesh.ops.reverse_faces(bm, faces=list(bm.faces))
        bm.normal_update()

    bm.to_mesh(mesh)
    bm.free()
    for poly in mesh.polygons:
        poly.use_smooth = True
    obj = bpy.data.objects.new("chest", mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def skin_material(clay: bool, subsurface: bool) -> bpy.types.Material:
    mat = bpy.data.materials.new("Skin")
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    if clay:
        bsdf.inputs["Base Color"].default_value = (0.55, 0.54, 0.53, 1.0)
        bsdf.inputs["Roughness"].default_value = 0.62
    else:
        bsdf.inputs["Base Color"].default_value = hex_color("#e0a882")
        bsdf.inputs["Roughness"].default_value = 0.46
        if "Specular IOR Level" in bsdf.inputs:
            bsdf.inputs["Specular IOR Level"].default_value = 0.28
        if subsurface and "Subsurface Weight" in bsdf.inputs:
            bsdf.inputs["Subsurface Weight"].default_value = 0.16
            bsdf.inputs["Subsurface Radius"].default_value = (1.0, 0.42, 0.28)
            bsdf.inputs["Subsurface Scale"].default_value = 0.007
    mat["hearth_status"] = "stylized"
    return mat


def realize(obj: bpy.types.Object) -> None:
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    depsgraph = bpy.context.evaluated_depsgraph_get()
    evaluated = obj.evaluated_get(depsgraph)
    baked = bpy.data.meshes.new_from_object(evaluated, depsgraph=depsgraph)
    old = obj.data
    obj.modifiers.clear()
    obj.data = baked
    if old.users == 0:
        bpy.data.meshes.remove(old)
    for poly in obj.data.polygons:
        poly.use_smooth = True
    obj.data.use_auto_smooth = True
    obj.data.auto_smooth_angle = math.radians(75.0)


def subdivide(obj: bpy.types.Object, levels: int) -> None:
    obj.data.use_auto_smooth = True
    obj.data.auto_smooth_angle = math.radians(75.0)
    mod = obj.modifiers.new("Subsurf", "SUBSURF")
    mod.levels = levels
    mod.render_levels = levels
    mod.boundary_smooth = "PRESERVE_CORNERS"
    relax = obj.modifiers.new("Smooth", "SMOOTH")
    relax.factor = 0.25
    relax.iterations = 2
    weighted = obj.modifiers.new("WeightedNormal", "WEIGHTED_NORMAL")
    weighted.keep_sharp = False
    weighted.weight = 50
    realize(obj)


def mark(obj: bpy.types.Object) -> None:
    obj.data.name = "chest"
    obj["hearth_status"] = "stylized"
    obj["hearth_kind"] = "body"
    obj["hearth_part"] = "chest"
    obj["hearth_space"] = "character"
    obj["hearth_faces"] = "-Y"
    obj["hearth_note"] = (
        "Original high-poly chest. Life-sim stylization: slim waist, rounded shoulders, "
        "smooth chest. Not an EA asset."
    )


def aim(obj: bpy.types.Object, look: mathutils.Vector, eye: mathutils.Vector) -> None:
    obj.location = eye
    obj.rotation_euler = (look - eye).to_track_quat("-Z", "Y").to_euler()


def studio(clay: bool) -> None:
    scene = bpy.context.scene
    world = bpy.data.worlds.new("Studio")
    scene.world = world
    world.use_nodes = True
    background = world.node_tree.nodes["Background"]
    if clay:
        background.inputs["Color"].default_value = (0.93, 0.92, 0.90, 1.0)
        background.inputs["Strength"].default_value = 0.22
    else:
        background.inputs["Color"].default_value = (0.985, 0.982, 0.975, 1.0)
        background.inputs["Strength"].default_value = 0.28

    look = mathutils.Vector((0.0, -0.05, 1.22))
    key = bpy.data.lights.new("key", "AREA")
    key.energy = 22 if clay else 48
    key.size = 0.65
    key.color = (1.0, 0.96, 0.92)
    key_obj = bpy.data.objects.new("key", key)
    bpy.context.scene.collection.objects.link(key_obj)
    aim(key_obj, look, look + mathutils.Vector((0.75, -0.7, 0.55)))

    fill = bpy.data.lights.new("fill", "AREA")
    fill.energy = 16
    fill.size = 1.2
    fill.color = (0.90, 0.94, 1.0)
    fill_obj = bpy.data.objects.new("fill", fill)
    bpy.context.scene.collection.objects.link(fill_obj)
    aim(fill_obj, look, look + mathutils.Vector((-0.95, -0.55, 0.15)))

    rim = bpy.data.lights.new("rim", "AREA")
    rim.energy = 16
    rim.size = 0.35
    rim.color = (1.0, 0.97, 0.93)
    rim_obj = bpy.data.objects.new("rim", rim)
    bpy.context.scene.collection.objects.link(rim_obj)
    aim(rim_obj, look, look + mathutils.Vector((-0.25, 0.9, 0.35)))

    floor_mesh = bpy.data.meshes.new("floor")
    floor_bm = bmesh.new()
    bmesh.ops.create_grid(floor_bm, x_segments=1, y_segments=1, size=2.4)
    floor_bm.to_mesh(floor_mesh)
    floor_bm.free()
    floor = bpy.data.objects.new("floor", floor_mesh)
    floor.location = (0.0, 0.0, 0.93)
    floor_mat = bpy.data.materials.new("Floor")
    floor_mat.use_nodes = True
    floor_bsdf = floor_mat.node_tree.nodes["Principled BSDF"]
    floor_bsdf.inputs["Base Color"].default_value = (0.965, 0.958, 0.948, 1.0)
    floor_bsdf.inputs["Roughness"].default_value = 0.92
    floor.data.materials.append(floor_mat)
    bpy.context.scene.collection.objects.link(floor)


def frame_camera(obj: bpy.types.Object, view: str) -> None:
    scene = bpy.context.scene
    cam_data = bpy.data.cameras.new("camera")
    cam_data.lens = 85
    cam_data.sensor_width = 36
    cam = bpy.data.objects.new("camera", cam_data)
    bpy.context.scene.collection.objects.link(cam)
    scene.camera = cam
    xs = [vertex.co.x for vertex in obj.data.vertices]
    ys = [vertex.co.y for vertex in obj.data.vertices]
    zs = [vertex.co.z for vertex in obj.data.vertices]
    height = max(zs) - min(zs)
    width = max(xs) - min(xs)
    look = mathutils.Vector((0.0, (min(ys) + max(ys)) * 0.5 - 0.01, (min(zs) + max(zs)) * 0.5))
    if view == "side":
        direction = mathutils.Vector((1.0, -0.16, 0.02))
    elif view == "front":
        direction = mathutils.Vector((0.0, -1.0, 0.04))
    else:
        direction = mathutils.Vector((0.62, -0.95, 0.04))
    direction.normalize()
    span = max(height, width * (1.15 if view != "side" else 0.85))
    fov = 2.0 * math.atan((cam_data.sensor_width * 0.66) / (2.0 * cam_data.lens))
    distance = (span * 0.44) / math.tan(fov * 0.5)
    aim(cam, look, look + direction * distance)


def render(path: str, samples: int, width: int, height: int) -> None:
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = samples
    scene.cycles.use_adaptive_sampling = True
    scene.cycles.adaptive_threshold = 0.025
    scene.cycles.use_denoising = True
    scene.cycles.denoiser = "OPENIMAGEDENOISE"
    scene.cycles.max_bounces = 4
    scene.cycles.diffuse_bounces = 2
    scene.cycles.glossy_bounces = 2
    scene.cycles.transmission_bounces = 1
    scene.cycles.volume_bounces = 0
    scene.cycles.sample_clamp_indirect = 3.0
    scene.render.resolution_x = width
    scene.render.resolution_y = height
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = False
    scene.render.filepath = path
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    try:
        scene.view_settings.view_transform = "AgX"
        scene.view_settings.look = "AgX - Base Contrast"
        scene.view_settings.exposure = -0.35 if samples <= 32 else -0.12
    except TypeError:
        scene.view_settings.view_transform = "Filmic"
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.render.render(write_still=True)


def export_glb(obj: bpy.types.Object, path: str) -> None:
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.gltf(
        filepath=path,
        export_format="GLB",
        use_selection=True,
        export_apply=True,
        export_extras=True,
        export_yup=True,
        export_materials="EXPORT",
        export_image_format="AUTO",
        export_texcoords=True,
        export_normals=True,
    )


def report(obj: bpy.types.Object) -> None:
    mesh = obj.data
    xs = [vertex.co.x for vertex in mesh.vertices]
    ys = [vertex.co.y for vertex in mesh.vertices]
    zs = [vertex.co.z for vertex in mesh.vertices]
    bm = bmesh.new()
    bm.from_mesh(mesh)
    boundary = sum(1 for edge in bm.edges if edge.is_boundary)
    bm.free()
    print(
        "CHEST_STATS",
        f"verts={len(mesh.vertices)}",
        f"faces={len(mesh.polygons)}",
        f"boundary={boundary}",
        f"x={min(xs):.3f},{max(xs):.3f}",
        f"y={min(ys):.3f},{max(ys):.3f}",
        f"z={min(zs):.3f},{max(zs):.3f}",
    )


def main() -> None:
    args = argv_after_dd()
    preview = "--preview" in args
    clay = "--clay" in args or preview
    view = "side" if "--side" in args else "front" if "--front" in args else "threequarter"
    frame = None
    if "--frame" in args:
        frame = args[args.index("--frame") + 1]

    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0
    import addon_utils

    addon_utils.enable("io_scene_gltf2")

    levels = 1 if preview else 2
    segments = 96 if preview else 128
    rings = 72 if preview else 128
    obj = build_chest(segments, rings)
    subdivide(obj, levels)
    mark(obj)
    obj.data.materials.append(skin_material(clay=clay, subsurface=not preview))
    report(obj)

    if frame:
        studio(clay=clay)
        frame_camera(obj, view)
        render(
            frame,
            samples=24 if preview else 72,
            width=900 if preview else 1400,
            height=1100 if preview else 1600,
        )
        print("CHEST_FRAME", frame)

    if not preview:
        export_glb(obj, GLB_PATH)
        print("CHEST_GLB", GLB_PATH)


if __name__ == "__main__":
    main()
