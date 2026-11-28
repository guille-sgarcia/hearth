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
    """Front-view half width, plus front and back depth. Thick is visibly heavier."""
    female = sex == "female"
    thick = build == "thick"
    if female and not thick:
        waist, hip, shoulder, bust, depth = 0.108, 0.168, 0.162, 0.142, 1.0
    elif female and thick:
        waist, hip, shoulder, bust, depth = 0.158, 0.218, 0.198, 0.188, 1.28
    elif not thick:
        waist, hip, shoulder, bust, depth = 0.128, 0.150, 0.214, 0.168, 1.05
    else:
        waist, hip, shoulder, bust, depth = 0.178, 0.198, 0.262, 0.220, 1.32
    return {
        "width": [
            (0.78, hip * 0.86),
            (0.87, hip),
            (0.99, waist),
            (1.08, bust * 0.94),
            (1.16, bust),
            (1.24, shoulder * 0.90),
            (1.30, shoulder),
            (1.36, shoulder * 0.50),
            (1.44, 0.050 * (1.08 if thick else 1.0)),
        ],
        "front": [
            (0.78, -0.070 * depth),
            (0.90, -0.078 * depth),
            (1.00, -0.072 * depth),
            (1.16, (-0.090 if female else -0.080) * depth),
            (1.28, -0.062 * depth),
            (1.44, -0.040 * depth),
        ],
        "back": [
            (0.78, 0.082 * depth),
            (0.90, (0.102 if female else 0.090) * depth),
            (1.02, 0.074 * depth),
            (1.18, 0.086 * depth),
            (1.44, 0.044 * depth),
        ],
        "shoulder": shoulder,
    }


def chest_push(sex: str, build: str, x: float, z: float, frontness: float) -> tuple[float, float]:
    """Forward chest volume. Female is rounder; male is a wider, flatter pair of pecs."""
    thick = 1.45 if build == "thick" else 1.0
    if frontness < 0.35:
        return 0.0, 0.0
    if sex == "female":
        lobe = math.exp(-(((abs(x) - 0.055) / 0.046) ** 2) - (((z - 1.155) / 0.052) ** 2))
        valley = math.exp(-((x / 0.016) ** 2) - (((z - 1.155) / 0.048) ** 2))
        forward = (0.040 * lobe - 0.014 * valley) * thick * frontness
    else:
        lobe = math.exp(-(((abs(x) - 0.072) / 0.058) ** 2) - (((z - 1.195) / 0.048) ** 2))
        forward = 0.026 * lobe * thick * frontness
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
            # Collarbone, from the notch out toward each shoulder.
            if frontness > 0.45 and 1.30 < z < 1.40:
                ridge = math.exp(-(((abs(x) - half_w * 0.42) / 0.055) ** 2) - (((z - 1.348) / 0.014) ** 2))
                hollow = math.exp(-(((abs(x) - half_w * 0.22) / 0.032) ** 2) - (((z - 1.372) / 0.012) ** 2))
                y -= 0.016 * ridge * frontness
                y += 0.008 * hollow * frontness
            # Ribcage: the thoracic box, then three grooves that catch the key light.
            if 1.02 < z < 1.20 and frontness > 0.3:
                cage = math.exp(-(((z - 1.10) / 0.055) ** 2))
                along = abs(x) / max(half_w, 1e-4)
                wall = math.exp(-(((along - 0.72) / 0.18) ** 2))
                if x:
                    x += math.copysign(0.012 * cage * wall * frontness, x)
                y -= 0.007 * cage * wall * frontness
            if 0.35 < frontness < 0.95 and 1.02 < z < 1.18 and abs(x) > 0.015:
                along = abs(x) / max(half_w, 1e-4)
                for rib_z in (1.045, 1.085, 1.125):
                    groove = math.exp(-(((z - rib_z) / 0.013) ** 2) - (((along - 0.46) / 0.30) ** 2))
                    y += 0.013 * groove * frontness
            # Navel, just above the waist.
            navel = math.exp(-((x / 0.014) ** 2) - (((z - 1.005) / 0.014) ** 2))
            if frontness > 0.55:
                y += 0.014 * navel * frontness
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


def cut_armholes(obj: bpy.types.Object, shoulder: float) -> None:
    """Open a circle on each shoulder. The cut happens after subdivision, so the rim is dense."""
    radius = max(0.032, min(0.042, shoulder * 0.15))
    height = 1.245
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.faces.ensure_lookup_table()
    doomed: list[bmesh.types.BMFace] = []
    for side in (-1.0, 1.0):
        center = mathutils.Vector((side * shoulder * 0.64, -0.02, height))
        normal = mathutils.Vector((side * 0.34, -0.88, -0.22)).normalized()
        for face in bm.faces:
            point = face.calc_center_median()
            if point.x * side < 0.03:
                continue
            delta = point - center
            along = abs(delta.dot(normal))
            planar = (delta - normal * delta.dot(normal)).length
            if planar < radius and along < 0.16:
                doomed.append(face)
    if doomed:
        bmesh.ops.delete(bm, geom=doomed, context="FACES")
    bm.verts.ensure_lookup_table()
    seen: set[bmesh.types.BMVert] = set()
    islands: list[list[bmesh.types.BMVert]] = []
    for vert in bm.verts:
        if vert in seen:
            continue
        stack = [vert]
        seen.add(vert)
        island = [vert]
        while stack:
            current = stack.pop()
            for edge in current.link_edges:
                other = edge.other_vert(current)
                if other not in seen:
                    seen.add(other)
                    stack.append(other)
                    island.append(other)
        islands.append(island)
    if len(islands) > 1:
        islands.sort(key=len)
        junk = [vert for island in islands[:-1] for vert in island]
        bmesh.ops.delete(bm, geom=junk, context="VERTS")
    bm.to_mesh(obj.data)
    bm.free()
    for poly in obj.data.polygons:
        poly.use_smooth = True
    round_armhole_rims(obj)


def _boundary_loops(bm: bmesh.types.BMesh) -> list[list[bmesh.types.BMVert]]:
    unused = {edge for edge in bm.edges if edge.is_boundary}
    loops = []
    while unused:
        edge = next(iter(unused))
        unused.remove(edge)
        start = edge.verts[0]
        vert = edge.verts[1]
        prev = edge
        loop = [start]
        while vert != start and len(loop) < 10000:
            loop.append(vert)
            nxt = None
            for link in vert.link_edges:
                if link.is_boundary and link is not prev and link in unused:
                    nxt = link
                    break
            if nxt is None:
                break
            unused.remove(nxt)
            prev = nxt
            vert = nxt.other_vert(vert)
        if len(loop) >= 10:
            loops.append(loop)
    return loops


def round_armhole_rims(obj: bpy.types.Object) -> None:
    """Pull each armhole rim onto a circle without lifting it off the surface."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.edges.ensure_lookup_table()
    bm.verts.ensure_lookup_table()
    for loop in _boundary_loops(bm):
        center = sum((vert.co for vert in loop), mathutils.Vector()) / len(loop)
        if not (1.08 < center.z < 1.38 and abs(center.x) > 0.04):
            continue
        normal = mathutils.Vector()
        count = len(loop)
        for index, vert in enumerate(loop):
            nxt = loop[(index + 1) % count].co
            co = vert.co
            normal.x += (co.y - nxt.y) * (co.z + nxt.z)
            normal.y += (co.z - nxt.z) * (co.x + nxt.x)
            normal.z += (co.x - nxt.x) * (co.y + nxt.y)
        if normal.length < 1e-8:
            continue
        normal.normalize()
        planar = []
        for vert in loop:
            delta = vert.co - center
            planar.append(delta - normal * delta.dot(normal))
        radius = sum(item.length for item in planar) / count
        if radius < 0.02 or radius > 0.08:
            continue
        spread = max(abs(item.length - radius) for item in planar)
        if spread > radius * 0.55:
            continue
        for vert, flat in zip(loop, planar):
            if flat.length < 1e-6:
                continue
            along = (vert.co - center).dot(normal)
            target = center + flat.normalized() * radius + normal * along
            delta = target - vert.co
            if delta.length > 0.006:
                vert.co += delta.normalized() * 0.006
            else:
                vert.co = target
        ring = set()
        for vert in loop:
            for edge in vert.link_edges:
                other = edge.other_vert(vert)
                if other not in loop:
                    ring.add(other)
        if ring:
            bmesh.ops.smooth_vert(
                bm,
                verts=list(ring),
                factor=0.35,
                use_axis_x=True,
                use_axis_y=True,
                use_axis_z=True,
            )
    bm.to_mesh(obj.data)
    bm.free()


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
    key.energy = 180
    key.size = 1.05
    key.color = (1.0, 0.97, 0.94)
    key_obj = bpy.data.objects.new("key", key)
    bpy.context.collection.objects.link(key_obj)
    aim(key_obj, look, look + mathutils.Vector((-0.9, -2.6, 1.4)))
    fill = bpy.data.lights.new("fill", "AREA")
    fill.energy = 45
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
        # Cut after subdivision so the rim is a dense circle, not a scalloped edge.
        cut_armholes(obj, profile(sex, build)["shoulder"])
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
