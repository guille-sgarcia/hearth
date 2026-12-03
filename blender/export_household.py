"""Model a Hearth household in Blender and export glTF for the build tools.

Run:
  blender --background --python blender/export_household.py -- layout.json outdir

Blender is Z-up. glTF export converts to Y-up: city (x, z, up) is Blender (x, -z, up).
Final meshes come from this file. Do not author them in another DCC.
"""

import json
import math
import os
import sys

import bmesh
import bpy


def argv_after_double_dash():
    if '--' not in sys.argv:
        raise SystemExit('Pass layout.json and an output directory after --')
    args = sys.argv[sys.argv.index('--') + 1 :]
    if len(args) != 2:
        raise SystemExit('Usage: blender --background --python export_household.py -- layout.json outdir')
    return args


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def principled(name, color, roughness=0.8, alpha=1.0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get('Principled BSDF')
    bsdf.inputs['Base Color'].default_value = (color[0], color[1], color[2], 1.0)
    bsdf.inputs['Roughness'].default_value = roughness
    bsdf.inputs['Metallic'].default_value = 0.0
    if alpha < 1.0:
        bsdf.inputs['Alpha'].default_value = alpha
        if hasattr(mat, 'blend_method'):
            mat.blend_method = 'BLEND'
        if hasattr(mat, 'surface_render_method'):
            mat.surface_render_method = 'BLENDED'
    return mat


def city_to_blender(x, z, up):
    return (x, -z, up)


def new_object(name, bm, materials, recalc=True):
    if recalc:
        bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    for poly in mesh.polygons:
        poly.use_smooth = False
    obj = bpy.data.objects.new(name, mesh)
    for mat in materials:
        mesh.materials.append(mat)
    bpy.context.collection.objects.link(obj)
    return obj


def add_prism(bm, corners, material_index=0):
    verts = [bm.verts.new(corner) for corner in corners]
    bm.verts.ensure_lookup_table()
    quads = (
        (0, 1, 2, 3),
        (4, 7, 6, 5),
        (0, 4, 5, 1),
        (1, 5, 6, 2),
        (2, 6, 7, 3),
        (3, 7, 4, 0),
    )
    for quad in quads:
        face = bm.faces.new([verts[i] for i in quad])
        face.material_index = material_index
    return verts


def box_corners(center, size):
    hx, hy, hz = size[0] / 2, size[1] / 2, size[2] / 2
    cx, cy, cz = center
    signs = (
        (-1, -1, -1),
        (1, -1, -1),
        (1, 1, -1),
        (-1, 1, -1),
        (-1, -1, 1),
        (1, -1, 1),
        (1, 1, 1),
        (-1, 1, 1),
    )
    return [(cx + sx * hx, cy + sy * hy, cz + sz * hz) for sx, sy, sz in signs]


def add_box(bm, center, size, material_index=0):
    return add_prism(bm, box_corners(center, size), material_index)


def wall_frame(wall):
    a = wall['a']
    b = wall['b']
    dx = b['x'] - a['x']
    dz = b['z'] - a['z']
    length = math.hypot(dx, dz)
    if length < 1e-6:
        return None
    return {
        'length': length,
        'ux': dx / length,
        'uz': dz / length,
        'nx': -dz / length,
        'nz': dx / length,
    }


def wall_point(wall, frame, along, up, side):
    a = wall['a']
    x = a['x'] + frame['ux'] * along + frame['nx'] * side
    z = a['z'] + frame['uz'] * along + frame['nz'] * side
    return city_to_blender(x, z, up)


def oriented_corners(wall, frame, along0, along1, up0, up1, side0, side1):
    return [
        wall_point(wall, frame, along0, up0, side0),
        wall_point(wall, frame, along1, up0, side0),
        wall_point(wall, frame, along1, up0, side1),
        wall_point(wall, frame, along0, up0, side1),
        wall_point(wall, frame, along0, up1, side0),
        wall_point(wall, frame, along1, up1, side0),
        wall_point(wall, frame, along1, up1, side1),
        wall_point(wall, frame, along0, up1, side1),
    ]


def add_wall_span(bm, wall, frame, along0, along1, up0, up1, half, material_index=0):
    if along1 - along0 < 0.02 or up1 - up0 < 0.02:
        return
    add_prism(bm, oriented_corners(wall, frame, along0, along1, up0, up1, -half, half), material_index)


def bevel_edges(bm, offset=0.01):
    try:
        bmesh.ops.bevel(
            bm,
            geom=list(bm.edges),
            offset=offset,
            segments=2,
            affect='EDGES',
            clamp_overlap=True,
            profile=0.5,
        )
    except (TypeError, RuntimeError, ValueError):
        return


def spans_except(length, openings, y0, y1, kinds=None):
    cuts = []
    for opening in openings:
        if kinds is not None and opening['kind'] not in kinds:
            continue
        top = opening['sill'] + opening['height']
        if y1 <= opening['sill'] or y0 >= top:
            continue
        cuts.append((opening['along'], opening['along'] + opening['width']))
    bands = [(0.0, length)]
    for start, end in sorted(cuts):
        nxt = []
        for lo, hi in bands:
            if end <= lo or start >= hi:
                nxt.append((lo, hi))
                continue
            if start > lo:
                nxt.append((lo, start))
            if end < hi:
                nxt.append((end, hi))
        bands = nxt
    return [(lo, hi) for lo, hi in bands if hi - lo > 0.05]


def side_pair(sign, inner, outer):
    a = sign * inner
    b = sign * outer
    return (min(a, b), max(a, b))


def exterior_sign(wall, frame):
    inx, inz = interior_normal(wall, frame)
    dot = inx * frame['nx'] + inz * frame['nz']
    return -1.0 if dot >= 0.0 else 1.0


def add_tapered(bm, wall, frame, along0, along1, y0, y1, inner, outer0, outer1, material_index):
    """A board or block. `outer0` is the proud edge at y0, `outer1` the tucked edge at y1."""
    if along1 - along0 < 0.04 or y1 - y0 < 0.03:
        return

    def point(along, up, side):
        return wall_point(wall, frame, along, up, side)

    add_prism(
        bm,
        [
            point(along0, y0, inner),
            point(along1, y0, inner),
            point(along1, y0, outer0),
            point(along0, y0, outer0),
            point(along0, y1, inner),
            point(along1, y1, inner),
            point(along1, y1, outer1),
            point(along0, y1, outer1),
        ],
        material_index,
    )


def fill_pieces(bm, wall, frame, openings, y0, y1, kinds, place):
    """Lay pieces along one horizontal band, cut by openings."""
    mine = [item for item in openings if item['wallId'] == wall['id']]
    spans = spans_except(frame['length'], mine, y0, y1, kinds)
    if not spans:
        return
    place(spans)


def build_cladding(wall, frame, openings, siding, stone, rail, shade=None):
    """Separate clapboard boards with butt joints and a proud lower edge."""
    bm = bmesh.new()
    half = wall['thickness'] / 2
    ext = exterior_sign(wall, frame)
    inner = ext * (half + 0.004)
    board_h = 0.16
    step = 0.108
    y = 0.18
    row = 0
    while y + board_h < wall['height'] - 0.05:
        board = 0.88 + ((row * 3) % 5) * 0.07
        cursor = -(board * 0.48) if row % 2 else 0.04
        col = 0
        while cursor < frame['length']:
            lo = cursor + 0.012
            hi = cursor + board - 0.012
            material = 3 if shade is not None and (row + col) % 4 == 0 else 0
            band = (lo, hi)

            def place(spans, band=band, material=material, y=y):
                for span_lo, span_hi in spans:
                    start = max(band[0], span_lo)
                    end = min(band[1], span_hi)
                    add_tapered(
                        bm,
                        wall,
                        frame,
                        start,
                        end,
                        y,
                        y + board_h,
                        inner,
                        ext * (half + 0.052),
                        ext * (half + 0.012),
                        material,
                    )

            fill_pieces(bm, wall, frame, openings, y, y + board_h, ('door', 'window'), place)
            cursor += board
            col += 1
        y += step
        row += 1
    # Short plinth blocks, not one water-table bar.
    cap = 0.42
    cursor = 0.0
    col = 0
    while cursor < frame['length']:
        lo = cursor + 0.01
        hi = min(frame['length'] - 0.01, cursor + cap - 0.016)

        def place_cap(spans, lo=lo, hi=hi):
            for span_lo, span_hi in spans:
                add_tapered(
                    bm,
                    wall,
                    frame,
                    max(lo, span_lo),
                    min(hi, span_hi),
                    0.0,
                    0.16,
                    inner,
                    ext * (half + 0.058),
                    ext * (half + 0.04),
                    1,
                )

        fill_pieces(bm, wall, frame, openings, 0.0, 0.16, ('door',), place_cap)
        cursor += cap
        col += 1
    if wall['height'] >= 1.8:
        interior = side_pair(-ext, half + 0.002, half + 0.016)
        for lo, hi in spans_except(frame['length'], [item for item in openings if item['wallId'] == wall['id']], 0.86, 0.94, ('door',)):
            add_prism(bm, oriented_corners(wall, frame, lo, hi, 0.86, 0.94, interior[0], interior[1]), 2)
    if not bm.faces:
        bm.free()
        return None
    orient_wall(bm, wall, frame)
    materials = [siding, stone, rail] if shade is None else [siding, stone, rail, shade]
    return new_object(f"Wall.{wall['id']}.clapboard", bm, materials, recalc=False)


def build_stone_skin(wall, frame, openings, ashlar, mortar, ashlar_dark=None):
    """Separate ashlar blocks with mortar joints and uneven faces."""
    bm = bmesh.new()
    half = wall['thickness'] / 2
    ext = exterior_sign(wall, frame)
    inner = ext * (half + 0.008)
    widths = (0.24, 0.36, 0.28, 0.44, 0.32, 0.22)
    row_h = 0.132
    gap_y = 0.014
    y = 0.012
    row = 0
    for lo, hi in spans_except(frame['length'], [item for item in openings if item['wallId'] == wall['id']], 0.0, wall['height'] - 0.05, ('door', 'window')):
        add_prism(bm, oriented_corners(wall, frame, lo, hi, 0.0, wall['height'] - 0.05, ext * (half + 0.002), ext * (half + 0.016)), 1)
    while y + row_h < wall['height'] - 0.06:
        cursor = -(widths[row % len(widths)] * 0.55) if row % 2 else 0.0
        col = 0
        while cursor < frame['length']:
            width = widths[(row + col) % len(widths)]
            lo = cursor + 0.006
            hi = cursor + width - 0.012
            proud = 0.04 + ((row * 3 + col * 5) % 5) * 0.006
            material = 2 if ashlar_dark is not None and (row + col) % 5 == 0 else 0
            top = y + row_h

            def place(spans, lo=lo, hi=hi, proud=proud, material=material, y=y, top=top):
                for span_lo, span_hi in spans:
                    add_tapered(
                        bm,
                        wall,
                        frame,
                        max(lo, span_lo),
                        min(hi, span_hi),
                        y,
                        top,
                        inner,
                        ext * (half + proud + 0.012),
                        ext * (half + proud),
                        material,
                    )

            fill_pieces(bm, wall, frame, openings, y, top, ('door', 'window'), place)
            cursor += width
            col += 1
        y += row_h + gap_y
        row += 1
    if not bm.faces:
        bm.free()
        return None
    orient_wall(bm, wall, frame)
    materials = [ashlar, mortar] if ashlar_dark is None else [ashlar, mortar, ashlar_dark]
    return new_object(f"Wall.{wall['id']}.stone", bm, materials, recalc=False)


def build_timber_skin(wall, frame, openings, timber):
    """Posts, a mid rail, and a brace. The plaster shows between them."""
    bm = bmesh.new()
    half = wall['thickness'] / 2
    ext = exterior_sign(wall, frame)
    inner = ext * (half + 0.006)
    outer = ext * (half + 0.048)
    length = frame['length']
    height = float(wall['height'])
    post = 0.09
    stations = [0.0]
    cursor = 1.15
    while cursor < length - 0.4:
        stations.append(cursor)
        cursor += 1.15
    if length - stations[-1] > 0.25:
        stations.append(length)
    mine = [item for item in openings if item['wallId'] == wall['id']]

    def blocked(center):
        return any(opening['along'] + 0.04 < center < opening['along'] + opening['width'] - 0.04 for opening in mine)

    for along in stations:
        lo = max(0.0, along - post / 2)
        hi = min(length, along + post / 2)
        if blocked((lo + hi) / 2):
            continue
        add_tapered(bm, wall, frame, lo, hi, 0.0, height, inner, outer, outer, 0)
    for lo, hi in spans_except(length, mine, 0.0, 0.16, ('door',)):
        add_tapered(bm, wall, frame, lo, hi, 0.0, 0.14, inner, outer, outer, 0)
    for lo, hi in spans_except(length, mine, height - 0.16, height, ('door', 'window')):
        add_tapered(bm, wall, frame, lo, hi, height - 0.12, height, inner, outer, outer, 0)
    mid = height * 0.48
    for lo, hi in spans_except(length, mine, mid, mid + 0.1, ('door', 'window')):
        add_tapered(bm, wall, frame, lo, hi, mid, mid + 0.08, inner, outer, outer, 0)
    for index in range(len(stations) - 1):
        start = stations[index] + post
        end = stations[index + 1] - post
        if end - start < 0.45:
            continue
        if any(opening['along'] < end and opening['along'] + opening['width'] > start for opening in mine):
            continue
        steps = 5
        for step in range(steps):
            t0 = step / steps
            t1 = (step + 1) / steps
            add_tapered(
                bm,
                wall,
                frame,
                start + (end - start) * t0,
                start + (end - start) * t1,
                0.2 + (height - 0.4) * t0,
                0.2 + (height - 0.4) * t1,
                inner,
                outer,
                outer,
                0,
            )
    if not bm.faces:
        bm.free()
        return None
    orient_wall(bm, wall, frame)
    return new_object(f"Wall.{wall['id']}.timber", bm, [timber], recalc=False)


def build_brick_skin(wall, frame, openings, brick, mortar, brick_dark=None):
    """Running-bond brick with a mortar bed. Shorter courses than the ashlar."""
    bm = bmesh.new()
    half = wall['thickness'] / 2
    ext = exterior_sign(wall, frame)
    inner = ext * (half + 0.004)
    widths = (0.22, 0.22, 0.2, 0.11)
    row_h = 0.064
    gap_y = 0.008
    y = 0.012
    row = 0
    for lo, hi in spans_except(frame['length'], [item for item in openings if item['wallId'] == wall['id']], 0.0, wall['height'] - 0.04, ('door', 'window')):
        add_prism(bm, oriented_corners(wall, frame, lo, hi, 0.0, wall['height'] - 0.04, ext * (half + 0.001), ext * (half + 0.012)), 1)
    while y + row_h < wall['height'] - 0.05:
        cursor = -0.11 if row % 2 else 0.0
        col = 0
        while cursor < frame['length']:
            width = widths[(row + col) % len(widths)]
            lo = cursor + 0.004
            hi = cursor + width - 0.006
            proud = 0.026
            material = 2 if brick_dark is not None and (row + col) % 7 == 0 else 0
            top = y + row_h

            def place(spans, lo=lo, hi=hi, proud=proud, material=material, y=y, top=top):
                for span_lo, span_hi in spans:
                    add_tapered(
                        bm,
                        wall,
                        frame,
                        max(lo, span_lo),
                        min(hi, span_hi),
                        y,
                        top,
                        inner,
                        ext * (half + proud),
                        ext * (half + proud),
                        material,
                    )

            fill_pieces(bm, wall, frame, openings, y, top, ('door', 'window'), place)
            cursor += width
            col += 1
        y += row_h + gap_y
        row += 1
    if not bm.faces:
        bm.free()
        return None
    orient_wall(bm, wall, frame)
    materials = [brick, mortar] if brick_dark is None else [brick, mortar, brick_dark]
    return new_object(f"Wall.{wall['id']}.brick", bm, materials, recalc=False)


def fence_posts(length, post=0.08, step=1.35):
    """Post centers along a span. Each post stays inside the span.

    The end faces are the gate jambs. A leaf in the opening between two spans
    is between those faces, clear of the pickets.
    """
    if length <= post + 0.02:
        return [length * 0.5]
    centers = [post * 0.5]
    cursor = post * 0.5 + step
    limit = length - post * 0.5
    while cursor < limit - 0.25:
        centers.append(cursor)
        cursor += step
    if limit - centers[-1] > post * 0.9:
        centers.append(limit)
    if len(centers) >= 3 and centers[-1] - centers[-2] < post + 0.05:
        centers.pop(-2)
    return centers


def build_fence(wall, frame, paint, wood):
    """Picket fence for a low yard wall. Posts sit on the ground. Rails end in the posts."""
    bm = bmesh.new()
    length = frame['length']
    height = float(wall['height'])
    post = 0.08
    centers = fence_posts(length, post)
    for center in centers:
        add_wall_span(bm, wall, frame, center - post / 2, center + post / 2, 0.0, height + 0.08, post / 2, 1)
    if len(centers) >= 2:
        rail_h = 0.04
        add_wall_span(bm, wall, frame, centers[0], centers[-1], height * 0.34, height * 0.34 + rail_h, 0.02, 0)
        add_wall_span(bm, wall, frame, centers[0], centers[-1], height * 0.72, height * 0.72 + rail_h, 0.02, 0)
    for index in range(len(centers) - 1):
        lo = centers[index] + post / 2 + 0.015
        hi = centers[index + 1] - post / 2 - 0.015
        picket = lo
        while picket + 0.034 <= hi + 1e-6:
            add_wall_span(bm, wall, frame, picket, picket + 0.034, 0.0, height - 0.01, 0.012, 0)
            # Pointed tip on each picket.
            add_wall_span(bm, wall, frame, picket + 0.008, picket + 0.026, height - 0.01, height + 0.045, 0.008, 0)
            picket += 0.11
    return new_object(f"Wall.{wall['id']}", bm, [paint, wood], recalc=True)


def build_wall(wall, openings, plaster, trim, siding=None, stone=None, rail=None, ashlar=None, mortar=None, shade=None, ashlar_dark=None, timber=None, brick=None, brick_dark=None):
    frame = wall_frame(wall)
    if frame is None:
        return None
    if float(wall['height']) <= 1.2:
        return build_fence(wall, frame, trim, stone if stone is not None else plaster)
    bm = bmesh.new()
    half = wall['thickness'] / 2
    mine = sorted((item for item in openings if item['wallId'] == wall['id']), key=lambda item: item['along'])
    cursor = 0.0
    holes = []
    for opening in mine:
        if opening['along'] > cursor + 0.001:
            add_wall_span(bm, wall, frame, cursor, opening['along'], 0.0, wall['height'], half, 0)
        holes.append(opening)
        cursor = opening['along'] + opening['width']
    if cursor < frame['length'] - 0.001:
        add_wall_span(bm, wall, frame, cursor, frame['length'], 0.0, wall['height'], half, 0)
    for opening in holes:
        top = opening['sill'] + opening['height']
        if opening['sill'] > 0.03:
            add_wall_span(bm, wall, frame, opening['along'], opening['along'] + opening['width'], 0.0, opening['sill'], half, 0)
        if wall['height'] - top > 0.03:
            add_wall_span(bm, wall, frame, opening['along'], opening['along'] + opening['width'], top, wall['height'], half, 0)
    # Baseboard, broken only by doors. Crown runs the full length.
    door_gaps = [(item['along'], item['along'] + item['width']) for item in mine if item['kind'] == 'door']
    bands = [(0.0, frame['length'])]
    for start, end in door_gaps:
        next_bands = []
        for lo, hi in bands:
            if end <= lo or start >= hi:
                next_bands.append((lo, hi))
                continue
            if start > lo:
                next_bands.append((lo, start))
            if end < hi:
                next_bands.append((end, hi))
        bands = next_bands
    board = half + 0.018
    for lo, hi in bands:
        add_wall_span(bm, wall, frame, lo, hi, 0.0, 0.12, board, 1)
    add_wall_span(bm, wall, frame, 0.0, frame['length'], wall['height'] - 0.07, wall['height'], half + 0.012, 1)
    bevel_edges(bm, 0.008)
    orient_wall(bm, wall, frame)
    wall_obj = new_object(f"Wall.{wall['id']}", bm, [plaster, trim], recalc=False)
    if siding is not None and stone is not None and rail is not None:
        cladding = build_cladding(wall, frame, openings, siding, stone, rail, shade)
        if cladding is not None:
            cladding.parent = wall_obj
    if ashlar is not None and mortar is not None:
        skin = build_stone_skin(wall, frame, openings, ashlar, mortar, ashlar_dark)
        if skin is not None:
            skin.parent = wall_obj
    if timber is not None:
        skin = build_timber_skin(wall, frame, openings, timber)
        if skin is not None:
            skin.parent = wall_obj
    if brick is not None and mortar is not None:
        skin = build_brick_skin(wall, frame, openings, brick, mortar, brick_dark)
        if skin is not None:
            skin.parent = wall_obj
    return wall_obj


def orient_wall(bm, wall, frame):
    """Point wall faces away from the wall centerline so the sun hits the plaster."""
    bm.normal_update()
    ax = wall['a']['x']
    az = wall['a']['z']
    for face in bm.faces:
        cx = sum(vert.co.x for vert in face.verts) / len(face.verts)
        cy = sum(vert.co.y for vert in face.verts) / len(face.verts)
        cz = sum(vert.co.z for vert in face.verts) / len(face.verts)
        city_x = cx
        city_z = -cy
        up = cz
        side = (city_x - ax) * frame['nx'] + (city_z - az) * frame['nz']
        normal_up = face.normal.z
        normal_side = face.normal.x * frame['nx'] - face.normal.y * frame['nz']
        if abs(normal_up) >= abs(normal_side):
            want = 1.0 if up > wall['height'] * 0.5 else -1.0
            if normal_up * want < 0:
                face.normal_flip()
        elif side * normal_side < 0:
            face.normal_flip()
    bm.normal_update()


def interior_normal(wall, frame):
    mid_x = (wall['a']['x'] + wall['b']['x']) / 2
    mid_z = (wall['a']['z'] + wall['b']['z']) / 2
    nx, nz = frame['nx'], frame['nz']
    if nx * (-mid_x) + nz * (-mid_z) < 0:
        nx, nz = -nx, -nz
    return nx, nz


def build_door(opening, wall, wood, knob_mat, glass=None):
    frame = wall_frame(wall)
    if frame is None:
        return None
    bm = bmesh.new()
    half = wall['thickness'] / 2
    along0 = opening['along']
    along1 = opening['along'] + opening['width']
    height = opening['height']
    jamb = 0.06
    # Jambs and head, slightly proud of the plaster.
    proud = half + 0.01
    add_wall_span(bm, wall, frame, along0, along0 + jamb, 0.0, height, proud, 0)
    add_wall_span(bm, wall, frame, along1 - jamb, along1, 0.0, height, proud, 0)
    add_wall_span(bm, wall, frame, along0, along1, height - jamb, height, proud, 0)
    # Leaf swung about 28 degrees into the room so the panel reads from above.
    hinge_along = along0 + jamb * 0.5
    leaf_width = opening['width'] - jamb * 1.4
    nx, nz = interior_normal(wall, frame)
    angle = math.radians(28)
    cos_a = math.cos(angle)
    sin_a = math.sin(angle)
    # Direction across the opening, then rotated toward the interior.
    across_x = frame['ux'] * cos_a + nx * sin_a
    across_z = frame['uz'] * cos_a + nz * sin_a
    thick = 0.04

    def leaf_corner(along_leaf, up, side):
        hx = wall['a']['x'] + frame['ux'] * hinge_along + frame['nx'] * 0
        hz = wall['a']['z'] + frame['uz'] * hinge_along
        x = hx + across_x * along_leaf + nx * side
        z = hz + across_z * along_leaf + nz * side
        return city_to_blender(x, z, up)

    def leaf_box(x0, x1, y0, y1, side0, side1):
        add_prism(
            bm,
            [
                leaf_corner(x0, y0, side0),
                leaf_corner(x1, y0, side0),
                leaf_corner(x1, y0, side1),
                leaf_corner(x0, y0, side1),
                leaf_corner(x0, y1, side0),
                leaf_corner(x1, y1, side0),
                leaf_corner(x1, y1, side1),
                leaf_corner(x0, y1, side1),
            ],
            0,
        )

    stile = 0.09
    half_leaf = thick / 2
    leaf_box(0.02, stile, 0.02, height - jamb - 0.02, -half_leaf, half_leaf)
    leaf_box(leaf_width - stile, leaf_width, 0.02, height - jamb - 0.02, -half_leaf, half_leaf)
    leaf_box(stile, leaf_width - stile, 0.02, 0.18, -half_leaf, half_leaf)
    leaf_box(stile, leaf_width - stile, height * 0.58, height * 0.68, -half_leaf, half_leaf)
    leaf_box(stile, leaf_width - stile, height - jamb - 0.14, height - jamb - 0.02, -half_leaf, half_leaf)
    plank = opening.get('style') == 'plank'
    if plank:
        cursor = stile
        while cursor < leaf_width - stile - 0.02:
            far = min(leaf_width - stile, cursor + 0.11)
            leaf_box(cursor + 0.008, far - 0.004, 0.2, height - jamb - 0.16, -half_leaf, half_leaf)
            cursor = far
    else:
        leaf_box(stile + 0.04, leaf_width - stile - 0.04, 0.24, height * 0.52, half_leaf, half_leaf + 0.014)
    obj = new_object(f"Door.{opening['id']}", bm, [wood])
    if glass is not None and not plank:
        glass_bm = bmesh.new()
        add_prism(
            glass_bm,
            [
                leaf_corner(stile + 0.02, height * 0.7, -0.008),
                leaf_corner(leaf_width - stile - 0.02, height * 0.7, -0.008),
                leaf_corner(leaf_width - stile - 0.02, height * 0.7, 0.008),
                leaf_corner(stile + 0.02, height * 0.7, 0.008),
                leaf_corner(stile + 0.02, height - jamb - 0.16, -0.008),
                leaf_corner(leaf_width - stile - 0.02, height - jamb - 0.16, -0.008),
                leaf_corner(leaf_width - stile - 0.02, height - jamb - 0.16, 0.008),
                leaf_corner(stile + 0.02, height - jamb - 0.16, 0.008),
            ],
            0,
        )
        pane = new_object(f"Door.{opening['id']}.glass", glass_bm, [glass])
        pane.parent = obj
    # Knob as its own mesh parented to the door.
    knob_bm = bmesh.new()
    sphere = bmesh.ops.create_uvsphere(knob_bm, u_segments=10, v_segments=8, radius=0.035)
    knob_at = leaf_corner(leaf_width - 0.12, height * 0.48, thick / 2 + 0.02)
    bmesh.ops.translate(knob_bm, verts=sphere['verts'], vec=knob_at)
    knob = new_object(f"Door.{opening['id']}.knob", knob_bm, [knob_mat])
    knob.parent = obj
    return obj


def build_window(opening, wall, trim, glass):
    frame = wall_frame(wall)
    if frame is None:
        return None
    bm = bmesh.new()
    half = wall['thickness'] / 2 + 0.012
    along0 = opening['along']
    along1 = opening['along'] + opening['width']
    sill = opening['sill']
    top = opening['sill'] + opening['height']
    bar = 0.05
    add_wall_span(bm, wall, frame, along0, along0 + bar, sill, top, half, 0)
    add_wall_span(bm, wall, frame, along1 - bar, along1, sill, top, half, 0)
    add_wall_span(bm, wall, frame, along0, along1, sill, sill + bar, half, 0)
    add_wall_span(bm, wall, frame, along0, along1, top - bar, top, half, 0)
    inner0 = along0 + bar
    inner1 = along1 - bar
    glass_top = top - bar
    glass_bottom = sill + bar
    if opening.get('style') == 'casement':
        mid = (inner0 + inner1) / 2
        add_wall_span(bm, wall, frame, mid - 0.02, mid + 0.02, glass_bottom, glass_top, half, 0)
    else:
        for step in (1, 2):
            bar_at = inner0 + (inner1 - inner0) * step / 3
            add_wall_span(bm, wall, frame, bar_at - 0.012, bar_at + 0.012, glass_bottom, glass_top, half, 0)
            row = glass_bottom + (glass_top - glass_bottom) * step / 3
            add_wall_span(bm, wall, frame, inner0, inner1, row - 0.012, row + 0.012, half, 0)
    # Casing, header, and a sill that stands proud of the clapboard.
    ext = exterior_sign(wall, frame)
    skin = wall['thickness'] / 2
    casing = 0.075
    add_tapered(bm, wall, frame, along0 - casing, along0, sill - 0.02, top + 0.11, ext * (skin + 0.006), ext * (skin + 0.05), ext * (skin + 0.05), 0)
    add_tapered(bm, wall, frame, along1, along1 + casing, sill - 0.02, top + 0.11, ext * (skin + 0.006), ext * (skin + 0.05), ext * (skin + 0.05), 0)
    add_tapered(bm, wall, frame, along0 - casing, along1 + casing, top, top + 0.12, ext * (skin + 0.006), ext * (skin + 0.07), ext * (skin + 0.045), 0)
    add_tapered(bm, wall, frame, along0 - casing - 0.04, along1 + casing + 0.04, sill - 0.045, sill + 0.035, ext * (skin + 0.01), ext * (skin + 0.11), ext * (skin + 0.05), 0)
    add_tapered(bm, wall, frame, along0 - 0.01, along1 + 0.01, sill - 0.14, sill - 0.04, ext * (skin + 0.004), ext * (skin + 0.03), ext * (skin + 0.02), 0)
    glass_bm = bmesh.new()
    add_wall_span(
        glass_bm,
        wall,
        frame,
        along0 + bar,
        along1 - bar,
        sill + bar,
        top - bar,
        0.008,
        0,
    )
    frame_obj = new_object(f"Window.{opening['id']}", bm, [trim])
    glass_obj = new_object(f"Window.{opening['id']}.glass", glass_bm, [glass])
    glass_obj.parent = frame_obj
    return frame_obj


def local_to_city(piece, lx, ly, lz):
    rotation = piece['rotation']
    cos_r = math.cos(rotation)
    sin_r = math.sin(rotation)
    x = piece['position']['x'] + lx * cos_r + lz * sin_r
    z = piece['position']['z'] - lx * sin_r + lz * cos_r
    return city_to_blender(x, z, ly)


def add_local_box(bm, piece, center, size, material_index=0):
    hx, hy, hz = size[0] / 2, size[1] / 2, size[2] / 2
    cx, cy, cz = center
    signs = (
        (-1, -1, -1),
        (1, -1, -1),
        (1, -1, 1),
        (-1, -1, 1),
        (-1, 1, -1),
        (1, 1, -1),
        (1, 1, 1),
        (-1, 1, 1),
    )
    corners = []
    for sx, sy, sz in signs:
        corners.append(local_to_city(piece, cx + sx * hx, cy + sy * hy, cz + sz * hz))
    add_prism(bm, corners, material_index)


def add_soft_form(bm, piece, center, size, material_index):
    existing = {face for face in bm.faces}
    sphere = bmesh.ops.create_uvsphere(bm, u_segments=14, v_segments=10, radius=1.0)
    for vert in sphere['verts']:
        vert.co = local_to_city(
            piece,
            center[0] + vert.co.x * size[0],
            center[1] + vert.co.z * size[2],
            center[2] + vert.co.y * size[1],
        )
    for face in bm.faces:
        if face not in existing:
            face.material_index = material_index


def build_bed(piece, occupied, wood, linen, duvet_mat, coat, skin):
    width = piece['footprint']['width']
    depth = piece['footprint']['depth']
    bm = bmesh.new()
    for lx in (-width * 0.46, width * 0.46):
        for lz, tall in ((-depth * 0.46, 0.92), (depth * 0.46, 0.42)):
            add_local_box(bm, piece, (lx, tall / 2, lz), (0.07, tall, 0.07), 0)
    add_local_box(bm, piece, (0, 0.22, 0), (width * 0.88, 0.08, 0.05), 0)
    add_local_box(bm, piece, (0, 0.22, 0), (0.05, 0.08, depth * 0.84), 0)
    add_local_box(bm, piece, (-width * 0.42, 0.22, 0), (0.05, 0.08, depth * 0.8), 0)
    add_local_box(bm, piece, (width * 0.42, 0.22, 0), (0.05, 0.08, depth * 0.8), 0)
    add_local_box(bm, piece, (0, 0.55, -depth * 0.46), (width * 0.78, 0.42, 0.05), 0)
    add_local_box(bm, piece, (0, 0.36, depth * 0.46), (width * 0.72, 0.22, 0.05), 0)
    add_local_box(bm, piece, (0, 0.34, 0.02), (width - 0.18, 0.14, depth - 0.18), 1)
    add_local_box(bm, piece, (0, 0.44, depth * 0.08), (width - 0.26, 0.07, depth * 0.58), 2)
    add_local_box(bm, piece, (0, 0.48, -depth * 0.16), (width - 0.3, 0.05, 0.14), 2)
    add_soft_form(bm, piece, (-0.32, 0.48, -depth * 0.28), (0.28, 0.16, 0.08), 1)
    add_soft_form(bm, piece, (0.32, 0.48, -depth * 0.28), (0.28, 0.16, 0.08), 1)
    bed = new_object(f"Bed.{piece['id']}", bm, [wood, linen, duvet_mat])
    sleeper_bm = bmesh.new()
    add_local_box(sleeper_bm, piece, (0, 0.52, 0.08), (0.42, 0.16, depth * 0.62), 0)
    add_local_box(sleeper_bm, piece, (0, 0.6, -depth / 2 + 0.42), (0.22, 0.2, 0.24), 1)
    sleeper = new_object(f"Sleeper.{piece['id']}", sleeper_bm, [coat, skin])
    sleeper.parent = bed
    # The build tools hide this until someone is asleep. Keep it in the file either way.
    sleeper.hide_set(False)
    del occupied
    return bed


def build_pantry(piece, items, wood, counter, food_loaf, food_apple):
    width = piece['footprint']['width']
    depth = piece['footprint']['depth']
    bm = bmesh.new()
    add_local_box(bm, piece, (0, 0.46, 0), (width, 0.84, depth), 0)
    add_local_box(bm, piece, (0, 0.06, 0), (width - 0.06, 0.08, depth - 0.04), 0)
    add_local_box(bm, piece, (0, 0.96, 0), (width + 0.06, 0.05, depth + 0.06), 1)
    add_local_box(bm, piece, (-width * 0.22, 0.46, depth / 2), (width * 0.4, 0.72, 0.02), 0)
    add_local_box(bm, piece, (width * 0.22, 0.46, depth / 2), (width * 0.4, 0.72, 0.02), 0)
    pantry = new_object(f"Pantry.{piece['id']}", bm, [wood, counter])
    for index, item in enumerate(items):
        food_bm = bmesh.new()
        apple = 'apple' in item['id']
        if apple:
            sphere = bmesh.ops.create_uvsphere(food_bm, u_segments=12, v_segments=8, radius=0.07)
            for vert in sphere['verts']:
                vert.co = local_to_city(piece, -0.16 + index * 0.18 + vert.co.x, 1.12 + vert.co.z, vert.co.y)
        else:
            add_local_box(food_bm, piece, (-0.16 + index * 0.18, 1.14, 0), (0.16, 0.08 + min(0.12, item['portions'] * 0.015), 0.1), 0)
        food = new_object(f"Food.{piece['id']}.{item['id']}", food_bm, [food_apple if apple else food_loaf])
        food.parent = pantry
    return pantry


def build_room(room, wood):
    bm = bmesh.new()
    polygon = room['polygon']
    verts = [bm.verts.new(city_to_blender(point['x'], point['z'], 0.025)) for point in polygon]
    edges = []
    for index, vert in enumerate(verts):
        edges.append(bm.edges.new((vert, verts[(index + 1) % len(verts)])))
    bmesh.ops.triangle_fill(bm, edges=edges, use_beauty=True)
    extruded = bmesh.ops.extrude_face_region(bm, geom=list(bm.faces))
    extruded_verts = [item for item in extruded['geom'] if isinstance(item, bmesh.types.BMVert)]
    bmesh.ops.translate(bm, verts=extruded_verts, vec=(0.0, 0.0, -0.03))
    inset = bmesh.ops.inset_region(bm, faces=[face for face in bm.faces if face.normal.z > 0.5], thickness=0.08, depth=0.004)
    del inset
    return new_object(f"Room.{room['id']}", bm, [wood])


def add_slope(bm, wall, frame, along0, along1, y0, side0, y1, side1, thick, material_index):
    if along1 - along0 < 0.02:
        return
    sign = 1.0 if thick >= 0 else -1.0
    depth = abs(thick)

    def point(along, up, side):
        return wall_point(wall, frame, along, up, side)

    add_prism(
        bm,
        [
            point(along0, y0, side0),
            point(along1, y0, side0),
            point(along1, y0, side0 + sign * depth),
            point(along0, y0, side0 + sign * depth),
            point(along0, y1, side1),
            point(along1, y1, side1),
            point(along1, y1, side1 + sign * depth),
            point(along0, y1, side1 + sign * depth),
        ],
        material_index,
    )


def add_roof_tile(bm, wall, frame, along0, along1, s0, s1, sign, butt, tip, material, eave, rise, half, slope):
    """One shingle or slate. s0 is the exposed butt, s1 the tucked end toward the ridge."""
    if along1 - along0 < 0.04 or s1 - s0 < 0.025:
        return

    def corner(along, distance, extra):
        t = max(0.0, min(0.985, distance / slope))
        y = eave + rise * t
        side = sign * (half * (1.0 - t) + extra)
        return wall_point(wall, frame, along, y, side)

    add_prism(
        bm,
        [
            corner(along0, s0, 0.0),
            corner(along1, s0, 0.0),
            corner(along1, s0, butt),
            corner(along0, s0, butt),
            corner(along0, s1, 0.0),
            corner(along1, s1, 0.0),
            corner(along1, s1, tip),
            corner(along0, s1, tip),
        ],
        material,
    )


def roof_sides(roof):
    if roof.get('form') == 'shed':
        return (1.0,)
    return (-1.0, 1.0)


def build_covering(roof, suffix, primary, secondary):
    """Separate shingles or slate tiles. Not a stripe per course."""
    wall = {'a': roof['a'], 'b': roof['b']}
    frame = wall_frame(wall)
    if frame is None:
        return None
    bm = bmesh.new()
    eave = float(roof['eave'])
    rise = float(roof['rise'])
    half = float(roof['depth']) / 2
    length = frame['length']
    slope = math.hypot(half, rise)
    if slope < 0.2:
        bm.free()
        return None
    slate = suffix == 'slate'
    exposure = 0.15 if slate else 0.112
    gap = 0.008 if slate else 0.007
    butt = 0.011 if slate else 0.016
    tip = 0.003 if slate else 0.004
    rows = max(1, int(slope / exposure))
    for sign in roof_sides(roof):
        for row in range(rows):
            s0 = row * exposure
            s1 = min(slope * 0.97, s0 + exposure * 0.9)
            base = 0.22 if slate else 0.14
            stagger = base * 0.5 if row % 2 else 0.0
            cursor = -0.02 - stagger
            col = 0
            while cursor < length + 0.02:
                width = (0.2 + ((row * 3 + col * 5) % 6) * 0.03) if slate else (0.132 + ((row + col) % 3) * 0.012)
                add_roof_tile(
                    bm,
                    wall,
                    frame,
                    cursor,
                    cursor + width - gap,
                    s0,
                    s1,
                    sign,
                    butt if sign > 0 else -butt,
                    tip if sign > 0 else -tip,
                    1 if (row + col) % 5 == 0 else 0,
                    eave,
                    rise,
                    half,
                    slope,
                )
                cursor += width
                col += 1
    if not bm.faces:
        bm.free()
        return None
    return new_object(f"Roof.{roof['id']}.{suffix}", bm, [primary, secondary], recalc=False)


def add_eave_drainage(bm, wall, frame, roof, metal):
    """A gutter on the fascia and a downspout from that gutter to the ground."""
    eave = float(roof['eave'])
    half = float(roof['depth']) / 2
    length = frame['length']
    for sign in roof_sides(roof):
        edge = sign * (half + 0.06)
        back = sign * (half + 0.09)
        lip = sign * (half + 0.16)
        add_prism(bm, oriented_corners(wall, frame, -0.04, length + 0.04, eave - 0.22, eave - 0.08, edge, back), metal)
        add_prism(bm, oriented_corners(wall, frame, -0.04, length + 0.04, eave - 0.26, eave - 0.20, edge, lip), metal)
        add_prism(bm, oriented_corners(wall, frame, -0.04, length + 0.04, eave - 0.26, eave - 0.10, back, lip), metal)
        spout0 = 0.28
        add_prism(
            bm,
            oriented_corners(
                wall,
                frame,
                spout0,
                spout0 + 0.08,
                0.0,
                eave - 0.12,
                sign * (half + 0.07),
                sign * (half + 0.15),
            ),
            metal,
        )


def build_roof(roof, shingle, shingle_dark, slate, slate_dark, fascia, wood, metal):
    wall = {'a': roof['a'], 'b': roof['b']}
    frame = wall_frame(wall)
    if frame is None:
        return None
    eave = float(roof['eave'])
    rise = float(roof['rise'])
    half = float(roof['depth']) / 2
    length = frame['length']
    bm = bmesh.new()
    for sign in roof_sides(roof):
        add_prism(
            bm,
            oriented_corners(wall, frame, -0.02, length + 0.02, eave - 0.14, eave + 0.02, sign * half, sign * (half + 0.06)),
            0,
        )
        for along in (0.0, length):
            add_slope(bm, wall, frame, along - 0.02, along + 0.045, eave, sign * half, eave + rise, 0.0, sign * 0.07, 0)
    add_prism(bm, oriented_corners(wall, frame, -0.04, length + 0.04, eave + rise - 0.02, eave + rise + 0.06, -0.1, 0.1), 0)
    if roof.get('chimney'):
        along = length * 0.62
        add_prism(bm, oriented_corners(wall, frame, along, along + 0.42, eave + rise - 0.05, eave + rise + 0.85, 0.15, 0.62), 0)
        add_prism(bm, oriented_corners(wall, frame, along - 0.04, along + 0.46, eave + rise + 0.78, eave + rise + 0.92, 0.1, 0.68), 0)
    # Soffit and rafter tails so the eave is not a flush cap on the wall.
    for sign in roof_sides(roof):
        add_prism(
            bm,
            oriented_corners(wall, frame, -0.06, length + 0.06, eave - 0.2, eave - 0.14, sign * (half - 0.62), sign * (half + 0.02)),
            1,
        )
        tail = 0.18
        while tail < length - 0.08:
            add_prism(
                bm,
                oriented_corners(wall, frame, tail, tail + 0.07, eave - 0.28, eave - 0.12, sign * (half - 0.22), sign * (half + 0.2)),
                1,
            )
            tail += 0.55
    add_eave_drainage(bm, wall, frame, roof, 2)
    root = new_object(f"Roof.{roof['id']}", bm, [fascia, wood, metal], recalc=True)
    for suffix, primary, secondary in (('shingle', shingle, shingle_dark), ('slate', slate, slate_dark)):
        skin = build_covering(roof, suffix, primary, secondary)
        if skin is not None:
            skin.parent = root
    return root


def clear_objects():
    for obj in list(bpy.context.scene.objects):
        bpy.data.objects.remove(obj, do_unlink=True)


def porch_box(bm, origin, ux, uz, ox, oz, along0, along1, out0, out1, y0, y1, material):
    def point(along, out, up):
        return city_to_blender(origin[0] + ux * along + ox * out, origin[1] + uz * along + oz * out, up)

    add_prism(
        bm,
        [
            point(along0, out0, y0),
            point(along1, out0, y0),
            point(along1, out1, y0),
            point(along0, out1, y0),
            point(along0, out0, y1),
            point(along1, out0, y1),
            point(along1, out1, y1),
            point(along0, out1, y1),
        ],
        material,
    )


def build_cottage_porch(layout, mats):
    """A covered stoop in front of the cottage door. The stone house does not get one."""
    door = next((item for item in layout['openings'] if item['id'] == 'front-door'), None)
    if door is None:
        return None
    wall = next(item for item in layout['walls'] if item['id'] == door['wallId'])
    frame = wall_frame(wall)
    if frame is None:
        return None
    ext = exterior_sign(wall, frame)
    along = door['along'] + door['width'] / 2
    origin = (
        wall['a']['x'] + frame['ux'] * along,
        wall['a']['z'] + frame['uz'] * along,
    )
    ux, uz = frame['ux'], frame['uz']
    ox, oz = frame['nx'] * ext, frame['nz'] * ext
    bm = bmesh.new()
    # Deck boards.
    board = -1.55
    while board < 1.55:
        porch_box(bm, origin, ux, uz, ox, oz, board, min(1.55, board + 0.16), 0.18, 1.55, 0.1, 0.2, 0)
        board += 0.2
    for side in (-1.48, 1.48):
        for out in (0.32, 1.38):
            porch_box(bm, origin, ux, uz, ox, oz, side - 0.06, side + 0.06, out - 0.06, out + 0.06, 0.0, 2.22, 1)
    porch_box(bm, origin, ux, uz, ox, oz, -1.6, 1.6, 0.24, 0.4, 2.08, 2.2, 1)
    porch_box(bm, origin, ux, uz, ox, oz, -1.6, 1.6, 1.28, 1.46, 2.08, 2.2, 1)
    porch_box(bm, origin, ux, uz, ox, oz, -1.54, -1.42, 0.32, 1.38, 0.92, 1.0, 1)
    porch_box(bm, origin, ux, uz, ox, oz, 1.42, 1.54, 0.32, 1.38, 0.92, 1.0, 1)
    # Two steps down to the sidewalk.
    porch_box(bm, origin, ux, uz, ox, oz, -0.55, 0.55, 1.5, 1.88, 0.0, 0.1, 0)
    porch_box(bm, origin, ux, uz, ox, oz, -0.55, 0.55, 1.84, 2.18, 0.0, 0.05, 0)
    deck = new_object('Porch.front', bm, [mats['floor'], mats['wood']], recalc=True)

    roof_bm = bmesh.new()
    # Shed roof, high against the wall and lower at the street, with its own shingles.
    courses = 8
    for index in range(courses):
        t0 = index / courses
        t1 = (index + 0.82) / courses
        out0 = 0.05 + 1.75 * t0
        out1 = 0.05 + 1.75 * t1
        y0 = 2.48 - 0.34 * t0
        y1 = 2.48 - 0.34 * t1
        porch_box(roof_bm, origin, ux, uz, ox, oz, -1.85, 1.85, out0, out1, y0, y0 + 0.045, index % 5 == 0)
        # The next course sits a little higher at its butt.
        del y1
    for side in (-1.7, -0.85, 0.0, 0.85, 1.7):
        porch_box(roof_bm, origin, ux, uz, ox, oz, side - 0.035, side + 0.035, 0.15, 1.85, 2.12, 2.28, 0)
    roof = new_object('Porch.front.roof', roof_bm, [mats['shingle'], mats['shingle_dark']], recalc=True)
    roof.parent = deck
    return deck


def add_body_part(parent, name, kind, center, size, material, tilt=0.0):
    """A limb or a head in Blender Z-up space. glTF turns that into Y-up."""
    bm = bmesh.new()
    if kind == 'sphere':
        bmesh.ops.create_uvsphere(bm, u_segments=16, v_segments=12, radius=1.0)
        coords = [(vert.co.x * size[0], vert.co.y * size[1], vert.co.z * size[2]) for vert in bm.verts]
    else:
        bmesh.ops.create_cone(bm, cap_ends=True, segments=12, radius1=size[0], radius2=size[1], depth=size[2])
        coords = [(vert.co.x, vert.co.y, vert.co.z) for vert in bm.verts]
    cosine = math.cos(tilt)
    sine = math.sin(tilt)
    for vert, (x, y, z) in zip(bm.verts, coords):
        vert.co.x = x * cosine - z * sine + center[0]
        vert.co.y = y + center[1]
        vert.co.z = x * sine + z * cosine + center[2]
    part = new_object(name, bm, [material], recalc=True)
    part.parent = parent
    return part


def build_resident(skin, coat, hair, trousers, shoe):
    """A standing resident. Not a capsule: separate head, torso, arms, legs, and feet."""
    # Blender +Y is city -Z. The nose points at -Y, which is city +Z, toward the house.
    torso = add_body_part(None, 'Person.resident', 'sphere', (0.0, 0.0, 1.12), (0.2, 0.13, 0.28), coat)
    add_body_part(torso, 'Person.resident.hips', 'sphere', (0.0, 0.0, 0.82), (0.16, 0.12, 0.12), trousers)
    add_body_part(torso, 'Person.resident.head', 'sphere', (0.0, -0.01, 1.52), (0.12, 0.13, 0.14), skin)
    add_body_part(torso, 'Person.resident.hair', 'sphere', (0.0, 0.01, 1.6), (0.125, 0.13, 0.08), hair)
    add_body_part(torso, 'Person.resident.nose', 'sphere', (0.0, -0.12, 1.5), (0.025, 0.04, 0.03), skin)
    for side, name in ((-1.0, 'left'), (1.0, 'right')):
        add_body_part(torso, f'Person.resident.leg.{name}', 'limb', (side * 0.08, 0.0, 0.46), (0.055, 0.045, 0.62), trousers)
        add_body_part(torso, f'Person.resident.foot.{name}', 'sphere', (side * 0.08, -0.05, 0.07), (0.055, 0.1, 0.04), shoe)
        add_body_part(torso, f'Person.resident.arm.{name}', 'limb', (side * 0.28, -0.04, 1.08), (0.045, 0.04, 0.46), coat, side * 0.45)
        add_body_part(torso, f'Person.resident.hand.{name}', 'sphere', (side * 0.38, -0.06, 0.84), (0.04, 0.035, 0.045), skin)
    return torso


def build_front_path(layout, mats):
    """Pavers from the cottage steps to the lane. The stone house has no path."""
    door = next((item for item in layout['openings'] if item['id'] == 'front-door'), None)
    if door is None:
        return None
    wall = next(item for item in layout['walls'] if item['id'] == door['wallId'])
    frame = wall_frame(wall)
    if frame is None:
        return None
    ext = exterior_sign(wall, frame)
    along = door['along'] + door['width'] / 2
    origin = (
        wall['a']['x'] + frame['ux'] * along,
        wall['a']['z'] + frame['uz'] * along,
    )
    ux, uz = frame['ux'], frame['uz']
    ox, oz = frame['nx'] * ext, frame['nz'] * ext
    bm = bmesh.new()
    row = 0
    out = 2.08
    while out < 4.85:
        stagger = 0.16 if row % 2 else 0.0
        cursor = -0.5 + stagger
        while cursor < 0.48:
            wide = 0.3
            porch_box(
                bm,
                origin,
                ux,
                uz,
                ox,
                oz,
                cursor,
                min(0.52, cursor + wide),
                out,
                out + 0.26,
                0.0,
                0.045,
                row % 3 == 0,
            )
            cursor += wide + 0.035
        out += 0.32
        row += 1
    return new_object('Path.front', bm, [mats['ashlar'], mats['ashlar_dark']], recalc=True)


def build_yard(layout, mats):
    """A lawn inside the picket fence. Open at the gate, so it is not another room."""
    fences = [wall for wall in layout['walls'] if str(wall['id']).startswith('yard')]
    if len(fences) < 3:
        return None
    xs = [point['x'] for wall in fences for point in (wall['a'], wall['b'])]
    zs = [point['z'] for wall in fences for point in (wall['a'], wall['b'])]
    pad = 0.18
    x0, x1 = min(xs) + pad, max(xs) - pad
    z0, z1 = min(zs) + pad, max(zs) - pad
    bm = bmesh.new()
    add_prism(
        bm,
        [
            city_to_blender(x0, z0, 0.012),
            city_to_blender(x1, z0, 0.012),
            city_to_blender(x1, z1, 0.012),
            city_to_blender(x0, z1, 0.012),
            city_to_blender(x0, z0, 0.028),
            city_to_blender(x1, z0, 0.028),
            city_to_blender(x1, z1, 0.028),
            city_to_blender(x0, z1, 0.028),
        ],
        0,
    )
    return new_object('Yard.lawn', bm, [mats['lawn']], recalc=True)


def build_rug(mats):
    """A bordered rug on the boards, in front of the bed."""
    bm = bmesh.new()
    x0, x1 = -1.2, 1.25
    z0, z1 = -0.05, 1.45
    add_city_box(bm, x0, x1, z0, z1, 0.046, 0.058, 1)
    add_city_box(bm, x0 + 0.1, x1 - 0.1, z0 + 0.1, z1 - 0.1, 0.056, 0.07, 0)
    return new_object('Rug.hearth', bm, [mats['rug'], mats['rug_border']], recalc=True)


def build_lamp(mats):
    """A floor lamp beside the bed. The shade is a mesh, not a light primitive."""
    x, z = 1.15, 1.65
    bm = bmesh.new()
    add_city_box(bm, x - 0.16, x + 0.16, z - 0.16, z + 0.16, 0.05, 0.09, 0)
    add_city_box(bm, x - 0.08, x + 0.08, z - 0.08, z + 0.08, 0.09, 0.14, 0)
    add_city_box(bm, x - 0.022, x + 0.022, z - 0.022, z + 0.022, 0.14, 1.28, 0)
    lamp = new_object('Lamp.bedroom', bm, [mats['wood']], recalc=True)
    shade_bm = bmesh.new()
    bmesh.ops.create_cone(shade_bm, cap_ends=True, segments=16, radius1=0.22, radius2=0.13, depth=0.26)
    for vert in shade_bm.verts:
        vert.co.x += x
        vert.co.y -= z
        vert.co.z += 1.42
    shade = new_object('Lamp.bedroom.shade', shade_bm, [mats['shade']], recalc=True)
    shade.parent = lamp
    return lamp


def build_layout(layout, mats):
    walls = {wall['id']: wall for wall in layout['walls']}
    for wall in layout['walls']:
        build_wall(
            wall,
            layout['openings'],
            mats['plaster'],
            mats['trim'],
            mats['siding'],
            mats['stone'],
            mats['rail'],
            mats['ashlar'],
            mats['mortar'],
            mats['siding_shade'],
            mats['ashlar_dark'],
            mats['timber'],
            mats['brick'],
            mats['brick_dark'],
        )
    for opening in layout['openings']:
        wall = walls[opening['wallId']]
        if opening['kind'] == 'door':
            build_door(opening, wall, mats['door_wood'], mats['knob'], mats['glass'])
        else:
            build_window(opening, wall, mats['trim'], mats['glass'])
    for room in layout['rooms']:
        build_room(room, mats['floor'])
    for piece in layout['furniture']:
        if piece['kind'] == 'bed':
            occupied = bool(layout.get('beds', {}).get(piece['id'], {}).get('occupantId'))
            build_bed(piece, occupied, mats['wood'], mats['linen'], mats['duvet'], mats['coat'], mats['skin'])
        elif piece['kind'] == 'seat':
            build_seat(piece, mats['wood'], mats['linen'])
        elif piece['kind'] == 'table':
            build_table(piece, mats['wood'], mats['linen'], mats['ceramic'])
        elif piece['kind'] == 'food_storage':
            items = layout.get('storage', {}).get(piece['id'], {}).get('items', [])
            build_pantry(piece, items, mats['wood'], mats['counter'], mats['loaf'], mats['apple'])
    for stair in layout.get('stairs', []):
        if stair.get('form') == 'return':
            build_return_stair(stair, mats['tread'], mats['trim'], mats['door_wood'])
        else:
            build_stair(stair, mats['tread'], mats['trim'], mats['door_wood'])
    for roof in layout.get('roofs', []):
        build_roof(roof, mats['shingle'], mats['shingle_dark'], mats['slate'], mats['slate_dark'], mats['fascia'], mats['wood'], mats['gutter'])
    build_cottage_porch(layout, mats)
    build_front_path(layout, mats)
    build_yard(layout, mats)
    if layout.get('id') == 'ellison-house':
        build_upstairs(layout, mats)
    if any(piece['id'] == 'bed' for piece in layout['furniture']):
        build_rug(mats)
        build_lamp(mats)


def export_named(path):
    for obj in list(bpy.context.scene.objects):
        obj.hide_set(False)
        obj.select_set(True)
    bpy.ops.export_scene.gltf(filepath=path, export_format='GLB', export_yup=True, export_apply=True)
    print(f'exported {path}')


def export_glb(path, objects=None):
    if objects is None:
        bpy.ops.export_scene.gltf(filepath=path, export_format='GLB', export_yup=True, export_apply=True)
        return
    for obj in bpy.context.scene.objects:
        obj.hide_set(obj not in objects and (obj.parent not in objects if obj.parent else True))
    # Export only the requested roots and their children by selection.
    for obj in bpy.context.scene.objects:
        obj.select_set(False)
    for obj in objects:
        obj.hide_set(False)
        obj.select_set(True)
        for child in obj.children_recursive:
            child.hide_set(False)
            child.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.export_scene.gltf(
        filepath=path,
        export_format='GLB',
        export_yup=True,
        export_apply=True,
        use_selection=True,
    )


def main():
    layout_path, out_dir = argv_after_double_dash()
    with open(layout_path, 'r', encoding='utf-8') as handle:
        layout = json.load(handle)
    os.makedirs(out_dir, exist_ok=True)
    reset_scene()
    plaster = principled('Plaster', (0.953, 0.902, 0.831), 0.86)
    trim = principled('Trim', (0.62, 0.46, 0.32), 0.5)
    wood = principled('Wood', (0.482, 0.318, 0.200), 0.55)
    door_wood = principled('DoorWood', (0.420, 0.275, 0.188), 0.48)
    linen = principled('Linen', (0.957, 0.941, 0.910), 0.9)
    duvet = principled('Duvet', (0.247, 0.435, 0.541), 0.88)
    coat = principled('Coat', (0.208, 0.373, 0.478), 0.75)
    skin = principled('Skin', (0.910, 0.722, 0.604), 0.6)
    glass = principled('Glass', (0.62, 0.78, 0.82), 0.06, alpha=0.22)
    counter = principled('Counter', (0.302, 0.263, 0.235), 0.4)
    loaf = principled('Loaf', (0.784, 0.588, 0.290), 0.7)
    apple = principled('Apple', (0.494, 0.639, 0.267), 0.45)
    floor = principled('Floor', (0.788, 0.573, 0.384), 0.62)
    oak_dark = principled('OakDark', (0.55, 0.36, 0.20), 0.58)
    tile = principled('Tile', (0.77, 0.45, 0.34), 0.42)
    grout = principled('Grout', (0.82, 0.78, 0.72), 0.9)
    painted = principled('PaintedFloor', (0.89, 0.82, 0.70), 0.55)
    paint_line = principled('PaintLine', (0.75, 0.66, 0.52), 0.6)
    siding = principled('Siding', (0.93, 0.88, 0.78), 0.72)
    siding_shade = principled('SidingShade', (0.84, 0.76, 0.64), 0.76)
    stone = principled('Stone', (0.62, 0.56, 0.50), 0.92)
    ashlar = principled('Ashlar', (0.72, 0.70, 0.66), 0.86)
    ashlar_dark = principled('AshlarDark', (0.52, 0.50, 0.47), 0.9)
    mortar = principled('Mortar', (0.84, 0.80, 0.74), 0.95)
    rail = principled('Rail', (0.98, 0.95, 0.91), 0.48)
    shingle = principled('Shingle', (0.62, 0.36, 0.22), 0.7)
    shingle_dark = principled('ShingleDark', (0.38, 0.20, 0.12), 0.78)
    slate = principled('Slate', (0.55, 0.62, 0.66), 0.48)
    slate_dark = principled('SlateDark', (0.34, 0.40, 0.46), 0.58)
    timber = principled('Timber', (0.28, 0.16, 0.09), 0.62)
    brick = principled('Brick', (0.62, 0.28, 0.18), 0.78)
    brick_dark = principled('BrickDark', (0.40, 0.16, 0.11), 0.82)
    fascia = principled('Fascia', (0.93, 0.90, 0.84), 0.5)
    gutter = principled('Gutter', (0.45, 0.48, 0.50), 0.35)
    gutter.node_tree.nodes.get('Principled BSDF').inputs['Metallic'].default_value = 0.72
    hair = principled('Hair', (0.22, 0.14, 0.09), 0.7)
    trousers = principled('Trousers', (0.28, 0.33, 0.40), 0.8)
    shoe = principled('Shoe', (0.18, 0.14, 0.12), 0.6)
    lawn = principled('Lawn', (0.36, 0.55, 0.26), 0.95)
    ceramic = principled('Ceramic', (0.93, 0.91, 0.86), 0.32)
    rug = principled('Rug', (0.62, 0.30, 0.22), 0.92)
    rug_border = principled('RugBorder', (0.91, 0.84, 0.68), 0.88)
    shade = principled('LampShade', (0.98, 0.89, 0.70), 0.55)
    shade_bsdf = shade.node_tree.nodes.get('Principled BSDF')
    for key in ('Emission Color', 'Emission'):
        if key in shade_bsdf.inputs:
            shade_bsdf.inputs[key].default_value = (1.0, 0.78, 0.42, 1.0)
            break
    if 'Emission Strength' in shade_bsdf.inputs:
        shade_bsdf.inputs['Emission Strength'].default_value = 4.0
    tread = principled('Tread', (0.68, 0.49, 0.30), 0.5)
    knob = principled('Knob', (0.75, 0.62, 0.28), 0.28)
    knob.node_tree.nodes.get('Principled BSDF').inputs['Metallic'].default_value = 0.85

    mats = {
        'plaster': plaster,
        'trim': trim,
        'wood': wood,
        'door_wood': door_wood,
        'linen': linen,
        'duvet': duvet,
        'coat': coat,
        'skin': skin,
        'glass': glass,
        'counter': counter,
        'loaf': loaf,
        'apple': apple,
        'floor': floor,
        'oak_dark': oak_dark,
        'tile': tile,
        'grout': grout,
        'painted': painted,
        'paint_line': paint_line,
        'siding': siding,
        'siding_shade': siding_shade,
        'stone': stone,
        'ashlar': ashlar,
        'ashlar_dark': ashlar_dark,
        'mortar': mortar,
        'rail': rail,
        'shingle': shingle,
        'shingle_dark': shingle_dark,
        'slate': slate,
        'slate_dark': slate_dark,
        'timber': timber,
        'brick': brick,
        'brick_dark': brick_dark,
        'fascia': fascia,
        'gutter': gutter,
        'hair': hair,
        'trousers': trousers,
        'shoe': shoe,
        'tread': tread,
        'knob': knob,
        'lawn': lawn,
        'ceramic': ceramic,
        'rug': rug,
        'rug_border': rug_border,
        'shade': shade,
    }
    build_layout(layout, mats)
    export_named(os.path.join(out_dir, f"{layout['id']}.glb"))
    neighbor = layout.get('neighbor')
    if neighbor:
        clear_objects()
        build_layout(neighbor, mats)
        export_named(os.path.join(out_dir, f"{neighbor['id']}.glb"))
    for house in layout.get('lane') or []:
        clear_objects()
        build_layout(house, mats)
        export_named(os.path.join(out_dir, f"{house['id']}.glb"))
    clear_objects()
    export_unit_kits(out_dir, mats)


def add_city_box(bm, x0, x1, z0, z1, y0, y1, material_index=0):
    xa, xb = (x0, x1) if x0 <= x1 else (x1, x0)
    za, zb = (z0, z1) if z0 <= z1 else (z1, z0)
    ya, yb = (y0, y1) if y0 <= y1 else (y1, y0)
    add_prism(
        bm,
        [
            city_to_blender(xa, za, ya),
            city_to_blender(xb, za, ya),
            city_to_blender(xb, zb, ya),
            city_to_blender(xa, zb, ya),
            city_to_blender(xa, za, yb),
            city_to_blender(xb, za, yb),
            city_to_blender(xb, zb, yb),
            city_to_blender(xa, zb, yb),
        ],
        material_index,
    )


def build_floor_module(name, kind, primary, secondary):
    """A 0.5 m square centered on the origin. The build tools tile these into rooms."""
    bm = bmesh.new()
    half = 0.25
    if kind == 'tile':
        add_city_box(bm, -half, half, -half, half, 0.0, 0.012, 1)
        for ix in (-1, 1):
            for iz in (-1, 1):
                add_city_box(bm, ix * 0.02, ix * 0.22, iz * 0.02, iz * 0.22, 0.012, 0.03, 0)
    elif kind == 'brick':
        add_city_box(bm, -half, half, -half, half, 0.0, 0.01, 1)
        row_h = 0.055
        brick_w = 0.11
        z = -half + 0.008
        row = 0
        while z < half - 0.02:
            x = -half + (0.05 if row % 2 else 0.008)
            while x < half - 0.02:
                far = min(half - 0.006, x + brick_w)
                add_city_box(bm, x, far, z, min(half - 0.006, z + row_h), 0.01, 0.028, 0)
                x = far + 0.008
            z += row_h + 0.008
            row += 1
    else:
        # Separate boards with a seam in the joint, not a light stripe beside a dark one.
        add_city_box(bm, -half, half, -half, half, 0.0, 0.012, 1)
        board = 0.1
        gap = 0.016
        z = -half + 0.008
        index = 0
        while z < half - 0.02:
            far = min(half - 0.006, z + board)
            joint = -0.06 + (index % 3) * 0.07
            if joint > -half + 0.08 and joint < far - 0.08:
                add_city_box(bm, -half + 0.006, joint - 0.006, z, far, 0.012, 0.03, 0)
                add_city_box(bm, joint + 0.006, half - 0.006, z, far, 0.012, 0.03, 0)
            else:
                add_city_box(bm, -half + 0.006, half - 0.006, z, far, 0.012, 0.03, 0)
            z = far + gap
            index += 1
    return new_object(name, bm, [primary, secondary], recalc=True)


def build_stair(stair, tread, riser, rail):
    """Each step is a solid block down to the floor, so the flight is not hanging in the air."""
    piece = {'position': stair['position'], 'rotation': stair['rotation']}
    run = stair['run']
    width = stair['width']
    rise = stair['rise']
    steps = int(stair['steps'])
    td = run / steps
    th = rise / steps
    bm = bmesh.new()
    for index in range(steps):
        y1 = (index + 1) * th
        x = -run / 2 + td * index + td / 2
        add_local_box(bm, piece, (x, y1 / 2, 0), (td - 0.008, y1, width * 0.82), 1)
        add_local_box(bm, piece, (x + 0.012, y1 - 0.016, 0), (td + 0.02, 0.032, width * 0.92), 0)
    z_rail = width / 2 + 0.02
    x_start = -run / 2
    x_end = run / 2
    slope = rise / run
    add_local_box(bm, piece, (x_start + 0.03, 0.48, z_rail), (0.07, 0.96, 0.07), 2)
    add_local_box(bm, piece, (x_end - 0.03, rise + 0.48, z_rail), (0.07, 0.96, 0.07), 2)
    add_sloped_rail(bm, piece, x_start, 0.92, x_end, rise + 0.92, z_rail, 2)
    add_sloped_rail(bm, piece, x_start, 0.46, x_end, rise + 0.46, z_rail, 2)
    for index in range(steps):
        y1 = (index + 1) * th
        x = x_start + td * index + td / 2
        rail_y = 0.92 + slope * (x - x_start)
        add_local_box(bm, piece, (x, (y1 + rail_y) / 2, z_rail), (0.035, rail_y - y1, 0.035), 2)
    return new_object(f"Stair.{stair['id']}", bm, [tread, riser, rail])


def build_return_stair(stair, tread, riser, rail):
    """A short flight, a landing, and a second flight turned toward local +Z."""
    piece = {'position': stair['position'], 'rotation': stair['rotation']}
    run = float(stair['run'])
    width = float(stair['width'])
    rise = float(stair['rise'])
    steps = 4
    flight = run * 0.46
    flight_w = min(width * 0.42, 0.78)
    td = flight / steps
    th = (rise / 2) / steps
    bm = bmesh.new()
    z_flight = -width * 0.22
    for index in range(steps):
        y1 = (index + 1) * th
        x = -run / 2 + td * index + td / 2
        add_local_box(bm, piece, (x, y1 / 2, z_flight), (td - 0.008, y1, flight_w * 0.86), 1)
        add_local_box(bm, piece, (x + 0.008, y1 - 0.016, z_flight), (td + 0.012, 0.03, flight_w), 0)
    add_local_box(bm, piece, (run * 0.08, rise / 2 - 0.04, width * 0.02), (run * 0.42, 0.08, width * 0.46), 0)
    x_turn = run * 0.18
    for index in range(steps):
        y1 = rise / 2 + (index + 1) * th
        z = width * 0.02 + td * index + td / 2
        add_local_box(bm, piece, (x_turn, (rise / 2 + y1) / 2, z), (flight_w * 0.86, y1 - rise / 2, td - 0.008), 1)
        add_local_box(bm, piece, (x_turn, y1 - 0.016, z + 0.008), (flight_w, 0.03, td + 0.012), 0)
    rail_z = z_flight - flight_w / 2 - 0.02
    add_local_box(bm, piece, (-run / 2 + 0.04, 0.46, rail_z), (0.06, 0.92, 0.06), 2)
    add_local_box(bm, piece, (-run / 2 + flight, rise / 2 + 0.46, rail_z), (0.06, 0.92, 0.06), 2)
    add_sloped_rail(bm, piece, -run / 2, 0.9, -run / 2 + flight, rise / 2 + 0.9, rail_z, 2)
    rail_x = x_turn + flight_w / 2 + 0.02
    add_local_box(bm, piece, (rail_x, rise / 2 + 0.46, width * 0.02), (0.06, 0.92, 0.06), 2)
    for index in range(steps):
        z = width * 0.02 + td * index + td / 2
        y_top = rise / 2 + 0.9 + ((rise / 2) / flight) * (z - width * 0.02)
        y_step = rise / 2 + (index + 1) * th
        add_local_box(bm, piece, (rail_x, y_top, z), (0.04, 0.04, td * 0.85), 2)
        add_local_box(bm, piece, (rail_x, (y_step + y_top) / 2, z), (0.03, max(0.2, y_top - y_step), 0.03), 2)
    return new_object(f"Stair.{stair['id']}", bm, [tread, riser, rail])


def add_sloped_rail(bm, piece, x0, y0, x1, y1, z, material):
    """One rail that follows the flight, so the handrail is a single run."""
    dx, dy = x1 - x0, y1 - y0
    length = math.hypot(dx, dy)
    if length < 0.05:
        return
    tx, ty = dx / length, dy / length
    px, py = -ty, tx
    half_l = length / 2
    half_n = 0.02
    half_z = 0.02
    mx, my = (x0 + x1) / 2, (y0 + y1) / 2

    def point(along, normal, zoff):
        return local_to_city(
            piece,
            mx + tx * along + px * normal,
            my + ty * along + py * normal,
            z + zoff,
        )

    signs = (
        (-1, -1, -1),
        (1, -1, -1),
        (1, 1, -1),
        (-1, 1, -1),
        (-1, -1, 1),
        (1, -1, 1),
        (1, 1, 1),
        (-1, 1, 1),
    )
    add_prism(bm, [point(sx * half_l, sy * half_n, sz * half_z) for sx, sy, sz in signs], material)


def build_upstairs(layout, mats):
    """A closed room at the top of the cottage stair: floor, walls, a bed, and a window."""
    stair = next((item for item in layout.get('stairs', []) if item['id'] == 'hall-stair'), None)
    if stair is None:
        return None
    floor_y = float(stair['rise'])
    px = float(stair['position']['x'])
    pz = float(stair['position']['z'])
    run = float(stair['run'])
    width = float(stair['width'])
    x0, x1 = -3.78, 3.78
    z0, z1 = 0.48, 2.78
    well_x0 = px - run / 2 + 0.12
    well_x1 = px + run / 2 - 0.42
    well_z0 = pz - width / 2 - 0.02
    well_z1 = pz + width / 2 + 0.02

    floor_bm = bmesh.new()
    spans = (
        (x0, well_x0, z0, z1),
        (well_x1, x1, well_z0, well_z1),
        (x0, x1, well_z1, z1),
        (x0, x1, z0, well_z0),
    )
    for left, right, near, far in spans:
        add_city_box(floor_bm, left, right, near, far, floor_y - 0.08, floor_y - 0.02, 1)
        cursor = near + 0.04
        while cursor < far - 0.03:
            add_city_box(floor_bm, left + 0.04, right - 0.04, cursor, min(far - 0.02, cursor + 0.075), floor_y - 0.02, floor_y + 0.016, 0)
            cursor += 0.12
    new_object('Floor.upstairs', floor_bm, [mats['oak_dark'], mats['shingle_dark']], recalc=True)

    wall_bm = bmesh.new()
    wall_top = floor_y + 1.85
    win_x0, win_x1 = -1.55, 1.35
    win_y0, win_y1 = floor_y + 0.32, floor_y + 1.42
    south_near, south_far = 0.28, 0.4
    add_city_box(wall_bm, x0, x1, south_near, south_far, floor_y, win_y0, 0)
    add_city_box(wall_bm, win_x0, win_x1, south_near, south_far, win_y1, wall_top, 0)
    add_city_box(wall_bm, x0, win_x0, south_near, south_far, win_y0, wall_top, 0)
    add_city_box(wall_bm, win_x1, x1, south_near, south_far, win_y0, floor_y + 0.55, 0)
    # A return on the west so the room has a corner, and a short wall beside the stair.
    add_city_box(wall_bm, x0, x0 + 0.12, z0, z1, floor_y, wall_top, 0)
    new_object('Upstairs.wall', wall_bm, [mats['plaster']], recalc=True)

    trim_bm = bmesh.new()
    add_city_box(trim_bm, win_x0 - 0.06, win_x0, south_near - 0.04, south_far + 0.02, win_y0 - 0.04, win_y1 + 0.06, 0)
    add_city_box(trim_bm, win_x1, win_x1 + 0.06, south_near - 0.04, south_far + 0.02, win_y0 - 0.04, win_y1 + 0.06, 0)
    add_city_box(trim_bm, win_x0 - 0.06, win_x1 + 0.06, south_near - 0.04, south_far + 0.02, win_y1, win_y1 + 0.08, 0)
    add_city_box(trim_bm, win_x0 - 0.08, win_x1 + 0.08, south_near - 0.06, south_far + 0.03, win_y0 - 0.06, win_y0 + 0.03, 0)
    glass_bm = bmesh.new()
    add_city_box(glass_bm, win_x0 + 0.02, win_x1 - 0.02, 0.33, 0.35, win_y0 + 0.02, win_y1 - 0.02, 0)
    for bar in (win_x0 + (win_x1 - win_x0) / 3, win_x0 + 2 * (win_x1 - win_x0) / 3):
        add_city_box(trim_bm, bar - 0.015, bar + 0.015, south_near - 0.02, south_far + 0.01, win_y0, win_y1, 0)
    frame = new_object('Upstairs.window', trim_bm, [mats['trim']], recalc=True)
    glass = new_object('Upstairs.window.glass', glass_bm, [mats['glass']], recalc=True)
    glass.parent = frame

    bed_bm = bmesh.new()
    bx, bz = 0.05, 1.72
    add_city_box(bed_bm, bx - 0.62, bx + 0.62, bz - 0.48, bz + 0.48, floor_y, floor_y + 0.28, 0)
    add_city_box(bed_bm, bx - 0.58, bx + 0.58, bz - 0.42, bz + 0.18, floor_y + 0.28, floor_y + 0.4, 1)
    add_city_box(bed_bm, bx - 0.62, bx + 0.62, bz + 0.34, bz + 0.5, floor_y + 0.28, floor_y + 0.72, 0)
    add_city_box(bed_bm, bx - 0.28, bx - 0.02, bz + 0.22, bz + 0.4, floor_y + 0.4, floor_y + 0.52, 2)
    add_city_box(bed_bm, bx + 0.04, bx + 0.3, bz + 0.22, bz + 0.4, floor_y + 0.4, floor_y + 0.52, 2)
    new_object('Upstairs.bed', bed_bm, [mats['door_wood'], mats['duvet'], mats['linen']], recalc=True)

    rail_bm = bmesh.new()
    rail_top = floor_y + 0.92
    rail_z = pz + width / 2 + 0.02
    end_x = px + run / 2

    def rail_axis(xa, za, xb, zb, y):
        if abs(xa - xb) >= abs(za - zb):
            add_city_box(rail_bm, min(xa, xb), max(xa, xb), za - 0.02, za + 0.02, y - 0.02, y + 0.02, 0)
        else:
            add_city_box(rail_bm, xa - 0.02, xa + 0.02, min(za, zb), max(za, zb), y - 0.02, y + 0.02, 0)

    for height in (rail_top, floor_y + 0.46):
        rail_axis(end_x, rail_z, well_x0, rail_z, height)
        rail_axis(well_x0, rail_z, well_x0, well_z0, height)
        rail_axis(well_x0, well_z0, well_x1, well_z0, height)
    for lx, lz in ((end_x, rail_z), (well_x0, rail_z), (well_x0, well_z0), (well_x1, well_z0)):
        add_city_box(rail_bm, lx - 0.035, lx + 0.035, lz - 0.035, lz + 0.035, floor_y, rail_top + 0.04, 0)
    new_object('Upstairs.rail', rail_bm, [mats['door_wood']], recalc=True)
    return frame


def build_seat(piece, wood, linen):
    width = piece['footprint']['width']
    depth = piece['footprint']['depth']
    bm = bmesh.new()
    for lx in (-width * 0.36, width * 0.36):
        add_local_box(bm, piece, (lx, 0.58, -depth * 0.36), (0.04, 1.1, 0.04), 0)
        add_local_box(bm, piece, (lx, 0.22, depth * 0.36), (0.04, 0.44, 0.04), 0)
    add_local_box(bm, piece, (0, 0.46, 0.02), (width * 0.92, 0.06, depth * 0.88), 1)
    add_local_box(bm, piece, (0, 1.08, -depth * 0.36), (width * 0.78, 0.04, 0.04), 0)
    for lx in (-width * 0.2, 0.0, width * 0.2):
        add_local_box(bm, piece, (lx, 0.78, -depth * 0.34), (0.03, 0.42, 0.02), 0)
    return new_object(f"Seat.{piece['id']}", bm, [wood, linen])


def build_table(piece, wood, linen, ceramic):
    width = piece['footprint']['width']
    depth = piece['footprint']['depth']
    bm = bmesh.new()
    add_local_box(bm, piece, (0, 0.74, 0), (width, 0.05, depth), 0)
    add_local_box(bm, piece, (0, 0.68, 0), (width * 0.84, 0.06, depth * 0.72), 0)
    add_local_box(bm, piece, (0, 0.32, 0), (width * 0.62, 0.035, 0.035), 0)
    add_local_box(bm, piece, (0, 0.32, 0), (0.035, 0.035, depth * 0.5), 0)
    for lx in (-width * 0.38, width * 0.38):
        for lz in (-depth * 0.32, depth * 0.32):
            add_local_box(bm, piece, (lx, 0.36, lz), (0.055, 0.7, 0.055), 0)
    add_local_box(bm, piece, (0, 0.775, 0), (width * 0.72, 0.012, depth * 0.42), 1)
    add_soft_form(bm, piece, (width * 0.18, 0.84, 0), (0.11, 0.11, 0.06), 2)
    return new_object(f"Table.{piece['id']}", bm, [wood, linen, ceramic])


def export_unit_kits(out_dir, mats):
    """Origin-aligned pieces the build tools scale and place for edits that are not in the baked house."""
    wall = {
        'id': 'kit',
        'a': {'x': 0.0, 'z': 0.0},
        'b': {'x': 1.0, 'z': 0.0},
        'thickness': 0.22,
        'height': 2.4,
    }
    wall_obj = build_wall(
        wall,
        [],
        mats['plaster'],
        mats['trim'],
        mats['siding'],
        mats['stone'],
        mats['rail'],
        mats['ashlar'],
        mats['mortar'],
        mats['siding_shade'],
        mats['ashlar_dark'],
        mats['timber'],
        mats['brick'],
        mats['brick_dark'],
    )
    export_glb(os.path.join(out_dir, 'wall.glb'), [wall_obj])

    door = build_door(
        {'id': 'kit', 'wallId': 'kit', 'kind': 'door', 'along': 0.0, 'width': 1.0, 'height': 2.05, 'sill': 0.0},
        wall,
        mats['door_wood'],
        mats['knob'],
        mats['glass'],
    )
    export_glb(os.path.join(out_dir, 'door.glb'), [door])
    plank = build_door(
        {'id': 'plank', 'wallId': 'kit', 'kind': 'door', 'along': 0.0, 'width': 1.0, 'height': 2.05, 'sill': 0.0, 'style': 'plank'},
        wall,
        mats['door_wood'],
        mats['knob'],
    )
    export_glb(os.path.join(out_dir, 'door-plank.glb'), [plank])

    window = build_window(
        {'id': 'kit', 'wallId': 'kit', 'kind': 'window', 'along': 0.0, 'width': 1.0, 'height': 1.0, 'sill': 0.0},
        wall,
        mats['trim'],
        mats['glass'],
    )
    export_glb(os.path.join(out_dir, 'window.glb'), [window])
    casement = build_window(
        {'id': 'casement', 'wallId': 'kit', 'kind': 'window', 'along': 0.0, 'width': 1.0, 'height': 1.0, 'sill': 0.0, 'style': 'casement'},
        wall,
        mats['trim'],
        mats['glass'],
    )
    export_glb(os.path.join(out_dir, 'window-casement.glb'), [casement])

    bed_piece = {
        'id': 'kit',
        'kind': 'bed',
        'position': {'x': 0.0, 'z': 0.0},
        'rotation': 0.0,
        'footprint': {'width': 2.0, 'depth': 1.2},
    }
    bed = build_bed(bed_piece, False, mats['wood'], mats['linen'], mats['duvet'], mats['coat'], mats['skin'])
    export_glb(os.path.join(out_dir, 'bed.glb'), [bed])

    pantry_piece = {
        'id': 'kit',
        'kind': 'food_storage',
        'position': {'x': 0.0, 'z': 0.0},
        'rotation': 0.0,
        'footprint': {'width': 0.8, 'depth': 0.6},
    }
    pantry = build_pantry(
        pantry_piece,
        [{'id': 'loaf', 'name': 'Oat loaf', 'portions': 1}, {'id': 'apples', 'name': 'Orchard apples', 'portions': 1}],
        mats['wood'],
        mats['counter'],
        mats['loaf'],
        mats['apple'],
    )
    export_glb(os.path.join(out_dir, 'pantry.glb'), [pantry])

    oak = build_floor_module('Floor.oak', 'oak', mats['floor'], mats['oak_dark'])
    export_glb(os.path.join(out_dir, 'floor-oak.glb'), [oak])
    terracotta = build_floor_module('Floor.tile', 'tile', mats['tile'], mats['grout'])
    export_glb(os.path.join(out_dir, 'floor-tile.glb'), [terracotta])
    boards = build_floor_module('Floor.painted', 'painted', mats['painted'], mats['paint_line'])
    export_glb(os.path.join(out_dir, 'floor-painted.glb'), [boards])
    brick_floor = build_floor_module('Floor.brick', 'brick', mats['brick'], mats['mortar'])
    export_glb(os.path.join(out_dir, 'floor-brick.glb'), [brick_floor])

    stair = build_stair(
        {
            'id': 'kit',
            'position': {'x': 0.0, 'z': 0.0},
            'rotation': 0.0,
            'width': 0.9,
            'run': 2.2,
            'rise': 1.6,
            'steps': 8,
        },
        mats['tread'],
        mats['trim'],
        mats['door_wood'],
    )
    export_glb(os.path.join(out_dir, 'stair.glb'), [stair])
    returning = build_return_stair(
        {
            'id': 'return',
            'position': {'x': 0.0, 'z': 0.0},
            'rotation': 0.0,
            'width': 1.7,
            'run': 1.8,
            'rise': 1.6,
            'steps': 8,
            'form': 'return',
        },
        mats['tread'],
        mats['trim'],
        mats['door_wood'],
    )
    export_glb(os.path.join(out_dir, 'stair-return.glb'), [returning])
    seat = build_seat(
        {'id': 'kit', 'position': {'x': 0.0, 'z': 0.0}, 'rotation': 0.0, 'footprint': {'width': 0.48, 'depth': 0.48}},
        mats['wood'],
        mats['linen'],
    )
    export_glb(os.path.join(out_dir, 'seat.glb'), [seat])
    table = build_table(
        {'id': 'kit', 'position': {'x': 0.0, 'z': 0.0}, 'rotation': 0.0, 'footprint': {'width': 1.1, 'depth': 0.7}},
        mats['wood'],
        mats['linen'],
        mats['ceramic'],
    )
    export_glb(os.path.join(out_dir, 'table.glb'), [table])

    roof = build_roof(
        {
            'id': 'kit',
            'a': {'x': 0.0, 'z': 0.0},
            'b': {'x': 1.0, 'z': 0.0},
            'depth': 4.0,
            'rise': 1.2,
            'eave': 0.0,
            'covering': 'shingle',
        },
        mats['shingle'],
        mats['shingle_dark'],
        mats['slate'],
        mats['slate_dark'],
        mats['fascia'],
        mats['wood'],
        mats['gutter'],
    )
    export_glb(os.path.join(out_dir, 'roof.glb'), [roof])
    shed = build_roof(
        {
            'id': 'shed',
            'a': {'x': 0.0, 'z': 0.0},
            'b': {'x': 1.0, 'z': 0.0},
            'depth': 4.0,
            'rise': 1.2,
            'eave': 0.0,
            'covering': 'shingle',
            'form': 'shed',
        },
        mats['shingle'],
        mats['shingle_dark'],
        mats['slate'],
        mats['slate_dark'],
        mats['fascia'],
        mats['wood'],
        mats['gutter'],
    )
    export_glb(os.path.join(out_dir, 'roof-shed.glb'), [shed])
    resident = build_resident(mats['skin'], mats['coat'], mats['hair'], mats['trousers'], mats['shoe'])
    export_glb(os.path.join(out_dir, 'person.glb'), [resident])


if __name__ == '__main__':
    main()
