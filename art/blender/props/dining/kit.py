"""Mesh and material helpers for Hearth's Marlow dining set.

Original furniture, built in Blender. Nothing here is traced from another game.
Front is -Y. Z is up. Units are meters.
"""

from __future__ import annotations

import array
import math
import os

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector

STATUS = "stylized"
SET = "marlow"


def linear(channel: float) -> float:
    if channel <= 0.04045:
        return channel / 12.92
    return ((channel + 0.055) / 1.055) ** 2.4


def srgb(hex_color: str) -> tuple[float, float, float, float]:
    value = hex_color.lstrip("#")
    channels = [int(value[i : i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(linear(channel) for channel in channels) + (1.0,)


def fresh() -> None:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    world = bpy.data.worlds.new("Studio")
    scene.world = world


def link(obj: bpy.types.Object) -> bpy.types.Object:
    bpy.context.scene.collection.objects.link(obj)
    return obj


def mark(obj: bpy.types.Object) -> bpy.types.Object:
    obj["hearth_status"] = STATUS
    obj["hearth_kind"] = "dining"
    obj["hearth_set"] = SET
    return obj


def _image(name: str, width: int, height: int, paint, colorspace: str) -> bpy.types.Image:
    buf = array.array("f", [0.0]) * (width * height * 4)
    for py in range(height):
        for px in range(width):
            r, g, b = paint(px, py, width, height)
            i = (py * width + px) * 4
            buf[i] = r
            buf[i + 1] = g
            buf[i + 2] = b
            buf[i + 3] = 1.0
    image = bpy.data.images.new(name, width=width, height=height, alpha=False)
    image.pixels.foreach_set(buf)
    image.pack()
    image.colorspace_settings.name = colorspace
    return image


def _wood_buffers(name: str, base: str, dark: str):
    width = height = 256
    base_c = [int(base.lstrip("#")[i : i + 2], 16) / 255 for i in (0, 2, 4)]
    dark_c = [int(dark.lstrip("#")[i : i + 2], 16) / 255 for i in (0, 2, 4)]

    def color(px, py, w, h):
        u = px / w
        v = py / h
        warp = 0.04 * math.sin(u * 6.2 + 0.4) + 0.015 * math.sin(u * 14.0 + v * 2.0)
        ring = math.sin((u * 1.7 + warp) * math.tau)
        fine = math.sin((u * 7.5 + v * 0.35) * math.tau)
        pore = 0.95 if math.sin(px * 0.37 + py * 0.02) > 0.97 else 1.0
        shade = (0.96 + 0.05 * ring + 0.02 * fine) * pore
        return tuple(linear(min(1.0, base_c[k] * shade)) for k in range(3))

    def normal(px, py, w, h):
        u = px / w
        v = py / h
        warp = 0.04 * math.sin(u * 6.2 + 0.4)
        here = math.sin((u * 1.7 + warp) * math.tau)
        nxt = math.sin(((u + 1.0 / w) * 1.7 + warp) * math.tau)
        slope = (nxt - here) * 0.35
        nx, ny, nz = slope, 0.04 * math.sin(v * 12.0), 1.0
        length = math.sqrt(nx * nx + ny * ny + nz * nz) or 1.0
        return (nx / length * 0.5 + 0.5, ny / length * 0.5 + 0.5, nz / length * 0.5 + 0.5)

    return (
        _image(name + "_col", width, height, color, "sRGB"),
        _image(name + "_nrm", width, height, normal, "Non-Color"),
    )


def _weave(name: str, base: str):
    width = height = 128
    base_c = [int(base.lstrip("#")[i : i + 2], 16) / 255 for i in (0, 2, 4)]

    def color(px, py, w, h):
        warp = (px // 2) % 2
        weft = (py // 2) % 2
        thread = 0.97 + 0.045 * ((warp ^ weft) * 0.65 + warp * 0.35)
        fleck = 0.97 + 0.03 * math.sin(px * 0.7 + py * 0.2)
        shade = thread * fleck
        return tuple(linear(min(1.0, base_c[k] * shade)) for k in range(3))

    return _image(name + "_col", width, height, color, "sRGB")


def _bsdf(mat: bpy.types.Material):
    mat.use_nodes = True
    return mat.node_tree.nodes["Principled BSDF"]


def _principled(name: str, color: str, roughness: float, metallic: float = 0.0) -> bpy.types.Material:
    mat = bpy.data.materials.new(name)
    bsdf = _bsdf(mat)
    bsdf.inputs["Base Color"].default_value = srgb(color)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    return mat


def _textured(name: str, image: bpy.types.Image, roughness: float, normal: bpy.types.Image | None = None, metallic: float = 0.0) -> bpy.types.Material:
    mat = bpy.data.materials.new(name)
    bsdf = _bsdf(mat)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Base Color"].default_value = (1.0, 1.0, 1.0, 1.0)
    tree = mat.node_tree
    tex = tree.nodes.new("ShaderNodeTexImage")
    tex.image = image
    tex.extension = "REPEAT"
    tex.interpolation = "Linear"
    tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    if normal is not None:
        ntex = tree.nodes.new("ShaderNodeTexImage")
        ntex.image = normal
        ntex.extension = "REPEAT"
        nmap = tree.nodes.new("ShaderNodeNormalMap")
        nmap.inputs["Strength"].default_value = 0.28
        tree.links.new(ntex.outputs["Color"], nmap.inputs["Color"])
        tree.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


def _set(bsdf, key: str, value) -> None:
    if key in bsdf.inputs:
        bsdf.inputs[key].default_value = value


class Materials:
    def __init__(self) -> None:
        oak_c, oak_n = _wood_buffers("Oak", "#e2c096", "#c9a36c")
        walnut_c, walnut_n = _wood_buffers("Walnut", "#a67a4e", "#7a5433")
        self.oak = _textured("Oak", oak_c, 0.5, oak_n)
        self.walnut = _textured("Walnut", walnut_c, 0.48, walnut_n)
        linen_c = _weave("Linen", "#f3ecdf")
        sage_c = _weave("Sage", "#8ea184")
        clay_c = _weave("ClayCloth", "#c47862")
        self.linen = _textured("Linen", linen_c, 0.78)
        self.shade_cloth = _principled("ShadeCloth", "#f6efe4", 0.58)
        _set(_bsdf(self.shade_cloth), "Sheen Weight", 0.22)
        self.sage = _textured("Sage", sage_c, 0.78)
        self.clay = _textured("ClayCloth", clay_c, 0.76)
        for mat in (self.linen, self.sage, self.clay):
            _set(_bsdf(mat), "Sheen Weight", 0.18)
        self.brass = _principled("Brass", "#c89a4a", 0.32, 1.0)
        self.steel = _principled("WarmSteel", "#c3b4a2", 0.26, 0.92)
        self.ceramic = _principled("Ceramic", "#f6f1e7", 0.2)
        _set(_bsdf(self.ceramic), "Coat Weight", 0.35)
        self.clay_glaze = _principled("ClayGlaze", "#c46a4a", 0.22)
        _set(_bsdf(self.clay_glaze), "Coat Weight", 0.28)
        self.glass = _principled("Glass", "#f4f7f4", 0.04)
        _set(_bsdf(self.glass), "Transmission Weight", 1.0)
        _set(_bsdf(self.glass), "IOR", 1.45)
        self.amber = _principled("Amber", "#c47a32", 0.07)
        _set(_bsdf(self.amber), "Transmission Weight", 0.78)
        _set(_bsdf(self.amber), "IOR", 1.45)
        self.bottle = _principled("BottleGreen", "#2f6a45", 0.08)
        _set(_bsdf(self.bottle), "Transmission Weight", 0.62)
        _set(_bsdf(self.bottle), "IOR", 1.45)
        self.plaster = _principled("Plaster", "#f0e2cc", 0.7)
        self.interior = _principled("HutchInterior", "#e7cbb0", 0.72)
        self.leaf = _principled("Leaf", "#5d8a4e", 0.55)
        self.leaf_dark = _principled("LeafDark", "#3c6844", 0.58)
        self.petal = _principled("Petal", "#f4e4cf", 0.48)
        self.blush = _principled("Blush", "#e7b6ae", 0.48)
        self.rose = _principled("Rose", "#b85a62", 0.5)
        self.bloom = _principled("Bloom", "#d4a24e", 0.48)
        self.bread = _principled("Bread", "#d09848", 0.62)
        self.crust = _principled("Crust", "#a86a32", 0.7)
        self.candle = _principled("Candle", "#f4e7c8", 0.45)
        self.flame = _principled("Flame", "#ffb15a", 0.4)
        _set(_bsdf(self.flame), "Emission Color", srgb("#ffb15a"))
        _set(_bsdf(self.flame), "Emission Strength", 18.0)
        self.bulb = _principled("Bulb", "#ffe2c0", 0.3)
        _set(_bsdf(self.bulb), "Emission Color", srgb("#ffd2a0"))
        _set(_bsdf(self.bulb), "Emission Strength", 10.0)
        self.citrus = _principled("Citrus", "#e3943c", 0.42)
        self.lemon = _principled("Lemon", "#e6c15a", 0.4)
        self.cork = _principled("Cork", "#8d6a45", 0.7)
        self.tire = _principled("Tire", "#2a221c", 0.72)
        self.label = _principled("Label", "#f4ead4", 0.55)
        self.shadow = _principled("Paper", "#f3ecdf", 0.92)
        for mat in (self.leaf, self.leaf_dark, self.petal, self.blush, self.rose, self.linen, self.sage, self.clay, self.glass):
            mat.use_backface_culling = False


def uv_box(obj: bpy.types.Object, scale: float) -> None:
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    layer = bm.loops.layers.uv.new("UVMap")
    for face in bm.faces:
        normal = face.normal
        ax, ay, az = abs(normal.x), abs(normal.y), abs(normal.z)
        for loop in face.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                loop[layer].uv = (co.x * scale, co.y * scale)
            elif ax >= ay:
                loop[layer].uv = (co.y * scale, co.z * scale)
            else:
                loop[layer].uv = (co.x * scale, co.z * scale)
    bm.to_mesh(mesh)
    bm.free()


def _active(obj: bpy.types.Object):
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    return bpy.context.temp_override(object=obj, active_object=obj, selected_objects=[obj])


def apply_bevel(obj: bpy.types.Object, width: float, segments: int = 2) -> None:
    if width <= 0 or len(obj.data.polygons) == 0:
        return
    mod = obj.modifiers.new("Bevel", "BEVEL")
    mod.width = width
    mod.segments = segments
    mod.limit_method = "ANGLE"
    mod.angle_limit = math.radians(42)
    mod.use_clamp_overlap = True
    mod.miter_outer = "MITER_ARC"
    mod.harden_normals = True
    try:
        with _active(obj):
            bpy.ops.object.modifier_apply(modifier=mod.name)
    except Exception as exc:
        print(f"bevel skipped {obj.name}: {exc}")
        leftover = obj.modifiers.get("Bevel")
        if leftover is not None:
            obj.modifiers.remove(leftover)
    obj.select_set(False)


def shade(obj: bpy.types.Object, angle: float = 52.0) -> None:
    """Smooth the surface, and keep a hard edge where the faces turn sharply."""
    mesh = obj.data
    if len(mesh.polygons) == 0:
        return
    limit = math.radians(angle)
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bm.faces.ensure_lookup_table()
    bm.edges.ensure_lookup_table()
    for face in bm.faces:
        face.smooth = True
    for edge in bm.edges:
        if len(edge.link_faces) == 2:
            edge.smooth = edge.calc_face_angle() < limit
        else:
            edge.smooth = False
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()


def finish_mesh(bm: bmesh.types.BMesh) -> None:
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=1e-6)
    bm.normal_update()
    try:
        bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    except Exception:
        pass


def new_object(name: str, builder, material, bevel: float = 0.0, uv: float = 2.2, segments: int = 2) -> bpy.types.Object:
    mesh = bpy.data.meshes.new(name)
    bm = bmesh.new()
    builder(bm)
    finish_mesh(bm)
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    link(obj)
    mark(obj)
    if material is not None:
        obj.data.materials.append(material)
    if bevel > 0 and len(mesh.polygons) > 0:
        apply_bevel(obj, bevel, segments)
    uv_box(obj, uv)
    shade(obj)
    return obj


def lathe(bm: bmesh.types.BMesh, profile: list[tuple[float, float]], segments: int = 28) -> None:
    rings: list[list] = []
    for radius, z in profile:
        if radius <= 1e-5:
            rings.append([bm.verts.new((0.0, 0.0, z))])
            continue
        ring = []
        for i in range(segments):
            angle = math.tau * i / segments
            ring.append(bm.verts.new((radius * math.cos(angle), radius * math.sin(angle), z)))
        rings.append(ring)
    for i in range(len(rings) - 1):
        lower, upper = rings[i], rings[i + 1]
        if len(lower) == 1 and len(upper) == 1:
            continue
        if len(lower) == 1:
            pole = lower[0]
            for j in range(segments):
                bm.faces.new((pole, upper[j], upper[(j + 1) % segments]))
        elif len(upper) == 1:
            pole = upper[0]
            for j in range(segments):
                bm.faces.new((lower[(j + 1) % segments], lower[j], pole))
        else:
            for j in range(segments):
                j2 = (j + 1) % segments
                bm.faces.new((lower[j], upper[j], upper[j2], lower[j2]))


def _frames(path: list[Vector], closed: bool) -> list[tuple[Vector, Vector, Vector]]:
    count = len(path)
    tangents = []
    for i in range(count):
        nxt = path[(i + 1) % count] if closed else path[min(i + 1, count - 1)]
        prev = path[(i - 1) % count] if closed else path[max(i - 1, 0)]
        tangent = nxt - prev
        if tangent.length < 1e-8:
            tangent = Vector((0.0, 0.0, 1.0))
        tangents.append(tangent.normalized())
    up = Vector((0.0, 0.0, 1.0))
    side = tangents[0].cross(up)
    if side.length < 1e-4:
        side = tangents[0].cross(Vector((0.0, 1.0, 0.0)))
    side.normalize()
    sides = [side]
    for i in range(1, count):
        axis = tangents[i - 1].cross(tangents[i])
        if axis.length < 1e-6:
            sides.append(sides[-1].copy())
            continue
        turn = Matrix.Rotation(tangents[i - 1].angle(tangents[i]), 3, axis)
        nxt = turn @ sides[-1]
        nxt = nxt - tangents[i] * nxt.dot(tangents[i])
        sides.append(nxt.normalized())
    frames = []
    for i in range(count):
        bitangent = tangents[i].cross(sides[i]).normalized()
        frames.append((path[i], sides[i], bitangent))
    return frames


def tube(bm: bmesh.types.BMesh, path: list[Vector], radius, segments: int = 8, closed: bool = False) -> None:
    if len(path) < 2:
        return
    count = len(path)
    if callable(radius):
        radii = [radius(i / max(1, count - 1)) for i in range(count)]
    elif isinstance(radius, (list, tuple)):
        radii = list(radius)
    else:
        radii = [float(radius)] * count
    frames = _frames(path, closed)
    rings = []
    for i, (point, side, bitangent) in enumerate(frames):
        ring = []
        for s in range(segments):
            angle = math.tau * s / segments
            offset = side * math.cos(angle) + bitangent * math.sin(angle)
            ring.append(bm.verts.new(point + offset * radii[i]))
        rings.append(ring)
    span = count if closed else count - 1
    for i in range(span):
        a = rings[i]
        b = rings[(i + 1) % count]
        for j in range(segments):
            j2 = (j + 1) % segments
            bm.faces.new((a[j], b[j], b[j2], a[j2]))
    if closed:
        return
    for ring, sign in ((rings[0], -1), (rings[-1], 1)):
        center = Vector((0.0, 0.0, 0.0))
        for vert in ring:
            center += vert.co
        pole = bm.verts.new(center / len(ring))
        for j in range(segments):
            j2 = (j + 1) % segments
            if sign < 0:
                bm.faces.new((pole, ring[j2], ring[j]))
            else:
                bm.faces.new((pole, ring[j], ring[j2]))


def rrect(width: float, depth: float, radius: float, seg: int = 4) -> list[tuple[float, float]]:
    hw, hd = width * 0.5, depth * 0.5
    radius = min(radius, hw * 0.98, hd * 0.98)
    corners = (
        (hw - radius, hd - radius, 0.0, math.pi * 0.5),
        (-(hw - radius), hd - radius, math.pi * 0.5, math.pi),
        (-(hw - radius), -(hd - radius), math.pi, math.pi * 1.5),
        (hw - radius, -(hd - radius), math.pi * 1.5, math.tau),
    )
    points = []
    for cx, cy, a0, a1 in corners:
        for i in range(seg):
            angle = a0 + (a1 - a0) * (i / seg)
            points.append((cx + math.cos(angle) * radius, cy + math.sin(angle) * radius))
    return points


def oval(rx: float, ry: float, seg: int = 28) -> list[tuple[float, float]]:
    return [(math.cos(math.tau * i / seg) * rx, math.sin(math.tau * i / seg) * ry) for i in range(seg)]


def prism(bm: bmesh.types.BMesh, points: list[tuple[float, float]], z0: float, z1: float) -> None:
    bottom = [bm.verts.new((x, y, z0)) for x, y in points]
    top = [bm.verts.new((x, y, z1)) for x, y in points]
    bm.faces.new(list(reversed(bottom)))
    bm.faces.new(top)
    count = len(points)
    for i in range(count):
        j = (i + 1) % count
        bm.faces.new((bottom[i], bottom[j], top[j], top[i]))


def arc(a, b, lift: float = 0.0, bow: float = 0.0, n: int = 10) -> list[Vector]:
    start, end = Vector(a), Vector(b)
    mid = (start + end) * 0.5
    mid.z += lift
    mid.y += bow
    points = []
    for i in range(n):
        t = i / (n - 1)
        points.append(start.lerp(mid, t).lerp(mid.lerp(end, t), t))
    return points


def turned(t: float, base: float = 0.012) -> float:
    radius = base
    radius += base * 0.55 * math.exp(-((t - 0.08) / 0.045) ** 2)
    radius += base * 0.35 * math.exp(-((t - 0.46) / 0.07) ** 2)
    radius += base * 0.7 * math.exp(-((t - 0.72) / 0.05) ** 2)
    radius += base * 0.25 * math.exp(-((t - 0.94) / 0.04) ** 2)
    return radius


def rotate_coords(bm: bmesh.types.BMesh, euler) -> None:
    rot = Euler(euler).to_matrix()
    for vert in bm.verts:
        vert.co = rot @ vert.co


def scale_coords(bm: bmesh.types.BMesh, factor: Vector) -> None:
    for vert in bm.verts:
        vert.co.x *= factor.x
        vert.co.y *= factor.y
        vert.co.z *= factor.z


def move_coords(bm: bmesh.types.BMesh, offset: Vector) -> None:
    for vert in bm.verts:
        vert.co += offset


class Piece:
    def __init__(self, ident: str, label: str) -> None:
        root = bpy.data.objects.new(ident, None)
        root.empty_display_type = "PLAIN_AXES"
        root.empty_display_size = 0.12
        link(root)
        mark(root)
        root["hearth_id"] = ident
        root["hearth_label"] = label
        self.ident = ident
        self.label = label
        self.root = root
        self.parts: list[bpy.types.Object] = []

    def add(self, name: str, builder, material, bevel: float = 0.0, uv: float = 2.2, segments: int = 2) -> bpy.types.Object:
        obj = new_object(f"{self.ident}.{name}", builder, material, bevel, uv, segments)
        obj.parent = self.root
        self.parts.append(obj)
        return obj

    def lathe(self, name, profile, material, segments=28, bevel=0.0, uv=2.4, spin=None, move=None, scale=None) -> bpy.types.Object:
        def build(bm, profile=profile, segments=segments, spin=spin, move=move, scale=scale):
            lathe(bm, profile, segments)
            if scale is not None:
                scale_coords(bm, Vector(scale))
            if spin is not None:
                rotate_coords(bm, spin)
            if move is not None:
                move_coords(bm, Vector(move))

        return self.add(name, build, material, bevel, uv)

    def tube(self, name, path, radius, material, segments=8, closed=False, bevel=0.0, uv=3.0) -> bpy.types.Object:
        def build(bm, path=path, radius=radius, segments=segments, closed=closed):
            tube(bm, [Vector(p) for p in path], radius, segments, closed)

        return self.add(name, build, material, bevel, uv)

    def slab(self, name, points, z0, z1, material, bevel=0.003, uv=2.2) -> bpy.types.Object:
        def build(bm, points=points, z0=z0, z1=z1):
            prism(bm, points, z0, z1)

        return self.add(name, build, material, bevel, uv, 3)

    def bounds(self) -> tuple[Vector, Vector]:
        lows, highs = [], []
        for obj in self.parts:
            for corner in obj.bound_box:
                world = obj.matrix_world @ Vector(corner)
                lows.append(world)
                highs.append(world)
        low = Vector((min(v.x for v in lows), min(v.y for v in lows), min(v.z for v in lows)))
        high = Vector((max(v.x for v in highs), max(v.y for v in highs), max(v.z for v in highs)))
        return low, high

    def tag_size(self) -> None:
        bpy.context.view_layer.update()
        low, high = self.bounds()
        self.root["hearth_width"] = round(high.x - low.x, 3)
        self.root["hearth_depth"] = round(high.y - low.y, 3)
        self.root["hearth_height"] = round(high.z - low.z, 3)


def export_glb(piece: Piece, path: str) -> None:
    os.makedirs(os.path.dirname(path), exist_ok=True)
    for obj in bpy.context.view_layer.objects:
        obj.select_set(False)
    piece.root.select_set(True)
    for obj in piece.parts:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = piece.root
    import addon_utils

    addon_utils.enable("io_scene_gltf2")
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
