"""Original yard grill for the Ash House lawn.

One mesh: a lidded bowl on four legs, with a shelf between the legs.
The feet sit on z = 0. People and the kitchen appliances are not touched.
"""

import math
import os

import bmesh
import bpy
from mathutils import Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
CITY = os.path.join(ROOT, "public", "models", "cinder-lane.glb")
KIT = os.path.join(ROOT, "src", "building", "assets")

# Grass inside the south fence, west of the front path. The path is the
# stone strip at x=10. The fence sits at z=2.3 and the wall face at z=2.89.
PLACE = (7.15, 0.0, 2.62)

ENAMEL = (0.12, 0.13, 0.14, 1)
IRON = (0.22, 0.21, 0.20, 1)
WOOD = (0.48, 0.28, 0.14, 1)
BRASS = (0.72, 0.52, 0.26, 1)


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def principled(name, color, rough=0.45, metal=0.0):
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


def cylinder(bm, start, end, radius, material, segments=12):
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


def hemisphere(bm, center, radius, material, keep, segments=28):
    """Half a sphere. keep is 'upper' for the lid or 'lower' for the bowl."""
    made = bmesh.ops.create_uvsphere(bm, u_segments=segments, v_segments=16, radius=radius)
    bmesh.ops.translate(bm, verts=made["verts"], vec=center)
    cz = center[2]
    drop = []
    for vert in made["verts"]:
        if keep == "upper" and vert.co.z < cz - 0.001:
            drop.append(vert)
        if keep == "lower" and vert.co.z > cz + 0.001:
            drop.append(vert)
    kept = [vert for vert in made["verts"] if vert.is_valid]
    bmesh.ops.delete(bm, geom=drop, context="VERTS")
    faces = {face for vert in kept if vert.is_valid for face in vert.link_faces}
    return mark(bm, faces, material)


def build_grill():
    enamel = principled("GrillEnamel", ENAMEL, 0.32, 0.55)
    iron = principled("GrillIron", IRON, 0.48, 0.7)
    wood = principled("GrillWood", WOOD, 0.55, 0.0)
    brass = principled("GrillBrass", BRASS, 0.32, 0.65)

    def build(bm):
        # Feet on the ground, then posts up to the bowl.
        for x in (-0.22, 0.22):
            for y in (-0.18, 0.18):
                cylinder(bm, (x, y, 0.0), (x, y, 0.016), 0.038, 1, 14)
                cylinder(bm, (x, y, 0.016), (x, y, 0.64), 0.016, 1, 10)
        # Shelf slung between the legs.
        shelf = cube(bm, (0.0, 0.0, 0.30), (0.40, 0.32, 0.018), 2)
        for face in shelf:
            for vert in face.verts:
                if abs(vert.co.x) > 0.16:
                    vert.co.z -= 0.004
        # Bowl, open at the top. The rim is a band so the edge reads.
        hemisphere(bm, (0.0, 0.0, 0.78), 0.30, 0, "lower", 32)
        cylinder(bm, (0.0, 0.0, 0.76), (0.0, 0.0, 0.80), 0.305, 1, 28)
        # Grate inside the bowl.
        for index in range(-3, 4):
            y = index * 0.045
            span = math.sqrt(max(0.01, 0.22 ** 2 - y * y))
            cylinder(bm, (-span, y, 0.70), (span, y, 0.70), 0.004, 1, 6)
        # Lid, closed, with a handle.
        hemisphere(bm, (0.0, 0.0, 0.80), 0.292, 0, "upper", 32)
        cylinder(bm, (0.0, 0.0, 0.80), (0.0, 0.0, 0.828), 0.298, 1, 28)
        cylinder(bm, (0.0, 0.0, 1.08), (0.0, 0.0, 1.16), 0.012, 3, 8)
        cylinder(bm, (0.0, 0.0, 1.16), (0.0, 0.0, 1.175), 0.028, 3, 12)
        # A small vent on the lid.
        cylinder(bm, (0.12, -0.08, 0.98), (0.12, -0.08, 1.01), 0.012, 1, 8)

    return new_mesh("Grill.kit", build, [enamel, iron, wood, brass])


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
    )


def place_in_city(kit_path):
    reset()
    bpy.ops.import_scene.gltf(filepath=CITY)
    doomed = [obj for obj in bpy.data.objects if obj.name.startswith("AshYard.grill") or obj.name.startswith("Grill.kit")]
    for obj in doomed:
        bpy.data.objects.remove(obj, do_unlink=True)
    chunk = bpy.data.objects.get("chunk_ash-house")
    if chunk is None:
        raise SystemExit("chunk_ash-house is missing from the city")
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=kit_path)
    imported = [obj for obj in bpy.data.objects if obj not in before]
    gx, gy, gz = PLACE
    empty = bpy.data.objects.new("AshYard.grill", None)
    empty.empty_display_size = 0.25
    bpy.context.scene.collection.objects.link(empty)
    empty.parent = chunk
    empty.location = (gx, -gz, gy)
    empty.rotation_euler[2] = 0.0
    empty["hearth_kind"] = "prop"
    empty["hearth_id"] = "ash-yard-grill"
    empty["hearth_status"] = "stylized"
    empty["hearth_note"] = "Ash House yard grill"
    for obj in imported:
        obj["hearth_status"] = "stylized"
        obj["hearth_kind"] = "prop"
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
    print("city", CITY)


def main():
    reset()
    os.makedirs(KIT, exist_ok=True)
    obj = build_grill()
    zs = [vert.co.z for vert in obj.data.vertices]
    print("grill z", min(zs), max(zs))
    if min(zs) > 0.002:
        raise SystemExit("grill feet are off the ground")
    # grill.glb is the slimmer yard grill that fits the strip between the fence and the
    # foundation. This lidded one is the build-mode shelf piece only, so it is not baked
    # into the city (place_in_city stays for a lawn with room for it).
    path = os.path.join(KIT, "lidded-grill.glb")
    export_one(obj, path)
    print("kit", path)


if __name__ == "__main__":
    main()
