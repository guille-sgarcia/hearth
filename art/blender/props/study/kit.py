"""Shared mesh, material, and studio helpers for Hearth study props.

Original stylized forms. Warm materials, smooth shading, beveled edges.
Run from Blender via build_study.py. Not a standalone exporter.
"""

from __future__ import annotations

import array
import math
import random

import bpy
import bmesh
import mathutils
from mathutils import Vector

_MATS: dict[str, bpy.types.Material] = {}


def reset_scene() -> None:
    _MATS.clear()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0


def hex_color(value: str) -> tuple[float, float, float, float]:
    value = value.lstrip("#")
    rgb = tuple(int(value[i : i + 2], 16) / 255 for i in (0, 2, 4))
    return rgb + (1.0,)


def rgb(value: str) -> tuple[float, float, float]:
    return hex_color(value)[:3]


def lerp(a, b, t: float):
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(len(a)))


def link(obj: bpy.types.Object) -> bpy.types.Object:
    bpy.context.scene.collection.objects.link(obj)
    return obj


def assign(obj: bpy.types.Object, mat: bpy.types.Material | None) -> None:
    if mat is None or obj.data is None or not hasattr(obj.data, "materials"):
        return
    obj.data.materials.clear()
    obj.data.materials.append(mat)


def empty(name: str, parent=None, loc=(0.0, 0.0, 0.0)) -> bpy.types.Object:
    obj = bpy.data.objects.new(name, None)
    obj.empty_display_type = "PLAIN_AXES"
    obj.empty_display_size = 0.05
    obj.parent = parent
    obj.location = loc
    obj["hearth_status"] = "stylized"
    obj["hearth_kind"] = "study"
    return link(obj)


def finish_prop(root: bpy.types.Object) -> bpy.types.Object:
    root["hearth_kind"] = "study"
    root["hearth_id"] = root.name
    root["hearth_status"] = "stylized"
    root["hearth_note"] = "Original stylized study prop."
    plant(root)
    return root


def walk(root: bpy.types.Object):
    yield root
    for child in list(root.children):
        yield from walk(child)


def walk_meshes(root: bpy.types.Object):
    for obj in walk(root):
        if obj.type == "MESH" and obj.data and len(obj.data.vertices):
            yield obj


def plant(root: bpy.types.Object, margin: float = 0.0) -> None:
    """Sit the prop on z=0 and center its footprint on the origin."""
    bpy.context.view_layer.update()
    mins = Vector((1e9, 1e9, 1e9))
    maxs = Vector((-1e9, -1e9, -1e9))
    found = False
    for obj in walk_meshes(root):
        matrix = obj.matrix_world
        for vert in obj.data.vertices:
            world = matrix @ vert.co
            mins.x = min(mins.x, world.x)
            mins.y = min(mins.y, world.y)
            mins.z = min(mins.z, world.z)
            maxs.x = max(maxs.x, world.x)
            maxs.y = max(maxs.y, world.y)
            maxs.z = max(maxs.z, world.z)
            found = True
    if not found:
        return
    root.location.x += -0.5 * (mins.x + maxs.x)
    root.location.y += -0.5 * (mins.y + maxs.y)
    root.location.z += margin - mins.z
    bpy.context.view_layer.update()


def world_bounds(root: bpy.types.Object) -> tuple[Vector, Vector]:
    bpy.context.view_layer.update()
    mins = Vector((1e9, 1e9, 1e9))
    maxs = Vector((-1e9, -1e9, -1e9))
    for obj in walk_meshes(root):
        matrix = obj.matrix_world
        for vert in obj.data.vertices:
            world = matrix @ vert.co
            for axis in range(3):
                mins[axis] = min(mins[axis], world[axis])
                maxs[axis] = max(maxs[axis], world[axis])
    return mins, maxs


def _smooth(mesh: bpy.types.Mesh) -> None:
    for poly in mesh.polygons:
        poly.use_smooth = True
    try:
        mesh.use_auto_smooth = True
        mesh.auto_smooth_angle = math.radians(55)
    except Exception:
        pass


def _commit(name: str, bm: bmesh.types.BMesh) -> bpy.types.Object:
    mesh = bpy.data.meshes.new(name)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    _smooth(mesh)
    obj = bpy.data.objects.new(name, mesh)
    return link(obj)


def _ensure_uv(bm: bmesh.types.BMesh):
    layer = bm.loops.layers.uv.active
    if layer is None:
        layer = bm.loops.layers.uv.new("UVMap")
    return layer


def _uv_box(bm: bmesh.types.BMesh, scale: float) -> None:
    if not bm.faces:
        return
    bm.normal_update()
    layer = _ensure_uv(bm)
    for face in bm.faces:
        normal = face.normal
        if abs(normal.z) >= abs(normal.x) and abs(normal.z) >= abs(normal.y):
            axes = (0, 1)
        elif abs(normal.x) >= abs(normal.y):
            axes = (1, 2)
        else:
            axes = (0, 2)
        for loop in face.loops:
            co = loop.vert.co
            loop[layer].uv = (co[axes[0]] * scale, co[axes[1]] * scale)


def _uv_cylinder(bm: bmesh.types.BMesh, scale: float) -> None:
    layer = _ensure_uv(bm)
    for face in bm.faces:
        for loop in face.loops:
            co = loop.vert.co
            u = math.atan2(co.y, co.x) / (2 * math.pi)
            loop[layer].uv = (u * 2.0, co.z * scale)


def _uv_sphere(bm: bmesh.types.BMesh) -> None:
    layer = _ensure_uv(bm)
    for face in bm.faces:
        for loop in face.loops:
            co = loop.vert.co.normalized()
            u = 0.5 + math.atan2(co.x, co.y) / (2 * math.pi)
            v = 0.5 - math.asin(max(-1.0, min(1.0, co.z))) / math.pi
            loop[layer].uv = (u, v)


def _uv_projected(bm: bmesh.types.BMesh, mode: str) -> None:
    """Map a dominant face to 0..1 so a picture sits upright."""
    layer = _ensure_uv(bm)
    coords = [vert.co for vert in bm.verts]
    if not coords:
        return
    if mode == "front":
        xs = [co.x for co in coords]
        zs = [co.z for co in coords]
        span_u = max(xs) - min(xs) or 1.0
        span_v = max(zs) - min(zs) or 1.0
        origin_u, origin_v = min(xs), min(zs)

        def uv_of(co):
            return ((co.x - origin_u) / span_u, (co.z - origin_v) / span_v)

    else:
        xs = [co.x for co in coords]
        ys = [co.y for co in coords]
        span_u = max(xs) - min(xs) or 1.0
        span_v = max(ys) - min(ys) or 1.0
        origin_u, origin_v = min(xs), min(ys)

        def uv_of(co):
            return ((co.x - origin_u) / span_u, (co.y - origin_v) / span_v)

    for face in bm.faces:
        for loop in face.loops:
            loop[layer].uv = uv_of(loop.vert.co)


def _bevel(bm: bmesh.types.BMesh, edges, radius: float, segments: int) -> None:
    if radius <= 0 or not edges:
        return
    unique = []
    seen = set()
    for edge in edges:
        if edge in seen:
            continue
        seen.add(edge)
        unique.append(edge)
    try:
        bmesh.ops.bevel(
            bm,
            geom=unique,
            offset=radius,
            segments=segments,
            profile=0.56,
            affect="EDGES",
            clamp_overlap=True,
        )
    except TypeError:
        try:
            bmesh.ops.bevel(bm, geom=list(edges), offset=radius, segments=segments, profile=0.56)
        except Exception as error:
            print("bevel skipped", error)
    except Exception as error:
        print("bevel skipped", error)


def _place(obj, parent, loc, rot) -> bpy.types.Object:
    obj.parent = parent
    obj.location = loc
    if rot is not None:
        obj.rotation_mode = "XYZ"
        obj.rotation_euler = rot
    return obj


def box(parent, name, size, loc=(0, 0, 0), mat=None, bevel=0.003, segments=2, rot=(0, 0, 0), uv=3.2):
    sx, sy, sz = (max(v, 0.0015) for v in size)
    radius = min(bevel, sx * 0.42, sy * 0.42, sz * 0.42)
    bm = bmesh.new()
    result = bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=(sx, sy, sz), verts=result["verts"])
    edges = []
    for vert in result["verts"]:
        edges.extend(vert.link_edges)
    _bevel(bm, edges, radius, segments)
    _uv_box(bm, uv)
    obj = _commit(name, bm)
    assign(obj, mat)
    return _place(obj, parent, loc, rot)


def cylinder(parent, name, radius, depth, loc=(0, 0, 0), mat=None, segments=24, rot=(0, 0, 0), uv=3.0):
    bm = bmesh.new()
    bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segments,
        radius1=max(radius, 0.0008),
        radius2=max(radius, 0.0008),
        depth=max(depth, 0.0008),
    )
    _uv_cylinder(bm, uv)
    obj = _commit(name, bm)
    assign(obj, mat)
    return _place(obj, parent, loc, rot)


def cone(parent, name, r1, r2, depth, loc=(0, 0, 0), mat=None, segments=20, rot=(0, 0, 0)):
    bm = bmesh.new()
    bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segments,
        radius1=max(r1, 0.0006),
        radius2=max(r2, 0.0006),
        depth=max(depth, 0.0008),
    )
    _uv_cylinder(bm, 3.0)
    obj = _commit(name, bm)
    assign(obj, mat)
    return _place(obj, parent, loc, rot)


def sphere(parent, name, radius, loc=(0, 0, 0), mat=None, scale=(1, 1, 1), segments=24, rings=16, rot=(0, 0, 0)):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=segments, v_segments=rings, radius=max(radius, 0.001))
    if scale != (1, 1, 1):
        bmesh.ops.scale(bm, vec=scale, verts=list(bm.verts))
    _uv_sphere(bm)
    obj = _commit(name, bm)
    assign(obj, mat)
    return _place(obj, parent, loc, rot)


def torus(parent, name, major, minor, loc=(0, 0, 0), mat=None, rot=(0, 0, 0), major_seg=32, minor_seg=10):
    bm = bmesh.new()
    rings = []
    for i in range(major_seg):
        angle = 2 * math.pi * i / major_seg
        ca, sa = math.cos(angle), math.sin(angle)
        ring = []
        for j in range(minor_seg):
            beta = 2 * math.pi * j / minor_seg
            radial = major + minor * math.cos(beta)
            ring.append(bm.verts.new((radial * ca, radial * sa, minor * math.sin(beta))))
        rings.append(ring)
    for i in range(major_seg):
        nxt = (i + 1) % major_seg
        for j in range(minor_seg):
            j2 = (j + 1) % minor_seg
            try:
                bm.faces.new((rings[i][j], rings[nxt][j], rings[nxt][j2], rings[i][j2]))
            except ValueError:
                pass
    _uv_cylinder(bm, 2.0)
    obj = _commit(name, bm)
    assign(obj, mat)
    return _place(obj, parent, loc, rot)


def revolve(parent, name, polygon, mat=None, segments=28, loc=(0, 0, 0), rot=(0, 0, 0)):
    """Revolve a closed (radius, z) polygon into a solid of revolution."""
    bm = bmesh.new()
    count = len(polygon)
    rings = []
    for radius, z in polygon:
        radius = max(radius, 0.0004)
        ring = []
        for i in range(segments):
            angle = 2 * math.pi * i / segments
            ring.append(bm.verts.new((radius * math.cos(angle), radius * math.sin(angle), z)))
        rings.append(ring)
    for i in range(count):
        nxt = (i + 1) % count
        for j in range(segments):
            j2 = (j + 1) % segments
            try:
                bm.faces.new((rings[i][j], rings[i][j2], rings[nxt][j2], rings[nxt][j]))
            except ValueError:
                pass
    _uv_cylinder(bm, 3.0)
    obj = _commit(name, bm)
    assign(obj, mat)
    return _place(obj, parent, loc, rot)


def lathe(parent, name, profile, mat=None, segments=28, loc=(0, 0, 0), rot=(0, 0, 0)):
    """Profile is (radius, z) from bottom to top. Caps close the ends."""
    bm = bmesh.new()
    rings = []
    for radius, z in profile:
        ring = []
        for i in range(segments):
            angle = 2 * math.pi * i / segments
            ring.append(bm.verts.new((max(radius, 0.0) * math.cos(angle), max(radius, 0.0) * math.sin(angle), z)))
        rings.append(ring)
    for i in range(len(rings) - 1):
        for j in range(segments):
            j2 = (j + 1) % segments
            try:
                bm.faces.new((rings[i][j], rings[i][j2], rings[i + 1][j2], rings[i + 1][j]))
            except ValueError:
                pass
    if profile[0][0] > 1e-4:
        try:
            bm.faces.new([rings[0][j] for j in range(segments - 1, -1, -1)])
        except ValueError:
            pass
    if profile[-1][0] > 1e-4:
        try:
            bm.faces.new(rings[-1])
        except ValueError:
            pass
    _uv_cylinder(bm, 3.0)
    obj = _commit(name, bm)
    assign(obj, mat)
    return _place(obj, parent, loc, rot)


def extrude_xz(parent, name, points, depth, mat=None, y0=0.0, arch=0.0, bevel=0.0, segments=2):
    """Extrude an (x, z) outline along +Y. arch bulges the front (low Y) face."""
    bm = bmesh.new()
    verts = [bm.verts.new((x, y0, z)) for x, z in points]
    face = bm.faces.new(verts)
    extruded = bmesh.ops.extrude_face_region(bm, geom=[face])
    new_verts = [item for item in extruded["geom"] if isinstance(item, bmesh.types.BMVert)]
    bmesh.ops.translate(bm, vec=(0.0, depth, 0.0), verts=new_verts)
    if arch > 0 and points:
        cx = sum(p[0] for p in points) / len(points)
        cz = sum(p[1] for p in points) / len(points)
        max_r = max(math.hypot(p[0] - cx, p[1] - cz) for p in points) or 1.0
        for vert in verts:
            falloff = 1.0 - (math.hypot(vert.co.x - cx, vert.co.z - cz) / max_r) ** 2
            vert.co.y -= arch * max(0.0, falloff)
    if bevel > 0:
        _bevel(bm, list(bm.edges), bevel, segments)
    _uv_box(bm, 2.4)
    obj = _commit(name, bm)
    assign(obj, mat)
    return _place(obj, parent, loc=(0, 0, 0), rot=(0, 0, 0))


def tube(parent, name, points, radius, mat=None, segments=8):
    pts = [Vector(p) for p in points]
    if len(pts) < 2:
        raise ValueError("tube needs two points")
    bm = bmesh.new()
    rings = []
    for index, point in enumerate(pts):
        if index == 0:
            tangent = (pts[1] - pts[0]).normalized()
        elif index == len(pts) - 1:
            tangent = (pts[-1] - pts[-2]).normalized()
        else:
            tangent = (pts[index + 1] - pts[index - 1]).normalized()
        helper = Vector((0.0, 0.0, 1.0))
        if abs(tangent.dot(helper)) > 0.92:
            helper = Vector((0.0, 1.0, 0.0))
        side = tangent.cross(helper).normalized()
        up = tangent.cross(side).normalized()
        ring = []
        for step in range(segments):
            angle = 2 * math.pi * step / segments
            offset = (side * math.cos(angle) + up * math.sin(angle)) * radius
            ring.append(bm.verts.new(point + offset))
        rings.append(ring)
    for index in range(len(rings) - 1):
        for step in range(segments):
            nxt = (step + 1) % segments
            try:
                bm.faces.new((rings[index][step], rings[index][nxt], rings[index + 1][nxt], rings[index + 1][step]))
            except ValueError:
                pass
    try:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])
    except ValueError:
        pass
    obj = _commit(name, bm)
    assign(obj, mat)
    return _place(obj, parent, (0, 0, 0), (0, 0, 0))


def arc_points(radius, a0, a1, count, center=(0, 0, 0), plane="yz"):
    cx, cy, cz = center
    pts = []
    steps = max(count, 2)
    for i in range(steps):
        t = a0 + (a1 - a0) * i / (steps - 1)
        if plane == "yz":
            pts.append((cx, cy + radius * math.sin(t), cz + radius * math.cos(t)))
        elif plane == "xy":
            pts.append((cx + radius * math.cos(t), cy + radius * math.sin(t), cz))
        else:
            pts.append((cx + radius * math.sin(t), cy, cz + radius * math.cos(t)))
    return pts


def beam(parent, name, start, end, width, depth, mat=None, bevel=0.0015):
    a = Vector(start)
    b = Vector(end)
    length = max((b - a).length, 0.004)
    obj = box(
        parent,
        name,
        (width, depth, length),
        loc=(0, 0, 0),
        mat=mat,
        bevel=min(bevel, width * 0.4, depth * 0.4, length * 0.2),
        segments=1,
    )
    obj.location = (a + b) * 0.5
    obj.rotation_mode = "QUATERNION"
    obj.rotation_quaternion = (b - a).normalized().to_track_quat("Z", "Y")
    return obj


def shell(parent, name, width, height, thick, curl, mat=None, loc=(0, 0, 0), rot=(0, 0, 0), nx=12, nz=8):
    """Curved plate. Front faces -Y, wings curl toward +Y."""
    bm = bmesh.new()
    rows = []
    for iz in range(nz + 1):
        row = []
        vz = -height / 2 + height * iz / nz
        zn = vz / (height / 2 + 1e-8)
        for ix in range(nx + 1):
            vx = -width / 2 + width * ix / nx
            xn = vx / (width / 2 + 1e-8)
            vy = curl * xn * xn + 0.018 * zn * zn
            row.append(bm.verts.new((vx, vy, vz)))
        rows.append(row)
    faces = []
    for iz in range(nz):
        for ix in range(nx):
            try:
                face = bm.faces.new((rows[iz][ix], rows[iz + 1][ix], rows[iz + 1][ix + 1], rows[iz][ix + 1]))
                faces.append(face)
            except ValueError:
                pass
    if faces:
        extruded = bmesh.ops.extrude_face_region(bm, geom=faces)
        moved = [item for item in extruded["geom"] if isinstance(item, bmesh.types.BMVert)]
        bmesh.ops.translate(bm, vec=(0.0, thick, 0.0), verts=moved)
    _uv_box(bm, 2.0)
    obj = _commit(name, bm)
    assign(obj, mat)
    return _place(obj, parent, loc, rot)


def half_shell(parent, name, radius, length, thick, mat=None, loc=(0, 0, 0), rot=(0, 0, 0), segments=18):
    """Hollow half-cylinder along X, opening downward."""
    bm = bmesh.new()
    outer = []
    inner = []
    for end, x in enumerate((-length / 2, length / 2)):
        outer.append([])
        inner.append([])
        for i in range(segments + 1):
            angle = math.pi * i / segments
            y = math.cos(angle)
            z = math.sin(angle)
            outer[end].append(bm.verts.new((x, radius * y, radius * z)))
            inner[end].append(bm.verts.new((x, (radius - thick) * y, (radius - thick) * z)))
    for i in range(segments):
        try:
            bm.faces.new((outer[0][i], outer[0][i + 1], outer[1][i + 1], outer[1][i]))
            bm.faces.new((inner[0][i + 1], inner[0][i], inner[1][i], inner[1][i + 1]))
        except ValueError:
            pass
    for end in (0, 1):
        order = range(segments) if end == 0 else range(segments - 1, -1, -1)
        # end caps are fanned as quads between inner and outer
        step = 1
        for i in range(segments):
            a, b = i, i + 1
            if end == 0:
                quad = (outer[end][a], inner[end][a], inner[end][b], outer[end][b])
            else:
                quad = (outer[end][b], inner[end][b], inner[end][a], outer[end][a])
            try:
                bm.faces.new(quad)
            except ValueError:
                pass
    # rims at the two straight edges (angle 0 and pi)
    for i in (0, segments):
        try:
            if i == 0:
                bm.faces.new((outer[0][i], outer[1][i], inner[1][i], inner[0][i]))
            else:
                bm.faces.new((outer[1][i], outer[0][i], inner[0][i], inner[1][i]))
        except ValueError:
            pass
    obj = _commit(name, bm)
    assign(obj, mat)
    return _place(obj, parent, loc, rot)


def picture(parent, name, sx, sz, image_mat, loc=(0, 0, 0), rot=(0, 0, 0), depth=0.004):
    """Thin panel whose faces carry a 0..1 picture."""
    bm = bmesh.new()
    result = bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=(sx, depth, sz), verts=result["verts"])
    _uv_projected(bm, "front")
    obj = _commit(name, bm)
    assign(obj, image_mat)
    return _place(obj, parent, loc, rot)


def paint_image(name: str, width: int, height: int, fn) -> bpy.types.Image:
    image = bpy.data.images.new(name, width=width, height=height, alpha=False)
    buf = array.array("f", [0.0]) * (width * height * 4)
    for y in range(height):
        for x in range(width):
            red, green, blue = fn(x, y, width, height)
            i = (y * width + x) * 4
            buf[i] = red
            buf[i + 1] = green
            buf[i + 2] = blue
            buf[i + 3] = 1.0
    image.pixels.foreach_set(buf)
    image.pack()
    return image


def _hash_noise(x: int, y: int) -> float:
    value = math.sin(x * 12.9898 + y * 78.233) * 43758.5453
    return value - math.floor(value)


def wood_image(name: str, color: str, seed: int) -> bpy.types.Image:
    base = rgb(color)
    rng = random.Random(seed)
    pores = [rng.random() for _ in range(14)]

    def fn(x, y, w, h):
        u = x / w
        v = y / h
        ring = 0.5 + 0.5 * math.sin(u * 22.0 + 1.6 * math.sin(v * 7.0 + seed))
        streak = 0.5 + 0.5 * math.sin(v * 5.0 + math.sin(u * 12.0))
        shade = 0.9 + 0.1 * (0.55 * ring + 0.45 * streak)
        for pore in pores:
            dist = abs(((v - pore + 0.08 * math.sin(u * 10)) % 1.0) - 0.0)
            dist = min(dist, 1.0 - dist)
            if dist < 0.006:
                shade *= 0.72
        grain = 0.03 * (_hash_noise(x, y) - 0.5)
        return tuple(min(1.0, max(0.0, base[i] * shade + grain)) for i in range(3))

    return paint_image(name, 128, 128, fn)


def mottled_image(name: str, color: str, scale: float, seed: int) -> bpy.types.Image:
    base = rgb(color)

    def fn(x, y, w, h):
        n = _hash_noise(int(x * scale) + seed * 17, int(y * scale) + seed * 3)
        blot = 0.5 + 0.5 * math.sin(x * 0.17 + seed) * math.cos(y * 0.13)
        shade = 0.86 + 0.14 * blot + 0.06 * (n - 0.5)
        return tuple(min(1.0, max(0.0, c * shade)) for c in base)

    return paint_image(name, 96, 96, fn)


def material(
    name: str,
    color: str,
    roughness: float = 0.55,
    metallic: float = 0.0,
    specular: float = 0.35,
    transmission: float = 0.0,
    emission: float = 0.0,
    emission_color: str | None = None,
    coat: float = 0.0,
    image: bpy.types.Image | None = None,
) -> bpy.types.Material:
    cached = _MATS.get(name)
    if cached is not None:
        return cached
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = hex_color(color)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = specular
    if transmission > 0 and "Transmission Weight" in bsdf.inputs:
        bsdf.inputs["Transmission Weight"].default_value = transmission
    if "IOR" in bsdf.inputs and transmission > 0:
        bsdf.inputs["IOR"].default_value = 1.45
    if emission > 0:
        bsdf.inputs["Emission Strength"].default_value = emission
        bsdf.inputs["Emission Color"].default_value = hex_color(emission_color or color)
    if coat > 0 and "Coat Weight" in bsdf.inputs:
        bsdf.inputs["Coat Weight"].default_value = coat
        if "Coat Roughness" in bsdf.inputs:
            bsdf.inputs["Coat Roughness"].default_value = 0.32
    if image is not None:
        tex = mat.node_tree.nodes.new("ShaderNodeTexImage")
        tex.image = image
        tex.interpolation = "Smart"
        mat.node_tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
        if emission > 0 and "Emission Color" in bsdf.inputs:
            mat.node_tree.links.new(tex.outputs["Color"], bsdf.inputs["Emission Color"])
    mat["hearth_status"] = "stylized"
    _MATS[name] = mat
    return mat


def wood(kind: str = "walnut"):
    colors = {
        "walnut": "#6d4330",
        "oak": "#c9a56e",
        "cherry": "#8e4c34",
        "dark": "#3c2922",
        "spruce": "#ead7b4",
        "mahogany": "#6a332c",
    }
    seeds = {"walnut": 2, "oak": 5, "cherry": 8, "dark": 3, "spruce": 11, "mahogany": 13}
    name = f"wood_{kind}"
    if name in _MATS:
        return _MATS[name]
    image = wood_image(f"tex_{name}", colors[kind], seeds.get(kind, 1))
    return material(name, colors[kind], roughness=0.48, specular=0.3, image=image)


def leather(kind: str = "cognac"):
    colors = {"cognac": "#8d4b2e", "dark": "#3a2922", "tan": "#c49262", "olive": "#5d6244"}
    name = f"leather_{kind}"
    if name in _MATS:
        return _MATS[name]
    image = mottled_image(f"tex_{name}", colors[kind], 1.4, seed=4)
    return material(name, colors[kind], roughness=0.52, specular=0.38, coat=0.14, image=image)


def paper():
    name = "paper"
    if name in _MATS:
        return _MATS[name]
    image = mottled_image("tex_paper", "#f6f0e4", 2.2, seed=2)
    return material(name, "#f6f0e4", roughness=0.78, specular=0.18, image=image)


def cloth(color: str):
    name = f"cloth_{color}"
    if name in _MATS:
        return _MATS[name]
    image = mottled_image(f"tex_{name}", color, 1.8, seed=sum(ord(c) for c in color) % 20)
    return material(name, color, roughness=0.66, specular=0.22, image=image)


def brass():
    return material("brass", "#d4b15e", roughness=0.28, metallic=0.92, specular=0.55)


def bronze():
    return material("bronze", "#8a6238", roughness=0.38, metallic=0.84, specular=0.45)


def enamel():
    return material("enamel", "#f4efe6", roughness=0.22, specular=0.5, coat=0.25)


def ceramic():
    return material("ceramic", "#f3e7d4", roughness=0.38, specular=0.4)


def ink():
    return material("ink", "#1c140f", roughness=0.4, specular=0.3)


def rubber():
    return material("rubber", "#2c241e", roughness=0.72, specular=0.15)


def glass():
    return material("glass", "#f8f6f2", roughness=0.04, specular=0.5, transmission=0.9)


def green_glass():
    # Matte enough that studio lights don't wash the shade out to mint.
    return material("green_glass", "#1b7a46", roughness=0.55, specular=0.12, transmission=0.0)


def bulb():
    return material("bulb", "#ffe0b8", roughness=0.35, emission=0.4, emission_color="#ffd7a4")


def amber_light():
    return material("amber_light", "#ffb03a", roughness=0.3, emission=2.4, emission_color="#ffb03a")


def image_material(name: str, image: bpy.types.Image, roughness=0.55, emission=0.0):
    return material(name, "#ffffff", roughness=roughness, specular=0.25, emission=emission, image=image)


def landscape_image(name: str, sun=(0.74, 0.74), hill="#6d8a56", tree=True) -> bpy.types.Image:
    sky_top = rgb("#f3c9a2")
    sky_low = rgb("#f8e7d2")
    far_hill = rgb(hill)
    near_hill = rgb("#8d6a45")
    path = rgb("#e4c89a")
    leaf = rgb("#3f6a3e")
    trunk = rgb("#6a4632")

    def fn(x, y, w, h):
        u = x / max(w - 1, 1)
        v = y / max(h - 1, 1)
        horizon = 0.40 + 0.035 * math.sin(u * 7.0) + 0.02 * math.sin(u * 17.0 + 1.2)
        if v > horizon:
            t = (v - horizon) / max(0.01, 1.0 - horizon)
            col = lerp(sky_low, sky_top, t)
            du = u - sun[0]
            dv = v - sun[1]
            if du * du + dv * dv < 0.012:
                col = rgb("#f6d78a")
            elif du * du + dv * dv < 0.02:
                col = lerp(col, rgb("#f6d78a"), 0.45)
            return col
        ridge = 0.22 + 0.05 * math.sin(u * 5.0 + 0.4)
        if v > ridge:
            return tuple(c * (0.92 + 0.08 * math.sin(u * 30)) for c in far_hill)
        col = tuple(c * (0.9 + 0.1 * math.sin(u * 22 + v * 8)) for c in near_hill)
        if abs(u - 0.48) < 0.045 + v * 0.02 and v < 0.24:
            col = path
        if tree and abs(u - 0.30) < 0.012 and v < 0.34:
            col = trunk
        if tree and (u - 0.30) ** 2 / 0.02 + (v - 0.36) ** 2 / 0.035 < 1:
            col = tuple(c * (0.85 + 0.15 * _hash_noise(x, y)) for c in leaf)
        return col

    return paint_image(name, 160, 128, fn)


def globe_image() -> bpy.types.Image:
    ocean = rgb("#1f6e78")
    shallow = rgb("#3e9a96")
    land = rgb("#e6c48a")
    forest = rgb("#5f7d42")
    highland = rgb("#c49255")
    masses = (
        (0.18, 0.58, 0.09, 0.20),
        (0.24, 0.36, 0.055, 0.13),
        (0.46, 0.62, 0.07, 0.12),
        (0.50, 0.42, 0.055, 0.16),
        (0.55, 0.28, 0.04, 0.07),
        (0.70, 0.60, 0.13, 0.14),
        (0.78, 0.40, 0.07, 0.11),
        (0.86, 0.58, 0.045, 0.08),
        (0.62, 0.72, 0.05, 0.04),
    )

    def fn(x, y, w, h):
        u = x / max(w - 1, 1)
        v = y / max(h - 1, 1)
        shade = 0.92 + 0.08 * math.sin(u * 18 + v * 6)
        col = tuple(c * shade for c in ocean)
        cover = 0.0
        forest_mix = 0.0
        for cx, cy, rx, ry in masses:
            d = ((u - cx) / rx) ** 2 + ((v - cy) / ry) ** 2
            edge = max(0.0, 1.0 - d)
            # break the ellipse so coasts are not perfect ovals
            edge *= 0.82 + 0.18 * math.sin(u * 40 + cy * 12) * math.cos(v * 28)
            if edge > cover:
                cover = edge
                forest_mix = 0.5 + 0.5 * math.sin(u * 22 + v * 16 + cx * 8)
        if cover > 0.05:
            ground = lerp(highland, land, 0.7)
            if forest_mix > 0.55 and 0.28 < v < 0.72:
                ground = lerp(ground, forest, 0.5)
            col = lerp(shallow, ground, min(1.0, (cover - 0.05) / 0.2))
        lon = abs((u * 12) % 1.0)
        lat = abs((v * 6) % 1.0)
        if min(lon, 1 - lon) < 0.012 or min(lat, 1 - lat) < 0.018:
            col = tuple(c * 0.78 for c in col)
        return col

    return paint_image("globe_tex", 256, 128, fn)


def ruled_image() -> bpy.types.Image:
    cream = rgb("#f7f2e6")
    line = rgb("#c9bfae")
    margin = rgb("#e0b4b0")

    def fn(x, y, w, h):
        u = x / max(w - 1, 1)
        v = y / max(h - 1, 1)
        col = cream
        if (y % 7) == 0 and 0.08 < v < 0.94:
            col = line
        if abs(u - 0.12) < 0.006:
            col = margin
        if u < 0.04:
            col = tuple(c * 0.94 for c in col)
        return col

    return paint_image("ruled_tex", 128, 96, fn)


def cork_image() -> bpy.types.Image:
    base = rgb("#c79a68")

    def fn(x, y, w, h):
        n = _hash_noise(x, y)
        speck = _hash_noise(x // 2, y // 2)
        shade = 0.82 + 0.18 * n
        if speck > 0.86:
            shade *= 0.75
        return tuple(min(1.0, c * shade) for c in base)

    return paint_image("cork_tex", 96, 96, fn)


def staff_image() -> bpy.types.Image:
    """Fallback page of staves. Notes are also modeled."""
    cream = rgb("#f7f3e8")
    ink_c = rgb("#2c2420")

    def fn(x, y, w, h):
        v = y / max(h - 1, 1)
        col = cream
        for staff in (0.28, 0.68):
            for line_i in range(5):
                lv = staff + line_i * 0.028
                if abs(v - lv) < 0.004 and 0.08 < x / w < 0.92:
                    col = ink_c
        return col

    return paint_image("staff_tex", 160, 120, fn)


def letter_image() -> bpy.types.Image:
    cream = rgb("#f6f1e6")
    ink_c = rgb("#4a4038")

    def fn(x, y, w, h):
        u = x / max(w - 1, 1)
        v = y / max(h - 1, 1)
        col = cream
        if 0.12 < u < 0.88 and 0.12 < v < 0.9 and (y % 6) < 2 and (x + y) % 17 > 4:
            col = ink_c
        return col

    return paint_image("letter_tex", 96, 128, fn)


def cloth_grille_image() -> bpy.types.Image:
    a = rgb("#6e4a32")
    b = rgb("#c6a36a")

    def fn(x, y, w, h):
        return a if ((x // 2) + (y // 2)) % 2 == 0 else b

    return paint_image("grille_tex", 64, 64, fn)


def ruled_paper():
    name = "ruled_paper"
    if name in _MATS:
        return _MATS[name]
    return image_material(name, ruled_image(), roughness=0.8)


def cork():
    name = "cork"
    if name in _MATS:
        return _MATS[name]
    return image_material(name, cork_image(), roughness=0.84)


def grille():
    name = "grille"
    if name in _MATS:
        return _MATS[name]
    return image_material(name, cloth_grille_image(), roughness=0.7)


def look_at(obj: bpy.types.Object, target: Vector) -> None:
    direction = Vector(target) - obj.location
    obj.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()


def prepare_studio(scene: bpy.types.Scene) -> bpy.types.Object:
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 64
    scene.cycles.use_adaptive_sampling = True
    scene.cycles.adaptive_threshold = 0.02
    scene.cycles.use_denoising = False
    scene.cycles.diffuse_bounces = 3
    scene.cycles.glossy_bounces = 2
    scene.cycles.transmission_bounces = 8
    scene.cycles.transparent_max_bounces = 8
    try:
        scene.view_settings.view_transform = "AgX"
        scene.view_settings.look = "AgX - Medium High Contrast"
    except Exception:
        scene.view_settings.view_transform = "Filmic"
    scene.view_settings.exposure = 0.35
    scene.render.resolution_x = 640
    scene.render.resolution_y = 560
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"

    world = bpy.data.worlds.new("study_world")
    scene.world = world
    world.use_nodes = True
    background = world.node_tree.nodes["Background"]
    background.inputs["Color"].default_value = hex_color("#f4efe6")
    background.inputs["Strength"].default_value = 0.22

    floor = box(None, "studio_floor", (40, 40, 0.02), loc=(0, 0, -0.012), mat=material("studio_floor", "#f4efe6", 1.0, specular=0.02), bevel=0)
    floor.hide_select = True
    floor.is_shadow_catcher = True
    scene.render.film_transparent = True
    scene.render.image_settings.color_mode = "RGBA"

    def area(name, loc, energy, size, color):
        light_data = bpy.data.lights.new(name, "AREA")
        light_data.energy = energy
        light_data.size = size
        light_data.color = color
        obj = bpy.data.objects.new(name, light_data)
        obj.location = loc
        link(obj)
        look_at(obj, Vector((0.0, 0.0, 0.35)))
        return obj

    area("key", (1.7, -2.15, 2.35), 420, 1.7, (1.0, 0.93, 0.84))
    area("fill", (-2.1, -1.35, 1.55), 140, 2.4, (1.0, 0.96, 0.9))
    area("rim", (-0.8, 2.3, 1.9), 180, 1.15, (1.0, 0.86, 0.72))
    area("top", (0.15, -0.25, 3.1), 160, 2.6, (1.0, 0.95, 0.88))

    cam_data = bpy.data.cameras.new("study_cam")
    cam_data.lens = 85
    cam_data.clip_start = 0.01
    cam_data.clip_end = 80
    cam = bpy.data.objects.new("study_cam", cam_data)
    link(cam)
    scene.camera = cam
    return cam


def frame_camera(cam: bpy.types.Object, root: bpy.types.Object) -> None:
    from bpy_extras.object_utils import world_to_camera_view

    mins, maxs = world_bounds(root)
    center = (mins + maxs) * 0.5
    center.z = mins.z * 0.42 + maxs.z * 0.58
    direction = Vector((0.78, -1.12, 0.62)).normalized()
    radius = max((maxs - mins).length * 0.5, 0.08)
    dist = radius * 6.5
    scene = bpy.context.scene
    for _ in range(4):
        cam.location = center + direction * dist
        look_at(cam, center)
        bpy.context.view_layer.update()
        xs = []
        ys = []
        for obj in walk_meshes(root):
            matrix = obj.matrix_world
            for vert in obj.data.vertices:
                co = world_to_camera_view(scene, cam, matrix @ vert.co)
                if co.z < 0:
                    continue
                xs.append(co.x)
                ys.append(co.y)
        if not xs:
            break
        span = max(max(xs) - min(xs), max(ys) - min(ys), 0.05)
        # also keep the frame from clipping the top or bottom
        pad = max(max(xs) - 0.9, 0.1 - min(xs), max(ys) - 0.9, 0.1 - min(ys), 0.0)
        dist *= max(span / 0.70, 1.0 + pad)
    cam.location = center + direction * dist
    look_at(cam, center)
    bpy.context.view_layer.update()
