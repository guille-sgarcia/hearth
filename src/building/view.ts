import * as THREE from 'three';

import { FLOOR_MODULE, KIT_DOOR, KIT_RETURN, KIT_ROOF, KIT_STAIR, KIT_WALL, KIT_WINDOW, type BuildingAssets } from './assets.ts';
import { pointInPolygon } from './geom.ts';
import type { FloorFinish, FurnitureKind, HouseholdModel, Opening, RoofSpan, StairRun, WallSegment } from './model.ts';
import { deriveRooms } from './rooms.ts';

const HOUSEHOLD = 'hearth-household';
const GROUND = 'hearth-city-ground';

function renamePrefix(root: THREE.Object3D, from: string, to: string) {
  root.traverse((child) => {
    if (child.name.startsWith(from)) child.name = to + child.name.slice(from.length);
  });
}

function pieceId(name: string, prefix: string): string | undefined {
  if (!name.startsWith(prefix)) return undefined;
  const rest = name.slice(prefix.length);
  const dot = rest.indexOf('.');
  return dot === -1 ? rest : rest.slice(0, dot);
}

function wallYaw(wall: WallSegment): number {
  return Math.atan2(-(wall.b.z - wall.a.z), wall.b.x - wall.a.x);
}

function placeKit(
  template: THREE.Object3D,
  wall: WallSegment,
  along: number,
  y: number,
  scale: THREE.Vector3,
  from: string,
  to: string,
): THREE.Object3D {
  const piece = template.clone(true);
  renamePrefix(piece, from, to);
  const dx = wall.b.x - wall.a.x;
  const dz = wall.b.z - wall.a.z;
  const length = Math.hypot(dx, dz) || 1;
  piece.position.set(wall.a.x + (dx * along) / length, y, wall.a.z + (dz * along) / length);
  piece.rotation.y = wallYaw(wall);
  piece.scale.copy(scale);
  return piece;
}

function placeWall(assets: BuildingAssets, wall: WallSegment): THREE.Object3D {
  const length = Math.hypot(wall.b.x - wall.a.x, wall.b.z - wall.a.z);
  return placeKit(
    assets.wall,
    wall,
    0,
    0,
    new THREE.Vector3(length / KIT_WALL.length, wall.height / KIT_WALL.height, wall.thickness / KIT_WALL.thickness),
    'Wall.kit',
    `Wall.${wall.id}`,
  );
}

function placeOpening(assets: BuildingAssets, opening: Opening, wall: WallSegment): THREE.Object3D {
  const door = opening.kind === 'door';
  const plank = door && opening.style === 'plank';
  const casement = !door && opening.style === 'casement';
  const kit = door ? KIT_DOOR : KIT_WINDOW;
  const template = plank ? assets.plankDoor : casement ? assets.casement : door ? assets.door : assets.window;
  const from = plank ? 'Door.plank' : casement ? 'Window.casement' : door ? 'Door.kit' : 'Window.kit';
  return placeKit(
    template,
    wall,
    opening.along,
    opening.sill,
    new THREE.Vector3(opening.width / kit.width, opening.height / kit.height, wall.thickness / KIT_WALL.thickness),
    from,
    door ? `Door.${opening.id}` : `Window.${opening.id}`,
  );
}

const FURNITURE_KIT: Record<FurnitureKind, { asset: keyof BuildingAssets; from: string; to: (id: string) => string }> = {
  bed: { asset: 'bed', from: 'Bed.kit', to: (id) => `Bed.${id}` },
  food_storage: { asset: 'pantry', from: 'Pantry.kit', to: (id) => `Pantry.${id}` },
  seat: { asset: 'seat', from: 'Seat.kit', to: (id) => `Seat.${id}` },
  table: { asset: 'table', from: 'Table.kit', to: (id) => `Table.${id}` },
};

function placeFurniture(assets: BuildingAssets, model: HouseholdModel, id: string): THREE.Object3D | undefined {
  const piece = model.furniture.find((item) => item.id === id);
  if (!piece) return undefined;
  const kit = FURNITURE_KIT[piece.kind];
  const object = assets[kit.asset].clone(true);
  renamePrefix(object, kit.from, kit.to(piece.id));
  if (piece.kind === 'bed') renamePrefix(object, 'Sleeper.kit', `Sleeper.${piece.id}`);
  if (piece.kind === 'food_storage') renamePrefix(object, 'Food.kit.', `Food.${piece.id}.`);
  object.position.set(piece.position.x, 0, piece.position.z);
  object.rotation.y = piece.rotation;
  return object;
}

function placeRoof(assets: BuildingAssets, roof: RoofSpan): THREE.Object3D {
  const dx = roof.b.x - roof.a.x;
  const dz = roof.b.z - roof.a.z;
  const length = Math.hypot(dx, dz) || 1;
  const shed = roof.form === 'shed';
  const object = (shed ? assets.shed : assets.roof).clone(true);
  renamePrefix(object, shed ? 'Roof.shed' : 'Roof.kit', `Roof.${roof.id}`);
  object.position.set(roof.a.x, roof.eave, roof.a.z);
  object.rotation.y = Math.atan2(-dz, dx);
  object.scale.set(length / KIT_ROOF.length, roof.rise / KIT_ROOF.rise, roof.depth / KIT_ROOF.depth);
  return object;
}

function placeStair(assets: BuildingAssets, stair: StairRun): THREE.Object3D {
  const returning = stair.form === 'return';
  const kit = returning ? KIT_RETURN : KIT_STAIR;
  const object = (returning ? assets.returnStair : assets.stair).clone(true);
  renamePrefix(object, returning ? 'Stair.return' : 'Stair.kit', `Stair.${stair.id}`);
  object.position.set(stair.position.x, 0, stair.position.z);
  object.rotation.y = stair.rotation;
  object.scale.set(stair.run / kit.run, stair.rise / kit.rise, stair.width / kit.width);
  return object;
}

function floorTemplate(assets: BuildingAssets, finish: FloorFinish): THREE.Object3D {
  if (finish === 'tile') return assets.tile;
  if (finish === 'painted') return assets.painted;
  if (finish === 'brick') return assets.brickFloor;
  return assets.floor;
}

function tileRoomFloor(assets: BuildingAssets, model: HouseholdModel, roomId: string): THREE.Group | undefined {
  const room = deriveRooms(model).find((item) => item.id === roomId);
  if (!room) return undefined;
  const finish = model.floorFinishes[room.id] ?? 'oak';
  const holder = new THREE.Group();
  holder.name = `Floor.${room.id}`;
  holder.userData.finish = finish;
  let minX = Infinity;
  let maxX = -Infinity;
  let minZ = Infinity;
  let maxZ = -Infinity;
  for (const point of room.polygon) {
    minX = Math.min(minX, point.x);
    maxX = Math.max(maxX, point.x);
    minZ = Math.min(minZ, point.z);
    maxZ = Math.max(maxZ, point.z);
  }
  const template = floorTemplate(assets, finish);
  for (let x = Math.floor(minX / FLOOR_MODULE) * FLOOR_MODULE; x < maxX; x += FLOOR_MODULE) {
    for (let z = Math.floor(minZ / FLOOR_MODULE) * FLOOR_MODULE; z < maxZ; z += FLOOR_MODULE) {
      const center = { x: x + FLOOR_MODULE / 2, z: z + FLOOR_MODULE / 2 };
      if (!pointInPolygon(center, room.polygon)) continue;
      const tile = template.clone(true);
      tile.position.set(center.x, 0.02, center.z);
      holder.add(tile);
    }
  }
  return holder;
}

function pruneBakedHouse(house: THREE.Object3D, model: HouseholdModel) {
  const walls = new Set(model.walls.map((wall) => wall.id));
  const roofs = new Set((model.roofs ?? []).map((roof) => roof.id));
  const openings = new Set(model.openings.map((opening) => opening.id));
  const furniture = new Set(model.furniture.map((piece) => piece.id));
  const drop: THREE.Object3D[] = [];
  house.traverse((child) => {
    const wallId = pieceId(child.name, 'Wall.');
    const roofId = pieceId(child.name, 'Roof.');
    const doorId = pieceId(child.name, 'Door.');
    const windowId = pieceId(child.name, 'Window.');
    const roomId = pieceId(child.name, 'Room.');
    const bedId = pieceId(child.name, 'Bed.');
    const pantryId = pieceId(child.name, 'Pantry.');
    const foodId = pieceId(child.name, 'Food.');
    const sleeperId = pieceId(child.name, 'Sleeper.');
    if (wallId && !walls.has(wallId)) drop.push(child);
    if (roofId && !roofs.has(roofId)) drop.push(child);
    if ((doorId && !openings.has(doorId)) || (windowId && !openings.has(windowId))) drop.push(child);
    if (roomId) drop.push(child);
    if ((bedId && !furniture.has(bedId)) || (sleeperId && !furniture.has(sleeperId))) drop.push(child);
    if ((pantryId && !furniture.has(pantryId)) || (foodId && !furniture.has(foodId))) drop.push(child);
  });
  for (const child of drop) child.removeFromParent();
}

function applyUse(root: THREE.Object3D, model: HouseholdModel) {
  for (const piece of model.furniture) {
    if (piece.kind === 'bed') {
      const sleeper = root.getObjectByName(`Sleeper.${piece.id}`);
      if (sleeper) sleeper.visible = Boolean(model.beds[piece.id]?.occupantId);
      continue;
    }
    if (piece.kind !== 'food_storage') continue;
    const stored = model.storage[piece.id];
    root.traverse((child) => {
      const prefix = `Food.${piece.id}.`;
      if (!child.name.startsWith(prefix)) return;
      const item = stored?.items.find((entry) => entry.id === child.name.slice(prefix.length));
      child.visible = (item?.portions ?? 0) > 0;
    });
  }
}

function dropAlternatePieces(house: THREE.Object3D, model: HouseholdModel) {
  const drop: string[] = [];
  for (const opening of model.openings) {
    if (opening.kind === 'door' && opening.style === 'plank') drop.push(`Door.${opening.id}`);
    if (opening.kind === 'window' && opening.style === 'casement') drop.push(`Window.${opening.id}`);
  }
  for (const roof of model.roofs ?? []) {
    if (roof.form === 'shed') drop.push(`Roof.${roof.id}`);
  }
  for (const stair of model.stairs) {
    if (stair.form === 'return') drop.push(`Stair.${stair.id}`);
  }
  for (const name of drop) house.getObjectByName(name)?.removeFromParent();
}

function applySkins(root: THREE.Object3D, model: HouseholdModel) {
  for (const wall of model.walls) {
    const skin = wall.exterior ?? 'clapboard';
    const clapboard = root.getObjectByName(`Wall.${wall.id}.clapboard`);
    const stone = root.getObjectByName(`Wall.${wall.id}.stone`);
    const timber = root.getObjectByName(`Wall.${wall.id}.timber`);
    const brick = root.getObjectByName(`Wall.${wall.id}.brick`);
    if (clapboard) clapboard.visible = skin === 'clapboard';
    if (stone) stone.visible = skin === 'stone';
    if (timber) timber.visible = skin === 'timber';
    if (brick) brick.visible = skin === 'brick';
  }
  for (const roof of model.roofs ?? []) {
    const shingle = root.getObjectByName(`Roof.${roof.id}.shingle`);
    const slate = root.getObjectByName(`Roof.${roof.id}.slate`);
    if (shingle) shingle.visible = roof.covering !== 'slate';
    if (slate) slate.visible = roof.covering === 'slate';
  }
}

function hasExactName(root: THREE.Object3D, name: string): boolean {
  let found = false;
  root.traverse((child) => {
    if (child.name === name) found = true;
  });
  return found;
}

/**
 * Rebuild the household group inside an existing city object.
 * Meshes come from the Blender glTF library. Edits clone that library in place;
 * the parent scene stays the world the player is already walking.
 */
export interface HouseholdViewOptions {
  /** Defaults to the editable cottage. The stone neighbor uses its own group. */
  groupName?: string;
  /** Baked glTF for this shell. Defaults to the clapboard cottage. */
  house?: THREE.Object3D;
}

export function syncHouseholdView(
  city: THREE.Object3D,
  model: HouseholdModel,
  assets: BuildingAssets,
  options: HouseholdViewOptions = {},
): THREE.Group {
  const groupName = options.groupName ?? HOUSEHOLD;
  let group = city.getObjectByName(groupName) as THREE.Group | undefined;
  if (!group) {
    group = new THREE.Group();
    group.name = groupName;
    city.add(group);
  }
  group.position.set(model.cityAnchor.x, 0, model.cityAnchor.z);
  group.rotation.y = model.cityAnchor.yaw;
  group.userData.residencePlaceId = model.residencePlaceId;
  group.userData.editsInPlace = true;
  for (const child of [...group.children]) group.remove(child);

  const house = (options.house ?? assets.house).clone(true);
  pruneBakedHouse(house, model);
  dropAlternatePieces(house, model);
  group.add(house);

  const walls = new Map(model.walls.map((wall) => [wall.id, wall]));
  for (const wall of model.walls) {
    if (!hasExactName(house, `Wall.${wall.id}`)) group.add(placeWall(assets, wall));
  }
  for (const opening of model.openings) {
    const wall = walls.get(opening.wallId);
    if (!wall) continue;
    const name = opening.kind === 'door' ? `Door.${opening.id}` : `Window.${opening.id}`;
    if (!hasExactName(house, name)) group.add(placeOpening(assets, opening, wall));
  }
  for (const piece of model.furniture) {
    const name = FURNITURE_KIT[piece.kind].to(piece.id);
    if (hasExactName(house, name)) continue;
    const object = placeFurniture(assets, model, piece.id);
    if (object) group.add(object);
  }
  for (const stair of model.stairs) {
    if (hasExactName(house, `Stair.${stair.id}`)) continue;
    group.add(placeStair(assets, stair));
  }
  for (const roof of model.roofs ?? []) {
    if (hasExactName(house, `Roof.${roof.id}`)) continue;
    group.add(placeRoof(assets, roof));
  }
  for (const room of deriveRooms(model)) {
    const floor = tileRoomFloor(assets, model, room.id);
    if (floor) group.add(floor);
  }

  applyUse(group, model);
  applySkins(group, model);
  return group;
}

/**
 * A wide ground plane for a host that does not already draw the city.
 * Homes that stream with the desktop shell should skip this and parent the
 * household to that shell's scene instead.
 */
export function ensureCityWalkSurface(city: THREE.Object3D): THREE.Mesh {
  const existing = city.getObjectByName(GROUND);
  if (existing instanceof THREE.Mesh) return existing;
  const mesh = new THREE.Mesh(
    new THREE.PlaneGeometry(200, 200),
    new THREE.MeshStandardMaterial({ color: '#7ea35b', roughness: 0.95, metalness: 0 }),
  );
  mesh.rotation.x = -Math.PI / 2;
  mesh.name = GROUND;
  mesh.receiveShadow = true;
  city.add(mesh);
  return mesh;
}
