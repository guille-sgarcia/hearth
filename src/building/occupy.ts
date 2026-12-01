import { dist, distToSegment, localToCity, pointInPolygon } from './geom.ts';
import type { HouseholdModel, StairRun, Vec2, WallSegment } from './model.ts';
import { deriveRooms } from './rooms.ts';
import { destinationStory, storyOf, STORY_HEIGHT } from './stories.ts';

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
}

export interface StairPortal {
  id: string;
  fromStory: number;
  toStory: number;
  position: Vec2;
  rotation: number;
  run: number;
  width: number;
  /** How many level treads the flight draws. */
  treads: number;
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

export function setWalkField(next: WalkField | null): void {
  field = next ?? EMPTY;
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
  const yaw = stair.rotation;
  const reach = stair.run / 2 + 0.45;
  const foot = localToCity(model.cityAnchor, yawPoint(stair.position, yaw, -reach, 0));
  const land = localToCity(model.cityAnchor, yawPoint(stair.position, yaw, reach, 0));
  const position = localToCity(model.cityAnchor, stair.position);
  return {
    id: stair.id,
    fromStory,
    toStory: destinationStory(stair),
    position,
    rotation: yaw,
    run: stair.run,
    width: stair.width,
    treads: FLIGHT_TREADS,
    foot,
    land,
  };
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
  const floors: FloorPlate[] = [];
  const stories = new Set<number>();
  for (const wall of model.walls) stories.add(storyOf(wall.story));
  for (const story of stories) {
    if (story === 0) continue;
    for (const room of deriveRooms(model, story)) {
      floors.push({
        story,
        polygon: room.polygon.map((point) => localToCity(model.cityAnchor, point)),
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
  setWalkField(model && model.walls.length + (model.terrain?.length ?? 0) + (model.addresses?.length ?? 0) > 0 ? fieldFromModel(model) : null);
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
  for (const span of field.solids) {
    if (span.story !== 0) continue;
    if (hitsSpan(span, { x, z }, 1.4)) return field.foundation;
  }
  return 0;
}

/**
 * Standing in the top of a run changes story and steps onto the landing.
 * The landing sits just past the footprint so the climb does not repeat.
 */
export function applyStairStep(person: { x: number; z: number; story?: number }): void {
  const story = person.story ?? 0;
  const stair = onStair({ x: person.x, z: person.z }, story);
  if (!stair || stair.fromStory !== story) return;
  const dx = stair.land.x - stair.foot.x;
  const dz = stair.land.z - stair.foot.z;
  const len2 = dx * dx + dz * dz || 1;
  const t = ((person.x - stair.foot.x) * dx + (person.z - stair.foot.z) * dz) / len2;
  if (t < 0.84) return;
  person.story = stair.toStory;
  person.x = stair.land.x;
  person.z = stair.land.z;
}

/**
 * Height of the tread under the point. The flight starts on the lower finished
 * floor and the last tread is the upper finished floor, so neither end floats
 * or sinks into the slab. Heights are the tread tops, not a ramp between them.
 */
export function stairVisual(x: number, z: number, story: number): number | undefined {
  const stair = onStair({ x, z }, story);
  if (!stair) return undefined;
  const dx = stair.land.x - stair.foot.x;
  const dz = stair.land.z - stair.foot.z;
  const span = Math.hypot(dx, dz) || 1;
  const along = ((x - stair.foot.x) * dx + (z - stair.foot.z) * dz) / span;
  const into = along - (span - stair.run) / 2;
  const fromY = field.foundation + stair.fromStory * STORY_HEIGHT + FLOOR_FINISH;
  const toY = field.foundation + stair.toStory * STORY_HEIGHT + FLOOR_FINISH;
  if (into <= 0) return fromY;
  if (into >= stair.run) return toY;
  const index = Math.min(stair.treads - 1, Math.floor((into / stair.run) * stair.treads));
  return fromY + ((index + 1) / stair.treads) * (toY - fromY);
}
