/**
 * Original fence kits. A bay is 1 m along local +X, centered on the origin.
 * Posts are separate so a run can repeat them without stretching the posts.
 * Each post continues below y=0 so it sits in the ground.
 */
import { writeFileSync } from 'node:fs';
import * as THREE from 'three';
import { mergeGeometries } from 'three/addons/utils/BufferGeometryUtils.js';

function box(width, height, depth, x, y, z) {
  const geometry = new THREE.BoxGeometry(width, height, depth);
  geometry.translate(x, y, z);
  return geometry;
}

function point(width, height, depth, x, y, z) {
  const geometry = new THREE.ConeGeometry(width * 0.5, height, 4);
  geometry.rotateY(Math.PI / 4);
  geometry.translate(x, y, z);
  return geometry;
}

function mesh(name, geometries, color, roughness) {
  const geometry = mergeGeometries(geometries, false);
  geometry.name = name;
  const material = new THREE.MeshStandardMaterial({ color, roughness, metalness: 0 });
  material.name = name;
  const object = new THREE.Mesh(geometry, material);
  object.name = name;
  object.castShadow = true;
  object.receiveShadow = true;
  return object;
}

function picket() {
  const root = new THREE.Group();
  root.name = 'picket-fence';
  const postHeight = 1.12;
  const bury = 0.2;
  root.add(mesh('Post', [box(0.09, postHeight, 0.09, 0, -bury + postHeight / 2, 0)], '#f4f1ea', 0.58));
  const pickets = [];
  for (let i = 0; i < 7; i += 1) {
    const x = -0.36 + i * 0.12;
    pickets.push(box(0.055, 0.62, 0.02, x, 0.4, 0.02));
    pickets.push(point(0.055, 0.09, 0.02, x, 0.755, 0.02));
  }
  const rails = [
    box(0.92, 0.04, 0.028, 0, 0.28, -0.02),
    box(0.92, 0.04, 0.028, 0, 0.58, -0.02),
  ];
  root.add(mesh('Bay', [...pickets, ...rails], '#f4f1ea', 0.62));
  return root;
}

function wood() {
  const root = new THREE.Group();
  root.name = 'wood-fence';
  const postHeight = 0.86;
  const bury = 0.22;
  root.add(mesh('Post', [box(0.11, postHeight, 0.11, 0, -bury + postHeight / 2, 0)], '#5c3a22', 0.78));
  root.add(
    mesh(
      'Bay',
      [
        box(0.96, 0.12, 0.032, 0, 0.22, 0),
        box(0.96, 0.12, 0.032, 0, 0.46, 0),
      ],
      '#8a5a32',
      0.74,
    ),
  );
  return root;
}

function pad4(length) {
  return (4 - (length % 4)) % 4;
}

function writeGlb(file, root) {
  const meshes = [];
  root.traverse((child) => {
    if (child.isMesh) meshes.push(child);
  });
  const parts = [];
  let byteLength = 0;
  const take = (array) => {
    const bytes = Buffer.from(array.buffer, array.byteOffset, array.byteLength);
    const start = byteLength;
    parts.push(bytes);
    byteLength += bytes.length;
    const gap = pad4(byteLength);
    if (gap) {
      parts.push(Buffer.alloc(gap));
      byteLength += gap;
    }
    return { start, length: bytes.length };
  };
  const bufferViews = [];
  const accessors = [];
  const gltfMeshes = [];
  const nodes = [];
  const materials = [];
  for (const object of meshes) {
    const geometry = object.geometry;
    const position = geometry.getAttribute('position');
    const normal = geometry.getAttribute('normal');
    const uv = geometry.getAttribute('uv');
    const index = geometry.getIndex();
    const view = (attribute, target) => {
      const packed = take(attribute.array ?? attribute);
      const viewIndex = bufferViews.length;
      bufferViews.push({ buffer: 0, byteOffset: packed.start, byteLength: packed.length, target });
      return viewIndex;
    };
    const min = [Infinity, Infinity, Infinity];
    const max = [-Infinity, -Infinity, -Infinity];
    for (let i = 0; i < position.count; i += 1) {
      for (let axis = 0; axis < 3; axis += 1) {
        const value = position.getX ? position.getComponent(i, axis) : position.array[i * 3 + axis];
        min[axis] = Math.min(min[axis], value);
        max[axis] = Math.max(max[axis], value);
      }
    }
    const positionAccessor = accessors.length;
    accessors.push({ bufferView: view(position, 34962), componentType: 5126, count: position.count, type: 'VEC3', min, max });
    const normalAccessor = accessors.length;
    accessors.push({ bufferView: view(normal, 34962), componentType: 5126, count: normal.count, type: 'VEC3' });
    const uvAccessor = accessors.length;
    accessors.push({ bufferView: view(uv, 34962), componentType: 5126, count: uv.count, type: 'VEC2' });
    const indexArray = index.array instanceof Uint32Array && index.count <= 65535 ? Uint16Array.from(index.array) : index.array;
    const indexAccessor = accessors.length;
    accessors.push({
      bufferView: view(indexArray, 34963),
      componentType: indexArray instanceof Uint32Array ? 5125 : 5123,
      count: index.count,
      type: 'SCALAR',
    });
    const color = object.material.color;
    const materialIndex = materials.length;
    materials.push({
      name: object.name,
      pbrMetallicRoughness: {
        baseColorFactor: [color.r, color.g, color.b, 1],
        metallicFactor: 0,
        roughnessFactor: object.material.roughness,
      },
    });
    const meshIndex = gltfMeshes.length;
    gltfMeshes.push({
      name: object.name,
      primitives: [{
        attributes: { POSITION: positionAccessor, NORMAL: normalAccessor, TEXCOORD_0: uvAccessor },
        indices: indexAccessor,
        material: materialIndex,
      }],
    });
    nodes.push({ name: object.name, mesh: meshIndex });
  }
  const json = {
    asset: { version: '2.0', generator: 'hearth fence kit' },
    scene: 0,
    scenes: [{ name: root.name, nodes: nodes.map((_, index) => index) }],
    nodes,
    meshes: gltfMeshes,
    materials,
    accessors,
    bufferViews,
    buffers: [{ byteLength }],
  };
  const jsonChunk = Buffer.from(JSON.stringify(json));
  const jsonPad = pad4(jsonChunk.length);
  const bin = Buffer.concat(parts);
  const header = 12;
  const jsonChunkLength = jsonChunk.length + jsonPad;
  const total = header + 8 + jsonChunkLength + 8 + bin.length;
  const out = Buffer.alloc(total);
  out.writeUInt32LE(0x46546c67, 0);
  out.writeUInt32LE(2, 4);
  out.writeUInt32LE(total, 8);
  out.writeUInt32LE(jsonChunkLength, 12);
  out.writeUInt32LE(0x4e4f534a, 16);
  jsonChunk.copy(out, 20);
  out.fill(0x20, 20 + jsonChunk.length, 20 + jsonChunkLength);
  const binOffset = 20 + jsonChunkLength;
  out.writeUInt32LE(bin.length, binOffset);
  out.writeUInt32LE(0x004e4942, binOffset + 4);
  bin.copy(out, binOffset + 8);
  writeFileSync(file, out);
}

for (const [file, root] of [
  ['src/building/assets/picket-fence.glb', picket()],
  ['src/building/assets/wood-fence.glb', wood()],
]) {
  writeGlb(file, root);
}
