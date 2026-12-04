# Original Hearth nostrils. Sculpted in Blender for the life-sim head.
# Head-local space (parent the mesh to "head"). No imported scans or EA meshes.
# The surface is an implicit sculpt: a soft nose base with two rolled openings.

import math
import os

import bmesh
import bpy
import numpy as np
from mathutils import Vector
from skimage.measure import marching_cubes

OUT_GLB = os.environ.get(
    "NOSTRIL_GLB",
    "/agent/repos/hearth/public/models/parts/nostrils.glb",
)
OUT_PNG = os.environ.get(
    "NOSTRIL_PNG",
    "/cursor/stores/bc-0809c7d1-2fce-4d79-8b0b-aa14e1490bae/media/parts/nostrils.png",
)
ENGINE = os.environ.get("NOSTRIL_ENGINE", "BLENDER_EEVEE")

# Head-local metres. Face looks down -Y. The soft nose tip ends near y=-0.200.
VOXEL = 0.00017


def reset_scene() -> None:
    bpy.ops.wm.read_factory_settings(use_empty=True)


def smin(a, b, k):
    h = np.clip(0.5 + 0.5 * (b - a) / k, 0.0, 1.0)
    return b * (1.0 - h) + a * h - k * h * (1.0 - h)


def smax(a, b, k):
    return -smin(-a, -b, k)


def sd_ellipsoid(points, center, radii):
    radius = np.asarray(radii, dtype=np.float32)
    local = (points - np.asarray(center, dtype=np.float32)) / radius
    k0 = np.linalg.norm(local, axis=1)
    k1 = np.linalg.norm(local / radius, axis=1)
    return k0 * (k0 - 1.0) / np.maximum(k1, 1e-6)


def basis(sign):
    # Mostly backward, only a little upward, so the vestibule stays inside the pad.
    tunnel = np.array([sign * 0.12, 0.94, 0.28], dtype=np.float32)
    tunnel /= np.linalg.norm(tunnel)
    width = np.array([sign * 0.95, -0.05, 0.28], dtype=np.float32)
    width = width - tunnel * np.dot(width, tunnel)
    width /= np.linalg.norm(width)
    height = np.cross(tunnel, width)
    height /= np.linalg.norm(height)
    width = np.cross(height, tunnel)
    return np.column_stack([width, height, tunnel])


def sd_capsule(points, start, end, radius):
    start = np.asarray(start, dtype=np.float32)
    end = np.asarray(end, dtype=np.float32)
    axis = end - start
    rel = points - start
    h = np.clip((rel * axis).sum(axis=1) / np.dot(axis, axis), 0.0, 1.0)
    return np.linalg.norm(rel - axis * h[:, None], axis=1) - radius


def sculpt_field(points):
    """Soft life-sim nose base. Negative inside the skin."""
    # A compact nose base: infratip above, wings to the side, sill below.
    pad = sd_ellipsoid(points, (0.0, -0.1932, -0.0026), (0.0112, 0.0086, 0.0070))
    tip = sd_ellipsoid(points, (0.0, -0.1992, 0.0020), (0.0062, 0.0048, 0.0040))
    sill = sd_ellipsoid(points, (0.0, -0.1960, -0.0082), (0.0086, 0.0048, 0.0025))
    column = sd_ellipsoid(points, (0.0, -0.1980, -0.0048), (0.00215, 0.0042, 0.0046))
    body = smin(pad, tip, 0.0028)
    body = smin(body, sill, 0.0022)
    body = smin(body, column, 0.0018)

    cutters = []
    for sign in (1.0, -1.0):
        wing = sd_ellipsoid(points, (sign * 0.0080, -0.1942, -0.0022), (0.0056, 0.0054, 0.0046))
        body = smin(body, wing, 0.0026)
        rot = basis(sign)
        opening = np.array([sign * 0.0046, -0.1992, -0.0056], dtype=np.float32)
        outer = opening - rot[:, 2] * np.float32(0.0036)
        inner = opening + rot[:, 2] * np.float32(0.0044)
        cutters.append(sd_capsule(points, outer, inner, 0.00215))
        groove = sd_ellipsoid(points, (sign * 0.0086, -0.1910, 0.0062), (0.0042, 0.0024, 0.0016))
        body = smax(body, -groove, 0.0024)

    air = np.minimum(cutters[0], cutters[1])
    # Soft rim, not a hard boolean edge.
    return smax(body, -air, 0.00155), air


def build_mesh():
    origin = np.array([-0.022, -0.210, -0.014], dtype=np.float32)
    extent = np.array([0.044, 0.034, 0.024], dtype=np.float32)
    counts = np.maximum(np.ceil(extent / VOXEL).astype(int), 8)
    axes = [np.linspace(origin[i], origin[i] + extent[i], counts[i], dtype=np.float32) for i in range(3)]
    grid = np.stack(np.meshgrid(*axes, indexing="ij"), axis=-1).reshape(-1, 3)
    field, air = sculpt_field(grid)
    volume = field.reshape(tuple(int(n) for n in counts))
    verts, faces, _normals, _values = marching_cubes(volume, level=0.0, spacing=(VOXEL, VOXEL, VOXEL))
    verts += origin
    # Tuck the sculpt onto the underside of the existing tip.
    shift = np.array([0.0, 0.004, -0.0004], dtype=np.float32)
    verts += shift

    mesh = bpy.data.meshes.new("nostrils")
    mesh.from_pydata(verts.tolist(), [], faces.tolist())
    mesh.update()

    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=VOXEL * 0.35)
    for _pass in range(2):
        bmesh.ops.smooth_vert(
            bm,
            verts=list(bm.verts),
            factor=0.22,
            use_axis_x=True,
            use_axis_y=True,
            use_axis_z=True,
        )
    open_edges = [edge for edge in bm.edges if edge.is_boundary]
    if open_edges:
        bmesh.ops.holes_fill(bm, edges=open_edges, sides=0)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()

    # One skin material. Shadow in the openings does the work of a second color,
    # and a hard cavity mask leaves a stair on the lip.
    mesh.materials.append(skin_material("Skin", (0.40, 0.21, 0.15), 0.58))
    for poly in mesh.polygons:
        poly.use_smooth = True

    obj = bpy.data.objects.new("nostrils", mesh)
    bpy.context.collection.objects.link(obj)
    obj["hearth_part"] = "nostrils"
    obj["hearth_parent"] = "head"
    obj["hearth_space"] = "head-local"
    obj["hearth_style"] = "soft"
    obj["hearth_status"] = "sculpt"
    return obj


def skin_material(name, color, roughness, cavity=False):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    mat.use_backface_culling = False
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Roughness"].default_value = roughness
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.18 if cavity else 0.32
    if "Subsurface Weight" in bsdf.inputs:
        bsdf.inputs["Subsurface Weight"].default_value = 0.04 if cavity else 0.12
        bsdf.inputs["Subsurface Radius"].default_value = (1.0, 0.42, 0.32)
        bsdf.inputs["Subsurface Scale"].default_value = 0.003
    return mat


def islands(mesh) -> int:
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bm.verts.ensure_lookup_table()
    seen = set()
    count = 0
    for vert in bm.verts:
        if vert.index in seen:
            continue
        count += 1
        stack = [vert]
        seen.add(vert.index)
        while stack:
            current = stack.pop()
            for edge in current.link_edges:
                other = edge.other_vert(current)
                if other.index not in seen:
                    seen.add(other.index)
                    stack.append(other)
    boundary = sum(1 for edge in bm.edges if edge.is_boundary)
    bm.free()
    return count, boundary


def stats(obj) -> None:
    mesh = obj.data
    tris = sum(len(poly.vertices) - 2 for poly in mesh.polygons)
    count, boundary = islands(mesh)
    xs = [vert.co.x for vert in mesh.vertices]
    ys = [vert.co.y for vert in mesh.vertices]
    zs = [vert.co.z for vert in mesh.vertices]
    print(
        f"VERTS {len(mesh.vertices)} TRIS {tris} ISLANDS {count} BOUNDARY {boundary} "
        f"BBOX x {min(xs):.4f} {max(xs):.4f} y {min(ys):.4f} {max(ys):.4f} z {min(zs):.4f} {max(zs):.4f}"
    )


def look_at(camera, target: Vector) -> None:
    camera.rotation_euler = (target - camera.location).to_track_quat("-Z", "Y").to_euler()


def render(obj, path: str, direction: Vector, engine: str | None = None) -> None:
    for old in list(bpy.data.objects):
        if old.type in {"CAMERA", "LIGHT"}:
            bpy.data.objects.remove(old, do_unlink=True)
    scene = bpy.context.scene
    points = [obj.matrix_world @ vert.co for vert in obj.data.vertices]
    center = sum(points, Vector()) / len(points)
    radius = max((point - center).length for point in points)

    camera_data = bpy.data.cameras.new("Frame")
    camera_data.lens = 72
    camera_data.clip_start = 0.001
    camera = bpy.data.objects.new("FrameCam", camera_data)
    bpy.context.collection.objects.link(camera)
    fov = 2.0 * math.atan(camera_data.sensor_width / (2.0 * camera_data.lens))
    camera.location = center + direction.normalized() * (radius / math.sin(fov * 0.5) * 1.22)
    look_at(camera, center)
    scene.camera = camera

    scene.render.engine = engine or ENGINE
    scene.render.resolution_x = 1400
    scene.render.resolution_y = 1400
    scene.render.resolution_percentage = 100
    scene.render.filepath = path
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    if scene.render.engine == "CYCLES":
        scene.cycles.samples = 64
        scene.cycles.use_denoising = False
        scene.cycles.device = "CPU"
    else:
        scene.eevee.taa_render_samples = 48
        scene.eevee.use_gtao = True
        scene.eevee.gtao_distance = 0.05
        scene.eevee.gtao_factor = 1.25
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.exposure = 0.05

    world = bpy.data.worlds.new("Studio")
    scene.world = world
    world.use_nodes = True
    background = world.node_tree.nodes["Background"]
    background.inputs["Color"].default_value = (0.97, 0.95, 0.92, 1.0)
    background.inputs["Strength"].default_value = 0.32

    def area(name, energy, size, location, color=(1.0, 0.96, 0.92)):
        light = bpy.data.lights.new(name, "AREA")
        light.energy = energy
        light.size = size
        light.color = color
        holder = bpy.data.objects.new(name, light)
        holder.location = location
        bpy.context.collection.objects.link(holder)
        look_at(holder, center)

    area("Key", 3.6, 0.055, center + Vector((-0.04, -0.075, 0.055)))
    area("Fill", 0.55, 0.14, center + Vector((0.055, -0.04, -0.03)), (0.82, 0.86, 1.0))
    area("Rim", 1.4, 0.035, center + Vector((0.015, 0.045, 0.04)))
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.render.render(write_still=True)
    print("WROTE", path)


def export(obj) -> None:
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    os.makedirs(os.path.dirname(OUT_GLB), exist_ok=True)
    bpy.ops.export_scene.gltf(
        filepath=OUT_GLB,
        export_format="GLB",
        use_selection=True,
        export_apply=True,
        export_extras=True,
        export_yup=True,
        export_materials="EXPORT",
    )
    print("WROTE", OUT_GLB)


def main() -> None:
    reset_scene()
    obj = build_mesh()
    stats(obj)
    render(obj, OUT_PNG, Vector((0.22, -1.0, -0.16)))
    render(obj, "/tmp/nostrils-front.png", Vector((0.0, -1.0, -0.08)))
    render(obj, "/tmp/nostrils-below.png", Vector((0.0, -0.2, -1.0)))
    export(obj)


if __name__ == "__main__":
    main()
