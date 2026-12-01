"""Books, letters, and the small things that live on a desk."""

from __future__ import annotations

import math
import random

from kit import (
    beam,
    box,
    brass,
    ceramic,
    cloth,
    cone,
    cylinder,
    empty,
    finish_prop,
    glass,
    ink,
    lathe,
    leather,
    paper,
    picture,
    ruled_paper,
    sphere,
    tube,
    wood,
    letter_image,
    image_material,
)

SPINES = (
    "#7c2f2f",
    "#c4622d",
    "#2f4f3e",
    "#e4d3b4",
    "#8c3d4a",
    "#3e4f73",
    "#a6844a",
    "#5c3a2a",
    "#b5524a",
    "#6e8f62",
    "#4a2c3a",
    "#d8c3a0",
    "#8e4c34",
    "#355e62",
)


def add_book(parent, name, loc, w, h, d, color, lean=0.0, bands=2, ribbon=None):
    """A clothbound book. Spine faces -Y. loc is the bottom center."""
    group = empty(name, parent, loc)
    group.rotation_euler = (0.0, lean, 0.0)
    cover = cloth(color)
    pages = paper()
    box(group, "pages", (w * 0.9, d * 0.9, h * 0.9), loc=(0, 0, h * 0.5), mat=pages, bevel=0.001, segments=1)
    box(group, "spine", (w, 0.007, h), loc=(0, -d * 0.5 + 0.002, h * 0.5), mat=cover, bevel=0.001, segments=1)
    box(group, "fore", (w * 0.98, 0.006, h * 0.98), loc=(0, d * 0.5 - 0.001, h * 0.5), mat=cover, bevel=0.0008, segments=1)
    box(group, "top", (w, d, 0.005), loc=(0, 0, h - 0.002), mat=cover, bevel=0.0008, segments=1)
    box(group, "bottom", (w, d, 0.005), loc=(0, 0, 0.002), mat=cover, bevel=0.0008, segments=1)
    for index in range(bands):
        z = h * (0.28 + 0.44 * index / max(bands, 1))
        box(
            group,
            f"band_{index}",
            (w * 0.98, 0.003, max(0.0035, h * 0.018)),
            loc=(0, -d * 0.5 - 0.001, z),
            mat=brass(),
            bevel=0.0004,
            segments=1,
        )
    if ribbon:
        box(
            group,
            "ribbon",
            (0.004, 0.003, h * 0.16),
            loc=(w * 0.18, 0.0, h + h * 0.05),
            mat=cloth(ribbon),
            bevel=0.0003,
            segments=1,
        )
    return group


def fill_row(parent, name, x0, x1, y, z, max_h, seed, reserve=0.0, depth=0.18):
    """Pack standing books along X. Returns the x where packing stopped."""
    rng = random.Random(seed)
    group = empty(name, parent, (0, 0, 0))
    x = x0
    limit = x1 - reserve
    index = 0
    while x < limit - 0.02:
        w = rng.uniform(0.018, 0.042)
        if x + w > limit:
            break
        h = min(max_h * rng.uniform(0.72, 0.98), max_h)
        d = depth * rng.uniform(0.82, 1.0)
        lean = rng.uniform(-0.05, 0.05)
        color = SPINES[rng.randrange(len(SPINES))]
        bands = 0 if rng.random() < 0.25 else rng.choice((1, 2))
        ribbon = "#7c2f2f" if rng.random() < 0.18 else None
        y_off = y + rng.uniform(-0.008, 0.012)
        add_book(group, f"b{index}", (x + w * 0.5, y_off, z), w, h, d, color, lean=lean, bands=bands, ribbon=ribbon)
        x += w + rng.uniform(0.001, 0.004)
        index += 1
    return x


def make_open_book(parent, loc=(0, 0, 0), rot=(0, 0, 0), page_w=0.13, page_h=0.20, cover="#7c2f2f"):
    group = empty("open_book", parent, loc)
    group.rotation_euler = rot
    ruled = ruled_paper()
    cover_mat = cloth(cover)
    # Spine runs along X. Pages swing open around it.
    cylinder(group, "spine", 0.008, page_h, loc=(0, 0, 0.01), mat=cover_mat, segments=12, rot=(0, math.pi / 2, 0))
    for side, sign in (("left", -1), ("right", 1)):
        pivot = empty(f"pivot_{side}", group, (0, 0, 0.012))
        pivot.rotation_euler = (sign * -0.18 * sign * sign, 0, 0)
        # sign -1 wants the page toward -Y and lifted: rotation_x negative if y is negative? 
        # A point at local +Y rises when rotation_x is positive. Build every page toward +Y
        # and aim the pivot by a yaw of 180 for the left page.
        if sign < 0:
            pivot.rotation_euler = (0.22, 0, math.pi)
        else:
            pivot.rotation_euler = (0.22, 0, 0)
        for sheet in range(3):
            lift = 0.002 * sheet
            box(
                pivot,
                f"page_{side}_{sheet}",
                (page_h * 0.96, page_w, 0.003),
                loc=(0, page_w * 0.52, lift),
                mat=ruled,
                bevel=0.0006,
                segments=1,
            )
        box(
            pivot,
            f"cover_{side}",
            (page_h * 1.04, page_w * 1.06, 0.004),
            loc=(0, page_w * 0.5, -0.004),
            mat=cover_mat,
            bevel=0.0008,
            segments=1,
        )
    box(group, "ribbon", (0.006, page_w * 1.3, 0.002), loc=(0.04, page_w * 0.2, 0.02), mat=cloth("#8c3d4a"), bevel=0.0003, segments=1)
    return group


def build_open_book():
    root = empty("open-book")
    make_open_book(root, loc=(0, 0, 0))
    return finish_prop(root)


def build_book_stack():
    root = empty("book-stack")
    rng = random.Random(4)
    z = 0.0
    specs = (
        (0.18, 0.034, 0.24, "#7c2f2f", 2),
        (0.16, 0.028, 0.22, "#2f4f3e", 1),
        (0.17, 0.04, 0.23, "#c4622d", 2),
        (0.15, 0.022, 0.21, "#3e4f73", 0),
    )
    for index, (w, h, d, color, bands) in enumerate(specs):
        yaw = rng.uniform(-0.08, 0.08)
        group = add_book(root, f"stacked_{index}", (rng.uniform(-0.008, 0.008), rng.uniform(-0.006, 0.006), z), w, h, d, color, bands=bands, ribbon="#e4d3b4" if index == 2 else None)
        group.rotation_euler = (0.0, 0.0, yaw)
        z += h + 0.001
    return finish_prop(root)


def build_bookends():
    root = empty("bookends")
    for side, x in (("l", -0.16), ("r", 0.16)):
        end = empty(f"end_{side}", root, (x, 0, 0))
        # Arch-top plate: a board plus a half-disk.
        box(end, "plate", (0.02, 0.13, 0.15), loc=(0, 0.0, 0.085), mat=wood("walnut"), bevel=0.003, segments=2)
        cylinder(end, "arch", 0.065, 0.02, loc=(0, 0.0, 0.16), mat=wood("walnut"), segments=20, rot=(0, math.pi / 2, 0))
        box(end, "foot", (0.11, 0.13, 0.016), loc=(0.035 * (1 if side == "l" else -1), 0, 0.008), mat=wood("walnut"), bevel=0.002)
        sphere(end, "finial", 0.012, loc=(0, 0, 0.232), mat=brass(), segments=16, rings=10)
    colors = ("#7c2f2f", "#e4d3b4", "#2f4f3e", "#8c3d4a", "#a6844a")
    x = -0.105
    for index, color in enumerate(colors):
        w = 0.028 + (index % 2) * 0.008
        add_book(root, f"held_{index}", (x, 0.0, 0.016), w, 0.15 - index * 0.006, 0.11, color, bands=1 + index % 2)
        x += w + 0.002
    return finish_prop(root)


def build_pen_cup():
    root = empty("pen-cup")
    lathe(
        root,
        "cup",
        (
            (0.034, 0.0),
            (0.038, 0.012),
            (0.04, 0.07),
            (0.046, 0.088),
            (0.052, 0.096),
            (0.046, 0.09),
            (0.042, 0.078),
        ),
        mat=ceramic(),
        segments=24,
    )
    pens = (
        (0.008, -0.006, "#7c2f2f", 0.16, 0.18),
        (-0.01, 0.006, "#2f4f3e", 0.15, -0.2),
        (0.0, 0.01, "#3e4f73", 0.17, 0.05),
        (0.012, 0.004, "#e2b04a", 0.155, -0.12),
        (-0.006, -0.01, "#3c2922", 0.145, 0.28),
        (0.004, 0.0, "#f4efe6", 0.15, -0.05),
    )
    for index, (x, y, color, length, tilt) in enumerate(pens):
        pivot = empty(f"pen_pivot_{index}", root, (x, y, 0.09))
        pivot.rotation_euler = (tilt, 0.15 * index, 0)
        cylinder(pivot, "body", 0.0042, length, loc=(0, 0, length * 0.45), mat=cloth(color), segments=10)
        cone(pivot, "nib", 0.004, 0.0012, 0.016, loc=(0, 0, length + 0.006), mat=brass(), segments=8)
        if color == "#e2b04a":
            cylinder(pivot, "eraser", 0.0045, 0.012, loc=(0, 0, -0.004), mat=cloth("#d4888a"), segments=8)
    return finish_prop(root)


def build_inkwell():
    root = empty("inkwell")
    cylinder(root, "tray", 0.055, 0.012, loc=(0, 0, 0.006), mat=wood("walnut"), segments=24, rot=(0, 0, 0))
    # squash the tray into an oval by scaling the object
    root.children[-1].scale = (1.35, 0.85, 1.0)
    box(root, "bottle", (0.034, 0.034, 0.048), loc=(-0.02, 0.0, 0.038), mat=glass(), bevel=0.004, segments=2)
    box(root, "ink", (0.026, 0.026, 0.028), loc=(-0.02, 0.0, 0.03), mat=ink(), bevel=0.002, segments=1)
    lathe(
        root,
        "cap",
        ((0.016, 0.058), (0.018, 0.064), (0.012, 0.072), (0.004, 0.078)),
        mat=brass(),
        segments=16,
        loc=(-0.02, 0, 0),
    )
    # quill: a curved shaft and a flat vane
    tube(
        root,
        "shaft",
        ((0.018, -0.008, 0.008), (0.04, 0.004, 0.02), (0.062, 0.012, 0.05), (0.082, 0.01, 0.09)),
        0.0022,
        mat=cloth("#f3efe4"),
        segments=6,
    )
    sphere(root, "vane", 0.02, loc=(0.068, 0.01, 0.062), mat=cloth("#f7f3ea"), scale=(0.45, 0.12, 1.6), segments=12, rings=8, rot=(0.4, 0.2, 0.6))
    return finish_prop(root)


def build_document_tray():
    root = empty("document-tray")
    pages = paper()
    letter = image_material("letter", letter_image(), roughness=0.78)
    for level, z in enumerate((0.02, 0.09)):
        box(root, f"shelf_{level}", (0.26, 0.18, 0.008), loc=(0, 0, z), mat=wood("oak"), bevel=0.0015, segments=1)
        for corner_x in (-0.11, 0.11):
            for corner_y in (-0.07, 0.07):
                if level == 0:
                    cylinder(root, "post", 0.004, 0.11, loc=(corner_x, corner_y, 0.06), mat=brass(), segments=8)
        yaw = -0.06 if level else 0.04
        sheet = picture(root, f"sheet_{level}", 0.2, 0.13, letter if level else pages, loc=(0.005, -0.005, z + 0.01), rot=(0, 0, yaw), depth=0.002)
        # picture() faces Y; lay it flat by rotating X
        sheet.rotation_euler = (math.pi / 2, 0, yaw)
    # envelope flap
    box(root, "envelope", (0.16, 0.09, 0.003), loc=(0.01, 0.01, 0.112), mat=cloth("#f3e6d0"), bevel=0.0006, segments=1, rot=(0, 0, -0.08))
    sphere(root, "seal", 0.008, loc=(0.01, -0.01, 0.118), mat=cloth("#7c2f2f"), scale=(1, 1, 0.45), segments=12, rings=8)
    return finish_prop(root)


def build_dictionary_stand():
    root = empty("dictionary-stand")
    box(root, "base", (0.28, 0.22, 0.018), loc=(0, 0, 0.01), mat=wood("walnut"), bevel=0.002)
    # cheeks
    for x in (-0.12, 0.12):
        beam(root, "cheek", (x, -0.02, 0.02), (x, -0.09, 0.16), 0.012, 0.08, mat=wood("walnut"), bevel=0.0015)
    # lectern board
    board = box(root, "board", (0.26, 0.2, 0.012), loc=(0, -0.02, 0.1), mat=wood("oak"), bevel=0.002)
    board.rotation_euler = (0.42, 0, 0)
    lip = box(root, "lip", (0.26, 0.016, 0.012), loc=(0, -0.1, 0.055), mat=wood("walnut"), bevel=0.001)
    lip.rotation_euler = (0.42, 0, 0)
    make_open_book(root, loc=(0, -0.03, 0.09), rot=(0.42, 0, 0), page_w=0.11, page_h=0.18, cover="#3e2a22")
    return finish_prop(root)
