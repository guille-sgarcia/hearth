"""Write washer.glb and dryer.glb. Y-up, origin on the floor, door facing +X."""

from __future__ import annotations

import json
import struct
from pathlib import Path

import numpy as np

OUT = Path(__file__).resolve().parents[1] / "src" / "building" / "assets"


def box(center, size):
    cx, cy, cz = center
    sx, sy, sz = (axis / 2 for axis in size)
    corners = np.array(
        [
            [cx + x, cy + y, cz + z]
            for x in (-sx, sx)
            for y in (-sy, sy)
            for z in (-sz, sz)
        ],
        dtype=np.float32,
    )
    # corner index: x 0/1, y 0/1, z 0/1 -> bit x*4 + y*2 + z
    faces = [
        (1, 5, 7, 3),  # +x
        (2, 6, 4, 0),  # -x
        (4, 6, 7, 5),  # +y
        (0, 2, 3, 1),  # -y
        (2, 3, 7, 6),  # +z
        (0, 1, 5, 4),  # -z
    ]
    normals = [(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)]
    positions = []
    norms = []
    indices = []
    for (a, b, c, d), normal in zip(faces, normals):
        base = len(positions)
        for index in (a, b, c, d):
            positions.append(corners[index])
            norms.append(normal)
        indices.extend((base, base + 1, base + 2, base, base + 2, base + 3))
    return np.array(positions, np.float32), np.array(norms, np.float32), np.array(indices, np.uint32)


def cylinder(center, radius, depth, segments=28):
    """Disc facing +X, centered, depth along X."""
    cx, cy, cz = center
    positions = []
    norms = []
    indices = []
    rings = []
    for side, x, normal_x in ((0, cx + depth / 2, 1), (1, cx - depth / 2, -1)):
        ring = []
        center_index = len(positions)
        positions.append((x, cy, cz))
        norms.append((normal_x, 0, 0))
        for step in range(segments):
            angle = step / segments * np.pi * 2
            y = cy + np.cos(angle) * radius
            z = cz + np.sin(angle) * radius
            ring.append(len(positions))
            positions.append((x, y, z))
            norms.append((normal_x, 0, 0))
        rings.append(ring)
        for step in range(segments):
            nxt = (step + 1) % segments
            if side == 0:
                indices.extend((center_index, ring[step], ring[nxt]))
            else:
                indices.extend((center_index, ring[nxt], ring[step]))
    front, back = rings
    for step in range(segments):
        nxt = (step + 1) % segments
        angle = (step + 0.5) / segments * np.pi * 2
        normal = (0, float(np.cos(angle)), float(np.sin(angle)))
        base = len(positions)
        for index in (front[step], front[nxt], back[nxt], back[step]):
            positions.append(positions[index])
            norms.append(normal)
        indices.extend((base, base + 1, base + 2, base, base + 2, base + 3))
    return np.array(positions, np.float32), np.array(norms, np.float32), np.array(indices, np.uint32)


def merge(parts):
    positions = []
    normals = []
    indices = []
    primitives = []
    cursor = 0
    for positions_part, normals_part, indices_part, material in parts:
        start = len(positions)
        positions.extend(positions_part.tolist())
        normals.extend(normals_part.tolist())
        indices.extend((int(index) + start for index in indices_part))
        count = len(indices_part)
        primitives.append((cursor, count, material))
        cursor += count
    return (
        np.array(positions, np.float32),
        np.array(normals, np.float32),
        np.array(indices, np.uint32),
        primitives,
    )


def appliance(door_color, panel_color, dial_color):
    enamel = (0.91, 0.90, 0.86, 1)
    dark = (0.16, 0.17, 0.18, 1)
    parts = []
    body = box((0, 0.48, 0), (0.64, 0.84, 0.62))
    parts.append((*body, 0))
    top = box((0, 0.90, 0), (0.66, 0.06, 0.64))
    parts.append((*top, 0))
    panel = box((0.30, 0.78, 0), (0.04, 0.12, 0.50))
    parts.append((*panel, 1))
    door = cylinder((0.33, 0.46, 0), 0.20, 0.04)
    parts.append((*door, 2))
    rim = cylinder((0.325, 0.46, 0), 0.235, 0.02)
    parts.append((*rim, 3))
    for z in (-0.16, 0.16):
        dial = cylinder((0.335, 0.78, z), 0.028, 0.02, 16)
        parts.append((*dial, 4))
    for x in (-0.22, 0.22):
        for z in (-0.22, 0.22):
            foot = box((x, 0.03, z), (0.06, 0.06, 0.06))
            parts.append((*foot, 3))
    colors = [enamel, panel_color, door_color, dark, dial_color]
    packed = merge(parts)
    return packed, colors


def pad(blob: bytes, alignment: int, fill: bytes = b"\x00") -> bytes:
    extra = (-len(blob)) % alignment
    return blob + fill * extra


def write_glb(path: Path, name: str, positions, normals, indices, primitives, colors):
    position_bytes = positions.astype("<f4").tobytes()
    normal_bytes = normals.astype("<f4").tobytes()
    index_bytes = indices.astype("<u4").tobytes()
    bin_blob = pad(position_bytes + normal_bytes + index_bytes, 4)
    pos_view = 0
    norm_view = len(position_bytes)
    index_view = norm_view + len(normal_bytes)
    mins = positions.min(axis=0).tolist()
    maxs = positions.max(axis=0).tolist()
    materials = []
    for color in colors:
        materials.append(
            {
                "pbrMetallicRoughness": {
                    "baseColorFactor": list(color),
                    "metallicFactor": 0.08,
                    "roughnessFactor": 0.42,
                },
                "doubleSided": True,
            }
        )
    gltf = {
        "asset": {"version": "2.0", "generator": "Hearth laundry kit"},
        "scene": 0,
        "scenes": [{"name": name, "nodes": [0]}],
        "nodes": [{"name": name, "mesh": 0}],
        "materials": materials,
        "meshes": [
            {
                "name": name,
                "primitives": [
                    {
                        "attributes": {"POSITION": 0, "NORMAL": 1},
                        "indices": 2,
                        "material": material,
                        "mode": 4,
                    }
                    for _, _, material in primitives
                ],
            }
        ],
        "accessors": [
            {
                "bufferView": 0,
                "componentType": 5126,
                "count": len(positions),
                "type": "VEC3",
                "min": mins,
                "max": maxs,
            },
            {"bufferView": 1, "componentType": 5126, "count": len(normals), "type": "VEC3"},
            {"bufferView": 2, "componentType": 5125, "count": len(indices), "type": "SCALAR"},
        ],
        "bufferViews": [
            {"buffer": 0, "byteOffset": pos_view, "byteLength": len(position_bytes), "target": 34962},
            {"buffer": 0, "byteOffset": norm_view, "byteLength": len(normal_bytes), "target": 34962},
            {"buffer": 0, "byteOffset": index_view, "byteLength": len(index_bytes), "target": 34963},
        ],
        "buffers": [{"byteLength": len(bin_blob)}],
    }
    # Each primitive needs its own accessor range. Rebuild accessors per primitive.
    accessors = []
    mesh_primitives = []
    vertex_start = 0
    index_start = 0
    for offset, count, material in primitives:
        # count is index count; vertices are not packed per primitive in accessors above.
        mesh_primitives.append(
            {
                "attributes": {"POSITION": 0, "NORMAL": 1},
                "indices": 2,
                "material": material,
                "mode": 4,
            }
        )
        vertex_start += 0
        index_start += count
    gltf["meshes"][0]["primitives"] = []
    # One index accessor cannot slice primitives. Split index accessors.
    accessors = [
        {
            "bufferView": 0,
            "componentType": 5126,
            "count": int(len(positions)),
            "type": "VEC3",
            "min": mins,
            "max": maxs,
        },
        {"bufferView": 1, "componentType": 5126, "count": int(len(normals)), "type": "VEC3"},
    ]
    primitives_out = []
    running = 0
    for offset, count, material in primitives:
        accessors.append(
            {
                "bufferView": 2,
                "byteOffset": int(offset * 4),
                "componentType": 5125,
                "count": int(count),
                "type": "SCALAR",
            }
        )
        primitives_out.append(
            {
                "attributes": {"POSITION": 0, "NORMAL": 1},
                "indices": len(accessors) - 1,
                "material": material,
                "mode": 4,
            }
        )
        running += count
    gltf["accessors"] = accessors
    gltf["meshes"][0]["primitives"] = primitives_out
    # byteOffset on accessor requires the bufferView to be aligned; index view starts at index_view.
    json_blob = json.dumps(gltf, separators=(",", ":")).encode("utf8")
    json_blob = pad(json_blob, 4, b" ")
    total = 12 + 8 + len(json_blob) + 8 + len(bin_blob)
    header = struct.pack("<III", 0x46546C67, 2, total)
    json_chunk = struct.pack("<II", len(json_blob), 0x4E4F534A) + json_blob
    bin_chunk = struct.pack("<II", len(bin_blob), 0x004E4942) + bin_blob
    path.write_bytes(header + json_chunk + bin_chunk)


def main():
    washer, washer_colors = appliance((0.12, 0.16, 0.20, 1), (0.78, 0.82, 0.84, 1), (0.72, 0.32, 0.22, 1))
    dryer, dryer_colors = appliance((0.20, 0.28, 0.34, 1), (0.70, 0.78, 0.82, 1), (0.22, 0.40, 0.55, 1))
    write_glb(OUT / "washer.glb", "Washer.kit", *washer, washer_colors)
    write_glb(OUT / "dryer.glb", "Dryer.kit", *dryer, dryer_colors)
    print("wrote", OUT / "washer.glb", OUT / "dryer.glb")


if __name__ == "__main__":
    main()
