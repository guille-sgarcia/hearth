import { centroid, collinearOverlap, dist, distToSegment, finite, finitePoint, pointAlong, pointInPolygon, segmentsCross, wallFrame } from './geom.ts';
import {
  cloneModel,
  fail,
  issue,
  type BuildingIssue,
  type BuildingResult,
  type Exterior,
  type FloorFinish,
  type FloorSpan,
  type FurniturePiece,
  type HouseholdModel,
  type Opening,
  type RoofColor,
  type RoofCovering,
  type RoofSpan,
  type StairRun,
  type Vec2,
  type WallSegment,
} from './model.ts';
import { deriveRooms, roomById } from './rooms.ts';
import { destinationStory, floorPolygon, MAX_STORY, onWalkableFloor, stairEnds, storyOf } from './stories.ts';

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
  /** Overlap past this is inside the wall. Flush contact with the face is still a place. */
  wallPenetration: 0.012,
  doorKeepOut: 0.32,
};

function idsOf(model: HouseholdModel): Set<string> {
  const ids = new Set<string>();
  for (const wall of model.walls) ids.add(wall.id);
  for (const opening of model.openings) ids.add(opening.id);
  for (const piece of model.furniture) ids.add(piece.id);
  for (const stair of model.stairs) ids.add(stair.id);
  for (const floor of model.floors ?? []) ids.add(floor.id);
  for (const roof of model.roofs ?? []) ids.add(roof.id);
  return ids;
}

function wallIssues(wall: WallSegment, others: readonly WallSegment[]): BuildingIssue[] | undefined {
  if (!wall.id.trim()) return [issue('wall-id', 'A wall needs an id')];
  if (!finitePoint(wall.a) || !finitePoint(wall.b)) return [issue('wall-point', 'Wall endpoints must be finite')];
  // (A NaN story slipped past every overlap check, and a far story moved every roof up to it.)
  if (wall.story !== undefined && (!Number.isInteger(wall.story) || wall.story < 0 || wall.story > MAX_STORY)) {
    return [issue('wall-story', `${wall.id} must stand on a story from 0 to ${MAX_STORY}`)];
  }
  const length = dist(wall.a, wall.b);
  if (length < LIMITS.minLength) return [issue('wall-too-short', `${wall.id} is shorter than ${LIMITS.minLength} m`)];
  if (length > LIMITS.maxLength) return [issue('wall-too-long', `${wall.id} is longer than ${LIMITS.maxLength} m`)];
  if (!finite(wall.thickness) || wall.thickness < LIMITS.minThickness || wall.thickness > LIMITS.maxThickness) {
    return [issue('wall-size', `${wall.id} thickness must sit between ${LIMITS.minThickness} and ${LIMITS.maxThickness} m`)];
  }
  if (!finite(wall.height) || wall.height < LIMITS.minHeight || wall.height > LIMITS.maxHeight) {
    return [issue('wall-size', `${wall.id} height must sit between ${LIMITS.minHeight} and ${LIMITS.maxHeight} m`)];
  }
  if (
    wall.exterior !== undefined &&
    wall.exterior !== 'clapboard' &&
    wall.exterior !== 'stone' &&
    wall.exterior !== 'timber' &&
    wall.exterior !== 'brick'
  ) {
    return [issue('wall-exterior', `${wall.id} needs clapboard, stone, timber, or brick`)];
  }
  const peers = others.filter((other) => (other.story ?? 0) === (wall.story ?? 0));
  for (const other of peers) {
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
  const problem = wallIssues(wall, model.walls) ?? wallClashes(model, wall);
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
    if (opening.style !== undefined && opening.style !== 'glazed' && opening.style !== 'plank') {
      return [issue('opening-kind', `${opening.id} is not a glazed or a plank door`)];
    }
  } else if (opening.kind === 'window') {
    if (opening.style !== undefined && opening.style !== 'sash' && opening.style !== 'casement') {
      return [issue('opening-kind', `${opening.id} is not a sash or a casement`)];
    }
    if (opening.sill < LIMITS.windowMinSill) return [issue('opening-fit', `${opening.id} sill is too low`)];
    if (opening.width < 0.4 || opening.height < 0.4) return [issue('opening-fit', `${opening.id} is too small`)];
    if (opening.sill + opening.height > wall.height - LIMITS.topGap) {
      return [issue('opening-fit', `${opening.id} rises past ${wall.id}`)];
    }
  } else {
    return [issue('opening-kind', `${opening.id} is not a door or a window`)];
  }
  for (const other of model.openings) {
    if (other.id === opening.id || other.wallId !== opening.wallId) continue;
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

function intervalOverlap(loA: number, hiA: number, loB: number, hiB: number): number {
  return Math.min(hiA, hiB) - Math.max(loA, loB);
}

/**
 * True when the piece's footprint enters a solid run of the wall.
 * A door gap is not solid. Touching the face is not inside.
 */
function footprintInsideWall(piece: FurniturePiece, wall: WallSegment, openings: readonly Opening[]): boolean {
  const frame = wallFrame(wall.a, wall.b);
  if (!frame) return false;
  const ux = frame.ux;
  const uz = frame.uz;
  const px = -uz;
  const pz = ux;
  const half = wall.thickness / 2;
  const c = Math.cos(piece.rotation);
  const s = Math.sin(piece.rotation);
  const ax = c;
  const az = -s;
  const bx = s;
  const bz = c;
  const hw = piece.footprint.width / 2;
  const hd = piece.footprint.depth / 2;
  const doors = openings
    .filter((opening) => opening.wallId === wall.id && opening.kind === 'door')
    .map((opening) => ({ lo: opening.along, hi: opening.along + opening.width }))
    .sort((left, right) => left.lo - right.lo);
  const spans: { lo: number; hi: number }[] = [];
  let cursor = 0;
  for (const door of doors) {
    if (door.lo > cursor) spans.push({ lo: cursor, hi: door.lo });
    cursor = Math.max(cursor, door.hi);
  }
  if (cursor < frame.length) spans.push({ lo: cursor, hi: frame.length });
  const axes: [number, number][] = [
    [ux, uz],
    [px, pz],
    [ax, az],
    [bx, bz],
  ];
  for (const span of spans) {
    if (span.hi - span.lo < 1e-4) continue;
    const mid = (span.lo + span.hi) / 2;
    const wallCenter = { x: wall.a.x + ux * mid, z: wall.a.z + uz * mid };
    const halfAlong = (span.hi - span.lo) / 2;
    let inside = true;
    for (const [axisX, axisZ] of axes) {
      const pieceCenter = piece.position.x * axisX + piece.position.z * axisZ;
      const pieceRadius = Math.abs(ax * axisX + az * axisZ) * hw + Math.abs(bx * axisX + bz * axisZ) * hd;
      const wallCenterProj = wallCenter.x * axisX + wallCenter.z * axisZ;
      const wallRadius = Math.abs(ux * axisX + uz * axisZ) * halfAlong + Math.abs(px * axisX + pz * axisZ) * half;
      if (intervalOverlap(pieceCenter - pieceRadius, pieceCenter + pieceRadius, wallCenterProj - wallRadius, wallCenterProj + wallRadius) <= LIMITS.wallPenetration) {
        inside = false;
        break;
      }
    }
    if (inside) return true;
  }
  return false;
}

/**
 * A new wall may not stand in a piece of furniture, a stair or a doorway on its story.
 * (Only other walls were checked, so a wall could be drawn through a bed or across a door.)
 */
function wallClashes(model: HouseholdModel, wall: WallSegment): BuildingIssue[] | undefined {
  const story = wall.story ?? 0;
  for (const piece of model.furniture) {
    if ((piece.story ?? 0) !== story) continue;
    if (footprintInsideWall(piece, wall, [])) return [issue('wall-blocked', `${wall.id} runs through ${piece.id}`)];
  }
  for (const stair of model.stairs) {
    if ((stair.story ?? 0) !== story) continue;
    if (footprintInsideWall(stairPiece(stair), wall, [])) return [issue('wall-blocked', `${wall.id} runs through ${stair.id}`)];
  }
  for (const opening of model.openings) {
    if (opening.kind !== 'door') continue;
    const host = model.walls.find((item) => item.id === opening.wallId);
    if (!host || host.id === wall.id || (host.story ?? 0) !== story) continue;
    const start = pointAlong(host.a, host.b, opening.along);
    const end = pointAlong(host.a, host.b, opening.along + opening.width);
    if (!start || !end) continue;
    const near =
      segmentsCross(wall.a, wall.b, start, end) ||
      distToSegment(start, end, wall.a) < 0.03 ||
      distToSegment(start, end, wall.b) < 0.03;
    if (near) return [issue('wall-blocked', `${wall.id} closes ${opening.id}`)];
  }
  return undefined;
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
  const known =
    piece.kind === 'bed' ||
    piece.kind === 'food_storage' ||
    piece.kind === 'seat' ||
    piece.kind === 'table' ||
    piece.kind === 'desk' ||
    piece.kind === 'counter' ||
    piece.kind === 'bench' ||
    piece.kind === 'cupboard' ||
    piece.kind === 'sofa' ||
    piece.kind === 'prop';
  if (!known) {
    return [issue('furniture-kind', `${piece.id} is not a known furnishing`)];
  }
  if (!finitePoint(piece.position) || !finite(piece.rotation)) return [issue('furniture-outside', `${piece.id} is not on the floor`)];
  if (piece.footprint.width < 0.4 || piece.footprint.depth < 0.4 || piece.footprint.width > 4 || piece.footprint.depth > 4) {
    return [issue('furniture-kind', `${piece.id} footprint is not a household piece`)];
  }
  const story = piece.story ?? 0;
  const rooms = deriveRooms(model, story);
  const outdoors = piece.kind === 'prop';
  if (!outdoors && rooms.length === 0) return [issue('furniture-outside', 'Furniture needs a closed room')];
  const samples = [...cornersOf(piece), piece.position];
  if (!outdoors) {
    const hits = new Set<string>();
    for (const sample of samples) {
      const room = rooms.find((item) => pointInPolygon(sample, item.polygon));
      if (!room) return [issue('furniture-outside', `${piece.id} leaves the room`)];
      hits.add(room.id);
    }
    if (hits.size !== 1) return [issue('furniture-outside', `${piece.id} crosses a wall`)];
  }
  for (const wall of model.walls) {
    if ((wall.story ?? 0) !== story) continue;
    if (footprintInsideWall(piece, wall, model.openings)) {
      return [issue('furniture-outside', `${piece.id} intersects ${wall.id}`)];
    }
  }
  for (const other of model.furniture) {
    if ((other.story ?? 0) !== story) continue;
    if (footprintsOverlap(piece, other)) return [issue('furniture-overlap', `${piece.id} overlaps ${other.id}`)];
  }
  for (const stair of model.stairs) {
    if ((stair.story ?? 0) !== story) continue;
    if (footprintsOverlap(piece, stairPiece(stair))) return [issue('furniture-overlap', `${piece.id} overlaps ${stair.id}`)];
  }
  for (const opening of model.openings) {
    if (opening.kind !== 'door') continue;
    const wall = model.walls.find((item) => item.id === opening.wallId);
    if (wall && (wall.story ?? 0) !== story) continue;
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
  if (piece.kind === 'bed') next.beds[piece.id] = { occupantId: null, restPerMinute: 4 };
  if (piece.kind === 'food_storage' || piece.kind === 'cupboard') next.storage[piece.id] = { capacity: 12, items: [] };
  return { ok: true, value: next };
}

const FLOOR_FINISHES = new Set<FloorFinish>(['oak', 'tile', 'painted', 'brick']);

export function trySetFloor(model: HouseholdModel, roomId: string, finish: FloorFinish): BuildingResult<HouseholdModel> {
  if (!FLOOR_FINISHES.has(finish)) return fail('floor-finish', `${finish} is not a floor finish`);
  const room = roomById(model, roomId);
  if (!room) return fail('floor-room', `No room ${roomId}`);
  const next = cloneModel(model);
  // Always under the room's stable id; an old positional key for it goes.
  if (room.legacyId && room.legacyId !== room.id) delete next.floorFinishes[room.legacyId];
  next.floorFinishes[room.id] = finish;
  return { ok: true, value: next };
}

function stairPiece(stair: StairRun): FurniturePiece {
  return {
    id: stair.id,
    kind: 'seat',
    position: stair.position,
    rotation: stair.rotation,
    footprint: { width: stair.run, depth: stair.width },
    story: stair.story,
  };
}

function floorBounds(span: Pick<FloorSpan, 'a' | 'b'>) {
  return {
    minX: Math.min(span.a.x, span.b.x),
    maxX: Math.max(span.a.x, span.b.x),
    minZ: Math.min(span.a.z, span.b.z),
    maxZ: Math.max(span.a.z, span.b.z),
  };
}

function floorsOverlap(left: Pick<FloorSpan, 'a' | 'b'>, right: Pick<FloorSpan, 'a' | 'b'>): boolean {
  const a = floorBounds(left);
  const b = floorBounds(right);
  const gap = 0.05;
  return a.minX < b.maxX - gap && a.maxX > b.minX + gap && a.minZ < b.maxZ - gap && a.maxZ > b.minZ + gap;
}

function floorIssues(model: HouseholdModel, span: FloorSpan): BuildingIssue[] | undefined {
  if (!span.id.trim()) return [issue('floor-id', 'A floor needs an id')];
  if (!finitePoint(span.a) || !finitePoint(span.b)) return [issue('floor-outside', `${span.id} is not on the lot`)];
  const story = storyOf(span.story);
  if (!Number.isInteger(story) || story < 0 || story > MAX_STORY) {
    return [issue('floor-story', 'Floors run from the ground to the third story')];
  }
  const width = Math.abs(span.b.x - span.a.x);
  const depth = Math.abs(span.b.z - span.a.z);
  if (width < 1.2 || depth < 1.2 || width > 40 || depth > 40) {
    return [issue('floor-size', `${span.id} is not a walkable floor`)];
  }
  for (const other of model.floors ?? []) {
    if (other.id === span.id || storyOf(other.story) !== story) continue;
    if (floorsOverlap(span, other)) return [issue('floor-overlap', `${span.id} covers a floor already there`)];
  }
  if (story > 0 && !onWalkableFloor(model, story - 1, centroid(floorPolygon(span)))) {
    return [issue('floor-support', `${span.id} needs a floor under it`)];
  }
  return undefined;
}

export function tryAddFloor(model: HouseholdModel, span: FloorSpan): BuildingResult<HouseholdModel> {
  if (idsOf(model).has(span.id)) return fail('duplicate-id', `${span.id} is already in this house`);
  const problem = floorIssues(model, span);
  if (problem) return { ok: false, issues: problem };
  const next = cloneModel(model);
  next.floors = [...(next.floors ?? []), { ...span, a: { ...span.a }, b: { ...span.b }, story: storyOf(span.story) }];
  return { ok: true, value: next };
}

export function tryRemoveFloor(model: HouseholdModel, floorId: string): BuildingResult<HouseholdModel> {
  const span = (model.floors ?? []).find((floor) => floor.id === floorId);
  if (!span) return fail('not-found', `No floor ${floorId}`);
  const next = cloneModel(model);
  next.floors = (next.floors ?? []).filter((floor) => floor.id !== floorId);
  for (const higher of next.floors ?? []) {
    const story = storyOf(higher.story);
    if (story <= 0) continue;
    if (!onWalkableFloor(next, story - 1, centroid(floorPolygon(higher)))) {
      return fail('floor-support', `${span.id} is holding the floor above`);
    }
  }
  for (const stair of next.stairs) {
    const from = storyOf(stair.story);
    const to = destinationStory(stair);
    const had = (model.floors ?? []).some((floor) => storyOf(floor.story) === from || storyOf(floor.story) === to);
    const still = (next.floors ?? []).some((floor) => storyOf(floor.story) === from || storyOf(floor.story) === to);
    if (!had || !still) continue;
    if (stairLinkIssues(next, stair)) return fail('floor-stair', `${span.id} is holding a stair`);
  }
  return { ok: true, value: next };
}

/** A stair that uses player-placed floors has to meet a walkable floor at both ends. */
function stairLinkIssues(model: HouseholdModel, stair: StairRun): BuildingIssue[] | undefined {
  const from = storyOf(stair.story);
  const to = destinationStory(stair);
  if (from < 0 || from > MAX_STORY || to < 0 || to > MAX_STORY || Math.abs(to - from) !== 1) {
    return [issue('stair-story', `${stair.id} connects the next floor, up to the third story`)];
  }
  const ends = stairEnds(stair);
  if (!onWalkableFloor(model, from, ends.foot)) {
    return [issue('stair-floor', `${stair.id} does not meet a walkable floor`)];
  }
  if (!onWalkableFloor(model, to, ends.land)) {
    return [issue('stair-floor', `${stair.id} does not reach the next floor`)];
  }
  return undefined;
}

function stairClashes(model: HouseholdModel, stair: StairRun): BuildingIssue[] | undefined {
  const piece = stairPiece(stair);
  const story = piece.story ?? 0;
  for (const other of model.furniture) {
    if ((other.story ?? 0) !== story) continue;
    if (footprintsOverlap(piece, other)) return [issue('furniture-overlap', `${stair.id} overlaps ${other.id}`)];
  }
  for (const other of model.stairs) {
    if (other.id === stair.id || (other.story ?? 0) !== story) continue;
    if (footprintsOverlap(piece, stairPiece(other))) return [issue('furniture-overlap', `${stair.id} overlaps ${other.id}`)];
  }
  for (const wall of model.walls) {
    if ((wall.story ?? 0) !== story) continue;
    if (footprintInsideWall(piece, wall, model.openings)) {
      return [issue('furniture-outside', `${stair.id} intersects ${wall.id}`)];
    }
  }
  return undefined;
}

function stairIssues(model: HouseholdModel, stair: StairRun): BuildingIssue[] | undefined {
  if (!stair.id.trim()) return [issue('stair-id', 'A stair needs an id')];
  if (!finitePoint(stair.position) || !finite(stair.rotation)) return [issue('stair-outside', `${stair.id} is not on the floor`)];
  if (stair.width < 0.7 || stair.width > 2.2 || stair.run < 1.2 || stair.run > 5 || stair.rise < 0.6 || stair.rise > 3.2) {
    return [issue('stair-size', `${stair.id} is not a walkable run`)];
  }
  if (stair.form !== undefined && stair.form !== 'straight' && stair.form !== 'return') {
    return [issue('stair-size', `${stair.id} is not a straight run or a return`)];
  }
  if (stair.direction !== undefined && stair.direction !== 'up' && stair.direction !== 'down') {
    return [issue('stair-size', `${stair.id} climbs or descends`)];
  }
  if (!Number.isInteger(stair.steps) || stair.steps < 4 || stair.steps > 18) {
    return [issue('stair-size', `${stair.id} needs a whole number of steps`)];
  }
  const from = storyOf(stair.story);
  const to = destinationStory(stair);
  const placed = (model.floors ?? []).some((floor) => storyOf(floor.story) === from || storyOf(floor.story) === to);
  if (placed) {
    return stairLinkIssues(model, stair) ?? stairClashes(model, stair);
  }
  return furnitureIssues(model, stairPiece(stair))?.map((item) =>
    item.code === 'furniture-kind' ? issue('stair-size', item.message) : item,
  );
}

export function tryAddStair(model: HouseholdModel, stair: StairRun): BuildingResult<HouseholdModel> {
  if (idsOf(model).has(stair.id)) return fail('duplicate-id', `${stair.id} is already in this house`);
  const problem = stairIssues(model, stair);
  if (problem) return { ok: false, issues: problem };
  const next = cloneModel(model);
  next.stairs.push({ ...stair, position: { ...stair.position } });
  return { ok: true, value: next };
}

export function tryRemoveStair(model: HouseholdModel, stairId: string): BuildingResult<HouseholdModel> {
  if (!model.stairs.some((stair) => stair.id === stairId)) return fail('not-found', `No stair ${stairId}`);
  const next = cloneModel(model);
  next.stairs = next.stairs.filter((stair) => stair.id !== stairId);
  return { ok: true, value: next };
}

export function tryRemoveOpening(model: HouseholdModel, openingId: string): BuildingResult<HouseholdModel> {
  if (!model.openings.some((opening) => opening.id === openingId)) return fail('not-found', `No opening ${openingId}`);
  const next = cloneModel(model);
  next.openings = next.openings.filter((opening) => opening.id !== openingId);
  return { ok: true, value: next };
}

function roofIssues(roof: RoofSpan): BuildingIssue[] | undefined {
  if (!roof.id.trim()) return [issue('roof-id', 'A roof needs an id')];
  if (!finitePoint(roof.a) || !finitePoint(roof.b)) return [issue('roof-point', 'Roof ends must be finite')];
  const length = dist(roof.a, roof.b);
  if (length < 1.2 || length > 30) return [issue('roof-size', `${roof.id} span must sit between 1.2 and 30 m`)];
  if (!finite(roof.depth) || roof.depth < 2 || roof.depth > 16) return [issue('roof-size', `${roof.id} depth must sit between 2 and 16 m`)];
  const flat = roof.form === 'flat';
  if (!finite(roof.rise) || (flat ? roof.rise < 0.08 || roof.rise > 0.4 : roof.rise < 0.45 || roof.rise > 3.2)) {
    return [issue('roof-size', flat ? `${roof.id} flat rise must sit between 0.08 and 0.4 m` : `${roof.id} rise must sit between 0.45 and 3.2 m`)];
  }
  if (!finite(roof.eave) || roof.eave < 0.8 || roof.eave > 14) return [issue('roof-size', `${roof.id} eave must sit between 0.8 and 14 m`)];
  if (roof.covering !== 'shingle' && roof.covering !== 'slate' && roof.covering !== 'tile') {
    return [issue('roof-covering', `${roof.id} needs shingle, slate, or tile`)];
  }
  if (roof.color !== undefined && !ROOF_COLORS.has(roof.color)) return [issue('roof-covering', `${roof.id} color is not a kit material`)];
  if (roof.form !== undefined && roof.form !== 'gable' && roof.form !== 'shed' && roof.form !== 'hip' && roof.form !== 'flat') {
    return [issue('roof-covering', `${roof.id} is not a gable, a shed, a hip, or flat`)];
  }
  return undefined;
}

export function tryAddRoof(model: HouseholdModel, roof: RoofSpan): BuildingResult<HouseholdModel> {
  if (idsOf(model).has(roof.id)) return fail('duplicate-id', `${roof.id} is already in this house`);
  const problem = roofIssues(roof);
  if (problem) return { ok: false, issues: problem };
  const next = cloneModel(model);
  if (!next.roofs) next.roofs = [];
  next.roofs.push({ ...roof, a: { ...roof.a }, b: { ...roof.b } });
  return { ok: true, value: next };
}

export function tryRemoveRoof(model: HouseholdModel, roofId: string): BuildingResult<HouseholdModel> {
  if (!model.roofs.some((roof) => roof.id === roofId)) return fail('not-found', `No roof ${roofId}`);
  const next = cloneModel(model);
  next.roofs = next.roofs.filter((roof) => roof.id !== roofId);
  return { ok: true, value: next };
}

const ROOF_COLORS = new Set<RoofColor>(['shingle', 'shingle-dark', 'slate', 'slate-dark', 'tile', 'grout']);

export function trySetRoofCovering(model: HouseholdModel, roofId: string, covering: RoofCovering): BuildingResult<HouseholdModel> {
  if (covering !== 'shingle' && covering !== 'slate' && covering !== 'tile') return fail('roof-covering', 'A roof is shingle, slate, or tile');
  if (!model.roofs.some((roof) => roof.id === roofId)) return fail('not-found', `No roof ${roofId}`);
  const next = cloneModel(model);
  const roof = next.roofs.find((item) => item.id === roofId);
  if (!roof) return fail('not-found', `No roof ${roofId}`);
  roof.covering = covering;
  if (covering === 'tile' && !roof.color) roof.color = 'tile';
  if (covering !== 'tile' && (roof.color === 'tile' || roof.color === 'grout')) delete roof.color;
  return { ok: true, value: next };
}

export function trySetRoofColor(model: HouseholdModel, roofId: string, color: RoofColor | undefined): BuildingResult<HouseholdModel> {
  if (color !== undefined && !ROOF_COLORS.has(color)) return fail('roof-covering', 'That color is not a kit material');
  if (!model.roofs.some((roof) => roof.id === roofId)) return fail('not-found', `No roof ${roofId}`);
  const next = cloneModel(model);
  const roof = next.roofs.find((item) => item.id === roofId);
  if (!roof) return fail('not-found', `No roof ${roofId}`);
  if (color === undefined) delete roof.color;
  else roof.color = color;
  if (color === 'tile' || color === 'grout') roof.covering = 'tile';
  if (color === 'slate' || color === 'slate-dark') roof.covering = 'slate';
  if (color === 'shingle' || color === 'shingle-dark') roof.covering = 'shingle';
  return { ok: true, value: next };
}

export function tryAddRoom(
  model: HouseholdModel,
  room: { id: string; a: Vec2; b: Vec2; height?: number; story?: number },
): BuildingResult<HouseholdModel> {
  const height = room.height ?? 2.4;
  // (Checked on the story it is drawn on: against the walls there, not the ground floor's.)
  const story = room.story ?? 0;
  const x0 = Math.min(room.a.x, room.b.x);
  const x1 = Math.max(room.a.x, room.b.x);
  const z0 = Math.min(room.a.z, room.b.z);
  const z1 = Math.max(room.a.z, room.b.z);
  const walls: WallSegment[] = [
    { id: `${room.id}-south`, story, a: { x: x0, z: z0 }, b: { x: x1, z: z0 }, thickness: 0.22, height },
    { id: `${room.id}-east`, story, a: { x: x1, z: z0 }, b: { x: x1, z: z1 }, thickness: 0.22, height },
    { id: `${room.id}-north`, story, a: { x: x1, z: z1 }, b: { x: x0, z: z1 }, thickness: 0.22, height },
    { id: `${room.id}-west`, story, a: { x: x0, z: z1 }, b: { x: x0, z: z0 }, thickness: 0.22, height },
  ];
  let next = model;
  for (const wall of walls) {
    const added = tryAddWall(next, wall);
    if (!added.ok) return added;
    next = added.value;
  }
  return { ok: true, value: next };
}

export function trySetOpeningStyle(model: HouseholdModel, openingId: string, style: Opening['style']): BuildingResult<HouseholdModel> {
  const opening = model.openings.find((item) => item.id === openingId);
  if (!opening) return fail('not-found', `No opening ${openingId}`);
  const next = cloneModel(model);
  const target = next.openings.find((item) => item.id === openingId);
  if (!target) return fail('not-found', `No opening ${openingId}`);
  target.style = style;
  const problem = openingIssues(next, target);
  if (problem) return { ok: false, issues: problem };
  return { ok: true, value: next };
}

const RUN_LINE = 0.08;
const RUN_MEET = 0.2;
const RUN_HEIGHT = 0.02;

function lineGap(a: Vec2, b: Vec2, point: Vec2): number {
  const dx = b.x - a.x;
  const dz = b.z - a.z;
  const len = Math.hypot(dx, dz) || 1;
  const px = -dz / len;
  const pz = dx / len;
  return Math.abs((point.x - a.x) * px + (point.z - a.z) * pz);
}

function endsMeet(left: WallSegment, right: WallSegment): boolean {
  return [right.a, right.b].some((point) => dist(left.a, point) <= RUN_MEET || dist(left.b, point) <= RUN_MEET);
}

/**
 * Walls on one story that share a straight line, meet end to end, and are already the same height.
 * A corner is a different run. A short fence on the same line stays out.
 */
export function wallRun(model: HouseholdModel, wallId: string): string[] {
  const start = model.walls.find((wall) => wall.id === wallId);
  if (!start) return [];
  const story = storyOf(start.story);
  const line = model.walls.filter((wall) => {
    if (storyOf(wall.story) !== story) return false;
    if (Math.abs(wall.height - start.height) > RUN_HEIGHT) return false;
    return lineGap(start.a, start.b, wall.a) <= RUN_LINE && lineGap(start.a, start.b, wall.b) <= RUN_LINE;
  });
  const ids = new Set<string>([start.id]);
  let grew = true;
  while (grew) {
    grew = false;
    for (const wall of line) {
      if (ids.has(wall.id)) continue;
      const touches = line.some((other) => ids.has(other.id) && endsMeet(wall, other));
      if (!touches) continue;
      ids.add(wall.id);
      grew = true;
    }
  }
  return [...ids];
}

/** Instant. The floor under the run does not move. */
export function trySetWallRunHeight(model: HouseholdModel, wallId: string, height: number): BuildingResult<HouseholdModel> {
  if (!finite(height) || height < LIMITS.minHeight || height > LIMITS.maxHeight) {
    return fail('wall-size', `A wall run sits between ${LIMITS.minHeight} and ${LIMITS.maxHeight} m`);
  }
  const ids = wallRun(model, wallId);
  if (ids.length === 0) return fail('not-found', `No wall ${wallId}`);
  const next = cloneModel(model);
  const members = new Set(ids);
  for (const wall of next.walls) {
    if (members.has(wall.id)) wall.height = height;
  }
  for (const opening of next.openings) {
    if (!members.has(opening.wallId)) continue;
    const problem = openingIssues(next, opening);
    if (problem) return { ok: false, issues: problem };
  }
  return { ok: true, value: next };
}

function roofsOnStory(model: HouseholdModel, story: number): RoofSpan[] {
  return (model.roofs ?? []).filter((roof) => storyOf(roof.story) === story);
}

/** Shingle, slate, or tile on every roof of one story. Other stories stay. */
export function trySetStoryRoofCovering(model: HouseholdModel, story: number, covering: RoofCovering): BuildingResult<HouseholdModel> {
  const roofs = roofsOnStory(model, story);
  if (roofs.length === 0) return fail('not-found', 'This story has no roof');
  let next: HouseholdModel = model;
  for (const roof of roofs) {
    const covered = trySetRoofCovering(next, roof.id, covering);
    if (!covered.ok) return covered;
    next = covered.value;
    if (covering === 'shingle') {
      const cleared = trySetRoofColor(next, roof.id, undefined);
      if (!cleared.ok) return cleared;
      next = cleared.value;
    }
  }
  return { ok: true, value: next };
}

/** A kit color on every roof of one story. Other stories stay. */
export function trySetStoryRoofColor(
  model: HouseholdModel,
  story: number,
  color: RoofColor | undefined,
): BuildingResult<HouseholdModel> {
  const roofs = roofsOnStory(model, story);
  if (roofs.length === 0) return fail('not-found', 'This story has no roof');
  let next: HouseholdModel = model;
  for (const roof of roofs) {
    const painted = trySetRoofColor(next, roof.id, color);
    if (!painted.ok) return painted;
    next = painted.value;
  }
  return { ok: true, value: next };
}

/** Gable, shed, hip, or flat on every roof of one story. Other stories stay. */
export function trySetStoryRoofForm(model: HouseholdModel, story: number, form: RoofSpan['form']): BuildingResult<HouseholdModel> {
  if (form !== undefined && form !== 'gable' && form !== 'shed' && form !== 'hip' && form !== 'flat') {
    return fail('roof-covering', 'A roof is a gable, a shed, a hip, or flat');
  }
  const roofs = roofsOnStory(model, story);
  if (roofs.length === 0) return fail('not-found', 'This story has no roof');
  let next: HouseholdModel = model;
  for (const roof of roofs) {
    const formed = trySetRoofForm(next, roof.id, form);
    if (!formed.ok) return formed;
    next = formed.value;
  }
  return { ok: true, value: next };
}

export function trySetRoofForm(model: HouseholdModel, roofId: string, form: RoofSpan['form']): BuildingResult<HouseholdModel> {
  if (form !== undefined && form !== 'gable' && form !== 'shed' && form !== 'hip' && form !== 'flat') {
    return fail('roof-covering', 'A roof is a gable, a shed, a hip, or flat');
  }
  if (!model.roofs.some((roof) => roof.id === roofId)) return fail('not-found', `No roof ${roofId}`);
  const next = cloneModel(model);
  const roof = next.roofs.find((item) => item.id === roofId);
  if (!roof) return fail('not-found', `No roof ${roofId}`);
  const wasFlat = roof.form === 'flat';
  roof.form = form;
  if (form === 'flat') roof.rise = 0.16;
  else if (wasFlat) roof.rise = 1.2;
  return { ok: true, value: next };
}

export function trySetStairForm(model: HouseholdModel, stairId: string, form: StairRun['form']): BuildingResult<HouseholdModel> {
  const current = model.stairs.find((stair) => stair.id === stairId);
  if (!current) return fail('not-found', `No stair ${stairId}`);
  const next = cloneModel(model);
  next.stairs = next.stairs.filter((stair) => stair.id !== stairId);
  const stair: StairRun = {
    ...current,
    position: { ...current.position },
    form: form === 'return' ? 'return' : 'straight',
    run: form === 'return' ? 1.8 : 2.2,
    width: form === 'return' ? 1.7 : 0.9,
    steps: 8,
  };
  const problem = stairIssues(next, stair);
  if (problem) return { ok: false, issues: problem };
  next.stairs.push(stair);
  return { ok: true, value: next };
}

export function trySetExterior(model: HouseholdModel, wallId: string, exterior: Exterior): BuildingResult<HouseholdModel> {
  if (exterior !== 'clapboard' && exterior !== 'stone' && exterior !== 'timber' && exterior !== 'brick') {
    return fail('wall-exterior', 'A wall is clapboard, stone, timber, or brick');
  }
  if (!model.walls.some((wall) => wall.id === wallId)) return fail('not-found', `No wall ${wallId}`);
  const next = cloneModel(model);
  const wall = next.walls.find((item) => item.id === wallId);
  if (!wall) return fail('not-found', `No wall ${wallId}`);
  wall.exterior = exterior;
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
