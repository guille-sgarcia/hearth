import { BOUNDS, CELL, LAMPS, pointBlocked, PROP_TEMPLATES, TREES, WALLS } from "./layout";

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
          if (!p.block) continue;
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

export function cellBlocked(ix: number, iz: number): boolean {
  if (!inside(ix, iz)) return true;
  return GRID[index(ix, iz)] === 1;
}

function nearestFree(ix: number, iz: number): { ix: number; iz: number } | null {
  if (!cellBlocked(ix, iz)) return { ix, iz };
  for (let r = 1; r <= 6; r++) {
    for (let dz = -r; dz <= r; dz++) {
      for (let dx = -r; dx <= r; dx++) {
        if (Math.max(Math.abs(dx), Math.abs(dz)) !== r) continue;
        if (!cellBlocked(ix + dx, iz + dz)) return { ix: ix + dx, iz: iz + dz };
      }
    }
  }
  return null;
}

const DIRS = [
  [1, 0],
  [-1, 0],
  [0, 1],
  [0, -1],
];

export function findPath(x0: number, z0: number, x1: number, z1: number): { x: number; z: number }[] | null {
  const startCell = cellOf(x0, z0);
  const goalCell = cellOf(x1, z1);
  const start = nearestFree(startCell.ix, startCell.iz);
  const goal = nearestFree(goalCell.ix, goalCell.iz);
  if (!start || !goal) return null;
  if (start.ix === goal.ix && start.iz === goal.iz) {
    return pointBlocked(x1, z1) ? [cellCenter(goal.ix, goal.iz)] : [{ x: x1, z: z1 }];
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
      if (cellBlocked(nx, nz)) continue;
      const nid = index(nx, nz);
      const tentative = gScore[current] + 1;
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
  if (!pointBlocked(x1, z1)) points.push({ x: x1, z: z1 });
  return points;
}

export function bodyBlocked(x: number, z: number, radius = 0.2): boolean {
  if (pointBlocked(x, z)) return true;
  return (
    pointBlocked(x + radius, z) ||
    pointBlocked(x - radius, z) ||
    pointBlocked(x, z + radius) ||
    pointBlocked(x, z - radius)
  );
}
