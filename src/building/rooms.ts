import { centroid, dist, distToSegment, lerp, polygonArea, projectT } from './geom.ts';
import type { HouseholdModel, Vec2, WallSegment } from './model.ts';

export interface Room {
  id: string;
  polygon: Vec2[];
  area: number;
  /** Missing on older callers. Derived rooms always set it. */
  story: number;
}

interface HalfEdge {
  from: number;
  to: number;
  angle: number;
  twin: number;
}

function planarize(walls: readonly WallSegment[]): WallSegment[] {
  const points: Vec2[] = [];
  for (const wall of walls) points.push(wall.a, wall.b);
  const split: WallSegment[] = [];
  for (const wall of walls) {
    const cuts: { t: number; p: Vec2 }[] = [
      { t: 0, p: wall.a },
      { t: 1, p: wall.b },
    ];
    for (const point of points) {
      const t = projectT(wall.a, wall.b, point);
      if (t <= 0.002 || t >= 0.998) continue;
      if (distToSegment(wall.a, wall.b, point) > 0.03) continue;
      cuts.push({ t, p: lerp(wall.a, wall.b, t) });
    }
    cuts.sort((left, right) => left.t - right.t);
    const kept: { t: number; p: Vec2 }[] = [];
    for (const cut of cuts) {
      const prev = kept[kept.length - 1];
      if (!prev || cut.t - prev.t > 0.002) kept.push(cut);
    }
    for (let i = 0; i < kept.length - 1; i += 1) {
      const from = kept[i];
      const to = kept[i + 1];
      if (!from || !to) continue;
      if (dist(from.p, to.p) <= 0.02) continue;
      split.push({ ...wall, id: `${wall.id}~${i}`, a: from.p, b: to.p });
    }
  }
  return split;
}

/**
 * Closed faces of the freeform wall graph. Interior rooms are the
 * counter-clockwise cycles. The unbounded exterior is discarded.
 * A wall that ends on another wall splits that wall, so T-junctions count.
 */
export function deriveRooms(model: HouseholdModel, story = 0): Room[] {
  const pieces = planarize(model.walls.filter((wall) => (wall.story ?? 0) === story));
  const vertices: Vec2[] = [];
  const index = new Map<string, number>();
  const vid = (point: Vec2) => {
    const key = `${Math.round(point.x * 1000)}:${Math.round(point.z * 1000)}`;
    const found = index.get(key);
    if (found !== undefined) return found;
    const id = vertices.length;
    vertices.push(point);
    index.set(key, id);
    return id;
  };

  const halves: HalfEdge[] = [];
  for (const wall of pieces) {
    const a = vid(wall.a);
    const b = vid(wall.b);
    if (a === b) continue;
    const av = vertices[a];
    const bv = vertices[b];
    if (!av || !bv) continue;
    const forward = halves.length;
    halves.push({
      from: a,
      to: b,
      angle: Math.atan2(bv.x - av.x, bv.z - av.z),
      twin: forward + 1,
    });
    halves.push({
      from: b,
      to: a,
      angle: Math.atan2(av.x - bv.x, av.z - bv.z),
      twin: forward,
    });
  }

  const outgoing: number[][] = vertices.map(() => []);
  halves.forEach((half, edge) => {
    outgoing[half.from]?.push(edge);
  });
  for (const list of outgoing) {
    list.sort((i, j) => (halves[i]?.angle ?? 0) - (halves[j]?.angle ?? 0));
  }

  const nextOf = (edge: number) => {
    const half = halves[edge];
    if (!half) return undefined;
    const options = outgoing[half.to];
    if (!options || options.length === 0) return undefined;
    const twinAt = options.indexOf(half.twin);
    if (twinAt < 0) return undefined;
    return options[(twinAt + 1) % options.length];
  };

  const used = new Array<boolean>(halves.length).fill(false);
  const rooms: Room[] = [];
  for (let start = 0; start < halves.length; start += 1) {
    if (used[start]) continue;
    const cycle: number[] = [];
    let cursor = start;
    let closed = false;
    for (let guard = 0; guard < halves.length + 2; guard += 1) {
      if (used[cursor]) break;
      used[cursor] = true;
      cycle.push(cursor);
      const next = nextOf(cursor);
      if (next === undefined) break;
      if (next === start) {
        closed = true;
        break;
      }
      cursor = next;
    }
    if (!closed || cycle.length < 3) continue;
    const polygon: Vec2[] = [];
    for (const edge of cycle) {
      const point = vertices[halves[edge]?.from ?? -1];
      if (!point) continue;
      const prev = polygon[polygon.length - 1];
      if (prev && dist(prev, point) < 1e-6) continue;
      polygon.push({ x: point.x, z: point.z });
    }
    const area = polygonArea(polygon);
    if (area > 0.4) rooms.push({ id: `room-${rooms.length}`, polygon, area, story });
  }

  rooms.sort((a, b) => centroid(a.polygon).z - centroid(b.polygon).z || centroid(a.polygon).x - centroid(b.polygon).x);
  return rooms.map((room, roomIndex) => ({
    ...room,
    id: story === 0 ? `room-${roomIndex}` : `room-${story}-${roomIndex}`,
  }));
}

/** Every story that has walls, ground included when the shell is empty. */
export function storiesOf(model: HouseholdModel): number[] {
  const stories = new Set<number>([0]);
  for (const wall of model.walls) stories.add(wall.story ?? 0);
  return [...stories].sort((a, b) => a - b);
}

export function roomById(model: HouseholdModel, roomId: string): Room | undefined {
  for (const story of storiesOf(model)) {
    const found = deriveRooms(model, story).find((room) => room.id === roomId);
    if (found) return found;
  }
  return undefined;
}
