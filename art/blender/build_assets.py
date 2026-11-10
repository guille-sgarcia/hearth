"""Author Hearth's labeled placeholder models in Blender and export glTF.

These meshes are the art path: .blend sources, exported into the engine.
They are first-pass stand-ins, not final sculpts, and every object is
tagged hearth_status=placeholder.

Run:
  blender --background --python art/blender/build_assets.py
"""

from __future__ import annotations

import array
import math
import os
import sys
import traceback

import bpy
import bmesh

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
BLEND_DIR = os.path.join(ROOT, "art", "blender")
MODEL_DIR = os.path.join(ROOT, "public", "models")

MINX, MAXX = -42.0, 46.0
MINZ, MAXZ = -18.0, 30.0
THICK = 0.22
STATUS = "placeholder"


def hex_color(value: str) -> tuple[float, float, float, float]:
    value = value.lstrip("#")
    return tuple(int(value[i : i + 2], 16) / 255 for i in (0, 2, 4)) + (1.0,)


def fresh() -> None:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0


def link(obj: bpy.types.Object) -> bpy.types.Object:
    bpy.context.scene.collection.objects.link(obj)
    return obj


def mark(obj: bpy.types.Object, kind: str, **extra: object) -> bpy.types.Object:
    obj["hearth_status"] = STATUS
    obj["hearth_kind"] = kind
    obj["hearth_note"] = "Temporary Blender stand-in. Not a final sculpt."
    for key, value in extra.items():
        obj[key] = value
    if not obj.name.startswith("placeholder_"):
        obj.name = f"placeholder_{obj.name}"
    return obj


def smooth(mesh: bpy.types.Mesh) -> None:
    for poly in mesh.polygons:
        poly.use_smooth = True


def material(name: str, color: str, roughness: float = 0.6, metallic: float = 0.0, alpha: float = 1.0) -> bpy.types.Material:
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name)
        mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = hex_color(color)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    if alpha < 1:
        bsdf.inputs["Alpha"].default_value = alpha
        mat.blend_method = "BLEND"
        mat.use_backface_culling = False
    mat["hearth_status"] = STATUS
    return mat


def assign(obj: bpy.types.Object, mat: bpy.types.Material) -> None:
    if obj.data and hasattr(obj.data, "materials"):
        obj.data.materials.clear()
        obj.data.materials.append(mat)


def new_mesh(name: str, build) -> bpy.types.Object:
    mesh = bpy.data.meshes.new(name)
    bm = bmesh.new()
    build(bm)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    smooth(mesh)
    obj = bpy.data.objects.new(name, mesh)
    return obj


def box(bm: bmesh.types.BMesh, sx: float, sy: float, sz: float) -> None:
    result = bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=(sx, sy, sz), verts=result["verts"])


def uv_sphere(bm: bmesh.types.BMesh, radius: float, u: int = 20, v: int = 14) -> None:
    bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=radius)


def cylinder(bm: bmesh.types.BMesh, radius: float, depth: float, segments: int = 16) -> None:
    bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segments,
        radius1=radius,
        radius2=radius,
        depth=depth,
    )


def box_obj(name: str, x: float, z: float, sx: float, sz: float, h: float, base: float, mat, parent, kind: str, **extra):
    obj = new_mesh(name, lambda bm: box(bm, max(sx, 0.02), max(sz, 0.02), max(h, 0.02)))
    obj.location = (x, -z, base + h * 0.5)
    assign(obj, mat)
    mark(obj, kind, **extra)
    obj.parent = parent
    return link(obj)


def empty(name: str, parent, loc: tuple[float, float, float], kind: str, **extra) -> bpy.types.Object:
    obj = bpy.data.objects.new(name, None)
    obj.empty_display_type = "PLAIN_AXES"
    obj.empty_display_size = 0.08
    obj.parent = parent
    obj.location = loc
    mark(obj, kind, **extra)
    return link(obj)


def save_blend(path: str) -> None:
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=path)


def export_glb(path: str) -> None:
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.export_scene.gltf(
        filepath=path,
        export_format="GLB",
        export_apply=True,
        export_extras=True,
        export_yup=True,
        export_materials="EXPORT",
        export_image_format="AUTO",
        use_selection=False,
    )


def enable_gltf() -> None:
    import addon_utils

    addon_utils.enable("io_scene_gltf2")


# --- person -----------------------------------------------------------------

def build_person() -> None:
    skin = material("Skin", "#e0a882", 0.55)
    hair = material("Hair", "#3a2a24", 0.45)
    top = material("Top", "#c4533a", 0.72)
    bottom = material("Bottom", "#2c3a4e", 0.78)
    shoes = material("Shoes", "#2a2420", 0.5)
    eye_mat = material("Eye", "#3d6b4f", 0.3)
    white = material("EyeWhite", "#f7f4ef", 0.28)
    brow = material("Brow", "#2a211c", 0.55)
    mouth = material("Mouth", "#a15a58", 0.48)

    root = empty("person", None, (0, 0, 0), "character")
    hips = empty("hips", root, (0, 0, 0.8), "bone")

    def limb(name: str, parent, loc, length: float, radius: float, mat, kind_name: str):
        joint = empty(name, parent, loc, "bone")
        mesh = new_mesh(name + "_mesh", lambda bm: cylinder(bm, radius, length))
        mesh.location = (0, 0, -length * 0.5)
        assign(mesh, mat)
        mark(mesh, "body")
        mesh.parent = joint
        link(mesh)
        return joint

    leg_l = limb("leg_l", hips, (-0.09, 0, 0), 0.38, 0.07, bottom, "leg")
    shin_l = limb("shin_l", leg_l, (0, 0, -0.38), 0.36, 0.055, bottom, "shin")
    foot_l = new_mesh("foot_l", lambda bm: box(bm, 0.09, 0.16, 0.07))
    foot_l.location = (0, -0.03, -0.38)
    assign(foot_l, shoes)
    mark(foot_l, "body")
    foot_l.parent = shin_l
    link(foot_l)

    leg_r = limb("leg_r", hips, (0.09, 0, 0), 0.38, 0.07, bottom, "leg")
    shin_r = limb("shin_r", leg_r, (0, 0, -0.38), 0.36, 0.055, bottom, "shin")
    foot_r = new_mesh("foot_r", lambda bm: box(bm, 0.09, 0.16, 0.07))
    foot_r.location = (0, -0.03, -0.38)
    assign(foot_r, shoes)
    mark(foot_r, "body")
    foot_r.parent = shin_r
    link(foot_r)

    torso = empty("torso", hips, (0, 0, 0.06), "bone")
    chest = new_mesh("chest", lambda bm: uv_sphere(bm, 0.16, 24, 16))
    chest.location = (0, 0, 0.22)
    chest.scale = (1.15, 0.82, 1.25)
    assign(chest, top)
    mark(chest, "body")
    chest.parent = torso
    link(chest)

    def arm(side: str, x: float):
        upper = limb(f"arm_{side}", torso, (x, 0, 0.34), 0.24, 0.048, top, "arm")
        fore = limb(f"fore_{side}", upper, (0, 0, -0.24), 0.22, 0.04, skin, "arm")
        hand = new_mesh(f"hand_{side}", lambda bm: uv_sphere(bm, 0.045, 12, 10))
        hand.location = (0, 0, -0.26)
        hand.scale = (0.8, 0.55, 1.05)
        assign(hand, skin)
        mark(hand, "body")
        hand.parent = fore
        link(hand)

    arm("l", -0.22)
    arm("r", 0.22)

    neck = new_mesh("neck", lambda bm: cylinder(bm, 0.045, 0.08, 12))
    neck.location = (0, 0, 0.4)
    assign(neck, skin)
    mark(neck, "body")
    neck.parent = torso
    link(neck)

    head = empty("head", torso, (0, 0, 0.56), "bone")
    skull = new_mesh("skull", lambda bm: uv_sphere(bm, 0.135, 28, 18))
    skull.scale = (0.96, 0.98, 1.06)
    assign(skull, skin)
    mark(skull, "body")
    skull.parent = head
    link(skull)

    def eye(side: str, x: float):
        pivot = empty(f"eye_{side}", head, (x, -0.1, 0.02), "bone")
        ball = new_mesh(f"eye_white_{side}", lambda bm: uv_sphere(bm, 0.028, 12, 10))
        ball.scale = (1.1, 0.55, 1.0)
        assign(ball, white)
        mark(ball, "face")
        ball.parent = pivot
        link(ball)
        iris = new_mesh(f"iris_{side}", lambda bm: uv_sphere(bm, 0.014, 10, 8))
        iris.location = (0, -0.018, 0)
        assign(iris, eye_mat)
        mark(iris, "face")
        iris.parent = pivot
        link(iris)
        pupil = new_mesh(f"pupil_{side}", lambda bm: uv_sphere(bm, 0.007, 8, 6))
        pupil.location = (0, -0.028, 0)
        assign(pupil, brow)
        mark(pupil, "face")
        pupil.parent = pivot
        link(pupil)

    eye("l", -0.046)
    eye("r", 0.046)

    for side, x, tilt in (("l", -0.046, 0.25), ("r", 0.046, -0.25)):
        brow_m = new_mesh(f"brow_{side}", lambda bm: box(bm, 0.042, 0.012, 0.008))
        brow_m.location = (x, -0.112, 0.055)
        brow_m.rotation_euler[1] = tilt
        assign(brow_m, brow)
        mark(brow_m, "face")
        brow_m.parent = head
        link(brow_m)

    nose = new_mesh("nose", lambda bm: uv_sphere(bm, 0.02, 10, 8))
    nose.location = (0, -0.125, -0.005)
    nose.scale = (0.7, 0.75, 0.9)
    assign(nose, skin)
    mark(nose, "face")
    nose.parent = head
    link(nose)

    smile = new_mesh("mouth", lambda bm: box(bm, 0.045, 0.012, 0.01))
    smile.location = (0, -0.118, -0.05)
    assign(smile, mouth)
    mark(smile, "face")
    smile.parent = head
    link(smile)

    def hair_mesh(name: str, builder):
        obj = new_mesh(name, builder)
        assign(obj, hair)
        mark(obj, "hair", hearth_hair=name)
        obj.parent = head
        link(obj)
        return obj

    hair_mesh("hair_crop", lambda bm: uv_sphere(bm, 0.145, 20, 12))
    bpy.data.objects["placeholder_hair_crop"].scale = (1.02, 1.04, 0.62)
    bpy.data.objects["placeholder_hair_crop"].location = (0, 0.01, 0.07)

    hair_mesh("hair_bob", lambda bm: uv_sphere(bm, 0.15, 20, 14))
    bpy.data.objects["placeholder_hair_bob"].scale = (1.08, 1.0, 0.95)
    bpy.data.objects["placeholder_hair_bob"].location = (0, 0.01, 0.02)

    def waves(bm):
        uv_sphere(bm, 0.11)
        bmesh.ops.translate(bm, verts=list(bm.verts), vec=(0, 0, 0.04))

    hair_mesh("hair_waves", waves)
    waves_obj = bpy.data.objects["placeholder_hair_waves"]
    waves_obj.scale = (1.2, 1.05, 0.85)
    lock_l = new_mesh("hair_waves_l", lambda bm: uv_sphere(bm, 0.06, 12, 10))
    lock_l.location = (-0.09, -0.02, -0.02)
    lock_l.scale = (0.7, 0.7, 1.4)
    assign(lock_l, hair)
    mark(lock_l, "hair", hearth_hair="hair_waves")
    lock_l.parent = waves_obj
    link(lock_l)
    lock_r = new_mesh("hair_waves_r", lambda bm: uv_sphere(bm, 0.06, 12, 10))
    lock_r.location = (0.09, -0.02, -0.02)
    lock_r.scale = (0.7, 0.7, 1.4)
    assign(lock_r, hair)
    mark(lock_r, "hair", hearth_hair="hair_waves")
    lock_r.parent = waves_obj
    link(lock_r)

    cap = hair_mesh("hair_tie", lambda bm: uv_sphere(bm, 0.142, 18, 12))
    cap.scale = (1.0, 1.02, 0.7)
    cap.location = (0, 0.0, 0.06)
    bun = new_mesh("hair_tie_bun", lambda bm: uv_sphere(bm, 0.055, 12, 10))
    bun.location = (0, 0.07, 0.1)
    assign(bun, hair)
    mark(bun, "hair", hearth_hair="hair_tie")
    bun.parent = cap
    link(bun)

    # Face toward blender -Y, which becomes world +Z after glTF Y-up export.
    root.rotation_euler[2] = 0.0


# --- furniture, local front is blender -Y (world +Z at yaw 0) --------------

def part(name: str, parent, loc, scale, mat, builder=None):
    if builder is None:
        obj = new_mesh(name, lambda bm: box(bm, *scale))
        obj.location = loc
    else:
        obj = new_mesh(name, builder)
        obj.location = loc
        obj.scale = scale
    assign(obj, mat)
    mark(obj, "furniture")
    obj.parent = parent
    return link(obj)


def build_bed(parent=None, name="bed"):
    wood = material("Wood", "#6b4634", 0.55)
    cloth = material("Linen", "#f3efe6", 0.8)
    duvet = material("Duvet", "#c46b62", 0.75)
    root = empty(name, parent, (0, 0, 0), "prop")
    part("bed_frame", root, (0, 0.05, 0.28), (1.15, 1.9, 0.16), wood)
    part("bed_mattress", root, (0, 0.02, 0.42), (1.02, 1.7, 0.16), cloth)
    part("bed_duvet", root, (0, -0.15, 0.52), (1.04, 1.15, 0.1), duvet)
    part("bed_pillow_l", root, (-0.22, 0.62, 0.56), (0.38, 0.28, 0.1), cloth)
    part("bed_pillow_r", root, (0.22, 0.62, 0.56), (0.38, 0.28, 0.1), cloth)
    part("bed_head", root, (0, 0.88, 0.62), (1.16, 0.08, 0.55), wood)
    return root


def build_fridge(parent=None, name="fridge"):
    body = material("Appliance", "#f4f1ea", 0.35, 0.05)
    metal = material("Metal", "#8d9298", 0.28, 0.6)
    root = empty(name, parent, (0, 0, 0), "prop")
    part("fridge_body", root, (0, 0.05, 0.85), (0.74, 0.68, 1.7), body)
    part("fridge_seam", root, (0, -0.3, 0.95), (0.7, 0.02, 0.01), metal)
    part("fridge_handle", root, (0.22, -0.32, 1.15), (0.04, 0.04, 0.55), metal)
    return root


def build_desk(parent=None, name="desk"):
    wood = material("DeskWood", "#8a5a3a", 0.5)
    dark = material("DeskDark", "#3a2c24", 0.45)
    paper = material("Paper", "#f7f1e4", 0.7)
    root = empty(name, parent, (0, 0, 0), "prop")
    part("desk_top", root, (0, 0.05, 0.74), (1.1, 0.58, 0.06), wood)
    for i, x in enumerate((-0.48, 0.48)):
        for j, y in enumerate((0.22, -0.16)):
            part(f"desk_leg_{i}{j}", root, (x, y, 0.36), (0.06, 0.06, 0.72), wood)
    part("desk_book", root, (0.28, 0.05, 0.8), (0.22, 0.16, 0.04), paper)
    part("desk_book_2", root, (0.3, 0.05, 0.84), (0.18, 0.14, 0.03), dark)
    # Chair toward the user (-Y).
    part("chair_seat", root, (0, -0.55, 0.46), (0.42, 0.42, 0.06), dark)
    part("chair_back", root, (0, -0.74, 0.78), (0.42, 0.06, 0.42), dark)
    return root


def build_sofa(parent=None, name="sofa"):
    fabric = material("Sofa", "#a85b4a", 0.78)
    root = empty(name, parent, (0, 0, 0), "prop")
    part("sofa_base", root, (0, 0, 0.28), (1.7, 0.7, 0.28), fabric)
    part("sofa_back", root, (0, 0.28, 0.58), (1.7, 0.16, 0.42), fabric)
    part("sofa_arm_l", root, (-0.78, -0.02, 0.48), (0.16, 0.7, 0.32), fabric)
    part("sofa_arm_r", root, (0.78, -0.02, 0.48), (0.16, 0.7, 0.32), fabric)
    part("sofa_cushion_l", root, (-0.38, -0.05, 0.46), (0.7, 0.55, 0.12), fabric)
    part("sofa_cushion_r", root, (0.38, -0.05, 0.46), (0.7, 0.55, 0.12), fabric)
    return root


def build_cupboard(parent=None, name="cupboard"):
    wood = material("CupWood", "#7a5238", 0.52)
    metal = material("CupMetal", "#c5c8cc", 0.3, 0.4)
    root = empty(name, parent, (0, 0, 0), "prop")
    part("cup_body", root, (0, 0, 0.75), (0.7, 0.5, 1.5), wood)
    part("cup_top", root, (0, 0, 1.52), (0.76, 0.56, 0.04), metal)
    part("cup_handle", root, (0.16, -0.27, 0.9), (0.03, 0.03, 0.28), metal)
    return root


def build_counter(parent=None, name="counter"):
    wood = material("CounterWood", "#5c3a32", 0.48)
    stone = material("Stone", "#d9d3c8", 0.4)
    cup = material("Cup", "#f4efe6", 0.35)
    root = empty(name, parent, (0, 0, 0), "prop")
    part("counter_base", root, (0, 0.05, 0.5), (2.2, 0.62, 1.0), wood)
    part("counter_top", root, (0, 0.0, 1.02), (2.3, 0.72, 0.06), stone)
    part("counter_cup", root, (-0.4, -0.1, 1.12), (0.08, 0.08, 0.1), cup, lambda bm: cylinder(bm, 1, 1, 12))
    part("counter_plant", root, (0.7, 0.0, 1.2), (0.12, 0.12, 0.16), material("Leaf", "#3f6b45", 0.6), lambda bm: uv_sphere(bm, 1, 10, 8))
    return root


def build_bench(parent=None, name="bench"):
    wood = material("BenchWood", "#8d6848", 0.55)
    metal = material("BenchMetal", "#3e4650", 0.4, 0.35)
    root = empty(name, parent, (0, 0, 0), "prop")
    part("bench_seat", root, (0, 0, 0.46), (1.25, 0.42, 0.06), wood)
    part("bench_back", root, (0, 0.18, 0.72), (1.25, 0.06, 0.36), wood)
    for i, x in enumerate((-0.5, 0.5)):
        part(f"bench_leg_{i}", root, (x, 0, 0.22), (0.06, 0.32, 0.44), metal)
    return root


FURNITURE = {
    "bed": build_bed,
    "fridge": build_fridge,
    "desk": build_desk,
    "sofa": build_sofa,
    "cupboard": build_cupboard,
    "counter": build_counter,
    "bench": build_bench,
}


def place_prop(kind: str, prop_id: str, x: float, z: float, use_x: float, use_z: float, parent):
    root = FURNITURE[kind](parent, prop_id)
    root.location = (x, -z, 0.0)
    dx, dz = use_x - x, use_z - z
    if abs(dx) + abs(dz) > 0.01:
        root.rotation_euler[2] = math.atan2(dx, dz)
    root["hearth_id"] = prop_id
    root["hearth_kind"] = "prop"
    return root


# --- city -------------------------------------------------------------------

STRUCTURES = [
    {
        "id": "ash-house",
        "kind": "house",
        "minX": 4,
        "minZ": 3,
        "maxX": 16,
        "maxZ": 13,
        "plaster": "#e4d0bc",
        "roof": "#a24b38",
        "door": "#2f5c49",
        "trim": "#f4efe6",
        "floor": "#b8885c",
        "doorX": 10,
        "floorTop": 0.34,
    },
    {
        "id": "birch-house",
        "kind": "house",
        "minX": -18,
        "minZ": 3,
        "maxX": -7,
        "maxZ": 12,
        "plaster": "#d5ddd0",
        "roof": "#3c4454",
        "door": "#8a4630",
        "trim": "#f6f3ec",
        "floor": "#c4a27a",
        "doorX": -12.5,
        "floorTop": 0.34,
    },
    {
        "id": "cedar-house",
        "kind": "house",
        "minX": -34,
        "minZ": 4,
        "maxX": -24,
        "maxZ": 12,
        "plaster": "#f0e4d2",
        "roof": "#6a4632",
        "door": "#2c486c",
        "trim": "#f7f1e6",
        "floor": "#c9a56e",
        "doorX": -29,
        "floorTop": 0.34,
    },
    {
        "id": "cinder-green",
        "kind": "pavilion",
        "minX": 20,
        "minZ": 6,
        "maxX": 31,
        "maxZ": 15,
        "plaster": "#f3e6d4",
        "roof": "#e07a5f",
        "door": "#5c3a32",
        "trim": "#f8f1e6",
        "floor": "#d8c4a4",
        "doorX": None,
        "floorTop": 0.2,
    },
]

PROPS = [
    ("fridge", "ash-fridge", "ash-house", 5.15, 4.15, 6.55, 4.15),
    ("bed", "ash-bed", "ash-house", 13.55, 4.55, 13.55, 6.35),
    ("desk", "ash-desk", "ash-house", 14.55, 7.15, 13.15, 7.15),
    ("sofa", "ash-sofa", "ash-house", 7.1, 11.35, 7.1, 10.05),
    ("bed", "birch-bed", "birch-house", -10.2, 10.15, -12.15, 10.15),
    ("cupboard", "birch-cupboard", "birch-house", -16.35, 4.35, -14.7, 4.35),
    ("bench", "cedar-bench", "cedar-house", -29, 8.3, -29, 6.85),
    ("cupboard", "cedar-cupboard", "cedar-house", -32.2, 5.35, -30.6, 5.35),
    ("counter", "green-counter", "cinder-green", 25.6, 12.7, 25.6, 11.15),
    ("bench", "green-bench", "cinder-green", 22.4, 4.15, 22.4, 3.15),
]

TREES = [
    (1.6, 8.2, 1.05),
    (18.4, 10.2, 1.15),
    (-21.4, 6.4, 0.95),
    (-21.2, 12.4, 1.2),
    (34.2, 9.2, 1.25),
    (29.5, 18.4, 1.05),
    (37.2, 16.2, 0.9),
    (-8.5, -14.2, 1.15),
    (16.5, -14.6, 1.2),
    (-28.0, -13.6, 1.0),
]

LAMPS = [(-26, -4.6), (-8, -4.6), (6, -4.6), (20, -4.6), (34, -4.6)]


def along_x(structure, z, x0, x1, gap, facing, exterior, surface, window, h=2.7):
    spans = [(x0, gap[0]), (gap[1], x1)] if gap else [(x0, x1)]
    walls = []
    for a, b in spans:
        if b - a < 0.25:
            continue
        walls.append(
            {
                "structure": structure,
                "x": (a + b) / 2,
                "z": z,
                "sx": b - a,
                "sz": THICK,
                "h": h,
                "facing": facing,
                "exterior": exterior,
                "surface": surface,
                "window": window and b - a > 2.2,
            }
        )
    return walls


def along_z(structure, x, z0, z1, gap, facing, exterior, surface, window, h=2.7):
    spans = [(z0, gap[0]), (gap[1], z1)] if gap else [(z0, z1)]
    walls = []
    for a, b in spans:
        if b - a < 0.25:
            continue
        walls.append(
            {
                "structure": structure,
                "x": x,
                "z": (a + b) / 2,
                "sx": THICK,
                "sz": b - a,
                "h": h,
                "facing": facing,
                "exterior": exterior,
                "surface": surface,
                "window": window and b - a > 2.2,
            }
        )
    return walls


def house_walls(spec: dict) -> list[dict]:
    door = None if spec["doorX"] is None else (spec["doorX"] - 1.05, spec["doorX"] + 1.05)
    walls = []
    if spec["kind"] == "pavilion":
        walls += along_x(spec["id"], spec["maxZ"], spec["minX"], spec["maxX"], None, "n", True, "plaster", True, 2.55)
        walls += along_z(spec["id"], spec["minX"], spec["minZ"], spec["maxZ"], None, "w", True, "plaster", True, 2.55)
        walls += along_z(spec["id"], spec["maxX"], spec["minZ"], spec["maxZ"], None, "e", True, "plaster", True, 2.55)
        return walls
    walls += along_x(spec["id"], spec["minZ"], spec["minX"], spec["maxX"], door, "s", True, "plaster", True)
    walls += along_x(spec["id"], spec["maxZ"], spec["minX"], spec["maxX"], None, "n", True, "plaster", True)
    walls += along_z(spec["id"], spec["minX"], spec["minZ"], spec["maxZ"], None, "w", True, "plaster", True)
    walls += along_z(spec["id"], spec["maxX"], spec["minZ"], spec["maxZ"], None, "e", True, "plaster", True)
    walls += along_x(
        spec["id"],
        spec["minZ"] - 0.7,
        spec["minX"],
        spec["maxX"],
        (spec["doorX"] - 1.25, spec["doorX"] + 1.25),
        "s",
        True,
        "hedge",
        False,
        0.82,
    )
    if spec["id"] == "ash-house":
        walls += along_x(spec["id"], 8.15, spec["minX"], spec["maxX"], (9.0, 11.0), "n", False, "plaster", False)
        walls += along_z(spec["id"], 9.05, spec["minZ"], 8.15, (4.85, 6.85), "e", False, "plaster", False)
    if spec["id"] == "birch-house":
        walls += along_x(spec["id"], 8.0, spec["minX"], spec["maxX"], (-13.5, -11.5), "n", False, "plaster", False)
    return walls


def windowed_wall(wall: dict, mat, glass, trim, parent, index: int):
    name = f"{wall['structure']}_wall_{wall['facing']}_{index}"
    along_x_axis = wall["sx"] >= wall["sz"]
    length = wall["sx"] if along_x_axis else wall["sz"]
    win = min(1.2, length * 0.38)
    sill = 0.95
    win_h = 1.15
    top = wall["h"] - (sill + win_h)
    pieces = []
    if along_x_axis:
        pieces.append(("bottom", wall["x"], wall["z"], wall["sx"], wall["sz"], sill, 0))
        pieces.append(("top", wall["x"], wall["z"], wall["sx"], wall["sz"], max(top, 0.08), sill + win_h))
        side = (wall["sx"] - win) * 0.5
        pieces.append(("left", wall["x"] - (win + side) * 0.5, wall["z"], side, wall["sz"], win_h, sill))
        pieces.append(("right", wall["x"] + (win + side) * 0.5, wall["z"], side, wall["sz"], win_h, sill))
        pieces.append(("glass", wall["x"], wall["z"], win * 0.92, 0.04, win_h * 0.9, sill + 0.06))
    else:
        pieces.append(("bottom", wall["x"], wall["z"], wall["sx"], wall["sz"], sill, 0))
        pieces.append(("top", wall["x"], wall["z"], wall["sx"], wall["sz"], max(top, 0.08), sill + win_h))
        side = (wall["sz"] - win) * 0.5
        pieces.append(("left", wall["x"], wall["z"] - (win + side) * 0.5, wall["sx"], side, win_h, sill))
        pieces.append(("right", wall["x"], wall["z"] + (win + side) * 0.5, wall["sx"], side, win_h, sill))
        pieces.append(("glass", wall["x"], wall["z"], 0.04, win * 0.92, win_h * 0.9, sill + 0.06))
    first = None
    for label, x, z, sx, sz, h, base in pieces:
        use = glass if label == "glass" else mat
        obj = box_obj(
            f"{name}_{label}",
            x,
            z,
            sx,
            sz,
            h,
            base,
            use,
            parent,
            "wall",
            hearth_structure=wall["structure"],
            hearth_facing=wall["facing"],
            hearth_exterior=1 if wall["exterior"] else 0,
        )
        if first is None:
            first = obj
    # Sill trim on the outside.
    outward = {"n": (0, 1), "s": (0, -1), "e": (1, 0), "w": (-1, 0)}[wall["facing"]]
    box_obj(
        f"{name}_sill",
        wall["x"] + outward[0] * 0.08,
        wall["z"] + outward[1] * 0.08,
        win + 0.08 if along_x_axis else 0.12,
        0.12 if along_x_axis else win + 0.08,
        0.04,
        sill,
        trim,
        parent,
        "trim",
        hearth_structure=wall["structure"],
    )
    return first


def gable(spec: dict, parent, mat):
    overhang = 0.35
    rise = 1.25
    base = 2.7
    hx0, hx1 = spec["minX"] - overhang, spec["maxX"] + overhang
    z0, z1 = spec["minZ"] - overhang, spec["maxZ"] + overhang
    mid = (spec["minZ"] + spec["maxZ"]) * 0.5

    def build(bm):
        verts = [
            bm.verts.new((hx0, -z0, base)),
            bm.verts.new((hx0, -z1, base)),
            bm.verts.new((hx0, -mid, base + rise)),
            bm.verts.new((hx1, -z0, base)),
            bm.verts.new((hx1, -z1, base)),
            bm.verts.new((hx1, -mid, base + rise)),
        ]
        bm.faces.new((verts[0], verts[1], verts[2]))
        bm.faces.new((verts[3], verts[5], verts[4]))
        bm.faces.new((verts[0], verts[3], verts[4], verts[1]))
        bm.faces.new((verts[0], verts[2], verts[5], verts[3]))
        bm.faces.new((verts[1], verts[4], verts[5], verts[2]))

    obj = new_mesh(f"{spec['id']}_roof", build)
    assign(obj, mat)
    mark(obj, "roof", hearth_structure=spec["id"], hearth_exterior=1)
    obj.parent = parent
    return link(obj)


def build_field():
    """Lawn past the neighborhood so the ground does not end in a cliff."""
    mat = material("Field", "#6d914c", 0.96)

    def build(bm):
        span = 180.0
        verts = [
            bm.verts.new((-span, -span, -0.05)),
            bm.verts.new((span, -span, -0.05)),
            bm.verts.new((span, span, -0.05)),
            bm.verts.new((-span, span, -0.05)),
        ]
        bm.faces.new(verts)

    obj = new_mesh("field", build)
    assign(obj, mat)
    mark(obj, "ground")
    return link(obj)


def build_ground():
    width, height = 1056, 576

    def noise(x: float, z: float) -> float:
        return abs(math.sin(x * 0.37 + math.sin(z * 0.21) * 3.0) * math.cos(z * 0.19 + x * 0.05))

    def tone(x: float, z: float) -> tuple[float, float, float]:
        if -9.5 <= z <= -3.05 and -40 <= x <= 42:
            if abs(z + 6.2) < 0.12 and int(math.floor(x)) % 4 in (0, 1):
                return (0.86, 0.84, 0.78)
            grain = 0.03 * (noise(x * 3, z * 3) - 0.5)
            return (0.24 + grain, 0.26 + grain, 0.3 + grain)
        if -0.55 <= z <= 2.15 and -40 <= x <= 42:
            shade = 0.04 * noise(x, z)
            return (0.79 - shade, 0.75 - shade, 0.70 - shade)
        for door_x, z_top in ((10, 3.1), (-12.5, 3.1), (-29, 4.1), (25.6, 6.1)):
            if abs(x - door_x) < 0.7 and -0.2 <= z <= z_top:
                return (0.72, 0.67, 0.62)
        if 18 <= x <= 36 and 3 <= z <= 18:
            return (0.85, 0.80, 0.71)
        n = noise(x, z)
        return (0.42 + n * 0.12, 0.55 + n * 0.1, 0.32 + n * 0.05)

    buf = array.array("f", [0.0]) * (width * height * 4)
    for py in range(height):
        z = MINZ + (py + 0.5) / height * (MAXZ - MINZ)
        for px in range(width):
            x = MINX + (px + 0.5) / width * (MAXX - MINX)
            r, g, b = tone(x, z)
            i = (py * width + px) * 4
            buf[i] = r
            buf[i + 1] = g
            buf[i + 2] = b
            buf[i + 3] = 1.0
    image = bpy.data.images.new("cinder_ground", width=width, height=height, alpha=False)
    image.pixels.foreach_set(buf)
    image.pack()

    mat = material("Ground", "#ffffff", 0.92)
    tex = mat.node_tree.nodes.new("ShaderNodeTexImage")
    tex.image = image
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    mat.node_tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    mat.use_backface_culling = False

    def build(bm):
        verts = [
            bm.verts.new((MINX, -MAXZ, 0)),
            bm.verts.new((MAXX, -MAXZ, 0)),
            bm.verts.new((MAXX, -MINZ, 0)),
            bm.verts.new((MINX, -MINZ, 0)),
        ]
        face = bm.faces.new(verts)
        layer = bm.loops.layers.uv.new("UVMap")
        for loop in face.loops:
            world_x = loop.vert.co.x
            world_z = -loop.vert.co.y
            loop[layer].uv = ((world_x - MINX) / (MAXX - MINX), (world_z - MINZ) / (MAXZ - MINZ))

    obj = new_mesh("ground", build)
    assign(obj, mat)
    mark(obj, "ground")
    return link(obj)


def build_tree(parent, x: float, z: float, scale: float, index: int):
    trunk_mat = material("Bark", "#6a4a32", 0.8)
    leaf_mat = material("Foliage", "#4f7a3d", 0.7)
    root = empty(f"tree_{index}", parent, (x, -z, 0), "tree")
    trunk = new_mesh(f"tree_{index}_trunk", lambda bm: cylinder(bm, 0.16 * scale, 1.3 * scale, 8))
    trunk.location = (0, 0, 0.65 * scale)
    assign(trunk, trunk_mat)
    mark(trunk, "tree")
    trunk.parent = root
    link(trunk)
    for n, (ox, oy, oz, rad) in enumerate(((0, 0, 1.7, 0.7), (-0.28, 0.1, 1.45, 0.45), (0.25, -0.12, 1.5, 0.42))):
        leaf = new_mesh(f"tree_{index}_leaf_{n}", lambda bm, rad=rad, scale=scale: uv_sphere(bm, rad * scale, 12, 8))
        leaf.location = (ox * scale, oy * scale, oz * scale)
        assign(leaf, leaf_mat)
        mark(leaf, "tree")
        leaf.parent = root
        link(leaf)
    return root


def build_lamp(parent, x: float, z: float, index: int):
    metal = material("LampMetal", "#2e343c", 0.35, 0.45)
    glow = material("LampGlow", "#ffd7a8", 0.4)
    glow.node_tree.nodes["Principled BSDF"].inputs["Emission Color"].default_value = hex_color("#ffd2a8")
    glow.node_tree.nodes["Principled BSDF"].inputs["Emission Strength"].default_value = 0.4
    root = empty(f"lamp_{index}", parent, (x, -z, 0), "lamp")
    pole = new_mesh(f"lamp_{index}_pole", lambda bm: cylinder(bm, 0.06, 3.1, 10))
    pole.location = (0, 0, 1.55)
    assign(pole, metal)
    mark(pole, "lamp")
    pole.parent = root
    link(pole)
    head = new_mesh(f"lamp_{index}_head", lambda bm: uv_sphere(bm, 0.16, 12, 10))
    head.location = (0, 0, 3.15)
    head.scale = (1, 1, 0.7)
    assign(head, glow)
    mark(head, "lamp")
    head.parent = root
    link(head)
    empty(f"lamp_{index}_socket", root, (0, 0, 3.15), "light_socket", hearth_structure="cinder-street")
    return root


def build_city() -> None:
    chunks: dict[str, bpy.types.Object] = {}

    def chunk(chunk_id: str) -> bpy.types.Object:
        if chunk_id not in chunks:
            node = empty(f"chunk_{chunk_id}", None, (0, 0, 0), "chunk", hearth_chunk=chunk_id)
            chunks[chunk_id] = node
        return chunks[chunk_id]

    build_field()
    build_ground()
    plaster_cache = {}
    for spec in STRUCTURES:
        parent = chunk(spec["id"])
        plaster = material(f"Plaster_{spec['id']}", spec["plaster"], 0.9)
        roof_mat = material(f"Roof_{spec['id']}", spec["roof"], 0.62)
        trim = material(f"Trim_{spec['id']}", spec["trim"], 0.55)
        floor_mat = material(f"Floor_{spec['id']}", spec["floor"], 0.55)
        glass = material(f"Glass_{spec['id']}", "#b7d4e2", 0.08, 0.0, 0.35)
        hedge = material("Hedge", "#5f8448", 0.9)
        plaster_cache[spec["id"]] = plaster
        floor_h = 0.08
        top = spec["floorTop"]
        box_obj(
            f"{spec['id']}_floor",
            (spec["minX"] + spec["maxX"]) * 0.5,
            (spec["minZ"] + spec["maxZ"]) * 0.5,
            spec["maxX"] - spec["minX"] - 0.28,
            spec["maxZ"] - spec["minZ"] - 0.28,
            floor_h,
            top - floor_h,
            floor_mat,
            parent,
            "floor",
            hearth_structure=spec["id"],
        )
        for index, wall in enumerate(house_walls(spec)):
            mat = hedge if wall["surface"] == "hedge" else plaster
            kind = "hedge" if wall["surface"] == "hedge" else "wall"
            if wall["window"] and wall["surface"] == "plaster":
                windowed_wall(wall, mat, glass, trim, parent, index)
            else:
                box_obj(
                    f"{spec['id']}_wall_{wall['facing']}_{index}",
                    wall["x"],
                    wall["z"],
                    wall["sx"],
                    wall["sz"],
                    wall["h"],
                    0,
                    mat,
                    parent,
                    kind,
                    hearth_structure=spec["id"],
                    hearth_facing=wall["facing"],
                    hearth_exterior=1 if wall["exterior"] else 0,
                )
        if spec["kind"] == "house" and spec["doorX"] is not None:
            gable(spec, parent, roof_mat)
            hinge = empty(
                f"{spec['id']}_door",
                parent,
                (spec["doorX"] - 0.52, -spec["minZ"], 0),
                "door",
                hearth_structure=spec["id"],
            )
            door = new_mesh(f"{spec['id']}_door_panel", lambda bm: box(bm, 1.05, 0.07, 2.15))
            door.location = (0.52, 0, 1.08)
            assign(door, material(f"Door_{spec['id']}", spec["door"], 0.5))
            mark(door, "door_panel", hearth_structure=spec["id"])
            door.parent = hinge
            link(door)
            box_obj(
                f"{spec['id']}_chimney" if spec["id"] == "ash-house" else f"{spec['id']}_ridge",
                (spec["minX"] + spec["maxX"]) * 0.5 if spec["id"] != "ash-house" else spec["maxX"] - 1.4,
                (spec["minZ"] + spec["maxZ"]) * 0.5,
                0.4 if spec["id"] == "ash-house" else spec["maxX"] - spec["minX"],
                0.4 if spec["id"] == "ash-house" else 0.16,
                0.7 if spec["id"] == "ash-house" else 0.08,
                3.5 if spec["id"] == "ash-house" else 3.85,
                roof_mat,
                parent,
                "roof",
                hearth_structure=spec["id"],
            )
            empty(
                f"{spec['id']}_light",
                parent,
                ((spec["minX"] + spec["maxX"]) * 0.5, -((spec["minZ"] + spec["maxZ"]) * 0.5), 2.4),
                "light_socket",
                hearth_structure=spec["id"],
            )
        else:
            box_obj(
                f"{spec['id']}_awning",
                (spec["minX"] + spec["maxX"]) * 0.5,
                (spec["minZ"] + spec["maxZ"]) * 0.5,
                spec["maxX"] - spec["minX"] + 0.6,
                spec["maxZ"] - spec["minZ"] + 0.4,
                0.08,
                2.55,
                roof_mat,
                parent,
                "awning",
                hearth_structure=spec["id"],
            )
            for corner, cx, cz in (("sw", spec["minX"], spec["minZ"]), ("se", spec["maxX"], spec["minZ"])):
                box_obj(
                    f"{spec['id']}_post_{corner}",
                    cx,
                    cz,
                    0.12,
                    0.12,
                    2.55,
                    0,
                    trim,
                    parent,
                    "trim",
                    hearth_structure=spec["id"],
                )
            empty(
                f"{spec['id']}_light",
                parent,
                ((spec["minX"] + spec["maxX"]) * 0.5, -((spec["minZ"] + spec["maxZ"]) * 0.5), 2.3),
                "light_socket",
                hearth_structure=spec["id"],
            )

    street = chunk("cinder-street")
    for kind, prop_id, chunk_id, x, z, use_x, use_z in PROPS:
        place_prop(kind, prop_id, x, z, use_x, use_z, chunk(chunk_id))
    for index, (x, z, scale) in enumerate(TREES):
        # Park trees live with the green; street trees with the lane; yard trees with the nearest house chunk.
        if z > 2 and x > 18:
            parent = chunk("cinder-green")
        elif z < 2:
            parent = street
        elif x > 2:
            parent = chunk("ash-house")
        elif x > -22:
            parent = chunk("birch-house")
        else:
            parent = chunk("cedar-house")
        build_tree(parent, x, z, scale, index)
    for index, (x, z) in enumerate(LAMPS):
        build_lamp(street, x, z, index)

    # A rug so the Ash living room reads as furnished, still a labeled stand-in.
    box_obj(
        "ash_rug",
        10.2,
        10.6,
        3.2,
        2.2,
        0.02,
        0.34,
        material("Rug", "#8c3d45", 0.85),
        chunk("ash-house"),
        "dressing",
        hearth_structure="ash-house",
    )


def write_manifest(files: list[str]) -> None:
    import json

    manifest = {
        "status": "placeholder",
        "note": "Every mesh listed here is a temporary Blender stand-in. The art path is the .blend source exported to glTF. These are not final sculpts.",
        "files": files,
    }
    path = os.path.join(ROOT, "art", "manifest.json")
    with open(path, "w", encoding="utf-8") as handle:
        json.dump(manifest, handle, indent=2)
        handle.write("\n")


def main() -> None:
    enable_gltf()
    os.makedirs(MODEL_DIR, exist_ok=True)
    os.makedirs(os.path.join(BLEND_DIR, "characters"), exist_ok=True)
    os.makedirs(os.path.join(BLEND_DIR, "furniture"), exist_ok=True)
    os.makedirs(os.path.join(BLEND_DIR, "city"), exist_ok=True)

    fresh()
    build_person()
    save_blend(os.path.join(BLEND_DIR, "characters", "person.blend"))
    export_glb(os.path.join(MODEL_DIR, "person.glb"))

    fresh()
    cursor = 0.0
    for kind, builder in FURNITURE.items():
        root = builder(None, kind)
        root.location = (cursor, 0, 0)
        cursor += 3.0
    save_blend(os.path.join(BLEND_DIR, "furniture", "furniture.blend"))
    export_glb(os.path.join(MODEL_DIR, "furniture.glb"))

    fresh()
    build_city()
    save_blend(os.path.join(BLEND_DIR, "city", "cinder-lane.blend"))
    export_glb(os.path.join(MODEL_DIR, "cinder-lane.glb"))

    write_manifest(
        [
            "art/blender/characters/person.blend",
            "art/blender/furniture/furniture.blend",
            "art/blender/city/cinder-lane.blend",
            "public/models/person.glb",
            "public/models/furniture.glb",
            "public/models/cinder-lane.glb",
        ]
    )
    print("HEARTH_ASSETS_OK")


if __name__ == "__main__":
    try:
        main()
    except Exception:
        traceback.print_exc()
        sys.exit(1)
