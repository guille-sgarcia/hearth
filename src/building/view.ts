import * as THREE from 'three';

import { FLOOR_MODULE, KIT_DOOR, KIT_RETURN, KIT_ROOF, KIT_WALL, KIT_WINDOW, type BuildingAssets } from './assets.ts';
import { centroid, pointInPolygon } from './geom.ts';
import type { FloorFinish, FloorSpan, FurnitureKind, HouseholdModel, Opening, PieceFinish, RoofColor, RoofSpan, StairRun, Vec2, WallSegment, YardFence } from './model.ts';
import { INTERIOR_COLOR } from './wall-materials.ts';
import { deriveRooms, roomById, roomFinish, storiesOf } from './rooms.ts';
import {
  canonicalFloorY,
  destinationStory,
  EXTERIOR_GROUND,
  FINISHED_FLOOR,
  finishedFloorY,
  floorPolygon,
  groundWallTop,
  SLAB_THICKNESS,
  stairOpening,
  storyBaseY,
  storyOf,
  storySurfaceY,
} from './stories.ts';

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

function placeWall(assets: BuildingAssets, wall: WallSegment, groundTop: number): THREE.Object3D {
  const length = Math.hypot(wall.b.x - wall.a.x, wall.b.z - wall.a.z);
  const piece = placeKit(
    assets.wall,
    wall,
    0,
    storyLift(wall.story, groundTop),
    new THREE.Vector3(length / KIT_WALL.length, wall.height / KIT_WALL.height, wall.thickness / KIT_WALL.thickness),
    'Wall.kit',
    `Wall.${wall.id}`,
  );
  const dx = wall.b.x - wall.a.x;
  const dz = wall.b.z - wall.a.z;
  const span = length || 1;
  piece.userData.hearth_build = 'wall';
  piece.userData.hearth_story = wall.story ?? 0;
  piece.userData.hearth_wall_id = wall.id;
  piece.userData.hearth_normal = new THREE.Vector3(-dz / span, 0, dx / span);
  // The room-side finish: one face just off the kit wall's inner side, facing into the room.
  // (A face, not a box: the household is drawn from kit meshes and faces, never boxes.)
  const interior = new THREE.Mesh(
    new THREE.PlaneGeometry(0.96, KIT_WALL.height * 0.92),
    new THREE.MeshStandardMaterial({ color: INTERIOR_COLOR[wall.interior ?? 'plaster'], roughness: 0.92 }),
  );
  interior.name = `Wall.${wall.id}.inside`;
  interior.rotation.y = Math.PI;
  interior.position.set(KIT_WALL.length / 2, KIT_WALL.height * 0.48, -KIT_WALL.thickness / 2 - 0.02);
  piece.add(interior);
  return piece;
}

function placeOpening(assets: BuildingAssets, opening: Opening, wall: WallSegment, groundTop: number): THREE.Object3D {
  const door = opening.kind === 'door';
  const plank = door && opening.style === 'plank';
  const casement = !door && opening.style === 'casement';
  const kit = door ? KIT_DOOR : KIT_WINDOW;
  const template = plank ? assets.plankDoor : casement ? assets.casement : door ? assets.door : assets.window;
  const from = plank ? 'Door.plank' : casement ? 'Window.casement' : door ? 'Door.kit' : 'Window.kit';
  const piece = placeKit(
    template,
    wall,
    opening.along,
    opening.sill + storyLift(wall.story, groundTop),
    new THREE.Vector3(opening.width / kit.width, opening.height / kit.height, wall.thickness / KIT_WALL.thickness),
    from,
    door ? `Door.${opening.id}` : `Window.${opening.id}`,
  );
  // Tagged with its wall, so a cutaway that lowers the wall puts the door or window away too.
  piece.userData.hearth_build = 'opening';
  piece.userData.hearth_story = wall.story ?? 0;
  piece.userData.hearth_wall_id = wall.id;
  return piece;
}

const FURNITURE_KIT: Record<FurnitureKind, { asset: 'bed' | 'pantry' | 'seat' | 'table' | 'desk' | 'sofa' | 'cupboard' | 'counter' | 'bench'; from: string; to: (id: string) => string }> = {
  bed: { asset: 'bed', from: 'Bed.kit', to: (id) => `Bed.${id}` },
  food_storage: { asset: 'pantry', from: 'Pantry.kit', to: (id) => `Pantry.${id}` },
  seat: { asset: 'seat', from: 'Seat.kit', to: (id) => `Seat.${id}` },
  table: { asset: 'table', from: 'Table.kit', to: (id) => `Table.${id}` },
  desk: { asset: 'desk', from: 'Desk.kit', to: (id) => `Desk.${id}` },
  counter: { asset: 'counter', from: 'Counter.kit', to: (id) => `Counter.${id}` },
  bench: { asset: 'bench', from: 'Bench.kit', to: (id) => `Bench.${id}` },
  cupboard: { asset: 'cupboard', from: 'Cupboard.kit', to: (id) => `Cupboard.${id}` },
  sofa: { asset: 'sofa', from: 'Sofa.kit', to: (id) => `Sofa.${id}` },
  prop: { asset: 'table', from: 'Table.kit', to: (id) => `Prop.${id}` },
};

const PIECE_COLOR: Record<PieceFinish, string> = {
  oak: '#c4922a',
  walnut: '#6b4226',
  cloth: '#6e8f86',
  paint: '#efe6c9',
};

function storyLift(story: number | undefined, groundTop: number): number {
  return storyBaseY(story ?? 0, groundTop);
}

function tintPiece(object: THREE.Object3D, finish: PieceFinish | undefined) {
  if (!finish) return;
  const color = new THREE.Color(PIECE_COLOR[finish]);
  object.traverse((child) => {
    const mesh = child as THREE.Mesh;
    if (!mesh.isMesh || child.name.includes('glass')) return;
    const source = mesh.material;
    const list = Array.isArray(source) ? source : [source];
    const next = list.map((material) => {
      const copy = material.clone();
      if (copy instanceof THREE.MeshStandardMaterial) copy.color.lerp(color, 0.72);
      return copy;
    });
    const first = next[0];
    mesh.material = next.length === 1 && first ? first : next;
  });
}

function placeFurniture(assets: BuildingAssets, model: HouseholdModel, id: string, groundTop: number): THREE.Object3D | undefined {
  const piece = model.furniture.find((item) => item.id === id);
  if (!piece) return undefined;
  const kit = FURNITURE_KIT[piece.kind];
  const custom = piece.kind === 'prop' && piece.catalog ? assets.props?.[piece.catalog] : undefined;
  const larder = piece.catalog === 'larder' ? assets.larder : undefined;
  const source = larder ?? custom ?? assets[kit.asset] ?? assets.table;
  const object = source.clone(true);
  if (custom) object.name = object.name.replace(/\.kit$/, `.${piece.id}`);
  else renamePrefix(object, larder ? 'Larder.kit' : kit.from, larder ? `Larder.${piece.id}` : kit.to(piece.id));
  if (piece.kind === 'bed') renamePrefix(object, 'Sleeper.kit', `Sleeper.${piece.id}`);
  if (piece.kind === 'food_storage') renamePrefix(object, 'Food.kit.', `Food.${piece.id}.`);
  object.position.set(piece.position.x, storyLift(piece.story, groundTop), piece.position.z);
  // The hood mounts above a range. Its origin is the underside of the canopy.
  if (piece.catalog === 'hood') {
    object.position.y += 1.84;
    object.userData.hearth_mount = 'wall';
  }
  object.rotation.y = piece.rotation;
  object.userData.hearth_build = 'piece';
  object.userData.hearth_use = `raised-${piece.id}`;
  object.userData.hearth_story = piece.story ?? 0;
  if (!custom) tintPiece(object, piece.finish);
  if (piece.join) {
    object.userData.hearth_join = piece.join;
    const plank = new THREE.Mesh(
      new THREE.BoxGeometry(piece.footprint.width + 0.06, 0.045, 0.1),
      new THREE.MeshStandardMaterial({ color: piece.finish === 'cloth' ? '#6e8f86' : '#c4a574', roughness: 0.7 }),
    );
    plank.name = `Join.${piece.join}`;
    plank.position.set(0, 0.74, piece.footprint.depth / 2);
    object.add(plank);
  }
  return object;
}

function placeRoof(assets: BuildingAssets, roof: RoofSpan): THREE.Object3D {
  const dx = roof.b.x - roof.a.x;
  const dz = roof.b.z - roof.a.z;
  const length = Math.hypot(dx, dz) || 1;
  const shed = roof.form === 'shed';
  const hip = roof.form === 'hip' && assets.hip;
  const template = hip ? assets.hip : shed ? assets.shed : assets.roof;
  if (!template) return new THREE.Group();
  const object = template.clone(true);
  renamePrefix(object, hip ? 'Roof.hip' : shed ? 'Roof.shed' : 'Roof.kit', `Roof.${roof.id}`);
  object.position.set(roof.a.x, roof.eave, roof.a.z);
  object.rotation.y = Math.atan2(-dz, dx);
  const rise = roof.form === 'flat' ? Math.min(roof.rise, 0.22) : roof.rise;
  object.scale.set(length / KIT_ROOF.length, rise / KIT_ROOF.rise, roof.depth / KIT_ROOF.depth);
  object.userData.hearth_build = 'roof';
  object.userData.hearth_story = roof.story ?? 0;
  if (roof.form === 'hip' && !assets.hip) object.add(hipEnds(roof, length));
  if (roof.dormer) object.add(ornament(assets.dormer, 'dormer', roof, length, '#efe6d8'));
  if (roof.chimney) object.add(ornament(assets.chimney, 'chimney', roof, length, '#6e5a52'));
  dressRoof(object, roof, assets);
  return object;
}

const ROOF_MATERIAL: Record<RoofColor, string> = {
  shingle: 'Shingle',
  'shingle-dark': 'ShingleDark',
  slate: 'Slate',
  'slate-dark': 'SlateDark',
  tile: 'Tile',
  grout: 'Grout',
};

function materialNamed(root: THREE.Object3D, name: string): THREE.Material | undefined {
  let found: THREE.Material | undefined;
  root.traverse((child) => {
    const mesh = child as THREE.Mesh;
    if (found || !mesh.isMesh) return;
    const list = Array.isArray(mesh.material) ? mesh.material : [mesh.material];
    found = list.find((entry) => entry.name === name);
  });
  return found;
}

function kitMaterial(assets: BuildingAssets, name: string): THREE.Material | undefined {
  return materialNamed(assets.roof, name) ?? materialNamed(assets.shed, name) ?? materialNamed(assets.tile, name) ?? (assets.hip ? materialNamed(assets.hip, name) : undefined);
}

/** Paint the slope with one original kit material. The template keeps its own materials. */
function paintSlope(slope: THREE.Object3D, source: THREE.Material) {
  slope.traverse((child) => {
    const mesh = child as THREE.Mesh;
    if (!mesh.isMesh) return;
    const list = Array.isArray(mesh.material) ? mesh.material : [mesh.material];
    const clones = list.map(() => source.clone());
    mesh.material = clones.length === 1 ? clones[0]! : clones;
  });
}

function dressRoof(root: THREE.Object3D, roof: RoofSpan, assets: BuildingAssets) {
  const shingle = root.getObjectByName(`Roof.${roof.id}.shingle`);
  const slate = root.getObjectByName(`Roof.${roof.id}.slate`);
  const useSlate = roof.covering === 'slate';
  if (shingle) shingle.visible = !useSlate;
  if (slate) slate.visible = useSlate;
  const color = roof.color ?? (roof.covering === 'tile' ? 'tile' : undefined);
  if (!color) return;
  const source = kitMaterial(assets, ROOF_MATERIAL[color]);
  const slope = useSlate ? slate : shingle;
  if (source && slope) paintSlope(slope, source);
}

function hipEnds(roof: RoofSpan, length: number): THREE.Object3D {
  const group = new THREE.Group();
  group.name = `Roof.${roof.id}.hip`;
  const material = new THREE.MeshStandardMaterial({ color: roof.covering === 'slate' ? '#3e4a55' : '#8a4034', roughness: 0.86 });
  for (const end of [0, 1]) {
    const cap = new THREE.Mesh(new THREE.BoxGeometry(0.34, 0.55, 0.9), material);
    cap.position.set(end ? length * 0.92 : length * 0.08, 0.35, 0);
    cap.rotation.z = end ? -0.7 : 0.7;
    group.add(cap);
  }
  group.scale.set(KIT_ROOF.length / Math.max(0.2, length), KIT_ROOF.rise / roof.rise, KIT_ROOF.depth / roof.depth);
  return group;
}

function ornament(kit: THREE.Object3D | undefined, kind: 'dormer' | 'chimney', roof: RoofSpan, length: number, color: string): THREE.Object3D {
  const object = kit ? kit.clone(true) : new THREE.Mesh(new THREE.BoxGeometry(kind === 'dormer' ? 0.7 : 0.34, kind === 'dormer' ? 0.55 : 0.8, kind === 'dormer' ? 0.55 : 0.34), new THREE.MeshStandardMaterial({ color, roughness: 0.8 }));
  object.name = `Roof.${roof.id}.${kind}`;
  const run = Math.max(0.2, length);
  const parentScale = {
    x: run / KIT_ROOF.length,
    y: roof.rise / KIT_ROOF.rise,
    z: roof.depth / KIT_ROOF.depth,
  };
  if (kind === 'chimney' && kit) {
    // Base sits on the ridge, sunk a little so the stack meets the shingles.
    object.scale.set(1 / parentScale.x, 1 / parentScale.y, 1 / parentScale.z);
    object.position.set(KIT_ROOF.length * 0.68, KIT_ROOF.rise - 0.16 / parentScale.y, 0);
    return object;
  }
  object.position.set(length * (kind === 'dormer' ? 0.42 : 0.68), kind === 'dormer' ? 0.35 : 0.7, kind === 'dormer' ? 0.35 : 0);
  object.scale.set(1 / parentScale.x, 1 / parentScale.y, 1 / parentScale.z);
  return object;
}

const TREAD = new THREE.MeshStandardMaterial({ color: '#c4a574', roughness: 0.72 });
const RISER = new THREE.MeshStandardMaterial({ color: '#8d6848', roughness: 0.82 });

/**
 * Solid steps from the lower finished floor. Each tread top is where a foot
 * stands, and the last one is flush with the upper finished floor.
 */
export function createStairMesh(stair: StairRun, lowerY: number, upperY: number): THREE.Group {
  const group = new THREE.Group();
  group.name = `Stair.${stair.id}`;
  group.position.set(stair.position.x, lowerY, stair.position.z);
  group.rotation.y = stair.rotation;
  group.userData.hearth_build = 'stair';
  group.userData.hearth_story = stair.story ?? 0;
  const steps = Math.max(1, stair.steps);
  const rise = Math.max(0.05, upperY - lowerY);
  const depth = stair.run / steps;
  const riser = rise / steps;
  const treadWidth = Math.max(0.4, stair.width - 0.02);
  for (let index = 0; index < steps; index += 1) {
    const top = (index + 1) * riser;
    const x = -stair.run / 2 + depth * index + depth / 2;
    const block = new THREE.Mesh(new THREE.BoxGeometry(Math.max(0.04, depth - 0.012), top, treadWidth - 0.04), RISER);
    block.position.set(x, top / 2, 0);
    block.castShadow = true;
    block.receiveShadow = true;
    group.add(block);
    const tread = new THREE.Mesh(new THREE.BoxGeometry(depth + 0.008, 0.04, treadWidth), TREAD);
    tread.position.set(x, top - 0.02, 0);
    tread.castShadow = true;
    tread.receiveShadow = true;
    group.add(tread);
  }
  return group;
}

function placeStair(assets: BuildingAssets, stair: StairRun, model: HouseholdModel): THREE.Object3D {
  const from = storyOf(stair.story);
  const to = destinationStory(stair);
  const lower = Math.min(from, to);
  const upper = Math.max(from, to);
  const lowerY = storySurfaceY(model, lower);
  const upperY = storySurfaceY(model, upper);
  if (stair.form === 'return') {
    const object = assets.returnStair.clone(true);
    renamePrefix(object, 'Stair.return', `Stair.${stair.id}`);
    object.position.set(stair.position.x, lowerY, stair.position.z);
    object.userData.hearth_build = 'stair';
    object.userData.hearth_story = stair.story ?? 0;
    object.rotation.y = stair.rotation;
    object.scale.set(stair.run / KIT_RETURN.run, (upperY - lowerY) / KIT_RETURN.rise, stair.width / KIT_RETURN.width);
    return object;
  }
  return createStairMesh(stair, lowerY, upperY);
}

const SLAB_COLOR: Record<FloorFinish, string> = {
  oak: '#c4a574',
  tile: '#d7ddd8',
  painted: '#efe6c9',
  brick: '#a87858',
};

/** A real slab. The mesh occupies [bottom, top]; holes are stairwells. */
export function createFloorSlab(
  polygon: readonly Vec2[],
  holes: readonly (readonly Vec2[])[],
  bottom: number,
  top: number,
  color: string,
): THREE.Mesh | null {
  const first = polygon[0];
  if (!first || polygon.length < 3 || top <= bottom + 0.01) return null;
  const shape = new THREE.Shape();
  shape.moveTo(first.x, first.z);
  for (let index = 1; index < polygon.length; index += 1) {
    const point = polygon[index];
    if (point) shape.lineTo(point.x, point.z);
  }
  shape.closePath();
  for (const hole of holes) {
    const start = hole[0];
    if (!start || hole.length < 3) continue;
    const path = new THREE.Path();
    const reversed = [...hole].reverse();
    const origin = reversed[0];
    if (!origin) continue;
    path.moveTo(origin.x, origin.z);
    for (let index = 1; index < reversed.length; index += 1) {
      const point = reversed[index];
      if (point) path.lineTo(point.x, point.z);
    }
    path.closePath();
    shape.holes.push(path);
  }
  const geom = new THREE.ExtrudeGeometry(shape, { depth: top - bottom, bevelEnabled: false });
  geom.rotateX(Math.PI / 2);
  geom.translate(0, top, 0);
  const mesh = new THREE.Mesh(geom, new THREE.MeshStandardMaterial({ color, roughness: 0.86 }));
  mesh.castShadow = true;
  mesh.receiveShadow = true;
  return mesh;
}

function placeFloorSpan(model: HouseholdModel, span: FloorSpan): THREE.Object3D {
  const story = storyOf(span.story);
  const polygon = floorPolygon(span);
  const top = canonicalFloorY(story);
  const bottom = story <= 0 ? top - 0.18 : top - SLAB_THICKNESS;
  const holes =
    story <= 0
      ? []
      : model.stairs
          .filter((stair) => Math.max(storyOf(stair.story), destinationStory(stair)) === story)
          .map((stair) => stairOpening(stair))
          .filter((hole) => pointInPolygon(centroid(hole), polygon));
  const slab = createFloorSlab(polygon, holes, bottom, top, SLAB_COLOR[span.finish ?? 'oak']);
  const holder = slab ?? new THREE.Group();
  holder.name = `Slab.${span.id}`;
  holder.userData.hearth_build = 'floor';
  holder.userData.hearth_story = story;
  return holder;
}

function floorTemplate(assets: BuildingAssets, finish: FloorFinish): THREE.Object3D {
  if (finish === 'tile') return assets.tile;
  if (finish === 'painted') return assets.painted;
  if (finish === 'brick') return assets.brickFloor;
  return assets.floor;
}

function stairHole(model: HouseholdModel, story: number, point: { x: number; z: number }): boolean {
  return model.stairs.some((stair) => {
    const from = stair.story ?? 0;
    const to = from + (stair.direction === 'down' ? -1 : 1);
    if (to !== story) return false;
    const dx = point.x - stair.position.x;
    const dz = point.z - stair.position.z;
    const c = Math.cos(-stair.rotation);
    const s = Math.sin(-stair.rotation);
    const lx = dx * c + dz * s;
    const lz = -dx * s + dz * c;
    return Math.abs(lx) <= stair.run / 2 && Math.abs(lz) <= stair.width / 2;
  });
}

function tileRoomFloor(assets: BuildingAssets, model: HouseholdModel, roomId: string, groundTop: number): THREE.Group | undefined {
  const room = roomById(model, roomId);
  if (!room) return undefined;
  const finish = roomFinish(model, room) ?? 'oak';
  const holder = new THREE.Group();
  holder.name = `Floor.${room.id}`;
  holder.userData.finish = finish;
  holder.userData.hearth_build = 'floor';
  holder.userData.hearth_story = room.story;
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
      if (stairHole(model, room.story, center)) continue;
      const tile = template.clone(true);
      const top = room.story <= 0 ? FINISHED_FLOOR : finishedFloorY(room.story, groundTop);
      tile.position.set(center.x, top - 0.03, center.z);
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

function applySkins(root: THREE.Object3D, model: HouseholdModel, assets: BuildingAssets) {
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
    dressRoof(root, roof, assets);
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

function shade(object: THREE.Object3D) {
  object.traverse((child) => {
    const mesh = child as THREE.Mesh;
    if (!mesh.isMesh) return;
    mesh.castShadow = true;
    mesh.receiveShadow = true;
  });
}

/** Repeat a 1 m bay. Posts stay square and keep the part of the mesh below y=0. */
function placeFence(assets: BuildingAssets, fence: YardFence): THREE.Group {
  const group = new THREE.Group();
  group.name = `Fence.${fence.id}`;
  const dx = fence.b.x - fence.a.x;
  const dz = fence.b.z - fence.a.z;
  const length = Math.hypot(dx, dz) || 1;
  const yaw = Math.atan2(-dz, dx);
  const ux = dx / length;
  const uz = dz / length;
  const source = fence.kind === 'picket' ? assets.picketFence : assets.woodFence;
  const postSrc = source?.getObjectByName('Post');
  const baySrc = source?.getObjectByName('Bay');
  const bays = Math.max(1, Math.round(length));
  const step = length / bays;
  if (postSrc && baySrc) {
    for (let i = 0; i <= bays; i += 1) {
      const post = postSrc.clone(true);
      post.position.set(fence.a.x + ux * step * i, post.position.y, fence.a.z + uz * step * i);
      post.rotation.y = yaw;
      shade(post);
      group.add(post);
    }
    for (let i = 0; i < bays; i += 1) {
      const bay = baySrc.clone(true);
      const t = step * (i + 0.5);
      bay.position.set(fence.a.x + ux * t, bay.position.y, fence.a.z + uz * t);
      bay.rotation.y = yaw;
      bay.scale.x = step;
      shade(bay);
      group.add(bay);
    }
    return group;
  }
  const posts = Math.max(2, bays + 1);
  const wood = fence.kind === 'wood';
  const material = new THREE.MeshStandardMaterial({ color: wood ? '#8a5a32' : '#f4f1ea', roughness: 0.7 });
  for (let i = 0; i < posts; i += 1) {
    const height = wood ? 0.86 : 1.12;
    const bury = wood ? 0.22 : 0.2;
    const post = new THREE.Mesh(new THREE.BoxGeometry(0.1, height, 0.1), material);
    const t = (length * i) / (posts - 1);
    post.position.set(fence.a.x + ux * t, -bury + height / 2, fence.a.z + uz * t);
    shade(post);
    group.add(post);
  }
  const rail = new THREE.Mesh(new THREE.BoxGeometry(length, wood ? 0.12 : 0.04, 0.03), material);
  rail.position.set(fence.a.x + ux * length * 0.5, wood ? 0.34 : 0.55, fence.a.z + uz * length * 0.5);
  rail.rotation.y = yaw;
  shade(rail);
  group.add(rail);
  return group;
}

function railFinish(root: THREE.Object3D | undefined): THREE.Material {
  let found: THREE.Material | undefined;
  root?.traverse((child) => {
    const mesh = child as THREE.Mesh;
    if (found || !mesh.isMesh) return;
    const material = Array.isArray(mesh.material) ? mesh.material[0] : mesh.material;
    if (material) found = material;
  });
  return (found ?? new THREE.MeshStandardMaterial({ color: '#6b4a32', roughness: 0.72 })).clone();
}

/** Wood fence. Posts stand on local y = 0. Rails run from post center to post center. */
function woodFence(length: number, finish: THREE.Material): THREE.Group {
  const group = new THREE.Group();
  const post = 0.07;
  const height = 0.55;
  const centers: number[] = [];
  if (length <= post + 0.02) centers.push(0);
  else {
    centers.push(-length / 2 + post / 2);
    let cursor = -length / 2 + post / 2 + 1.35;
    const limit = length / 2 - post / 2;
    while (cursor < limit - 0.25) {
      centers.push(cursor);
      cursor += 1.35;
    }
    if (limit - centers[centers.length - 1] > post * 0.9) centers.push(limit);
    if (centers.length >= 3 && centers[centers.length - 1] - centers[centers.length - 2] < post + 0.05) {
      centers.splice(centers.length - 2, 1);
    }
  }
  for (const x of centers) {
    const mesh = new THREE.Mesh(new THREE.BoxGeometry(post, height, post), finish);
    mesh.position.set(x, height / 2, 0);
    mesh.castShadow = true;
    mesh.receiveShadow = true;
    group.add(mesh);
  }
  if (centers.length >= 2) {
    const span = centers[centers.length - 1] - centers[0];
    const mid = (centers[0] + centers[centers.length - 1]) / 2;
    for (const [y, thick] of [[0.225, 0.05], [0.45, 0.06]] as const) {
      const bar = new THREE.Mesh(new THREE.BoxGeometry(span, thick, 0.036), finish);
      bar.position.set(mid, y, 0);
      bar.castShadow = true;
      bar.receiveShadow = true;
      group.add(bar);
    }
  }
  return group;
}

function placeYard(assets: BuildingAssets, model: HouseholdModel): THREE.Group {
  const yard = new THREE.Group();
  yard.name = 'Yard';
  const pad = model.foundation;
  if (pad && pad.height > 0) {
    const mesh = assets.foundationPad
      ? assets.foundationPad.clone(true)
      : new THREE.Mesh(new THREE.BoxGeometry(1, 1, 1), new THREE.MeshStandardMaterial({ color: '#8d8478', roughness: 0.95 }));
    mesh.name = 'Foundation.pad';
    let minX = Infinity;
    let maxX = -Infinity;
    let minZ = Infinity;
    let maxZ = -Infinity;
    for (const wall of model.walls) {
      minX = Math.min(minX, wall.a.x, wall.b.x);
      maxX = Math.max(maxX, wall.a.x, wall.b.x);
      minZ = Math.min(minZ, wall.a.z, wall.b.z);
      maxZ = Math.max(maxZ, wall.a.z, wall.b.z);
    }
    if (Number.isFinite(minX)) {
      mesh.scale.set(Math.max(1, maxX - minX + 0.4), pad.height, Math.max(1, maxZ - minZ + 0.4));
      mesh.position.set((minX + maxX) / 2, -pad.height / 2, (minZ + maxZ) / 2);
      yard.add(mesh);
    }
  }
  const pathMat = new THREE.MeshStandardMaterial({ color: '#c2b5a4', roughness: 0.9 });
  for (const path of model.yard?.paths ?? []) {
    const length = Math.hypot(path.b.x - path.a.x, path.b.z - path.a.z) || 1;
    const mesh = assets.path
      ? assets.path.clone(true)
      : new THREE.Mesh(new THREE.BoxGeometry(1, 0.04, 1), pathMat);
    mesh.name = `Path.${path.id}`;
    mesh.position.set((path.a.x + path.b.x) / 2, 0.03, (path.a.z + path.b.z) / 2);
    mesh.rotation.y = Math.atan2(-(path.b.z - path.a.z), path.b.x - path.a.x);
    mesh.scale.set(length, 1, path.width);
    yard.add(mesh);
  }
  const wood = railFinish(assets.rail);
  for (const rail of model.yard?.rails ?? []) {
    const length = Math.hypot(rail.b.x - rail.a.x, rail.b.z - rail.a.z) || 1;
    const mesh = woodFence(length, wood);
    mesh.name = `Rail.${rail.id}`;
    mesh.position.set((rail.a.x + rail.b.x) / 2, 0, (rail.a.z + rail.b.z) / 2);
    mesh.rotation.y = Math.atan2(-(rail.b.z - rail.a.z), rail.b.x - rail.a.x);
    yard.add(mesh);
  }
  for (const fence of model.yard?.fences ?? []) yard.add(placeFence(assets, fence));
  for (const hedge of model.yard?.hedges ?? []) {
    const length = Math.hypot(hedge.b.x - hedge.a.x, hedge.b.z - hedge.a.z) || 1;
    const mesh = assets.hedge
      ? assets.hedge.clone(true)
      : new THREE.Mesh(
          new THREE.BoxGeometry(1, 0.78, 0.44),
          new THREE.MeshStandardMaterial({ color: '#386632', roughness: 0.92 }),
        );
    mesh.name = `Hedge.${hedge.id}`;
    mesh.position.set((hedge.a.x + hedge.b.x) / 2, assets.hedge ? 0 : 0.39, (hedge.a.z + hedge.b.z) / 2);
    mesh.rotation.y = Math.atan2(-(hedge.b.z - hedge.a.z), hedge.b.x - hedge.a.x);
    mesh.scale.set(length, 1, 1);
    yard.add(mesh);
  }
  if (model.yard?.plant) {
    const mesh = assets.plant
      ? assets.plant.clone(true)
      : new THREE.Mesh(
          new THREE.BoxGeometry(1, 0.05, 1),
          new THREE.MeshStandardMaterial({ color: model.yard.plant === 'herb' ? '#3f6b45' : '#6f8f4e', roughness: 0.95 }),
        );
    mesh.name = `Plant.${model.yard.plant}`;
    mesh.position.set(0, 0.02, 0);
    mesh.scale.set(6, 1, 6);
    yard.add(mesh);
  }
  return yard;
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
  group.position.set(model.cityAnchor.x, model.foundation?.height ?? 0, model.cityAnchor.z);
  group.rotation.y = model.cityAnchor.yaw;
  group.userData.residencePlaceId = model.residencePlaceId;
  group.userData.editsInPlace = true;
  for (const child of [...group.children]) group.remove(child);

  const house = (options.house ?? assets.house).clone(true);
  pruneBakedHouse(house, model);
  dropAlternatePieces(house, model);
  group.add(house);

  const groundTop = groundWallTop(model);
  const walls = new Map(model.walls.map((wall) => [wall.id, wall]));
  for (const wall of model.walls) {
    if (!hasExactName(house, `Wall.${wall.id}`)) group.add(placeWall(assets, wall, groundTop));
  }
  for (const opening of model.openings) {
    const wall = walls.get(opening.wallId);
    if (!wall) continue;
    const name = opening.kind === 'door' ? `Door.${opening.id}` : `Window.${opening.id}`;
    if (!hasExactName(house, name)) group.add(placeOpening(assets, opening, wall, groundTop));
  }
  for (const piece of model.furniture) {
    const name = FURNITURE_KIT[piece.kind].to(piece.id);
    if (hasExactName(house, name)) continue;
    const object = placeFurniture(assets, model, piece.id, groundTop);
    if (object) group.add(object);
  }
  for (const stair of model.stairs) {
    if (hasExactName(house, `Stair.${stair.id}`)) continue;
    group.add(placeStair(assets, stair, model));
  }
  for (const roof of model.roofs ?? []) {
    if (hasExactName(house, `Roof.${roof.id}`)) continue;
    group.add(placeRoof(assets, roof));
  }
  for (const story of storiesOf(model)) {
    for (const room of deriveRooms(model, story)) {
      if (story > 0) {
        const holes = model.stairs
          .filter((stair) => destinationStory(stair) === story)
          .map((stair) => stairOpening(stair))
          .filter((hole) => {
            const mid = centroid(hole);
            return pointInPolygon(mid, room.polygon);
          });
        const top = finishedFloorY(story, groundTop);
        const slab = createFloorSlab(room.polygon, holes, top - SLAB_THICKNESS, top, SLAB_COLOR[roomFinish(model, room) ?? 'oak']);
        if (slab) {
          slab.name = `Slab.${room.id}`;
          slab.userData.hearth_build = 'floor';
          slab.userData.hearth_story = story;
          group.add(slab);
        }
        continue;
      }
      const floor = tileRoomFloor(assets, model, room.id, groundTop);
      if (floor) group.add(floor);
    }
  }
  for (const span of model.floors ?? []) group.add(placeFloorSpan(model, span));
  group.add(placeYard(assets, model));

  applyUse(group, model);
  applySkins(group, model, assets);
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
  mesh.position.y = EXTERIOR_GROUND;
  mesh.name = GROUND;
  mesh.receiveShadow = true;
  city.add(mesh);
  return mesh;
}
