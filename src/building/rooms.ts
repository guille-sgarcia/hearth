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

/** The widest gap in a run of wall that still reads as a doorway (not an open side). */
const DOORWAY_MAX = 2.4;

/** True when some wall lies along the segment a-b and covers part of it. */
function filled(walls: readonly WallSegment[], a: Vec2, b: Vec2): boolean {
  const length = dist(a, b);
  if (length < 1e-6) return true;
  const ux = (b.x - a.x) / length;
  const uz = (b.z - a.z) / length;
  for (const wall of walls) {
    const off = (p: Vec2) => Math.abs((p.x - a.x) * uz - (p.z - a.z) * ux);
    if (off(wall.a) > 0.03 || off(wall.b) > 0.03) continue;
    const ta = (wall.a.x - a.x) * ux + (wall.a.z - a.z) * uz;
    const tb = (wall.b.x - a.x) * ux + (wall.b.z - a.z) * uz;
    const overlap = Math.min(length, Math.max(ta, tb)) - Math.max(0, Math.min(ta, tb));
    if (overlap > 0.05) return true;
  }
  return false;
}

/**
 * Doorways left as gaps in a wall line (two full-height walls end to end on one line, a
 * doorway's width apart, as an adopted house's walls stand either side of each door and arch)
 * still bound the rooms either side of them: the span across the gap closes the room without
 * being a wall of its own.
 */
function doorwaySpans(walls: readonly WallSegment[]): WallSegment[] {
  const tall = walls.filter((wall) => wall.height >= 1.8);
  const ends: { wall: WallSegment; at: Vec2; out: Vec2 }[] = [];
  for (const wall of tall) {
    const length = dist(wall.a, wall.b);
    if (length < 0.05) continue;
    const ux = (wall.b.x - wall.a.x) / length;
    const uz = (wall.b.z - wall.a.z) / length;
    ends.push({ wall, at: wall.a, out: { x: -ux, z: -uz } }, { wall, at: wall.b, out: { x: ux, z: uz } });
  }
  const spans: WallSegment[] = [];
  const seen = new Set<string>();
  for (const end of ends) {
    let best: { at: Vec2; gap: number; id: string } | null = null;
    for (const other of ends) {
      if (other.wall === end.wall) continue;
      // Facing each other across the gap, on the same line.
      if (end.out.x * other.out.x + end.out.z * other.out.z > -0.999) continue;
      const dx = other.at.x - end.at.x;
      const dz = other.at.z - end.at.z;
      const gap = dx * end.out.x + dz * end.out.z;
      if (gap < 0.5 || gap > DOORWAY_MAX) continue;
      if (Math.abs(dx * end.out.z - dz * end.out.x) > 0.03) continue;
      if (!best || gap < best.gap) best = { at: other.at, gap, id: other.wall.id };
    }
    if (!best) continue;
    // A gap another wall already fills (a run split into pieces) is not a doorway.
    if (filled(walls, end.at, best.at)) continue;
    const key = [end.wall.id, best.id].sort().join('|');
    if (seen.has(key)) continue;
    seen.add(key);
    spans.push({ ...end.wall, id: `${end.wall.id}~door`, a: end.at, b: best.at });
  }
  return spans;
}

/**
 * Closed faces of the freeform wall graph. Interior rooms are the
 * counter-clockwise cycles. The unbounded exterior is discarded.
 * A wall that ends on another wall splits that wall, so T-junctions count.
 */
export function deriveRooms(model: HouseholdModel, story = 0): Room[] {
  const walls = model.walls.filter((wall) => (wall.story ?? 0) === story);
  const pieces = planarize([...walls, ...doorwaySpans(walls)]);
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
