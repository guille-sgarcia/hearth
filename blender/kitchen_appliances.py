"""Original Hearth kitchen appliances.

Each appliance is one smooth mesh in src/building/assets. The same files are
parented into Ash House so the cards and the kitchen are the same models.
Signed kit pieces, people, and public/models/props are not touched.
"""

import math
import os

import bmesh
import bpy
from mathutils import Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
CITY = os.path.join(ROOT, "public", "models", "cinder-lane.glb")
KIT = os.path.join(ROOT, "src", "building", "assets")

CREAM = (0.90, 0.86, 0.78, 1)
CREAM_DEEP = (0.78, 0.72, 0.62, 1)
IRON = (0.16, 0.15, 0.14, 1)
BRASS = (0.72, 0.55, 0.28, 1)
GLASS = (0.12, 0.16, 0.18, 1)
WOOD = (0.50, 0.30, 0.16, 1)
WOOD_DARK = (0.30, 0.17, 0.10, 1)
STONE = (0.80, 0.77, 0.70, 1)
COPPER = (0.62, 0.38, 0.24, 1)

# glTF Y-up. The run is the north wall of the Ash House kitchen (z = 8.15),
# facing into the room. Backs meet that wall. The microwave sits on the counter.
# The hood is mounted on the wall above the range. Yaw 180 turns the front south.
PLACEMENTS = (
    ("fridge", 4.55, 0.34, 7.695, 180),
    ("wall-oven", 5.23, 0.34, 7.74, 180),
    ("dishwasher", 5.86, 0.34, 7.74, 180),
    ("sink", 6.83, 0.34, 7.74, 180),
    ("microwave", 7.17, 1.24, 7.72, 180),
    ("range", 7.88, 0.34, 7.71, 180),
    ("hood", 7.88, 2.02, 7.822, 180),
    ("bin", 8.49, 0.34, 7.84, 180),
)


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def principled(name, color, rough=0.5, metal=0.0):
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


def mark(bm, faces, material):
    for face in faces:
        face.material_index = material
        face.smooth = True
    return faces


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


def ring(bm, x, y, z, major, minor, material, segments=18, tube=6):
    """A burner ring. This Blender has no bmesh torus operator."""
    rings = []
    for index in range(segments):
        angle = (index / segments) * math.tau
        ring_verts = []
        for step in range(tube):
            around = (step / tube) * math.tau
            radius = major + math.cos(around) * minor
            ring_verts.append(
                bm.verts.new(
                    (
                        x + math.cos(angle) * radius,
                        y + math.sin(angle) * radius,
                        z + math.sin(around) * minor,
                    )
                )
            )
        rings.append(ring_verts)
    faces = []
    for index in range(segments):
        nxt = (index + 1) % segments
        for step in range(tube):
            following = (step + 1) % tube
            faces.append(bm.faces.new((rings[index][step], rings[nxt][step], rings[nxt][following], rings[index][following])))
    return mark(bm, faces, material)


def bevel(bm, faces, offset):
    edges = {edge for face in faces for edge in face.edges}
    bmesh.ops.bevel(bm, geom=list(edges), offset=offset, segments=2, affect="EDGES")


def export_one(obj, path):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.gltf(
        filepath=path,
        export_format="GLB",
        use_selection=True,
        export_yup=True,
        export_apply=True,
        export_extras=True,
    )


def build_fridge():
    """Tall enamel cold cupboard: freezer over a full door. Not the wood larder."""
    cream = principled("FridgeCream", CREAM, 0.32)
    deep = principled("FridgeDeep", CREAM_DEEP, 0.4)
    iron = principled("FridgeIron", IRON, 0.45, 0.35)
    brass = principled("FridgeBrass", BRASS, 0.32, 0.65)

    def build(bm):
        cube(bm, (0, 0.02, 0.04), (0.60, 0.54, 0.08), 2)
        body = cube(bm, (0, 0.015, 0.93), (0.70, 0.62, 1.66), 0)
        bevel(bm, body, 0.008)
        freezer = cube(bm, (0, -0.318, 1.46), (0.64, 0.028, 0.46), 1)
        bevel(bm, freezer, 0.006)
        door = cube(bm, (0, -0.318, 0.68), (0.64, 0.028, 1.00), 1)
        bevel(bm, door, 0.006)
        cube(bm, (0, -0.336, 1.46), (0.54, 0.008, 0.34), 0)
        cube(bm, (0, -0.336, 0.68), (0.54, 0.008, 0.84), 0)
        cylinder(bm, (0.24, -0.30, 1.28), (0.24, -0.30, 1.64), 0.012, 3, 10)
        cylinder(bm, (0.24, -0.30, 0.42), (0.24, -0.30, 0.94), 0.012, 3, 10)
        cube(bm, (0, -0.308, 1.175), (0.66, 0.012, 0.018), 2)

    return new_mesh("Fridge.kit", build, [cream, deep, iron, brass])


def build_range():
    """Cook range: four iron burners, a glass oven door, brass knobs."""
    cream = principled("RangeCream", CREAM, 0.34)
    iron = principled("RangeIron", IRON, 0.42, 0.4)
    brass = principled("RangeBrass", BRASS, 0.3, 0.7)
    glass = principled("RangeGlass", GLASS, 0.12, 0.15)

    def build(bm):
        cube(bm, (0, 0.02, 0.04), (0.66, 0.52, 0.08), 1)
        body = cube(bm, (0, 0.0, 0.50), (0.76, 0.62, 0.84), 0)
        bevel(bm, body, 0.006)
        door = cube(bm, (0, -0.325, 0.40), (0.58, 0.02, 0.46), 0)
        bevel(bm, door, 0.005)
        cube(bm, (0, -0.338, 0.42), (0.40, 0.008, 0.28), 3)
        cylinder(bm, (-0.22, -0.34, 0.22), (0.22, -0.34, 0.22), 0.011, 2, 10)
        cube(bm, (0, -0.322, 0.74), (0.70, 0.02, 0.10), 1)
        for x in (-0.24, -0.12, 0.0, 0.12, 0.24):
            cylinder(bm, (x, -0.34, 0.74), (x, -0.30, 0.74), 0.016, 2, 10)
        top = cube(bm, (0, 0.0, 0.915), (0.72, 0.56, 0.03), 1)
        bevel(bm, top, 0.004)
        cube(bm, (0, 0.22, 1.00), (0.74, 0.06, 0.14), 0)
        for x in (-0.18, 0.18):
            for y in (-0.10, 0.12):
                ring(bm, x, y, 0.945, 0.075, 0.008, 1)
                cube(bm, (x, y, 0.948), (0.16, 0.012, 0.008), 1)
                cube(bm, (x, y, 0.952), (0.012, 0.16, 0.008), 1)

    return new_mesh("Range.kit", build, [cream, iron, brass, glass])


def build_wall_oven():
    """Floor column with the oven at chest height, a drawer under it."""
    cream = principled("OvenCream", CREAM, 0.34)
    iron = principled("OvenIron", IRON, 0.4, 0.35)
    brass = principled("OvenBrass", BRASS, 0.3, 0.65)
    glass = principled("OvenGlass", GLASS, 0.12, 0.12)

    def build(bm):
        cube(bm, (0, 0.02, 0.035), (0.54, 0.48, 0.07), 1)
        body = cube(bm, (0, 0.0, 0.72), (0.62, 0.56, 1.30), 0)
        bevel(bm, body, 0.006)
        drawer = cube(bm, (0, -0.292, 0.28), (0.50, 0.02, 0.22), 0)
        bevel(bm, drawer, 0.004)
        cylinder(bm, (-0.12, -0.31, 0.28), (0.12, -0.31, 0.28), 0.01, 2, 10)
        door = cube(bm, (0, -0.294, 0.78), (0.50, 0.024, 0.52), 0)
        bevel(bm, door, 0.005)
        cube(bm, (0, -0.310, 0.80), (0.34, 0.008, 0.32), 3)
        cylinder(bm, (-0.16, -0.32, 0.56), (0.16, -0.32, 0.56), 0.011, 2, 10)
        cube(bm, (0, -0.292, 1.14), (0.50, 0.016, 0.08), 1)
        cylinder(bm, (0, -0.31, 1.14), (0, -0.27, 1.14), 0.018, 2, 10)
        for x in (-0.16, 0.0, 0.16):
            cube(bm, (x, -0.286, 1.28), (0.10, 0.01, 0.012), 1)

    return new_mesh("Oven.kit", build, [cream, iron, brass, glass])


def build_dishwasher():
    """Under-counter washer: toe kick, control strip, long pull."""
    cream = principled("WasherCream", CREAM, 0.32)
    iron = principled("WasherIron", IRON, 0.45, 0.3)
    brass = principled("WasherBrass", BRASS, 0.3, 0.65)

    def build(bm):
        cube(bm, (0, 0.02, 0.04), (0.50, 0.46, 0.08), 1)
        body = cube(bm, (0, 0.0, 0.48), (0.60, 0.56, 0.80), 0)
        bevel(bm, body, 0.005)
        door = cube(bm, (0, -0.292, 0.42), (0.54, 0.02, 0.58), 0)
        bevel(bm, door, 0.004)
        cube(bm, (0, -0.294, 0.76), (0.56, 0.018, 0.07), 1)
        for x in (-0.16, -0.06, 0.06):
            cylinder(bm, (x, -0.31, 0.76), (x, -0.295, 0.76), 0.012, 2, 8)
        cylinder(bm, (-0.18, -0.312, 0.62), (0.18, -0.312, 0.62), 0.011, 2, 10)

    return new_mesh("Washer.kit", build, [cream, iron, brass])


def build_microwave():
    """A countertop heat box. The origin is the bottom, so it sits on a counter."""
    iron = principled("HeatIron", IRON, 0.4, 0.25)
    glass = principled("HeatGlass", GLASS, 0.14, 0.1)
    brass = principled("HeatBrass", BRASS, 0.32, 0.6)
    dark = principled("HeatDark", WOOD_DARK, 0.45)

    def build(bm):
        for x in (-0.18, 0.18):
            for y in (-0.12, 0.12):
                cube(bm, (x, y, 0.008), (0.04, 0.04, 0.016), 3)
        box = cube(bm, (0, 0.0, 0.16), (0.46, 0.34, 0.28), 0)
        bevel(bm, box, 0.006)
        door = cube(bm, (-0.04, -0.178, 0.16), (0.30, 0.016, 0.22), 1)
        bevel(bm, door, 0.004)
        cube(bm, (0.15, -0.176, 0.16), (0.09, 0.012, 0.22), 0)
        for row, z in enumerate((0.22, 0.16, 0.10)):
            for x in (0.125, 0.175):
                cube(bm, (x, -0.186, z), (0.022, 0.006, 0.018), 2)
        cylinder(bm, (0.05, -0.195, 0.10), (0.05, -0.195, 0.22), 0.008, 2, 8)

    return new_mesh("Heatbox.kit", build, [iron, glass, brass, dark])


def build_sink():
    """A counter with the basin set in one end and a landing for the heat box."""
    wood = principled("SinkWood", WOOD, 0.48)
    dark = principled("SinkDark", WOOD_DARK, 0.45)
    stone = principled("SinkStone", STONE, 0.55)
    basin = principled("SinkBasin", (0.55, 0.58, 0.56, 1), 0.28, 0.15)
    brass = principled("SinkBrass", BRASS, 0.28, 0.7)

    def build(bm):
        cube(bm, (0, 0.02, 0.04), (1.18, 0.46, 0.08), 1)
        body = cube(bm, (0, 0.01, 0.46), (1.30, 0.54, 0.76), 0)
        bevel(bm, body, 0.005)
        # Landing on the left, basin cupboard on the right.
        for x, width in ((-0.34, 0.48), (0.16, 0.28), (0.42, 0.22)):
            door = cube(bm, (x, -0.272, 0.46), (width, 0.02, 0.58), 0)
            bevel(bm, door, 0.004)
            cube(bm, (x, -0.286, 0.46), (width - 0.08, 0.008, 0.42), 1)
        cube(bm, (-0.34, -0.30, 0.46), (0.012, 0.02, 0.16), 4)
        # Stone top. The landing is solid. The basin is a hole with walls.
        cube(bm, (-0.34, 0.0, 0.88), (0.62, 0.56, 0.04), 2)
        cube(bm, (0.55, 0.0, 0.88), (0.20, 0.56, 0.04), 2)
        cube(bm, (0.24, -0.20, 0.88), (0.42, 0.16, 0.04), 2)
        cube(bm, (0.24, 0.20, 0.88), (0.42, 0.16, 0.04), 2)
        cube(bm, (0.24, 0.0, 0.76), (0.36, 0.22, 0.02), 3)
        cube(bm, (0.06, 0.0, 0.82), (0.02, 0.22, 0.12), 3)
        cube(bm, (0.42, 0.0, 0.82), (0.02, 0.22, 0.12), 3)
        cube(bm, (0.24, -0.11, 0.82), (0.36, 0.02, 0.12), 3)
        cube(bm, (0.24, 0.11, 0.82), (0.36, 0.02, 0.12), 3)
        cube(bm, (0, 0.25, 0.96), (1.26, 0.04, 0.10), 0)
        cylinder(bm, (0.24, 0.16, 0.90), (0.24, 0.16, 1.08), 0.016, 4, 10)
        cylinder(bm, (0.24, 0.16, 1.08), (0.24, -0.02, 1.08), 0.014, 4, 10)
        cylinder(bm, (0.24, -0.02, 1.08), (0.24, -0.02, 0.98), 0.012, 4, 10)
        cylinder(bm, (0.16, 0.16, 0.90), (0.16, 0.16, 0.95), 0.012, 4, 8)
        cylinder(bm, (0.32, 0.16, 0.90), (0.32, 0.16, 0.95), 0.012, 4, 8)

    return new_mesh("Sink.kit", build, [wood, dark, stone, basin, brass])


def build_hood():
    """Vent hood. Origin is the underside, so it mounts above a range."""
    cream = principled("HoodCream", CREAM, 0.36)
    copper = principled("HoodCopper", COPPER, 0.38, 0.45)
    iron = principled("HoodIron", IRON, 0.5, 0.3)

    def build(bm):
        canopy = cube(bm, (0, -0.02, 0.12), (0.78, 0.48, 0.22), 0)
        for vert in {vert for face in canopy for vert in face.verts}:
            if vert.co.z > 0.16:
                vert.co.x *= 0.72
                vert.co.y = -0.02 + (vert.co.y + 0.02) * 0.78
        bevel(bm, canopy, 0.008)
        cube(bm, (0, 0.02, 0.46), (0.26, 0.22, 0.42), 1)
        for z in (0.04, 0.08):
            cube(bm, (0, -0.02, z), (0.62, 0.34, 0.012), 2)
        cube(bm, (0, 0.04, 0.02), (0.10, 0.10, 0.02), 1)

    return new_mesh("Hood.kit", build, [cream, copper, iron])


def build_bin():
    """A lidded scrap pail with a pedal. Wider at the rim, feet on the floor."""
    iron = principled("BinIron", (0.28, 0.26, 0.24, 1), 0.4, 0.2)
    dark = principled("BinDark", IRON, 0.45, 0.3)
    brass = principled("BinBrass", BRASS, 0.32, 0.6)

    def build(bm):
        body = cube(bm, (0, 0.0, 0.32), (0.36, 0.32, 0.52), 0)
        top = [vert for vert in {v for face in body for v in face.verts} if vert.co.z > 0.5]
        for vert in top:
            vert.co.x *= 1.08
            vert.co.y *= 1.08
        cube(bm, (0, 0.0, 0.60), (0.42, 0.36, 0.035), 1)
        cube(bm, (0, -0.02, 0.625), (0.38, 0.30, 0.02), 0)
        cylinder(bm, (0, 0.0, 0.58), (0, 0.0, 0.645), 0.012, 2, 10)
        cube(bm, (0, -0.18, 0.025), (0.14, 0.08, 0.02), 2)
        cube(bm, (0, 0.0, 0.012), (0.30, 0.26, 0.024), 1)

    return new_mesh("Bin.kit", build, [iron, dark, brass])


BUILDERS = {
    "fridge": build_fridge,
    "range": build_range,
    "wall-oven": build_wall_oven,
    "dishwasher": build_dishwasher,
    "microwave": build_microwave,
    "sink": build_sink,
    "hood": build_hood,
    "bin": build_bin,
}


def export_kits():
    reset()
    os.makedirs(KIT, exist_ok=True)
    for name, builder in BUILDERS.items():
        obj = builder()
        export_one(obj, os.path.join(KIT, f"{name}.glb"))
        print("kit", name)


def furnish_city():
    reset()
    bpy.ops.import_scene.gltf(filepath=CITY)
    appliance_stems = {"Fridge", "Range", "Oven", "Washer", "Heatbox", "Sink", "Hood", "Bin"}
    doomed = []

    def collect(obj):
        for child in list(obj.children):
            collect(child)
        doomed.append(obj)

    for obj in list(bpy.data.objects):
        if obj.name.startswith("AshKitchen"):
            collect(obj)
    for obj in list(bpy.data.objects):
        stem = obj.name.split(".")[0]
        if stem in appliance_stems and obj not in doomed:
            doomed.append(obj)
    for obj in doomed:
        if obj.name in bpy.data.objects:
            bpy.data.objects.remove(obj, do_unlink=True)
    chunk = bpy.data.objects.get("chunk_ash-house")
    if chunk is None:
        raise SystemExit("chunk_ash-house is missing from the city")
    for name, gx, gy, gz, yaw in PLACEMENTS:
        before = set(bpy.data.objects)
        bpy.ops.import_scene.gltf(filepath=os.path.join(KIT, f"{name}.glb"))
        imported = [obj for obj in bpy.data.objects if obj not in before]
        empty = bpy.data.objects.new(f"AshKitchen.{name}", None)
        empty.empty_display_size = 0.25
        bpy.context.scene.collection.objects.link(empty)
        empty.parent = chunk
        empty.location = (gx, -gz, gy)
        empty.rotation_euler[2] = math.radians(yaw)
        empty["hearth_kind"] = "prop"
        empty["hearth_id"] = f"ash-kitchen-{name}"
        empty["hearth_status"] = "stylized"
        empty["hearth_note"] = "Ash House kitchen appliance"
        roots = [obj for obj in imported if obj.parent not in imported]
        for obj in roots:
            obj.parent = empty
            obj.location = (0.0, 0.0, 0.0)
            obj.rotation_euler = (0.0, 0.0, 0.0)
            obj.scale = (1.0, 1.0, 1.0)
    bpy.ops.export_scene.gltf(
        filepath=CITY,
        export_format="GLB",
        export_yup=True,
        export_extras=True,
    )
    print("city", CITY)


def main():
    export_kits()
    furnish_city()


if __name__ == "__main__":
    main()
