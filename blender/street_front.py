"""Mailbox and curb bin for the front of Ash House.

Both are original meshes in src/building/assets. The same files are parented
into the city, on the ground, to either side of the front door. People and
the indoor bin are not touched.
"""

import math
import os

import bmesh
import bpy
from mathutils import Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
CITY = os.path.join(ROOT, "public", "models", "cinder-lane.glb")
KIT = os.path.join(ROOT, "src", "building", "assets")

WOOD = (0.42, 0.24, 0.12, 1)
WOOD_DARK = (0.28, 0.15, 0.08, 1)
CREAM = (0.93, 0.90, 0.82, 1)
RED = (0.72, 0.16, 0.14, 1)
IRON = (0.18, 0.17, 0.16, 1)
GREEN = (0.16, 0.36, 0.24, 1)
GREEN_DEEP = (0.10, 0.24, 0.16, 1)
RUBBER = (0.08, 0.08, 0.08, 1)

# City metres, Y up. The Ash door sits on x≈10, z=3. The walk runs south
# from that door, so these stand off the walk, south of the hedge.
PLACEMENTS = (
    ("mailbox", 7.35, 0.0, 1.72, 0),
    ("curb-bin", 12.55, 0.0, 1.78, 0),
)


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


def cube(bm, center, size, material):
    made = bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, verts=made["verts"], vec=size)
    bmesh.ops.translate(bm, verts=made["verts"], vec=center)
    faces = {face for vert in made["verts"] for face in vert.link_faces}
    for face in faces:
        face.material_index = material
        face.smooth = True
    return list(faces)


def mark(bm, faces, material):
    for face in faces:
        face.material_index = material
        face.smooth = True
    return faces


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


def build_mailbox():
    """A post box. The post meets the ground at the origin. The door faces +Y."""
    wood = principled("MailboxWood", WOOD, 0.55)
    dark = principled("MailboxDark", WOOD_DARK, 0.48)
    cream = principled("MailboxCream", CREAM, 0.38)
    red = principled("MailboxFlag", RED, 0.42)
    iron = principled("MailboxIron", IRON, 0.4, 0.45)

    def build(bm):
        cylinder(bm, (0, 0, 0.0), (0, 0, 1.02), 0.045, 0, 12)
        cube(bm, (0, 0.02, 1.08), (0.12, 0.12, 0.06), 1)
        body = cube(bm, (0, 0.06, 1.22), (0.46, 0.26, 0.30), 2)
        top = [vert for vert in {v for face in body for v in face.verts} if vert.co.z > 1.32]
        for vert in top:
            vert.co.x *= 0.92
            vert.co.y = 0.06 + (vert.co.y - 0.06) * 0.88
            vert.co.z += 0.04
        cube(bm, (0, 0.20, 1.20), (0.34, 0.02, 0.18), 1)
        cube(bm, (0, 0.214, 1.16), (0.22, 0.012, 0.035), 4)
        cylinder(bm, (0.16, 0.20, 1.20), (0.16, 0.24, 1.20), 0.012, 4, 8)
        cube(bm, (0.27, 0.02, 1.28), (0.012, 0.02, 0.10), 4)
        cube(bm, (0.34, 0.02, 1.36), (0.10, 0.012, 0.07), 3)

    return new_mesh("Mailbox.kit", build, [wood, dark, cream, red, iron])


def build_curb_bin():
    """A wheeled curb bin. The wheels and the belly meet the ground at z=0."""
    green = principled("CurbGreen", GREEN, 0.42)
    deep = principled("CurbDeep", GREEN_DEEP, 0.4)
    rubber = principled("CurbRubber", RUBBER, 0.7)
    iron = principled("CurbIron", IRON, 0.38, 0.5)

    def build(bm):
        body = cube(bm, (0, 0.0, 0.52), (0.52, 0.46, 0.82), 0)
        bottom = [vert for vert in {v for face in body for v in face.verts} if vert.co.z < 0.2]
        for vert in bottom:
            vert.co.x *= 0.86
            vert.co.y *= 0.86
            vert.co.z = max(vert.co.z, 0.06)
        cube(bm, (0, 0.0, 0.96), (0.54, 0.48, 0.06), 1)
        cube(bm, (0, 0.04, 1.01), (0.40, 0.30, 0.025), 0)
        cube(bm, (0, -0.18, 1.08), (0.46, 0.03, 0.03), 3)
        cylinder(bm, (-0.16, -0.16, 0.09), (-0.16, -0.28, 0.09), 0.09, 2, 14)
        cylinder(bm, (0.16, -0.16, 0.09), (0.16, -0.28, 0.09), 0.09, 2, 14)
        cylinder(bm, (-0.16, -0.20, 0.09), (0.16, -0.20, 0.09), 0.018, 3, 8)
        cube(bm, (0, 0.24, 0.08), (0.10, 0.06, 0.08), 2)

    return new_mesh("CurbBin.kit", build, [green, deep, rubber, iron])


BUILDERS = {
    "mailbox": build_mailbox,
    "curb-bin": build_curb_bin,
}


def export_kits():
    reset()
    os.makedirs(KIT, exist_ok=True)
    for name, builder in BUILDERS.items():
        obj = builder()
        export_one(obj, os.path.join(KIT, f"{name}.glb"))
        print("kit", name)


def stamp(obj, kind_note):
    obj["hearth_status"] = "stylized"
    obj["hearth_note"] = kind_note


def furnish_city():
    reset()
    bpy.ops.import_scene.gltf(filepath=CITY)
    doomed = [obj for obj in bpy.data.objects if obj.name.startswith("AshFront.")]
    for obj in doomed:
        bpy.data.objects.remove(obj, do_unlink=True)
    chunk = bpy.data.objects.get("chunk_ash-house")
    if chunk is None:
        raise SystemExit("chunk_ash-house is missing from the city")
    door = bpy.data.objects.get("ash-house_door")
    if door is None:
        raise SystemExit("ash-house_door is missing from the city")
    for name, gx, gy, gz, yaw in PLACEMENTS:
        before = set(bpy.data.objects)
        bpy.ops.import_scene.gltf(filepath=os.path.join(KIT, f"{name}.glb"))
        imported = [obj for obj in bpy.data.objects if obj not in before]
        empty = bpy.data.objects.new(f"AshFront.{name}", None)
        empty.empty_display_size = 0.25
        bpy.context.scene.collection.objects.link(empty)
        empty.parent = chunk
        empty.location = (gx, -gz, gy)
        empty.rotation_euler[2] = math.radians(yaw)
        empty["hearth_kind"] = "prop"
        empty["hearth_id"] = f"ash-front-{name}"
        empty["hearth_structure"] = "ash-house"
        stamp(empty, "Ash House front, standing on the ground clear of the door")
        roots = [obj for obj in imported if obj.parent not in imported]
        for obj in roots:
            obj.parent = empty
            obj.location = (0.0, 0.0, 0.0)
            obj.rotation_euler = (0.0, 0.0, 0.0)
            obj.scale = (1.0, 1.0, 1.0)
        for obj in imported:
            stamp(obj, "Ash House front prop")
    bpy.context.view_layer.update()
    door_box = world_box(door)
    for name, gx, gy, gz, yaw in PLACEMENTS:
        empty = bpy.data.objects[f"AshFront.{name}"]
        box = world_box(empty)
        print(name, "box", tuple(round(v, 3) for v in (*box[0], *box[1])))
        if box[0][2] < -0.02:
            raise SystemExit(f"{name} sinks below the ground")
        if box[0][2] > 0.04:
            raise SystemExit(f"{name} floats above the ground")
        # The door slab occupies the walk. Stay clear of it in plan.
        overlaps_x = box[0][0] < door_box[1][0] + 0.35 and box[1][0] > door_box[0][0] - 0.35
        overlaps_y = box[0][1] < door_box[1][1] + 0.55 and box[1][1] > door_box[0][1] - 0.9
        if overlaps_x and overlaps_y:
            raise SystemExit(f"{name} stands in the doorway")
    bpy.ops.export_scene.gltf(
        filepath=CITY,
        export_format="GLB",
        export_yup=True,
        export_extras=True,
    )
    print("city", CITY)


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
    return (low.x, low.y, low.z), (high.x, high.y, high.z)


def main():
    export_kits()
    furnish_city()


if __name__ == "__main__":
    main()
