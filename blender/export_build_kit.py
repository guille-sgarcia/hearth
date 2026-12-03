"""Extra build-kit meshes: hip roof, dormer, chimney, foundation, path, rail, hedge, planted yard, front gate.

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
    """Short brick stack. Design space is glTF Y-up; Blender is Z-up."""
    bm = bmesh.new()

    def put(x0, x1, y0, y1, z0, z1):
        box(bm, x0, x1, -z1, -z0, y0, y1)

    put(-0.34, 0.34, 0.0, 0.82, -0.28, 0.28)
    y = 0.02
    course = 0
    while y < 0.74:
        y1 = min(0.74, y + 0.055)
        stagger = 0.09 if course % 2 else 0.0
        x = -0.36 + stagger
        while x < 0.36:
            x1 = min(0.36, x + 0.18)
            if x1 - x > 0.05:
                put(x, x1, y, y1, 0.28, 0.325)
                put(x, x1, y, y1, -0.325, -0.28)
            x += 0.192
        z = -0.28 + (0.0 if course % 2 else 0.09)
        while z < 0.28:
            z1 = min(0.28, z + 0.16)
            if z1 - z > 0.05:
                put(0.34, 0.385, y, y1, z, z1)
                put(-0.385, -0.34, y, y1, z, z1)
            z += 0.172
        y += 0.069
        course += 1
    put(-0.48, 0.48, 0.78, 0.92, -0.40, 0.40)
    put(-0.40, 0.40, 0.92, 0.99, -0.32, 0.32)
    obj = new_object("Chimney.kit", bm, (0.55, 0.32, 0.24))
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
    """Wood fence, 1 m along X. Blender Z is up. Posts start at Z = 0. Rails end in the posts."""
    bm = bmesh.new()
    post = 0.07
    for x in (-0.5 + post / 2, 0.0, 0.5 - post / 2):
        box(bm, x - post / 2, x + post / 2, -post / 2, post / 2, 0.0, 0.55)
    # From the first post's center to the last, so each rail is let into the post.
    box(bm, -0.5 + post / 2, 0.5 - post / 2, -0.018, 0.018, 0.2, 0.25)
    box(bm, -0.5 + post / 2, 0.5 - post / 2, -0.018, 0.018, 0.42, 0.48)
    obj = new_object("Rail.kit", bm, (0.42, 0.29, 0.18))
    export(obj, "rail.glb")


def hedge():
    """One meter of trimmed hedge. Local +X is the run. The base sits on y=0."""
    bm = bmesh.new()
    box(bm, -0.5, 0.5, 0.0, 0.62, -0.22, 0.22)
    box(bm, -0.47, 0.47, 0.62, 0.78, -0.16, 0.16)
    obj = new_object("Hedge.kit", bm, (0.22, 0.40, 0.18))
    export(obj, "hedge.glb")


def front_gate():
    """Five fence pickets between two posts. No brace and no backing board.

    Posts run below local Z=0. Pickets match the fence: 0.05 m square, from
    the ground to 0.78 m, and they stay inside the posts.
    """
    posts = bmesh.new()
    leaves = bmesh.new()
    for sign in (-1, 1):
        post = 1.21 * sign
        box(posts, post - 0.045, post + 0.045, -0.025, 0.025, -0.22, 0.86)
    span = 2.2
    for i in range(5):
        x = ((i + 0.5) / 5 - 0.5) * span
        # Bottom stays on the fence ground line. Top is cut to the fence top.
        box(leaves, x - 0.025, x + 0.025, -0.12, -0.06, -0.28, 0.22)
    post_obj = new_object("FrontGate.posts", posts, (0.42, 0.29, 0.18))
    leaf_obj = new_object("FrontGate.leaves", leaves, (0.373, 0.518, 0.282))
    leaf_obj.parent = post_obj
    bpy.ops.object.select_all(action="DESELECT")
    post_obj.select_set(True)
    leaf_obj.select_set(True)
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


# Deck top is local y = 0 after glTF export (Blender z = 0). The inner edge is
# local z = 0 and sits in the wall. The rail stands on that deck, 0.92 m tall,
# and its side posts run back into the wall. Blender is z-up; glTF stores y-up.
BALCONY_RAIL = 0.92


def balcony():
    bm = bmesh.new()
    # glTF is y-up. Blender z is up and Blender -y is glTF +z (out from the wall).
    # The shipped balcony.glb adds two rotated bracket beams from these wall plates
    # to the outer rim. There are no posts down to the ground.

    def gbox(x0, x1, y0, y1, z0, z1):
        box(bm, x0, x1, -z1, -z0, y0, y1)

    w, depth = 0.46, 1.15
    gbox(-(w + 0.02), w + 0.02, -0.1, -0.02, -0.08, 0.06)
    run = depth - 0.08
    for i in range(4):
        z0 = 0.04 + i * (run / 4)
        gbox(-w, w, -0.055, 0.0, z0 + 0.015, z0 + run / 4 - 0.012)
    gbox(-(w + 0.02), w + 0.02, -0.12, 0.015, depth - 0.06, depth)
    for x in (-0.28, 0.28):
        gbox(x - 0.055, x + 0.055, -0.62, -0.05, -0.06, 0.07)
    for x in (-w, w):
        gbox(x - 0.032, x + 0.032, 0.0, BALCONY_RAIL, -0.05, 0.0)
        gbox(x - 0.032, x + 0.032, 0.0, BALCONY_RAIL, depth - 0.07, depth - 0.02)
        gbox(x - 0.024, x + 0.024, 0.42, 0.48, -0.02, depth - 0.03)
        gbox(x - 0.028, x + 0.028, BALCONY_RAIL - 0.045, BALCONY_RAIL, -0.02, depth - 0.03)
    gbox(-w, w, 0.42, 0.48, depth - 0.06, depth - 0.015)
    gbox(-w, w, BALCONY_RAIL - 0.045, BALCONY_RAIL, depth - 0.06, depth - 0.015)
    gbox(-0.028, 0.028, 0.0, BALCONY_RAIL, depth - 0.06, depth - 0.015)
    obj = new_object("Balcony", bm, (0.58, 0.39, 0.26))
    export(obj, "balcony.glb")


def planter_pot():
    """Rim, soil, and leaves. The city copies src/building/assets/planter-pot.glb."""
    from planter_pot import write_planter_pot

    write_planter_pot(os.path.join(OUT, "planter-pot.glb"))


def main():
    os.makedirs(OUT, exist_ok=True)
    for build in (hip, dormer, chimney, foundation, path, rail, hedge, plant, balcony, front_gate):
        reset()
        build()
    planter_pot()


if __name__ == "__main__":
    main()
