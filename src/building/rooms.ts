import { centroid, dist, distToSegment, lerp, polygonArea, projectT } from './geom.ts';
import type { FloorFinish, HouseholdModel, Vec2, WallSegment } from './model.ts';

export interface Room {
  /**
   * Stable across edits elsewhere in the house: it is made from the ids of the walls that bound
   * the room, so a room keeps its floor finish and its roof when another room is added or removed.
   */
  id: string;
  /**
   * The id this room had before ids were stable (`room-0`, `room-1-2`: its place in centroid
   * order). Only for reading saves written then; see `migrateRoomIds`.
   */
  legacyId?: string;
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
  /** Id of the model wall this piece was cut from. */
  source: string;
}

/** A piece of wall after splitting, with the id of the model wall it came from. */
type Piece = WallSegment & { source?: string };

function planarize(walls: readonly Piece[]): Piece[] {
  const points: Vec2[] = [];
  for (const wall of walls) points.push(wall.a, wall.b);
  const split: Piece[] = [];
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
      split.push({ ...wall, id: `${wall.id}~${i}`, source: wall.source ?? wall.id, a: from.p, b: to.p });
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
 * Which walls stand in one connected run (ends meeting, or an end on another wall), and whether
 * each run already closes a room by itself (a connected planar graph with a cycle has a face).
 */
function wallGraphs(walls: readonly WallSegment[]): { mayJoin: (left: string, right: string) => boolean } {
  const parent = new Map<string, string>();
  const find = (id: string): string => {
    let root = id;
    while (parent.get(root) !== root) root = parent.get(root) ?? root;
    let cursor = id;
    while (cursor !== root) {
      const up = parent.get(cursor) ?? root;
      parent.set(cursor, root);
      cursor = up;
    }
    return root;
  };
  for (const wall of walls) parent.set(wall.id, wall.id);
  const touches = (wall: WallSegment, point: Vec2) => distToSegment(wall.a, wall.b, point) <= 0.03;
  for (let i = 0; i < walls.length; i += 1) {
    const left = walls[i];
    if (!left) continue;
    for (let j = i + 1; j < walls.length; j += 1) {
      const right = walls[j];
      if (!right) continue;
      if (touches(left, right.a) || touches(left, right.b) || touches(right, left.a) || touches(right, left.b)) {
        parent.set(find(left.id), find(right.id));
      }
    }
  }
  // Cycle test per run on the split graph: a run with at least as many pieces as corners is closed.
  const pieces = planarize(walls);
  const corners = new Map<string, Set<string>>();
  const edges = new Map<string, number>();
  for (const piece of pieces) {
    const root = find(piece.source ?? piece.id);
    const set = corners.get(root) ?? new Set<string>();
    for (const point of [piece.a, piece.b]) set.add(`${Math.round(point.x * 1000)}:${Math.round(point.z * 1000)}`);
    corners.set(root, set);
    edges.set(root, (edges.get(root) ?? 0) + 1);
  }
  const closed = (root: string) => (edges.get(root) ?? 0) >= (corners.get(root)?.size ?? Infinity);
  return {
    mayJoin(left, right) {
      const a = find(left);
      const b = find(right);
      // A doorway joins two ends of one run. Two runs that each close a room already are two
      // buildings, and the gap between them is not a doorway.
      return a === b || !closed(a) || !closed(b);
    },
  };
}

/** Short, fixed hash of a string (FNV-1a), for ids. */
function hashId(text: string): string {
  let hash = 0x811c9dc5;
  for (let i = 0; i < text.length; i += 1) {
    hash ^= text.charCodeAt(i);
    hash = Math.imul(hash, 0x01000193) >>> 0;
  }
  return hash.toString(16).padStart(8, '0');
}

/**
 * Doorways left as gaps in a wall line (two full-height walls end to end on one line, a
 * doorway's width apart, as an adopted house's walls stand either side of each door and arch)
 * still bound the rooms either side of them: the span across the gap closes the room without
 * being a wall of its own.
 */
function doorwaySpans(walls: readonly WallSegment[]): Piece[] {
  const tall = walls.filter((wall) => wall.height >= 1.8);
  let graph: ReturnType<typeof wallGraphs> | undefined;
  const ends: { wall: WallSegment; at: Vec2; out: Vec2 }[] = [];
  for (const wall of tall) {
    const length = dist(wall.a, wall.b);
    if (length < 0.05) continue;
    const ux = (wall.b.x - wall.a.x) / length;
    const uz = (wall.b.z - wall.a.z) / length;
    ends.push({ wall, at: wall.a, out: { x: -ux, z: -uz } }, { wall, at: wall.b, out: { x: ux, z: uz } });
  }
  const spans: Piece[] = [];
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
      graph ??= wallGraphs(walls);
      if (!graph.mayJoin(end.wall.id, other.wall.id)) continue;
      if (!best || gap < best.gap) best = { at: other.at, gap, id: other.wall.id };
    }
    if (!best) continue;
    // A gap another wall already fills (a run split into pieces) is not a doorway.
    if (filled(walls, end.at, best.at)) continue;
    const key = [end.wall.id, best.id].sort().join('|');
    if (seen.has(key)) continue;
    seen.add(key);
    spans.push({ ...end.wall, id: `${end.wall.id}~door`, source: end.wall.id, a: end.at, b: best.at });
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
    const source = wall.source ?? wall.id;
    halves.push({
      from: a,
      to: b,
      angle: Math.atan2(bv.x - av.x, bv.z - av.z),
      twin: forward + 1,
      source,
    });
    halves.push({
      from: b,
      to: a,
      angle: Math.atan2(av.x - bv.x, av.z - bv.z),
      twin: forward,
      source,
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
  const rooms: (Room & { key: string })[] = [];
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
    if (area <= 0.4) continue;
    // The walls on the room's boundary. A wall poking into the room from one side has both of its
    // halves in this cycle and does not count, so it does not change the room's id.
    const inCycle = new Set(cycle);
    const bounding = new Set<string>();
    for (const edge of cycle) {
      const half = halves[edge];
      if (half && !inCycle.has(half.twin)) bounding.add(half.source);
    }
    const key = [...bounding].sort().join('|');
    rooms.push({ id: '', key, polygon, area, story });
  }

  rooms.sort((a, b) => centroid(a.polygon).z - centroid(b.polygon).z || centroid(a.polygon).x - centroid(b.polygon).x);
  const taken = new Set<string>();
  return rooms.map(({ key, ...room }, roomIndex) => {
    const base = story === 0 ? `room-h${hashId(key)}` : `room-${story}-h${hashId(`${story}|${key}`)}`;
    let id = base;
    for (let n = 2; taken.has(id); n += 1) id = `${base}-${n}`;
    taken.add(id);
    return {
      ...room,
      id,
      legacyId: story === 0 ? `room-${roomIndex}` : `room-${story}-${roomIndex}`,
    };
  });
}

const LEGACY_ROOM_ID = /^room-\d+(-\d+)?$/;

/**
 * Saves written before room ids were stable key floor finishes and auto roofs by a room's place in
 * centroid order (`room-0`). Move each to the room that held that place, as the save left it.
 * Changes `model` in place; true when anything moved. Call it before the first edit after a load.
 */
export function migrateRoomIds(model: HouseholdModel): boolean {
  const finishes = model.floorFinishes ?? {};
  const legacyFinish = Object.keys(finishes).some((key) => LEGACY_ROOM_ID.test(key));
  const legacyRoof = (model.roofs ?? []).some((roof) => roof.roomId !== undefined && LEGACY_ROOM_ID.test(roof.roomId));
  if (!legacyFinish && !legacyRoof) return false;
  const byLegacy = new Map<string, string>();
  for (const story of storiesOf(model)) {
    for (const room of deriveRooms(model, story)) if (room.legacyId) byLegacy.set(room.legacyId, room.id);
  }
  let moved = false;
  for (const key of Object.keys(finishes)) {
    if (!LEGACY_ROOM_ID.test(key)) continue;
    const stable = byLegacy.get(key);
    const finish = finishes[key];
    delete finishes[key];
    moved = true;
    if (stable && finish && finishes[stable] === undefined) finishes[stable] = finish;
  }
  for (const roof of model.roofs ?? []) {
    if (roof.roomId === undefined || !LEGACY_ROOM_ID.test(roof.roomId)) continue;
    const stable = byLegacy.get(roof.roomId);
    if (!stable) continue;
    roof.roomId = stable;
    moved = true;
  }
  return moved;
}

/** A room's floor finish, read under its stable id, or under its old id in an unmigrated save. */
export function roomFinish(model: HouseholdModel, room: Room): FloorFinish | undefined {
  return model.floorFinishes[room.id] ?? (room.legacyId ? model.floorFinishes[room.legacyId] : undefined);
}

/** Every story that has walls, ground included when the shell is empty. */
export function storiesOf(model: HouseholdModel): number[] {
  const stories = new Set<number>([0]);
  for (const wall of model.walls) stories.add(wall.story ?? 0);
  return [...stories].sort((a, b) => a - b);
}

export function roomById(model: HouseholdModel, roomId: string): Room | undefined {
  for (const story of storiesOf(model)) {
    const rooms = deriveRooms(model, story);
    const found = rooms.find((room) => room.id === roomId) ?? rooms.find((room) => room.legacyId === roomId);
    if (found) return found;
  }
  return undefined;
}
