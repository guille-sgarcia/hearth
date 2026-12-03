import { STRUCTURES, type Structure } from "./layout";

/** Finished floor of a closed house, meters above the ground it stands on. */
export const HOUSE_FLOOR = 0.34;
/** Top of the stone pad under the walls. The upper tread sits on it. */
export const FOUNDATION_TOP = 0.18;
/** How far that pad sticks out past the wall line. */
export const FOUNDATION_LIP = 0.09;
/** How far the floor slab sits inside the wall line. */
export const FLOOR_INSET = 0.14;

const TREAD_WIDTH = 2.05;
const LOWER_RUN = 0.32;
const NOSING = 0.02;
const SLAB = 0.08;
/** How far the upper tread runs onto the finished floor, through the doorway. */
const FLOOR_LAP = 0.55;

/** Houses whose front door faces the lane to the north. The others face south. */
const NORTH_DOOR = new Set(["maple-house", "willow-house", "moss-house", "orchard-house"]);

export type StepBox = {
  minX: number;
  maxX: number;
  minZ: number;
  maxZ: number;
  bottom: number;
  top: number;
};

/**
 * Two treads from the ground to the finished floor.
 * The lower riser starts at the ground. The upper tread ends on the floor.
 */
export type FrontFlight = {
  id: string;
  ground: StepBox;
  floor: StepBox;
  slab: StepBox;
};

export function doorFacesNorth(structure: Structure): boolean {
  return NORTH_DOOR.has(structure.id);
}

/** Front steps for every closed house. The pavilion has a floor and no door. */
export function frontFlights(): FrontFlight[] {
  const flights: FrontFlight[] = [];
  for (const structure of STRUCTURES) {
    if (structure.kind !== "house" || structure.doorX === null) continue;
    const half = TREAD_WIDTH / 2;
    const minX = structure.doorX - half;
    const maxX = structure.doorX + half;
    const slab: StepBox = {
      minX: structure.minX + FLOOR_INSET,
      maxX: structure.maxX - FLOOR_INSET,
      minZ: structure.minZ + FLOOR_INSET,
      maxZ: structure.maxZ - FLOOR_INSET,
      bottom: HOUSE_FLOOR - SLAB,
      top: HOUSE_FLOOR,
    };
    if (doorFacesNorth(structure)) {
      const outer = structure.maxZ + FOUNDATION_LIP;
      const edge = structure.maxZ - FLOOR_INSET;
      flights.push({
        id: structure.id,
        ground: { minX, maxX, minZ: outer, maxZ: outer + LOWER_RUN, bottom: 0, top: FOUNDATION_TOP },
        floor: { minX, maxX, minZ: edge - FLOOR_LAP, maxZ: outer + NOSING, bottom: FOUNDATION_TOP, top: HOUSE_FLOOR },
        slab,
      });
    } else {
      const outer = structure.minZ - FOUNDATION_LIP;
      const edge = structure.minZ + FLOOR_INSET;
      flights.push({
        id: structure.id,
        ground: { minX, maxX, minZ: outer - LOWER_RUN, maxZ: outer, bottom: 0, top: FOUNDATION_TOP },
        floor: { minX, maxX, minZ: outer - NOSING, maxZ: edge + FLOOR_LAP, bottom: FOUNDATION_TOP, top: HOUSE_FLOOR },
        slab,
      });
    }
  }
  return flights;
}

const FLIGHTS = frontFlights();

function contains(box: StepBox, x: number, z: number): boolean {
  return x >= box.minX && x <= box.maxX && z >= box.minZ && z <= box.maxZ;
}

/** True on a front tread. The floor slab itself is not a tread. */
export function onFrontTread(x: number, z: number): boolean {
  for (const flight of FLIGHTS) {
    if (contains(flight.floor, x, z) || contains(flight.ground, x, z)) return true;
  }
  return false;
}

/**
 * Height above the ground for a front tread or the finished floor under the point.
 * The upper tread is checked first, so the nosing is the higher surface.
 */
export function frontContact(x: number, z: number): number | undefined {
  for (const flight of FLIGHTS) {
    if (contains(flight.floor, x, z)) return flight.floor.top;
    if (contains(flight.ground, x, z)) return flight.ground.top;
    if (contains(flight.slab, x, z)) return flight.slab.top;
  }
  return undefined;
}

/**
 * Houses whose front entry is built by its own pieces rather than the flight above:
 * Ash's covered stoop (porch.glb and front-steps.glb, lifted to the threshold) and
 * the Birch and Cedar paths that run onto their seated pads.
 */
export const OWN_ENTRY: ReadonlySet<string> = new Set(["ash-house", "birch-house", "cedar-house"]);

/** Ash's stoop: origin on the door's outer face, treads lifted so the deck meets the threshold. */
const ASH_STOOP = { x: 10, z: 2.965 };
const STOOP_LIFT = 0.335 / 0.24;
/** [x0, x1, top, z0, z1] in the stoop's frame, from scripts/write-front-porch.mjs. */
const STOOP_TREADS: readonly (readonly [number, number, number, number, number])[] = [
  [-1.1, 1.1, 0.06 * STOOP_LIFT, -1.95, -1.32],
  [-1.05, 1.05, 0.12 * STOOP_LIFT, -1.4, -0.78],
  [-1.15, 1.15, 0.18 * STOOP_LIFT, -0.85, 0.14],
  [-1.2, 1.2, 0.24 * STOOP_LIFT, -1.22, 0.1],
];

/** Birch and Cedar: pad top, how far it runs past the wall line, the path on the lawn. */
const SEATED_PAD_TOP = 0.18;
const SEATED_PAD_REACH = 0.23;
const SEATED_PATH_TOP = 0.04;
const SEATED_PATH_HALF = 0.75;
const SEATED_PATH_START = 2.03;
/** The sill fills the doorway from the outer wall face to the finished floor. */
const SILL_OUT = 0.11;
const DOOR_GAP = 1.05;

function stoopContact(x: number, z: number): number | undefined {
  const lx = x - ASH_STOOP.x;
  const lz = z - ASH_STOOP.z;
  let top: number | undefined;
  for (const [x0, x1, height, z0, z1] of STOOP_TREADS) {
    if (lx < x0 || lx > x1 || lz < z0 || lz > z1) continue;
    top = top === undefined ? height : Math.max(top, height);
  }
  return top;
}

function seatedContact(structure: (typeof STRUCTURES)[number], x: number, z: number): number | undefined {
  if (structure.doorX === null) return undefined;
  const { minX, maxX, minZ, maxZ, doorX } = structure;
  if (x >= minX + FLOOR_INSET && x <= maxX - FLOOR_INSET && z >= minZ + FLOOR_INSET && z <= maxZ - FLOOR_INSET) return HOUSE_FLOOR;
  if (Math.abs(x - doorX) <= DOOR_GAP && z >= minZ - SILL_OUT && z <= minZ + FLOOR_INSET) return HOUSE_FLOOR;
  const reach = SEATED_PAD_REACH;
  if (x >= minX - reach && x <= maxX + reach && z >= minZ - reach && z <= maxZ + reach) return SEATED_PAD_TOP;
  if (Math.abs(x - doorX) <= SEATED_PATH_HALF && z >= SEATED_PATH_START && z < minZ - reach) return SEATED_PATH_TOP;
  return undefined;
}

/**
 * Height of a house's own entry (Ash's stoop, the seated pads and paths) under the
 * point, or undefined when the point is not on one. Checked before frontContact.
 */
export function entryContact(x: number, z: number): number | undefined {
  const stoop = stoopContact(x, z);
  if (stoop !== undefined) return stoop;
  for (const structure of STRUCTURES) {
    if (structure.id !== "birch-house" && structure.id !== "cedar-house") continue;
    const top = seatedContact(structure, x, z);
    if (top !== undefined) return top;
  }
  return undefined;
}
