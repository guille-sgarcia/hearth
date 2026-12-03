"""Shared mesh, material, and glTF helpers for Hearth decor.

Authoring happens in Blender. Run build_decor.py, which imports this module.
"""

from __future__ import annotations

import math
import os
import random

import bmesh
import bpy
import mathutils

TAU = math.pi * 2.0
Vector = mathutils.Vector


def clear_scene() -> None:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0


def link(obj: bpy.types.Object) -> bpy.types.Object:
    bpy.context.scene.collection.objects.link(obj)
    return obj


def empty(name: str) -> bpy.types.Object:
    obj = bpy.data.objects.new(name, None)
    obj.empty_display_type = "PLAIN_AXES"
    obj.empty_display_size = 0.05
    obj["hearth_kind"] = "decor"
    obj["hearth_slug"] = name
    return link(obj)


def adopt(obj: bpy.types.Object, parent: bpy.types.Object, loc=(0.0, 0.0, 0.0), rot=(0.0, 0.0, 0.0), scale=(1.0, 1.0, 1.0)):
    obj.parent = parent
    obj.location = loc
    obj.rotation_euler = rot
    obj.scale = scale
    return obj


def smooth(mesh: bpy.types.Mesh) -> None:
    if hasattr(mesh, "shade_smooth"):
        mesh.shade_smooth()
    for poly in mesh.polygons:
        poly.use_smooth = True


def _active(obj: bpy.types.Object) -> None:
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj


def apply_modifiers(obj: bpy.types.Object) -> None:
    _active(obj)
    for mod in list(obj.modifiers):
        try:
            bpy.ops.object.modifier_apply(modifier=mod.name)
        except Exception as error:
            print("modifier skipped", obj.name, mod.name, error)


def freeze(obj: bpy.types.Object) -> None:
    if obj.type != "MESH":
        return
    _active(obj)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)


def freeze_tree(root: bpy.types.Object) -> None:
    bpy.context.view_layer.update()
    for obj in list(root.children_recursive):
        freeze(obj)


def hex_rgba(value: str) -> tuple[float, float, float, float]:
    raw = value.lstrip("#")
    return tuple(int(raw[i : i + 2], 16) / 255.0 for i in (0, 2, 4)) + (1.0,)


def _bsdf(mat: bpy.types.Material):
    return mat.node_tree.nodes.get("Principled BSDF")


def pbr(
    name: str,
    color: str,
    roughness: float = 0.5,
    metallic: float = 0.0,
    emission: str | None = None,
    strength: float = 0.0,
    alpha: float = 1.0,
    image: bpy.types.Image | None = None,
) -> bpy.types.Material:
    existing = bpy.data.materials.get(name)
    if existing is not None:
        return existing
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    mat.use_backface_culling = False
    bsdf = _bsdf(mat)
    bsdf.inputs["Base Color"].default_value = hex_rgba(color)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    spec = bsdf.inputs.get("Specular IOR Level")
    if spec is not None and roughness >= 0.7:
        spec.default_value = 0.28
    if emission and strength > 0:
        bsdf.inputs["Emission Color"].default_value = hex_rgba(emission)
        bsdf.inputs["Emission Strength"].default_value = strength
    if alpha < 1.0:
        bsdf.inputs["Alpha"].default_value = alpha
        if hasattr(mat, "blend_method"):
            mat.blend_method = "BLEND"
        if hasattr(mat, "surface_render_method"):
            mat.surface_render_method = "BLENDED"
    if image is not None:
        tex = mat.node_tree.nodes.new("ShaderNodeTexImage")
        tex.image = image
        mat.node_tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    return mat


def assign(obj: bpy.types.Object, mat: bpy.types.Material) -> None:
    if obj.data and hasattr(obj.data, "materials"):
        obj.data.materials.clear()
        obj.data.materials.append(mat)


def _image(name: str, width: int, height: int, buf) -> bpy.types.Image:
    image = bpy.data.images.new(name, width=width, height=height, alpha=True)
    image.pixels.foreach_set(buf)
    image.pack()
    return image


def _noise(seed: int, x: int, y: int) -> float:
    n = (x * 374761393 + y * 668265263 + seed * 1442695041) & 0xFFFFFFFF
    n = (n ^ (n >> 13)) * 1274126177 & 0xFFFFFFFF
    return (n & 0xFFFFFF) / 0xFFFFFF


def grain_image(name: str, color: str, seed: int = 3) -> bpy.types.Image:
    base = hex_rgba(color)
    width, height = 128, 64
    buf = [0.0] * (width * height * 4)
    for py in range(height):
        plank = 0.9 + 0.12 * _noise(seed, 0, py // 6)
        for px in range(width):
            line = 0.04 * math.sin(px * 0.35 + py * 0.15)
            speck = 0.05 * (_noise(seed, px, py) - 0.5)
            pore = 0.82 if _noise(seed + 2, px // 3, py) > 0.92 else 1.0
            shade = plank * pore
            i = (py * width + px) * 4
            buf[i] = min(1.0, base[0] * shade + line + speck)
            buf[i + 1] = min(1.0, base[1] * shade + line * 0.65 + speck * 0.5)
            buf[i + 2] = min(1.0, base[2] * shade + speck * 0.25)
            buf[i + 3] = 1.0
    return _image(name, width, height, buf)


def mottled_image(name: str, color: str, seed: int = 5, amount: float = 0.08) -> bpy.types.Image:
    base = hex_rgba(color)
    size = 128
    buf = [0.0] * (size * size * 4)
    for py in range(size):
        for px in range(size):
            blob = amount * math.sin(px * 0.11 + seed) * math.cos(py * 0.09)
            slow = amount * 0.6 * math.sin((px + py) * 0.05 + seed * 0.3)
            shade = 1.0 + blob + slow
            i = (py * size + px) * 4
            buf[i] = min(1.0, max(0.0, base[0] * shade))
            buf[i + 1] = min(1.0, max(0.0, base[1] * shade))
            buf[i + 2] = min(1.0, max(0.0, base[2] * shade))
            buf[i + 3] = 1.0
    return _image(name, size, size, buf)


def weave_image(name: str, warp: str, weft: str) -> bpy.types.Image:
    a = hex_rgba(warp)
    b = hex_rgba(weft)
    size = 128
    band = 8
    buf = [0.0] * (size * size * 4)
    for py in range(size):
        for px in range(size):
            over = ((px // band) + (py // band)) % 2 == 0
            local = (px % band) / band
            edge = 0.72 if local < 0.12 or local > 0.88 else 1.0
            color = a if over else b
            i = (py * size + px) * 4
            buf[i] = color[0] * edge
            buf[i + 1] = color[1] * edge
            buf[i + 2] = color[2] * edge
            buf[i + 3] = 1.0
    return _image(name, size, size, buf)


def rug_image(name: str) -> bpy.types.Image:
    field = hex_rgba("#8d3f3c")
    border = hex_rgba("#f3e6c8")
    accent = hex_rgba("#355848")
    ink = hex_rgba("#5c2b2a")
    width, height = 128, 320
    buf = [0.0] * (width * height * 4)
    for py in range(height):
        for px in range(width):
            u = px / (width - 1)
            v = py / (height - 1)
            edge = min(px, width - 1 - px, int(py * width / height), int((height - 1 - py) * width / height))
            cx = (u - 0.5) * 2.0
            cy = (v - 0.5) * 2.0
            medallion = (cx * cx) / 0.18 + (cy * cy) / 0.55
            cell_u = (u * 5) % 1.0
            cell_v = (v * 11) % 1.0
            diamond = abs(cell_u - 0.5) + abs(cell_v - 0.5) < 0.22
            if edge < 8:
                color = border
            elif edge < 14:
                color = accent
            elif edge < 20:
                color = border
            elif medallion < 1.0:
                ring = 0.55 < medallion < 0.85
                color = border if ring else accent
            elif diamond:
                color = ink
            else:
                tone = 0.93 + 0.07 * math.sin((px + py) * 0.35)
                color = tuple(min(1.0, c * tone) for c in field[:3]) + (1.0,)
            i = (py * width + px) * 4
            buf[i] = color[0]
            buf[i + 1] = color[1]
            buf[i + 2] = color[2]
            buf[i + 3] = 1.0
    return _image(name, width, height, buf)


def painting(name: str, kind: str) -> bpy.types.Image:
    """Original catalog pictures. Harbor dusk, or a single meadow tree."""
    size = 256
    buf = [0.0] * (size * size * 4)

    def put(x, y, color):
        if 0 <= x < size and 0 <= y < size:
            i = (y * size + x) * 4
            buf[i] = color[0]
            buf[i + 1] = color[1]
            buf[i + 2] = color[2]
            buf[i + 3] = 1.0

    def mix(a, b, t):
        t = max(0.0, min(1.0, t))
        return tuple(a[i] * (1 - t) + b[i] * t for i in range(3)) + (1.0,)

    if kind == "harbor":
        sky_top = hex_rgba("#2e315f")
        sky_mid = hex_rgba("#c45b6e")
        sky_low = hex_rgba("#f6c27a")
        sea = hex_rgba("#e08a62")
        sea_deep = hex_rgba("#b85a58")
        far_hill = hex_rgba("#6a4a62")
        near_hill = hex_rgba("#3f4558")
        shore = 108
        for y in range(size):
            if y >= shore:
                t = (y - shore) / (size - shore)
                col = mix(sky_low, sky_mid, min(1.0, t / 0.28))
                col = mix(col, sky_top, max(0.0, (t - 0.28) / 0.72) ** 0.8)
            else:
                col = mix(sea_deep, sea, y / shore)
            for x in range(size):
                if y < shore and (x + y) % 9 == 0:
                    col = mix(col, sky_low, 0.35)
                put(x, y, col)
        for y in range(96, 128):
            for x in range(148, 196):
                if (x - 172) ** 2 + (y - 112) ** 2 <= 26 ** 2:
                    put(x, y, hex_rgba("#ffe6b0"))
        for x in range(size):
            crest = int(shore + 16 * math.sin(x * 0.018 + 0.6) + 6 * math.sin(x * 0.05))
            for y in range(shore - 8, crest):
                put(x, y, far_hill)
        for x in range(size):
            crest = int(78 + 14 * math.sin(x * 0.027) + 5 * math.sin(x * 0.09))
            for y in range(40, crest):
                put(x, y, near_hill)
        for x in range(46, 86):
            for y in range(86, 118):
                put(x, y, hex_rgba("#f6e6cc"))
        for x in range(40, 92):
            peak = 118 + int((1 - abs(x - 66) / 26) * 22)
            for y in range(118, peak):
                put(x, y, hex_rgba("#8d4034"))
        for x, y in ((58, 100), (74, 102)):
            for dy in range(4):
                for dx in range(3):
                    put(x + dx, y + dy, hex_rgba("#f6d48a"))
        for x in range(150, 210):
            t = (x - 150) / 60
            keel = int(62 + 7 * math.sin(t * math.pi))
            for y in range(keel, keel + 8):
                put(x, y, hex_rgba("#4a3428"))
        for y in range(70, 102):
            put(176, y, hex_rgba("#f7f3ea"))
            put(177, y, hex_rgba("#f7f3ea"))
    else:
        sky = hex_rgba("#8eafd0")
        warm = hex_rgba("#f3d2a4")
        grass = hex_rgba("#7ea25a")
        deep = hex_rgba("#3f6b3c")
        for y in range(size):
            v = y / size
            if v > 0.46:
                col = mix(warm, sky, (v - 0.46) / 0.54)
            else:
                col = mix(deep, grass, v / 0.46)
            for x in range(size):
                put(x, y, col)
        for x in range(size):
            crest = int(118 + 12 * math.sin(x * 0.04) + 7 * math.sin(x * 0.09 + 1))
            for y in range(90, crest):
                put(x, y, deep)
        for y in range(112, 168):
            put(86, y, hex_rgba("#6b4634"))
            put(87, y, hex_rgba("#6b4634"))
        rng = random.Random(4)
        for dy in range(-34, 22):
            for dx in range(-30, 31):
                if (dx * dx) / 340 + (dy * dy) / 260 < 1 and rng.random() > 0.12:
                    put(86 + dx, 168 + dy, hex_rgba("#4d7a40") if (dx * 3 + dy) % 4 else hex_rgba("#8aaa58"))
    return _image(name, size, size, buf)


def clock_face_image(name: str) -> bpy.types.Image:
    size = 256
    paper = hex_rgba("#f6efe2")
    ink = hex_rgba("#3a2a22")
    brass = hex_rgba("#c6a15a")
    buf = [0.0] * (size * size * 4)
    cx = cy = (size - 1) / 2
    for y in range(size):
        for x in range(size):
            dx, dy = x - cx, y - cy
            r = math.hypot(dx, dy) / (size * 0.5)
            ang = math.atan2(dy, dx)
            color = paper
            if r > 1:
                color = (0, 0, 0, 0)
            elif r > 0.86:
                color = brass
            elif r > 0.78:
                color = paper
            else:
                tick = False
                for k in range(12):
                    a = -math.pi / 2 + k * TAU / 12
                    if abs((ang - a + math.pi) % TAU - math.pi) < 0.045 and 0.62 < r < 0.76:
                        tick = True
                for k in range(60):
                    a = k * TAU / 60
                    if abs((ang - a + math.pi) % TAU - math.pi) < 0.012 and 0.70 < r < 0.76:
                        tick = True
                color = ink if tick else paper
            i = (y * size + x) * 4
            buf[i] = color[0]
            buf[i + 1] = color[1]
            buf[i + 2] = color[2]
            buf[i + 3] = color[3]
    return _image(name, size, size, buf)


def stripe_image(name: str, colors: list[str]) -> bpy.types.Image:
    width, height = 64, 64
    buf = [0.0] * (width * height * 4)
    for py in range(height):
        color = hex_rgba(colors[(py // 8) % len(colors)])
        for px in range(width):
            i = (py * width + px) * 4
            buf[i] = color[0]
            buf[i + 1] = color[1]
            buf[i + 2] = color[2]
            buf[i + 3] = 1.0
    return _image(name, width, height, buf)


def wood(name: str, color: str, roughness: float = 0.52) -> bpy.types.Material:
    return pbr(name, color, roughness, 0.0, image=grain_image(name + "_grain", color, seed=len(name)))


def clay(name: str, color: str, roughness: float = 0.32) -> bpy.types.Material:
    return pbr(name, color, roughness, 0.02, image=mottled_image(name + "_mottle", color, seed=len(name) + 4, amount=0.07))


def mesh_from_bmesh(name: str, bm: bmesh.types.BMesh, mat: bpy.types.Material) -> bpy.types.Object:
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    data = bpy.data.meshes.new(name)
    bm.to_mesh(data)
    bm.free()
    smooth(data)
    obj = bpy.data.objects.new(name, data)
    link(obj)
    assign(obj, mat)
    return obj


def uv_cylindrical(obj: bpy.types.Object) -> None:
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    layer = bm.loops.layers.uv.new("UVMap")
    for face in bm.faces:
        for loop in face.loops:
            co = loop.vert.co
            loop[layer].uv = (math.atan2(co.x, co.y) / TAU + 0.5, co.z)
    bm.to_mesh(mesh)
    bm.free()


def uv_planar(obj: bpy.types.Object, axis: str = "y") -> None:
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    layer = bm.loops.layers.uv.new("UVMap")
    xs = [v.co.x for v in bm.verts]
    zs = [v.co.z for v in bm.verts]
    ys = [v.co.y for v in bm.verts]
    minx, maxx = min(xs), max(xs)
    minz, maxz = min(zs), max(zs)
    miny, maxy = min(ys), max(ys)
    for face in bm.faces:
        for loop in face.loops:
            co = loop.vert.co
            if axis == "z":
                u = (co.x - minx) / max(1e-6, maxx - minx)
                v = (co.y - miny) / max(1e-6, maxy - miny)
            else:
                u = (co.x - minx) / max(1e-6, maxx - minx)
                v = (co.z - minz) / max(1e-6, maxz - minz)
            loop[layer].uv = (u, v)
    bm.to_mesh(mesh)
    bm.free()


def lathe(name: str, profile: list[tuple[float, float]], mat: bpy.types.Material, steps: int = 36, fill: str = "none") -> bpy.types.Object:
    """Spin an (z, radius) profile around Z. fill is none, bottom, or ends."""
    mesh = bpy.data.meshes.new(name + "_profile")
    bm = bmesh.new()
    verts = [bm.verts.new((max(radius, 0.0), 0.0, z)) for z, radius in profile]
    for a, b in zip(verts, verts[1:]):
        bm.edges.new((a, b))
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    link(obj)
    mod = obj.modifiers.new("lathe", "SCREW")
    mod.axis = "Z"
    mod.steps = steps
    mod.render_steps = steps
    mod.use_smooth_shade = True
    mod.use_merge_vertices = True
    mod.angle = TAU
    apply_modifiers(obj)
    if fill != "none":
        _fill_lathe(obj, profile, fill)
    smooth(obj.data)
    assign(obj, mat)
    uv_cylindrical(obj)
    return obj


def _fill_lathe(obj: bpy.types.Object, profile: list[tuple[float, float]], fill: str) -> None:
    targets = []
    if fill in ("bottom", "ends"):
        targets.append(profile[0][0])
    if fill == "ends":
        targets.append(profile[-1][0])
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.edges.ensure_lookup_table()
    edges = [edge for edge in bm.edges if edge.is_boundary]
    if edges:
        filled = bmesh.ops.holes_fill(bm, edges=edges, sides=0)
        for face in list(filled.get("faces", [])):
            cz = sum(vert.co.z for vert in face.verts) / len(face.verts)
            if not any(abs(cz - target) < 0.008 for target in targets):
                bm.faces.remove(face)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(obj.data)
    bm.free()


def bezier_tube(name: str, points: list[tuple[float, float, float]], radius: float, mat: bpy.types.Material, bevel: int = 4, closed: bool = False, radii: list[float] | None = None) -> bpy.types.Object:
    curve = bpy.data.curves.new(name, "CURVE")
    curve.dimensions = "3D"
    curve.resolution_u = 8
    curve.bevel_depth = radius
    curve.bevel_resolution = bevel
    curve.use_fill_caps = not closed
    spline = curve.splines.new("BEZIER")
    spline.use_cyclic_u = closed
    spline.bezier_points.add(len(points) - 1)
    vectors = [Vector(point) for point in points]
    count = len(vectors)
    for index, bp in enumerate(spline.bezier_points):
        co = vectors[index]
        bp.co = co
        bp.handle_left_type = "FREE"
        bp.handle_right_type = "FREE"
        if closed:
            prev_p = vectors[(index - 1) % count]
            next_p = vectors[(index + 1) % count]
        elif index == 0:
            prev_p = co
            next_p = vectors[1]
        elif index == count - 1:
            prev_p = vectors[-2]
            next_p = co
        else:
            prev_p = vectors[index - 1]
            next_p = vectors[index + 1]
        tangent = (next_p - prev_p) * (0.28 if closed or 0 < index < count - 1 else 0.45)
        if tangent.length < 1e-6:
            tangent = Vector((0.0, 0.0, 0.01))
        bp.handle_left = co - tangent
        bp.handle_right = co + tangent
        bp.radius = 1.0 if radii is None else radii[index]
    obj = bpy.data.objects.new(name, curve)
    link(obj)
    assign(obj, mat)
    _active(obj)
    bpy.ops.object.convert(target="MESH")
    smooth(obj.data)
    return obj


def leaf(name: str, length: float, width: float, mat: bpy.types.Material, style: str = "fiddle", curl: float = 0.18) -> bpy.types.Object:
    nu, nv = 16, 10
    bm = bmesh.new()
    grid = []
    for i in range(nu):
        t = i / (nu - 1)
        row = []
        half = _leaf_halfwidth(t, style) * width
        for j in range(nv):
            s = j / (nv - 1) * 2.0 - 1.0
            x = s * half
            arch = math.sin(t * math.pi) * curl
            cup = (s * s) * 0.012 * (0.4 + t)
            vein = (1.0 - abs(s)) * 0.004 * math.sin(t * math.pi)
            row.append(bm.verts.new((x, arch + cup, t * length + vein)))
        grid.append(row)
    for i in range(nu - 1):
        for j in range(nv - 1):
            bm.faces.new((grid[i][j], grid[i][j + 1], grid[i + 1][j + 1], grid[i + 1][j]))
    obj = mesh_from_bmesh(name, bm, mat)
    mod = obj.modifiers.new("shell", "SOLIDIFY")
    mod.thickness = 0.0022 if style != "fat" else 0.007
    mod.offset = 0.0
    apply_modifiers(obj)
    smooth(obj.data)
    return obj


def _leaf_halfwidth(t: float, style: str) -> float:
    if style == "fat":
        return math.sin(t * math.pi) ** 0.55
    if style == "broad":
        return math.sin(t * math.pi) ** 0.62
    if style == "trail":
        # heart-ish trailing leaf
        base = math.sin(t * math.pi) ** 0.7
        if t < 0.25:
            return 0.35 + t * 2.2
        return base
    # fiddle: waist then a broad tip
    if t < 0.18:
        return 0.22 + t * 2.4
    if t < 0.42:
        return 0.72 - (t - 0.18) * 0.7
    if t < 0.78:
        return 0.55 + (t - 0.42) * 1.35
    return max(0.02, 1.0 * (1.0 - (t - 0.78) / 0.22))


def disc(name: str, radius: float, z: float, mat: bpy.types.Material, segments: int = 32, normal: str = "z") -> bpy.types.Object:
    bm = bmesh.new()
    bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segments,
        radius1=radius,
        radius2=radius,
        depth=0.0015,
    )
    if normal == "y":
        bmesh.ops.rotate(bm, verts=list(bm.verts), cent=(0, 0, 0), matrix=mathutils.Matrix.Rotation(math.pi / 2, 3, "X"))
        bmesh.ops.translate(bm, vec=(0, z, 0), verts=list(bm.verts))
    else:
        bmesh.ops.translate(bm, vec=(0, 0, z), verts=list(bm.verts))
    return mesh_from_bmesh(name, bm, mat)


def uv_sphere(name: str, radius: float, mat: bpy.types.Material, u: int = 24, v: int = 16, loc=(0, 0, 0), scale=(1, 1, 1)) -> bpy.types.Object:
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=radius)
    bmesh.ops.scale(bm, vec=scale, verts=list(bm.verts))
    bmesh.ops.translate(bm, vec=loc, verts=list(bm.verts))
    return mesh_from_bmesh(name, bm, mat)


def box_soft(name: str, size, mat: bpy.types.Material, bevel=0.01, segments: int = 2, sub=0) -> bpy.types.Object:
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=size, verts=list(bm.verts))
    obj = mesh_from_bmesh(name, bm, mat)
    if bevel > 0:
        mod = obj.modifiers.new("round", "BEVEL")
        mod.width = bevel
        mod.segments = segments
        mod.limit_method = "ANGLE"
        mod.angle_limit = math.radians(35)
        apply_modifiers(obj)
    if sub:
        mod = obj.modifiers.new("sub", "SUBSURF")
        mod.levels = sub
        mod.render_levels = sub
        apply_modifiers(obj)
    smooth(obj.data)
    return obj


def aim(obj: bpy.types.Object, direction) -> None:
    quat = Vector(direction).normalized().to_track_quat("Z", "Y")
    obj.rotation_euler = quat.to_euler()


def select_tree(root: bpy.types.Object) -> None:
    bpy.ops.object.select_all(action="DESELECT")
    root.select_set(True)
    for obj in root.children_recursive:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = root


def export_glb(path: str) -> None:
    os.makedirs(os.path.dirname(path), exist_ok=True)
    kwargs = dict(
        filepath=path,
        export_format="GLB",
        use_selection=True,
        export_apply=True,
        export_extras=True,
        export_yup=True,
        export_materials="EXPORT",
        export_image_format="AUTO",
        export_cameras=False,
        export_lights=False,
        export_texcoords=True,
        export_normals=True,
    )
    try:
        bpy.ops.export_scene.gltf(**kwargs)
    except TypeError as error:
        print("gltf export retry", error)
        kwargs.pop("export_cameras", None)
        kwargs.pop("export_lights", None)
        bpy.ops.export_scene.gltf(**kwargs)


def world_bounds(root: bpy.types.Object):
    bpy.context.view_layer.update()
    low = Vector((1e9, 1e9, 1e9))
    high = Vector((-1e9, -1e9, -1e9))
    found = False
    objects = [root] if root.type == "MESH" else []
    objects.extend(obj for obj in root.children_recursive if obj.type == "MESH")
    for obj in objects:
        for corner in obj.bound_box:
            world = obj.matrix_world @ Vector(corner)
            low.x, low.y, low.z = min(low.x, world.x), min(low.y, world.y), min(low.z, world.z)
            high.x, high.y, high.z = max(high.x, world.x), max(high.y, world.y), max(high.z, world.z)
            found = True
    if not found:
        return Vector((0, 0, 0)), Vector((0.1, 0.1, 0.1))
    return low, high


def enable_gltf() -> None:
    import addon_utils

    addon_utils.enable("io_scene_gltf2")
