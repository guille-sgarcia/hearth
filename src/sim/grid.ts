import { heightStepBlocked, liveBlocked, omittedStructure } from "../building/occupy.ts";
import { BOUNDS, CELL, circleBlocked, LAMPS, pointBlocked, pointBlockedExcept, PROP_TEMPLATES, SHRUBS, TREES, WALLS } from "./layout";

/**
 * Standing reach of the figure, from the root to the chest and the arms.
 * Wide enough that the body stops on the room side of the plaster,
 * narrow enough to pass Ash House doorways.
 */
export const BODY_RADIUS = 0.42;

const COLS = Math.round((BOUNDS.maxX - BOUNDS.minX) / CELL);
const ROWS = Math.round((BOUNDS.maxZ - BOUNDS.minZ) / CELL);

function index(ix: number, iz: number): number {
  return iz * COLS + ix;
}

function inside(ix: number, iz: number): boolean {
  return ix >= 0 && iz >= 0 && ix < COLS && iz < ROWS;
}

function rectHits(x0: number, z0: number, x1: number, z1: number, cx: number, cz: number, sx: number, sz: number): boolean {
  const wx0 = cx - sx / 2;
  const wx1 = cx + sx / 2;
  const wz0 = cz - sz / 2;
  const wz1 = cz + sz / 2;
  return x0 < wx1 && x1 > wx0 && z0 < wz1 && z1 > wz0;
}

function buildGrid(): Uint8Array {
  const grid = new Uint8Array(COLS * ROWS);
  for (let iz = 0; iz < ROWS; iz++) {
    for (let ix = 0; ix < COLS; ix++) {
      const x0 = BOUNDS.minX + ix * CELL;
      const z0 = BOUNDS.minZ + iz * CELL;
      const x1 = x0 + CELL;
      const z1 = z0 + CELL;
      let blocked = false;
      for (const w of WALLS) {
        if (rectHits(x0, z0, x1, z1, w.x, w.z, w.sx, w.sz)) {
          blocked = true;
          break;
        }
      }
      if (!blocked) {
        for (const p of PROP_TEMPLATES) {
          if (!p.block || (p.story ?? 0) !== 0) continue;
          if (rectHits(x0, z0, x1, z1, p.x, p.z, p.block.sx, p.block.sz)) {
            blocked = true;
            break;
          }
        }
      }
      if (!blocked) {
        for (const tree of TREES) {
          if (rectHits(x0, z0, x1, z1, tree.x, tree.z, 0.64, 0.64)) {
            blocked = true;
            break;
          }
        }
      }
      if (!blocked) {
        for (const shrub of SHRUBS) {
          if (rectHits(x0, z0, x1, z1, shrub.x, shrub.z, 0.24, 0.24)) {
            blocked = true;
            break;
          }
        }
      }
      if (!blocked) {
        for (const lamp of LAMPS) {
          if (rectHits(x0, z0, x1, z1, lamp.x, lamp.z, 0.36, 0.36)) {
            blocked = true;
            break;
          }
        }
      }
      grid[index(ix, iz)] = blocked ? 1 : 0;
    }
  }
  return grid;
}

const GRID = buildGrid();

export function cellOf(x: number, z: number): { ix: number; iz: number } {
  return {
    ix: Math.floor((x - BOUNDS.minX) / CELL),
    iz: Math.floor((z - BOUNDS.minZ) / CELL),
  };
}

export function cellCenter(ix: number, iz: number): { x: number; z: number } {
  return {
    x: BOUNDS.minX + (ix + 0.5) * CELL,
    z: BOUNDS.minZ + (iz + 0.5) * CELL,
  };
}

export function cellBlocked(ix: number, iz: number, story = 0): boolean {
  if (!inside(ix, iz)) return true;
  const center = cellCenter(ix, iz);
  if (liveBlocked(center, story)) return true;
  if (story !== 0) return false;
  const omit = omittedStructure();
  if (omit) return pointBlockedExcept(center.x, center.z, omit);
  return GRID[index(ix, iz)] === 1;
}

function nearestFree(ix: number, iz: number, story = 0): { ix: number; iz: number } | null {
  if (!cellBlocked(ix, iz, story)) return { ix, iz };
  for (let r = 1; r <= 6; r++) {
    for (let dz = -r; dz <= r; dz++) {
      for (let dx = -r; dx <= r; dx++) {
        if (Math.max(Math.abs(dx), Math.abs(dz)) !== r) continue;
        if (!cellBlocked(ix + dx, iz + dz, story)) return { ix: ix + dx, iz: iz + dz };
      }
    }
  }
  return null;
}

/** A cell where a body only just fits (a door, a gap between two pieces) costs this many steps. */
const TIGHT_COST = 5;
/** A cell a body does not fit at all (the grid's cells are smaller than a body) costs this many. */
const PINCH_COST = 40;
/** Squeezing past: the walk slides a body this close to a jamb and no closer. */
export const PINCH_RADIUS = 0.3;

/** Static clearance per ground cell, measured when first asked: 0 open, 1 tight, 2 pinched, 255 not yet. */
let roomCache = new Uint8Array(COLS * ROWS).fill(255);
let roomOmit: string | null = null;

/**
 * How much room a body has at a cell's centre: 0 room to spare, 1 only just fits, 2 does not
 * fit (a gap between two pieces narrower than a body). Paths keep to roomy cells and squeeze
 * through a tight one only where there is no way round, as through a doorway.
 */
export function cellRoom(ix: number, iz: number, story = 0): number {
  const center = cellCenter(ix, iz);
  let room = 0;
  if (story === 0) {
    const omit = omittedStructure();
    if (omit !== roomOmit) {
      roomCache = new Uint8Array(COLS * ROWS).fill(255);
      roomOmit = omit;
    }
    const at = index(ix, iz);
    let cached = roomCache[at];
    if (cached === 255) {
      cached = !circleBlocked(center.x, center.z, BODY_RADIUS + 0.02, omit) ? 0 : !circleBlocked(center.x, center.z, PINCH_RADIUS, omit) ? 1 : 2;
      roomCache[at] = cached;
    }
    room = cached;
  }
  if (room < 2 && liveBlocked(center, story, room === 0 ? BODY_RADIUS + 0.02 : PINCH_RADIUS)) {
    room = liveBlocked(center, story, PINCH_RADIUS) ? 2 : 1;
  }
  return room;
}

const DIRS = [
  [1, 0],
  [-1, 0],
  [0, 1],
  [0, -1],
];

/** A standing body a path keeps clear of: its centre and the centre-to-centre gap to keep. */
export type Avoid = { x: number; z: number; r: number };

/**
 * The exact end of a walk is solid on its own story. The ground's baked footprints say nothing
 * about an upper floor, whose solids are the live walk field's.
 */
function endBlocked(x: number, z: number, story: number): boolean {
  return story === 0 ? pointBlocked(x, z) : liveBlocked({ x, z }, story, 0);
}

/**
 * A grid path from one point to another on a story. `avoid` names bodies standing in the way
 * (people seated, waiting or walking towards the walker): cells whose centre falls inside one are
 * treated as blocked, so the path goes round them where there is room.
 */
export function findPath(
  x0: number,
  z0: number,
  x1: number,
  z1: number,
  story = 0,
  avoid: readonly Avoid[] = [],
): { x: number; z: number; story?: number }[] | null {
  const startCell = cellOf(x0, z0);
  const goalCell = cellOf(x1, z1);
  const start = nearestFree(startCell.ix, startCell.iz, story);
  const goal = nearestFree(goalCell.ix, goalCell.iz, story);
  if (!start || !goal) return null;
  if (start.ix === goal.ix && start.iz === goal.iz) {
    return endBlocked(x1, z1, story) ? [cellCenter(goal.ix, goal.iz)] : [{ x: x1, z: z1 }];
  }

  const startI = index(start.ix, start.iz);
  const goalI = index(goal.ix, goal.iz);
  const open: number[] = [startI];
  const came = new Int32Array(GRID.length).fill(-1);
  const gScore = new Float32Array(GRID.length).fill(Infinity);
  gScore[startI] = 0;
  const closed = new Uint8Array(GRID.length);

  let expansions = 0;
  while (open.length > 0 && expansions < 20000) {
    expansions++;
    let bestAt = 0;
    let bestF = Infinity;
    for (let i = 0; i < open.length; i++) {
      const id = open[i];
      const ix = id % COLS;
      const iz = (id / COLS) | 0;
      const h = Math.abs(ix - goal.ix) + Math.abs(iz - goal.iz);
      const f = gScore[id] + h;
      if (f < bestF) {
        bestF = f;
        bestAt = i;
      }
    }
    const current = open.splice(bestAt, 1)[0];
    if (current === goalI) break;
    if (closed[current]) continue;
    closed[current] = 1;
    const cx = current % COLS;
    const cz = (current / COLS) | 0;
    for (const [dx, dz] of DIRS) {
      const nx = cx + dx;
      const nz = cz + dz;
      if (cellBlocked(nx, nz, story)) continue;
      if (story === 0 && heightStepBlocked(cellCenter(cx, cz), cellCenter(nx, nz))) continue;
      const nid = index(nx, nz);
      if (avoid.length > 0 && nid !== goalI) {
        const c = cellCenter(nx, nz);
        if (avoid.some((body) => (c.x - body.x) ** 2 + (c.z - body.z) ** 2 < body.r * body.r)) continue;
      }
      const room = cellRoom(nx, nz, story);
      const tentative = gScore[current] + 1 + (room === 1 ? TIGHT_COST : room === 2 ? PINCH_COST : 0);
      if (tentative < gScore[nid]) {
        came[nid] = current;
        gScore[nid] = tentative;
        if (!open.includes(nid)) open.push(nid);
      }
    }
  }

  if (came[goalI] === -1 && startI !== goalI) return null;
  const points: { x: number; z: number }[] = [];
  let cursor = goalI;
  const guard = new Set<number>();
  while (cursor !== startI && !guard.has(cursor)) {
    guard.add(cursor);
    const ix = cursor % COLS;
    const iz = (cursor / COLS) | 0;
    points.push(cellCenter(ix, iz));
    cursor = came[cursor];
    if (cursor < 0) return null;
  }
  points.reverse();
  if (!endBlocked(x1, z1, story)) points.push({ x: x1, z: z1 });
  return points;
}

export function bodyBlocked(x: number, z: number, radius = BODY_RADIUS, story = 0): boolean {
  if (liveBlocked({ x, z }, story, radius)) return true;
  if (story !== 0) return false;
  return circleBlocked(x, z, radius, omittedStructure());
}
