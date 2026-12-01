"""Globe, instruments, clock, and the smaller study curios."""

from __future__ import annotations

import math
import random

from mathutils import Vector

from kit import (
    arc_points,
    beam,
    box,
    brass,
    bronze,
    ceramic,
    cloth,
    cone,
    cork,
    cylinder,
    empty,
    enamel,
    extrude_xz,
    finish_prop,
    glass,
    globe_image,
    grille,
    image_material,
    ink,
    landscape_image,
    lathe,
    leather,
    material,
    paper,
    picture,
    revolve,
    rubber,
    sphere,
    staff_image,
    torus,
    tube,
    wood,
)
from paper import add_book


def _arched(spec):
    """Closed outline: half-width, shoulder height, arch radius. Arch spans the width."""
    half_w, shoulder, radius = spec
    points = [(-half_w, 0.0), (half_w, 0.0), (half_w, shoulder)]
    steps = 10
    for i in range(1, steps):
        angle = math.pi * i / steps
        points.append((radius * math.cos(angle), shoulder + radius * math.sin(angle)))
    points.append((-half_w, shoulder))
    return points


def build_globe():
    root = empty("globe")
    image = globe_image()
    mat = image_material("globe_map", image, roughness=0.45)
    # Spin the map so the painted land faces the catalog camera.
    sphere(root, "ball", 0.115, loc=(0, 0, 0.30), mat=mat, segments=48, rings=32, rot=(0, 0, math.pi))
    # meridian, tilted like an axis
    meridian = torus(root, "meridian", 0.132, 0.0045, loc=(0, 0, 0.30), mat=brass(), rot=(0, 0.4, 0), major_seg=40, minor_seg=8)
    meridian.rotation_euler = (math.pi / 2, 0.15, 0.4)
    torus(root, "horizon", 0.15, 0.006, loc=(0, 0, 0.30), mat=brass(), major_seg=36, minor_seg=8)
    lathe(
        root,
        "column",
        ((0.02, 0.0), (0.055, 0.015), (0.028, 0.04), (0.034, 0.07), (0.02, 0.12), (0.04, 0.15), (0.025, 0.18)),
        mat=wood("walnut"),
        segments=20,
    )
    for index in range(4):
        angle = index * math.tau / 4 + 0.4
        beam(
            root,
            f"foot_{index}",
            (math.cos(angle) * 0.03, math.sin(angle) * 0.03, 0.12),
            (math.cos(angle) * 0.16, math.sin(angle) * 0.16, 0.0),
            0.014,
            0.01,
            mat=wood("walnut"),
            bevel=0.0015,
        )
        sphere(root, f"toe_{index}", 0.012, loc=(math.cos(angle) * 0.16, math.sin(angle) * 0.16, 0.008), mat=brass(), segments=10, rings=8)
    sphere(root, "pin_n", 0.008, loc=(0, 0, 0.42), mat=brass(), segments=10, rings=8)
    sphere(root, "pin_s", 0.008, loc=(0, 0, 0.18), mat=brass(), segments=10, rings=8)
    return finish_prop(root)


def build_desk_clock():
    root = empty("desk-clock")
    walnut = wood("walnut")
    extrude_xz(root, "case", _arched((0.062, 0.09, 0.062)), 0.055, mat=walnut, y0=-0.03, bevel=0.002, segments=1)
    cylinder(root, "face", 0.042, 0.008, loc=(0, -0.034, 0.10), mat=paper(), segments=24, rot=(math.pi / 2, 0, 0))
    torus(root, "bezel", 0.044, 0.004, loc=(0, -0.038, 0.10), mat=brass(), rot=(math.pi / 2, 0, 0), major_seg=24, minor_seg=8)
    for i in range(12):
        angle = i * math.tau / 12
        box(
            root,
            f"tick_{i}",
            (0.003, 0.003, 0.01 if i % 3 == 0 else 0.006),
            loc=(0.032 * math.sin(angle), -0.04, 0.10 + 0.032 * math.cos(angle)),
            mat=wood("dark"),
            bevel=0.0,
            rot=(0, 0, -angle),
        )
    # hands
    box(root, "hour", (0.006, 0.003, 0.02), loc=(0.004, -0.044, 0.108), mat=brass(), bevel=0.0005, rot=(0, 0.4, 0.5))
    box(root, "minute", (0.004, 0.003, 0.03), loc=(-0.004, -0.045, 0.112), mat=brass(), bevel=0.0004, rot=(0, -0.2, -0.8))
    sphere(root, "cap", 0.005, loc=(0, -0.046, 0.10), mat=brass(), segments=8, rings=6)
    for x in (-0.04, 0.04):
        sphere(root, "foot", 0.008, loc=(x, 0, 0.006), mat=brass(), segments=8, rings=6)
    return finish_prop(root)


def build_hourglass():
    root = empty("hourglass")
    glass_wall = (
        (0.01, -0.09),
        (0.048, -0.055),
        (0.038, -0.02),
        (0.012, -0.004),
        (0.008, 0.0),
        (0.012, 0.004),
        (0.038, 0.02),
        (0.048, 0.055),
        (0.01, 0.09),
        (0.006, 0.082),
        (0.034, 0.05),
        (0.006, 0.0),
        (0.034, -0.05),
        (0.006, -0.082),
    )
    revolve(root, "glass", glass_wall, mat=glass(), segments=28, loc=(0, 0, 0.13))
    # sand piles
    sand = material("sand", "#d4892a", roughness=0.72, specular=0.12)
    cone(root, "sand_bottom", 0.01, 0.036, 0.055, loc=(0, 0, 0.078), mat=sand, segments=18)
    cone(root, "sand_top", 0.026, 0.008, 0.028, loc=(0, 0, 0.168), mat=sand, segments=14)
    cylinder(root, "stream", 0.004, 0.028, loc=(0, 0, 0.13), mat=sand, segments=8)
    for z in (0.03, 0.23):
        cylinder(root, "cap", 0.055, 0.012, loc=(0, 0, z), mat=brass(), segments=20)
    for index in range(4):
        angle = index * math.tau / 4 + 0.3
        beam(
            root,
            f"post_{index}",
            (math.cos(angle) * 0.048, math.sin(angle) * 0.048, 0.036),
            (math.cos(angle) * 0.048, math.sin(angle) * 0.048, 0.224),
            0.006,
            0.006,
            mat=brass(),
            bevel=0.0008,
        )
    return finish_prop(root)


def build_abacus():
    root = empty("abacus")
    walnut = wood("walnut")
    box(root, "frame_l", (0.014, 0.02, 0.16), loc=(-0.115, 0, 0.10), mat=walnut, bevel=0.002)
    box(root, "frame_r", (0.014, 0.02, 0.16), loc=(0.115, 0, 0.10), mat=walnut, bevel=0.002)
    box(root, "frame_t", (0.24, 0.02, 0.014), loc=(0, 0, 0.175), mat=walnut, bevel=0.002)
    box(root, "frame_b", (0.24, 0.02, 0.014), loc=(0, 0, 0.028), mat=walnut, bevel=0.002)
    box(root, "beam", (0.22, 0.016, 0.01), loc=(0, -0.002, 0.11), mat=wood("mahogany"), bevel=0.001)
    heaven = cloth("#f2e2c4")
    earth = cloth("#e0a04a")
    for rod in range(9):
        x = -0.09 + rod * 0.0225
        cylinder(root, f"rod_{rod}", 0.0022, 0.15, loc=(x, 0, 0.10), mat=brass(), segments=6)
        # two heaven beads above the beam, five earth beads below, a few slid
        for i in range(2):
            z = 0.155 - i * 0.016 if rod % 3 else 0.128 + i * 0.016
            sphere(root, f"heaven_{rod}_{i}", 0.008, loc=(x, 0, z), mat=heaven, scale=(1, 1, 0.7), segments=10, rings=8)
        for i in range(5):
            pushed = rod in (2, 5, 8)
            z = (0.09 - i * 0.012) if not pushed else (0.055 + i * 0.012)
            sphere(root, f"earth_{rod}_{i}", 0.008, loc=(x, 0, z), mat=earth, scale=(1, 1, 0.7), segments=10, rings=8)
    for x in (-0.08, 0.08):
        cylinder(root, "foot", 0.01, 0.012, loc=(x, 0, 0.006), mat=walnut, segments=8)
    return finish_prop(root)


def build_microscope():
    root = empty("microscope")
    lathe(
        root,
        "base",
        ((0.07, 0.0), (0.075, 0.012), (0.05, 0.02), (0.03, 0.028)),
        mat=brass(),
        segments=24,
    )
    tube(
        root,
        "arm",
        ((0.0, 0.03, 0.03), (0.0, 0.045, 0.08), (0.0, 0.04, 0.16), (0.0, 0.01, 0.22), (0.0, -0.018, 0.28)),
        0.012,
        mat=brass(),
        segments=10,
    )
    # Stage back edge enters the arm. Mirror hangs on the underside of the stage.
    box(root, "stage", (0.08, 0.08, 0.008), loc=(0, 0.02, 0.12), mat=enamel(), bevel=0.0015)
    cylinder(root, "aperture", 0.012, 0.006, loc=(0, 0.02, 0.124), mat=wood("dark"), segments=12)
    cylinder(root, "eyepiece", 0.014, 0.07, loc=(0, -0.008, 0.262), mat=brass(), segments=12, rot=(0.35, 0, 0))
    sphere(root, "ocular", 0.012, loc=(0, -0.028, 0.295), mat=wood("dark"), segments=12, rings=8)
    cone(root, "nose", 0.016, 0.01, 0.03, loc=(0, -0.015, 0.20), mat=brass(), segments=12)
    for i, angle in enumerate((-0.5, 0.4, 1.2)):
        cylinder(root, f"objective_{i}", 0.005, 0.02, loc=(0.014 * math.sin(angle), -0.015 + 0.014 * math.cos(angle), 0.175), mat=brass(), segments=8)
    cylinder(root, "mirror", 0.016, 0.004, loc=(0, 0.01, 0.112), mat=brass(), segments=12, rot=(0.5, 0, 0))
    cylinder(root, "knob_l", 0.012, 0.01, loc=(-0.03, 0.03, 0.16), mat=wood("dark"), segments=10, rot=(0, math.pi / 2, 0))
    cylinder(root, "knob_r", 0.01, 0.01, loc=(0.03, 0.03, 0.15), mat=brass(), segments=10, rot=(0, math.pi / 2, 0))
    return finish_prop(root)


def build_telescope():
    root = empty("telescope")
    walnut = wood("walnut")
    for index in range(3):
        angle = index * math.tau / 3
        top = (math.cos(angle) * 0.04, math.sin(angle) * 0.04, 0.55)
        foot = (math.cos(angle) * 0.28, math.sin(angle) * 0.28, 0.0)
        beam(root, f"leg_{index}", top, foot, 0.02, 0.014, mat=walnut, bevel=0.002)
        # Collar center sits on the leg, and the ring's axis follows the leg.
        along = (0.55 - 0.38) / 0.55
        radial = 0.04 + along * (0.28 - 0.04)
        collar = torus(
            root,
            f"collar_{index}",
            0.016,
            0.0035,
            loc=(math.cos(angle) * radial, math.sin(angle) * radial, 0.38),
            mat=brass(),
            major_seg=16,
            minor_seg=6,
        )
        leg_dir = Vector((foot[0] - top[0], foot[1] - top[1], foot[2] - top[2])).normalized()
        collar.rotation_mode = "QUATERNION"
        collar.rotation_quaternion = leg_dir.to_track_quat("Z", "Y")
    lathe(root, "head", ((0.03, 0.52), (0.04, 0.56), (0.028, 0.62)), mat=brass(), segments=16)
    tube_pivot = empty("tube", root, (0, 0, 0.64))
    tube_pivot.rotation_euler = (0.42, 0.2, 0)
    cylinder(tube_pivot, "main", 0.038, 0.36, loc=(0, 0, 0.05), mat=brass(), segments=20)
    cylinder(tube_pivot, "dew", 0.046, 0.08, loc=(0, 0, 0.26), mat=bronze(), segments=20)
    cylinder(tube_pivot, "lens", 0.034, 0.006, loc=(0, 0, 0.30), mat=glass(), segments=16)
    cylinder(tube_pivot, "eye", 0.012, 0.05, loc=(0, 0.02, -0.12), mat=brass(), segments=12, rot=(math.pi / 2, 0, 0))
    torus(tube_pivot, "band", 0.04, 0.004, loc=(0, 0, 0.12), mat=wood("mahogany"), major_seg=20, minor_seg=8)
    return finish_prop(root)


def build_desk_radio():
    root = empty("desk-radio")
    extrude_xz(root, "case", _arched((0.12, 0.12, 0.12)), 0.14, mat=wood("walnut"), y0=-0.07, bevel=0.003, segments=2)
    picture(root, "cloth", 0.12, 0.12, grille(), loc=(0, -0.074, 0.10), depth=0.004)
    torus(root, "cloth_ring", 0.062, 0.004, loc=(0, -0.078, 0.10), mat=brass(), rot=(math.pi / 2, 0, 0), major_seg=22, minor_seg=8)
    cylinder(root, "dial", 0.022, 0.008, loc=(0, -0.076, 0.20), mat=paper(), segments=16, rot=(math.pi / 2, 0, 0))
    torus(root, "dial_ring", 0.024, 0.003, loc=(0, -0.08, 0.20), mat=brass(), rot=(math.pi / 2, 0, 0), major_seg=16, minor_seg=6)
    box(root, "needle", (0.002, 0.003, 0.016), loc=(0.004, -0.084, 0.204), mat=wood("mahogany"), rot=(0, 0, 0.4))
    for x in (-0.05, 0.05):
        cylinder(root, "knob", 0.012, 0.014, loc=(x, -0.08, 0.045), mat=brass(), segments=12, rot=(math.pi / 2, 0, 0))
    tube(root, "handle", arc_points(0.05, -1.9, 1.9, 12, center=(0, 0, 0.215), plane="xz"), 0.004, mat=brass(), segments=6)
    for x in (-0.07, 0.07):
        sphere(root, "foot", 0.01, loc=(x, 0, 0.008), mat=wood("dark"), segments=8, rings=6)
    return finish_prop(root)


def build_typewriter():
    root = empty("typewriter")
    body = box(root, "body", (0.32, 0.28, 0.06), loc=(0, 0.0, 0.045), mat=enamel(), bevel=0.012, segments=3)
    # carriage
    cylinder(root, "platen", 0.02, 0.30, loc=(0, 0.07, 0.115), mat=rubber(), segments=18, rot=(0, math.pi / 2, 0))
    for x in (-0.16, 0.16):
        cylinder(root, "knob", 0.016, 0.012, loc=(x, 0.07, 0.115), mat=brass(), segments=12, rot=(0, math.pi / 2, 0))
    picture(root, "page", 0.16, 0.11, paper(), loc=(0, 0.055, 0.19), rot=(-0.45, 0, 0), depth=0.002)
    # round keys sit on the deck, dark caps so they read against the cream body
    for row, (y, z, count) in enumerate(((-0.07, 0.09, 10), (-0.04, 0.102, 9), (-0.01, 0.114, 8))):
        span = 0.24 - row * 0.012
        for i in range(count):
            x = -span / 2 + span * i / max(count - 1, 1)
            cylinder(root, f"key_{row}_{i}", 0.009, 0.016, loc=(x, y, z), mat=ink(), segments=10)
            cylinder(root, f"keytop_{row}_{i}", 0.007, 0.004, loc=(x, y - 0.002, z + 0.009), mat=enamel(), segments=8, rot=(math.pi / 2, 0, 0))
    box(root, "space", (0.13, 0.018, 0.012), loc=(0, -0.1, 0.084), mat=ink(), bevel=0.002)
    beam(root, "return", (0.15, 0.04, 0.10), (0.18, -0.02, 0.13), 0.006, 0.006, mat=brass(), bevel=0.001)
    for x in (-0.12, 0.12):
        for y in (-0.09, 0.08):
            cylinder(root, "foot", 0.01, 0.01, loc=(x, y, 0.006), mat=rubber(), segments=8)
    return finish_prop(root)


def build_pinboard():
    root = empty("pinboard")
    board = empty("board", root, (0, 0, 0.55))
    board.rotation_euler = (0.18, 0, 0)
    box(board, "frame", (0.56, 0.03, 0.42), mat=wood("walnut"), bevel=0.004, segments=2)
    box(board, "cork", (0.50, 0.012, 0.36), loc=(0, -0.012, 0), mat=cork(), bevel=0.001)
    notes = (
        (-0.12, 0.06, 0.08, "#f6f0e4", -0.08),
        (0.08, 0.05, 0.09, "#f3d7a2", 0.1),
        (-0.02, -0.08, 0.07, "#e7efe4", -0.04),
        (0.14, -0.06, 0.075, "#f6e4e0", 0.12),
    )
    for index, (x, z, w, color, yaw) in enumerate(notes):
        box(board, f"note_{index}", (w, 0.004, w * 1.15), loc=(x, -0.02, z), mat=cloth(color), bevel=0.001, rot=(0, 0, yaw))
        sphere(board, f"pin_{index}", 0.006, loc=(x, -0.026, z + w * 0.4), mat=cloth(("#7c2f2f", "#d4b15e", "#2f4f3e", "#3e4f73")[index]), segments=8, rings=6)
    picture(
        board,
        "photo",
        0.09,
        0.07,
        image_material("pin_photo", landscape_image("pin_land", sun=(0.3, 0.7), hill="#8a6a48", tree=False), roughness=0.6),
        loc=(-0.16, -0.02, -0.08),
        depth=0.004,
    )
    beam(root, "leg", (0.0, 0.02, 0.35), (0.0, 0.22, 0.0), 0.04, 0.012, mat=wood("walnut"), bevel=0.002)
    box(root, "shoe", (0.16, 0.06, 0.012), loc=(0, -0.02, 0.008), mat=wood("walnut"), bevel=0.002)
    return finish_prop(root)


def build_desk_fan():
    root = empty("desk-fan")
    lathe(
        root,
        "base",
        ((0.06, 0.0), (0.065, 0.012), (0.028, 0.02), (0.018, 0.05)),
        mat=brass(),
        segments=24,
    )
    cylinder(root, "neck", 0.012, 0.06, loc=(0, 0, 0.08), mat=brass(), segments=12)
    sphere(root, "motor", 0.04, loc=(0, 0, 0.14), mat=enamel(), scale=(1, 0.8, 1), segments=18, rings=12)
    head = empty("head", root, (0, 0, 0.14))
    head.rotation_euler = (0.15, 0.3, 0)
    torus(head, "rim_front", 0.07, 0.004, loc=(0, -0.02, 0), mat=brass(), rot=(math.pi / 2, 0, 0), major_seg=28, minor_seg=8)
    torus(head, "rim_back", 0.07, 0.004, loc=(0, 0.03, 0), mat=brass(), rot=(math.pi / 2, 0, 0), major_seg=28, minor_seg=8)
    for i in range(8):
        angle = i * math.tau / 8
        tube(
            head,
            f"wire_{i}",
            (
                (0.07 * math.cos(angle), -0.02, 0.07 * math.sin(angle)),
                (0.07 * math.cos(angle), 0.03, 0.07 * math.sin(angle)),
            ),
            0.0016,
            mat=brass(),
            segments=5,
        )
    for i in range(3):
        blade = sphere(head, f"blade_{i}", 0.045, loc=(0, -0.005, 0), mat=enamel(), scale=(0.28, 0.08, 1.0), segments=12, rings=8)
        blade.rotation_euler = (0.5, 0, i * math.tau / 3)
    cylinder(head, "hub", 0.012, 0.02, loc=(0, 0, 0), mat=brass(), segments=12, rot=(math.pi / 2, 0, 0))
    # Spokes run from the motor ball out to each cage ring.
    for i in range(4):
        angle = i * math.tau / 4 + 0.3
        for side, y in (("front", -0.02), ("back", 0.03)):
            outer = (0.07 * math.cos(angle), y, 0.07 * math.sin(angle))
            inner = (0.028 * math.cos(angle), y * 0.35, 0.028 * math.sin(angle))
            tube(head, f"spoke_{side}_{i}", (inner, outer), 0.0022, mat=brass(), segments=5)
    return finish_prop(root)


def build_music_stand():
    root = empty("music-stand")
    walnut = wood("walnut")
    for index in range(3):
        angle = index * math.tau / 3 + 0.4
        beam(
            root,
            f"leg_{index}",
            (0, 0, 0.82),
            (math.cos(angle) * 0.22, math.sin(angle) * 0.22, 0.0),
            0.014,
            0.01,
            mat=walnut,
            bevel=0.0015,
        )
    # Pole runs from below the leg tops up into the desk.
    cylinder(root, "pole", 0.012, 0.98, loc=(0, 0, 0.52), mat=brass(), segments=12)
    desk = empty("desk", root, (0, 0, 0.95))
    desk.rotation_euler = (0.35, 0, 0)
    box(desk, "plate", (0.42, 0.012, 0.28), mat=walnut, bevel=0.002)
    box(desk, "lip", (0.42, 0.02, 0.012), loc=(0, -0.01, -0.14), mat=walnut, bevel=0.001)
    picture(desk, "sheet", 0.32, 0.22, image_material("sheet", staff_image(), roughness=0.75), loc=(0, -0.01, 0.0), depth=0.003)
    # a few modeled notes so the page reads even small
    for i, (x, z) in enumerate(((-0.08, 0.02), (-0.02, 0.05), (0.04, 0.0), (0.1, 0.04))):
        sphere(desk, f"note_{i}", 0.006, loc=(x, -0.016, z), mat=ink(), scale=(1.1, 0.5, 0.8), segments=8, rings=6)
        box(desk, f"stem_{i}", (0.002, 0.002, 0.03), loc=(x + 0.006, -0.016, z + 0.016), mat=ink(), bevel=0)
    return finish_prop(root)


def _guitar_outline():
    half = [
        (0.00, -0.20),
        (0.075, -0.195),
        (0.125, -0.16),
        (0.150, -0.10),
        (0.140, -0.03),
        (0.085, 0.03),
        (0.120, 0.09),
        (0.145, 0.15),
        (0.095, 0.185),
        (0.04, 0.20),
        (0.00, 0.205),
    ]
    return half + [(-x, z) for x, z in reversed(half[1:-1])]


def build_guitar():
    root = empty("guitar")
    walnut = wood("walnut")
    spruce = wood("spruce")
    fretboard = wood("dark")
    # Lowered and leaned back so the body rests on the hip pad and the neck pad.
    body = empty("body", root, (0, -0.11, 0.55))
    body.rotation_euler = (-0.30, 0, 0.04)
    extrude_xz(body, "sides", _guitar_outline(), 0.048, mat=walnut, y0=-0.018, arch=0.0, bevel=0.0015, segments=1)
    extrude_xz(body, "top", _guitar_outline(), 0.006, mat=ceramic(), y0=-0.022, arch=0.008, bevel=0.0)
    cylinder(body, "sound_hole", 0.028, 0.006, loc=(0, -0.036, -0.02), mat=ink(), segments=20, rot=(math.pi / 2, 0, 0))
    torus(body, "rosette", 0.034, 0.003, loc=(0, -0.038, -0.02), mat=brass(), rot=(math.pi / 2, 0, 0), major_seg=24, minor_seg=6)
    box(body, "bridge", (0.06, 0.01, 0.018), loc=(0, -0.034, -0.09), mat=fretboard, bevel=0.0015)
    box(body, "saddle", (0.05, 0.004, 0.006), loc=(0, -0.04, -0.09), mat=ceramic(), bevel=0.0005)
    for i in range(6):
        x = -0.02 + i * 0.008
        sphere(body, f"pin_{i}", 0.0035, loc=(x, -0.04, -0.1), mat=ceramic(), segments=8, rings=6)
    # neck
    neck = box(body, "neck", (0.046, 0.022, 0.34), loc=(0, -0.01, 0.36), mat=walnut, bevel=0.002, segments=1)
    for vert in neck.data.vertices:
        if vert.co.z > 0.05:
            vert.co.x *= 0.82
    box(body, "board", (0.042, 0.008, 0.36), loc=(0, -0.024, 0.36), mat=fretboard, bevel=0.001)
    for fret in range(12):
        z = 0.20 + fret * 0.026 * (1 - fret * 0.03)
        box(body, f"fret_{fret}", (0.044, 0.003, 0.0022), loc=(0, -0.029, z), mat=brass(), bevel=0.0003, segments=1)
    head = empty("head", body, (0, -0.01, 0.54))
    head.rotation_euler = (0.55, 0, 0)
    box(head, "plate", (0.07, 0.01, 0.12), loc=(0, 0, 0.05), mat=walnut, bevel=0.002)
    for side in (-1, 1):
        for i in range(3):
            z = 0.03 + i * 0.03
            cylinder(head, f"tuner_{side}_{i}", 0.004, 0.02, loc=(side * 0.04, 0, z), mat=brass(), segments=8, rot=(0, math.pi / 2, 0))
            sphere(head, f"button_{side}_{i}", 0.006, loc=(side * 0.052, 0, z), mat=ceramic(), segments=8, rings=6)
    # strings from bridge to nut
    for i in range(6):
        x = -0.018 + i * 0.0072
        tube(body, f"string_{i}", ((x, -0.04, -0.09), (x * 0.7, -0.03, 0.20), (x * 0.45, -0.03, 0.52)), 0.0016, mat=brass(), segments=5)
    # Stand stays in root space while the body leans back onto it.
    beam(root, "post", (0, 0.1, 0.05), (0, 0.16, 0.92), 0.02, 0.014, mat=walnut, bevel=0.002)
    beam(root, "foot_l", (0, 0.112, 0.16), (-0.2, -0.18, 0.0), 0.018, 0.012, mat=walnut, bevel=0.002)
    beam(root, "foot_r", (0, 0.112, 0.16), (0.2, -0.18, 0.0), 0.018, 0.012, mat=walnut, bevel=0.002)
    beam(root, "foot_b", (0, 0.112, 0.16), (0, 0.32, 0.0), 0.018, 0.012, mat=walnut, bevel=0.002)
    beam(root, "cradle_l", (0, 0.12, 0.35), (-0.05, -0.11, 0.42), 0.014, 0.01, mat=walnut, bevel=0.0015)
    beam(root, "cradle_r", (0, 0.12, 0.35), (0.05, -0.11, 0.42), 0.014, 0.01, mat=walnut, bevel=0.0015)
    box(root, "hip", (0.28, 0.04, 0.05), loc=(0, -0.125, 0.40), mat=leather("dark"), bevel=0.003)
    beam(root, "yoke_l", (0, 0.14, 0.88), (-0.02, 0.03, 1.00), 0.012, 0.01, mat=walnut)
    beam(root, "yoke_r", (0, 0.14, 0.88), (0.02, 0.03, 1.00), 0.012, 0.01, mat=walnut)
    box(root, "neck_pad", (0.08, 0.04, 0.06), loc=(0, 0.04, 1.04), mat=leather("dark"), bevel=0.002)
    return finish_prop(root)
