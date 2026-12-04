"""Shared mesh, material, and catalog helpers for Hearth living-room props.

Original geometry only. Run through Blender, not a system Python.
"""

from __future__ import annotations

import array
import math
import os

import bmesh
import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", "..", "..", ".."))
OUT_DIR = os.path.join(ROOT, "public", "models", "props", "living")
BLEND_PATH = os.path.join(HERE, "living.blend")

_IMAGES: dict[str, bpy.types.Image] = {}
_MATERIALS: dict[str, bpy.types.Material] = {}


def fresh() -> None:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0
    scene.tool_settings.use_mesh_automerge = False


def hex_rgba(value: str, alpha: float = 1.0) -> tuple[float, float, float, float]:
    value = value.lstrip("#")
    rgb = tuple(int(value[i : i + 2], 16) / 255.0 for i in (0, 2, 4))
    return (rgb[0], rgb[1], rgb[2], alpha)


def _clamp(value: float) -> float:
    return max(0.0, min(1.0, value))


def _image(name: str, width: int, height: int, pixels, colorspace: str) -> bpy.types.Image:
    image = bpy.data.images.new(name, width=width, height=height, alpha=False, float_buffer=False)
    image.pixels.foreach_set(pixels)
    image.pack()
    try:
        image.colorspace_settings.name = colorspace
    except TypeError:
        pass
    _IMAGES[name] = image
    return image


def _fill(width: int, height: int, fn) -> array.array:
    buf = array.array("f", [0.0]) * (width * height * 4)
    for y in range(height):
        for x in range(width):
            r, g, b = fn(x, y)
            i = (y * width + x) * 4
            buf[i] = _clamp(r)
            buf[i + 1] = _clamp(g)
            buf[i + 2] = _clamp(b)
            buf[i + 3] = 1.0
    return buf


def _link_color(mat: bpy.types.Material, image: bpy.types.Image, normal: bpy.types.Image | None = None, strength: float = 0.45) -> None:
    tree = mat.node_tree
    bsdf = tree.nodes.get("Principled BSDF")
    tex = tree.nodes.new("ShaderNodeTexImage")
    tex.image = image
    tex.interpolation = "Linear"
    tex.projection = "FLAT"
    tex.extension = "REPEAT"
    tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    if normal is None:
        return
    ntex = tree.nodes.new("ShaderNodeTexImage")
    ntex.image = normal
    ntex.interpolation = "Linear"
    ntex.extension = "REPEAT"
    normal_node = tree.nodes.new("ShaderNodeNormalMap")
    normal_node.inputs["Strength"].default_value = strength
    tree.links.new(ntex.outputs["Color"], normal_node.inputs["Color"])
    tree.links.new(normal_node.outputs["Normal"], bsdf.inputs["Normal"])


def _set(bsdf, names: tuple[str, ...], value) -> None:
    for name in names:
        sock = bsdf.inputs.get(name)
        if sock is not None:
            sock.default_value = value
            return


def pbr(
    name: str,
    color: str,
    roughness: float = 0.55,
    metallic: float = 0.0,
    emission: str | None = None,
    emission_strength: float = 0.0,
    specular: float = 0.4,
) -> bpy.types.Material:
    if name in _MATERIALS:
        return _MATERIALS[name]
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    mat.diffuse_color = hex_rgba(color)
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    _set(bsdf, ("Base Color",), hex_rgba(color))
    _set(bsdf, ("Roughness",), roughness)
    _set(bsdf, ("Metallic",), metallic)
    _set(bsdf, ("Specular IOR Level", "Specular"), specular)
    if emission:
        _set(bsdf, ("Emission Color", "Emission"), hex_rgba(emission))
        _set(bsdf, ("Emission Strength",), emission_strength)
    _MATERIALS[name] = mat
    return mat


def _weave_height(x: int, y: int) -> float:
    cell = 4
    warp = (x // cell) % 2 == 0
    weft = (y // cell) % 2 == 0
    thread = 0.65 if warp != weft else 0.35
    if x % cell == 0 or y % cell == 0:
        thread *= 0.55
    return thread


def _ensure_weave_normal() -> bpy.types.Image:
    key = "living_weave_normal"
    if key in _IMAGES:
        return _IMAGES[key]
    size = 96
    height = [[_weave_height(x, y) for x in range(size)] for y in range(size)]
    buf = array.array("f", [0.0]) * (size * size * 4)
    for y in range(size):
        for x in range(size):
            hl = height[y][(x - 1) % size]
            hr = height[y][(x + 1) % size]
            hd = height[(y - 1) % size][x]
            hu = height[(y + 1) % size][x]
            nx, ny, nz = (hl - hr) * 1.4, (hd - hu) * 1.4, 1.0
            length = math.sqrt(nx * nx + ny * ny + nz * nz) or 1.0
            i = (y * size + x) * 4
            buf[i] = nx / length * 0.5 + 0.5
            buf[i + 1] = ny / length * 0.5 + 0.5
            buf[i + 2] = nz / length * 0.5 + 0.5
            buf[i + 3] = 1.0
    return _image(key, size, size, buf, "Non-Color")


def fabric(name: str, color: str, roughness: float = 0.78) -> bpy.types.Material:
    if name in _MATERIALS:
        return _MATERIALS[name]
    tint = hex_rgba(color)

    def pixel(x: int, y: int) -> tuple[float, float, float]:
        h = _weave_height(x, y)
        v = 0.93 + 0.07 * h
        speck = 0.015 * math.sin(x * 0.73 + y * 0.41)
        return (tint[0] * (v + speck), tint[1] * (v + speck), tint[2] * (v + speck))

    image = _image(name + "_tex", 96, 96, _fill(96, 96, pixel), "sRGB")
    mat = pbr(name, color, roughness=roughness, metallic=0.0, specular=0.28)
    _link_color(mat, image, _ensure_weave_normal(), 0.35)
    return mat


def wood(name: str, tone: str = "walnut") -> bpy.types.Material:
    if name in _MATERIALS:
        return _MATERIALS[name]
    colors = {
        "walnut": "#6B422C",
        "oak": "#C49262",
        "deep": "#4A2E22",
    }
    tint = hex_rgba(colors.get(tone, tone))

    def pixel(x: int, y: int) -> tuple[float, float, float]:
        line = math.sin(y * 0.62 + math.sin(x * 0.05) * 0.8)
        pore = math.sin(x * 0.22 + y * 1.8)
        ray = 0.9 if (y + int(math.sin(x * 0.04) * 6)) % 29 == 0 else 1.0
        v = (0.93 + 0.05 * line + 0.025 * pore) * ray
        return (tint[0] * v, tint[1] * v, tint[2] * v)

    image = _image(name + "_tex", 256, 256, _fill(256, 256, pixel), "sRGB")
    mat = pbr(name, colors.get(tone, tone), roughness=0.46, metallic=0.0, specular=0.34)
    _link_color(mat, image, None)
    return mat


def metal(name: str = "brass") -> bpy.types.Material:
    return pbr(name, "#E0B85C", roughness=0.28, metallic=1.0, specular=0.5)


def ceramic(name: str, color: str, roughness: float = 0.22) -> bpy.types.Material:
    if name in _MATERIALS:
        return _MATERIALS[name]
    tint = hex_rgba(color)

    def pixel(x: int, y: int) -> tuple[float, float, float]:
        speck = 0.02 * math.sin(x * 1.7 + y * 0.4) * math.cos(y * 1.3)
        v = 0.97 + speck
        return (tint[0] * v, tint[1] * v, tint[2] * v)

    image = _image(name + "_tex", 128, 128, _fill(128, 128, pixel), "sRGB")
    mat = pbr(name, color, roughness=roughness, metallic=0.0, specular=0.48)
    _link_color(mat, image, None)
    return mat


def stone(name: str, color: str) -> bpy.types.Material:
    if name in _MATERIALS:
        return _MATERIALS[name]
    tint = hex_rgba(color)

    def pixel(x: int, y: int) -> tuple[float, float, float]:
        vein = 0.6 * math.sin(x * 0.55 + y * 0.22) + 0.35 * math.sin(x * 1.1 - y * 0.48)
        v = 0.94 + 0.045 * vein
        pit = 0.9 if (x * 13 + y * 7) % 47 == 0 else 1.0
        return (tint[0] * v * pit, tint[1] * v * pit, tint[2] * v * pit)

    image = _image(name + "_tex", 160, 160, _fill(160, 160, pixel), "sRGB")
    mat = pbr(name, color, roughness=0.62, metallic=0.0, specular=0.3)
    _link_color(mat, image, None)
    return mat


def brick(name: str) -> bpy.types.Material:
    if name in _MATERIALS:
        return _MATERIALS[name]
    w = h = 192
    bw, bh, mortar = 28, 12, 2

    def pixel(x: int, y: int) -> tuple[float, float, float]:
        row = y // bh
        shift = (bw // 2) if row % 2 else 0
        lx = (x + shift) % bw
        ly = y % bh
        if lx < mortar or ly < mortar:
            return (0.78, 0.74, 0.68)
        brick_i = (x + shift) // bw + row * 17
        jitter = 0.85 + ((brick_i * 37) % 20) / 100.0
        return (0.62 * jitter, 0.32 * jitter, 0.24 * jitter)

    image = _image(name + "_tex", w, h, _fill(w, h, pixel), "sRGB")
    mat = pbr(name, "#8C4A3A", roughness=0.78, metallic=0.0, specular=0.22)
    _link_color(mat, image, None)
    return mat


def painted(name: str, color: str, roughness: float = 0.55) -> bpy.types.Material:
    return pbr(name, color, roughness=roughness, metallic=0.0, specular=0.32)


def new_image(name: str, width: int, height: int, fn, colorspace: str = "sRGB") -> bpy.types.Image:
    return _image(name, width, height, _fill(width, height, fn), colorspace)


def textured(
    name: str,
    color: str,
    image: bpy.types.Image,
    roughness: float = 0.55,
    metallic: float = 0.0,
    emission: str | None = None,
    emission_strength: float = 0.0,
    specular: float = 0.35,
) -> bpy.types.Material:
    if name in _MATERIALS:
        return _MATERIALS[name]
    mat = pbr(name, color, roughness=roughness, metallic=metallic, emission=emission, emission_strength=emission_strength, specular=specular)
    _link_color(mat, image, None)
    return mat


def link(obj: bpy.types.Object) -> bpy.types.Object:
    bpy.context.scene.collection.objects.link(obj)
    return obj


def to_object(name: str, bm: bmesh.types.BMesh, mat: bpy.types.Material | None) -> bpy.types.Object:
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    mesh = bpy.data.meshes.new(name + "_mesh")
    bm.to_mesh(mesh)
    bm.free()
    for poly in mesh.polygons:
        poly.use_smooth = True
    obj = bpy.data.objects.new(name, mesh)
    if mat is not None:
        obj.data.materials.append(mat)
    return link(obj)


def _cube(sx: float, sy: float, sz: float) -> bmesh.types.BMesh:
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector((sx, sy, sz)), verts=list(bm.verts))
    return bm


def safe_bevel(bm: bmesh.types.BMesh, offset: float, segments: int = 2) -> None:
    if offset <= 1e-5:
        return
    edges = list(bm.edges)
    if not edges:
        return
    try:
        bmesh.ops.bevel(
            bm,
            geom=edges,
            offset=offset,
            offset_type="OFFSET",
            segments=max(1, segments),
            profile=0.55,
            affect="EDGES",
            clamp_overlap=True,
        )
    except TypeError:
        bmesh.ops.bevel(bm, geom=edges, offset=offset, segments=max(1, segments), profile=0.55)


def _puff(bm: bmesh.types.BMesh, sx: float, sy: float, sz: float, crown: float) -> None:
    if crown <= 0:
        return
    hx, hy, hz = sx * 0.5, sy * 0.5, sz * 0.5
    for vert in bm.verts:
        nx = vert.co.x / hx if hx else 0.0
        ny = vert.co.y / hy if hy else 0.0
        nz = vert.co.z / hz if hz else 0.0
        radial = max(0.0, 1.0 - (nx * nx + ny * ny))
        if nz > 0.05:
            vert.co.z += crown * radial * nz
            vert.co.x *= 1.0 + 0.035 * radial * nz
            vert.co.y *= 1.0 + 0.035 * radial * nz
        side = 0.012 * crown / 0.03 * (1.0 - nz * nz)
        if abs(nx) > 0.2:
            vert.co.x += math.copysign(side, vert.co.x)
        if abs(ny) > 0.2:
            vert.co.y += math.copysign(side, vert.co.y)


def soft_box(
    name: str,
    size: tuple[float, float, float],
    mat: bpy.types.Material,
    bevel: float = 0.02,
    segments: int = 3,
    crown: float = 0.0,
) -> bpy.types.Object:
    sx, sy, sz = size
    limit = min(sx, sy, sz) * 0.45
    bm = _cube(sx, sy, sz)
    safe_bevel(bm, min(bevel, limit), segments)
    _puff(bm, sx, sy, sz, crown)
    return to_object(name, bm, mat)


def cylinder(
    name: str,
    radius: float,
    depth: float,
    mat: bpy.types.Material,
    verts: int = 28,
    radius_top: float | None = None,
) -> bpy.types.Object:
    bm = bmesh.new()
    bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=verts,
        radius1=radius,
        radius2=radius if radius_top is None else radius_top,
        depth=depth,
    )
    return to_object(name, bm, mat)


def sphere(name: str, radius: float, mat: bpy.types.Material, u: int = 24, v: int = 16) -> bpy.types.Object:
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=radius)
    return to_object(name, bm, mat)


def lathe(name: str, profile: list[tuple[float, float]], mat: bpy.types.Material, segments: int = 40) -> bpy.types.Object:
    bm = bmesh.new()
    rings: list[list] = []
    for z, radius in profile:
        ring = []
        for i in range(segments):
            ang = i / segments * math.tau
            ring.append(bm.verts.new((math.cos(ang) * radius, math.sin(ang) * radius, z)))
        rings.append(ring)
    for i in range(len(rings) - 1):
        for j in range(segments):
            j2 = (j + 1) % segments
            bm.faces.new((rings[i][j], rings[i][j2], rings[i + 1][j2], rings[i + 1][j]))
    if profile[0][1] > 1e-4:
        bottom = bm.verts.new((0.0, 0.0, profile[0][0]))
        for j in range(segments):
            j2 = (j + 1) % segments
            bm.faces.new((bottom, rings[0][j2], rings[0][j]))
    if profile[-1][1] > 1e-4:
        top = bm.verts.new((0.0, 0.0, profile[-1][0]))
        for j in range(segments):
            j2 = (j + 1) % segments
            bm.faces.new((top, rings[-1][j], rings[-1][j2]))
    return to_object(name, bm, mat)


def tube(
    name: str,
    points: list[Vector],
    radius: float,
    mat: bpy.types.Material,
    sides: int = 8,
    cyclic: bool = False,
) -> bpy.types.Object | None:
    if len(points) < 2:
        return None
    bm = bmesh.new()
    count = len(points)
    rings = []
    for i, point in enumerate(points):
        if cyclic:
            prev_p = points[(i - 1) % count]
            next_p = points[(i + 1) % count]
        else:
            prev_p = points[max(0, i - 1)]
            next_p = points[min(count - 1, i + 1)]
        tangent = next_p - prev_p
        if tangent.length < 1e-8:
            tangent = Vector((0.0, 0.0, 1.0))
        tangent.normalize()
        up = Vector((0.0, 0.0, 1.0))
        if abs(tangent.dot(up)) > 0.92:
            up = Vector((0.0, 1.0, 0.0))
        side = tangent.cross(up).normalized()
        bitangent = tangent.cross(side).normalized()
        ring = []
        for s in range(sides):
            ang = s / sides * math.tau
            pos = point + (side * math.cos(ang) + bitangent * math.sin(ang)) * radius
            ring.append(bm.verts.new(pos))
        rings.append(ring)
    span = count if cyclic else count - 1
    for i in range(span):
        a = rings[i]
        b = rings[(i + 1) % count]
        for s in range(sides):
            s2 = (s + 1) % sides
            bm.faces.new((a[s], a[s2], b[s2], b[s]))
    if not cyclic:
        for ring, flip in ((rings[0], True), (rings[-1], False)):
            center = bm.verts.new(sum((v.co for v in ring), Vector()) / len(ring))
            for s in range(sides):
                s2 = (s + 1) % sides
                if flip:
                    bm.faces.new((center, ring[s2], ring[s]))
                else:
                    bm.faces.new((center, ring[s], ring[s2]))
    return to_object(name, bm, mat)


def rounded_rect_path(half_w: float, half_d: float, corner: float, z: float = 0.0, steps: int = 5) -> list[Vector]:
    corner = min(corner, half_w * 0.9, half_d * 0.9)
    centers = [
        (half_w - corner, half_d - corner, 0.0),
        (-(half_w - corner), half_d - corner, math.pi * 0.5),
        (-(half_w - corner), -(half_d - corner), math.pi),
        (half_w - corner, -(half_d - corner), math.pi * 1.5),
    ]
    pts: list[Vector] = []
    for cx, cy, a0 in centers:
        for s in range(steps):
            ang = a0 + (s / steps) * (math.pi * 0.5)
            pts.append(Vector((cx + math.cos(ang) * corner, cy + math.sin(ang) * corner, z)))
    return pts


def cord_rect(
    name: str,
    width: float,
    depth: float,
    radius: float,
    mat: bpy.types.Material,
    corner: float | None = None,
) -> bpy.types.Object | None:
    path = rounded_rect_path(width * 0.5, depth * 0.5, corner if corner is not None else radius * 6.0)
    return tube(name, path, radius, mat, sides=7, cyclic=True)


def put(obj: bpy.types.Object, loc=(0.0, 0.0, 0.0), rot=(0.0, 0.0, 0.0), scale=None) -> bpy.types.Object:
    obj.location = Vector(loc)
    obj.rotation_euler = rot
    if scale is not None:
        obj.scale = scale
    return obj


def _override(objs: list[bpy.types.Object]):
    for obj in bpy.context.view_layer.objects:
        obj.select_set(False)
    for obj in objs:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    return bpy.context.temp_override(active_object=objs[0], selected_editable_objects=objs)


def apply_transforms(obj: bpy.types.Object) -> None:
    if obj.type != "MESH":
        return
    with _override([obj]):
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)


def solidify(obj: bpy.types.Object, thickness: float) -> None:
    mod = obj.modifiers.new("Solidify", "SOLIDIFY")
    mod.thickness = thickness
    mod.offset = 0.0
    with _override([obj]):
        bpy.ops.object.modifier_apply(modifier=mod.name)


def box_uv(obj: bpy.types.Object, scale: float = 2.0) -> None:
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    layer = bm.loops.layers.uv.new("UVMap") if not bm.loops.layers.uv else bm.loops.layers.uv[0]
    for face in bm.faces:
        normal = face.normal
        for loop in face.loops:
            co = loop.vert.co
            ax, ay, az = abs(normal.x), abs(normal.y), abs(normal.z)
            if ax >= ay and ax >= az:
                loop[layer].uv = (co.y * scale, co.z * scale)
            elif ay >= ax and ay >= az:
                loop[layer].uv = (co.x * scale, co.z * scale)
            else:
                loop[layer].uv = (co.x * scale, co.y * scale)
    bm.to_mesh(mesh)
    bm.free()


def planar_uv(obj: bpy.types.Object, size_x: float, size_y: float) -> None:
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    layer = bm.loops.layers.uv.new("UVMap") if not bm.loops.layers.uv else bm.loops.layers.uv[0]
    for face in bm.faces:
        for loop in face.loops:
            co = loop.vert.co
            loop[layer].uv = (co.x / size_x + 0.5, co.y / size_y + 0.5)
    bm.to_mesh(mesh)
    bm.free()
    obj["uv_locked"] = 1


def _join(objs: list[bpy.types.Object]) -> bpy.types.Object:
    with _override(objs):
        bpy.ops.object.join()
    return bpy.context.view_layer.objects.active


def _recalc(obj: bpy.types.Object) -> None:
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=0.00015)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    for face in bm.faces:
        face.smooth = True
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()


def seat_on_floor(obj: bpy.types.Object) -> None:
    verts = obj.data.vertices
    if not verts:
        return
    xs = [v.co.x for v in verts]
    ys = [v.co.y for v in verts]
    zs = [v.co.z for v in verts]
    cx = (min(xs) + max(xs)) * 0.5
    cy = (min(ys) + max(ys)) * 0.5
    mz = min(zs)
    for vert in verts:
        vert.co.x -= cx
        vert.co.y -= cy
        vert.co.z -= mz
    obj.data.update()


def unite(name: str, parts: list[bpy.types.Object | None], uv_scale: float = 2.2) -> bpy.types.Object:
    meshes = [part for part in parts if part is not None and part.type == "MESH"]
    if not meshes:
        raise RuntimeError(f"{name} has no mesh")
    for part in meshes:
        apply_transforms(part)
        if not part.get("uv_locked"):
            box_uv(part, float(part.get("uv_scale", uv_scale)))
    obj = meshes[0] if len(meshes) == 1 else _join(meshes)
    obj.name = name
    obj.data.name = name
    _recalc(obj)
    seat_on_floor(obj)
    obj["hearth_status"] = "stylized"
    obj["hearth_kind"] = "prop"
    obj["hearth_room"] = "living"
    obj["hearth_piece"] = name
    return obj


def export_glb(obj: bpy.types.Object, filename: str) -> str:
    os.makedirs(OUT_DIR, exist_ok=True)
    path = os.path.join(OUT_DIR, filename)
    import addon_utils

    addon_utils.enable("io_scene_gltf2")
    with _override([obj]):
        kwargs = {
            "filepath": path,
            "export_format": "GLB",
            "use_selection": True,
            "export_apply": True,
            "export_extras": True,
            "export_yup": True,
            "export_materials": "EXPORT",
            "export_cameras": False,
            "export_lights": False,
            "export_normals": True,
            "export_texcoords": True,
            "export_image_format": "AUTO",
        }
        valid = {prop.identifier for prop in bpy.ops.export_scene.gltf.get_rna_type().properties}
        bpy.ops.export_scene.gltf(**{key: value for key, value in kwargs.items() if key in valid or key == "filepath"})
    return path


def bounds(obj: bpy.types.Object) -> tuple[Vector, Vector]:
    corners = [obj.matrix_world @ Vector(corner) for corner in obj.bound_box]
    low = Vector((min(c.x for c in corners), min(c.y for c in corners), min(c.z for c in corners)))
    high = Vector((max(c.x for c in corners), max(c.y for c in corners), max(c.z for c in corners)))
    return low, high


def _look_at(obj: bpy.types.Object, target: Vector) -> None:
    direction = target - obj.location
    obj.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()


def render_catalog(obj: bpy.types.Object, path: str, view: str = "hero") -> None:
    scene = bpy.context.scene
    low, high = bounds(obj)
    center = (low + high) * 0.5
    radius = max((high - low).length * 0.5, 0.18)
    directions = {
        "hero": Vector((0.78, -1.22, 0.64)),
        "high": Vector((0.42, -0.78, 1.45)),
        "front": Vector((0.18, -1.4, 0.48)),
        "tall": Vector((0.72, -1.28, 0.36)),
    }
    direction = directions.get(view, directions["hero"]).normalized()
    dist = radius / math.sin(math.radians(18.0)) * 1.08

    for existing in list(bpy.data.objects):
        existing.hide_render = existing.name != obj.name

    cam_data = bpy.data.cameras.new("CatalogCam")
    cam_data.lens = 58
    cam_data.clip_start = 0.01
    cam_data.clip_end = 80
    cam = bpy.data.objects.new("CatalogCam", cam_data)
    link(cam)
    cam.location = center + direction * dist
    _look_at(cam, center + Vector((0.0, 0.0, radius * 0.02)))
    scene.camera = cam
    cam.hide_render = False

    floor = soft_box("catalog_floor", (max(4.0, radius * 6), max(4.0, radius * 6), 0.02), painted("catalog_floor_mat", "#E8C9B0", 0.92), bevel=0.0, segments=1)
    floor.location = Vector((center.x, center.y, -0.012))
    apply_transforms(floor)
    floor.hide_render = False

    up = Vector((0.0, 0.0, 1.0))
    right = direction.cross(up).normalized()
    reach = max(radius * 3.2, 1.1)

    def area(name: str, pos: Vector, energy: float, color: str, size: float) -> None:
        data = bpy.data.lights.new(name, "AREA")
        data.energy = energy
        data.color = hex_rgba(color)[:3]
        data.shape = "RECTANGLE"
        data.size = size
        data.size_y = size * 0.7
        light = bpy.data.objects.new(name, data)
        link(light)
        light.location = pos
        _look_at(light, center)
        light.hide_render = False

    area("Key", center + direction * reach * 0.55 - right * reach * 0.55 + up * reach * 0.85, 36 * reach, "#FFE2C4", max(0.8, radius * 1.8))
    area("Fill", center + direction * reach * 0.45 + right * reach * 0.9 + up * reach * 0.3, 14 * reach, "#F7E2D2", max(1.0, radius * 2.4))
    area("Rim", center - direction * reach * 0.35 + up * reach * 0.95, 18 * reach, "#FFF1DE", max(0.45, radius * 0.9))

    world = bpy.data.worlds.new("CatalogWorld")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes["Background"]
    warm = hex_rgba("#F0D2B8")
    bg.inputs["Color"].default_value = warm
    bg.inputs["Strength"].default_value = 0.72

    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 16
    scene.cycles.use_adaptive_sampling = True
    scene.cycles.adaptive_threshold = 0.04
    scene.cycles.use_denoising = True
    scene.cycles.denoiser = "OPENIMAGEDENOISE"
    scene.cycles.max_bounces = 4
    scene.cycles.diffuse_bounces = 2
    scene.cycles.glossy_bounces = 2
    scene.cycles.transmission_bounces = 2
    scene.render.resolution_x = 720
    scene.render.resolution_y = 720
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = False
    scene.view_settings.view_transform = "Filmic"
    scene.view_settings.look = "Medium Contrast"
    scene.view_settings.exposure = 0.0
    scene.render.filepath = path
    scene.render.image_settings.file_format = "PNG"
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.render.render(write_still=True)

    for junk in (cam, floor):
        bpy.data.objects.remove(junk, do_unlink=True)
    for light in list(bpy.data.objects):
        if light.type == "LIGHT":
            bpy.data.objects.remove(light, do_unlink=True)


def mesh_stats(obj: bpy.types.Object) -> str:
    low, high = bounds(obj)
    size = high - low
    verts = len(obj.data.vertices)
    mats = [slot.name for slot in obj.data.materials if slot]
    return f"{obj.name}: verts={verts} size=({size.x:.2f},{size.y:.2f},{size.z:.2f}) mats={mats}"
