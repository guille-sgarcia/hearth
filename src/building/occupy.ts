import { ASH_STAIR, ASH_WALL_TOP, ashLoftPolygon, ashLoftSolids, ashSlabTop, ashStairRails, ashUpperWalls } from './ash-loft.ts';
import { dist, distToSegment, localToCity, pointInPolygon } from './geom.ts';
import type { HouseholdModel, StairRun, Vec2, WallSegment } from './model.ts';
import { deriveRooms } from './rooms.ts';
import { canonicalFloorY, destinationStory, finishedFloorY, floorPolygon, groundWallTop, stairEnds, stairGuardRails, storyOf, storySurfaceY, STORY_HEIGHT } from './stories.ts';

export { STORY_HEIGHT };

export const STEP_HEIGHT = 0.4;
/** Top of a kit floor tile above the story plane. Stairs meet this, not the plane. */
export const FLOOR_FINISH = 0.05;
/** Treads in the straight and return kits. The walker uses the same count the mesh draws. */
export const FLIGHT_TREADS = 8;

export interface SolidSpan {
  story: number;
  a: Vec2;
  b: Vec2;
  thickness: number;
}

export interface FloorPlate {
  story: number;
  polygon: Vec2[];
  /** Finished surface, metres. A person stands here, on top of the slab. */
  top: number;
}

export interface StairPortal {
  id: string;
  fromStory: number;
  toStory: number;
  position: Vec2;
  rotation: number;
  run: number;
  width: number;
  steps: number;
  /** Finished floor at the foot of the run. */
  fromY: number;
  /** Finished floor at the top of the run. The last tread is flush with this. */
  toY: number;
  foot: Vec2;
  land: Vec2;
}

export interface TerrainPatch {
  id: string;
  kind: 'rise' | 'dip' | 'terrace';
  x: number;
  z: number;
  radius: number;
  height: number;
}

export interface WalkField {
  omitStructureId?: string;
  solids: SolidSpan[];
  floors: FloorPlate[];
  stairs: StairPortal[];
  terrain: TerrainPatch[];
  addresses: { id: string; name: string; x: number; z: number }[];
  foundation: number;
}

const EMPTY: WalkField = { solids: [], floors: [], stairs: [], terrain: [], addresses: [], foundation: 0 };

let field: WalkField = EMPTY;

function ashPortal(): StairPortal {
  const yaw = ASH_STAIR.rotation;
  const reach = ASH_STAIR.run / 2 + 0.45;
  const foot = yawPoint(ASH_STAIR.position, yaw, -reach, 0);
  const land = yawPoint(ASH_STAIR.position, yaw, reach, 0);
  return {
    id: ASH_STAIR.id,
    fromStory: 0,
    toStory: 1,
    position: { ...ASH_STAIR.position },
    rotation: yaw,
    run: ASH_STAIR.run,
    width: ASH_STAIR.width,
    steps: ASH_STAIR.steps,
    fromY: finishedFloorY(0, ASH_WALL_TOP),
    toY: ashSlabTop(),
    foot,
    land,
  };
}

/** The playable Ash loft stays walkable until the edited shell carries the same stair. */
function withAshLoft(base: WalkField): WalkField {
  if (base.stairs.some((stair) => stair.id === ASH_STAIR.id)) return base;
  const solids = ashUpperWalls().map((wall) => ({
    story: 1,
    a: { ...wall.a },
    b: { ...wall.b },
    thickness: wall.thickness,
  }));
  // The railing round the stair hole, so no one walks off the loft floor into it.
  for (const rail of ashStairRails()) solids.push({ story: 1, a: { ...rail.a }, b: { ...rail.b }, thickness: 0.06 });
  solids.push(...ashLoftSolids());
  return {
    ...base,
    floors: base.floors.concat([{ story: 1, polygon: ashLoftPolygon(), top: ashSlabTop() }]),
    stairs: base.stairs.concat([ashPortal()]),
    solids: base.solids.concat(solids),
  };
}

export function setWalkField(next: WalkField | null): void {
  field = withAshLoft(next ?? { ...EMPTY, solids: [], floors: [], stairs: [], terrain: [], addresses: [] });
}

export function walkField(): WalkField {
  return field;
}

export function omittedStructure(): string | null {
  return field.omitStructureId ?? null;
}

function yawPoint(origin: Vec2, yaw: number, lx: number, lz: number): Vec2 {
  return {
    x: origin.x + lx * Math.cos(yaw) + lz * Math.sin(yaw),
    z: origin.z - lx * Math.sin(yaw) + lz * Math.cos(yaw),
  };
}

function solidSpans(wall: WallSegment, doors: { along: number; width: number }[]): { a: Vec2; b: Vec2 }[] {
  const length = dist(wall.a, wall.b) || 1;
  const ordered = [...doors].sort((left, right) => left.along - right.along);
  const spans: { a: Vec2; b: Vec2 }[] = [];
  let cursor = 0;
  const at = (along: number): Vec2 => ({
    x: wall.a.x + ((wall.b.x - wall.a.x) * along) / length,
    z: wall.a.z + ((wall.b.z - wall.a.z) * along) / length,
  });
  for (const door of ordered) {
    if (door.along > cursor + 0.08) spans.push({ a: at(cursor), b: at(door.along) });
    cursor = Math.max(cursor, door.along + door.width);
  }
  if (cursor < length - 0.08) spans.push({ a: at(cursor), b: at(length) });
  return spans;
}

function portalFor(model: HouseholdModel, stair: StairRun): StairPortal {
  const fromStory = storyOf(stair.story);
  const toStory = destinationStory(stair);
  const ends = stairEnds(stair);
  const foot = localToCity(model.cityAnchor, ends.foot);
  const land = localToCity(model.cityAnchor, ends.land);
  const position = localToCity(model.cityAnchor, stair.position);
  return {
    id: stair.id,
    fromStory,
    toStory,
    position,
    // (In the city, like its position: the house's own turn on the lane added to the stair's.)
    rotation: stair.rotation + model.cityAnchor.yaw,
    run: stair.run,
    width: stair.width,
    steps: Math.max(1, stair.steps),
    fromY: storySurfaceY(model, fromStory),
    toY: storySurfaceY(model, toStory),
    foot,
    land,
  };
}

/** 0 at the nosing of the first tread, 1 at the back of the last. The foot and landing sit outside that. */
export function treadAlong(stair: StairPortal, t: number): number {
  const reach = stair.run / 2 + 0.45;
  const total = reach * 2;
  const start = 0.45 / total;
  const end = 1 - start;
  if (t <= start) return 0;
  if (t >= end) return 1;
  return (t - start) / (end - start);
}

/** Top of the tread under `along`, flush with the upper floor on the last step. */
export function treadHeight(fromY: number, toY: number, steps: number, along: number): number {
  if (along <= 0) return fromY;
  if (along >= 1) return toY;
  const count = Math.max(1, steps);
  const index = Math.min(count - 1, Math.floor(along * count));
  return fromY + ((index + 1) * (toY - fromY)) / count;
}

/** City-space obstacles, floors, and stair landings for one shell. */
export function fieldFromModel(model: HouseholdModel): WalkField {
  const solids: SolidSpan[] = [];
  for (const wall of model.walls) {
    const doors = model.openings
      .filter((opening) => opening.wallId === wall.id && opening.kind === 'door')
      .map((opening) => ({ along: opening.along, width: opening.width }));
    for (const span of solidSpans(wall, doors)) {
      solids.push({
        story: storyOf(wall.story),
        a: localToCity(model.cityAnchor, span.a),
        b: localToCity(model.cityAnchor, span.b),
        thickness: wall.thickness,
      });
    }
  }
  // The adopted Ash House keeps its loft's furniture where the authored loft has it.
  if (model.adoptedStructureId === 'ash-house' && model.stairs.some((stair) => stair.id === ASH_STAIR.id)) solids.push(...ashLoftSolids());
  for (const stair of model.stairs) {
    const from = storyOf(stair.story);
    const to = destinationStory(stair);
    const upper = Math.max(from, to);
    if (!(model.floors ?? []).some((floor) => storyOf(floor.story) === upper)) continue;
    for (const rail of stairGuardRails(stair, to >= from)) {
      solids.push({
        story: upper,
        a: localToCity(model.cityAnchor, rail.a),
        b: localToCity(model.cityAnchor, rail.b),
        thickness: 0.06,
      });
    }
  }
  const floors: FloorPlate[] = [];
  for (const span of model.floors ?? []) {
    const story = storyOf(span.story);
    floors.push({
      story,
      polygon: floorPolygon(span).map((point) => localToCity(model.cityAnchor, point)),
      top: canonicalFloorY(story),
    });
  }
  const stories = new Set<number>();
  for (const wall of model.walls) stories.add(storyOf(wall.story));
  for (const story of stories) {
    // (Ground-story rooms too: their tiled floor stands the finished floor above the lot, and a person
    // in a built room stands on it, not on the lot under it.)
    for (const room of deriveRooms(model, story)) {
      floors.push({
        story,
        polygon: room.polygon.map((point) => localToCity(model.cityAnchor, point)),
        top: finishedFloorY(story, groundWallTop(model)),
      });
    }
  }
  return {
    omitStructureId: model.adoptedStructureId,
    solids,
    floors,
    stairs: model.stairs.map((stair) => portalFor(model, stair)),
    terrain: (model.terrain ?? []).map((patch) => ({
      id: patch.id,
      kind: patch.kind,
      x: patch.x,
      z: patch.z,
      radius: patch.radius,
      height: patch.height,
    })),
    addresses: (model.addresses ?? []).map((claim) => ({ id: claim.id, name: claim.name, x: claim.x, z: claim.z })),
    foundation: model.foundation?.height ?? 0,
  };
}

export function publishModel(model: HouseholdModel | null): void {
  const placed =
    model &&
    model.walls.length + (model.terrain?.length ?? 0) + (model.addresses?.length ?? 0) + (model.floors?.length ?? 0) + model.stairs.length > 0;
  setWalkField(placed && model ? fieldFromModel(model) : null);
}

function hitsSpan(span: SolidSpan, point: Vec2, radius: number): boolean {
  return distToSegment(span.a, span.b, point) <= span.thickness / 2 + radius;
}

export function onStair(point: Vec2, story: number): StairPortal | undefined {
  for (const stair of field.stairs) {
    if (stair.fromStory !== story && stair.toStory !== story) continue;
    const dx = point.x - stair.position.x;
    const dz = point.z - stair.position.z;
    const c = Math.cos(-stair.rotation);
    const s = Math.sin(-stair.rotation);
    const lx = dx * c + dz * s;
    const lz = -dx * s + dz * c;
    if (Math.abs(lx) <= stair.run / 2 + 0.2 && Math.abs(lz) <= stair.width / 2 + 0.15) return stair;
  }
  return undefined;
}

/** True when the city point cannot be stepped on at this story. */
export function liveBlocked(point: Vec2, story: number, radius = 0): boolean {
  if (story !== 0) {
    const plates = field.floors.filter((plate) => plate.story === story);
    const inside = plates.some((plate) => pointInPolygon(point, plate.polygon));
    const stair = onStair(point, story);
    if (!inside && !stair) return true;
  }
  for (const span of field.solids) {
    if (span.story !== story) continue;
    if (hitsSpan(span, point, radius)) return true;
  }
  return false;
}

export function terrainHeight(x: number, z: number): number {
  let height = 0;
  for (const patch of field.terrain) {
    const distance = Math.hypot(x - patch.x, z - patch.z);
    if (distance > patch.radius) continue;
    const edge = distance / patch.radius;
    if (patch.kind === 'terrace') {
      if (edge < 0.82) height += patch.height;
      else height += patch.height * ((1 - edge) / 0.18);
    } else {
      height += patch.height * Math.cos((edge * Math.PI) / 2);
    }
  }
  return height;
}

export function heightStepBlocked(from: Vec2, to: Vec2): boolean {
  return Math.abs(terrainHeight(to.x, to.z) - terrainHeight(from.x, from.z)) > STEP_HEIGHT;
}

export function foundationAt(x: number, z: number): number {
  if (field.foundation <= 0) return 0;
  const home = field.floors.find((plate) => plate.story === 1) ?? null;
  if (home && pointInPolygon({ x, z }, home.polygon)) return field.foundation;
  if (field.floors.some((plate) => plate.story === 0 && pointInPolygon({ x, z }, plate.polygon))) return field.foundation;
  for (const span of field.solids) {
    if (span.story !== 0) continue;
    if (hitsSpan(span, { x, z }, 1.4)) return field.foundation;
  }
  return 0;
}

function progress(stair: StairPortal, point: Vec2): number {
  const dx = stair.land.x - stair.foot.x;
  const dz = stair.land.z - stair.foot.z;
  const len2 = dx * dx + dz * dz || 1;
  return ((point.x - stair.foot.x) * dx + (point.z - stair.foot.z) * dz) / len2;
}

/**
 * Reaching the last tread, which is flush with the upper floor, changes story
 * in place. Walking back down past the top treads returns to the lower floor.
 */
export function applyStairStep(person: { x: number; z: number; story?: number }): void {
  const story = person.story ?? 0;
  const stair = onStair({ x: person.x, z: person.z }, story);
  if (!stair) return;
  const along = treadAlong(stair, progress(stair, person));
  const last = (Math.max(1, stair.steps) - 1) / Math.max(1, stair.steps);
  if (story === stair.fromStory && along >= last) person.story = stair.toStory;
  // Going down, the person is on the lower story's flight once below the top treads (a tread
  // short of where going up switches, so the two never flap), before the railing round the
  // hole in the upper floor, which stands on that floor, would be in their way.
  else if (story === stair.toStory && along <= last - 1.5 / Math.max(1, stair.steps)) person.story = stair.fromStory;
}

export function plateTopAt(x: number, z: number, story: number): number | undefined {
  for (const plate of field.floors) {
    if (plate.story !== story) continue;
    if (pointInPolygon({ x, z }, plate.polygon)) return plate.top;
  }
  return undefined;
}

/**
 * Height of the tread under the point. The flight starts on the lower finished
 * floor and the last tread is the upper finished floor, so neither end floats
 * or sinks into the slab. Heights are the tread tops, not a ramp between them.
 */
export function stairVisual(x: number, z: number, story: number): number | undefined {
  const stair = onStair({ x, z }, story);
  if (!stair) return undefined;
  const t = Math.max(0, Math.min(1, progress(stair, { x, z })));
  return treadHeight(stair.fromY, stair.toY, stair.steps, treadAlong(stair, t));
}

setWalkField(null);
