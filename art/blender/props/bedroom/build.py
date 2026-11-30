"""Build Hearth's bedroom catalog and export one glTF file per object.

    blender --background --python art/blender/props/bedroom/build.py -- export
    blender --background --python art/blender/props/bedroom/build.py -- render

An optional name list limits the run to those ids. Authoring stays in
Blender; this file only drives it.
"""

from __future__ import annotations

import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import bpy
import mathutils

from kit import Kit, enable_gltf, fresh, palette
from pieces import BUILDERS

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", "..", ".."))
OUT_DIR = os.path.join(ROOT, "public", "models", "props", "bedroom")
TILE_DIR = os.environ.get("HEARTH_BEDROOM_TILES", os.path.join("/tmp", "hearth-bedroom-tiles"))


def selected_ids(args: list[str]) -> set[str] | None:
    names = [arg for arg in args if not arg.startswith("-")]
    return set(names) if names else None


def build_one(slug: str, builder) -> bpy.types.Object:
    fresh()
    kit = Kit()
    palette(kit)
    builder(kit)
    obj = kit.to_object(slug.replace("-", "_"))
    obj["hearth_id"] = slug
    mesh = obj.data
    print(f"{slug}: {len(mesh.vertices)} verts, {len(mesh.polygons)} faces, {len(mesh.materials)} materials")
    return obj


def export_one(slug: str, builder) -> str:
    enable_gltf()
    obj = build_one(slug, builder)
    os.makedirs(OUT_DIR, exist_ok=True)
    path = os.path.join(OUT_DIR, f"{slug}.glb")
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.gltf(
        filepath=path,
        export_format="GLB",
        export_apply=True,
        export_extras=True,
        export_yup=True,
        export_materials="EXPORT",
        export_image_format="AUTO",
        use_selection=True,
    )
    print(f"exported {path}")
    return path


def look_at(camera: bpy.types.Object, target: mathutils.Vector) -> None:
    direction = target - camera.location
    camera.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()


def render_one(slug: str, builder) -> str:
    obj = build_one(slug, builder)
    scene = bpy.context.scene
    # Headless machines here have no EGL, so the catalog renders on Cycles CPU.
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 24
    scene.cycles.use_denoising = True
    try:
        scene.view_settings.view_transform = "AgX"
    except TypeError:
        scene.view_settings.view_transform = "Filmic"

    world = bpy.data.worlds.new("Studio")
    scene.world = world
    world.use_nodes = True
    background = world.node_tree.nodes["Background"]
    background.inputs["Color"].default_value = (0.93, 0.87, 0.78, 1.0)
    background.inputs["Strength"].default_value = 0.45

    corners = [obj.matrix_world @ mathutils.Vector(corner) for corner in obj.bound_box]
    minimum = mathutils.Vector((min(c.x for c in corners), min(c.y for c in corners), min(c.z for c in corners)))
    maximum = mathutils.Vector((max(c.x for c in corners), max(c.y for c in corners), max(c.z for c in corners)))
    center = (minimum + maximum) * 0.5
    size = maximum - minimum
    flat = size.z < max(size.x, size.y) * 0.22
    direction = mathutils.Vector((0.85, -1.05, 1.25 if flat else 0.72)).normalized()

    light_key = bpy.data.lights.new("key", "AREA")
    light_key.energy = 280
    light_key.size = 2.4
    light_key.color = (1.0, 0.93, 0.84)
    key = bpy.data.objects.new("key", light_key)
    bpy.context.scene.collection.objects.link(key)
    key.location = center + mathutils.Vector((2.4, -2.2, 2.8))
    look_at(key, center)

    light_fill = bpy.data.lights.new("fill", "AREA")
    light_fill.energy = 90
    light_fill.size = 3.0
    light_fill.color = (0.85, 0.9, 1.0)
    fill = bpy.data.objects.new("fill", light_fill)
    bpy.context.scene.collection.objects.link(fill)
    fill.location = center + mathutils.Vector((-2.4, -1.4, 1.6))
    look_at(fill, center)

    ground = bpy.data.meshes.new("ground")
    span = max(size.x, size.y, size.z, 1.0) * 4
    verts = [(-span, -span, -0.002), (span, -span, -0.002), (span, span, -0.002), (-span, span, -0.002)]
    ground.from_pydata(verts, [], [(0, 1, 2, 3)])
    ground_obj = bpy.data.objects.new("ground", ground)
    bpy.context.scene.collection.objects.link(ground_obj)
    floor_mat = bpy.data.materials.new("Floor")
    floor_mat.use_nodes = True
    floor_mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.90, 0.84, 0.75, 1)
    floor_mat.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.85
    ground_obj.data.materials.append(floor_mat)

    camera_data = bpy.data.cameras.new("catalog")
    camera_data.type = "ORTHO"
    camera = bpy.data.objects.new("catalog", camera_data)
    bpy.context.scene.collection.objects.link(camera)
    scene.camera = camera
    distance = max(size.x, size.y, size.z, 0.4) * 3.2
    camera.location = center + direction * distance
    look_at(camera, center)
    bpy.context.view_layer.update()
    inverse = camera.matrix_world.inverted()
    projected = [inverse @ corner for corner in corners]
    span_x = max(point.x for point in projected) - min(point.x for point in projected)
    span_y = max(point.y for point in projected) - min(point.y for point in projected)
    aspect = 640 / 560
    camera_data.sensor_fit = "HORIZONTAL"
    camera_data.ortho_scale = max(span_x, span_y * aspect) * 1.28

    scene.render.resolution_x = 640
    scene.render.resolution_y = 560
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.film_transparent = False
    os.makedirs(TILE_DIR, exist_ok=True)
    path = os.path.join(TILE_DIR, f"{slug}.png")
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    print(f"rendered {path}")
    return path


def main() -> None:
    argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    command = argv[0] if argv else "export"
    chosen = selected_ids(argv[1:])
    ran = 0
    for slug, _label, builder in BUILDERS:
        if chosen is not None and slug not in chosen:
            continue
        if command == "export":
            export_one(slug, builder)
        elif command == "render":
            render_one(slug, builder)
        else:
            raise SystemExit(f"unknown command {command}")
        ran += 1
    if ran == 0:
        raise SystemExit("no bedroom pieces matched")
    print(f"HEARTH_BEDROOM_{command.upper()}_OK {ran}")


if __name__ == "__main__":
    try:
        main()
    except Exception:
        import traceback

        traceback.print_exc()
        sys.exit(1)
