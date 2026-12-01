"""Desk, chair, shelves, lamp, easel, and the rest of the study furniture."""

from __future__ import annotations

import math

from kit import (
    beam,
    box,
    brass,
    bulb,
    ceramic,
    cloth,
    cone,
    cylinder,
    empty,
    enamel,
    finish_prop,
    green_glass,
    half_shell,
    ink,
    image_material,
    landscape_image,
    lathe,
    leather,
    paper,
    revolve,
    rubber,
    shell,
    sphere,
    torus,
    tube,
    wood,
)
from paper import add_book, fill_row


def _ring_pull(parent, name, loc):
    pull = torus(parent, name, 0.014, 0.0036, loc=loc, mat=brass(), rot=(math.pi / 2, 0, 0), major_seg=18, minor_seg=8)
    return pull


def _drawer_front(parent, name, loc, w, h, mat, inset):
    """loc is the center of the drawer front."""
    group = empty(name, parent, loc)
    box(group, "front", (w, 0.016, h), mat=mat, bevel=0.0025, segments=2)
    box(group, "panel", (w * 0.78, 0.008, h * 0.62), loc=(0, -0.006, 0), mat=wood("dark"), bevel=0.0015, segments=1)
    _ring_pull(group, "pull", (0, -0.016, 0))
    if inset:
        box(group, "label", (w * 0.42, 0.004, h * 0.16), loc=(0, -0.012, h * 0.28), mat=brass(), bevel=0.0008, segments=1)
        box(group, "card", (w * 0.36, 0.003, h * 0.11), loc=(0, -0.016, h * 0.28), mat=paper(), bevel=0.0004, segments=1)
    return group


def build_writing_desk():
    root = empty("writing-desk")
    walnut = wood("walnut")
    top_z = 0.748
    box(root, "top", (1.42, 0.70, 0.05), loc=(0, 0, top_z), mat=walnut, bevel=0.006, segments=3)
    # leather blotter and brass corners
    box(root, "blotter", (0.62, 0.42, 0.006), loc=(0, -0.02, top_z + 0.028), mat=leather("cognac"), bevel=0.001)
    for sx in (-1, 1):
        for sy in (-1, 1):
            box(
                root,
                "corner",
                (0.028, 0.028, 0.004),
                loc=(sx * 0.29, -0.02 + sy * 0.19, top_z + 0.032),
                mat=brass(),
                bevel=0.001,
            )
    # pedestals
    for side, x in (("left", -0.47), ("right", 0.47)):
        box(root, f"plinth_{side}", (0.44, 0.60, 0.045), loc=(x, 0.02, 0.022), mat=walnut, bevel=0.003)
        box(root, f"carcass_{side}", (0.40, 0.56, 0.66), loc=(x, 0.02, 0.39), mat=walnut, bevel=0.003, segments=2)
        if side == "left":
            heights = (0.18, 0.18, 0.18)
        else:
            heights = (0.28, 0.28)
        z = 0.09
        for index, height in enumerate(heights):
            center = z + height * 0.5
            _drawer_front(
                root,
                f"drawer_{side}_{index}",
                (x, -0.27, center),
                0.36,
                height - 0.012,
                wood("oak"),
                inset=False,
            )
            z += height
    # arched modesty panel, set back in the kneehole
    panel = empty("modesty", root, (0, 0.18, 0.28))
    box(panel, "board", (0.50, 0.016, 0.28), mat=walnut, bevel=0.002)
    cylinder(panel, "arch", 0.25, 0.016, loc=(0, 0, 0.14), mat=walnut, segments=24, rot=(math.pi / 2, 0, 0))
    # back apron under the top
    box(root, "apron", (0.52, 0.03, 0.06), loc=(0, 0.30, 0.70), mat=walnut, bevel=0.002)
    add_book(root, "journal", (0.34, -0.08, top_z + 0.025), 0.11, 0.022, 0.16, "#2f4f3e", bands=1, ribbon="#7c2f2f")
    # the journal builder treats h as vertical. A flat journal wants a small h.
    pen = empty("pen", root, (-0.16, -0.04, top_z + 0.034))
    pen.rotation_euler = (0.15, math.pi / 2, 0.35)
    cylinder(pen, "barrel", 0.006, 0.15, mat=ink(), segments=12)
    cone(pen, "nib", 0.006, 0.0015, 0.02, loc=(0, 0, 0.082), mat=brass(), segments=8)
    cylinder(pen, "cap", 0.007, 0.04, loc=(0, 0, -0.05), mat=brass(), segments=10)
    return finish_prop(root)


def build_office_chair():
    root = empty("office-chair")
    walnut = wood("walnut")
    seat_leather = leather("cognac")
    # five-star base
    cylinder(root, "hub", 0.045, 0.04, loc=(0, 0, 0.07), mat=walnut, segments=16)
    for index in range(5):
        angle = index * math.tau / 5
        direction = (math.cos(angle), math.sin(angle), 0.0)
        end = (direction[0] * 0.28, direction[1] * 0.28, 0.045)
        beam(root, f"spoke_{index}", (direction[0] * 0.04, direction[1] * 0.04, 0.07), end, 0.038, 0.016, mat=walnut, bevel=0.002)
        axle = (-direction[1], direction[0], 0.0)
        wheel = cylinder(root, f"wheel_{index}", 0.026, 0.016, loc=(end[0], end[1], 0.028), mat=rubber(), segments=14)
        # point the cylinder axis along the axle
        from mathutils import Vector

        wheel.rotation_mode = "QUATERNION"
        wheel.rotation_quaternion = Vector(axle).normalized().to_track_quat("Z", "Y")
        cylinder(root, f"yoke_{index}", 0.01, 0.03, loc=(end[0], end[1], 0.05), mat=brass(), segments=8)
    lathe(
        root,
        "column",
        (
            (0.028, 0.09),
            (0.034, 0.11),
            (0.022, 0.16),
            (0.026, 0.2),
            (0.02, 0.28),
            (0.032, 0.31),
        ),
        mat=walnut,
        segments=18,
    )
    cylinder(root, "post", 0.012, 0.12, loc=(0, 0, 0.22), mat=brass(), segments=12)
    box(root, "mechanism", (0.22, 0.18, 0.025), loc=(0, 0, 0.34), mat=wood("dark"), bevel=0.003)
    cushion = box(root, "seat", (0.48, 0.46, 0.07), loc=(0, 0, 0.40), mat=seat_leather, bevel=0.012, segments=3)
    for vert in cushion.data.vertices:
        if vert.co.z > 0.01:
            nx = vert.co.x / 0.24
            ny = vert.co.y / 0.23
            vert.co.z -= 0.012 * max(0.0, 1.0 - (nx * nx + ny * ny))
    shell(root, "back", 0.42, 0.40, 0.028, 0.055, mat=seat_leather, loc=(0, 0.16, 0.70), rot=(-0.12, 0, 0), nx=14, nz=10)
    # Posts run from inside the cushion up into the back shell.
    for x in (-0.09, 0.09):
        beam(root, "back_post", (x, 0.02, 0.37), (x, 0.18, 0.66), 0.012, 0.012, mat=brass(), bevel=0.001)
    for x in (-0.24, 0.24):
        beam(root, "arm_post", (x, -0.02, 0.42), (x, -0.02, 0.62), 0.018, 0.03, mat=walnut, bevel=0.002)
        pad = box(root, "arm_pad", (0.06, 0.24, 0.02), loc=(x, -0.02, 0.64), mat=seat_leather, bevel=0.006, segments=2)
    return finish_prop(root)


def build_bookshelf():
    root = empty("bookshelf")
    walnut = wood("walnut")
    oak = wood("oak")
    width, depth, height = 0.92, 0.32, 1.82
    box(root, "plinth", (width + 0.04, depth + 0.04, 0.07), loc=(0, 0, 0.035), mat=walnut, bevel=0.004, segments=2)
    # Sides continue down into the plinth instead of stopping above it.
    side_h = height - 0.04
    side_z = (height + 0.04) / 2
    box(root, "side_l", (0.024, depth, side_h), loc=(-width * 0.5 + 0.012, 0, side_z), mat=walnut, bevel=0.002)
    box(root, "side_r", (0.024, depth, side_h), loc=(width * 0.5 - 0.012, 0, side_z), mat=walnut, bevel=0.002)
    box(root, "stile", (0.02, depth - 0.02, height - 0.16), loc=(0, 0, 0.96), mat=walnut, bevel=0.0015)
    box(root, "back", (width - 0.04, 0.01, height - 0.16), loc=(0, depth * 0.5 - 0.012, 0.96), mat=cloth("#f3e6d4"), bevel=0.0)
    # crown
    box(root, "crown_1", (width + 0.02, depth + 0.02, 0.028), loc=(0, 0, height - 0.055), mat=walnut, bevel=0.003)
    box(root, "crown_2", (width + 0.06, depth + 0.05, 0.02), loc=(0, 0, height - 0.02), mat=walnut, bevel=0.003)
    bays = ((-0.22, -0.45, -0.02), (0.22, 0.02, 0.45))
    shelf_zs = (0.07, 0.50, 0.93, 1.36)
    for z in shelf_zs[1:]:
        box(root, "shelf", (width - 0.03, depth - 0.015, 0.018), loc=(0, 0, z), mat=oak, bevel=0.0015)
    # books
    for bay_index, (center_x, x0, x1) in enumerate(bays):
        for level, z in enumerate(shelf_zs):
            reserve = 0.0
            if bay_index == 1 and level == 3:
                reserve = 0.16
            fill_row(
                root,
                f"books_{bay_index}_{level}",
                x0 + 0.01,
                x1 - 0.01,
                y=-0.02,
                z=z + 0.01,
                max_h=0.36 if level < 3 else 0.32,
                seed=10 + bay_index * 5 + level,
                reserve=reserve,
            )
    # a flat stack on the bottom left, in front of the standing books' empty corner
    add_book(root, "flat_a", (-0.34, 0.04, 0.08), 0.16, 0.028, 0.22, "#7c2f2f", bands=2)
    add_book(root, "flat_b", (-0.33, 0.045, 0.11), 0.15, 0.02, 0.20, "#e4d3b4", bands=1)
    # vase
    lathe(
        root,
        "vase",
        ((0.02, 1.38), (0.034, 1.40), (0.028, 1.46), (0.04, 1.52), (0.03, 1.56), (0.036, 1.58)),
        mat=ceramic(),
        segments=16,
        loc=(0.30, -0.02, 0),
    )
    sphere(root, "leaves", 0.045, loc=(0.30, -0.02, 1.64), mat=cloth("#3f6b45"), scale=(1.0, 0.85, 0.7), segments=14, rings=10)
    sphere(root, "leaf_b", 0.028, loc=(0.33, -0.04, 1.60), mat=cloth("#6e8f62"), segments=10, rings=8)
    return finish_prop(root)


def build_filing_cabinet():
    root = empty("filing-cabinet")
    walnut = wood("walnut")
    box(root, "plinth", (0.50, 0.62, 0.05), loc=(0, 0, 0.025), mat=walnut, bevel=0.003)
    box(root, "body", (0.46, 0.58, 0.96), loc=(0, 0.01, 0.55), mat=walnut, bevel=0.003, segments=2)
    box(root, "top", (0.50, 0.62, 0.028), loc=(0, 0, 1.04), mat=walnut, bevel=0.003, segments=2)
    drawer_h = 0.28
    for index in range(3):
        z = 0.10 + drawer_h * index + drawer_h * 0.5
        slide = -0.09 if index == 1 else 0.0
        front = _drawer_front(root, f"drawer_{index}", (0, -0.30 + slide, z), 0.40, drawer_h - 0.02, wood("oak"), inset=True)
        if index == 1:
            box(front, "box", (0.38, 0.16, drawer_h - 0.04), loc=(0, 0.08, 0), mat=wood("dark"), bevel=0.002)
            box(front, "papers", (0.32, 0.12, 0.012), loc=(0, 0.06, 0.06), mat=paper(), bevel=0.001, rot=(0, 0, 0.04))
    return finish_prop(root)


def build_desk_lamp():
    root = empty("desk-lamp")
    lathe(
        root,
        "base",
        (
            (0.001, 0.0),
            (0.072, 0.0),
            (0.078, 0.012),
            (0.05, 0.02),
            (0.028, 0.028),
            (0.032, 0.04),
            (0.02, 0.05),
        ),
        mat=brass(),
        segments=48,
    )
    tube(
        root,
        "arm",
        ((0.0, 0.0, 0.05), (0.0, -0.01, 0.12), (0.0, -0.03, 0.20), (0.0, -0.08, 0.25), (0.0, -0.11, 0.27)),
        0.007,
        mat=brass(),
        segments=10,
    )
    shade = empty("shade", root, (0, -0.11, 0.29))
    shade.rotation_euler = (0.45, 0, 0)
    half_shell(shade, "glass", 0.055, 0.18, 0.004, mat=green_glass(), segments=20)
    half_shell(shade, "liner", 0.049, 0.17, 0.003, mat=ceramic(), loc=(0, 0, -0.002), segments=16)
    sphere(shade, "finial", 0.01, loc=(0, 0, 0.058), mat=brass(), segments=12, rings=8)
    sphere(shade, "bulb", 0.012, loc=(0, 0, 0.01), mat=bulb(), segments=12, rings=8)
    for i, z in enumerate((0.0, -0.012, -0.024, -0.036, -0.048)):
        sphere(root, f"chain_{i}", 0.0035, loc=(0.03, -0.12, 0.22 + z), mat=brass(), segments=8, rings=6)
    sphere(root, "bead", 0.006, loc=(0.03, -0.12, 0.16), mat=wood("mahogany"), segments=10, rings=8)
    return finish_prop(root)


def build_easel():
    root = empty("easel")
    walnut = wood("walnut")
    # splayed legs
    beam(root, "leg_l", (-0.24, -0.16, 0.0), (-0.03, -0.02, 1.48), 0.028, 0.018, mat=walnut, bevel=0.002)
    beam(root, "leg_r", (0.24, -0.16, 0.0), (0.03, -0.02, 1.48), 0.028, 0.018, mat=walnut, bevel=0.002)
    beam(root, "leg_b", (0.0, 0.42, 0.0), (0.0, 0.04, 1.32), 0.026, 0.018, mat=walnut, bevel=0.002)
    beam(root, "cross", (-0.16, -0.1, 0.55), (0.16, -0.1, 0.55), 0.02, 0.014, mat=walnut)
    beam(root, "ledge", (-0.2, -0.08, 0.64), (0.2, -0.08, 0.64), 0.045, 0.016, mat=walnut, bevel=0.002)
    # canvas
    box(root, "stretcher", (0.50, 0.025, 0.64), loc=(0, -0.055, 1.02), mat=wood("oak"), bevel=0.002)
    painting = image_material("easel_painting", landscape_image("easel_paint", sun=(0.78, 0.76), hill="#7d8f58", tree=True), roughness=0.7)
    from kit import picture

    picture(root, "canvas", 0.46, 0.58, painting, loc=(0, -0.072, 1.04), depth=0.006)
    # brushes and a palette on the ledge
    cup = cylinder(root, "brush_cup", 0.018, 0.05, loc=(-0.14, -0.09, 0.69), mat=ceramic(), segments=12)
    for i, tilt in enumerate((-0.2, 0.15, 0.4)):
        handle = cylinder(root, f"brush_{i}", 0.003, 0.16, loc=(-0.14 + i * 0.008, -0.09, 0.78), mat=wood("oak"), segments=6)
        handle.rotation_euler = (tilt, 0, 0.1 * i)
        cone(root, f"bristle_{i}", 0.005, 0.002, 0.02, loc=(-0.14 + i * 0.008, -0.1, 0.86), mat=cloth("#f4efe6"), segments=6)
    palette = sphere(root, "palette", 0.045, loc=(0.12, -0.1, 0.70), mat=wood("spruce"), scale=(1.3, 0.9, 0.18), segments=16, rings=8)
    for i, color in enumerate(("#7c2f2f", "#3e4f73", "#e2b04a", "#2f4f3e")):
        sphere(root, f"dab_{i}", 0.006, loc=(0.10 + (i % 2) * 0.02, -0.10, 0.715), mat=cloth(color), segments=8, rings=6)
    return finish_prop(root)


def build_trash_bin():
    root = empty("trash-bin")
    revolve(
        root,
        "bin",
        (
            (0.002, 0.006),
            (0.105, 0.008),
            (0.112, 0.03),
            (0.132, 0.18),
            (0.148, 0.30),
            (0.158, 0.33),
            (0.172, 0.322),
            (0.155, 0.305),
            (0.142, 0.18),
            (0.126, 0.03),
            (0.12, 0.0),
            (0.002, 0.0),
        ),
        mat=enamel(),
        segments=32,
    )
    torus(root, "band_low", 0.122, 0.004, loc=(0, 0, 0.08), mat=brass(), major_seg=28, minor_seg=8)
    torus(root, "band_high", 0.145, 0.004, loc=(0, 0, 0.24), mat=brass(), major_seg=28, minor_seg=8)
    # lid ajar
    lid = empty("lid", root, (0, 0.02, 0.34))
    lid.rotation_euler = (-0.7, 0, 0)
    cylinder(lid, "top", 0.155, 0.012, loc=(0, 0, 0.01), mat=enamel(), segments=28)
    torus(lid, "rim", 0.155, 0.006, loc=(0, 0, 0.0), mat=brass(), major_seg=28, minor_seg=8)
    sphere(lid, "knob", 0.014, loc=(0, 0, 0.028), mat=brass(), segments=12, rings=8)
    # pedal
    beam(root, "pedal_arm", (0, 0.08, 0.03), (0, -0.16, 0.025), 0.012, 0.008, mat=brass(), bevel=0.001)
    box(root, "pedal", (0.07, 0.04, 0.008), loc=(0, -0.17, 0.02), mat=brass(), bevel=0.002)
    # crumpled paper
    ball = sphere(root, "paper", 0.045, loc=(0.0, 0.0, 0.30), mat=paper(), segments=16, rings=12)
    import random

    rng = random.Random(3)
    for vert in ball.data.vertices:
        vert.co.x += rng.uniform(-0.008, 0.008)
        vert.co.y += rng.uniform(-0.008, 0.008)
        vert.co.z += rng.uniform(-0.006, 0.01)
    return finish_prop(root)
