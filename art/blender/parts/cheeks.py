"""Sculpt Hearth's cheek pads and export public/models/parts/cheeks.glb.

Original mesh. Nothing is imported from another game. The form is a soft,
full, young-adult cheek in the life-sim family: an apple under the eye, a
low malar plane, a shallow nasolabial hollow, and a feathered edge that
sits on the skull.

Space: meters, head-local, before the head empty's scale. Parent to "head".
The face points -Y. Side "l" is -X, matching the person rig. The skull mesh
itself is offset +0.02 on Z; these pads include that offset.

  blender --background --python art/blender/parts/cheeks.py

CHEEKS_PREVIEW=1 builds a coarser mesh and smaller frames for look-dev.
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
GLB_PATH = os.path.join(ROOT, "public", "models", "parts", "cheeks.glb")
FRAME_PATH = (
    "/cursor/stores/bc-0809c7d1-2fce-4d79-8b0b-aa14e1490bae/media/parts/cheeks.png"
)
PREVIEW = os.environ.get("CHEEKS_PREVIEW") == "1"

# Head ellipsoid, matching sculpt_head in art/blender/build_assets.py
# before the final 0.132 scale. Feature pushes use that same space.
SCALE = 0.132
SKULL_Z = 0.02

# Cheek patch, in that sculpt space. Angles: azimuth 0 is the front (-Y),
# positive azimuth swings toward +X. Elevation 0 is the original equator.
# The apple sits just under the eye, not down on the jaw.
AZ0 = 0.50
EL0 = -0.12
AZ_R = 0.34
EL_R = 0.20

RINGS = 40 if PREVIEW else 96
SEGS = 72 if PREVIEW else 168

SKIN = (0.878, 0.659, 0.510, 1.0)  # #e0a882, the person Skin slot


def fresh() -> None:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0


def enable_gltf() -> None:
    import addon_utils

    addon_utils.enable("io_scene_gltf2")


def gauss(az: float, el: float, azc: float, elc: float, saz: float, sel: float) -> float:
    return math.exp(-(((az - azc) / saz) ** 2) - (((el - elc) / sel) ** 2))


def smoothstep(edge0: float, edge1: float, value: float) -> float:
    if edge0 == edge1:
        return 0.0
    t = min(1.0, max(0.0, (value - edge0) / (edge1 - edge0)))
    return t * t * (3.0 - 2.0 * t)


def outline(theta: float) -> float:
    """Smooth superellipse. 0 is lateral, pi/2 up, pi medial, -pi/2 down.

    Wider than it is tall, a little fuller toward the mouth, no cusps.
    A cusp on this rim is what turned the first pass into a spike.
    """
    horizontal = math.cos(theta)
    vertical = math.sin(theta)
    h_radius = 1.05 if horizontal >= 0.0 else 0.98
    v_radius = 0.86 if vertical >= 0.0 else 0.98
    power = 2.05
    denom = (abs(horizontal) / h_radius) ** power + (abs(vertical) / v_radius) ** power
    return denom ** (-1.0 / power)


def ellipsoid(az: float, el: float) -> tuple[float, float, float]:
    sx = math.sin(az) * math.cos(el)
    sy = -math.cos(az) * math.cos(el)
    sz = math.sin(el)
    cheek = 0.78 + 0.22 * max(0.0, 1.0 - abs(sz - 0.05) * 1.4)
    x = sx * 0.9 * cheek
    y = sy * 0.84
    z = sz * 1.15 - 0.04
    if z < -0.55:
        z = -0.55 + (z + 0.55) * 0.55
        x *= 0.82
    return (x, y, z)


def feature_delta(x: float, y: float, z: float) -> tuple[float, float, float]:
    """Same pushes as sculpt_head, so the pad rests on the skull."""
    front = max(0.0, min(1.0, -y * 1.3))
    dy = 0.0
    dz = 0.0
    nose = math.exp(-((x / 0.11) ** 2) - (((z - 0.02) / 0.2) ** 2))
    bridge = math.exp(-((x / 0.05) ** 2) - (((z - 0.08) / 0.16) ** 2))
    dy -= (nose * 0.24 + bridge * 0.3) * front
    for sx in (-0.34, 0.34):
        socket = math.exp(-(((x - sx) / 0.18) ** 2) - (((z - 0.11) / 0.11) ** 2))
        well = math.exp(-(((x - sx) / 0.08) ** 2) - (((z - 0.1) / 0.06) ** 2))
        dy += (socket * 0.16 + well * 0.1) * front
    brow = math.exp(-((abs(x) - 0.32) ** 2) / 0.04 - ((z - 0.28) / 0.08) ** 2)
    dy -= brow * 0.06 * front
    lip = math.exp(-((x / 0.22) ** 2) - (((z + 0.28) / 0.07) ** 2))
    dy -= lip * 0.12 * front
    chin = math.exp(-((x / 0.16) ** 2) - (((z + 0.52) / 0.12) ** 2))
    dy -= chin * 0.08
    dz -= chin * 0.04
    for nx in (-0.08, 0.08):
        nostril = math.exp(-(((x - nx) / 0.045) ** 2) - (((z + 0.02) / 0.04) ** 2))
        dy += nostril * 0.05 * front
    return (0.0, dy, dz)


def skull_surface(az: float, el: float) -> tuple[float, float, float]:
    x, y, z = ellipsoid(az, el)
    dx, dy, dz = feature_delta(x, y, z)
    return (x + dx, y + dy, z + dz)


def _sub(a, b):
    return (a[0] - b[0], a[1] - b[1], a[2] - b[2])


def _add(a, b):
    return (a[0] + b[0], a[1] + b[1], a[2] + b[2])


def _mul(a, s):
    return (a[0] * s, a[1] * s, a[2] * s)


def _dot(a, b):
    return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]


def _cross(a, b):
    return (
        a[1] * b[2] - a[2] * b[1],
        a[2] * b[0] - a[0] * b[2],
        a[0] * b[1] - a[1] * b[0],
    )


def _norm(a):
    length = math.sqrt(_dot(a, a)) or 1e-8
    return (a[0] / length, a[1] / length, a[2] / length)


def outward_normal(az: float, el: float) -> tuple[float, float, float]:
    eps = 1.2e-3
    point = skull_surface(az, el)
    du = _sub(skull_surface(az + eps, el), point)
    dv = _sub(skull_surface(az, el + eps), point)
    normal = _cross(du, dv)
    if _dot(normal, point) < 0.0:
        normal = _mul(normal, -1.0)
    return _norm(normal)


def fold_weight(az: float, el: float) -> float:
    """Nasolabial hollow, from beside the nose wing down toward the mouth corner."""
    ax, ay = 0.30, -0.02
    bx, by = 0.50, -0.30
    dx, dy = bx - ax, by - ay
    length_sq = dx * dx + dy * dy
    t = ((az - ax) * dx + (el - ay) * dy) / length_sq
    t = min(1.0, max(0.0, t))
    px, py = ax + t * dx, ay + t * dy
    dist = math.hypot(az - px, el - py)
    along = math.sin(t * math.pi)
    return math.exp(-((dist / 0.075) ** 2)) * along


def sculpt_weights(az: float, el: float):
    magnitude = abs(az)
    # The apple is the high, forward part just under the eye.
    apple = gauss(magnitude, el, 0.50, -0.08, 0.16, 0.11)
    malar = gauss(magnitude, el, 0.72, -0.04, 0.18, 0.07)
    buccal = gauss(magnitude, el, 0.58, -0.26, 0.14, 0.09)
    body = gauss(magnitude, el, 0.54, -0.12, 0.30, 0.20)
    fold = fold_weight(magnitude, el)
    orbit = gauss(magnitude, el, 0.48, 0.02, 0.16, 0.06)
    tear = gauss(magnitude, el, 0.36, -0.02, 0.08, 0.06)
    return apple, malar, buccal, body, fold, orbit, tear


def sculpt_height(az: float, el: float, rho: float) -> float:
    apple, malar, buccal, body, fold, orbit, tear = sculpt_weights(az, el)
    # A gentle fullness. The reference cheeks are soft hills, not stuck-on balls,
    # and the young faces have almost no nasolabial crease.
    height = body * 0.018 + apple * 0.052 + malar * 0.014 + buccal * 0.010 - orbit * 0.010
    fade = math.cos(min(1.0, rho) * math.pi * 0.5) ** 0.75
    return height * fade


def param_angles(sign: float, rho: float, theta: float) -> tuple[float, float]:
    cu = math.cos(theta) * rho * outline(theta)
    cv = math.sin(theta) * rho * outline(theta)
    az = sign * (AZ0 + cu * AZ_R)
    el = EL0 + cv * EL_R
    return az, el


def to_head(point) -> tuple[float, float, float]:
    return (point[0] * SCALE, point[1] * SCALE, point[2] * SCALE + SKULL_Z)


def shell_point(az: float, el: float, rho: float, outer: bool) -> tuple[float, float, float]:
    base = skull_surface(az, el)
    normal = outward_normal(az, el)
    height = sculpt_height(az, el, rho)
    # Rim sits almost on the skull. The apple is only a shallow lift.
    offset = max(0.0016, 0.0024 + height)
    return to_head(_add(base, _mul(normal, offset)))


def modulation(rho: float, theta: float) -> tuple[float, float, float]:
    """Same tan as the person Skin slot, with a light flush on the apple."""
    base = (0.878, 0.659, 0.510)  # #e0a882
    blush = (0.905, 0.56, 0.48)
    if rho > 1.0:
        return base
    az, el = param_angles(1.0, rho, theta)
    apple, _malar, _buccal, _body, _fold, _orbit, _tear = sculpt_weights(az, el)
    fade = math.cos(min(1.0, rho) * math.pi * 0.5)
    weight = min(1.0, apple * fade * 0.7)
    red = base[0] + (blush[0] - base[0]) * weight
    green = base[1] + (blush[1] - base[1]) * weight
    blue = base[2] + (blush[2] - base[2]) * weight
    return (min(1.0, red), min(1.0, green), min(1.0, blue))


def build_texture() -> bpy.types.Image:
    size = 512 if PREVIEW else 1024
    buf = [1.0] * (size * size * 4)
    centers = (0.27, 0.73)
    radius = 0.24
    for py in range(size):
        v = py / (size - 1)
        for px in range(size):
            u = px / (size - 1)
            red, green, blue = modulation(0.0, 0.0)
            for cx in centers:
                du = (u - cx) / radius
                dv = (v - 0.5) / radius
                rho = math.hypot(du, dv)
                if rho <= 1.0:
                    theta = math.atan2(dv, du)
                    red, green, blue = modulation(min(1.0, rho), theta)
                    break
            i = (py * size + px) * 4
            buf[i] = red
            buf[i + 1] = green
            buf[i + 2] = blue
            buf[i + 3] = 1.0
    image = bpy.data.images.new("cheeks_skin", width=size, height=size, alpha=False)
    image.pixels.foreach_set(buf)
    image.pack()
    image.colorspace_settings.name = "sRGB"
    return image


def skin_material(image: bpy.types.Image) -> bpy.types.Material:
    mat = bpy.data.materials.new("Skin")
    mat.use_nodes = True
    tree = mat.node_tree
    bsdf = tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = SKIN
    bsdf.inputs["Roughness"].default_value = 0.48
    bsdf.inputs["IOR"].default_value = 1.4
    bsdf.inputs["Specular IOR Level"].default_value = 0.32
    bsdf.inputs["Subsurface Weight"].default_value = 0.14
    bsdf.inputs["Subsurface Radius"].default_value = (1.0, 0.38, 0.22)
    bsdf.inputs["Subsurface Scale"].default_value = 0.008
    tex = tree.nodes.new("ShaderNodeTexImage")
    tex.image = image
    tex.interpolation = "Linear"
    tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    mat["hearth_status"] = "stylized"
    return mat


def build_mesh() -> bpy.types.Object:
    """Outer skin only. A solidify modifier gives the pad a thin, even back."""
    bm = bmesh.new()
    uv_of_vert: dict = {}
    rings = RINGS
    segs = SEGS

    def add_vert(co, uv):
        vert = bm.verts.new(co)
        # Key by the vert. vert.index is -1 until the lookup table is rebuilt,
        # and faces.new invalidates it, which previously painted every loop
        # with the last UV.
        uv_of_vert[vert] = (float(uv[0]), float(uv[1]))
        return vert

    def uv_of(sign, theta, rho):
        cx = 0.27 if sign > 0 else 0.73
        return (cx + 0.21 * math.cos(theta) * rho, 0.5 + 0.21 * math.sin(theta) * rho)

    centers = []
    loops = []
    for sign in (1.0, -1.0):
        az, el = param_angles(sign, 0.0, 0.0)
        center = add_vert(shell_point(az, el, 0.0, outer=True), uv_of(sign, 0.0, 0.0))
        side_loops = []
        for ring in range(1, rings + 1):
            rho = ring / rings
            loop = []
            for seg in range(segs):
                theta = (seg / segs) * math.tau
                az, el = param_angles(sign, rho, theta)
                loop.append(add_vert(shell_point(az, el, rho, outer=True), uv_of(sign, theta, rho)))
            side_loops.append(loop)
        centers.append(center)
        loops.append(side_loops)

    bm.verts.ensure_lookup_table()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    def link(*verts):
        face = bm.faces.new(verts)
        face.smooth = True
        for loop in face.loops:
            u, v = uv_of_vert[loop.vert]
            loop[uv_layer].uv = (u, v)
        return face

    for side in (0, 1):
        outer = loops[side]
        for seg in range(segs):
            nxt = (seg + 1) % segs
            link(centers[side], outer[0][seg], outer[0][nxt])
        for ring in range(rings - 1):
            for seg in range(segs):
                nxt = (seg + 1) % segs
                link(outer[ring][seg], outer[ring][nxt], outer[ring + 1][nxt], outer[ring + 1][seg])

    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bmesh.ops.smooth_vert(
        bm,
        verts=list(bm.verts),
        factor=0.18,
        use_axis_x=True,
        use_axis_y=True,
        use_axis_z=True,
    )
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    us = [uv[0] for uv in uv_of_vert.values()]
    vs = [uv[1] for uv in uv_of_vert.values()]
    print(f"uv u={min(us):.3f}..{max(us):.3f} v={min(vs):.3f}..{max(vs):.3f} unique={len(set(uv_of_vert.values()))}")
    boundary = [edge for edge in bm.edges if edge.is_boundary]
    print(f"cheek skin verts={len(bm.verts)} faces={len(bm.faces)} boundary={len(boundary)}")

    mesh = bpy.data.meshes.new("cheeks")
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    for poly in mesh.polygons:
        poly.use_smooth = True

    obj = bpy.data.objects.new("cheeks", mesh)
    bpy.context.scene.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    shell = obj.modifiers.new("shell", "SOLIDIFY")
    shell.thickness = 0.0018
    shell.offset = -1.0
    shell.use_even_offset = True
    shell.use_quality_normals = True
    bpy.ops.object.modifier_apply(modifier="shell")
    bm_check = bmesh.new()
    bm_check.from_mesh(mesh)
    nonmanifold = sum(1 for edge in bm_check.edges if not edge.is_manifold)
    print(f"cheeks verts={len(mesh.vertices)} faces={len(mesh.polygons)} nonmanifold={nonmanifold}")
    bm_check.free()
    image = build_texture()
    mesh.materials.append(skin_material(image))

    obj["hearth_status"] = "stylized"
    obj["hearth_kind"] = "part"
    obj["hearth_part"] = "cheeks"
    obj["hearth_parent"] = "head"
    obj["hearth_space"] = "head"
    obj["hearth_faces"] = "-Y"
    obj["hearth_note"] = (
        "Original high-poly cheek pads. Parent to the head empty. "
        "Meters in head-local space, before the head scale. Face points -Y. Side l is -X."
    )
    mesh["hearth_status"] = "stylized"
    mesh["hearth_part"] = "cheeks"
    return obj


def export_glb(obj: bpy.types.Object) -> None:
    os.makedirs(os.path.dirname(GLB_PATH), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.gltf(
        filepath=GLB_PATH,
        export_format="GLB",
        use_selection=True,
        export_apply=True,
        export_extras=True,
        export_yup=True,
        export_materials="EXPORT",
        export_image_format="AUTO",
    )
    print(f"exported {GLB_PATH} bytes={os.path.getsize(GLB_PATH)}")


def bounds(obj: bpy.types.Object):
    xs, ys, zs = [], [], []
    for corner in obj.bound_box:
        world = obj.matrix_world @ mathutils.Vector(corner)
        xs.append(world.x)
        ys.append(world.y)
        zs.append(world.z)
    return min(xs), max(xs), min(ys), max(ys), min(zs), max(zs)


def center_of(obj: bpy.types.Object) -> mathutils.Vector:
    minx, maxx, miny, maxy, minz, maxz = bounds(obj)
    return mathutils.Vector(((minx + maxx) * 0.5, (miny + maxy) * 0.5, (minz + maxz) * 0.5))


def look_at(obj: bpy.types.Object, target: mathutils.Vector) -> None:
    direction = target - obj.location
    obj.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()


def studio(target: mathutils.Vector) -> bpy.types.Object:
    scene = bpy.context.scene
    world = scene.world
    if world is None:
        world = bpy.data.worlds.new("studio")
        scene.world = world
    world.use_nodes = True
    background = world.node_tree.nodes["Background"]
    background.inputs["Color"].default_value = (0.972, 0.958, 0.940, 1.0)
    background.inputs["Strength"].default_value = 0.40

    def sun(name, direction, energy, angle_deg, color):
        light = bpy.data.lights.new(name, "SUN")
        light.energy = energy
        light.angle = math.radians(angle_deg)
        light.color = color
        obj = bpy.data.objects.new(name, light)
        scene.collection.objects.link(obj)
        travel = mathutils.Vector(direction).normalized()
        obj.rotation_euler = travel.to_track_quat("-Z", "Y").to_euler()
        return obj

    # Soft, but shaped: a warm key from the upper front, the way the reference is lit.
    sun("key", (0.22, 0.86, -0.46), 3.1, 26, (1.0, 0.95, 0.88))
    sun("fill", (-0.62, 0.68, -0.18), 0.7, 62, (0.86, 0.91, 1.0))
    sun("rim", (-0.1, -0.45, -0.4), 0.9, 24, (1.0, 0.93, 0.84))

    cam_data = bpy.data.cameras.new("camera")
    cam_data.lens = 85
    cam_data.clip_start = 0.001
    cam_data.clip_end = 50
    cam = bpy.data.objects.new("camera", cam_data)
    scene.collection.objects.link(cam)
    scene.camera = cam

    try:
        scene.view_settings.view_transform = "AgX"
    except TypeError:
        scene.view_settings.view_transform = "Filmic"
    scene.view_settings.exposure = 0.0
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    scene.render.film_transparent = False
    scene.render.resolution_percentage = 100
    engine = "BLENDER_EEVEE"
    scene.render.engine = engine
    scene.eevee.taa_render_samples = 24 if PREVIEW else 64
    scene.eevee.use_gtao = True
    scene.eevee.gtao_distance = 0.2
    scene.eevee.gtao_factor = 0.85
    scene.eevee.use_soft_shadows = True
    return cam


def frame(cam: bpy.types.Object, target: mathutils.Vector, offset: mathutils.Vector, distance: float) -> None:
    cam.location = target + offset.normalized() * distance
    look_at(cam, target)


def frame_subject(cam: bpy.types.Object, target: mathutils.Vector, offset: mathutils.Vector, size: float) -> None:
    """Place the camera so a subject of the given width fills the frame with a margin."""
    sensor = cam.data.sensor_width
    half_fov = math.atan((sensor * 0.5) / cam.data.lens)
    distance = (size * 0.68) / math.tan(half_fov)
    frame(cam, target, offset, distance)


def render_to(path: str, width: int, height: int) -> None:
    scene = bpy.context.scene
    scene.render.resolution_x = width
    scene.render.resolution_y = height
    os.makedirs(os.path.dirname(path), exist_ok=True)
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    print(f"rendered {path}")


def render_cheeks(obj: bpy.types.Object, cam: bpy.types.Object) -> None:
    target = center_of(obj)
    minx, maxx, miny, maxy, minz, maxz = bounds(obj)
    size = max(maxx - minx, maxz - minz, maxy - miny)
    pixels = 900 if PREVIEW else 1600
    shots = {
        FRAME_PATH: mathutils.Vector((0.16, -1.0, 0.10)),
        "/tmp/cheeks-front.png": mathutils.Vector((0.0, -1.0, 0.05)),
        "/tmp/cheeks-side.png": mathutils.Vector((1.0, -0.22, 0.06)),
    }
    for path, offset in shots.items():
        frame_subject(cam, target, offset, size)
        render_to(path, pixels, pixels)


def render_fit(cheeks: bpy.types.Object, cam: bpy.types.Object) -> None:
    person = os.path.join(ROOT, "public", "models", "person.glb")
    bpy.ops.import_scene.gltf(filepath=person)
    head = bpy.data.objects.get("head")
    if head is None:
        print("fit skipped: imported person has no head")
        return
    cheeks.parent = head
    cheeks.matrix_parent_inverse = mathutils.Matrix.Identity(4)
    cheeks.matrix_basis = mathutils.Matrix.Identity(4)
    for obj in bpy.data.objects:
        name = obj.name
        if name.startswith("hair") or name.startswith("face_") or name.startswith("clothes") or name == "plumbob":
            obj.hide_render = True
    head_loc = head.matrix_world.translation.copy()
    print(f"head world {tuple(round(v, 4) for v in head_loc)} scale {tuple(round(v, 4) for v in head.scale)}")
    target = head_loc + mathutils.Vector((0.0, -0.04, 0.02))
    frame(cam, target, mathutils.Vector((0.12, -1.0, 0.06)), 1.55)
    render_to("/tmp/cheeks-fit-head.png", 1100, 1100)
    frame(cam, target, mathutils.Vector((0.0, -1.0, 0.02)), 0.85)
    render_to("/tmp/cheeks-fit-front.png", 1100, 1100)


def main() -> None:
    fresh()
    enable_gltf()
    obj = build_mesh()
    minx, maxx, miny, maxy, minz, maxz = bounds(obj)
    print(
        "bounds "
        f"x={minx:.4f}..{maxx:.4f} y={miny:.4f}..{maxy:.4f} z={minz:.4f}..{maxz:.4f}"
    )
    export_glb(obj)
    cam = studio(center_of(obj))
    render_cheeks(obj, cam)
    if os.environ.get("CHEEKS_SKIP_FIT") != "1":
        render_fit(obj, cam)


if __name__ == "__main__":
    try:
        main()
    except Exception:
        traceback.print_exc()
        sys.exit(1)
