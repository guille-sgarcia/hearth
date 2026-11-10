import { cityToLocal, wallFrame } from './geom.ts';
import type { HouseholdModel, Opening, StairRun, Vec2, WallSegment } from './model.ts';

function blockedByWall(wall: WallSegment, openings: readonly Opening[], point: Vec2, radius: number): boolean {
  const frame = wallFrame(wall.a, wall.b);
  if (!frame) return false;
  const along = (point.x - wall.a.x) * frame.ux + (point.z - wall.a.z) * frame.uz;
  const across = (point.x - wall.a.x) * -frame.uz + (point.z - wall.a.z) * frame.ux;
  if (along < -radius || along > frame.length + radius) return false;
  if (Math.abs(across) > wall.thickness / 2 + radius) return false;
  for (const opening of openings) {
    if (opening.wallId !== wall.id || opening.kind !== 'door') continue;
    if (along > opening.along + radius && along < opening.along + opening.width - radius) return false;
  }
  return true;
}

function blockedByStair(stair: StairRun, point: Vec2, radius: number): boolean {
  const dx = point.x - stair.position.x;
  const dz = point.z - stair.position.z;
  const c = Math.cos(-stair.rotation);
  const s = Math.sin(-stair.rotation);
  const lx = dx * c + dz * s;
  const lz = -dx * s + dz * c;
  return Math.abs(lx) <= stair.run / 2 + radius && Math.abs(lz) <= stair.width / 2 + radius;
}

/** True when a city-space point intersects a wall or a stair. Door gaps stay walkable. Windows do not. */
export function pointBlockedInCity(model: HouseholdModel, point: Vec2, radius: number): boolean {
  const local = cityToLocal(model.cityAnchor, point);
  for (const wall of model.walls) {
    if (blockedByWall(wall, model.openings, local, radius)) return true;
  }
  for (const stair of model.stairs) {
    if (blockedByStair(stair, local, radius)) return true;
  }
  return false;
}

/**
 * Slide a walker across the city plane. The house is an obstacle in that plane,
 * not a volume the walker enters through a load.
 */
export function slideInCity(model: HouseholdModel, pos: Vec2, delta: Vec2, radius: number): Vec2 {
  const distance = Math.hypot(delta.x, delta.z);
  const steps = Math.max(1, Math.ceil(distance / 0.08));
  const sx = delta.x / steps;
  const sz = delta.z / steps;
  let x = pos.x;
  let z = pos.z;
  for (let i = 0; i < steps; i += 1) {
    const nx = x + sx;
    const nz = z + sz;
    if (!pointBlockedInCity(model, { x: nx, z: nz }, radius)) {
      x = nx;
      z = nz;
      continue;
    }
    if (!pointBlockedInCity(model, { x: nx, z }, radius)) x = nx;
    else if (!pointBlockedInCity(model, { x, z: nz }, radius)) z = nz;
  }
  return { x, z };
}
