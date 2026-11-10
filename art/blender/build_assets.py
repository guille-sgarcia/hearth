"""Author Hearth's labeled placeholder models in Blender and export glTF.

These meshes are the art path: .blend sources, exported into the engine.
They are stylized models for Cinder Lane, not engine-built placeholders.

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

MINX, MAXX = -46.0, 50.0
MINZ, MAXZ = -32.0, 36.0
THICK = 0.22
STATUS = "stylized"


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
    obj["hearth_note"] = "Stylized Blender model for the Cinder Lane slice."
    for key, value in extra.items():
        obj[key] = value
    return obj


def smooth(mesh: bpy.types.Mesh) -> None:
    for poly in mesh.polygons:
        poly.use_smooth = True


def mottled(name: str, color: str, roughness: float = 0.82) -> bpy.types.Material:
    mat = material(name, color, roughness)
    base = hex_color(color)
    size = 48
    buf = array.array("f", [0.0]) * (size * size * 4)
    for py in range(size):
        for px in range(size):
            n = abs(math.sin(px * 0.7) * math.cos(py * 0.55)) * 0.08
            i = (py * size + px) * 4
            buf[i] = min(1, base[0] * (0.92 + n))
            buf[i + 1] = min(1, base[1] * (0.92 + n))
            buf[i + 2] = min(1, base[2] * (0.92 + n))
            buf[i + 3] = 1
    image = bpy.data.images.new(name + "_tex", width=size, height=size, alpha=False)
    image.pixels.foreach_set(buf)
    image.pack()
    tex = mat.node_tree.nodes.new("ShaderNodeTexImage")
    tex.image = image
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    mat.node_tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    return mat


def shingles(name: str, color: str) -> bpy.types.Material:
    mat = material(name, color, 0.72)
    base = hex_color(color)
    width, height = 64, 32
    buf = array.array("f", [0.0]) * (width * height * 4)
    for py in range(height):
        band = 0.82 if (py // 4) % 2 == 0 else 1.0
        for px in range(width):
            stagger = 0.9 if ((px + (8 if (py // 4) % 2 else 0)) % 16) < 1 else 1.0
            i = (py * width + px) * 4
            shade = band * stagger
            buf[i] = min(1, base[0] * shade)
            buf[i + 1] = min(1, base[1] * shade)
            buf[i + 2] = min(1, base[2] * shade)
            buf[i + 3] = 1
    image = bpy.data.images.new(name + "_tex", width=width, height=height, alpha=False)
    image.pixels.foreach_set(buf)
    image.pack()
    tex = mat.node_tree.nodes.new("ShaderNodeTexImage")
    tex.image = image
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    mat.node_tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    return mat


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
    skin = material("Skin", "#e0a882", 0.46)
    hair_mat = material("Hair", "#3a2a24", 0.38)
    top = material("Top", "#c4533a", 0.62)
    bottom = material("Bottom", "#2c3a4e", 0.7)
    shoes_mat = material("Shoes", "#2a2420", 0.42)
    eye_mat = material("Eye", "#3d6b4f", 0.22)
    white = material("EyeWhite", "#f7f4ef", 0.18)
    brow_mat = material("Brow", "#2a211c", 0.48)
    lip = material("Lip", "#b15a55", 0.4)
    catch = material("Catch", "#ffffff", 0.12)
    catch.node_tree.nodes["Principled BSDF"].inputs["Emission Strength"].default_value = 0.55
    catch.node_tree.nodes["Principled BSDF"].inputs["Emission Color"].default_value = hex_color("#fff8ee")

    root = empty("person", None, (0, 0, 0), "character")
    hips = empty("hips", root, (0, 0, 0.92), "bone")

    def solid(name, parent, loc, scale, mat, kind, builder=None, **extra):
        if builder is None:
            obj = new_mesh(name, lambda bm, scale=scale: box(bm, scale[0], scale[1], scale[2]))
        else:
            obj = new_mesh(name, builder)
            obj.scale = scale
        obj.location = loc
        assign(obj, mat)
        mark(obj, kind, **extra)
        obj.parent = parent
        return link(obj)

    def limb(name, parent, loc, length, radius, mat):
        joint = empty(name, parent, loc, "bone")
        mesh = new_mesh(name + "_mesh", lambda bm, radius=radius, length=length: cylinder(bm, radius, length, 18))
        mesh.location = (0, 0, -length * 0.5)
        assign(mesh, mat)
        mark(mesh, "body")
        mesh.parent = joint
        link(mesh)
        return joint

    leg_l = limb("leg_l", hips, (-0.1, 0, -0.02), 0.42, 0.09, bottom)
    shin_l = limb("shin_l", leg_l, (0, 0, -0.42), 0.38, 0.07, bottom)
    leg_r = limb("leg_r", hips, (0.1, 0, -0.02), 0.42, 0.09, bottom)
    shin_r = limb("shin_r", leg_r, (0, 0, -0.42), 0.38, 0.07, bottom)

    for side, shin in (("l", shin_l), ("r", shin_r)):
        shoe = solid(f"shoe_{side}", shin, (0, -0.06, -0.4), (0.12, 0.22, 0.08), shoes_mat, "body")
        solid(f"sole_{side}", shoe, (0, -0.01, -0.045), (0.13, 0.24, 0.025), shoes_mat, "body")

    torso = empty("torso", hips, (0, 0, 0.08), "bone")
    chest = solid("chest", torso, (0, 0, 0.22), (1, 1, 1), skin, "body", lambda bm: uv_sphere(bm, 0.13, 24, 16))
    chest.scale = (1.05, 0.7, 1.0)
    solid("waist", torso, (0, 0, 0.04), (1, 1, 1), bottom, "body", lambda bm: uv_sphere(bm, 0.12, 16, 12)).scale = (1.15, 0.85, 0.7)
    solid("neck", torso, (0, 0, 0.42), (0.09, 0.08, 0.1), skin, "body", lambda bm: cylinder(bm, 0.045, 0.1, 14))

    def shirt(style, scale, loc, extra=None):
        mesh = solid(
            f"clothes_{style}",
            torso,
            loc,
            scale,
            top,
            "clothes",
            lambda bm, scale=scale: uv_sphere(bm, 0.17, 22, 14),
            hearth_clothes=style,
        )
        mesh.scale = scale
        if extra:
            extra(mesh)
        return mesh

    shirt("tee", (1.35, 0.95, 1.25), (0, -0.02, 0.16))
    collar = shirt("collar", (1.32, 0.92, 1.32), (0, -0.02, 0.18))
    solid("clothes_collar_band", collar, (0, -0.02, 0.16), (0.16, 0.08, 0.05), top, "clothes", hearth_clothes="collar")
    wrap = shirt("wrap", (1.4, 0.98, 1.35), (0, -0.03, 0.16))
    solid("clothes_wrap_fold", wrap, (0.04, -0.12, 0.02), (0.18, 0.02, 0.28), top, "clothes", hearth_clothes="wrap")

    def arm(side, x):
        upper = limb(f"arm_{side}", torso, (x, 0, 0.34), 0.26, 0.048, skin)
        fore = limb(f"fore_{side}", upper, (0, 0, -0.26), 0.24, 0.04, skin)
        solid(f"hand_{side}", fore, (0, 0, -0.28), (0.9, 0.55, 1.05), skin, "body", lambda bm: uv_sphere(bm, 0.042, 12, 10))
        for style, radius, length in (("tee", 0.058, 0.18), ("collar", 0.06, 0.24), ("wrap", 0.062, 0.26)):
            sleeve = solid(
                f"clothes_{style}_sleeve_{side}",
                upper,
                (0, 0, -0.08),
                (1, 1, 1),
                top,
                "clothes",
                lambda bm, radius=radius, length=length: cylinder(bm, radius, length, 14),
                hearth_clothes=style,
            )
            sleeve.location = (0, 0, -length * 0.35)
        return upper

    arm("l", -0.24)
    arm("r", 0.24)

    head = empty("head", torso, (0, 0, 0.58), "bone")
    skull = solid("skull", head, (0, 0, 0.02), (0.98, 0.96, 1.08), skin, "body", lambda bm: uv_sphere(bm, 0.13, 28, 20))
    skull.scale = (0.98, 0.96, 1.08)
    for side, x in (("l", -0.12), ("r", 0.12)):
        ear = solid(f"ear_{side}", head, (x, -0.01, 0.0), (0.35, 0.55, 0.7), skin, "body", lambda bm: uv_sphere(bm, 0.035, 10, 8))
        ear.scale = (0.45, 0.55, 0.85)

    def eye(side, x):
        pivot = empty(f"eye_{side}", head, (x, -0.105, 0.02), "bone")
        ball = solid(f"eye_white_{side}", pivot, (0, 0, 0), (1.15, 0.55, 1.05), white, "face", lambda bm: uv_sphere(bm, 0.03, 14, 10))
        ball.scale = (1.15, 0.5, 1.05)
        iris = solid(f"iris_{side}", pivot, (0, -0.02, 0), (1, 1, 1), eye_mat, "face", lambda bm: uv_sphere(bm, 0.016, 12, 8))
        solid(f"pupil_{side}", iris, (0, -0.01, 0), (1, 1, 1), brow_mat, "face", lambda bm: uv_sphere(bm, 0.008, 8, 6))
        solid(f"catch_{side}", iris, (0.006, -0.012, 0.006), (1, 1, 1), catch, "face", lambda bm: uv_sphere(bm, 0.004, 6, 4))
        return pivot

    eye("l", -0.045)
    eye("r", 0.045)

    def face(shape):
        group = empty(f"face_{shape}", head, (0, 0, 0), "face", hearth_face=shape)
        if shape == "round":
            solid("face_round_nose", group, (0, -0.128, -0.01), (1.05, 0.85, 0.8), skin, "face", lambda bm: uv_sphere(bm, 0.026, 12, 8), hearth_face=shape)
            solid("face_round_mouth", group, (0, -0.118, -0.055), (0.07, 0.015, 0.012), lip, "face", hearth_face=shape)
            for side, x, tilt in (("l", -0.04, 0.35), ("r", 0.04, -0.35)):
                brow = solid(f"face_round_brow_{side}", group, (x, -0.112, 0.055), (0.04, 0.012, 0.008), brow_mat, "face", hearth_face=shape)
                brow.rotation_euler[1] = tilt
        elif shape == "soft":
            solid("face_soft_nose", group, (0, -0.132, -0.008), (0.55, 0.85, 0.9), skin, "face", lambda bm: uv_sphere(bm, 0.02, 12, 8), hearth_face=shape)
            solid("face_soft_mouth", group, (0, -0.12, -0.048), (0.055, 0.012, 0.01), lip, "face", hearth_face=shape)
            solid("face_soft_lip", group, (0, -0.122, -0.042), (0.04, 0.01, 0.008), lip, "face", hearth_face=shape)
            for side, x in (("l", -0.042), ("r", 0.042)):
                solid(f"face_soft_brow_{side}", group, (x, -0.114, 0.058), (0.038, 0.01, 0.008), brow_mat, "face", hearth_face=shape)
        else:
            solid("face_angular_nose", group, (0, -0.138, 0.0), (0.45, 0.7, 1.15), skin, "face", lambda bm: uv_sphere(bm, 0.018, 10, 8), hearth_face=shape)
            solid("face_angular_mouth", group, (0, -0.12, -0.05), (0.05, 0.01, 0.008), lip, "face", hearth_face=shape)
            solid("face_angular_jaw", group, (0, -0.04, -0.07), (0.16, 0.08, 0.05), skin, "face", lambda bm: uv_sphere(bm, 0.05, 12, 8), hearth_face=shape)
            for side, x, tilt in (("l", -0.046, -0.4), ("r", 0.046, 0.4)):
                brow = solid(f"face_angular_brow_{side}", group, (x, -0.116, 0.06), (0.042, 0.01, 0.008), brow_mat, "face", hearth_face=shape)
                brow.rotation_euler[1] = tilt
        return group

    face("round")
    face("soft")
    face("angular")

    def hair_mesh(name, builder, loc, scale):
        obj = new_mesh(name, builder)
        obj.location = loc
        obj.scale = scale
        assign(obj, hair_mat)
        mark(obj, "hair", hearth_hair=name)
        obj.parent = head
        return link(obj)

    hair_mesh("hair_crop", lambda bm: uv_sphere(bm, 0.14, 20, 14), (0, 0.01, 0.07), (1.05, 1.08, 0.55))
    hair_mesh("hair_bob", lambda bm: uv_sphere(bm, 0.145, 22, 16), (0, -0.01, 0.0), (1.12, 1.05, 1.05))
    waves = hair_mesh("hair_waves", lambda bm: uv_sphere(bm, 0.12, 20, 14), (0, 0.0, 0.05), (1.2, 1.08, 0.78))
    solid("hair_waves_l", waves, (-0.09, -0.03, -0.08), (0.7, 0.65, 1.7), hair_mat, "hair", lambda bm: uv_sphere(bm, 0.055, 12, 10), hearth_hair="hair_waves")
    solid("hair_waves_r", waves, (0.09, -0.03, -0.08), (0.7, 0.65, 1.7), hair_mat, "hair", lambda bm: uv_sphere(bm, 0.055, 12, 10), hearth_hair="hair_waves")
    cap = hair_mesh("hair_tie", lambda bm: uv_sphere(bm, 0.138, 18, 12), (0, 0.0, 0.065), (1.02, 1.05, 0.62))
    solid("hair_tie_bun", cap, (0, 0.04, 0.1), (1, 1, 1), hair_mat, "hair", lambda bm: uv_sphere(bm, 0.05, 14, 10), hearth_hair="hair_tie")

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
    {
        "id": "maple-house",
        "kind": "house",
        "minX": 4,
        "minZ": -24,
        "maxX": 16,
        "maxZ": -12,
        "plaster": "#e7c98a",
        "roof": "#8c4a32",
        "door": "#6b3a28",
        "trim": "#f7f1e4",
        "floor": "#c49a62",
        "doorX": 10,
        "doorSide": "n",
        "floorTop": 0.34,
    },
    {
        "id": "willow-house",
        "kind": "house",
        "minX": -18,
        "minZ": -24,
        "maxX": -7,
        "maxZ": -12,
        "plaster": "#c9d5c4",
        "roof": "#3e5a46",
        "door": "#2c3e34",
        "trim": "#f4f6f1",
        "floor": "#b89a6e",
        "doorX": -12.5,
        "doorSide": "n",
        "floorTop": 0.34,
    },
    {
        "id": "moss-house",
        "kind": "house",
        "minX": -34,
        "minZ": -23,
        "maxX": -24,
        "maxZ": -12,
        "plaster": "#e0b7a6",
        "roof": "#5c4638",
        "door": "#3d342c",
        "trim": "#f6efe8",
        "floor": "#c4a078",
        "doorX": -29,
        "doorSide": "n",
        "floorTop": 0.34,
    },
    {
        "id": "orchard-house",
        "kind": "house",
        "minX": 20,
        "minZ": -23,
        "maxX": 32,
        "maxZ": -12,
        "plaster": "#f4e2c4",
        "roof": "#b85c38",
        "door": "#5a3828",
        "trim": "#fbf6ee",
        "floor": "#d2b48a",
        "doorX": 26,
        "doorSide": "n",
        "floorTop": 0.34,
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
    ("bed", "maple-bed", "maple-house", 13.4, -21.2, 13.4, -19.3),
    ("cupboard", "maple-cupboard", "maple-house", 5.6, -21.6, 7.1, -21.6),
    ("bed", "willow-bed", "willow-house", -9.2, -21.1, -9.2, -19.2),
    ("cupboard", "willow-cupboard", "willow-house", -16.3, -21.5, -14.7, -21.5),
    ("bed", "moss-bed", "moss-house", -25.6, -20.2, -25.6, -18.3),
    ("cupboard", "moss-cupboard", "moss-house", -32.3, -20.5, -30.7, -20.5),
    ("bed", "orchard-bed", "orchard-house", 29.4, -20.2, 29.4, -18.3),
    ("cupboard", "orchard-cupboard", "orchard-house", 21.6, -20.5, 23.2, -20.5),
]

TREES = [
    (1.6, 8.2, 1.05),
    (18.4, 10.2, 1.15),
    (-21.4, 6.4, 0.95),
    (-21.2, 12.4, 1.2),
    (34.2, 9.2, 1.25),
    (29.5, 18.4, 1.05),
    (37.2, 16.2, 0.9),
    (6.4, -10.15, 1.05),
    (14.2, -10.2, 0.9),
    (-16.4, -10.2, 1.1),
    (-8.2, -10.15, 0.95),
    (-32.2, -10.2, 1.05),
    (22.4, -10.15, 1.0),
    (30.6, -10.2, 1.15),
    (-40.0, 1.2, 1.2),
    (44.0, 0.4, 1.1),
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
    side = spec.get("doorSide", "s")
    door = None if spec["doorX"] is None else (spec["doorX"] - 1.05, spec["doorX"] + 1.05)
    walls = []
    if spec["kind"] == "pavilion":
        walls += along_x(spec["id"], spec["maxZ"], spec["minX"], spec["maxX"], None, "n", True, "plaster", True, 2.55)
        walls += along_z(spec["id"], spec["minX"], spec["minZ"], spec["maxZ"], None, "w", True, "plaster", True, 2.55)
        walls += along_z(spec["id"], spec["maxX"], spec["minZ"], spec["maxZ"], None, "e", True, "plaster", True, 2.55)
        return walls
    walls += along_x(spec["id"], spec["minZ"], spec["minX"], spec["maxX"], door if side == "s" else None, "s", True, "plaster", True)
    walls += along_x(spec["id"], spec["maxZ"], spec["minX"], spec["maxX"], door if side == "n" else None, "n", True, "plaster", True)
    walls += along_z(spec["id"], spec["minX"], spec["minZ"], spec["maxZ"], None, "w", True, "plaster", True)
    walls += along_z(spec["id"], spec["maxX"], spec["minZ"], spec["maxZ"], None, "e", True, "plaster", True)
    hedge_z = spec["minZ"] - 0.7 if side == "s" else spec["maxZ"] + 0.7
    walls += along_x(
        spec["id"],
        hedge_z,
        spec["minX"],
        spec["maxX"],
        (spec["doorX"] - 1.25, spec["doorX"] + 1.25),
        side,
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
    frame = 0.06
    outward = {"n": (0, 1), "s": (0, -1), "e": (1, 0), "w": (-1, 0)}[wall["facing"]]
    ox, oz = outward
    if along_x_axis:
        frame_bits = [
            (wall["x"], wall["z"] + oz * 0.02, win + 0.12, wall["sz"] + 0.04, frame, sill + win_h - frame),
            (wall["x"], wall["z"] + oz * 0.02, win + 0.12, wall["sz"] + 0.04, frame, sill - 0.02),
            (wall["x"] - win * 0.5, wall["z"] + oz * 0.02, frame, wall["sz"] + 0.04, win_h, sill),
            (wall["x"] + win * 0.5, wall["z"] + oz * 0.02, frame, wall["sz"] + 0.04, win_h, sill),
        ]
    else:
        frame_bits = [
            (wall["x"] + ox * 0.02, wall["z"], wall["sx"] + 0.04, win + 0.12, frame, sill + win_h - frame),
            (wall["x"] + ox * 0.02, wall["z"], wall["sx"] + 0.04, win + 0.12, frame, sill - 0.02),
            (wall["x"] + ox * 0.02, wall["z"] - win * 0.5, wall["sx"] + 0.04, frame, win_h, sill),
            (wall["x"] + ox * 0.02, wall["z"] + win * 0.5, wall["sx"] + 0.04, frame, win_h, sill),
        ]
    for n, (fx, fz, fsx, fsz, fh, fbase) in enumerate(frame_bits):
        box_obj(
            f"{name}_frame_{n}",
            fx,
            fz,
            fsx,
            fsz,
            fh,
            fbase,
            trim,
            parent,
            "wall",
            hearth_structure=wall["structure"],
            hearth_facing=wall["facing"],
            hearth_exterior=1 if wall["exterior"] else 0,
        )
    return first


def picket_span(wall: dict, parent, mat, index: int):
    along = wall["sx"] >= wall["sz"]
    length = wall["sx"] if along else wall["sz"]

    def build(bm):
        count = max(4, int(length / 0.24))
        for i in range(count):
            t = (i + 0.5) / count - 0.5
            post = bmesh.ops.create_cube(bm, size=1.0)
            bmesh.ops.scale(bm, vec=(0.05, 0.05, 0.78), verts=post["verts"])
            shift = t * length
            bmesh.ops.translate(bm, vec=((shift, 0, 0.39) if along else (0, shift, 0.39)), verts=post["verts"])
        for height in (0.32, 0.62):
            rail = bmesh.ops.create_cube(bm, size=1.0)
            if along:
                bmesh.ops.scale(bm, vec=(length, 0.03, 0.04), verts=rail["verts"])
                bmesh.ops.translate(bm, vec=(0, 0, height), verts=rail["verts"])
            else:
                bmesh.ops.scale(bm, vec=(0.03, length, 0.04), verts=rail["verts"])
                bmesh.ops.translate(bm, vec=(0, 0, height), verts=rail["verts"])

    obj = new_mesh(f"{wall['structure']}_fence_{wall['facing']}_{index}", build)
    obj.location = (wall["x"], -wall["z"], 0)
    assign(obj, mat)
    mark(obj, "hedge", hearth_structure=wall["structure"], hearth_facing=wall["facing"], hearth_exterior=1)
    obj.parent = parent
    return link(obj)


def house_trim(spec: dict, parent, trim, roof_mat):
    cx = (spec["minX"] + spec["maxX"]) * 0.5
    cz = (spec["minZ"] + spec["maxZ"]) * 0.5
    sx = spec["maxX"] - spec["minX"] + 0.18
    sz = spec["maxZ"] - spec["minZ"] + 0.18
    stone = material(f"Stone_{spec['id']}", "#8d7b6c", 0.84)
    box_obj(f"{spec['id']}_foundation", cx, cz, sx, sz, 0.18, 0, stone, parent, "trim", hearth_structure=spec["id"])
    eave = 2.58
    box_obj(f"{spec['id']}_eave_s", cx, spec["minZ"] - 0.16, sx + 0.2, 0.18, 0.1, eave, roof_mat, parent, "roof", hearth_structure=spec["id"])
    box_obj(f"{spec['id']}_eave_n", cx, spec["maxZ"] + 0.16, sx + 0.2, 0.18, 0.1, eave, roof_mat, parent, "roof", hearth_structure=spec["id"])
    box_obj(f"{spec['id']}_eave_w", spec["minX"] - 0.16, cz, 0.18, sz + 0.2, 0.1, eave, roof_mat, parent, "roof", hearth_structure=spec["id"])
    box_obj(f"{spec['id']}_eave_e", spec["maxX"] + 0.16, cz, 0.18, sz + 0.2, 0.1, eave, roof_mat, parent, "roof", hearth_structure=spec["id"])
    side = spec.get("doorSide", "s")
    step_z = spec["minZ"] - 0.45 if side == "s" else spec["maxZ"] + 0.45
    box_obj(f"{spec['id']}_step", spec["doorX"], step_z, 1.5, 0.7, 0.12, 0, stone, parent, "trim", hearth_structure=spec["id"])
    bed_z = spec["minZ"] - 1.15 if side == "s" else spec["maxZ"] + 1.15
    soil = material("Soil", "#6b4a32", 0.9)
    bloom = material(f"Bloom_{spec['id']}", spec["roof"], 0.55)
    for sign, dx in (("l", -2.2), ("r", 2.2)):
        box_obj(f"{spec['id']}_bed_{sign}", spec["doorX"] + dx, bed_z, 1.1, 0.45, 0.16, 0.02, soil, parent, "trim", hearth_structure=spec["id"])
        box_obj(f"{spec['id']}_bloom_{sign}", spec["doorX"] + dx, bed_z, 0.9, 0.28, 0.22, 0.16, bloom, parent, "trim", hearth_structure=spec["id"])
    rug = material(f"Rug_{spec['id']}", spec["door"], 0.8)
    box_obj(
        f"{spec['id']}_rug",
        cx,
        cz + (1.2 if side == "s" else -1.2),
        2.4,
        1.6,
        0.02,
        spec["floorTop"],
        rug,
        parent,
        "dressing",
        hearth_structure=spec["id"],
    )


def street_edges(parent):
    concrete = material("Curb", "#cfc6ba", 0.78)
    for name, z in (("south", -9.55), ("north", -3.02)):
        box_obj(f"curb_{name}", 1, z, 86, 0.16, 0.14, 0, concrete, parent, "trim", hearth_structure="cinder-street")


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
        layer = bm.loops.layers.uv.new("UVMap")
        for face in bm.faces:
            for loop in face.loops:
                loop[layer].uv = (loop.vert.co.x * 0.12, loop.vert.co.z * 0.35)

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
        fine = abs(math.sin(x * 2.6) * math.cos(z * 2.2))
        speckle = abs(math.sin(x * 7.5 + z * 5.0))
        return fine * 0.35 + speckle * 0.2

    def tone(x: float, z: float) -> tuple[float, float, float]:
        if -9.5 <= z <= -3.05 and -40 <= x <= 42:
            if abs(z + 6.2) < 0.12 and int(math.floor(x)) % 4 in (0, 1):
                return (0.86, 0.84, 0.78)
            grain = 0.03 * (noise(x * 3, z * 3) - 0.5)
            return (0.24 + grain, 0.26 + grain, 0.3 + grain)
        if -0.55 <= z <= 2.15 and -42 <= x <= 46:
            shade = 0.04 * noise(x, z)
            return (0.79 - shade, 0.75 - shade, 0.70 - shade)
        if -11.35 <= z <= -9.55 and -42 <= x <= 46:
            shade = 0.04 * noise(x, z)
            return (0.76 - shade, 0.73 - shade, 0.68 - shade)
        for door_x, z_top in ((10, 3.1), (-12.5, 3.1), (-29, 4.1), (25.6, 6.1)):
            if abs(x - door_x) < 0.7 and -0.2 <= z <= z_top:
                return (0.72, 0.67, 0.62)
        for door_x in (10, -12.5, -29, 26):
            if abs(x - door_x) < 0.7 and -12.3 <= z <= -9.4:
                return (0.72, 0.67, 0.62)
        if 18 <= x <= 36 and 3 <= z <= 18:
            return (0.85, 0.80, 0.71)
        n = noise(x, z)
        return (0.4 + n * 0.05, 0.55 + n * 0.04, 0.3 + n * 0.03)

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
        plaster = mottled(f"Plaster_{spec['id']}", spec["plaster"], 0.88)
        roof_mat = shingles(f"Roof_{spec['id']}", spec["roof"])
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
            if wall["surface"] == "hedge":
                picket_span(wall, parent, hedge, index)
            elif wall["window"] and wall["surface"] == "plaster":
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
            house_trim(spec, parent, trim, roof_mat)
            door_z = spec["minZ"] if spec.get("doorSide", "s") == "s" else spec["maxZ"]
            hinge = empty(
                f"{spec['id']}_door",
                parent,
                (spec["doorX"] - 0.52, -door_z, 0),
                "door",
                hearth_structure=spec["id"],
            )
            door = new_mesh(f"{spec['id']}_door_panel", lambda bm: box(bm, 1.05, 0.07, 2.15))
            door.location = (0.52, 0, 1.08)
            assign(door, material(f"Door_{spec['id']}", spec["door"], 0.5))
            mark(door, "door_panel", hearth_structure=spec["id"])
            door.parent = hinge
            link(door)
            glass_door = material(f"DoorGlass_{spec['id']}", "#d5e7ef", 0.08, 0.0, 0.4)
            pane = new_mesh(f"{spec['id']}_door_pane", lambda bm: box(bm, 0.38, 0.02, 0.7))
            pane.location = (0.52, -0.02, 1.45)
            assign(pane, glass_door)
            mark(pane, "door_panel", hearth_structure=spec["id"])
            pane.parent = hinge
            link(pane)
            handle = new_mesh(f"{spec['id']}_door_handle", lambda bm: box(bm, 0.08, 0.04, 0.04))
            handle.location = (0.86, -0.05, 1.05)
            assign(handle, material("Brass", "#c6a15a", 0.3, 0.6))
            mark(handle, "door_panel", hearth_structure=spec["id"])
            handle.parent = hinge
            link(handle)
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
    street_edges(street)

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
        "status": "stylized",
        "note": "Stylized Blender models for the Cinder Lane slice. People, houses, furniture, yards, and the street are authored here and exported to glTF.",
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
