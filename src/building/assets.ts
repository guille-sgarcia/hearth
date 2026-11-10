import * as THREE from 'three';
import { GLTFLoader } from 'three/addons/loaders/GLTFLoader.js';

/** glTF written by Blender. These are the meshes the build tools place. */
export const BUILDING_ASSET_FILES = {
  house: 'ellison-house.glb',
  stoneHouse: 'masonry-house.glb',
  wall: 'wall.glb',
  roof: 'roof.glb',
  door: 'door.glb',
  window: 'window.glb',
  floor: 'floor-oak.glb',
  tile: 'floor-tile.glb',
  painted: 'floor-painted.glb',
  stair: 'stair.glb',
  bed: 'bed.glb',
  pantry: 'pantry.glb',
  seat: 'seat.glb',
  table: 'table.glb',
  person: 'person.glb',
} as const;

export interface BuildingAssets {
  house: THREE.Group;
  stoneHouse: THREE.Group;
  wall: THREE.Object3D;
  roof: THREE.Object3D;
  door: THREE.Object3D;
  window: THREE.Object3D;
  floor: THREE.Object3D;
  tile: THREE.Object3D;
  painted: THREE.Object3D;
  stair: THREE.Object3D;
  bed: THREE.Object3D;
  pantry: THREE.Object3D;
  seat: THREE.Object3D;
  table: THREE.Object3D;
  person: THREE.Object3D;
}

/** Unit wall exported along city +X: 1 m long, 2.4 m tall, 0.22 m thick. */
export const KIT_WALL = { length: 1, height: 2.4, thickness: 0.22 };
/** Door kit fills a 1 m by 2.05 m opening on that same axis. */
export const KIT_DOOR = { width: 1, height: 2.05 };
/** Window kit fills a 1 m by 1 m opening, with its origin on the sill. */
export const KIT_WINDOW = { width: 1, height: 1 };
/** Straight run centered on the origin. Local +X climbs. */
export const KIT_STAIR = { run: 2.2, rise: 1.6, width: 0.9 };
/** Floor kits are 0.5 m squares centered on the origin. */
export const FLOOR_MODULE = 0.5;
/** Gable kit along +X. Eaves sit at local y=0. Depth is centered on Z. */
export const KIT_ROOF = { length: 1, depth: 4, rise: 1.2 };

/** Three.js strips dots out of glTF node names. Blender's names live on userData. */
function restoreBlenderNames(root: THREE.Object3D) {
  root.traverse((child) => {
    const original = child.userData.name;
    if (typeof original === 'string' && original.length > 0) child.name = original;
  });
}

function prepare(root: THREE.Object3D) {
  root.traverse((child) => {
    const mesh = child as THREE.Mesh;
    if (!mesh.isMesh) return;
    const glass = child.name.includes('.glass');
    mesh.castShadow = !glass;
    mesh.receiveShadow = true;
    const materials = Array.isArray(mesh.material) ? mesh.material : [mesh.material];
    for (const material of materials) {
      material.side = THREE.DoubleSide;
      if (glass) {
        material.transparent = true;
        material.depthWrite = false;
      }
    }
  });
}

async function parseAsset(loader: GLTFLoader, buffer: ArrayBuffer, name: string): Promise<THREE.Group> {
  const gltf = await loader.parseAsync(buffer, '');
  gltf.scene.name = name;
  restoreBlenderNames(gltf.scene);
  prepare(gltf.scene);
  return gltf.scene;
}

export async function loadBuildingAssets(
  files: Record<keyof typeof BUILDING_ASSET_FILES, ArrayBuffer>,
): Promise<BuildingAssets> {
  const loader = new GLTFLoader();
  const [house, stoneHouse, wall, roof, door, window, floor, tile, painted, stair, bed, pantry, seat, table, person] = await Promise.all([
    parseAsset(loader, files.house, 'house'),
    parseAsset(loader, files.stoneHouse, 'stone-house'),
    parseAsset(loader, files.wall, 'wall'),
    parseAsset(loader, files.roof, 'roof'),
    parseAsset(loader, files.door, 'door'),
    parseAsset(loader, files.window, 'window'),
    parseAsset(loader, files.floor, 'floor'),
    parseAsset(loader, files.tile, 'tile'),
    parseAsset(loader, files.painted, 'painted'),
    parseAsset(loader, files.stair, 'stair'),
    parseAsset(loader, files.bed, 'bed'),
    parseAsset(loader, files.pantry, 'pantry'),
    parseAsset(loader, files.seat, 'seat'),
    parseAsset(loader, files.table, 'table'),
    parseAsset(loader, files.person, 'person'),
  ]);
  return { house, stoneHouse, wall, roof, door, window, floor, tile, painted, stair, bed, pantry, seat, table, person };
}
