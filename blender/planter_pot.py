"""Planter pot glTF: clay body, a lip, soil, and plants. Origin on the ground.

The neighborhood copies this file. It does not rebuild the pot from boxes.
"""

from __future__ import annotations

import json
import math
import os
import struct


def _pack(parts: list[tuple[list[float], list[float]]], indices: list[int]) -> tuple[bytes, bytes, bytes, list[float], list[float]]:
    pos = b"".join(struct.pack("<fff", *p) for p, _n in parts)
    nrm = b"".join(struct.pack("<fff", *n) for _p, n in parts)
    idx = struct.pack("<" + "H" * len(indices), *indices)
    xs = [p[0] for p, _ in parts]
    ys = [p[1] for p, _ in parts]
    zs = [p[2] for p, _ in parts]
    return pos, nrm, idx, [min(xs), min(ys), min(zs)], [max(xs), max(ys), max(zs)]


def _norm(x: float, y: float, z: float) -> tuple[float, float, float]:
    length = math.sqrt(x * x + y * y + z * z) or 1.0
    return (x / length, y / length, z / length)


def frustum(y0: float, y1: float, r0: float, r1: float, n: int = 18) -> tuple[list, list]:
    verts: list[tuple[list[float], list[float]]] = []
    indices: list[int] = []
    dr = (r1 - r0) / (y1 - y0)
    for i in range(n):
        a0 = math.tau * i / n
        a1 = math.tau * (i + 1) / n
        outward = []
        for y, r, ang in ((y0, r0, a0), (y0, r0, a1), (y1, r1, a1), (y1, r1, a0)):
            nx, ny, nz = _norm(math.cos(ang), -dr, math.sin(ang))
            outward.append(([r * math.cos(ang), y, r * math.sin(ang)], [nx, ny, nz]))
        base = len(verts)
        verts.extend(outward)
        indices.extend((base, base + 1, base + 2, base, base + 2, base + 3))
    # Bottom cap, facing down, so the pot reads as solid from below the ground line.
    center = len(verts)
    verts.append(([0.0, y0, 0.0], [0.0, -1.0, 0.0]))
    ring = []
    for i in range(n):
        ang = math.tau * i / n
        ring.append(len(verts))
        verts.append(([r0 * math.cos(ang), y0, r0 * math.sin(ang)], [0.0, -1.0, 0.0]))
    for i in range(n):
        indices.extend((center, ring[(i + 1) % n], ring[i]))
    return verts, indices


def ring(y: float, major: float, tube: float, major_n: int = 16, tube_n: int = 8) -> tuple[list, list]:
    verts: list[tuple[list[float], list[float]]] = []
    indices: list[int] = []
    grid: list[list[int]] = []
    for i in range(major_n):
        ang = math.tau * i / major_n
        row = []
        cx, cz = major * math.cos(ang), major * math.sin(ang)
        for j in range(tube_n):
            t = math.tau * j / tube_n
            nx = math.cos(ang) * math.cos(t)
            ny = math.sin(t)
            nz = math.sin(ang) * math.cos(t)
            row.append(len(verts))
            verts.append(([cx + nx * tube, y + ny * tube, cz + nz * tube], [nx, ny, nz]))
        grid.append(row)
    for i in range(major_n):
        nxt = (i + 1) % major_n
        for j in range(tube_n):
            jn = (j + 1) % tube_n
            a, b = grid[i][j], grid[nxt][j]
            c, d = grid[nxt][jn], grid[i][jn]
            indices.extend((a, b, c, a, c, d))
    return verts, indices


def disk(y0: float, y1: float, radius: float, n: int = 16) -> tuple[list, list]:
    body, idx = frustum(y0, y1, radius, radius, n)
    top = len(body)
    body.append(([0.0, y1, 0.0], [0.0, 1.0, 0.0]))
    ring_ids = []
    for i in range(n):
        ang = math.tau * i / n
        ring_ids.append(len(body))
        body.append(([radius * math.cos(ang), y1, radius * math.sin(ang)], [0.0, 1.0, 0.0]))
    for i in range(n):
        idx.extend((top, ring_ids[i], ring_ids[(i + 1) % n]))
    return body, idx


def cone(tip: tuple[float, float, float], radius: float, height: float, n: int = 8) -> tuple[list, list]:
    verts: list[tuple[list[float], list[float]]] = []
    indices: list[int] = []
    tx, ty, tz = tip
    base_y = ty - height
    for i in range(n):
        a0 = math.tau * i / n
        a1 = math.tau * (i + 1) / n
        p0 = [tx + radius * math.cos(a0), base_y, tz + radius * math.sin(a0)]
        p1 = [tx + radius * math.cos(a1), base_y, tz + radius * math.sin(a1)]
        tip_p = [tx, ty, tz]
        # Outward-ish normal from the side.
        mid = [(p0[0] + p1[0]) * 0.5 - tx, base_y - ty, (p0[2] + p1[2]) * 0.5 - tz]
        normal = _norm(mid[0], height * 0.35, mid[2])
        base = len(verts)
        verts.extend(((p0, normal), (p1, normal), (tip_p, normal)))
        indices.extend((base, base + 1, base + 2))
    return verts, indices


def sphere(center: tuple[float, float, float], radius: float, seg: int = 8) -> tuple[list, list]:
    verts: list[tuple[list[float], list[float]]] = []
    indices: list[int] = []
    for i in range(seg):
        phi0 = math.pi * i / seg
        phi1 = math.pi * (i + 1) / seg
        for j in range(seg * 2):
            th0 = math.tau * j / (seg * 2)
            th1 = math.tau * (j + 1) / (seg * 2)
            corners = []
            for phi, th in ((phi0, th0), (phi0, th1), (phi1, th1), (phi1, th0)):
                n = _norm(math.sin(phi) * math.cos(th), math.cos(phi), math.sin(phi) * math.sin(th))
                corners.append(([center[0] + n[0] * radius, center[1] + n[1] * radius, center[2] + n[2] * radius], list(n)))
            base = len(verts)
            verts.extend(corners)
            indices.extend((base, base + 1, base + 2, base, base + 2, base + 3))
    return verts, indices


def _extend(bucket: tuple[list, list], part: tuple[list, list]) -> None:
    offset = len(bucket[0])
    bucket[0].extend(part[0])
    bucket[1].extend(i + offset for i in part[1])


def build_parts() -> dict[str, tuple[list, list]]:
    clay: tuple[list, list] = ([], [])
    rim: tuple[list, list] = ([], [])
    soil: tuple[list, list] = ([], [])
    leaf: tuple[list, list] = ([], [])
    bloom: tuple[list, list] = ([], [])
    _extend(clay, frustum(0.0, 0.30, 0.12, 0.185, 20))
    _extend(rim, ring(0.305, 0.20, 0.032, 18, 8))
    _extend(soil, disk(0.24, 0.275, 0.155, 16))
    clumps = (
        (0.0, 0.52, 0.0, 0.16, 0.24),
        (0.09, 0.46, 0.06, 0.12, 0.18),
        (-0.08, 0.46, -0.05, 0.12, 0.18),
        (0.02, 0.5, -0.09, 0.11, 0.16),
        (-0.03, 0.48, 0.09, 0.1, 0.15),
    )
    for x, y, z, radius, height in clumps:
        _extend(leaf, cone((x, y, z), radius, height, 8))
    for center, radius in (((0.06, 0.54, 0.05), 0.05), ((-0.07, 0.5, 0.02), 0.045), ((0.01, 0.56, -0.04), 0.042)):
        _extend(bloom, sphere(center, radius, 6))
    return {"clay": clay, "rim": rim, "soil": soil, "leaf": leaf, "bloom": bloom}


COLORS = {
    "clay": ("PotClay", [0.769, 0.478, 0.322, 1.0], 0.55),
    "rim": ("PotRim", [0.910, 0.690, 0.545, 1.0], 0.42),
    "soil": ("PotSoil", [0.420, 0.290, 0.196, 1.0], 0.92),
    "leaf": ("PotLeaf", [0.275, 0.520, 0.230, 1.0], 0.62),
    "bloom": ("PotBloom", [0.831, 0.325, 0.408, 1.0], 0.45),
}


def write_planter_pot(path: str) -> None:
    parts = build_parts()
    blobs = []
    views = []
    accessors = []
    primitives = []
    materials = []
    cursor = 0

    def align(n: int = 4) -> None:
        nonlocal cursor
        pad = (-cursor) % n
        if pad:
            blobs.append(b"\x00" * pad)
            cursor += pad

    for index, key in enumerate(("clay", "rim", "soil", "leaf", "bloom")):
        verts, indices = parts[key]
        pos, nrm, idx, vmin, vmax = _pack(verts, indices)
        align(4)
        pos_off = cursor
        blobs.append(pos)
        cursor += len(pos)
        align(4)
        nrm_off = cursor
        blobs.append(nrm)
        cursor += len(nrm)
        align(2)
        idx_off = cursor
        blobs.append(idx)
        cursor += len(idx)
        views.append({"buffer": 0, "byteOffset": pos_off, "byteLength": len(pos), "target": 34962})
        views.append({"buffer": 0, "byteOffset": nrm_off, "byteLength": len(nrm), "target": 34962})
        views.append({"buffer": 0, "byteOffset": idx_off, "byteLength": len(idx), "target": 34963})
        base = index * 3
        accessors.append({"bufferView": base, "componentType": 5126, "count": len(verts), "type": "VEC3", "min": vmin, "max": vmax})
        accessors.append({"bufferView": base + 1, "componentType": 5126, "count": len(verts), "type": "VEC3"})
        accessors.append({"bufferView": base + 2, "componentType": 5123, "count": len(indices), "type": "SCALAR"})
        primitives.append({
            "attributes": {"POSITION": base, "NORMAL": base + 1},
            "indices": base + 2,
            "material": index,
        })
        name, color, rough = COLORS[key]
        materials.append({
            "name": name,
            "doubleSided": True,
            "pbrMetallicRoughness": {"baseColorFactor": color, "metallicFactor": 0, "roughnessFactor": rough},
        })

    binary = b"".join(blobs)
    document = {
        "asset": {"version": "2.0", "generator": "hearth planter-pot"},
        "scene": 0,
        "scenes": [{"nodes": [0]}],
        "nodes": [{"name": "Planter.pot", "mesh": 0}],
        "meshes": [{"name": "Planter.pot", "primitives": primitives}],
        "materials": materials,
        "buffers": [{"byteLength": len(binary)}],
        "bufferViews": views,
        "accessors": accessors,
    }
    payload = json.dumps(document, separators=(",", ":")).encode("utf-8")
    payload += b" " * ((-len(payload)) % 4)
    binary += b"\x00" * ((-len(binary)) % 4)
    glb = bytearray()
    glb += struct.pack("<III", 0x46546C67, 2, 12 + 8 + len(payload) + 8 + len(binary))
    glb += struct.pack("<II", len(payload), 0x4E4F534A)
    glb += payload
    glb += struct.pack("<II", len(binary), 0x004E4942)
    glb += binary
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as handle:
        handle.write(glb)


if __name__ == "__main__":
    root = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
    write_planter_pot(os.path.join(root, "src", "building", "assets", "planter-pot.glb"))
