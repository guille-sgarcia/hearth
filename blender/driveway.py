"""Original driveway from the lane asphalt up to the garage floor.

The south tongue lies on the street (asphalt is z <= -3.05, ground y = 0).
A short ramp clears the north curb, then the apron runs level at y = 0.16
and stops at z = 3.08, the south edge of the garage floor.

Run: python3 blender/driveway.py
"""

from __future__ import annotations

import json
import os
import struct

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
OUT = os.path.join(ROOT, "public", "models", "driveway.glb")

X0, X1 = 0.78, 3.32
FLOOR = 0.16
# Shared edge with the garage slab.
MEET_Z = 3.08


def prism(corners):
    """Eight corners: bottom 0-3, top 4-7, each ring (x0,z0) (x1,z0) (x1,z1) (x0,z1)."""
    faces = [
        (0, 1, 2, 3), (4, 7, 6, 5),
        (0, 4, 5, 1), (1, 5, 6, 2),
        (2, 6, 7, 3), (3, 7, 4, 0),
    ]
    positions, normals, indices = [], [], []
    for a, b, c, d in faces:
        start = len(positions)
        quad = [corners[i] for i in (a, b, c, d)]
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


def slab(x0, x1, y0, y1, z0, z1):
    return prism([
        (x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1),
        (x0, y1, z0), (x1, y1, z0), (x1, y1, z1), (x0, y1, z1),
    ])


def ramp(z0, y_top0, z1, y_top1, y_bottom=0.008):
    return prism([
        (X0, y_bottom, z0), (X1, y_bottom, z0), (X1, y_bottom, z1), (X0, y_bottom, z1),
        (X0, y_top0, z0), (X1, y_top0, z0), (X1, y_top1, z1), (X0, y_top1, z1),
    ])


def driveway():
    concrete = (0.55, 0.54, 0.51, 1)
    parts = []
    # Tongue on the asphalt, south of the north curb (curb is about z=-3.02).
    parts.append((concrete, *slab(X0, X1, 0.006, 0.03, -4.55, -3.55)))
    # Rise across the curb so the drive is on the street and then above the curb.
    parts.append((concrete, *ramp(-3.55, 0.03, -2.92, FLOOR)))
    # Level apron. North edge is the garage floor's south edge.
    parts.append((concrete, *slab(X0, X1, 0.10, FLOOR, -2.92, MEET_Z)))
    return parts


def write_glb(parts, path):
    blobs = bytearray()
    views = []
    accessors = []
    primitives = []

    def push(values, ctype, count_components):
        if ctype == 5126:
            raw = struct.pack("<" + "f" * (len(values) * count_components), *[c for v in values for c in v])
        else:
            raw = struct.pack("<" + "I" * len(values), *values)
        if len(blobs) % 4:
            blobs.extend(b"\x00" * (4 - len(blobs) % 4))
        start = len(blobs)
        blobs.extend(raw)
        views.append({
            "buffer": 0,
            "byteOffset": start,
            "byteLength": len(raw),
            "target": 34962 if ctype == 5126 else 34963,
        })
        accessor = {
            "bufferView": len(views) - 1,
            "componentType": ctype,
            "count": len(values),
            "type": "VEC3" if count_components == 3 else "SCALAR",
        }
        if ctype == 5126:
            accessor["min"] = [min(v[i] for v in values) for i in range(3)]
            accessor["max"] = [max(v[i] for v in values) for i in range(3)]
        accessors.append(accessor)
        return len(accessors) - 1

    materials = []
    for color, positions, normals, indices in parts:
        factor = list(color)
        if factor not in [m["pbrMetallicRoughness"]["baseColorFactor"] for m in materials]:
            materials.append({
                "name": "driveway",
                "pbrMetallicRoughness": {"baseColorFactor": factor, "metallicFactor": 0.0, "roughnessFactor": 0.86},
            })
        material = next(i for i, m in enumerate(materials) if m["pbrMetallicRoughness"]["baseColorFactor"] == factor)
        primitives.append({
            "attributes": {"POSITION": push(positions, 5126, 3), "NORMAL": push(normals, 5126, 3)},
            "indices": push(indices, 5125, 1),
            "material": material,
        })
    gltf = {
        "asset": {"version": "2.0", "generator": "hearth-driveway"},
        "scene": 0,
        "scenes": [{"nodes": [0]}],
        "nodes": [{
            "name": "Driveway",
            "mesh": 0,
            "extras": {
                "hearth_kind": "driveway",
                "hearth_status": "stylized",
                "hearth_note": "Original driveway from Cinder Lane to the garage floor.",
            },
        }],
        "meshes": [{"name": "Driveway", "primitives": primitives}],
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
    length = 12 + 8 + len(payload) + 8 + len(bin_chunk)
    out = bytearray()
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
    write_glb(driveway(), OUT)
