/**
 * Original stoop meshes for Ash House.
 * Local origin is the door's south face, on the ground, centered on the door.
 * +X runs along the facade. -Z runs out into the yard. Y is up.
 * The top landing's north face is z=0 (the door). The lowest tread's underside is y=0 (the ground).
 */
import { writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const outDir = join(dirname(fileURLToPath(import.meta.url)), "../src/building/assets");

function box(x0, x1, y0, y1, z0, z1) {
  const faces = [
    [[x0, y0, z1], [x1, y0, z1], [x1, y1, z1], [x0, y1, z1], [0, 0, 1]],
    [[x1, y0, z0], [x0, y0, z0], [x0, y1, z0], [x1, y1, z0], [0, 0, -1]],
    [[x0, y1, z1], [x1, y1, z1], [x1, y1, z0], [x0, y1, z0], [0, 1, 0]],
    [[x0, y0, z0], [x1, y0, z0], [x1, y0, z1], [x0, y0, z1], [0, -1, 0]],
    [[x1, y0, z1], [x1, y0, z0], [x1, y1, z0], [x1, y1, z1], [1, 0, 0]],
    [[x0, y0, z0], [x0, y0, z1], [x0, y1, z1], [x0, y1, z0], [-1, 0, 0]],
  ];
  const positions = [];
  const normals = [];
  const indices = [];
  for (const face of faces) {
    const normal = face[4];
    const start = positions.length / 3;
    for (const corner of face.slice(0, 4)) {
      positions.push(...corner);
      normals.push(...normal);
    }
    indices.push(start, start + 1, start + 2, start, start + 2, start + 3);
  }
  return { positions, normals, indices };
}

function merge(parts) {
  const positions = [];
  const normals = [];
  const indices = [];
  for (const part of parts) {
    const offset = positions.length / 3;
    positions.push(...part.positions);
    normals.push(...part.normals);
    for (const index of part.indices) indices.push(index + offset);
  }
  return { positions, normals, indices };
}

function glb(nodes) {
  const buffer = [];
  const views = [];
  const accessors = [];
  const meshes = [];
  const materials = [];
  const materialIndex = new Map();

  function align(n) {
    while (buffer.length % n) buffer.push(0);
  }

  function pushArray(array, componentType, type, count) {
    align(4);
    const byteOffset = buffer.length;
    const bytes = Buffer.from(array.buffer, array.byteOffset, array.byteLength);
    buffer.push(...bytes);
    const view = views.length;
    views.push({ buffer: 0, byteOffset, byteLength: bytes.length });
    const accessor = accessors.length;
    const min = [];
    const max = [];
    const stride = type === "SCALAR" ? 1 : type === "VEC3" ? 3 : 1;
    for (let i = 0; i < count; i++) {
      for (let k = 0; k < stride; k++) {
        const value = array[i * stride + k];
        min[k] = min[k] === undefined ? value : Math.min(min[k], value);
        max[k] = max[k] === undefined ? value : Math.max(max[k], value);
      }
    }
    accessors.push({ bufferView: view, componentType, count, type, min, max });
    return accessor;
  }

  const gltfNodes = nodes.map((node) => {
    let mat = materialIndex.get(node.color);
    if (mat === undefined) {
      mat = materials.length;
      materialIndex.set(node.color, mat);
      const [r, g, b] = node.color;
      materials.push({
        name: node.material,
        pbrMetallicRoughness: {
          baseColorFactor: [r, g, b, 1],
          metallicFactor: 0,
          roughnessFactor: node.roughness ?? 0.72,
        },
      });
    }
    const geometry = merge(node.boxes.map((item) => box(...item)));
    const position = pushArray(new Float32Array(geometry.positions), 5126, "VEC3", geometry.positions.length / 3);
    const normal = pushArray(new Float32Array(geometry.normals), 5126, "VEC3", geometry.normals.length / 3);
    const index = pushArray(new Uint16Array(geometry.indices), 5123, "SCALAR", geometry.indices.length);
    const mesh = meshes.length;
    meshes.push({
      name: node.name,
      primitives: [{ attributes: { POSITION: position, NORMAL: normal }, indices: index, material: mat }],
    });
    return { name: node.name, mesh };
  });

  align(4);
  const json = {
    asset: { version: "2.0", generator: "hearth-front-porch" },
    scene: 0,
    scenes: [{ nodes: gltfNodes.map((_, index) => index) }],
    nodes: gltfNodes,
    meshes,
    materials,
    accessors,
    bufferViews: views,
    buffers: [{ byteLength: buffer.length }],
  };
  const jsonBytes = Buffer.from(JSON.stringify(json));
  const jsonPad = (4 - (jsonBytes.length % 4)) % 4;
  const bin = Buffer.from(buffer);
  const binPad = (4 - (bin.length % 4)) % 4;
  const total = 12 + 8 + jsonBytes.length + jsonPad + 8 + bin.length + binPad;
  const file = Buffer.alloc(total);
  file.writeUInt32LE(0x46546c67, 0);
  file.writeUInt32LE(2, 4);
  file.writeUInt32LE(total, 8);
  let cursor = 12;
  file.writeUInt32LE(jsonBytes.length + jsonPad, cursor);
  file.writeUInt32LE(0x4e4f534a, cursor + 4);
  jsonBytes.copy(file, cursor + 8);
  file.fill(0x20, cursor + 8 + jsonBytes.length, cursor + 8 + jsonBytes.length + jsonPad);
  cursor += 8 + jsonBytes.length + jsonPad;
  file.writeUInt32LE(bin.length + binPad, cursor);
  file.writeUInt32LE(0x004e4942, cursor + 4);
  bin.copy(file, cursor + 8);
  return file;
}

const wood = [0.62, 0.4, 0.24];
const tread = [0.72, 0.54, 0.36];
const trim = [0.91, 0.86, 0.78];
const shingle = [0.72, 0.28, 0.18];

// Each tread is solid down to y=0. The highest block runs through the door plane (z=0).
const landing = [-1.15, 1.15, 0, 0.18, -0.85, 0.14];
const stepMid = [-1.05, 1.05, 0, 0.12, -1.4, -0.78];
const stepLow = [-1.1, 1.1, 0, 0.06, -1.95, -1.32];

const steps = glb([
  {
    name: "Steps.front",
    material: "StepTread",
    color: tread,
    roughness: 0.78,
    boxes: [landing, stepMid, stepLow],
  },
]);

const porch = glb([
  {
    name: "Porch.deck",
    material: "PorchWood",
    color: wood,
    roughness: 0.62,
    boxes: [
      [-1.2, 1.2, 0.18, 0.24, -1.22, 0.1],
      [-1.2, -1.08, 0, 0.18, -1.24, 0.02],
      [1.08, 1.2, 0, 0.18, -1.24, 0.02],
      [-1.08, 1.08, 0, 0.1, -1.24, -1.16],
    ],
  },
  {
    name: "Porch.posts",
    material: "PorchTrim",
    color: trim,
    roughness: 0.5,
    boxes: [
      // Posts run from the ground up into the beam.
      [-1.18, -1.02, 0, 2.58, -1.22, -1.06],
      [1.02, 1.18, 0, 2.58, -1.22, -1.06],
      [-1.28, 1.28, 2.32, 2.5, -1.32, -0.98],
      [-1.28, -1.02, 2.32, 2.5, -1.06, 0.08],
      [1.02, 1.28, 2.32, 2.5, -1.06, 0.08],
    ],
  },
  {
    name: "Porch.roof",
    material: "PorchShingle",
    color: shingle,
    roughness: 0.84,
    boxes: [
      // Underside sits inside the beam so the posts carry the roof.
      [-1.48, 1.48, 2.4, 2.56, -1.5, 0.1],
      [-1.48, 1.48, 2.52, 2.64, -1.15, 0.06],
    ],
  },
]);

writeFileSync(join(outDir, "front-steps.glb"), steps);
writeFileSync(join(outDir, "porch.glb"), porch);
console.log("wrote", steps.length, porch.length);
