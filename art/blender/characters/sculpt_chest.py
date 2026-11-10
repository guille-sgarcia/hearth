"""Original high-poly chest for a Hearth character.

Blender Z-up. The figure faces -Y and stands with its root at the origin.
This is an open torso: a waist ring for the hips, a chest, sloping
shoulders, and a neck that stays open. No arms or head.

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

# Open ends in character space. The waist ring matches the hip yoke
# (about 0.15 m across, just under z = 1). The neck stays open for a head.
Z_WAIST = 0.970
Z_TOP = 1.505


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


def bell(z: float, center: float, sigma: float) -> float:
    u = (z - center) / sigma
    return math.exp(-0.5 * u * u)


def section(z: float) -> tuple[float, float, float]:
    """Half-width, front Y, back Y. One shoulder bell and one chest curve."""
    neck = smoothstep(1.34, 1.48, z)
    rise = smoothstep(Z_WAIST, 1.16, z)
    width = (0.130 + 0.014 * rise + 0.046 * bell(z, 1.292, 0.060)) * (1.0 - neck) + 0.048 * neck
    front = (-0.084 - 0.006 * rise - 0.040 * bell(z, 1.178, 0.062)) * (1.0 - neck) + (-0.038) * neck
    back = (0.078 + 0.010 * bell(z, 1.22, 0.16)) * (1.0 - neck) + 0.042 * neck
    return width, front, back


def build_chest(segments: int, rings: int) -> bpy.types.Object:
    mesh = bpy.data.meshes.new("chest")
    bm = bmesh.new()
    z0, z1 = Z_WAIST, Z_TOP
    rows: list[list[bmesh.types.BMVert]] = []
    for i in range(rings):
        t = i / (rings - 1)
        z = z0 + (z1 - z0) * t
        half_w, front, back = section(z)
        center_y = (front + back) * 0.5
        ry_front = center_y - front
        ry_back = back - center_y
        # A shallow pair of volumes on the front. Wide enough that they
        # stay part of the chest instead of two lumps.
        chest = bell(z, 1.188, 0.058)
        row = []
        for j in range(segments):
            angle = j / segments * math.tau
            s = math.sin(angle)
            blend = smoothstep(-1.0, 1.0, s)
            ry = ry_back + (ry_front - ry_back) * blend
            x = math.cos(angle) * half_w
            y = center_y - s * ry
            if s > 0.15:
                lobe = math.exp(-(((abs(x) - 0.058) / 0.075) ** 2))
                valley = math.exp(-((x / 0.032) ** 2))
                y -= 0.016 * chest * lobe * s
                y += 0.008 * chest * valley * s
            row.append(bm.verts.new((x, y, z)))
        rows.append(row)

    for i in range(rings - 1):
        for j in range(segments):
            j2 = (j + 1) % segments
            bm.faces.new((rows[i][j], rows[i][j2], rows[i + 1][j2], rows[i + 1][j]))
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
    mod.boundary_smooth = "ALL"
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
    obj["hearth_waist_z"] = Z_WAIST
    obj["hearth_neck_z"] = Z_TOP
    obj["hearth_note"] = (
        "Original open torso. Waist ring meets the hips, neck stays open, "
        "shoulders are one smooth slope. Not an EA asset."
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
    floor.location = (0.0, 0.0, 0.90)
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
