import { collinearOverlap, dist, distToSegment, finite, finitePoint, pointAlong, pointInPolygon, segmentsCross } from './geom.ts';
import {
  cloneModel,
  fail,
  issue,
  type BuildingIssue,
  type BuildingResult,
  type FurniturePiece,
  type HouseholdModel,
  type Opening,
  type Vec2,
  type WallSegment,
} from './model.ts';
import { deriveRooms } from './rooms.ts';

const LIMITS = {
  minLength: 0.35,
  maxLength: 40,
  minThickness: 0.08,
  maxThickness: 0.45,
  minHeight: 0.8,
  maxHeight: 4.5,
  endMargin: 0.05,
  openingGap: 0.04,
  doorMinHeight: 1.8,
  windowMinSill: 0.4,
  topGap: 0.08,
  furnitureMargin: 0.08,
  doorKeepOut: 0.32,
};

function idsOf(model: HouseholdModel): Set<string> {
  const ids = new Set<string>();
  for (const wall of model.walls) ids.add(wall.id);
  for (const opening of model.openings) ids.add(opening.id);
  for (const piece of model.furniture) ids.add(piece.id);
  return ids;
}

function wallIssues(wall: WallSegment, others: readonly WallSegment[]): BuildingIssue[] | undefined {
  if (!wall.id.trim()) return [issue('wall-id', 'A wall needs an id')];
  if (!finitePoint(wall.a) || !finitePoint(wall.b)) return [issue('wall-point', 'Wall endpoints must be finite')];
  const length = dist(wall.a, wall.b);
  if (length < LIMITS.minLength) return [issue('wall-too-short', `${wall.id} is shorter than ${LIMITS.minLength} m`)];
  if (length > LIMITS.maxLength) return [issue('wall-too-long', `${wall.id} is longer than ${LIMITS.maxLength} m`)];
  if (!finite(wall.thickness) || wall.thickness < LIMITS.minThickness || wall.thickness > LIMITS.maxThickness) {
    return [issue('wall-size', `${wall.id} thickness must sit between ${LIMITS.minThickness} and ${LIMITS.maxThickness} m`)];
  }
  if (!finite(wall.height) || wall.height < LIMITS.minHeight || wall.height > LIMITS.maxHeight) {
    return [issue('wall-size', `${wall.id} height must sit between ${LIMITS.minHeight} and ${LIMITS.maxHeight} m`)];
  }
  for (const other of others) {
    if (segmentsCross(wall.a, wall.b, other.a, other.b)) {
      return [issue('wall-crosses', `${wall.id} crosses ${other.id}`)];
    }
    const clearance = (wall.thickness + other.thickness) / 2 - 0.01;
    if (collinearOverlap(wall.a, wall.b, other.a, other.b, Math.max(0.02, clearance))) {
      return [issue('wall-overlaps', `${wall.id} occupies the same run as ${other.id}`)];
    }
  }
  return undefined;
}

export function tryAddWall(model: HouseholdModel, wall: WallSegment): BuildingResult<HouseholdModel> {
  if (idsOf(model).has(wall.id)) return fail('duplicate-id', `${wall.id} is already in this house`);
  const problem = wallIssues(wall, model.walls);
  if (problem) return { ok: false, issues: problem };
  const next = cloneModel(model);
  next.walls.push({ ...wall, a: { ...wall.a }, b: { ...wall.b } });
  return { ok: true, value: next };
}

export function tryRemoveWall(model: HouseholdModel, wallId: string): BuildingResult<HouseholdModel> {
  if (!model.walls.some((wall) => wall.id === wallId)) return fail('not-found', `No wall ${wallId}`);
  const next = cloneModel(model);
  next.walls = next.walls.filter((wall) => wall.id !== wallId);
  next.openings = next.openings.filter((opening) => opening.wallId !== wallId);
  return { ok: true, value: next };
}

function openingIssues(model: HouseholdModel, opening: Opening): BuildingIssue[] | undefined {
  if (!opening.id.trim()) return [issue('opening-id', 'An opening needs an id')];
  const wall = model.walls.find((item) => item.id === opening.wallId);
  if (!wall) return [issue('opening-wall', `${opening.id} is not on a wall`)];
  const length = dist(wall.a, wall.b);
  if (!finite(opening.along) || !finite(opening.width) || !finite(opening.height) || !finite(opening.sill)) {
    return [issue('opening-fit', `${opening.id} needs finite dimensions`)];
  }
  if (opening.along < LIMITS.endMargin || opening.along + opening.width > length - LIMITS.endMargin) {
    return [issue('opening-fit', `${opening.id} does not sit fully on ${wall.id}`)];
  }
  if (opening.kind === 'door') {
    if (opening.sill > 0.02) return [issue('opening-kind', `${opening.id} is a door and must meet the floor`)];
    if (opening.width < 0.7) return [issue('opening-fit', `${opening.id} is narrower than a door`)];
    if (opening.height < LIMITS.doorMinHeight || opening.height > wall.height - LIMITS.topGap) {
      return [issue('opening-fit', `${opening.id} does not fit the height of ${wall.id}`)];
    }
  } else if (opening.kind === 'window') {
    if (opening.sill < LIMITS.windowMinSill) return [issue('opening-fit', `${opening.id} sill is too low`)];
    if (opening.width < 0.4 || opening.height < 0.4) return [issue('opening-fit', `${opening.id} is too small`)];
    if (opening.sill + opening.height > wall.height - LIMITS.topGap) {
      return [issue('opening-fit', `${opening.id} rises past ${wall.id}`)];
    }
  } else {
    return [issue('opening-kind', `${opening.id} is not a door or a window`)];
  }
  for (const other of model.openings) {
    if (other.wallId !== opening.wallId) continue;
    const gap = LIMITS.openingGap;
    const overlaps = opening.along < other.along + other.width + gap && other.along < opening.along + opening.width + gap;
    if (overlaps) return [issue('opening-overlap', `${opening.id} overlaps ${other.id}`)];
  }
  return undefined;
}

export function tryAddOpening(model: HouseholdModel, opening: Opening): BuildingResult<HouseholdModel> {
  if (idsOf(model).has(opening.id)) return fail('duplicate-id', `${opening.id} is already in this house`);
  const problem = openingIssues(model, opening);
  if (problem) return { ok: false, issues: problem };
  const next = cloneModel(model);
  next.openings.push({ ...opening });
  return { ok: true, value: next };
}

function cornersOf(piece: FurniturePiece): Vec2[] {
  const hx = piece.footprint.width / 2;
  const hz = piece.footprint.depth / 2;
  const c = Math.cos(piece.rotation);
  const s = Math.sin(piece.rotation);
  const local: [number, number][] = [
    [-hx, -hz],
    [hx, -hz],
    [hx, hz],
    [-hx, hz],
  ];
  return local.map(([lx, lz]) => ({
    x: piece.position.x + lx * c + lz * s,
    z: piece.position.z - lx * s + lz * c,
  }));
}

function furnitureIssues(model: HouseholdModel, piece: FurniturePiece): BuildingIssue[] | undefined {
  if (!piece.id.trim()) return [issue('furniture-id', 'Furniture needs an id')];
  if (piece.kind !== 'bed' && piece.kind !== 'food_storage') return [issue('furniture-kind', `${piece.id} is not a known furnishing`)];
  if (!finitePoint(piece.position) || !finite(piece.rotation)) return [issue('furniture-outside', `${piece.id} is not on the floor`)];
  if (piece.footprint.width < 0.4 || piece.footprint.depth < 0.4 || piece.footprint.width > 4 || piece.footprint.depth > 4) {
    return [issue('furniture-kind', `${piece.id} footprint is not a household piece`)];
  }
  const rooms = deriveRooms(model);
  if (rooms.length === 0) return [issue('furniture-outside', 'Furniture needs a closed room')];
  const samples = [...cornersOf(piece), piece.position];
  const hits = new Set<string>();
  for (const sample of samples) {
    const room = rooms.find((item) => pointInPolygon(sample, item.polygon));
    if (!room) return [issue('furniture-outside', `${piece.id} leaves the room`)];
    hits.add(room.id);
  }
  if (hits.size !== 1) return [issue('furniture-outside', `${piece.id} crosses a wall`)];
  for (const wall of model.walls) {
    for (const sample of samples) {
      if (distToSegment(wall.a, wall.b, sample) < wall.thickness / 2 + LIMITS.furnitureMargin) {
        return [issue('furniture-outside', `${piece.id} intersects ${wall.id}`)];
      }
    }
  }
  for (const other of model.furniture) {
    if (footprintsOverlap(piece, other)) return [issue('furniture-overlap', `${piece.id} overlaps ${other.id}`)];
  }
  for (const opening of model.openings) {
    if (opening.kind !== 'door') continue;
    const wall = model.walls.find((item) => item.id === opening.wallId);
    if (!wall) continue;
    const start = pointAlong(wall.a, wall.b, opening.along);
    const end = pointAlong(wall.a, wall.b, opening.along + opening.width);
    if (!start || !end) continue;
    for (const sample of samples) {
      if (distToSegment(start, end, sample) < LIMITS.doorKeepOut) {
        return [issue('furniture-blocks-door', `${piece.id} blocks ${opening.id}`)];
      }
    }
  }
  return undefined;
}

function footprintsOverlap(left: FurniturePiece, right: FurniturePiece): boolean {
  const samples = cornersOf(left);
  samples.push(left.position);
  for (const sample of samples) {
    if (pointInFootprint(sample, right)) return true;
  }
  const other = cornersOf(right);
  other.push(right.position);
  for (const sample of other) {
    if (pointInFootprint(sample, left)) return true;
  }
  return false;
}

function pointInFootprint(point: Vec2, piece: FurniturePiece): boolean {
  const dx = point.x - piece.position.x;
  const dz = point.z - piece.position.z;
  const c = Math.cos(-piece.rotation);
  const s = Math.sin(-piece.rotation);
  const lx = dx * c + dz * s;
  const lz = -dx * s + dz * c;
  return Math.abs(lx) <= piece.footprint.width / 2 && Math.abs(lz) <= piece.footprint.depth / 2;
}

export function tryAddFurniture(model: HouseholdModel, piece: FurniturePiece): BuildingResult<HouseholdModel> {
  if (idsOf(model).has(piece.id)) return fail('duplicate-id', `${piece.id} is already in this house`);
  const problem = furnitureIssues(model, piece);
  if (problem) return { ok: false, issues: problem };
  const next = cloneModel(model);
  next.furniture.push({
    ...piece,
    position: { ...piece.position },
    footprint: { ...piece.footprint },
  });
  if (piece.kind === 'bed') {
    next.beds[piece.id] = { occupantId: null, restPerMinute: 4 };
  } else {
    next.storage[piece.id] = { capacity: 12, items: [] };
  }
  return { ok: true, value: next };
}

export function tryRemoveFurniture(model: HouseholdModel, furnitureId: string): BuildingResult<HouseholdModel> {
  if (!model.furniture.some((piece) => piece.id === furnitureId)) return fail('not-found', `No furnishing ${furnitureId}`);
  const next = cloneModel(model);
  next.furniture = next.furniture.filter((piece) => piece.id !== furnitureId);
  delete next.beds[furnitureId];
  delete next.storage[furnitureId];
  return { ok: true, value: next };
}
