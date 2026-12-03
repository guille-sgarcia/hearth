"""Mesh, material, and studio helpers for the Rowan kitchen set.

Authored for Blender 4.2. Front of every prop is local -Y, and the floor is z = 0,
except the pendant, whose origin is the ceiling canopy. Units are metres.
"""

from __future__ import annotations

import math
import os
from array import array

import bmesh
import bpy
import mathutils
from mathutils import Euler, Matrix, Vector

TAU = math.tau
DOOR_T = 0.018


def hex_rgb(value: str) -> tuple[float, float, float]:
    value = value.lstrip("#")
    return tuple(int(value[i : i + 2], 16) / 255 for i in (0, 2, 4))


def srgb_to_linear(channel: float) -> float:
    if channel <= 0.04045:
        return channel / 12.92
    return ((channel + 0.055) / 1.055) ** 2.4


def linear_rgb(value: str) -> tuple[float, float, float, float]:
    r, g, b = hex_rgb(value)
    return (srgb_to_linear(r), srgb_to_linear(g), srgb_to_linear(b), 1.0)


# --- bmesh primitives -------------------------------------------------------

def box(bm: bmesh.types.BMesh, sx: float, sy: float, sz: float, center) -> list:
    res = bmesh.ops.create_cube(bm, size=1.0)
    verts = res["verts"]
    bmesh.ops.scale(bm, vec=(max(sx, 0.001), max(sy, 0.001), max(sz, 0.001)), verts=verts)
    bmesh.ops.translate(bm, vec=Vector(center), verts=verts)
    return verts


def _rotate(bm, verts, axis: str):
    if axis == "Z":
        return
    turn = math.pi / 2
    if axis == "Y":
        matrix = Matrix.Rotation(turn, 3, "X")
    elif axis == "X":
        matrix = Matrix.Rotation(turn, 3, "Y")
    else:
        raise ValueError(axis)
    bmesh.ops.rotate(bm, verts=verts, cent=Vector((0.0, 0.0, 0.0)), matrix=matrix)


def cylinder(bm, radius, depth, center, axis="Z", segments=16, radius2=None) -> list:
    r2 = radius if radius2 is None else radius2
    res = bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=True,
        segments=max(3, segments),
        radius1=radius,
        radius2=r2,
        depth=max(depth, 0.001),
    )
    verts = res["verts"]
    _rotate(bm, verts, axis)
    bmesh.ops.translate(bm, vec=Vector(center), verts=verts)
    return verts


def sphere(bm, radius, center, u=16, v=12, scale=(1.0, 1.0, 1.0)) -> list:
    res = bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=radius)
    verts = res["verts"]
    if scale != (1.0, 1.0, 1.0):
        bmesh.ops.scale(bm, vec=scale, verts=verts)
    bmesh.ops.translate(bm, vec=Vector(center), verts=verts)
    return verts


def cone_between(bm, start, end, r_start, r_end, segments=12) -> list:
    a = Vector(start)
    b = Vector(end)
    delta = b - a
    length = delta.length
    if length < 1e-5:
        return sphere(bm, max(r_start, r_end), a, u=segments, v=8)
    res = bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=True,
        segments=max(3, segments),
        radius1=r_start,
        radius2=r_end,
        depth=length,
    )
    verts = res["verts"]
    quat = delta.normalized().to_track_quat("Z", "Y")
    bmesh.ops.rotate(bm, verts=verts, cent=Vector((0.0, 0.0, 0.0)), matrix=quat.to_matrix())
    bmesh.ops.translate(bm, vec=(a + b) * 0.5, verts=verts)
    return verts


def lathe(bm, profile, segments=24) -> list:
    """Spin a (z, radius) profile around Z. Radius 0 becomes an axis pole."""
    created = []
    rings = []
    for z, radius in profile:
        if radius <= 1e-5:
            vert = bm.verts.new((0.0, 0.0, z))
            rings.append([vert])
            created.append(vert)
            continue
        ring = []
        for i in range(segments):
            angle = TAU * i / segments
            vert = bm.verts.new((math.cos(angle) * radius, math.sin(angle) * radius, z))
            ring.append(vert)
            created.append(vert)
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
                bm.faces.new((lower[j], pole, lower[(j + 1) % segments]))
        else:
            for j in range(segments):
                j2 = (j + 1) % segments
                bm.faces.new((lower[j], lower[j2], upper[j2], upper[j]))
    return created


def tube(bm, points, radius, segments=10, caps=True, closed=False) -> list:
    pts = [Vector(p) for p in points]
    clean = [pts[0]]
    for point in pts[1:]:
        if (point - clean[-1]).length > 1e-5:
            clean.append(point)
    if closed and len(clean) > 2 and (clean[-1] - clean[0]).length < 1e-4:
        clean.pop()
    if len(clean) < 2:
        return []
    frames = []
    tangent = (clean[1] - clean[0]).normalized()
    reference = Vector((0.0, 0.0, 1.0)) if abs(tangent.z) < 0.9 else Vector((1.0, 0.0, 0.0))
    normal = tangent.cross(reference).normalized()
    bitangent = tangent.cross(normal).normalized()
    normal = bitangent.cross(tangent).normalized()
    frames.append((normal, bitangent, tangent))
    for index in range(1, len(clean)):
        tangent = (clean[index] - clean[index - 1]).normalized()
        previous = frames[-1][2]
        axis = previous.cross(tangent)
        if axis.length > 1e-6:
            axis.normalize()
            rotation = Matrix.Rotation(previous.angle(tangent), 3, axis)
            normal = (rotation @ frames[-1][0]).normalized()
        else:
            normal = frames[-1][0].copy()
        bitangent = tangent.cross(normal).normalized()
        normal = bitangent.cross(tangent).normalized()
        frames.append((normal, bitangent, tangent))
    created = []
    rings = []
    for point, (normal, bitangent, _tangent) in zip(clean, frames):
        ring = []
        for i in range(segments):
            angle = TAU * i / segments
            vert = bm.verts.new(point + normal * (math.cos(angle) * radius) + bitangent * (math.sin(angle) * radius))
            ring.append(vert)
            created.append(vert)
        rings.append(ring)
    span = len(rings) if closed else len(rings) - 1
    for i in range(span):
        nxt = (i + 1) % len(rings)
        for s in range(segments):
            s2 = (s + 1) % segments
            bm.faces.new((rings[i][s], rings[i][s2], rings[nxt][s2], rings[nxt][s]))
    if caps and not closed:
        for ring, outward in ((rings[0], clean[0] - clean[1]), (rings[-1], clean[-1] - clean[-2])):
            pole = bm.verts.new(clean[0] if ring is rings[0] else clean[-1])
            created.append(pole)
            order = range(segments)
            seq = list(order)
            # Fan so the cap faces away from the tube.
            if ring is rings[0]:
                for s in range(segments):
                    bm.faces.new((pole, ring[(s + 1) % segments], ring[s]))
            else:
                for s in range(segments):
                    bm.faces.new((pole, ring[s], ring[(s + 1) % segments]))
            del outward, seq
    return created


def torus(bm, major, minor, center, axis="Z", major_segments=24, minor_segments=8) -> list:
    points = []
    for i in range(major_segments):
        angle = TAU * i / major_segments
        if axis == "Z":
            point = (math.cos(angle) * major, math.sin(angle) * major, 0.0)
        elif axis == "Y":
            point = (math.cos(angle) * major, 0.0, math.sin(angle) * major)
        else:
            point = (0.0, math.cos(angle) * major, math.sin(angle) * major)
        points.append(Vector(point) + Vector(center))
    return tube(bm, points, minor, segments=minor_segments, caps=False, closed=True)


def extrude(bm, profile, depth_axis: str, a: float, b: float) -> list:
    """Extrude a closed 2D profile. depth_axis is the extrusion axis; profile is the other two."""
    created = []

    def ring(depth):
        verts = []
        for u, v in profile:
            if depth_axis == "Z":
                co = (u, v, depth)
            elif depth_axis == "X":
                co = (depth, u, v)
            else:
                co = (u, depth, v)
            vert = bm.verts.new(co)
            verts.append(vert)
            created.append(vert)
        return verts

    start = ring(a)
    end = ring(b)
    count = len(profile)
    for i in range(count):
        j = (i + 1) % count
        bm.faces.new((start[i], end[i], end[j], start[j]))
    bm.faces.new(tuple(reversed(start)))
    bm.faces.new(tuple(end))
    return created


def move(verts, delta):
    offset = Vector(delta)
    for vert in verts:
        vert.co += offset


def xform(verts, scale=(1, 1, 1), translate=(0, 0, 0), rotation=(0, 0, 0), pivot=(0, 0, 0)):
    matrix = Euler(rotation, "XYZ").to_matrix()
    origin = Vector(pivot)
    shift = Vector(translate)
    sv = Vector(scale)
    for vert in verts:
        co = vert.co - origin
        co = Vector((co.x * sv.x, co.y * sv.y, co.z * sv.z))
        vert.co = origin + matrix @ co + shift


def arc_points(center, radius, a0, a1, steps, plane="XZ"):
    cx, cy, cz = center
    points = []
    for i in range(steps + 1):
        angle = a0 + (a1 - a0) * i / steps
        c, s = math.cos(angle), math.sin(angle)
        if plane == "XZ":
            points.append((cx + c * radius, cy, cz + s * radius))
        elif plane == "YZ":
            points.append((cx, cy + c * radius, cz + s * radius))
        else:
            points.append((cx + c * radius, cy + s * radius, cz))
    return points


def bezier(a, b, c, steps):
    points = []
    pa, pb, pc = Vector(a), Vector(b), Vector(c)
    for i in range(steps + 1):
        t = i / steps
        points.append((1 - t) ** 2 * pa + 2 * (1 - t) * t * pb + t ** 2 * pc)
    return points


# --- readable hardware ------------------------------------------------------

def shaker(bm, cx, cy, cz, w, h, thick=DOOR_T, stile=None, panel=True):
    """Overlay shaker front. cy is the thickness center; front is the smaller Y."""
    stile = stile or max(0.042, min(0.066, w * 0.12, h * 0.15))
    box(bm, stile, thick, h, (cx - (w - stile) / 2, cy, cz))
    box(bm, stile, thick, h, (cx + (w - stile) / 2, cy, cz))
    # Rails tuck a hair into the stiles so the joint faces are not coplanar.
    inner_w = w - 2 * stile + 0.0012
    inner_h = h - 2 * stile
    if inner_w > 0.02 and inner_h > 0.02:
        box(bm, inner_w, thick, stile, (cx, cy, cz + (h - stile) / 2))
        box(bm, inner_w, thick, stile, (cx, cy, cz - (h - stile) / 2))
        if panel:
            box(bm, inner_w - 0.01, thick * 0.42, inner_h - 0.01, (cx, cy + 0.006, cz))
    return {"front": cy - thick / 2, "stile": stile}


def knob(bm, x, y_front, z, scale=1.0):
    neck = 0.012 * scale
    cylinder(bm, 0.007 * scale, neck, (x, y_front - neck * 0.5, z), axis="Y", segments=12)
    sphere(bm, 0.013 * scale, (x, y_front - neck - 0.006 * scale, z), u=14, v=10)


def bar_handle(bm, x0, x1, y_front, z, radius=0.0075, reach=0.02):
    yb = y_front - reach
    cylinder(bm, radius, abs(x1 - x0), ((x0 + x1) / 2, yb, z), axis="X", segments=12)
    for x in (x0, x1):
        cylinder(bm, radius * 0.72, reach, (x, y_front - reach * 0.5, z), axis="Y", segments=10)
        sphere(bm, radius, (x, yb, z), u=10, v=8)


def pull_vertical(bm, x, y_front, z0, z1, radius=0.008, reach=0.022):
    yb = y_front - reach
    cylinder(bm, radius, abs(z1 - z0), (x, yb, (z0 + z1) / 2), axis="Z", segments=12)
    for z in (z0, z1):
        cylinder(bm, radius * 0.72, reach, (x, y_front - reach * 0.5, z), axis="Y", segments=10)
        sphere(bm, radius, (x, yb, z), u=10, v=8)


def cup_pull(bm, x, y_front, z, radius=0.036, tube_r=0.0065):
    points = []
    steps = 12
    for i in range(steps + 1):
        t = math.pi * i / steps
        points.append((x + math.cos(t) * radius, y_front + 0.005 - math.sin(t) * radius * 0.62, z))
    tube(bm, points, tube_r, segments=8, caps=True)


def crown(bm, w, front_y, z_top):
    """Two stepped strips sitting on a cabinet top, proud of the front face."""
    box(bm, w + 0.01, 0.03, 0.016, (0.0, front_y + 0.006, z_top + 0.008))
    box(bm, w + 0.024, 0.02, 0.012, (0.0, front_y - 0.004, z_top + 0.02))


def finish_bm(bm: bmesh.types.BMesh) -> int:
    if not bm.faces:
        return 0
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.normal_update()
    boundary = sum(1 for edge in bm.edges if edge.is_boundary)
    if boundary == 0 and bm.faces:
        volume = sum(face.calc_center_median().dot(face.normal) * face.calc_area() for face in bm.faces)
        if volume < 0:
            bmesh.ops.reverse_faces(bm, faces=list(bm.faces))
            bm.normal_update()
    return boundary


def boolean_diff(bm: bmesh.types.BMesh, cutter: bmesh.types.BMesh) -> None:
    """Cut cutter out of bm, in place. Both meshes are closed solids."""
    host = _bm_object(bm, "_bool_host")
    cut = _bm_object(cutter, "_bool_cut")
    cutter.free()
    solved = False
    for solver in ("EXACT", "FAST"):
        mod = host.modifiers.new("bool", "BOOLEAN")
        mod.operation = "DIFFERENCE"
        mod.solver = solver
        mod.object = cut
        try:
            _apply_modifier(host, "bool")
        except Exception as error:
            print("boolean", solver, error)
            if "bool" in host.modifiers:
                host.modifiers.remove(host.modifiers["bool"])
            continue
        if len(host.data.polygons) > 8:
            solved = True
            break
    if not solved:
        _delete(host)
        _delete(cut)
        raise RuntimeError("boolean difference failed")
    bm.clear()
    src = bmesh.new()
    src.from_mesh(host.data)
    src.verts.ensure_lookup_table()
    src.faces.ensure_lookup_table()
    copied = {}
    for vert in src.verts:
        copied[vert] = bm.verts.new(vert.co)
    for face in src.faces:
        try:
            bm.faces.new([copied[vert] for vert in face.verts])
        except ValueError:
            pass
    src.free()
    _delete(host)
    _delete(cut)


# --- prop assembly ----------------------------------------------------------

class Part:
    def __init__(self, material: str, bevel: float, segments: int):
        self.material = material
        self.bevel = bevel
        self.segments = segments
        self.bm = bmesh.new()


class Prop:
    def __init__(self, pid: str, label: str):
        self.pid = pid
        self.label = label
        self.parts: list[Part] = []

    def part(self, material: str, bevel=0.0, segments=2) -> bmesh.types.BMesh:
        part = Part(material, bevel, segments)
        self.parts.append(part)
        return part.bm


def _bm_object(bm, name):
    mesh = bpy.data.meshes.new(name)
    finish_bm(bm)
    bm.to_mesh(mesh)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def _delete(obj):
    mesh = obj.data
    bpy.data.objects.remove(obj, do_unlink=True)
    if mesh and mesh.users == 0:
        bpy.data.meshes.remove(mesh)


def _apply_modifier(obj, name):
    bpy.context.view_layer.objects.active = obj
    for other in bpy.context.view_layer.objects:
        other.select_set(other == obj)
    with bpy.context.temp_override(object=obj, active_object=obj, selected_objects=[obj], selected_editable_objects=[obj]):
        bpy.ops.object.modifier_apply(modifier=name)


def _bevel(obj, width, segments):
    mod = obj.modifiers.new("bevel", "BEVEL")
    mod.width = width
    mod.segments = segments
    mod.limit_method = "ANGLE"
    mod.angle_limit = math.radians(38)
    mod.use_clamp_overlap = True
    mod.harden_normals = True
    mod.offset_type = "OFFSET"
    try:
        mod.miter_outer = "ARC"
    except (TypeError, AttributeError):
        pass
    _apply_modifier(obj, "bevel")


def _smooth(obj, angle=math.radians(52)):
    bpy.context.view_layer.objects.active = obj
    for other in bpy.context.view_layer.objects:
        other.select_set(other == obj)
    with bpy.context.temp_override(object=obj, active_object=obj, selected_objects=[obj], selected_editable_objects=[obj]):
        bpy.ops.object.shade_smooth_by_angle(angle=angle)


def _box_uv(obj, scale=1.15):
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bm.faces.ensure_lookup_table()
    layer = bm.loops.layers.uv.new("UVMap")
    for face in bm.faces:
        normal = face.normal
        if abs(normal.z) >= abs(normal.x) and abs(normal.z) >= abs(normal.y):
            axes = (0, 1)
        elif abs(normal.y) >= abs(normal.x):
            axes = (0, 2)
        else:
            axes = (1, 2)
        for loop in face.loops:
            co = loop.vert.co
            loop[layer].uv = (co[axes[0]] * scale, co[axes[1]] * scale)
    bm.to_mesh(mesh)
    bm.free()
    mesh.uv_layers.active = mesh.uv_layers[0]


def _dedupe_materials(obj):
    mesh = obj.data
    remap = {}
    unique = []
    for index, slot in enumerate(mesh.materials):
        found = next((i for i, mat in enumerate(unique) if mat == slot), None)
        if found is None:
            remap[index] = len(unique)
            unique.append(slot)
        else:
            remap[index] = found
    if len(unique) == len(mesh.materials):
        return
    for poly in mesh.polygons:
        poly.material_index = remap.get(poly.material_index, 0)
    mesh.materials.clear()
    for mat in unique:
        mesh.materials.append(mat)


def realize(prop: Prop) -> bpy.types.Object:
    objects = []
    for part in prop.parts:
        if not part.bm.verts:
            part.bm.free()
            continue
        obj = _bm_object(part.bm, f"{prop.pid}_{part.material}")
        part.bm.free()
        assign(obj, part.material)
        if part.bevel > 0 and len(obj.data.polygons) > 0:
            _bevel(obj, part.bevel, part.segments)
        _smooth(obj)
        objects.append(obj)
    if not objects:
        raise RuntimeError(f"{prop.pid} produced no mesh")
    for other in bpy.context.view_layer.objects:
        other.select_set(False)
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    with bpy.context.temp_override(object=objects[0], active_object=objects[0], selected_objects=objects, selected_editable_objects=objects):
        if len(objects) > 1:
            bpy.ops.object.join()
    obj = objects[0]
    obj.name = prop.pid
    obj.data.name = prop.pid
    _dedupe_materials(obj)
    _box_uv(obj)
    _smooth(obj)
    obj["hearth_id"] = prop.pid
    obj["hearth_kind"] = "kitchen"
    obj["hearth_line"] = "rowan"
    obj["hearth_label"] = prop.label
    boundary = 0
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    boundary = sum(1 for edge in bm.edges if edge.is_boundary)
    bm.free()
    obj.data.calc_loop_triangles()
    print(
        f"prop {prop.pid:16} tris {len(obj.data.loop_triangles):6}  "
        f"boundary {boundary:4}  slots {len(obj.data.materials)}"
    )
    return obj


# --- materials --------------------------------------------------------------

MATERIALS: dict[str, bpy.types.Material] = {}


def _image(name, width, height, painter, colorspace="sRGB"):
    image = bpy.data.images.new(name, width=width, height=height, alpha=False)
    buf = array("f", [0.0]) * (width * height * 4)
    for y in range(height):
        for x in range(width):
            r, g, b = painter(x, y, width, height)
            i = (y * width + x) * 4
            buf[i] = r
            buf[i + 1] = g
            buf[i + 2] = b
            buf[i + 3] = 1.0
    image.pixels.foreach_set(buf)
    image.pack()
    image.colorspace_settings.name = colorspace
    return image


def _wood_painter(base, dark, knots=True):
    br, bg, bb = hex_rgb(base)
    dr, dg, db = hex_rgb(dark)

    def paint(x, y, w, h):
        plank = y // 84
        local = y % 84
        seam = local < 3
        tone = 0.9 + 0.16 * (((plank * 13) % 5) / 4)
        grain = 0.045 * math.sin(x * 0.22 + plank * 1.3) + 0.02 * math.sin(x * 0.9)
        knot = 0.0
        if knots and plank % 4 == 1:
            kx = (plank * 53) % (w - 30) + 12
            dx, dy = (x - kx) / 10.0, (local - 40) / 8.0
            d2 = dx * dx + dy * dy
            if d2 < 1:
                knot = (1 - d2) * 0.28
        shade = max(0.35, tone + grain - knot)
        if seam:
            shade *= 0.78
        return (
            min(1, br * shade + dr * knot),
            min(1, bg * shade + dg * knot * 0.65),
            min(1, bb * shade * 0.92),
        )

    return paint


def _stone_painter():
    br, bg, bb = hex_rgb("#e0b88a")

    def paint(x, y, w, h):
        mottled = 0.08 * math.sin(x * 0.041 + 0.3) * math.sin(y * 0.037)
        mottled += 0.05 * math.sin(x * 0.017 - y * 0.011)
        vein = abs(math.sin((x + y * 0.35) * 0.018))
        shade = 0.88 + mottled
        if vein > 0.985:
            shade *= 0.72
        return (min(1, br * shade), min(1, bg * shade * 0.98), min(1, bb * shade * 0.9))

    return paint


def _mottle_painter(hex_color, amount=0.035):
    br, bg, bb = hex_rgb(hex_color)

    def paint(x, y, w, h):
        n = (
            math.sin(x * 0.07) * math.sin(y * 0.06)
            + 0.45 * math.sin(x * 0.19 + y * 0.11)
            + 0.25 * math.sin(x * 0.41 - y * 0.27)
        )
        shade = 1 + amount * n
        return (min(1, br * shade), min(1, bg * shade), min(1, bb * shade))

    return paint


def _linen_painter(base, light):
    br, bg, bb = hex_rgb(base)
    lr, lg, lb = hex_rgb(light)

    def paint(x, y, w, h):
        warp = (x % 4) < 2
        weft = (y % 4) < 2
        mix = 0.35 if warp != weft else 0.0
        return (
            br * (1 - mix) + lr * mix,
            bg * (1 - mix) + lg * mix,
            bb * (1 - mix) + lb * mix,
        )

    return paint


def _speckle_painter(hex_color):
    br, bg, bb = hex_rgb(hex_color)

    def paint(x, y, w, h):
        n = math.sin(x * 12.2 + y * 4.1) * math.sin(y * 9.7)
        speck = 0.93 if n > 0.82 else 1.0
        return (br * speck, bg * speck, bb * speck)

    return paint


def _link_image(mat, image):
    tree = mat.node_tree
    tex = tree.nodes.new("ShaderNodeTexImage")
    tex.image = image
    tex.extension = "REPEAT"
    tex.interpolation = "Linear"
    bsdf = tree.nodes["Principled BSDF"]
    tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])


def _principled(name, color, roughness, metallic=0.0, transmission=0.0, emission=0.0, emission_color=None, specular=0.45):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    mat.use_backface_culling = transmission <= 0 and emission <= 0
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = linear_rgb(color)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Specular IOR Level"].default_value = specular
    if transmission > 0:
        bsdf.inputs["Transmission Weight"].default_value = transmission
        bsdf.inputs["IOR"].default_value = 1.45
        if hasattr(mat, "blend_method"):
            mat.blend_method = "HASHED"
        mat.use_backface_culling = False
    if emission > 0:
        bsdf.inputs["Emission Strength"].default_value = emission
        bsdf.inputs["Emission Color"].default_value = linear_rgb(emission_color or color)
    mat["hearth_line"] = "rowan"
    return mat


def build_materials():
    if MATERIALS:
        return MATERIALS
    images = {
        "oak": _image("rowan_oak", 256, 256, _wood_painter("#c48945", "#7a4a28")),
        "walnut": _image("rowan_walnut", 256, 256, _wood_painter("#6d4330", "#3e2618")),
        "stone": _image("rowan_stone", 256, 256, _stone_painter()),
        "paint": _image("rowan_paint", 128, 128, _mottle_painter("#f4eadc", 0.03)),
        "enamel": _image("rowan_enamel", 128, 128, _mottle_painter("#f7f2e8", 0.02)),
        "linen": _image("rowan_linen", 64, 64, _linen_painter("#c45b3e", "#e09878")),
        "sage": _image("rowan_sage", 64, 64, _linen_painter("#3f6b45", "#6e9460")),
        "ceramic": _image("rowan_ceramic", 128, 128, _speckle_painter("#f6f3ec")),
    }
    flat = {
        "brass": _principled("Brass", "#d4a84b", 0.32, metallic=1.0, specular=0.5),
        "iron": _principled("Iron", "#3a332c", 0.42, metallic=0.75, specular=0.4),
        "copper": _principled("Copper", "#c47a45", 0.3, metallic=1.0, specular=0.5),
        "cooktop": _principled("Cooktop", "#1c1714", 0.16, metallic=0.35, specular=0.6),
        "glass_dark": _principled("Dark glass", "#140f0c", 0.08, metallic=0.05, transmission=0.55, specular=0.5),
        "glass_clear": _principled("Clear glass", "#f4f7f2", 0.04, transmission=0.92, specular=0.5),
        "glass_amber": _principled("Amber glass", "#e7a24a", 0.06, transmission=0.88, specular=0.5),
        "rubber": _principled("Rubber", "#2c2622", 0.75, specular=0.2),
        "apple": _principled("Apple", "#c4382e", 0.42, specular=0.35),
        "pear": _principled("Pear", "#d2b84a", 0.4, specular=0.3),
        "lemon": _principled("Lemon", "#e6c63e", 0.38, specular=0.35),
        "orange": _principled("Orange", "#e08828", 0.45, specular=0.3),
        "leaf": _principled("Leaf", "#3f6b38", 0.55, specular=0.25),
        "loaf": _principled("Loaf", "#c49255", 0.7, specular=0.2),
        "bulb": _principled("Bulb", "#ffe1ad", 0.2, emission=6.0, emission_color="#ffd39a", specular=0.4),
        "cord": _principled("Cord", "#3d322b", 0.7, specular=0.2),
        "cavity": _principled("Cavity", "#120e0c", 0.55, specular=0.15),
    }
    textured = {
        "oak": _principled("Honey oak", "#c48945", 0.52, specular=0.3),
        "walnut": _principled("Walnut", "#6d4330", 0.5, specular=0.28),
        "stone": _principled("Honed stone", "#e0b88a", 0.38, specular=0.3),
        "paint": _principled("Cream paint", "#f4eadc", 0.46, specular=0.32),
        "enamel": _principled("Cream enamel", "#f7f2e8", 0.28, specular=0.48),
        "linen": _principled("Terracotta linen", "#c45b3e", 0.78, specular=0.15),
        "sage": _principled("Sage linen", "#3f6b45", 0.78, specular=0.15),
        "ceramic": _principled("Ceramic", "#f6f3ec", 0.28, specular=0.4),
    }
    for key, mat in textured.items():
        _link_image(mat, images[key])
    MATERIALS.update(flat)
    MATERIALS.update(textured)
    return MATERIALS


def assign(obj, key: str):
    mat = MATERIALS[key]
    obj.data.materials.clear()
    obj.data.materials.append(mat)


# --- studio -----------------------------------------------------------------

def fresh():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = int(os.environ.get("HEARTH_SAMPLES", "24"))
    scene.cycles.use_adaptive_sampling = True
    scene.cycles.adaptive_threshold = 0.04
    scene.cycles.use_denoising = True
    scene.cycles.max_bounces = 6
    scene.cycles.diffuse_bounces = 2
    scene.cycles.glossy_bounces = 3
    scene.cycles.transmission_bounces = 6
    scene.cycles.transparent_max_bounces = 6
    scene.cycles.volume_bounces = 0
    scene.cycles.caustics_reflective = False
    scene.cycles.caustics_refractive = False
    scene.cycles.sample_clamp_indirect = 6.0
    try:
        scene.cycles.denoiser = "OPENIMAGEDENOISE"
    except TypeError:
        pass
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.exposure = -0.15
    scene.view_settings.gamma = 1.0
    resolution = int(os.environ.get("HEARTH_RES", "640"))
    scene.render.resolution_x = resolution
    scene.render.resolution_y = resolution
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = False
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    scene.render.image_settings.compression = 15
    world = bpy.data.worlds.new("Studio")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes["Background"]
    bg.inputs["Color"].default_value = linear_rgb("#f4efe6")
    bg.inputs["Strength"].default_value = 0.55

    floor_mat = _principled("Studio floor", "#efe6d8", 0.92, specular=0.08)
    mesh = bpy.data.meshes.new("_floor")
    bm = bmesh.new()
    box(bm, 30, 30, 0.04, (0, 0, -0.02))
    bm.to_mesh(mesh)
    bm.free()
    floor = bpy.data.objects.new("_floor", mesh)
    floor.data.materials.append(floor_mat)
    bpy.context.scene.collection.objects.link(floor)

    cam_data = bpy.data.cameras.new("_cam")
    cam_data.lens = 58
    cam_data.sensor_width = 36
    cam_data.sensor_height = 36
    cam_data.sensor_fit = "HORIZONTAL"
    cam_data.clip_start = 0.01
    cam_data.clip_end = 80
    cam = bpy.data.objects.new("_cam", cam_data)
    bpy.context.scene.collection.objects.link(cam)
    scene.camera = cam

    def area(name, size, energy, color):
        light = bpy.data.lights.new(name, "AREA")
        light.shape = "RECTANGLE"
        light.size = size
        light.size_y = size * 0.7
        light.energy = energy
        light.color = hex_rgb(color)
        obj = bpy.data.objects.new(name, light)
        bpy.context.scene.collection.objects.link(obj)
        return obj

    area("_key", 1.6, 350, "#fff1df")
    area("_fill", 2.2, 140, "#f3efe6")
    area("_rim", 1.1, 220, "#ffe6c4")
    build_materials()
    return scene


def _bbox(obj):
    points = [obj.matrix_world @ Vector(corner) for corner in obj.bound_box]
    lo = Vector((min(p.x for p in points), min(p.y for p in points), min(p.z for p in points)))
    hi = Vector((max(p.x for p in points), max(p.y for p in points), max(p.z for p in points)))
    return lo, hi


def frame_and_render(obj, path: str):
    scene = bpy.context.scene
    lo, hi = _bbox(obj)
    center = (lo + hi) * 0.5
    radius = max((hi - lo).length * 0.5, 0.08)
    half_fov = math.atan((scene.camera.data.sensor_width * 0.5) / scene.camera.data.lens)
    distance = radius / math.sin(half_fov) * 1.18
    direction = Vector((0.72, -1.02, 0.74)).normalized()
    cam = scene.camera
    target = Vector((center.x, center.y, lo.z + (hi.z - lo.z) * 0.46))
    cam.location = target + direction * distance
    look = target - cam.location
    cam.rotation_euler = look.to_track_quat("-Z", "Y").to_euler()

    floor = bpy.data.objects["_floor"]
    floor.location = (center.x, center.y, lo.z - 0.02)

    key = bpy.data.objects["_key"]
    fill = bpy.data.objects["_fill"]
    rim = bpy.data.objects["_rim"]
    span = max(distance, 0.4)
    key.location = target + Vector((span * 0.7, -span * 0.9, span * 1.05))
    fill.location = target + Vector((-span * 1.1, -span * 0.4, span * 0.45))
    rim.location = target + Vector((-span * 0.3, span * 0.9, span * 0.85))
    for light, aim in ((key, target), (fill, target), (rim, target)):
        light.rotation_euler = (aim - light.location).to_track_quat("-Z", "Y").to_euler()
        # Energy tracks the square of the throw so a faucet and a fridge both sit in the same exposure.
        base = {"_key": 190, "_fill": 80, "_rim": 110}[light.name]
        light.data.energy = base * (span / 1.15) ** 2
        light.data.size = max(0.35, span * 0.55)

    for other in scene.objects:
        if other.type == "MESH" and not other.name.startswith("_"):
            other.hide_render = other.name != obj.name
    scene.render.filepath = path
    bpy.context.view_layer.update()
    bpy.ops.render.render(write_still=True)


def export_glb(obj, path: str):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    for other in bpy.context.view_layer.objects:
        other.select_set(other == obj)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.gltf(
        filepath=path,
        export_format="GLB",
        use_selection=True,
        export_apply=True,
        export_extras=True,
        export_yup=True,
        export_materials="EXPORT",
        export_image_format="AUTO",
        export_vertex_color="NONE",
        export_lights=False,
        export_cameras=False,
    )


def enable_gltf():
    import addon_utils

    addon_utils.enable("io_scene_gltf2")
