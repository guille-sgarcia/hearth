"""Original garage: clapboard shell and a slatted door, in city meters.

World axes are glTF Y-up (x east, y up, z north), matching Cinder Lane.
The door faces the lane. The floor top is y=0.16, the same height the
driveway uses where the two meet at z=3.08.

Run: python3 blender/garage.py
"""

from __future__ import annotations

import json
import os
import struct

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
OUT = os.path.join(ROOT, "public", "models", "garage.glb")

FLOOR = 0.16
X0, X1 = 0.55, 3.55
Z_SOUTH, Z_NORTH = 3.05, 6.85
T = 0.14
WALL_TOP = 2.62


def box(x0, x1, y0, y1, z0, z1):
    corners = [
        (x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1),
        (x0, y1, z0), (x1, y1, z0), (x1, y1, z1), (x0, y1, z1),
    ]
    faces = [
        (0, 1, 2, 3), (4, 7, 6, 5),
        (0, 4, 5, 1), (1, 5, 6, 2),
        (2, 6, 7, 3), (3, 7, 4, 0),
    ]
    positions, normals, indices = [], [], []
    for a, b, c, d in faces:
        start = len(positions)
        quad = [corners[a], corners[b], corners[c], corners[d]]
        ux = quad[1][0] - quad[0][0], quad[1][1] - quad[0][1], quad[1][2] - quad[0][2]
        vx = quad[3][0] - quad[0][0], quad[3][1] - quad[0][1], quad[3][2] - quad[0][2]
        nx = ux[1] * vx[2] - ux[2] * vx[1]
        ny = ux[2] * vx[0] - ux[0] * vx[2]
        nz = ux[0] * vx[1] - ux[1] * vx[0]
        length = (nx * nx + ny * ny + nz * nz) ** 0.5 or 1
        normal = (nx / length, ny / length, nz / length)
        positions.extend(quad)
        normals.extend([normal] * 4)
        indices.extend([start, start + 1, start + 2, start, start + 2, start + 3])
    return positions, normals, indices


def add(parts, color, positions, normals, indices):
    parts.append((color, positions, normals, indices))


def shell():
    parts = []
    siding = (0.86, 0.72, 0.58, 1)
    trim = (0.95, 0.92, 0.86, 1)
    floor = (0.62, 0.60, 0.57, 1)
    roof = (0.55, 0.28, 0.22, 1)
    slat = (0.27, 0.36, 0.33, 1)
    # Floor. North edge is inside; the south edge is the line the driveway meets.
    add(parts, floor, *box(X0 + T, X1 - T, 0.0, FLOOR, Z_SOUTH + 0.03, Z_NORTH - T))
    # West, east, north walls.
    add(parts, siding, *box(X0, X0 + T, FLOOR, WALL_TOP, Z_SOUTH, Z_NORTH))
    add(parts, siding, *box(X1 - T, X1, FLOOR, WALL_TOP, Z_SOUTH, Z_NORTH))
    add(parts, siding, *box(X0 + T, X1 - T, FLOOR, WALL_TOP, Z_NORTH - T, Z_NORTH))
    # South wall with a door opening. Jambs and a header, plus a sill the slats clear.
    door_x0, door_x1 = 0.88, 3.22
    door_top = FLOOR + 2.08
    add(parts, siding, *box(X0 + T, door_x0, FLOOR, WALL_TOP, Z_SOUTH, Z_SOUTH + T))
    add(parts, siding, *box(door_x1, X1 - T, FLOOR, WALL_TOP, Z_SOUTH, Z_SOUTH + T))
    add(parts, siding, *box(door_x0, door_x1, door_top, WALL_TOP, Z_SOUTH, Z_SOUTH + T))
    add(parts, trim, *box(door_x0 - 0.04, door_x0, FLOOR, door_top, Z_SOUTH - 0.02, Z_SOUTH + T + 0.02))
    add(parts, trim, *box(door_x1, door_x1 + 0.04, FLOOR, door_top, Z_SOUTH - 0.02, Z_SOUTH + T + 0.02))
    add(parts, trim, *box(door_x0 - 0.04, door_x1 + 0.04, door_top, door_top + 0.06, Z_SOUTH - 0.02, Z_SOUTH + T + 0.02))
    # Horizontal slats across the opening, with a gap between each board.
    slats = 11
    gap = 0.02
    span = door_top - (FLOOR + 0.04)
    board = (span - gap * (slats - 1)) / slats
    y = FLOOR + 0.04
    for _ in range(slats):
        add(parts, slat, *box(door_x0 + 0.03, door_x1 - 0.03, y, y + board, Z_SOUTH + 0.02, Z_SOUTH + 0.07))
        y += board + gap
    # Gable roof, eaves past the walls.
    def slope(z_a, y_a, z_b, y_b, thick):
        positions, normals, indices = [], [], []
        # Two triangles for the underside and the top, plus edges, as a thin wedge.
        xs = (0.32, 3.78)
        corners_lo = []
        for z, yv in ((z_a, y_a), (z_b, y_b)):
            for x in xs:
                corners_lo.append((x, yv, z))
        # Build as a slab by sampling the slope into a box-like 8-corner prism.
        prism = [
            (xs[0], y_a, z_a), (xs[1], y_a, z_a), (xs[1], y_b, z_b), (xs[0], y_b, z_b),
            (xs[0], y_a + thick, z_a), (xs[1], y_a + thick, z_a), (xs[1], y_b + thick, z_b), (xs[0], y_b + thick, z_b),
        ]
        faces = [
            (0, 1, 2, 3), (4, 7, 6, 5),
            (0, 4, 5, 1), (1, 5, 6, 2),
            (2, 6, 7, 3), (3, 7, 4, 0),
        ]
        for a, b, c, d in faces:
            start = len(positions)
            quad = [prism[i] for i in (a, b, c, d)]
            ux = [quad[1][k] - quad[0][k] for k in range(3)]
            vx = [quad[3][k] - quad[0][k] for k in range(3)]
            nx = ux[1] * vx[2] - ux[2] * vx[1]
            ny = ux[2] * vx[0] - ux[0] * vx[2]
            nz = ux[0] * vx[1] - ux[1] * vx[0]
            length = (nx * nx + ny * ny + nz * nz) ** 0.5 or 1
            normal = (nx / length, ny / length, nz / length)
            positions.extend(quad)
            normals.extend([normal] * 4)
            indices.extend([start, start + 1, start + 2, start, start + 2, start + 3])
        return positions, normals, indices

    mid_z = (Z_SOUTH + Z_NORTH) * 0.5
    add(parts, roof, *slope(Z_SOUTH - 0.22, 2.48, mid_z, 3.28, 0.08))
    add(parts, roof, *slope(mid_z, 3.28, Z_NORTH + 0.22, 2.48, 0.08))
    return parts


def write_glb(parts, path):
    blobs = bytearray()
    views = []
    accessors = []
    primitives = []

    def push(values, ctype, count_components):
        raw = struct.pack("<" + "f" * (len(values) * count_components), *[c for v in values for c in v]) if ctype == 5126 else struct.pack("<" + "I" * len(values), *values)
        if len(blobs) % 4:
            blobs.extend(b"\x00" * (4 - len(blobs) % 4))
        start = len(blobs)
        blobs.extend(raw)
        views.append({"buffer": 0, "byteOffset": start, "byteLength": len(raw), "target": 34962 if ctype == 5126 else 34963})
        view_index = len(views) - 1
        accessor = {"bufferView": view_index, "componentType": ctype, "count": len(values), "type": "VEC3" if count_components == 3 else "SCALAR"}
        if ctype == 5126:
            mins = [min(v[i] for v in values) for i in range(3)]
            maxs = [max(v[i] for v in values) for i in range(3)]
            accessor["min"] = mins
            accessor["max"] = maxs
        accessors.append(accessor)
        return len(accessors) - 1

    materials = []
    for color, positions, normals, indices in parts:
        if color not in [m["pbrMetallicRoughness"]["baseColorFactor"] for m in materials]:
            materials.append({
                "name": f"garage-{len(materials)}",
                "pbrMetallicRoughness": {"baseColorFactor": list(color), "metallicFactor": 0.02, "roughnessFactor": 0.72},
            })
        material = next(i for i, m in enumerate(materials) if m["pbrMetallicRoughness"]["baseColorFactor"] == list(color))
        primitives.append({
            "attributes": {"POSITION": push(positions, 5126, 3), "NORMAL": push(normals, 5126, 3)},
            "indices": push(indices, 5125, 1),
            "material": material,
        })
    gltf = {
        "asset": {"version": "2.0", "generator": "hearth-garage"},
        "scene": 0,
        "scenes": [{"nodes": [0]}],
        "nodes": [{
            "name": "Garage",
            "mesh": 0,
            "extras": {
                "hearth_kind": "garage",
                "hearth_status": "stylized",
                "hearth_note": "Original slatted-door garage for Cinder Lane.",
            },
        }],
        "meshes": [{"name": "Garage", "primitives": primitives}],
        "materials": materials,
        "accessors": accessors,
        "bufferViews": views,
        "buffers": [{"byteLength": len(blobs)}],
    }
    payload = json.dumps(gltf, separators=(",", ":")).encode("utf-8")
    while len(payload) % 4:
        payload += b" "
    bin_chunk = bytes(blobs)
    while len(bin_chunk) % 4:
        bin_chunk += b"\x00"
    out = bytearray()
    length = 12 + 8 + len(payload) + 8 + len(bin_chunk)
    out += struct.pack("<III", 0x46546C67, 2, length)
    out += struct.pack("<II", len(payload), 0x4E4F534A)
    out += payload
    out += struct.pack("<II", len(bin_chunk), 0x004E4942)
    out += bin_chunk
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as handle:
        handle.write(out)
    print("exported", path, length)


if __name__ == "__main__":
    write_glb(shell(), OUT)
