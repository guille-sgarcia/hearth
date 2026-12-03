"""Original bedroom pieces. Each builder fills one Kit.

Front is -Y. Floor is z=0 before Kit.to_object grounds the mesh.
Sizes are in meters, slightly chunky so the form reads at catalog distance.
"""

from __future__ import annotations

import math

from mathutils import Vector

from kit import (
    Kit,
    assign_planar_uv,
    box,
    cloth_slab,
    cylinder,
    lathe,
    pillow,
    place,
    sphere,
    sweep,
    torus,
    wrinkled,
)


def _leg(height: float, foot: float = 0.034, ankle: float = 0.016, top: float = 0.022) -> list[tuple[float, float]]:
    return [
        (0.0, foot * 0.7),
        (0.012, foot),
        (0.028, ankle),
        (height - 0.03, ankle * 0.9),
        (height - 0.012, top),
        (height, top * 0.85),
    ]


def _finial() -> list[tuple[float, float]]:
    return [
        (0.0, 0.02),
        (0.02, 0.038),
        (0.055, 0.026),
        (0.09, 0.044),
        (0.125, 0.016),
        (0.155, 0.0),
    ]


def add_leg(kit: Kit, x: float, y: float, height: float, material: str = "oak_deep") -> None:
    kit.add(place(lathe(_leg(height), 16), x, y, 0), material)


def add_post(kit: Kit, x: float, y: float, height: float, radius: float = 0.038) -> None:
    kit.add(place(cylinder(radius, height, 14), x, y, height * 0.5), "oak_deep")
    kit.add(place(lathe(_finial(), 14), x, y, height), "oak_deep")


def add_knob(kit: Kit, x: float, y: float, z: float) -> None:
    kit.add(place(cylinder(0.008, 0.012, 10), x, y, z), "brass")
    kit.add(place(sphere(0.016, 14, 10), x, y - 0.016, z), "brass")


def add_pull(kit: Kit, x: float, y: float, z: float, width: float = 0.07) -> None:
    path = []
    for step in range(12):
        angle = math.pi * step / 11
        path.append(Vector((x + math.cos(angle) * width * 0.5, y - math.sin(angle) * 0.02, z)))
    kit.add(sweep(path, 0.005, 8), "brass")


def add_raised_panel(
    kit: Kit,
    x: float,
    y: float,
    z: float,
    w: float,
    h: float,
    thick: float,
    material: str,
    frame: float | None = None,
    arch: float = 0.0,
    rz: float = 0.0,
) -> None:
    """A framed panel whose front, before rotation, faces -Y.

    Sub-parts are laid out around the origin and then rotated together, so a
    side panel or a bow-front drawer turns as one piece.
    """
    from mathutils import Euler, Matrix

    frame = frame if frame is not None else min(0.045, w * 0.14, h * 0.14)
    parts: list[tuple] = []
    parts.append((box(w, thick * 0.48, h, bevel=0.003, segments=1), (0.0, thick * 0.12, 0.0)))
    front_y = -thick * 0.22
    face_t = thick * 0.5
    parts.append((box(frame, face_t, h, bevel=0.002, segments=1), (-(w - frame) / 2, front_y, 0.0)))
    parts.append((box(frame, face_t, h, bevel=0.002, segments=1), ((w - frame) / 2, front_y, 0.0)))
    rail_w = max(0.02, w - frame * 2)
    parts.append((box(rail_w, face_t, frame, bevel=0.002, segments=1), (0.0, front_y, (h - frame) / 2)))
    parts.append((box(rail_w, face_t, frame, bevel=0.002, segments=1), (0.0, front_y, -(h - frame) / 2)))
    panel_w = max(0.02, w - frame * 2.2)
    panel_h = max(0.02, h - frame * 2.2)
    if arch > 0:
        parts.append((arched_board(panel_w, panel_h, face_t * 0.62, arch), (0.0, front_y + face_t * 0.08, 0.0)))
    else:
        parts.append((box(panel_w, face_t * 0.55, panel_h, bevel=0.004, segments=1), (0.0, front_y + face_t * 0.1, 0.0)))
    transform = Matrix.Translation((x, y, z)) @ Euler((0.0, 0.0, rz), "XYZ").to_matrix().to_4x4()
    for mesh, (px, py, pz) in parts:
        place(mesh, px, py, pz)
        for vert in mesh.verts:
            vert.co = transform @ vert.co
        kit.add(mesh, material)


def arched_board(w: float, h: float, t: float, arch: float) -> bmesh.types.BMesh:
    import bmesh

    bm = bmesh.new()
    nx, nz = 14, 8
    bot = -h / 2

    def top_at(u: float) -> float:
        return h / 2 - arch * (abs(u - 0.5) * 2) ** 2

    def sheet(y: float):
        rows = []
        for j in range(nz + 1):
            row = []
            for i in range(nx + 1):
                u = i / nx
                x = (u - 0.5) * w
                z = bot + (top_at(u) - bot) * (j / nz)
                row.append(bm.verts.new((x, y, z)))
            rows.append(row)
        return rows

    front = sheet(-t / 2)
    back = sheet(t / 2)
    for j in range(nz):
        for i in range(nx):
            bm.faces.new((front[j][i], front[j][i + 1], front[j + 1][i + 1], front[j + 1][i]))
            bm.faces.new((back[j][i], back[j + 1][i], back[j + 1][i + 1], back[j][i + 1]))
    for edge, flip in ((0, False), (nx, True)):
        for j in range(nz):
            if flip:
                bm.faces.new((front[j][edge], front[j + 1][edge], back[j + 1][edge], back[j][edge]))
            else:
                bm.faces.new((front[j][edge], back[j][edge], back[j + 1][edge], front[j + 1][edge]))
    for i in range(nx):
        bm.faces.new((front[0][i], back[0][i], back[0][i + 1], front[0][i + 1]))
        bm.faces.new((front[nz][i], front[nz][i + 1], back[nz][i + 1], back[nz][i]))
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    return bm


def add_spindle(kit: Kit, x: float, y: float, z0: float, z1: float) -> None:
    height = z1 - z0
    profile = [
        (0.0, 0.012),
        (height * 0.08, 0.02),
        (height * 0.2, 0.011),
        (height * 0.55, 0.014),
        (height * 0.8, 0.011),
        (height * 0.94, 0.018),
        (height, 0.012),
    ]
    kit.add(place(lathe(profile, 12), x, y, z0), "oak_deep")


def _arch_rail(x0: float, x1: float, y: float, z: float, rise: float, steps: int = 14) -> list[Vector]:
    path = []
    for step in range(steps):
        t = step / (steps - 1)
        u = (t - 0.5) * 2
        path.append(Vector((x0 + (x1 - x0) * t, y, z + rise * (1 - u * u))))
    return path


def add_book(kit: Kit, x: float, y: float, z: float, thick: float, height: float, depth: float, cover: str, lean: float = 0.0) -> None:
    kit.add(place(box(thick * 0.9, depth * 0.88, height * 0.94, bevel=0.001, segments=1), x, y, z + height * 0.48, rz=lean), "pages")
    kit.add(place(box(thick, depth * 0.06, height, bevel=0.001, segments=1), x, y - depth * 0.47, z + height * 0.5, rz=lean), cover)
    kit.add(place(box(thick, depth, 0.008, bevel=0.0), x, y, z + height - 0.004, rz=lean), cover)
    kit.add(place(box(thick, depth, 0.008, bevel=0.0), x, y, z + 0.004, rz=lean), cover)


def build_double_bed(kit: Kit) -> None:
    width, length = 1.58, 2.06
    post_x = width * 0.5 + 0.01
    head_y = length * 0.5 - 0.02
    foot_y = -length * 0.5 + 0.02
    for x in (-post_x, post_x):
        add_post(kit, x, head_y, 0.98, 0.04)
        add_post(kit, x, foot_y, 0.62, 0.036)
    # Rails sit between the posts, high enough to show the feet.
    for y, sx in ((head_y - 0.06, width - 0.04), (foot_y + 0.06, width - 0.08)):
        kit.add(place(box(sx, 0.05, 0.08, bevel=0.008), 0, y, 0.36), "oak_deep")
    for x in (-post_x + 0.05, post_x - 0.05):
        kit.add(place(box(0.05, length - 0.18, 0.08, bevel=0.008), x, 0.0, 0.36), "oak_deep")
    kit.add(place(box(width - 0.12, length - 0.2, 0.025, bevel=0.004), 0, 0.0, 0.42), "oak")

    def skirt_z(x: float, y: float, base: float = 0.5) -> float:
        pleat = 0.012 * math.sin(x * 18.0) + 0.012 * math.sin(y * 16.0)
        return base + pleat

    kit.add(
        cloth_slab(width + 0.02, length - 0.16, lambda x, y: skirt_z(x, y, 0.5), nx=42, ny=28, thick=0.34),
        "cream",
    )
    kit.add(place(box(width - 0.04, length - 0.16, 0.2, bevel=0.02, segments=2), 0, -0.01, 0.58), "linen")

    def duvet_top(x: float, y: float) -> float:
        hang = 0.0
        if abs(x) > width * 0.46:
            hang = (abs(x) - width * 0.46) * 0.35
        if y < -length * 0.36:
            hang += (-length * 0.36 - y) * 0.22
        return 0.74 + wrinkled(x, y, 1.15) - hang

    kit.add(cloth_slab(width + 0.12, length * 0.78, duvet_top, nx=40, ny=28, thick=0.045), "clay")
    # A short turned-back cuff just in front of the pillows, with a rolled hem.
    cuff_y = head_y - 0.5
    kit.add(
        place(
            cloth_slab(
                width + 0.04,
                0.2,
                lambda x, y: 0.79 + wrinkled(x, y, 0.45),
                nx=20,
                ny=6,
                thick=0.016,
            ),
            0,
            cuff_y,
            0,
        ),
        "cream",
    )
    kit.add(place(cylinder(0.016, width * 0.96, 14), 0, cuff_y - 0.09, 0.775, ry=math.pi / 2), "cream")
    kit.add(place(pillow(0.58, 0.34, 0.16), -0.32, head_y - 0.28, 0.78), "linen")
    kit.add(place(pillow(0.58, 0.34, 0.16), 0.32, head_y - 0.28, 0.78), "linen")
    kit.add(place(pillow(0.72, 0.18, 0.1), 0.0, head_y - 0.46, 0.76, rz=0.04), "sage")

    board_h = 0.78
    board_z = 0.52 + board_h * 0.5
    add_raised_panel(kit, 0, head_y + 0.07, board_z, width + 0.16, board_h, 0.09, "clay_deep", frame=0.06, arch=0.14)
    for bx in (-0.34, 0.0, 0.34):
        kit.add(place(sphere(0.018, 12, 8), bx, head_y + 0.02, board_z + 0.08), "brass")
    path = _arch_rail(-width * 0.5 - 0.06, width * 0.5 + 0.06, head_y + 0.02, board_z + board_h * 0.42, 0.1)
    kit.add(sweep(path, 0.012, 8), "clay_deep")


def build_single_bed(kit: Kit) -> None:
    width, length = 1.08, 1.98
    post_x = width * 0.5 - 0.02
    head_y = length * 0.5 - 0.04
    foot_y = -length * 0.5 + 0.04
    for x in (-post_x, post_x):
        add_post(kit, x, head_y, 0.96, 0.032)
        add_post(kit, x, foot_y, 0.52, 0.028)
    kit.add(sweep(_arch_rail(-post_x, post_x, head_y, 0.9, 0.1), 0.016, 8), "oak_deep")
    kit.add(sweep(_arch_rail(-post_x + 0.04, post_x - 0.04, foot_y, 0.48, 0.05), 0.014, 8), "oak_deep")
    for index in range(5):
        x = -post_x + 0.16 + index * (post_x * 2 - 0.32) / 4
        add_spindle(kit, x, head_y, 0.48, 0.9)
    for index in range(3):
        x = -0.22 + index * 0.22
        add_spindle(kit, x, foot_y, 0.32, 0.48)
    for x in (-post_x + 0.04, post_x - 0.04):
        kit.add(place(box(0.04, length - 0.16, 0.06, bevel=0.006), x, 0, 0.3), "oak_deep")
    kit.add(place(box(width - 0.08, length - 0.18, 0.18, bevel=0.016, segments=2), 0, 0, 0.46), "linen")
    kit.add(
        cloth_slab(
            width - 0.02,
            length * 0.72,
            lambda x, y: 0.6 + wrinkled(x, y, 0.7),
            nx=28,
            ny=22,
            thick=0.03,
            fit_uv=True,
        ),
        "sage",
    )
    kit.add(place(pillow(0.52, 0.32, 0.14), 0, head_y - 0.28, 0.64), "linen")
    # A turned corner of the quilt, so the sheet shows.
    kit.add(place(box(0.28, 0.22, 0.02, bevel=0.006), width * 0.28, head_y - 0.42, 0.62, rz=-0.4), "sage")


def build_nightstand(kit: Kit) -> None:
    w, d = 0.5, 0.4
    for x in (-w * 0.36, w * 0.36):
        for y in (-d * 0.3, d * 0.3):
            add_leg(kit, x, y, 0.28)
    # Open shelf low on the legs, then the drawer case above it.
    kit.add(place(box(w - 0.1, d - 0.12, 0.016, bevel=0.003), 0, 0, 0.14), "oak")
    kit.add(place(box(w - 0.05, d - 0.05, 0.24, bevel=0.006), 0, 0.01, 0.44), "oak_deep")
    add_raised_panel(kit, 0, -d * 0.5 + 0.01, 0.46, w - 0.12, 0.16, 0.03, "oak", frame=0.026)
    add_pull(kit, 0, -d * 0.5 - 0.012, 0.46)
    add_raised_panel(kit, w * 0.5, 0.0, 0.46, d - 0.14, 0.16, 0.025, "oak", frame=0.024, rz=math.pi / 2)
    # The board sits on the drawer case. Its underside is the case top.
    case_top = 0.44 + 0.12
    board = 0.026
    kit.add(place(box(w + 0.05, d + 0.04, board, bevel=0.006), 0, 0, case_top + board / 2), "oak")
    kit.add(place(box(0.16, 0.11, 0.02, bevel=0.002), 0.0, 0.0, 0.16), "cover_navy")
    kit.add(place(box(0.14, 0.09, 0.006), 0.0, 0.0, 0.174), "pages")


def build_dresser(kit: Kit) -> None:
    w, d, h = 1.22, 0.5, 0.86
    kit.add(place(box(w - 0.08, d - 0.06, 0.68, bevel=0.008), 0, 0.015, 0.5), "oak_deep")
    kit.add(place(box(w + 0.06, d + 0.04, 0.03, bevel=0.007), 0, 0, h), "oak")
    # Bun feet. A swept bracket kept kinking into a claw, so these are turned.
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            kit.add(
                place(
                    lathe([(0.0, 0.02), (0.025, 0.05), (0.06, 0.055), (0.11, 0.034), (0.16, 0.028)], 16),
                    sx * w * 0.4,
                    sy * d * 0.32,
                    0,
                ),
                "oak_deep",
            )
    drawer_h = (0.16, 0.18, 0.2)
    z = h - 0.05
    for height in drawer_h:
        z -= height * 0.5 + 0.008
        for column, cx in enumerate((-w * 0.24, w * 0.24)):
            add_raised_panel(kit, cx, -d * 0.5 + 0.01, z, w * 0.44, height - 0.012, 0.028, "oak", frame=0.03)
            add_pull(kit, cx, -d * 0.5 - 0.01, z, 0.08)
        z -= height * 0.5
    add_raised_panel(kit, w * 0.5 + 0.01, 0, 0.5, d - 0.1, 0.5, 0.03, "oak", frame=0.04, rz=math.pi / 2)


def build_wardrobe(kit: Kit) -> None:
    w, d, h = 1.08, 0.6, 2.02
    kit.add(place(box(w, d, 0.08, bevel=0.006), 0, 0, 0.06), "oak_deep")
    case_h = h - 0.28
    case_top = h * 0.48 + case_h / 2
    kit.add(place(box(w - 0.06, d - 0.05, case_h, bevel=0.008), 0, 0.01, h * 0.48), "oak_deep")
    # Crown boards stack on the case, with no gap between them.
    crown_t, upper_t = 0.04, 0.035
    kit.add(place(box(w + 0.08, d + 0.04, crown_t, bevel=0.006), 0, 0, case_top + crown_t / 2), "oak")
    kit.add(place(box(w + 0.02, d + 0.01, upper_t, bevel=0.005), 0, 0, case_top + crown_t + upper_t / 2), "oak")
    door_h = h - 0.4
    door_z = 0.14 + door_h * 0.5
    for cx in (-w * 0.24, w * 0.24):
        add_raised_panel(kit, cx, -d * 0.5 + 0.012, door_z, w * 0.44, door_h, 0.04, "oak", frame=0.05, arch=0.16)
    add_knob(kit, -0.06, -d * 0.5 - 0.02, door_z)
    add_knob(kit, 0.06, -d * 0.5 - 0.02, door_z)
    kit.add(sweep(_arch_rail(-w * 0.46, w * 0.46, -(d + 0.04) / 2 - 0.008, case_top + crown_t * 0.45, 0.016), 0.012, 8), "oak")


def build_desk(kit: Kit) -> None:
    w, d, top = 1.28, 0.6, 0.76
    kit.add(place(box(w, d, 0.035, bevel=0.008), 0, 0, top), "oak")
    kit.add(place(box(0.55, 0.36, 0.008, bevel=0.002), 0.12, -0.02, top + 0.012), "leather")
    # Pedestal on the left, open kneehole on the right.
    kit.add(place(box(0.42, d - 0.08, 0.62, bevel=0.006), -0.38, 0.02, 0.4), "oak_deep")
    z = 0.66
    for height in (0.14, 0.16, 0.18):
        z -= height * 0.5 + 0.01
        add_raised_panel(kit, -0.38, -d * 0.5 + 0.02, z, 0.34, height - 0.012, 0.026, "oak", frame=0.028)
        add_knob(kit, -0.38, -d * 0.5 - 0.012, z)
        z -= height * 0.5
    for x, y in ((0.52, -0.18), (0.4, 0.14)):
        kit.add(place(lathe(_leg(top - 0.04), 16), x, y, 0, sx=1.4, sy=1.4), "oak_deep")
    kit.add(place(box(0.06, 0.28, 0.03, bevel=0.004), 0.46, -0.02, 0.16), "oak_deep")
    kit.add(place(box(0.7, 0.04, 0.08, bevel=0.005), 0.18, d * 0.4, 0.66), "oak_deep")
    add_book(kit, -0.12, -0.08, top, 0.18, 0.03, 0.24, "cover_plum")
    kit.add(place(lathe([(0, 0.04), (0.02, 0.045), (0.09, 0.038), (0.1, 0.03)], 14), 0.42, -0.08, top), "ceramic")
    kit.add(place(cylinder(0.004, 0.12, 8), 0.42, -0.08, top + 0.14, rz=0.2), "oak_deep")


def build_desk_chair(kit: Kit) -> None:
    seat_z = 0.48
    for x in (-0.18, 0.18):
        for y, height in ((-0.16, seat_z - 0.04), (0.16, 0.92)):
            if height > 0.6:
                add_post(kit, x, y, 0.9, 0.022)
            else:
                add_leg(kit, x, y, height)
    kit.add(
        cloth_slab(0.46, 0.44, lambda x, y: seat_z + 0.035 - 0.012 * (x / 0.22) ** 2 - 0.008 * max(0, -y) / 0.2, nx=16, ny=14, thick=0.05),
        "clay",
    )
    kit.add(sweep(_arch_rail(-0.18, 0.18, 0.18, 0.86, 0.08), 0.014, 8), "oak_deep")
    for x in (-0.09, 0.0, 0.09):
        add_spindle(kit, x, 0.17, seat_z + 0.02, 0.86)
    kit.add(place(box(0.32, 0.03, 0.025, bevel=0.004), 0, 0, 0.16), "oak_deep")
    kit.add(place(box(0.03, 0.28, 0.025, bevel=0.004), 0, 0, 0.16), "oak_deep")


def build_vanity(kit: Kit) -> None:
    w, d, top = 1.08, 0.48, 0.75
    kit.add(place(cylinder(0.5, 0.04, 40), 0, 0, top, sx=w, sy=d, sz=1), "oak")
    for x in (-0.4, 0.4):
        for y in (-0.12, 0.12):
            add_leg(kit, x, y, top - 0.02)
    # Bow-front drawers tucked under the top, on a rail, so they are not floating.
    kit.add(place(box(0.86, 0.06, 0.1, bevel=0.005), 0, -0.08, top - 0.09), "oak_deep")
    specs = ((-0.3, -0.2, 0.16), (0.0, -0.24, 0.0), (0.3, -0.2, -0.16))
    for x, y, rz in specs:
        add_raised_panel(kit, x, y, top - 0.12, 0.26, 0.12, 0.028, "oak", frame=0.024, rz=rz)
        add_knob(kit, x, y - 0.03, top - 0.12)
    kit.add(place(torus(0.1, 0.008, 24, 8), -0.18, -0.02, top + 0.012), "brass")
    kit.add(place(cylinder(0.09, 0.008, 24), -0.18, -0.02, top + 0.012), "linen")
    kit.add(
        place(lathe([(0, 0.0), (0.01, 0.03), (0.08, 0.028), (0.12, 0.012), (0.14, 0.0)], 12), 0.22, 0.0, top),
        "glaze",
    )


def build_mirror(kit: Kit) -> None:
    # Cheval: an oval glass on two turned stiles and a splayed trestle.
    for x in (-0.22, 0.22):
        add_post(kit, x, 0, 1.15, 0.022)
        for y in (-0.16, 0.16):
            path = [Vector((x, 0.0, 0.02)), Vector((x, y, 0.0))]
            kit.add(sweep(path, 0.012, 8), "oak_deep")
    kit.add(place(box(0.4, 0.04, 0.03, bevel=0.004), 0, 0, 0.08), "oak_deep")
    kit.add(place(torus(0.22, 0.022, 40, 10), 0, -0.02, 0.95, rx=math.pi / 2, sy=1.45), "oak")
    glass = place(cylinder(0.19, 0.012, 40), 0, -0.03, 0.95, rx=math.pi / 2, sy=1.45)
    kit.add(glass, "mirror")
    for x in (-0.22, 0.22):
        kit.add(place(sphere(0.02, 12, 8), x, -0.02, 0.95), "brass")


def build_bedside_lamp(kit: Kit) -> None:
    profile = [
        (0.0, 0.0),
        (0.008, 0.07),
        (0.03, 0.055),
        (0.1, 0.075),
        (0.16, 0.05),
        (0.21, 0.028),
        (0.25, 0.02),
    ]
    kit.add(lathe(profile, 24), "ceramic")
    kit.add(place(cylinder(0.008, 0.06, 10), 0, 0, 0.28), "brass")
    shade = pleated_frustum(0.11, 0.16, 0.16, 0.3, 12)
    kit.add(shade, "shade")
    kit.add(place(cylinder(0.09, 0.004, 20), 0, 0, 0.305), "glow")
    kit.add(place(sphere(0.012, 10, 8), 0, 0, 0.47), "brass")


def pleated_frustum(radius_top: float, radius_bottom: float, height: float, z0: float, pleats: int):
    import bmesh

    bm = bmesh.new()
    segments = pleats * 8
    rings = []
    for z, radius, amp in ((z0, radius_bottom, 0.007), (z0 + height, radius_top, 0.005)):
        outer = []
        inner = []
        for index in range(segments):
            angle = math.tau * index / segments
            wobble = 1 + amp / radius * math.sin(angle * pleats)
            outer.append(bm.verts.new((math.cos(angle) * radius * wobble, math.sin(angle) * radius * wobble, z)))
            inner_r = radius * wobble - 0.006
            inner.append(bm.verts.new((math.cos(angle) * inner_r, math.sin(angle) * inner_r, z)))
        rings.append((outer, inner))
    (bottom_o, bottom_i), (top_o, top_i) = rings
    for index in range(segments):
        nxt = (index + 1) % segments
        bm.faces.new((bottom_o[index], bottom_o[nxt], top_o[nxt], top_o[index]))
        bm.faces.new((bottom_i[index], top_i[index], top_i[nxt], bottom_i[nxt]))
        bm.faces.new((bottom_o[index], bottom_i[index], bottom_i[nxt], bottom_o[nxt]))
        bm.faces.new((top_o[index], top_o[nxt], top_i[nxt], top_i[index]))
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    return bm


def build_rug(kit: Kit) -> None:
    w, d = 2.05, 1.45
    slab = box(w, d, 0.016, bevel=0.01, segments=2)
    for vert in slab.verts:
        vert.co.z += 0.008
    assign_planar_uv(slab, -w / 2, w / 2, -d / 2, d / 2)
    kit.add(slab, "rug")
    for side in (-1, 1):
        y = side * (d / 2 + 0.012)
        for index in range(36):
            x = -w * 0.46 + index * (w * 0.92) / 35
            kit.add(place(box(0.012, 0.05, 0.008, bevel=0.0), x, y, 0.006), "rug")


def curtain_panel(width: float, height: float, folds: int, tie: float | None) -> bmesh.types.BMesh:
    import bmesh

    bm = bmesh.new()
    cols = folds * 8
    rows = 36
    grid = []
    back = []
    for j in range(rows + 1):
        v = j / rows
        row = []
        row_b = []
        for i in range(cols + 1):
            u = i / cols
            x = (u - 0.5) * width
            fullness = 0.45 + 0.55 * (1.0 - v)
            wave = math.sin(u * folds * math.tau)
            y = wave * 0.045 * fullness
            if tie is not None:
                pull = math.exp(-(((v - 0.42) / 0.1) ** 2))
                y *= 1 - 0.82 * pull
                x = x * (1 - 0.45 * pull) + tie * pull
            z = v * height - 0.02 * (1 - v) * (0.5 + 0.5 * wave)
            row.append(bm.verts.new((x, y, z)))
            row_b.append(bm.verts.new((x, y + 0.008, z)))
        grid.append(row)
        back.append(row_b)
    for j in range(rows):
        for i in range(cols):
            bm.faces.new((grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]))
            bm.faces.new((back[j][i], back[j + 1][i], back[j + 1][i + 1], back[j][i + 1]))
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    return bm


def build_curtains(kit: Kit) -> None:
    kit.add(place(cylinder(0.014, 1.7, 16), 0, 0, 2.05, ry=math.pi / 2), "brass")
    for x in (-0.88, 0.88):
        kit.add(place(sphere(0.03, 14, 10), x, 0, 2.05), "brass")
    for x in (-0.55, -0.2, 0.2, 0.55):
        kit.add(place(torus(0.028, 0.005, 14, 8), x, 0, 2.05, ry=math.pi / 2), "brass")
    kit.add(place(curtain_panel(0.78, 1.95, 4, tie=-0.22), -0.4, 0.02, 0.08), "ivory")
    kit.add(place(curtain_panel(0.78, 1.95, 4, tie=None), 0.4, 0.02, 0.08), "ivory")
    kit.add(place(torus(0.04, 0.008, 16, 8), -0.55, 0.04, 0.85, rx=math.pi / 2), "clay")


def build_hamper(kit: Kit) -> None:
    import bmesh

    rx, ry, height = 0.22, 0.18, 0.52
    bm = bmesh.new()
    segments = 56
    rings = 18
    outer = []
    inner = []
    for j in range(rings + 1):
        z = 0.04 + height * j / rings
        taper = 0.9 + 0.12 * (j / rings)
        row_o = []
        row_i = []
        for i in range(segments):
            angle = math.tau * i / segments
            rib = 1 + 0.04 * math.cos(angle * 14)
            x = math.cos(angle) * rx * taper * rib
            y = math.sin(angle) * ry * taper * rib
            row_o.append(bm.verts.new((x, y, z)))
            row_i.append(bm.verts.new((x * 0.9, y * 0.9, z)))
        outer.append(row_o)
        inner.append(row_i)
    for j in range(rings):
        for i in range(segments):
            nxt = (i + 1) % segments
            bm.faces.new((outer[j][i], outer[j][nxt], outer[j + 1][nxt], outer[j + 1][i]))
            bm.faces.new((inner[j][i], inner[j + 1][i], inner[j + 1][nxt], inner[j][nxt]))
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    kit.add(bm, "wicker")
    kit.add(place(cylinder(0.2, 0.04, 24), 0, 0, 0.02, sx=1.15, sy=0.95), "oak_deep")
    kit.add(
        cloth_slab(0.28, 0.22, lambda x, y: 0.5 + wrinkled(x, y, 0.8), nx=12, ny=10, thick=0.08),
        "linen",
    )
    # Lid propped open toward the back so the lining shows from the front.
    lid = place(lathe([(0, 0.2), (0.02, 0.19), (0.06, 0.1), (0.08, 0.0)], 24), sy=0.82)
    for vert in lid.verts:
        vert.co.y -= 0.16
    place(lid, rx=math.radians(-58))
    for vert in lid.verts:
        vert.co.y += 0.16
        vert.co.z += height + 0.02
    kit.add(lid, "wicker")
    for x in (-0.2, 0.2):
        kit.add(place(torus(0.03, 0.006, 14, 8), x, 0, 0.32, ry=math.pi / 2), "brass")


def build_crib(kit: Kit) -> None:
    w, length = 0.78, 1.36
    head_y, foot_y = length * 0.5, -length * 0.5
    for x in (-w * 0.5, w * 0.5):
        add_post(kit, x, head_y, 1.05, 0.028)
        add_post(kit, x, foot_y, 0.78, 0.026)
    kit.add(sweep(_arch_rail(-w * 0.5, w * 0.5, head_y, 0.98, 0.1), 0.016, 8), "oak")
    # The foot arch reaches the foot posts, the same way the head arch meets its posts.
    kit.add(sweep(_arch_rail(-w * 0.5, w * 0.5, foot_y, 0.7, 0.06), 0.014, 8), "oak")
    for index in range(6):
        x = -w * 0.34 + index * (w * 0.68) / 5
        add_spindle(kit, x, head_y, 0.5, 0.98)
        add_spindle(kit, x * 0.8, foot_y, 0.42, 0.7)
    # Side rails and their spindles run from the head post into the foot post.
    rail_len = head_y - foot_y
    for x in (-w * 0.5, w * 0.5):
        kit.add(place(cylinder(0.016, rail_len, 12), x, 0.0, 0.78, rx=math.pi / 2), "oak")
        count = 11
        margin = 0.05
        for index in range(count):
            y = foot_y + margin + (index + 0.5) * (rail_len - 2 * margin) / count
            add_spindle(kit, x, y, 0.42, 0.76)
    kit.add(place(box(w - 0.08, length - 0.1, 0.08, bevel=0.01), 0, 0, 0.4), "linen")
    kit.add(cloth_slab(w - 0.1, length * 0.7, lambda x, y: 0.48 + wrinkled(x, y, 0.4), nx=16, ny=14, thick=0.025, fit_uv=True), "blush")
    kit.add(place(pillow(0.28, 0.16, 0.08), 0, head_y - 0.18, 0.5), "cream")
    # A short mobile arm with three wooden beads.
    kit.add(place(cylinder(0.008, 0.28, 8), 0.05, head_y - 0.02, 1.12, ry=math.pi / 2), "oak")
    for index, x in enumerate((-0.08, 0.05, 0.16)):
        kit.add(place(cylinder(0.003, 0.08, 6), x, head_y - 0.02, 1.04), "brass")
        kit.add(place(sphere(0.018, 10, 8), x, head_y - 0.02, 0.99), "clay" if index != 1 else "sage")


def build_loft_bed(kit: Kit) -> None:
    w, length = 1.12, 2.0
    post_x, head_y, foot_y = w * 0.5, length * 0.5 - 0.04, -length * 0.5 + 0.04
    for x in (-post_x, post_x):
        for y in (head_y, foot_y):
            add_post(kit, x, y, 1.72, 0.034)
    deck = 1.18
    for y in (head_y - 0.05, foot_y + 0.05):
        kit.add(place(box(w - 0.02, 0.05, 0.06, bevel=0.006), 0, y, deck), "oak_deep")
    for x in (-post_x + 0.05, post_x - 0.05):
        kit.add(place(box(0.05, length - 0.16, 0.06, bevel=0.006), x, 0, deck), "oak_deep")
    kit.add(place(box(w - 0.08, length - 0.18, 0.1, bevel=0.012), 0, 0, deck + 0.1), "linen")
    kit.add(cloth_slab(w - 0.02, length * 0.62, lambda x, y: deck + 0.2 + wrinkled(x, y, 0.5), nx=18, ny=16, thick=0.03), "sage")
    kit.add(place(pillow(0.42, 0.26, 0.1), 0, head_y - 0.24, deck + 0.2), "linen")
    # Guard rail on the back and the open side, with a gap for the ladder.
    for x in (-post_x,):
        kit.add(place(cylinder(0.016, length - 0.3, 10), x, 0, deck + 0.32, rx=math.pi / 2), "oak")
        for index in range(8):
            y = foot_y + 0.18 + index * 0.18
            add_spindle(kit, x, y, deck + 0.08, deck + 0.32)
    kit.add(place(cylinder(0.016, w - 0.12, 10), 0, head_y - 0.06, deck + 0.32, ry=math.pi / 2), "oak")
    # Ladder on the right, from the floor up to the deck rail.
    ladder_x = post_x + 0.04
    kit.add(place(cylinder(0.02, deck + 0.08, 12), ladder_x, 0.16, (deck + 0.08) * 0.5), "oak")
    kit.add(place(cylinder(0.02, deck + 0.08, 12), ladder_x, -0.16, (deck + 0.08) * 0.5), "oak")
    for z in (0.24, 0.46, 0.68, 0.9, 1.1):
        kit.add(place(cylinder(0.014, 0.34, 10), ladder_x, 0, z, rx=math.pi / 2), "oak")
    # Two drawers sitting on the floor under the foot of the bed.
    for cx in (-0.26, 0.18):
        kit.add(place(box(0.4, 0.38, 0.32, bevel=0.006), cx, foot_y + 0.42, 0.16), "oak_deep")
        add_raised_panel(kit, cx, foot_y + 0.2, 0.16, 0.34, 0.22, 0.028, "oak", frame=0.03)
        add_pull(kit, cx, foot_y + 0.02, 0.16, 0.06)


def build_blanket_chest(kit: Kit) -> None:
    w, d, h = 0.96, 0.46, 0.42
    for x in (-w * 0.38, w * 0.38):
        for y in (-d * 0.32, d * 0.32):
            path = [Vector((x, y, 0.0)), Vector((x * 1.05, y * 1.1, 0.045)), Vector((x, y, 0.09))]
            kit.add(sweep(path, 0.016, 7), "oak_deep")
    body_h = h - 0.08
    rim = 0.26 + body_h / 2
    kit.add(place(box(w, d, body_h, bevel=0.01), 0, 0, 0.26), "oak")
    add_raised_panel(kit, 0, -d * 0.5 - 0.005, 0.28, w * 0.72, h * 0.55, 0.03, "oak_deep", frame=0.04)
    # Domed lid. Its edge underside is the rim, so the lid sits on the case.
    lid_w, lid_d, lid_t = w + 0.02, d + 0.02, 0.035

    def lid_top(x: float, y: float) -> float:
        u = x / (lid_w * 0.5)
        v = y / (lid_d * 0.5)
        dome = 0.06 * max(0.0, 1.0 - u * u) * max(0.0, 1.0 - v * v)
        return rim + lid_t + dome

    kit.add(cloth_slab(lid_w, lid_d, lid_top, nx=18, ny=10, thick=lid_t), "oak")
    # Two hinges on the back seam, and the latch where the lid meets the front.
    for x in (-w * 0.28, w * 0.28):
        kit.add(place(box(0.05, 0.018, 0.05, bevel=0.002), x, d * 0.5 + 0.004, rim), "brass")
    kit.add(place(box(0.07, 0.02, 0.028, bevel=0.002), 0, -d * 0.5 - 0.004, rim), "brass")


def build_bookcase(kit: Kit) -> None:
    w, d, h = 0.9, 0.32, 1.28
    kit.add(place(box(w, d, 0.06, bevel=0.005), 0, 0, 0.05), "oak_deep")
    # The side posts run up into the underside of the top board.
    top_under = (h - 0.02) - 0.015
    post_bottom = h * 0.48 - (h - 0.12) / 2
    post_h = top_under - post_bottom
    for x in (-w * 0.5 + 0.015, w * 0.5 - 0.015):
        kit.add(place(box(0.03, d, post_h, bevel=0.004), x, 0, post_bottom + post_h / 2), "oak")
    back_bottom = h * 0.5 - (h - 0.16) / 2
    back_h = top_under - back_bottom
    kit.add(place(box(w, 0.02, back_h, bevel=0.0), 0, d * 0.48, back_bottom + back_h / 2), "oak_deep")
    kit.add(place(box(w + 0.04, d + 0.02, 0.03, bevel=0.005), 0, 0, h - 0.02), "oak")
    shelves = (0.12, 0.48, 0.84, 1.18)
    for z in shelves:
        kit.add(place(box(w - 0.06, d - 0.02, 0.02, bevel=0.003), 0, 0, z), "oak")
    covers = ["cover_clay", "cover_pine", "cover_navy", "cover_plum", "cover_gold", "cover_rust"]
    cursor = -w * 0.38
    shelf_z = 0.13
    index = 0
    while cursor < w * 0.34:
        thick = 0.035 + (index % 3) * 0.012
        height = 0.24 + (index % 4) * 0.02
        add_book(kit, cursor, -0.02, shelf_z, thick, height, 0.22, covers[index % len(covers)])
        cursor += thick + 0.006
        index += 1
    cursor = -w * 0.36
    index = 0
    while cursor < w * 0.1:
        thick = 0.04 + (index % 2) * 0.015
        height = 0.26 + (index % 3) * 0.015
        add_book(kit, cursor, -0.01, 0.49, thick, height, 0.2, covers[(index + 2) % len(covers)])
        cursor += thick + 0.008
        index += 1
    kit.add(place(lathe([(0, 0.0), (0.015, 0.045), (0.1, 0.04), (0.13, 0.02), (0.15, 0.0)], 14), 0.22, 0, 0.85), "glaze")
    kit.add(place(sphere(0.05, 12, 8), 0.22, 0, 1.02), "leaf")


def build_vanity_stool(kit: Kit) -> None:
    for index in range(4):
        angle = math.tau * index / 4 + 0.4
        x = math.cos(angle) * 0.13
        y = math.sin(angle) * 0.13
        add_leg(kit, x, y, 0.4)
    kit.add(place(torus(0.11, 0.008, 24, 8), 0, 0, 0.16), "oak_deep")
    kit.add(place(cylinder(0.17, 0.06, 28), 0, 0, 0.45), "blush")
    kit.add(place(torus(0.16, 0.012, 28, 8), 0, 0, 0.45), "brass")


def build_floor_lamp(kit: Kit) -> None:
    for index in range(3):
        angle = math.tau * index / 3
        foot = Vector((math.cos(angle) * 0.24, math.sin(angle) * 0.24, 0.0))
        hub = Vector((0.0, 0.0, 1.05))
        kit.add(sweep([foot, hub], 0.01, 8), "brass")
        kit.add(place(sphere(0.016, 10, 8), foot.x, foot.y, 0.01), "brass")
    kit.add(place(cylinder(0.012, 0.42, 12), 0, 0, 1.26), "brass")
    kit.add(place(sphere(0.02, 12, 8), 0, 0, 1.46), "brass")
    kit.add(pleated_frustum(0.16, 0.2, 0.28, 1.18, 16), "shade")
    kit.add(place(cylinder(0.12, 0.006, 20), 0, 0, 1.19), "glow")


def build_bench(kit: Kit) -> None:
    w, d = 1.08, 0.4
    for x in (-w * 0.36, w * 0.36):
        for y, sy in ((-0.1, -1.0), (0.1, 1.0)):
            foot = Vector((x + (0.05 if x > 0 else -0.05), y + sy * 0.04, 0.0))
            head = Vector((x, y, 0.36))
            kit.add(sweep([foot, head], 0.016, 8), "oak_deep")
    kit.add(place(box(w - 0.12, d - 0.12, 0.04, bevel=0.006), 0, 0, 0.38), "oak")
    kit.add(
        cloth_slab(w, d, lambda x, y: 0.5 + 0.02 * (1 - (y / (d * 0.5)) ** 2) + wrinkled(x, y, 0.35), nx=22, ny=10, thick=0.06),
        "clay",
    )
    kit.add(place(cylinder(0.03, w * 0.92, 12), 0, -d * 0.42, 0.46, ry=math.pi / 2), "clay_deep")


def _mitered_bar(quad: list[tuple[float, float]], depth: float):
    """One closed frame member. quad is four (x, z) corners, extruded through Y."""
    import bmesh

    bm = bmesh.new()
    front = [bm.verts.new((x, -depth / 2, z)) for x, z in quad]
    back = [bm.verts.new((x, depth / 2, z)) for x, z in quad]
    bm.faces.new(front)
    bm.faces.new(list(reversed(back)))
    for index in range(4):
        nxt = (index + 1) % 4
        bm.faces.new((front[index], back[index], back[nxt], front[nxt]))
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    return bm


def build_framed_print(kit: Kit) -> None:
    w, h = 0.58, 0.74
    face, depth = 0.048, 0.04
    # One section all the way around. Each corner is a miter, so the rails meet.
    x0, x1 = -w / 2, w / 2
    z0, z1 = 0.0, h
    kit.add(_mitered_bar([(x0, z1), (x1, z1), (x1 - face, z1 - face), (x0 + face, z1 - face)], depth), "oak")
    kit.add(_mitered_bar([(x1, z0), (x0, z0), (x0 + face, z0 + face), (x1 - face, z0 + face)], depth), "oak")
    kit.add(_mitered_bar([(x0, z0), (x0, z1), (x0 + face, z1 - face), (x0 + face, z0 + face)], depth), "oak")
    kit.add(_mitered_bar([(x1, z1), (x1, z0), (x1 - face, z0 + face), (x1 - face, z1 - face)], depth), "oak")
    mat_w = w - 2 * face + 0.016
    mat_h = h - 2 * face + 0.016
    kit.add(place(box(mat_w, 0.012, mat_h, bevel=0.001), 0, 0.002, h / 2), "mat")
    can_w = w - 2 * face - 0.03
    can_h = h - 2 * face - 0.04
    canvas = place(box(can_w, 0.008, can_h), 0, -0.006, h / 2)
    assign_planar_uv(canvas, -can_w / 2, can_w / 2, -can_h / 2, can_h / 2)
    layer = canvas.loops.layers.uv.active
    for poly in canvas.faces:
        for loop in poly.loops:
            co = loop.vert.co
            loop[layer].uv = ((co.x + can_w / 2) / can_w, (co.z - (h / 2 - can_h / 2)) / can_h)
    kit.add(canvas, "print")
    kit.add(place(box(0.03, 0.18, 0.016, bevel=0.003), 0.0, 0.12, 0.12, rx=math.radians(58)), "oak_deep")


BUILDERS = [
    ("double-bed", "Double bed", build_double_bed),
    ("single-bed", "Single bed", build_single_bed),
    ("nightstand", "Nightstand", build_nightstand),
    ("dresser", "Dresser", build_dresser),
    ("wardrobe", "Wardrobe", build_wardrobe),
    ("desk", "Desk", build_desk),
    ("desk-chair", "Desk chair", build_desk_chair),
    ("vanity", "Vanity", build_vanity),
    ("mirror", "Mirror", build_mirror),
    ("bedside-lamp", "Bedside lamp", build_bedside_lamp),
    ("rug", "Rug", build_rug),
    ("curtains", "Curtains", build_curtains),
    ("laundry-hamper", "Laundry hamper", build_hamper),
    ("crib", "Crib", build_crib),
    ("loft-bed", "Loft bed", build_loft_bed),
    ("blanket-chest", "Blanket chest", build_blanket_chest),
    ("bookcase", "Bookcase", build_bookcase),
    ("vanity-stool", "Vanity stool", build_vanity_stool),
    ("floor-lamp", "Floor lamp", build_floor_lamp),
    ("bed-bench", "Bed bench", build_bench),
    ("framed-print", "Framed print", build_framed_print),
]
