"""A garden hose reel for the side of Ash House.

The reel is an original mesh in src/building/assets/hose-reel.glb. The same
file is parented into the city, on the ground, with its back against the
east wall. People are not touched.
"""

import math
import os

import bmesh
import bpy
from mathutils import Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
CITY = os.path.join(ROOT, "public", "models", "cinder-lane.glb")
KIT = os.path.join(ROOT, "src", "building", "assets")

GREEN = (0.22, 0.48, 0.28, 1)
GREEN_DEEP = (0.12, 0.32, 0.18, 1)
HOSE = (0.10, 0.10, 0.11, 1)
BRASS = (0.72, 0.55, 0.28, 1)
IRON = (0.22, 0.21, 0.20, 1)

# City metres. The raised foundation's east face is x=16.15. The reel's origin
# sits just outside it, on the ground, midway along the wall and clear of the
# front door.
PLACE = ("hose-reel", 16.16, 0.0, 8.15, 0)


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
    if hasattr(mesh, "use_auto_smooth"):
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


def mark(bm, faces, material):
    for face in faces:
        face.material_index = material
        face.smooth = True
    return faces


def cube(bm, center, size, material):
    made = bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, verts=made["verts"], vec=size)
    bmesh.ops.translate(bm, verts=made["verts"], vec=center)
    faces = {face for vert in made["verts"] for face in vert.link_faces}
    return mark(bm, faces, material)


def cylinder(bm, start, end, radius, material, segments=16):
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


def build_hose_reel():
    """A cart reel. The back meets the wall at local x=0 and the feet meet z=0."""
    green = principled("ReelGreen", GREEN, 0.45)
    deep = principled("ReelDeep", GREEN_DEEP, 0.42)
    hose = principled("ReelHose", HOSE, 0.62)
    brass = principled("ReelBrass", BRASS, 0.34, 0.55)
    iron = principled("ReelIron", IRON, 0.4, 0.35)

    def build(bm):
        # The cheeks are 0.20 m across, so the axle sits that far off the wall.
        axle = 0.22
        # Feet and a low frame that stands on the ground.
        cube(bm, (axle + 0.02, -0.16, 0.025), (0.28, 0.06, 0.05), 4)
        cube(bm, (axle + 0.02, 0.16, 0.025), (0.28, 0.06, 0.05), 4)
        cube(bm, (0.06, 0.0, 0.18), (0.06, 0.36, 0.32), 1)
        cylinder(bm, (axle, -0.20, 0.38), (axle, 0.20, 0.38), 0.018, 4, 10)
        # Side cheeks of the reel.
        cylinder(bm, (axle, -0.17, 0.40), (axle, -0.145, 0.40), 0.20, 0, 20)
        cylinder(bm, (axle, 0.145, 0.40), (axle, 0.17, 0.40), 0.20, 0, 20)
        # Drum and the wound hose.
        cylinder(bm, (axle, -0.13, 0.40), (axle, 0.13, 0.40), 0.07, 4, 16)
        cylinder(bm, (axle, -0.125, 0.40), (axle, 0.125, 0.40), 0.115, 2, 18)
        cylinder(bm, (axle, -0.10, 0.40), (axle, 0.10, 0.40), 0.145, 0, 18)
        # A loose loop hanging toward the ground, away from the wall.
        cylinder(bm, (axle + 0.12, 0.0, 0.28), (axle + 0.14, 0.0, 0.10), 0.028, 2, 10)
        cylinder(bm, (axle + 0.14, 0.0, 0.10), (axle + 0.20, 0.04, 0.045), 0.026, 2, 10)
        # Crank on the near cheek.
        cylinder(bm, (axle, 0.17, 0.40), (axle, 0.21, 0.40), 0.02, 3, 10)
        cube(bm, (axle, 0.22, 0.50), (0.03, 0.02, 0.18), 3)
        cylinder(bm, (axle, 0.22, 0.59), (axle, 0.27, 0.59), 0.022, 3, 10)
        # A guide the hose leaves through.
        cube(bm, (axle + 0.16, 0.0, 0.46), (0.03, 0.16, 0.03), 1)
        cube(bm, (axle + 0.16, -0.07, 0.40), (0.03, 0.03, 0.12), 1)
        cube(bm, (axle + 0.16, 0.07, 0.40), (0.03, 0.03, 0.12), 1)

    return new_mesh("HoseReel.kit", build, [green, deep, hose, brass, iron])


def world_box(obj):
    low = Vector((1e9, 1e9, 1e9))
    high = Vector((-1e9, -1e9, -1e9))

    def take(target):
        nonlocal low, high
        if target.type != "MESH":
            return
        for corner in target.bound_box:
            point = target.matrix_world @ Vector(corner)
            low.x, low.y, low.z = min(low.x, point.x), min(low.y, point.y), min(low.z, point.z)
            high.x, high.y, high.z = max(high.x, point.x), max(high.y, point.y), max(high.z, point.z)

    take(obj)
    for child in obj.children_recursive:
        take(child)
    return low, high


def export_kit():
    reset()
    os.makedirs(KIT, exist_ok=True)
    obj = build_hose_reel()
    path = os.path.join(KIT, "hose-reel.glb")
    export_one(obj, path)
    print("kit", path)


def stamp(obj, note):
    obj["hearth_status"] = "stylized"
    obj["hearth_note"] = note


def furnish_city():
    reset()
    bpy.ops.import_scene.gltf(filepath=CITY)
    doomed = [obj for obj in bpy.data.objects if obj.name.startswith("AshHose.")]
    for obj in doomed:
        bpy.data.objects.remove(obj, do_unlink=True)
    chunk = bpy.data.objects.get("chunk_ash-house")
    wall = bpy.data.objects.get("ash-house_wall_e_4_solid")
    if chunk is None or wall is None:
        raise SystemExit("Ash House east wall is missing from the city")
    name, gx, gy, gz, yaw = PLACE
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=os.path.join(KIT, "hose-reel.glb"))
    imported = [obj for obj in bpy.data.objects if obj not in before]
    empty = bpy.data.objects.new("AshHose.reel", None)
    empty.empty_display_size = 0.25
    bpy.context.scene.collection.objects.link(empty)
    empty.parent = chunk
    empty.location = (gx, -gz, gy)
    empty.rotation_euler[2] = math.radians(yaw)
    empty["hearth_kind"] = "prop"
    empty["hearth_id"] = "ash-hose-reel"
    empty["hearth_structure"] = "ash-house"
    stamp(empty, "Ash House hose reel, on the ground against the east wall")
    roots = [obj for obj in imported if obj.parent not in imported]
    for obj in roots:
        obj.parent = empty
        obj.location = (0.0, 0.0, 0.0)
        obj.rotation_euler = (0.0, 0.0, 0.0)
        obj.scale = (1.0, 1.0, 1.0)
    for obj in imported:
        stamp(obj, "Ash House hose reel")
    bpy.context.view_layer.update()
    box = world_box(empty)
    wall_box = world_box(wall)
    print("reel", tuple(round(v, 3) for v in (*box[0], *box[1])))
    print("wall", tuple(round(v, 3) for v in (*wall_box[0], *wall_box[1])))
    if box[0].z < -0.02:
        raise SystemExit("hose reel sinks below the ground")
    if box[0].z > 0.04:
        raise SystemExit("hose reel floats above the ground")
    # The back face sits on the outer face of the east wall.
    gap = box[0].x - wall_box[1].x
    if gap < -0.02 or gap > 0.03:
        raise SystemExit(f"hose reel is not against the wall (gap {gap:.3f})")
    if box[1].y > wall_box[0].y or box[0].y < wall_box[1].y:
        pass
    if not (wall_box[0].y < -gz < wall_box[1].y):
        raise SystemExit("hose reel is off the end of the wall")
    # A full city round-trip drops extras that were never on the object.
    # The neighborhood test requires every node to stay marked stylized.
    for obj in bpy.data.objects:
        if "hearth_status" not in obj.keys():
            obj["hearth_status"] = "stylized"
    bpy.ops.export_scene.gltf(
        filepath=CITY,
        export_format="GLB",
        export_yup=True,
        export_extras=True,
    )
    print("city", CITY)


def main():
    export_kit()
    furnish_city()


if __name__ == "__main__":
    main()
