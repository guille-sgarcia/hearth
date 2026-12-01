"""Author the Marlow dining set and export it to glTF.

Inventory of what was already in the repo: the neighborhood table in
``build_assets.py`` is a beveled slab on four cones, and its chair is two
boxes. ``build_bench`` is three slats, a flat back, and two cones. The desk
chair is a sphere on a box. Those meshes live inside the shared city and
furniture files, which this catalog does not rewrite. The pieces below are
the rebuilt dining set.

Original designs. Not copied from another game's meshes or names.

Run:
  blender --background --python art/blender/props/dining/build_dining.py
"""

from __future__ import annotations

import json
import math
import os
import subprocess
import sys

import bmesh
import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
ROOT = os.path.abspath(os.path.join(HERE, "..", "..", "..", ".."))

from kit import (  # noqa: E402
    Materials,
    Piece,
    arc,
    export_glb,
    fresh,
    lathe,
    move_coords,
    new_object,
    oval,
    prism,
    rrect,
    srgb,
    tube,
    turned,
)

MODEL_DIR = os.path.join(ROOT, "public", "models", "props", "dining")
BLEND_PATH = os.path.join(HERE, "dining.blend")
SHEET_PATH = os.environ.get(
    "HEARTH_DINING_SHEET",
    "/cursor/stores/bc-0809c7d1-2fce-4d79-8b0b-aa14e1490bae/media/props/dining.png",
)
CELL_DIR = os.environ.get("HEARTH_DINING_CELLS", "/tmp/dining-cells")


def rect(x0, x1, y0, y1):
    return [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]


def pillow(piece: Piece, name: str, center, size, cloth, piping=None, puff: float = 0.32) -> None:
    cx, cy, cz = center
    w, d, h = size

    def build(bm, cx=cx, cy=cy, cz=cz, w=w, d=d, h=h, puff=puff):
        bmesh.ops.create_uvsphere(bm, u_segments=28, v_segments=16, radius=0.5)
        for vert in bm.verts:
            vert.co.x *= w
            vert.co.y *= d
            vert.co.z *= h
            if vert.co.z < 0:
                vert.co.z *= 0.25
            else:
                nx = vert.co.x / w
                ny = vert.co.y / d
                vert.co.z += max(0.0, (1 - nx * nx) * (1 - ny * ny)) * h * puff
        move_coords(bm, Vector((cx, cy, cz)))

    piece.add(name, build, cloth, uv=7.0)
    if piping is None:
        return
    rx, ry = w * 0.47, d * 0.47
    welt_path = [
        (cx + math.cos(math.tau * i / 40) * rx, cy + math.sin(math.tau * i / 40) * ry, cz + h * 0.05)
        for i in range(40)
    ]
    piece.tube(name + "-welt", welt_path, 0.0075, piping, segments=8, closed=True, uv=8.0)


def spindle(piece: Piece, name: str, start, end, material, base: float = 0.011, samples: int = 12) -> None:
    a, b = Vector(start), Vector(end)
    path = [a.lerp(b, i / samples) for i in range(samples + 1)]
    piece.tube(name, path, lambda t, base=base: turned(t, base), material, segments=10, uv=4.0)


def chamfer_leg(piece: Piece, name: str, bottom, top, r0: float, r1: float, material) -> None:
    btm, top_v = Vector(bottom), Vector(top)

    def ring(bm, center: Vector, radius: float):
        chamfer = radius * 0.32
        pts = [
            (radius - chamfer, radius),
            (chamfer - radius, radius),
            (-radius, radius - chamfer),
            (-radius, chamfer - radius),
            (chamfer - radius, -radius),
            (radius - chamfer, -radius),
            (radius, chamfer - radius),
            (radius, radius - chamfer),
        ]
        return [bm.verts.new((center.x + x, center.y + y, center.z)) for x, y in pts]

    def build(bm, btm=btm, top_v=top_v, r0=r0, r1=r1):
        lower = ring(bm, btm, r0)
        upper = ring(bm, top_v, r1)
        bm.faces.new(list(reversed(lower)))
        bm.faces.new(upper)
        for i in range(8):
            j = (i + 1) % 8
            bm.faces.new((lower[i], lower[j], upper[j], upper[i]))

    piece.add(name, build, material, bevel=0.0025, uv=3.2)


def sabot(piece: Piece, name: str, x: float, y: float, material) -> None:
    profile = [(0.0, 0.0), (0.036, 0.0), (0.038, 0.008), (0.03, 0.018), (0.032, 0.03), (0.0, 0.032)]
    piece.lathe(name, profile, material, segments=18, move=(x, y, 0.0))


def upholstered(piece: Piece, name: str, origin, size, material, bow: float = 0.04, thick: float = 0.035, arch: float = 0.0, round_top: float = 0.62) -> None:
    w, h = size
    ox, oy, oz = origin

    def build(bm, w=w, h=h, bow=bow, thick=thick, arch=arch, round_top=round_top, ox=ox, oy=oy, oz=oz):
        nx, nz = 11, 14

        def layer(offset: float):
            grid = []
            for iz in range(nz):
                t = iz / (nz - 1)
                if t < round_top:
                    half = w * 0.5
                else:
                    u = (t - round_top) / max(1e-4, 1 - round_top)
                    half = w * 0.5 * math.cos(u * math.pi * 0.5)
                row = []
                for ix in range(nx):
                    s = (ix / (nx - 1) - 0.5) * 2
                    x = s * half
                    y = bow * math.sin(t * math.pi) * (1 - 0.22 * s * s) + offset
                    z = t * h + arch * (1 - s * s) * t
                    row.append(bm.verts.new((x, y, z)))
                grid.append(row)
            return grid

        front, back = layer(0.0), layer(-thick)

        def quads(grid, flip: bool) -> None:
            for iz in range(nz - 1):
                for ix in range(nx - 1):
                    quad = (grid[iz][ix], grid[iz][ix + 1], grid[iz + 1][ix + 1], grid[iz + 1][ix])
                    bm.faces.new(tuple(reversed(quad)) if flip else quad)

        def stitch(chain_a, chain_b) -> None:
            for i in range(len(chain_a) - 1):
                bm.faces.new((chain_a[i], chain_b[i], chain_b[i + 1], chain_a[i + 1]))

        quads(front, False)
        quads(back, True)
        stitch(back[0], front[0])
        stitch(front[-1], back[-1])
        stitch([front[i][0] for i in range(nz)], [back[i][0] for i in range(nz)])
        stitch([back[i][-1] for i in range(nz)], [front[i][-1] for i in range(nz)])
        move_coords(bm, Vector((ox, oy, oz)))

    piece.add(name, build, material, uv=6.5)


def frame_front(piece: Piece, name: str, x0, x1, z0, z1, y_front: float, material, panel, pull=None, knob=None, glazed: bool = False) -> None:
    """Raised-panel front. y_front is the face toward -Y; the cabinet sits behind it."""
    stile = min(0.042, (x1 - x0) * 0.16, (z1 - z0) * 0.22)
    depth = 0.018
    y0, y1 = y_front, y_front + depth
    bars = [
        (x0, x0 + stile, z0, z1),
        (x1 - stile, x1, z0, z1),
        (x0 + stile, x1 - stile, z1 - stile, z1),
        (x0 + stile, x1 - stile, z0, z0 + stile),
    ]
    for index, (xa, xb, za, zb) in enumerate(bars):
        piece.slab(f"{name}-bar-{index}", rect(xa, xb, y0, y1), za, zb, material, bevel=0.0012, uv=3.0)
    if glazed:
        if pull is not None or knob is not None:
            knob_z = (z0 + z1) * 0.5
            profile = [(0.0, 0.0), (0.008, 0.0), (0.01, 0.006), (0.006, 0.012), (0.0, 0.016)]
            piece.lathe(
                f"{name}-knob",
                profile,
                knob or pull,
                segments=12,
                spin=(math.radians(90), 0.0, 0.0),
                move=((x0 + x1) * 0.5 - (0.04 if x0 < 0 else -0.04), y_front - 0.004, knob_z),
            )
        return
    inset = stile * 0.55
    piece.slab(
        f"{name}-panel",
        rect(x0 + stile + 0.006, x1 - stile - 0.006, y0 + 0.008, y0 + 0.014),
        z0 + stile + 0.006,
        z1 - stile - 0.006,
        panel,
        bevel=0.001,
        uv=3.0,
    )
    piece.slab(
        f"{name}-raise",
        rect(x0 + stile + inset, x1 - stile - inset, y0 + 0.003, y0 + 0.009),
        z0 + stile + inset,
        z1 - stile - inset,
        panel,
        bevel=0.0016,
        uv=3.0,
    )
    if pull is not None:
        width = min(0.09, (x1 - x0) * 0.34)
        z = (z0 + z1) * 0.5
        x = (x0 + x1) * 0.5 - width * 0.5
        path = [
            (x, y_front - 0.002, z),
            (x, y_front - 0.012, z),
            (x + width * 0.12, y_front - 0.02, z),
            (x + width * 0.88, y_front - 0.02, z),
            (x + width, y_front - 0.012, z),
            (x + width, y_front - 0.002, z),
        ]
        piece.tube(f"{name}-pull", path, 0.0045, pull, segments=8)
    if knob is not None:
        profile = [(0.0, 0.0), (0.01, 0.0), (0.012, 0.005), (0.007, 0.012), (0.014, 0.02), (0.015, 0.026), (0.0, 0.03)]
        piece.lathe(
            f"{name}-knob",
            profile,
            knob,
            segments=16,
            spin=(math.radians(90), 0.0, 0.0),
            move=((x0 + x1) * 0.5, y_front - 0.006, (z0 + z1) * 0.55),
        )


def end_panel(piece: Piece, name: str, x_face: float, sign: float, y0, y1, z0, z1, material, panel) -> None:
    stile_y = 0.04
    stile_z = 0.04
    depth = 0.014 * sign
    outer = x_face + depth
    inner = x_face + depth * 0.35

    def span(xa, xb, ya, yb, za, zb, suffix, mat):
        piece.slab(f"{name}-{suffix}", rect(min(xa, xb), max(xa, xb), ya, yb), za, zb, mat, bevel=0.001, uv=3.0)

    span(x_face, outer, y0, y0 + stile_y, z0, z1, "a", material)
    span(x_face, outer, y1 - stile_y, y1, z0, z1, "b", material)
    span(x_face, outer, y0 + stile_y, y1 - stile_y, z1 - stile_z, z1, "c", material)
    span(x_face, outer, y0 + stile_y, y1 - stile_y, z0, z0 + stile_z, "d", material)
    span(x_face, inner, y0 + stile_y + 0.008, y1 - stile_y - 0.008, z0 + stile_z + 0.008, z1 - stile_z - 0.008, "panel", panel)


def runner_mesh(bm: bmesh.types.BMesh) -> None:
    half_l = 1.16
    half_w = 0.17
    table_half = 0.99
    top = 0.760
    xs, ys = 28, 5
    layers = []
    for side in (0.0, -0.004):
        grid = []
        for i in range(xs):
            t = i / (xs - 1)
            x = -half_l + 2 * half_l * t
            extra = max(0.0, abs(x) - table_half)
            sign = 1.0 if x >= 0 else -1.0
            hung_x = sign * (table_half + extra * 0.22)
            drop = extra * 0.92 + extra * extra * 0.35
            row = []
            for j in range(ys):
                s = (j / (ys - 1) - 0.5) * 2
                y = s * half_w * (1 - 0.15 * min(1.0, extra * 3))
                z = top - drop - abs(s) * 0.004 + side
                row.append(bm.verts.new((hung_x if extra > 0 else x, y, z)))
            grid.append(row)
        layers.append(grid)
    front, back = layers

    def quads(grid, flip):
        for i in range(xs - 1):
            for j in range(ys - 1):
                quad = (grid[i][j], grid[i][j + 1], grid[i + 1][j + 1], grid[i + 1][j])
                bm.faces.new(tuple(reversed(quad)) if flip else quad)

    quads(front, False)
    quads(back, True)
    for i in range(xs - 1):
        bm.faces.new((back[i][0], front[i][0], front[i + 1][0], back[i + 1][0]))
        bm.faces.new((front[i][-1], back[i][-1], back[i + 1][-1], front[i + 1][-1]))
    for j in range(ys - 1):
        bm.faces.new((front[0][j], back[0][j], back[0][j + 1], front[0][j + 1]))
        bm.faces.new((back[-1][j], front[-1][j], front[-1][j + 1], back[-1][j + 1]))


def petal(piece: Piece, name: str, origin, direction, length: float, width: float, material, cup: float = 0.012) -> None:
    def build(bm, origin=origin, direction=direction, length=length, width=width, cup=cup):
        nz, nx = 6, 5
        grid = []
        for iz in range(nz):
            t = iz / (nz - 1)
            half = math.sin(t * math.pi) ** 0.72 * width
            row = []
            for ix in range(nx):
                s = (ix / (nx - 1) - 0.5) * 2
                row.append(bm.verts.new((s * half, -cup * (1 - s * s) * math.sin(t * math.pi), t * length)))
            grid.append(row)
        for iz in range(nz - 1):
            for ix in range(nx - 1):
                bm.faces.new((grid[iz][ix], grid[iz][ix + 1], grid[iz + 1][ix + 1], grid[iz + 1][ix]))
        zaxis = Vector(direction).normalized()
        helper = Vector((0.0, 0.0, 1.0)) if abs(zaxis.z) < 0.85 else Vector((1.0, 0.0, 0.0))
        xaxis = helper.cross(zaxis).normalized()
        yaxis = zaxis.cross(xaxis).normalized()
        for vert in bm.verts:
            co = vert.co
            vert.co = Vector(origin) + xaxis * co.x + yaxis * co.y + zaxis * co.z

    piece.add(name, build, material, uv=4.0)


def blossom(piece: Piece, name: str, origin, yaw: float, material, size: float = 0.05) -> None:
    for i in range(5):
        angle = yaw + i * math.tau / 5
        direction = Vector((math.cos(angle) * 0.55, math.sin(angle) * 0.55, 0.8))
        petal(piece, f"{name}-p{i}", origin, direction, size, size * 0.42, material, 0.01)
    ox, oy, oz = origin

    def heart(bm, ox=ox, oy=oy, oz=oz, size=size):
        bmesh.ops.create_uvsphere(bm, u_segments=10, v_segments=8, radius=size * 0.22)
        move_coords(bm, Vector((ox, oy, oz)))

    piece.add(name + "-heart", heart, material, uv=2.0)


def leaf(piece: Piece, name: str, origin, direction, length: float, material) -> None:
    def build(bm, origin=origin, direction=direction, length=length):
        nz, nx = 6, 4
        grid = []
        for iz in range(nz):
            t = iz / (nz - 1)
            half = math.sin(t * math.pi) ** 0.85 * length * 0.22
            row = []
            for ix in range(nx):
                s = (ix / (nx - 1) - 0.5) * 2
                row.append(bm.verts.new((s * half, abs(s) * 0.004, t * length)))
            grid.append(row)
        for iz in range(nz - 1):
            for ix in range(nx - 1):
                bm.faces.new((grid[iz][ix], grid[iz][ix + 1], grid[iz + 1][ix + 1], grid[iz + 1][ix]))
        zaxis = Vector(direction).normalized()
        helper = Vector((0.0, 0.0, 1.0)) if abs(zaxis.z) < 0.85 else Vector((1.0, 0.0, 0.0))
        xaxis = helper.cross(zaxis).normalized()
        yaxis = zaxis.cross(xaxis).normalized()
        for vert in bm.verts:
            co = vert.co
            vert.co = Vector(origin) + xaxis * co.x + yaxis * co.y + zaxis * co.z

    piece.add(name, build, material, uv=3.0)


def sphere(piece: Piece, name: str, center, radius, material, scale=(1, 1, 1), segments=16) -> None:
    def build(bm, center=center, radius=radius, scale=scale):
        bmesh.ops.create_uvsphere(bm, u_segments=segments, v_segments=max(8, segments // 2), radius=radius)
        for vert in bm.verts:
            vert.co.x *= scale[0]
            vert.co.y *= scale[1]
            vert.co.z *= scale[2]
        move_coords(bm, Vector(center))

    piece.add(name, build, material, uv=2.0)


def build_small_table(mats: Materials) -> Piece:
    piece = Piece("small-table", "Small table")
    radius = 0.46
    top = [
        (0.0, 0.708),
        (radius * 0.35, 0.706),
        (radius * 0.82, 0.704),
        (radius * 0.93, 0.714),
        (radius * 0.99, 0.732),
        (radius, 0.744),
        (radius * 0.97, 0.752),
        (radius * 0.2, 0.754),
        (0.0, 0.754),
    ]
    piece.lathe("top", top, mats.oak, segments=40, uv=1.6)
    column = [
        (0.0, 0.03),
        (0.12, 0.02),
        (0.125, 0.045),
        (0.055, 0.09),
        (0.048, 0.2),
        (0.078, 0.28),
        (0.08, 0.34),
        (0.042, 0.42),
        (0.04, 0.58),
        (0.062, 0.64),
        (0.07, 0.69),
        (0.0, 0.70),
    ]
    piece.lathe("column", column, mats.walnut, segments=28, uv=2.2)
    piece.lathe("collar", [(0.0, 0.688), (0.078, 0.688), (0.082, 0.70), (0.05, 0.712), (0.0, 0.712)], mats.brass, segments=24)
    for index, angle in enumerate((0.0, math.pi / 2, math.pi, 3 * math.pi / 2)):
        path = []
        for point in ((0.04, 0.055), (0.12, 0.048), (0.24, 0.032), (0.34, 0.016), (0.38, 0.010)):
            path.append((math.cos(angle) * point[0], math.sin(angle) * point[0], point[1]))
        piece.tube(f"foot-{index}", path, 0.016, mats.walnut, segments=10)
        pad = path[-1]
        sphere(piece, f"pad-{index}", (pad[0], pad[1], 0.012), 0.028, mats.walnut, (1.15, 1.15, 0.45), 12)
    inlay = [
        (math.cos(math.tau * i / 48) * 0.30, math.sin(math.tau * i / 48) * 0.30, 0.756)
        for i in range(48)
    ]
    piece.tube("inlay", inlay, 0.0045, mats.brass, segments=8, closed=True)
    return piece


def build_large_table(mats: Materials) -> Piece:
    piece = Piece("large-table", "Large table")
    top_pts = rrect(1.98, 1.00, 0.07, 5)
    piece.slab("top", top_pts, 0.708, 0.756, mats.oak, bevel=0.006, uv=1.4)
    piece.slab("reveal", rrect(1.90, 0.92, 0.05, 4), 0.692, 0.710, mats.walnut, bevel=0.002, uv=1.4)
    inlay = [(x * 0.86, y * 0.78) for x, y in rrect(1.98, 1.00, 0.06, 4)]
    piece.tube("inlay", [(x, y, 0.757) for x, y in inlay], 0.0035, mats.walnut, segments=8, closed=True)

    def apron(bm, length, arch, x0, y0, along_x):
        n = 14
        hw = length * 0.5
        profile = []
        for i in range(n):
            t = -hw + length * i / (n - 1)
            profile.append((t, 0.09))
        for i in range(n - 2, 0, -1):
            t = -hw + length * i / (n - 1)
            sag = arch * (1 - (t / hw) ** 2)
            profile.append((t, sag))
        # Rebuild as a vertical plate in local XZ, then place.
        if along_x:
            front = [bm.verts.new((x0 + p[0], y0, 0.62 + p[1])) for p in profile]
            back = [bm.verts.new((x0 + p[0], y0 + 0.018, 0.62 + p[1])) for p in profile]
        else:
            front = [bm.verts.new((x0, y0 + p[0], 0.62 + p[1])) for p in profile]
            back = [bm.verts.new((x0 + 0.018, y0 + p[0], 0.62 + p[1])) for p in profile]
        bm.faces.new(front)
        bm.faces.new(list(reversed(back)))
        count = len(profile)
        for i in range(count):
            j = (i + 1) % count
            bm.faces.new((front[i], back[i], back[j], front[j]))

    piece.add("apron-front", lambda bm: apron(bm, 1.58, 0.04, 0.0, -0.42, True), mats.walnut, bevel=0.0015)
    piece.add("apron-back", lambda bm: apron(bm, 1.58, 0.04, 0.0, 0.40, True), mats.walnut, bevel=0.0015)
    piece.add("apron-left", lambda bm: apron(bm, 0.62, 0.018, -0.86, 0.0, False), mats.walnut, bevel=0.0015)
    piece.add("apron-right", lambda bm: apron(bm, 0.62, 0.018, 0.84, 0.0, False), mats.walnut, bevel=0.0015)
    corners = ((-0.84, -0.38), (0.84, -0.38), (-0.84, 0.38), (0.84, 0.38))
    for index, (x, y) in enumerate(corners):
        sx = 1 if x > 0 else -1
        sy = 1 if y > 0 else -1
        chamfer_leg(piece, f"leg-{index}", (x + sx * 0.035, y + sy * 0.03, 0.03), (x, y, 0.70), 0.038, 0.048, mats.walnut)
        sabot(piece, f"sabot-{index}", x + sx * 0.035, y + sy * 0.03, mats.brass)
    # Leg centers at stretcher height are x=±0.867, y=±0.403. The bars run past
    # those centers so each end sits inside a leg.
    for name, x in (("stretcher-l", -0.867), ("stretcher-r", 0.867)):
        piece.tube(name, [(x, -0.435, 0.18), (x, 0.435, 0.18)], 0.014, mats.walnut, segments=8)
    piece.tube("cross", [(-0.895, -0.403, 0.18), (0.895, -0.403, 0.18)], 0.013, mats.walnut, segments=8)
    piece.add("runner", runner_mesh, mats.sage, uv=5.0)
    return piece


def build_dining_chair(mats: Materials) -> Piece:
    piece = Piece("dining-chair", "Dining chair")
    def seat(bm):
        pts = rrect(0.46, 0.44, 0.045, 5)
        prism(bm, pts, 0.44, 0.482)
        for vert in bm.verts:
            if vert.co.z < 0.46:
                continue
            nx = vert.co.x / 0.23
            ny = vert.co.y / 0.22
            pocket = max(0.0, 1 - nx * nx * 0.55 - max(0.0, ny + 0.12) ** 2)
            vert.co.z -= 0.012 * pocket
            if ny < -0.7:
                vert.co.z += 0.007 * (1 - nx * nx)

    piece.add("seat", seat, mats.oak, bevel=0.004, uv=2.5, segments=3)
    for index, x in enumerate((-0.18, 0.18)):
        spindle(piece, f"front-leg-{index}", (x, -0.16, 0.0), (x, -0.16, 0.45), mats.walnut, 0.016, 10)
        path = [
            (x, 0.16, 0.0),
            (x, 0.16, 0.28),
            (x * 1.01, 0.185, 0.5),
            (x * 1.02, 0.21, 0.72),
            (x * 1.03, 0.23, 0.90),
        ]
        piece.tube(f"post-{index}", path, lambda t: 0.017 - 0.003 * t, mats.walnut, segments=10)
    spindle(piece, "front-rail", (-0.16, -0.16, 0.16), (0.16, -0.16, 0.16), mats.walnut, 0.009, 6)
    spindle(piece, "back-rail", (-0.16, 0.16, 0.16), (0.16, 0.16, 0.16), mats.walnut, 0.009, 6)
    for index, x in enumerate((-0.18, 0.18)):
        spindle(piece, f"side-rail-{index}", (x, -0.14, 0.16), (x, 0.14, 0.16), mats.walnut, 0.009, 6)
    crest = arc((-0.188, 0.23, 0.90), (0.188, 0.23, 0.90), 0.045, 0.018, 12)
    lower = arc((-0.184, 0.195, 0.56), (0.184, 0.195, 0.56), 0.012, 0.01, 10)
    piece.tube("crest", crest, 0.013, mats.oak, segments=10)
    piece.tube("lower-bow", lower, 0.01, mats.walnut, segments=8)
    for index in range(5):
        t = (index + 0.5) / 5
        top = crest[int(t * (len(crest) - 1))]
        bot = lower[int(t * (len(lower) - 1))]
        spindle(piece, f"spindle-{index}", (bot.x, bot.y, bot.z), (top.x, top.y, top.z), mats.walnut, 0.008, 8)
    return piece


def build_host_chair(mats: Materials) -> Piece:
    piece = Piece("host-chair", "Host chair")
    pillow(piece, "seat", (0.0, -0.02, 0.50), (0.50, 0.46, 0.08), mats.linen, mats.clay, 0.36)
    piece.slab("seat-frame", rrect(0.54, 0.50, 0.04, 4), 0.44, 0.48, mats.walnut, bevel=0.003)
    for index, x in enumerate((-0.22, 0.22)):
        spindle(piece, f"front-leg-{index}", (x, -0.18, 0.0), (x, -0.18, 0.46), mats.walnut, 0.018, 8)
        path = [(x, 0.18, 0.0), (x, 0.18, 0.36), (x * 1.01, 0.20, 0.62), (x * 1.015, 0.22, 0.96)]
        piece.tube(f"post-{index}", path, lambda t: 0.018 - 0.002 * t, mats.walnut, segments=10)
        arm = [(x * 1.01, 0.20, 0.68), (x * 1.02, 0.02, 0.66), (x, -0.12, 0.62), (x * 0.92, -0.2, 0.60)]
        piece.tube(f"arm-{index}", arm, 0.013, mats.walnut, segments=10)
        pad = [(px, py - 0.012, pz + 0.01) for px, py, pz in arm]
        piece.tube(f"arm-pad-{index}", pad, 0.016, mats.clay, segments=10)
    upholstered(piece, "back", (0.0, 0.20, 0.52), (0.40, 0.46), mats.linen, bow=0.045, thick=0.04, arch=0.0, round_top=0.58)
    crest = arc((-0.2, 0.2, 0.96), (0.2, 0.2, 0.96), 0.03, 0.02, 10)
    piece.tube("crest", crest, 0.014, mats.walnut, segments=10)
    spindle(piece, "front-rail", (-0.18, -0.18, 0.16), (0.18, -0.18, 0.16), mats.walnut, 0.01, 6)
    return piece


def build_bench(mats: Materials) -> Piece:
    piece = Piece("bench", "Bench")
    piece.slab("frame", rrect(1.40, 0.46, 0.04, 4), 0.42, 0.475, mats.oak, bevel=0.004, uv=1.8)
    pillow(piece, "cushion-l", (-0.34, -0.015, 0.50), (0.64, 0.38, 0.075), mats.linen, mats.sage)
    pillow(piece, "cushion-r", (0.34, -0.015, 0.50), (0.64, 0.38, 0.075), mats.linen, mats.sage)
    for index, (x, y) in enumerate(((-0.60, -0.16), (0.60, -0.16), (-0.60, 0.16), (0.60, 0.16))):
        sx = 0.02 if x > 0 else -0.02
        sy = 0.02 if y > 0 else -0.02
        chamfer_leg(piece, f"leg-{index}", (x + sx, y + sy, 0.0), (x, y, 0.45), 0.028, 0.034, mats.walnut)
    # Leg centers at this height are x=±0.613 on y=±0.173. Each bar runs into both legs on that side.
    piece.tube("stretcher-front", [(-0.635, -0.173, 0.16), (0.635, -0.173, 0.16)], 0.013, mats.walnut, segments=8)
    piece.tube("stretcher-back", [(-0.635, 0.173, 0.16), (0.635, 0.173, 0.16)], 0.013, mats.walnut, segments=8)
    upholstered(piece, "back", (0.0, 0.16, 0.56), (1.22, 0.28), mats.linen, bow=0.03, thick=0.035, arch=0.025, round_top=1.0)
    crest = arc((-0.62, 0.175, 0.84), (0.62, 0.175, 0.84), 0.035, 0.015, 14)
    piece.tube("crest", crest, 0.014, mats.oak, segments=10)
    for x in (-0.58, 0.58):
        piece.tube(f"back-post-{x}", [(x, 0.15, 0.46), (x, 0.17, 0.84)], 0.016, mats.walnut, segments=8)
    return piece


def build_sideboard(mats: Materials) -> Piece:
    piece = Piece("sideboard", "Sideboard")
    piece.slab("carcass", rrect(1.48, 0.40, 0.02, 3), 0.15, 0.78, mats.walnut, bevel=0.003, uv=1.5)
    piece.slab("top", rrect(1.58, 0.48, 0.02, 3), 0.78, 0.832, mats.oak, bevel=0.005, uv=1.4)
    for index, (x, y) in enumerate(((-0.66, -0.14), (0.66, -0.14), (-0.66, 0.14), (0.66, 0.14))):
        chamfer_leg(piece, f"leg-{index}", (x, y, 0.0), (x, y, 0.17), 0.032, 0.04, mats.walnut)
        sabot(piece, f"sabot-{index}", x, y, mats.brass)
    y_front = -0.232
    frame_front(piece, "door-l", -0.72, -0.26, 0.18, 0.75, y_front, mats.walnut, mats.oak, knob=mats.brass)
    frame_front(piece, "door-r", 0.26, 0.72, 0.18, 0.75, y_front, mats.walnut, mats.oak, knob=mats.brass)
    for index, (z0, z1) in enumerate(((0.18, 0.36), (0.375, 0.555), (0.57, 0.75))):
        frame_front(piece, f"drawer-{index}", -0.24, 0.24, z0, z1, y_front, mats.walnut, mats.oak, pull=mats.brass)
    end_panel(piece, "end-l", -0.74, -1, -0.16, 0.16, 0.18, 0.76, mats.walnut, mats.oak)
    end_panel(piece, "end-r", 0.74, 1, -0.16, 0.16, 0.18, 0.76, mats.walnut, mats.oak)
    rail = [(-0.70, 0.20, 0.855), (0.70, 0.20, 0.855), (0.74, 0.16, 0.855), (0.74, -0.02, 0.85)]
    # A gallery along the back, with a short return the camera can see.
    gallery = [(-0.76, 0.16, 0.86), (-0.76, 0.22, 0.86), (0.76, 0.22, 0.86), (0.76, 0.16, 0.86)]
    piece.tube("gallery", gallery, 0.01, mats.oak, segments=8)
    piece.tube("gallery-drop", [(0.76, 0.16, 0.84), (0.76, 0.16, 0.90)], 0.01, mats.oak, segments=8)
    del rail
    return piece


def build_hutch(mats: Materials) -> Piece:
    piece = Piece("hutch", "Hutch")
    piece.slab("base", rrect(1.16, 0.40, 0.015, 2), 0.10, 0.78, mats.walnut, bevel=0.0025, uv=1.6)
    piece.slab("counter", rrect(1.22, 0.46, 0.016, 2), 0.78, 0.825, mats.oak, bevel=0.004, uv=1.5)
    for index, (x, y) in enumerate(((-0.50, -0.15), (0.50, -0.15), (-0.50, 0.15), (0.50, 0.15))):
        chamfer_leg(piece, f"leg-{index}", (x, y, 0.0), (x, y, 0.12), 0.03, 0.036, mats.walnut)
    frame_front(piece, "base-door-l", -0.54, -0.04, 0.14, 0.60, -0.222, mats.walnut, mats.oak, knob=mats.brass)
    frame_front(piece, "base-door-r", 0.04, 0.54, 0.14, 0.60, -0.222, mats.walnut, mats.oak, knob=mats.brass)
    frame_front(piece, "base-drawer", -0.54, 0.54, 0.615, 0.76, -0.222, mats.walnut, mats.oak, pull=mats.brass)
    # Open dresser back and shelf. Upper case is shallower and back-aligned.
    piece.slab("open-back", rect(-0.52, 0.52, 0.16, 0.175), 0.825, 1.36, mats.interior, bevel=0.0, uv=1.2)
    piece.slab("open-shelf", rrect(1.02, 0.28, 0.01, 2), 1.04, 1.055, mats.oak, bevel=0.0015)
    for index, x in enumerate((-0.30, -0.14, 0.02, 0.18)):
        piece.lathe(
            f"plate-{index}",
            [(0.0, 0.0), (0.09, 0.004), (0.11, 0.012), (0.075, 0.006), (0.0, 0.004)],
            mats.ceramic,
            segments=20,
            spin=(math.radians(78), 0.0, 0.0),
            move=(x, 0.02, 1.12),
        )
    piece.lathe("bowl", [(0.0, 0.0), (0.07, 0.01), (0.09, 0.045), (0.07, 0.06), (0.0, 0.055)], mats.clay_glaze, segments=20, move=(0.36, -0.02, 1.06))
    # Upper cabinet is a shell so the glass doors show the painted inside.
    piece.slab("upper-side-l", rect(-0.52, -0.48, -0.05, 0.20), 1.30, 1.90, mats.walnut, bevel=0.0015, uv=1.4)
    piece.slab("upper-side-r", rect(0.48, 0.52, -0.05, 0.20), 1.30, 1.90, mats.walnut, bevel=0.0015, uv=1.4)
    piece.slab("upper-top", rect(-0.52, 0.52, -0.05, 0.20), 1.86, 1.92, mats.walnut, bevel=0.0015, uv=1.4)
    piece.slab("upper-bottom", rect(-0.52, 0.52, -0.05, 0.20), 1.30, 1.35, mats.walnut, bevel=0.0015, uv=1.4)
    piece.slab("upper-shelf", rect(-0.46, 0.46, 0.0, 0.16), 1.56, 1.58, mats.oak, bevel=0.001, uv=1.6)
    piece.slab("upper-back", rect(-0.48, 0.48, 0.175, 0.19), 1.35, 1.86, mats.plaster, bevel=0.0)
    piece.slab("crown", rrect(1.14, 0.36, 0.012, 2), 1.88, 1.96, mats.oak, bevel=0.003)
    piece.slab("crown-cap", rrect(1.20, 0.40, 0.014, 2), 1.95, 2.01, mats.oak, bevel=0.003)
    # Move the crown back so it sits on the shallower upper case. The slabs are centered,
    # so shift them by parenting location... they're already built at y center 0. The upper
    # case is y -0.02 to 0.20, center 0.09. Rebuild crown by moving the objects.
    for name in ("crown", "crown-cap"):
        piece.root  # keep lint quiet
    # Glass doors.
    for index, (x0, x1) in enumerate(((-0.48, -0.02), (0.02, 0.48))):
        frame_front(piece, f"glass-door-{index}", x0, x1, 1.36, 1.86, -0.055, mats.oak, mats.oak, knob=mats.brass, glazed=True)
        piece.slab(f"pane-{index}", rect(x0 + 0.05, x1 - 0.05, -0.062, -0.056), 1.42, 1.80, mats.glass, bevel=0.0)
        # muntin
        piece.slab(f"muntin-v-{index}", rect((x0 + x1) * 0.5 - 0.006, (x0 + x1) * 0.5 + 0.006, -0.064, -0.05), 1.42, 1.80, mats.oak, bevel=0.0008)
        piece.slab(f"muntin-h-{index}", rect(x0 + 0.05, x1 - 0.05, -0.064, -0.05), 1.60, 1.612, mats.oak, bevel=0.0008)
    sphere(piece, "glass-a", (-0.22, 0.08, 1.50), 0.045, mats.glass, (1, 1, 1.3), 14)
    sphere(piece, "glass-b", (0.18, 0.09, 1.48), 0.04, mats.amber, (1, 1, 1.25), 14)
    # Shift crown objects forward/back by editing location. They were centered at 0.
    for obj in piece.parts:
        if obj.name.endswith("crown") or obj.name.endswith("crown-cap"):
            obj.location.y = 0.09
    return piece


def build_bar_cart(mats: Materials) -> Piece:
    piece = Piece("bar-cart", "Bar cart")
    posts = ((-0.32, -0.16), (0.32, -0.16), (-0.32, 0.16), (0.32, 0.16))
    for index, (x, y) in enumerate(posts):
        piece.tube(f"post-{index}", [(x, y, 0.07), (x, y, 0.74)], 0.009, mats.brass, segments=10)
        # caster wheel
        def wheel(bm, x=x, y=y):
            lathe(bm, [(0.0, -0.01), (0.026, -0.01), (0.028, 0.0), (0.026, 0.01), (0.0, 0.01)], 16)
            from kit import rotate_coords
            rotate_coords(bm, (0.0, math.radians(90), 0.0))
            move_coords(bm, Vector((x, y, 0.03)))

        piece.add(f"wheel-{index}", wheel, mats.tire, uv=2.0)
        sphere(piece, f"hub-{index}", (x, y, 0.03), 0.01, mats.brass, segments=10)
    piece.slab("top-shelf", rrect(0.70, 0.38, 0.03, 4), 0.70, 0.724, mats.oak, bevel=0.0025, uv=2.0)
    piece.slab("low-shelf", rrect(0.70, 0.38, 0.03, 4), 0.20, 0.224, mats.oak, bevel=0.002, uv=2.0)
    for z, name in ((0.70, "lip-top"), (0.22, "lip-low")):
        lip = [(x, y, z + 0.012) for x, y in rrect(0.70, 0.38, 0.03, 3)]
        piece.tube(name, lip, 0.006, mats.brass, segments=7, closed=True)
    handle = [(0.32, -0.16, 0.62), (0.40, -0.16, 0.62), (0.40, -0.16, 0.78), (0.40, 0.16, 0.78), (0.40, 0.16, 0.62), (0.32, 0.16, 0.62)]
    piece.tube("handle", handle, 0.008, mats.brass, segments=8)
    piece.lathe(
        "amber-bottle",
        [(0.0, 0.0), (0.034, 0.0), (0.038, 0.02), (0.04, 0.12), (0.028, 0.16), (0.014, 0.19), (0.016, 0.23), (0.0, 0.232)],
        mats.amber,
        segments=20,
        move=(-0.16, -0.02, 0.73),
    )
    piece.lathe("cork", [(0.0, 0.0), (0.01, 0.0), (0.01, 0.02), (0.0, 0.02)], mats.cork, segments=12, move=(-0.16, -0.02, 0.96))
    piece.lathe(
        "green-bottle",
        [(0.0, 0.0), (0.04, 0.008), (0.046, 0.05), (0.042, 0.14), (0.02, 0.18), (0.016, 0.24), (0.0, 0.245)],
        mats.bottle,
        segments=20,
        move=(-0.02, 0.04, 0.73),
    )
    for index, x in enumerate((0.12, 0.20)):
        piece.lathe(
            f"tumbler-{index}",
            [(0.0, 0.004), (0.026, 0.004), (0.03, 0.012), (0.031, 0.07), (0.028, 0.078), (0.024, 0.07), (0.02, 0.014), (0.0, 0.012)],
            mats.glass,
            segments=18,
            move=(x, -0.04, 0.73),
        )
    piece.lathe("citrus-bowl", [(0.0, 0.0), (0.05, 0.008), (0.07, 0.03), (0.055, 0.04), (0.0, 0.036)], mats.ceramic, segments=18, move=(0.16, 0.08, 0.73))
    sphere(piece, "orange", (0.15, 0.07, 0.80), 0.028, mats.citrus, segments=12)
    sphere(piece, "lemon", (0.185, 0.09, 0.785), 0.024, mats.lemon, (1.05, 1.0, 0.9), 12)
    piece.lathe(
        "decanter",
        [(0.0, 0.0), (0.05, 0.01), (0.07, 0.06), (0.045, 0.12), (0.02, 0.16), (0.024, 0.19), (0.0, 0.195)],
        mats.glass,
        segments=20,
        move=(0.0, 0.0, 0.23),
    )
    return piece


def build_place_setting(mats: Materials) -> Piece:
    piece = Piece("place-setting", "Place setting")
    plate = [
        (0.0, 0.004),
        (0.07, 0.0035),
        (0.09, 0.008),
        (0.105, 0.014),
        (0.122, 0.012),
        (0.130, 0.007),
        (0.126, 0.004),
        (0.09, 0.002),
        (0.0, 0.0025),
    ]
    piece.lathe("plate", plate, mats.ceramic, segments=36, uv=1.5)
    bowl = [
        (0.0, 0.012),
        (0.045, 0.014),
        (0.062, 0.028),
        (0.07, 0.04),
        (0.06, 0.046),
        (0.03, 0.03),
        (0.0, 0.026),
    ]
    piece.lathe("bowl", bowl, mats.clay_glaze, segments=28, move=(0.0, 0.01, 0.0))
    def napkin(bm):
        """A cloth folded once, lying in the plate."""
        ox, oy = 0.0, -0.072
        half_w = 0.028
        spine = []
        for i in range(8):
            t = i / 7
            spine.append((oy - 0.026 + t * 0.058, 0.017 + 0.0015 * math.sin(t * math.pi)))
        for i in range(1, 7):
            t = i / 6
            spine.append((oy + 0.032 - t * 0.042, 0.022 + 0.014 * math.sin(t * math.pi)))
        rows = []
        for y, z in spine:
            row = []
            for j in range(6):
                s = j / 5 - 0.5
                row.append(bm.verts.new((ox + s * 2 * half_w, y, z + abs(s) * 0.003)))
            rows.append(row)
        under = []
        for row in rows:
            under.append([bm.verts.new((vert.co.x, vert.co.y, vert.co.z - 0.0035)) for vert in row])
        for i in range(len(rows) - 1):
            for j in range(5):
                bm.faces.new((rows[i][j], rows[i][j + 1], rows[i + 1][j + 1], rows[i + 1][j]))
                bm.faces.new((under[i][j + 1], under[i][j], under[i + 1][j], under[i + 1][j + 1]))
        for i in range(len(rows) - 1):
            bm.faces.new((rows[i][0], under[i][0], under[i + 1][0], rows[i + 1][0]))
            bm.faces.new((under[i][-1], rows[i][-1], rows[i + 1][-1], under[i + 1][-1]))
        bm.faces.new(list(reversed(rows[0])) + under[0])
        bm.faces.new(rows[-1] + list(reversed(under[-1])))

    piece.add("napkin", napkin, mats.sage, uv=8.0)
    # Fork
    def fork(bm):
        handle = [Vector((-0.20, -0.09 + i * 0.012, 0.008)) for i in range(8)]
        tube(bm, handle, lambda t: 0.006 + 0.0015 * math.sin(t * math.pi), 8)
        for x in (-0.009, -0.003, 0.003, 0.009):
            tube(bm, [Vector((-0.20 + x, 0.0, 0.008)), Vector((-0.20 + x, 0.048, 0.009))], 0.0026, 6)

    piece.add("fork", fork, mats.steel, uv=2.0)
    def knife(bm):
        tube(bm, [Vector((0.20, -0.09, 0.008)), Vector((0.20, -0.005, 0.008))], lambda t: 0.006, 8)
        prism(
            bm,
            [(0.194, 0.0), (0.214, 0.012), (0.206, 0.095), (0.198, 0.09)],
            0.005,
            0.011,
        )

    piece.add("knife", knife, mats.steel, bevel=0.0008, uv=2.0)
    piece.lathe(
        "glass",
        [
            (0.0, 0.001),
            (0.026, 0.001),
            (0.030, 0.005),
            (0.022, 0.009),
            (0.007, 0.013),
            (0.006, 0.046),
            (0.012, 0.054),
            (0.024, 0.074),
            (0.032, 0.100),
            (0.034, 0.112),
            (0.030, 0.116),
            (0.026, 0.110),
            (0.018, 0.084),
            (0.012, 0.064),
            (0.0, 0.058),
        ],
        mats.glass,
        segments=28,
        move=(0.10, 0.08, 0.0),
    )
    return piece


def build_centerpiece(mats: Materials) -> Piece:
    piece = Piece("centerpiece", "Centerpiece")
    compote = [
        (0.0, 0.006),
        (0.055, 0.004),
        (0.064, 0.016),
        (0.028, 0.05),
        (0.022, 0.08),
        (0.05, 0.10),
        (0.095, 0.135),
        (0.105, 0.155),
        (0.09, 0.160),
        (0.045, 0.125),
        (0.03, 0.105),
        (0.0, 0.10),
    ]
    piece.lathe("compote", compote, mats.ceramic, segments=32)
    piece.lathe("foot-band", [(0.0, 0.012), (0.05, 0.012), (0.052, 0.02), (0.0, 0.02)], mats.clay_glaze, segments=24)
    stems = [
        ((0.0, 0.0, 0.16), (0.0, -0.02, 0.34), mats.petal, 0.2),
        ((0.02, 0.01, 0.16), (0.08, 0.04, 0.30), mats.blush, 1.1),
        ((-0.01, 0.02, 0.16), (-0.09, 0.02, 0.32), mats.rose, 2.2),
        ((0.0, -0.01, 0.16), (0.05, -0.08, 0.28), mats.bloom, 0.6),
        ((0.01, 0.0, 0.16), (-0.04, -0.07, 0.30), mats.petal, 3.4),
        ((-0.02, 0.0, 0.16), (-0.07, 0.08, 0.27), mats.blush, 4.2),
        ((0.0, 0.02, 0.16), (0.02, 0.09, 0.29), mats.rose, 5.0),
    ]
    for index, (a, b, mat, yaw) in enumerate(stems):
        mid = ((a[0] + b[0]) * 0.5 + 0.01, (a[1] + b[1]) * 0.5, (a[2] + b[2]) * 0.45)
        piece.tube(f"stem-{index}", [a, mid, b], 0.0035, mats.leaf_dark, segments=6)
        blossom(piece, f"bloom-{index}", b, yaw, mat, 0.048 if index % 2 == 0 else 0.04)
    leaves = [
        ((0.03, 0.02, 0.18), (0.12, 0.08, 0.12), mats.leaf),
        ((-0.02, 0.01, 0.18), (-0.12, 0.05, 0.13), mats.leaf_dark),
        ((0.0, -0.02, 0.17), (0.06, -0.12, 0.12), mats.leaf),
        ((0.01, 0.0, 0.18), (-0.05, 0.12, 0.14), mats.leaf_dark),
    ]
    for index, (a, b, mat) in enumerate(leaves):
        leaf(piece, f"leaf-{index}", a, Vector(b) - Vector(a), 0.09, mat)
    return piece


def bell_profile(z0: float, scale: float = 1.0):
    return [
        (0.0, z0 + 0.23 * scale),
        (0.045 * scale, z0 + 0.24 * scale),
        (0.07 * scale, z0 + 0.21 * scale),
        (0.12 * scale, z0 + 0.10 * scale),
        (0.17 * scale, z0 + 0.02 * scale),
        (0.182 * scale, z0),
        (0.165 * scale, z0 + 0.012 * scale),
        (0.11 * scale, z0 + 0.10 * scale),
        (0.055 * scale, z0 + 0.205 * scale),
        (0.0, z0 + 0.222 * scale),
    ]


def build_pendant(mats: Materials) -> Piece:
    piece = Piece("pendant", "Pendant")
    piece.lathe("shade", bell_profile(0.0), mats.shade_cloth, segments=40, uv=2.0)
    lip = [(math.cos(math.tau * i / 40) * 0.178, math.sin(math.tau * i / 40) * 0.178, 0.012) for i in range(40)]
    piece.tube("lip", lip, 0.006, mats.brass, segments=8, closed=True)
    piece.lathe("canopy", [(0.0, 0.0), (0.07, 0.0), (0.078, 0.014), (0.04, 0.03), (0.018, 0.042), (0.0, 0.046)], mats.brass, segments=24, move=(0.0, 0.0, 0.70))
    piece.tube("cord", [(0.0, 0.0, 0.70), (0.0, 0.0, 0.22)], 0.004, mats.walnut, segments=8)
    piece.lathe("fitter", [(0.0, 0.26), (0.02, 0.26), (0.024, 0.275), (0.0, 0.28)], mats.brass, segments=16)
    sphere(piece, "bulb", (0.0, 0.0, 0.16), 0.028, mats.bulb, segments=14)
    return piece


def build_chandelier(mats: Materials) -> Piece:
    piece = Piece("chandelier", "Chandelier")
    piece.lathe("canopy", [(0.0, 0.0), (0.06, 0.0), (0.066, 0.012), (0.03, 0.026), (0.0, 0.03)], mats.brass, segments=20, move=(0.0, 0.0, 0.74))
    piece.tube("drop", [(0.0, 0.0, 0.74), (0.0, 0.0, 0.44)], 0.006, mats.brass, segments=8)
    piece.tube("bar", [(-0.40, 0.0, 0.48), (0.40, 0.0, 0.48)], lambda t: 0.01 + 0.004 * math.sin(t * math.pi), mats.brass, segments=10)
    for index, x in enumerate((-0.26, 0.0, 0.26)):
        piece.tube(f"stem-{index}", [(x, 0.0, 0.48), (x, 0.0, 0.15)], 0.0045, mats.brass, segments=6)
        sphere(piece, f"cup-{index}", (x, 0.0, 0.175), 0.011, mats.brass, segments=10)
        piece.lathe(f"shade-{index}", bell_profile(0.0, 0.72), mats.shade_cloth, segments=32, move=(x, 0.0, 0.0), uv=2.0)
        sphere(piece, f"bulb-{index}", (x, 0.0, 0.12), 0.02, mats.bulb, segments=12)
    return piece


def build_high_chair(mats: Materials) -> Piece:
    piece = Piece("high-chair", "High chair")
    pillow(piece, "seat", (0.0, 0.0, 0.56), (0.32, 0.30, 0.06), mats.linen, mats.clay, 0.3)
    # Front legs splay toward the diner. Back posts rise to the crest.
    for index, sign in enumerate((-1, 1)):
        piece.tube(
            f"front-{index}",
            [(sign * 0.12, -0.10, 0.54), (sign * 0.16, -0.16, 0.28), (sign * 0.20, -0.24, 0.0)],
            lambda t: 0.016 - 0.002 * t,
            mats.oak,
            segments=8,
        )
        piece.tube(
            f"back-{index}",
            [(sign * 0.12, 0.12, 0.54), (sign * 0.15, 0.16, 0.28), (sign * 0.18, 0.20, 0.0)],
            0.016,
            mats.oak,
            segments=8,
        )
        piece.tube(
            f"post-{index}",
            [(sign * 0.12, 0.12, 0.54), (sign * 0.125, 0.145, 0.78), (sign * 0.13, 0.16, 0.98)],
            lambda t: 0.015,
            mats.oak,
            segments=8,
        )
        piece.tube(
            f"arm-{index}",
            [(sign * 0.125, 0.14, 0.74), (sign * 0.14, 0.0, 0.72), (sign * 0.15, -0.16, 0.70)],
            0.012,
            mats.oak,
            segments=8,
        )
    piece.tube("footrest", [(-0.17, -0.18, 0.22), (0.17, -0.18, 0.22)], 0.012, mats.oak, segments=8)
    crest = arc((-0.13, 0.16, 0.98), (0.13, 0.16, 0.98), 0.035, 0.012, 8)
    piece.tube("crest", crest, 0.012, mats.oak, segments=8)
    for index, x in enumerate((-0.06, 0.0, 0.06)):
        piece.tube(f"slat-{index}", [(x, 0.135, 0.62), (x, 0.15, 0.94)], 0.008, mats.walnut, segments=6)
    tray_pts = [(x, y - 0.28) for x, y in rrect(0.36, 0.24, 0.04, 4)]
    piece.slab("tray", tray_pts, 0.70, 0.716, mats.oak, bevel=0.0025, uv=2.2)
    piece.tube("tray-rim", [(x, y, 0.726) for x, y in tray_pts], 0.007, mats.oak, segments=7, closed=True)
    return piece


def build_counter_stool(mats: Materials) -> Piece:
    piece = Piece("counter-stool", "Counter stool")
    pillow(piece, "seat", (0.0, 0.0, 0.68), (0.36, 0.36, 0.07), mats.sage, mats.linen, 0.34)
    column = [
        (0.0, 0.08),
        (0.07, 0.08),
        (0.055, 0.14),
        (0.04, 0.28),
        (0.055, 0.36),
        (0.038, 0.5),
        (0.045, 0.6),
        (0.06, 0.66),
        (0.0, 0.67),
    ]
    piece.lathe("column", column, mats.walnut, segments=24)
    for index, angle in enumerate((0.4, 2.0, 3.6, 5.2)):
        path = []
        for radius, z in ((0.03, 0.07), (0.12, 0.05), (0.20, 0.028), (0.24, 0.012)):
            path.append((math.cos(angle) * radius, math.sin(angle) * radius, z))
        piece.tube(f"foot-{index}", path, 0.012, mats.walnut, segments=8)
    ring = [(math.cos(math.tau * i / 40) * 0.16, math.sin(math.tau * i / 40) * 0.16, 0.24) for i in range(40)]
    piece.tube("foot-ring", ring, 0.008, mats.brass, segments=8, closed=True)
    for index, angle in enumerate((0.4, 0.4 + math.tau / 3, 0.4 + 2 * math.tau / 3)):
        piece.tube(
            f"spoke-{index}",
            [
                (math.cos(angle) * 0.012, math.sin(angle) * 0.012, 0.24),
                (math.cos(angle) * 0.166, math.sin(angle) * 0.166, 0.24),
            ],
            0.005,
            mats.brass,
            segments=6,
        )
    crescent = arc((-0.15, 0.08, 0.74), (0.15, 0.08, 0.74), 0.16, 0.05, 12)
    piece.tube("back", crescent, 0.011, mats.walnut, segments=8)
    pad = [(point.x, point.y - 0.014, point.z) for point in crescent]
    piece.tube("back-pad", pad, 0.016, mats.sage, segments=8)
    return piece


def build_pitcher_set(mats: Materials) -> Piece:
    piece = Piece("pitcher-set", "Pitcher set")
    tray = oval(0.18, 0.12, 32)
    piece.slab("tray", tray, 0.0, 0.016, mats.oak, bevel=0.002, uv=2.0)
    piece.tube("rim", [(x, y, 0.022) for x, y in tray], 0.005, mats.oak, segments=6, closed=True)
    piece.lathe(
        "pitcher",
        [
            (0.0, 0.0),
            (0.045, 0.0),
            (0.055, 0.02),
            (0.05, 0.09),
            (0.032, 0.13),
            (0.028, 0.15),
            (0.038, 0.162),
            (0.02, 0.15),
            (0.0, 0.145),
        ],
        mats.ceramic,
        segments=24,
        move=(-0.02, 0.01, 0.016),
    )
    piece.lathe("band", [(0.051, 0.07), (0.051, 0.09)], mats.clay_glaze, segments=20, move=(-0.02, 0.01, 0.016))
    handle = [(-0.02 + 0.04, 0.01, 0.05), (-0.02 + 0.07, 0.01, 0.08), (-0.02 + 0.065, 0.01, 0.12), (-0.02 + 0.035, 0.01, 0.145)]
    piece.tube("handle", handle, 0.006, mats.ceramic, segments=8)
    piece.tube("spout", [(-0.02, -0.03, 0.15), (-0.02, -0.055, 0.145), (-0.02, -0.07, 0.135)], 0.01, mats.ceramic, segments=8)
    for index, (x, y) in enumerate(((0.07, -0.03), (0.09, 0.04))):
        piece.lathe(
            f"tumbler-{index}",
            [(0.0, 0.0), (0.024, 0.004), (0.028, 0.05), (0.026, 0.058), (0.02, 0.05), (0.0, 0.046)],
            mats.glass,
            segments=16,
            move=(x, y, 0.016),
        )
    piece.tube("napkin", [( -0.09, 0.04, 0.03), (-0.09, 0.05, 0.055), (-0.085, 0.045, 0.08)], 0.012, mats.sage, segments=7)
    return piece


def build_tureen(mats: Materials) -> Piece:
    piece = Piece("tureen", "Tureen")
    body = [
        (0.0, 0.012),
        (0.055, 0.008),
        (0.09, 0.03),
        (0.105, 0.07),
        (0.09, 0.105),
        (0.06, 0.12),
        (0.0, 0.115),
    ]
    piece.lathe("body", body, mats.ceramic, segments=32, scale=(1.28, 1.0, 1.0))
    piece.lathe("band", [(0.095, 0.055), (0.108, 0.07), (0.095, 0.085)], mats.clay_glaze, segments=28, scale=(1.22, 1.0, 1.0))
    lid = [(0.0, 0.093), (0.07, 0.088), (0.09, 0.103), (0.04, 0.128), (0.0, 0.138)]
    piece.lathe("lid", lid, mats.ceramic, segments=28, scale=(1.2, 1.0, 1.0))
    piece.lathe("knob", [(0.0, 0.133), (0.012, 0.136), (0.016, 0.148), (0.0, 0.156)], mats.clay_glaze, segments=14)
    for index, sign in enumerate((-1, 1)):
        path = [(sign * 0.10, 0.0, 0.06), (sign * 0.125, 0.0, 0.08), (sign * 0.10, 0.0, 0.10)]
        piece.tube(f"handle-{index}", path, 0.007, mats.ceramic, segments=8)
    # The spoon sits beside the bowl. Its handle leans on the outside of the rim.
    piece.tube(
        "ladle-handle",
        [(0.205, -0.02, 0.02), (0.175, -0.01, 0.06), (0.128, 0.0, 0.108)],
        0.004,
        mats.steel,
        segments=6,
    )
    sphere(piece, "ladle-bowl", (0.21, -0.024, 0.02), 0.02, mats.steel, (1.15, 1.0, 0.5), 12)
    return piece


def build_tapers(mats: Materials) -> Piece:
    piece = Piece("tapers", "Tapers")
    piece.slab("plinth", oval(0.09, 0.045, 24), 0.0, 0.012, mats.walnut, bevel=0.0015, uv=2.0)
    for index, (x, height) in enumerate(((-0.035, 0.11), (0.04, 0.15))):
        profile = [
            (0.0, 0.012),
            (0.028, 0.012),
            (0.03, 0.02),
            (0.012, 0.03),
            (0.008, height * 0.45),
            (0.016, height * 0.6),
            (0.008, height * 0.78),
            (0.016, height),
            (0.018, height + 0.012),
            (0.0, height + 0.014),
        ]
        piece.lathe(f"stick-{index}", profile, mats.brass, segments=16)
        # shift
        for obj in piece.parts:
            if obj.name.endswith(f"stick-{index}"):
                obj.location.x = x
        piece.lathe(
            f"candle-{index}",
            [(0.0, 0.0), (0.012, 0.0), (0.011, 0.07), (0.0, 0.075)],
            mats.candle,
            segments=12,
            move=(x, 0.0, height + 0.01),
        )
        piece.lathe(
            f"flame-{index}",
            [(0.0, 0.0), (0.006, 0.004), (0.004, 0.016), (0.0, 0.026)],
            mats.flame,
            segments=10,
            move=(x, 0.0, height + 0.082),
        )
    return piece


def build_bread_board(mats: Materials) -> Piece:
    piece = Piece("bread-board", "Bread board")
    board = oval(0.16, 0.10, 28)
    piece.slab("board", board, 0.0, 0.012, mats.oak, bevel=0.0016, uv=2.2)
    piece.slab("handle", rect(0.14, 0.24, -0.018, 0.018), 0.002, 0.012, mats.oak, bevel=0.0015)
    def hole(bm):
        lathe(bm, [(0.0, 0.0), (0.01, 0.0), (0.01, 0.014), (0.0, 0.014)], 12)
        move_coords(bm, Vector((0.21, 0.0, 0.0)))

    piece.add("hole", hole, mats.shadow, uv=1.0)
    def loaf(bm):
        bmesh.ops.create_uvsphere(bm, u_segments=24, v_segments=16, radius=1.0)
        for vert in bm.verts:
            vert.co.x *= 0.09
            vert.co.y *= 0.05
            vert.co.z *= 0.045
            if vert.co.z < 0:
                vert.co.z *= 0.25
            slash = math.sin(vert.co.x * 55.0)
            if abs(vert.co.y) < 0.012 and vert.co.z > 0.02 and slash > 0.65:
                vert.co.z -= 0.008
        move_coords(bm, Vector((-0.02, 0.0, 0.04)))

    piece.add("loaf", loaf, mats.bread, uv=3.0)
    piece.slab("butter-dish", rrect(0.08, 0.05, 0.008, 3), 0.012, 0.028, mats.ceramic, bevel=0.001)
    # move the dish to the side by location after the fact
    for obj in piece.parts:
        if obj.name.endswith("butter-dish"):
            obj.location = (0.08, 0.045, 0.0)
    piece.lathe("butter-lid", [(0.0, 0.0), (0.032, 0.0), (0.036, 0.008), (0.02, 0.018), (0.0, 0.02)], mats.ceramic, segments=16, move=(0.08, 0.045, 0.028))
    piece.tube("knife", [(0.05, -0.06, 0.016), (0.12, -0.07, 0.018)], 0.0035, mats.steel, segments=6)
    return piece


BUILDERS = [
    build_large_table,
    build_small_table,
    build_dining_chair,
    build_host_chair,
    build_bench,
    build_high_chair,
    build_sideboard,
    build_hutch,
    build_bar_cart,
    build_counter_stool,
    build_pendant,
    build_chandelier,
    build_place_setting,
    build_centerpiece,
    build_pitcher_set,
    build_tureen,
    build_tapers,
    build_bread_board,
]


def selected(name: str) -> bool:
    only = os.environ.get("HEARTH_DINING_ONLY", "").strip()
    if not only:
        return True
    return name in {item.strip() for item in only.split(",")}


def add_ground(mats: Materials):
    def build(bm):
        prism(bm, [(-8, -8), (8, -8), (8, 8), (-8, 8)], -0.02, 0.0)

    return new_object("studio-ground", build, mats.shadow, bevel=0.0, uv=0.2)


def add_camera():
    data = bpy.data.cameras.new("Catalog")
    data.lens = 50
    data.sensor_fit = "HORIZONTAL"
    obj = bpy.data.objects.new("CatalogCamera", data)
    bpy.context.scene.collection.objects.link(obj)
    bpy.context.scene.camera = obj
    return obj


def add_sun(name, color, energy):
    light = bpy.data.lights.new(name, "SUN")
    light.energy = energy
    light.color = color
    light.angle = 0.55
    obj = bpy.data.objects.new(name, light)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def look_at(obj, target: Vector) -> None:
    obj.rotation_euler = (target - obj.location).to_track_quat("-Z", "Y").to_euler()


def render_cells(pieces: list[Piece], ground, samples: int, size: int) -> list[dict]:
    os.makedirs(CELL_DIR, exist_ok=True)
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = samples
    scene.cycles.use_denoising = True
    try:
        scene.cycles.denoiser = "OPENIMAGEDENOISE"
    except TypeError:
        pass
    scene.cycles.max_bounces = 5
    scene.cycles.transmission_bounces = 6
    scene.cycles.caustics_reflective = False
    scene.cycles.caustics_refractive = False
    scene.cycles.use_adaptive_sampling = True
    scene.cycles.adaptive_threshold = 0.04
    scene.render.resolution_x = size
    scene.render.resolution_y = size
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = True
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    ground.is_shadow_catcher = True
    world = scene.world
    world.use_nodes = True
    background = world.node_tree.nodes["Background"]
    background.inputs["Color"].default_value = srgb("#f3ecdf")
    background.inputs["Strength"].default_value = 0.45

    cam = add_camera()
    key = add_sun("Key", (1.0, 0.9, 0.78), 3.6)
    fill = add_sun("Fill", (1.0, 0.95, 0.88), 1.7)
    rim = add_sun("Rim", (1.0, 0.96, 0.9), 2.6)
    fov = 2 * math.atan(cam.data.sensor_width * 0.5 / cam.data.lens)
    cells = []
    for piece in pieces:
        for obj in bpy.data.objects:
            if obj.type == "MESH":
                obj.hide_render = True
        ground.hide_render = False
        for obj in piece.parts:
            obj.hide_render = False
        bpy.context.view_layer.update()
        low, high = piece.bounds()
        center = (low + high) * 0.5
        radius = max((high - low).length * 0.5, 0.08)
        dist = radius / math.sin(fov * 0.5) * 1.22
        direction = Vector((0.86, -1.18, 0.8)).normalized()
        cam.location = center + direction * dist
        look_at(cam, center)
        view = (cam.location - center).normalized()
        up = Vector((0.0, 0.0, 1.0))
        right = view.cross(up).normalized()
        key.rotation_euler = (-(view * 0.35 - right * 0.85 + up * 0.7).normalized()).to_track_quat("-Z", "Y").to_euler()
        fill.rotation_euler = (-(view * 0.55 + right * 0.7 + up * 0.25).normalized()).to_track_quat("-Z", "Y").to_euler()
        rim.rotation_euler = (-(-view * 0.4 + up * 0.85 - right * 0.2).normalized()).to_track_quat("-Z", "Y").to_euler()
        path = os.path.join(CELL_DIR, f"{piece.ident}.png")
        scene.render.filepath = path
        bpy.ops.render.render(write_still=True)
        cells.append({"file": path, "label": piece.label, "id": piece.ident})
        print(f"rendered {piece.ident}")
    return cells


def main() -> None:
    fresh()
    mats = Materials()
    pieces = []
    for builder in BUILDERS:
        probe = builder.__name__.replace("build_", "").replace("_", "-")
        # builder names don't all match ids; build and filter by the piece ident
        piece = builder(mats)
        if not selected(piece.ident):
            for obj in piece.parts:
                bpy.data.objects.remove(obj, do_unlink=True)
            bpy.data.objects.remove(piece.root, do_unlink=True)
            continue
        piece.tag_size()
        low, high = piece.bounds()
        print(
            f"built {piece.ident} {piece.root['hearth_width']} x {piece.root['hearth_depth']} x {piece.root['hearth_height']} "
            f"z {low.z:.3f}..{high.z:.3f} parts {len(piece.parts)}"
        )
        export_glb(piece, os.path.join(MODEL_DIR, f"{piece.ident}.glb"))
        pieces.append(piece)
        del probe

    ground = add_ground(mats)
    do_render = os.environ.get("HEARTH_DINING_RENDER", "1") != "0"
    if do_render and pieces:
        samples = int(os.environ.get("HEARTH_DINING_SAMPLES", "32"))
        size = int(os.environ.get("HEARTH_DINING_SIZE", "600"))
        cells = render_cells(pieces, ground, samples, size)
        manifest = os.path.join(CELL_DIR, "manifest.json")
        with open(manifest, "w", encoding="utf-8") as handle:
            json.dump({"title": "Marlow dining", "cells": cells}, handle)
        os.makedirs(os.path.dirname(SHEET_PATH), exist_ok=True)
        subprocess.check_call(["python3", os.path.join(HERE, "contact_sheet.py"), manifest, SHEET_PATH])

    cursor = 0.0
    for piece in pieces:
        bpy.context.view_layer.update()
        low, high = piece.bounds()
        piece.root.location.x = cursor - low.x
        cursor += (high.x - low.x) + 0.45
    if ground is not None:
        ground.hide_set(True)
    os.makedirs(HERE, exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_PATH)
    print("HEARTH_DINING_OK")


if __name__ == "__main__":
    main()
