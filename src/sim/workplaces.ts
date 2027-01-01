import { CAREERS } from "../economy/catalog.ts";
import { hourlyMarks } from "../economy/prices.ts";

/**
 * Closed workplaces on the east end of Cinder Lane. One street, no second town.
 * Each site has a door on the south wall and a station inside. Wages are the
 * entry step of the matching career in `src/economy`.
 * Keep these footprints in step with `build_workplaces` in art/blender/build_assets.py.
 */
export type WorkTool = { x: number; z: number; sx: number; sz: number };

export type WorkSite = {
  id: string;
  name: string;
  /** What the player does at the station. */
  verb: string;
  careerId: string;
  chunkId: string;
  minX: number;
  maxX: number;
  minZ: number;
  maxZ: number;
  doorX: number;
  /** Where the player stands to work. Inside the room, clear of the tools. */
  useX: number;
  useZ: number;
  /** Where the player faces while the shift runs. */
  focusX: number;
  focusZ: number;
  tools: WorkTool[];
  /** What people change into for a shift here (src/sim/dress.ts). Missing = everyday clothes. */
  dress?: "active";
  /**
   * No mesh in the lane model yet. The view builds a plain room from the footprint.
   * Footprints still match `build_workplaces` once that bake is run.
   */
  plain?: boolean;
};

/** Physical work: people change into active wear for a shift. */
const ACTIVE_SITES: ReadonlySet<string> = new Set(["ferry", "dye-works", "orchard-rows", "kiln-market"]);

export const WORK_REACH = 1.8;

const DEPTH = { minZ: 3.15, maxZ: 8.55 };
const WIDTH = 6.4;

function room(
  id: string,
  name: string,
  verb: string,
  careerId: string,
  chunkId: string,
  minX: number,
  focusX: number,
  focusZ: number,
  tools: WorkTool[],
  plain = false,
): WorkSite {
  const maxX = minX + WIDTH;
  const doorX = (minX + maxX) / 2;
  return {
    ...(ACTIVE_SITES.has(id) ? { dress: "active" as const } : {}),
    id,
    name,
    verb,
    careerId,
    chunkId,
    minX,
    maxX,
    minZ: DEPTH.minZ,
    maxZ: DEPTH.maxZ,
    doorX,
    useX: doorX,
    useZ: 6.15,
    focusX,
    focusZ,
    tools,
    ...(plain ? { plain: true } : {}),
  };
}

export const WORK_SITES: WorkSite[] = [
  room("harbor", "Harbor", "Keep the ledger", "harbor-clerk", "harbor", 50, 51.15, 6.35, [
    { x: 51.15, z: 6.35, sx: 0.9, sz: 1.35 },
  ]),
  room("bakery", "Bakery", "Bake", "bakery", "bakery", 58.4, 62.85, 7.5, [
    { x: 61.625, z: 7.91, sx: 1.95, sz: 1.06 }, // the oven
    { x: 62.75, z: 6.1, sx: 0.74, sz: 2.1 }, // the bench
    { x: 60, z: 5.77, sx: 0.6, sz: 1.99 }, // the counter
    { x: 58.71, z: 6.05, sx: 0.38, sz: 2.34 }, // the bread shelves
    { x: 59.5, z: 8.13, sx: 0.66, sz: 0.5 }, // the trolley
    { x: 64.44, z: 6.325, sx: 0.48, sz: 2.1 }, // the stores
    { x: 63.8, z: 8.03, sx: 1.6, sz: 0.7 }, // sacks and mixer
    { x: 63.785, z: 3.545, sx: 1.58, sz: 0.52 }, // the window table
    { x: 59.4, z: 3.73, sx: 1.6, sz: 0.64 }, // a table for two
    { x: 59.88, z: 2.63, sx: 0.5, sz: 0.5 }, // a tub of flowers by the door
    { x: 63.32, z: 2.63, sx: 0.5, sz: 0.5 }, // the other
    { x: 59.25, z: 2.4, sx: 0.72, sz: 0.72 }, // the board on the walk
  ]),
  room("ferry", "Ferry", "Take the wheel", "ferry", "ferry", 66.8, 70, 7.55, [
    { x: 70, z: 7.55, sx: 1.15, sz: 0.85 },
  ]),
  room("dye-works", "Dye works", "Stir the vats", "dye-works", "dye-works", 75.2, 76.4, 6.5, [
    { x: 76.4, z: 6.5, sx: 0.95, sz: 0.95 },
    { x: 80.4, z: 6.5, sx: 0.95, sz: 0.95 },
  ]),
  room("orchard-rows", "Orchard", "Sort the fruit", "orchard", "orchard-rows", 83.6, 86.8, 7.4, [
    { x: 86.8, z: 7.4, sx: 1.7, sz: 0.75 },
  ]),
  room("kiln-market", "Kiln market", "Fire the kiln", "kiln-tender", "kiln-market", 92, 96.45, 7.25, [
    { x: 96.45, z: 7.25, sx: 1.25, sz: 1.15 },
  ]),
  room("ellison-stall", "Ellison stall", "Tend the stall", "stall-keeper", "ellison-stall", 100.4, 101.4, 6.2, [
    { x: 102.07, z: 5.36, sx: 2.14, sz: 0.58 }, // the counter
    { x: 102.2, z: 8.115, sx: 1.94, sz: 0.63 }, // the range
    { x: 100.77, z: 6.81, sx: 0.5, sz: 1.52 }, // the bench by it
    { x: 105, z: 6.45, sx: 0.86, sz: 0.98 }, // the stand of crates
    { x: 106.49, z: 6.35, sx: 0.36, sz: 2.44 }, // the preserves
    { x: 105.77, z: 8.17, sx: 1.38, sz: 0.5 }, // a sack, a crate, a barrel
    { x: 105.7, z: 4.23, sx: 1.5, sz: 1.18 }, // the table and its stools
    { x: 101.47, z: 3.45, sx: 1.66, sz: 0.36 }, // the board by the window
    { x: 100.83, z: 8.07, sx: 0.62, sz: 0.72 }, // the box of logs
    { x: 101.56, z: 2.265, sx: 1.54, sz: 0.78 }, // the barrow, out front
    { x: 105.715, z: 2.45, sx: 1.3, sz: 0.54 }, // a barrel and a crate there
  ]),
  room("press", "Print shop", "Run the press", "print-shop", "press", 108.8, 112, 7.45, [
    { x: 112, z: 7.45, sx: 1.65, sz: 0.85 },
  ]),
  room("clinic", "Lane clinic", "See the visit", "clinic", "clinic", 117.2, 119.2, 6.4, [
    { x: 121.47, z: 6.3, sx: 0.7, sz: 1.44 }, // the desk
    { x: 120.97, z: 6.3, sx: 0.26, sz: 0.44 }, // the stool at it
    { x: 118.4, z: 6.825, sx: 0.42, sz: 0.47 }, // the trolley
    { x: 117.65, z: 7.54, sx: 0.6, sz: 0.74 }, // the drip
    { x: 121.73, z: 8.17, sx: 0.5, sz: 0.52 }, // the files
    { x: 121.48, z: 5.16, sx: 0.44, sz: 0.44 }, // the patient's chair
    { x: 117.725, z: 6.14, sx: 0.75, sz: 2.06 }, // the couch
    { x: 118.36, z: 6.1, sx: 0.34, sz: 0.52 }, // its step
    { x: 119.66, z: 8.175, sx: 3.58, sz: 0.53 }, // the sink and counter
    { x: 122.76, z: 8.13, sx: 1.44, sz: 0.46 }, // the scales, and the corner behind the medicines
    { x: 123.15, z: 6.7, sx: 0.66, sz: 1.44 }, // the medicines
    { x: 123.08, z: 5.55, sx: 0.8, sz: 0.72 }, // the wheelchair
    { x: 123.22, z: 4.23, sx: 0.5, sz: 1.68 }, // the chairs to wait on
    { x: 122.32, z: 3.54, sx: 0.64, sz: 0.42 }, // the low table
    { x: 117.78, z: 3.71, sx: 0.72, sz: 0.66 }, // the plant
    { x: 117.42, z: 4.43, sx: 0.22, sz: 0.62 }, // the leaflets
    { x: 121.82, z: 2.3, sx: 0.06, sz: 1.34 }, // the rail up to the step
    { x: 118.225, z: 2.56, sx: 1.35, sz: 0.44 }, // the bench under the window
  ], true),
  room("reading-room", "Reading room", "Take the class", "reading-room", "reading-room", 125.6, 127.6, 6.5, [
    { x: 129.39, z: 6.15, sx: 0.28, sz: 0.44 }, // the lectern
    { x: 127.8, z: 6.22, sx: 0.24, sz: 1.46 }, // the board on its wheels
    { x: 130.56, z: 5.125, sx: 0.74, sz: 1.13 }, // a desk for two, and its bench
    { x: 130.56, z: 7.125, sx: 0.74, sz: 1.13 }, // another
    { x: 125.9, z: 6.98, sx: 0.34, sz: 2.9 }, // the books
    { x: 126.15, z: 6.92, sx: 0.16, sz: 0.36 }, // the ladder to them
    { x: 127.3, z: 8.2, sx: 1.86, sz: 0.46 }, // the drawers of cards
    { x: 129.1, z: 8.13, sx: 0.84, sz: 0.58 }, // the stove
    { x: 126.57, z: 3.95, sx: 1.68, sz: 1.1 }, // two chairs to read in
    { x: 131.01, z: 3.42, sx: 1.58, sz: 0.3 }, // where bags are left
    { x: 127.5, z: 2.12, sx: 0.16, sz: 0.16 }, // a post of the porch
    { x: 130.1, z: 2.12, sx: 0.16, sz: 0.16 }, // the other
    { x: 126.48, z: 2.24, sx: 0.72, sz: 0.46 }, // the box of books to take, out front
    { x: 131.02, z: 2.6, sx: 1.36, sz: 0.54 }, // the bench there
  ], true),
];

export type WorkBlock = { x: number; z: number; sx: number; sz: number };

const THICK = 0.22;
const DOOR = 1.05;

function span(x0: number, x1: number, z: number): WorkBlock | null {
  if (x1 - x0 < 0.25) return null;
  return { x: (x0 + x1) / 2, z, sx: x1 - x0, sz: THICK };
}

/** Closed shell with a south door, plus the tools the player works at. */
export function workBlocks(site: WorkSite): WorkBlock[] {
  const midZ = (site.minZ + site.maxZ) / 2;
  const depth = site.maxZ - site.minZ;
  const south: WorkBlock[] = [];
  const left = span(site.minX, site.doorX - DOOR, site.minZ);
  const right = span(site.doorX + DOOR, site.maxX, site.minZ);
  if (left) south.push(left);
  if (right) south.push(right);
  return [
    { x: site.minX, z: midZ, sx: THICK, sz: depth },
    { x: site.maxX, z: midZ, sx: THICK, sz: depth },
    { x: (site.minX + site.maxX) / 2, z: site.maxZ, sx: site.maxX - site.minX, sz: THICK },
    ...south,
    ...site.tools,
  ];
}

export function workSiteById(id: string): WorkSite | undefined {
  return WORK_SITES.find((site) => site.id === id);
}

export function insideWorkplace(x: number, z: number): WorkSite | null {
  for (const site of WORK_SITES) {
    if (x > site.minX + 0.25 && x < site.maxX - 0.25 && z > site.minZ + 0.28 && z < site.maxZ - 0.2) return site;
  }
  return null;
}

/** The station the player is close enough to work. The sidewalk does not count. */
export function nearestWorkSite(x: number, z: number, reach = WORK_REACH): WorkSite | null {
  let best: WorkSite | null = null;
  let bestDistance = reach;
  for (const site of WORK_SITES) {
    const distance = Math.hypot(site.useX - x, site.useZ - z);
    if (distance < bestDistance) {
      bestDistance = distance;
      best = site;
    }
  }
  return best;
}

/** Marks for one hour at this site's entry step. Zero when the career is missing. */
export function wageOf(site: WorkSite): number {
  const career = CAREERS.find((item) => item.id === site.careerId);
  const step = career?.steps[0];
  if (!step) return 0;
  return hourlyMarks(step);
}
