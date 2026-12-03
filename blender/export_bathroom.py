"""Original bathroom fixtures for Ash House. Binary glTF, one mesh each.

Blender Z is up. The front of each piece is local -Y, which becomes glTF +Z.
The origin sits on the floor, and every vertex stays at or above it.
"""

import os

import bmesh
import bpy

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
OUT = os.path.join(ROOT, "src", "building", "assets")

PORCELAIN = (0.93, 0.94, 0.95, 1)
CHROME = (0.72, 0.74, 0.76, 1)
GLASS = (0.75, 0.86, 0.9, 1)
TILE = (0.82, 0.86, 0.84, 1)
WATER = (0.55, 0.74, 0.82, 1)


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def principled(name, color, rough=0.35, metal=0.0, alpha=1.0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    node = mat.node_tree.nodes.get("Principled BSDF")
    node.inputs["Base Color"].default_value = color
    node.inputs["Roughness"].default_value = rough
    node.inputs["Metallic"].default_value = metal
    if alpha < 1:
        node.inputs["Alpha"].default_value = alpha
        mat.blend_method = "BLEND"
    return mat


def finish(obj):
    mesh = obj.data
    for poly in mesh.polygons:
        poly.use_smooth = True
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    low = min(vert.co.z for vert in bm.verts)
    if low < -0.001:
        raise RuntimeError(f"{obj.name} sinks below the floor by {-low:.4f} m")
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
    obj["hearth_kind"] = "prop"
    return finish(obj)


def paint(bm, faces, material):
    for face in faces:
        face.material_index = material
        face.smooth = True


def cube(bm, center, size, material):
    made = bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, verts=made["verts"], vec=size)
    bmesh.ops.translate(bm, verts=made["verts"], vec=center)
    faces = {face for vert in made["verts"] for face in vert.link_faces}
    paint(bm, faces, material)
    return list(faces)


def sphere(bm, center, radius, scale, material, u=18, v=12):
    made = bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=radius)
    bmesh.ops.scale(bm, verts=made["verts"], vec=scale)
    bmesh.ops.translate(bm, verts=made["verts"], vec=center)
    faces = {face for vert in made["verts"] for face in vert.link_faces}
    paint(bm, faces, material)
    return list(faces)


def cone(bm, center, r1, r2, depth, material, segments=16):
    made = bmesh.ops.create_cone(
        bm, cap_ends=True, segments=segments, radius1=r1, radius2=r2, depth=depth
    )
    bmesh.ops.translate(bm, verts=made["verts"], vec=center)
    faces = {face for vert in made["verts"] for face in vert.link_faces}
    paint(bm, faces, material)
    return list(faces)


def build_toilet(bm):
    cube(bm, (0, 0.05, 0.16), (0.36, 0.5, 0.32), 0)
    sphere(bm, (0, -0.06, 0.34), 0.2, (1.0, 1.2, 0.72), 0)
    cube(bm, (0, 0.2, 0.58), (0.32, 0.16, 0.36), 0)
    cube(bm, (0, 0.2, 0.78), (0.34, 0.18, 0.04), 0)
    cube(bm, (0, -0.22, 0.44), (0.28, 0.045, 0.035), 0)
    cube(bm, (0, 0.04, 0.44), (0.28, 0.045, 0.035), 0)
    cube(bm, (-0.15, -0.09, 0.44), (0.045, 0.26, 0.035), 0)
    cube(bm, (0.15, -0.09, 0.44), (0.045, 0.26, 0.035), 0)
    cone(bm, (0.14, 0.2, 0.62), 0.012, 0.012, 0.08, 1, 8)


def build_sink(bm):
    cone(bm, (0, 0.02, 0.36), 0.1, 0.07, 0.7, 0, 14)
    sphere(bm, (0, -0.02, 0.78), 0.2, (1.35, 1.0, 0.45), 0)
    cube(bm, (0, 0.08, 0.9), (0.46, 0.06, 0.28), 0)
    cone(bm, (0, -0.02, 0.98), 0.018, 0.018, 0.16, 1, 10)
    cone(bm, (0, -0.08, 0.9), 0.016, 0.016, 0.12, 1, 10)
    sphere(bm, (0.1, -0.08, 0.9), 0.025, (1, 1, 1), 1, 10, 8)
    sphere(bm, (-0.1, -0.08, 0.9), 0.025, (1, 1, 1), 1, 10, 8)


def build_shower(bm):
    # Stall open toward -Y. A curb sits on the floor; glass starts on that curb.
    cube(bm, (0, 0.40, 0.06), (0.96, 0.12, 0.12), 0)
    cube(bm, (0, -0.40, 0.04), (0.96, 0.12, 0.08), 0)
    cube(bm, (-0.44, 0.0, 0.06), (0.12, 0.70, 0.12), 0)
    cube(bm, (0.44, 0.0, 0.06), (0.12, 0.70, 0.12), 0)
    for x, y in ((-0.44, 0.40), (0.44, 0.40), (-0.44, -0.40), (0.44, -0.40)):
        cube(bm, (x, y, 0.94), (0.05, 0.05, 1.88), 1)
    cube(bm, (0, 0.40, 0.99), (0.78, 0.03, 1.74), 2)
    cube(bm, (-0.44, 0.0, 0.97), (0.015, 0.70, 1.72), 3)
    cube(bm, (0.44, 0.0, 0.97), (0.015, 0.70, 1.72), 3)
    cube(bm, (-0.44, 0.0, 1.86), (0.04, 0.78, 0.035), 1)
    cube(bm, (0.44, 0.0, 1.86), (0.04, 0.78, 0.035), 1)
    cube(bm, (0, 0.40, 1.86), (0.88, 0.04, 0.035), 1)
    cone(bm, (0.22, 0.34, 1.72), 0.018, 0.018, 0.22, 1, 8)
    sphere(bm, (0.08, 0.32, 1.62), 0.055, (1.1, 0.7, 0.7), 1, 12, 8)


def build_tub(bm):
    # Open basin. Walls rise from the floor and a lip forms the rim. No lid.
    cube(bm, (0, 0, 0.07), (1.32, 0.48, 0.14), 0)
    cube(bm, (0, 0.30, 0.26), (1.50, 0.08, 0.44), 0)
    cube(bm, (0, -0.30, 0.26), (1.50, 0.08, 0.44), 0)
    cube(bm, (0.72, 0, 0.26), (0.08, 0.52, 0.44), 0)
    cube(bm, (-0.72, 0, 0.26), (0.08, 0.52, 0.44), 0)
    cube(bm, (0, 0.34, 0.52), (1.66, 0.14, 0.08), 0)
    cube(bm, (0, -0.34, 0.52), (1.66, 0.14, 0.08), 0)
    cube(bm, (0.78, 0, 0.52), (0.14, 0.56, 0.08), 0)
    cube(bm, (-0.78, 0, 0.52), (0.14, 0.56, 0.08), 0)
    cube(bm, (0, 0, 0.20), (1.22, 0.40, 0.03), 4)
    cone(bm, (0.58, 0.0, 0.64), 0.02, 0.02, 0.14, 1, 8)
    sphere(bm, (0.50, 0.0, 0.56), 0.035, (1, 1, 1), 1, 10, 8)
    sphere(bm, (0.62, 0.08, 0.56), 0.025, (1, 1, 1), 1, 8, 6)
    sphere(bm, (0.62, -0.08, 0.56), 0.025, (1, 1, 1), 1, 8, 6)


def export_obj(obj, filename):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    path = os.path.join(OUT, filename)
    bpy.ops.export_scene.gltf(
        filepath=path,
        export_format="GLB",
        use_selection=True,
        export_yup=True,
        export_apply=True,
        export_extras=True,
        export_materials="EXPORT",
    )
    print("wrote", path)


def main():
    os.makedirs(OUT, exist_ok=True)
    pieces = (
        ("Shower.kit", build_shower, ["BathPorcelain", "BathChrome", "BathTile", "BathGlass"], "shower.glb"),
        ("Tub.kit", build_tub, ["BathPorcelain", "BathChrome", "BathTile", "BathGlass", "BathWater"], "tub.glb"),
    )
    colors = {
        "BathPorcelain": (PORCELAIN, 0.28, 0.0, 1),
        "BathChrome": (CHROME, 0.22, 0.85, 1),
        "BathTile": (TILE, 0.55, 0.0, 1),
        "BathGlass": (GLASS, 0.08, 0.0, 0.35),
        "BathWater": (WATER, 0.12, 0.0, 0.72),
    }
    for name, builder, used, filename in pieces:
        reset()
        mats = []
        for key in used:
            color, rough, metal, alpha = colors[key]
            mats.append(principled(key, color, rough, metal, alpha))
        export_obj(new_mesh(name, builder, mats), filename)


if __name__ == "__main__":
    main()
