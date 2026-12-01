"""Computer, monitor, and the other machines that belong on a study desk."""

from __future__ import annotations

import math

from kit import (
    amber_light,
    box,
    brass,
    cloth,
    cone,
    cylinder,
    empty,
    enamel,
    finish_prop,
    grille,
    image_material,
    landscape_image,
    leather,
    paper,
    picture,
    rubber,
    sphere,
    torus,
    tube,
    wood,
    arc_points,
)


def _screen_mat(name: str, sun, hill):
    image = landscape_image(name, sun=sun, hill=hill, tree=True)
    return image_material(name, image, roughness=0.18, emission=0.22)


def _keycaps(parent, key_w, rows, mat):
    """rows is a list of (y, z, widths) in key units. Each row is centered."""
    for row_index, (y, z, widths) in enumerate(rows):
        total = sum(widths) * key_w
        x = -total / 2
        for width in widths:
            cap = box(
                parent,
                "key",
                (key_w * width * 0.88, key_w * 0.86, 0.012 + row_index * 0.0014),
                loc=(x + key_w * width * 0.5, y, z + row_index * 0.001),
                mat=mat,
                bevel=min(0.002, key_w * 0.12),
                segments=1,
            )
            for vert in cap.data.vertices:
                if vert.co.z > 0:
                    vert.co.x *= 0.9
                    vert.co.y *= 0.9
            x += key_w * width


def build_computer():
    root = empty("computer")
    body = box(root, "chassis", (0.20, 0.44, 0.48), loc=(0, 0, 0.26), mat=enamel(), bevel=0.008, segments=3)
    box(root, "side_l", (0.012, 0.40, 0.42), loc=(-0.096, 0.0, 0.26), mat=wood("walnut"), bevel=0.002)
    box(root, "side_r", (0.012, 0.40, 0.42), loc=(0.096, 0.0, 0.26), mat=wood("walnut"), bevel=0.002)
    # front panel sits on -Y
    for i in range(7):
        box(
            root,
            f"vent_{i}",
            (0.13, 0.006, 0.008),
            loc=(0, -0.222, 0.40 - i * 0.016),
            mat=wood("dark"),
            bevel=0.001,
            segments=1,
        )
    torus(root, "power_ring", 0.012, 0.003, loc=(0, -0.224, 0.14), mat=brass(), rot=(math.pi / 2, 0, 0), major_seg=16, minor_seg=8)
    cylinder(root, "power", 0.008, 0.006, loc=(0, -0.228, 0.14), mat=wood("dark"), segments=12, rot=(math.pi / 2, 0, 0))
    sphere(root, "led", 0.004, loc=(0.04, -0.226, 0.14), mat=amber_light(), segments=8, rings=6)
    box(root, "slot", (0.09, 0.006, 0.008), loc=(0, -0.224, 0.20), mat=wood("dark"), bevel=0.001)
    for x in (-0.07, 0.07):
        for y in (-0.16, 0.16):
            cylinder(root, "foot", 0.012, 0.012, loc=(x, y, 0.006), mat=rubber(), segments=10)
    # Ends of the arc sit inside the case top; the crown stays above it.
    tube(root, "handle", arc_points(0.055, -1.75, 1.75, 12, center=(0, 0, 0.472), plane="xz"), 0.005, mat=brass(), segments=8)
    return finish_prop(root)


def build_monitor():
    root = empty("monitor")
    walnut = wood("walnut")
    # A frame, so the screen can sit in the opening instead of on the face.
    box(root, "bezel_l", (0.04, 0.032, 0.38), loc=(-0.27, 0, 0.36), mat=walnut, bevel=0.003, segments=1)
    box(root, "bezel_r", (0.04, 0.032, 0.38), loc=(0.27, 0, 0.36), mat=walnut, bevel=0.003, segments=1)
    box(root, "bezel_t", (0.50, 0.032, 0.045), loc=(0, 0, 0.527), mat=walnut, bevel=0.003, segments=1)
    box(root, "bezel_b", (0.50, 0.032, 0.08), loc=(0, 0, 0.21), mat=walnut, bevel=0.003, segments=1)
    picture(root, "screen", 0.49, 0.27, _screen_mat("monitor_screen", (0.7, 0.72), "#6d8a56"), loc=(0, -0.008, 0.385), depth=0.004)
    sphere(root, "button", 0.006, loc=(0, -0.02, 0.19), mat=brass(), scale=(1, 0.5, 1), segments=10, rings=6)
    tube(
        root,
        "neck",
        ((0, 0.0, 0.22), (0, 0.008, 0.12), (0, 0.01, 0.05), (0, 0.004, 0.006)),
        0.01,
        mat=brass(),
        segments=10,
    )
    cylinder(root, "base", 0.11, 0.016, loc=(0, 0.01, 0.012), mat=walnut, segments=24)
    root.children[-1].scale = (1.7, 1.0, 1.0)
    torus(root, "base_ring", 0.12, 0.004, loc=(0, 0.01, 0.02), mat=brass(), major_seg=28, minor_seg=8)
    root.children[-1].scale = (1.55, 0.95, 1.0)
    return finish_prop(root)


def build_keyboard():
    root = empty("keyboard")
    deck = empty("deck", root, (0, 0, 0.02))
    deck.rotation_euler = (0.09, 0, 0)
    box(deck, "body", (0.46, 0.17, 0.016), loc=(0, 0, 0.012), mat=wood("walnut"), bevel=0.003, segments=2)
    box(deck, "rest", (0.40, 0.045, 0.014), loc=(0, -0.105, 0.008), mat=leather("cognac"), bevel=0.004, segments=2)
    caps = enamel()
    unit = 0.026
    rows = (
        (-0.062, 0.022, (1.35, 1.1, 6.2, 1.1, 1.45)),
        (-0.034, 0.024, (1.5,) + (1,) * 10 + (1.65,)),
        (-0.006, 0.026, (1.65,) + (1,) * 11 + (1.5,)),
        (0.022, 0.028, (1.3,) + (1,) * 12 + (1.15,)),
        (0.050, 0.030, (1,) * 13),
    )
    _keycaps(deck, unit, rows, caps)
    for x in (-0.16, 0.16):
        cylinder(root, "foot", 0.008, 0.01, loc=(x, 0.06, 0.006), mat=rubber(), segments=8)
    return finish_prop(root)


def build_mouse():
    root = empty("mouse")
    pad = sphere(root, "pad", 0.05, loc=(0, 0, 0.006), mat=leather("cognac"), scale=(1.7, 2.1, 0.18), segments=20, rings=10)
    body = sphere(root, "body", 0.028, loc=(0, -0.005, 0.02), mat=enamel(), scale=(1.05, 1.45, 0.72), segments=24, rings=16)
    # flatten the belly and taper the nose
    for vert in body.data.vertices:
        if vert.co.z < 0:
            vert.co.z *= 0.25
        if vert.co.y < 0:
            vert.co.x *= 1.0 + 0.35 * (vert.co.y / 0.04)
    cylinder(root, "wheel", 0.004, 0.01, loc=(0, -0.012, 0.032), mat=rubber(), segments=10, rot=(math.pi / 2, 0, 0))
    box(root, "seam", (0.0015, 0.03, 0.004), loc=(0, -0.01, 0.034), mat=wood("dark"), bevel=0)
    return finish_prop(root)


def build_laptop():
    root = empty("laptop")
    walnut = wood("walnut")
    base = box(root, "base", (0.34, 0.23, 0.014), loc=(0, 0, 0.012), mat=walnut, bevel=0.003, segments=2)
    for vert in base.data.vertices:
        if vert.co.z > 0 and vert.co.y < -0.04:
            vert.co.z -= 0.004
    hinge = empty("hinge", root, (0, 0.108, 0.02))
    hinge.rotation_euler = (-0.42, 0, 0)
    box(hinge, "lid", (0.34, 0.012, 0.22), loc=(0, 0, 0.11), mat=walnut, bevel=0.003, segments=2)
    picture(hinge, "screen", 0.30, 0.18, _screen_mat("laptop_screen", (0.28, 0.78), "#8a6a48"), loc=(0, -0.007, 0.115), depth=0.003)
    unit = 0.018
    deck_rows = (
        (-0.02, 0.022, (1.35,) + (1,) * 9 + (1.4,)),
        (0.004, 0.023, (1.2,) + (1,) * 10 + (1.25,)),
        (0.028, 0.024, (1,) * 11),
    )
    _keycaps(root, unit, deck_rows, enamel())
    box(root, "trackpad", (0.09, 0.06, 0.003), loc=(0, -0.09, 0.021), mat=leather("dark"), bevel=0.002)
    return finish_prop(root)


def build_printer():
    root = empty("printer")
    body = box(root, "body", (0.42, 0.34, 0.14), loc=(0, 0, 0.10), mat=enamel(), bevel=0.014, segments=3)
    box(root, "lid", (0.40, 0.30, 0.02), loc=(0, -0.005, 0.175), mat=wood("walnut"), bevel=0.004, segments=2)
    # output page
    from kit import letter_image

    page = picture(
        root,
        "page",
        0.18,
        0.12,
        image_material("printer_page", letter_image(), roughness=0.8),
        loc=(0, -0.12, 0.20),
        rot=(-0.5, 0, 0),
        depth=0.002,
    )
    # input tray
    # Rear edge of the tray enters the case. The stack stays on the tray.
    tray = box(root, "tray", (0.24, 0.16, 0.008), loc=(0, -0.12, 0.05), mat=wood("oak"), bevel=0.0015)
    tray.rotation_euler = (0.35, 0, 0)
    stack = box(root, "stack", (0.20, 0.13, 0.01), loc=(0, -0.10, 0.06), mat=paper(), bevel=0.001)
    stack.rotation_euler = (0.35, 0, 0.02)
    for i, x in enumerate((-0.12, -0.09, -0.06)):
        sphere(root, f"button_{i}", 0.006, loc=(x, -0.14, 0.175), mat=brass() if i == 0 else wood("dark"), scale=(1, 0.45, 1), segments=8, rings=6)
    cylinder(root, "slot", 0.004, 0.16, loc=(0, -0.155, 0.15), mat=wood("dark"), segments=8, rot=(0, math.pi / 2, 0))
    return finish_prop(root)


def build_speakers():
    root = empty("speakers")
    for side, x, yaw in (("l", -0.16, 0.18), ("r", 0.16, -0.18)):
        cab = empty(f"cab_{side}", root, (x, 0, 0))
        cab.rotation_euler = (0, 0, yaw)
        box(cab, "box", (0.14, 0.16, 0.22), loc=(0, 0, 0.12), mat=wood("walnut"), bevel=0.005, segments=2)
        cone(cab, "woofer", 0.045, 0.02, 0.02, loc=(0, -0.085, 0.13), mat=enamel(), segments=20, rot=(math.pi / 2, 0, 0))
        torus(cab, "ring", 0.048, 0.004, loc=(0, -0.088, 0.13), mat=brass(), rot=(math.pi / 2, 0, 0), major_seg=22, minor_seg=8)
        sphere(cab, "tweeter", 0.012, loc=(0, -0.084, 0.195), mat=brass(), segments=12, rings=8)
        cylinder(cab, "foot", 0.01, 0.008, loc=(0, 0, 0.004), mat=rubber(), segments=8)
    return finish_prop(root)


def build_headphones():
    root = empty("headphones")
    # stand
    cylinder(root, "base", 0.07, 0.012, loc=(0, 0, 0.006), mat=wood("walnut"), segments=20)
    cylinder(root, "post", 0.008, 0.14, loc=(0, 0, 0.085), mat=brass(), segments=10)
    band_z = 0.128
    band = tube(
        root,
        "band",
        arc_points(0.09, -1.15, 1.15, 14, center=(0, 0, band_z), plane="xz"),
        0.007,
        mat=leather("cognac"),
        segments=8,
    )
    for side, x in (("l", -1), ("r", 1)):
        cup_x = x * 0.09 * math.sin(1.15)
        cup_z = band_z + 0.09 * math.cos(1.15)
        cylinder(root, f"cup_{side}", 0.038, 0.028, loc=(cup_x, 0, cup_z), mat=wood("walnut"), segments=18, rot=(0, math.pi / 2, 0))
        torus(root, f"cushion_{side}", 0.028, 0.008, loc=(cup_x + x * 0.012, 0, cup_z), mat=leather("cognac"), rot=(0, math.pi / 2, 0), major_seg=18, minor_seg=8)
    # Wide cradle under both ends of the band, carried by the post.
    box(root, "cradle", (0.20, 0.04, 0.02), loc=(0, 0, 0.158), mat=leather("dark"), bevel=0.002)
    return finish_prop(root)
