"""Author Hearth's stylized models in Blender and export glTF.

People, furniture, houses, and trees are built in this file. The forms are
a sculpt pass — faces, seams, trim, and varied roofs — not a finished look.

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
import mathutils

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
BLEND_DIR = os.path.join(ROOT, "art", "blender")
MODEL_DIR = os.path.join(ROOT, "public", "models")

MINX, MAXX = -46.0, 126.0
MINZ, MAXZ = -32.0, 36.0
THICK = 0.22
STATUS = "stylized"
# Birch and Cedar: the pad meets the lawn, and the shell sits on the pad.
SEATED = frozenset({"birch-house", "cedar-house"})
FOUNDATION_H = 0.18
SEAT_LIFT = FOUNDATION_H - 0.01
SKIRT = 0.12
SIDEWALK_NORTH = 2.15

# The verge is the lawn north of the walk slab (back edge z -1.0) and past the
# shared lane (z 0.7), where the lamp posts stand upright with the footing
# sunk in the ground, clear of the front-yard shrubs (z 1.77 and up).
LAMP_Z = 1.35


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


def _packed_image(name: str, width: int, height: int, buf, colorspace: str):
    image = bpy.data.images.new(name, width=width, height=height, alpha=False)
    image.pixels.foreach_set(buf)
    image.pack()
    image.colorspace_settings.name = colorspace
    return image


def _link_texture(mat, image, normal_image=None) -> None:
    tree = mat.node_tree
    bsdf = tree.nodes["Principled BSDF"]
    tex = tree.nodes.new("ShaderNodeTexImage")
    tex.image = image
    tex.extension = "REPEAT"
    tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Base Color"].default_value = (1.0, 1.0, 1.0, 1.0)
    if normal_image is None:
        return
    ntex = tree.nodes.new("ShaderNodeTexImage")
    ntex.image = normal_image
    ntex.extension = "REPEAT"
    nmap = tree.nodes.new("ShaderNodeNormalMap")
    nmap.inputs["Strength"].default_value = 1.15
    tree.links.new(ntex.outputs["Color"], nmap.inputs["Color"])
    tree.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])


def _normal(nx: float, ny: float, nz: float) -> tuple[float, float, float]:
    length = math.sqrt(nx * nx + ny * ny + nz * nz) or 1.0
    return (nx / length * 0.5 + 0.5, ny / length * 0.5 + 0.5, nz / length * 0.5 + 0.5)


def siding(name: str, color: str, vertical: bool = False) -> bpy.types.Material:
    """One repeating sheet of clapboard or board-and-batten, with a lap normal."""
    mat = material(name, color, 0.68)
    base = hex_color(color)
    width, height = 256, 256
    color_buf = array.array("f", [0.0]) * (width * height * 4)
    normal_buf = array.array("f", [0.0]) * (width * height * 4)
    courses = 8
    course = height // courses
    for py in range(height):
        for px in range(width):
            if vertical:
                local = px % course
                board = px // course
                along = py
                grain = 0.035 * math.sin(py * 0.35 + board)
            else:
                local = py % course
                board = py // course
                along = px
                grain = 0.035 * math.sin(px * 0.35 + board)
            tone = 0.78 + 0.22 * (((board * 13 + 2) % 5) / 4)
            butt = (along + board * 47) % 210 < 3
            if local < 7:
                shade = 0.38
                nx, ny, nz = (0.0, 0.2, 0.35)
            elif local < 12:
                shade = 0.62
                nx, ny, nz = (0.0, 0.95, 0.45)
            else:
                shade = tone * (0.72 if butt else 1.0)
                nx, ny, nz = (0.0, 0.08, 1.0)
            if vertical:
                nx, ny = ny, 0.0
            nr, ng, nb = _normal(nx, ny, nz)
            i = (py * width + px) * 4
            color_buf[i] = min(1, base[0] * shade + grain)
            color_buf[i + 1] = min(1, base[1] * shade + grain * 0.6)
            color_buf[i + 2] = min(1, base[2] * shade)
            color_buf[i + 3] = 1
            normal_buf[i] = nr
            normal_buf[i + 1] = ng
            normal_buf[i + 2] = nb
            normal_buf[i + 3] = 1
    _link_texture(
        mat,
        _packed_image(name + "_tex", width, height, color_buf, "sRGB"),
        _packed_image(name + "_nrm", width, height, normal_buf, "Non-Color"),
    )
    mat["hearth_u"] = 1.28 if vertical else 2.2
    mat["hearth_v"] = 2.7 if vertical else 1.28
    return mat


def planks(name: str, color: str) -> bpy.types.Material:
    mat = material(name, color, 0.55)
    base = hex_color(color)
    width, height = 128, 64
    buf = array.array("f", [0.0]) * (width * height * 4)
    for py in range(height):
        plank = py // 8
        tone = 0.86 + 0.16 * (((plank * 13) % 5) / 4)
        seam = 0.62 if py % 8 == 0 else 1.0
        for px in range(width):
            grain = 0.04 * math.sin(px * 0.45 + plank)
            butt = 0.78 if (px + plank * 24) % 48 < 1 else 1.0
            shade = tone * seam * butt
            i = (py * width + px) * 4
            buf[i] = min(1, base[0] * shade + grain)
            buf[i + 1] = min(1, base[1] * shade + grain * 0.6)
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


def rug_cloth(name: str, field: str, border: str) -> bpy.types.Material:
    mat = material(name, field, 0.82)
    fill = hex_color(field)
    edge = hex_color(border)
    size = 96
    buf = array.array("f", [0.0]) * (size * size * 4)
    for py in range(size):
        for px in range(size):
            border_px = min(px, py, size - 1 - px, size - 1 - py) < 8
            inner = min(px, py, size - 1 - px, size - 1 - py) < 12
            cx, cy = px - size / 2, py - size / 2
            diamond = abs(cx) + abs(cy) < 16
            color = edge if border_px or diamond else (tuple(c * 0.9 for c in fill[:3]) + (1,) if inner else fill)
            i = (py * size + px) * 4
            buf[i] = color[0]
            buf[i + 1] = color[1]
            buf[i + 2] = color[2]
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
    """Staggered shingle courses. One tile is four courses of eight shingles."""
    mat = material(name, color, 0.62)
    base = hex_color(color)
    width, height = 256, 128
    color_buf = array.array("f", [0.0]) * (width * height * 4)
    normal_buf = array.array("f", [0.0]) * (width * height * 4)
    course_h = 32
    shingle_w = 32
    for py in range(height):
        course = py // course_h
        local_y = py % course_h
        stagger = (shingle_w // 2) if course % 2 else 0
        for px in range(width):
            local_x = (px + stagger) % shingle_w
            slot = ((px + stagger) // shingle_w + course * 3) % 5
            tone = 0.72 + 0.28 * (slot / 4)
            if local_y < 8 or local_x < 3:
                shade = 0.32
                nx, ny, nz = (0.15 if local_x < 3 else 0.0, 0.85, 0.4)
            else:
                shade = tone
                nx, ny, nz = (0.0, 0.12, 1.0)
            grain = 0.03 * math.sin(px * 0.8 + course)
            nr, ng, nb = _normal(nx, ny, nz)
            i = (py * width + px) * 4
            color_buf[i] = min(1, base[0] * shade + grain)
            color_buf[i + 1] = min(1, base[1] * shade + grain * 0.45)
            color_buf[i + 2] = min(1, base[2] * shade)
            color_buf[i + 3] = 1
            normal_buf[i] = nr
            normal_buf[i + 1] = ng
            normal_buf[i + 2] = nb
            normal_buf[i + 3] = 1
    _link_texture(
        mat,
        _packed_image(name + "_tex", width, height, color_buf, "sRGB"),
        _packed_image(name + "_nrm", width, height, normal_buf, "Non-Color"),
    )
    mat["hearth_u"] = 1.76
    mat["hearth_v"] = 0.64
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
    if len(mesh.color_attributes):
        mesh.color_attributes.active_color = mesh.color_attributes[0]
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


def put_box(bm: bmesh.types.BMesh, sx: float, sy: float, sz: float, loc: tuple[float, float, float]):
    res = bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=(max(sx, 0.004), max(sy, 0.004), max(sz, 0.004)), verts=res["verts"])
    bmesh.ops.translate(bm, vec=loc, verts=res["verts"])
    return res["verts"]


def put_cone(bm, r1: float, r2: float, depth: float, loc: tuple[float, float, float], segments: int = 16):
    res = bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segments,
        radius1=r1,
        radius2=r2,
        depth=depth,
    )
    bmesh.ops.translate(bm, vec=loc, verts=res["verts"])
    return res["verts"]


def put_sphere(bm, radius: float, loc: tuple[float, float, float], u: int = 16, v: int = 12):
    res = bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=radius)
    bmesh.ops.translate(bm, vec=loc, verts=res["verts"])
    return res["verts"]


def put_ellipsoid(bm, rx: float, ry: float, rz: float, loc: tuple[float, float, float], u: int = 16, v: int = 12):
    res = bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=1.0)
    bmesh.ops.scale(bm, vec=(rx, ry, rz), verts=res["verts"])
    bmesh.ops.translate(bm, vec=loc, verts=res["verts"])
    return res["verts"]


def put_capsule(bm, radius: float, start, end, segments: int = 12, tip: float | None = None):
    """Rounded shaft from start to end. tip is the radius at end; the shaft tapers."""
    start_v = mathutils.Vector(start)
    end_v = mathutils.Vector(end)
    delta = end_v - start_v
    length = delta.length
    tip_r = radius if tip is None else tip
    if length < 1e-6:
        return put_sphere(bm, radius, tuple(start_v), segments, 8)
    res = bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segments,
        radius1=radius,
        radius2=tip_r,
        depth=length,
    )
    quat = delta.normalized().to_track_quat("Z", "Y")
    bmesh.ops.rotate(bm, verts=res["verts"], cent=mathutils.Vector((0.0, 0.0, 0.0)), matrix=quat.to_matrix())
    bmesh.ops.translate(bm, vec=(start_v + end_v) * 0.5, verts=res["verts"])
    put_sphere(bm, radius, tuple(start_v), segments, 8)
    put_sphere(bm, tip_r, tuple(end_v), segments, 8)
    return res["verts"]


def _apply_modifier(obj: bpy.types.Object, mod_name: str) -> bool:
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    try:
        bpy.ops.object.modifier_apply(modifier=mod_name)
    except Exception as error:
        print("modifier skipped", obj.name, mod_name, error)
        return False
    return True


def fuse(obj: bpy.types.Object, voxel: float) -> None:
    """Join overlapping volumes into one smooth shell. Local transform stays put."""
    mod = obj.modifiers.new("fuse", "REMESH")
    mod.mode = "VOXEL"
    mod.voxel_size = voxel
    mod.use_smooth_shade = True
    if not _apply_modifier(obj, mod.name) and mod.name in obj.modifiers:
        obj.modifiers.remove(mod)
        return
    smooth(obj.data)


def densify(obj: bpy.types.Object, levels: int = 2) -> None:
    """Subdivide so the surface can hold a sculpted shape. Cost is intentional."""
    mod = obj.modifiers.new("density", "SUBSURF")
    mod.levels = levels
    mod.render_levels = levels
    if not _apply_modifier(obj, mod.name) and mod.name in obj.modifiers:
        obj.modifiers.remove(mod)
        return
    smooth(obj.data)


def safe_bevel(bm, radius: float) -> None:
    if radius <= 0 or not bm.edges:
        return
    try:
        bmesh.ops.bevel(
            bm,
            geom=list(bm.edges),
            offset=radius,
            segments=2,
            profile=0.55,
            affect="EDGES",
            clamp_overlap=True,
        )
    except TypeError:
        try:
            bmesh.ops.bevel(bm, geom=list(bm.edges), offset=radius, segments=2, profile=0.55)
        except Exception as error:
            print("bevel skipped", error)
    except Exception as error:
        print("bevel skipped", error)


def tile_uv(bm, u_m: float, v_m: float) -> None:
    """Project each face in metres so a siding or shingle tile repeats at a real size."""
    if not bm.faces:
        return
    bm.normal_update()
    layer = bm.loops.layers.uv.new("UVMap")
    for face in bm.faces:
        normal = face.normal
        tangent = mathutils.Vector((1.0, 0.0, 0.0) if abs(normal.x) < 0.82 else (0.0, 1.0, 0.0))
        tangent = tangent - normal * tangent.dot(normal)
        if tangent.length < 1e-6:
            tangent = mathutils.Vector((0.0, 1.0, 0.0))
        tangent.normalize()
        bitangent = normal.cross(tangent).normalized()
        for loop in face.loops:
            co = loop.vert.co
            loop[layer].uv = (co.dot(tangent) / u_m, co.dot(bitangent) / v_m)


def box_obj(name: str, x: float, z: float, sx: float, sz: float, h: float, base: float, mat, parent, kind: str, **extra):
    obj = new_mesh(name, lambda bm: box(bm, max(sx, 0.02), max(sz, 0.02), max(h, 0.02)))
    obj.location = (x, -z, base + h * 0.5)
    assign(obj, mat)
    mark(obj, kind, **extra)
    obj.parent = parent
    return link(obj)


def skinned_box(name: str, x: float, z: float, sx: float, sz: float, h: float, base: float, mat, parent, kind: str, **extra):
    u_m = float(mat.get("hearth_u", 2.2))
    v_m = float(mat.get("hearth_v", 1.28))

    def build(bm, sx=sx, sz=sz, h=h, u_m=u_m, v_m=v_m):
        box(bm, max(sx, 0.02), max(sz, 0.02), max(h, 0.02))
        tile_uv(bm, u_m, v_m)

    obj = new_mesh(name, build)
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
    props = {
        "filepath": path,
        "export_format": "GLB",
        "export_apply": True,
        "export_extras": True,
        "export_yup": True,
        "export_materials": "EXPORT",
        "export_image_format": "AUTO",
        "export_vertex_color": "ACTIVE",
        "use_selection": False,
    }
    known = set(bpy.ops.export_scene.gltf.get_rna_type().properties.keys())
    if "export_vertex_color" not in known and "export_colors" in known:
        # Older exporters name the vertex-color switch differently.
        props["export_colors"] = True
    bpy.ops.export_scene.gltf(**{key: value for key, value in props.items() if key in known})


def enable_gltf() -> None:
    import addon_utils

    addon_utils.enable("io_scene_gltf2")


# --- groomed hair ------------------------------------------------------------
# Solid sheets on the scalp: the modeled form used for stylized real-time
# hair when there is no strand texture. A side part, a forehead hairline,
# and a thicker occiput. Hems stay wide. Not a cap, a cone, or a spike.

_CRANIUM = mathutils.Vector((0.0, -0.015, 0.055))
_SCALP: list[mathutils.Vector] = []


def _load_scalp() -> None:
    skull = bpy.data.objects["skull"]
    origin = mathutils.Vector(skull.location)
    points = []
    for vert in skull.data.vertices:
        point = origin + mathutils.Vector(vert.co)
        if point.z < -0.02:
            continue
        if point.y < -0.13 and point.z < 0.07:
            continue
        points.append(point)
    if len(points) < 50:
        raise RuntimeError("skull scalp lookup is too small")
    _SCALP[:] = points


def _direction(theta: float, phi: float) -> mathutils.Vector:
    return mathutils.Vector(
        (
            math.sin(phi) * math.sin(theta),
            math.sin(phi) * math.cos(theta),
            math.cos(phi),
        )
    ).normalized()


def _on_scalp(theta: float, phi: float, offset: float) -> tuple[mathutils.Vector, mathutils.Vector]:
    """Skin point plus a normal, blended across nearby scalp vertices so the sheet is smooth."""
    direction = _direction(theta, phi)
    total = mathutils.Vector()
    normal = mathutils.Vector()
    weight_sum = 0.0
    for point in _SCALP:
        rel = point - _CRANIUM
        if rel.length < 1e-6:
            continue
        weight = max(0.0, rel.normalized().dot(direction)) ** 12
        if weight < 1e-5:
            continue
        total += point * weight
        normal += rel.normalized() * weight
        weight_sum += weight
    if weight_sum < 1e-8:
        return _CRANIUM + direction * 0.12, direction
    skin = total / weight_sum
    normal.normalize()
    return skin + normal * offset, normal


def _shell(
    bm,
    theta0: float,
    theta1: float,
    phi0: float,
    phi1: float,
    *,
    offset: float,
    thick: float = 0.015,
    n_th: int = 22,
    n_ph: int = 10,
    hem_z: float | None = None,
    hang_steps: int = 12,
    clear_front: bool = True,
    wave: float = 0.0,
    ridge: float = 0.0,
    puff: float = 0.0,
    nape: float = 0.0,
) -> None:
    """A smooth solid sheet. The back can swell, and the nape can hang longer than the sides."""
    thetas = [theta0 + (theta1 - theta0) * (j / (n_th - 1)) for j in range(n_th)]
    grid: list[list[tuple[mathutils.Vector, mathutils.Vector]]] = []
    for j, theta in enumerate(thetas):
        front = max(0.0, -math.cos(theta))
        back = max(0.0, math.cos(theta))
        limit = min(phi1, 1.9 - 0.62 * front)
        if limit <= phi0 + 0.04:
            continue
        column: list[tuple[mathutils.Vector, mathutils.Vector]] = []
        for i in range(n_ph):
            phi = phi0 + (limit - phi0) * (i / (n_ph - 1))
            clump = ridge * math.cos((theta - theta0) * 4.0)
            point, normal = _on_scalp(theta, phi, offset + clump)
            point += normal * (puff * (back ** 1.3) * min(1.0, phi / 0.9))
            if wave:
                point += normal * math.sin(theta * 2.2 + phi * 1.4) * wave * 0.22
            column.append((point, normal))
        if hem_z is not None:
            start, normal = column[-1]
            radial = start - _CRANIUM
            radial.z = 0.0
            if radial.length < 1e-5:
                radial = mathutils.Vector((0.0, 1.0, 0.0))
            radial.normalize()
            if clear_front:
                fall = min(1.0, max(0.0, (0.72 - front) / 0.38))
            else:
                fall = 1.0
            target = hem_z - nape * back
            target = start.z * (1.0 - fall) + target * fall
            reach = max(start.z - target, 0.0) / hang_steps
            across = mathutils.Vector((-radial.y, radial.x, 0.0))
            for step in range(1, hang_steps + 1):
                t = step / hang_steps
                tuck = max(0.0, (t - 0.74) / 0.26) * 0.01 * fall
                sway = math.sin(t * math.pi) * math.sin(t * math.tau + theta) * wave * fall
                point = start + mathutils.Vector((0.0, 0.0, -reach * step))
                point += radial * (0.004 * step * fall + puff * 0.55 * back + sway - tuck)
                point += across * sway * 0.28
                column.append((point, radial))
        grid.append(column)
    if len(grid) < 2:
        return
    rows = len(grid[0])
    cols = len(grid)
    if any(len(column) != rows for column in grid):
        return

    def layer(extra: float):
        verts = []
        for i in range(rows):
            band = []
            for j in range(cols):
                point, normal = grid[j][i]
                band.append(bm.verts.new(point + normal * extra))
            verts.append(band)
        return verts

    outer = layer(thick)
    inner = layer(0.0)
    faces = []

    def quad(a, b, c, d):
        faces.append(bm.faces.new((a, b, c, d)))

    for i in range(rows - 1):
        for j in range(cols - 1):
            quad(outer[i][j], outer[i][j + 1], outer[i + 1][j + 1], outer[i + 1][j])
            quad(inner[i][j], inner[i + 1][j], inner[i + 1][j + 1], inner[i][j + 1])
    for i in range(rows - 1):
        quad(outer[i][0], outer[i + 1][0], inner[i + 1][0], inner[i][0])
        quad(outer[i][-1], inner[i][-1], inner[i + 1][-1], outer[i + 1][-1])
    for j in range(cols - 1):
        quad(outer[0][j], inner[0][j], inner[0][j + 1], outer[0][j + 1])
        quad(outer[-1][j], outer[-1][j + 1], inner[-1][j + 1], inner[-1][j])
    bmesh.ops.recalc_face_normals(bm, faces=faces)
    made = [vert for row in outer for vert in row] + [vert for row in inner for vert in row]
    bmesh.ops.smooth_vert(bm, verts=made, factor=0.18, use_axis_x=True, use_axis_y=True, use_axis_z=True)


def _torus(bm, center, major: float, minor: float, rot) -> None:
    """Wrapped ring. A thick tube on a small loop reads as a bun, not a spike."""
    major_seg = 24
    minor_seg = 10
    turn = mathutils.Euler(rot, "XYZ").to_matrix()
    origin = mathutils.Vector(center)
    rings = []
    for i in range(major_seg):
        ang = math.tau * i / major_seg
        radial = mathutils.Vector((math.cos(ang), math.sin(ang), 0.0))
        ring = []
        for j in range(minor_seg):
            bang = math.tau * j / minor_seg
            point = radial * major + radial * (math.cos(bang) * minor) + mathutils.Vector((0.0, 0.0, math.sin(bang) * minor))
            ring.append(bm.verts.new(turn @ point + origin))
        rings.append(ring)
    faces = []
    for i in range(major_seg):
        nxt = (i + 1) % major_seg
        for j in range(minor_seg):
            j2 = (j + 1) % minor_seg
            faces.append(bm.faces.new((rings[i][j], rings[i][j2], rings[nxt][j2], rings[nxt][j])))
    bmesh.ops.recalc_face_normals(bm, faces=faces)


def _resample(points: list[mathutils.Vector], count: int) -> list[mathutils.Vector]:
    if len(points) < 2:
        return points
    lengths = [0.0]
    for a, b in zip(points, points[1:]):
        lengths.append(lengths[-1] + max((b - a).length, 1e-6))
    total = lengths[-1]
    out: list[mathutils.Vector] = []
    seg = 0
    steps = max(count, 2)
    for i in range(steps):
        dist = total * (i / (steps - 1))
        while seg < len(points) - 2 and lengths[seg + 1] < dist:
            seg += 1
        span = lengths[seg + 1] - lengths[seg]
        out.append(points[seg].lerp(points[seg + 1], (dist - lengths[seg]) / span))
    return out


def _ribbon_frames(pts: list[mathutils.Vector]):
    tangents = []
    normals = []
    sides = []
    prev_side = None
    for i, point in enumerate(pts):
        if i == 0:
            tangent = pts[1] - pts[0]
        elif i == len(pts) - 1:
            tangent = pts[-1] - pts[-2]
        else:
            tangent = pts[i + 1] - pts[i - 1]
        if tangent.length < 1e-8:
            tangent = mathutils.Vector((0.0, 0.0, -1.0))
        tangent.normalize()
        outward = point - _CRANIUM
        if outward.length < 1e-6:
            outward = mathutils.Vector((0.0, 0.0, 1.0))
        if prev_side is None:
            normal = outward - tangent * outward.dot(tangent)
            if normal.length < 1e-5:
                normal = mathutils.Vector((0.0, -1.0, 0.0))
            normal.normalize()
            side = tangent.cross(normal)
            if side.length < 1e-6:
                side = mathutils.Vector((1.0, 0.0, 0.0))
            side.normalize()
            if side.cross(tangent).dot(outward) < 0.0:
                side.negate()
        else:
            side = prev_side - tangent * prev_side.dot(tangent)
            if side.length < 1e-5:
                side = prev_side.copy()
            side.normalize()
        normal = side.cross(tangent).normalized()
        prev_side = side
        tangents.append(tangent)
        normals.append(normal)
        sides.append(side)
    return tangents, normals, sides


def _ribbon(bm, points, width: float, thick: float = 0.01, cols: int = 9) -> None:
    """Solid lock. The end stays wide and only rounds off."""
    raw = [mathutils.Vector(p) for p in points]
    length = sum((b - a).length for a, b in zip(raw, raw[1:])) or 0.05
    pts = _resample(raw, max(16, min(32, int(length / 0.01))))
    tangents, normals, sides = _ribbon_frames(pts)
    count = len(pts)
    grid = []
    for i, point in enumerate(pts):
        t = i / (count - 1)
        hem = 1.0 - 0.05 * max(0.0, (t - 0.88) / 0.12)
        half = max(0.008, width * 0.5 * hem)
        grow = min(1.0, t * 4.0)
        forward = tangents[i] * thick * max(0.0, (t - 0.9) / 0.1) * 0.7
        row = []
        for j in range(cols):
            u = -1.0 + 2.0 * j / (cols - 1)
            arch = (1.0 - u * u) * thick * grow
            row.append(point + sides[i] * (u * half) + normals[i] * arch + forward)
        grid.append((row, normals[i]))
    rows = len(grid)
    outer = []
    inner = []
    made = []
    for row, normal in grid:
        outer.append([bm.verts.new(point + normal * (thick * 0.2)) for point in row])
        inner.append([bm.verts.new(point - normal * (thick * 0.45)) for point in row])
        made.extend(outer[-1])
        made.extend(inner[-1])
    faces = []

    def quad(a, b, c, d):
        faces.append(bm.faces.new((a, b, c, d)))

    for i in range(rows - 1):
        for j in range(cols - 1):
            quad(outer[i][j], outer[i][j + 1], outer[i + 1][j + 1], outer[i + 1][j])
            quad(inner[i][j], inner[i + 1][j], inner[i + 1][j + 1], inner[i][j + 1])
        quad(outer[i][0], outer[i + 1][0], inner[i + 1][0], inner[i][0])
        quad(outer[i][-1], inner[i][-1], inner[i + 1][-1], outer[i + 1][-1])
    for j in range(cols - 1):
        quad(outer[0][j], inner[0][j], inner[0][j + 1], outer[0][j + 1])
        quad(outer[-1][j], outer[-1][j + 1], inner[-1][j + 1], inner[-1][j])
    bmesh.ops.recalc_face_normals(bm, faces=faces)
    bmesh.ops.smooth_vert(bm, verts=made, factor=0.22, use_axis_x=True, use_axis_y=True, use_axis_z=True)


def _lerp_angle(a: float, b: float, t: float) -> float:
    return a + ((b - a + math.pi) % math.tau - math.pi) * t


def _flow(
    theta0: float,
    phi0: float,
    theta1: float,
    phi1: float,
    hem_z: float | None,
    offset: float,
    *,
    n_scalp: int = 8,
    n_hang: int = 14,
    wave: float = 0.0,
    phase: float = 0.0,
    tuck: float = 0.0,
) -> list[mathutils.Vector]:
    pts = []
    for i in range(n_scalp):
        t = i / (n_scalp - 1)
        point, _normal = _on_scalp(_lerp_angle(theta0, theta1, t), phi0 + (phi1 - phi0) * t, offset * (0.4 + 0.6 * t))
        pts.append(point)
    if hem_z is None or pts[-1].z <= hem_z + 0.004:
        return pts
    start = pts[-1]
    radial = start - _CRANIUM
    radial.z = 0.0
    if radial.length < 1e-5:
        radial = mathutils.Vector((0.0, 1.0, 0.0))
    radial.normalize()
    across = mathutils.Vector((-radial.y, radial.x, 0.0))
    reach = (start.z - hem_z) / n_hang
    for step in range(1, n_hang + 1):
        t = step / n_hang
        sway = math.sin(t * math.tau + phase) * math.sin(t * math.pi) * wave
        curl = max(0.0, (t - 0.8) / 0.2) * tuck
        pts.append(start + mathutils.Vector((0.0, 0.0, -reach * step)) + radial * (0.005 * step + sway - curl) + across * sway * 0.4)
    return pts


def _add(bm, path, width: float, thick: float = 0.008) -> None:
    if len(path) >= 3:
        _ribbon(bm, path, width, thick)


def _ang_diff(a: float, b: float) -> float:
    return (a - b + math.pi) % math.tau - math.pi


def _unified(bm, kind: str) -> None:
    """One continuous sheet. The side part is a groove, and the crown stays closed."""
    spec = {
        "bob": dict(hem=-0.082, nape=0.03, puff=0.024, wave=0.0, tuck=0.016, hang=True),
        "crop": dict(hem=-0.27, nape=0.04, puff=0.014, wave=0.0, tuck=0.0, hang=True),
        "waves": dict(hem=-0.175, nape=0.02, puff=0.018, wave=0.032, tuck=0.0, hang=True),
        "tie": dict(hem=0.0, nape=0.0, puff=0.012, wave=0.0, tuck=0.0, hang=False),
    }[kind]
    part = math.pi + 0.16
    n_th, n_ph, n_hang = 72, 10, 16
    thick = 0.013
    grid: list[list[tuple[mathutils.Vector, mathutils.Vector]]] = []
    for j in range(n_th):
        theta = (j / n_th) * math.tau
        front = max(0.0, -math.cos(theta))
        back = max(0.0, math.cos(theta))
        signed = _ang_diff(theta, part)
        bang = kind != "tie" and -0.95 < signed < -0.04 and front > 0.35
        temple = kind == "tie" and 0.75 < abs(_ang_diff(theta, math.pi)) < 1.15
        phi_end = 1.08 + 0.62 * (1.0 - front)
        if bang:
            phi_end = 1.26
        column: list[tuple[mathutils.Vector, mathutils.Vector]] = []
        for i in range(n_ph):
            phi = 0.12 + (phi_end - 0.12) * i / (n_ph - 1)
            # Follow the skull. Extra volume belongs on the occiput, not as a point on the crown.
            occiput = spec["puff"] * (back ** 1.6) * min(1.0, max(0.0, (phi - 0.45) / 0.5))
            point, normal = _on_scalp(theta, phi, 0.014 + occiput)
            gap = abs(signed)
            if 1.0 < phi < 1.22 and gap < 0.08 and not bang:
                point -= normal * ((1.0 - gap / 0.08) ** 2) * 0.007
            column.append((point, normal))
        do_hang = spec["hang"] and not bang and front < 0.78
        if temple:
            do_hang = True
        if do_hang:
            start, normal = column[-1]
            radial = start - _CRANIUM
            radial.z = 0.0
            if radial.length < 1e-5:
                radial = mathutils.Vector((0.0, 1.0, 0.0))
            radial.normalize()
            across = mathutils.Vector((-radial.y, radial.x, 0.0))
            fall = 1.0 if temple else min(1.0, max(0.0, (0.85 - front) / 0.5))
            target = (spec["hem"] - spec["nape"] * back) if not temple else -0.012
            target = start.z * (1.0 - fall) + target * fall
            reach = max(start.z - target, 0.0) / n_hang
            for step in range(1, n_hang + 1):
                t = step / n_hang
                sway = math.sin(t * math.pi) * math.sin(t * math.tau + theta * 0.35) * spec["wave"] * fall
                curl = max(0.0, (t - 0.68) / 0.32) * spec["tuck"] * fall
                point = start + mathutils.Vector((0.0, 0.0, -reach * step))
                point += radial * (0.007 * t * fall + sway - curl)
                point += across * sway * 0.25
                column.append((point, radial))
        grid.append(column)
    rows = max(len(column) for column in grid)
    # Shorter columns (bangs, hairline) stay put. Pad by repeating the end so the sheet can close.
    for column in grid:
        while len(column) < rows:
            column.append(column[-1])
    outer = []
    inner = []
    for i in range(rows):
        outer.append([])
        inner.append([])
        for column in grid:
            point, normal = column[i]
            outer[-1].append(bm.verts.new(point + normal * thick))
            inner[-1].append(bm.verts.new(point))
    faces = []

    def quad(a, b, c, d):
        faces.append(bm.faces.new((a, b, c, d)))

    cols = len(grid)

    def live(a, b) -> bool:
        return (a.co - b.co).length > 0.003

    for i in range(rows - 1):
        for j in range(cols):
            j2 = (j + 1) % cols
            if not (live(outer[i][j], outer[i + 1][j]) or live(outer[i][j2], outer[i + 1][j2])):
                continue
            quad(outer[i][j], outer[i][j2], outer[i + 1][j2], outer[i + 1][j])
            quad(inner[i][j], inner[i + 1][j], inner[i + 1][j2], inner[i][j2])
    crown_p, crown_n = _on_scalp(0.0, 0.04, 0.016)
    crown_out = bm.verts.new(crown_p + crown_n * (thick * 0.35))
    crown_in = bm.verts.new(crown_p - crown_n * 0.002)
    for j in range(cols):
        j2 = (j + 1) % cols
        faces.append(bm.faces.new((crown_out, outer[0][j], outer[0][j2])))
        faces.append(bm.faces.new((crown_in, inner[0][j2], inner[0][j])))
    for j in range(cols):
        j2 = (j + 1) % cols
        quad(outer[-1][j], outer[-1][j2], inner[-1][j2], inner[-1][j])
    bmesh.ops.recalc_face_normals(bm, faces=faces)
    if kind == "tie":
        ball = bmesh.ops.create_uvsphere(bm, u_segments=32, v_segments=20, radius=1.0)
        for vert in ball["verts"]:
            vert.co.x *= 0.046
            vert.co.y *= 0.04
            vert.co.z *= 0.036
        bmesh.ops.translate(bm, verts=ball["verts"], vec=mathutils.Vector((0.0, 0.132, 0.152)))


def groom(bm, style: str) -> None:
    """Bob, long (crop), waves, or bun (tie). Names stay the ones the Look panel selects."""
    _load_scalp()
    _unified(bm, {"bob": "bob", "crop": "crop", "waves": "waves", "tie": "tie"}[style])


# Head-local feature anchors. The skull mesh is scaled by SKULL_SCALE at the end,
# and the skull object sits 0.02 above the head origin. Eyes are children of the head.
SKULL_SCALE = 0.132
EYE_X = 0.046
EYE_Y = -0.076
EYE_Z = 0.036
EYE_RADIUS = 0.017
EYE_RX, EYE_RY, EYE_RZ = 1.2, 0.38, 0.78
BALL_Y = 0.0


def _clamp(value: float, lo: float = 0.0, hi: float = 1.0) -> float:
    return max(lo, min(hi, value))


def _paint(bm, tint) -> None:
    layer = bm.loops.layers.color.new("Col")
    for face in bm.faces:
        for loop in face.loops:
            loop[layer] = tint(loop.vert.co)


def _bridge_rows(bm, rows: list[list]) -> None:
    for i in range(len(rows) - 1):
        a, b = rows[i], rows[i + 1]
        for j in range(len(a) - 1):
            bm.faces.new((a[j], a[j + 1], b[j + 1], b[j]))


def _gauss(x: float, z: float, sx: float, sz: float, ax: float, az: float) -> float:
    return math.exp(-(((x - sx) / ax) ** 2) - (((z - sz) / az) ** 2))


def _densify(bm, cuts: int = 1) -> None:
    bm.edges.ensure_lookup_table()
    bmesh.ops.subdivide_edges(bm, edges=list(bm.edges), cuts=cuts, smooth=0.0, use_grid_fill=True)
    bm.verts.ensure_lookup_table()


def sculpt_head(bm) -> None:
    """One continuous head. Features are sculpted on the dense mesh so subdivision cannot melt them.

    Faces -Y. Eyes are openings in this surface; the lids, brows, nose, and lips are the same skin.
    """
    bmesh.ops.create_uvsphere(bm, u_segments=72, v_segments=54, radius=1.0)
    for v in bm.verts:
        x, y, z = v.co.x, v.co.y, v.co.z
        cheek = 0.80 + 0.20 * max(0.0, 1.0 - abs(z - 0.02) * 1.2)
        x *= 0.88 * cheek
        y *= 0.80
        z = z * 1.18 - 0.02
        if z < -0.25:
            t = min(1.0, (-0.25 - z) / 0.7)
            x *= 1.0 - 0.34 * t * t
        if z < -0.55:
            z = -0.55 + (z + 0.55) * 0.5
            x *= 0.84
        v.co.x, v.co.y, v.co.z = x, y, z
    _densify(bm, 1)
    _densify(bm, 1)
    _densify(bm, 1)

    socket_x = EYE_X / SKULL_SCALE
    socket_z = (EYE_Z - 0.02) / SKULL_SCALE
    for v in bm.verts:
        x, y, z = v.co.x, v.co.y, v.co.z
        front = _clamp(-y * 1.2)
        chin = _gauss(x, z, 0.0, socket_z - 0.62, 0.12, 0.09)
        v.co.y -= chin * 0.10 * front
        for sx in (-socket_x, socket_x):
            dx = (x - sx) / 0.16
            dz = (z - socket_z) / 0.11
            radial = math.sqrt(dx * dx + dz * dz)
            well = math.exp(-(radial * radial) / 0.45)
            rim = math.exp(-((radial - 1.0) ** 2) / 0.14)
            # Upper lid drops across the top of the iris so the opening is an almond.
            lid = math.exp(-((radial - 0.25) ** 2) / 0.22) * _clamp(dz + 0.25)
            v.co.y += well * 0.32 * front
            v.co.y -= (rim * 0.05 + lid * 0.11) * front
            v.co.z -= lid * 0.045 * front
            brow = _gauss(x, z, sx, socket_z + 0.16, 0.10, 0.02)
            v.co.y -= brow * 0.035 * front
        for cx in (-0.40, 0.40):
            apple = _gauss(x, z, cx, socket_z - 0.06, 0.16, 0.14)
            v.co.y -= apple * 0.03 * front
    for _ in range(2):
        bmesh.ops.smooth_vert(bm, verts=list(bm.verts), factor=0.45, use_axis_x=True, use_axis_y=True, use_axis_z=True)
    bm.verts.ensure_lookup_table()
    # Lids are cut after the smooth, so the crease and the lid margin stay sharp.
    for v in bm.verts:
        x, y, z = v.co.x, v.co.y, v.co.z
        front = _clamp(-y * 1.3)
        if front < 0.25:
            continue
        for sx in (-socket_x, socket_x):
            dx = (x - sx) / 0.155
            if abs(dx) > 1.25:
                continue
            across = math.exp(-(dx * dx) / 0.55)
            dz = (z - socket_z) / 0.105
            margin = 0.42 - 0.30 * dx * dx
            band = math.exp(-((dz - margin) / 0.065) ** 2)
            weight = band * across * front
            v.co.y -= weight * 0.075
            v.co.z -= weight * 0.04
            crease = math.exp(-((dz - (margin + 0.17)) / 0.045) ** 2) * across * front
            v.co.y += crease * 0.058
            low = -0.30 + 0.08 * dx * dx
            lower = math.exp(-((dz - low) / 0.08) ** 2) * across * front
            v.co.y -= lower * 0.022
            v.co.z += lower * 0.005
        # The nose is pushed after the smooth, or the cheeks swallow it.
        # The tip is a wide bulb so the front reads and the profile stays round.
        bridge = _gauss(x, z, 0.0, socket_z - 0.04, 0.05, 0.14)
        trx = x / 0.16
        trz = (z - (socket_z - 0.20)) / 0.085
        r2 = trx * trx + trz * trz
        tip = math.exp(-(r2 * r2))
        # Push the shoulders forward so the tip is a blunt bulb, not a point.
        shoulder = math.exp(-((r2 - 0.55) ** 2) / 0.12)
        v.co.y -= (bridge * 0.09 + tip * 0.10 + shoulder * 0.08) * front
        for nx in (-0.13, 0.13):
            ala = _gauss(x, z, nx, socket_z - 0.235, 0.075, 0.05)
            v.co.y -= ala * 0.14 * front
        for nx in (-0.08, 0.08):
            pit = _gauss(x, z, nx, socket_z - 0.255, 0.034, 0.02)
            v.co.y += pit * 0.18 * front
        shelf = _gauss(x, z, 0.0, socket_z - 0.29, 0.10, 0.028)
        v.co.y += shelf * 0.03 * front
        philtrum = _gauss(x, z, 0.0, socket_z - 0.33, 0.03, 0.045)
        v.co.y += philtrum * 0.05 * front
    lid_verts = [
        v
        for v in bm.verts
        if any(abs(v.co.x - sx) < 0.22 and abs(v.co.z - socket_z) < 0.16 for sx in (-socket_x, socket_x))
    ]
    if lid_verts:
        bmesh.ops.smooth_vert(bm, verts=lid_verts, factor=0.22, use_axis_x=True, use_axis_y=True, use_axis_z=True)
    bmesh.ops.scale(bm, vec=(SKULL_SCALE, SKULL_SCALE, SKULL_SCALE), verts=list(bm.verts))
    socket_local_z = EYE_Z - 0.02

    def tint(co: mathutils.Vector):
        # A warm bias, not a flat white, so the swatch still shows through.
        red, green, blue = 0.96, 0.86, 0.78
        for sx in (-EYE_X, EYE_X):
            dx = (co.x - sx) / (0.155 * SKULL_SCALE)
            if abs(dx) > 1.3:
                continue
            across = math.exp(-(dx * dx) / 0.55)
            margin_z = socket_local_z + (0.42 - 0.30 * dx * dx) * 0.105 * SKULL_SCALE
            line = math.exp(-(((co.z - margin_z) / 0.00085) ** 2)) * across
            red -= 0.55 * line
            green -= 0.48 * line
            blue -= 0.42 * line
            crease_z = margin_z + 0.20 * 0.105 * SKULL_SCALE
            fold = math.exp(-(((co.z - crease_z) / 0.0007) ** 2)) * across
            red -= 0.42 * fold
            green -= 0.36 * fold
            blue -= 0.30 * fold
            span = crease_z - margin_z
            if span > 0.0004:
                placed = (co.z - margin_z) / span
                if 0.12 < placed < 0.82:
                    lid_light = math.sin((placed - 0.12) / 0.7 * math.pi) * across
                    red += 0.07 * lid_light
                    green += 0.045 * lid_light
                    blue += 0.03 * lid_light
            shade = _gauss(co.x, co.z, sx, socket_local_z, 0.014, 0.008)
            red -= 0.14 * shade
            green -= 0.11 * shade
            blue -= 0.08 * shade
        under = _gauss(co.x, co.z, 0.0, socket_local_z - 0.030, 0.014, 0.0045)
        red -= 0.28 * under
        green -= 0.24 * under
        blue -= 0.20 * under
        for nx in (-0.011, 0.011):
            pit = _gauss(co.x, co.z, nx, socket_local_z - 0.033, 0.0046, 0.0032)
            red -= 0.9 * pit
            green -= 0.82 * pit
            blue -= 0.74 * pit
            crease = _gauss(co.x, co.z, nx * 1.45, socket_local_z - 0.010, 0.0038, 0.024)
            red -= 0.26 * crease
            green -= 0.22 * crease
            blue -= 0.18 * crease
        for cx in (-0.055, 0.055):
            blush = _gauss(co.x, co.z, cx, socket_local_z - 0.010, 0.024, 0.018)
            red += 0.12 * blush
            green -= 0.04 * blush
            blue -= 0.06 * blush
        nose_warm = _gauss(co.x, co.z, 0.0, socket_local_z - 0.024, 0.014, 0.018)
        red += 0.05 * nose_warm
        blue -= 0.04 * nose_warm
        return (_clamp(red), _clamp(green), _clamp(blue), 1.0)

    _paint(bm, tint)


def _forehead_grid() -> dict[tuple[int, int], float]:
    """Front-most skull Y in head space, keyed by rounded XZ."""
    skull = bpy.data.objects.get("skull")
    grid: dict[tuple[int, int], float] = {}
    if skull is None:
        return grid
    cell = 0.0035
    origin = skull.location.copy()
    for v in skull.data.vertices:
        co = origin + v.co
        if co.y > -0.04:
            continue
        key = (round(co.x / cell), round(co.z / cell))
        prev = grid.get(key)
        if prev is None or co.y < prev:
            grid[key] = co.y
    return grid


def _surface_y(grid: dict[tuple[int, int], float], x: float, z: float, cell: float = 0.0035) -> float:
    ix = round(x / cell)
    iz = round(z / cell)
    best = None
    best_d = 1e9
    for dx in range(-3, 4):
        for dz in range(-3, 4):
            y = grid.get((ix + dx, iz + dz))
            if y is None:
                continue
            dist = dx * dx + dz * dz
            if dist < best_d:
                best_d = dist
                best = y
    return -0.095 if best is None else best


def sculpt_brow_on_skin(bm, sign: float) -> None:
    """An arch laid on the forehead. Head-local, object origin at the head."""
    grid = _forehead_grid()
    count = 22
    xs, ys, zs = [], [], []
    for i in range(count):
        t = i / (count - 1)
        x = sign * ((EYE_X - 0.012) + t * 0.046)
        z = EYE_Z + 0.004 + math.sin(t * math.pi) * 0.016 - (t ** 1.25) * 0.012
        xs.append(x)
        zs.append(z)
        ys.append(_surface_y(grid, x, z))
    for _ in range(5):
        nxt = ys[:]
        for i in range(1, count - 1):
            nxt[i] = ys[i - 1] * 0.25 + ys[i] * 0.5 + ys[i + 1] * 0.25
        ys = nxt
    top, bottom = [], []
    for i in range(count):
        t = i / (count - 1)
        if i == 0:
            tx, tz = xs[1] - xs[0], zs[1] - zs[0]
        elif i == count - 1:
            tx, tz = xs[-1] - xs[-2], zs[-1] - zs[-2]
        else:
            tx, tz = xs[i + 1] - xs[i - 1], zs[i + 1] - zs[i - 1]
        length = math.hypot(tx, tz) or 1.0
        px, pz = -tz / length, tx / length
        if pz < 0.0:
            px, pz = -px, -pz
        # Pointed at both ends, thickest through the inner arch. A line, not a ribbon.
        half = 0.0012 * max(0.16, math.sin(t * math.pi) ** 0.4) * (1.0 - 0.5 * t)
        y = ys[i] - 0.00065
        top.append(bm.verts.new((xs[i] + px * half, y, zs[i] + pz * half)))
        bottom.append(bm.verts.new((xs[i] - px * half, y, zs[i] - pz * half)))
    back_top = [bm.verts.new((v.co.x, v.co.y + 0.0008, v.co.z)) for v in top]
    back_bottom = [bm.verts.new((v.co.x, v.co.y + 0.0008, v.co.z)) for v in bottom]
    _bridge_rows(bm, [bottom, top])
    _bridge_rows(bm, [top, back_top])
    _bridge_rows(bm, [back_top, back_bottom])
    _bridge_rows(bm, [back_bottom, bottom])
    bm.faces.new((bottom[0], top[0], back_top[0], back_bottom[0]))
    bm.faces.new((back_bottom[-1], back_top[-1], top[-1], bottom[-1]))


def sculpt_lash_line(bm, sign: float) -> None:
    """Dark lid margin. Sits across the top of the iris so the eye reads as an almond."""
    count = 22
    root, tip = [], []
    for i in range(count):
        t = i / (count - 1)
        theta = (t - 0.5) * 1.55
        outer = t if sign > 0.0 else 1.0 - t
        x = math.sin(theta) * 0.0155
        z = 0.0062 - outer * outer * 0.0084
        y = -0.0122
        root.append(bm.verts.new((x, y, z)))
        tip.append(bm.verts.new((x * 1.01, y - 0.0011, z + 0.00115)))
    for i in range(count - 1):
        bm.faces.new((root[i], root[i + 1], tip[i + 1], tip[i]))
    if bm.faces:
        bmesh.ops.solidify(bm, geom=list(bm.faces), thickness=0.0004)


def sculpt_lower_lid(bm, sign: float) -> None:
    """A thin lower lid. The outer corner lifts so the eye stays an almond."""
    count = 20
    root, tip = [], []
    for i in range(count):
        t = i / (count - 1)
        theta = (t - 0.5) * 1.35
        outer = t if sign > 0.0 else 1.0 - t
        x = math.sin(theta) * 0.0148
        z = -0.0052 + outer * outer * 0.0036
        y = -0.0104
        root.append(bm.verts.new((x, y, z)))
        tip.append(bm.verts.new((x, y - 0.0007, z - 0.0007)))
    for i in range(count - 1):
        bm.faces.new((root[i], root[i + 1], tip[i + 1], tip[i]))
    if bm.faces:
        bmesh.ops.solidify(bm, geom=list(bm.faces), thickness=0.00028)


def _lip_curve(count: int, kind: str) -> tuple[list[float], list[float], list[float], list[float]]:
    """Head-local samples. Corners pinch shut so the lip edge meets the cheek."""
    xs, outer, inner, proud = [], [], [], []
    slit = -0.0136
    half_w = 0.0225
    for i in range(count):
        t = i / (count - 1)
        u = (t - 0.5) * 2.0
        fade = max(0.08, max(0.0, 1.0 - u * u) ** 0.62)
        smile = 0.00115 * u * u
        mouth = slit + smile
        xs.append(u * half_w)
        if kind == "upper":
            peaks = 0.00115 * math.exp(-((abs(u) - 0.24) ** 2) / 0.018)
            dip = 0.00085 * math.exp(-(u * u) / 0.035)
            outer.append(mouth + 0.0044 * fade + peaks * fade - dip * fade)
            inner.append(mouth + 0.00022 * fade)
            proud.append(0.00155 * fade)
        else:
            outer.append(mouth - 0.0054 * (fade ** 0.72))
            inner.append(mouth - 0.00018 * fade)
            proud.append(0.00185 * fade)
    return xs, outer, inner, proud


def _smooth_ys(ys: list[float]) -> list[float]:
    for _ in range(4):
        nxt = ys[:]
        for i in range(1, len(ys) - 1):
            nxt[i] = ys[i - 1] * 0.25 + ys[i] * 0.5 + ys[i + 1] * 0.25
        ys = nxt
    return ys


def sculpt_lip_on_skin(bm, kind: str) -> None:
    """Vermilion with a flush edge. The center rolls forward; the corners pinch into the cheek."""
    grid = _forehead_grid()
    count = 30
    xs, outer_z, inner_z, proud = _lip_curve(count, kind)
    outer_y = _smooth_ys([_surface_y(grid, x, z) for x, z in zip(xs, outer_z)])
    inner_y = _smooth_ys([_surface_y(grid, x, z) for x, z in zip(xs, inner_z)])
    edge_row, mid_row, inner_row = [], [], []
    for i in range(count):
        y_edge = outer_y[i] - 0.00028 * max(proud[i] / 0.0018, 0.0)
        y_mid = (outer_y[i] + inner_y[i]) * 0.5 - proud[i]
        y_inner = inner_y[i] - 0.00022
        z_mid = (outer_z[i] + inner_z[i]) * 0.5
        edge_row.append(bm.verts.new((xs[i], y_edge, outer_z[i])))
        mid_row.append(bm.verts.new((xs[i], y_mid, z_mid)))
        inner_row.append(bm.verts.new((xs[i], y_inner, inner_z[i])))
    back_edge = [bm.verts.new((v.co.x, v.co.y + 0.0011, v.co.z)) for v in edge_row]
    back_mid = [bm.verts.new((v.co.x, v.co.y + 0.0011, v.co.z)) for v in mid_row]
    back_inner = [bm.verts.new((v.co.x, v.co.y + 0.0011, v.co.z)) for v in inner_row]
    _bridge_rows(bm, [edge_row, mid_row])
    _bridge_rows(bm, [mid_row, inner_row])
    _bridge_rows(bm, [inner_row, back_inner])
    _bridge_rows(bm, [back_inner, back_mid])
    _bridge_rows(bm, [back_mid, back_edge])
    _bridge_rows(bm, [back_edge, edge_row])


def sculpt_mouth_slit(bm) -> None:
    """The dark line where the lips meet."""
    grid = _forehead_grid()
    count = 26
    xs, _, inner, proud = _lip_curve(count, "upper")
    # Reuse the upper lip's inner edge, which is the slit.
    _, outer, _, _ = _lip_curve(count, "upper")
    del outer
    zs = inner
    ys = _smooth_ys([_surface_y(grid, x, z) for x, z in zip(xs, zs)])
    top, bottom = [], []
    for i in range(count):
        y = ys[i] - 0.00045 - proud[i] * 0.35
        top.append(bm.verts.new((xs[i], y, zs[i] + 0.00032)))
        bottom.append(bm.verts.new((xs[i], y, zs[i] - 0.00032)))
    back_top = [bm.verts.new((v.co.x, v.co.y + 0.0007, v.co.z)) for v in top]
    back_bottom = [bm.verts.new((v.co.x, v.co.y + 0.0007, v.co.z)) for v in bottom]
    _bridge_rows(bm, [bottom, top])
    _bridge_rows(bm, [top, back_top])
    _bridge_rows(bm, [back_top, back_bottom])
    _bridge_rows(bm, [back_bottom, bottom])
    bm.faces.new((bottom[0], top[0], back_top[0], back_bottom[0]))
    bm.faces.new((back_bottom[-1], back_top[-1], top[-1], bottom[-1]))


def sculpt_ear(bm, sign: float) -> None:
    """A helix tube with a lobe. sign +1 grows toward +X."""
    steps, sides = 20, 8
    rings = []
    for i in range(steps):
        t = i / (steps - 1)
        ang = math.radians(-30) + math.radians(210) * t
        z = math.cos(ang) * 0.055
        y = math.sin(ang) * 0.030
        x = 0.014 + 0.026 * max(0.0, math.sin(ang))
        tube = 0.011 if t < 0.2 or t > 0.8 else 0.0075
        ring = []
        for j in range(sides):
            beta = (j / sides) * math.tau
            ring.append(
                bm.verts.new(
                    (
                        sign * (x + math.cos(beta) * tube),
                        y + math.sin(beta) * tube * 0.72,
                        z + math.sin(beta) * tube * 0.35,
                    )
                )
            )
        rings.append(ring)
    for i in range(steps - 1):
        a, b = rings[i], rings[i + 1]
        for j in range(sides):
            j2 = (j + 1) % sides
            bm.faces.new((a[j], b[j], b[j2], a[j2]))
    if rings:
        bm.faces.new(tuple(rings[0]))
        bm.faces.new(tuple(reversed(rings[-1])))

    def tint(co: mathutils.Vector):
        warmth = _clamp(1.0 - abs(co.z + 0.02) * 8.0)
        return (1.0, 0.96 - 0.03 * warmth, 0.94 - 0.04 * warmth, 1.0)

    _paint(bm, tint)


def _lid_point(theta: float, phi: float, rx: float, ry: float, rz: float) -> tuple[float, float, float]:
    cphi = math.cos(phi)
    return (
        math.sin(theta) * cphi * rx,
        BALL_Y - math.cos(theta) * cphi * ry,
        math.sin(phi) * rz,
    )


def sculpt_lid(bm, upper: bool, outer: float) -> None:
    """Two-layer lid shell. The upper lash line sits over the iris, not across it."""
    columns, rows = 18, 4

    def sheet(scale: float) -> list[list]:
        grid = []
        rx = EYE_RADIUS * EYE_RX * 1.12 * scale
        ry = EYE_RADIUS * EYE_RY * 1.06 * scale
        rz = EYE_RADIUS * EYE_RZ * 1.08 * scale
        for j in range(rows):
            band = []
            vt = j / (rows - 1)
            for i in range(columns):
                ut = i / (columns - 1)
                theta = (ut - 0.5) * 2.25
                outer_t = ut if outer > 0.0 else 1.0 - ut
                if upper:
                    phi = 0.46 + vt * 0.72
                    phi -= (outer_t ** 2) * 0.1 * (1.0 - vt * 0.3)
                else:
                    phi = -0.34 - vt * 0.32
                band.append(bm.verts.new(_lid_point(theta, phi, rx, ry, rz)))
            grid.append(band)
        return grid

    def stitch(a: list, b: list) -> None:
        for i in range(len(a) - 1):
            bm.faces.new((a[i], a[i + 1], b[i + 1], b[i]))

    cover = sheet(1.0)
    lining = sheet(0.94)
    _bridge_rows(bm, cover)
    _bridge_rows(bm, list(reversed(lining)))
    stitch(cover[0], lining[0])
    stitch(lining[-1], cover[-1])
    stitch([row[0] for row in lining], [row[0] for row in cover])
    stitch([row[-1] for row in cover], [row[-1] for row in lining])


def sculpt_lash(bm, outer: float) -> None:
    count = 16
    root = []
    tip = []
    rx = EYE_RADIUS * EYE_RX * 1.12
    ry = EYE_RADIUS * EYE_RY * 1.08
    rz = EYE_RADIUS * EYE_RZ * 1.08
    for i in range(count):
        t = i / (count - 1)
        theta = (t - 0.5) * 2.25
        outer_t = t if outer > 0.0 else 1.0 - t
        phi = 0.38 - (outer_t ** 2) * 0.14
        x, y, z = _lid_point(theta, phi, rx, ry, rz)
        root.append(bm.verts.new((x, y, z)))
        tip.append(bm.verts.new((x * 1.02, y - 0.0028, z + 0.0024)))
    for i in range(count - 1):
        bm.faces.new((root[i], root[i + 1], tip[i + 1], tip[i]))
    if bm.faces:
        bmesh.ops.solidify(bm, geom=list(bm.faces), thickness=0.0009)


def sculpt_limbus(bm) -> None:
    major, minor = 0.0124, 0.0011
    around, tube = 22, 8
    rings = []
    for i in range(around):
        angle = (i / around) * math.tau
        ring = []
        for j in range(tube):
            beta = (j / tube) * math.tau
            radius = major + minor * math.cos(beta)
            ring.append(bm.verts.new((radius * math.cos(angle), minor * math.sin(beta), radius * math.sin(angle))))
        rings.append(ring)
    for i in range(around):
        nxt = rings[(i + 1) % around]
        for j in range(tube):
            j2 = (j + 1) % tube
            bm.faces.new((rings[i][j], nxt[j], nxt[j2], rings[i][j2]))


def sculpt_nose(bm, kind: str) -> None:
    """Lofted bridge, tip, and alae. Local +Y sinks into the face; the tip is -Y."""
    width, projection, length = {"round": (1.16, 0.9, 0.92), "soft": (1.0, 1.0, 1.0), "angular": (0.84, 1.14, 1.14)}[kind]
    spine = (
        (0.007, 0.010, 0.038),
        (0.008, -0.004, 0.024),
        (0.009, -0.016, 0.012),
        (0.012, -0.036, 0.001),
        (0.020, -0.024, -0.012),
        (0.013, -0.012, -0.020),
    )
    rings = []
    for half, y, z in spine:
        half *= width
        y *= projection
        z *= length
        ring = []
        for px, py in (
            (0.0, 0.004),
            (-half, -half * 0.1),
            (-half * 0.62, -half * 0.9),
            (0.0, -half * 1.15),
            (half * 0.62, -half * 0.9),
            (half, -half * 0.1),
        ):
            ring.append(bm.verts.new((px, y + py, z)))
        rings.append(ring)
    for i in range(len(rings) - 1):
        a, b = rings[i], rings[i + 1]
        for j in range(len(a)):
            j2 = (j + 1) % len(a)
            bm.faces.new((a[j], a[j2], b[j2], b[j]))
    bm.faces.new(tuple(rings[0]))
    bm.faces.new(tuple(reversed(rings[-1])))


def sculpt_nostril(bm) -> None:
    bmesh.ops.create_uvsphere(bm, u_segments=12, v_segments=8, radius=0.0068)
    for v in bm.verts:
        v.co.y *= 0.55
        v.co.z *= 0.65


def sculpt_lips(bm, width: float, fullness: float) -> None:
    """Two smooth volumes: a thinner upper lip and a fuller lower lip."""

    def pill(z_center: float, height: float, depth: float, forward: float, bow: bool) -> None:
        existing = set(bm.verts)
        bmesh.ops.create_uvsphere(bm, u_segments=28, v_segments=14, radius=1.0)
        for v in bm.verts:
            if v in existing:
                continue
            x, y, z = v.co.x, v.co.y, v.co.z
            taper = max(0.28, 1.0 - 0.62 * x * x)
            bump = 0.0
            if bow:
                peaks = math.exp(-((abs(x) - 0.34) ** 2) / 0.06)
                dip = math.exp(-(x * x) / 0.045)
                bump = (peaks * 0.18 - dip * 0.22) * height * max(z, 0.0)
            v.co.x = x * width * 0.5
            v.co.y = y * depth * taper - forward
            v.co.z = z * height * taper + z_center + bump

    pill(0.0032, 0.0072 * fullness, 0.0075, 0.004, True)
    pill(-0.0052, 0.0105 * fullness, 0.0085, 0.005, False)


def sculpt_mouth_line(bm, width: float) -> None:
    count = 14
    front = []
    back = []
    for i in range(count):
        t = i / (count - 1)
        falloff = math.sin(t * math.pi)
        x = (t - 0.5) * width * 0.82
        front.append(bm.verts.new((x, -0.003 * falloff, 0.0032 * falloff)))
        back.append(bm.verts.new((x * 0.92, 0.007, -0.0032 * falloff)))
    for i in range(count - 1):
        bm.faces.new((front[i], front[i + 1], back[i + 1], back[i]))
    bmesh.ops.solidify(bm, geom=list(bm.faces), thickness=0.0024)


def sculpt_brow(bm, outer: float, arch: float, length: float, thick: float) -> None:
    count = 10
    top = []
    bottom = []
    for i in range(count):
        t = i / (count - 1)
        x = outer * (0.004 + t * length)
        z = arch * math.sin(t * math.pi) - 0.008 * t
        y = -0.004 * math.sin(t * math.pi)
        weight = thick * (1.0 - 0.62 * t)
        top.append(bm.verts.new((x, y, z + weight)))
        bottom.append(bm.verts.new((x, y - 0.003, z - weight * 0.28)))
    back_top = [bm.verts.new((v.co.x, v.co.y + 0.007, v.co.z)) for v in top]
    back_bottom = [bm.verts.new((v.co.x, v.co.y + 0.007, v.co.z)) for v in bottom]
    _bridge_rows(bm, [bottom, top])
    _bridge_rows(bm, [top, back_top])
    _bridge_rows(bm, [back_top, back_bottom])
    _bridge_rows(bm, [back_bottom, bottom])
    for edge in ((top, back_top, back_bottom, bottom),):
        bm.faces.new((edge[0][0], edge[1][0], edge[2][0], edge[3][0]))
        bm.faces.new((edge[3][-1], edge[2][-1], edge[1][-1], edge[0][-1]))


def sculpt_cheek(bm) -> None:
    bmesh.ops.create_uvsphere(bm, u_segments=14, v_segments=10, radius=0.024)
    for v in bm.verts:
        v.co.y *= 0.42
        v.co.z *= 0.72


def sculpt_jaw(bm) -> None:
    bmesh.ops.create_uvsphere(bm, u_segments=22, v_segments=14, radius=1.0)
    for v in bm.verts:
        x, y, z = v.co.x, v.co.y, v.co.z
        v.co.x = x * (0.05 + 0.012 * max(0.0, y))
        v.co.y = y * 0.026 - 0.006
        v.co.z = z * 0.028 - 0.006
        if z < 0 and y < 0:
            v.co.z -= 0.006
            v.co.x *= 0.8


def _shader(mat: bpy.types.Material, **values: object) -> None:
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    for key, value in values.items():
        sock = bsdf.inputs.get(key)
        if sock is not None:
            sock.default_value = value


def sculpt_torso(bm) -> None:
    """Chest volume. Sex and the chest control scale this in the viewer."""
    put_ellipsoid(bm, 0.11, 0.06, 0.08, (0.0, -0.04, 0.02), 28, 18)
    put_ellipsoid(bm, 0.055, 0.035, 0.06, (-0.06, -0.07, 0.0), 22, 14)
    put_ellipsoid(bm, 0.055, 0.035, 0.06, (0.06, -0.07, 0.0), 22, 14)


def sculpt_shell(bm) -> None:
    """Shoulders wider than the head, then a ribcage. The waist is a separate band."""
    _lathe(
        bm,
        [
            (0.10, 0.145, 0.105),
            (0.18, 0.170, 0.115),
            (0.26, 0.190, 0.125),
            (0.34, 0.155, 0.105),
            (0.42, 0.100, 0.078),
        ],
        samples=40,
        segments=64,
    )


def sculpt_waistband(bm) -> None:
    """Waist the viewer can narrow without widening the shoulders."""
    _lathe(
        bm,
        [
            (0.02, 0.145, 0.098),
            (0.07, 0.100, 0.072),
            (0.12, 0.086, 0.062),
            (0.17, 0.130, 0.088),
        ],
        samples=24,
        segments=48,
    )


def _lathe(bm, keys: list[tuple[float, float, float]], samples: int = 48, segments: int = 72) -> None:
    """Closed shell from (z, width radius, depth radius) keys. +Z is up, -Y is front."""

    def sample(z: float) -> tuple[float, float]:
        if z <= keys[0][0]:
            return keys[0][1], keys[0][2]
        if z >= keys[-1][0]:
            return keys[-1][1], keys[-1][2]
        for i in range(len(keys) - 1):
            z0, x0, y0 = keys[i]
            z1, x1, y1 = keys[i + 1]
            if z0 <= z <= z1:
                t = (z - z0) / max(1e-6, z1 - z0)
                t = t * t * (3 - 2 * t)
                return x0 + (x1 - x0) * t, y0 + (y1 - y0) * t
        return keys[-1][1], keys[-1][2]

    z_lo, z_hi = keys[0][0], keys[-1][0]
    rows = []
    for i in range(samples):
        z = z_lo + (z_hi - z_lo) * i / (samples - 1)
        rx, ry = sample(z)
        row = []
        for j in range(segments):
            angle = j / segments * math.tau
            row.append(bm.verts.new((math.cos(angle) * rx, -math.sin(angle) * ry, z)))
        rows.append(row)
    for i in range(samples - 1):
        for j in range(segments):
            j2 = (j + 1) % segments
            bm.faces.new((rows[i][j], rows[i][j2], rows[i + 1][j2], rows[i + 1][j]))
    top = bm.verts.new((0.0, 0.0, z_hi))
    bottom = bm.verts.new((0.0, 0.0, z_lo))
    for j in range(segments):
        j2 = (j + 1) % segments
        bm.faces.new((top, rows[-1][j], rows[-1][j2]))
        bm.faces.new((bottom, rows[0][j2], rows[0][j]))


def sculpt_shirt(bm, style: str) -> None:
    """Hourglass torso. The shoulder slopes down and out; it does not end in a point."""
    _lathe(
        bm,
        [
            (-0.02, 0.112, 0.078),
            (0.04, 0.098, 0.068),
            (0.09, 0.074, 0.054),
            (0.15, 0.108, 0.074),
            (0.22, 0.148, 0.102),
            (0.28, 0.140, 0.090),
            (0.34, 0.152, 0.086),
            (0.41, 0.060, 0.046),
        ],
        samples=64,
        segments=88,
    )
    for vert in bm.verts:
        ax = abs(vert.co.x)
        side = ax / max(1e-4, math.hypot(vert.co.x, vert.co.y))
        if side < 0.6 or vert.co.z < 0.30 or vert.co.z > 0.40:
            continue
        # 0 near the neck, 1 down at the arm. The shoulder widens as it drops.
        t = max(0.0, min(1.0, (0.40 - vert.co.z) / 0.10))
        t = t * t * (3.0 - 2.0 * t)
        target = 0.08 + 0.12 * t
        blend = (side - 0.6) / 0.4
        new_ax = ax + (target - ax) * blend
        vert.co.x = math.copysign(new_ax, vert.co.x)
        vert.co.z -= max(0.0, new_ax - 0.10) * 0.16 * blend
    # Two chest volumes, not one tube. They sit on the front of the ribcage.
    put_ellipsoid(bm, 0.072, 0.026, 0.048, (-0.038, -0.058, 0.20), 26, 18)
    put_ellipsoid(bm, 0.072, 0.026, 0.048, (0.038, -0.058, 0.20), 26, 18)
    if style == "tee":
        for vert in bm.verts:
            if vert.co.z > 0.34:
                vert.co.z -= (vert.co.z - 0.34) * 0.35


def sculpt_hips(bm) -> None:
    """Hip flare wider than the waist, tucked where the thighs begin."""
    _lathe(
        bm,
        [
            (-0.06, 0.128, 0.094),
            (0.00, 0.165, 0.110),
            (0.05, 0.176, 0.116),
            (0.10, 0.148, 0.100),
        ],
        samples=36,
        segments=80,
    )


def sculpt_neck(bm) -> None:
    """Short neck. Wide under the jaw, wider still where it meets the shoulders."""
    _lathe(
        bm,
        [
            (-0.05, 0.130, 0.082),
            (-0.01, 0.096, 0.074),
            (0.04, 0.102, 0.080),
            (0.08, 0.118, 0.090),
        ],
        samples=32,
        segments=48,
    )


def sculpt_limb(
    bm,
    length: float,
    r_top: float,
    r_bot: float,
    bulge: float = 0.0,
    bulge_at: float = 0.5,
    bow: float = 0.0,
    profile: list[tuple[float, float]] | None = None,
    cap_scale: float = 1.0,
    depth: float = 0.9,
) -> None:
    """Limb along Z. profile is (t, radius) from the bottom. bow bends the middle forward."""
    segments = 48
    shaft_rings = 32
    cap_rings = 8
    half = length * 0.5

    def radius_at(t: float) -> float:
        if profile:
            if t <= profile[0][0]:
                radius = profile[0][1]
            elif t >= profile[-1][0]:
                radius = profile[-1][1]
            else:
                radius = profile[-1][1]
                for i in range(len(profile) - 1):
                    t0, r0 = profile[i]
                    t1, r1 = profile[i + 1]
                    if t0 <= t <= t1:
                        u = (t - t0) / max(1e-6, t1 - t0)
                        u = u * u * (3 - 2 * u)
                        radius = r0 + (r1 - r0) * u
                        break
        else:
            radius = r_bot + (r_top - r_bot) * t
        return radius + bulge * math.exp(-((t - bulge_at) ** 2) / 0.02)

    def ring(z: float, radius: float, y_off: float):
        row = []
        for j in range(segments):
            angle = j / segments * math.tau
            row.append(bm.verts.new((math.cos(angle) * radius, math.sin(angle) * radius * depth + y_off, z)))
        return row

    r_lo = profile[0][1] if profile else r_bot
    r_hi = profile[-1][1] if profile else r_top
    rows = []
    bottom = bm.verts.new((0.0, 0.0, -half - r_lo * cap_scale))
    for i in range(1, cap_rings):
        angle = (i / cap_rings) * math.pi * 0.5
        rows.append(ring(-half - r_lo * cap_scale * math.cos(angle), r_lo * math.sin(angle), 0.0))
    for i in range(shaft_rings + 1):
        t = i / shaft_rings
        y_off = -bow * math.sin(t * math.pi)
        rows.append(ring(-half + length * t, radius_at(t), y_off))
    for i in range(1, cap_rings):
        angle = (i / cap_rings) * math.pi * 0.5
        rows.append(ring(half + r_hi * cap_scale * math.sin(angle), r_hi * math.cos(angle), 0.0))
    top = bm.verts.new((0.0, 0.0, half + r_hi * cap_scale))
    for i in range(len(rows) - 1):
        for j in range(segments):
            j2 = (j + 1) % segments
            bm.faces.new((rows[i][j], rows[i][j2], rows[i + 1][j2], rows[i + 1][j]))
    for j in range(segments):
        j2 = (j + 1) % segments
        bm.faces.new((bottom, rows[0][j2], rows[0][j]))
        bm.faces.new((top, rows[-1][j], rows[-1][j2]))


def _digit(bm, start, end, radius: float, tip: float, segments: int = 14) -> None:
    put_capsule(bm, radius, start, end, segments=segments, tip=tip)


def build_hand(bm, sign: float) -> None:
    """Wrist continues the arm. Four fingers and a thumb hang with a small curl."""
    side = 1.0 if sign >= 0 else -1.0
    # The wrist stub reaches up into the arm so the hand is not a separate mitten.
    _digit(bm, (0.0, 0.0, 0.055), (0.0, -0.004, -0.012), 0.024, 0.022, 18)
    put_ellipsoid(bm, 0.046, 0.016, 0.026, (0.0, -0.004, -0.028), 32, 20)
    put_ellipsoid(bm, 0.048, 0.014, 0.010, (0.0, -0.008, -0.048), 24, 14)
    knuckle_z = -0.052
    fingers = (
        (0.036, 0.085, 0.012),
        (0.006, 0.095, 0.013),
        (-0.024, 0.085, 0.012),
        (-0.050, 0.072, 0.011),
    )
    for x, length, radius in fingers:
        y = -0.008
        z = knuckle_z
        bend = 0.16
        rad = radius
        for part in (0.46, 0.32, 0.22):
            seg = length * part
            y2 = y - seg * math.sin(bend)
            z2 = z - seg * math.cos(bend)
            _digit(bm, (side * x, y, z), (side * x, y2, z2), rad, rad * 0.9, 16)
            y, z = y2, z2
            bend += 0.18
            rad *= 0.88
    _digit(bm, (side * 0.042, -0.012, -0.018), (side * 0.072, -0.028, -0.036), 0.016, 0.014, 16)
    _digit(bm, (side * 0.068, -0.028, -0.034), (side * 0.080, -0.036, -0.070), 0.014, 0.016, 16)


def build_person() -> None:
    skin = material("Skin", "#e0a882", 0.42)
    _shader(skin, **{"Subsurface Weight": 0.18, "Subsurface Scale": 0.008, "Specular IOR Level": 0.32})
    hair_mat = material("Hair", "#3a2a24", 0.38)
    hair_bob_mat = material("HairBob", "#1c1a1a", 0.92)
    hair_bob_bsdf = hair_bob_mat.node_tree.nodes["Principled BSDF"]
    if "Specular IOR Level" in hair_bob_bsdf.inputs:
        hair_bob_bsdf.inputs["Specular IOR Level"].default_value = 0.12
    top = material("Top", "#c4533a", 0.62)
    bottom = material("Bottom", "#2c3a4e", 0.7)
    shoes_mat = material("Shoes", "#2a2420", 0.42)
    eye_mat = material("Eye", "#3d6b4f", 0.18)
    white = material("EyeWhite", "#f4f7fb", 0.32)
    _shader(white, **{"Emission Strength": 0.05})
    white.node_tree.nodes["Principled BSDF"].inputs["Emission Color"].default_value = hex_color("#f7fbff")
    brow_mat = material("Brow", "#0c0806", 0.85)
    lip = material("Lip", "#b34756", 0.42)
    _shader(lip, **{"Sheen Weight": 0.22, "Sheen Roughness": 0.42, "Specular IOR Level": 0.4})
    catch = material("Catch", "#ffffff", 0.08)
    _shader(catch, **{"Emission Strength": 0.7})
    catch.node_tree.nodes["Principled BSDF"].inputs["Emission Color"].default_value = hex_color("#fffaf2")
    nostril_mat = material("Nostril", "#2a1614", 0.9)
    mouth_mat = material("Mouth", "#140c0e", 0.94)
    limbus_mat = material("Limbus", "#17211f", 0.42)
    pupil_mat = material("Pupil", "#0c0a09", 0.28)

    root = empty("person", None, (0, 0, 0), "character")
    hips = empty("hips", root, (0, 0, 1.02), "bone")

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

    def limb(name, parent, loc, length, r_top, r_bot, mat, bulge=0.0, bulge_at=0.5, bow=0.0, profile=None, cap_scale=1.0, depth=0.9):
        joint = empty(name, parent, loc, "bone")

        def build(bm, length=length, r_top=r_top, r_bot=r_bot, bulge=bulge, bulge_at=bulge_at, bow=bow, profile=profile, cap_scale=cap_scale, depth=depth):
            sculpt_limb(bm, length, r_top, r_bot, bulge, bulge_at, bow, profile, cap_scale, depth)

        mesh = new_mesh(name + "_mesh", build)
        mesh.location = (0, 0, -length * 0.5)
        assign(mesh, mat)
        mark(mesh, "body")
        mesh.parent = joint
        link(mesh)
        densify(mesh, 1)
        return joint

    # Knee radii match. No end caps, so the thigh flows into the shin.
    thigh = ((0.0, 0.046), (0.28, 0.054), (0.58, 0.074), (0.86, 0.090), (1.0, 0.086))
    calf = ((0.0, 0.030), (0.32, 0.036), (0.62, 0.046), (0.86, 0.044), (1.0, 0.046))
    leg_l = limb("leg_l", hips, (-0.090, 0.0, 0.0), 0.46, 0.086, 0.046, skin, profile=thigh, depth=0.88, cap_scale=0.0)
    shin_l = limb("shin_l", leg_l, (0, 0, -0.44), 0.43, 0.046, 0.030, skin, profile=calf, depth=0.90, cap_scale=0.0)
    leg_r = limb("leg_r", hips, (0.090, 0.0, 0.0), 0.46, 0.086, 0.046, skin, profile=thigh, depth=0.88, cap_scale=0.0)
    shin_r = limb("shin_r", leg_r, (0, 0, -0.44), 0.43, 0.046, 0.030, skin, profile=calf, depth=0.90, cap_scale=0.0)
    hips_yoke = solid("hips_yoke", hips, (0, 0, 0.0), (1, 1, 1), skin, "body", sculpt_hips)
    fuse(hips_yoke, 0.003)

    for side, shin, outer in (("l", shin_l, -1), ("r", shin_r, 1)):
        def shoe_mesh(bm, outer=outer):
            # Upper, then a wider sole that stays flat on the floor. Toe points to -Y.
            put_ellipsoid(bm, 0.046, 0.110, 0.028, (0.0, -0.015, 0.018), 32, 20)
            put_ellipsoid(bm, 0.042, 0.038, 0.036, (0.0, 0.065, 0.026), 20, 14)
            put_ellipsoid(bm, 0.052, 0.130, 0.012, (0.0, -0.01, 0.002), 28, 12)
            for vert in bm.verts:
                if vert.co.z < 0.008:
                    vert.co.z = 0.0
                toe = max(0.0, -vert.co.y - 0.07)
                vert.co.x *= max(0.7, 1.0 - toe * 0.7)

        shoe = solid(f"shoe_{side}", shin, (0, -0.02, -0.555), (1, 1, 1), shoes_mat, "body", shoe_mesh)
        densify(shoe, 1)

    torso = empty("torso", hips, (0, 0, 0.08), "bone")
    solid("body_shell", torso, (0, 0, 0), (1, 1, 1), skin, "body", sculpt_shell)
    solid("body_waist", torso, (0, 0, 0), (1, 1, 1), skin, "body", sculpt_waistband)
    chest = solid("chest", torso, (0, -0.01, 0.22), (1, 1, 1), skin, "body", sculpt_torso)
    fuse(chest, 0.006)
    neck = solid("neck", torso, (0, -0.01, 0.50), (1.55, 1.35, 0.78), skin, "body", sculpt_neck)
    fuse(neck, 0.004)

    collar_mat = material("Collar", "#8d3a2a", 0.55)
    cuff_mat = material("Cuff", "#8d3a2a", 0.5)
    button = material("Button", "#241c18", 0.35)

    def collar_mesh(bm, style):
        if style == "tee":
            put_cone(bm, 0.062, 0.070, 0.022, (0, -0.012, 0.38), 20)
            return
        put_cone(bm, 0.058, 0.068, 0.028, (0, -0.012, 0.39), 20)

    for style in ("tee", "collar", "wrap"):
        shirt = solid(
            f"clothes_{style}",
            torso,
            (0, 0, 0),
            (1, 1, 1),
            top,
            "clothes",
            lambda bm, style=style: sculpt_shirt(bm, style),
            hearth_clothes=style,
        )
        fuse(shirt, 0.0028)
        solid(
            f"clothes_{style}_collar",
            torso,
            (0, 0, 0),
            (1, 1, 1),
            collar_mat,
            "clothes",
            lambda bm, style=style: collar_mesh(bm, style),
            hearth_clothes=style,
        )
        if style != "tee":
            for i, height in enumerate((0.16, 0.06, -0.02)):
                solid(
                    f"clothes_{style}_button_{i}",
                    torso,
                    (0, -0.082, height),
                    (1, 1, 1),
                    button,
                    "clothes",
                    lambda bm: uv_sphere(bm, 0.01, 8, 6),
                    hearth_clothes=style,
                )

    def cloth_limb(name, parent, length, r_top, r_bot, mat, style, bow=0.0, cap_scale=0.05, sink=0.0):
        def build(bm, length=length, r_top=r_top, r_bot=r_bot, bow=bow, cap_scale=cap_scale):
            sculpt_limb(bm, length, r_top, r_bot, bow=bow, cap_scale=cap_scale, depth=0.9)

        mesh = new_mesh(name, build)
        # sink pulls the sleeve down into the shoulder so its top is hidden in the shirt.
        mesh.location = (0, 0, -length * 0.5 - sink)
        assign(mesh, mat)
        mark(mesh, "clothes", hearth_clothes=style)
        mesh.parent = parent
        link(mesh)
        densify(mesh, 1)
        return mesh

    def arm(side, x):
        # One mesh from shoulder to wrist. The wrist joint stays so the hand can hang there.
        upper = limb(
            f"arm_{side}",
            torso,
            (x, 0.0, 0.26),
            0.52,
            0.048,
            0.026,
            skin,
            bow=0.035,
            profile=((0.0, 0.024), (0.25, 0.032), (0.6, 0.044), (1.0, 0.060)),
            cap_scale=0.0,
        )
        fore = empty(f"fore_{side}", upper, (0, 0, -0.52), "bone")
        sign = 1 if side == "r" else -1
        hand = solid(
            f"hand_{side}",
            fore,
            (0.0, -0.03, 0.0),
            (1.75, 1.75, 1.75),
            skin,
            "body",
            lambda bm, sign=sign: build_hand(bm, sign),
        )
        hand.rotation_euler[2] = -0.45 * sign
        fuse(hand, 0.0008)
        densify(hand, 1)
        cloth_limb(f"clothes_tee_sleeve_{side}", upper, 0.20, 0.056, 0.044, top, "tee", bow=0.02, cap_scale=0.0, sink=0.0)
        cloth_limb(f"clothes_collar_sleeve_{side}", upper, 0.48, 0.054, 0.034, top, "collar", bow=0.03, cap_scale=0.0, sink=0.0)
        cloth_limb(f"clothes_wrap_sleeve_{side}", upper, 0.48, 0.054, 0.034, top, "wrap", bow=0.03, cap_scale=0.0, sink=0.0)
        return upper

    arm("l", -0.28)
    arm("r", 0.28)

    head = empty("head", torso, (0, 0, 0.58), "bone")
    solid("skull", head, (0, 0, 0.02), (1, 1, 1), skin, "body", sculpt_head)
    for side, x, sign in (("l", -0.108, -1.0), ("r", 0.108, 1.0)):
        solid(
            f"ear_{side}",
            head,
            (x * 0.96, 0.028, 0.0),
            (1, 1, 1),
            skin,
            "body",
            lambda bm, sign=sign: sculpt_ear(bm, sign),
        )

    def eye(side, x):
        # The ball sits behind the skin opening. The lids are the skull around that hole.
        pivot = empty(f"eye_{side}", head, (x, EYE_Y, EYE_Z), "bone")
        ball = solid(
            f"eye_white_{side}",
            pivot,
            (0, BALL_Y, 0),
            (EYE_RX, EYE_RY, EYE_RZ),
            white,
            "face",
            lambda bm: uv_sphere(bm, EYE_RADIUS, 40, 28),
        )
        ball.scale = (EYE_RX, EYE_RY, EYE_RZ)
        iris = solid(
            f"iris_{side}",
            pivot,
            (0, -0.007, 0),
            (1.0, 0.28, 1.0),
            eye_mat,
            "face",
            lambda bm: uv_sphere(bm, 0.010, 24, 16),
        )
        iris.scale = (1.0, 0.35, 1.0)
        solid(f"pupil_{side}", iris, (0, -0.010, 0), (1, 1, 1), pupil_mat, "face", lambda bm: uv_sphere(bm, 0.0042, 12, 8))
        solid(f"catch_{side}", iris, (0.003, -0.012, 0.0032), (1, 1, 1), catch, "face", lambda bm: uv_sphere(bm, 0.0015, 8, 6))
        solid(
            f"lash_{side}",
            pivot,
            (0, 0, 0),
            (1, 1, 1),
            brow_mat,
            "face",
            lambda bm, sign=1.0 if x > 0 else -1.0: sculpt_lash_line(bm, sign),
        )
        solid(
            f"lid_{side}",
            pivot,
            (0, 0, 0),
            (1, 1, 1),
            brow_mat,
            "face",
            lambda bm, sign=1.0 if x > 0 else -1.0: sculpt_lower_lid(bm, sign),
        )
        return pivot

    eye("l", -EYE_X)
    eye("r", EYE_X)
    for side, x, sign in (("l", -1.0, -1.0), ("r", 1.0, 1.0)):
        solid(
            f"brow_{side}",
            head,
            (0.0, 0.0, 0.0),
            (1, 1, 1),
            brow_mat,
            "face",
            lambda bm, sign=sign: sculpt_brow_on_skin(bm, sign),
        )
    solid("lip_upper", head, (0.0, 0.0, 0.0), (1, 1, 1), lip, "face", lambda bm: sculpt_lip_on_skin(bm, "upper"))
    solid("lip_lower", head, (0.0, 0.0, 0.0), (1, 1, 1), lip, "face", lambda bm: sculpt_lip_on_skin(bm, "lower"))
    solid("lip_slit", head, (0.0, 0.0, 0.0), (1, 1, 1), mouth_mat, "face", sculpt_mouth_slit)

    # Empty groups keep the Look panel names. The face itself is the skull.
    for shape in ("round", "soft", "angular"):
        empty(f"face_{shape}", head, (0, 0, 0), "face", hearth_face=shape)

    def hair_mesh(name, builder, mat):
        obj = new_mesh(name, builder)
        assign(obj, mat)
        mark(obj, "hair", hearth_hair=name)
        obj.parent = head
        return link(obj)

    hair_mesh("hair_crop", lambda bm: groom(bm, "crop"), hair_mat)
    hair_mesh("hair_bob", lambda bm: groom(bm, "bob"), hair_bob_mat)
    hair_mesh("hair_waves", lambda bm: groom(bm, "waves"), hair_mat)
    hair_mesh("hair_tie", lambda bm: groom(bm, "tie"), hair_mat)

    gem_mat = material("Plumbob", "#2fbf62", 0.22)
    gem_bsdf = gem_mat.node_tree.nodes["Principled BSDF"]
    gem_bsdf.inputs["Emission Color"].default_value = hex_color("#8dffb8")
    gem_bsdf.inputs["Emission Strength"].default_value = 0.55

    def plumbob_gem(bm):
        count = 6
        top = bm.verts.new((0.0, 0.0, 0.07))
        bot = bm.verts.new((0.0, 0.0, -0.042))
        ring = []
        for i in range(count):
            ang = (i / count) * math.tau
            ring.append(bm.verts.new((math.cos(ang) * 0.028, math.sin(ang) * 0.028, 0.006)))
        for i in range(count):
            nxt = ring[(i + 1) % count]
            bm.faces.new((top, ring[i], nxt))
            bm.faces.new((bot, nxt, ring[i]))

    # Just above the crown, toward the face, so it reads over the controlled head.
    solid("plumbob", head, (0, -0.03, 0.255), (1, 1, 1), gem_mat, "marker", plumbob_gem)

    head.scale = (1.8, 1.8, 1.8)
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


def cushion(name, parent, loc, scale, mat):
    return part(name, parent, loc, scale, mat, lambda bm: uv_sphere(bm, 0.5, 18, 12))


def soft_block(name, parent, loc, size, mat, bevel=0.04):
    def build(bm, size=size, bevel=bevel):
        put_box(bm, size[0], size[1], size[2], (0, 0, 0))
        safe_bevel(bm, bevel)

    return part(name, parent, loc, (1, 1, 1), mat, build)


def turned_leg(name, parent, loc, height, mat):
    def build(bm, height=height):
        put_cone(bm, 0.035, 0.022, height * 0.7, (0, 0, 0), 10)
        put_cone(bm, 0.045, 0.045, 0.03, (0, 0, -height * 0.32), 10)
        put_cone(bm, 0.04, 0.028, 0.04, (0, 0, height * 0.32), 10)

    return part(name, parent, loc, (1, 1, 1), mat, build)


def build_bed(parent=None, name="bed"):
    wood = material("Wood", "#6b4634", 0.55)
    cloth = material("Linen", "#f3efe6", 0.8)
    duvet = material("Duvet", "#c46b62", 0.75)
    root = empty(name, parent, (0, 0, 0), "prop")
    for x in (-0.5, 0.5):
        for y in (-0.75, 0.8):
            part(f"bed_post_{x}_{y}", root, (x, y, 0.28), (1, 1, 1), wood, lambda bm: put_cone(bm, 0.045, 0.035, 0.56, (0, 0, 0), 10))
    part("bed_rail", root, (0, 0.02, 0.22), (1.05, 1.7, 0.06), wood)
    soft_block("bed_mattress", root, (0, 0.02, 0.36), (1.02, 1.68, 0.16), cloth, 0.04)
    soft_block("bed_duvet", root, (0, -0.16, 0.48), (1.04, 1.2, 0.1), duvet, 0.035)
    cushion("bed_pillow_l", root, (-0.22, 0.58, 0.5), (0.4, 0.28, 0.14), cloth)
    cushion("bed_pillow_r", root, (0.22, 0.58, 0.5), (0.4, 0.28, 0.14), cloth)

    def headboard(bm):
        put_box(bm, 1.12, 0.06, 0.62, (0, 0, 0))
        safe_bevel(bm, 0.03)
        for v in bm.verts:
            if v.co.z > 0.05:
                v.co.z += 0.16 * max(0.0, 1.0 - abs(v.co.x) / 0.5)

    part("bed_head", root, (0, 0.86, 0.58), (1, 1, 1), wood, headboard)
    return root


def build_fridge(parent=None, name="fridge"):
    body = material("Appliance", "#f4f1ea", 0.35, 0.05)
    metal = material("Metal", "#8d9298", 0.28, 0.6)
    root = empty(name, parent, (0, 0, 0), "prop")

    def cabinet(bm, h):
        put_box(bm, 0.72, 0.64, h, (0, 0, 0))
        safe_bevel(bm, 0.04)
        put_box(bm, 0.6, 0.02, h * 0.72, (0, -0.33, 0))

    part("fridge_lower", root, (0, 0.02, 0.55), (1, 1, 1), body, lambda bm: cabinet(bm, 1.05))
    part("fridge_upper", root, (0, 0.02, 1.35), (1, 1, 1), body, lambda bm: cabinet(bm, 0.5))
    part("fridge_seam", root, (0, -0.3, 1.05), (0.66, 0.02, 0.02), metal)
    part("fridge_handle", root, (0.24, -0.36, 0.7), (1, 1, 1), metal, lambda bm: put_cone(bm, 0.015, 0.015, 0.42, (0, 0, 0), 8))
    return root


def build_desk(parent=None, name="desk"):
    wood = material("DeskWood", "#8a5a3a", 0.5)
    dark = material("DeskDark", "#3a2c24", 0.45)
    paper = material("Paper", "#f7f1e4", 0.7)
    root = empty(name, parent, (0, 0, 0), "prop")

    def top(bm):
        put_box(bm, 1.15, 0.62, 0.05, (0, 0, 0))
        safe_bevel(bm, 0.012)

    part("desk_top", root, (0, 0.05, 0.74), (1, 1, 1), wood, top)
    for i, x in enumerate((-0.48, 0.48)):
        for j, y in enumerate((0.22, -0.16)):
            turned_leg(f"desk_leg_{i}{j}", root, (x, y, 0.36), 0.7, wood)
    part("desk_book", root, (0.28, 0.05, 0.8), (0.22, 0.16, 0.03), paper)
    part("desk_book_2", root, (0.3, 0.05, 0.84), (0.18, 0.14, 0.025), dark)
    cushion("chair_seat", root, (0, -0.55, 0.46), (0.42, 0.4, 0.08), dark)
    part("chair_back", root, (0, -0.72, 0.72), (1, 1, 1), dark, lambda bm: (put_box(bm, 0.4, 0.06, 0.36, (0, 0, 0)), safe_bevel(bm, 0.02)))
    for x in (-0.16, 0.16):
        part(f"chair_leg_{x}", root, (x, -0.55, 0.22), (1, 1, 1), dark, lambda bm: put_cone(bm, 0.02, 0.015, 0.42, (0, 0, 0), 8))
    return root


def build_sofa(parent=None, name="sofa"):
    fabric = material("Sofa", "#a85b4a", 0.78)
    wood = material("SofaWood", "#5c3a2c", 0.55)
    root = empty(name, parent, (0, 0, 0), "prop")
    part("sofa_plinth", root, (0, 0.02, 0.12), (1.55, 0.62, 0.08), wood)

    def rolled(bm, length):
        put_cone(bm, 0.1, 0.1, length, (0, 0, 0), 14)
        for v in bm.verts:
            v.co.x, v.co.z = v.co.z, v.co.x

    part("sofa_back", root, (0, 0.22, 0.48), (1, 1, 1), fabric, lambda bm: rolled(bm, 1.55))
    part("sofa_arm_l", root, (-0.78, -0.02, 0.4), (1, 1, 1), fabric, lambda bm: put_cone(bm, 0.11, 0.11, 0.62, (0, 0, 0), 12))
    part("sofa_arm_r", root, (0.78, -0.02, 0.4), (1, 1, 1), fabric, lambda bm: put_cone(bm, 0.11, 0.11, 0.62, (0, 0, 0), 12))
    soft_block("sofa_cushion_l", root, (-0.38, -0.04, 0.32), (0.68, 0.52, 0.14), fabric, 0.03)
    soft_block("sofa_cushion_r", root, (0.38, -0.04, 0.32), (0.68, 0.52, 0.14), fabric, 0.03)
    cushion("sofa_throw", root, (0.15, -0.1, 0.46), (0.42, 0.26, 0.12), fabric)
    return root


def build_cupboard(parent=None, name="cupboard"):
    wood = material("CupWood", "#7a5238", 0.52)
    metal = material("CupMetal", "#c5c8cc", 0.3, 0.4)
    root = empty(name, parent, (0, 0, 0), "prop")

    def body(bm):
        put_box(bm, 0.72, 0.48, 1.45, (0, 0, 0))
        safe_bevel(bm, 0.02)

    part("cup_body", root, (0, 0.02, 0.78), (1, 1, 1), wood, body)
    part("cup_door_l", root, (-0.16, -0.24, 0.78), (0.3, 0.03, 1.2), wood)
    part("cup_door_r", root, (0.16, -0.24, 0.78), (0.3, 0.03, 1.2), wood)
    part("cup_top", root, (0, 0, 1.54), (0.8, 0.56, 0.04), metal)
    part("cup_knob_l", root, (-0.08, -0.28, 0.85), (1, 1, 1), metal, lambda bm: uv_sphere(bm, 0.02, 8, 6))
    part("cup_knob_r", root, (0.08, -0.28, 0.85), (1, 1, 1), metal, lambda bm: uv_sphere(bm, 0.02, 8, 6))
    return root


def build_counter(parent=None, name="counter"):
    wood = material("CounterWood", "#5c3a32", 0.48)
    stone = material("Stone", "#d9d3c8", 0.4)
    cup = material("Cup", "#f4efe6", 0.35)
    root = empty(name, parent, (0, 0, 0), "prop")

    def base(bm):
        put_box(bm, 2.15, 0.58, 0.92, (0, 0, 0))
        safe_bevel(bm, 0.02)
        put_box(bm, 0.01, 0.02, 0.7, (-0.7, -0.3, 0))
        put_box(bm, 0.01, 0.02, 0.7, (0.0, -0.3, 0))
        put_box(bm, 0.01, 0.02, 0.7, (0.7, -0.3, 0))

    part("counter_base", root, (0, 0.04, 0.5), (1, 1, 1), wood, base)

    def slab(bm):
        put_box(bm, 2.3, 0.7, 0.06, (0, 0, 0))
        safe_bevel(bm, 0.012)

    part("counter_top", root, (0, 0.0, 1.0), (1, 1, 1), stone, slab)
    part("counter_cup", root, (-0.4, -0.12, 1.12), (0.07, 0.07, 0.09), cup, lambda bm: put_cone(bm, 0.7, 0.85, 1.0, (0, 0, 0), 12))
    part("counter_plant", root, (0.7, 0.05, 1.22), (0.14, 0.14, 0.16), material("Leaf", "#3f6b45", 0.6), lambda bm: uv_sphere(bm, 1, 10, 8))
    return root


def build_bench(parent=None, name="bench"):
    wood = material("BenchWood", "#8d6848", 0.55)
    metal = material("BenchMetal", "#3e4650", 0.4, 0.35)
    root = empty(name, parent, (0, 0, 0), "prop")

    def slats(bm):
        for i, y in enumerate((-0.12, 0.0, 0.12)):
            put_box(bm, 1.2, 0.08, 0.035, (0, y, 0))
        safe_bevel(bm, 0.008)

    part("bench_seat", root, (0, 0, 0.46), (1, 1, 1), wood, slats)
    part("bench_back", root, (0, 0.16, 0.7), (1.2, 0.04, 0.28), wood)
    for i, x in enumerate((-0.48, 0.48)):
        part(f"bench_leg_{i}", root, (x, 0, 0.22), (1, 1, 1), metal, lambda bm: put_cone(bm, 0.03, 0.02, 0.44, (0, 0, 0), 8))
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
        "plaster": "#f4e4d0",
        "roof": "#c4472f",
        "door": "#2f5c49",
        "roofShape": "gable",
        "skin": "plaster",
        "rise": 1.35,
        "trim": "#f4efe6",
        "floor": "#b8885c",
        "doorX": 10,
        "floorTop": 0.34,
        # One course above the lawn. Siding starts on this face; the wall top stays put.
        "foundation": 0.15,
    },
    {
        "id": "birch-house",
        "kind": "house",
        "minX": -18,
        "minZ": 3,
        "maxX": -7,
        "maxZ": 12,
        "plaster": "#b7cbb8",
        "roof": "#2a3140",
        "door": "#8a4630",
        "roofShape": "hip",
        "skin": "siding",
        "rise": 1.25,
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
        "plaster": "#f7f3ea",
        "roof": "#6e432c",
        "door": "#2c486c",
        "roofShape": "gambrel",
        "skin": "board",
        "rise": 1.7,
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
        "plaster": "#f0d056",
        "roof": "#8e2e2a",
        "door": "#6b3a28",
        "roofShape": "saltbox",
        "skin": "plaster",
        "rise": 1.5,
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
        "plaster": "#d7ead8",
        "roof": "#24543a",
        "door": "#2c3e34",
        "roofShape": "hip",
        "skin": "siding",
        "rise": 0.78,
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
        "plaster": "#e7a18f",
        "roof": "#3e3834",
        "door": "#3d342c",
        "roofShape": "aframe",
        "skin": "board",
        "rise": 2.45,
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
        "plaster": "#f8d7ae",
        "roof": "#d86a2c",
        "door": "#5a3828",
        "roofShape": "jerkin",
        "skin": "plaster",
        "rise": 1.4,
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
    # Lawn strip just behind the north walk slab (its back edge is z -1.0, see
    # NORTH_LIP and WALK_REACH), a couple of metres clear of the LAMPS posts.
    (8.6, -0.1, 1.05),
    (14.2, -0.4, 0.9),
    (-16.4, 0.05, 1.1),
    (-10.6, -0.3, 0.95),
    (-32.2, 0.0, 1.05),
    (22.4, -0.2, 1.0),
    (30.6, -0.4, 1.15),
    (-40.0, -0.05, 1.2),
    (44.0, 0.1, 1.1),
    (56.0, -0.25, 1.05),
    (72.0, 0.05, 0.95),
    (88.0, -0.45, 1.1),
    (106.4, -0.15, 1.0),
    (84.2, 9.35, 0.85),
    (89.2, 9.45, 0.95),
]

# On the verge, clear of the paving. The poles used to stand in the roadway.
LAMPS = [(x, LAMP_Z) for x in (-26, -8, 6, 20, 34, 48, 62, 76, 90, 104, 118)]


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


# Clear grass between the outside face of the siding and a fence.
# The porch eave is not that face. The pickets are 5 cm thick.
# Applied to Ash House. Other houses keep the original line.
FENCE_CLEARANCE = 0.7
FENCE_HALF = 0.025


def fence_offset(spec: dict) -> float:
    if spec["id"] != "ash-house":
        return 0.7
    return THICK * 0.5 + FENCE_CLEARANCE + FENCE_HALF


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
    # Birch and Cedar get an open lawn instead of Ash's picket fence.
    if spec["id"] not in SIMPLE_YARDS:
        hedge_z = spec["minZ"] - fence_offset(spec) if side == "s" else spec["maxZ"] + fence_offset(spec)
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



def _cube(bm, x, z, sx, sz, h, base):
    put_box(bm, max(sx, 0.02), max(sz, 0.02), max(h, 0.02), (x, -z, base + h * 0.5))


def _lap_board(bm, wall: dict, along: bool, a: float, b: float, y0: float, y1: float, ox: float, oz: float, thick: float, tone: float) -> None:
    """One clapboard: flat on the room side, lip proud at the bottom, tucked under the course above."""
    lip = 0.02
    tuck = 0.012
    outer = thick * 0.5

    def at(local: float, y: float, signed: float):
        x, z = (wall["x"] + local, wall["z"]) if along else (wall["x"], wall["z"] + local)
        return bm.verts.new((x + ox * signed, -(z + oz * signed), y))

    inner = -outer
    verts = [
        at(a, y0, inner),
        at(b, y0, inner),
        at(b, y1, inner),
        at(a, y1, inner),
        at(a, y0, outer + lip),
        at(b, y0, outer + lip),
        at(b, y1, outer - tuck),
        at(a, y1, outer - tuck),
    ]
    faces = (
        (0, 3, 2, 1),
        (4, 5, 6, 7),
        (0, 4, 7, 3),
        (1, 2, 6, 5),
        (0, 1, 5, 4),
        (3, 7, 6, 2),
    )
    color = bm.loops.layers.color.get("Color") or bm.loops.layers.color.new("Color")
    shadow = 0.62
    for quad in faces:
        face = bm.faces.new(tuple(verts[i] for i in quad))
        for loop in face.loops:
            shade = tone * (shadow if loop.vert in (verts[4], verts[5]) else 1.0)
            loop[color] = (0.91 * shade, 0.8 * shade, 0.66 * shade, 1.0)


def _fill_laps(bm, wall: dict, along: bool, length: float, centers: list[float], sill: float, win_h: float, win_w: float, ox: float, oz: float, thick: float, base: float = 0.0) -> None:
    course = 0.15
    overlap = 0.038
    joint = 1.5
    row = 0
    y = base
    while y < wall["h"] - 0.02:
        y0 = y
        y1 = min(wall["h"], y + course + overlap)
        spans = [(-length * 0.5, length * 0.5)]
        if y1 > sill and y0 < sill + win_h:
            for center in centers:
                nxt = []
                cut_a, cut_b = center - win_w * 0.5, center + win_w * 0.5
                for a, b in spans:
                    if b <= cut_a or a >= cut_b:
                        nxt.append((a, b))
                    else:
                        if a < cut_a - 0.02:
                            nxt.append((a, cut_a))
                        if b > cut_b + 0.02:
                            nxt.append((cut_b, b))
                spans = nxt
        origin = -length * 0.5 + (joint * 0.5 if row % 2 else 0.0)
        for a, b in spans:
            cursor = a
            while cursor < b - 0.05:
                step = math.floor((cursor - origin) / joint + 1e-6) + 1
                end = min(b, origin + step * joint - 0.01)
                if end - cursor > 0.08:
                    tone = 0.9 + 0.12 * (((row * 5 + int((cursor + 8) * 3)) % 5) / 4)
                    _lap_board(bm, wall, along, cursor, end, y0, y1, ox, oz, thick, tone)
                cursor = end + 0.01
        row += 1
        y += course


def wood_gable(spec: dict, parent, mat) -> None:
    """Vertical boards across each gable end, in front of the roof triangle."""
    if spec.get("roofShape", "gable") != "gable" or spec["id"] != "ash-house":
        return
    overhang = 0.48
    base = 2.64
    rise = float(spec.get("rise", 1.3))
    hx0, hx1 = spec["minX"] - overhang, spec["maxX"] + overhang
    z0, z1 = spec["minZ"] - overhang, spec["maxZ"] + overhang
    mid = (z0 + z1) * 0.5
    half = (z1 - z0) * 0.5
    board_w = 0.18
    gap = 0.012
    thick = 0.045
    proud = 0.05

    def height_at(z: float) -> float:
        return base + rise * (1.0 - abs(z - mid) / half)

    def end(bm, x_plane: float, outward: float):
        color = bm.loops.layers.color.get("Color") or bm.loops.layers.color.new("Color")
        z = z0
        index = 0
        while z < z1 - 0.04:
            a = z
            b = min(z1, z + board_w)
            # Split at the ridge so each board's top is a straight cut.
            slices = [(a, b)]
            if a < mid < b:
                slices = [(a, mid), (mid, b)]
            for s0, s1 in slices:
                if s1 - s0 < 0.04:
                    continue
                h0, h1 = height_at(s0), height_at(s1)
                x_in = x_plane - outward * 0.004
                x_out = x_plane + outward * (thick + proud)
                foot = base - 0.16
                verts = [
                    bm.verts.new((x_in, -s0, foot)),
                    bm.verts.new((x_in, -s1, foot)),
                    bm.verts.new((x_in, -s1, h1)),
                    bm.verts.new((x_in, -s0, h0)),
                    bm.verts.new((x_out, -s0, foot)),
                    bm.verts.new((x_out, -s1, foot)),
                    bm.verts.new((x_out, -s1, h1)),
                    bm.verts.new((x_out, -s0, h0)),
                ]
                tone = 0.86 + 0.16 * ((index * 3) % 5) / 4
                for quad in ((0, 3, 2, 1), (4, 5, 6, 7), (0, 4, 7, 3), (1, 2, 6, 5), (0, 1, 5, 4), (3, 7, 6, 2)):
                    face = bm.faces.new(tuple(verts[i] for i in quad))
                    for loop in face.loops:
                        shade = tone * (0.7 if loop.vert in (verts[4], verts[5]) else 1.0)
                        loop[color] = (0.72 * shade, 0.48 * shade, 0.3 * shade, 1.0)
                index += 1
            z = b + gap

    for label, plane, outward in (("w", hx0, -1.0), ("e", hx1, 1.0)):
        obj = new_mesh(f"{spec['id']}_gable_{label}", lambda bm, plane=plane, outward=outward: end(bm, plane, outward))
        for poly in obj.data.polygons:
            poly.use_smooth = False
        assign(obj, mat)
        mark(obj, "roof", hearth_structure=spec["id"], hearth_facing=label, hearth_exterior=1)
        obj.parent = parent
        link(obj)


def windowed_wall(wall: dict, mat, glass, trim, parent, index: int, inside=None, base: float = 0.0):
    name = f"{wall['structure']}_wall_{wall['facing']}_{index}"
    along = wall["sx"] >= wall["sz"]
    length = wall["sx"] if along else wall["sz"]
    win_w = 0.92
    side_margin = 0.36
    usable = max(0.4, length - side_margin * 2)
    count = max(1, min(4, int(usable // 1.45)))
    slot = usable / count
    centers = [-length * 0.5 + side_margin + slot * (i + 0.5) for i in range(count)]
    sill = 0.92
    win_h = 1.05
    top_h = max(wall["h"] - (sill + win_h), 0.1)
    outward = {"n": (0.0, 1.0), "s": (0.0, -1.0), "e": (1.0, 0.0), "w": (-1.0, 0.0)}[wall["facing"]]
    ox, oz = outward
    thick = wall["sz"] if along else wall["sx"]

    def world(local):
        if along:
            return wall["x"] + local, wall["z"]
        return wall["x"], wall["z"] + local

    def plaster(bm):
        if wall["structure"] == "ash-house" and wall["exterior"]:
            # Courses start on the foundation.
            _fill_laps(bm, wall, along, length, centers, sill, win_h, win_w, ox, oz, thick, base)
            return
        _cube(bm, wall["x"], wall["z"], wall["sx"], wall["sz"], max(sill - base, 0.02), base)
        _cube(bm, wall["x"], wall["z"], wall["sx"], wall["sz"], top_h, sill + win_h)
        cursor = -length * 0.5
        solids = []
        for center in centers:
            a, b = center - win_w * 0.5, center + win_w * 0.5
            if a - cursor > 0.03:
                solids.append((cursor, a))
            cursor = b
        if length * 0.5 - cursor > 0.03:
            solids.append((cursor, length * 0.5))
        for a, b in solids:
            mid = (a + b) * 0.5
            span = b - a
            x, z = world(mid)
            if along:
                _cube(bm, x, z, span, thick, win_h, sill)
            else:
                _cube(bm, x, z, thick, span, win_h, sill)
        if mat.get("hearth_u") is not None:
            tile_uv(bm, float(mat["hearth_u"]), float(mat["hearth_v"]))

    def trim_mesh(bm):
        """Line the cut so the sash sits in the wall: jamb, casing, and a sill."""
        jamb = 0.08
        casing = 0.09
        face = thick * 0.5
        reveal = thick + 0.012
        board = 0.045
        for center in centers:
            x, z = world(center)
            # Jambs fill the opening through the wall, up to the glass.
            for edge in (-1, 1):
                ex, ez = world(center + edge * (win_w * 0.5 - jamb * 0.5))
                if along:
                    _cube(bm, ex, ez, jamb, reveal, win_h, sill)
                else:
                    _cube(bm, ex, ez, reveal, jamb, win_h, sill)
            head_y = sill + win_h - jamb
            if along:
                _cube(bm, x, z, win_w, reveal, jamb, head_y)
                _cube(bm, x, z, win_w, reveal, jamb, sill)
            else:
                _cube(bm, x, z, reveal, win_w, jamb, head_y)
                _cube(bm, x, z, reveal, win_w, jamb, sill)
            # Casing on the siding, proud of the boards.
            fx, fz = x + ox * (face + board * 0.55), z + oz * (face + board * 0.55)
            if along:
                _cube(bm, fx, fz, win_w + casing * 2, board, casing, sill + win_h)
                _cube(bm, fx, fz, win_w + casing * 2, board, casing, sill - casing)
                for edge in (-1, 1):
                    ex, ez = world(center + edge * (win_w * 0.5 + casing * 0.5))
                    _cube(bm, ex + ox * (face + board * 0.55), ez + oz * (face + board * 0.55), casing, board, win_h, sill)
                _cube(bm, fx, fz, 0.045, board + 0.01, win_h - jamb * 2, sill + jamb)
                _cube(bm, fx, fz, win_w - jamb * 2, board + 0.01, 0.04, sill + win_h * 0.48)
            else:
                _cube(bm, fx, fz, board, win_w + casing * 2, casing, sill + win_h)
                _cube(bm, fx, fz, board, win_w + casing * 2, casing, sill - casing)
                for edge in (-1, 1):
                    ex, ez = world(center + edge * (win_w * 0.5 + casing * 0.5))
                    _cube(bm, ex + ox * (face + board * 0.55), ez + oz * (face + board * 0.55), board, casing, win_h, sill)
                _cube(bm, fx, fz, board + 0.01, 0.045, win_h - jamb * 2, sill + jamb)
                _cube(bm, fx, fz, board + 0.01, win_w - jamb * 2, 0.04, sill + win_h * 0.48)
            # Sill and apron, standing out from the siding.
            sx, sz = x + ox * (face + 0.07), z + oz * (face + 0.07)
            if along:
                _cube(bm, sx, sz, win_w + casing * 2 + 0.1, 0.16, 0.055, sill - 0.02)
                _cube(bm, x + ox * (face + board * 0.4), z + oz * (face + board * 0.4), win_w + casing * 2, board, 0.07, sill - casing - 0.05)
            else:
                _cube(bm, sx, sz, 0.16, win_w + casing * 2 + 0.1, 0.055, sill - 0.02)
                _cube(bm, x + ox * (face + board * 0.4), z + oz * (face + board * 0.4), board, win_w + casing * 2, 0.07, sill - casing - 0.05)
            # Matching casing on the room side, so the opening is not a raw cut.
            ix, iz = x - ox * (face + board * 0.55), z - oz * (face + board * 0.55)
            if along:
                _cube(bm, ix, iz, win_w + casing * 2, board, casing, sill + win_h)
                _cube(bm, ix, iz, win_w + casing * 2, board, casing, sill - casing)
                for edge in (-1, 1):
                    ex, ez = world(center + edge * (win_w * 0.5 + casing * 0.5))
                    _cube(bm, ex - ox * (face + board * 0.55), ez - oz * (face + board * 0.55), casing, board, win_h, sill)
                _cube(bm, x - ox * (face + 0.05), z - oz * (face + 0.05), win_w + casing * 2 + 0.06, 0.12, 0.045, sill - 0.015)
            else:
                _cube(bm, ix, iz, board, win_w + casing * 2, casing, sill + win_h)
                _cube(bm, ix, iz, board, win_w + casing * 2, casing, sill - casing)
                for edge in (-1, 1):
                    ex, ez = world(center + edge * (win_w * 0.5 + casing * 0.5))
                    _cube(bm, ex - ox * (face + board * 0.55), ez - oz * (face + board * 0.55), board, casing, win_h, sill)
                _cube(bm, x - ox * (face + 0.05), z - oz * (face + 0.05), 0.12, win_w + casing * 2 + 0.06, 0.045, sill - 0.015)

    def glass_mesh(bm):
        for center in centers:
            x, z = world(center)
            if along:
                _cube(bm, x, z, win_w * 0.84, 0.025, win_h * 0.84, sill + 0.07)
            else:
                _cube(bm, x, z, 0.025, win_w * 0.84, win_h * 0.84, sill + 0.07)

    def emit(suffix, builder, use):
        obj = new_mesh(f"{name}_{suffix}", builder)
        assign(obj, use)
        mark(
            obj,
            "wall",
            hearth_structure=wall["structure"],
            hearth_facing=wall["facing"],
            hearth_exterior=1 if wall["exterior"] else 0,
        )
        obj.parent = parent
        return link(obj)

    skin = mat
    if wall["structure"] == "ash-house" and wall["exterior"]:
        skin = material("AshLap", "#e7d2b8", 0.74)
    first = emit("solid", plaster, skin)
    if wall["structure"] == "ash-house" and wall["exterior"]:
        for poly in first.data.polygons:
            poly.use_smooth = False
    emit("trim", trim_mesh, trim)
    emit("glass", glass_mesh, glass)
    if inside is not None:
        inset = thick * 0.5 + 0.01
        skin = 0.045
        cap = 2.48
        sx0 = skin if not along else wall["sx"]
        sz0 = skin if along else wall["sz"]
        ix, iz = wall["x"] - ox * inset, wall["z"] - oz * inset

        def lining(bm):
            _cube(bm, ix, iz, sx0, sz0, max(sill - base, 0.02), base)
            above = max(0.06, cap - (sill + win_h))
            _cube(bm, ix, iz, sx0, sz0, above, sill + win_h)
            cursor = -length * 0.5
            piers = []
            for center in centers:
                a, b = center - win_w * 0.5, center + win_w * 0.5
                if a - cursor > 0.03:
                    piers.append((cursor, a))
                cursor = b
            if length * 0.5 - cursor > 0.03:
                piers.append((cursor, length * 0.5))
            for a, b in piers:
                mid = (a + b) * 0.5
                span = b - a
                x, z = world(mid)
                x -= ox * inset
                z -= oz * inset
                if along:
                    _cube(bm, x, z, span, skin, win_h, sill)
                else:
                    _cube(bm, x, z, skin, span, win_h, sill)

        emit("inside", lining, inside)
    return first


def interior_skin(wall: dict, inside, parent, index: int, base: float = 0.0):
    """Plaster on the room side of an exterior wall, so the siding stays outside."""
    along = wall["sx"] >= wall["sz"]
    thick = wall["sz"] if along else wall["sx"]
    outward = {"n": (0.0, 1.0), "s": (0.0, -1.0), "e": (1.0, 0.0), "w": (-1.0, 0.0)}[wall["facing"]]
    ox, oz = outward
    inset = thick * 0.5 + 0.01
    box_obj(
        f"{wall['structure']}_inside_{wall['facing']}_{index}",
        wall["x"] - ox * inset,
        wall["z"] - oz * inset,
        wall["sx"] if along else 0.045,
        0.045 if along else wall["sz"],
        max(2.48 - base, 0.02),
        base,
        inside,
        parent,
        "wall",
        hearth_structure=wall["structure"],
        hearth_facing=wall["facing"],
        hearth_exterior=1,
    )


def fence_posts(length: float, post: float = 0.08, step: float = 1.35) -> list[float]:
    """Post centers along a span, each post kept inside the span.

    The ends are the jambs of a gate opening. A leaf in that opening sits
    between those faces and does not reach the pickets.
    """
    if length <= post + 0.02:
        return [length * 0.5]
    centers = [post * 0.5]
    cursor = post * 0.5 + step
    limit = length - post * 0.5
    while cursor < limit - 0.25:
        centers.append(cursor)
        cursor += step
    if limit - centers[-1] > post * 0.9:
        centers.append(limit)
    if len(centers) >= 3 and centers[-1] - centers[-2] < post + 0.05:
        centers.pop(-2)
    return centers


def picket_span(wall: dict, parent, mat, index: int):
    """Picket run. Posts and pickets start at the ground. Rails end in the posts."""
    along = wall["sx"] >= wall["sz"]
    length = wall["sx"] if along else wall["sz"]
    post_w, post_d, post_h = 0.08, 0.08, 0.9
    picket_w, picket_d, picket_h = 0.034, 0.05, 0.78

    def build(bm):
        def put(size_along, size_across, size_up, center_along, center_up):
            if along:
                put_box(bm, size_along, size_across, size_up, (center_along, 0, center_up))
            else:
                put_box(bm, size_across, size_along, size_up, (0, center_along, center_up))

        centers = [c - length * 0.5 for c in fence_posts(length, post_w)]
        for center in centers:
            put(post_w, post_d, post_h, center, post_h * 0.5)
        if len(centers) >= 2:
            span = centers[-1] - centers[0]
            for height in (0.32, 0.62):
                put(span, 0.03, 0.04, (centers[0] + centers[-1]) * 0.5, height)
        for i in range(len(centers) - 1):
            lo = centers[i] + post_w * 0.5 + 0.015
            hi = centers[i + 1] - post_w * 0.5 - 0.015
            cursor = lo
            while cursor + picket_w <= hi + 1e-6:
                put(picket_w, picket_d, picket_h, cursor + picket_w * 0.5, picket_h * 0.5)
                cursor += 0.11

    obj = new_mesh(f"{wall['structure']}_fence_{wall['facing']}_{index}", build)
    obj.location = (wall["x"], -wall["z"], 0)
    assign(obj, mat)
    mark(obj, "hedge", hearth_structure=wall["structure"], hearth_facing=wall["facing"], hearth_exterior=1)
    obj.parent = parent
    return link(obj)


def lay_rug(name, x, z, sx, sz, base, field, border, parent, structure):
    mat = rug_cloth(f"RugCloth_{name}", field, border)

    def build(bm, sx=sx, sz=sz):
        put_box(bm, sx, sz, 0.02, (0, 0, 0))
        layer = bm.loops.layers.uv.new("UVMap")
        for face in bm.faces:
            for loop in face.loops:
                loop[layer].uv = ((loop.vert.co.x / sx) + 0.5, (loop.vert.co.y / sz) + 0.5)

    obj = new_mesh(name, build)
    obj.location = (x, -z, base + 0.012)
    assign(obj, mat)
    mark(obj, "dressing", hearth_structure=structure)
    obj.parent = parent
    return link(obj)


def add_baseboards(spec: dict, parent) -> None:
    """White boards with a taupe lip, proud of the plaster, on every room face."""
    board = material(f"Base_{spec['id']}", "#fbf8f2", 0.4)
    lip = material("BaseLip", "#b7a48e", 0.55)
    floor = spec["floorTop"]
    inward_of = {"n": (0.0, -1.0), "s": (0.0, 1.0), "e": (-1.0, 0.0), "w": (1.0, 0.0)}
    for index, wall in enumerate(house_walls(spec)):
        if wall["surface"] != "plaster":
            continue
        along = wall["sx"] >= wall["sz"]
        length = (wall["sx"] if along else wall["sz"]) - 0.04
        if length < 0.2:
            continue
        if wall["exterior"]:
            faces = [inward_of[wall["facing"]]]
            offset = 0.185
        elif along:
            faces = [(0.0, 1.0), (0.0, -1.0)]
            offset = 0.145
        else:
            faces = [(1.0, 0.0), (-1.0, 0.0)]
            offset = 0.145
        for face, (ix, iz) in enumerate(faces):
            cx = wall["x"] + ix * offset
            cz = wall["z"] + iz * offset
            depth = 0.055
            sx, sz = (length, depth) if along else (depth, length)
            name = f"{spec['id']}_base_{index}_{face}"
            box_obj(name, cx, cz, sx, sz, 0.12, floor, board, parent, "trim", hearth_structure=spec["id"])
            cap = depth + 0.024
            csx, csz = (length, cap) if along else (cap, length)
            lx, lz = cx + ix * 0.014, cz + iz * 0.014
            box_obj(name + "_cap", lx, lz, csx, csz, 0.026, floor + 0.12, board, parent, "trim", hearth_structure=spec["id"])
            box_obj(name + "_lip", lx, lz, csx, csz, 0.014, floor + 0.146, lip, parent, "trim", hearth_structure=spec["id"])


def window_spots(wall: dict) -> list[tuple[float, float, str]]:
    if not wall["window"]:
        return []
    along = wall["sx"] >= wall["sz"]
    length = wall["sx"] if along else wall["sz"]
    side_margin = 0.36
    usable = max(0.4, length - side_margin * 2)
    count = max(1, min(4, int(usable // 1.45)))
    slot = usable / count
    spots = []
    for i in range(count):
        center = -length * 0.5 + side_margin + slot * (i + 0.5)
        if along:
            spots.append((wall["x"] + center, wall["z"], "x"))
        else:
            spots.append((wall["x"], wall["z"] + center, "z"))
    return spots


def hang_curtains(name: str, x: float, z: float, axis: str, ix: float, iz: float, parent, cloth, rod_mat) -> None:
    """Open panels and a rod on the room side of one window."""
    ox, oz = x + ix * 0.24, z + iz * 0.24

    def cloth_mesh(bm):
        for side in (-0.38, 0.38):
            for bump in (0.0, 0.016, -0.012):
                if axis == "x":
                    put_box(bm, 0.3, 0.02, 1.24, (side, -iz * bump, 1.44))
                else:
                    put_box(bm, 0.02, 0.3, 1.24, (ix * bump, side, 1.44))

    def rod_mesh(bm):
        if axis == "x":
            put_box(bm, 1.24, 0.04, 0.045, (0, 0, 2.1))
            for side in (-0.52, 0.52):
                put_box(bm, 0.045, 0.05, 0.08, (side, 0, 2.02))
        else:
            put_box(bm, 0.04, 1.24, 0.045, (0, 0, 2.1))
            for side in (-0.52, 0.52):
                put_box(bm, 0.05, 0.045, 0.08, (0, side, 2.02))

    part(name, parent, (ox, -oz, 0), (1, 1, 1), cloth, cloth_mesh)
    part(name + "_rod", parent, (ox, -oz, 0), (1, 1, 1), rod_mat, rod_mesh)


def front_steps(spec: dict, parent, stone, side: str) -> None:
    """Two treads. The lower riser starts on the ground. The upper tread ends on the finished floor.

    Matches frontFlights in src/sim/steps.ts, which the walker stands on.
    """
    floor_top = float(spec["floorTop"])
    foundation = 0.18
    lip = 0.09
    inset = 0.14
    width = 2.05
    run = 0.32
    nosing = 0.02
    lap = 0.55
    door = spec["doorX"]
    if side == "s":
        outer = spec["minZ"] - lip
        edge = spec["minZ"] + inset + lap
        low_z = outer - run / 2
        high_z = (edge + (outer - nosing)) / 2
        high_d = edge - (outer - nosing)
    else:
        outer = spec["maxZ"] + lip
        edge = spec["maxZ"] - inset - lap
        low_z = outer + run / 2
        high_z = (edge + (outer + nosing)) / 2
        high_d = (outer + nosing) - edge
    box_obj(f"{spec['id']}_step_ground", door, low_z, width, run, foundation, 0, stone, parent, "trim", hearth_structure=spec["id"])
    box_obj(
        f"{spec['id']}_step_floor",
        door,
        high_z,
        width,
        high_d,
        floor_top - foundation,
        foundation,
        stone,
        parent,
        "trim",
        hearth_structure=spec["id"],
    )


def lay_seated_path(spec: dict, parent, stone) -> None:
    """Yard path from the sidewalk onto the foundation, with no lawn between them."""
    front = spec["minZ"] - (THICK * 0.5 + SKIRT)
    z0 = SIDEWALK_NORTH - 0.12
    z1 = front
    box_obj(
        f"{spec['id']}_step",
        spec["doorX"],
        (z0 + z1) * 0.5,
        1.5,
        z1 - z0,
        0.04,
        0,
        stone,
        parent,
        "trim",
        hearth_structure=spec["id"],
    )


def place_planter_pot(name: str, x: float, z: float, parent, structure: str):
    """A copy of src/building/assets/planter-pot.glb, base on the ground."""
    path = os.path.join(ROOT, "src", "building", "assets", "planter-pot.glb")
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=path)
    brought = [obj for obj in bpy.data.objects if obj not in before]
    roots = [obj for obj in brought if obj.parent is None or obj.parent not in brought]
    root = roots[0]
    root.name = name
    root.location = (x, -z, 0)
    root.parent = parent
    for obj in brought:
        mark(obj, "trim", hearth_structure=structure)
    return root


def house_trim(spec: dict, parent, trim, roof_mat, shell=None):
    shell = parent if shell is None else shell
    cx = (spec["minX"] + spec["maxX"]) * 0.5
    cz = (spec["minZ"] + spec["maxZ"]) * 0.5
    extend = (THICK * 0.5 + SKIRT) if spec["id"] in SEATED else 0.09
    pad_x = spec["maxX"] - spec["minX"] + extend * 2
    pad_z = spec["maxZ"] - spec["minZ"] + extend * 2
    sx = spec["maxX"] - spec["minX"] + 0.18
    sz = spec["maxZ"] - spec["minZ"] + 0.18
    stone = material(f"Stone_{spec['id']}", "#8d7b6c", 0.84)
    # A raised house sits on a pad that starts at the ground and sticks past the outer wall face (0.11).
    # The lip is kept narrow: on Ash the strip between the wall and the front fence (z 2.3)
    # holds the yard bench, the grill, the planter and the flower beds.
    found = float(spec.get("foundation") or 0.0)
    lip = 0.11 + 0.04 if found > 0 else 0.09
    if found > 0:
        pad_sx = spec["maxX"] - spec["minX"] + lip * 2
        pad_sz = spec["maxZ"] - spec["minZ"] + lip * 2
        found_h = found
    elif spec["id"] in SEATED:
        # The pad runs past the outer wall face, so the lifted shell sits on its top.
        pad_sx, pad_sz, found_h = pad_x, pad_z, FOUNDATION_H
    else:
        pad_sx, pad_sz, found_h = sx, sz, 0.18
    box_obj(f"{spec['id']}_foundation", cx, cz, pad_sx, pad_sz, found_h, 0, stone, parent, "trim", hearth_structure=spec["id"])
    side = spec.get("doorSide", "s")
    if spec["id"] == "ash-house":
        # Fascia sits on the roof edge, outside the siding, top flush with the eave.
        overhang = 0.48
        rise = float(spec["rise"])
        run = ((spec["maxZ"] - spec["minZ"]) + 2 * overhang) * 0.5
        eave = 2.7 - rise * ((overhang - THICK * 0.5) / run)
        board = 0.14
        hx0, hx1 = spec["minX"] - overhang, spec["maxX"] + overhang
        z0, z1 = spec["minZ"] - overhang, spec["maxZ"] + overhang
        skinned_box(f"{spec['id']}_eave_s", (hx0 + hx1) * 0.5, z0 + board * 0.5, hx1 - hx0, board, 0.12, eave - 0.12, roof_mat, parent, "roof", hearth_structure=spec["id"])
        skinned_box(f"{spec['id']}_eave_n", (hx0 + hx1) * 0.5, z1 - board * 0.5, hx1 - hx0, board, 0.12, eave - 0.12, roof_mat, parent, "roof", hearth_structure=spec["id"])
        skinned_box(f"{spec['id']}_eave_w", hx0 + board * 0.5, (z0 + z1) * 0.5, board, z1 - z0, 0.12, eave - 0.12, roof_mat, parent, "roof", hearth_structure=spec["id"])
        skinned_box(f"{spec['id']}_eave_e", hx1 - board * 0.5, (z0 + z1) * 0.5, board, z1 - z0, 0.12, eave - 0.12, roof_mat, parent, "roof", hearth_structure=spec["id"])
    # Other houses: build_roof hangs the fascia from the slope just outside the coping.
    if found > 0:
        # The stone stops at the foundation face. The tread is as wide as the doorway.
        # On Ash it is the last course of the flat stone path, up to the door sill.
        foundation_face = spec["minZ"] - lip if side == "s" else spec["maxZ"] + lip
        step_z = foundation_face - 0.35 if side == "s" else foundation_face + 0.35
        box_obj(f"{spec['id']}_step", spec["doorX"], step_z, 2.1, 0.7, 0.12, 0, stone, parent, "trim", hearth_structure=spec["id"])
    elif spec["id"] in SEATED and side == "s":
        lay_seated_path(spec, parent, stone)
    else:
        # Two treads from the ground up to the finished floor (see frontFlights in src/sim/steps.ts).
        front_steps(spec, parent, stone, side)
    if spec["id"] not in SIMPLE_YARDS:
        bed_z = spec["minZ"] - 1.15 if side == "s" else spec["maxZ"] + 1.15
        for sign, dx in (("l", -2.2), ("r", 2.2)):
            place_planter_pot(f"{spec['id']}_planter_{sign}", spec["doorX"] + dx, bed_z, parent, spec["id"])
    rug_z = spec["minZ"] + 0.9 if side == "s" else spec["maxZ"] - 0.9
    lay_rug(
        f"{spec['id']}_rug",
        spec["doorX"],
        rug_z,
        2.6,
        1.45,
        spec["floorTop"],
        "#c4493a",
        "#f6edd4",
        parent,
        spec["id"],
    )
    inset = 0.2
    x0, x1 = spec["minX"] + inset, spec["maxX"] - inset
    z0, z1 = spec["minZ"] + inset, spec["maxZ"] - inset
    for i, (x, z, bsx, bsz, facing) in enumerate(
        (
            ((x0 + x1) * 0.5, z0, x1 - x0, 0.07, "s"),
            ((x0 + x1) * 0.5, z1, x1 - x0, 0.07, "n"),
            (x0, (z0 + z1) * 0.5, 0.07, z1 - z0, "w"),
            (x1, (z0 + z1) * 0.5, 0.07, z1 - z0, "e"),
        )
    ):
        box_obj(
            f"{spec['id']}_crown_{i}",
            x,
            z,
            bsx,
            bsz,
            0.07,
            2.5,
            trim,
            shell,
            "wall",
            hearth_structure=spec["id"],
            hearth_facing=facing,
            hearth_exterior=1,
        )
    for i, (x, z) in enumerate(
        ((spec["minX"], spec["minZ"]), (spec["minX"], spec["maxZ"]), (spec["maxX"], spec["minZ"]), (spec["maxX"], spec["maxZ"]))
    ):
        corner_base = float(spec.get("foundation") or 0.0)
        box_obj(
            f"{spec['id']}_corner_{i}",
            x,
            z,
            0.14,
            0.14,
            2.7 - corner_base,
            corner_base,
            trim,
            shell,
            "trim",
            hearth_structure=spec["id"],
        )
    add_baseboards(spec, parent)


# Street lip, then a gutter, a vertical curb, and a slab whose far edge sits on the lawn.
# North sidewalk grows in +z; south grows in -z. surfaceY in the view uses the same band.
STREET_X0, STREET_X1 = -42.0, 120.0
NORTH_LIP = -3.18
SOUTH_LIP = -9.50
GUTTER_W = 0.32
CURB_RISE = 0.2
WALK_REACH = 2.18  # from the lip to the lawn edge
# The south houses' facades stand at z -12.0, so the south walk stops at
# z -10.55 and leaves their steps, planters, fences and shrubs in the yard.
SOUTH_WALK_REACH = 1.05


def _reach(sign: int) -> float:
    return WALK_REACH if sign > 0 else SOUTH_WALK_REACH


def _walk_back(lip: float, sign: int) -> float:
    return lip + sign * _reach(sign)


def street_edges(parent):
    concrete = material("Curb", "#e4ddd2", 0.84)
    face_mat = material("CurbFace", "#b3aa9e", 0.9)

    def band(name: str, lip: float, sign: int):
        def build(bm, lip=lip, sign=sign):
            reach = _reach(sign)
            # t is distance from the asphalt lip toward the lawn. y is height.
            top = (
                (0.00, 0.016),
                (GUTTER_W * 0.7, 0.006),
                (GUTTER_W, 0.02),
                (GUTTER_W + 0.045, CURB_RISE),
                (GUTTER_W + 0.18, CURB_RISE + 0.01),
                (reach, CURB_RISE - 0.008),
            )
            step = 1.52
            xs = [STREET_X0]
            x = STREET_X0
            while x < STREET_X1 - 0.04:
                x = min(STREET_X1, x + step)
                xs.append(x)
            rings = []
            for index, x in enumerate(xs):
                groove = 0.009 if index not in (0, len(xs) - 1) else 0.0
                ring = []
                for t, y in top:
                    drop = groove if t > GUTTER_W + 0.18 else 0.0
                    ring.append(bm.verts.new((x, -(lip + sign * t), max(0.0, y - drop))))
                ring.append(bm.verts.new((x, -(lip + sign * reach), 0.0)))
                ring.append(bm.verts.new((x, -lip, 0.0)))
                rings.append(ring)
            n = len(top) + 2
            for a, b in zip(rings, rings[1:]):
                for i in range(n - 1):
                    bm.faces.new((a[i], a[i + 1], b[i + 1], b[i]))
                bm.faces.new((a[0], b[0], b[n - 1], a[n - 1]))
            bm.normal_update()
            if bm.faces:
                # Tops face up. Vertical faces, the curb and the lawn edge, take the darker material.
                center = mathutils.Vector((0.0, 0.0, 0.0))
                for face in bm.faces:
                    center += face.calc_center_median()
                center /= len(bm.faces)
                outward = 0
                for face in bm.faces:
                    if face.normal.dot(face.calc_center_median() - center) > 0:
                        outward += 1
                if outward < len(bm.faces) * 0.5:
                    bmesh.ops.reverse_faces(bm, faces=list(bm.faces))
                    bm.normal_update()
                for face in bm.faces:
                    face.material_index = 1 if abs(face.normal.z) < 0.45 else 0

        obj = new_mesh(f"curb_{name}", build)
        assign(obj, concrete)
        obj.data.materials.append(face_mat)
        mark(obj, "trim", hearth_structure="cinder-street")
        obj.parent = parent
        link(obj)

    band("north", NORTH_LIP, 1)
    band("south", SOUTH_LIP, -1)



def _ash_gable_walls(spec: dict, parent, mat, base: float, rise: float, overhang: float) -> None:
    """Close the triangle under the gable so the roof edge meets the end walls."""
    z0 = spec["minZ"] - overhang
    z1 = spec["maxZ"] + overhang
    mid = (z0 + z1) * 0.5
    run = mid - z0

    def height(z: float) -> float:
        return base + rise * (1 - abs(z - mid) / run)

    def fill(name: str, x: float) -> None:
        def build(bm, x=x):
            steps = 12
            z_start, z_end = spec["minZ"], spec["maxZ"]
            band = THICK * 0.5

            def v(px, pz, h):
                return bm.verts.new((px, -pz, h))

            row = []
            for i in range(steps + 1):
                z = z_start + (z_end - z_start) * i / steps
                # The roof already closes both ends. Keep the wall cap below
                # the tiles so the two surfaces never compete for depth.
                top = height(z) - 0.008
                row.append((v(x - band, z, 2.68), v(x + band, z, 2.68), v(x - band, z, top), v(x + band, z, top)))
            for i in range(steps):
                a0, b0, c0, d0 = row[i]
                a1, b1, c1, d1 = row[i + 1]
                bm.faces.new((a0, a1, b1, b0))
                bm.faces.new((c0, d0, d1, c1))
                bm.faces.new((a0, c0, c1, a1))
                bm.faces.new((b0, b1, d1, d0))
            a0, b0, c0, d0 = row[0]
            a1, b1, c1, d1 = row[-1]
            bm.faces.new((a0, b0, d0, c0))
            bm.faces.new((a1, c1, d1, b1))

        skinned = new_mesh(name, build)
        assign(skinned, mat)
        mark(skinned, "roof", hearth_structure=spec["id"], hearth_exterior=1)
        skinned.parent = parent
        link(skinned)

    fill(f"{spec['id']}_gable_w", spec["minX"])
    fill(f"{spec['id']}_gable_e", spec["maxX"])


def add_eave_drainage(spec: dict, parent, lift: float = 0.0):
    """Gutter under the door-side eave, and a downspout with an elbow on the ground.

    `lift` raises the eave line for a shell set on its pad; the downspout still reaches the ground.
    """
    metal = material("GutterMetal", "#4a5158", 0.28, 0.84)
    overhang = ROOF_OVERHANG
    side = spec.get("doorSide", "s")
    # The roof edge on the door side, from the same layout the roof is built from.
    # Ash's layout gives its lowered eave, the fascia top on house_trim's eave line.
    layout = roof_layout(spec)
    base = (layout["base_s"] if side == "s" else layout["base_n"]) + lift
    edge_z = (spec["minZ"] - overhang) if side == "s" else (spec["maxZ"] + overhang)
    outward = -1.0 if side == "s" else 1.0
    gutter_h = 0.18
    gutter_d = 0.2
    # Inner lip tucks 4 cm under the roof edge so the gutter meets the eave.
    gutter_z = edge_z + outward * (gutter_d * 0.5 - 0.04)
    gutter_base = base - gutter_h + 0.05
    x0, x1 = spec["minX"] - overhang, spec["maxX"] + overhang
    runs = [(x0, x1)]
    if spec["id"] == "ash-house":
        # The covered stoop's roof (porch.glb, 2.96 m wide, centered on the door)
        # runs under this eave, so the gutter stops at either side of it.
        porch = 1.5
        runs = [(x0, spec["doorX"] - porch), (spec["doorX"] + porch, x1)]
    for i, (rx0, rx1) in enumerate(runs):
        box_obj(
            f"{spec['id']}_gutter" if i == 0 else f"{spec['id']}_gutter_{i}",
            (rx0 + rx1) * 0.5,
            gutter_z,
            rx1 - rx0,
            gutter_d,
            gutter_h,
            gutter_base,
            metal,
            parent,
            "roof",
            hearth_structure=spec["id"],
            hearth_exterior=1,
        )
    # West end of the eave, outside the side wall (wall face is 0.11 m inside minX).
    # Ash's west front corner holds the trimmed corner shrub and the garage front,
    # so its downspout drops at the east end instead.
    pipe = 0.16
    if spec["id"] == "ash-house":
        spout_x = spec["maxX"] + overhang - 0.34
    else:
        spout_x = spec["minX"] - overhang + 0.34
    spout_z = gutter_z
    elbow_h = 0.12
    box_obj(
        f"{spec['id']}_downspout",
        spout_x,
        spout_z,
        pipe,
        pipe,
        gutter_base + 0.06 - elbow_h,
        elbow_h,
        metal,
        parent,
        "trim",
        hearth_structure=spec["id"],
        hearth_exterior=1,
    )
    elbow_len = 0.46
    box_obj(
        f"{spec['id']}_downspout_elbow",
        spout_x,
        spout_z + outward * ((pipe + elbow_len) * 0.5 - 0.02),
        pipe,
        elbow_len,
        elbow_h,
        0.0,
        metal,
        parent,
        "trim",
        hearth_structure=spec["id"],
        hearth_exterior=1,
    )


# The slope bears on the coping (houses) or the wall top (shops). The overhang
# continues past that line, and the fascia hangs from the slope just outside it.
ROOF_OVERHANG = 0.48


def roof_layout(spec: dict) -> dict:
    shape = spec.get("roofShape", "gable")
    rise = float(spec.get("rise", 1.3))
    house = spec.get("kind") == "house"
    # Ash's coping stays inside the siding and under the roof plane, so its slope
    # bears on the 2.7 wall top at the wall face. Other houses bear on the coping.
    ash = spec.get("id") == "ash-house"
    lip = THICK * 0.5 + (0.02 if house and not ash else 0.0)
    plate = 2.75 if house and not ash else 2.7
    hx0, hx1 = spec["minX"] - ROOF_OVERHANG, spec["maxX"] + ROOF_OVERHANG
    z0, z1 = spec["minZ"] - ROOF_OVERHANG, spec["maxZ"] + ROOF_OVERHANG
    depth, width = z1 - z0, hx1 - hx0
    contact = ROOF_OVERHANG - lip
    if shape == "gambrel":
        run = depth * 0.22
        base_s = plate - rise * 0.58 * (contact / run)
        base_n = base_s
        ridge_z = (z0 + z1) * 0.5
        ridge = base_s + rise
    elif shape == "saltbox":
        south_run, north_run = depth * 0.28, depth * 0.72
        base_s = plate - rise * (contact / south_run)
        ridge_z = z0 + south_run
        ridge = base_s + rise
        fraction = contact / north_run
        base_n = (plate - ridge * fraction) / (1.0 - fraction)
    else:
        half = depth * 0.5
        base_s = plate - rise * (contact / half)
        base_n = base_s
        ridge_z = (z0 + z1) * 0.5
        ridge = base_s + rise
    return {
        "id": spec["id"],
        "shape": shape,
        "rise": rise,
        "house": house,
        "lip": lip,
        "plate": plate,
        "hx0": hx0,
        "hx1": hx1,
        "z0": z0,
        "z1": z1,
        "depth": depth,
        "width": width,
        "mid_z": (z0 + z1) * 0.5,
        "base_s": base_s,
        "base_n": base_n,
        "ridge_z": ridge_z,
        "ridge": ridge,
        "inset": 0.9 if shape == "jerkin" else min(width, depth) * 0.28,
        "minX": spec["minX"],
        "maxX": spec["maxX"],
        "minZ": spec["minZ"],
        "maxZ": spec["maxZ"],
    }


def _gable_height(g: dict, z: float) -> float:
    if z <= g["ridge_z"]:
        span = g["ridge_z"] - g["z0"]
        t = 0.0 if span <= 1e-6 else (z - g["z0"]) / span
        return g["base_s"] + (g["ridge"] - g["base_s"]) * t
    span = g["z1"] - g["ridge_z"]
    t = 0.0 if span <= 1e-6 else (g["z1"] - z) / span
    return g["base_n"] + (g["ridge"] - g["base_n"]) * t


def _gambrel_height(g: dict, z: float) -> float:
    d = g["depth"]
    profile = (
        (g["z0"], g["base_s"]),
        (g["z0"] + d * 0.22, g["base_s"] + g["rise"] * 0.58),
        (g["mid_z"], g["ridge"]),
        (g["z1"] - d * 0.22, g["base_n"] + g["rise"] * 0.58),
        (g["z1"], g["base_n"]),
    )
    if z <= profile[0][0]:
        return profile[0][1]
    for (z0, h0), (z1, h1) in zip(profile, profile[1:]):
        if z <= z1:
            t = 0.0 if z1 == z0 else (z - z0) / (z1 - z0)
            return h0 + (h1 - h0) * t
    return profile[-1][1]


def _hip_height(g: dict, x: float, z: float) -> float:
    span = g["ridge"] - g["base_s"]
    half = g["depth"] * 0.5
    inset = max(g["inset"], 1e-4)
    south = g["base_s"] + span * max(0.0, (z - g["z0"]) / half)
    north = g["base_s"] + span * max(0.0, (g["z1"] - z) / half)
    west = g["base_s"] + span * max(0.0, (x - g["hx0"]) / inset)
    east = g["base_s"] + span * max(0.0, (g["hx1"] - x) / inset)
    return min(south, north, west, east)


def roof_height(g: dict, x: float, z: float) -> float:
    if g["shape"] == "gambrel":
        return _gambrel_height(g, z)
    if g["shape"] in ("hip", "jerkin"):
        return _hip_height(g, x, z)
    return _gable_height(g, z)


def chimney_bottom(spec: dict, x: float, z: float, sx: float, sz: float) -> float:
    """Bottom of a stack, 2 cm into the slope so it sits on the roof."""
    g = roof_layout(spec)
    samples = [
        roof_height(g, x + dx, z + dz)
        for dx in (-sx * 0.5, sx * 0.5)
        for dz in (-sz * 0.5, sz * 0.5)
    ]
    return min(samples) - 0.02


def _sorted_unique(values: list[float]) -> list[float]:
    out: list[float] = []
    for value in sorted(values):
        if not out or abs(value - out[-1]) > 1e-4:
            out.append(value)
    return out


def _link_roof(name: str, build, mat, parent, structure: str):
    obj = new_mesh(name, build)
    assign(obj, mat)
    mark(obj, "roof", hearth_structure=structure, hearth_exterior=1)
    obj.parent = parent
    return link(obj)


def _end_samples(g: dict, x: float, west: bool) -> list[float]:
    z0, z1 = g["minZ"] - g["lip"], g["maxZ"] + g["lip"]
    zs = [z0, z1]
    if g["shape"] == "gambrel":
        d = g["depth"]
        zs += [g["z0"] + d * 0.22, g["mid_z"], g["z1"] - d * 0.22]
    elif g["shape"] in ("hip", "jerkin"):
        half = g["depth"] * 0.5
        inset = max(g["inset"], 1e-4)
        t = (x - g["hx0"]) / inset if west else (g["hx1"] - x) / inset
        t = max(0.0, min(1.0, t))
        zs += [g["z0"] + half * t, g["z1"] - half * t]
    else:
        zs.append(g["ridge_z"])
    return [z for z in _sorted_unique(zs) if z0 - 1e-4 <= z <= z1 + 1e-4]


def _add_cap(bm, g: dict, x_outer: float, inward: float, west: bool) -> None:
    zs = _end_samples(g, x_outer, west)
    hs = [roof_height(g, x_outer, z) for z in zs]
    plate = g["plate"]
    if max(hs) <= plate + 0.02:
        return
    x_inner = x_outer + inward

    def v(x, z, h):
        return bm.verts.new((x, -z, h))

    outer_top = [v(x_outer, z, h) for z, h in zip(zs, hs)]
    inner_top = [v(x_inner, z, h) for z, h in zip(zs, hs)]
    outer_bot = [v(x_outer, z, plate) for z in zs]
    inner_bot = [v(x_inner, z, plate) for z in zs]
    for i in range(len(zs) - 1):
        if max(hs[i], hs[i + 1]) <= plate + 0.01:
            continue
        bm.faces.new((outer_top[i], outer_top[i + 1], inner_top[i + 1], inner_top[i]))
        bm.faces.new((outer_bot[i], inner_bot[i], inner_bot[i + 1], outer_bot[i + 1]))
        bm.faces.new((outer_bot[i], outer_bot[i + 1], outer_top[i + 1], outer_top[i]))
        bm.faces.new((inner_top[i], inner_top[i + 1], inner_bot[i + 1], inner_bot[i]))
    bm.faces.new((outer_bot[0], outer_top[0], inner_top[0], inner_bot[0]))
    bm.faces.new((outer_top[-1], outer_bot[-1], inner_bot[-1], inner_top[-1]))
    tile_uv(bm, float(g.get("uv_u", 2.2)), float(g.get("uv_v", 1.28)))


def _add_fascia(bm, g: dict, along: str, sign: float) -> None:
    """A board whose top edge lies on the slope, just outside the wall."""
    hang, thick, embed = 0.10, 0.09, 0.012
    if along == "z":
        lip_z = g["minZ"] - g["lip"] if sign < 0 else g["maxZ"] + g["lip"]
        z_in = lip_z + sign * 0.012
        z_out = z_in + sign * thick
        xs = [g["hx0"], g["hx1"]]
        if g["shape"] in ("hip", "jerkin"):
            span = g["ridge"] - g["base_s"]
            inset = max(g["inset"], 1e-4)
            hs = roof_height(g, (g["hx0"] + g["hx1"]) * 0.5, z_in)
            if span > 1e-4:
                t = max(0.0, min(1.0, (hs - g["base_s"]) / span))
                xs += [g["hx0"] + t * inset, g["hx1"] - t * inset]
        xs = [x for x in _sorted_unique(xs) if g["hx0"] - 1e-4 <= x <= g["hx1"] + 1e-4]
        edge_in = [(x, z_in, roof_height(g, x, z_in) - embed) for x in xs]
        edge_out = [(x, z_out, roof_height(g, x, z_out) - embed) for x in xs]
    else:
        lip_x = g["minX"] - g["lip"] if sign < 0 else g["maxX"] + g["lip"]
        x_in = lip_x + sign * 0.012
        x_out = x_in + sign * thick
        zs = _end_samples(g, x_in, sign < 0)
        edge_in = [(x_in, z, roof_height(g, x_in, z) - embed) for z in zs]
        edge_out = [(x_out, z, roof_height(g, x_out, z) - embed) for z in zs]
    if len(edge_in) < 2:
        return

    def v(p, drop):
        return bm.verts.new((p[0], -p[1], p[2] - drop))

    top_a = [v(p, 0.0) for p in edge_in]
    top_b = [v(p, 0.0) for p in edge_out]
    bot_a = [v(p, hang) for p in edge_in]
    bot_b = [v(p, hang) for p in edge_out]
    for i in range(len(edge_in) - 1):
        bm.faces.new((top_a[i], top_b[i], top_b[i + 1], top_a[i + 1]))
        bm.faces.new((bot_a[i], bot_a[i + 1], bot_b[i + 1], bot_b[i]))
        bm.faces.new((top_a[i], top_a[i + 1], bot_a[i + 1], bot_a[i]))
        bm.faces.new((top_b[i + 1], top_b[i], bot_b[i], bot_b[i + 1]))
    bm.faces.new((top_a[0], bot_a[0], bot_b[0], top_b[0]))
    bm.faces.new((top_a[-1], top_b[-1], bot_b[-1], bot_a[-1]))
    tile_uv(bm, 1.76, 0.64)


def _audit_eaves(g: dict) -> None:
    worst = 0.0
    span = g["maxX"] - g["minX"]
    for z in (g["minZ"] - g["lip"], g["maxZ"] + g["lip"]):
        for t in (0.2, 0.5, 0.8):
            err = abs(roof_height(g, g["minX"] + span * t, z) - g["plate"])
            worst = max(worst, err)
    if worst > 0.02:
        raise RuntimeError(f"{g['id']} roof misses the wall top by {worst:.3f} m")
    print(f"roof-contact {g['id']} {worst:.4f}")


def build_roof(spec: dict, parent, mat, gable_mat=None):
    g = roof_layout(spec)
    shape = g["shape"]
    hx0, hx1, z0, z1 = g["hx0"], g["hx1"], g["z0"], g["z1"]
    cap_mat = gable_mat if gable_mat is not None else mat
    g["uv_u"] = float(cap_mat.get("hearth_u", 2.2))
    g["uv_v"] = float(cap_mat.get("hearth_v", 1.28))

    def build(bm, g=g, shape=shape):
        def v(x, z, h):
            return bm.verts.new((x, -z, h))

        if shape in ("hip", "jerkin"):
            inset = g["inset"]
            mid = g["mid_z"]
            sw, nw, ne, se = v(hx0, z0, g["base_s"]), v(hx0, z1, g["base_s"]), v(hx1, z1, g["base_s"]), v(hx1, z0, g["base_s"])
            r0, r1 = v(hx0 + inset, mid, g["ridge"]), v(hx1 - inset, mid, g["ridge"])
            bm.faces.new((sw, se, r1, r0))
            bm.faces.new((nw, r0, r1, ne))
            bm.faces.new((sw, r0, nw))
            bm.faces.new((se, ne, r1))
        elif shape == "gambrel":
            d = g["depth"]
            profile = [
                (z0, g["base_s"]),
                (z0 + d * 0.22, g["base_s"] + g["rise"] * 0.58),
                (g["mid_z"], g["ridge"]),
                (z1 - d * 0.22, g["base_n"] + g["rise"] * 0.58),
                (z1, g["base_n"]),
            ]
            west = [v(hx0, z, h) for z, h in profile]
            east = [v(hx1, z, h) for z, h in profile]
            for i in range(4):
                bm.faces.new((west[i], west[i + 1], east[i + 1], east[i]))
            bm.faces.new(tuple(west))
            bm.faces.new(tuple(reversed(east)))
        else:
            sw, nw, ne, se = v(hx0, z0, g["base_s"]), v(hx0, z1, g["base_n"]), v(hx1, z1, g["base_n"]), v(hx1, z0, g["base_s"])
            rw, re = v(hx0, g["ridge_z"], g["ridge"]), v(hx1, g["ridge_z"], g["ridge"])
            bm.faces.new((sw, se, re, rw))
            bm.faces.new((nw, rw, re, ne))
            bm.faces.new((sw, rw, nw))
            bm.faces.new((se, ne, re))
        if bm.faces:
            bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
            for face in bm.faces:
                face.material_index = 1 if gable_mat is not None and abs(face.normal.x) > 0.85 else 0
            tile_uv(bm, float(mat.get("hearth_u", 1.76)), float(mat.get("hearth_v", 0.64)))

    obj = new_mesh(f"{spec['id']}_roof", build)
    assign(obj, mat)
    if gable_mat is not None:
        obj.data.materials.append(gable_mat)
    mark(obj, "roof", hearth_structure=spec["id"], hearth_exterior=1)
    obj.parent = parent
    link(obj)
    ash = spec.get("id") == "ash-house"
    if ash and gable_mat is not None:
        _ash_gable_walls(spec, parent, gable_mat, g["base_s"], g["rise"], ROOF_OVERHANG)
    if shape in ("gable", "saltbox", "aframe", "gambrel"):
        skinned_box(
            f"{spec['id']}_ridge",
            (hx0 + hx1) * 0.5,
            g["ridge_z"],
            (hx1 - hx0) * 0.92,
            0.18,
            0.1,
            g["ridge"] - 0.02,
            mat,
            parent,
            "roof",
            hearth_structure=spec["id"],
        )
    # Close the gable, hip, and gambrel ends so the slope meets the wall top.
    # Ash already has its gable walls and the fascia from house_trim.
    for tag, x_outer, inward, west in (
        ("w", g["minX"] - g["lip"], 0.08, True),
        ("e", g["maxX"] + g["lip"], -0.08, False),
    ):
        if ash:
            continue
        cap = _link_roof(f"{spec['id']}_gable_{tag}", lambda bm, x_outer=x_outer, inward=inward, west=west: _add_cap(bm, g, x_outer, inward, west), cap_mat, parent, spec["id"])
        if g["house"]:
            # Seat the cap in the coping so its top cannot show through the tiles.
            cap.location.z -= 0.008
    if g["house"] and not ash:
        for tag, along, sign in (("s", "z", -1.0), ("n", "z", 1.0), ("w", "x", -1.0), ("e", "x", 1.0)):
            _link_roof(
                f"{spec['id']}_fascia_{tag}",
                lambda bm, along=along, sign=sign: _add_fascia(bm, g, along, sign),
                mat,
                parent,
                spec["id"],
            )
    _audit_eaves(g)
    return obj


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
    width = int(round((MAXX - MINX) * 11))
    height = int(round((MAXZ - MINZ) * (576 / 68)))

    def noise(x: float, z: float) -> float:
        fine = abs(math.sin(x * 2.6) * math.cos(z * 2.2))
        speckle = abs(math.sin(x * 7.5 + z * 5.0))
        return fine * 0.35 + speckle * 0.2

    def tone(x: float, z: float) -> tuple[float, float, float]:
        if SOUTH_LIP <= z <= NORTH_LIP and STREET_X0 <= x <= STREET_X1:
            if abs(z + 6.2) < 0.12 and int(math.floor(x)) % 4 in (0, 1):
                return (0.86, 0.84, 0.78)
            grain = 0.03 * (noise(x * 3, z * 3) - 0.5)
            return (0.24 + grain, 0.26 + grain, 0.3 + grain)
        north_back = _walk_back(NORTH_LIP, 1)
        south_back = _walk_back(SOUTH_LIP, -1)
        for door_x, z_top in ((10, 3.1), (-12.5, 3.1), (-29, 4.1), (25.6, 6.1)):
            if abs(x - door_x) < 0.7 and north_back <= z <= z_top:
                return (0.72, 0.67, 0.62)
        for door_x, z_door in ((10, -12.15), (-12.5, -12.15), (-29, -12.15), (26, -12.15)):
            if abs(x - door_x) < 0.7 and z_door <= z <= south_back:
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



def build_street_tree(parent, x: float, z: float, scale: float, index: int):
    """A trunk in the verge, limbs, and a leafy crown. Not a cone standing on the asphalt."""
    kind = index % 3
    bark = material("StreetBark", "#5c4030", 0.9)
    greens = ("#3a6a38", "#2f6240", "#4a7a36")
    leaf = material(f"StreetFoliage_{kind}", greens[kind], 0.72)
    root = empty(f"tree_{index}", parent, (x, -z, 0), "tree")
    lean = 0.08 * scale if kind == 1 else (-0.06 * scale if kind == 2 else 0.0)

    def trunk(bm, scale=scale, lean=lean):
        put_capsule(bm, 0.14 * scale, (0.0, 0.0, -0.06), (lean, 0.0, 1.55 * scale), 8, 0.07 * scale)
        for ang in (0.6, 2.5, 4.4):
            ox = math.cos(ang) * 0.28 * scale
            oy = math.sin(ang) * 0.28 * scale
            put_capsule(bm, 0.07 * scale, (ox * 0.2, oy * 0.2, -0.04), (ox, oy, 0.22 * scale), 6, 0.03 * scale)
        limbs = (
            ((lean, 0.0, 1.15 * scale), (0.62 * scale, 0.16 * scale, 1.9 * scale)),
            ((lean, 0.0, 1.22 * scale), (-0.55 * scale, -0.2 * scale, 1.82 * scale)),
            ((lean, 0.0, 1.38 * scale), (0.14 * scale, 0.48 * scale, 2.12 * scale)),
            ((lean, 0.0, 1.32 * scale), (-0.12 * scale, -0.42 * scale, 2.02 * scale)),
        )
        for start, end in limbs:
            put_capsule(bm, 0.045 * scale, start, end, 6, 0.02 * scale)

    mesh = new_mesh(f"tree_{index}_trunk", trunk)
    assign(mesh, bark)
    mark(mesh, "tree")
    mesh.parent = root
    link(mesh)

    def canopy(bm, scale=scale, lean=lean, kind=kind):
        clumps = (
            (lean, 0.0, 2.05, 0.62, 0.48, 0.55),
            (0.48, 0.12, 1.82, 0.42, 0.34, 0.36),
            (-0.46, -0.14, 1.78, 0.4, 0.32, 0.34),
            (0.1, 0.4, 1.95, 0.36, 0.3, 0.32),
            (-0.08, -0.38, 1.88, 0.34, 0.28, 0.3),
            (lean * 0.5, 0.05, 2.35, 0.28, 0.24, 0.26),
        )
        spin = 0.35 * kind
        for ox, oy, oz, rx, ry, rz in clumps:
            put_ellipsoid(
                bm,
                rx * scale,
                ry * scale,
                rz * scale,
                ((ox + lean) * scale, oy * scale, oz * scale),
                10,
                8,
            )
        if spin:
            bmesh.ops.rotate(
                bm,
                verts=list(bm.verts),
                cent=mathutils.Vector((0.0, 0.0, 0.0)),
                matrix=mathutils.Matrix.Rotation(spin, 3, "Z"),
            )

    leaves = new_mesh(f"tree_{index}_crown", canopy)
    assign(leaves, leaf)
    mark(leaves, "tree")
    leaves.parent = root
    link(leaves)
    return root


def build_tree(parent, x: float, z: float, scale: float, index: int):
    if z < 2:
        return build_street_tree(parent, x, z, scale, index)
    kind = index % 4
    bark = material("Bark", "#5a3e2c", 0.88)
    greens = ("#3d6b32", "#2f6844", "#4e8238", "#356848")
    leaf = material(f"Foliage_{kind}", greens[kind], 0.62)
    root = empty(f"tree_{index}", parent, (x, -z, 0), "tree")

    def trunk(bm):
        put_cone(bm, 0.22 * scale, 0.07 * scale, 1.5 * scale, (0, 0, 0.75 * scale), 8)
        for ang in (0.5, 2.4, 4.2):
            ox = math.cos(ang) * 0.14 * scale
            oy = math.sin(ang) * 0.14 * scale
            put_cone(bm, 0.09 * scale, 0.02 * scale, 0.32 * scale, (ox, oy, 0.14 * scale), 6)

    mesh = new_mesh(f"tree_{index}_trunk", trunk)
    assign(mesh, bark)
    mark(mesh, "tree")
    mesh.parent = root
    link(mesh)

    def canopy(bm):
        if kind == 1:
            layers = ((1.2, 0.72, 0.55), (1.6, 0.52, 0.5), (1.98, 0.34, 0.46), (2.28, 0.16, 0.38))
            for h, r, depth in layers:
                put_cone(bm, r * scale, 0.015 * scale, depth * scale, (0, 0, h * scale), 10)
        elif kind == 2:
            clumps = ((0, 0, 1.75, 0.5, 0.62), (-0.42, 0.12, 1.45, 0.3, 0.48), (0.36, -0.1, 1.5, 0.28, 0.46), (0.08, 0.38, 1.42, 0.24, 0.4), (-0.12, -0.34, 1.36, 0.22, 0.38))
            for ox, oy, oz, r, h in clumps:
                put_cone(bm, r * scale, 0.03 * scale, h * scale, (ox * scale, oy * scale, oz * scale), 8)
        elif kind == 3:
            clumps = ((0, 0, 1.85, 0.36, 0.7), (-0.28, 0.08, 1.5, 0.24, 0.5), (0.24, -0.1, 1.55, 0.22, 0.48), (0.02, 0.22, 2.15, 0.16, 0.4))
            for ox, oy, oz, r, h in clumps:
                put_cone(bm, r * scale, 0.02 * scale, h * scale, (ox * scale, oy * scale, oz * scale), 8)
        else:
            clumps = ((0, 0, 1.7, 0.46, 0.72), (-0.34, 0.06, 1.42, 0.28, 0.5), (0.32, -0.08, 1.46, 0.26, 0.48), (0.06, 0.3, 1.5, 0.2, 0.4), (-0.1, -0.28, 1.38, 0.2, 0.4))
            for ox, oy, oz, r, h in clumps:
                put_cone(bm, r * scale, 0.025 * scale, h * scale, (ox * scale, oy * scale, oz * scale), 8)

    leaves = new_mesh(f"tree_{index}_crown", canopy)
    assign(leaves, leaf)
    mark(leaves, "tree")
    leaves.parent = root
    link(leaves)
    return root


def build_lamp(parent, x: float, z: float, index: int):
    """A lamp post: footing sunk in the verge, a tapered shaft, and a lantern head."""
    metal = material("LampMetal", "#3c434c", 0.38, 0.72)
    glow = material("LampGlow", "#ffd7a8", 0.28)
    bsdf = glow.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Emission Color"].default_value = hex_color("#ffb15a")
    bsdf.inputs["Emission Strength"].default_value = 2.6
    root = empty(f"lamp_{index}", parent, (x, -z, 0), "lamp")
    # Upright: the root carries no tilt.
    root.rotation_euler = (0.0, 0.0, 0.0)

    def post(bm):
        # Footing sits below the grass so the post reads as planted.
        put_cone(bm, 0.22, 0.22, 0.18, (0, 0, -0.04), 14)
        put_box(bm, 0.36, 0.36, 0.07, (0, 0, 0.08))
        put_cone(bm, 0.13, 0.048, 0.28, (0, 0, 0.26), 12)
        put_cone(bm, 0.042, 0.03, 2.22, (0, 0, 1.51), 12)
        put_cone(bm, 0.058, 0.058, 0.05, (0, 0, 2.65), 12)
        put_box(bm, 0.32, 0.32, 0.04, (0, 0, 2.74))
        for sx, sy in ((1, 1), (1, -1), (-1, 1), (-1, -1)):
            put_box(bm, 0.026, 0.026, 0.34, (sx * 0.125, sy * 0.125, 2.93))
        put_box(bm, 0.32, 0.32, 0.035, (0, 0, 3.12))
        put_cone(bm, 0.24, 0.02, 0.16, (0, 0, 3.22), 4)
        put_sphere(bm, 0.035, (0, 0, 3.33), 8, 6)

    pole = new_mesh(f"lamp_{index}_post", post)
    assign(pole, metal)
    mark(pole, "lamp")
    pole.parent = root
    link(pole)

    def glass(bm):
        put_box(bm, 0.2, 0.2, 0.26, (0, 0, 2.93))

    head = new_mesh(f"lamp_{index}_head", glass)
    assign(head, glow)
    mark(head, "lamp", hearth_glow="street")
    head.parent = root
    link(head)

    def core(bm):
        put_sphere(bm, 0.055, (0, 0, 2.93), 10, 8)

    bulb = new_mesh(f"lamp_{index}_bulb", core)
    assign(bulb, glow)
    mark(bulb, "lamp", hearth_glow="street")
    bulb.parent = root
    link(bulb)
    empty(f"lamp_{index}_socket", root, (0, 0, 2.93), "light_socket", hearth_structure="cinder-street")
    return root


# Open yards: grass to the foundation, one walk, one shrub. Not Ash's fence and beds.
SIMPLE_YARDS = frozenset({"birch-house", "cedar-house"})

YARD_LEAF = ("#3c6b38", "#4e7c40", "#2d6244", "#6a8f3e")
YARD_BLOOM = ("#d45368", "#e2b03a", "#f4f1e8", "#7c4ea8", "#e07a32")


def yard_shrub(name, parent, x, z, height, leaf_i, flower_i, structure):
    """A rounded shrub on a short woody stem set in the ground. Visual only, so it does not enter the navmesh."""
    leaf = material(f"YardLeaf_{leaf_i % len(YARD_LEAF)}", YARD_LEAF[leaf_i % len(YARD_LEAF)], 0.62)
    bark = material("YardStem", "#5c4030", 0.86)
    root = empty(name, parent, (x, -z, 0), "dressing", hearth_structure=structure)

    def stem(bm, height=height):
        # The shaft starts below the soil line and disappears into the crown.
        stem_h = height * 0.36
        put_cone(bm, max(0.028, height * 0.055), max(0.02, height * 0.038), stem_h + 0.08, (0, 0, stem_h * 0.5 - 0.04), 8)

    trunk = new_mesh(name + "_stem", stem)
    assign(trunk, bark)
    mark(trunk, "dressing", hearth_structure=structure)
    trunk.parent = root
    link(trunk)

    def foliage(bm, height=height):
        crown = height * 0.58
        put_ellipsoid(bm, height * 0.42, height * 0.38, height * 0.32, (0, 0, crown), 12, 8)
        put_ellipsoid(bm, height * 0.24, height * 0.22, height * 0.2, (height * 0.2, -0.02, crown + height * 0.06), 10, 8)
        put_ellipsoid(bm, height * 0.22, height * 0.2, height * 0.18, (-height * 0.18, 0.04, crown + height * 0.02), 10, 8)
        put_ellipsoid(bm, height * 0.16, height * 0.15, height * 0.16, (0.02, -height * 0.12, crown + height * 0.12), 8, 6)

    mesh = new_mesh(name + "_leaf", foliage)
    assign(mesh, leaf)
    mark(mesh, "dressing", hearth_structure=structure)
    mesh.parent = root
    link(mesh)
    if flower_i is None:
        return root
    bloom = material(f"YardBloom_{flower_i % len(YARD_BLOOM)}", YARD_BLOOM[flower_i % len(YARD_BLOOM)], 0.48)

    def flowers(bm, height=height):
        crown = height * 0.58
        for dx, dy, dz, radius in (
            (0.0, -0.02, crown + height * 0.28, 0.045),
            (height * 0.22, 0.04, crown + height * 0.1, 0.04),
            (-height * 0.16, -0.02, crown + height * 0.08, 0.038),
            (0.04, height * 0.12, crown + height * 0.18, 0.042),
        ):
            put_sphere(bm, radius, (dx, dy, dz), 8, 6)

    blooms = new_mesh(name + "_bloom", flowers)
    assign(blooms, bloom)
    mark(blooms, "dressing", hearth_structure=structure)
    blooms.parent = root
    link(blooms)
    return root


def ash_yard(parent) -> None:
    """Lawn around the Ash foundation, and a flat stone path to the door.

    The lawn stops at the foundation. Pavers are a thin course on the ground
    from the sidewalk through the gate to the door, with no raised stoop.
    """
    lawn = material("AshLawn", "#5c8a3a", 0.96)
    light = material("AshPath", "#c4baae", 0.72)
    dark = material("AshPathDark", "#8a8176", 0.8)
    # house_trim foundation: half a metre of stone past each wall, 0.09 m.
    fx0, fx1 = 4.0 - 0.09, 16.0 + 0.09
    fz0, fz1 = 3.0 - 0.09, 13.0 + 0.09
    lot_x0, lot_x1 = 2.4, 17.6
    lot_z0, lot_z1 = 2.15, 15.2
    path_x0, path_x1 = 9.15, 10.85
    meet = 0.02

    def lawn_box(name, x0, x1, z0, z1):
        if x1 - x0 < 0.08 or z1 - z0 < 0.08:
            return
        box_obj(
            name,
            (x0 + x1) * 0.5,
            (z0 + z1) * 0.5,
            x1 - x0,
            z1 - z0,
            0.03,
            0.0,
            lawn,
            parent,
            "ground",
            hearth_structure="ash-house",
        )

    lawn_box("ash_lawn_front_w", lot_x0, path_x0, lot_z0, fz0 + meet)
    lawn_box("ash_lawn_front_e", path_x1, lot_x1, lot_z0, fz0 + meet)
    lawn_box("ash_lawn_west", lot_x0, fx0 + meet, fz0 + meet, fz1 - meet)
    lawn_box("ash_lawn_east", fx1 - meet, lot_x1, fz0 + meet, fz1 - meet)
    lawn_box("ash_lawn_back", lot_x0, lot_x1, fz1 - meet, lot_z1)

    # Sidewalk is z <= 2.15. Door wall is z=3. Stones stay on the ground and meet the threshold.
    cols = (-0.48, 0.0, 0.48)
    z = 1.20
    limit = 3.14
    index = 0
    while z < limit - 0.08:
        depth = min(0.32, limit - z)
        for col, x in enumerate(cols):
            box_obj(
                f"ash_path_{index}_{col}",
                10.0 + x,
                z + depth * 0.5,
                0.42,
                depth - 0.045,
                0.045,
                0.0,
                light if (index + col) % 2 == 0 else dark,
                parent,
                "ground",
                hearth_structure="ash-house",
            )
        z += 0.34
        index += 1


def simple_yard(spec, parent) -> None:
    """Lawn that meets the foundation, a path to the walk, and one shrub."""
    sign = -1.0 if spec.get("doorSide", "s") == "s" else 1.0
    front = spec["minZ"] if sign < 0 else spec["maxZ"]
    # The yard runs out to the back edge of the raised sidewalk slab.
    walk = _walk_back(NORTH_LIP, 1) if sign < 0 else _walk_back(SOUTH_LIP, -1)
    face = front - 0.02 if sign < 0 else front + 0.02
    z0, z1 = (walk, face) if walk < face else (face, walk)
    cx = (spec["minX"] + spec["maxX"]) * 0.5
    width = spec["maxX"] - spec["minX"] + 0.9
    lawn = material(f"YardLawn_{spec['id']}", "#7ea85a" if spec["id"] == "birch-house" else "#6e9a52", 0.96)
    box_obj(
        f"{spec['id']}_lawn",
        cx,
        (z0 + z1) * 0.5,
        width,
        z1 - z0,
        0.04,
        0.0,
        lawn,
        parent,
        "ground",
        hearth_structure=spec["id"],
    )
    stone = material(f"YardPath_{spec['id']}", "#cbbfae" if spec["id"] == "birch-house" else "#b7ad9e", 0.9)
    path_z0, path_z1 = (walk, front - 0.15 * sign) if sign < 0 else (front - 0.15 * sign, walk)
    if path_z0 > path_z1:
        path_z0, path_z1 = path_z1, path_z0
    box_obj(
        f"{spec['id']}_path",
        spec["doorX"],
        (path_z0 + path_z1) * 0.5,
        1.05,
        max(0.4, path_z1 - path_z0),
        0.05,
        0.012,
        stone,
        parent,
        "trim",
        hearth_structure=spec["id"],
    )
    shrub_x = spec["doorX"] + (2.35 if spec["id"] == "birch-house" else 2.05)
    yard_shrub(
        f"{spec['id']}_shrub_0",
        parent,
        shrub_x,
        front + sign * (0.55 if spec["id"] == "birch-house" else 0.85),
        0.72 if spec["id"] == "birch-house" else 0.58,
        0 if spec["id"] == "birch-house" else 2,
        1 if spec["id"] == "birch-house" else None,
        spec["id"],
    )


def plant_yard(spec, parent) -> None:
    if spec.get("kind") != "house" or spec.get("doorX") is None:
        return
    sign = -1.0 if spec.get("doorSide", "s") == "s" else 1.0
    front = spec["minZ"] if sign < 0 else spec["maxZ"]
    span = spec["maxX"] - spec["minX"]
    # Ash's fence moved out from the siding. Slide the front shrubs with it
    # so they stay on the street side of the pickets. Same meshes, new line.
    shrub_extra = fence_offset(spec) - 0.7
    placed = 0
    for index, (t, height) in enumerate(((0.07, 0.78), (0.18, 0.5), (0.82, 0.58), (0.94, 0.86))):
        x = spec["minX"] + span * t
        if abs(x - spec["doorX"]) < 1.5:
            continue
        yard_shrub(
            f"{spec['id']}_shrub_{placed}",
            parent,
            x,
            front + sign * (1.05 + shrub_extra),
            height,
            index,
            index,
            spec["id"],
        )
        placed += 1
    for index, (end, x) in enumerate((("w", spec["minX"] - 0.55), ("e", spec["maxX"] + 0.55))):
        yard_shrub(
            f"{spec['id']}_shrub_{end}",
            parent,
            x,
            front + sign * 0.35,
            1.05,
            index + 1,
            index + 2,
            spec["id"],
        )


def build_workplaces(chunk_fn) -> None:
    """Closed job buildings on Cinder Lane. Footprints match src/sim/workplaces.ts."""
    width = 6.4
    min_z = 3.15
    max_z = 8.55
    shops = [
        ("harbor", 50.0, "#d5e3e6", "#2c4f66", "hip", 0.72, "#14384e", "board", "#9a9084"),
        ("bakery", 58.4, "#f6e0c4", "#c4472f", "gable", 1.55, "#8c2e22", "siding", "#c99555"),
        ("ferry", 66.8, "#d7ebe8", "#1f6a64", "saltbox", 1.05, "#145850", "siding", "#b7c4b8"),
        ("dye-works", 75.2, "#ead4ee", "#6a3868", "gambrel", 1.65, "#4e2458", "board", "#6e5a68"),
        ("orchard-rows", 83.6, "#e7f0cc", "#4e7a34", "jerkin", 0.95, "#2f5a28", "siding", "#d2b48a"),
        ("kiln-market", 92.0, "#e7c3a4", "#8d4b2c", "gable", 1.25, "#6a321c", "plaster", "#a87858"),
        ("ellison-stall", 100.4, "#f7f1e6", "#c4533a", "hip", 0.42, "#8a3a28", "siding", "#e2c48a"),
        ("press", 108.8, "#e4ddd2", "#2c3344", "hip", 0.95, "#1c2230", "board", "#5c5348"),
        ("clinic", 117.2, "#f4f1ea", "#5e8a84", "gable", 1.15, "#2f4f4c", "plaster", "#d9cbb8"),
        ("reading-room", 125.6, "#efe4cf", "#3e4c66", "hip", 1.05, "#2a3348", "board", "#c4a574"),
    ]
    for sid, min_x, wall_hex, roof_hex, shape, rise, door_hex, skin, floor_hex in shops:
        parent = chunk_fn(sid)
        max_x = min_x + width
        cx = (min_x + max_x) * 0.5
        cz = (min_z + max_z) * 0.5
        depth = max_z - min_z
        if skin == "board":
            wall_mat = siding(f"Siding_{sid}", wall_hex, vertical=True)
        elif skin == "plaster":
            wall_mat = mottled(f"Plaster_{sid}", wall_hex, 0.86)
        else:
            wall_mat = siding(f"Siding_{sid}", wall_hex)
        roof_mat = shingles(f"Roof_{sid}", roof_hex)
        trim = material(f"Trim_{sid}", "#f7f3ec", 0.5)
        inside = material(f"Inside_{sid}", "#f4efe4", 0.9)
        floor_mat = planks(f"Floor_{sid}", floor_hex)
        glass = material(f"ShopGlass_{sid}", "#d5eaf2", 0.05, 0.0, 0.12)
        box_obj(f"{sid}_floor", cx, cz, width - 0.28, depth - 0.28, 0.06, 0, floor_mat, parent, "floor", hearth_structure=sid)
        skinned_box(f"{sid}_wall_w", min_x, cz, 0.22, depth, 2.7, 0, wall_mat, parent, "wall", hearth_structure=sid, hearth_facing="w", hearth_exterior=1)
        skinned_box(f"{sid}_wall_e", max_x, cz, 0.22, depth, 2.7, 0, wall_mat, parent, "wall", hearth_structure=sid, hearth_facing="e", hearth_exterior=1)
        skinned_box(f"{sid}_wall_n", cx, max_z, width, 0.22, 2.7, 0, wall_mat, parent, "wall", hearth_structure=sid, hearth_facing="n", hearth_exterior=1)
        _shop_front(sid, parent, min_x, max_x, min_z, wall_mat, glass, trim, inside)
        build_roof(
            {"id": sid, "minX": min_x, "maxX": max_x, "minZ": min_z, "maxZ": max_z, "roofShape": shape, "rise": rise},
            parent,
            roof_mat,
            wall_mat,
        )
        ceil = material(f"Ceiling_{sid}", "#f6f1e8", 0.92)
        box_obj(f"{sid}_ceiling", cx, cz, width - 0.2, depth - 0.2, 0.06, 2.48, ceil, parent, "ceiling", hearth_structure=sid)
        _shop_door(sid, parent, cx, min_z, door_hex)
        empty(f"{sid}_work_light", parent, (cx, -cz, 2.15), "light_socket", hearth_structure=sid, hearth_lamp="work")
        _dress_workplace(sid, parent, cx, min_z, max_z, min_x, max_x, trim, inside)


def _shop_front(sid, parent, min_x, max_x, min_z, wall_mat, glass, trim, inside):
    """South wall split by a door, with a display window on each pier."""
    cx = (min_x + max_x) * 0.5
    gap = 1.05
    for tag, x0, x1 in (("l", min_x, cx - gap), ("r", cx + gap, max_x)):
        length = x1 - x0
        if length < 0.4:
            continue
        mid = (x0 + x1) * 0.5
        win = min(1.35, length - 0.55)
        sill, win_h = (0.42, 1.55) if tag == "l" else (0.72, 1.15)
        _pier(f"{sid}_front_{tag}", mid, min_z, length, 0.22, 2.7, win, win_h, sill, wall_mat, glass, trim, inside, parent, sid)


def _pier(name, x, z, sx, sz, h, win_w, win_h, sill, wall_mat, glass, trim, inside, parent, sid):
    top = max(0.12, h - (sill + win_h))
    skinned_box(f"{name}_sill", x, z, sx, sz, sill, 0, wall_mat, parent, "wall", hearth_structure=sid, hearth_facing="s", hearth_exterior=1)
    skinned_box(f"{name}_head", x, z, sx, sz, top, sill + win_h, wall_mat, parent, "wall", hearth_structure=sid, hearth_facing="s", hearth_exterior=1)
    side = max(0.12, (sx - win_w) * 0.5)
    skinned_box(f"{name}_w", x - (win_w + side) * 0.5, z, side, sz, win_h, sill, wall_mat, parent, "wall", hearth_structure=sid, hearth_facing="s", hearth_exterior=1)
    skinned_box(f"{name}_e", x + (win_w + side) * 0.5, z, side, sz, win_h, sill, wall_mat, parent, "wall", hearth_structure=sid, hearth_facing="s", hearth_exterior=1)
    frame = trim
    box_obj(f"{name}_silltrim", x, z - 0.04, win_w + 0.16, 0.08, 0.06, sill - 0.02, frame, parent, "trim", hearth_structure=sid)
    box_obj(f"{name}_headtrim", x, z - 0.04, win_w + 0.16, 0.08, 0.06, sill + win_h - 0.02, frame, parent, "trim", hearth_structure=sid)


def _shop_door(sid, parent, door_x, door_z, color):
    hinge = empty(f"{sid}_door", parent, (door_x - 0.52, -door_z, 0), "door", hearth_structure=sid)
    wood = material(f"Door_{sid}", color, 0.48)
    glass = material(f"DoorGlass_{sid}", "#e7f4f8", 0.05, 0.0, 0.2)
    brass = material("ShopBrass", "#c6a15a", 0.28, 0.65)
    panel = new_mesh(f"{sid}_door_panel", lambda bm: box(bm, 1.02, 0.06, 0.95))
    panel.location = (0.52, 0, 0.5)
    assign(panel, wood)
    mark(panel, "door_panel", hearth_structure=sid)
    panel.parent = hinge
    link(panel)
    pane = new_mesh(f"{sid}_door_pane", lambda bm: box(bm, 0.72, 0.02, 0.95))
    pane.location = (0.52, -0.02, 1.5)
    assign(pane, glass)
    mark(pane, "door_panel", hearth_structure=sid)
    pane.parent = hinge
    link(pane)
    rail = new_mesh(f"{sid}_door_rail", lambda bm: box(bm, 1.02, 0.05, 0.08))
    rail.location = (0.52, 0, 1.02)
    assign(rail, wood)
    mark(rail, "door_panel", hearth_structure=sid)
    rail.parent = hinge
    link(rail)
    handle = new_mesh(f"{sid}_door_handle", lambda bm: box(bm, 0.08, 0.04, 0.16))
    handle.location = (0.88, -0.05, 1.0)
    assign(handle, brass)
    mark(handle, "door_panel", hearth_structure=sid)
    handle.parent = hinge
    link(handle)


def _dress_workplace(sid, parent, cx, min_z, max_z, min_x, max_x, trim, inside):
    sign = material(f"SignFace_{sid}", "#f7f3ec", 0.45)
    box_obj(f"{sid}_sign", cx, min_z - 0.06, 1.35, 0.08, 0.38, 2.28, sign, parent, "trim", hearth_structure=sid)
    if sid == "harbor":
        ink = material("Ledger", "#1d3f58", 0.4)
        rope = material("Rope", "#c2a36a", 0.8)
        iron = material("HarborIron", "#4a555c", 0.35, 0.4)
        box_obj(f"{sid}_desk", min_x + 1.15, 6.35, 0.85, 1.25, 0.78, 0, ink, parent, "furniture", hearth_structure=sid)
        box_obj(f"{sid}_ledger", min_x + 1.15, 6.05, 0.42, 0.32, 0.04, 0.8, trim, parent, "furniture", hearth_structure=sid)
        part(f"{sid}_glass", parent, (min_x + 1.35, -6.7, 0.95), (1, 1, 1), material("TideGlass", "#9fd0de", 0.08, 0.0, 0.35), lambda bm: cylinder(bm, 0.06, 0.22, 12))
        box_obj(f"{sid}_crate", min_x + 1.05, max_z - 0.85, 0.7, 0.55, 0.42, 0, material("HarborCrate", "#8d6844", 0.6), parent, "furniture", hearth_structure=sid)
        part(f"{sid}_coil", parent, (cx + 1.6, -(max_z - 0.9), 0.16), (1, 1, 1), rope, lambda bm: cylinder(bm, 0.26, 0.12, 14))
        part(f"{sid}_mast", parent, (min_x + 0.55, -(max_z - 0.7), 3.3), (1, 1, 1), iron, lambda bm: cylinder(bm, 0.06, 2.4, 8))
        box_obj(f"{sid}_flag", min_x + 0.85, max_z - 0.7, 0.55, 0.04, 0.32, 4.15, material("HarborFlag", "#c4472f", 0.6), parent, "trim", hearth_structure=sid)
        part(f"{sid}_anchor", parent, (cx, -(min_z - 0.08), 2.42), (1, 1, 1), iron, lambda bm: cylinder(bm, 0.1, 0.08, 12))
        box_obj(f"{sid}_window_desk", cx - 1.55, min_z + 0.48, 0.85, 0.4, 0.72, 0, ink, parent, "furniture", hearth_structure=sid)
        box_obj(f"{sid}_window_book", cx - 1.55, min_z + 0.32, 0.4, 0.28, 0.05, 0.74, trim, parent, "furniture", hearth_structure=sid)
        return
    if sid == "bakery":
        brick = material("OvenBrick", "#a14a32", 0.8)
        loaf = material("Loaf", "#e2b56a", 0.55)
        crust = material("Crust", "#c9843a", 0.5)
        glow = material("OvenGlow", "#ffb15a", 0.4)
        glow.node_tree.nodes["Principled BSDF"].inputs["Emission Color"].default_value = hex_color("#ff9a3a")
        glow.node_tree.nodes["Principled BSDF"].inputs["Emission Strength"].default_value = 2.4
        box_obj(f"{sid}_oven", cx + 1.25, 7.5, 1.4, 1.0, 1.35, 0, brick, parent, "furniture", hearth_structure=sid)
        box_obj(f"{sid}_mouth", cx + 1.25, 7.05, 0.55, 0.08, 0.38, 0.4, glow, parent, "furniture", hearth_structure=sid)
        box_obj(
            f"{sid}_chimney",
            max_x - 1.15,
            6.4,
            0.46,
            0.46,
            1.35,
            chimney_bottom(
                {"id": sid, "minX": min_x, "maxX": max_x, "minZ": min_z, "maxZ": max_z, "roofShape": "gable", "rise": 1.55},
                max_x - 1.15,
                6.4,
                0.46,
                0.46,
            ),
            brick,
            parent,
            "roof",
            hearth_structure=sid,
        )
        box_obj(f"{sid}_table", min_x + 1.3, 5.15, 1.0, 0.58, 0.78, 0, trim, parent, "furniture", hearth_structure=sid)
        part(f"{sid}_loaf", parent, (min_x + 1.15, -5.15, 0.95), (0.32, 0.16, 0.12), loaf, lambda bm: uv_sphere(bm, 0.5, 12, 8))
        part(f"{sid}_loaf_b", parent, (min_x + 1.5, -5.2, 0.92), (0.26, 0.14, 0.1), crust, lambda bm: uv_sphere(bm, 0.5, 12, 8))
        cloth = material("BakeryAwning", "#f4efe6", 0.7)
        stripe = material("BakeryStripe", "#c4472f", 0.65)
        box_obj(f"{sid}_awning", cx, min_z - 0.55, 4.6, 1.05, 0.06, 2.2, cloth, parent, "awning", hearth_structure=sid)
        for i, ox in enumerate((-1.4, 0.0, 1.4)):
            box_obj(f"{sid}_stripe_{i}", cx + ox, min_z - 0.55, 0.22, 1.05, 0.07, 2.2, stripe, parent, "awning", hearth_structure=sid)
        part(f"{sid}_signloaf", parent, (cx, -(min_z - 0.1), 2.46), (0.22, 0.12, 0.1), crust, lambda bm: uv_sphere(bm, 0.5, 10, 8))
        box_obj(f"{sid}_window_board", cx + 1.55, min_z + 0.45, 0.7, 0.28, 0.5, 0.85, trim, parent, "furniture", hearth_structure=sid)
        part(f"{sid}_window_loaf", parent, (cx + 1.55, -(min_z + 0.45), 1.5), (0.36, 0.2, 0.16), loaf, lambda bm: uv_sphere(bm, 0.5, 12, 8))
        part(f"{sid}_window_loaf_b", parent, (cx + 1.85, -(min_z + 0.42), 1.42), (0.28, 0.16, 0.12), crust, lambda bm: uv_sphere(bm, 0.5, 12, 8))
        return
    if sid == "ferry":
        wheel = material("WheelWood", "#6a432c", 0.5)
        brass = material("FerryBrass", "#d1b15e", 0.3, 0.7)
        box_obj(f"{sid}_pedestal", cx, 7.45, 0.7, 0.7, 0.95, 0, wheel, parent, "furniture", hearth_structure=sid)
        part(f"{sid}_wheel", parent, (cx, -7.15, 1.25), (1, 1, 1), brass, lambda bm: cylinder(bm, 0.42, 0.08, 16))
        for i in range(6):
            ang = i * math.pi / 3
            box_obj(f"{sid}_spoke_{i}", cx + math.cos(ang) * 0.22, 7.15, 0.28, 0.05, 0.05, 1.22, brass, parent, "furniture", hearth_structure=sid)
        box_obj(f"{sid}_chart", cx - 1.45, 5.4, 0.9, 0.55, 0.75, 0, trim, parent, "furniture", hearth_structure=sid)
        ring = material("LifeRing", "#e07a32", 0.45)
        for i in range(8):
            ang = i * math.pi / 4
            box_obj(f"{sid}_ring_{i}", min_x + 0.85 + math.cos(ang) * 0.22, min_z + 0.15, 0.1, 0.06, 0.08, 1.55 + math.sin(ang) * 0.22, ring, parent, "trim", hearth_structure=sid)
        box_obj(f"{sid}_cupola", cx, (min_z + max_z) * 0.5, 1.1, 1.1, 0.7, 3.15, material("Cupola", "#e7f3f2", 0.55), parent, "roof", hearth_structure=sid)
        part(f"{sid}_bell", parent, (cx + 1.5, -(max_z - 0.8), 2.2), (1, 1, 1), brass, lambda bm: put_cone(bm, 0.12, 0.05, 0.16, (0, 0, 0), 10))
        return
    if sid == "dye-works":
        vat = material("DyeVat", "#3a2a48", 0.32, 0.35)
        dyes = ("#7a2f6b", "#2f5f8a", "#c45a2a", "#3d6b45")
        part(f"{sid}_vat_a", parent, (min_x + 1.2, -6.5, 0.42), (1, 1, 1), vat, lambda bm: cylinder(bm, 0.4, 0.72, 14))
        part(f"{sid}_vat_b", parent, (max_x - 1.2, -6.5, 0.42), (1, 1, 1), vat, lambda bm: cylinder(bm, 0.36, 0.64, 14))
        part(f"{sid}_liquor", parent, (min_x + 1.2, -6.5, 0.72), (1, 1, 1), material("DyeLiquor", "#7a2f6b", 0.2), lambda bm: cylinder(bm, 0.32, 0.06, 14))
        part(f"{sid}_paddle", parent, (cx, -6.5, 0.9), (0.08, 0.5, 0.9), trim, lambda bm: box(bm, 1, 1, 1))
        for i, color in enumerate(dyes):
            cloth = material(f"DyeCloth_{i}", color, 0.7)
            box_obj(f"{sid}_banner_{i}", cx - 1.2 + i * 0.8, min_z - 0.08, 0.08, 0.28, 0.7, 1.7, cloth, parent, "furniture", hearth_structure=sid)
        box_obj(f"{sid}_rack_l", min_x + 0.8, max_z - 0.4, 0.08, 0.08, 1.4, 2.7, trim, parent, "trim", hearth_structure=sid)
        box_obj(f"{sid}_rack_r", max_x - 0.8, max_z - 0.4, 0.08, 0.08, 1.4, 2.7, trim, parent, "trim", hearth_structure=sid)
        box_obj(f"{sid}_line", cx, max_z - 0.4, width_of(min_x, max_x) - 1.8, 0.05, 0.05, 4.05, trim, parent, "trim", hearth_structure=sid)
        return
    if sid == "orchard-rows":
        fruit = material("Fruit", "#d24a3a", 0.4)
        leaf = material("FruitLeaf", "#4e7a34", 0.6)
        box_obj(f"{sid}_table", cx, 7.4, 1.65, 0.7, 0.8, 0, trim, parent, "furniture", hearth_structure=sid)
        for i, (ox, oz) in enumerate(((-0.4, 0.1), (0.0, -0.05), (0.4, 0.08), (0.15, 0.16))):
            part(f"{sid}_apple_{i}", parent, (cx + ox, -(7.4 + oz), 1.0), (0.12, 0.12, 0.1), fruit, lambda bm: uv_sphere(bm, 0.5, 10, 8))
        box_obj(f"{sid}_basket", min_x + 1.15, 5.3, 0.45, 0.4, 0.28, 0, material("Basket", "#b08958", 0.7), parent, "furniture", hearth_structure=sid)
        box_obj(f"{sid}_glasshouse", cx, min_z - 0.15, 2.2, 0.08, 1.3, 0.35, material("OrchardGlass", "#dff3e4", 0.05, 0.0, 0.18), parent, "trim", hearth_structure=sid)
        part(f"{sid}_signapple", parent, (cx, -(min_z - 0.1), 2.46), (0.14, 0.14, 0.12), fruit, lambda bm: uv_sphere(bm, 0.5, 10, 8))
        box_obj(f"{sid}_leaf", cx + 0.08, min_z - 0.1, 0.1, 0.04, 0.06, 2.52, leaf, parent, "trim", hearth_structure=sid)
        return
    if sid == "kiln-market":
        clay = material("KilnClay", "#a85a3c", 0.78)
        pot = material("PotClay", "#c47a52", 0.55)
        glow = material("KilnGlow", "#ff7a3a", 0.45)
        glow.node_tree.nodes["Principled BSDF"].inputs["Emission Color"].default_value = hex_color("#ff6a2a")
        glow.node_tree.nodes["Principled BSDF"].inputs["Emission Strength"].default_value = 2.8
        part(f"{sid}_kiln", parent, (cx + 1.25, -7.25, 0.85), (1, 1, 1), clay, lambda bm: put_cone(bm, 0.58, 0.36, 1.45, (0, 0, 0), 12))
        part(f"{sid}_stack", parent, (cx + 1.25, -7.25, 2.55), (1, 1, 1), clay, lambda bm: cylinder(bm, 0.2, 2.2, 10))
        box_obj(f"{sid}_mouth", cx + 1.25, 6.75, 0.32, 0.08, 0.28, 0.45, glow, parent, "furniture", hearth_structure=sid)
        part(f"{sid}_pot", parent, (min_x + 1.2, -5.4, 0.28), (1, 1, 1), pot, lambda bm: put_cone(bm, 0.1, 0.16, 0.22, (0, 0, 0), 10))
        part(f"{sid}_pot_b", parent, (min_x + 1.55, -5.55, 0.24), (1, 1, 1), pot, lambda bm: put_cone(bm, 0.08, 0.13, 0.18, (0, 0, 0), 10))
        box_obj(f"{sid}_board", cx - 0.2, 7.15, 1.3, 0.4, 0.9, 0, trim, parent, "furniture", hearth_structure=sid)
        return
    if sid == "ellison-stall":
        goods = material("StallGoods", "#d8a15a", 0.5)
        jar = material("StallJar", "#6a8f4a", 0.35)
        cloth = material("StallAwning", "#f4efe6", 0.7)
        stripe = material("StallStripe", "#c4533a", 0.65)
        box_obj(f"{sid}_counter", min_x + 1.0, 6.2, 0.68, 1.6, 0.92, 0, trim, parent, "furniture", hearth_structure=sid)
        part(f"{sid}_jar", parent, (min_x + 1.0, -5.7, 1.12), (1, 1, 1), jar, lambda bm: cylinder(bm, 0.08, 0.2, 10))
        part(f"{sid}_bun", parent, (min_x + 1.05, -6.55, 1.08), (0.14, 0.14, 0.08), goods, lambda bm: uv_sphere(bm, 0.5, 10, 8))
        box_obj(f"{sid}_scale", min_x + 1.15, 6.9, 0.22, 0.16, 0.2, 0.94, material("ScaleIron", "#5c6168", 0.3, 0.6), parent, "furniture", hearth_structure=sid)
        box_obj(f"{sid}_awning", cx, min_z - 0.5, 3.4, 0.95, 0.06, 2.15, cloth, parent, "awning", hearth_structure=sid)
        box_obj(f"{sid}_awning_band", cx, min_z - 0.5, 3.4, 0.95, 0.05, 2.22, stripe, parent, "awning", hearth_structure=sid)
        return
    if sid == "press":
        iron = material("PressIron", "#2e3440", 0.32, 0.6)
        paper = material("Paper", "#f7f1e4", 0.8)
        ink = material("Ink", "#1a1c22", 0.25)
        box_obj(f"{sid}_frame", cx, 7.45, 1.55, 0.8, 1.45, 0, iron, parent, "furniture", hearth_structure=sid)
        part(f"{sid}_screw", parent, (cx, -7.45, 1.15), (1, 1, 1), iron, lambda bm: cylinder(bm, 0.1, 0.85, 10))
        box_obj(f"{sid}_bed", cx, 7.15, 0.7, 0.5, 0.06, 0.85, iron, parent, "furniture", hearth_structure=sid)
        box_obj(f"{sid}_paper", min_x + 1.15, 5.4, 0.5, 0.38, 0.22, 0, paper, parent, "furniture", hearth_structure=sid)
        box_obj(f"{sid}_cases", max_x - 1.05, 5.6, 0.7, 0.35, 1.15, 0, ink, parent, "furniture", hearth_structure=sid)
        box_obj(f"{sid}_clerestory", cx, (min_z + max_z) * 0.55, 2.2, 1.4, 0.45, 3.05, material("Clerestory", "#d5e4ee", 0.05, 0.0, 0.25), parent, "roof", hearth_structure=sid)
        return


# The leaf is narrower than the rough opening and hinged on the interior
# corner of one jamb, so a closed door sits in the hole and a swing into the
# room misses the jamb, the head, the wall, and the step. The sill top is the
# finished floor.
_LEAF_W = 1.02
_LEAF_T = 0.044
_REVEAL = 0.008
_HEAD = 2.36
_FRAME_TOP = 2.55
_CLEAR = 0.010
_GAP = 1.05


def _door_side(spec: dict) -> tuple[str, float, float]:
    side = spec.get("doorSide", "s")
    door_z = spec["minZ"] if side == "s" else spec["maxZ"]
    inn = 1.0 if side == "s" else -1.0
    return side, door_z, inn


def _door_outer_face(spec: dict) -> float:
    _side, door_z, inn = _door_side(spec)
    return door_z - inn * (THICK / 2)


def _door_step_z(spec: dict) -> float:
    """Step center. The inner face butts the wall and does not enter it."""
    side, _door_z, _inn = _door_side(spec)
    outer = _door_outer_face(spec)
    return outer - 0.35 if side == "s" else outer + 0.35


def _ry(x: float, z: float, yaw: float) -> tuple[float, float]:
    c, s = math.cos(yaw), math.sin(yaw)
    return (x * c + z * s, -x * s + z * c)


def _obb_hits(center, half, yaw, aabb) -> bool:
    """True when a yaw-only box intersects an AABB. A shared face does not count."""
    c, s = math.cos(yaw), math.sin(yaw)
    ax = (c, 0.0, -s)
    ay = (0.0, 1.0, 0.0)
    az = (s, 0.0, c)
    amin, amax = aabb[:3], aabb[3:]
    ac = tuple((amin[i] + amax[i]) * 0.5 for i in range(3))
    ah = tuple((amax[i] - amin[i]) * 0.5 for i in range(3))
    delta = tuple(center[i] - ac[i] for i in range(3))
    for axis in (ax, ay, az, (1.0, 0.0, 0.0), (0.0, 1.0, 0.0), (0.0, 0.0, 1.0)):
        dist = abs(sum(delta[i] * axis[i] for i in range(3)))
        reach = (
            abs(sum(ax[i] * axis[i] for i in range(3))) * half[0]
            + abs(sum(ay[i] * axis[i] for i in range(3))) * half[1]
            + abs(sum(az[i] * axis[i] for i in range(3))) * half[2]
        )
        reach += ah[0] * abs(axis[0]) + ah[1] * abs(axis[1]) + ah[2] * abs(axis[2])
        if dist >= reach - 1e-4:
            return False
    return True


def _front_door_plan(spec: dict) -> dict:
    side, door_z, inn = _door_side(spec)
    door_x = float(spec["doorX"])
    floor = float(spec["floorTop"])
    gap0, gap1 = door_x - _GAP, door_x + _GAP
    bottom = floor + _CLEAR
    top = _HEAD - _CLEAR
    mid_y = (bottom + top) * 0.5
    height = top - bottom
    if side == "s":
        pivot_x = door_x - _LEAF_W / 2
        leaf = (_LEAF_W / 2, mid_y, -_LEAF_T / 2)
        pane = (_LEAF_W / 2, 1.78, -_LEAF_T / 2)
        hand = (_LEAF_W - 0.14, 1.05, 0.008)
        jambs = [(gap0, pivot_x - _REVEAL), (pivot_x + _LEAF_W + _REVEAL, gap1)]
    else:
        pivot_x = door_x + _LEAF_W / 2
        leaf = (-_LEAF_W / 2, mid_y, _LEAF_T / 2)
        pane = (-_LEAF_W / 2, 1.78, _LEAF_T / 2)
        hand = (-(_LEAF_W - 0.14), 1.05, -0.008)
        jambs = [(gap0, pivot_x - _LEAF_W - _REVEAL), (pivot_x + _REVEAL, gap1)]
    pivot_z = door_z + inn * (THICK / 2 - 0.006)
    outer = _door_outer_face(spec)
    meet = door_z + inn * 0.14 - inn * 0.0005
    z0, z1 = (outer, meet) if outer < meet else (meet, outer)
    if side == "s":
        step = (outer - 0.70, outer)
    else:
        step = (outer, outer + 0.70)
    return {
        "side": side,
        "inn": inn,
        "door_x": door_x,
        "door_z": door_z,
        "floor": floor,
        "gap": (gap0, gap1),
        "bottom": bottom,
        "top": top,
        "height": height,
        "pivot": (pivot_x, pivot_z),
        "leaf": leaf,
        "pane": pane,
        "hand": hand,
        "jambs": jambs,
        "sill_z": (z0, z1),
        "step_z": step,
        "half": {
            "leaf": (_LEAF_W / 2, height / 2, _LEAF_T / 2),
            "pane": ((_LEAF_W - 0.28) / 2, 0.31, 0.008),
            "hand": (0.03, 0.06, 0.015),
        },
    }


def _assert_front_door(spec: dict, plan: dict) -> None:
    """The swinging leaf, pane, and handle stay out of the frame, wall, step, and floor."""
    door_x, door_z = plan["door_x"], plan["door_z"]
    floor = plan["floor"]
    gap0, gap1 = plan["gap"]
    half_w = THICK / 2
    solids = []

    def add(name, x0, x1, y0, y1, a, b):
        solids.append((name, (min(x0, x1), min(y0, y1), min(a, b), max(x0, x1), max(y0, y1), max(a, b))))

    for index, (x0, x1) in enumerate(plan["jambs"]):
        add(f"jamb{index}", x0, x1, floor - 0.002, _FRAME_TOP, door_z - half_w, door_z + half_w)
    left, right = sorted(plan["jambs"], key=lambda span: span[0])
    add("head", left[1], right[0], _HEAD, _FRAME_TOP, door_z - half_w, door_z + half_w)
    z0, z1 = plan["sill_z"]
    add("sill", gap0, gap1, 0.178, floor, z0, z1)
    inn = plan["inn"]
    uz0, uz1 = sorted((door_z - inn * 0.06, door_z + inn * half_w))
    add("upper", gap0 + 0.06, gap1 - 0.06, _FRAME_TOP, 2.70, uz0, uz1)
    sz0, sz1 = plan["step_z"]
    add("step", door_x - 0.75, door_x + 0.75, 0.0, 0.12, sz0, sz1)
    add("wall", door_x - 8, gap0, 0.0, 2.70, door_z - half_w, door_z + half_w)
    add("wall", gap1, door_x + 8, 0.0, 2.70, door_z - half_w, door_z + half_w)
    add("foundation", door_x - 3, door_x + 3, 0.0, 0.18, door_z - 3, door_z + 3)
    edge = door_z + inn * 0.14
    if inn > 0:
        add("floor", door_x - 5, door_x + 5, floor - 0.08, floor, edge, door_z + 6)
    else:
        add("floor", door_x - 5, door_x + 5, floor - 0.08, floor, door_z - 6, edge)
    sill_inner = z1 if inn > 0 else z0
    if abs((edge - sill_inner) - plan["inn"] * 0.0005) > 1e-6:
        raise RuntimeError(f"{spec['id']} threshold misses the finished floor")
    if abs(z1 - z0) < 0.05:
        raise RuntimeError(f"{spec['id']} threshold does not reach the floor")
    px, pz = plan["pivot"]
    parts = (
        ("leaf", plan["leaf"], plan["half"]["leaf"]),
        ("pane", plan["pane"], plan["half"]["pane"]),
        ("hand", plan["hand"], plan["half"]["hand"]),
    )
    for step in range(24):
        yaw = -1.15 * step / 23
        for name, local, half in parts:
            x, z = _ry(local[0], local[2], yaw)
            center = (px + x, local[1], pz + z)
            for solid, aabb in solids:
                if _obb_hits(center, half, yaw, aabb):
                    raise RuntimeError(f"{spec['id']} {name} hits {solid} at yaw {yaw:.3f}")


def _to_blender(gx: float, gy: float, gz: float) -> tuple[float, float, float]:
    return (gx, -gz, gy)


def _span_box(name, x0, x1, y0, y1, z0, z1, mat, parent, kind, structure):
    box_obj(
        name,
        (x0 + x1) * 0.5,
        (z0 + z1) * 0.5,
        abs(x1 - x0),
        abs(z1 - z0),
        abs(y1 - y0),
        min(y0, y1),
        mat,
        parent,
        kind,
        hearth_structure=structure,
    )


def build_front_door(spec: dict, parent, trim, lift: float = 0.0) -> None:
    """Frame the rough opening and hinge the leaf so it swings into the room.

    `lift` is how far the walls are raised onto their pad; the lintel reaches their top.
    """
    plan = _front_door_plan(spec)
    _assert_front_door(spec, plan)
    sid = spec["id"]
    door_z = plan["door_z"]
    floor = plan["floor"]
    gap0, gap1 = plan["gap"]
    half_w = THICK / 2
    wood = material(f"Door_{sid}", spec["door"], 0.5)
    glass = material(f"DoorGlass_{sid}", "#d5e7ef", 0.08, 0.0, 0.4)
    brass = material("Brass", "#c6a15a", 0.3, 0.6)
    px, pz = plan["pivot"]
    hinge = empty(f"{sid}_door", parent, (px, -pz, 0), "door", hearth_structure=sid)

    def hang(name, gltf_center, gltf_size, mat):
        mesh = new_mesh(name, lambda bm, size=gltf_size: box(bm, size[0], size[2], size[1]))
        mesh.location = _to_blender(*gltf_center)
        assign(mesh, mat)
        mark(mesh, "door_panel", hearth_structure=sid)
        mesh.parent = hinge
        link(mesh)

    hang(f"{sid}_door_panel", plan["leaf"], (_LEAF_W, plan["height"], _LEAF_T), wood)
    hang(f"{sid}_door_pane", plan["pane"], (_LEAF_W - 0.28, 0.62, 0.016), glass)
    hang(f"{sid}_door_handle", plan["hand"], (0.06, 0.12, 0.03), brass)
    for index, (x0, x1) in enumerate(plan["jambs"]):
        _span_box(
            f"{sid}_frame_{index}",
            x0,
            x1,
            floor - 0.002,
            _FRAME_TOP,
            door_z - half_w,
            door_z + half_w,
            trim,
            parent,
            "trim",
            sid,
        )
    left, right = sorted(plan["jambs"], key=lambda span: span[0])
    _span_box(
        f"{sid}_frame_head",
        left[1],
        right[0],
        _HEAD,
        _FRAME_TOP,
        door_z - half_w,
        door_z + half_w,
        trim,
        parent,
        "trim",
        sid,
    )
    z0, z1 = plan["sill_z"]
    _span_box(f"{sid}_threshold", gap0, gap1, 0.178, floor, z0, z1, trim, parent, "trim", sid)
    inn = plan["inn"]
    uz0, uz1 = sorted((door_z - inn * 0.06, door_z + inn * half_w))
    _span_box(
        f"{sid}_frame_lintel",
        gap0 + 0.06,
        gap1 - 0.06,
        _FRAME_TOP,
        2.70 + lift,
        uz0,
        uz1,
        trim,
        parent,
        "trim",
        sid,
    )


def width_of(min_x: float, max_x: float) -> float:
    return max_x - min_x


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
        skin = spec.get("skin", "plaster")
        if spec["kind"] == "house" and skin == "board":
            plaster = siding(f"Board_{spec['id']}", spec["plaster"], vertical=True)
        elif spec["kind"] == "house":
            plaster = siding(f"Siding_{spec['id']}", spec["plaster"])
        else:
            plaster = mottled(f"Plaster_{spec['id']}", spec["plaster"], 0.88)
        roof_mat = shingles(f"Roof_{spec['id']}", spec["roof"])
        trim = material(f"Trim_{spec['id']}", spec["trim"], 0.55)
        inside = material(f"Inside_{spec['id']}", "#f4efe4", 0.93)
        floor_mat = planks(f"Floor_{spec['id']}", spec["floor"])
        glass = material(f"Glass_{spec['id']}", "#b7d4e2", 0.08, 0.0, 0.35)
        hedge = material("Hedge", "#5f8448", 0.9)
        plaster_cache[spec["id"]] = plaster
        seated = spec["id"] in SEATED
        shell = parent
        if seated:
            shell = empty(f"{spec['id']}_seat", parent, (0, 0, SEAT_LIFT), "trim", hearth_structure=spec["id"])
        top = spec["floorTop"]
        if seated:
            floor_bottom = FOUNDATION_H - 0.01
            floor_h = top - floor_bottom
            floor_z = (top + floor_bottom) * 0.5
        else:
            floor_h = 0.08
            floor_z = top - floor_h * 0.5
        floor_sx = spec["maxX"] - spec["minX"] - 0.28
        floor_sz = spec["maxZ"] - spec["minZ"] - 0.28

        def lay_floor(bm, floor_sx=floor_sx, floor_sz=floor_sz, floor_h=floor_h):
            put_box(bm, floor_sx, floor_sz, floor_h, (0, 0, 0))
            layer = bm.loops.layers.uv.new("UVMap")
            for face in bm.faces:
                for loop in face.loops:
                    loop[layer].uv = (loop.vert.co.x * 0.45, loop.vert.co.y * 0.45)

        floor = new_mesh(f"{spec['id']}_floor", lay_floor)
        floor.location = ((spec["minX"] + spec["maxX"]) * 0.5, -((spec["minZ"] + spec["maxZ"]) * 0.5), floor_z)
        assign(floor, floor_mat)
        mark(floor, "floor", hearth_structure=spec["id"])
        floor.parent = parent
        link(floor)
        wall_base = float(spec.get("foundation") or 0.0)
        for index, wall in enumerate(house_walls(spec)):
            mat = hedge if wall["surface"] == "hedge" else plaster
            kind = "hedge" if wall["surface"] == "hedge" else "wall"
            hold = parent if wall["surface"] == "hedge" else shell
            if wall["surface"] == "hedge":
                picket_span(wall, hold, hedge, index)
            elif wall["window"] and wall["surface"] == "plaster":
                windowed_wall(wall, mat, glass, trim, hold, index, inside if wall["exterior"] else None, wall_base)
            else:
                wall_mat = inside if wall["surface"] == "plaster" and not wall["exterior"] else mat
                skinned_box(
                    f"{spec['id']}_wall_{wall['facing']}_{index}",
                    wall["x"],
                    wall["z"],
                    wall["sx"],
                    wall["sz"],
                    wall["h"] - wall_base,
                    wall_base,
                    wall_mat,
                    hold,
                    kind,
                    hearth_structure=spec["id"],
                    hearth_facing=wall["facing"],
                    hearth_exterior=1 if wall["exterior"] else 0,
                )
                if wall["exterior"] and wall["surface"] == "plaster":
                    interior_skin(wall, inside, hold, index, wall_base)
            if wall["surface"] == "plaster" and wall["exterior"]:
                # Ash's cap stays inside the siding and under the roof plane.
                if spec["id"] == "ash-house":
                    cap_x, cap_z, cap_h, cap_base = wall["sx"], wall["sz"], 0.06, wall["h"] - 0.08
                else:
                    cap_x = wall["sx"] + (0.1 if wall["sx"] >= wall["sz"] else 0.04)
                    cap_z = wall["sz"] + (0.1 if wall["sz"] > wall["sx"] else 0.04)
                    cap_h, cap_base = 0.07, wall["h"] - 0.02
                box_obj(
                    f"{spec['id']}_coping_{index}",
                    wall["x"],
                    wall["z"],
                    cap_x,
                    cap_z,
                    cap_h,
                    cap_base,
                    trim,
                    hold,
                    "wall",
                    hearth_structure=spec["id"],
                    hearth_facing=wall["facing"],
                    hearth_exterior=1 if wall["exterior"] else 0,
                )
        if spec["kind"] == "house" and spec["doorX"] is not None:
            ceil = material(f"Ceiling_{spec['id']}", "#f6f0e6", 0.94)
            ceil_bsdf = ceil.node_tree.nodes["Principled BSDF"]
            ceil_bsdf.inputs["Emission Color"].default_value = hex_color("#f7f1e6")
            ceil_bsdf.inputs["Emission Strength"].default_value = 0.42
            box_obj(
                f"{spec['id']}_ceiling",
                (spec["minX"] + spec["maxX"]) * 0.5,
                (spec["minZ"] + spec["maxZ"]) * 0.5,
                spec["maxX"] - spec["minX"] - 0.16,
                spec["maxZ"] - spec["minZ"] - 0.16,
                0.06,
                2.5,
                ceil,
                shell,
                "ceiling",
                hearth_structure=spec["id"],
            )
            build_roof(spec, shell, roof_mat, plaster)
            if spec["id"] == "ash-house":
                wood_gable(spec, parent, material("AshGable", "#a56b3e", 0.66))
            house_trim(spec, parent, trim, roof_mat, shell)
            add_eave_drainage(spec, parent, SEAT_LIFT if seated else 0.0)
            if spec["id"] == "ash-house":
                # Ash's leaf and frame come from front-door.glb in the view, which hides
                # this hinge's children and lifts the jamb and head fills below.
                door_z = spec["minZ"] if spec.get("doorSide", "s") == "s" else spec["maxZ"]
                door_side = spec.get("doorSide", "s")
                # Positive local Y is toward the street on a south door. The leaf's outer face
                # is the foundation face, and the leaf sits on that stone.
                street = 1.0 if door_side == "s" else -1.0
                leaf_w, leaf_h, leaf_t = 1.05, 2.10, 0.07
                # On a raised house the leaf sits on the finished floor, not the stone.
                threshold = float(spec["floorTop"]) - 0.005 if spec.get("foundation") else 0.18
                out = street * 0.055
                hinge_x = spec["doorX"] - 0.52
                hinge = empty(
                    f"{spec['id']}_door",
                    parent,
                    (hinge_x, -door_z, 0),
                    "door",
                    hearth_structure=spec["id"],
                )
                door = new_mesh(f"{spec['id']}_door_panel", lambda bm, leaf_w=leaf_w, leaf_t=leaf_t, leaf_h=leaf_h: box(bm, leaf_w, leaf_t, leaf_h))
                door.location = (leaf_w * 0.5, out, threshold + leaf_h * 0.5)
                assign(door, material(f"Door_{spec['id']}", spec["door"], 0.5))
                mark(door, "door_panel", hearth_structure=spec["id"])
                door.parent = hinge
                link(door)
                glass_door = material(f"DoorGlass_{spec['id']}", "#d5e7ef", 0.08, 0.0, 0.4)
                pane = new_mesh(f"{spec['id']}_door_pane", lambda bm: box(bm, 0.38, 0.02, 0.7))
                pane.location = (leaf_w * 0.5, out + street * (leaf_t * 0.5 + 0.01), threshold + leaf_h * 0.62)
                assign(pane, glass_door)
                mark(pane, "door_panel", hearth_structure=spec["id"])
                pane.parent = hinge
                link(pane)
                handle = new_mesh(f"{spec['id']}_door_handle", lambda bm: box(bm, 0.08, 0.04, 0.04))
                handle.location = (leaf_w - 0.16, out + street * (leaf_t * 0.5 + 0.02), threshold + leaf_h * 0.45)
                assign(handle, material("Brass", "#c6a15a", 0.3, 0.6))
                mark(handle, "door_panel", hearth_structure=spec["id"])
                handle.parent = hinge
                link(handle)
                if spec["id"] == "ash-house":
                    # Jambs and a head close the wall onto the leaf so the door is not floating in the opening.
                    opening_left = spec["doorX"] - 1.05
                    leaf_left = hinge_x
                    leaf_right = hinge_x + leaf_w
                    opening_right = spec["doorX"] + 1.05
                    head = threshold + leaf_h
                    for tag, edge_a, edge_b in (("l", opening_left, leaf_left), ("r", leaf_right, opening_right)):
                        skinned_box(
                            f"{spec['id']}_jamb_{tag}",
                            (edge_a + edge_b) * 0.5,
                            door_z,
                            edge_b - edge_a,
                            THICK,
                            2.7 - wall_base,
                            wall_base,
                            plaster,
                            parent,
                            "wall",
                            hearth_structure=spec["id"],
                            hearth_facing=door_side,
                            hearth_exterior=1,
                        )
                    skinned_box(
                        f"{spec['id']}_door_head",
                        (leaf_left + leaf_right) * 0.5,
                        door_z,
                        leaf_w,
                        THICK,
                        2.7 - head,
                        head,
                        plaster,
                        parent,
                        "wall",
                        hearth_structure=spec["id"],
                        hearth_facing=door_side,
                        hearth_exterior=1,
                    )
            else:
                # The frame and sill rest on the finished floor, which is not lifted;
                # the lintel grows to meet the lifted wall top.
                build_front_door(spec, parent, trim, SEAT_LIFT if seated else 0.0)
            if spec["id"] in ("ash-house", "cedar-house"):
                box_obj(
                    f"{spec['id']}_chimney",
                    spec["maxX"] - 1.6,
                    (spec["minZ"] + spec["maxZ"]) * 0.5,
                    0.46,
                    0.46,
                    0.9,
                    chimney_bottom(spec, spec["maxX"] - 1.6, (spec["minZ"] + spec["maxZ"]) * 0.5, 0.46, 0.46),
                    material(f"Chimney_{spec['id']}", "#6e5348", 0.8),
                    shell,
                    "roof",
                    hearth_structure=spec["id"],
                )
            if spec["id"] == "orchard-house":
                box_obj(
                    f"{spec['id']}_dormer",
                    spec["doorX"],
                    spec["maxZ"] - 2.2,
                    1.3,
                    1.1,
                    0.9,
                    chimney_bottom(spec, spec["doorX"], spec["maxZ"] - 2.2, 1.3, 1.1),
                    plaster,
                    parent,
                    "roof",
                    hearth_structure=spec["id"],
                )
            if spec["id"] in SIMPLE_YARDS:
                simple_yard(spec, parent)
            else:
                plant_yard(spec, parent)
            if spec["id"] == "ash-house":
                ash_yard(parent)
            empty(
                f"{spec['id']}_light",
                shell,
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

    ash = chunk("ash-house")
    lay_rug("ash_rug", 10.2, 10.4, 3.4, 2.4, 0.34, "#8c3d45", "#f3e6c8", ash, "ash-house")
    # Visual dressing only. These are not simulation props, so they do not block the path.
    soft_block("ash_stand", ash, (12.35, -4.55, 0.28), (0.42, 0.38, 0.48), material("StandWood", "#7a5238", 0.55), 0.02)
    part("ash_stand_top", ash, (12.35, -4.55, 0.54), (0.46, 0.42, 0.04), material("StandTop", "#d8c4a4", 0.45))
    lamp_metal = material("LampMetal", "#c8a36a", 0.32, 0.45)
    lamp_shade = material("LampShade", "#f6e2c4", 0.48)
    shade_bsdf = lamp_shade.node_tree.nodes["Principled BSDF"]
    shade_bsdf.inputs["Emission Color"].default_value = hex_color("#ffc27a")
    shade_bsdf.inputs["Emission Strength"].default_value = 2.2
    part("ash_lamp_base", ash, (12.35, -4.55, 0.585), (1, 1, 1), lamp_metal, lambda bm: put_cone(bm, 0.07, 0.07, 0.03, (0, 0, 0), 14))
    part("ash_lamp_stem", ash, (12.35, -4.55, 0.77), (1, 1, 1), lamp_metal, lambda bm: put_cone(bm, 0.012, 0.012, 0.34, (0, 0, 0), 8))
    part("ash_lamp", ash, (12.35, -4.55, 1.02), (1, 1, 1), lamp_shade, lambda bm: put_cone(bm, 0.18, 0.12, 0.2, (0, 0, 0), 16))
    empty(
        "ash_bed_light",
        ash,
        (12.55, -4.55, 0.98),
        "light_socket",
        hearth_structure="ash-house",
        hearth_lamp="bed",
    )
    cloth = material("Curtain", "#9c4d55", 0.75)
    rod_mat = material("CurtainRod", "#6a5344", 0.42)
    inward_of = {"n": (0.0, -1.0), "s": (0.0, 1.0), "e": (-1.0, 0.0), "w": (1.0, 0.0)}
    ash_spec = next(item for item in STRUCTURES if item["id"] == "ash-house")
    for wall in house_walls(ash_spec):
        if not wall["exterior"] or not wall["window"]:
            continue
        ix, iz = inward_of[wall["facing"]]
        for spot, (wx, wz, axis) in enumerate(window_spots(wall)):
            # The bedroom is the south-east room: east of the kitchen wall, south of the doorway.
            if wx < 9.2 or wz > 8.05:
                continue
            hang_curtains(f"ash_curtain_{wall['facing']}_{spot}", wx, wz, axis, ix, iz, ash, cloth, rod_mat)
    part("ash_plant_pot", ash, (12.4, -7.75, 0.2), (1, 1, 1), material("Pot", "#a15a3c", 0.6), lambda bm: put_cone(bm, 0.12, 0.09, 0.16, (0, 0, 0), 10))
    part("ash_plant", ash, (12.4, -7.75, 0.42), (0.22, 0.22, 0.28), material("Houseplant", "#3f6b45", 0.6), lambda bm: uv_sphere(bm, 1, 10, 8))
    # Doorway from the south room into the north room. The opening is the gap already in that wall.
    jamb = material("Jamb", "#f7f3ec", 0.55)
    jamb_base = float(ash_spec["foundation"])
    for edge in (9.06, 10.94):
        box_obj(
            "ash_jamb_" + str(edge),
            edge,
            8.15,
            0.1,
            0.28,
            2.16 - jamb_base,
            jamb_base,
            jamb,
            ash,
            "trim",
            hearth_structure="ash-house",
        )
    box_obj("ash_door_head", 10.0, 8.15, 2.0, 0.28, 0.1, 2.16, jamb, ash, "trim", hearth_structure="ash-house")
    table_wood = material("TableWood", "#8a5a3a", 0.5)
    table_top = material("TableTop", "#c4a27a", 0.48)
    tx, tz = 10.35, 10.25

    def table_slab(bm):
        put_box(bm, 1.28, 0.78, 0.05, (0, 0, 0))
        safe_bevel(bm, 0.012)

    part("ash_table_top", ash, (tx, -tz, 0.74), (1, 1, 1), table_top, table_slab)
    for i, (lx, ly) in enumerate(((-0.5, -0.28), (0.5, -0.28), (-0.5, 0.28), (0.5, 0.28))):
        turned_leg(f"ash_table_leg_{i}", ash, (tx + lx, -tz + ly, 0.36), 0.68, table_wood)
    seat = material("TableSeat", "#4a3428", 0.6)
    part("ash_table_chair", ash, (tx, -(tz + 0.62), 0.46), (0.42, 0.4, 0.07), seat)
    part("ash_table_chair_back", ash, (tx, -(tz + 0.78), 0.72), (0.42, 0.05, 0.36), seat)
    build_workplaces(chunk)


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
    city_only = "city" in sys.argv

    if not city_only:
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
