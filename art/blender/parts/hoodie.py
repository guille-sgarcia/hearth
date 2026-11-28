"""Original Hearth hoodie, authored in Blender.

A stylized life-sim garment: hood, long sleeves, and a ribbed hem.
The mesh is original. It is not copied from any existing game asset.

Run:
  blender --background --python art/blender/parts/hoodie.py -- \\
      --hero /path/hoodie.png --review /tmp/hoodie-review
"""

from __future__ import annotations

import array
import math
import os
import sys
import traceback

import bpy
import bmesh
from mathutils import Matrix, Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
GLB_PATH = os.path.join(ROOT, "public", "models", "parts", "hoodie.glb")

# Relaxed standing pose, meters, Z up, facing -Y.
# Hip-length body, dropped shoulders, hood clearing a stylized head.
KEYS = [
    (0.908, 0.198, 0.150, 0.140),
    (0.990, 0.214, 0.162, 0.150),
    (1.110, 0.200, 0.152, 0.142),
    (1.200, 0.210, 0.160, 0.148),
    (1.300, 0.222, 0.166, 0.152),
    (1.375, 0.236, 0.158, 0.154),
    (1.430, 0.160, 0.132, 0.124),
    (1.478, 0.116, 0.102, 0.094),
]
NECK_Z, NECK_RX, NECK_YF, NECK_YB = KEYS[-1]
HEM_Z0, HEM_Z1 = 0.888, 0.978
OPEN_C = Vector((0.0, -0.132, 1.568))
OPEN_RX, OPEN_RZ = 0.152, 0.162
HEAD_C = Vector((0.0, -0.02, 1.565))
HEAD_R = Vector((0.122, 0.132, 0.152))

SHELL = (0.300, 0.055, 0.078)  # deep wine fleece
RIB = (0.210, 0.036, 0.052)
LINING = (0.910, 0.835, 0.745)
CORD = (0.830, 0.780, 0.710)
ZIP = (0.120, 0.085, 0.082)
PULL = (0.450, 0.400, 0.360)


def hex_rgba(rgb, a=1.0):
    return (rgb[0], rgb[1], rgb[2], a)


def smoothstep(a, b, x):
    if a == b:
        return 0.0
    t = max(0.0, min(1.0, (x - a) / (b - a)))
    return t * t * (3.0 - 2.0 * t)


def profile_at(z):
    if z <= KEYS[0][0]:
        return KEYS[0][1:]
    if z >= KEYS[-1][0]:
        return KEYS[-1][1:]
    for i in range(len(KEYS) - 1):
        z0, z1 = KEYS[i][0], KEYS[i + 1][0]
        if z0 <= z <= z1:
            t = smoothstep(z0, z1, z)
            a, b = KEYS[i][1:], KEYS[i + 1][1:]
            return tuple(a[k] * (1.0 - t) + b[k] * t for k in range(3))
    return KEYS[-1][1:]


def ellipse_axes(a, rx, yf, yb):
    s, c = math.sin(a), math.cos(a)
    ry = yf + (yb - yf) * (s * 0.5 + 0.5)
    return c * rx, s * ry


def body_point(z, a, push=0.0):
    rx, yf, yb = profile_at(z)
    x, y = ellipse_axes(a, rx, yf, yb)
    hem = smoothstep(1.34, 1.04, z)
    push += math.sin(a * 2.0 + 0.4) * 0.0032 * hem
    side = math.exp(-((abs(math.cos(a)) - 1.0) ** 2) / 0.015)
    push += side * 0.0016 * smoothstep(1.46, 1.08, z)
    point = Vector((x, y, z))
    horizontal = Vector((x, y, 0.0))
    if horizontal.length > 1e-6 and push:
        point += horizontal.normalized() * push
    return point


def front_y(x, z):
    rx, yf, yb = profile_at(z)
    rx = max(rx, 1e-4)
    c = max(-1.0, min(1.0, x / rx))
    a = -math.acos(c)
    s = math.sin(a)
    ry = yf + (yb - yf) * (s * 0.5 + 0.5)
    return s * ry


def catmull(points, count):
    if count <= 1:
        return [points[0]]
    padded = [points[0]] + list(points) + [points[-1]]
    spans = len(points) - 1
    out = []
    for i in range(count):
        t = spans * i / (count - 1)
        idx = min(int(t), spans - 1)
        local = t - idx
        p0, p1, p2, p3 = padded[idx : idx + 4]
        t2, t3 = local * local, local * local * local
        out.append(
            0.5
            * (
                (2.0 * p1)
                + (-p0 + p2) * local
                + (2.0 * p0 - 5.0 * p1 + 4.0 * p2 - p3) * t2
                + (-p0 + 3.0 * p1 - 3.0 * p2 + p3) * t3
            )
        )
    return out


def resample_scalar(values, count):
    """Linear. Catmull-Rom overshoots a taper and turns joints into balls."""
    if count <= 1:
        return [values[0]]
    spans = len(values) - 1
    out = []
    for i in range(count):
        t = spans * i / (count - 1)
        idx = min(int(t), spans - 1)
        local = t - idx
        out.append(values[idx] * (1.0 - local) + values[idx + 1] * local)
    return out


def frames_up(points):
    """Cross-section frames whose first axis stays horizontal when it can."""
    tangents = []
    for i, point in enumerate(points):
        if i == 0:
            tangent = points[1] - points[0]
        elif i == len(points) - 1:
            tangent = points[-1] - points[-2]
        else:
            tangent = points[i + 1] - points[i - 1]
        tangents.append(tangent.normalized())
    frames = []
    for tangent in tangents:
        side = tangent.cross(Vector((0.0, 0.0, 1.0)))
        if side.length < 0.18:
            side = tangent.cross(Vector((0.0, 1.0, 0.0)))
        side.normalize()
        up = side.cross(tangent).normalized()
        frames.append((side, up, tangent))
    return frames


def neck_point(u):
    x, y = ellipse_axes(u, NECK_RX, NECK_YF, NECK_YB)
    return Vector((x, y, NECK_Z))


def opening_point(u):
    # u=0 is the chin, u=pi is the brow. The brow sits slightly forward.
    return Vector(
        (
            math.sin(u) * OPEN_RX,
            OPEN_C.y + math.cos(u) * 0.038,
            OPEN_C.z - math.cos(u) * OPEN_RZ,
        )
    )


def outside_head(point, margin):
    delta = Vector(
        (
            (point.x - HEAD_C.x) / HEAD_R.x,
            (point.y - HEAD_C.y) / HEAD_R.y,
            (point.z - HEAD_C.z) / HEAD_R.z,
        )
    )
    mag = delta.length
    if mag < 1e-6:
        return point
    limit = 1.0 + margin
    if mag >= limit:
        return point
    delta *= limit / mag
    return Vector(
        (
            HEAD_C.x + delta.x * HEAD_R.x,
            HEAD_C.y + delta.y * HEAD_R.y,
            HEAD_C.z + delta.z * HEAD_R.z,
        )
    )


def hood_point(u, v):
    neck = neck_point(u)
    opening = opening_point(u)
    mid = (neck + opening) * 0.5
    back = 0.5 - 0.5 * math.cos(u)
    radial = Vector((math.sin(u), -math.cos(u), 0.0))
    control = mid + radial * (0.045 + 0.15 * back) + Vector((0.0, 0.0, 0.05 + 0.30 * back))
    control.y += 0.11 * back
    control.x += math.sin(u) * 0.032
    point = (1 - v) ** 2 * neck + 2 * (1 - v) * v * control + v ** 2 * opening
    cowl = math.exp(-((u - math.pi) ** 2) / 1.15) * math.sin(min(v, 0.42) / 0.42 * math.pi)
    point += Vector((math.sin(u) * cowl * 0.012, cowl * 0.04, cowl * 0.008))
    seam = math.exp(-((u - math.pi) ** 2) / 0.028) * math.sin(math.pi * v) * 0.0032
    point += Vector((0.0, seam, seam * 0.25))
    if 0.1 < v < 0.86:
        influence = smoothstep(0.1, 0.22, v) * (1.0 - smoothstep(0.72, 0.86, v))
        point = point.lerp(outside_head(point, 0.028), influence)
    return point


def new_curve_mesh(name, grid, uv_at):
    bm = bmesh.new()
    rows = len(grid)
    cols = len(grid[0])
    verts = [[bm.verts.new(co) for co in row] for row in grid]
    uv_layer = bm.loops.layers.uv.new("UVMap")
    for v in range(rows - 1):
        for u in range(cols - 1):
            quad = (verts[v][u], verts[v][u + 1], verts[v + 1][u + 1], verts[v + 1][u])
            try:
                face = bm.faces.new(quad)
            except ValueError:
                continue
            corners = ((u, v, quad[0]), (u + 1, v, quad[1]), (u + 1, v + 1, quad[2]), (u, v + 1, quad[3]))
            for loop, (corner_u, corner_v, vert) in zip(face.loops, corners):
                loop[uv_layer].uv = uv_at(corner_u, corner_v, cols, rows, vert.co)
    orient_outward(bm)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def orient_outward(bm):
    bm.normal_update()
    score = 0.0
    for face in bm.faces:
        center = face.calc_center_median()
        score += face.normal.dot(Vector((center.x, center.y, 0.0)))
    if score < 0.0:
        bmesh.ops.reverse_faces(bm, faces=list(bm.faces))
        bm.normal_update()


def finish_shell(obj, materials, subdiv=2, thickness=0.008, offset=-1.0, rim=True):
    for material in materials:
        obj.data.materials.append(material)
    if subdiv:
        mod = obj.modifiers.new("Subsurf", "SUBSURF")
        mod.levels = subdiv
        mod.render_levels = subdiv
        mod.quality = 3
    if thickness:
        solid = obj.modifiers.new("Solidify", "SOLIDIFY")
        solid.thickness = thickness
        solid.offset = offset
        solid.use_rim = rim
        solid.material_offset = 1 if len(materials) > 1 else 0
        solid.material_offset_rim = 0
    deps = bpy.context.evaluated_depsgraph_get()
    baked = bpy.data.meshes.new_from_object(obj.evaluated_get(deps), depsgraph=deps)
    old = obj.data
    obj.modifiers.clear()
    obj.data = baked
    bpy.data.meshes.remove(old)
    for poly in obj.data.polygons:
        poly.use_smooth = True
    obj.data.use_auto_smooth = True
    obj.data.auto_smooth_angle = math.radians(60)
    return obj


def mark(obj, root):
    obj.parent = root
    obj["hearth_status"] = "stylized"
    obj["hearth_kind"] = "clothes"
    obj["hearth_part"] = "hoodie"
    obj["hearth_note"] = "Original stylized hoodie with sleeves, a hood, and a hem."
    return obj


def set_input(node, name, value):
    socket = node.inputs.get(name)
    if socket is not None:
        socket.default_value = value


def fleece_images(name, rgb, ribbed=False):
    size = 128
    albedo = array.array("f", [0.0]) * (size * size * 4)
    normal = array.array("f", [0.0]) * (size * size * 4)
    height = [[0.0] * size for _ in range(size)]
    for y in range(size):
        for x in range(size):
            u, v = x / size, y / size
            if ribbed:
                height[y][x] = 0.5 + 0.5 * math.cos(u * math.pi * 2.0 * 16.0)
            else:
                n = math.sin(u * 31.0) * math.sin(v * 27.0)
                n += 0.45 * math.sin(u * 57.0 + 1.3) * math.sin(v * 53.0 + 0.4)
                height[y][x] = n * 0.5 + 0.5
    for y in range(size):
        for x in range(size):
            h = height[y][x]
            i = (y * size + x) * 4
            tone = 0.975 + (0.035 if ribbed else 0.02) * (h - 0.5)
            albedo[i] = min(1.0, max(0.0, rgb[0] * tone))
            albedo[i + 1] = min(1.0, max(0.0, rgb[1] * tone))
            albedo[i + 2] = min(1.0, max(0.0, rgb[2] * tone))
            albedo[i + 3] = 1.0
            dx = height[y][(x + 1) % size] - height[y][(x - 1) % size]
            dy = height[(y + 1) % size][x] - height[(y - 1) % size][x]
            scale = 2.4 if ribbed else 0.55
            nx, ny, nz = -dx * scale, -dy * scale, 1.0
            length = math.sqrt(nx * nx + ny * ny + nz * nz)
            normal[i] = nx / length * 0.5 + 0.5
            normal[i + 1] = ny / length * 0.5 + 0.5
            normal[i + 2] = nz / length * 0.5 + 0.5
            normal[i + 3] = 1.0
    return _image(name + "_albedo", size, albedo, "sRGB"), _image(name + "_normal", size, normal, "Non-Color")


def _image(name, size, buf, colorspace):
    image = bpy.data.images.new(name, width=size, height=size, alpha=False)
    image.pixels.foreach_set(buf)
    image.pack()
    image.colorspace_settings.name = colorspace
    return image


def cloth_material(name, rgb, roughness, albedo, normal, normal_strength, sheen=0.28):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    set_input(bsdf, "Base Color", hex_rgba(rgb))
    set_input(bsdf, "Roughness", roughness)
    set_input(bsdf, "Metallic", 0.0)
    set_input(bsdf, "Specular IOR Level", 0.32)
    set_input(bsdf, "Sheen Weight", sheen)
    set_input(bsdf, "Sheen Roughness", 0.55)
    set_input(bsdf, "Coat Weight", 0.0)
    tree = mat.node_tree
    tex = tree.nodes.new("ShaderNodeTexImage")
    tex.image = albedo
    tex.extension = "REPEAT"
    tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    ntex = tree.nodes.new("ShaderNodeTexImage")
    ntex.image = normal
    ntex.extension = "REPEAT"
    nmap = tree.nodes.new("ShaderNodeNormalMap")
    set_input(nmap, "Strength", normal_strength)
    tree.links.new(ntex.outputs["Color"], nmap.inputs["Color"])
    tree.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


def plain_material(name, rgb, roughness, metallic=0.0, sheen=0.0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    set_input(bsdf, "Base Color", hex_rgba(rgb))
    set_input(bsdf, "Roughness", roughness)
    set_input(bsdf, "Metallic", metallic)
    set_input(bsdf, "Specular IOR Level", 0.4 if metallic else 0.28)
    set_input(bsdf, "Sheen Weight", sheen)
    set_input(bsdf, "Sheen Roughness", 0.5)
    return mat


def build_body():
    nu, nv = 80, 40
    grid = []
    for v in range(nv):
        z = KEYS[0][0] + (NECK_Z - KEYS[0][0]) * v / (nv - 1)
        row = []
        for u in range(nu + 1):
            a = math.tau * u / nu + math.pi / 2.0
            row.append(body_point(z, a))
        grid.append(row)

    def uv_at(u, v, cols, rows, co):
        return (co.x * 4.5 + 0.5, co.z * 4.5)

    return new_curve_mesh("hoodie_body", grid, uv_at)


def build_hood():
    nu, nv = 96, 36
    grid = []
    for v in range(nv):
        vv = v / (nv - 1)
        row = []
        for u in range(nu + 1):
            uu = math.tau * u / nu
            row.append(hood_point(uu, vv))
        grid.append(row)

    def uv_at(u, v, cols, rows, co):
        return (co.x * 4.0 + co.y * 1.2, co.z * 4.0)

    return new_curve_mesh("hoodie_hood", grid, uv_at)


def parallel_frames(points):
    """Carry one cross-section along the sleeve so the tube never twists into a joint."""
    tangents = []
    for i, _point in enumerate(points):
        if i == 0:
            tangent = points[1] - points[0]
        elif i == len(points) - 1:
            tangent = points[-1] - points[-2]
        else:
            tangent = points[i + 1] - points[i - 1]
        tangents.append(tangent.normalized())
    side = tangents[0].cross(Vector((0.0, 0.0, 1.0)))
    if side.length < 1e-6:
        side = tangents[0].cross(Vector((1.0, 0.0, 0.0)))
    side.normalize()
    frames = []
    previous_t = tangents[0]
    previous_side = side
    for tangent in tangents:
        axis = previous_t.cross(tangent)
        if axis.length > 1e-8:
            axis.normalize()
            side = Matrix.Rotation(previous_t.angle(tangent), 3, axis) @ previous_side
        else:
            side = previous_side
        side = (side - tangent * side.dot(tangent)).normalized()
        up = tangent.cross(side).normalized()
        frames.append((side, up, tangent))
        previous_t = tangent
        previous_side = side
    return frames


def sleeve_curve(sign, count=72):
    """One cubic from the shoulder through the cuff. Radius only shrinks."""
    shoulder = Vector((0.186 * sign, -0.010, 1.368))
    lift = Vector((0.308 * sign, -0.036, 1.170))
    ease = Vector((0.334 * sign, -0.058, 0.900))
    cuff = Vector((0.300 * sign, -0.070, 0.628))
    centers = []
    radii = []
    for i in range(count):
        t = i / (count - 1)
        u = 1.0 - t
        centers.append((u ** 3) * shoulder + (3 * u ** 2 * t) * lift + (3 * u * t ** 2) * ease + (t ** 3) * cuff)
        radii.append(0.064 + (0.040 - 0.064) * t)
    return centers, radii


def assert_continuous_sleeve(centers, radii):
    max_turn = 0.0
    for i in range(1, len(centers) - 1):
        before = (centers[i] - centers[i - 1]).normalized()
        after = (centers[i + 1] - centers[i]).normalized()
        max_turn = max(max_turn, before.angle(after))
    max_step = max(abs(radii[i + 1] - radii[i]) for i in range(len(radii) - 1))
    print(f"sleeve turn {math.degrees(max_turn):.2f} deg, radius step {max_step:.4f}")
    if max_turn > math.radians(12) or max_step > 0.002 or radii[-1] > radii[0]:
        raise RuntimeError("sleeve centerline is kinked or the radius bulges")


def build_sleeve(sign, name):
    centers, radii = sleeve_curve(sign)
    assert_continuous_sleeve(centers, radii)
    framed = parallel_frames(centers)
    around = 84
    ribs = 22
    grid = []
    for index, (center, radius, (side, up, _tangent)) in enumerate(zip(centers, radii, framed)):
        t = index / (len(centers) - 1)
        fade = smoothstep(0.84, 0.90, t) * (1.0 - 0.35 * smoothstep(0.97, 1.0, t))
        row = []
        for u in range(around + 1):
            angle = math.tau * u / around
            rib = 0.0017 * fade * math.cos(angle * ribs)
            radial = side * math.cos(angle) + up * math.sin(angle)
            row.append(center + radial * (radius + rib))
        grid.append(row)

    def uv_at(u, v, cols, rows, co):
        return (u / (cols - 1) * 3.0, v / (rows - 1) * 6.0)

    return new_curve_mesh(name, grid, uv_at), centers


def finish_sleeve(obj, shell_mat, lining_mat, rib_mat, centers):
    """Thickness without a subdivision pass, which was inflating the bends into balls."""
    obj.data.materials.append(shell_mat)
    obj.data.materials.append(lining_mat)
    obj.data.materials.append(rib_mat)
    solid = obj.modifiers.new("Solidify", "SOLIDIFY")
    solid.thickness = 0.0045
    solid.offset = -1.0
    solid.use_rim = False
    solid.material_offset = 1
    deps = bpy.context.evaluated_depsgraph_get()
    baked = bpy.data.meshes.new_from_object(obj.evaluated_get(deps), depsgraph=deps)
    old = obj.data
    obj.modifiers.clear()
    obj.data = baked
    bpy.data.meshes.remove(old)
    cuff_at = int(len(centers) * 0.84)
    for poly in obj.data.polygons:
        center = Vector(poly.center)
        nearest = min(range(len(centers)), key=lambda i, center=center: (center - centers[i]).length_squared)
        if nearest < cuff_at:
            continue
        if poly.normal.dot(center - centers[nearest]) > 0.0:
            poly.material_index = 2
    for poly in obj.data.polygons:
        poly.use_smooth = True
    obj.data.use_auto_smooth = True
    obj.data.auto_smooth_angle = math.radians(60)
    return obj


def ellipse_frame(a, rx, yf, yb):
    x, y = ellipse_axes(a, rx, yf, yb)
    da = 0.004
    x2, y2 = ellipse_axes(a + da, rx, yf, yb)
    tangent = Vector((x2 - x, y2 - y, 0.0))
    if tangent.length < 1e-8:
        tangent = Vector((-y, x, 0.0))
    tangent.normalize()
    normal = Vector((tangent.y, -tangent.x, 0.0))
    if normal.dot(Vector((x, y, 0.0))) < 0.0:
        normal.negate()
    return Vector((x, y, 0.0)), normal


def build_rib_band(name, z0, z1, rx, yf, yb, ribs, amplitude, grow):
    around = ribs * 6
    rows = 9
    outer = []
    inner = []
    for row in range(rows):
        t = row / (rows - 1)
        z = z0 + (z1 - z0) * t
        fade = math.sin(math.pi * t) ** 0.65
        out_row, in_row = [], []
        for u in range(around + 1):
            a = math.tau * u / around
            base, normal = ellipse_frame(a, rx, yf, yb)
            wave = math.cos(a * ribs)
            out_row.append(Vector((base.x, base.y, z)) + normal * (grow + amplitude * wave * fade))
            in_row.append(Vector((base.x, base.y, z)) + normal * (grow - 0.009))
        outer.append(out_row)
        inner.append(in_row)
    # Outer surface, then inner surface back down, so the band is a closed volume.
    grid = outer + inner[::-1]

    def uv_at(u, v, cols, rows_n, co):
        return (u / (cols - 1) * 4.0, v / (rows_n - 1) * 1.2)

    obj = new_curve_mesh(name, grid, uv_at)
    # Close the top and bottom rings (outer row 0 to inner row at the end).
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.verts.ensure_lookup_table()
    # The grid builder already made the side walls. Cap by bridging the first
    # outer ring to the first inner ring, which is the last grid row.
    cols = around + 1
    outer_count = rows * cols
    # verts were created row-major. Caps: connect outer row 0 with inner row 0
    # (stored as the last row) and outer last with inner last (just after outer).
    def row_verts(row_index):
        start = row_index * cols
        return [bm.verts[start + u] for u in range(cols)]

    def bridge(a_row, b_row, flip=False):
        a, b = row_verts(a_row), row_verts(b_row)
        for u in range(cols - 1):
            quad = (a[u], a[u + 1], b[u + 1], b[u]) if not flip else (a[u], b[u], b[u + 1], a[u + 1])
            try:
                bm.faces.new(quad)
            except ValueError:
                pass

    inner_start = rows  # first inner row in the combined grid is inner[::-1][0] == inner[-1]
    # Combined grid: outer[0..rows-1] then inner[rows-1] ... inner[0]
    # Top cap (z1): outer last (rows-1) with the first of the reversed inner, which is inner[-1] at index `rows`.
    bridge(rows - 1, rows, flip=True)
    # Bottom cap (z0): outer 0 with the last grid row, which is inner[0].
    bridge(0, len(grid) - 1, flip=False)
    orient_outward(bm)
    bm.to_mesh(obj.data)
    bm.free()
    for poly in obj.data.polygons:
        poly.use_smooth = True
    obj.data.use_auto_smooth = True
    obj.data.auto_smooth_angle = math.radians(50)
    return obj


def build_cuff(name, centers, radii, framed, sign):
    # Extend past the wrist and gather the sleeve into a narrower ribbed band.
    direction = framed[-1][2]
    start = centers[-1] - direction * 0.012
    length = 0.058
    ribs, amp = 26, 0.0015
    around = ribs * 6
    rows = 8
    radius = radii[-1] * 0.78
    side, up, tangent = framed[-1]
    grid_outer, grid_inner = [], []
    for row in range(rows):
        t = row / (rows - 1)
        center = start + tangent * (length * t)
        fade = math.sin(math.pi * t) ** 0.7
        out_row, in_row = [], []
        for u in range(around + 1):
            angle = math.tau * u / around
            radial = (side * math.cos(angle) + up * math.sin(angle)).normalized()
            wave = math.cos(angle * ribs)
            out_row.append(center + radial * (radius + amp * wave * fade))
            in_row.append(center + radial * (radius - 0.007))
        grid_outer.append(out_row)
        grid_inner.append(in_row)
    grid = grid_outer + grid_inner[::-1]

    def uv_at(u, v, cols, rows_n, co):
        return (u / (cols - 1) * 3.0, v / (rows_n - 1))

    obj = new_curve_mesh(name, grid, uv_at)
    _cap_band(obj, around, rows, len(grid))
    return obj


def _cap_band(obj, around, rows, grid_rows):
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.verts.ensure_lookup_table()
    cols = around + 1

    def row_verts(row_index):
        start = row_index * cols
        return [bm.verts[start + u] for u in range(cols)]

    def bridge(a_row, b_row):
        a, b = row_verts(a_row), row_verts(b_row)
        for u in range(cols - 1):
            try:
                bm.faces.new((a[u], b[u], b[u + 1], a[u + 1]))
            except ValueError:
                pass

    bridge(rows - 1, rows)
    bridge(0, grid_rows - 1)
    orient_outward(bm)
    bm.to_mesh(obj.data)
    bm.free()
    for poly in obj.data.polygons:
        poly.use_smooth = True
    obj.data.use_auto_smooth = True
    obj.data.auto_smooth_angle = math.radians(50)


def build_pocket(name, x0, x1):
    """Soft split pouch. The outline is an ellipse so the pocket is not a sewn-on square."""
    nu, nv = 26, 16
    cx = (x0 + x1) * 0.5
    hx = abs(x1 - x0) * 0.5
    cz, hz = 1.075, 0.072
    grid = []
    for v in range(nv):
        sz = (v / (nv - 1)) * 2.0 - 1.0
        row = []
        for u in range(nu):
            sx = (u / (nu - 1)) * 2.0 - 1.0
            x = cx + sx * hx * math.sqrt(max(0.0, 1.0 - 0.55 * sz * sz))
            z = cz + sz * hz * math.sqrt(max(0.0, 1.0 - 0.22 * sx * sx))
            pouch = max(0.0, 1.0 - sx * sx) * max(0.0, 0.2 + 0.8 * max(sz, 0.0))
            gap = 0.0018 + 0.016 * pouch
            y = front_y(x, z) - gap
            row.append(Vector((x, y, z)))
        grid.append(row)

    def uv_at(u, v, cols, rows, co):
        return (co.x * 4.5, co.z * 4.5)

    return new_curve_mesh(name, grid, uv_at)


def build_zipper():
    rows = 64
    grid = []
    for v in range(rows):
        t = v / (rows - 1)
        z = 0.990 + (1.430 - 0.990) * t
        y = front_y(0.0, z) - 0.0022
        grid.append(
            [
                Vector((-0.0048, y, z)),
                Vector((-0.0016, y - 0.0007, z)),
                Vector((0.0, y - 0.0011, z)),
                Vector((0.0016, y - 0.0007, z)),
                Vector((0.0048, y, z)),
            ]
        )

    def uv_at(u, v, cols, rows_n, co):
        return (u / (cols - 1), v / (rows_n - 1) * 8.0)

    return new_curve_mesh("hoodie_zipper", grid, uv_at)


def build_pull(parent_material_obj=None):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for vert in bm.verts:
        vert.co.x *= 0.007
        vert.co.y *= 0.0022
        vert.co.z *= 0.016
        vert.co.z -= 0.008
    mesh = bpy.data.meshes.new("hoodie_pull")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new("hoodie_pull", mesh)
    y = front_y(0.0, 1.425) - 0.006
    obj.location = (0.0, y, 1.418)
    obj.rotation_euler = (0.25, 0.0, 0.0)
    bpy.context.scene.collection.objects.link(obj)
    for poly in mesh.polygons:
        poly.use_smooth = True
    return obj


def build_cord(name, sign):
    points = catmull(
        [
            Vector((0.026 * sign, -0.148, 1.385)),
            Vector((0.032 * sign, -0.158, 1.280)),
            Vector((0.028 * sign, -0.156, 1.160)),
            Vector((0.024 * sign, -0.152, 1.055)),
        ],
        18,
    )
    framed = frames_up(points)
    around = 10
    grid = []
    for i, (center, (side, up, _t)) in enumerate(zip(points, framed)):
        radius = 0.0033
        row = []
        for u in range(around + 1):
            angle = math.tau * u / around
            row.append(center + (side * math.cos(angle) + up * math.sin(angle)) * radius)
        grid.append(row)

    def uv_at(u, v, cols, rows, co):
        return (u / (cols - 1), v / (rows - 1))

    return new_curve_mesh(name, grid, uv_at)


def build_rim():
    """Rolled binding around the face opening. Inner half is the lining."""
    nu, arc = 120, 10
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")
    rings = []
    for u in range(nu + 1):
        uu = math.tau * u / nu
        center = opening_point(uu)
        ahead = opening_point(uu + 0.01)
        tangent = (ahead - center).normalized()
        radial = center - OPEN_C
        radial.z *= 0.35
        if radial.length < 1e-6:
            radial = Vector((0.0, -1.0, 0.0))
        radial.normalize()
        binormal = tangent.cross(radial).normalized()
        radial = binormal.cross(tangent).normalized()
        ring = []
        for k in range(arc):
            angle = math.pi * 0.15 + (math.pi * 1.15) * k / (arc - 1)
            # Angle walks from the shell side onto the lining side.
            point = center + (radial * math.cos(angle) + binormal * math.sin(angle)) * 0.0075
            ring.append(bm.verts.new(point))
        rings.append(ring)
    for u in range(nu):
        for k in range(arc - 1):
            try:
                face = bm.faces.new((rings[u][k], rings[u + 1][k], rings[u + 1][k + 1], rings[u][k + 1]))
            except ValueError:
                continue
            for loop, cu, ck in zip(face.loops, (u, u + 1, u + 1, u), (k, k, k + 1, k + 1)):
                loop[uv_layer].uv = (loop.vert.co.x * 4.0, loop.vert.co.z * 4.0)
            # The inner half of the roll shows the lining.
            face.material_index = 1 if k >= arc * 0.45 else 0
    orient_outward(bm)
    mesh = bpy.data.meshes.new("hoodie_binding")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new("hoodie_binding", mesh)
    bpy.context.scene.collection.objects.link(obj)
    for poly in mesh.polygons:
        poly.use_smooth = True
    mesh.use_auto_smooth = True
    mesh.auto_smooth_angle = math.radians(55)
    return obj


def add_subdiv(obj, levels):
    mod = obj.modifiers.new("Subsurf", "SUBSURF")
    mod.levels = levels
    mod.render_levels = levels
    deps = bpy.context.evaluated_depsgraph_get()
    baked = bpy.data.meshes.new_from_object(obj.evaluated_get(deps), depsgraph=deps)
    old = obj.data
    obj.modifiers.clear()
    obj.data = baked
    bpy.data.meshes.remove(old)
    for poly in obj.data.polygons:
        poly.use_smooth = True
    obj.data.use_auto_smooth = True
    return obj


def studio(garment):
    world = bpy.data.worlds.new("studio")
    bpy.context.scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes["Background"]
    bg.inputs["Color"].default_value = (0.965, 0.955, 0.940, 1.0)
    bg.inputs["Strength"].default_value = 0.88

    mins, maxs = bounds(garment)
    center = (mins + maxs) / 2.0

    def area(name, location, energy, size, color):
        light_data = bpy.data.lights.new(name, "AREA")
        light_data.energy = energy
        light_data.size = size
        light_data.color = color
        light = bpy.data.objects.new(name, light_data)
        light.location = location
        direction = center - location
        light.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
        bpy.context.scene.collection.objects.link(light)

    area("key", center + Vector((0.85, -1.7, 0.95)), 280, 3.6, (1.0, 0.97, 0.93))
    area("fill", center + Vector((-1.5, -1.05, 0.35)), 120, 4.4, (0.92, 0.95, 1.0))
    area("rim", center + Vector((-0.2, 1.55, 0.85)), 150, 2.4, (1.0, 0.97, 0.94))
    return center, mins, maxs


def bounds(objects):
    mins = Vector((1e9, 1e9, 1e9))
    maxs = Vector((-1e9, -1e9, -1e9))
    for obj in objects:
        for corner in obj.bound_box:
            world = obj.matrix_world @ Vector(corner)
            mins = Vector((min(mins.x, world.x), min(mins.y, world.y), min(mins.z, world.z)))
            maxs = Vector((max(maxs.x, world.x), max(maxs.y, world.y), max(maxs.z, world.z)))
    return mins, maxs


def aim_camera(center, mins, maxs, offset, lens, path):
    scene = bpy.context.scene
    cam_data = bpy.data.cameras.new("cam")
    cam_data.lens = lens
    cam_data.sensor_fit = "VERTICAL"
    cam_data.sensor_height = 24.0
    height = (maxs.z - mins.z) * 1.22
    width = math.hypot(maxs.x - mins.x, maxs.y - mins.y) * 1.18
    aspect = scene.render.resolution_x / scene.render.resolution_y
    fov_v = 2.0 * math.atan((cam_data.sensor_height * 0.5) / lens)
    fov_h = 2.0 * math.atan(math.tan(fov_v * 0.5) * aspect)
    dist = max((height * 0.5) / math.tan(fov_v * 0.5), (width * 0.5) / math.tan(fov_h * 0.5))
    cam = bpy.data.objects.new("cam", cam_data)
    cam.location = center + offset.normalized() * dist * 1.05
    look = Vector((center.x, center.y, (mins.z + maxs.z) * 0.5))
    cam.rotation_euler = (look - cam.location).to_track_quat("-Z", "Y").to_euler()
    bpy.context.scene.collection.objects.link(cam)
    scene.camera = cam
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam, do_unlink=True)
    print("rendered", path)


def export_glb(objects, root):
    os.makedirs(os.path.dirname(GLB_PATH), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    root.select_set(True)
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = root
    import addon_utils

    addon_utils.enable("io_scene_gltf2")
    bpy.ops.export_scene.gltf(
        filepath=GLB_PATH,
        export_format="GLB",
        use_selection=True,
        export_apply=True,
        export_extras=True,
        export_yup=True,
        export_materials="EXPORT",
        export_image_format="AUTO",
    )
    print("exported", GLB_PATH)


def report(objects):
    verts = faces = 0
    for obj in objects:
        verts += len(obj.data.vertices)
        faces += len(obj.data.polygons)
        print(f"  {obj.name:20} v={len(obj.data.vertices):6} f={len(obj.data.polygons):6}")
    mins, maxs = bounds(objects)
    print(f"total verts {verts} faces {faces}")
    print(f"bounds min {tuple(round(v, 3) for v in mins)} max {tuple(round(v, 3) for v in maxs)}")


def parse_args():
    extra = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    hero, review = None, None
    samples, width, height = 48, 1280, 1600
    i = 0
    while i < len(extra):
        if extra[i] == "--hero":
            hero = extra[i + 1]
            i += 2
        elif extra[i] == "--review":
            review = extra[i + 1]
            i += 2
        elif extra[i] == "--samples":
            samples = int(extra[i + 1])
            i += 2
        elif extra[i] == "--res":
            width, height = int(extra[i + 1]), int(extra[i + 2])
            i += 3
        else:
            i += 1
    return hero, review, samples, width, height


def main():
    hero, review, samples, width, height = parse_args()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0

    shell_alb, shell_nrm = fleece_images("fleece", SHELL, ribbed=False)
    rib_alb, rib_nrm = fleece_images("rib", RIB, ribbed=True)
    line_alb, line_nrm = fleece_images("lining", LINING, ribbed=False)
    shell = cloth_material("HoodieShell", SHELL, 0.78, shell_alb, shell_nrm, 0.12, 0.22)
    rib = cloth_material("HoodieRib", RIB, 0.86, rib_alb, rib_nrm, 0.22, 0.12)
    lining = cloth_material("HoodieLining", LINING, 0.82, line_alb, line_nrm, 0.08, 0.16)
    cord = plain_material("HoodieCord", CORD, 0.62, sheen=0.15)
    zipper = plain_material("HoodieZipper", ZIP, 0.52, metallic=0.18)
    pull_mat = plain_material("HoodiePull", PULL, 0.38, metallic=0.55)

    root = bpy.data.objects.new("hoodie", None)
    bpy.context.scene.collection.objects.link(root)
    root["hearth_status"] = "stylized"
    root["hearth_kind"] = "clothes"
    root["hearth_part"] = "hoodie"
    root["hearth_note"] = "Original stylized hoodie with sleeves, a hood, and a hem."

    body = finish_shell(build_body(), [shell, lining], subdiv=2, thickness=0.009)
    hood = finish_shell(build_hood(), [shell, lining], subdiv=2, thickness=0.008)
    sleeve_l, centers_l = build_sleeve(1, "hoodie_sleeve_l")
    sleeve_r, centers_r = build_sleeve(-1, "hoodie_sleeve_r")
    sleeve_l = finish_sleeve(sleeve_l, shell, lining, rib, centers_l)
    sleeve_r = finish_sleeve(sleeve_r, shell, lining, rib, centers_r)
    hem = build_rib_band("hoodie_hem", HEM_Z0, HEM_Z1, 0.214, 0.164, 0.152, 42, 0.00135, 0.004)
    hem.data.materials.append(rib)
    pocket_l = finish_shell(build_pocket("hoodie_pocket_l", -0.168, -0.022), [shell, lining], subdiv=2, thickness=0.0025)
    pocket_r = finish_shell(build_pocket("hoodie_pocket_r", 0.022, 0.168), [shell, lining], subdiv=2, thickness=0.0025)
    zip_obj = build_zipper()
    zip_obj.data.materials.append(zipper)
    pull = build_pull()
    pull.data.materials.append(pull_mat)
    draw_l = add_subdiv(build_cord("hoodie_draw_l", 1), 1)
    draw_r = add_subdiv(build_cord("hoodie_draw_r", -1), 1)
    draw_l.data.materials.append(cord)
    draw_r.data.materials.append(cord)
    binding = add_subdiv(build_rim(), 1)
    binding.data.materials.append(shell)
    binding.data.materials.append(lining)

    parts = [
        body, hood, sleeve_l, sleeve_r, hem,
        pocket_l, pocket_r, zip_obj, pull, draw_l, draw_r, binding,
    ]
    for obj in parts:
        mark(obj, root)
    report(parts)
    export_glb(parts, root)

    if hero or review:
        scene.render.engine = "CYCLES"
        scene.cycles.device = "CPU"
        scene.cycles.samples = samples
        scene.cycles.use_denoising = False
        scene.cycles.caustics_reflective = False
        scene.cycles.caustics_refractive = False
        scene.render.resolution_x = width
        scene.render.resolution_y = height
        scene.render.resolution_percentage = 100
        scene.render.film_transparent = False
        scene.render.image_settings.file_format = "PNG"
        scene.render.image_settings.color_mode = "RGB"
        scene.view_settings.view_transform = "Filmic"
        scene.view_settings.look = "Medium Contrast"
        scene.view_settings.exposure = -0.15
        center, mins, maxs = studio(parts)
        if review:
            os.makedirs(review, exist_ok=True)
            aim_camera(center, mins, maxs, Vector((0.55, -1.35, 0.22)), 78, os.path.join(review, "three-quarter.png"))
            aim_camera(center, mins, maxs, Vector((0.02, -1.45, 0.16)), 78, os.path.join(review, "front.png"))
            aim_camera(center, mins, maxs, Vector((1.45, -0.18, 0.2)), 78, os.path.join(review, "side.png"))
        if hero:
            os.makedirs(os.path.dirname(hero), exist_ok=True)
            aim_camera(center, mins, maxs, Vector((0.40, -1.42, 0.12)), 74, hero)


if __name__ == "__main__":
    try:
        main()
    except Exception:
        traceback.print_exc()
        sys.exit(1)
