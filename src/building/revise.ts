import { centroid, dist, distToSegment } from './geom.ts';
import {
  cloneModel,
  fail,
  type AddressClaim,
  type BuildingResult,
  type FurniturePiece,
  type HouseholdModel,
  type InteriorFinish,
  type Opening,
  type PieceFinish,
  type RoofSpan,
  type StairRun,
  type TerrainPatch,
  type Vec2,
  type WallSegment,
  type YardFence,
  type YardPath,
  type YardHedge,
  type YardRail,
} from './model.ts';
import { deriveRooms, roomById, type Room } from './rooms.ts';
import { furniturePrice, openingPrice, roofPrice, wallPrice } from './cost.ts';
import { storyOf } from './stories.ts';
import { tryAddFurniture, tryAddOpening, tryAddRoof, tryAddStair, tryAddWall, tryRemoveFurniture } from './validate.ts';

const INTERIORS = new Set<InteriorFinish>([
  'plaster',
  'limewash',
  'paper',
  'board',
  'clay',
  'sage',
  'milk',
  'soot',
  'ochre',
]);
const CLOTHS = new Set<PieceFinish>(['oak', 'walnut', 'cloth', 'paint']);

function sameYaw(left: number, right: number): boolean {
  const turn = Math.atan2(Math.sin(left - right), Math.cos(left - right));
  return Math.abs(turn) < 0.35 || Math.abs(Math.abs(turn) - Math.PI) < 0.35;
}

function edgesMeet(left: FurniturePiece, right: FurniturePiece): boolean {
  const dx = right.position.x - left.position.x;
  const dz = right.position.z - left.position.z;
  const c = Math.cos(-left.rotation);
  const s = Math.sin(-left.rotation);
  const lx = dx * c + dz * s;
  const lz = -dx * s + dz * c;
  const hx = (left.footprint.width + right.footprint.width) / 2;
  const hz = (left.footprint.depth + right.footprint.depth) / 2;
  const gapX = Math.abs(lx) - hx;
  const gapZ = Math.abs(lz) - hz;
  const alongX = gapX >= -0.08 && gapX <= 0.22 && gapZ < -0.04;
  const alongZ = gapZ >= -0.08 && gapZ <= 0.22 && gapX < -0.04;
  return alongX || alongZ;
}

function joinable(kind: FurniturePiece['kind']): boolean {
  return kind === 'seat' || kind === 'bench' || kind === 'sofa' || kind === 'counter';
}

export function tryMoveWallEnd(
  model: HouseholdModel,
  wallId: string,
  end: 'a' | 'b',
  point: Vec2,
): BuildingResult<HouseholdModel> {
  const wall = model.walls.find((item) => item.id === wallId);
  if (!wall) return fail('not-found', `No wall ${wallId}`);
  const next = cloneModel(model);
  next.walls = next.walls.filter((item) => item.id !== wallId);
  const moved: WallSegment = {
    ...wall,
    a: end === 'a' ? { ...point } : { ...wall.a },
    b: end === 'b' ? { ...point } : { ...wall.b },
  };
  // A longer wall costs more, a shorter one is refunded: the price follows the new length.
  if (wall.paid !== undefined) moved.paid = wallPrice(moved);
  return tryAddWall(next, moved);
}

export function tryMoveOpeningAlong(model: HouseholdModel, openingId: string, along: number): BuildingResult<HouseholdModel> {
  const opening = model.openings.find((item) => item.id === openingId);
  if (!opening) return fail('not-found', `No opening ${openingId}`);
  const next = cloneModel(model);
  next.openings = next.openings.filter((item) => item.id !== openingId);
  return tryAddOpening(next, { ...opening, along });
}

export function tryMoveFurniture(
  model: HouseholdModel,
  furnitureId: string,
  position: Vec2,
  rotation?: number,
): BuildingResult<HouseholdModel> {
  const piece = model.furniture.find((item) => item.id === furnitureId);
  if (!piece) return fail('not-found', `No furnishing ${furnitureId}`);
  const removed = tryRemoveFurniture(model, furnitureId);
  if (!removed.ok) return removed;
  return tryAddFurniture(removed.value, {
    ...piece,
    position: { ...position },
    rotation: rotation ?? piece.rotation,
  });
}

export function tryTurnFurniture(model: HouseholdModel, furnitureId: string, rotation: number): BuildingResult<HouseholdModel> {
  const piece = model.furniture.find((item) => item.id === furnitureId);
  if (!piece) return fail('not-found', `No furnishing ${furnitureId}`);
  return tryMoveFurniture(model, furnitureId, piece.position, rotation);
}

export function tryMoveStair(
  model: HouseholdModel,
  stairId: string,
  position: Vec2,
  rotation?: number,
): BuildingResult<HouseholdModel> {
  const stair = model.stairs.find((item) => item.id === stairId);
  if (!stair) return fail('not-found', `No stair ${stairId}`);
  const next = cloneModel(model);
  next.stairs = next.stairs.filter((item) => item.id !== stairId);
  const moved: StairRun = {
    ...stair,
    position: { ...position },
    rotation: rotation ?? stair.rotation,
  };
  return tryAddStair(next, moved);
}

export function tryTurnStair(model: HouseholdModel, stairId: string, rotation: number): BuildingResult<HouseholdModel> {
  const stair = model.stairs.find((item) => item.id === stairId);
  if (!stair) return fail('not-found', `No stair ${stairId}`);
  return tryMoveStair(model, stairId, stair.position, rotation);
}

export function trySetInterior(model: HouseholdModel, wallId: string, interior: InteriorFinish): BuildingResult<HouseholdModel> {
  if (!INTERIORS.has(interior)) return fail('wall-interior', 'That paint is not in the Hearth wall set');
  if (!model.walls.some((wall) => wall.id === wallId)) return fail('not-found', `No wall ${wallId}`);
  const next = cloneModel(model);
  const wall = next.walls.find((item) => item.id === wallId);
  if (!wall) return fail('not-found', `No wall ${wallId}`);
  wall.interior = interior;
  return { ok: true, value: next };
}

export function trySetPieceFinish(model: HouseholdModel, furnitureId: string, finish: PieceFinish): BuildingResult<HouseholdModel> {
  if (!CLOTHS.has(finish)) return fail('piece-finish', 'A piece is oak, walnut, cloth, or paint');
  if (!model.furniture.some((piece) => piece.id === furnitureId)) return fail('not-found', `No furnishing ${furnitureId}`);
  const next = cloneModel(model);
  const piece = next.furniture.find((item) => item.id === furnitureId);
  if (!piece) return fail('not-found', `No furnishing ${furnitureId}`);
  piece.finish = finish;
  return { ok: true, value: next };
}

export function trySetFoundation(model: HouseholdModel, height: number | null): BuildingResult<HouseholdModel> {
  if (height !== null && (!Number.isFinite(height) || height < 0.12 || height > 1.4)) {
    return fail('foundation', 'A foundation sits between 0.12 and 1.4 m');
  }
  const next = cloneModel(model);
  if (height === null) next.foundation = null;
  else next.foundation = { height, paid: next.foundation?.paid ?? 0 };
  return { ok: true, value: next };
}

export function tryAddPath(
  model: HouseholdModel,
  path: YardPath,
  onSharedLane: (point: Vec2) => boolean,
): BuildingResult<HouseholdModel> {
  if (!path.id.trim()) return fail('path', 'A path needs an id');
  if (dist(path.a, path.b) < 0.4) return fail('path', `${path.id} is shorter than a step`);
  if (path.width < 0.4 || path.width > 2.4) return fail('path', `${path.id} is not a yard path`);
  const mid = { x: (path.a.x + path.b.x) / 2, z: (path.a.z + path.b.z) / 2 };
  if (onSharedLane(mid)) return fail('lane-shared', 'The lane stays the shared street');
  if (model.yard?.paths.some((item) => item.id === path.id)) return fail('duplicate-id', `${path.id} is already in this house`);
  const next = cloneModel(model);
  const yard = next.yard ?? { paths: [], rails: [], hedges: [] };
  yard.hedges = yard.hedges ?? [];
  yard.paths = [...yard.paths, { ...path, a: { ...path.a }, b: { ...path.b } }];
  next.yard = yard;
  return { ok: true, value: next };
}

export function tryAddRail(
  model: HouseholdModel,
  rail: YardRail,
  onSharedLane: (point: Vec2) => boolean,
): BuildingResult<HouseholdModel> {
  if (!rail.id.trim()) return fail('rail', 'A rail needs an id');
  if (dist(rail.a, rail.b) < 0.4) return fail('rail', `${rail.id} is shorter than a rail`);
  const mid = { x: (rail.a.x + rail.b.x) / 2, z: (rail.a.z + rail.b.z) / 2 };
  if (onSharedLane(mid)) return fail('lane-shared', 'The lane stays the shared street');
  if (model.yard?.rails.some((item) => item.id === rail.id)) return fail('duplicate-id', `${rail.id} is already in this house`);
  const next = cloneModel(model);
  const yard = next.yard ?? { paths: [], rails: [], hedges: [] };
  yard.hedges = yard.hedges ?? [];
  yard.rails = [...yard.rails, { ...rail, a: { ...rail.a }, b: { ...rail.b } }];
  next.yard = yard;
  return { ok: true, value: next };
}

export function tryAddFence(
  model: HouseholdModel,
  fence: YardFence,
  onSharedLane: (point: Vec2) => boolean,
): BuildingResult<HouseholdModel> {
  if (!fence.id.trim()) return fail('fence', 'A fence needs an id');
  if (fence.kind !== 'picket' && fence.kind !== 'wood') return fail('fence', 'A fence is picket or wood');
  if (dist(fence.a, fence.b) < 0.4) return fail('fence', `${fence.id} is shorter than a fence`);
  const mid = { x: (fence.a.x + fence.b.x) / 2, z: (fence.a.z + fence.b.z) / 2 };
  if (onSharedLane(mid)) return fail('lane-shared', 'The lane stays the shared street');
  if (model.yard?.fences?.some((item) => item.id === fence.id)) return fail('duplicate-id', `${fence.id} is already in this house`);
  const next = cloneModel(model);
  const yard = next.yard ?? { paths: [], rails: [] };
  yard.fences = [...(yard.fences ?? []), { ...fence, a: { ...fence.a }, b: { ...fence.b } }];
  next.yard = yard;
  return { ok: true, value: next };
}

export function tryAddHedge(
  model: HouseholdModel,
  hedge: YardHedge,
  onSharedLane: (point: Vec2) => boolean,
): BuildingResult<HouseholdModel> {
  if (!hedge.id.trim()) return fail('hedge', 'A hedge needs an id');
  if (dist(hedge.a, hedge.b) < 0.4) return fail('hedge', `${hedge.id} is shorter than a hedge`);
  const mid = { x: (hedge.a.x + hedge.b.x) / 2, z: (hedge.a.z + hedge.b.z) / 2 };
  if (onSharedLane(mid)) return fail('lane-shared', 'The lane stays the shared street');
  if (model.yard?.hedges?.some((item) => item.id === hedge.id)) return fail('duplicate-id', `${hedge.id} is already in this house`);
  const next = cloneModel(model);
  const yard = next.yard ?? { paths: [], rails: [], hedges: [] };
  yard.hedges = [...(yard.hedges ?? []), { ...hedge, a: { ...hedge.a }, b: { ...hedge.b } }];
  next.yard = yard;
  return { ok: true, value: next };
}

export function trySetPlant(model: HouseholdModel, plant: 'lawn' | 'herb' | null): BuildingResult<HouseholdModel> {
  const next = cloneModel(model);
  const yard = next.yard ?? { paths: [], rails: [], hedges: [] };
  yard.hedges = yard.hedges ?? [];
  if (plant === null) {
    yard.plant = undefined;
    yard.plantPaid = 0;
  } else {
    yard.plant = plant;
    yard.plantPaid = yard.plantPaid ?? 0;
  }
  next.yard = yard;
  return { ok: true, value: next };
}

export function tryAddTerrain(model: HouseholdModel, patch: TerrainPatch): BuildingResult<HouseholdModel> {
  if (!patch.id.trim()) return fail('terrain', 'The ground needs an id');
  if (patch.kind !== 'rise' && patch.kind !== 'dip' && patch.kind !== 'terrace') {
    return fail('terrain', 'The ground is a rise, a dip, or a terrace');
  }
  if (patch.radius < 1.2 || patch.radius > 14) return fail('terrain', `${patch.id} covers between 1.2 and 14 m`);
  if (!Number.isFinite(patch.height) || Math.abs(patch.height) < 0.08 || Math.abs(patch.height) > 2.2) {
    return fail('terrain', `${patch.id} rises or falls between 0.08 and 2.2 m`);
  }
  if (patch.kind === 'dip' && patch.height > 0) return fail('terrain', 'A dip sits below the street');
  if (patch.kind !== 'dip' && patch.height < 0) return fail('terrain', 'A rise sits above the street');
  if ((model.terrain ?? []).some((item) => item.id === patch.id)) return fail('duplicate-id', `${patch.id} is already shaped`);
  const next = cloneModel(model);
  next.terrain = [...(next.terrain ?? []), { ...patch }];
  return { ok: true, value: next };
}

export function tryClaimAddress(
  model: HouseholdModel,
  claim: AddressClaim,
  refusal: (point: Vec2) => string | null,
): BuildingResult<HouseholdModel> {
  if (!claim.id.trim() || !claim.name.trim()) return fail('address', 'An address needs a name');
  const why = refusal(claim);
  if (why) return fail('address', why);
  if ((model.addresses ?? []).some((item) => Math.hypot(item.x - claim.x, item.z - claim.z) < 6)) {
    return fail('address', 'Too close to another address');
  }
  if ((model.addresses ?? []).some((item) => item.id === claim.id)) return fail('duplicate-id', `${claim.id} is already claimed`);
  const next = cloneModel(model);
  next.addresses = [...(next.addresses ?? []), { ...claim }];
  return { ok: true, value: next };
}

function wallOnRoom(wall: WallSegment, room: Room): boolean {
  const near = (point: Vec2) =>
    room.polygon.some((corner, index) => {
      const next = room.polygon[(index + 1) % room.polygon.length];
      if (!next) return false;
      return distToSegment(corner, next, point) < 0.45;
    });
  return storyOf(wall.story) === room.story && near(wall.a) && near(wall.b);
}

/** Place a finished room beside itself, shifted by its own width. */
export function tryCopyRoom(model: HouseholdModel, roomId: string): BuildingResult<HouseholdModel> {
  const room = roomById(model, roomId);
  if (!room) return fail('copy', `No room ${roomId}`);
  let minX = Infinity;
  let maxX = -Infinity;
  for (const point of room.polygon) {
    minX = Math.min(minX, point.x);
    maxX = Math.max(maxX, point.x);
  }
  const shift = Math.max(0.8, maxX - minX) + 0.45;
  const stamp = `copy-${roomId}-${model.walls.length}`;
  let next = cloneModel(model);
  const wallMap = new Map<string, string>();
  for (const wall of model.walls) {
    if (!wallOnRoom(wall, room)) continue;
    const id = `${stamp}-${wall.id}`;
    wallMap.set(wall.id, id);
    const moved = {
      ...wall,
      id,
      a: { x: wall.a.x + shift, z: wall.a.z },
      b: { x: wall.b.x + shift, z: wall.b.z },
    };
    const added = tryAddWall(next, { ...moved, paid: wallPrice(moved) });
    if (!added.ok) return added;
    next = added.value;
  }
  if (wallMap.size < 3) return fail('copy', `${roomId} has no closed shell to copy`);
  for (const opening of model.openings) {
    const wallId = wallMap.get(opening.wallId);
    if (!wallId) continue;
    const copy: Opening = { ...opening, id: `${stamp}-${opening.id}`, wallId, paid: openingPrice(opening) };
    const added = tryAddOpening(next, copy);
    if (!added.ok) return added;
    next = added.value;
  }
  for (const piece of model.furniture) {
    if (storyOf(piece.story) !== room.story) continue;
    const inside = deriveRooms(model, room.story).find((item) => item.id === room.id);
    if (!inside) continue;
    const center = centroid(inside.polygon);
    if (Math.hypot(piece.position.x - center.x, piece.position.z - center.z) > Math.max(4, shift)) continue;
    const box = room.polygon;
    const minZ = Math.min(...box.map((point) => point.z));
    const maxZ = Math.max(...box.map((point) => point.z));
    if (piece.position.x < minX - 0.2 || piece.position.x > maxX + 0.2) continue;
    if (piece.position.z < minZ - 0.2 || piece.position.z > maxZ + 0.2) continue;
    const added = tryAddFurniture(next, {
      ...piece,
      id: `${stamp}-${piece.id}`,
      paid: furniturePrice(piece.kind),
      position: { x: piece.position.x + shift, z: piece.position.z },
    });
    if (!added.ok) return added;
    next = added.value;
  }
  for (const roof of model.roofs ?? []) {
    // Only the room's own roof: any roof on the story was copied (and charged) before.
    if (roof.roomId !== room.id) continue;
    const copy: RoofSpan = {
      ...roof,
      id: `${stamp}-${roof.id}`,
      roomId: undefined,
      paid: roofPrice(roof),
      a: { x: roof.a.x + shift, z: roof.a.z },
      b: { x: roof.b.x + shift, z: roof.b.z },
    };
    const added = tryAddRoof(next, copy);
    if (added.ok) next = added.value;
  }
  return { ok: true, value: next };
}

/** A counter or a seat that meets another of the same kind shares one run. */
export function tryJoinNeighbors(model: HouseholdModel, furnitureId: string): BuildingResult<HouseholdModel> {
  const piece = model.furniture.find((item) => item.id === furnitureId);
  if (!piece || !joinable(piece.kind)) return fail('join', 'Only a counter or a seat joins along an edge');
  const next = cloneModel(model);
  const target = next.furniture.find((item) => item.id === furnitureId);
  if (!target) return fail('not-found', `No furnishing ${furnitureId}`);
  let joined = false;
  for (const other of next.furniture) {
    if (other.id === target.id || other.kind !== target.kind) continue;
    if (storyOf(other.story) !== storyOf(target.story)) continue;
    if (!sameYaw(other.rotation, target.rotation)) continue;
    if (!edgesMeet(target, other)) continue;
    const id = other.join ?? target.join ?? `join-${target.id}`;
    target.join = id;
    other.join = id;
    joined = true;
  }
  if (!joined) return fail('join', `${furnitureId} does not meet another ${piece.kind}`);
  return { ok: true, value: next };
}

export function trySetDormer(model: HouseholdModel, roofId: string, dormer: boolean): BuildingResult<HouseholdModel> {
  if (!model.roofs.some((roof) => roof.id === roofId)) return fail('not-found', `No roof ${roofId}`);
  const next = cloneModel(model);
  const roof = next.roofs.find((item) => item.id === roofId);
  if (!roof) return fail('not-found', `No roof ${roofId}`);
  roof.dormer = dormer;
  if (roof.paid !== undefined) roof.paid = roofPrice(roof);
  return { ok: true, value: next };
}

export function trySetChimney(model: HouseholdModel, roofId: string, chimney: boolean): BuildingResult<HouseholdModel> {
  if (!model.roofs.some((roof) => roof.id === roofId)) return fail('not-found', `No roof ${roofId}`);
  const next = cloneModel(model);
  const roof = next.roofs.find((item) => item.id === roofId);
  if (!roof) return fail('not-found', `No roof ${roofId}`);
  roof.chimney = chimney;
  if (roof.paid !== undefined) roof.paid = roofPrice(roof);
  return { ok: true, value: next };
}
