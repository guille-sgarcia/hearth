"""Four continuous Hearth torsos: female and male, thin and thick.

Each mesh is one surface from the open neck through the chest, waist, and hips.
Armholes and the hip base stay open. No arms, legs, head, or clothes.
Blender Z-up, facing -Y. Original meshes, not an EA asset.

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
ORDER = ("female_thin", "female_thick", "male_thin", "male_thick")


def argv_after_dd() -> list[str]:
    if "--" in sys.argv:
        return sys.argv[sys.argv.index("--") + 1 :]
    return []


def hex_color(value: str) -> tuple[float, float, float, float]:
    value = value.lstrip("#")
    return tuple(int(value[i : i + 2], 16) / 255 for i in (0, 2, 4)) + (1.0,)


def smoothstep(edge0: float, edge1: float, x: float) -> float:
    if edge0 == edge1:
        return 1.0 if x >= edge1 else 0.0
    t = max(0.0, min(1.0, (x - edge0) / (edge1 - edge0)))
    return t * t * (3.0 - 2.0 * t)


def sample(keys: list[tuple[float, float]], z: float) -> float:
    if z <= keys[0][0]:
        return keys[0][1]
    if z >= keys[-1][0]:
        return keys[-1][1]
    for i in range(len(keys) - 1):
        z0, v0 = keys[i]
        z1, v1 = keys[i + 1]
        if z0 <= z <= z1:
            t = smoothstep(z0, z1, z)
            return v0 + (v1 - v0) * t
    return keys[-1][1]


def profile(sex: str, build: str) -> dict[str, list[tuple[float, float]]]:
    """Front-view half width, plus front and back depth. Hips flare under the waist."""
    female = sex == "female"
    thick = build == "thick"
    widen = 1.12 if thick else 1.0
    # Thick keeps a waist, but the pinch is milder.
    waist = (0.128 if female else 0.142) * (1.18 if thick else 1.0)
    hip = (0.172 if female else 0.152) * widen
    shoulder = (0.178 if female else 0.205) * widen
    bust = (0.148 if female else 0.162) * widen
    return {
        "width": [
            (0.78, hip * 0.82),
            (0.86, hip),
            (0.98, waist),
            (1.08, bust * 0.92),
            (1.16, bust),
            (1.23, bust * 0.90),
            (1.305, shoulder),
            (1.36, 0.078 * widen),
            (1.44, 0.052 * (1.04 if thick else 1.0)),
        ],
        "front": [
            (0.78, -0.072),
            (0.90, -0.078),
            (1.02, -0.074),
            (1.16, -0.086 if female else -0.078),
            (1.28, -0.064),
            (1.44, -0.042),
        ],
        "back": [
            (0.78, 0.085),
            (0.90, 0.098 if female else 0.088),
            (1.05, 0.078),
            (1.20, 0.084),
            (1.44, 0.046),
        ],
    }


def chest_push(sex: str, build: str, x: float, z: float, frontness: float) -> tuple[float, float]:
    """Forward chest volume. Female is rounder; male is a wider, flatter pair of pecs."""
    thick = 1.2 if build == "thick" else 1.0
    if frontness < 0.35:
        return 0.0, 0.0
    if sex == "female":
        lobe = math.exp(-(((abs(x) - 0.052) / 0.042) ** 2) - (((z - 1.16) / 0.055) ** 2))
        valley = math.exp(-((x / 0.018) ** 2) - (((z - 1.16) / 0.05) ** 2))
        forward = (0.034 * lobe - 0.012 * valley) * thick * frontness
    else:
        lobe = math.exp(-(((abs(x) - 0.068) / 0.055) ** 2) - (((z - 1.20) / 0.05) ** 2))
        forward = 0.022 * lobe * thick * frontness
    outward = math.copysign(forward * 0.35, x) if x else 0.0
    return forward, outward


def build_torso(name: str, sex: str, build: str, segments: int, rings: int) -> bpy.types.Object:
    mesh = bpy.data.meshes.new(name)
    bm = bmesh.new()
    keys = profile(sex, build)
    z0, z1 = keys["width"][0][0], keys["width"][-1][0]
    rows: list[list[bmesh.types.BMVert]] = []
    for i in range(rings):
        z = z0 + (z1 - z0) * i / (rings - 1)
        half_w = sample(keys["width"], z)
        front = sample(keys["front"], z)
        back = sample(keys["back"], z)
        center_y = (front + back) * 0.5
        span = max(1e-4, back - front)
        row = []
        for j in range(segments):
            angle = j / segments * math.tau
            s = math.sin(angle)  # +1 is the front (-Y)
            blend = smoothstep(-1.0, 1.0, s)
            ry = (back - center_y) + ((center_y - front) - (back - center_y)) * blend
            x = math.cos(angle) * half_w
            y = center_y - s * ry
            frontness = max(0.0, min(1.0, (back - y) / span))
            forward, outward = chest_push(sex, build, x, z, frontness)
            y -= forward
            x += outward
            # Clavicle: a low ridge, not a separate piece.
            if frontness > 0.55 and 1.30 < z < 1.39:
                ridge = math.exp(-(((abs(x) - 0.07) / 0.045) ** 2) - (((z - 1.345) / 0.018) ** 2))
                y -= 0.008 * ridge * frontness
            row.append(bm.verts.new((x, y, z)))
        rows.append(row)
    for i in range(rings - 1):
        for j in range(segments):
            j2 = (j + 1) % segments
            bm.faces.new((rows[i][j], rows[i][j2], rows[i + 1][j2], rows[i + 1][j]))
    open_armholes(bm, 0.155 if sex == "female" else 0.175)
    uv_layer = bm.loops.layers.uv.new("UVMap")
    for face in bm.faces:
        for loop in face.loops:
            co = loop.vert.co
            angle = math.atan2(-co.y, co.x)
            loop[uv_layer].uv = ((angle + math.pi) / math.tau, (co.z - z0) / (z1 - z0))
    bm.normal_update()
    front_vert = min(bm.verts, key=lambda vert: vert.co.y)
    if front_vert.normal.y > 0.0:
        bmesh.ops.reverse_faces(bm, faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    for poly in mesh.polygons:
        poly.use_smooth = True
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj["hearth_status"] = "stylized"
    obj["hearth_kind"] = "body"
    obj["hearth_part"] = "torso"
    obj["hearth_sex"] = sex
    obj["hearth_build"] = build
    obj["hearth_faces"] = "-Y"
    obj["hearth_note"] = (
        "One continuous torso: chest, waist, and hips. Open neck, armholes, and hip base. "
        "Original mesh, not an EA asset."
    )
    return obj


def open_armholes(bm: bmesh.types.BMesh, reach: float) -> None:
    """Open the side under each shoulder. The shoulder slope stays on this same surface."""
    doomed = []
    for face in bm.faces:
        center = face.calc_center_median()
        if not 1.18 < center.z < 1.30:
            continue
        for side in (-1.0, 1.0):
            dx = (center.x - side * reach) / 0.05
            dy = center.y / 0.04
            dz = (center.z - 1.25) / 0.048
            if dx * dx + dy * dy + dz * dz < 1.0 and center.x * side > 0.08:
                doomed.append(face)
                break
    if doomed:
        bmesh.ops.delete(bm, geom=doomed, context="FACES")


def skin_material() -> bpy.types.Material:
    mat = bpy.data.materials.new("Skin")
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = hex_color("#e4b89a")
    bsdf.inputs["Roughness"].default_value = 0.5
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.3
    mat["hearth_status"] = "stylized"
    return mat


def subdivide(obj: bpy.types.Object, levels: int) -> None:
    if levels <= 0:
        return
    obj.data.use_auto_smooth = True
    obj.data.auto_smooth_angle = math.radians(70.0)
    mod = obj.modifiers.new("Subsurf", "SUBSURF")
    mod.levels = levels
    mod.render_levels = levels
    mod.boundary_smooth = "ALL"
    bpy.context.view_layer.objects.active = obj
    depsgraph = bpy.context.evaluated_depsgraph_get()
    baked = bpy.data.meshes.new_from_object(obj.evaluated_get(depsgraph), depsgraph=depsgraph)
    old = obj.data
    obj.modifiers.clear()
    obj.data = baked
    if old.users == 0:
        bpy.data.meshes.remove(old)
    for poly in obj.data.polygons:
        poly.use_smooth = True


def aim(obj: bpy.types.Object, look: mathutils.Vector, eye: mathutils.Vector) -> None:
    obj.location = eye
    obj.rotation_euler = (look - eye).to_track_quat("-Z", "Y").to_euler()


def studio(objs: list[bpy.types.Object]) -> None:
    scene = bpy.context.scene
    world = bpy.data.worlds.new("Studio")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes["Background"]
    bg.inputs["Color"].default_value = (0.94, 0.93, 0.92, 1.0)
    bg.inputs["Strength"].default_value = 0.4
    look = mathutils.Vector((0.0, 0.0, 1.12))
    key = bpy.data.lights.new("key", "AREA")
    key.energy = 160
    key.size = 1.6
    key.color = (1.0, 0.97, 0.94)
    key_obj = bpy.data.objects.new("key", key)
    bpy.context.collection.objects.link(key_obj)
    aim(key_obj, look, look + mathutils.Vector((-0.9, -2.6, 1.4)))
    fill = bpy.data.lights.new("fill", "AREA")
    fill.energy = 80
    fill.size = 2.2
    fill_obj = bpy.data.objects.new("fill", fill)
    bpy.context.collection.objects.link(fill_obj)
    aim(fill_obj, look, look + mathutils.Vector((1.4, -2.4, 0.5)))
    floor_mesh = bpy.data.meshes.new("floor")
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=6.0)
    bm.to_mesh(floor_mesh)
    bm.free()
    floor = bpy.data.objects.new("floor", floor_mesh)
    floor.location = (0.0, 0.0, 0.70)
    mat = bpy.data.materials.new("Floor")
    mat.use_nodes = True
    mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.965, 0.96, 0.95, 1.0)
    mat.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.92
    floor.data.materials.append(mat)
    bpy.context.collection.objects.link(floor)
    for obj in objs:
        curve = bpy.data.curves.new(obj.name + "_label", "FONT")
        curve.body = obj.name.replace("_", " ")
        curve.size = 0.04
        curve.align_x = "CENTER"
        label = bpy.data.objects.new(obj.name + "_label", curve)
        label.location = (obj.location.x, -0.22, 0.72)
        label.rotation_euler = (math.radians(90.0), 0.0, 0.0)
        bpy.context.collection.objects.link(label)


def frame_front(objs: list[bpy.types.Object]) -> None:
    scene = bpy.context.scene
    cam_data = bpy.data.cameras.new("camera")
    cam_data.lens = 50
    cam_data.sensor_width = 36
    cam = bpy.data.objects.new("camera", cam_data)
    bpy.context.collection.objects.link(cam)
    scene.camera = cam
    bpy.context.view_layer.update()
    center = mathutils.Vector((0.0, 0.0, 1.12))
    # Wide enough for four torsos spaced across the frame.
    aim(cam, center, mathutils.Vector((0.0, -4.35, 1.12)))


def render(path: str, samples: int, width: int, height: int) -> None:
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = samples
    scene.cycles.use_adaptive_sampling = True
    scene.cycles.adaptive_threshold = 0.03
    scene.cycles.use_denoising = True
    scene.cycles.denoiser = "OPENIMAGEDENOISE"
    scene.cycles.max_bounces = 3
    scene.render.resolution_x = width
    scene.render.resolution_y = height
    scene.render.filepath = path
    scene.render.image_settings.file_format = "PNG"
    try:
        scene.view_settings.view_transform = "AgX"
        scene.view_settings.look = "AgX - Base Contrast"
        scene.view_settings.exposure = -0.15
    except TypeError:
        scene.view_settings.view_transform = "Filmic"
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.render.render(write_still=True)


def export_glb(objs: list[bpy.types.Object], path: str) -> None:
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    for obj in objs:
        obj.location = (0.0, 0.0, 0.0)
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.gltf(
        filepath=path,
        export_format="GLB",
        use_selection=True,
        export_apply=True,
        export_extras=True,
        export_yup=True,
        export_materials="EXPORT",
    )


def main() -> None:
    args = argv_after_dd()
    preview = "--preview" in args
    frame = args[args.index("--frame") + 1] if "--frame" in args else None
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.unit_settings.system = "METRIC"
    import addon_utils

    addon_utils.enable("io_scene_gltf2")
    segments = 64 if preview else 96
    rings = 48 if preview else 80
    levels = 0 if preview else 2
    skin = skin_material()
    torsos = []
    for name in ORDER:
        sex, build = name.split("_")
        obj = build_torso(name, sex, build, segments, rings)
        subdivide(obj, levels)
        obj.data.materials.append(skin)
        torsos.append(obj)
        print(name, "verts", len(obj.data.vertices))
    spacing = 0.78
    start = -spacing * (len(torsos) - 1) / 2.0
    for index, obj in enumerate(torsos):
        obj.location.x = start + index * spacing
    if frame:
        studio(torsos)
        frame_front(torsos)
        render(frame, 18 if preview else 48, 1500 if preview else 1800, 860 if preview else 980)
        print("CHEST_FRAME", frame)
    if not preview:
        export_glb(torsos, GLB_PATH)
        print("CHEST_GLB", GLB_PATH)


if __name__ == "__main__":
    main()
