import type { HouseholdModel, StairRun, Vec2, WallSegment } from './model.ts';
import { cloneModel } from './model.ts';
import { coverClosedRooms, finishedFloorY, flightRise, flightSteps, STORY_HEIGHT, storyOf } from './stories.ts';
import { tryAddWall } from './validate.ts';

/** Top of the baked Ash House walls. The second-floor slab bears on them. */
export const ASH_WALL_TOP = 2.7;

export const ASH_SHELL = { minX: 4, maxX: 16, minZ: 3, maxZ: 13 };

const THICK = 0.22;

/**
 * Straight run along the east wall of the bedroom, climbing north toward the
 * hall partition. The north-east corner of the ground floor is the bathroom
 * (tub, shower, sink), so the flight stays out of it. The foot clears the
 * bedroom bookcase and the run passes east of the desk, inside the east
 * window's curtains. The bedroom plant moved to the hall partition for it. The landing sits on
 * the upper slab.
 */
export const ASH_STAIR: StairRun = {
  id: 'ash-stair',
  position: { x: 15.28, z: 6.1 },
  rotation: -Math.PI / 2,
  // Narrow enough to pass between the desk and the east window's curtains.
  width: 0.88,
  run: 3.2,
  rise: flightRise(0, 1, ASH_WALL_TOP),
  steps: flightSteps(flightRise(0, 1, ASH_WALL_TOP)),
  form: 'straight',
  direction: 'up',
  story: 0,
  paid: 0,
};

export function ashSlabTop(): number {
  return finishedFloorY(1, ASH_WALL_TOP);
}

export function ashSlabBottom(): number {
  return ASH_WALL_TOP;
}

/** Walkable loft, inset from the wall faces so a body is not inside the plaster. */
export function ashLoftPolygon(): Vec2[] {
  const inset = 0.32;
  const { minX, maxX, minZ, maxZ } = ASH_SHELL;
  return [
    { x: minX + inset, z: minZ + inset },
    { x: maxX - inset, z: minZ + inset },
    { x: maxX - inset, z: maxZ - inset },
    { x: minX + inset, z: maxZ - inset },
  ];
}

/** Slab footprint, wide enough that the upper walls stand on it. */
export function ashSlabPolygon(): Vec2[] {
  const lip = 0.12;
  const { minX, maxX, minZ, maxZ } = ASH_SHELL;
  return [
    { x: minX - lip, z: minZ - lip },
    { x: maxX + lip, z: minZ - lip },
    { x: maxX + lip, z: maxZ + lip },
    { x: minX - lip, z: maxZ + lip },
  ];
}

/** Exterior shell on the upper story. The ground-floor door is filled in. */
export function ashUpperWalls(): WallSegment[] {
  const { minX, maxX, minZ, maxZ } = ASH_SHELL;
  const height = STORY_HEIGHT;
  const wall = (id: string, x1: number, z1: number, x2: number, z2: number): WallSegment => ({
    id,
    a: { x: x1, z: z1 },
    b: { x: x2, z: z2 },
    thickness: THICK,
    height,
    exterior: 'clapboard',
    interior: 'plaster',
    story: 1,
    paid: 0,
  });
  return [
    wall('ash-loft-south', minX, minZ, maxX, minZ),
    wall('ash-loft-east', maxX, minZ, maxX, maxZ),
    wall('ash-loft-north', maxX, maxZ, minX, maxZ),
    wall('ash-loft-west', minX, maxZ, minX, minZ),
  ];
}

/**
 * Open the whole Ash shell on the story above, with one stair.
 * Interior partitions stay on the ground so the loft is one room.
 */
export function addAshLoft(model: HouseholdModel): HouseholdModel {
  let next = cloneModel(model);
  // The front door is a gap in the wall graph, so the ground floor is not a closed
  // room and the stair tool refuses it. The run is authored to sit in the bedroom.
  if (!next.stairs.some((stair) => stair.id === ASH_STAIR.id)) {
    next.stairs.push({ ...ASH_STAIR, position: { ...ASH_STAIR.position } });
  }
  for (const wall of ashUpperWalls()) {
    if (next.walls.some((item) => item.id === wall.id)) continue;
    const added = tryAddWall(next, wall);
    if (added.ok) next = added.value;
  }
  const covered = coverClosedRooms(next);
  for (const roof of covered.roofs) {
    if (roof.roomId) roof.paid = 0;
  }
  for (const wall of covered.walls) {
    if (storyOf(wall.story) > 0) wall.paid = 0;
  }
  for (const stair of covered.stairs) {
    if (stair.id === ASH_STAIR.id) stair.paid = 0;
  }
  return covered;
}

/** How far out from the stair hole's edge its railing stands. */
const RAIL_OUT = 0.06;

/**
 * The railing round the stair hole in the loft floor: along every edge of the opening that a
 * loft floor (not the shell wall) borders, except the top end, where the flight comes up.
 * The east edge is hard by the east wall, so the hole is closed on that side already.
 */
export function ashStairRails(): { a: Vec2; b: Vec2 }[] {
  const { position, rotation, run, width } = ASH_STAIR;
  const hx = run / 2 + 0.02 + RAIL_OUT;
  const hz = width / 2 + 0.02 + RAIL_OUT;
  const c = Math.cos(rotation);
  const s = Math.sin(rotation);
  const at = (x: number, z: number): Vec2 => ({ x: position.x + x * c + z * s, z: position.z - x * s + z * c });
  const rails: { a: Vec2; b: Vec2 }[] = [];
  // The low end (the flight's foot is below it) and both long sides; the top end stays open.
  const edges: [Vec2, Vec2][] = [
    [at(-hx, -hz), at(-hx, hz)],
    [at(-hx, -hz), at(hx, -hz)],
    [at(-hx, hz), at(hx, hz)],
  ];
  const inner = ASH_SHELL.maxX - THICK / 2;
  for (const [a, b] of edges) {
    // A side that runs along the inside face of the shell wall needs no rail.
    if (Math.min(a.x, b.x) > inner - 0.45 && Math.abs(a.x - b.x) < 0.01) continue;
    rails.push({ a, b });
  }
  return rails;
}
