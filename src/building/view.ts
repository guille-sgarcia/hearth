import * as THREE from 'three';

import { KIT_DOOR, KIT_WALL, KIT_WINDOW, type BuildingAssets } from './assets.ts';
import type { HouseholdModel, Opening, WallSegment } from './model.ts';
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
  const kit = door ? KIT_DOOR : KIT_WINDOW;
  return placeKit(
    door ? assets.door : assets.window,
    wall,
    opening.along,
    opening.sill,
    new THREE.Vector3(opening.width / kit.width, opening.height / kit.height, wall.thickness / KIT_WALL.thickness),
    door ? 'Door.kit' : 'Window.kit',
    door ? `Door.${opening.id}` : `Window.${opening.id}`,
  );
}

function placeFurniture(assets: BuildingAssets, model: HouseholdModel, id: string): THREE.Object3D | undefined {
  const piece = model.furniture.find((item) => item.id === id);
  if (!piece) return undefined;
  const bed = piece.kind === 'bed';
  const object = (bed ? assets.bed : assets.pantry).clone(true);
  renamePrefix(object, bed ? 'Bed.kit' : 'Pantry.kit', bed ? `Bed.${piece.id}` : `Pantry.${piece.id}`);
  renamePrefix(object, bed ? 'Sleeper.kit' : 'Food.kit.', bed ? `Sleeper.${piece.id}` : `Food.${piece.id}.`);
  object.position.set(piece.position.x, 0, piece.position.z);
  object.rotation.y = piece.rotation;
  return object;
}

function pruneBakedHouse(house: THREE.Object3D, model: HouseholdModel) {
  const walls = new Set(model.walls.map((wall) => wall.id));
  const openings = new Set(model.openings.map((opening) => opening.id));
  const rooms = new Set(deriveRooms(model).map((room) => room.id));
  const furniture = new Set(model.furniture.map((piece) => piece.id));
  const drop: THREE.Object3D[] = [];
  house.traverse((child) => {
    const wallId = pieceId(child.name, 'Wall.');
    const doorId = pieceId(child.name, 'Door.');
    const windowId = pieceId(child.name, 'Window.');
    const roomId = pieceId(child.name, 'Room.');
    const bedId = pieceId(child.name, 'Bed.');
    const pantryId = pieceId(child.name, 'Pantry.');
    const foodId = pieceId(child.name, 'Food.');
    const sleeperId = pieceId(child.name, 'Sleeper.');
    if (wallId && !walls.has(wallId)) drop.push(child);
    if ((doorId && !openings.has(doorId)) || (windowId && !openings.has(windowId))) drop.push(child);
    if (roomId && !rooms.has(roomId)) drop.push(child);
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
    const stored = model.storage[piece.id];
    root.traverse((child) => {
      const prefix = `Food.${piece.id}.`;
      if (!child.name.startsWith(prefix)) return;
      const item = stored?.items.find((entry) => entry.id === child.name.slice(prefix.length));
      child.visible = (item?.portions ?? 0) > 0;
    });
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
export function syncHouseholdView(city: THREE.Object3D, model: HouseholdModel, assets: BuildingAssets): THREE.Group {
  let group = city.getObjectByName(HOUSEHOLD) as THREE.Group | undefined;
  if (!group) {
    group = new THREE.Group();
    group.name = HOUSEHOLD;
    city.add(group);
  }
  group.position.set(model.cityAnchor.x, 0, model.cityAnchor.z);
  group.rotation.y = model.cityAnchor.yaw;
  group.userData.residencePlaceId = model.residencePlaceId;
  group.userData.editsInPlace = true;
  for (const child of [...group.children]) group.remove(child);

  const house = assets.house.clone(true);
  pruneBakedHouse(house, model);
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
    const name = piece.kind === 'bed' ? `Bed.${piece.id}` : `Pantry.${piece.id}`;
    if (hasExactName(house, name)) continue;
    const object = placeFurniture(assets, model, piece.id);
    if (object) group.add(object);
  }

  applyUse(group, model);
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
