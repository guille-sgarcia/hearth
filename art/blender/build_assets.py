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


def sculpt_head(bm) -> None:
    """Oval head with a brow, nose, lips, chin, and eye sockets. Faces -Y."""
    bmesh.ops.create_uvsphere(bm, u_segments=36, v_segments=28, radius=1.0)
    for v in bm.verts:
        x, y, z = v.co.x, v.co.y, v.co.z
        cheek = 0.78 + 0.22 * max(0.0, 1.0 - abs(z - 0.05) * 1.4)
        x *= 0.9 * cheek
        y *= 0.84
        z = z * 1.15 - 0.04
        if z < -0.55:
            z = -0.55 + (z + 0.55) * 0.55
            x *= 0.82
        v.co.x, v.co.y, v.co.z = x, y, z
    for v in bm.verts:
        x, y, z = v.co.x, v.co.y, v.co.z
        front = max(0.0, min(1.0, -y * 1.3))
        nose = math.exp(-((x / 0.11) ** 2) - (((z - 0.02) / 0.2) ** 2))
        bridge = math.exp(-((x / 0.05) ** 2) - (((z - 0.08) / 0.16) ** 2))
        v.co.y -= (nose * 0.24 + bridge * 0.3) * front
        for sx in (-0.34, 0.34):
            socket = math.exp(-(((x - sx) / 0.18) ** 2) - (((z - 0.11) / 0.11) ** 2))
            well = math.exp(-(((x - sx) / 0.08) ** 2) - (((z - 0.1) / 0.06) ** 2))
            v.co.y += (socket * 0.16 + well * 0.1) * front
        brow = math.exp(-((abs(x) - 0.32) ** 2) / 0.04 - ((z - 0.28) / 0.08) ** 2)
        v.co.y -= brow * 0.06 * front
        lip = math.exp(-((x / 0.22) ** 2) - (((z + 0.28) / 0.07) ** 2))
        v.co.y -= lip * 0.12 * front
        chin = math.exp(-((x / 0.16) ** 2) - (((z + 0.52) / 0.12) ** 2))
        v.co.y -= chin * 0.08
        v.co.z -= chin * 0.04
        for nx in (-0.08, 0.08):
            nostril = math.exp(-(((x - nx) / 0.045) ** 2) - (((z + 0.02) / 0.04) ** 2))
            v.co.y += nostril * 0.05 * front
    bmesh.ops.scale(bm, vec=(0.132, 0.132, 0.132), verts=list(bm.verts))


def build_person() -> None:
    skin = material("Skin", "#e0a882", 0.46)
    hair_mat = material("Hair", "#3a2a24", 0.38)
    hair_bob_mat = material("HairBob", "#1c1a1a", 0.92)
    hair_bob_bsdf = hair_bob_mat.node_tree.nodes["Principled BSDF"]
    if "Specular IOR Level" in hair_bob_bsdf.inputs:
        hair_bob_bsdf.inputs["Specular IOR Level"].default_value = 0.12
    top = material("Top", "#c4533a", 0.62)
    bottom = material("Bottom", "#2c3a4e", 0.7)
    shoes_mat = material("Shoes", "#2a2420", 0.42)
    eye_mat = material("Eye", "#3d6b4f", 0.22)
    white = material("EyeWhite", "#f7f4ef", 0.18)
    white.node_tree.nodes["Principled BSDF"].inputs["Emission Strength"].default_value = 0.04
    white.node_tree.nodes["Principled BSDF"].inputs["Emission Color"].default_value = hex_color("#fffaf4")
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

    def limb(name, parent, loc, length, radius, mat, outer):
        joint = empty(name, parent, loc, "bone")

        def build(bm, radius=radius, length=length, outer=outer):
            put_cone(bm, radius, radius * 0.78, length, (0, 0, 0), 16)
            put_box(bm, 0.012, 0.01, length * 0.86, (outer, -radius * 0.15, 0))

        mesh = new_mesh(name + "_mesh", build)
        mesh.location = (0, 0, -length * 0.5)
        assign(mesh, mat)
        mark(mesh, "body")
        mesh.parent = joint
        link(mesh)
        return joint

    leg_l = limb("leg_l", hips, (-0.1, 0, -0.02), 0.42, 0.09, bottom, -0.07)
    shin_l = limb("shin_l", leg_l, (0, 0, -0.42), 0.38, 0.07, bottom, -0.055)
    leg_r = limb("leg_r", hips, (0.1, 0, -0.02), 0.42, 0.09, bottom, 0.07)
    shin_r = limb("shin_r", leg_r, (0, 0, -0.42), 0.38, 0.07, bottom, 0.055)
    solid("waistband", hips, (0, 0, 0.02), (1, 1, 1), bottom, "body", lambda bm: put_cone(bm, 0.145, 0.132, 0.07, (0, 0, 0), 20))
    solid("waist_seam", hips, (0, 0, 0.055), (1, 1, 1), bottom, "body", lambda bm: put_cone(bm, 0.152, 0.152, 0.012, (0, 0, 0), 20))

    for side, shin, outer in (("l", shin_l, -1), ("r", shin_r, 1)):
        def shoe_mesh(bm, outer=outer):
            put_box(bm, 0.11, 0.24, 0.06, (0, -0.02, 0))
            safe_bevel(bm, 0.012)
            put_box(bm, 0.12, 0.26, 0.02, (0, -0.01, -0.035))
            put_box(bm, 0.09, 0.08, 0.04, (0, 0.06, 0.02))

        solid(f"shoe_{side}", shin, (0, -0.05, -0.4), (1, 1, 1), shoes_mat, "body", shoe_mesh)

    torso = empty("torso", hips, (0, 0, 0.08), "bone")
    solid("chest", torso, (0, -0.01, 0.22), (1.05, 0.72, 0.95), skin, "body", lambda bm: uv_sphere(bm, 0.12, 24, 16))
    solid("neck", torso, (0, 0, 0.41), (1, 1, 1), skin, "body", lambda bm: put_cone(bm, 0.082, 0.064, 0.14, (0, 0, 0), 14))

    collar_mat = material("Collar", "#8d3a2a", 0.55)
    cuff_mat = material("Cuff", "#8d3a2a", 0.5)
    button = material("Button", "#241c18", 0.35)

    def garment(bm, style):
        # Fitted silhouette: wider shoulders, a waist, a hem, and seams. No cones as hair.
        put_cone(bm, 0.172, 0.118, 0.16, (0, -0.01, 0.16), 22)
        put_cone(bm, 0.118, 0.156, 0.15, (0, -0.012, 0.005), 22)
        put_cone(bm, 0.168, 0.168, 0.02, (0, -0.012, -0.055), 22)
        put_box(bm, 0.32, 0.13, 0.04, (0, -0.02, 0.24))
        put_box(bm, 0.016, 0.02, 0.3, (0, -0.162, 0.08))
        put_box(bm, 0.012, 0.016, 0.3, (-0.128, -0.01, 0.07))
        put_box(bm, 0.012, 0.016, 0.3, (0.128, -0.01, 0.07))
        put_box(bm, 0.15, 0.016, 0.012, (-0.1, -0.03, 0.25))
        put_box(bm, 0.15, 0.016, 0.012, (0.1, -0.03, 0.25))
        if style == "wrap":
            put_box(bm, 0.1, 0.018, 0.26, (0.03, -0.172, 0.08))

    def collar_mesh(bm, style):
        if style == "tee":
            put_cone(bm, 0.078, 0.086, 0.03, (0, -0.02, 0.3), 16)
            return
        put_cone(bm, 0.07, 0.086, 0.045, (0, -0.025, 0.325), 16)
        put_box(bm, 0.062, 0.016, 0.07, (-0.048, -0.175, 0.3))
        put_box(bm, 0.062, 0.016, 0.07, (0.048, -0.175, 0.3))
        if style == "wrap":
            put_box(bm, 0.09, 0.016, 0.045, (0.01, -0.185, 0.29))

    def sleeve_upper(bm, radius, length):
        put_sphere(bm, radius * 1.05, (0, 0, -0.015), 12, 8)
        put_cone(bm, radius * 1.16, radius * 1.16, 0.02, (0, 0, -0.05), 14)
        put_cone(bm, radius, radius * 0.86, length, (0, 0, -length * 0.55), 14)

    def fore_sleeve(bm, radius):
        put_cone(bm, radius * 0.92, radius * 0.78, 0.15, (0, 0, -0.07), 14)

    def cuff_mesh(bm, radius):
        put_cone(bm, radius * 1.28, radius * 1.08, 0.034, (0, 0, 0), 14)

    for style in ("tee", "collar", "wrap"):
        solid(f"clothes_{style}", torso, (0, 0, 0), (1, 1, 1), top, "clothes", lambda bm, style=style: garment(bm, style), hearth_clothes=style)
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
            for i, height in enumerate((0.2, 0.12, 0.04)):
                solid(
                    f"clothes_{style}_button_{i}",
                    torso,
                    (0, -0.172, height),
                    (1, 1, 1),
                    button,
                    "clothes",
                    lambda bm: uv_sphere(bm, 0.012, 8, 6),
                    hearth_clothes=style,
                )

    def arm(side, x):
        upper = limb(f"arm_{side}", torso, (x, 0, 0.32), 0.26, 0.045, skin, 0.03 if side == "r" else -0.03)
        fore = limb(f"fore_{side}", upper, (0, 0, -0.26), 0.24, 0.038, skin, 0.02 if side == "r" else -0.02)
        sign = 1 if side == "r" else -1

        def build_hand(bm, sign=sign):
            put_box(bm, 0.052, 0.016, 0.028, (0, -0.004, -0.006))
            for x in (-0.015, -0.005, 0.005, 0.015):
                put_box(bm, 0.009, 0.01, 0.02, (x, -0.005, -0.026))
            put_box(bm, 0.014, 0.01, 0.012, (sign * 0.028, -0.006, -0.004))

        solid(f"hand_{side}", fore, (0, 0, -0.27), (1, 1, 1), skin, "body", build_hand)
        for style, radius, length, long in (("tee", 0.058, 0.17, False), ("collar", 0.06, 0.2, True), ("wrap", 0.062, 0.2, True)):
            solid(
                f"clothes_{style}_sleeve_{side}",
                upper,
                (0, 0, 0),
                (1, 1, 1),
                top,
                "clothes",
                lambda bm, radius=radius, length=length: sleeve_upper(bm, radius, length),
                hearth_clothes=style,
            )
            if long:
                solid(
                    f"clothes_{style}_fore_{side}",
                    fore,
                    (0, 0, 0),
                    (1, 1, 1),
                    top,
                    "clothes",
                    lambda bm, radius=radius: fore_sleeve(bm, radius),
                    hearth_clothes=style,
                )
                solid(
                    f"clothes_{style}_cuff_{side}",
                    fore,
                    (0, 0, -0.17),
                    (1, 1, 1),
                    cuff_mat,
                    "clothes",
                    lambda bm, radius=radius: cuff_mesh(bm, radius),
                    hearth_clothes=style,
                )
            else:
                solid(
                    f"clothes_{style}_cuff_{side}",
                    upper,
                    (0, 0, -length * 0.85),
                    (1, 1, 1),
                    cuff_mat,
                    "clothes",
                    lambda bm, radius=radius: cuff_mesh(bm, radius),
                    hearth_clothes=style,
                )
        return upper

    arm("l", -0.22)
    arm("r", 0.22)

    head = empty("head", torso, (0, 0, 0.52), "bone")
    solid("skull", head, (0, 0, 0.02), (1, 1, 1), skin, "body", sculpt_head)
    for side, x in (("l", -0.115), ("r", 0.115)):
        ear = solid(f"ear_{side}", head, (x, 0.0, -0.01), (0.45, 0.55, 0.9), skin, "body", lambda bm: uv_sphere(bm, 0.042, 12, 10))
        ear.scale = (0.45, 0.55, 0.9)
    def eye(side, x):
        # The ball sits in the socket. -Y is the face, so a less-negative Y is deeper.
        pivot = empty(f"eye_{side}", head, (x, -0.088, 0.034), "bone")
        ball = solid(f"eye_white_{side}", pivot, (0, 0.002, 0), (1.15, 0.7, 0.95), white, "face", lambda bm: uv_sphere(bm, 0.038, 16, 12))
        ball.scale = (1.15, 0.7, 0.95)
        iris = solid(f"iris_{side}", pivot, (0, -0.016, 0), (1, 1, 1), eye_mat, "face", lambda bm: uv_sphere(bm, 0.018, 12, 10))
        solid(f"pupil_{side}", iris, (0, -0.01, 0), (1, 1, 1), brow_mat, "face", lambda bm: uv_sphere(bm, 0.008, 8, 6))
        solid(f"catch_{side}", iris, (0.005, -0.012, 0.005), (1, 1, 1), catch, "face", lambda bm: uv_sphere(bm, 0.0045, 6, 4))
        lid = solid(f"lid_{side}", pivot, (0, -0.004, 0.032), (0.092, 0.018, 0.016), skin, "face")
        lid.rotation_euler[0] = -0.5
        lash = solid(f"lash_{side}", pivot, (0, -0.016, 0.03), (0.086, 0.01, 0.012), brow_mat, "face")
        lash.rotation_euler[0] = 0.35
        return pivot

    eye("l", -0.048)
    eye("r", 0.048)

    def nose_mesh(bm, bridge, tip, length):
        put_box(bm, bridge, 0.016, length, (0, -0.008, 0.012))
        put_sphere(bm, tip, (0, -0.024, -0.004), 12, 8)
        put_sphere(bm, tip * 0.42, (-bridge * 0.95, -0.016, -0.008), 8, 6)
        put_sphere(bm, tip * 0.42, (bridge * 0.95, -0.016, -0.008), 8, 6)

    def mouth_mesh(bm, width, thick):
        put_box(bm, width, 0.012, thick, (0, -0.004, 0.006))
        put_box(bm, width * 0.92, 0.012, thick * 1.15, (0, -0.001, -0.008))

    def face(shape):
        group = empty(f"face_{shape}", head, (0, 0, 0), "face", hearth_face=shape)
        if shape == "round":
            nose = (0.018, 0.02, 0.04)
            mouth = (0.055, 0.013)
            brow_z = 0.062
            for side, x in (("l", -0.07), ("r", 0.07)):
                solid(f"face_round_cheek_{side}", group, (x, -0.1, -0.02), (1, 0.7, 0.8), skin, "face", lambda bm: uv_sphere(bm, 0.028, 10, 8), hearth_face=shape)
                brow = solid(f"face_round_brow_{side}", group, (x * 0.7, -0.162, brow_z), (0.055, 0.012, 0.012), brow_mat, "face", hearth_face=shape)
                brow.rotation_euler[1] = 0.2 if side == "l" else -0.2
        elif shape == "soft":
            nose = (0.016, 0.018, 0.042)
            mouth = (0.05, 0.012)
            for side, x in (("l", -0.062), ("r", 0.062)):
                brow = solid(f"face_soft_brow_{side}", group, (x, -0.164, 0.064), (0.06, 0.012, 0.012), brow_mat, "face", hearth_face=shape)
                brow.rotation_euler[1] = 0.08 if side == "l" else -0.08
        else:
            nose = (0.011, 0.014, 0.055)
            mouth = (0.038, 0.008)
            solid("face_angular_jaw", group, (0, -0.05, -0.075), (1.15, 0.55, 0.6), skin, "face", lambda bm: uv_sphere(bm, 0.045, 12, 8), hearth_face=shape)
            for side, x in (("l", -0.05), ("r", 0.05)):
                brow = solid(f"face_angular_brow_{side}", group, (x, -0.166, 0.066), (0.052, 0.01, 0.01), brow_mat, "face", hearth_face=shape)
                brow.rotation_euler[1] = -0.4 if side == "l" else 0.4
        solid(
            f"face_{shape}_nose",
            group,
            (0, -0.158, 0.012),
            (1, 1, 1),
            skin,
            "face",
            lambda bm, nose=nose: nose_mesh(bm, *nose),
            hearth_face=shape,
        )
        solid(
            f"face_{shape}_mouth",
            group,
            (0, -0.168, -0.048),
            (1, 1, 1),
            lip,
            "face",
            lambda bm, mouth=mouth: mouth_mesh(bm, *mouth),
            hearth_face=shape,
        )
        solid(
            f"face_{shape}_line",
            group,
            (0, -0.176, -0.05),
            (mouth[0] * 0.72, 0.008, 0.005),
            brow_mat,
            "face",
            hearth_face=shape,
        )
        return group

    face("round")
    face("soft")
    face("angular")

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



def _cube(bm, x, z, sx, sz, h, base):
    put_box(bm, max(sx, 0.02), max(sz, 0.02), max(h, 0.02), (x, -z, base + h * 0.5))


def windowed_wall(wall: dict, mat, glass, trim, parent, index: int, inside=None):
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
        _cube(bm, wall["x"], wall["z"], wall["sx"], wall["sz"], sill, 0)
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
        frame = 0.07
        proud = 0.035
        for center in centers:
            x, z = world(center)
            px, pz = x + ox * proud, z + oz * proud
            if along:
                _cube(bm, px, pz, win_w + 0.16, thick + 0.06, frame, sill + win_h - frame * 0.15)
                _cube(bm, px, pz, win_w + 0.16, thick + 0.06, frame, sill - 0.015)
                for edge in (-win_w * 0.5, win_w * 0.5):
                    ex, ez = world(center + edge)
                    _cube(bm, ex + ox * proud, ez + oz * proud, frame, thick + 0.06, win_h, sill)
                _cube(bm, px, pz, 0.04, thick + 0.05, win_h * 0.82, sill + 0.08)
                _cube(bm, px, pz, win_w * 0.78, thick + 0.05, 0.04, sill + win_h * 0.45)
                _cube(bm, x + ox * 0.09, z + oz * 0.09, win_w + 0.2, 0.12, 0.05, sill - 0.01)
            else:
                _cube(bm, px, pz, thick + 0.06, win_w + 0.16, frame, sill + win_h - frame * 0.15)
                _cube(bm, px, pz, thick + 0.06, win_w + 0.16, frame, sill - 0.015)
                for edge in (-win_w * 0.5, win_w * 0.5):
                    ex, ez = world(center + edge)
                    _cube(bm, ex + ox * proud, ez + oz * proud, thick + 0.06, frame, win_h, sill)
                _cube(bm, px, pz, thick + 0.05, 0.04, win_h * 0.82, sill + 0.08)
                _cube(bm, px, pz, thick + 0.05, win_w * 0.78, 0.04, sill + win_h * 0.45)
                _cube(bm, x + ox * 0.09, z + oz * 0.09, 0.12, win_w + 0.2, 0.05, sill - 0.01)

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

    first = emit("solid", plaster, mat)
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
            _cube(bm, ix, iz, sx0, sz0, sill, 0)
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


def interior_skin(wall: dict, inside, parent, index: int):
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
        2.48,
        0,
        inside,
        parent,
        "wall",
        hearth_structure=wall["structure"],
        hearth_facing=wall["facing"],
        hearth_exterior=1,
    )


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


def house_trim(spec: dict, parent, trim, roof_mat):
    cx = (spec["minX"] + spec["maxX"]) * 0.5
    cz = (spec["minZ"] + spec["maxZ"]) * 0.5
    sx = spec["maxX"] - spec["minX"] + 0.18
    sz = spec["maxZ"] - spec["minZ"] + 0.18
    stone = material(f"Stone_{spec['id']}", "#8d7b6c", 0.84)
    box_obj(f"{spec['id']}_foundation", cx, cz, sx, sz, 0.18, 0, stone, parent, "trim", hearth_structure=spec["id"])
    eave = 2.58
    skinned_box(f"{spec['id']}_eave_s", cx, spec["minZ"] - 0.16, sx + 0.2, 0.18, 0.1, eave, roof_mat, parent, "roof", hearth_structure=spec["id"])
    skinned_box(f"{spec['id']}_eave_n", cx, spec["maxZ"] + 0.16, sx + 0.2, 0.18, 0.1, eave, roof_mat, parent, "roof", hearth_structure=spec["id"])
    skinned_box(f"{spec['id']}_eave_w", spec["minX"] - 0.16, cz, 0.18, sz + 0.2, 0.1, eave, roof_mat, parent, "roof", hearth_structure=spec["id"])
    skinned_box(f"{spec['id']}_eave_e", spec["maxX"] + 0.16, cz, 0.18, sz + 0.2, 0.1, eave, roof_mat, parent, "roof", hearth_structure=spec["id"])
    side = spec.get("doorSide", "s")
    step_z = spec["minZ"] - 0.45 if side == "s" else spec["maxZ"] + 0.45
    box_obj(f"{spec['id']}_step", spec["doorX"], step_z, 1.5, 0.7, 0.12, 0, stone, parent, "trim", hearth_structure=spec["id"])
    bed_z = spec["minZ"] - 1.15 if side == "s" else spec["maxZ"] + 1.15
    soil = material("Soil", "#6b4a32", 0.9)
    bloom = material(f"Bloom_{spec['id']}", spec["roof"], 0.55)
    for sign, dx in (("l", -2.2), ("r", 2.2)):
        box_obj(f"{spec['id']}_bed_{sign}", spec["doorX"] + dx, bed_z, 1.1, 0.45, 0.16, 0.02, soil, parent, "trim", hearth_structure=spec["id"])
        box_obj(f"{spec['id']}_bloom_{sign}", spec["doorX"] + dx, bed_z, 0.9, 0.28, 0.22, 0.16, bloom, parent, "trim", hearth_structure=spec["id"])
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
            parent,
            "wall",
            hearth_structure=spec["id"],
            hearth_facing=facing,
            hearth_exterior=1,
        )
    for i, (x, z) in enumerate(
        ((spec["minX"], spec["minZ"]), (spec["minX"], spec["maxZ"]), (spec["maxX"], spec["minZ"]), (spec["maxX"], spec["maxZ"]))
    ):
        box_obj(f"{spec['id']}_corner_{i}", x, z, 0.14, 0.14, 2.7, 0, trim, parent, "trim", hearth_structure=spec["id"])
    add_baseboards(spec, parent)


def street_edges(parent):
    concrete = material("Curb", "#cfc6ba", 0.78)
    for name, z in (("south", -9.55), ("north", -3.02)):
        box_obj(f"curb_{name}", 1, z, 86, 0.16, 0.14, 0, concrete, parent, "trim", hearth_structure="cinder-street")



def build_roof(spec: dict, parent, mat, gable_mat=None):
    shape = spec.get("roofShape", "gable")
    overhang = 0.48
    base = 2.48 if shape == "aframe" else 2.64
    rise = float(spec.get("rise", 1.3))
    hx0, hx1 = spec["minX"] - overhang, spec["maxX"] + overhang
    z0, z1 = spec["minZ"] - overhang, spec["maxZ"] + overhang
    depth = z1 - z0
    mid = (z0 + z1) * 0.5

    def build(bm):
        def v(x, z, h):
            return bm.verts.new((x, -z, h))

        if shape in ("hip", "jerkin"):
            inset = 0.9 if shape == "jerkin" else min(hx1 - hx0, depth) * 0.28
            sw, nw, ne, se = v(hx0, z0, base), v(hx0, z1, base), v(hx1, z1, base), v(hx1, z0, base)
            r0, r1 = v(hx0 + inset, mid, base + rise), v(hx1 - inset, mid, base + rise)
            bm.faces.new((sw, se, r1, r0))
            bm.faces.new((nw, r0, r1, ne))
            bm.faces.new((sw, r0, nw))
            bm.faces.new((se, ne, r1))
        elif shape == "gambrel":
            profile = [
                (z0, base),
                (z0 + depth * 0.22, base + rise * 0.58),
                (mid, base + rise),
                (z1 - depth * 0.22, base + rise * 0.58),
                (z1, base),
            ]
            west = [v(hx0, z, h) for z, h in profile]
            east = [v(hx1, z, h) for z, h in profile]
            for i in range(4):
                bm.faces.new((west[i], west[i + 1], east[i + 1], east[i]))
            bm.faces.new(tuple(west))
            bm.faces.new(tuple(reversed(east)))
        else:
            ridge_z = z0 + depth * (0.28 if shape == "saltbox" else 0.5)
            sw, nw, ne, se = v(hx0, z0, base), v(hx0, z1, base), v(hx1, z1, base), v(hx1, z0, base)
            rw, re = v(hx0, ridge_z, base + rise), v(hx1, ridge_z, base + rise)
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
    if shape in ("gable", "saltbox", "aframe", "gambrel"):
        ridge_z = mid if shape != "saltbox" else z0 + depth * 0.28
        skinned_box(
            f"{spec['id']}_ridge",
            (hx0 + hx1) * 0.5,
            ridge_z,
            (hx1 - hx0) * 0.92,
            0.18,
            0.1,
            base + rise - 0.02,
            mat,
            parent,
            "roof",
            hearth_structure=spec["id"],
        )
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


YARD_LEAF = ("#3c6b38", "#4e7c40", "#2d6244", "#6a8f3e")
YARD_BLOOM = ("#d45368", "#e2b03a", "#f4f1e8", "#7c4ea8", "#e07a32")


def yard_shrub(name, parent, x, z, height, leaf_i, flower_i, structure):
    """A cone cluster, not a sphere. Visual only, so it does not enter the navmesh."""
    leaf = material(f"YardLeaf_{leaf_i % len(YARD_LEAF)}", YARD_LEAF[leaf_i % len(YARD_LEAF)], 0.62)
    root = empty(name, parent, (x, -z, 0), "dressing", hearth_structure=structure)

    def foliage(bm, height=height):
        put_cone(bm, height * 0.36, height * 0.08, height * 0.62, (0, 0, height * 0.4), 8)
        put_cone(bm, height * 0.24, height * 0.05, height * 0.42, (height * 0.18, 0.03, height * 0.55), 7)
        put_cone(bm, height * 0.22, height * 0.04, height * 0.4, (-height * 0.16, -0.04, height * 0.48), 7)

    mesh = new_mesh(name + "_leaf", foliage)
    assign(mesh, leaf)
    mark(mesh, "dressing", hearth_structure=structure)
    mesh.parent = root
    link(mesh)
    if flower_i is None:
        return root
    bloom = material(f"YardBloom_{flower_i % len(YARD_BLOOM)}", YARD_BLOOM[flower_i % len(YARD_BLOOM)], 0.48)

    def flowers(bm, height=height):
        for dx, dy, dz in ((0.0, -0.04, 0.78), (0.16, 0.05, 0.64), (-0.14, 0.02, 0.6), (0.04, 0.1, 0.7)):
            put_cone(bm, 0.05, 0.012, 0.08, (dx * height, dy, dz * height), 6)

    blooms = new_mesh(name + "_bloom", flowers)
    assign(blooms, bloom)
    mark(blooms, "dressing", hearth_structure=structure)
    blooms.parent = root
    link(blooms)
    return root


def plant_yard(spec, parent) -> None:
    if spec.get("kind") != "house" or spec.get("doorX") is None:
        return
    sign = -1.0 if spec.get("doorSide", "s") == "s" else 1.0
    front = spec["minZ"] if sign < 0 else spec["maxZ"]
    span = spec["maxX"] - spec["minX"]
    placed = 0
    for index, (t, height) in enumerate(((0.07, 0.78), (0.18, 0.5), (0.82, 0.58), (0.94, 0.86))):
        x = spec["minX"] + span * t
        if abs(x - spec["doorX"]) < 1.5:
            continue
        yard_shrub(
            f"{spec['id']}_shrub_{placed}",
            parent,
            x,
            front + sign * 1.05,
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
        floor_h = 0.08
        top = spec["floorTop"]
        floor_sx = spec["maxX"] - spec["minX"] - 0.28
        floor_sz = spec["maxZ"] - spec["minZ"] - 0.28

        def lay_floor(bm, floor_sx=floor_sx, floor_sz=floor_sz, floor_h=floor_h):
            put_box(bm, floor_sx, floor_sz, floor_h, (0, 0, 0))
            layer = bm.loops.layers.uv.new("UVMap")
            for face in bm.faces:
                for loop in face.loops:
                    loop[layer].uv = (loop.vert.co.x * 0.45, loop.vert.co.y * 0.45)

        floor = new_mesh(f"{spec['id']}_floor", lay_floor)
        floor.location = ((spec["minX"] + spec["maxX"]) * 0.5, -((spec["minZ"] + spec["maxZ"]) * 0.5), top - floor_h * 0.5)
        assign(floor, floor_mat)
        mark(floor, "floor", hearth_structure=spec["id"])
        floor.parent = parent
        link(floor)
        for index, wall in enumerate(house_walls(spec)):
            mat = hedge if wall["surface"] == "hedge" else plaster
            kind = "hedge" if wall["surface"] == "hedge" else "wall"
            if wall["surface"] == "hedge":
                picket_span(wall, parent, hedge, index)
            elif wall["window"] and wall["surface"] == "plaster":
                windowed_wall(wall, mat, glass, trim, parent, index, inside if wall["exterior"] else None)
            else:
                wall_mat = inside if wall["surface"] == "plaster" and not wall["exterior"] else mat
                skinned_box(
                    f"{spec['id']}_wall_{wall['facing']}_{index}",
                    wall["x"],
                    wall["z"],
                    wall["sx"],
                    wall["sz"],
                    wall["h"],
                    0,
                    wall_mat,
                    parent,
                    kind,
                    hearth_structure=spec["id"],
                    hearth_facing=wall["facing"],
                    hearth_exterior=1 if wall["exterior"] else 0,
                )
                if wall["exterior"] and wall["surface"] == "plaster":
                    interior_skin(wall, inside, parent, index)
            if wall["surface"] == "plaster" and wall["exterior"]:
                cap_x = wall["sx"] + (0.1 if wall["sx"] >= wall["sz"] else 0.04)
                cap_z = wall["sz"] + (0.1 if wall["sz"] > wall["sx"] else 0.04)
                box_obj(
                    f"{spec['id']}_coping_{index}",
                    wall["x"],
                    wall["z"],
                    cap_x,
                    cap_z,
                    0.07,
                    wall["h"] - 0.02,
                    trim,
                    parent,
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
                parent,
                "ceiling",
                hearth_structure=spec["id"],
            )
            build_roof(spec, parent, roof_mat, plaster)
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
            if spec["id"] in ("ash-house", "cedar-house"):
                box_obj(
                    f"{spec['id']}_chimney",
                    spec["maxX"] - 1.6,
                    (spec["minZ"] + spec["maxZ"]) * 0.5,
                    0.46,
                    0.46,
                    0.9,
                    3.3,
                    material(f"Chimney_{spec['id']}", "#6e5348", 0.8),
                    parent,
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
                    3.15,
                    plaster,
                    parent,
                    "roof",
                    hearth_structure=spec["id"],
                )
            plant_yard(spec, parent)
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
    part("ash_plant_pot", ash, (15.15, -6.9, 0.2), (1, 1, 1), material("Pot", "#a15a3c", 0.6), lambda bm: put_cone(bm, 0.12, 0.09, 0.16, (0, 0, 0), 10))
    part("ash_plant", ash, (15.15, -6.9, 0.42), (0.22, 0.22, 0.28), material("Houseplant", "#3f6b45", 0.6), lambda bm: uv_sphere(bm, 1, 10, 8))
    # Doorway from the south room into the north room. The opening is the gap already in that wall.
    jamb = material("Jamb", "#f7f3ec", 0.55)
    for edge in (9.06, 10.94):
        box_obj("ash_jamb_" + str(edge), edge, 8.15, 0.1, 0.28, 2.16, 0, jamb, ash, "trim", hearth_structure="ash-house")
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
