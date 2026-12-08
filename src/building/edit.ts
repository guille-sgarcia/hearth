import { wallFrame } from './geom.ts';
import type { Exterior, FloorFinish, FloorSpan, HouseholdModel, Opening, RoofSpan, StairRun, Vec2 } from './model.ts';
import { pointInPolygon } from './geom.ts';
import { deriveRooms, type Room } from './rooms.ts';
import { floorPolygon, storyOf } from './stories.ts';

export const BUILD_GRID = 0.25;
export const FLOOR_CYCLE: readonly FloorFinish[] = ['oak', 'tile', 'painted', 'brick'];
export const EXTERIOR_CYCLE: readonly Exterior[] = ['clapboard', 'stone', 'timber', 'brick'];

export interface Ray {
  origin: { x: number; y: number; z: number };
  direction: { x: number; y: number; z: number };
}

export interface WallHit {
  wallId: string;
  along: number;
  y: number;
  t: number;
}

export function snap(point: Vec2, grid = BUILD_GRID): Vec2 {
  return {
    x: Math.round(point.x / grid) * grid,
    z: Math.round(point.z / grid) * grid,
  };
}

/** Ground hit in household-local meters. Direction does not need to be unit length. */
export function rayOnFloor(ray: Ray): Vec2 | undefined {
  if (Math.abs(ray.direction.y) < 1e-8) return undefined;
  const t = -ray.origin.y / ray.direction.y;
  if (t < 0) return undefined;
  return {
    x: ray.origin.x + ray.direction.x * t,
    z: ray.origin.z + ray.direction.z * t,
  };
}

export function hitWall(model: HouseholdModel, ray: Ray, story?: number): WallHit | undefined {
  let best: WallHit | undefined;
  for (const wall of model.walls) {
    if (story !== undefined && storyOf(wall.story) !== story) continue;
    const frame = wallFrame(wall.a, wall.b);
    if (!frame) continue;
    const nx = -frame.uz;
    const nz = frame.ux;
    const denom = ray.direction.x * nx + ray.direction.z * nz;
    if (Math.abs(denom) < 1e-6) continue;
    const t = ((wall.a.x - ray.origin.x) * nx + (wall.a.z - ray.origin.z) * nz) / denom;
    if (t < 0.02) continue;
    const x = ray.origin.x + ray.direction.x * t;
    const y = ray.origin.y + ray.direction.y * t;
    const z = ray.origin.z + ray.direction.z * t;
    const along = (x - wall.a.x) * frame.ux + (z - wall.a.z) * frame.uz;
    if (along < -0.08 || along > frame.length + 0.08) continue;
    if (y < -0.05 || y > wall.height + 0.05) continue;
    if (!best || t < best.t) best = { wallId: wall.id, along, y, t };
  }
  return best;
}

export function openingAt(model: HouseholdModel, wallId: string, along: number): Opening | undefined {
  return model.openings.find(
    (opening) => opening.wallId === wallId && along >= opening.along - 0.02 && along <= opening.along + opening.width + 0.02,
  );
}

export function roomAt(model: HouseholdModel, point: Vec2): Room | undefined {
  return deriveRooms(model).find((room) => pointInPolygon(point, room.polygon));
}

function inFootprint(point: Vec2, position: Vec2, rotation: number, width: number, depth: number): boolean {
  const dx = point.x - position.x;
  const dz = point.z - position.z;
  const c = Math.cos(-rotation);
  const s = Math.sin(-rotation);
  const lx = dx * c + dz * s;
  const lz = -dx * s + dz * c;
  return Math.abs(lx) <= width / 2 && Math.abs(lz) <= depth / 2;
}

export function furnitureAt(model: HouseholdModel, point: Vec2) {
  return model.furniture.find((piece) =>
    inFootprint(point, piece.position, piece.rotation, piece.footprint.width, piece.footprint.depth),
  );
}

/** The player-placed floor under a point on this story. */
export function floorAt(model: HouseholdModel, point: Vec2, story = 0): FloorSpan | undefined {
  return (model.floors ?? []).find((span) => storyOf(span.story) === story && pointInPolygon(point, floorPolygon(span)));
}

export function stairAt(model: HouseholdModel, point: Vec2): StairRun | undefined {
  return model.stairs.find((stair) => inFootprint(point, stair.position, stair.rotation, stair.run, stair.width));
}

export function cycleFinish(current: FloorFinish | undefined): FloorFinish {
  const index = FLOOR_CYCLE.indexOf(current ?? 'oak');
  return FLOOR_CYCLE[(index + 1) % FLOOR_CYCLE.length] ?? 'oak';
}

export function otherExterior(current: Exterior | undefined): Exterior {
  return current === 'stone' ? 'clapboard' : 'stone';
}

export function nextExterior(current: Exterior | undefined): Exterior {
  const index = EXTERIOR_CYCLE.indexOf(current ?? 'clapboard');
  return EXTERIOR_CYCLE[(index + 1) % EXTERIOR_CYCLE.length] ?? 'clapboard';
}

/** Distance from a floor point to the ridge segment. */
export function ridgeDistance(roof: RoofSpan, point: Vec2): number {
  const dx = roof.b.x - roof.a.x;
  const dz = roof.b.z - roof.a.z;
  const len2 = dx * dx + dz * dz || 1;
  const t = Math.max(0, Math.min(1, ((point.x - roof.a.x) * dx + (point.z - roof.a.z) * dz) / len2));
  return Math.hypot(point.x - (roof.a.x + dx * t), point.z - (roof.a.z + dz * t));
}

export function roofAt(model: HouseholdModel, point: Vec2): RoofSpan | undefined {
  let best: RoofSpan | undefined;
  let bestDistance = Infinity;
  for (const roof of model.roofs ?? []) {
    const dx = roof.b.x - roof.a.x;
    const dz = roof.b.z - roof.a.z;
    const len2 = dx * dx + dz * dz || 1;
    const t = ((point.x - roof.a.x) * dx + (point.z - roof.a.z) * dz) / len2;
    if (t < -0.08 || t > 1.08) continue;
    const distance = ridgeDistance(roof, point);
    if (distance > roof.depth / 2 + 0.15) continue;
    if (distance < bestDistance) {
      best = roof;
      bestDistance = distance;
    }
  }
  return best;
}
