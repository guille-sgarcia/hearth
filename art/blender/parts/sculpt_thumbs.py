"""Sculpt original high-poly thumbs for a Hearth character and export glTF.

The life-sim reference is a smooth, slightly plump thumb: a wide thenar, two
soft segments, a blunt tip, and a short nail. The digit runs toward the
fingers and sits beside the palm. It is not a spike stuck through the palm.

Hand space matches art/blender/build_assets.py. The palm box there is
0.052 x 0.016 x 0.028 at (0, -0.004, -0.006). +X is the character's right,
-Y is palmar, -Z is toward the fingertips. thumb_r and thumb_l are authored
in that same space so each can parent to hand_r or hand_l later.

This file builds the mesh. It does not load or copy any EA asset.

Run:
  blender --background --python art/blender/parts/sculpt_thumbs.py
"""

from __future__ import annotations

import math
import os

import bmesh
import bpy
from mathutils import Quaternion, Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
GLB_PATH = os.path.join(ROOT, "public", "models", "parts", "thumbs.glb")
PNG_PATH = "/cursor/stores/bc-0809c7d1-2fce-4d79-8b0b-aa14e1490bae/media/parts/thumbs.png"

# Palm volume the thumbs must stay outside of. Full-size box from build_hand.
PALM_CENTER = Vector((0.0, -0.004, -0.006))
PALM_SIZE = Vector((0.052, 0.016, 0.028))

RADIAL = 72
CAP_STEPS = 16

# Right-hand keys: x lateral (away from the palm), y palmar-negative, z toward the wrist.
# rx is pad-to-nail, ry is side-to-side. The profile only tapers. It does not bead.
KEYS = [
    (0.0368, -0.0152, 0.0050, 0.0074, 0.0082),
    (0.0382, -0.0168, 0.0010, 0.0086, 0.0094),
    (0.0406, -0.0188, -0.0040, 0.0092, 0.0102),
    (0.0412, -0.0204, -0.0085, 0.0084, 0.0092),
    (0.0402, -0.0214, -0.0130, 0.0073, 0.0080),
    (0.0390, -0.0216, -0.0175, 0.0067, 0.0073),
    (0.0380, -0.0210, -0.0220, 0.0065, 0.0070),
    (0.0373, -0.0198, -0.0260, 0.0067, 0.0072),
    (0.0368, -0.0186, -0.0295, 0.0063, 0.0068),
    (0.0364, -0.0176, -0.0326, 0.0059, 0.0063),
    (0.0362, -0.0168, -0.0350, 0.0055, 0.0058),
]


def smoother(a: float, b: float, x: float) -> float:
    if x <= a:
        return 0.0
    if x >= b:
        return 1.0
    t = (x - a) / (b - a)
    return t * t * (3.0 - 2.0 * t)


def refine_keys() -> list[tuple[float, float, float, float, float]]:
    """Subdivide the keys, then relax them so the digit stays one smooth volume."""
    pts = list(KEYS)
    for _ in range(3):
        nxt = []
        for a, b in zip(pts, pts[1:]):
            nxt.append(a)
            nxt.append(tuple((a[i] + b[i]) * 0.5 for i in range(5)))
        nxt.append(pts[-1])
        pts = nxt
    for _ in range(4):
        nxt = [pts[0]]
        for i in range(1, len(pts) - 1):
            nxt.append(tuple(pts[i][k] * 0.5 + pts[i - 1][k] * 0.25 + pts[i + 1][k] * 0.25 for k in range(5)))
        nxt.append(pts[-1])
        pts = nxt
    return pts


def section_point(center: Vector, pad: Vector, side: Vector, rx: float, ry: float, s: float, angle: float) -> Vector:
    """Round section. The distal pad is slightly fuller. The nail bed is slightly flatter."""
    c = math.cos(angle)
    sn = math.sin(angle)
    pulp = smoother(0.58, 0.78, s) * (1.0 - smoother(0.9, 1.0, s)) * max(c, 0.0) * 0.07
    bed = smoother(0.64, 0.76, s) * (1.0 - smoother(0.88, 0.96, s)) * max(-c, 0.0) * 0.05
    return center + pad * (c * rx * (1.0 + pulp - bed)) + side * (sn * ry)


def carry_frames(centers: list[Vector], sign: int) -> tuple[list[Vector], list[Vector], list[Vector]]:
    """Parallel-transport a pad frame so the nail stays on the outer face."""
    tangents: list[Vector] = []
    for i, _center in enumerate(centers):
        if i == 0:
            tangent = centers[1] - centers[0]
        elif i == len(centers) - 1:
            tangent = centers[-1] - centers[-2]
        else:
            tangent = centers[i + 1] - centers[i - 1]
        tangents.append(tangent.normalized() if tangent.length > 1e-8 else Vector((0.0, 0.0, -1.0)))
    desired = Vector((-sign * 0.94, -0.34, 0.0))
    pad = desired - tangents[0] * desired.dot(tangents[0])
    pad.normalize()
    pads: list[Vector] = []
    sides: list[Vector] = []
    for tangent in tangents:
        carried = pad - tangent * pad.dot(tangent)
        if carried.length < 1e-6:
            carried = Vector((0.0, -1.0, 0.0))
            carried = carried - tangent * carried.dot(tangent)
        carried.normalize()
        if pads and carried.dot(pads[-1]) < 0.0:
            carried = -carried
        side = tangent.cross(carried).normalized()
        carried = side.cross(tangent).normalized()
        pads.append(carried)
        sides.append(side)
        pad = carried
    return tangents, pads, sides


def hemisphere(origin: Vector, direction: Vector, pad: Vector, side: Vector, rx: float, ry: float, s: float) -> list[dict]:
    """Rings of a round cap. The last ring is tiny, so the closing fan does not read as a star."""
    reach = max(rx, ry)
    pole = origin + direction * reach
    rings = []
    for step in range(1, CAP_STEPS + 1):
        theta = (step / CAP_STEPS) * math.radians(88.0)
        rings.append(
            {
                "s": s,
                "center": origin + direction * (reach * math.sin(theta)),
                "tangent": direction,
                "pad": pad,
                "side": side,
                "rx": max(rx * math.cos(theta), 1e-4),
                "ry": max(ry * math.cos(theta), 1e-4),
                "pole": pole,
            }
        )
    return rings


def digit_stations(sign: int) -> list[dict]:
    refined = refine_keys()
    centers = [Vector((x * sign, y, z)) for x, y, z, _rx, _ry in refined]
    tangents, pads, sides = carry_frames(centers, sign)
    body = []
    for i, (_x, _y, _z, rx, ry) in enumerate(refined):
        s = i / (len(refined) - 1)
        body.append(
            {
                "s": s,
                "center": centers[i],
                "tangent": tangents[i],
                "pad": pads[i],
                "side": sides[i],
                "rx": rx,
                "ry": ry,
                "body": True,
            }
        )
    root = body[0]
    tip = body[-1]
    root_rings = hemisphere(root["center"], -root["tangent"], root["pad"], root["side"], root["rx"], root["ry"], 0.0)
    tip_rings = hemisphere(tip["center"], tip["tangent"], tip["pad"], tip["side"], tip["rx"], tip["ry"], 1.0)
    root_rings.reverse()
    return root_rings + body + tip_rings


def build_thumb(sign: int) -> bmesh.types.BMesh:
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")
    stations = digit_stations(sign)
    rings: list[list[bmesh.types.BMVert]] = []
    skin_faces: list[bmesh.types.BMFace] = []
    for station in stations:
        ring = []
        for step in range(RADIAL):
            angle = 2.0 * math.pi * step / RADIAL
            co = section_point(station["center"], station["pad"], station["side"], station["rx"], station["ry"], station["s"], angle)
            ring.append(bm.verts.new(co))
        rings.append(ring)
    bm.verts.ensure_lookup_table()
    for i in range(len(rings) - 1):
        v_here = i / max(len(rings) - 1, 1)
        v_next = (i + 1) / max(len(rings) - 1, 1)
        for j in range(RADIAL):
            j2 = (j + 1) % RADIAL
            face = bm.faces.new((rings[i][j], rings[i][j2], rings[i + 1][j2], rings[i + 1][j]))
            face.material_index = 0
            face.smooth = True
            skin_faces.append(face)
            u0 = j / RADIAL
            u1 = (j + 1) / RADIAL
            for loop, u, v in (
                (face.loops[0], u0, v_here),
                (face.loops[1], u1, v_here),
                (face.loops[2], u1, v_next),
                (face.loops[3], u0, v_next),
            ):
                loop[uv_layer].uv = (u, v)
    root_center = bm.verts.new(stations[0].get("pole", stations[0]["center"]))
    for j in range(RADIAL):
        j2 = (j + 1) % RADIAL
        face = bm.faces.new((root_center, rings[0][j2], rings[0][j]))
        face.material_index = 0
        face.smooth = True
        skin_faces.append(face)
    tip_center = bm.verts.new(stations[-1].get("pole", stations[-1]["center"]))
    last = rings[-1]
    for j in range(RADIAL):
        j2 = (j + 1) % RADIAL
        face = bm.faces.new((tip_center, last[j], last[j2]))
        face.material_index = 0
        face.smooth = True
        skin_faces.append(face)
    add_nail(bm, uv_layer, stations)
    orient_outward(bm, [station["center"] for station in stations])
    return bm


def add_nail(bm: bmesh.types.BMesh, uv_layer, stations: list[dict]) -> None:
    """A short plate on the outer face. It sits on the skin. It does not stick out as a fin."""
    body = [station for station in stations if station.get("body")]
    if len(body) < 8:
        return
    i0 = int(round(0.58 * (len(body) - 1)))
    i1 = int(round(0.86 * (len(body) - 1)))
    chosen = body[i0 : i1 + 1]
    across = 13
    span = 0.95
    grid: list[list[bmesh.types.BMVert]] = []
    for i, station in enumerate(chosen):
        t = i / max(len(chosen) - 1, 1)
        width = 0.55 + 0.45 * math.sin(math.pi * t)
        row = []
        for j in range(across):
            w = (j / (across - 1) - 0.5) * width
            angle = math.pi + w * span
            co = section_point(station["center"], station["pad"], station["side"], station["rx"], station["ry"], station["s"], angle)
            arch = math.sin(math.pi * t) * math.sin(math.pi * (j / (across - 1)))
            # Half a millimetre, following the nail normal (-pad), so the plate stays on the surface.
            lift = 0.00018 + arch * 0.0007
            row.append(bm.verts.new(co - station["pad"] * lift))
        grid.append(row)
    for i in range(len(grid) - 1):
        for j in range(across - 1):
            face = bm.faces.new((grid[i][j], grid[i][j + 1], grid[i + 1][j + 1], grid[i + 1][j]))
            face.material_index = 1
            face.smooth = True
            u0 = j / (across - 1)
            u1 = (j + 1) / (across - 1)
            v0 = i / max(len(grid) - 1, 1)
            v1 = (i + 1) / max(len(grid) - 1, 1)
            for loop, u, v in (
                (face.loops[0], u0, v0),
                (face.loops[1], u1, v0),
                (face.loops[2], u1, v1),
                (face.loops[3], u0, v1),
            ):
                loop[uv_layer].uv = (u, 1.0 - v)


def orient_outward(bm: bmesh.types.BMesh, centers: list[Vector]) -> None:
    bm.normal_update()
    bm.faces.ensure_lookup_table()

    def nearest(point: Vector) -> Vector:
        return min(centers, key=lambda c: (c - point).length_squared)

    flip = []
    for face in bm.faces:
        if face.material_index != 0:
            continue
        center = face.calc_center_median()
        outward = center - nearest(center)
        if outward.length_squared < 1e-10:
            continue
        if face.normal.dot(outward) < 0.0:
            flip.append(face)
    if flip:
        bmesh.ops.reverse_faces(bm, faces=flip)
    # Nail faces: the outer side should point away from the centerline too.
    bm.normal_update()
    nail_flip = []
    for face in bm.faces:
        if face.material_index != 1:
            continue
        center = face.calc_center_median()
        outward = center - nearest(center)
        if face.normal.dot(outward) < 0.0:
            nail_flip.append(face)
    if nail_flip:
        bmesh.ops.reverse_faces(bm, faces=nail_flip)


def palm_contains(point: Vector) -> bool:
    half = PALM_SIZE * 0.5
    local = point - PALM_CENTER
    return abs(local.x) < half.x - 0.001 and abs(local.y) < half.y - 0.0005 and abs(local.z) < half.z - 0.001


def assert_thumb(mesh: bpy.types.Mesh, sign: int, side: str) -> None:
    verts = [Vector(v.co) for v in mesh.vertices]
    if len(verts) < 5000:
        raise SystemExit(f"{side} thumb is not high poly ({len(verts)} verts)")
    inside = [co for co in verts if palm_contains(co)]
    if inside:
        raise SystemExit(f"{side} thumb intersects the palm ({len(inside)} verts)")
    xs = [co.x for co in verts]
    ys = [co.y for co in verts]
    zs = [co.z for co in verts]
    span_x = max(xs) - min(xs)
    span_y = max(ys) - min(ys)
    span_z = max(zs) - min(zs)
    if span_z < span_x * 1.15:
        raise SystemExit(f"{side} thumb reads as a lateral spike (z {span_z:.4f} vs x {span_x:.4f})")
    if min(span_y, span_x) < 0.012:
        raise SystemExit(f"{side} thumb is too thin to read ({span_x:.4f} x {span_y:.4f})")
    if sign > 0 and min(xs) <= 0.024:
        raise SystemExit(f"right thumb is not offset from the palm (min x {min(xs):.4f})")
    if sign < 0 and max(xs) >= -0.024:
        raise SystemExit(f"left thumb is not offset from the palm (max x {max(xs):.4f})")
    tip = [co for co in verts if co.z < min(zs) + span_z * 0.14]
    tip_x = max(co.x for co in tip) - min(co.x for co in tip)
    tip_y = max(co.y for co in tip) - min(co.y for co in tip)
    if max(tip_x, tip_y) < 0.009:
        raise SystemExit(f"{side} thumb tip comes to a point ({max(tip_x, tip_y):.4f})")
    tris = sum(len(poly.vertices) - 2 for poly in mesh.polygons)
    print(
        f"{side} verts {len(verts)} tris {tris} "
        f"span {span_x:.4f} {span_y:.4f} {span_z:.4f} "
        f"x {min(xs):.4f}..{max(xs):.4f} tip {max(tip_x, tip_y):.4f}"
    )


def set_input(bsdf, names: tuple[str, ...], value) -> None:
    for name in names:
        socket = bsdf.inputs.get(name)
        if socket is not None:
            socket.default_value = value
            return


def skin_material() -> bpy.types.Material:
    mat = bpy.data.materials.new("ThumbSkin")
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    # Same warm skin as the Hearth person, with a little scatter so it is not plastic.
    set_input(bsdf, ("Base Color",), (0.878, 0.659, 0.510, 1.0))
    set_input(bsdf, ("Subsurface Weight", "Subsurface"), 0.12)
    set_input(bsdf, ("Subsurface Radius",), (1.0, 0.42, 0.25))
    set_input(bsdf, ("Subsurface Scale",), 0.0025)
    set_input(bsdf, ("Roughness",), 0.46)
    set_input(bsdf, ("Specular IOR Level", "Specular"), 0.32)
    mat["hearth_status"] = "stylized"
    return mat


def nail_material() -> bpy.types.Material:
    mat = bpy.data.materials.new("ThumbNail")
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    set_input(bsdf, ("Base Color",), (0.80, 0.52, 0.46, 1.0))
    set_input(bsdf, ("Roughness",), 0.16)
    set_input(bsdf, ("Specular IOR Level", "Specular"), 0.55)
    set_input(bsdf, ("Coat Weight",), 0.28)
    set_input(bsdf, ("Coat Roughness",), 0.18)
    mat["hearth_status"] = "stylized"
    return mat


def new_thumb(name: str, sign: int, skin: bpy.types.Material, nail: bpy.types.Material) -> bpy.types.Object:
    bm = build_thumb(sign)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    for poly in mesh.polygons:
        poly.use_smooth = True
    mesh.materials.append(skin)
    mesh.materials.append(nail)
    obj = bpy.data.objects.new(name, mesh)
    side = "r" if sign > 0 else "l"
    obj["hearth_status"] = "stylized"
    obj["hearth_kind"] = "thumb"
    obj["hearth_side"] = side
    obj["hearth_parent"] = f"hand_{side}"
    obj["hearth_space"] = "hand-local"
    obj["hearth_note"] = (
        "Original high-poly thumb. The thenar is offset beside the palm and the digit "
        "runs toward the fingers. It is not a spike."
    )
    bpy.context.collection.objects.link(obj)
    assert_thumb(mesh, sign, side)
    return obj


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


def look_at(obj: bpy.types.Object, target: Vector) -> None:
    """Point the camera at a target with world +Z as up, so the wrist end is up."""
    direction = (target - obj.location).normalized()
    quat = direction.to_track_quat("-Z", "Z")
    cam_up = quat.to_matrix() @ Vector((0.0, 1.0, 0.0))
    if cam_up.z < 0.0:
        quat = Quaternion(direction, math.pi) @ quat
    obj.rotation_euler = quat.to_euler()


def render_frame(objects: list[bpy.types.Object], path: str, samples: int = 48) -> None:
    os.makedirs(os.path.dirname(path), exist_ok=True)
    scene = bpy.context.scene
    points = []
    for obj in objects:
        for vert in obj.data.vertices:
            points.append(obj.matrix_world @ vert.co)
    low = Vector((min(p.x for p in points), min(p.y for p in points), min(p.z for p in points)))
    high = Vector((max(p.x for p in points), max(p.y for p in points), max(p.z for p in points)))
    center = (low + high) * 0.5

    world = bpy.data.worlds.new("ThumbStudio")
    scene.world = world
    world.use_nodes = True
    background = world.node_tree.nodes["Background"]
    background.inputs[0].default_value = (0.90, 0.88, 0.86, 1.0)
    background.inputs[1].default_value = 0.18
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.exposure = -0.85

    # Soft product light, close to the reference sheet: even, warm, not blown out.
    key = bpy.data.lights.new("key", "AREA")
    key.energy = 2.6
    key.size = 0.2
    key.color = (1.0, 0.94, 0.86)
    key_obj = bpy.data.objects.new("key", key)
    bpy.context.collection.objects.link(key_obj)
    key_obj.location = center + Vector((0.06, -0.16, 0.10))
    look_at(key_obj, center)

    fill = bpy.data.lights.new("fill", "AREA")
    fill.energy = 0.85
    fill.size = 0.28
    fill.color = (0.88, 0.92, 1.0)
    fill_obj = bpy.data.objects.new("fill", fill)
    bpy.context.collection.objects.link(fill_obj)
    fill_obj.location = center + Vector((-0.12, -0.08, 0.04))
    look_at(fill_obj, center)

    rim = bpy.data.lights.new("rim", "AREA")
    rim.energy = 1.4
    rim.size = 0.1
    rim.color = (1.0, 0.96, 0.92)
    rim_obj = bpy.data.objects.new("rim", rim)
    bpy.context.collection.objects.link(rim_obj)
    rim_obj.location = center + Vector((-0.02, 0.14, 0.07))
    look_at(rim_obj, center)

    cam_data = bpy.data.cameras.new("thumb_cam")
    cam_data.lens = 80
    cam_data.clip_start = 0.001
    cam_data.clip_end = 10.0
    cam = bpy.data.objects.new("thumb_cam", cam_data)
    bpy.context.collection.objects.link(cam)
    # From the palm side and a little above, so the nail, the pad, and the gap all read.
    # Dorsal-lateral, so the nail on the outer face is in view and the pair still shows the gap.
    direction = Vector((0.95, 1.05, 0.48)).normalized()
    view = -direction
    cam_right = Vector((0.0, 0.0, 1.0)).cross(view)
    if cam_right.length < 1e-6:
        cam_right = Vector((1.0, 0.0, 0.0))
    cam_right.normalize()
    cam_up = view.cross(cam_right).normalized()
    half_w = 0.0
    half_h = 0.0
    for point in points:
        rel = point - center
        half_w = max(half_w, abs(rel.dot(cam_right)))
        half_h = max(half_h, abs(rel.dot(cam_up)))
    half_w *= 1.38
    half_h *= 1.42
    aspect = scene.render.resolution_x / scene.render.resolution_y
    sensor_w = cam_data.sensor_width
    sensor_h = sensor_w / aspect
    dist_w = half_w * cam_data.lens / (sensor_w * 0.5)
    dist_h = half_h * cam_data.lens / (sensor_h * 0.5)
    cam.location = center + direction * max(dist_w, dist_h, 0.05)
    look_at(cam, center)
    scene.camera = cam

    scene.render.engine = "CYCLES"
    scene.cycles.samples = samples
    scene.cycles.use_denoising = True
    scene.cycles.device = "CPU"
    scene.render.resolution_x = 1600
    scene.render.resolution_y = 1200
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = False
    scene.render.filepath = path
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    bpy.ops.render.render(write_still=True)


def main() -> None:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0
    try:
        import addon_utils

        addon_utils.enable("io_scene_gltf2")
    except Exception as error:
        print("gltf addon", error)

    skin = skin_material()
    nail = nail_material()
    root = bpy.data.objects.new("thumbs", None)
    root.empty_display_type = "PLAIN_AXES"
    root.empty_display_size = 0.02
    root["hearth_status"] = "stylized"
    root["hearth_kind"] = "thumbs"
    root["hearth_note"] = "Pair of original thumbs in hand-local space, offset from the palm."
    bpy.context.collection.objects.link(root)

    made = []
    for side, sign in (("thumb_r", 1), ("thumb_l", -1)):
        obj = new_thumb(side, sign, skin, nail)
        obj.parent = root
        made.append(obj)

    export_glb(GLB_PATH)
    print("exported", GLB_PATH)
    render_frame(made, PNG_PATH, samples=64)
    print("rendered", PNG_PATH)


if __name__ == "__main__":
    main()
