"""A stone bird bath for the Ash House front yard.

One glTF in src/building/assets/bird-bath.glb: a pedestal on the ground and a
basin of water on top. The file origin is the center of the base, so a placement
at city y = 0 sits on the lawn. People and other kit files are not rewritten.
"""

import math
import os

import bmesh
import bpy
from mathutils import Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
CITY = os.path.join(ROOT, "public", "models", "cinder-lane.glb")
KIT = os.path.join(ROOT, "src", "building", "assets", "bird-bath.glb")

# West side lawn of Ash House, just behind the front corner. The strip between
# the south fence and the raised foundation is too narrow for the basin.
# glTF Y-up. The base is the origin, so city Y is 0.
PLACE = (3.15, 0.0, 3.7)

STONE = (0.72, 0.70, 0.64, 1)
STONE_DARK = (0.52, 0.50, 0.46, 1)
WATER = (0.45, 0.68, 0.72, 1)


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def principled(name, color, rough=0.55, metal=0.0, alpha=1.0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    node = mat.node_tree.nodes.get("Principled BSDF")
    node.inputs["Base Color"].default_value = color
    node.inputs["Roughness"].default_value = rough
    node.inputs["Metallic"].default_value = metal
    if alpha < 1:
        node.inputs["Alpha"].default_value = alpha
        mat.blend_method = "BLEND"
        mat.use_transparency_overlap = False
    return mat


def finish(obj):
    mesh = obj.data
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


def cylinder(bm, start, end, radius, material, segments=20):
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
    for face in faces:
        face.material_index = material
        face.smooth = True
    return list(faces)


def revolve(bm, profile, material, segments=28):
    """Revolve an XZ profile around Z. profile is (radius, z) pairs, open strip."""
    rings = []
    for radius, z in profile:
        ring = []
        for index in range(segments):
            angle = (index / segments) * math.tau
            ring.append(bm.verts.new((math.cos(angle) * radius, math.sin(angle) * radius, z)))
        rings.append(ring)
    faces = []
    for ring_index in range(len(rings) - 1):
        nxt = ring_index + 1
        for index in range(segments):
            following = (index + 1) % segments
            faces.append(
                bm.faces.new(
                    (
                        rings[ring_index][index],
                        rings[ring_index][following],
                        rings[nxt][following],
                        rings[nxt][index],
                    )
                )
            )
    for face in faces:
        face.material_index = material
        face.smooth = True
    return faces


def build_pedestal(stone, dark):
    def build(bm):
        cube(bm, (0, 0, 0.035), (0.46, 0.46, 0.07), 0)
        cube(bm, (0, 0, 0.09), (0.32, 0.32, 0.04), 1)
        cylinder(bm, (0, 0, 0.11), (0, 0, 0.56), 0.085, 0, 18)
        cube(bm, (0, 0, 0.59), (0.26, 0.26, 0.06), 1)

    return new_mesh("bird-bath.pedestal", build, [stone, dark])


def build_basin(stone):
    def build(bm):
        revolve(
            bm,
            [
                (0.05, 0.62),
                (0.20, 0.625),
                (0.26, 0.70),
                (0.30, 0.76),
                (0.33, 0.78),
                (0.33, 0.74),
                (0.28, 0.66),
                (0.14, 0.62),
                (0.05, 0.62),
            ],
            0,
        )

    return new_mesh("bird-bath.basin", build, [stone])


def build_water(water):
    def build(bm):
        cylinder(bm, (0, 0, 0.70), (0, 0, 0.715), 0.25, 0, 22)

    return new_mesh("bird-bath.water", build, [water])


def export_kit():
    reset()
    os.makedirs(os.path.dirname(KIT), exist_ok=True)
    stone = principled("BathStone", STONE, 0.62)
    dark = principled("BathDark", STONE_DARK, 0.7)
    water = principled("BathWater", WATER, 0.08, 0.0, 0.72)
    root = bpy.data.objects.new("bird-bath", None)
    root.empty_display_size = 0.2
    bpy.context.scene.collection.objects.link(root)
    for obj in (build_pedestal(stone, dark), build_basin(stone), build_water(water)):
        obj.parent = root
    bpy.ops.object.select_all(action="SELECT")
    bpy.context.view_layer.objects.active = root
    bpy.ops.export_scene.gltf(
        filepath=KIT,
        export_format="GLB",
        use_selection=True,
        export_yup=True,
        export_apply=True,
        export_extras=True,
    )
    print("kit", KIT)


def place_in_yard():
    reset()
    bpy.ops.import_scene.gltf(filepath=CITY)
    doomed = [obj for obj in bpy.data.objects if obj.name.startswith("AshYard.bird-bath")]
    for obj in doomed:
        bpy.data.objects.remove(obj, do_unlink=True)
    chunk = bpy.data.objects.get("chunk_ash-house")
    if chunk is None:
        raise SystemExit("chunk_ash-house is missing from the city")
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=KIT)
    imported = [obj for obj in bpy.data.objects if obj not in before]
    gx, gy, gz = PLACE
    empty = bpy.data.objects.new("AshYard.bird-bath", None)
    empty.empty_display_size = 0.25
    bpy.context.scene.collection.objects.link(empty)
    empty.parent = chunk
    # Blender Z-up: city (x, y, z) becomes (x, -z, y).
    empty.location = (gx, -gz, gy)
    empty["hearth_kind"] = "prop"
    empty["hearth_id"] = "ash-bird-bath"
    empty["hearth_status"] = "stylized"
    empty["hearth_note"] = "Ash House yard bird bath. Base sits on the lawn."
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
    export_kit()
    place_in_yard()


if __name__ == "__main__":
    main()
