"""A flat doormat for the Ash House step.

The mesh is original. It is written to src/building/assets/doormat.glb and
parented onto the stone step in front of the street door. person.glb is not
touched.
"""

import os

import bmesh
import bpy

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
CITY = os.path.join(ROOT, "public", "models", "cinder-lane.glb")
KIT = os.path.join(ROOT, "src", "building", "assets", "doormat.glb")

# Ash House door is at x=10 on the south wall (z=3). In play the old stone step
# is hidden and the covered stoop (porch.glb) stands at the door; its deck is
# lifted to the raised threshold, 0.335 m, and runs from z 1.73 to 3.07. The
# mat lies on that deck just outside the door.
PLACE = (10.0, 0.335, 2.6)

WOOL = (0.55, 0.16, 0.14, 1)
CREAM = (0.90, 0.84, 0.72, 1)
BAND = (0.28, 0.16, 0.12, 1)


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def principled(name, color, rough=0.86):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    node = mat.node_tree.nodes.get("Principled BSDF")
    node.inputs["Base Color"].default_value = color
    node.inputs["Roughness"].default_value = rough
    return mat


def cube(bm, center, size, material):
    made = bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, verts=made["verts"], vec=size)
    bmesh.ops.translate(bm, verts=made["verts"], vec=center)
    faces = {face for vert in made["verts"] for face in vert.link_faces}
    for face in faces:
        face.material_index = material
        face.smooth = True
    return faces


def build_mat():
    wool = principled("Doormat.wool", WOOL)
    cream = principled("Doormat.cream", CREAM, 0.78)
    band = principled("Doormat.band", BAND, 0.7)
    bm = bmesh.new()
    # Field sits on z=0. Width is local X, depth is local Y.
    cube(bm, (0.0, 0.0, 0.008), (0.86, 0.46, 0.016), 0)
    cube(bm, (0.0, 0.255, 0.011), (0.98, 0.06, 0.018), 1)
    cube(bm, (0.0, -0.255, 0.011), (0.98, 0.06, 0.018), 1)
    cube(bm, (0.46, 0.0, 0.011), (0.06, 0.46, 0.018), 2)
    cube(bm, (-0.46, 0.0, 0.011), (0.06, 0.46, 0.018), 2)
    # A few ribs so the pile reads as cloth, still flat on the step.
    for index, y in enumerate((-0.16, -0.05, 0.06, 0.17)):
        cube(bm, (0.0, y, 0.017), (0.78, 0.018, 0.006), 0 if index % 2 == 0 else 1)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("Doormat")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new("Doormat", mesh)
    for mat in (wool, cream, band):
        mesh.materials.append(mat)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def export_one(obj, path):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.gltf(
        filepath=path,
        export_format="GLB",
        use_selection=True,
        export_apply=True,
        export_yup=True,
    )


def export_kit():
    reset()
    os.makedirs(os.path.dirname(KIT), exist_ok=True)
    obj = build_mat()
    export_one(obj, KIT)
    print("kit", KIT)


def place_in_city():
    reset()
    bpy.ops.import_scene.gltf(filepath=CITY)
    doomed = [obj for obj in bpy.data.objects if obj.name.startswith("AshDoormat")]
    for obj in doomed:
        bpy.data.objects.remove(obj, do_unlink=True)
    chunk = bpy.data.objects.get("chunk_ash-house")
    if chunk is None:
        raise SystemExit("chunk_ash-house is missing from the city")
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=KIT)
    imported = [obj for obj in bpy.data.objects if obj not in before]
    empty = bpy.data.objects.new("AshDoormat", None)
    empty.empty_display_size = 0.2
    bpy.context.scene.collection.objects.link(empty)
    empty.parent = chunk
    gx, gy, gz = PLACE
    empty.location = (gx, -gz, gy)
    empty.rotation_euler[2] = 0.0
    empty["hearth_kind"] = "prop"
    empty["hearth_id"] = "ash-doormat"
    empty["hearth_status"] = "stylized"
    empty["hearth_note"] = "Doormat on the Ash House step"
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
    print("city", CITY, "at", PLACE)


def main():
    export_kit()
    place_in_city()


if __name__ == "__main__":
    main()
