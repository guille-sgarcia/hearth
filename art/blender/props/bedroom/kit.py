"""Mesh and material helpers for Hearth's bedroom catalog.

Blender is Z-up. The front of every piece faces -Y, which is the side a
buy-mode camera sees. Pieces sit on z=0. These are original forms, built
in bmesh rather than imported.
"""

from __future__ import annotations

import array
import math

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector


def hex_rgba(value: str) -> tuple[float, float, float, float]:
    value = value.lstrip("#")
    channels = [int(value[i : i + 2], 16) / 255 for i in (0, 2, 4)]
    return (channels[0], channels[1], channels[2], 1.0)


def clamp(value: float) -> float:
    return max(0.0, min(1.0, value))


def shade(color: str, factor: float) -> tuple[float, float, float]:
    red, green, blue, _alpha = hex_rgba(color)
    return (clamp(red * factor), clamp(green * factor), clamp(blue * factor))


def make_image(name: str, width: int, height: int, pixel) -> bpy.types.Image:
    image = bpy.data.images.new(name, width=width, height=height, alpha=False)
    buffer = array.array("f", [0.0]) * (width * height * 4)
    for y in range(height):
        for x in range(width):
            red, green, blue = pixel(x, y, width, height)
            index = (y * width + x) * 4
            buffer[index] = red
            buffer[index + 1] = green
            buffer[index + 2] = blue
            buffer[index + 3] = 1.0
    image.pixels.foreach_set(buffer)
    image.pack()
    return image


def wood_image(color: str) -> bpy.types.Image:
    """Long grain. Variation runs across the width so a vertical surface reads as boards, not a plaid."""

    def pixel(x: int, y: int, width: int, height: int):
        # Periodic across both seams. Lengthwise drift bends a fibre but
        # never lays down a second set of ridges across the board.
        u, v = math.tau * x / width, math.tau * y / height
        fibre = u + .052 * math.sin(v + 2 * math.sin(u)) + .017 * math.sin(3*v + 5*u)
        tone = .90 + .045 * math.cos(19*fibre) + .028 * math.sin(32*fibre + .3) + .024 * math.sin(6*fibre)
        return shade(color, tone)

    return make_image(f"wood_{color}", 128, 128, pixel)


def weave_image(color: str) -> bpy.types.Image:
    """Soft cloth. A hard grid read as a waffle at catalog size, so this stays mottled."""

    def pixel(x: int, y: int, width: int, height: int):
        blot = 0.95 + 0.05 * math.sin(x * 0.23) * math.sin(y * 0.19)
        fine = 0.98 + 0.02 * math.sin(x * 0.9 + y * 0.4)
        return shade(color, blot * fine)

    return make_image(f"weave_{color}", 96, 96, pixel)


def quilt_image(color: str) -> bpy.types.Image:
    def pixel(x: int, y: int, width: int, height: int):
        stitch = (x + y) % 28 < 2 or (x - y) % 28 < 2
        tone = 0.72 if stitch else 0.98 + 0.02 * math.sin(x * 0.2)
        return shade(color, tone)

    return make_image(f"quilt_{color}", 128, 128, pixel)


def wicker_image(color: str) -> bpy.types.Image:
    def pixel(x: int, y: int, width: int, height: int):
        rib = 0.78 if x % 5 == 0 else 1.0
        band = 0.86 if y % 9 < 2 else 1.0
        return shade(color, rib * band)

    return make_image(f"wicker_{color}", 64, 128, pixel)


def rug_image() -> bpy.types.Image:
    field = "#B5523E"
    cream = "#F4E4C8"
    pine = "#2F5344"
    brass = "#E2B15A"
    clay = "#8C3A32"

    def pixel(x: int, y: int, width: int, height: int):
        u = x / (width - 1)
        v = y / (height - 1)
        margin = min(u, v, 1.0 - u, 1.0 - v)
        cx = u - 0.5
        cy = v - 0.5
        if margin < 0.055:
            color = cream
        elif margin < 0.078:
            color = pine
        elif margin < 0.125:
            color = cream
        elif margin < 0.145:
            color = brass
        else:
            color = field
            diamond = abs(cx) + abs(cy)
            if diamond < 0.2:
                color = cream
            if diamond < 0.13:
                color = brass
            if abs(cx) < 0.075 and abs(cy) < 0.075:
                color = pine
            if cx * cx + cy * cy < 0.008:
                color = cream
            for px, py in ((0.22, 0.22), (0.78, 0.22), (0.22, 0.78), (0.78, 0.78)):
                if (u - px) ** 2 + (v - py) ** 2 < 0.0035:
                    color = brass
                elif (u - px) ** 2 + (v - py) ** 2 < 0.006:
                    color = clay
        grain = 0.94 + 0.06 * math.sin((x + y) * 0.35)
        return shade(color, grain)

    return make_image("rug_pattern", 256, 256, pixel)


def print_image() -> bpy.types.Image:
    paper = (0.965, 0.937, 0.878)
    ink = (0.29, 0.38, 0.30)
    leaf = (0.33, 0.48, 0.34)
    pot = (0.72, 0.38, 0.28)
    soil = (0.36, 0.24, 0.18)

    def pixel(x: int, y: int, width: int, height: int):
        u = x / (width - 1)
        v = y / (height - 1)
        red, green, blue = paper
        # A stemmed cutting in a pot. Drawn as distance fields so it stays soft.
        stem_x = 0.5 + 0.035 * math.sin(v * 9.0)
        if 0.28 < v < 0.86 and abs(u - stem_x) < 0.012:
            red, green, blue = ink
        leaves = (
            (0.40, 0.62, 0.09, 0.035, -0.6),
            (0.60, 0.70, 0.08, 0.03, 0.5),
            (0.42, 0.76, 0.07, 0.028, -0.4),
            (0.58, 0.54, 0.075, 0.03, 0.7),
        )
        for lx, ly, rx, ry, tilt in leaves:
            cosine, sine = math.cos(tilt), math.sin(tilt)
            dx, dy = u - lx, v - ly
            px = dx * cosine + dy * sine
            py = -dx * sine + dy * cosine
            if (px / rx) ** 2 + (py / ry) ** 2 < 1.0:
                red, green, blue = leaf
        if 0.16 < v < 0.30 and abs(u - 0.5) < 0.09 + (0.30 - v) * 0.15:
            red, green, blue = pot
        if 0.27 < v < 0.31 and abs(u - 0.5) < 0.11:
            red, green, blue = soil
        return (red, green, blue)

    return make_image("framed_print", 256, 320, pixel)


class Kit:
    """One object being built: a single bmesh and the materials it uses."""

    def __init__(self) -> None:
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new("UVMap")
        self.materials: list[bpy.types.Material] = []
        self._index: dict[str, int] = {}

    def material(
        self,
        name: str,
        color: str,
        roughness: float = 0.55,
        metallic: float = 0.0,
        emission: str | None = None,
        emission_strength: float = 0.0,
        image: bpy.types.Image | None = None,
    ) -> str:
        if name in self._index:
            return name
        material = bpy.data.materials.new(name)
        material.use_nodes = True
        bsdf = material.node_tree.nodes["Principled BSDF"]
        rgba = hex_rgba(color)
        bsdf.inputs["Base Color"].default_value = rgba
        bsdf.inputs["Roughness"].default_value = roughness
        bsdf.inputs["Metallic"].default_value = metallic
        if emission:
            bsdf.inputs["Emission Color"].default_value = hex_rgba(emission)
            bsdf.inputs["Emission Strength"].default_value = emission_strength
        if image is not None:
            texture = material.node_tree.nodes.new("ShaderNodeTexImage")
            texture.image = image
            texture.interpolation = "Smart"
            material.node_tree.links.new(texture.outputs["Color"], bsdf.inputs["Base Color"])
        material.diffuse_color = rgba
        self._index[name] = len(self.materials)
        self.materials.append(material)
        return name

    def add(self, src: bmesh.types.BMesh, material: str, uv_world: bool = True) -> None:
        index = self._index[material]
        src.verts.ensure_lookup_table()
        src.faces.ensure_lookup_table()
        src.normal_update()
        src_uv = src.loops.layers.uv.active if src.loops.layers.uv else None
        # A Kit.add call contributes a single board, rail, stile or turned
        # part. Use its long axis consistently across adjacent bevel faces.
        grain = None
        if material in ("oak", "oak_deep"):
            span = [max(v.co[i] for v in src.verts) - min(v.co[i] for v in src.verts) for i in range(3)]
            grain = sorted(range(3), key=lambda i: span[i], reverse=True)
        mapping: dict[int, bmesh.types.BMVert] = {}
        for vert in src.verts:
            mapping[vert.index] = self.bm.verts.new(vert.co.copy())
        for face in src.faces:
            try:
                new_face = self.bm.faces.new([mapping[vert.index] for vert in face.verts])
            except ValueError:
                continue
            new_face.material_index = index
            new_face.smooth = True
            new_face.normal_update()
            for src_loop, dst_loop in zip(face.loops, new_face.loops):
                if grain is not None:
                    co = dst_loop.vert.co
                    normal = max(range(3), key=lambda i: abs(new_face.normal[i]))
                    along, across = (i for i in grain if i != normal)
                    dst_loop[self.uv].uv = (co[across] * 2, co[along] * 2)
                elif src_uv is not None:
                    dst_loop[self.uv].uv = src_loop[src_uv].uv.copy()
                elif uv_world:
                    co = dst_loop.vert.co
                    normal = new_face.normal
                    if abs(normal.z) >= abs(normal.x) and abs(normal.z) >= abs(normal.y):
                        dst_loop[self.uv].uv = (co.x * 3.2, co.y * 3.2)
                    elif abs(normal.x) >= abs(normal.y):
                        dst_loop[self.uv].uv = (co.y * 3.2, co.z * 3.2)
                    else:
                        dst_loop[self.uv].uv = (co.x * 3.2, co.z * 3.2)
        src.free()

    def to_object(self, name: str) -> bpy.types.Object:
        if not self.bm.faces:
            raise RuntimeError(f"{name} has no faces")
        self.bm.verts.ensure_lookup_table()
        self.bm.normal_update()
        lowest = min(vert.co.z for vert in self.bm.verts)
        if abs(lowest) > 1e-5:
            for vert in self.bm.verts:
                vert.co.z -= lowest
        limit = math.radians(50)
        for edge in self.bm.edges:
            if len(edge.link_faces) != 2:
                edge.smooth = False
                continue
            try:
                edge.smooth = edge.calc_face_angle() < limit
            except ValueError:
                edge.smooth = True
        used = sorted({face.material_index for face in self.bm.faces})
        remap = {old: new for new, old in enumerate(used)}
        for face in self.bm.faces:
            face.material_index = remap[face.material_index]
            face.smooth = True
        mesh = bpy.data.meshes.new(name)
        self.bm.to_mesh(mesh)
        self.bm.free()
        for slot in used:
            mesh.materials.append(self.materials[slot])
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        obj["hearth_status"] = "stylized"
        obj["hearth_kind"] = "bedroom_prop"
        obj["hearth_id"] = name.replace("_", "-")
        return obj


def _recalc(bm: bmesh.types.BMesh) -> bmesh.types.BMesh:
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    return bm


def place(
    bm: bmesh.types.BMesh,
    x: float = 0.0,
    y: float = 0.0,
    z: float = 0.0,
    rx: float = 0.0,
    ry: float = 0.0,
    rz: float = 0.0,
    sx: float = 1.0,
    sy: float = 1.0,
    sz: float = 1.0,
) -> bmesh.types.BMesh:
    transform = Matrix.Translation((x, y, z)) @ Euler((rx, ry, rz), "XYZ").to_matrix().to_4x4()
    if sx != 1 or sy != 1 or sz != 1:
        transform = transform @ Matrix.Diagonal((sx, sy, sz, 1.0))
    for vert in bm.verts:
        vert.co = transform @ vert.co
    return bm


def box(sx: float, sy: float, sz: float, bevel: float = 0.0, segments: int = 2) -> bmesh.types.BMesh:
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for vert in bm.verts:
        vert.co.x *= sx
        vert.co.y *= sy
        vert.co.z *= sz
    if bevel > 0:
        limit = min(sx, sy, sz) * 0.42
        offset = min(bevel, limit)
        if offset > 1e-5:
            bmesh.ops.bevel(
                bm,
                geom=list(bm.edges),
                offset=offset,
                segments=segments,
                profile=0.55,
                affect="EDGES",
                clamp_overlap=True,
            )
    return _recalc(bm)


def cylinder(radius: float, length: float, segments: int = 18) -> bmesh.types.BMesh:
    bm = bmesh.new()
    bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segments,
        radius1=radius,
        radius2=radius,
        depth=length,
    )
    return _recalc(bm)


def sphere(radius: float, u: int = 24, v: int = 14) -> bmesh.types.BMesh:
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=radius)
    return _recalc(bm)


def torus(major: float, minor: float, major_segments: int = 28, minor_segments: int = 10) -> bmesh.types.BMesh:
    """A ring in the XY plane. bmesh has no create_torus in this Blender."""
    bm = bmesh.new()
    rings: list[list[bmesh.types.BMVert]] = []
    for major_index in range(major_segments):
        angle = math.tau * major_index / major_segments
        center = Vector((math.cos(angle) * major, math.sin(angle) * major, 0.0))
        radial = Vector((math.cos(angle), math.sin(angle), 0.0))
        ring = []
        for minor_index in range(minor_segments):
            turn = math.tau * minor_index / minor_segments
            offset = radial * (math.cos(turn) * minor) + Vector((0.0, 0.0, math.sin(turn) * minor))
            ring.append(bm.verts.new(center + offset))
        rings.append(ring)
    for major_index in range(major_segments):
        nxt = (major_index + 1) % major_segments
        for minor_index in range(minor_segments):
            turn = (minor_index + 1) % minor_segments
            bm.faces.new(
                (
                    rings[major_index][minor_index],
                    rings[major_index][turn],
                    rings[nxt][turn],
                    rings[nxt][minor_index],
                )
            )
    return _recalc(bm)


def lathe(profile: list[tuple[float, float]], segments: int = 20) -> bmesh.types.BMesh:
    """Revolve (z, radius) pairs around Z. A zero radius collapses to a point."""
    bm = bmesh.new()
    rings: list[list[bmesh.types.BMVert]] = []
    for z, radius in profile:
        if radius <= 1e-5:
            rings.append([bm.verts.new((0.0, 0.0, z))])
            continue
        ring = []
        for index in range(segments):
            angle = math.tau * index / segments
            ring.append(bm.verts.new((math.cos(angle) * radius, math.sin(angle) * radius, z)))
        rings.append(ring)
    for index in range(len(rings) - 1):
        lower, upper = rings[index], rings[index + 1]
        if len(lower) == 1 and len(upper) == 1:
            continue
        if len(lower) == 1:
            tip = lower[0]
            count = len(upper)
            for step in range(count):
                bm.faces.new((tip, upper[step], upper[(step + 1) % count]))
        elif len(upper) == 1:
            tip = upper[0]
            count = len(lower)
            for step in range(count):
                bm.faces.new((lower[step], lower[(step + 1) % count], tip))
        else:
            count = len(lower)
            for step in range(count):
                nxt = (step + 1) % count
                bm.faces.new((lower[step], lower[nxt], upper[nxt], upper[step]))
    return _recalc(bm)


def sweep(path: list[Vector], radius: float, segments: int = 8, cap: bool = True) -> bmesh.types.BMesh:
    """Tube along a polyline. Used for rails, pulls, and sleds."""
    bm = bmesh.new()
    if len(path) < 2:
        return bm
    tangents = []
    for index in range(len(path)):
        if index == 0:
            tangent = path[1] - path[0]
        elif index == len(path) - 1:
            tangent = path[-1] - path[-2]
        else:
            tangent = path[index + 1] - path[index - 1]
        tangents.append(tangent.normalized() if tangent.length > 1e-8 else Vector((0, 0, 1)))
    up = Vector((0.0, 0.0, 1.0))
    if abs(tangents[0].dot(up)) > 0.85:
        up = Vector((0.0, 1.0, 0.0))
    normal = tangents[0].cross(up).normalized()
    rings: list[list[bmesh.types.BMVert]] = []
    previous = tangents[0]
    for point, tangent in zip(path, tangents):
        axis = previous.cross(tangent)
        if axis.length > 1e-6:
            rotation = Matrix.Rotation(previous.angle(tangent), 3, axis)
            normal = (rotation @ normal).normalized()
        binormal = tangent.cross(normal).normalized()
        normal = binormal.cross(tangent).normalized()
        ring = []
        for step in range(segments):
            angle = math.tau * step / segments
            offset = normal * math.cos(angle) * radius + binormal * math.sin(angle) * radius
            ring.append(bm.verts.new(point + offset))
        rings.append(ring)
        previous = tangent
    count = segments
    for index in range(len(rings) - 1):
        for step in range(count):
            nxt = (step + 1) % count
            bm.faces.new((rings[index][step], rings[index][nxt], rings[index + 1][nxt], rings[index + 1][step]))
    if cap:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])
    return _recalc(bm)


def assign_planar_uv(bm: bmesh.types.BMesh, x0: float, x1: float, y0: float, y1: float) -> bmesh.types.BMesh:
    layer = bm.loops.layers.uv.new("UVMap")
    span_x = x1 - x0 or 1.0
    span_y = y1 - y0 or 1.0
    for face in bm.faces:
        for loop in face.loops:
            co = loop.vert.co
            loop[layer].uv = ((co.x - x0) / span_x, (co.y - y0) / span_y)
    return bm


def cloth_slab(
    width: float,
    depth: float,
    z_at,
    nx: int = 36,
    ny: int = 22,
    thick: float = 0.02,
    fit_uv: bool = False,
) -> bmesh.types.BMesh:
    """A closed wrinkled slab. z_at(x, y) is the top; the slab hangs below it."""
    bm = bmesh.new()
    layer = bm.loops.layers.uv.new("UVMap")
    top: list[list[bmesh.types.BMVert]] = []
    bot: list[list[bmesh.types.BMVert]] = []
    for j in range(ny + 1):
        y = (j / ny - 0.5) * depth
        row_t = []
        row_b = []
        for i in range(nx + 1):
            x = (i / nx - 0.5) * width
            z = z_at(x, y)
            row_t.append(bm.verts.new((x, y, z)))
            row_b.append(bm.verts.new((x, y, z - thick)))
        top.append(row_t)
        bot.append(row_b)

    def uv_of(vert: bmesh.types.BMVert, i: int, j: int):
        if fit_uv:
            return (i / nx, j / ny)
        return (vert.co.x * 1.5, vert.co.y * 1.5)

    def paint(face: bmesh.types.BMFace, coords: list[tuple[int, int]]):
        for loop, (i, j) in zip(face.loops, coords):
            loop[layer].uv = uv_of(loop.vert, i, j)
        face.smooth = True

    for j in range(ny):
        for i in range(nx):
            face = bm.faces.new((top[j][i], top[j][i + 1], top[j + 1][i + 1], top[j + 1][i]))
            paint(face, [(i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)])
            face = bm.faces.new((bot[j][i], bot[j + 1][i], bot[j + 1][i + 1], bot[j][i + 1]))
            paint(face, [(i, j), (i, j + 1), (i + 1, j + 1), (i + 1, j)])

    def bridge(line_t, line_b, indices, flip: bool):
        for step in range(len(line_t) - 1):
            if flip:
                face = bm.faces.new((line_t[step], line_t[step + 1], line_b[step + 1], line_b[step]))
            else:
                face = bm.faces.new((line_t[step], line_b[step], line_b[step + 1], line_t[step + 1]))
            paint(face, [indices[step], indices[step], indices[step + 1], indices[step + 1]])

    bridge([top[j][0] for j in range(ny + 1)], [bot[j][0] for j in range(ny + 1)], [(0, j) for j in range(ny + 1)], False)
    bridge(
        [top[j][nx] for j in range(ny + 1)],
        [bot[j][nx] for j in range(ny + 1)],
        [(nx, j) for j in range(ny + 1)],
        True,
    )
    bridge(top[0], bot[0], [(i, 0) for i in range(nx + 1)], True)
    bridge(top[ny], bot[ny], [(i, ny) for i in range(nx + 1)], False)
    return _recalc(bm)


def pillow(width: float, depth: float, height: float) -> bmesh.types.BMesh:
    bm = sphere(1.0, 32, 16)
    for vert in bm.verts:
        x = vert.co.x * width * 0.5
        y = vert.co.y * depth * 0.5
        z = vert.co.z * height * 0.5
        if z < 0:
            z *= 0.4
        crease = math.exp(-((y / (depth * 0.11)) ** 2))
        falloff = max(0.0, 1.0 - abs(x) / (width * 0.5))
        z -= height * 0.22 * crease * falloff
        vert.co.x, vert.co.y, vert.co.z = x, y, z
    return _recalc(bm)


def wrinkled(x: float, y: float, scale: float = 1.0) -> float:
    return scale * (
        0.012 * math.sin(x * 7.5) * math.cos(y * 5.2)
        + 0.008 * math.sin(x * 2.4 + y * 1.7)
        + 0.004 * math.sin(y * 13.0)
    )


def fresh() -> None:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0


def enable_gltf() -> None:
    import addon_utils

    addon_utils.enable("io_scene_gltf2")


def palette(kit: Kit) -> None:
    kit.material("oak", "#C4894F", 0.5, image=wood_image("#C4894F"))
    kit.material("oak_deep", "#7A4A2C", 0.48, image=wood_image("#7A4A2C"))
    kit.material("linen", "#F4E7D2", 0.86, image=weave_image("#F4E7D2"))
    kit.material("clay", "#D06A52", 0.84, image=weave_image("#D06A52"))
    kit.material("clay_deep", "#A24B40", 0.82, image=weave_image("#A24B40"))
    kit.material("sage", "#6E8F72", 0.84, image=quilt_image("#6E8F72"))
    kit.material("blush", "#E7B7A6", 0.84, image=weave_image("#E7B7A6"))
    kit.material("cream", "#F7F1E6", 0.8, image=weave_image("#F7F1E6"))
    kit.material("brass", "#C6A15A", 0.3, metallic=1.0)
    kit.material("ceramic", "#F0D2B0", 0.26)
    kit.material("glaze", "#2C6B66", 0.22)
    kit.material("leather", "#6B3E30", 0.5, image=weave_image("#6B3E30"))
    kit.material("mirror", "#D7E0E8", 0.04, metallic=1.0)
    kit.material("shade", "#F3D7A4", 0.68, emission="#FFD9A8", emission_strength=0.12, image=weave_image("#F3D7A4"))
    kit.material("glow", "#FFC07A", 0.35, emission="#FFB15E", emission_strength=2.4)
    kit.material("leaf", "#3E6844", 0.55)
    kit.material("leaf_light", "#86A85C", 0.5)
    kit.material("pot", "#C4623E", 0.42, image=weave_image("#C4623E"))
    kit.material("soil", "#3E2C22", 0.9)
    kit.material("pages", "#F6F1E6", 0.72)
    kit.material("rug", "#B5523E", 0.9, image=rug_image())
    kit.material("print", "#F6EFE2", 0.7, image=print_image())
    kit.material("mat", "#E6D3B4", 0.78)
    kit.material("wicker", "#C79A5C", 0.72, image=wicker_image("#C79A5C"))
    kit.material("ivory", "#F8F3EA", 0.78, image=weave_image("#F8F3EA"))
    for name, color in (
        ("cover_clay", "#8C3D32"),
        ("cover_pine", "#2F4A3C"),
        ("cover_navy", "#2C3E55"),
        ("cover_plum", "#6E4458"),
        ("cover_gold", "#C4A15A"),
        ("cover_rust", "#B8613C"),
    ):
        kit.material(name, color, 0.55)
