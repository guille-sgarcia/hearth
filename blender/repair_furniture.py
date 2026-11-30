"""Replace boxy household furniture with the same smooth pieces the catalog renders.

The city glTF and the build-kit glTF get one mesh each, so a card and the
object in Ash House are the same model. People are not touched.
"""

import os
import re

import bmesh
import bpy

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


def build_bed():
    wood = principled("BedWood", WOOD, 0.48)
    linen = principled("BedLinen", LINEN, 0.82)
    duvet = principled("BedDuvet", DUVET, 0.72)

    def build(bm):
        for x in (-0.5, 0.5):
            for y, tall in ((0.82, 1.05), (-0.76, 0.62)):
                cone(bm, (x, y, tall / 2), 0.055, 0.04, tall, 0, 16)
                cone(bm, (x, y, tall - 0.02), 0.07, 0.045, 0.05, 0, 12)
        rails = []
        rails += cube(bm, (0, 0.78, 0.28), (0.92, 0.08, 0.1), 0)
        rails += cube(bm, (0, -0.7, 0.32), (0.92, 0.08, 0.16), 0)
        rails += cube(bm, (-0.46, 0.04, 0.3), (0.07, 1.42, 0.1), 0)
        rails += cube(bm, (0.46, 0.04, 0.3), (0.07, 1.42, 0.1), 0)
        bevel(bm, rails, 0.01)
        head = cube(bm, (0, 0.8, 0.68), (1.12, 0.08, 0.78), 0)
        bevel(bm, head, 0.014)
        cube(bm, (0, 0.02, 0.38), (0.9, 1.38, 0.14), 1)
        cube(bm, (0, -0.22, 0.52), (0.94, 0.9, 0.1), 2)
        cube(bm, (0, 0.18, 0.56), (0.88, 0.22, 0.06), 2)
        cube(bm, (-0.2, 0.52, 0.54), (0.34, 0.2, 0.1), 1)
        cube(bm, (0.2, 0.52, 0.54), (0.34, 0.2, 0.1), 1)

    bed = new_mesh("Bed.kit", build, [wood, linen, duvet])
    coat = principled("SleeperCoat", (0.35, 0.42, 0.55, 1), 0.7)
    skin = principled("SleeperSkin", (0.83, 0.66, 0.52, 1), 0.6)

    def sleeper(bm):
        cube(bm, (0, 0.05, 0.48), (0.42, 0.85, 0.16), 0)
        cube(bm, (0, 0.48, 0.58), (0.2, 0.2, 0.18), 1)

    person = new_mesh("Sleeper.kit", sleeper, [coat, skin])
    person.parent = bed
    person.location = (0, 0, 0)
    return bed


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
    wood = principled("DeskWood", (0.48, 0.28, 0.16, 1), 0.48)
    dark = principled("DeskDark", WOOD_DARK, 0.42)
    paper = principled("DeskPaper", (0.95, 0.91, 0.82, 1), 0.7)

    def build(bm):
        top = cube(bm, (0, 0, 0.74), (1.16, 0.62, 0.05), 0)
        bevel(bm, top, 0.006)
        cube(bm, (0.22, 0.05, 0.7), (0.42, 0.42, 0.1), 1)
        cube(bm, (0.28, 0.02, 0.79), (0.22, 0.16, 0.02), 2)
        for x in (-0.5, 0.5):
            for y in (-0.22, 0.22):
                leg(bm, x, y, 0.72, 1)

    return new_mesh("Desk.kit", build, [wood, dark, paper])


def build_seat():
    wood = principled("SeatWood", WOOD, 0.46)
    cloth = principled("SeatCloth", (0.52, 0.60, 0.50, 1), 0.74)

    def build(bm):
        for x in (-0.18, 0.18):
            leg(bm, x, 0.16, 0.42, 0)
            cone(bm, (x, -0.16, 0.46), 0.034, 0.022, 0.92, 0, 14)
        cube(bm, (0, 0.16, 0.18), (0.32, 0.028, 0.028), 0)
        cube(bm, (0, -0.16, 0.18), (0.32, 0.028, 0.028), 0)
        for x in (-0.18, 0.18):
            cube(bm, (x, 0.0, 0.18), (0.028, 0.28, 0.028), 0)
        board = cube(bm, (0, 0.0, 0.43), (0.42, 0.38, 0.04), 0)
        bevel(bm, board, 0.006)
        cushion(bm, (0, 0.01, 0.44), (0.38, 0.34, 0.12), 1)
        rail = cube(bm, (0, -0.16, 0.88), (0.38, 0.045, 0.06), 0)
        bevel(bm, rail, 0.01)
        for x in (-0.09, 0.0, 0.09):
            slat = cube(bm, (x, -0.16, 0.66), (0.042, 0.028, 0.36), 0)
            bevel(bm, slat, 0.004)

    return new_mesh("Seat.kit", build, [wood, cloth])


def build_pantry():
    wood = principled("PantryWood", WOOD, 0.5)
    dark = principled("PantryDark", WOOD_DARK, 0.45)

    def build(bm):
        for x in (-0.28, 0.28):
            for y in (-0.2, 0.2):
                cone(bm, (x, y, 0.14), 0.042, 0.03, 0.28, 1, 10)
        carcass = cube(bm, (0, 0.02, 0.88), (0.7, 0.5, 1.32), 0)
        bevel(bm, carcass, 0.01)
        for x in (-0.16, 0.16):
            door = cube(bm, (x, -0.26, 0.86), (0.3, 0.035, 1.12), 1)
            bevel(bm, door, 0.008)
            cone(bm, (x * 0.35, -0.29, 0.86), 0.016, 0.016, 0.025, 0, 8)
        crown = cube(bm, (0, 0, 1.58), (0.78, 0.58, 0.06), 0)
        bevel(bm, crown, 0.008)

    pantry = new_mesh("Pantry.kit", build, [wood, dark])
    crust = principled("LoafCrust", (0.72, 0.48, 0.26, 1), 0.7)

    def loaf(bm):
        cone(bm, (0, 0, 0.08), 0.1, 0.04, 0.12, 0, 12)

    food = new_mesh("Food.kit.loaf", loaf, [crust])
    food.parent = pantry
    food.location = (0, -0.1, 0.7)
    return pantry


def build_sofa():
    cloth = principled("SofaCloth", SOFA, 0.78)
    wood = principled("SofaWood", WOOD_DARK, 0.5)

    def build(bm):
        for x in (-0.7, 0.7):
            for y in (-0.26, 0.26):
                cone(bm, (x, y, 0.08), 0.04, 0.028, 0.16, 1, 10)
        seat = cube(bm, (0, -0.04, 0.26), (1.48, 0.64, 0.26), 0)
        bevel(bm, seat, 0.018)
        back = cube(bm, (0, 0.22, 0.5), (1.48, 0.22, 0.48), 0)
        bevel(bm, back, 0.014)
        for x in (-0.74, 0.74):
            arm = cube(bm, (x, -0.02, 0.36), (0.18, 0.66, 0.32), 0)
            bevel(bm, arm, 0.012)

    return new_mesh("Sofa.kit", build, [cloth, wood])


def build_cupboard():
    wood = principled("CupWood", (0.42, 0.26, 0.15, 1), 0.5)
    metal = principled("CupMetal", METAL, 0.35, 0.45)

    def build(bm):
        for x in (-0.26, 0.26):
            for y in (-0.14, 0.14):
                cone(bm, (x, y, 0.11), 0.034, 0.024, 0.22, 1, 8)
        carcass = cube(bm, (0, 0.01, 0.78), (0.66, 0.4, 1.22), 0)
        bevel(bm, carcass, 0.008)
        for x in (-0.15, 0.15):
            door = cube(bm, (x, -0.21, 0.78), (0.28, 0.03, 1.05), 0)
            bevel(bm, door, 0.006)
        crown = cube(bm, (0, 0, 1.44), (0.74, 0.48, 0.05), 1)
        bevel(bm, crown, 0.006)
        cone(bm, (-0.04, -0.24, 0.8), 0.014, 0.014, 0.02, 1, 8)
        cone(bm, (0.04, -0.24, 0.8), 0.014, 0.014, 0.02, 1, 8)

    return new_mesh("Cupboard.kit", build, [wood, metal])


def build_counter():
    wood = principled("CounterWood", WOOD_DARK, 0.48)
    stone = principled("CounterStone", STONE, 0.42)
    leaf = principled("CounterLeaf", LEAF, 0.6)

    def build(bm):
        cube(bm, (0, 0.04, 0.06), (1.32, 0.5, 0.12), 0)
        carcass = cube(bm, (0, 0, 0.48), (1.4, 0.56, 0.7), 0)
        bevel(bm, carcass, 0.008)
        for x in (-0.45, 0.0, 0.45):
            door = cube(bm, (x, -0.3, 0.48), (0.4, 0.03, 0.58), 0)
            bevel(bm, door, 0.006)
        top = cube(bm, (0, 0, 0.88), (1.48, 0.66, 0.05), 1)
        bevel(bm, top, 0.006)
        cone(bm, (0.5, 0.02, 1.02), 0.05, 0.02, 0.14, 2, 10)
        cone(bm, (0.5, 0.02, 1.14), 0.09, 0.03, 0.1, 2, 12)

    return new_mesh("Counter.kit", build, [wood, stone, leaf])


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
    wood = principled("BenchWood", WOOD, 0.52)
    dark = principled("BenchDark", WOOD_DARK, 0.45)

    def build(bm):
        for x in (-0.52, 0.52):
            leg(bm, x, -0.12, 0.42, 1)
            cone(bm, (x, 0.14, 0.4), 0.034, 0.024, 0.8, 1, 12)
        cube(bm, (0, -0.12, 0.16), (0.96, 0.028, 0.028), 1)
        cube(bm, (0, 0.14, 0.16), (0.96, 0.028, 0.028), 1)
        for y in (-0.1, 0.0, 0.1):
            slat = cube(bm, (0, y, 0.45), (1.18, 0.08, 0.035), 0)
            bevel(bm, slat, 0.004)
        rail = cube(bm, (0, 0.14, 0.76), (1.02, 0.04, 0.05), 0)
        bevel(bm, rail, 0.006)
        cube(bm, (0, 0.14, 0.6), (1.02, 0.028, 0.035), 0)

    return new_mesh("Bench.kit", build, [wood, dark])


BUILDERS = {
    "bed": build_bed,
    "table": build_table,
    "desk": build_desk,
    "seat": build_seat,
    "pantry": build_pantry,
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
        ("pantry", "-fridge"),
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
        if kind not in KIT_FILES:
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
