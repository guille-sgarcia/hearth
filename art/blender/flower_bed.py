"""A planted timber flower bed for Ash House's front yard.

Run:
  blender --background --python art/blender/flower_bed.py
"""

from __future__ import annotations

import os

import bmesh
import bpy

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT = os.path.join(ROOT, "src", "building", "assets", "flower-bed.glb")


def hex_color(value: str) -> tuple[float, float, float, float]:
    value = value.lstrip("#")
    return tuple(int(value[i : i + 2], 16) / 255 for i in (0, 2, 4)) + (1.0,)


def material(name: str, color: str, roughness: float) -> bpy.types.Material:
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = hex_color(color)
    bsdf.inputs["Roughness"].default_value = roughness
    mat["hearth_status"] = "stylized"
    return mat


def mesh(name: str, build, mat: bpy.types.Material) -> bpy.types.Object:
    data = bpy.data.meshes.new(name)
    bm = bmesh.new()
    build(bm)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(data)
    bm.free()
    for poly in data.polygons:
        poly.use_smooth = True
    obj = bpy.data.objects.new(name, data)
    data.materials.append(mat)
    obj["hearth_status"] = "stylized"
    obj["hearth_kind"] = "dressing"
    bpy.context.scene.collection.objects.link(obj)
    return obj


def box(bm, sx, sy, sz, loc):
    res = bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=(sx, sy, sz), verts=res["verts"])
    bmesh.ops.translate(bm, vec=loc, verts=res["verts"])


def cone(bm, r1, r2, depth, loc, segments=8):
    res = bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segments,
        radius1=r1,
        radius2=r2,
        depth=depth,
    )
    bmesh.ops.translate(bm, vec=loc, verts=res["verts"])


def sphere(bm, radius, loc):
    res = bmesh.ops.create_uvsphere(bm, u_segments=8, v_segments=6, radius=radius)
    bmesh.ops.translate(bm, vec=loc, verts=res["verts"])


def build() -> None:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.unit_settings.system = "METRIC"
    timber = material("BedTimber", "#6b4428", 0.72)
    soil = material("BedSoil", "#4a3424", 0.95)
    leaf = material("BedLeaf", "#3c6b38", 0.62)
    blooms = [
        material("BedBloomRose", "#d45368", 0.45),
        material("BedBloomGold", "#e2b03a", 0.45),
        material("BedBloomCream", "#f4f1e8", 0.42),
        material("BedBloomViolet", "#7c4ea8", 0.45),
    ]

    # 1.7 m along local X, 0.48 m deep. Origin sits on the ground at the center.
    def frame(bm):
        for x in (-0.82, 0.82):
            box(bm, 0.06, 0.48, 0.28, (x, 0, 0.14))
        for y in (-0.21, 0.21):
            box(bm, 1.58, 0.06, 0.28, (0, y, 0.14))
        box(bm, 1.64, 0.42, 0.04, (0, 0, 0.02))

    mesh("flower_bed_frame", frame, timber)

    def earth(bm):
        box(bm, 1.52, 0.34, 0.06, (0, 0, 0.09))

    mesh("flower_bed_soil", earth, soil)

    spots = (
        (-0.58, -0.06, 0),
        (-0.28, 0.08, 1),
        (0.0, -0.04, 2),
        (0.3, 0.07, 3),
        (0.58, -0.05, 0),
        (-0.44, 0.02, 2),
        (0.16, -0.08, 1),
        (0.44, 0.04, 3),
    )

    def foliage(bm):
        for x, y, _ in spots:
            cone(bm, 0.07, 0.02, 0.16, (x, y, 0.2), 6)

    mesh("flower_bed_leaf", foliage, leaf)

    for index, mat in enumerate(blooms):

        def flowers(bm, index=index):
            for x, y, kind in spots:
                if kind != index:
                    continue
                sphere(bm, 0.055, (x, y, 0.3))
                sphere(bm, 0.035, (x + 0.06, y + 0.02, 0.26))

        mesh(f"flower_bed_bloom_{index}", flowers, mat)


def export() -> None:
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    import addon_utils

    addon_utils.enable("io_scene_gltf2")
    bpy.ops.export_scene.gltf(
        filepath=OUT,
        export_format="GLB",
        export_apply=True,
        export_extras=True,
        export_yup=True,
        export_materials="EXPORT",
        use_selection=False,
    )


if __name__ == "__main__":
    build()
    export()
