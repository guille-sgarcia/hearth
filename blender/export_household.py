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


def build_wall(wall, openings, plaster, trim):
    frame = wall_frame(wall)
    if frame is None:
        return None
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
    return new_object(f"Wall.{wall['id']}", bm, [plaster, trim], recalc=False)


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


def build_door(opening, wall, wood, knob_mat):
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

    corners = [
        leaf_corner(0.02, 0.02, -thick / 2),
        leaf_corner(leaf_width, 0.02, -thick / 2),
        leaf_corner(leaf_width, 0.02, thick / 2),
        leaf_corner(0.02, 0.02, thick / 2),
        leaf_corner(0.02, height - jamb - 0.02, -thick / 2),
        leaf_corner(leaf_width, height - jamb - 0.02, -thick / 2),
        leaf_corner(leaf_width, height - jamb - 0.02, thick / 2),
        leaf_corner(0.02, height - jamb - 0.02, thick / 2),
    ]
    add_prism(bm, corners, 0)
    # Two raised panels on the interior face.
    for panel_up0, panel_up1 in ((0.18, height * 0.48), (height * 0.54, height - jamb - 0.12)):
        panel = [
            leaf_corner(0.12, panel_up0, thick / 2),
            leaf_corner(leaf_width - 0.08, panel_up0, thick / 2),
            leaf_corner(leaf_width - 0.08, panel_up0, thick / 2 + 0.012),
            leaf_corner(0.12, panel_up0, thick / 2 + 0.012),
            leaf_corner(0.12, panel_up1, thick / 2),
            leaf_corner(leaf_width - 0.08, panel_up1, thick / 2),
            leaf_corner(leaf_width - 0.08, panel_up1, thick / 2 + 0.012),
            leaf_corner(0.12, panel_up1, thick / 2 + 0.012),
        ]
        add_prism(bm, panel, 0)
    obj = new_object(f"Door.{opening['id']}", bm, [wood])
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
    mid = (along0 + along1) / 2
    add_wall_span(bm, wall, frame, mid - 0.015, mid + 0.015, sill + bar, top - bar, half, 0)
    add_wall_span(bm, wall, frame, along0 + bar, along1 - bar, (sill + top) / 2 - 0.015, (sill + top) / 2 + 0.015, half, 0)
    # Sill shelf.
    add_wall_span(bm, wall, frame, along0 - 0.02, along1 + 0.02, sill - 0.02, sill + 0.02, half + 0.03, 0)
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


def build_bed(piece, occupied, wood, linen, duvet_mat, coat, skin):
    width = piece['footprint']['width']
    depth = piece['footprint']['depth']
    bm = bmesh.new()
    add_local_box(bm, piece, (0, 0.16, 0), (width, 0.18, depth), 0)
    for lx in (-width * 0.42, width * 0.42):
        for lz in (-depth * 0.42, depth * 0.42):
            add_local_box(bm, piece, (lx, 0.05, lz), (0.08, 0.1, 0.08), 0)
    add_local_box(bm, piece, (0, 0.32, 0.02), (width - 0.12, 0.14, depth - 0.16), 1)
    add_local_box(bm, piece, (0, 0.46, 0.16), (width - 0.22, 0.07, depth * 0.5), 2)
    for side in (-0.28, 0.28):
        add_local_box(bm, piece, (side, 0.46, -depth / 2 + 0.28), (0.42, 0.08, 0.26), 1)
    # Arched headboard: a row of slabs.
    segments = 8
    head_z = -depth / 2 + 0.05
    for index in range(segments):
        t0 = -width / 2 + (width * index) / segments
        t1 = -width / 2 + (width * (index + 1)) / segments
        mid = (t0 + t1) / 2
        arch = 0.16 * math.sin((index + 0.5) / segments * math.pi)
        add_local_box(bm, piece, ((t0 + t1) / 2, 0.28 + arch / 2, head_z), (t1 - t0 + 0.01, 0.5 + arch, 0.07), 0)
        del mid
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
    trim = principled('Trim', (0.969, 0.953, 0.925), 0.55)
    wood = principled('Wood', (0.482, 0.318, 0.200), 0.55)
    door_wood = principled('DoorWood', (0.420, 0.275, 0.188), 0.48)
    linen = principled('Linen', (0.957, 0.941, 0.910), 0.9)
    duvet = principled('Duvet', (0.247, 0.435, 0.541), 0.88)
    coat = principled('Coat', (0.208, 0.373, 0.478), 0.75)
    skin = principled('Skin', (0.910, 0.722, 0.604), 0.6)
    glass = principled('Glass', (0.773, 0.894, 0.918), 0.08, alpha=0.45)
    counter = principled('Counter', (0.302, 0.263, 0.235), 0.4)
    loaf = principled('Loaf', (0.784, 0.588, 0.290), 0.7)
    apple = principled('Apple', (0.494, 0.639, 0.267), 0.45)
    floor = principled('Floor', (0.788, 0.573, 0.384), 0.62)
    knob = principled('Knob', (0.75, 0.72, 0.66), 0.35)

    walls = {wall['id']: wall for wall in layout['walls']}
    for wall in layout['walls']:
        build_wall(wall, layout['openings'], plaster, trim)
    for opening in layout['openings']:
        wall = walls[opening['wallId']]
        if opening['kind'] == 'door':
            build_door(opening, wall, door_wood, knob)
        else:
            build_window(opening, wall, trim, glass)
    for room in layout['rooms']:
        build_room(room, floor)
    for piece in layout['furniture']:
        if piece['kind'] == 'bed':
            occupied = bool(layout.get('beds', {}).get(piece['id'], {}).get('occupantId'))
            build_bed(piece, occupied, wood, linen, duvet, coat, skin)
        else:
            items = layout.get('storage', {}).get(piece['id'], {}).get('items', [])
            build_pantry(piece, items, wood, counter, loaf, apple)

    house_path = os.path.join(out_dir, f"{layout['id']}.glb")
    for obj in list(bpy.context.scene.objects):
        obj.hide_set(False)
        obj.select_set(True)
    bpy.ops.export_scene.gltf(filepath=house_path, export_format='GLB', export_yup=True, export_apply=True)
    print(f'exported {house_path}')
    export_unit_kits(
        out_dir,
        {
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
            'knob': knob,
        },
    )


def export_unit_kits(out_dir, mats):
    """Origin-aligned pieces the build tools scale and place for edits that are not in the baked house."""
    wall = {
        'id': 'kit',
        'a': {'x': 0.0, 'z': 0.0},
        'b': {'x': 1.0, 'z': 0.0},
        'thickness': 0.22,
        'height': 2.4,
    }
    wall_obj = build_wall(wall, [], mats['plaster'], mats['trim'])
    export_glb(os.path.join(out_dir, 'wall.glb'), [wall_obj])

    door = build_door(
        {'id': 'kit', 'wallId': 'kit', 'kind': 'door', 'along': 0.0, 'width': 1.0, 'height': 2.05, 'sill': 0.0},
        wall,
        mats['door_wood'],
        mats['knob'],
    )
    export_glb(os.path.join(out_dir, 'door.glb'), [door])

    window = build_window(
        {'id': 'kit', 'wallId': 'kit', 'kind': 'window', 'along': 0.0, 'width': 1.0, 'height': 1.0, 'sill': 0.0},
        wall,
        mats['trim'],
        mats['glass'],
    )
    export_glb(os.path.join(out_dir, 'window.glb'), [window])

    floor = build_room(
        {
            'id': 'kit',
            'polygon': [
                {'x': 0.0, 'z': 0.0},
                {'x': 1.0, 'z': 0.0},
                {'x': 1.0, 'z': 1.0},
                {'x': 0.0, 'z': 1.0},
            ],
        },
        mats['floor'],
    )
    export_glb(os.path.join(out_dir, 'room-floor.glb'), [floor])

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


if __name__ == '__main__':
    main()
