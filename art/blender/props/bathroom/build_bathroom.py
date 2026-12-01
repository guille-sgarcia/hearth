"""Original Hearth bathroom props, authored in Blender.

Run from the repo root:

  blender --background --python art/blender/props/bathroom/build_bathroom.py

Exports one binary glTF per object to public/models/props/bathroom/ and a
catalog contact sheet. Meshes are metric, Z up, front toward -Y. Nothing
here is copied from another life-sim's meshes or names.

BATH_ONLY=skirted-toilet,pedestal-sink   build a subset
BATH_SAMPLES=24                           render samples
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

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", "..", "..", ".."))
MODEL_DIR = os.path.join(ROOT, "public", "models", "props", "bathroom")
SHEET = "/cursor/stores/bc-0809c7d1-2fce-4d79-8b0b-aa14e1490bae/media/props/bathroom.png"
CELL_DIR = "/tmp/hearth-bath-cells"
FONT = "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"

ONLY = {s.strip() for s in os.environ.get("BATH_ONLY", "").split(",") if s.strip()}
SAMPLES = int(os.environ.get("BATH_SAMPLES", "28"))
SEG = 48


def hex_color(value: str) -> tuple[float, float, float, float]:
    value = value.lstrip("#")
    return tuple(int(value[i : i + 2], 16) / 255 for i in (0, 2, 4)) + (1.0,)


def fresh() -> None:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0
    try:
        scene.view_settings.view_transform = "Standard"
    except TypeError:
        pass
    scene.view_settings.exposure = -0.05


def link(obj):
    bpy.context.scene.collection.objects.link(obj)
    return obj


def look_at(obj, target) -> None:
    direction = mathutils.Vector(target) - obj.location
    obj.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()


def _set(sock_owner, names, value) -> None:
    for name in names:
        sock = sock_owner.get(name) if hasattr(sock_owner, "get") else None
        if sock is not None:
            sock.default_value = value
            return


# --- images and materials ---------------------------------------------------

def _image(name, width, height, buf, colorspace):
    image = bpy.data.images.new(name, width=width, height=height, alpha=False)
    image.pixels.foreach_set(buf)
    image.pack()
    try:
        image.colorspace_settings.name = colorspace
    except TypeError:
        pass
    return image


def _noise(x, y):
    n = math.sin(x * 127.1 + y * 311.7) * 43758.5453
    return n - math.floor(n)


def _fbm(x, y):
    value = 0.0
    amp = 0.55
    for _ in range(4):
        value += amp * _noise(x, y)
        x = x * 2.13 + 1.7
        y = y * 2.07 + 3.1
        amp *= 0.5
    return value


def _buf(width, height, pixel):
    buf = array.array("f", [0.0]) * (width * height * 4)
    for py in range(height):
        for px in range(width):
            r, g, b = pixel(px, py, width, height)
            i = (py * width + px) * 4
            buf[i] = r
            buf[i + 1] = g
            buf[i + 2] = b
            buf[i + 3] = 1.0
    return buf


def porcelain_image():
    base = hex_color("#e4d2bc")

    def pixel(px, py, w, h):
        n = _fbm(px / 18.0, py / 18.0)
        warm = 0.94 + 0.08 * n
        return (
            min(1, base[0] * warm + 0.015),
            min(1, base[1] * warm),
            min(1, base[2] * (warm - 0.01)),
        )

    return _image("porcelain_cloud", 128, 128, _buf(128, 128, pixel), "sRGB")


def weave_image(name, color):
    base = hex_color(color)

    def pixel(px, py, w, h):
        thread = 0.9 + 0.1 * (0.5 + 0.5 * math.sin(px * 1.7) * math.sin(py * 1.35))
        speckle = 0.97 + 0.05 * _noise(px * 0.37, py * 0.41)
        tone = thread * speckle
        return (min(1, base[0] * tone), min(1, base[1] * tone), min(1, base[2] * tone))

    return _image(name, 128, 128, _buf(128, 128, pixel), "sRGB")


def towel_image():
    cloth = hex_color("#d4786a")
    hem = hex_color("#f4eadc")

    def pixel(px, py, w, h):
        v = py / h
        band = v < 0.09 or v > 0.91
        edge = 0.09 <= v < 0.12 or 0.88 < v <= 0.91
        base = hem if band else cloth
        if edge:
            base = tuple(c * 0.82 for c in base)
        thread = 0.92 + 0.1 * (0.5 + 0.5 * math.sin(px * 1.8) * math.sin(py * 1.2))
        return tuple(min(1, c * thread) for c in base[:3])

    return _image("towel_cloth", 128, 128, _buf(128, 128, pixel), "sRGB")


def wood_image(name="oak_planks", color="#d2a36c"):
    base = hex_color(color)

    def pixel(px, py, w, h):
        plank = px // 28
        seam = px % 28 < 2
        tone = 0.78 + 0.28 * (((plank * 17 + 3) % 5) / 4)
        grain = 0.04 * math.sin(py * 0.45 + plank * 1.7)
        knot = 0.85 if _noise(plank, py // 12) > 0.92 else 1.0
        shade = (0.55 if seam else tone * knot) + grain
        return (
            min(1, base[0] * shade),
            min(1, base[1] * shade * 0.98),
            min(1, base[2] * shade * 0.9),
        )

    return _image(name, 256, 128, _buf(256, 128, pixel), "sRGB")


def tile_images():
    base = hex_color("#e4d0b8")
    grout = hex_color("#8f735c")
    size, tiles, grout_px = 256, 8, 3
    cell = size // tiles
    color = array.array("f", [0.0]) * (size * size * 4)
    normal = array.array("f", [0.0]) * (size * size * 4)
    for py in range(size):
        for px in range(size):
            lx, ly = px % cell, py % cell
            tx, ty = px // cell, py // cell
            is_grout = lx < grout_px or ly < grout_px
            tone = 0.94 + 0.08 * (((tx * 5 + ty * 3) % 4) / 3)
            fleck = 0.985 + 0.03 * _noise(px * 0.2, py * 0.2)
            if is_grout:
                rgb = grout
                nx, ny, nz = 0.0, 0.0, 1.0
            else:
                rgb = (base[0] * tone * fleck, base[1] * tone * fleck, base[2] * tone * fleck)
                # A shallow bevel into the grout so the grid reads at an angle.
                dx = 0.0
                dy = 0.0
                if lx < grout_px + 3:
                    dx = -1.0
                elif cell - lx < 4:
                    dx = 1.0
                if ly < grout_px + 3:
                    dy = -1.0
                elif cell - ly < 4:
                    dy = 1.0
                nx, ny, nz = dx * 0.45, dy * 0.45, 1.0
            length = math.sqrt(nx * nx + ny * ny + nz * nz) or 1.0
            i = (py * size + px) * 4
            color[i] = min(1, rgb[0])
            color[i + 1] = min(1, rgb[1])
            color[i + 2] = min(1, rgb[2])
            color[i + 3] = 1
            normal[i] = nx / length * 0.5 + 0.5
            normal[i + 1] = ny / length * 0.5 + 0.5
            normal[i + 2] = nz / length * 0.5 + 0.5
            normal[i + 3] = 1
    return (
        _image("bath_tile", size, size, color, "sRGB"),
        _image("bath_tile_n", size, size, normal, "Non-Color"),
    )


def _principled(name, color, roughness, metallic=0.0, alpha=1.0, transmission=0.0, coat=0.0, emission=0.0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = hex_color(color)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Alpha"].default_value = alpha
    if transmission:
        bsdf.inputs["Transmission Weight"].default_value = transmission
        bsdf.inputs["IOR"].default_value = 1.45
    if coat:
        bsdf.inputs["Coat Weight"].default_value = coat
        bsdf.inputs["Coat Roughness"].default_value = 0.12
    if emission:
        bsdf.inputs["Emission Color"].default_value = hex_color(color)
        bsdf.inputs["Emission Strength"].default_value = emission
    if alpha < 1 or transmission:
        mat.blend_method = "BLEND"
        mat.use_backface_culling = False
        if hasattr(mat, "show_transparent_back"):
            mat.show_transparent_back = True
    mat["uv_mode"] = "none"
    mat["uv_scale"] = 0.5
    mat["hearth_status"] = "stylized"
    return mat


def _texture(mat, image, normal=None, repeat=True, strength=0.5):
    tree = mat.node_tree
    bsdf = tree.nodes["Principled BSDF"]
    tex = tree.nodes.new("ShaderNodeTexImage")
    tex.image = image
    tex.extension = "REPEAT" if repeat else "EXTEND"
    tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Base Color"].default_value = (1, 1, 1, 1)
    if normal is None:
        return
    ntex = tree.nodes.new("ShaderNodeTexImage")
    ntex.image = normal
    ntex.extension = "REPEAT"
    nmap = tree.nodes.new("ShaderNodeNormalMap")
    nmap.inputs["Strength"].default_value = strength
    tree.links.new(ntex.outputs["Color"], nmap.inputs["Color"])
    tree.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])


def make_materials():
    mats = {
        "porcelain": _principled("Porcelain", "#efe4d4", 0.28, coat=0.12),
        "seat": _principled("SeatPlastic", "#d9cfc0", 0.55, coat=0.05),
        "brass": _principled("Brass", "#c8923a", 0.3, metallic=1.0),
        "brass_dark": _principled("BrassDark", "#8a6124", 0.38, metallic=1.0),
        "oak": _principled("Oak", "#d2a36c", 0.52),
        "oak_dark": _principled("OakDark", "#7a4e30", 0.55),
        "interior": _principled("CabinetInterior", "#3f2a1e", 0.6),
        "stone": _principled("WarmStone", "#f3ece3", 0.32, coat=0.08),
        "water": _principled("BathWater", "#6fbfb4", 0.06, alpha=0.9, transmission=0.25),
        "glass": _principled("BathGlass", "#d7ebe4", 0.08, alpha=0.55, transmission=0.55),
        "mirror": _principled("MirrorGlass", "#d7e6e4", 0.06, metallic=0.92),
        "shadow": _principled("Seam", "#4a433c", 0.7),
        "towel": _principled("Towel", "#d4786a", 0.86),
        "sage": _principled("SageCloth", "#8ea48c", 0.88),
        "mat": _principled("BathMat", "#8ea48c", 0.9),
        "mat_edge": _principled("MatEdge", "#f3e6d4", 0.84),
        "soap": _principled("Soap", "#f7f3ea", 0.45, coat=0.2),
        "bristle": _principled("Bristle", "#efe4d2", 0.8),
        "flame": _principled("Flame", "#ffb15a", 0.4, emission=6.0),
        "wick": _principled("Wick", "#2c241c", 0.7),
        "page": _principled("Pages", "#f7f1e4", 0.7),
        "cover": _principled("BookCover", "#8ea48c", 0.55),
        "scale_face": _principled("ScaleFace", "#fbf7f1", 0.4),
        "needle": _principled("Needle", "#c4654e", 0.4),
        "screen": _principled("ScaleGlass", "#d5e4e2", 0.08, alpha=0.55, transmission=0.4),
    }
    cloud = porcelain_image()
    _texture(mats["porcelain"], cloud, repeat=True)
    mats["porcelain"]["uv_mode"] = "cloud"
    mats["porcelain"]["uv_scale"] = 1.15
    _texture(mats["oak"], wood_image("oak_planks", "#d2a36c"), repeat=True)
    mats["oak"]["uv_mode"] = "wood"
    mats["oak"]["uv_scale"] = 0.9
    _texture(mats["oak_dark"], wood_image("oak_dark_planks", "#7a4e30"), repeat=True)
    mats["oak_dark"]["uv_mode"] = "wood"
    mats["oak_dark"]["uv_scale"] = 0.9
    tile, tile_n = tile_images()
    # A second principled user of the tile: the backsplash and the shower.
    tile_mat = _principled("BathTile", "#f3e6d6", 0.42)
    _texture(tile_mat, tile, tile_n, repeat=True, strength=0.65)
    tile_mat["uv_mode"] = "tile"
    tile_mat["uv_scale"] = 0.72
    mats["tile"] = tile_mat
    _texture(mats["towel"], towel_image(), repeat=False)
    mats["towel"]["uv_mode"] = "authored"
    _texture(mats["sage"], weave_image("sage_weave", "#6d8f72"))
    mats["sage"]["uv_mode"] = "cloud"
    mats["sage"]["uv_scale"] = 0.22
    _texture(mats["mat"], weave_image("mat_weave", "#6d8f72"))
    mats["mat"]["uv_mode"] = "cloud"
    mats["mat"]["uv_scale"] = 0.2
    return mats


MAT = {}


# --- mesh kernels -----------------------------------------------------------

def append(dst, src) -> None:
    if not src.verts:
        src.free()
        return
    src.verts.ensure_lookup_table()
    src.faces.ensure_lookup_table()
    src_uv = src.loops.layers.uv.get("UVMap") if src.loops.layers.uv else None
    dst_uv = None
    if src_uv is not None:
        dst_uv = dst.loops.layers.uv.get("UVMap") or dst.loops.layers.uv.new("UVMap")
    mapping = {v: dst.verts.new(v.co.copy()) for v in src.verts}
    for face in src.faces:
        try:
            new = dst.faces.new([mapping[v] for v in face.verts])
        except ValueError:
            continue
        new.material_index = face.material_index
        if src_uv is not None:
            for dest, source in zip(new.loops, face.loops):
                dest[dst_uv].uv = source[src_uv].uv
    src.free()


def add_rounded_box(bm, size, center=(0, 0, 0), bevel=0.006, segs=2, yaw=0.0, pitch=0.0):
    tmp = bmesh.new()
    res = bmesh.ops.create_cube(tmp, size=1.0)
    bmesh.ops.scale(tmp, verts=res["verts"], vec=size)
    bevel = min(bevel, min(size) * 0.42)
    if bevel > 0.0008:
        edges = list(tmp.edges)
        try:
            bmesh.ops.bevel(tmp, geom=edges, offset=bevel, segments=segs, profile=0.65, affect="EDGES", clamp_overlap=True)
        except TypeError:
            try:
                bmesh.ops.bevel(tmp, geom=edges, offset=bevel, segments=segs, profile=0.65)
            except Exception as exc:
                print("bevel skipped", exc)
        except Exception as exc:
            print("bevel skipped", exc)
    verts = list(tmp.verts)
    if abs(pitch) > 1e-6:
        bmesh.ops.rotate(tmp, verts=verts, cent=mathutils.Vector(), matrix=mathutils.Matrix.Rotation(pitch, 3, "X"))
        verts = list(tmp.verts)
    if abs(yaw) > 1e-6:
        bmesh.ops.rotate(tmp, verts=verts, cent=mathutils.Vector(), matrix=mathutils.Matrix.Rotation(yaw, 3, "Z"))
    bmesh.ops.translate(tmp, verts=list(tmp.verts), vec=center)
    append(bm, tmp)


def add_cyl(bm, radius, depth, center, segments=24, axis="Z", scale=(1, 1, 1)):
    tmp = bmesh.new()
    bmesh.ops.create_cone(
        tmp,
        cap_ends=True,
        cap_tris=False,
        segments=segments,
        radius1=radius,
        radius2=radius,
        depth=depth,
    )
    bmesh.ops.scale(tmp, verts=list(tmp.verts), vec=scale)
    if axis == "X":
        rot = mathutils.Matrix.Rotation(math.pi / 2, 3, "Y")
        bmesh.ops.rotate(tmp, verts=list(tmp.verts), cent=mathutils.Vector(), matrix=rot)
    elif axis == "Y":
        rot = mathutils.Matrix.Rotation(math.pi / 2, 3, "X")
        bmesh.ops.rotate(tmp, verts=list(tmp.verts), cent=mathutils.Vector(), matrix=rot)
    bmesh.ops.translate(tmp, verts=list(tmp.verts), vec=center)
    append(bm, tmp)


def add_sphere(bm, radius, center, u=24, v=16, scale=(1, 1, 1)):
    tmp = bmesh.new()
    bmesh.ops.create_uvsphere(tmp, u_segments=u, v_segments=v, radius=radius)
    bmesh.ops.scale(tmp, verts=list(tmp.verts), vec=scale)
    bmesh.ops.translate(tmp, verts=list(tmp.verts), vec=center)
    append(bm, tmp)


def add_torus(bm, major, minor, center=(0, 0, 0), segments=40, sides=12, scale=(1, 1, 1)):
    tmp = bmesh.new()
    verts = []
    for i in range(sides):
        ang = i / sides * math.tau
        verts.append(tmp.verts.new((major + math.cos(ang) * minor, 0.0, math.sin(ang) * minor)))
    tmp.verts.ensure_lookup_table()
    edges = [tmp.edges.new((verts[i], verts[(i + 1) % sides])) for i in range(sides)]
    bmesh.ops.spin(
        tmp,
        geom=verts + edges,
        angle=math.tau,
        steps=segments,
        axis=(0.0, 0.0, 1.0),
        cent=(0.0, 0.0, 0.0),
        use_merge=True,
    )
    bmesh.ops.scale(tmp, verts=list(tmp.verts), vec=scale)
    bmesh.ops.translate(tmp, verts=list(tmp.verts), vec=center)
    append(bm, tmp)


def revolve(bm, profile, segments=SEG, sx=1.0, sy=1.0, origin=(0, 0, 0)):
    """Revolve a (radius, z) profile. r=0 is a cap pole. +Z up, depth along Y."""
    ox, oy, oz = origin
    rows = []
    for radius, z in profile:
        if radius < 1e-5:
            rows.append([bm.verts.new((ox, oy, oz + z))])
            continue
        row = []
        for j in range(segments):
            ang = j / segments * math.tau
            row.append(
                bm.verts.new(
                    (
                        ox + math.cos(ang) * radius * sx,
                        oy - math.sin(ang) * radius * sy,
                        oz + z,
                    )
                )
            )
        rows.append(row)
    for i in range(len(rows) - 1):
        a, b = rows[i], rows[i + 1]
        if len(a) == 1 and len(b) == 1:
            continue
        if len(a) == 1:
            cap = a[0]
            for j in range(segments):
                j2 = (j + 1) % segments
                try:
                    bm.faces.new((cap, b[j2], b[j]))
                except ValueError:
                    pass
            continue
        if len(b) == 1:
            cap = b[0]
            for j in range(segments):
                j2 = (j + 1) % segments
                try:
                    bm.faces.new((cap, a[j], a[j2]))
                except ValueError:
                    pass
            continue
        for j in range(segments):
            j2 = (j + 1) % segments
            try:
                bm.faces.new((a[j], a[j2], b[j2], b[j]))
            except ValueError:
                pass


def add_tube(bm, points, radius, sides=10):
    if len(points) < 2:
        return
    pts = [mathutils.Vector(p) for p in points]
    frames = []
    normal = None
    for i, point in enumerate(pts):
        if i == 0:
            tangent = pts[1] - pts[0]
        elif i == len(pts) - 1:
            tangent = pts[-1] - pts[-2]
        else:
            tangent = pts[i + 1] - pts[i - 1]
        if tangent.length < 1e-8:
            continue
        tangent.normalize()
        if normal is None:
            ref = mathutils.Vector((0, 0, 1)) if abs(tangent.z) < 0.85 else mathutils.Vector((1, 0, 0))
            normal = tangent.cross(ref).normalized()
        else:
            normal = normal - tangent * normal.dot(tangent)
            if normal.length < 1e-6:
                ref = mathutils.Vector((0, 0, 1)) if abs(tangent.z) < 0.85 else mathutils.Vector((1, 0, 0))
                normal = tangent.cross(ref)
            normal.normalize()
        bitangent = tangent.cross(normal).normalized()
        frames.append((point, normal.copy(), bitangent))
    rings = []
    for point, nrm, bit in frames:
        ring = []
        for s in range(sides):
            ang = s / sides * math.tau
            ring.append(bm.verts.new(point + (nrm * math.cos(ang) + bit * math.sin(ang)) * radius))
        rings.append(ring)
    for i in range(len(rings) - 1):
        for s in range(sides):
            s2 = (s + 1) % sides
            try:
                bm.faces.new((rings[i][s], rings[i][s2], rings[i + 1][s2], rings[i + 1][s]))
            except ValueError:
                pass
    try:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])
    except ValueError:
        pass


def bezier(a, b, c, n):
    pts = []
    a, b, c = mathutils.Vector(a), mathutils.Vector(b), mathutils.Vector(c)
    for i in range(n):
        t = i / (n - 1)
        u = 1 - t
        pts.append(a * u * u + b * 2 * u * t + c * t * t)
    return pts


def add_faucet(bm, origin, reach=0.14, height=0.13, radius=0.011, lever="right"):
    """Single-lever spout. Origin sits on the deck; the spout reaches toward -Y."""
    base = mathutils.Vector(origin)
    top = base + mathutils.Vector((0, 0, height))
    end = base + mathutils.Vector((0, -reach, height * 0.42))
    ctrl = base + mathutils.Vector((0, -reach * 0.45, height * 1.12))
    add_tube(bm, [base, top] + bezier(top, ctrl, end, 9)[1:], radius, sides=12)
    add_sphere(bm, radius * 1.15, tuple(base), u=12, v=8)
    add_torus(bm, radius * 1.7, radius * 0.38, tuple(base + mathutils.Vector((0, 0, 0.004))), segments=20, sides=8)
    # Aerator.
    add_cyl(bm, radius * 0.85, 0.012, tuple(end + mathutils.Vector((0, 0, -0.008))), segments=12)
    side = 1 if lever == "right" else -1
    lever_a = base + mathutils.Vector((0, 0, height * 0.62))
    lever_b = lever_a + mathutils.Vector((0.055 * side, -0.012, 0.028))
    add_tube(bm, [lever_a, lever_b], radius * 0.55, sides=8)


def add_drain(bm, center, radius=0.018):
    add_cyl(bm, radius, 0.004, center, segments=16)
    add_cyl(bm, radius * 0.45, 0.005, (center[0], center[1], center[2] + 0.001), segments=12)


def add_water(bm, rx, ry, z, origin=(0, 0, 0)):
    add_cyl(bm, 1.0, 0.008, (origin[0], origin[1], z), segments=SEG, scale=(rx, ry, 1))


def _resample(pts, n):
    segs = []
    total = 0.0
    for i in range(len(pts)):
        j = (i + 1) % len(pts)
        dist = math.hypot(pts[j][0] - pts[i][0], pts[j][1] - pts[i][1])
        segs.append(dist)
        total += dist
    out = []
    for k in range(n):
        target = total * k / n
        acc = 0.0
        placed = False
        for i, dist in enumerate(segs):
            if acc + dist >= target - 1e-8:
                t = 0 if dist < 1e-8 else (target - acc) / dist
                a, b = pts[i], pts[(i + 1) % len(pts)]
                out.append((a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t))
                placed = True
                break
            acc += dist
        if not placed:
            out.append(pts[0])
    return out


def _rounded_rect(hw, hd, radius, n):
    r = min(radius, hw * 0.46, hd * 0.46)
    raw = []

    def edge(a, b, steps):
        for i in range(steps):
            t = i / steps
            raw.append((a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t))

    def arc(cx, cy, a0, a1, steps):
        for i in range(steps):
            ang = a0 + (a1 - a0) * i / steps
            raw.append((cx + math.cos(ang) * r, cy + math.sin(ang) * r))

    edge((hw, 0), (hw, hd - r), 4)
    arc(hw - r, hd - r, 0, math.pi / 2, 4)
    edge((hw - r, hd), (-(hw - r), hd), 8)
    arc(-(hw - r), hd - r, math.pi / 2, math.pi, 4)
    edge((-hw, hd - r), (-hw, -(hd - r)), 8)
    arc(-(hw - r), -(hd - r), math.pi, math.pi * 1.5, 4)
    edge((-(hw - r), -hd), (hw - r, -hd), 8)
    arc(hw - r, -(hd - r), -math.pi / 2, 0, 4)
    edge((hw, -(hd - r)), (hw, 0), 4)
    return _resample(raw, n)


def _oval(rx, ry, n):
    return [(math.cos(i / n * math.tau) * rx, math.sin(i / n * math.tau) * ry) for i in range(n)]


def add_holed_slab(bm, hw, hd, corner, rx, ry, z0, z1, n=56):
    outer = _rounded_rect(hw, hd, corner, n)
    inner = _oval(rx, ry, n)

    def layer(loop, z):
        return [bm.verts.new((x, y, z)) for x, y in loop]

    ot, ob = layer(outer, z1), layer(outer, z0)
    it, ib = layer(inner, z1), layer(inner, z0)
    for i in range(n):
        j = (i + 1) % n
        try:
            bm.faces.new((ot[i], ot[j], it[j], it[i]))
            bm.faces.new((ob[i], ib[i], ib[j], ob[j]))
            bm.faces.new((ot[i], ob[i], ob[j], ot[j]))
            bm.faces.new((it[i], it[j], ib[j], ib[i]))
        except ValueError:
            pass


def arch_loop(width, height, arch, n_side=10, n_arch=18):
    """Closed CCW loop in XZ: bottom left to right, up, over the arch, down."""
    hw = width * 0.5
    spring = max(0.02, height - arch)
    pts = []
    for i in range(n_side):
        pts.append((-hw + (2 * hw) * i / n_side, 0.0))
    for i in range(n_side):
        pts.append((hw, spring * i / n_side))
    for i in range(1, n_arch + 1):
        ang = (i / n_arch) * math.pi
        pts.append((math.cos(ang) * hw, spring + math.sin(ang) * arch))
    for i in range(1, n_side):
        pts.append((-hw, spring * (1 - i / n_side)))
    return pts


def inset_loop(pts, dist):
    n = len(pts)
    out = []
    for i in range(n):
        p0, p1, p2 = pts[(i - 1) % n], pts[i], pts[(i + 1) % n]
        v1 = (p1[0] - p0[0], p1[1] - p0[1])
        v2 = (p2[0] - p1[0], p2[1] - p1[1])
        l1 = math.hypot(*v1) or 1
        l2 = math.hypot(*v2) or 1
        v1 = (v1[0] / l1, v1[1] / l1)
        v2 = (v2[0] / l2, v2[1] / l2)
        n1 = (-v1[1], v1[0])
        n2 = (-v2[1], v2[0])
        normal = (n1[0] + n2[0], n1[1] + n2[1])
        ln = math.hypot(*normal) or 1
        normal = (normal[0] / ln, normal[1] / ln)
        denom = normal[0] * n1[0] + normal[1] * n1[1]
        scale = dist / denom if abs(denom) > 0.3 else dist
        scale = max(-dist * 2.5, min(dist * 2.5, scale))
        out.append((p1[0] + normal[0] * scale, p1[1] + normal[1] * scale))
    return out


def add_arch_band(bm, outer, inner, y_front, y_back):
    n = len(outer)

    def ring(loop, y):
        return [bm.verts.new((p[0], y, p[1])) for p in loop]

    of, ob = ring(outer, y_front), ring(outer, y_back)
    inf, inb = ring(inner, y_front), ring(inner, y_back)
    for i in range(n):
        j = (i + 1) % n
        try:
            bm.faces.new((of[i], of[j], inf[j], inf[i]))
            bm.faces.new((ob[j], ob[i], inb[i], inb[j]))
            bm.faces.new((of[i], ob[i], ob[j], of[j]))
            bm.faces.new((inf[j], inf[i], inb[i], inb[j]))
        except ValueError:
            pass


def add_arch_solid(bm, loop, y_front, y_back):
    n = len(loop)
    front = [bm.verts.new((p[0], y_front, p[1])) for p in loop]
    back = [bm.verts.new((p[0], y_back, p[1])) for p in loop]
    cx = sum(p[0] for p in loop) / n
    cz = sum(p[1] for p in loop) / n
    cf = bm.verts.new((cx, y_front, cz))
    cb = bm.verts.new((cx, y_back, cz))
    for i in range(n):
        j = (i + 1) % n
        try:
            bm.faces.new((front[i], front[j], back[j], back[i]))
            bm.faces.new((cf, front[j], front[i]))
            bm.faces.new((cb, back[i], back[j]))
        except ValueError:
            pass


def add_arch_fan(bm, loop, y):
    n = len(loop)
    cx = sum(p[0] for p in loop) / n
    cz = sum(p[1] for p in loop) / n
    center = bm.verts.new((cx, y, cz))
    ring = [bm.verts.new((p[0], y, p[1])) for p in loop]
    for i in range(n):
        j = (i + 1) % n
        try:
            bm.faces.new((center, ring[i], ring[j]))
        except ValueError:
            pass


def commit(name, mat, build, recalc=True):
    mesh = bpy.data.meshes.new(name)
    bm = bmesh.new()
    build(bm)
    if recalc and bm.faces:
        bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=0.00015)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    link(obj)
    if mat is not None:
        if isinstance(mat, (list, tuple)):
            for item in mat:
                mesh.materials.append(item)
        else:
            mesh.materials.append(mat)
    return obj


def aim_front(obj) -> None:
    """Flip a single-sided panel so its normal points toward -Y."""
    mesh = obj.data
    mesh.update()
    total = sum(poly.normal.y for poly in mesh.polygons)
    if total <= 0:
        return
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.reverse_faces(bm, faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()


def join_parts(parts, name):
    parts = [p for p in parts if p is not None and p.data and len(p.data.polygons)]
    if not parts:
        raise RuntimeError(f"{name} produced no faces")
    if bpy.context.mode != "OBJECT":
        bpy.ops.object.mode_set(mode="OBJECT")
    if len(parts) == 1:
        parts[0].name = name
        parts[0].data.name = name
        return parts[0]
    bpy.ops.object.select_all(action="DESELECT")
    for part in parts:
        part.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    obj = bpy.context.view_layer.objects.active
    obj.name = name
    obj.data.name = name
    return obj


def settle(obj, wall: bool) -> None:
    mesh = obj.data
    xs = [v.co.x for v in mesh.vertices]
    ys = [v.co.y for v in mesh.vertices]
    zs = [v.co.z for v in mesh.vertices]
    dx = -(min(xs) + max(xs)) * 0.5
    dy = -max(ys) if wall else -(min(ys) + max(ys)) * 0.5
    dz = -min(zs)
    for vert in mesh.vertices:
        vert.co.x += dx
        vert.co.y += dy
        vert.co.z += dz
    mesh.update()


def _project(co, normal, scale):
    if abs(normal.z) >= 0.62:
        return co.x / scale, co.y / scale
    if abs(normal.x) >= abs(normal.y):
        return co.y / scale, co.z / scale
    return co.x / scale, co.z / scale


def _project_wood(co, normal, scale):
    # Seams in the wood image run along U, so U is the horizontal axis and V is up.
    if abs(normal.z) >= 0.62:
        return co.x / scale, co.y / scale
    if abs(normal.x) >= abs(normal.y):
        return co.y / scale, co.z / scale
    return co.x / scale, co.z / scale


def box_uv(obj) -> None:
    mesh = obj.data
    if not mesh.polygons or not mesh.materials:
        return
    bm = bmesh.new()
    bm.from_mesh(mesh)
    layer = bm.loops.layers.uv.get("UVMap") or bm.loops.layers.uv.new("UVMap")
    for face in bm.faces:
        mat = mesh.materials[face.material_index] if face.material_index < len(mesh.materials) else None
        mode = mat.get("uv_mode", "none") if mat else "none"
        if mode in ("none", "authored"):
            continue
        scale = float(mat.get("uv_scale", 0.5)) or 0.5
        project = _project_wood if mode == "wood" else _project
        for loop in face.loops:
            loop[layer].uv = project(loop.vert.co, face.normal, scale)
    bm.to_mesh(mesh)
    bm.free()


def smooth_split(obj, angle_deg=50) -> None:
    mesh = obj.data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bm.normal_update()
    limit = math.radians(angle_deg)
    sharp = []
    for edge in bm.edges:
        if len(edge.link_faces) < 2:
            continue
        try:
            if edge.calc_face_angle(math.pi) > limit:
                sharp.append(edge)
        except ValueError:
            pass
    if sharp:
        bmesh.ops.split_edges(bm, edges=sharp)
    bm.to_mesh(mesh)
    bm.free()
    for poly in mesh.polygons:
        poly.use_smooth = True
    if hasattr(mesh, "use_auto_smooth"):
        mesh.use_auto_smooth = True
        mesh.auto_smooth_angle = limit
    mesh.update()


def tag(obj, ident, label, wall) -> None:
    obj["hearth_id"] = ident
    obj["hearth_label"] = label
    obj["hearth_kind"] = "bathroom"
    obj["hearth_mount"] = "wall" if wall else "floor"
    obj["hearth_front"] = "-Y"
    obj["hearth_status"] = "stylized"
    obj["hearth_note"] = "Original Hearth bathroom prop."


def finalize(parts, ident, label, wall=False, angle=50):
    obj = join_parts(parts, ident)
    settle(obj, wall)
    box_uv(obj)
    smooth_split(obj, angle)
    tag(obj, ident, label, wall)
    return obj


def local_bbox(obj):
    pts = [mathutils.Vector(corner) for corner in obj.bound_box]
    mn = mathutils.Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    mx = mathutils.Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    return (mn + mx) * 0.5, mx - mn


# --- shared fixture pieces --------------------------------------------------

BOWL = [
    (0.00, 0.00),
    (0.162, 0.00),
    (0.186, 0.03),
    (0.178, 0.11),
    (0.162, 0.22),
    (0.178, 0.33),
    (0.202, 0.39),
    (0.210, 0.422),
    (0.156, 0.422),
    (0.146, 0.39),
    (0.10, 0.30),
    (0.05, 0.23),
    (0.00, 0.208),
]

BIDET = [
    (0.00, 0.00),
    (0.15, 0.00),
    (0.182, 0.028),
    (0.172, 0.09),
    (0.158, 0.18),
    (0.182, 0.28),
    (0.208, 0.348),
    (0.152, 0.348),
    (0.10, 0.25),
    (0.00, 0.20),
]

PEDESTAL = [
    (0.00, 0.00),
    (0.145, 0.00),
    (0.158, 0.025),
    (0.11, 0.08),
    (0.052, 0.18),
    (0.046, 0.42),
    (0.058, 0.58),
    (0.095, 0.66),
    (0.132, 0.705),
    (0.00, 0.705),
]

BASIN = [
    (0.00, 0.00),
    (0.09, 0.00),
    (0.155, 0.02),
    (0.205, 0.075),
    (0.228, 0.12),
    (0.232, 0.148),
    (0.168, 0.148),
    (0.155, 0.12),
    (0.095, 0.05),
    (0.00, 0.028),
]

TUB = [
    (0.00, 0.00),
    (0.30, 0.00),
    (0.335, 0.028),
    (0.345, 0.09),
    (0.338, 0.24),
    (0.35, 0.46),
    (0.372, 0.54),
    (0.355, 0.575),
    (0.318, 0.555),
    (0.30, 0.48),
    (0.275, 0.28),
    (0.22, 0.14),
    (0.00, 0.105),
]


def add_open_lid(bm, profile, sx, sy, origin, hinge, angle):
    tmp = bmesh.new()
    revolve(tmp, profile, sx=sx, sy=sy, origin=origin)
    bmesh.ops.rotate(
        tmp,
        verts=list(tmp.verts),
        cent=mathutils.Vector(hinge),
        matrix=mathutils.Matrix.Rotation(angle, 3, "X"),
    )
    append(bm, tmp)


def add_seat(bm, z, major, minor, sy, origin=(0, 0, 0)):
    add_torus(bm, major, minor, (origin[0], origin[1], z), segments=SEG, sides=12, scale=(1, sy, 1))
    add_torus(
        bm,
        major - minor * 0.2,
        minor * 0.32,
        (origin[0], origin[1], z - minor * 0.85),
        segments=SEG,
        sides=8,
        scale=(1, sy, 1),
    )


LID = [
    (0.00, 0.004),
    (0.168, 0.002),
    (0.184, 0.014),
    (0.12, 0.026),
    (0.00, 0.03),
]


def toilet_seat_lid(bm, sy, hinge_y, seat_mat, seam_mat, lid_mat, open_angle=-1.05):
    add_seat(bm, 0.438, 0.176, 0.02, sy)
    # The seam torus is the second mesh in add_seat; both share the bm, so the
    # seat object is one material and the seam is its own object. Built separately.
    hinge = (0.0, hinge_y, 0.47)
    add_open_lid(bm, LID, 1.0, sy, (0, 0, 0.45), hinge, open_angle)
    for x in (-0.06, 0.06):
        add_cyl(bm, 0.016, 0.03, (x, hinge_y, 0.468), segments=12, axis="X")


# --- objects ----------------------------------------------------------------

def build_skirted_toilet():
    parts = []
    sy = 1.34

    def add(name, mat, fn, recalc=True):
        parts.append(commit(name, mat, fn, recalc=recalc))

    add("bowl", MAT["porcelain"], lambda bm: revolve(bm, BOWL, sy=sy))
    add("water", MAT["water"], lambda bm: add_water(bm, 0.07, 0.09, 0.24))
    add("seat", MAT["seat"], lambda bm: add_torus(bm, 0.172, 0.016, (0, 0, 0.438), segments=SEG, sides=12, scale=(1, sy, 1)))
    add("seam", MAT["shadow"], lambda bm: add_torus(bm, 0.162, 0.005, (0, 0, 0.422), segments=40, sides=8, scale=(1, sy, 1)))
    hinge_y = 0.155 * sy
    add(
        "lid",
        MAT["seat"],
        lambda bm: add_open_lid(bm, LID, 0.92, sy * 0.92, (0, 0, 0.45), (0, hinge_y, 0.45), -0.8),
    )
    for index, x in enumerate((-0.055, 0.055)):
        add(f"hinge{index}", MAT["porcelain"], lambda bm, x=x: add_cyl(bm, 0.015, 0.028, (x, hinge_y, 0.462), segments=12, axis="X"))
    # Two-piece tank, heavily rounded, sitting on the rear of the bowl.
    add("tank", MAT["porcelain"], lambda bm: add_rounded_box(bm, (0.38, 0.16, 0.32), (0, 0.26, 0.52), bevel=0.03, segs=3))
    add("tank_lid", MAT["porcelain"], lambda bm: add_rounded_box(bm, (0.40, 0.18, 0.038), (0, 0.26, 0.695), bevel=0.012, segs=2))
    add("button", MAT["brass"], lambda bm: add_cyl(bm, 0.022, 0.014, (0.05, 0.26, 0.722), segments=16))
    add("bezel", MAT["brass_dark"], lambda bm: add_torus(bm, 0.028, 0.0045, (0.05, 0.26, 0.716), segments=20, sides=8))
    return finalize(parts, "skirted-toilet", "Skirted toilet")


def build_wall_hung_toilet():
    parts = []
    sy = 1.22
    bowl = [
        (0.00, 0.38),
        (0.12, 0.36),
        (0.175, 0.40),
        (0.198, 0.50),
        (0.205, 0.56),
        (0.15, 0.56),
        (0.105, 0.48),
        (0.04, 0.43),
        (0.00, 0.415),
    ]

    def add(name, mat, fn):
        parts.append(commit(name, mat, fn))

    # Floating bowl in front of an arched in-wall shroud. The shroud is the
    # second toilet's silhouette: no tank on the floor.
    # Panel bottom shares the bowl's floor. The bowl, water, seat, and lid
    # sit 10 cm farther back so the rear of the bowl enters the panel.
    outer = [(x, z + 0.36) for x, z in arch_loop(0.44, 0.58, 0.13, 8, 14)]
    inner = inset_loop(outer, 0.038)
    add("shroud", MAT["porcelain"], lambda bm: add_arch_solid(bm, outer, -0.02, 0.04))
    add("shroud_panel", MAT["porcelain"], lambda bm: add_arch_solid(bm, inner, -0.032, -0.02))
    oy = -0.26
    add("bowl", MAT["porcelain"], lambda bm: revolve(bm, bowl, sy=sy, origin=(0, oy, 0)))
    add("water", MAT["water"], lambda bm: add_water(bm, 0.065, 0.075, 0.45, origin=(0, oy, 0)))
    add(
        "seat",
        MAT["seat"],
        lambda bm: add_torus(bm, 0.168, 0.018, (0, oy, 0.578), segments=SEG, sides=12, scale=(1, sy, 1)),
    )
    hinge_y = oy + 0.168 * sy - 0.03
    add(
        "lid",
        MAT["seat"],
        lambda bm: add_open_lid(bm, LID, 0.96, sy * 0.96, (0, oy, 0.59), (0, hinge_y, 0.61), -0.48),
    )
    add("plate", MAT["porcelain"], lambda bm: add_rounded_box(bm, (0.18, 0.014, 0.16), (0, -0.05, 0.66), bevel=0.008, segs=2))
    add("flush_l", MAT["brass"], lambda bm: add_cyl(bm, 0.032, 0.012, (-0.038, -0.062, 0.66), segments=18, axis="Y"))
    add("flush_r", MAT["brass"], lambda bm: add_cyl(bm, 0.024, 0.012, (0.038, -0.062, 0.66), segments=18, axis="Y"))
    return finalize(parts, "wall-hung-toilet", "Wall-hung toilet", wall=True)


def build_deck_bidet():
    parts = []
    sy = 1.36

    def add(name, mat, fn):
        parts.append(commit(name, mat, fn))

    add("bowl", MAT["porcelain"], lambda bm: revolve(bm, BIDET, sy=sy, origin=(0, -0.02, 0)))
    add("water", MAT["water"], lambda bm: add_water(bm, 0.075, 0.09, 0.23, origin=(0, -0.02, 0)))
    add("drain_ring", MAT["brass"], lambda bm: add_drain(bm, (0, -0.02, 0.20)))
    add(
        "faucet",
        MAT["brass"],
        lambda bm: add_faucet(bm, (0, 0.16, 0.35), reach=0.16, height=0.10, radius=0.012),
    )
    return finalize(parts, "deck-bidet", "Deck bidet")


def build_pedestal_sink():
    parts = []

    def add(name, mat, fn):
        parts.append(commit(name, mat, fn))

    add("pedestal", MAT["porcelain"], lambda bm: revolve(bm, PEDESTAL))
    add("basin", MAT["porcelain"], lambda bm: revolve(bm, BASIN, sx=1.18, sy=0.96, origin=(0, -0.02, 0.69)))
    add("water", MAT["water"], lambda bm: add_water(bm, 0.12, 0.09, 0.78, origin=(0, -0.02, 0)))
    add("drain", MAT["brass"], lambda bm: add_drain(bm, (0, -0.02, 0.725), 0.016))
    add(
        "faucet",
        MAT["brass"],
        lambda bm: add_faucet(bm, (0, 0.14, 0.845), reach=0.15, height=0.12, radius=0.012),
    )
    return finalize(parts, "pedestal-sink", "Pedestal sink")


def _cabinet_box(bm, w, d, z0, z1, toe=0.08):
    # Recessed toe kick, then a carcass, then a darker front reveal.
    add_rounded_box(bm, (w - 0.06, d - 0.05, toe), (0, 0.02, toe * 0.5), bevel=0.004, segs=1)


def build_basin_vanity():
    parts = []
    w, d = 1.02, 0.52
    counter_z0, counter_z1 = 0.84, 0.90

    def add(name, mat, fn):
        parts.append(commit(name, mat, fn))

    add("toe", MAT["oak_dark"], lambda bm: add_rounded_box(bm, (w - 0.08, d - 0.06, 0.08), (0, 0.015, 0.04), bevel=0.004, segs=1))
    add("carcass", MAT["oak"], lambda bm: add_rounded_box(bm, (w, d, 0.74), (0, 0.0, 0.47), bevel=0.008, segs=2))
    add("reveal", MAT["oak_dark"], lambda bm: add_rounded_box(bm, (w - 0.02, 0.012, 0.70), (0, -d * 0.5 - 0.002, 0.47), bevel=0.003, segs=1))
    door_w, door_h, door_d = 0.44, 0.62, 0.02
    for index, x in enumerate((-0.235, 0.235)):
        add(
            f"door{index}",
            MAT["oak"],
            lambda bm, x=x: (
                add_rounded_box(bm, (door_w, door_d, door_h), (x, -d * 0.5 - 0.016, 0.47), bevel=0.006, segs=2),
                add_rounded_box(bm, (door_w * 0.72, 0.012, door_h * 0.72), (x, -d * 0.5 - 0.03, 0.47), bevel=0.004, segs=2),
            ),
        )
        knob_x = x + (0.16 if x < 0 else -0.16)
        add(f"knob{index}", MAT["brass"], lambda bm, knob_x=knob_x: add_sphere(bm, 0.016, (knob_x, -d * 0.5 - 0.046, 0.47), u=14, v=10))
    add(
        "counter",
        MAT["stone"],
        lambda bm: add_holed_slab(bm, w * 0.5 + 0.02, d * 0.5 + 0.015, 0.04, 0.155, 0.115, counter_z0, counter_z1),
    )
    add("basin", MAT["porcelain"], lambda bm: revolve(bm, BASIN, sx=0.86, sy=0.64, origin=(0, 0.0, 0.755)))
    add("water", MAT["water"], lambda bm: add_water(bm, 0.11, 0.075, 0.84))
    add("drain", MAT["brass"], lambda bm: add_drain(bm, (0, 0.0, 0.79), 0.015))
    add("faucet", MAT["brass"], lambda bm: add_faucet(bm, (0, 0.18, counter_z1), reach=0.16, height=0.125, radius=0.012))
    add(
        "splash",
        MAT["tile"],
        lambda bm: add_rounded_box(bm, (w + 0.02, 0.02, 0.10), (0, d * 0.5 - 0.01, counter_z1 + 0.05), bevel=0.004, segs=1),
    )
    return finalize(parts, "basin-vanity", "Basin vanity")


def build_arched_mirror():
    parts = []
    outer = arch_loop(0.58, 0.92, 0.24, 8, 18)
    inner = inset_loop(outer, 0.048)
    lip = inset_loop(inner, 0.012)

    def add(name, mat, fn, recalc=True):
        parts.append(commit(name, mat, fn, recalc=recalc))

    add("frame", MAT["brass"], lambda bm: add_arch_band(bm, outer, inner, -0.028, 0.0))
    add("lip", MAT["brass_dark"], lambda bm: add_arch_band(bm, inner, lip, -0.034, -0.02))
    glass = commit("glass", MAT["mirror"], lambda bm: add_arch_fan(bm, lip, -0.02), recalc=False)
    aim_front(glass)
    parts.append(glass)
    return finalize(parts, "arched-mirror", "Arched mirror", wall=True, angle=38)


def build_soaking_tub():
    parts = []

    def add(name, mat, fn):
        parts.append(commit(name, mat, fn))

    add("shell", MAT["porcelain"], lambda bm: revolve(bm, TUB, sx=2.15, sy=1.0))
    add("water", MAT["water"], lambda bm: add_water(bm, 0.55, 0.24, 0.16))
    add("drain", MAT["brass"], lambda bm: add_drain(bm, (0, 0, 0.115), 0.02))
    # Floor-mounted filler at the head, spout reaching back over the rim.
    def filler(bm):
        base = mathutils.Vector((0.86, 0.0, 0.0))
        top = base + mathutils.Vector((0, 0, 0.72))
        spout_end = mathutils.Vector((0.62, 0.0, 0.62))
        ctrl = mathutils.Vector((0.78, 0.0, 0.78))
        add_tube(bm, [base, top] + bezier(top, ctrl, spout_end, 8)[1:], 0.016, sides=12)
        add_torus(bm, 0.04, 0.008, tuple(base + mathutils.Vector((0, 0, 0.01))), segments=20, sides=8)
        add_cyl(bm, 0.012, 0.016, tuple(spout_end + mathutils.Vector((0, 0, -0.01))), segments=12)
        for side in (-1, 1):
            hub = base + mathutils.Vector((0, 0, 0.48))
            grip = hub + mathutils.Vector((0, 0.055 * side, 0))
            add_tube(bm, [hub, grip], 0.008, sides=8)
            add_sphere(bm, 0.012, tuple(grip), u=10, v=8)

    add("filler", MAT["brass"], filler)
    return finalize(parts, "soaking-tub", "Soaking tub")


def build_shower_stall():
    parts = []
    hx, hy = 0.46, 0.46

    def add(name, mat, fn, recalc=True):
        parts.append(commit(name, mat, fn, recalc=recalc))

    add("tray", MAT["tile"], lambda bm: add_rounded_box(bm, (0.96, 0.96, 0.05), (0, 0, 0.025), bevel=0.01, segs=2))
    add("curb_f", MAT["porcelain"], lambda bm: add_rounded_box(bm, (0.98, 0.06, 0.09), (0, -hy, 0.07), bevel=0.008, segs=1))
    add("curb_b", MAT["porcelain"], lambda bm: add_rounded_box(bm, (0.98, 0.06, 0.09), (0, hy, 0.07), bevel=0.008, segs=1))
    add("curb_l", MAT["porcelain"], lambda bm: add_rounded_box(bm, (0.06, 0.86, 0.09), (-hx, 0, 0.07), bevel=0.008, segs=1))
    add("curb_r", MAT["porcelain"], lambda bm: add_rounded_box(bm, (0.06, 0.86, 0.09), (hx, 0, 0.07), bevel=0.008, segs=1))
    add("floor", MAT["tile"], lambda bm: add_rounded_box(bm, (0.84, 0.84, 0.02), (0, 0, 0.055), bevel=0.004, segs=1))
    add("drain", MAT["brass"], lambda bm: add_drain(bm, (0, 0.05, 0.066), 0.028))
    # Tiled back wall with a recessed niche, so the stall is not a glass box.
    add("wall_l", MAT["tile"], lambda bm: add_rounded_box(bm, (0.28, 0.05, 1.9), (-0.32, hy, 1.05), bevel=0.004, segs=1))
    add("wall_r", MAT["tile"], lambda bm: add_rounded_box(bm, (0.28, 0.05, 1.9), (0.32, hy, 1.05), bevel=0.004, segs=1))
    add("wall_below", MAT["tile"], lambda bm: add_rounded_box(bm, (0.36, 0.05, 0.85), (0, hy, 0.52), bevel=0.004, segs=1))
    add("wall_above", MAT["tile"], lambda bm: add_rounded_box(bm, (0.36, 0.05, 0.7), (0, hy, 1.6), bevel=0.004, segs=1))
    add("niche", MAT["tile"], lambda bm: add_rounded_box(bm, (0.34, 0.045, 0.32), (0, hy + 0.012, 1.12), bevel=0.006, segs=1))
    add("niche_shelf", MAT["stone"], lambda bm: add_rounded_box(bm, (0.32, 0.04, 0.015), (0, hy + 0.01, 0.98), bevel=0.002, segs=1))
    add("bottle", MAT["porcelain"], lambda bm: revolve(bm, [
        (0.00, 0.0), (0.028, 0.0), (0.034, 0.02), (0.032, 0.11), (0.018, 0.14), (0.00, 0.145),
    ], origin=(0.0, hy - 0.01, 0.99)))
    add("bottle_pump", MAT["brass"], lambda bm: add_cyl(bm, 0.01, 0.04, (0.0, hy - 0.01, 1.15), segments=12))
    # Brass frame.
    for x, y in ((-hx, -hy), (hx, -hy), (-hx, hy), (hx, hy)):
        add(f"post{x:.2f}{y:.2f}", MAT["brass"], lambda bm, x=x, y=y: add_cyl(bm, 0.014, 1.9, (x, y, 1.05), segments=12))
    add("header", MAT["brass"], lambda bm: add_cyl(bm, 0.012, 0.92, (0, -hy, 1.98), segments=12, axis="X"))
    add("side_head_l", MAT["brass"], lambda bm: add_cyl(bm, 0.012, 0.92, (-hx, 0, 1.98), segments=12, axis="Y"))
    add("side_head_r", MAT["brass"], lambda bm: add_cyl(bm, 0.012, 0.92, (hx, 0, 1.98), segments=12, axis="Y"))
    # Glass returns and a door swung outward.
    # Glass bottoms at 8 cm, seated in the curb (curb top is 11.5 cm).
    add("glass_l", MAT["glass"], lambda bm: add_rounded_box(bm, (0.012, 0.78, 1.86), (-hx, 0.02, 1.01), bevel=0.001, segs=1))
    add("glass_r", MAT["glass"], lambda bm: add_rounded_box(bm, (0.012, 0.78, 1.86), (hx, 0.02, 1.01), bevel=0.001, segs=1))

    swing = mathutils.Matrix.Rotation(-0.18, 3, "Z")
    hinge = mathutils.Vector((-0.38, -hy, 0))

    def door(bm):
        add_rounded_box(bm, (0.78, 0.012, 1.86), (0.02, -hy, 1.01), bevel=0.001, segs=1)
        bmesh.ops.rotate(bm, verts=list(bm.verts), cent=hinge, matrix=swing)

    def pull(bm):
        # Placed on the closed door's latch side, 2 cm off the outer face, then swung with it.
        add_cyl(bm, 0.01, 0.28, (0.32, -hy - 0.006 - 0.02, 1.0), segments=10)
        bmesh.ops.rotate(bm, verts=list(bm.verts), cent=hinge, matrix=swing)

    add("door", MAT["glass"], door)
    add("pull", MAT["brass"], pull)
    # Ceiling rain head inside the stall, distinct from the wall-mounted one.
    add("arm", MAT["brass"], lambda bm: add_tube(bm, [(0, hy - 0.04, 1.9), (0, 0.05, 1.9), (0, 0.05, 1.84)], 0.01, sides=8))
    add("head", MAT["brass"], lambda bm: add_cyl(bm, 0.09, 0.02, (0, 0.05, 1.83), segments=24))
    return finalize(parts, "shower-stall", "Shower stall", angle=35)


def build_rain_shower_head():
    parts = []

    def add(name, mat, fn):
        parts.append(commit(name, mat, fn))

    flange = (0.0, -0.01, 0.22)
    elbow = (0.0, -0.16, 0.30)
    drop = (0.0, -0.34, 0.16)

    def arm(bm):
        add_tube(bm, bezier(flange, elbow, drop, 12), 0.013, sides=12)
        add_cyl(bm, 0.045, 0.012, (0, 0, 0.22), segments=20, axis="Y")

    add("arm", MAT["brass"], arm)
    add("head", MAT["brass"], lambda bm: add_cyl(bm, 0.115, 0.028, drop, segments=32))
    add("rim", MAT["brass_dark"], lambda bm: add_torus(bm, 0.1, 0.008, (drop[0], drop[1], drop[2] - 0.008), segments=32, sides=8))
    # Nozzle bumps on the face.
    def nozzles(bm):
        for ring, count, rad in ((0.035, 6, 0.006), (0.078, 12, 0.0055)):
            for i in range(count):
                ang = i / count * math.tau
                center = (drop[0] + math.cos(ang) * ring, drop[1] + math.sin(ang) * ring, drop[2] - 0.016)
                add_sphere(bm, rad, center, u=8, v=6)

    add("nozzles", MAT["brass_dark"], nozzles)
    return finalize(parts, "rain-shower-head", "Rain head", wall=True)


def _towel_point(s, t, width, front, back, bar_r):
    x = (s - 0.5) * width
    fold = math.sin(s * math.pi * 5.0) * 0.012
    if t < 0.40:
        u = t / 0.40
        y = -(bar_r + 0.004) - fold * (1.0 - u)
        z = -front * (1.0 - u)
        z -= math.sin(s * math.pi) * 0.018 * (1.0 - u)
    elif t < 0.60:
        u = (t - 0.40) / 0.20
        ang = u * math.pi
        y = -math.cos(ang) * (bar_r + 0.003)
        z = math.sin(ang) * (bar_r + 0.003)
    else:
        u = (t - 0.60) / 0.40
        y = (bar_r + 0.004) + fold * u * 0.7
        z = -back * u
        z -= math.sin(s * math.pi) * 0.012 * u
    return mathutils.Vector((x, y, z))


def add_drape(bm, width=0.46, front=0.40, back=0.30, bar_r=0.014, thick=0.008):
    nu, nv = 22, 28
    layer = bm.loops.layers.uv.new("UVMap")
    grid = []
    for j in range(nv):
        row = []
        t = j / (nv - 1)
        for i in range(nu):
            s = i / (nu - 1)
            row.append(_towel_point(s, t, width, front, back, bar_r))
        grid.append(row)

    def normal_at(i, j):
        i0, i1 = max(0, i - 1), min(nu - 1, i + 1)
        j0, j1 = max(0, j - 1), min(nv - 1, j + 1)
        du = grid[j][i1] - grid[j][i0]
        dv = grid[j1][i] - grid[j0][i]
        nrm = dv.cross(du)
        if nrm.length < 1e-8:
            return mathutils.Vector((0, -1, 0))
        return nrm.normalized()

    outer = []
    inner = []
    for j in range(nv):
        orow, irow = [], []
        for i in range(nu):
            nrm = normal_at(i, j)
            orow.append(bm.verts.new(grid[j][i] + nrm * thick * 0.5))
            irow.append(bm.verts.new(grid[j][i] - nrm * thick * 0.5))
        outer.append(orow)
        inner.append(irow)

    def quad(a, b, c, d, s0, t0, s1, t1):
        try:
            face = bm.faces.new((a, b, c, d))
        except ValueError:
            return
        uvs = [(s0, t0), (s1, t0), (s1, t1), (s0, t1)]
        for loop, uv in zip(face.loops, uvs):
            loop[layer].uv = uv

    for j in range(nv - 1):
        t0, t1 = j / (nv - 1), (j + 1) / (nv - 1)
        for i in range(nu - 1):
            s0, s1 = i / (nu - 1), (i + 1) / (nu - 1)
            quad(outer[j][i], outer[j][i + 1], outer[j + 1][i + 1], outer[j + 1][i], s0, t0, s1, t1)
            quad(inner[j][i], inner[j + 1][i], inner[j + 1][i + 1], inner[j][i + 1], s0, t0, s1, t1)
    # Hems along the border so the cloth has thickness.
    for i in range(nu - 1):
        quad(outer[0][i], inner[0][i], inner[0][i + 1], outer[0][i + 1], 0, 0, 1, 0.02)
        quad(outer[-1][i + 1], inner[-1][i + 1], inner[-1][i], outer[-1][i], 0, 1, 1, 0.98)
    for j in range(nv - 1):
        quad(outer[j][0], outer[j + 1][0], inner[j + 1][0], inner[j][0], 0, 0, 0.02, 1)
        quad(outer[j][-1], inner[j][-1], inner[j + 1][-1], outer[j + 1][-1], 1, 0, 0.98, 1)


def build_towel_bar():
    parts = []

    def add(name, mat, fn):
        parts.append(commit(name, mat, fn))

    bar_z = 0.42
    add("cloth", MAT["towel"], lambda bm: add_drape(bm))
    # Lift the drape so the bar is at bar_z. The drape is built around z=0.
    # Easier to place the hardware at the drape's bar, then settle drops the hem to the floor.
    add("bar", MAT["brass"], lambda bm: add_cyl(bm, 0.014, 0.62, (0, 0, 0), segments=16, axis="X"))
    for x in (-0.28, 0.28):
        add(f"post{x}", MAT["brass"], lambda bm, x=x: add_tube(bm, [(x, 0.0, 0.0), (x, 0.045, -0.02), (x, 0.07, -0.02)], 0.01, sides=8))
        add(f"rose{x}", MAT["brass"], lambda bm, x=x: add_cyl(bm, 0.028, 0.008, (x, 0.074, -0.02), segments=16, axis="Y"))
    return finalize(parts, "towel-bar", "Towel bar", wall=True)


def add_plush_mat(bm):
    hx, hy, radius = 0.40, 0.25, 0.08
    nu, nv = 36, 22
    layer_field = 0

    def inside(x, y):
        qx = abs(x) - (hx - radius)
        qy = abs(y) - (hy - radius)
        return math.hypot(max(qx, 0), max(qy, 0)) + min(max(qx, qy), 0) - radius

    def clamp(x, y):
        if inside(x, y) <= 0:
            return x, y
        lo, hi = 0.0, 1.0
        for _ in range(14):
            mid = (lo + hi) * 0.5
            if inside(x * mid, y * mid) > 0:
                hi = mid
            else:
                lo = mid
        return x * lo, y * lo

    top, bot = [], []
    border = []
    for j in range(nv):
        trow, brow, browflag = [], [], []
        y = -hy + (2 * hy) * j / (nv - 1)
        for i in range(nu):
            x = -hx + (2 * hx) * i / (nu - 1)
            x, y2 = clamp(x, y)
            dist = inside(x, y2)
            edge = dist > -0.035
            puff = 0.0 if edge else (0.012 + 0.005 * _noise(i * 1.3, j * 1.7))
            trow.append(bm.verts.new((x, y2, 0.012 + puff)))
            brow.append(bm.verts.new((x, y2, 0.0)))
            browflag.append(edge)
        top.append(trow)
        bot.append(brow)
        border.append(browflag)

    def face(verts, edge):
        try:
            poly = bm.faces.new(verts)
        except ValueError:
            return
        poly.material_index = 1 if edge else 0

    for j in range(nv - 1):
        for i in range(nu - 1):
            edge = any(
                (
                    border[j][i],
                    border[j][i + 1],
                    border[j + 1][i],
                    border[j + 1][i + 1],
                )
            )
            face((top[j][i], top[j][i + 1], top[j + 1][i + 1], top[j + 1][i]), edge)
            face((bot[j][i], bot[j + 1][i], bot[j + 1][i + 1], bot[j][i + 1]), edge)
    for i in range(nu - 1):
        face((top[0][i], bot[0][i], bot[0][i + 1], top[0][i + 1]), True)
        face((top[-1][i + 1], bot[-1][i + 1], bot[-1][i], top[-1][i]), True)
    for j in range(nv - 1):
        face((top[j][0], top[j + 1][0], bot[j + 1][0], bot[j][0]), True)
        face((top[j][-1], bot[j][-1], bot[j + 1][-1], top[j + 1][-1]), True)
    del layer_field


def build_bath_mat():
    obj = commit("mat", (MAT["mat"], MAT["mat_edge"]), add_plush_mat)
    return finalize([obj], "bath-mat", "Bath mat", angle=55)


def build_paper_holder():
    parts = []

    def add(name, mat, fn):
        parts.append(commit(name, mat, fn))

    add("plate", MAT["brass"], lambda bm: add_rounded_box(bm, (0.08, 0.012, 0.12), (0, 0, 0.08), bevel=0.006, segs=2))
    add("arm", MAT["brass"], lambda bm: add_tube(bm, [(0, -0.006, 0.08), (0, -0.05, 0.08), (0.07, -0.05, 0.08)], 0.008, sides=8))
    # Roll along X, with a visible cardboard tube and a hanging tail.
    roll = [
        (0.018, -0.055),
        (0.058, -0.055),
        (0.062, -0.035),
        (0.062, 0.035),
        (0.058, 0.055),
        (0.018, 0.055),
    ]
    def roll_mesh(bm):
        tmp = bmesh.new()
        revolve(tmp, roll, segments=32)
        bmesh.ops.rotate(tmp, verts=list(tmp.verts), cent=mathutils.Vector(), matrix=mathutils.Matrix.Rotation(math.pi / 2, 3, "Y"))
        bmesh.ops.translate(tmp, verts=list(tmp.verts), vec=(0.02, -0.05, 0.08))
        append(bm, tmp)

    add("roll", MAT["soap"], roll_mesh)
    add("tube", MAT["oak"], lambda bm: add_cyl(bm, 0.016, 0.1, (0.02, -0.05, 0.08), segments=16, axis="X"))
    def tail(bm):
        nu, nv = 8, 10
        grid = []
        for j in range(nv):
            row = []
            t = j / (nv - 1)
            for i in range(nu):
                s = i / (nu - 1)
                x = -0.03 + s * 0.06
                y = -0.05 - 0.01 - t * 0.07
                z = 0.02 - t * 0.09 - s * 0.01
                row.append(bm.verts.new((x, y, z)))
            grid.append(row)
        for j in range(nv - 1):
            for i in range(nu - 1):
                try:
                    bm.faces.new((grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]))
                except ValueError:
                    pass

    add("tail", MAT["soap"], tail)
    return finalize(parts, "paper-holder", "Paper holder", wall=True)


def _foot(bm, origin):
    revolve(
        bm,
        [
            (0.00, 0.00),
            (0.042, 0.00),
            (0.046, 0.012),
            (0.026, 0.032),
            (0.02, 0.05),
            (0.03, 0.066),
            (0.00, 0.066),
        ],
        segments=20,
        origin=origin,
    )


def build_linen_column():
    parts = []
    w, d = 0.46, 0.36

    def add(name, mat, fn):
        parts.append(commit(name, mat, fn))

    for x in (-1, 1):
        for y in (-1, 1):
            add(f"foot{x}{y}", MAT["oak_dark"], lambda bm, x=x, y=y: _foot(bm, (x * 0.16, y * 0.1, 0)))
    add("side_l", MAT["oak"], lambda bm: add_rounded_box(bm, (0.02, d, 1.08), (-w * 0.5 + 0.01, 0, 0.62), bevel=0.003, segs=1))
    add("side_r", MAT["oak"], lambda bm: add_rounded_box(bm, (0.02, d, 1.08), (w * 0.5 - 0.01, 0, 0.62), bevel=0.003, segs=1))
    add("back", MAT["oak_dark"], lambda bm: add_rounded_box(bm, (w - 0.04, 0.016, 1.08), (0, d * 0.5 - 0.012, 0.62), bevel=0.002, segs=1))
    add("bottom", MAT["oak"], lambda bm: add_rounded_box(bm, (w - 0.04, d - 0.02, 0.02), (0, 0, 0.076), bevel=0.002, segs=1))
    add("shelf", MAT["oak"], lambda bm: add_rounded_box(bm, (w - 0.04, d - 0.03, 0.018), (0, -0.01, 0.50), bevel=0.002, segs=1))
    add("top_shelf", MAT["oak"], lambda bm: add_rounded_box(bm, (w - 0.04, d - 0.02, 0.018), (0, 0, 0.86), bevel=0.002, segs=1))
    # Lower door and upper drawer, open niche between them with a rolled towel.
    add("door", MAT["oak"], lambda bm: (
        add_rounded_box(bm, (w - 0.08, 0.02, 0.36), (0, -d * 0.5 - 0.004, 0.28), bevel=0.004, segs=1),
        add_rounded_box(bm, (w - 0.16, 0.012, 0.26), (0, -d * 0.5 - 0.016, 0.28), bevel=0.003, segs=1),
    ))
    add("door_knob", MAT["brass"], lambda bm: add_sphere(bm, 0.014, (0.1, -d * 0.5 - 0.028, 0.28), u=12, v=8))
    add("drawer", MAT["oak"], lambda bm: (
        add_rounded_box(bm, (w - 0.08, 0.02, 0.2), (0, -d * 0.5 - 0.004, 0.98), bevel=0.004, segs=1),
        add_rounded_box(bm, (w - 0.16, 0.012, 0.12), (0, -d * 0.5 - 0.016, 0.98), bevel=0.003, segs=1),
    ))
    add("drawer_pull", MAT["brass"], lambda bm: add_cyl(bm, 0.006, 0.1, (0, -d * 0.5 - 0.026, 0.98), segments=10, axis="X"))
    add("roll", MAT["towel"], lambda bm: add_cyl(bm, 0.045, 0.28, (0, -0.02, 0.554), segments=20, axis="Y", scale=(1, 1, 1)))
    add("roll_end", MAT["sage"], lambda bm: add_sphere(bm, 0.045, (0, -0.16, 0.554), u=16, v=12))
    add("crown", MAT["oak"], lambda bm: add_rounded_box(bm, (w + 0.04, d + 0.03, 0.04), (0, 0, 1.18), bevel=0.008, segs=2))
    add("crown_trim", MAT["oak_dark"], lambda bm: add_rounded_box(bm, (w + 0.015, d + 0.01, 0.02), (0, 0, 1.15), bevel=0.004, segs=1))
    return finalize(parts, "linen-column", "Linen column", angle=42)


def build_pedal_bin():
    parts = []
    shell = [
        (0.00, 0.012),
        (0.085, 0.012),
        (0.09, 0.03),
        (0.105, 0.22),
        (0.098, 0.30),
        (0.112, 0.312),
        (0.118, 0.30),
        (0.112, 0.22),
        (0.10, 0.02),
        (0.00, 0.00),
    ]

    def add(name, mat, fn):
        parts.append(commit(name, mat, fn))

    add("body", MAT["porcelain"], lambda bm: revolve(bm, shell, sx=1.12, sy=0.9))
    add("band", MAT["brass"], lambda bm: add_torus(bm, 0.112, 0.008, (0, 0, 0.18), segments=40, sides=8, scale=(1.12, 0.9, 1)))
    def lid(bm):
        revolve(bm, [(0.00, 0.0), (0.10, 0.0), (0.118, 0.016), (0.06, 0.04), (0.00, 0.048)], sx=1.12, sy=0.9, origin=(0, 0, 0.31))
        bmesh.ops.rotate(
            bm,
            verts=list(bm.verts),
            cent=mathutils.Vector((0, 0.1, 0.32)),
            matrix=mathutils.Matrix.Rotation(-0.55, 3, "X"),
        )

    add("lid", MAT["porcelain"], lid)
    add("pedal", MAT["brass"], lambda bm: add_rounded_box(bm, (0.07, 0.05, 0.012), (0, -0.09, 0.006), bevel=0.004, segs=1))
    return finalize(parts, "pedal-bin", "Pedal bin")


def build_lidded_hamper():
    parts = []
    rx, ry = 0.18, 0.14

    def add(name, mat, fn):
        parts.append(commit(name, mat, fn))

    add("plinth", MAT["oak_dark"], lambda bm: revolve(bm, [
        (0.00, 0.0), (0.16, 0.0), (0.175, 0.02), (0.17, 0.06), (0.00, 0.06),
    ], sx=rx / 0.17, sy=ry / 0.17))
    for i in range(14):
        ang = i / 14 * math.tau
        x, y = math.cos(ang) * (rx - 0.01), math.sin(ang) * (ry - 0.008)
        add(
            f"slat{i}",
            MAT["oak"],
            lambda bm, x=x, y=y, ang=ang: add_rounded_box(bm, (0.012, 0.034, 0.43), (x, y, 0.265), bevel=0.002, segs=1, yaw=ang),
        )
    add("rim", MAT["oak_dark"], lambda bm: add_torus(bm, 0.17, 0.012, (0, 0, 0.49), segments=40, sides=8, scale=(rx / 0.17, ry / 0.17, 1)))
    add("cloth", MAT["towel"], lambda bm: add_sphere(bm, 0.12, (0, -0.01, 0.46), u=20, v=14, scale=(1.2, 0.9, 0.7)))
    def lid(bm):
        revolve(
            bm,
            [(0.00, 0.0), (0.16, 0.0), (0.175, 0.016), (0.08, 0.03), (0.00, 0.036)],
            sx=rx / 0.16,
            sy=ry / 0.16,
            origin=(0, 0, 0.5),
        )
        bmesh.ops.rotate(
            bm,
            verts=list(bm.verts),
            cent=mathutils.Vector((0, ry, 0.5)),
            matrix=mathutils.Matrix.Rotation(-0.9, 3, "X"),
        )

    add("lid", MAT["oak"], lid)
    add("hinge", MAT["brass"], lambda bm: add_cyl(bm, 0.01, 0.08, (0, ry, 0.5), segments=10, axis="X"))
    return finalize(parts, "lidded-hamper", "Lidded hamper", angle=40)


def build_floor_scale():
    parts = []

    def add(name, mat, fn):
        parts.append(commit(name, mat, fn))

    add("ring", MAT["brass"], lambda bm: add_torus(bm, 0.145, 0.012, (0, 0, 0.016), segments=48, sides=10))
    add("face", MAT["scale_face"], lambda bm: add_cyl(bm, 0.138, 0.012, (0, 0, 0.02), segments=48))
    add("glass", MAT["screen"], lambda bm: add_cyl(bm, 0.132, 0.006, (0, 0, 0.028), segments=48))
    for i in range(12):
        ang = i / 12 * math.tau
        x, y = math.cos(ang) * 0.112, math.sin(ang) * 0.112
        add(f"tick{i}", MAT["needle"], lambda bm, x=x, y=y, ang=ang: add_rounded_box(bm, (0.008, 0.03, 0.006), (x, y, 0.034), bevel=0.001, segs=1, yaw=ang))
    add("hub", MAT["brass"], lambda bm: add_cyl(bm, 0.014, 0.01, (0, 0, 0.036), segments=16))
    add("needle", MAT["needle"], lambda bm: add_rounded_box(bm, (0.008, 0.1, 0.006), (0.0, 0.032, 0.04), bevel=0.001, segs=1))
    return finalize(parts, "floor-scale", "Floor scale", angle=32)


def _folded_towel(bm, center, w, d, h, hang=0.04):
    x, y, z = center
    add_rounded_box(bm, (w, d, h), (x, y, z), bevel=0.008, segs=2)
    add_rounded_box(bm, (w * 0.92, d * 0.55, h * 0.45), (x, y - d * 0.15, z + h * 0.2), bevel=0.006, segs=2)
    add_rounded_box(bm, (w * 0.92, hang, h * 0.7), (x, y - d * 0.5 - hang * 0.3, z - h * 0.15), bevel=0.005, segs=2)


def build_towel_shelf():
    parts = []

    def add(name, mat, fn):
        parts.append(commit(name, mat, fn))

    add("board", MAT["oak"], lambda bm: add_rounded_box(bm, (0.72, 0.16, 0.028), (0, -0.08, 0.34), bevel=0.006, segs=2))
    for x in (-0.28, 0.28):
        def brace(bm, x=x):
            # A quarter-round bracket against the wall.
            # Top end enters the shelf. The wall end passes through the rose.
            add_tube(
                bm,
                bezier((x, -0.04, 0.348), (x, -0.08, 0.24), (x, 0.0, 0.16), 8),
                0.01,
                sides=8,
            )
            add_cyl(bm, 0.016, 0.008, (x, 0.0, 0.16), segments=12, axis="Y")

        add(f"brace{x}", MAT["oak_dark"], brace)
    add("towel_a", MAT["towel"], lambda bm: _folded_towel(bm, (-0.14, -0.08, 0.39), 0.26, 0.12, 0.05))
    add("towel_b", MAT["sage"], lambda bm: _folded_towel(bm, (0.16, -0.07, 0.40), 0.24, 0.12, 0.055, hang=0.035))
    return finalize(parts, "towel-shelf", "Towel shelf", wall=True, angle=40)


def build_tub_caddy():
    parts = []

    def add(name, mat, fn):
        parts.append(commit(name, mat, fn))

    add("rail_f", MAT["oak"], lambda bm: add_cyl(bm, 0.012, 0.74, (0, -0.06, 0.08), segments=12, axis="X"))
    add("rail_b", MAT["oak"], lambda bm: add_cyl(bm, 0.012, 0.74, (0, 0.06, 0.08), segments=12, axis="X"))
    for i, x in enumerate((-0.3, -0.15, 0.0, 0.15, 0.3)):
        add(f"slat{i}", MAT["oak"], lambda bm, x=x: add_rounded_box(bm, (0.06, 0.14, 0.012), (x, 0, 0.09), bevel=0.003, segs=1))
    # Hooks that drop over a tub rim.
    for x in (-0.32, 0.32):
        add(
            f"hook{x}",
            MAT["oak_dark"],
            lambda bm, x=x: add_tube(bm, [(x, -0.06, 0.08), (x, -0.06, 0.0), (x, 0.02, 0.0), (x, 0.02, 0.05)], 0.01, sides=8),
        )
    add("book_cover", MAT["cover"], lambda bm: add_rounded_box(bm, (0.14, 0.1, 0.02), (-0.16, 0.0, 0.11), bevel=0.003, segs=1))
    add("pages", MAT["page"], lambda bm: add_rounded_box(bm, (0.12, 0.09, 0.012), (-0.16, 0.0, 0.118), bevel=0.002, segs=1))
    add("candle", MAT["soap"], lambda bm: revolve(bm, [
        (0.00, 0.0), (0.028, 0.0), (0.03, 0.01), (0.026, 0.07), (0.00, 0.075),
    ], origin=(0.18, 0.0, 0.1)))
    add("wick", MAT["wick"], lambda bm: add_cyl(bm, 0.002, 0.012, (0.18, 0.0, 0.18), segments=6))
    add("flame", MAT["flame"], lambda bm: add_sphere(bm, 0.008, (0.18, 0.0, 0.195), u=10, v=8, scale=(0.7, 0.7, 1.3)))
    return finalize(parts, "tub-caddy", "Tub caddy")


def build_pump_bottle():
    parts = []

    def add(name, mat, fn):
        parts.append(commit(name, mat, fn))

    add("body", MAT["porcelain"], lambda bm: revolve(bm, [
        (0.00, 0.0), (0.03, 0.0), (0.038, 0.02), (0.04, 0.09), (0.028, 0.13), (0.016, 0.15), (0.00, 0.155),
    ]))
    add("band", MAT["sage"], lambda bm: add_torus(bm, 0.039, 0.008, (0, 0, 0.07), segments=28, sides=8))
    add("collar", MAT["brass"], lambda bm: add_cyl(bm, 0.014, 0.02, (0, 0, 0.165), segments=14))
    add("head", MAT["brass"], lambda bm: add_tube(bm, [(0, 0, 0.175), (0, 0, 0.195), (0, -0.028, 0.2)], 0.006, sides=8))
    return finalize(parts, "pump-bottle", "Pump bottle")


def build_brush_cup():
    parts = []
    cup = [
        (0.00, 0.008),
        (0.026, 0.008),
        (0.03, 0.02),
        (0.032, 0.09),
        (0.038, 0.108),
        (0.044, 0.112),
        (0.04, 0.09),
        (0.034, 0.012),
        (0.00, 0.00),
    ]

    def add(name, mat, fn):
        parts.append(commit(name, mat, fn))

    add("cup", MAT["porcelain"], lambda bm: revolve(bm, cup))
    def brushes(bm):
        for x, color_later, tilt in ((-0.012, -0.4, 0.15), (0.014, 0.5, -0.1)):
            tmp = bmesh.new()
            add_cyl(tmp, 0.004, 0.13, (0, 0, 0.12), segments=10)
            add_cyl(tmp, 0.007, 0.02, (0, 0, 0.175), segments=10)
            bmesh.ops.rotate(tmp, verts=list(tmp.verts), cent=mathutils.Vector((0, 0, 0.11)), matrix=mathutils.Matrix.Rotation(tilt, 3, "X"))
            bmesh.ops.translate(tmp, verts=list(tmp.verts), vec=(x, 0, 0))
            append(bm, tmp)

    add("brushes", MAT["bristle"], brushes)
    add("handle_band", MAT["sage"], lambda bm: add_cyl(bm, 0.0045, 0.04, (-0.012, -0.01, 0.14), segments=8))
    return finalize(parts, "brush-cup", "Brush cup")


def build_bowl_brush():
    parts = []
    holder = [
        (0.00, 0.01),
        (0.04, 0.01),
        (0.048, 0.03),
        (0.05, 0.1),
        (0.042, 0.13),
        (0.055, 0.145),
        (0.06, 0.14),
        (0.052, 0.1),
        (0.045, 0.02),
        (0.00, 0.00),
    ]

    def add(name, mat, fn):
        parts.append(commit(name, mat, fn))

    add("holder", MAT["porcelain"], lambda bm: revolve(bm, holder))
    add("handle", MAT["oak"], lambda bm: add_cyl(bm, 0.008, 0.26, (0, 0, 0.28), segments=12))
    add("head", MAT["bristle"], lambda bm: add_sphere(bm, 0.034, (0, 0, 0.1), u=16, v=12, scale=(1, 1, 1.15)))
    add("knob", MAT["brass"], lambda bm: add_sphere(bm, 0.012, (0, 0, 0.415), u=12, v=8))
    return finalize(parts, "bowl-brush", "Bowl brush")


def build_soap_dish():
    parts = []
    dish = [
        (0.00, 0.004),
        (0.03, 0.004),
        (0.045, 0.012),
        (0.055, 0.02),
        (0.062, 0.028),
        (0.055, 0.032),
        (0.04, 0.02),
        (0.00, 0.012),
    ]

    def add(name, mat, fn):
        parts.append(commit(name, mat, fn))

    add("dish", MAT["sage"], lambda bm: revolve(bm, dish, sx=1.7, sy=1.05))
    for i, y in enumerate((-0.02, 0.0, 0.02)):
        add(f"ridge{i}", MAT["porcelain"], lambda bm, y=y: add_rounded_box(bm, (0.07, 0.006, 0.006), (0, y, 0.03), bevel=0.001, segs=1))
    add("soap", MAT["soap"], lambda bm: add_rounded_box(bm, (0.075, 0.042, 0.024), (0.005, 0, 0.046), bevel=0.008, segs=2))
    return finalize(parts, "soap-dish", "Soap dish")


CATALOG = [
    ("skirted-toilet", "Skirted toilet", build_skirted_toilet),
    ("wall-hung-toilet", "Wall-hung toilet", build_wall_hung_toilet),
    ("deck-bidet", "Deck bidet", build_deck_bidet),
    ("pedestal-sink", "Pedestal sink", build_pedestal_sink),
    ("basin-vanity", "Basin vanity", build_basin_vanity),
    ("arched-mirror", "Arched mirror", build_arched_mirror),
    ("soaking-tub", "Soaking tub", build_soaking_tub),
    ("shower-stall", "Shower stall", build_shower_stall),
    ("rain-shower-head", "Rain head", build_rain_shower_head),
    ("towel-bar", "Towel bar", build_towel_bar),
    ("bath-mat", "Bath mat", build_bath_mat),
    ("paper-holder", "Paper holder", build_paper_holder),
    ("linen-column", "Linen column", build_linen_column),
    ("pedal-bin", "Pedal bin", build_pedal_bin),
    ("lidded-hamper", "Lidded hamper", build_lidded_hamper),
    ("floor-scale", "Floor scale", build_floor_scale),
    ("towel-shelf", "Towel shelf", build_towel_shelf),
    ("tub-caddy", "Tub caddy", build_tub_caddy),
    ("pump-bottle", "Pump bottle", build_pump_bottle),
    ("brush-cup", "Brush cup", build_brush_cup),
    ("bowl-brush", "Bowl brush", build_bowl_brush),
    ("soap-dish", "Soap dish", build_soap_dish),
]


# --- export and catalog sheet -----------------------------------------------

def enable_gltf() -> None:
    import addon_utils

    addon_utils.enable("io_scene_gltf2")


def export_object(obj, path) -> None:
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.gltf(
        filepath=path,
        export_format="GLB",
        use_selection=True,
        export_apply=True,
        export_yup=True,
        export_materials="EXPORT",
        export_extras=True,
    )


def _studio(scene):
    world = bpy.data.worlds.new("BathStudio")
    world.use_nodes = True
    bg = world.node_tree.nodes["Background"]
    bg.inputs[0].default_value = (0.96, 0.93, 0.88, 1)
    bg.inputs[1].default_value = 0.28
    scene.world = world
    key = bpy.data.objects.new("key", bpy.data.lights.new("key", "AREA"))
    key.data.shape = "RECTANGLE"
    key.data.size = 1.6
    key.data.size_y = 1.1
    key.data.energy = 110
    key.data.color = (1.0, 0.96, 0.9)
    key.location = (1.5, -1.7, 1.9)
    look_at(key, (0, 0, 0))
    link(key)
    fill = bpy.data.objects.new("fill", bpy.data.lights.new("fill", "AREA"))
    fill.data.size = 1.8
    fill.data.energy = 35
    fill.data.color = (0.82, 0.88, 0.95)
    fill.location = (-1.7, -0.8, 0.9)
    look_at(fill, (0, 0, 0))
    link(fill)
    rim = bpy.data.objects.new("rim", bpy.data.lights.new("rim", "AREA"))
    rim.data.size = 1.2
    rim.data.energy = 55
    rim.data.color = (1.0, 0.94, 0.86)
    rim.location = (-0.3, 1.8, 1.5)
    look_at(rim, (0, 0, 0))
    link(rim)
    cam_data = bpy.data.cameras.new("catalog")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = 2.25
    cam_data.clip_start = 0.01
    cam_data.clip_end = 40
    cam = bpy.data.objects.new("catalog_cam", cam_data)
    cam.location = mathutils.Vector((0.78, -1.65, 0.72)).normalized() * 4.4
    look_at(cam, (0, 0, 0))
    link(cam)
    scene.camera = cam
    plinth_mesh = bpy.data.meshes.new("plinth")
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=48, radius1=1, radius2=1, depth=0.012)
    bm.to_mesh(plinth_mesh)
    bm.free()
    plinth = bpy.data.objects.new("plinth", plinth_mesh)
    plinth.data.materials.append(_principled("Plinth", "#e7d9c6", 0.92))
    link(plinth)
    catch_mesh = bpy.data.meshes.new("catch")
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1)
    bmesh.ops.scale(bm, verts=list(bm.verts), vec=(8, 8, 0.02))
    bm.to_mesh(catch_mesh)
    bm.free()
    catch = bpy.data.objects.new("catch", catch_mesh)
    catch.is_shadow_catcher = True
    link(catch)
    scene.render.engine = "CYCLES"
    scene.cycles.samples = SAMPLES
    scene.cycles.use_denoising = False
    scene.cycles.device = "CPU"
    scene.cycles.max_bounces = 6
    scene.cycles.transmission_bounces = 6
    scene.cycles.transparent_max_bounces = 8
    scene.cycles.caustics_reflective = False
    scene.cycles.caustics_refractive = False
    scene.cycles.use_adaptive_sampling = True
    scene.cycles.adaptive_threshold = 0.04
    scene.render.film_transparent = True
    scene.render.resolution_x = 520
    scene.render.resolution_y = 520
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    return cam, plinth, catch


def _fit(cam, obj, plinth, catch) -> None:
    center, dims = local_bbox(obj)
    longest = max(dims.x, dims.y, dims.z, 0.05)
    scale = 1.0 / longest
    obj.location = (-center.x * scale, -center.y * scale, -center.z * scale)
    obj.scale = (scale, scale, scale)
    bpy.context.view_layer.update()
    floor = -0.5 * dims.z * scale
    foot = max(dims.x, dims.y) * scale
    radius = min(0.58, max(0.18, foot * 0.5))
    plinth.location = (0, 0, floor - 0.01)
    plinth.scale = (radius, radius, 1)
    catch.location = (0, 0, floor - 0.02)
    bpy.context.view_layer.update()
    # Every display copy is normalized to a longest side of 1. A fixed
    # orthographic frame keeps the 3/4 view inside the cell, including the plinth.


def render_cells(objects):
    os.makedirs(CELL_DIR, exist_ok=True)
    scene = bpy.context.scene
    cam, plinth, catch = _studio(scene)
    paths = []
    for obj, label in objects:
        for other, _ in objects:
            other.hide_render = True
        dup = obj.copy()
        dup.data = obj.data
        dup.animation_data_clear()
        link(dup)
        dup.hide_render = False
        dup.rotation_euler = (0, 0, 0)
        _fit(cam, dup, plinth, catch)
        path = os.path.join(CELL_DIR, f"{obj.name}.png")
        scene.render.filepath = path
        bpy.ops.render.render(write_still=True)
        paths.append((path, label))
        bpy.data.objects.remove(dup, do_unlink=True)
        print("rendered", label)
    return paths


def composite(paths, out_path) -> None:
    sys.path.append("/usr/lib/python3/dist-packages")
    from PIL import Image, ImageDraw, ImageFont

    cols = 6
    cell_w, img = 520, 520
    lab_h = 64
    gap_x, gap_y, margin = 22, 18, 36
    rows = math.ceil(len(paths) / cols)
    width = margin * 2 + cols * cell_w + (cols - 1) * gap_x
    height = margin * 2 + rows * (img + lab_h) + (rows - 1) * gap_y
    sheet = Image.new("RGB", (width, height), (244, 240, 232))
    draw = ImageDraw.Draw(sheet)
    for index, (path, label) in enumerate(paths):
        row, col = divmod(index, cols)
        row_count = cols if row < rows - 1 else len(paths) - (rows - 1) * cols
        row_w = row_count * cell_w + (row_count - 1) * gap_x
        x0 = (width - row_w) // 2 if row == rows - 1 else margin
        x = x0 + col * (cell_w + gap_x)
        y = margin + row * (img + lab_h + gap_y)
        cell = Image.open(path).convert("RGBA")
        base = Image.new("RGBA", cell.size, (244, 240, 232, 255))
        base.alpha_composite(cell)
        sheet.paste(base.convert("RGB"), (x, y))
        size = 26
        font = ImageFont.truetype(FONT, size)
        while size > 15 and draw.textlength(label, font=font) > cell_w - 12:
            size -= 1
            font = ImageFont.truetype(FONT, size)
        tw = draw.textlength(label, font=font)
        draw.text((x + (cell_w - tw) / 2, y + img + 16), label, fill=(78, 59, 48), font=font)
    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    sheet.save(out_path, "PNG")
    print("sheet", out_path, sheet.size)


def main() -> None:
    global MAT
    fresh()
    enable_gltf()
    MAT = make_materials()
    os.makedirs(MODEL_DIR, exist_ok=True)
    built = []
    for ident, label, builder in CATALOG:
        if ONLY and ident not in ONLY:
            continue
        try:
            obj = builder()
            center, dims = local_bbox(obj)
            path = os.path.join(MODEL_DIR, f"{ident}.glb")
            export_object(obj, path)
            with open(path, "rb") as handle:
                magic = handle.read(4)
            if magic != b"glTF":
                raise RuntimeError(f"{path} is not binary glTF")
            size = os.path.getsize(path)
            print(
                f"OK {ident:22} {dims.x*100:6.1f} x {dims.y*100:6.1f} x {dims.z*100:6.1f} cm"
                f"  faces={len(obj.data.polygons):6}  {size/1024:7.1f} KB"
            )
            # Park it on a gallery grid in the blend file, after the glb is at the origin.
            slot = len(built)
            obj.location = ((slot % 6) * 1.8, -(slot // 6) * 1.8, 0)
            built.append((obj, label))
        except Exception:
            print(f"FAILED {ident}")
            traceback.print_exc()
    if len(built) < 12 and not ONLY:
        raise SystemExit(f"only {len(built)} bathroom objects built")
    blend = os.path.join(HERE, "bathroom.blend")
    bpy.ops.wm.save_as_mainfile(filepath=blend)
    print("blend", blend)
    if os.environ.get("BATH_SKIP_SHEET"):
        return
    paths = render_cells(built)
    composite(paths, SHEET)


if __name__ == "__main__":
    main()
