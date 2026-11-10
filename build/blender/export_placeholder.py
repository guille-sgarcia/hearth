# Run with Blender, not another modeler:
# blender --background --python build/blender/export_placeholder.py
#
# Builds the labeled placeholder neighborhood in Blender and writes one
# glTF binary per streamed mesh. The desktop app loads those files.

import json
import math
from pathlib import Path

import bmesh
import bpy

ROOT = Path(__file__).resolve().parents[1]
LAYOUT_PATH = ROOT / "runtime" / "placeholder-layout.json"
BLEND_PATH = ROOT / "assets" / "city.blend"
MESH_DIR = ROOT / "assets" / "meshes"


def srgb(hex_color):
    value = hex_color.lstrip("#")
    return tuple(int(value[index : index + 2], 16) / 255 for index in (0, 2, 4))


def material(name, hex_color, roughness):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*srgb(hex_color), 1)
    bsdf.inputs["Roughness"].default_value = roughness
    return mat


def finish_mesh(bm, name, materials, location):
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    for item in materials:
        mesh.materials.append(item)
    obj = bpy.data.objects.new(name, mesh)
    obj.location = location
    bpy.context.scene.collection.objects.link(obj)
    return obj


def add_box(bm, width, depth, height, z0, material_index):
    half_w = width / 2
    half_d = depth / 2
    coords = [
        (-half_w, -half_d, z0),
        (half_w, -half_d, z0),
        (half_w, half_d, z0),
        (-half_w, half_d, z0),
        (-half_w, -half_d, z0 + height),
        (half_w, -half_d, z0 + height),
        (half_w, half_d, z0 + height),
        (-half_w, half_d, z0 + height),
    ]
    verts = [bm.verts.new(coord) for coord in coords]
    bm.verts.ensure_lookup_table()
    quads = (
        (0, 1, 2, 3),
        (4, 7, 6, 5),
        (0, 4, 5, 1),
        (1, 5, 6, 2),
        (2, 6, 7, 3),
        (3, 7, 4, 0),
    )
    for quad in quads:
        face = bm.faces.new([verts[index] for index in quad])
        face.material_index = material_index
        face.smooth = False


def add_roof(bm, width, depth, height, z0, material_index):
    half_w = width / 2
    half_d = depth / 2
    verts = [
        bm.verts.new((-half_w, -half_d, z0)),
        bm.verts.new((half_w, -half_d, z0)),
        bm.verts.new((half_w, half_d, z0)),
        bm.verts.new((-half_w, half_d, z0)),
        bm.verts.new((0, 0, z0 + height)),
    ]
    bm.verts.ensure_lookup_table()
    for tri in ((0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)):
        face = bm.faces.new([verts[index] for index in tri])
        face.material_index = material_index
        face.smooth = False


def build_prop(prop):
    bm = bmesh.new()
    if prop["kind"] == "building":
        wall = material(f"{prop['id']}-wall", prop["color"], 0.72)
        roof = material(f"{prop['id']}-roof", prop["roof"], 0.62)
        add_box(bm, prop["w"], prop["d"], prop["h"], 0, 0)
        roof_height = max(1.4, prop["h"] * 0.42)
        add_roof(bm, prop["w"] + 0.6, prop["d"] + 0.6, roof_height, prop["h"], 1)
        return finish_mesh(bm, prop["id"], (wall, roof), (0, 0, 0))
    surface = material(prop["id"], prop["color"], 0.84)
    add_box(bm, prop["w"], prop["d"], prop["h"], 0, 0)
    return finish_mesh(bm, prop["id"], (surface,), (0, 0, 0))


def build_ground(chunk_size):
    bm = bmesh.new()
    grass = material("ground-chunk", "#6f8f55", 0.9)
    segments = 16
    rows = []
    for iz in range(segments + 1):
        row = []
        # Blender is Z-up. glTF export maps (x, y, z) to (x, z, -y), so negative
        # Blender Y becomes positive glTF Z and the chunk occupies 0..size.
        for ix in range(segments + 1):
            x = chunk_size * ix / segments
            y = -chunk_size * iz / segments
            edge = min(ix, segments - ix, iz, segments - iz) / (segments / 2)
            bump = edge * (0.22 * math.sin(x * 0.11) + 0.16 * math.cos(y * 0.09))
            row.append(bm.verts.new((x, y, bump)))
        rows.append(row)
    bm.verts.ensure_lookup_table()
    for iz in range(segments):
        for ix in range(segments):
            face = bm.faces.new(
                (rows[iz][ix], rows[iz][ix + 1], rows[iz + 1][ix + 1], rows[iz + 1][ix])
            )
            face.material_index = 0
            face.smooth = True
    return finish_mesh(bm, "ground-chunk", (grass,), (0, 0, 0))


def export_object(obj, destination):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    with bpy.context.temp_override(active_object=obj, selected_objects=[obj]):
        bpy.ops.export_scene.gltf(
            filepath=str(destination),
            export_format="GLB",
            use_selection=True,
            export_apply=True,
            export_yup=True,
            export_cameras=False,
            export_lights=False,
            export_extras=False,
        )


def main():
    layout = json.loads(LAYOUT_PATH.read_text())
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1
    scene["hearth_placeholder"] = True
    scene["hearth_note"] = "Placeholder neighborhood modeled in Blender. Not the final city."

    objects = [build_ground(layout["chunkSize"])]
    objects.extend(build_prop(prop) for prop in layout["content"])

    MESH_DIR.mkdir(parents=True, exist_ok=True)
    BLEND_PATH.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_PATH))
    for obj in objects:
        export_object(obj, MESH_DIR / f"{obj.name}.glb")
        print(f"exported {obj.name}.glb")


if __name__ == "__main__":
    main()
