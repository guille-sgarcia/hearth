"""Replace boxy household furniture with the same smooth pieces the catalog renders.

The city glTF and the build-kit glTF get one mesh each, so a card and the
object in Ash House are the same model. People are not touched.
"""

import math
import os
import re

import bmesh
import bpy
from mathutils import Matrix, Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
CITY = os.path.join(ROOT, "public", "models", "cinder-lane.glb")
FURNITURE = os.path.join(ROOT, "public", "models", "furniture.glb")
KIT = os.path.join(ROOT, "src", "building", "assets")

WOOD = (0.55, 0.32, 0.18, 1)
WOOD_DARK = (0.32, 0.18, 0.11, 1)
LINEN = (0.93, 0.88, 0.80, 1)
DUVET = (0.72, 0.38, 0.34, 1)
CLOTH = (0.45, 0.55, 0.50, 1)
SOFA = (0.62, 0.34, 0.30, 1)
STONE = (0.82, 0.78, 0.72, 1)
LEAF = (0.28, 0.42, 0.26, 1)
METAL = (0.55, 0.50, 0.46, 1)


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def principled(name, color, rough=0.55, metal=0.0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    node = mat.node_tree.nodes.get("Principled BSDF")
    node.inputs["Base Color"].default_value = color
    node.inputs["Roughness"].default_value = rough
    node.inputs["Metallic"].default_value = metal
    return mat


def finish(obj):
    mesh = obj.data
    mesh.use_auto_smooth = True
    mesh.auto_smooth_angle = 1.05
    for poly in mesh.polygons:
        poly.use_smooth = True
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()
    return obj


def new_mesh(name, build, materials):
    bm = bmesh.new()
    build(bm)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    for mat in materials:
        mesh.materials.append(mat)
    bpy.context.scene.collection.objects.link(obj)
    return finish(obj)


def cube(bm, center, size, material):
    made = bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, verts=made["verts"], vec=size)
    bmesh.ops.translate(bm, verts=made["verts"], vec=center)
    faces = {face for vert in made["verts"] for face in vert.link_faces}
    for face in faces:
        face.material_index = material
        face.smooth = True
    return list(faces)


def bevel(bm, faces, offset):
    edges = {edge for face in faces for edge in face.edges}
    bmesh.ops.bevel(bm, geom=list(edges), offset=offset, segments=2, affect="EDGES")


def cone(bm, center, radius_bottom, radius_top, depth, material, segments=16):
    made = bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        segments=segments,
        radius1=radius_bottom,
        radius2=radius_top,
        depth=depth,
    )
    bmesh.ops.translate(bm, verts=made["verts"], vec=center)
    faces = {face for vert in made["verts"] for face in vert.link_faces}
    for face in faces:
        face.material_index = material
        face.smooth = True


def leg(bm, x, y, height, material):
    cone(bm, (x, y, 0.04), 0.055, 0.04, 0.08, material)
    cone(bm, (x, y, height * 0.5), 0.038, 0.03, height - 0.08, material, 12)
    cone(bm, (x, y, height - 0.03), 0.045, 0.045, 0.06, material)


def cushion(bm, center, size, material):
    made = bmesh.ops.create_uvsphere(bm, u_segments=18, v_segments=10, radius=0.5)
    bmesh.ops.scale(bm, verts=made["verts"], vec=size)
    bmesh.ops.translate(bm, verts=made["verts"], vec=center)
    faces = {face for vert in made["verts"] for face in vert.link_faces}
    for face in faces:
        face.material_index = material
        face.smooth = True
    return list(faces)


def mark(bm, faces, material):
    for face in faces:
        face.material_index = material
        face.smooth = True
    return faces


def tapered_post(bm, x, y, sections, material):
    """Continuous square post. sections are (z, full width) from the floor up."""
    rings = []
    for z, width in sections:
        half = width * 0.5
        ring = [bm.verts.new((x + sx * half, y + sy * half, z)) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        rings.append(ring)
    faces = [bm.faces.new(list(reversed(rings[0])))]
    for lower, upper in zip(rings, rings[1:]):
        for index in range(4):
            nxt = (index + 1) % 4
            faces.append(bm.faces.new((lower[index], lower[nxt], upper[nxt], upper[index])))
    faces.append(bm.faces.new(rings[-1]))
    return mark(bm, faces, material)


def arch_top(faces, rise):
    verts = {vert for face in faces for vert in face.verts}
    if not verts:
        return
    xs = [vert.co.x for vert in verts]
    mid = (min(xs) + max(xs)) * 0.5
    half = max((max(xs) - min(xs)) * 0.5, 0.001)
    top = max(vert.co.z for vert in verts)
    for vert in verts:
        if vert.co.z < top - 0.012:
            continue
        along = (vert.co.x - mid) / half
        vert.co.z += rise * max(0.0, 1 - along * along)


def cylinder(bm, start, end, radius, material, segments=14):
    start = Vector(start)
    end = Vector(end)
    direction = end - start
    length = direction.length or 0.001
    made = bmesh.ops.create_cone(
        bm, cap_ends=True, segments=segments, radius1=radius, radius2=radius, depth=length
    )
    quat = direction.normalized().to_track_quat("Z", "Y")
    bmesh.ops.rotate(bm, verts=made["verts"], cent=(0, 0, 0), matrix=quat.to_matrix())
    bmesh.ops.translate(bm, verts=made["verts"], vec=(start + end) * 0.5)
    faces = {face for vert in made["verts"] for face in vert.link_faces}
    return mark(bm, faces, material)


def pitch(bm, faces, degrees, origin):
    verts = list({vert for face in faces for vert in face.verts})
    bmesh.ops.rotate(bm, verts=verts, cent=origin, matrix=Matrix.Rotation(math.radians(degrees), 4, "X"))


def build_bed():
    wood = principled("BedWood", WOOD, 0.48)
    linen = principled("BedLinen", LINEN, 0.82)
    duvet_mat = principled("BedDuvet", DUVET, 0.72)

    def post(bm, x, y):
        tapered_post(
            bm,
            x,
            y,
            [(0.0, 0.07), (0.04, 0.062), (0.7, 0.055), (1.0, 0.05), (1.06, 0.058), (1.12, 0.02)],
            0,
        )

    def build(bm):
        for x in (-0.535, 0.535):
            post(bm, x, 0.82)
            tapered_post(bm, x, -0.8, [(0.0, 0.07), (0.04, 0.06), (0.5, 0.055), (0.56, 0.02)], 0)
        # Panel edges sit inside the posts. Head 30–100 cm, foot to 45 cm.
        cube(bm, (0, 0.82, 0.65), (1.02, 0.03, 0.7), 0)
        cube(bm, (0, -0.8, 0.28), (1.0, 0.03, 0.34), 0)
        for y in (0.72, -0.7):
            cube(bm, (0, y, 0.3), (1.0, 0.06, 0.06), 0)
        for x in (-0.5, 0.5):
            cube(bm, (x, 0.0, 0.3), (0.06, 1.4, 0.06), 0)
        mattress = cube(bm, (0, 0.0, 0.4), (1.0, 1.48, 0.2), 1)
        bevel(bm, mattress, 0.018)
        duvet = cube(bm, (0, -0.22, 0.5), (1.02, 0.95, 0.1), 2)
        bevel(bm, duvet, 0.016)
        lip = cube(bm, (0, 0.18, 0.54), (1.0, 0.22, 0.06), 2)
        bevel(bm, lip, 0.01)
        cushion(bm, (-0.24, 0.66, 0.52), (0.46, 0.24, 0.08), 1)
        cushion(bm, (0.24, 0.66, 0.52), (0.46, 0.24, 0.08), 1)

    return new_mesh("Bed.kit", build, [wood, linen, duvet_mat])


def build_table():
    wood = principled("TableWood", WOOD, 0.5)
    dark = principled("TableDark", WOOD_DARK, 0.45)

    def build(bm):
        top = cube(bm, (0, 0, 0.74), (1.12, 0.7, 0.05), 0)
        bevel(bm, top, 0.008)
        apron = []
        apron += cube(bm, (0, 0.3, 0.68), (0.96, 0.04, 0.08), 1)
        apron += cube(bm, (0, -0.3, 0.68), (0.96, 0.04, 0.08), 1)
        apron += cube(bm, (0.5, 0, 0.68), (0.04, 0.56, 0.08), 1)
        apron += cube(bm, (-0.5, 0, 0.68), (0.04, 0.56, 0.08), 1)
        bevel(bm, apron, 0.004)
        for x in (-0.48, 0.48):
            for y in (-0.26, 0.26):
                leg(bm, x, y, 0.7, 1)

    return new_mesh("Table.kit", build, [wood, dark])


def build_desk():
    """A writing desk: drawer pedestal on the floor, two posts, blotter on the top."""
    wood = principled("DeskWood", (0.52, 0.32, 0.18, 1), 0.48)
    dark = principled("DeskDark", WOOD_DARK, 0.45)
    brass = principled("DeskBrass", (0.72, 0.55, 0.28, 1), 0.35, 0.55)
    leather = principled("DeskLeather", (0.36, 0.2, 0.12, 1), 0.62)

    def build(bm):
        cube(bm, (-0.30, 0.02, 0.02), (0.44, 0.42, 0.04), 1)
        cube(bm, (-0.30, 0.0, 0.37), (0.42, 0.48, 0.66), 0)
        for center in (0.16, 0.36, 0.56):
            cube(bm, (-0.30, -0.252, center), (0.36, 0.02, 0.16), 1)
            cube(bm, (-0.30, -0.258, center), (0.26, 0.012, 0.09), 1)
            cylinder(bm, (-0.30, -0.275, center), (-0.30, -0.252, center), 0.008, 2, 10)
        for y in (-0.2, 0.2):
            tapered_post(bm, 0.46, y, [(0.0, 0.05), (0.012, 0.042), (0.70, 0.036)], 0)
        cube(bm, (0.46, 0.0, 0.14), (0.025, 0.40, 0.025), 0)
        cube(bm, (0.1, 0.22, 0.67), (0.7, 0.03, 0.06), 0)
        cube(bm, (0.18, -0.22, 0.67), (0.5, 0.03, 0.06), 0)
        cube(bm, (0.0, 0.0, 0.72), (1.08, 0.56, 0.04), 0)
        cube(bm, (0.08, -0.02, 0.743), (0.58, 0.34, 0.006), 3)
        cube(bm, (0.0, 0.25, 0.755), (1.02, 0.016, 0.03), 0)

    return new_mesh("Desk.kit", build, [wood, dark, brass, leather])


def build_seat():
    """Front opens toward +Y so the chair faces the Ash House table."""
    wood = principled("SeatWood", WOOD, 0.46)
    cloth = principled("SeatCloth", (0.55, 0.62, 0.52, 1), 0.72)

    def build(bm):
        for x in (-0.2, 0.2):
            tapered_post(bm, x, 0.16, [(0.0, 0.045), (0.01, 0.04), (0.42, 0.034)], 0)
            tapered_post(bm, x, -0.16, [(0.0, 0.045), (0.01, 0.04), (0.5, 0.036), (0.92, 0.034)], 0)
        # H stretcher, 12 cm off the floor, mortised into the legs.
        cube(bm, (-0.2, 0.0, 0.12), (0.02, 0.32, 0.02), 0)
        cube(bm, (0.2, 0.0, 0.12), (0.02, 0.32, 0.02), 0)
        cube(bm, (0.0, 0.0, 0.12), (0.4, 0.02, 0.02), 0)
        # Rails 5 cm tall under a flat seat, top at 45 cm.
        cube(bm, (0.0, 0.16, 0.395), (0.4, 0.04, 0.05), 0)
        cube(bm, (0.0, -0.16, 0.395), (0.4, 0.04, 0.05), 0)
        for x in (-0.2, 0.2):
            cube(bm, (x, 0.0, 0.395), (0.04, 0.32, 0.05), 0)
        seat = cube(bm, (0.0, 0.0, 0.435), (0.46, 0.42, 0.03), 0)
        bevel(bm, seat, 0.004)
        pad = cube(bm, (0.0, 0.02, 0.47), (0.44, 0.38, 0.04), 1)
        bevel(bm, pad, 0.006)
        crest = cube(bm, (0.0, -0.16, 0.89), (0.44, 0.04, 0.05), 0)
        arch_top(crest, 0.014)
        cube(bm, (0.0, -0.16, 0.48), (0.36, 0.03, 0.04), 0)
        for x in (-0.08, 0.0, 0.08):
            cube(bm, (x, -0.16, 0.68), (0.05, 0.015, 0.4), 0)

    return new_mesh("Seat.kit", build, [wood, cloth])


def face_cabinet(bm, width, depth, body_top, plinth, crown, doors, wood, panel, metal, drawer=0.0, vents=0):
    """Plinth on the floor, face frame, inset panel doors. Front is -Y."""
    half_w = width * 0.5
    front = -depth * 0.5
    cube(bm, (0, 0.02, plinth * 0.5), (width, depth - 0.04, plinth), wood)
    cube(bm, (0, 0.0, (plinth + body_top) * 0.5), (width, depth, body_top - plinth), wood)
    opening_top = body_top - 0.01
    opening_bottom = plinth + drawer
    rail = 0.04
    cube(bm, (-half_w + rail * 0.5, front, (opening_bottom + opening_top) * 0.5), (rail, 0.025, opening_top - opening_bottom), wood)
    cube(bm, (half_w - rail * 0.5, front, (opening_bottom + opening_top) * 0.5), (rail, 0.025, opening_top - opening_bottom), wood)
    cube(bm, (0, front, opening_bottom + rail * 0.5), (width - rail * 2, 0.025, rail), wood)
    cube(bm, (0, front, opening_top - rail * 0.5), (width - rail * 2, 0.025, rail), wood)
    span = width - rail * 2
    door_w = span / doors - 0.008
    door_h = opening_top - opening_bottom - rail * 2
    door_z = (opening_bottom + opening_top) * 0.5
    for index in range(doors):
        x = -span * 0.5 + door_w * 0.5 + index * (span / doors) + 0.004
        stile = 0.035
        cube(bm, (x - door_w * 0.5 + stile * 0.5, front - 0.008, door_z), (stile, 0.02, door_h), panel)
        cube(bm, (x + door_w * 0.5 - stile * 0.5, front - 0.008, door_z), (stile, 0.02, door_h), panel)
        cube(bm, (x, front - 0.008, door_z + door_h * 0.5 - stile * 0.5), (door_w, 0.02, stile), panel)
        cube(bm, (x, front - 0.008, door_z - door_h * 0.5 + stile * 0.5), (door_w, 0.02, stile), panel)
        panel_h = door_h - stile * 2
        panel_z = door_z
        if vents and doors == 1:
            panel_h = door_h * 0.58
            panel_z = door_z - door_h * 0.18
        inset = cube(bm, (x, front - 0.002, panel_z), (door_w - stile * 2, 0.012, panel_h), panel)
        bevel(bm, inset, 0.003)
        pull_x = x + door_w * 0.5 - 0.04 if doors == 1 or index == 0 else x - door_w * 0.5 + 0.04
        if doors > 1 and index not in (0, doors - 1):
            pull_x = x - door_w * 0.5 + 0.04
        cylinder(bm, (pull_x, front - 0.028, door_z), (pull_x, front - 0.012, door_z), 0.008, metal, 8)
    if drawer > 0:
        drawer_z = plinth + drawer * 0.5
        front_box = cube(bm, (0, front - 0.008, drawer_z), (width - 0.06, 0.02, drawer - 0.02), panel)
        bevel(bm, front_box, 0.004)
        cylinder(bm, (0, front - 0.028, drawer_z), (0, front - 0.012, drawer_z), 0.008, metal, 8)
    if vents:
        door_top = door_z + door_h * 0.5 - 0.045
        for step in range(vents):
            cube(bm, (0, front - 0.014, door_top - step * 0.045), (door_w - 0.1, 0.01, 0.022), wood)
    cube(bm, (0, 0, body_top + crown * 0.35), (width + crown, depth + crown, crown * 0.7), wood)
    cube(bm, (0, 0, body_top + crown * 0.85), (width + crown * 0.35, depth + crown * 0.35, crown * 0.4), wood)


def build_pantry():
    wood = principled("PantryWood", WOOD, 0.5)
    dark = principled("PantryDark", WOOD_DARK, 0.45)
    metal = principled("PantryPull", METAL, 0.35, 0.4)

    def build(bm):
        face_cabinet(bm, 0.78, 0.55, 1.5, 0.08, 0.04, 2, 0, 1, 2)

    pantry = new_mesh("Pantry.kit", build, [wood, dark, metal])
    crust = principled("LoafCrust", (0.72, 0.48, 0.26, 1), 0.7)

    def loaf(bm):
        cushion(bm, (0, 0, 0.05), (0.16, 0.08, 0.06), 0)

    food = new_mesh("Food.kit.loaf", loaf, [crust])
    food.parent = pantry
    food.location = (0, 0.04, 0.7)
    return pantry


def build_larder():
    wood = principled("LarderWood", (0.48, 0.30, 0.16, 1), 0.5)
    panel = principled("LarderPanel", (0.64, 0.44, 0.26, 1), 0.62)
    metal = principled("LarderPull", METAL, 0.35, 0.45)

    def build(bm):
        face_cabinet(bm, 0.7, 0.65, 1.16, 0.08, 0.04, 1, 0, 1, 2, drawer=0.18, vents=3)

    larder = new_mesh("Larder.kit", build, [wood, panel, metal])
    crust = principled("LarderLoaf", (0.72, 0.48, 0.26, 1), 0.7)

    def loaf(bm):
        cushion(bm, (0, 0, 0.05), (0.14, 0.08, 0.05), 0)

    food = new_mesh("Food.kit.loaf", loaf, [crust])
    food.parent = larder
    food.location = (0, 0.04, 0.55)
    return larder


def build_sofa():
    """Cloth skirt to 6 cm, feet inside it, one roll over the back and the arms."""
    cloth = principled("SofaCloth", SOFA, 0.78)
    pipe = principled("SofaPipe", (0.48, 0.24, 0.2, 1), 0.55)
    wood = principled("SofaWood", WOOD_DARK, 0.48)

    def lean(y, z):
        origin_y, origin_z = 0.22, 0.32
        angle = math.radians(-15)
        dy, dz = y - origin_y, z - origin_z
        cosine, sine = math.cos(angle), math.sin(angle)
        return origin_y + dy * cosine - dz * sine, origin_z + dy * sine + dz * cosine

    def sheet(bm, pts, x0, x1):
        rings = [[bm.verts.new((x, y, z)) for y, z in pts] for x in (x0, x1)]
        faces = [bm.faces.new(rings[0]), bm.faces.new(list(reversed(rings[1])))]
        count = len(pts)
        for index in range(count):
            nxt = (index + 1) % count
            faces.append(bm.faces.new((rings[0][index], rings[1][index], rings[1][nxt], rings[0][nxt])))
        return mark(bm, faces, 0)

    def round_front(bm, faces):
        owned = set(faces)
        front = min(vert.co.y for face in faces for vert in face.verts)
        edges = []
        seen = set()
        for face in faces:
            for edge in face.edges:
                if edge in seen:
                    continue
                seen.add(edge)
                if not all(abs(vert.co.y - front) < 0.002 for vert in edge.verts):
                    continue
                if all(link in owned for link in edge.link_faces):
                    edges.append(edge)
        if edges:
            bmesh.ops.bevel(bm, geom=edges, offset=0.03, segments=4, affect="EDGES")

    def build(bm):
        hem = 0.02
        seat_z = 0.28
        cube(bm, (0, 0, (hem + seat_z) * 0.5), (1.66, 0.82, seat_z - hem), 0)
        for x in (-0.78, 0.78):
            for y in (-0.35, 0.35):
                cube(bm, (x, y, 0.03), (0.05, 0.05, 0.06), 2)
        for x in (-0.36, 0.36):
            pad = cube(bm, (x, -0.08, 0.36), (0.68, 0.62, 0.16), 0)
            round_front(bm, pad)
            cylinder(bm, (x - 0.22, -0.378, 0.295), (x + 0.22, -0.378, 0.295), 0.006, 1, 12)
        front = [(0.16, 0.32), (0.16, 0.70)]
        center_y, center_z, radius = 0.22, 0.76, 0.06
        for step in range(9):
            angle = math.pi - step * math.pi / 8
            front.append((center_y + radius * math.cos(angle), center_z + radius * math.sin(angle)))
        front.append((center_y + radius, 0.34))
        sheet(bm, [lean(y, z) for y, z in front], -0.70, 0.70)
        for sign in (-1, 1):
            x = sign * 0.77
            cube(bm, (x, -0.08, 0.40), (0.16, 0.60, 0.24), 0)
            cylinder(bm, (x, -0.38, 0.52), (x, 0.22, 0.52), 0.06, 0, 16)
            cylinder(bm, (x, -0.38, 0.40), (x, -0.38, 0.52), 0.06, 0, 16)

    return new_mesh("Sofa.kit", build, [cloth, pipe, wood])


def build_cupboard():
    wood = principled("CupWood", (0.42, 0.26, 0.15, 1), 0.5)
    panel = principled("CupPanel", (0.55, 0.36, 0.2, 1), 0.58)
    metal = principled("CupPull", METAL, 0.35, 0.5)

    def build(bm):
        face_cabinet(bm, 0.7, 0.4, 1.07, 0.08, 0.03, 2, 0, 1, 2)

    return new_mesh("Cupboard.kit", build, [wood, panel, metal])


def build_counter():
    wood = principled("CounterWood", WOOD_DARK, 0.48)
    panel = principled("CounterPanel", (0.48, 0.3, 0.18, 1), 0.55)
    stone = principled("CounterStone", STONE, 0.42)

    def build(bm):
        for x in (-0.72, 0.72):
            cube(bm, (x, 0.02, 0.435), (0.025, 0.62, 0.87), 0)
        cube(bm, (0, 0.3, 0.435), (1.42, 0.025, 0.87), 0)
        cube(bm, (0, 0.05, 0.09), (1.4, 0.48, 0.02), 0)
        front = -0.31
        for x, width in ((-0.71, 0.04), (0.71, 0.04)):
            cube(bm, (x, front, 0.475), (width, 0.02, 0.79), 0)
        cube(bm, (0, front, 0.1), (1.38, 0.02, 0.04), 0)
        cube(bm, (0, front, 0.85), (1.38, 0.02, 0.04), 0)
        for index, x in enumerate((-0.46, 0.0, 0.46)):
            door = cube(bm, (x, front - 0.01, 0.475), (0.44, 0.018, 0.7), 1)
            bevel(bm, door, 0.006)
            inset = cube(bm, (x, front - 0.004, 0.49), (0.3, 0.01, 0.52), 1)
            bevel(bm, inset, 0.003)
        top = cube(bm, (0, -0.02, 0.885), (1.51, 0.68, 0.03), 2)
        bevel(bm, top, 0.004)

    return new_mesh("Counter.kit", build, [wood, panel, stone])


def build_stand():
    wood = principled("StandWood", WOOD, 0.5)
    dark = principled("StandDark", WOOD_DARK, 0.45)

    def build(bm):
        top = cube(bm, (0, 0, 0.52), (0.46, 0.4, 0.04), 0)
        bevel(bm, top, 0.006)
        drawer = cube(bm, (0, 0, 0.4), (0.4, 0.36, 0.14), 1)
        bevel(bm, drawer, 0.004)
        cone(bm, (0, -0.19, 0.4), 0.016, 0.016, 0.02, 0, 8)
        for x in (-0.18, 0.18):
            for y in (-0.14, 0.14):
                leg(bm, x, y, 0.48, 1)

    return new_mesh("Stand.kit", build, [wood, dark])


def build_bench():
    wood = principled("BenchWood", WOOD, 0.5)
    dark = principled("BenchDark", WOOD_DARK, 0.45)

    def build(bm):
        for x in (-0.52, 0.52):
            tapered_post(bm, x, -0.14, [(0.0, 0.05), (0.01, 0.05), (0.44, 0.045)], 1)
            tapered_post(bm, x, 0.18, [(0.0, 0.05), (0.01, 0.05), (0.8, 0.045)], 1)
        seat = cube(bm, (0, -0.02, 0.432), (1.2, 0.4, 0.035), 0)
        bevel(bm, seat, 0.006)
        cube(bm, (0, -0.14, 0.1), (1.0, 0.025, 0.025), 1)
        cube(bm, (0, 0.18, 0.1), (1.0, 0.025, 0.025), 1)
        cube(bm, (0, 0.02, 0.1), (0.025, 0.28, 0.025), 1)
        for z in (0.57, 0.68, 0.76):
            cube(bm, (0, 0.18, z), (1.0, 0.015, 0.08), 0)

    return new_mesh("Bench.kit", build, [wood, dark])


BUILDERS = {
    "bed": build_bed,
    "table": build_table,
    "desk": build_desk,
    "seat": build_seat,
    "pantry": build_pantry,
    "larder": build_larder,
    "sofa": build_sofa,
    "cupboard": build_cupboard,
    "counter": build_counter,
    "bench": build_bench,
    "stand": build_stand,
}

KIT_FILES = {
    "bed": "bed.glb",
    "table": "table.glb",
    "desk": "desk.glb",
    "seat": "seat.glb",
    "pantry": "pantry.glb",
    "larder": "larder.glb",
    "sofa": "sofa.glb",
    "cupboard": "cupboard.glb",
    "counter": "counter.glb",
    "bench": "bench.glb",
}


def kind_of(obj):
    if obj.get("hearth_kind") != "prop":
        return None
    name = obj.name
    if "house_bed" in name or name.endswith("_bed"):
        return None
    for kind, suffix in (
        ("bed", "-bed"),
        ("desk", "-desk"),
        ("sofa", "-sofa"),
        ("larder", "-fridge"),
        ("cupboard", "-cupboard"),
        ("counter", "-counter"),
        ("bench", "-bench"),
    ):
        if name.endswith(suffix):
            return kind
    return None


def select_tree(obj):
    obj.select_set(True)
    for child in obj.children:
        select_tree(child)


def export_selected(path):
    bpy.ops.export_scene.gltf(
        filepath=path,
        export_format="GLB",
        use_selection=True,
        export_yup=True,
        export_apply=True,
        export_extras=True,
    )


def main():
    reset()
    bpy.ops.import_scene.gltf(filepath=CITY)
    templates = {kind: builder() for kind, builder in BUILDERS.items()}
    os.makedirs(KIT, exist_ok=True)
    for kind, obj in templates.items():
        if kind not in KIT_FILES or kind == "table":
            continue
        bpy.ops.object.select_all(action="DESELECT")
        select_tree(obj)
        bpy.context.view_layer.objects.active = obj
        export_selected(os.path.join(KIT, KIT_FILES[kind]))
        print("kit", kind)

    replaced = 0
    targets = []
    for obj in list(bpy.data.objects):
        kind = kind_of(obj)
        if kind:
            targets.append((obj.name, kind))
    for name, kind in targets:
        obj = bpy.data.objects[name]
        for child in list(obj.children):
            bpy.data.objects.remove(child, do_unlink=True)
        source = templates[kind]
        copy = source.copy()
        copy.data = source.data
        copy.parent = obj
        copy.location = (0, 0, 0)
        copy.rotation_euler = (0, 0, 0)
        copy.scale = (1, 1, 1)
        bpy.context.scene.collection.objects.link(copy)
        replaced += 1
    print("replaced", replaced)

    stands = {}
    tables = {}
    doomed = []
    for obj in list(bpy.data.objects):
        stand = re.fullmatch(r"(.+)_stand(_top)?", obj.name)
        if stand and "house" not in obj.name:
            stands[stand.group(1)] = (obj.location.x, obj.location.y, 0.0)
            doomed.append(obj)
            continue
        table = re.fullmatch(r"(.+)_table_(top|leg_\d+|chair|chair_back)", obj.name)
        if table:
            if table.group(2) == "top":
                tables[table.group(1)] = (obj.location.x, obj.location.y, 0.0)
            doomed.append(obj)
    for obj in doomed:
        bpy.data.objects.remove(obj, do_unlink=True)
    for loc in stands.values():
        copy = templates["stand"].copy()
        copy.data = templates["stand"].data
        copy.location = loc
        bpy.context.scene.collection.objects.link(copy)
    for loc in tables.values():
        copy = templates["table"].copy()
        copy.data = templates["table"].data
        copy.location = loc
        bpy.context.scene.collection.objects.link(copy)
        seat = templates["seat"].copy()
        seat.data = templates["seat"].data
        seat.location = (loc[0], loc[1] - 0.55, 0.0)
        bpy.context.scene.collection.objects.link(seat)
    print("stands", len(stands), "tables", len(tables))

    for obj in list(bpy.data.objects):
        if obj == templates["seat"] or not obj.name.startswith("Seat.kit"):
            continue
        obj.data = templates["seat"].data
        obj.scale = (1, 1, 1)
        if abs(obj.location.x - 10.35) < 1.5:
            obj.location = (10.35, -11.05, 0.0)
        print("turned", obj.name)

    # An outdoor set on the back-yard grass behind Ash House (the strip inside the
    # front fence holds the bench, planter, flower beds and grill). The same table
    # and seat meshes as the parlor, feet on the ground, the two chairs facing the
    # table. Blender +Y is glTF -Z; a seat at yaw 0 faces glTF -Z.
    for name, source, loc, yaw in (
        ("Table.kit.002", templates["table"], (10.0, -14.2, 0.0), 0.0),
        ("Seat.kit.002", templates["seat"], (9.1, -14.2, 0.0), -math.pi / 2),
        ("Seat.kit.003", templates["seat"], (10.9, -14.2, 0.0), math.pi / 2),
    ):
        copy = source.copy()
        copy.data = source.data
        copy.name = name
        copy.location = loc
        copy.rotation_euler = (0.0, 0.0, yaw)
        bpy.context.scene.collection.objects.link(copy)

    for obj in templates.values():
        for child in list(obj.children):
            bpy.data.objects.remove(child, do_unlink=True)
        bpy.data.objects.remove(obj, do_unlink=True)

    bpy.ops.export_scene.gltf(
        filepath=CITY,
        export_format="GLB",
        export_yup=True,
        export_extras=True,
    )
    print("city", CITY)

    reset()
    made = [builder() for builder in BUILDERS.values()]
    for obj in made:
        obj.location.x = made.index(obj) * 3
    bpy.ops.object.select_all(action="SELECT")
    export_selected(FURNITURE)
    print("furniture", FURNITURE)


if __name__ == "__main__":
    main()
