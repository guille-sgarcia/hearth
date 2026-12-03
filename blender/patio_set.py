"""Outdoor table and chair for the Ash House patio.

Writes src/building/assets/patio-table.glb and patio-chair.glb.
Feet sit on y=0. The chair faces local +Z (the back is toward -Z).
"""

import json
import os
import struct

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
OUT = os.path.join(ROOT, "src", "building", "assets")

WOOD = [0.55, 0.32, 0.18, 1]
WOOD_DARK = [0.32, 0.18, 0.11, 1]


def box(cx, cy, cz, sx, sy, sz):
    hx, hy, hz = sx / 2, sy / 2, sz / 2
    faces = [
        ((0, -1, 0), [(-hx, -hy, -hz), (hx, -hy, -hz), (hx, -hy, hz), (-hx, -hy, hz)]),
        ((0, 1, 0), [(-hx, hy, hz), (hx, hy, hz), (hx, hy, -hz), (-hx, hy, -hz)]),
        ((0, 0, 1), [(-hx, -hy, hz), (hx, -hy, hz), (hx, hy, hz), (-hx, hy, hz)]),
        ((0, 0, -1), [(hx, -hy, -hz), (-hx, -hy, -hz), (-hx, hy, -hz), (hx, hy, -hz)]),
        ((1, 0, 0), [(hx, -hy, hz), (hx, -hy, -hz), (hx, hy, -hz), (hx, hy, hz)]),
        ((-1, 0, 0), [(-hx, -hy, -hz), (-hx, -hy, hz), (-hx, hy, hz), (-hx, hy, -hz)]),
    ]
    positions = []
    normals = []
    indices = []
    for normal, corners in faces:
        base = len(positions) // 3
        for x, y, z in corners:
            positions.extend((cx + x, cy + y, cz + z))
            normals.extend(normal)
        indices.extend((base, base + 1, base + 2, base, base + 2, base + 3))
    return positions, normals, indices


class Mesh:
    def __init__(self):
        self.positions = []
        self.normals = []
        self.indices = []

    def add(self, cx, cy, cz, sx, sy, sz):
        positions, normals, indices = box(cx, cy, cz, sx, sy, sz)
        shift = len(self.positions) // 3
        self.positions.extend(positions)
        self.normals.extend(normals)
        self.indices.extend(index + shift for index in indices)


def tapered_leg(mesh, x, z, top):
    mesh.add(x, 0.04, z, 0.07, 0.08, 0.07)
    mesh.add(x, top * 0.5, z, 0.045, top - 0.08, 0.045)
    mesh.add(x, top - 0.02, z, 0.055, 0.04, 0.055)


def table():
    """One table: slats sit on the apron, the apron wraps the leg tops, feet at y=0."""
    mesh = Mesh()
    half_x = 0.58
    half_z = 0.34
    slat_h = 0.03
    top = 0.74
    slat_y = top - slat_h / 2
    apron_h = 0.09
    apron_t = 0.05
    # Apron bites a few millimetres into the slats so the top is not floating.
    apron_top = slat_y - slat_h / 2 + 0.008
    apron_y = apron_top - apron_h / 2
    rail_x = half_x - apron_t / 2
    rail_z = half_z - apron_t / 2
    mesh.add(0, apron_y, rail_z, half_x * 2, apron_h, apron_t)
    mesh.add(0, apron_y, -rail_z, half_x * 2, apron_h, apron_t)
    # Short rails run into the long rails so the four corners are solid.
    mesh.add(rail_x, apron_y, 0, apron_t, apron_h, half_z * 2 - apron_t)
    mesh.add(-rail_x, apron_y, 0, apron_t, apron_h, half_z * 2 - apron_t)
    for x in (-rail_x, rail_x):
        for z in (-rail_z, rail_z):
            mesh.add(x, 0.035, z, 0.078, 0.07, 0.078)
            shaft_top = apron_top
            shaft_h = shaft_top - 0.06
            mesh.add(x, 0.06 + shaft_h / 2, z, 0.046, shaft_h, 0.046)
            mesh.add(x, shaft_top - 0.035, z, 0.064, 0.08, 0.064)
    count = 6
    slat = 0.092
    gap = 0.012
    width = count * slat + (count - 1) * gap
    start = -width / 2 + slat / 2
    for index in range(count):
        mesh.add(0, slat_y, start + index * (slat + gap), half_x * 2, slat_h, slat)
    # Bearers under the boards, resting on the short aprons, so the slats are one top.
    bearer_y = apron_top - 0.012
    inner = half_z * 2 - apron_t
    mesh.add(0.22, bearer_y, 0, 0.032, 0.028, inner)
    mesh.add(-0.22, bearer_y, 0, 0.032, 0.028, inner)
    return mesh


def chair():
    """Front toward +Z. Back posts stand on the -Z side."""
    mesh = Mesh()
    for x in (-0.18, 0.18):
        tapered_leg(mesh, x, 0.16, 0.42)
        tapered_leg(mesh, x, -0.16, 0.9)
    mesh.add(0, 0.14, 0, 0.36, 0.02, 0.02)
    mesh.add(-0.18, 0.14, 0, 0.02, 0.02, 0.28)
    mesh.add(0.18, 0.14, 0, 0.02, 0.02, 0.28)
    mesh.add(0, 0.4, 0.16, 0.38, 0.035, 0.03)
    mesh.add(0, 0.4, -0.16, 0.38, 0.035, 0.03)
    for z in (0.05, -0.02, -0.09):
        mesh.add(0, 0.445, z, 0.42, 0.03, 0.055)
    for y in (0.62, 0.74, 0.86):
        mesh.add(0, y, -0.16, 0.36, 0.045, 0.02)
    return mesh


def pack(name, mesh, color):
    positions = struct.pack(f"<{len(mesh.positions)}f", *mesh.positions)
    normals = struct.pack(f"<{len(mesh.normals)}f", *mesh.normals)
    indices = struct.pack(f"<{len(mesh.indices)}H", *mesh.indices)
    blob = positions + normals + indices
    pos_len = len(positions)
    nrm_len = len(normals)
    idx_len = len(indices)
    xs = mesh.positions[0::3]
    ys = mesh.positions[1::3]
    zs = mesh.positions[2::3]
    document = {
        "asset": {"version": "2.0", "generator": "hearth patio_set.py"},
        "scene": 0,
        "scenes": [{"nodes": [0]}],
        "nodes": [{"name": name, "mesh": 0}],
        "meshes": [
            {
                "name": name,
                "primitives": [
                    {
                        "attributes": {"POSITION": 0, "NORMAL": 1},
                        "indices": 2,
                        "material": 0,
                    }
                ],
            }
        ],
        "materials": [
            {
                "name": name + ".wood",
                "pbrMetallicRoughness": {
                    "baseColorFactor": color,
                    "metallicFactor": 0,
                    "roughnessFactor": 0.55,
                },
            }
        ],
        "buffers": [{"byteLength": len(blob)}],
        "bufferViews": [
            {"buffer": 0, "byteOffset": 0, "byteLength": pos_len, "target": 34962},
            {"buffer": 0, "byteOffset": pos_len, "byteLength": nrm_len, "target": 34962},
            {"buffer": 0, "byteOffset": pos_len + nrm_len, "byteLength": idx_len, "target": 34963},
        ],
        "accessors": [
            {
                "bufferView": 0,
                "componentType": 5126,
                "count": len(mesh.positions) // 3,
                "type": "VEC3",
                "min": [min(xs), min(ys), min(zs)],
                "max": [max(xs), max(ys), max(zs)],
            },
            {"bufferView": 1, "componentType": 5126, "count": len(mesh.normals) // 3, "type": "VEC3"},
            {"bufferView": 2, "componentType": 5123, "count": len(mesh.indices), "type": "SCALAR"},
        ],
    }
    js = json.dumps(document, separators=(",", ":")).encode("utf-8")
    js += b" " * ((4 - len(js) % 4) % 4)
    blob += b"\x00" * ((4 - len(blob) % 4) % 4)
    out = bytearray()
    out += struct.pack("<III", 0x46546C67, 2, 12 + 8 + len(js) + 8 + len(blob))
    out += struct.pack("<II", len(js), 0x4E4F534A)
    out += js
    out += struct.pack("<II", len(blob), 0x004E4942)
    out += blob
    return bytes(out)


def main():
    os.makedirs(OUT, exist_ok=True)
    table_path = os.path.join(OUT, "patio-table.glb")
    chair_path = os.path.join(OUT, "patio-chair.glb")
    with open(table_path, "wb") as handle:
        handle.write(pack("PatioTable", table(), WOOD))
    with open(chair_path, "wb") as handle:
        handle.write(pack("PatioChair", chair(), WOOD_DARK))
    print(table_path)
    print(chair_path)


if __name__ == "__main__":
    main()
