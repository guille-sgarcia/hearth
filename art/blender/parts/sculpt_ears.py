"""Sculpt an original high-poly ear pair for a Hearth character.

The mesh is procedural. It does not import or trace any EA asset. Both ears
are built in the character's head space: the same space as the ``head`` empty
in ``person.glb``. The outer helix and the crus of the helix sit on the skull.
``public/models/person.glb`` is never written.

Run:
  blender --background --python art/blender/parts/sculpt_ears.py
"""

from __future__ import annotations

import math
import os
import sys

import bmesh
import bpy
import mathutils

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
OUT_GLB = os.path.join(ROOT, "public", "models", "parts", "ears.glb")
PREVIEW = os.environ.get(
    "HEARTH_EAR_PREVIEW",
    "/cursor/stores/bc-0809c7d1-2fce-4d79-8b0b-aa14e1490bae/media/parts/ears.png",
)
DRAFT = os.environ.get("HEARTH_EAR_DRAFT") == "1"

SKIN = (0.87843, 0.65882, 0.50980, 1.0)  # #e0a882, the character Skin slot


def smoothstep(a: float, b: float, x: float) -> float:
    if a == b:
        return 1.0 if x >= b else 0.0
    t = max(0.0, min(1.0, (x - a) / (b - a)))
    return t * t * (3.0 - 2.0 * t)


def sculpt_head(bm: bmesh.types.BMesh) -> None:
    """Same head shell as the character, used only to seat and preview the ears."""
    bmesh.ops.create_uvsphere(bm, u_segments=48, v_segments=36, radius=1.0)
    for vert in bm.verts:
        x, y, z = vert.co.x, vert.co.y, vert.co.z
        cheek = 0.78 + 0.22 * max(0.0, 1.0 - abs(z - 0.05) * 1.4)
        x *= 0.9 * cheek
        y *= 0.84
        z = z * 1.15 - 0.04
        if z < -0.55:
            z = -0.55 + (z + 0.55) * 0.55
            x *= 0.82
        vert.co.x, vert.co.y, vert.co.z = x, y, z
    for vert in bm.verts:
        x, y, z = vert.co.x, vert.co.y, vert.co.z
        front = max(0.0, min(1.0, -y * 1.3))
        nose = math.exp(-((x / 0.11) ** 2) - (((z - 0.02) / 0.2) ** 2))
        bridge = math.exp(-((x / 0.05) ** 2) - (((z - 0.08) / 0.16) ** 2))
        vert.co.y -= (nose * 0.24 + bridge * 0.3) * front
        for sx in (-0.34, 0.34):
            socket = math.exp(-(((x - sx) / 0.18) ** 2) - (((z - 0.11) / 0.11) ** 2))
            well = math.exp(-(((x - sx) / 0.08) ** 2) - (((z - 0.1) / 0.06) ** 2))
            vert.co.y += (socket * 0.16 + well * 0.1) * front
        brow = math.exp(-((abs(x) - 0.32) ** 2) / 0.04 - ((z - 0.28) / 0.08) ** 2)
        vert.co.y -= brow * 0.06 * front
        lip = math.exp(-((x / 0.22) ** 2) - (((z + 0.28) / 0.07) ** 2))
        vert.co.y -= lip * 0.12 * front
        chin = math.exp(-((x / 0.16) ** 2) - (((z + 0.52) / 0.12) ** 2))
        vert.co.y -= chin * 0.08
        vert.co.z -= chin * 0.04
        for nx in (-0.08, 0.08):
            nostril = math.exp(-(((x - nx) / 0.045) ** 2) - (((z + 0.02) / 0.04) ** 2))
            vert.co.y += nostril * 0.05 * front
    bmesh.ops.scale(bm, vec=(0.132, 0.132, 0.132), verts=list(bm.verts))


def new_mesh(name: str, build) -> bpy.types.Object:
    mesh = bpy.data.meshes.new(name)
    bm = bmesh.new()
    build(bm)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    for poly in mesh.polygons:
        poly.use_smooth = True
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def skin_material() -> bpy.types.Material:
    mat = bpy.data.materials.new("Skin")
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = SKIN
    bsdf.inputs["Roughness"].default_value = 0.5
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.28
    if "Subsurface Weight" in bsdf.inputs:
        bsdf.inputs["Subsurface Weight"].default_value = 0.07
    if "Subsurface Scale" in bsdf.inputs:
        bsdf.inputs["Subsurface Scale"].default_value = 0.01
    if "Subsurface Radius" in bsdf.inputs:
        bsdf.inputs["Subsurface Radius"].default_value = (1.0, 0.45, 0.32)
    if "Emission Color" in bsdf.inputs:
        bsdf.inputs["Emission Color"].default_value = SKIN
    if "Emission Strength" in bsdf.inputs:
        bsdf.inputs["Emission Strength"].default_value = 0.0
    if "Subsurface Weight" in bsdf.inputs:
        bsdf.inputs["Subsurface Weight"].default_value = 0.04
    mat["hearth_status"] = "stylized"
    return mat


def solid_material(name: str, color: tuple[float, float, float, float], roughness: float) -> bpy.types.Material:
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = color
    bsdf.inputs["Roughness"].default_value = roughness
    return mat


def look_at(obj: bpy.types.Object, target: mathutils.Vector) -> None:
    direction = target - obj.location
    obj.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()


def closest_on_skull(skull: bpy.types.Object, co: mathutils.Vector):
    local = skull.matrix_world.inverted() @ co
    hit, loc, normal, _index = skull.closest_point_on_mesh(local)
    if not hit:
        return co, mathutils.Vector((1.0, 0.0, 0.0))
    world = skull.matrix_world @ loc
    normal_w = (skull.matrix_world.to_3x3() @ normal).normalized()
    return world, normal_w


def find_seat(skull: bpy.types.Object) -> tuple[mathutils.Vector, mathutils.Vector]:
    """Side of the head, just behind the cheek and a little below the eyes."""
    best = None
    for y in (0.008, 0.018, 0.028):
        for z in (-0.006, 0.004, 0.014):
            seed = mathutils.Vector((0.45, y, z))
            point, normal = closest_on_skull(skull, seed)
            if normal.x < 0.65:
                continue
            score = normal.x - abs(point.z - 0.008) * 2.0 - abs(point.y - 0.016) * 1.5
            if best is None or score > best[0]:
                best = (score, point, normal)
    if best is None:
        raise RuntimeError("could not find an ear seat on the head")
    return best[1], best[2]


def ear_frame(normal: mathutils.Vector):
    """Tangent frame. Local X=0 stays on the skull; protrusion flares forward."""
    up = mathutils.Vector((0.0, 0.0, 1.0))
    posterior = up.cross(normal)
    # Tilt fails if posterior is degenerate; the seat normal is lateral, so this is safe.
    posterior.normalize()
    tilt = math.radians(13.0)
    up = (up + posterior * math.sin(tilt)).normalized()
    up = (up - normal * up.dot(normal)).normalized()
    posterior = up.cross(normal).normalized()
    up = normal.cross(posterior).normalized()
    anterior = -posterior
    flare = math.radians(8.0)
    lateral = (normal * math.cos(flare) + anterior * math.sin(flare)).normalized()
    return lateral, posterior, up


def _ellipsoid(bm: bmesh.types.BMesh, center, radii, segments: int = 28) -> None:
    res = bmesh.ops.create_uvsphere(bm, u_segments=segments, v_segments=max(16, segments // 2), radius=1.0)
    for vert in res["verts"]:
        vert.co.x = vert.co.x * radii[0] + center[0]
        vert.co.y = vert.co.y * radii[1] + center[1]
        vert.co.z = vert.co.z * radii[2] + center[2]


def _tube(bm: bmesh.types.BMesh, points, radii, segments: int = 16) -> None:
    pts = [mathutils.Vector(p) for p in points]
    rings = []
    for i, point in enumerate(pts):
        if i == 0:
            tangent = (pts[1] - pts[0]).normalized()
        elif i == len(pts) - 1:
            tangent = (pts[-1] - pts[-2]).normalized()
        else:
            tangent = (pts[i + 1] - pts[i - 1]).normalized()
        guide = mathutils.Vector((1.0, 0.0, 0.0))
        if abs(tangent.dot(guide)) > 0.85:
            guide = mathutils.Vector((0.0, 0.0, 1.0))
        side = tangent.cross(guide).normalized()
        guide = side.cross(tangent).normalized()
        radius = radii[i] if isinstance(radii, (list, tuple)) else radii
        ring = []
        for s in range(segments):
            ang = (s / segments) * math.tau
            ring.append(bm.verts.new(point + (side * math.cos(ang) + guide * math.sin(ang)) * radius))
        rings.append(ring)
    for i in range(len(rings) - 1):
        for s in range(segments):
            nxt = (s + 1) % segments
            bm.faces.new((rings[i][s], rings[i][nxt], rings[i + 1][nxt], rings[i + 1][s]))
    bm.faces.new(tuple(rings[0]))
    bm.faces.new(tuple(reversed(rings[-1])))


def _local_ear(bm: bmesh.types.BMesh) -> None:
    """One fused volume. The helix is a round rim whose crus starts on the skull."""
    # Floor of the bowl, lying on the head. The crus of the helix grows out of this.
    _ellipsoid(bm, (0.0028, -0.001, 0.002), (0.0032, 0.011, 0.014), 24)
    # Pinna, overlapping the floor and the inner half of the helix.
    _ellipsoid(bm, (0.0064, 0.001, 0.003), (0.0056, 0.014, 0.024), 36)
    helix = []
    radii = []
    for i in range(22):
        t = i / 21.0
        ang = math.pi * (-0.35 + 1.25 * t)
        y = math.sin(ang) * 0.0125 - 0.001
        z = math.cos(ang) * 0.022 + 0.001
        arch = math.sin(t * math.pi)
        # The crus stays buried in the floor. The arch stands off, then settles into the lobe.
        x = 0.0042 + 0.0062 * arch
        if t < 0.22:
            x = 0.0026 + t * 0.028
        helix.append((x, y, z))
        radii.append(0.0038 + 0.0012 * arch)
    _tube(bm, helix, radii, 18)
    _tube(
        bm,
        [(0.0072, 0.006, -0.006), (0.0088, 0.003, 0.006), (0.0082, -0.001, 0.014)],
        0.0030,
        14,
    )
    # Lobe overlaps the lower helix and the pinna so it reads as one soft lobule.
    _ellipsoid(bm, (0.0066, 0.001, -0.013), (0.0052, 0.0090, 0.0075), 28)
    _ellipsoid(bm, (0.0060, -0.008, 0.001), (0.0032, 0.0036, 0.0055), 16)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))


def finish_ear(obj, origin, lateral, posterior, up, skull) -> None:
    """Fuse the ear volume, then seat the helix root on the skull."""
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    remesh = obj.modifiers.new("Remesh", "REMESH")
    remesh.mode = "VOXEL"
    remesh.voxel_size = 0.00055
    remesh.adaptivity = 0.0
    remesh.use_smooth_shade = True
    bpy.ops.object.modifier_apply(modifier="Remesh")
    smooth = obj.modifiers.new("Smooth", "SMOOTH")
    smooth.factor = 0.28
    smooth.iterations = 1
    bpy.ops.object.modifier_apply(modifier="Smooth")

    bm = bmesh.new()
    bm.from_mesh(obj.data)
    for vert in bm.verts:
        local = vert.co.copy()
        world = origin + lateral * local.x + posterior * local.y + up * local.z
        if local.x < 0.004:
            hit, normal = closest_on_skull(skull, world)
            gap = (world - hit).dot(normal)
            weight = smoothstep(0.004, 0.0, local.x)
            world = world - normal * (gap + 0.0013) * weight
        vert.co = world
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.normal_update()
    probe = mathutils.Vector((0.0, 0.0, 0.0))
    for face in bm.faces:
        center = face.calc_center_median()
        if center.x > origin.x + 0.01:
            probe += face.normal
            break
    if probe.dot(lateral) < 0.0:
        bmesh.ops.reverse_faces(bm, faces=list(bm.faces))
    layer = bm.loops.layers.uv.new("UVMap") if "UVMap" not in bm.loops.layers.uv else bm.loops.layers.uv["UVMap"]
    for face in bm.faces:
        for loop in face.loops:
            loop[layer].uv = (loop.vert.co.y * 8.0, loop.vert.co.z * 8.0)
    bm.to_mesh(obj.data)
    bm.free()
    for poly in obj.data.polygons:
        poly.use_smooth = True


def mirror_x(src: bpy.types.Object, name: str) -> bpy.types.Object:
    mesh = bpy.data.meshes.new(name)
    bm = bmesh.new()
    bm.from_mesh(src.data)
    for vert in bm.verts:
        vert.co.x *= -1.0
    bmesh.ops.reverse_faces(bm, faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    for poly in mesh.polygons:
        poly.use_smooth = True
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    obj.data.materials.append(src.data.materials[0])
    return obj


def mark(obj: bpy.types.Object, **extra: object) -> None:
    obj["hearth_status"] = "stylized"
    obj["hearth_part"] = "ears"
    obj["hearth_space"] = "head"
    obj["hearth_note"] = (
        "Original stylized ear. The helix rim and the crus of the helix sit on the head."
    )
    for key, value in extra.items():
        obj[key] = value


def clearance_report(obj: bpy.types.Object, skull: bpy.types.Object) -> None:
    mesh = obj.data
    gaps = []
    xs, ys, zs = [], [], []
    for vert in mesh.vertices:
        co = obj.matrix_world @ vert.co
        hit, normal = closest_on_skull(skull, co)
        gaps.append((co - hit).dot(normal))
        xs.append(co.x)
        ys.append(co.y)
        zs.append(co.z)
    gaps.sort()
    print(
        f"{obj.name} gap min={gaps[0]:.4f} med={gaps[len(gaps)//2]:.4f} max={gaps[-1]:.4f}"
        f"  bbox x={min(xs):.3f}..{max(xs):.3f} y={min(ys):.3f}..{max(ys):.3f} z={min(zs):.3f}..{max(zs):.3f}"
        f"  verts={len(mesh.vertices)} tris={sum(len(p.vertices) - 2 for p in mesh.polygons)}"
    )


def add_light(name: str, location, energy: float, size: float, target) -> None:
    light = bpy.data.lights.new(name, "AREA")
    light.energy = energy
    light.size = size
    light.color = (1.0, 0.96, 0.92)
    obj = bpy.data.objects.new(name, light)
    bpy.context.scene.collection.objects.link(obj)
    obj.location = location
    look_at(obj, target)


def render_to(path: str, location, target, lens: float, ortho: float | None, hide=()) -> None:
    scene = bpy.context.scene
    cam = scene.camera
    cam.location = location
    look_at(cam, target)
    cam.data.lens = lens
    cam.data.type = "ORTHO" if ortho else "PERSP"
    if ortho:
        cam.data.ortho_scale = ortho
    hidden = []
    for obj in hide:
        if not obj.hide_render:
            obj.hide_render = True
            hidden.append(obj)
    scene.render.filepath = path
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.render.render(write_still=True)
    for obj in hidden:
        obj.hide_render = False
    print("wrote", path)


def preview_eyes(skin_parent, white, iris, pupil) -> None:
    """Render-only eyes so the preview head reads as the character. Not exported."""
    for side, x in (("l", -0.048), ("r", 0.048)):
        for name, radius, loc, mat in (
            (f"preview_white_{side}", 0.036, (x, -0.086, 0.034), white),
            (f"preview_iris_{side}", 0.016, (x, -0.108, 0.034), iris),
            (f"preview_pupil_{side}", 0.007, (x, -0.118, 0.034), pupil),
        ):
            obj = new_mesh(name, lambda bm, radius=radius: bmesh.ops.create_uvsphere(bm, u_segments=28, v_segments=20, radius=radius))
            obj.location = loc
            obj.data.materials.append(mat)
            obj.hide_select = True


def main() -> None:
    if not OUT_GLB.endswith(os.path.join("parts", "ears.glb")):
        raise RuntimeError(f"refusing to write unexpected path {OUT_GLB}")

    addon_utils = __import__("addon_utils")
    addon_utils.enable("io_scene_gltf2")

    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0

    skin = skin_material()
    skull = new_mesh("preview_head", sculpt_head)
    skull.location = (0.0, 0.0, 0.02)
    skull.data.materials.append(skin)
    skull["hearth_preview"] = 1
    bpy.context.view_layer.objects.active = skull
    skull.select_set(True)
    modifier = skull.modifiers.new("Subsurf", "SUBSURF")
    modifier.levels = 1
    modifier.render_levels = 2
    bpy.ops.object.modifier_apply(modifier="Subsurf")
    skull.select_set(False)

    seat, normal = find_seat(skull)
    # A hair inside the surface so the shared rim hides in the contact.
    origin = seat - normal * 0.0004
    lateral, posterior, up = ear_frame(normal)
    print(f"seat {tuple(round(c, 4) for c in seat)} normal {tuple(round(c, 3) for c in normal)}")

    ear_r = new_mesh("ear_r", _local_ear)
    finish_ear(ear_r, origin, lateral, posterior, up, skull)
    ear_r.data.materials.append(skin)
    mark(ear_r, hearth_kind="body", hearth_side="r")
    ear_l = mirror_x(ear_r, "ear_l")
    mark(ear_l, hearth_kind="body", hearth_side="l")

    root = bpy.data.objects.new("ears", None)
    root.empty_display_type = "PLAIN_AXES"
    root.empty_display_size = 0.05
    bpy.context.scene.collection.objects.link(root)
    mark(root, hearth_kind="part")
    ear_r.parent = root
    ear_l.parent = root

    clearance_report(ear_r, skull)
    tris = sum(len(p.vertices) - 2 for p in ear_r.data.polygons) * 2
    root["hearth_tris"] = tris
    print(f"pair triangles {tris}")

    # Neck is preview-only, matching the character's neck height under the head.
    neck = new_mesh(
        "preview_neck",
        lambda bm: bmesh.ops.create_cone(
            bm, cap_ends=True, cap_tris=False, segments=24, radius1=0.062, radius2=0.078, depth=0.12
        ),
    )
    neck.location = (0.0, 0.0, -0.10)
    neck.data.materials.append(skin)

    white = solid_material("PreviewWhite", (0.97, 0.95, 0.93, 1.0), 0.22)
    iris = solid_material("PreviewIris", (0.239, 0.420, 0.310, 1.0), 0.28)
    pupil = solid_material("PreviewPupil", (0.165, 0.129, 0.110, 1.0), 0.4)
    preview_eyes(skull, white, iris, pupil)

    world = bpy.data.worlds.new("studio")
    scene.world = world
    world.use_nodes = True
    background = world.node_tree.nodes["Background"]
    background.inputs["Color"].default_value = (0.78, 0.76, 0.73, 1.0)
    background.inputs["Strength"].default_value = 0.22

    bpy.context.view_layer.update()
    corners = [ear_r.matrix_world @ mathutils.Vector(corner) for corner in ear_r.bound_box]
    ear_min = mathutils.Vector((min(p.x for p in corners), min(p.y for p in corners), min(p.z for p in corners)))
    ear_max = mathutils.Vector((max(p.x for p in corners), max(p.y for p in corners), max(p.z for p in corners)))
    ear_center = (ear_min + ear_max) * 0.5
    ear_span = max(ear_max.z - ear_min.z, ear_max.y - ear_min.y, 0.06)
    print(f"ear center {tuple(round(c, 4) for c in ear_center)} span {ear_span:.4f}")

    add_light("key", ear_center + mathutils.Vector((0.18, -0.36, 0.18)), 11.0, 0.28, ear_center)
    add_light("fill", ear_center + mathutils.Vector((-0.16, -0.20, 0.06)), 3.5, 0.6, ear_center)
    add_light("rim", ear_center + mathutils.Vector((0.02, 0.24, 0.14)), 6.0, 0.2, ear_center)

    cam_data = bpy.data.cameras.new("camera")
    cam = bpy.data.objects.new("camera", cam_data)
    bpy.context.scene.collection.objects.link(cam)
    scene.camera = cam
    cam.data.clip_start = 0.01
    cam.data.clip_end = 10.0

    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    only_preview = os.environ.get("HEARTH_EAR_ONLY") == "1"
    scene.cycles.samples = 36 if only_preview else (24 if DRAFT else 64)
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 900 if DRAFT else 1400
    scene.render.resolution_y = 1400 if not DRAFT else 900
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = False
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    scene.view_settings.view_transform = "Filmic"
    scene.view_settings.look = "Medium Contrast"
    scene.view_settings.exposure = -0.15

    preview_only = [obj for obj in scene.objects if obj.name.startswith("preview_") or obj.name == "ear_l"]
    if not only_preview:
        render_to(
            "/tmp/ear-side.png",
            ear_center + mathutils.Vector((0.22, -0.02, 0.01)),
            ear_center,
            80,
            ear_span * 1.7,
            hide=preview_only,
        )
        render_to(
            "/tmp/ear-front.png",
            mathutils.Vector((0.0, -0.45, 0.03)),
            mathutils.Vector((0.0, 0.0, 0.02)),
            55,
            0.36,
        )
    render_to(
        PREVIEW,
        ear_center + mathutils.Vector((0.07, -0.12, 0.045)),
        ear_center + mathutils.Vector((-0.02, -0.008, 0.0)),
        52,
        None,
    )

    for obj in scene.objects:
        obj.select_set(False)
    root.select_set(True)
    ear_r.select_set(True)
    ear_l.select_set(True)
    bpy.context.view_layer.objects.active = ear_r
    os.makedirs(os.path.dirname(OUT_GLB), exist_ok=True)
    bpy.ops.export_scene.gltf(
        filepath=OUT_GLB,
        export_format="GLB",
        export_apply=True,
        export_extras=True,
        export_yup=True,
        export_materials="EXPORT",
        use_selection=True,
    )
    print("exported", OUT_GLB, os.path.getsize(OUT_GLB))


if __name__ == "__main__":
    try:
        main()
    except Exception:
        import traceback

        traceback.print_exc()
        sys.exit(1)
