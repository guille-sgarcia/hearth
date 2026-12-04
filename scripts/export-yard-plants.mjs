/**
 * Original Ash yard plants. Trunks and stems are built so their lowest
 * vertices sit on y = 0, which is the neighborhood ground.
 *
 * Run: node scripts/export-yard-plants.mjs
 */
import { readFileSync, writeFileSync } from "node:fs";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const outDir = resolve(dirname(fileURLToPath(import.meta.url)), "../src/building/assets");

function mesh() {
  return { positions: [], indices: [] };
}

function pushVert(m, x, y, z) {
  m.positions.push(x, y, z);
  return m.positions.length / 3 - 1;
}

function tri(m, a, b, c) {
  m.indices.push(a, b, c);
}

/** Vertical cone or cylinder. The y0 ring is the ground contact when y0 is 0. */
function lathe(m, y0, y1, r0, r1, seg, ox = 0, oz = 0) {
  const bottom = [];
  const top = [];
  for (let i = 0; i < seg; i++) {
    const a = (i / seg) * Math.PI * 2;
    const c = Math.cos(a);
    const s = Math.sin(a);
    bottom.push(pushVert(m, ox + c * r0, y0, oz + s * r0));
    top.push(pushVert(m, ox + c * r1, y1, oz + s * r1));
  }
  for (let i = 0; i < seg; i++) {
    const j = (i + 1) % seg;
    tri(m, bottom[i], top[i], top[j]);
    tri(m, bottom[i], top[j], bottom[j]);
  }
  const cap = pushVert(m, ox, y0, oz);
  for (let i = 0; i < seg; i++) tri(m, cap, bottom[(i + 1) % seg], bottom[i]);
  return { bottom, top };
}

/** A root that lies on the ground: its underside is y = 0 along the whole length. */
function groundRoot(m, length, r0, r1, yaw, seg = 6) {
  const c = Math.cos(yaw);
  const s = Math.sin(yaw);
  const rings = 4;
  let prev = null;
  for (let step = 0; step <= rings; step++) {
    const t = step / rings;
    const r = r0 + (r1 - r0) * t;
    const along = length * t;
    const ring = [];
    for (let i = 0; i < seg; i++) {
      const a = (i / seg) * Math.PI * 2;
      const localY = r + Math.sin(a) * r;
      const side = Math.cos(a) * r;
      const x = c * along - s * side;
      const z = s * along + c * side;
      ring.push(pushVert(m, x, localY, z));
    }
    if (prev) {
      for (let i = 0; i < seg; i++) {
        const j = (i + 1) % seg;
        tri(m, prev[i], ring[i], ring[j]);
        tri(m, prev[i], ring[j], prev[j]);
      }
    }
    prev = ring;
  }
}

function sphere(m, cx, cy, cz, rx, ry, rz, seg = 10, rings = 7) {
  const grid = [];
  for (let iy = 0; iy <= rings; iy++) {
    const v = (iy / rings) * Math.PI;
    const row = [];
    for (let ix = 0; ix < seg; ix++) {
      const u = (ix / seg) * Math.PI * 2;
      row.push(
        pushVert(
          m,
          cx + Math.cos(u) * Math.sin(v) * rx,
          cy + Math.cos(v) * ry,
          cz + Math.sin(u) * Math.sin(v) * rz,
        ),
      );
    }
    grid.push(row);
  }
  for (let iy = 0; iy < rings; iy++) {
    for (let ix = 0; ix < seg; ix++) {
      const j = (ix + 1) % seg;
      tri(m, grid[iy][ix], grid[iy + 1][ix], grid[iy + 1][j]);
      tri(m, grid[iy][ix], grid[iy + 1][j], grid[iy][j]);
    }
  }
}

function yardTree() {
  const trunk = mesh();
  // Forked trunk. Every section's lowest ring is the flare on the ground.
  lathe(trunk, 0, 0.22, 0.2, 0.15, 10);
  lathe(trunk, 0.22, 0.85, 0.15, 0.1, 8, 0.01, 0.0);
  lathe(trunk, 0.85, 1.45, 0.1, 0.055, 8, 0.06, 0.02);
  lathe(trunk, 1.15, 1.85, 0.07, 0.03, 6, -0.16, 0.05);
  lathe(trunk, 1.2, 1.7, 0.055, 0.025, 6, 0.22, -0.08);
  groundRoot(trunk, 0.55, 0.07, 0.015, 0.4);
  groundRoot(trunk, 0.48, 0.06, 0.012, 2.4);
  groundRoot(trunk, 0.42, 0.055, 0.012, 4.2);

  const crown = mesh();
  const clumps = [
    [0.05, 2.15, 0.02, 0.62, 0.48, 0.58],
    [-0.42, 1.85, 0.18, 0.38, 0.32, 0.36],
    [0.48, 1.78, -0.12, 0.4, 0.3, 0.36],
    [0.12, 2.45, -0.08, 0.34, 0.28, 0.32],
    [-0.18, 1.62, -0.38, 0.32, 0.26, 0.3],
    [0.28, 2.05, 0.36, 0.3, 0.24, 0.28],
  ];
  for (const [x, y, z, rx, ry, rz] of clumps) sphere(crown, x, y, z, rx, ry, rz);
  return [
    { name: "Trunk", color: [0.42, 0.26, 0.16, 1], mesh: trunk },
    { name: "Crown", color: [0.22, 0.48, 0.24, 1], mesh: crown },
  ];
}

function shrub() {
  const stem = mesh();
  const shoots = [
    [0, 0, 0.62, 0.045, 0.02],
    [0.08, 0.04, 0.48, 0.032, 0.014],
    [-0.07, -0.03, 0.52, 0.03, 0.012],
    [0.02, -0.08, 0.4, 0.028, 0.012],
  ];
  for (const [x, z, h, r0, r1] of shoots) lathe(stem, 0, h, r0, r1, 6, x, z);
  groundRoot(stem, 0.22, 0.028, 0.008, 1.1, 5);
  groundRoot(stem, 0.18, 0.024, 0.008, 3.6, 5);

  const foliage = mesh();
  const clumps = [
    [0.0, 0.58, 0.0, 0.28, 0.22, 0.26],
    [0.16, 0.5, 0.06, 0.18, 0.16, 0.16],
    [-0.14, 0.48, -0.05, 0.16, 0.15, 0.16],
    [0.02, 0.72, -0.02, 0.14, 0.12, 0.13],
  ];
  for (const [x, y, z, rx, ry, rz] of clumps) sphere(foliage, x, y, z, rx, ry, rz, 8, 6);
  return [
    { name: "Stem", color: [0.36, 0.24, 0.14, 1], mesh: stem },
    { name: "Foliage", color: [0.29, 0.52, 0.28, 1], mesh: foliage },
  ];
}

function bounds(values, stride, offset) {
  let min = Infinity;
  let max = -Infinity;
  for (let i = offset; i < values.length; i += stride) {
    min = Math.min(min, values[i]);
    max = Math.max(max, values[i]);
  }
  return [min, max];
}

function glb(primitives) {
  const buffers = [];
  const bufferViews = [];
  const accessors = [];
  const materials = [];
  const meshes = [];
  const nodes = [];
  let byteOffset = 0;
  const binParts = [];

  function align(n) {
    const pad = (4 - (byteOffset % 4)) % 4;
    if (pad) {
      binParts.push(Buffer.alloc(pad));
      byteOffset += pad;
    }
    return n;
  }

  function append(data) {
    align();
    const view = byteOffset;
    binParts.push(data);
    byteOffset += data.length;
    return view;
  }

  for (const prim of primitives) {
    const pos = new Float32Array(prim.mesh.positions);
    const idx = new Uint16Array(prim.mesh.indices);
    const posView = append(Buffer.from(pos.buffer));
    bufferViews.push({ buffer: 0, byteOffset: posView, byteLength: pos.byteLength, target: 34962 });
    const posAcc = accessors.length;
    accessors.push({
      bufferView: bufferViews.length - 1,
      componentType: 5126,
      count: pos.length / 3,
      type: "VEC3",
      min: [bounds(pos, 3, 0)[0], bounds(pos, 3, 1)[0], bounds(pos, 3, 2)[0]],
      max: [bounds(pos, 3, 0)[1], bounds(pos, 3, 1)[1], bounds(pos, 3, 2)[1]],
    });
    const idxView = append(Buffer.from(idx.buffer));
    bufferViews.push({ buffer: 0, byteOffset: idxView, byteLength: idx.byteLength, target: 34963 });
    const idxAcc = accessors.length;
    accessors.push({
      bufferView: bufferViews.length - 1,
      componentType: 5123,
      count: idx.length,
      type: "SCALAR",
    });
    const mat = materials.length;
    materials.push({
      name: prim.name,
      pbrMetallicRoughness: {
        baseColorFactor: prim.color,
        metallicFactor: 0,
        roughnessFactor: 0.86,
      },
    });
    const meshIndex = meshes.length;
    meshes.push({
      name: prim.name,
      primitives: [{ attributes: { POSITION: posAcc }, indices: idxAcc, material: mat }],
    });
    nodes.push({ name: prim.name, mesh: meshIndex });
  }

  const json = {
    asset: { version: "2.0", generator: "hearth yard plants" },
    scene: 0,
    scenes: [{ nodes: nodes.map((_, i) => i) }],
    nodes,
    meshes,
    materials,
    accessors,
    bufferViews,
    buffers: [{ byteLength: byteOffset }],
  };
  const jsonBuf = Buffer.from(JSON.stringify(json));
  const jsonPad = (4 - (jsonBuf.length % 4)) % 4;
  const jsonChunk = Buffer.concat([jsonBuf, Buffer.alloc(jsonPad, 0x20)]);
  const bin = Buffer.concat(binParts);
  const header = Buffer.alloc(12);
  header.writeUInt32LE(0x46546c67, 0);
  header.writeUInt32LE(2, 4);
  header.writeUInt32LE(12 + 8 + jsonChunk.length + 8 + bin.length, 8);
  const jh = Buffer.alloc(8);
  jh.writeUInt32LE(jsonChunk.length, 0);
  jh.writeUInt32LE(0x4e4f534a, 4);
  const bh = Buffer.alloc(8);
  bh.writeUInt32LE(bin.length, 0);
  bh.writeUInt32LE(0x004e4942, 4);
  return Buffer.concat([header, jh, jsonChunk, bh, bin]);
}

const treePath = resolve(outDir, "yard-tree.glb");
const shrubPath = resolve(outDir, "shrub.glb");
writeFileSync(treePath, glb(yardTree()));
writeFileSync(shrubPath, glb(shrub()));

function lowest(path, nodeName) {
  const bytes = readFileSync(path);
  const jsonLength = bytes.readUInt32LE(12);
  const doc = JSON.parse(bytes.subarray(20, 20 + jsonLength).toString("utf8"));
  const node = doc.nodes.find((item) => item.name === nodeName);
  const prim = doc.meshes[node.mesh].primitives[0];
  return doc.accessors[prim.attributes.POSITION].min[1];
}

const trunkMin = lowest(treePath, "Trunk");
const stemMin = lowest(shrubPath, "Stem");
if (trunkMin !== 0 || stemMin !== 0) {
  throw new Error(`expected bases on the ground, trunk ${trunkMin} stem ${stemMin}`);
}
console.log("wrote", treePath, shrubPath);
