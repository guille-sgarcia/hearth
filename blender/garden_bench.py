"""Garden bench for the yard.

A wooden seat, a slatted back, and four posts whose bottoms sit on z = 0.
Exported to src/building/assets/garden-bench.glb. People and the city are left alone.
"""

import os

import bmesh
import bpy

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
OUT = os.path.join(ROOT, "src", "building", "assets", "garden-bench.glb")

TEAK = (0.55, 0.36, 0.18, 1)
TEAK_DEEP = (0.38, 0.24, 0.13, 1)
IRON = (0.22, 0.24, 0.26, 1)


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


def build_garden_bench():
    teak = principled("GardenTeak", TEAK, 0.58)
    deep = principled("GardenTeakDeep", TEAK_DEEP, 0.5)
    iron = principled("GardenIron", IRON, 0.42, 0.45)

    def post(bm, x, y, height, material):
        """A post standing on the ground. The bottom face is z = 0."""
        cube(bm, (x, y, height * 0.5), (0.07, 0.07, height), material)

    def build(bm):
        for x in (-0.64, 0.64):
            post(bm, x, -0.22, 0.48, 2)
            post(bm, x, 0.22, 0.92, 2)
            cube(bm, (x, 0.0, 0.14), (0.045, 0.4, 0.035), 2)
            cube(bm, (x, -0.02, 0.52), (0.06, 0.46, 0.04), 0)
        for index, y in enumerate((-0.16, -0.05, 0.06, 0.16)):
            cube(bm, (0.0, y, 0.46), (1.22, 0.07, 0.028), 0 if index % 2 == 0 else 1)
        for z in (0.62, 0.74, 0.86):
            cube(bm, (0.0, 0.24, z), (1.22, 0.028, 0.07), 0)

    obj = new_mesh("GardenBench.kit", build, [teak, deep, iron])
    obj["hearth_kind"] = "prop"
    obj["hearth_note"] = "Garden bench. Legs meet the ground."
    low = min(vert.co.z for vert in obj.data.vertices)
    if abs(low) > 1e-5:
        raise SystemExit(f"legs float at z={low}")
    return obj


def export_one(obj, path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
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


def main():
    reset()
    export_one(build_garden_bench(), OUT)
    print("garden bench", OUT)


if __name__ == "__main__":
    main()
