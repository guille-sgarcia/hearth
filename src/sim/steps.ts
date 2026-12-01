import { STRUCTURES, type Structure } from "./layout";

/** Finished floor of a closed house, meters above the ground it stands on. */
export const HOUSE_FLOOR = 0.34;
/** Top of the stone pad under the walls. The upper tread sits on it. */
export const FOUNDATION_TOP = 0.18;
/** How far that pad sticks out past the wall line. */
export const FOUNDATION_LIP = 0.09;
/** How far the floor slab sits inside the wall line. */
export const FLOOR_INSET = 0.14;

const TREAD_WIDTH = 1.5;
const LOWER_RUN = 0.32;
const NOSING = 0.02;
const SLAB = 0.08;
/** How far the upper tread runs onto the finished floor so the two surfaces meet. */
const FLOOR_LAP = 0.12;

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
