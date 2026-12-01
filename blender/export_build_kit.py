"""Extra build-kit meshes: hip roof, dormer, chimney, foundation, path, rail, planted yard, front gate.

Run: blender --background --python blender/export_build_kit.py
"""

import math
import os

import bmesh
import bpy


ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
OUT = os.path.join(ROOT, "src", "building", "assets")


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def new_object(name, bm, color):
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    principled = mat.node_tree.nodes.get("Principled BSDF")
    if principled is not None:
        principled.inputs["Base Color"].default_value = (*color, 1)
        principled.inputs["Roughness"].default_value = 0.72
    mesh.materials.append(mat)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def box(bm, x0, x1, y0, y1, z0, z1):
    verts = [bm.verts.new((x, y, z)) for x, y, z in (
        (x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1),
        (x0, y1, z0), (x1, y1, z0), (x1, y1, z1), (x0, y1, z1),
    )]
    faces = [
        (0, 1, 2, 3), (4, 7, 6, 5),
        (0, 4, 5, 1), (1, 5, 6, 2),
        (2, 6, 7, 3), (3, 7, 4, 0),
    ]
    for face in faces:
        bm.faces.new([verts[index] for index in face])


def export(obj, filename):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    path = os.path.join(OUT, filename)
    bpy.ops.export_scene.gltf(filepath=path, export_format="GLB", use_selection=True, export_apply=True)
    print("exported", path)


def hip():
    bm = bmesh.new()
    # A 1 m run, 4 m deep, ridge at 1.2. The ends pinch in so it is not a gable.
    box(bm, 0.0, 1.0, 0.0, 0.08, -2.0, 2.0)
    box(bm, 0.18, 0.82, 0.08, 1.2, -0.08, 0.08)
    for end, sign in ((0.0, 1), (1.0, -1)):
        box(bm, end, end + sign * 0.22, 0.2, 0.85, -1.15, 1.15)
    obj = new_object("Roof.hip", bm, (0.55, 0.28, 0.22))
    export(obj, "hip.glb")


def dormer():
    bm = bmesh.new()
    box(bm, -0.35, 0.35, 0.0, 0.55, -0.08, 0.42)
    box(bm, -0.4, 0.4, 0.5, 0.62, -0.12, 0.5)
    box(bm, -0.18, 0.18, 0.12, 0.42, 0.28, 0.34)
    obj = new_object("Dormer.kit", bm, (0.93, 0.89, 0.82))
    export(obj, "dormer.glb")


def chimney():
    bm = bmesh.new()
    box(bm, -0.16, 0.18, 0.0, 0.85, -0.16, 0.18)
    box(bm, -0.2, 0.22, 0.78, 0.92, -0.2, 0.22)
    obj = new_object("Chimney.kit", bm, (0.42, 0.34, 0.3))
    export(obj, "chimney.glb")


def foundation():
    bm = bmesh.new()
    box(bm, -0.5, 0.5, -0.5, 0.5, -0.5, 0.5)
    obj = new_object("Foundation.pad", bm, (0.55, 0.52, 0.48))
    export(obj, "foundation.glb")


def path():
    bm = bmesh.new()
    board = -0.45
    while board < 0.45:
        box(bm, -0.5, 0.5, -0.02, 0.02, board, min(0.5, board + 0.16))
        board += 0.2
    obj = new_object("Path.kit", bm, (0.76, 0.7, 0.62))
    export(obj, "path.glb")


def rail():
    bm = bmesh.new()
    box(bm, -0.5, 0.5, 0.42, 0.48, -0.03, 0.03)
    box(bm, -0.5, 0.5, 0.18, 0.22, -0.025, 0.025)
    for x in (-0.48, 0.0, 0.48):
        box(bm, x - 0.03, x + 0.03, 0.0, 0.5, -0.03, 0.03)
    obj = new_object("Rail.kit", bm, (0.42, 0.29, 0.18))
    export(obj, "rail.glb")


def front_gate():
    """A rectangular picket leaf whose edges are the two posts.

    Posts run below local Z=0. Pickets match the fence and sit on a bottom rail
    under a top rail. The brace runs from the bottom of the left post to the top
    of the right post and stops at those posts.
    """
    posts = bmesh.new()
    leaves = bmesh.new()
    hardware = bmesh.new()
    for sign in (-1, 1):
        post = 1.21 * sign
        box(posts, post - 0.045, post + 0.045, -0.025, 0.025, -0.22, 0.86)
    # Open pickets, fence spacing (about 0.24 m), between a bottom rail and a top rail.
    # No solid board behind them. Everything stays inside the posts.
    box(leaves, -1.15, 1.15, -0.018, 0.018, 0.0, 0.06)
    box(leaves, -1.15, 1.15, -0.018, 0.018, 0.72, 0.78)
    span = 2.30
    count = max(4, int(span / 0.24))
    for i in range(count):
        x = ((i + 0.5) / count - 0.5) * span
        box(leaves, x - 0.025, x + 0.025, -0.025, 0.025, 0.04, 0.74)
    # Brace meets each post and does not pass the outer face.
    steps = 12
    for i in range(steps):
        t = (i + 0.5) / steps
        bx = -1.14 + 2.20 * t
        bz = 0.08 + 0.62 * t
        box(hardware, bx - 0.025, bx + 0.025, -0.018, 0.018, bz - 0.02, bz + 0.02)
    post_obj = new_object("FrontGate.posts", posts, (0.42, 0.29, 0.18))
    leaf_obj = new_object("FrontGate.leaves", leaves, (0.373, 0.518, 0.282))
    hard_obj = new_object("FrontGate.hardware", hardware, (0.55, 0.36, 0.20))
    leaf_obj.parent = post_obj
    hard_obj.parent = post_obj
    for obj in (post_obj, leaf_obj, hard_obj):
        obj.select_set(False)
    bpy.ops.object.select_all(action="DESELECT")
    post_obj.select_set(True)
    leaf_obj.select_set(True)
    hard_obj.select_set(True)
    bpy.context.view_layer.objects.active = post_obj
    path = os.path.join(OUT, "front-gate.glb")
    bpy.ops.export_scene.gltf(filepath=path, export_format="GLB", use_selection=True, export_apply=True)
    print("exported", path)


def plant():
    bm = bmesh.new()
    box(bm, -0.5, 0.5, 0.0, 0.04, -0.5, 0.5)
    for x in (-0.22, 0.05, 0.28):
        for z in (-0.2, 0.12):
            box(bm, x, x + 0.06, 0.04, 0.22, z, z + 0.05)
    obj = new_object("Plant.kit", bm, (0.38, 0.55, 0.28))
    export(obj, "plant.glb")


def main():
    os.makedirs(OUT, exist_ok=True)
    for build in (hip, dormer, chimney, foundation, path, rail, plant, front_gate):
        reset()
        build()


if __name__ == "__main__":
    main()
