/**
 * Cinder Lane is one continuous neighborhood. Houses, the street, and
 * Cinder Green share a coordinate space. There is no lot-loading boundary.
 * The simulation uses these rectangles for collision, streaming, and
 * object use-points. Visible meshes are Blender sources in art/blender,
 * built to these same coordinates and exported to public/models.
 */
import { workBlocks, WORK_SITES } from "./workplaces";
import { ASH_LOFT_PIECES } from "../building/ash-loft.ts";

export const CELL = 0.5;

export const BOUNDS = { minX: -46, maxX: 140, minZ: -32, maxZ: 36 };

export type Aabb = { minX: number; minZ: number; maxX: number; maxZ: number };

export type ChunkKind = "house" | "street" | "public";

export type Chunk = {
  id: string;
  name: string;
  kind: ChunkKind;
  bounds: Aabb;
};

export type Facing = "n" | "s" | "e" | "w";

export type Wall = {
  structureId: string;
  x: number;
  z: number;
  sx: number;
  sz: number;
  h: number;
  facing: Facing;
  exterior: boolean;
  surface: "plaster" | "hedge";
  window: boolean;
};

export type StructureKind = "house" | "pavilion";

export type Structure = {
  id: string;
  chunkId: string;
  name: string;
  kind: StructureKind;
  minX: number;
  minZ: number;
  maxX: number;
  maxZ: number;
  plaster: string;
  roof: string;
  door: string;
  trim: string;
  floor: string;
  doorX: number | null;
};

export type ObjectKind = "bed" | "fridge" | "desk" | "sofa" | "counter" | "bench" | "cupboard" | "washer" | "dryer" | "lamp" | "grill" | "toilet" | "sink" | "shower" | "tub" | "television" | "phone" | "bookcase";

export type PropTemplate = {
  id: string;
  kind: ObjectKind;
  chunkId: string;
  label: string;
  x: number;
  z: number;
  yaw: number;
  useX: number;
  useZ: number;
  block: { sx: number; sz: number } | null;
  servings: number | null;
  /** The floor it stands on (the ground unless said); an upper floor's pieces block only up there. */
  story?: number;
};

const THICK = 0.22;

/**
 * Clear ground between the outside face of the siding and a fence.
 * The porch eave is not that face. Ash House is the one this is applied to.
 * The picket mesh is 5 cm thick, so half of that sits on the wall side of the centerline.
 */
const FENCE_CLEARANCE = 0.7;
const FENCE_HALF = 0.025;

function fenceOffset(structureId: string): number {
  if (structureId !== "ash-house") return HEDGE_SETBACK;
  return THICK / 2 + FENCE_CLEARANCE + FENCE_HALF;
}

function alongX(
  structureId: string,
  z: number,
  x0: number,
  x1: number,
  gap: [number, number] | null,
  facing: Facing,
  exterior: boolean,
  surface: Wall["surface"],
  window: boolean,
  h = 2.7,
): Wall[] {
  const spans: [number, number][] = gap ? [
    [x0, gap[0]],
    [gap[1], x1],
  ] : [[x0, x1]];
  const walls: Wall[] = [];
  for (const [a, b] of spans) {
    if (b - a < 0.25) continue;
    walls.push({
      structureId,
      x: (a + b) / 2,
      z,
      sx: b - a,
      sz: THICK,
      h,
      facing,
      exterior,
      surface,
      window: window && b - a > 2.2,
    });
  }
  return walls;
}

function alongZ(
  structureId: string,
  x: number,
  z0: number,
  z1: number,
  gap: [number, number] | null,
  facing: Facing,
  exterior: boolean,
  surface: Wall["surface"],
  window: boolean,
  h = 2.7,
): Wall[] {
  const spans: [number, number][] = gap ? [
    [z0, gap[0]],
    [gap[1], z1],
  ] : [[z0, z1]];
  const walls: Wall[] = [];
  for (const [a, b] of spans) {
    if (b - a < 0.25) continue;
    walls.push({
      structureId,
      x,
      z: (a + b) / 2,
      sx: THICK,
      sz: b - a,
      h,
      facing,
      exterior,
      surface,
      window: window && b - a > 2.2,
    });
  }
  return walls;
}

export const CHUNKS: Chunk[] = [
  { id: "cinder-street", name: "Cinder Lane", kind: "street", bounds: { minX: -42, minZ: -11.6, maxX: 140, maxZ: 2.7 } },
  ...WORK_SITES.map((site) => ({
    id: site.chunkId,
    name: site.name,
    kind: "public" as const,
    bounds: { minX: site.minX - 0.35, minZ: 0.85, maxX: site.maxX + 0.35, maxZ: site.maxZ + 0.45 },
  })),
  { id: "ash-house", name: "Ash House", kind: "house", bounds: { minX: 2.4, minZ: 1.6, maxX: 17.6, maxZ: 15.2 } },
  { id: "birch-house", name: "Birch House", kind: "house", bounds: { minX: -19.6, minZ: 1.6, maxX: -5.4, maxZ: 14.2 } },
  { id: "cedar-house", name: "Cedar House", kind: "house", bounds: { minX: -35.6, minZ: 2.4, maxX: -22.4, maxZ: 14.2 } },
  { id: "cinder-green", name: "Cinder Green", kind: "public", bounds: { minX: 18, minZ: 2, maxX: 40, maxZ: 22 } },
  { id: "maple-house", name: "Maple House", kind: "house", bounds: { minX: 2.4, minZ: -25.6, maxX: 17.6, maxZ: -10.6 } },
  { id: "willow-house", name: "Willow House", kind: "house", bounds: { minX: -19.6, minZ: -25.6, maxX: -5.4, maxZ: -10.6 } },
  { id: "moss-house", name: "Moss House", kind: "house", bounds: { minX: -35.6, minZ: -24.6, maxX: -22.4, maxZ: -10.6 } },
  { id: "orchard-house", name: "Orchard House", kind: "house", bounds: { minX: 18.4, minZ: -24.6, maxX: 33.6, maxZ: -10.6 } },
];

export const STRUCTURES: Structure[] = [
  {
    id: "ash-house",
    chunkId: "ash-house",
    name: "Ash House",
    kind: "house",
    minX: 4,
    minZ: 3,
    maxX: 16,
    maxZ: 13,
    plaster: "#e4d0bc",
    roof: "#a24b38",
    door: "#2f5c49",
    trim: "#f4efe6",
    floor: "#b8885c",
    doorX: 10,
  },
  {
    id: "birch-house",
    chunkId: "birch-house",
    name: "Birch House",
    kind: "house",
    minX: -18,
    minZ: 3,
    maxX: -7,
    maxZ: 12,
    plaster: "#d5ddd0",
    roof: "#3c4454",
    door: "#8a4630",
    trim: "#f6f3ec",
    floor: "#c4a27a",
    doorX: -12.5,
  },
  {
    id: "cedar-house",
    chunkId: "cedar-house",
    name: "Cedar House",
    kind: "house",
    minX: -34,
    minZ: 4,
    maxX: -24,
    maxZ: 12,
    plaster: "#f0e4d2",
    roof: "#6a4632",
    door: "#2c486c",
    trim: "#f7f1e6",
    floor: "#c9a56e",
    doorX: -29,
  },
  {
    id: "cinder-green",
    chunkId: "cinder-green",
    name: "Cinder Green",
    kind: "pavilion",
    minX: 20,
    minZ: 6,
    maxX: 31,
    maxZ: 15,
    plaster: "#f3e6d4",
    roof: "#e07a5f",
    door: "#5c3a32",
    trim: "#f8f1e6",
    floor: "#d8c4a4",
    doorX: null,
  },
  {
    id: "maple-house",
    chunkId: "maple-house",
    name: "Maple House",
    kind: "house",
    minX: 4,
    minZ: -24,
    maxX: 16,
    maxZ: -12,
    plaster: "#e7c98a",
    roof: "#8c4a32",
    door: "#6b3a28",
    trim: "#f7f1e4",
    floor: "#c49a62",
    doorX: 10,
  },
  {
    id: "willow-house",
    chunkId: "willow-house",
    name: "Willow House",
    kind: "house",
    minX: -18,
    minZ: -24,
    maxX: -7,
    maxZ: -12,
    plaster: "#c9d5c4",
    roof: "#3e5a46",
    door: "#2c3e34",
    trim: "#f4f6f1",
    floor: "#b89a6e",
    doorX: -12.5,
  },
  {
    id: "moss-house",
    chunkId: "moss-house",
    name: "Moss House",
    kind: "house",
    minX: -34,
    minZ: -23,
    maxX: -24,
    maxZ: -12,
    plaster: "#e0b7a6",
    roof: "#5c4638",
    door: "#3d342c",
    trim: "#f6efe8",
    floor: "#c4a078",
    doorX: -29,
  },
  {
    id: "orchard-house",
    chunkId: "orchard-house",
    name: "Orchard House",
    kind: "house",
    minX: 20,
    minZ: -23,
    maxX: 32,
    maxZ: -12,
    plaster: "#f4e2c4",
    roof: "#b85c38",
    door: "#5a3828",
    trim: "#fbf6ee",
    floor: "#d2b48a",
    doorX: 26,
  },
];

/**
 * Hedge and shrub stems sit in the yard, off the sidewalk and off the rooms.
 * The hedge stays 0.7 m out so it clears the Ash flower beds against the facade.
 */
const HEDGE_SETBACK = 0.7;
const SHRUB_SETBACK = 1.05;
const SHRUB_END_SETBACK = 0.35;
/** Birch and Cedar have open yards with one shrub beside the path. */
const OPEN_YARD_SHRUB: Record<string, { dx: number; out: number }> = {
  "birch-house": { dx: 2.35, out: 0.55 },
  "cedar-house": { dx: 2.05, out: 0.85 },
};

/**
 * Ash's picket line is gone from the lawn: two short trimmed hedges flank the front walk on the
 * old fence line (the view lays the same runs). West of the walk the run starts past the yard
 * bench, east of it past the curb bin, so the bench and the grill are walked up to across open
 * lawn instead of along a strip too narrow for a body.
 */
/** How far toward the street Ash's two west front shrubs stand, off the yard bench's front. */
export const ASH_BENCH_SHRUB_SHIFT = 0.6;

export const ASH_FRONT_HEDGES: readonly { x0: number; x1: number; z: number }[] = [
  { x0: 6.75, x1: 8.6, z: 2.12 },
  // East of the walk the run starts past the grill, so the grill is cooked at from the lawn.
  { x0: 14.05, x1: 15.4, z: 2.12 },
];

/**
 * Planters along Ash House's south face, on the grass between the wall and the sidewalk.
 * The strip also holds the yard bench (x 5.35), the planter pot (x 6.55) and the grill
 * (x 13.35), so the beds take the two spots of the old soil boxes beside the path and
 * the open lawn east of the grill. Each bed is 1.7 m by 0.48 m, so at z 2.6 it clears the
 * fence (z 2.33) and the foundation pad face (z 2.85).
 */
export const ASH_FLOWER_BEDS = [
  { x: 7.8, z: 2.6 },
  { x: 12.15, z: 2.6 },
  { x: 14.75, z: 2.6 },
] as const;
export const FLOWER_BED_SIZE = { sx: 1.7, sz: 0.48 };

function houseWalls(s: Structure, doorX: number, inner: Wall[] = [], doorSide: "s" | "n" = "s"): Wall[] {
  const door: [number, number] = [doorX - 1.05, doorX + 1.05];
  const hedgeZ = doorSide === "s" ? s.minZ - fenceOffset(s.id) : s.maxZ + fenceOffset(s.id);
  const hedge =
    s.id === "ash-house"
      ? ASH_FRONT_HEDGES.flatMap((run) => alongX(s.id, run.z, run.x0, run.x1, null, doorSide, true, "hedge", false, 0.82))
      : alongX(s.id, hedgeZ, s.minX, s.maxX, [doorX - 1.25, doorX + 1.25], doorSide, true, "hedge", false, 0.82);
  return [
    ...alongX(s.id, s.minZ, s.minX, s.maxX, doorSide === "s" ? door : null, "s", true, "plaster", true),
    ...alongX(s.id, s.maxZ, s.minX, s.maxX, doorSide === "n" ? door : null, "n", true, "plaster", true),
    ...alongZ(s.id, s.minX, s.minZ, s.maxZ, null, "w", true, "plaster", true),
    ...alongZ(s.id, s.maxX, s.minZ, s.maxZ, null, "e", true, "plaster", true),
    ...hedge,
    ...inner,
  ];
}

const ash = STRUCTURES[0];
const birch = STRUCTURES[1];
const cedar = STRUCTURES[2];
const cafe = STRUCTURES[3];
const maple = STRUCTURES[4];
const willow = STRUCTURES[5];
const moss = STRUCTURES[6];
const orchard = STRUCTURES[7];

export const WALLS: Wall[] = [
  ...houseWalls(ash, 10, [
    ...alongX("ash-house", 8.15, ash.minX, ash.maxX, [9.0, 11.0], "n", false, "plaster", false),
    ...alongZ("ash-house", 9.05, ash.minZ, 8.15, [4.85, 6.85], "e", false, "plaster", false),
    ...alongZ("ash-house", 12.75, 9.9, 12.5, [10.35, 11.25], "e", false, "plaster", false),
  ]),
  ...houseWalls(birch, -12.5, [
    ...alongX("birch-house", 8.0, birch.minX, birch.maxX, [-13.5, -11.5], "n", false, "plaster", false),
  ]),
  ...houseWalls(cedar, -29, []),
  ...alongX(cafe.id, cafe.maxZ, cafe.minX, cafe.maxX, null, "n", true, "plaster", true, 2.55),
  ...alongZ(cafe.id, cafe.minX, cafe.minZ, cafe.maxZ, null, "w", true, "plaster", true, 2.55),
  ...alongZ(cafe.id, cafe.maxX, cafe.minZ, cafe.maxZ, null, "e", true, "plaster", true, 2.55),
  ...houseWalls(maple, 10, [], "n"),
  ...houseWalls(willow, -12.5, [], "n"),
  ...houseWalls(moss, -29, [], "n"),
  ...houseWalls(orchard, 26, [], "n"),
  ...WORK_SITES.flatMap((site) =>
    workBlocks(site).map((block) => ({
      structureId: site.chunkId,
      x: block.x,
      z: block.z,
      sx: block.sx,
      sz: block.sz,
      h: 2.7,
      facing: "s" as const,
      exterior: true,
      surface: "plaster" as const,
      window: false,
    })),
  ),
];

/** How far a footprint must stay clear of a wall face. */
const WALL_CLEAR = 0.16;

/**
 * Slide a footprint out of every wall of its house, toward the room.
 * A piece authored on the wall line ends just inside, on the floor plan.
 */
export function seatFootprint(
  x: number,
  z: number,
  sx: number,
  sz: number,
  structureId: string,
): { x: number; z: number } {
  let cx = x;
  let cz = z;
  const walls = WALLS.filter((wall) => wall.structureId === structureId && wall.surface !== "hedge");
  for (let pass = 0; pass < 6; pass += 1) {
    for (const wall of walls) {
      const hx = (sx + wall.sx) / 2 + WALL_CLEAR;
      const hz = (sz + wall.sz) / 2 + WALL_CLEAR;
      const dx = cx - wall.x;
      const dz = cz - wall.z;
      const overlapX = hx - Math.abs(dx);
      const overlapZ = hz - Math.abs(dz);
      if (overlapX <= 0 || overlapZ <= 0) continue;
      // Walls are thin in one axis. Push on that axis, into the room, never off the end.
      if (wall.sx <= wall.sz) {
        const buried = Math.abs(dx) <= wall.sx / 2 + 0.02;
        const inward = buried
          ? wall.facing === "e" ? -1 : wall.facing === "w" ? 1 : Math.sign(dx) || -1
          : Math.sign(dx) || -1;
        cx += inward * overlapX;
      } else {
        const buried = Math.abs(dz) <= wall.sz / 2 + 0.02;
        const inward = buried
          ? wall.facing === "n" ? -1 : wall.facing === "s" ? 1 : Math.sign(dz) || 1
          : Math.sign(dz) || 1;
        cz += inward * overlapZ;
      }
    }
  }
  return { x: cx, z: cz };
}

function seatProp(prop: PropTemplate): PropTemplate {
  if (!prop.block) return prop;
  const shell = STRUCTURES.find((item) => item.id === prop.chunkId);
  if (!shell) return prop;
  const onLot =
    prop.x >= shell.minX - 0.05 &&
    prop.x <= shell.maxX + 0.05 &&
    prop.z >= shell.minZ - 0.05 &&
    prop.z <= shell.maxZ + 0.05;
  if (!onLot) return prop;
  const next = seatFootprint(prop.x, prop.z, prop.block.sx, prop.block.sz, prop.chunkId);
  const dx = next.x - prop.x;
  const dz = next.z - prop.z;
  if (Math.abs(dx) < 1e-4 && Math.abs(dz) < 1e-4) return prop;
  return { ...prop, x: next.x, z: next.z, useX: prop.useX + dx, useZ: prop.useZ + dz };
}

/** Ash bookcase. Authored on the east wall; seating pulls it into the room. */
export const BOOKCASE = { sx: 0.3, sz: 0.64 };

export const PROP_TEMPLATES: PropTemplate[] = ([
  {
    id: "ash-fridge",
    kind: "fridge",
    chunkId: "ash-house",
    label: "Ash larder",
    x: 5.15,
    z: 4.15,
    yaw: 0,
    useX: 6.55,
    useZ: 4.15,
    block: { sx: 0.78, sz: 0.7 },
    servings: 10,
  },
  {
    id: "ash-counter",
    kind: "counter",
    chunkId: "ash-house",
    // The kitchen counter and range along the partition: cooked at from the kitchen floor in front.
    label: "Kitchen counter",
    x: 6.83,
    z: 7.725,
    yaw: 0,
    useX: 6.83,
    useZ: 6.95,
    block: { sx: 1.3, sz: 0.59 },
    servings: null,
  },
  {
    id: "ash-washer",
    kind: "washer",
    chunkId: "ash-house",
    label: "Washer",
    x: 4.55,
    z: 5.45,
    yaw: 0,
    useX: 5.55,
    useZ: 5.45,
    block: { sx: 0.64, sz: 0.62 },
    servings: null,
  },
  {
    id: "ash-dryer",
    kind: "dryer",
    chunkId: "ash-house",
    label: "Dryer",
    x: 4.55,
    z: 6.15,
    yaw: 0,
    useX: 5.55,
    useZ: 6.15,
    block: { sx: 0.64, sz: 0.62 },
    servings: null,
  },
  {
    id: "ash-bed",
    kind: "bed",
    chunkId: "ash-house",
    label: "Ash bed",
    x: 13.55,
    z: 4.55,
    yaw: 0,
    useX: 13.55,
    useZ: 6.35,
    block: { sx: 1.16, sz: 1.72 },
    servings: null,
  },
  {
    id: "ash-lamp",
    kind: "lamp",
    chunkId: "ash-house",
    label: "Lamp",
    x: 12.35,
    z: 4.55,
    yaw: 0,
    useX: 11.55,
    useZ: 4.55,
    block: null,
    servings: null,
  },
  {
    id: "ash-desk",
    kind: "desk",
    chunkId: "ash-house",
    label: "Writing desk",
    x: 14.55,
    z: 7.15,
    yaw: Math.PI,
    useX: 13.15,
    useZ: 7.15,
    block: { sx: 0.56, sz: 1.08 },
    servings: null,
  },
  {
    id: "ash-sofa",
    kind: "sofa",
    chunkId: "ash-house",
    label: "Lounge",
    x: 7.1,
    z: 11.35,
    yaw: Math.PI,
    useX: 7.1,
    useZ: 10.05,
    block: { sx: 1.7, sz: 0.88 },
    servings: null,
  },
  {
    id: "ash-phone",
    kind: "phone",
    chunkId: "ash-house",
    label: "Phone",
    x: 8.85,
    z: 10.55,
    yaw: 0,
    // In front of the stand, at arm's length, clear of the dining table and the stereo.
    useX: 8.85,
    useZ: 9.9,
    block: { sx: 0.36, sz: 0.36 },
    servings: null,
  },
  {
    id: "ash-table",
    kind: "counter",
    chunkId: "ash-house",
    label: "Table",
    x: 10.35,
    z: 10.25,
    yaw: 0,
    useX: 11.35,
    useZ: 10.25,
    block: { sx: 1.12, sz: 0.7 },
    servings: null,
  },
  {
    id: "ash-grill",
    kind: "grill",
    chunkId: "ash-house",
    label: "Yard grill",
    x: 13.35,
    z: 2.6,
    yaw: 0,
    // On the lawn in front of the lid, between the curb bin and the hedge's end, facing the house.
    useX: 13.25,
    useZ: 1.88,
    block: { sx: 0.66, sz: 0.4 },
    servings: null,
  },
  {
    id: "ash-yard-bench",
    kind: "bench",
    chunkId: "ash-house",
    label: "Yard bench",
    x: 5.35,
    z: 2.6,
    // Its back to the house, facing the street; sat on from the front, across the seat. The
    // lawn in front of it is open (Ash's old fence line keeps only the short hedge east of the
    // walk), so the walk ends a body's width in front of the seat, in its middle.
    yaw: Math.PI,
    useX: 5.35,
    useZ: 1.95,
    block: { sx: 1.22, sz: 0.42 },
    servings: null,
  },
  {
    id: "ash-television",
    kind: "television",
    chunkId: "ash-house",
    label: "Television",
    x: 11.9,
    z: 12.25,
    yaw: Math.PI,
    useX: 11.9,
    // A body's width in front of the screen, clear of its stand.
    useZ: 11.6,
    block: { sx: 0.96, sz: 0.36 },
    servings: null,
  },
  {
    id: "ash-bookcase",
    kind: "bookcase",
    chunkId: "ash-house",
    label: "Bookcase",
    // Against the living room's side of the kitchen partition, its shelves to the north. The
    // reader stands in the room with the play camera (which looks in from the west) to her side,
    // so she is seen in profile at the shelves rather than hidden behind them.
    x: 5.35,
    z: 8.45,
    yaw: 0,
    useX: 5.35,
    useZ: 9.3,
    block: { sx: 0.92, sz: 0.36 },
    servings: null,
  },
  {
    id: "ash-seat",
    kind: "sofa",
    chunkId: "ash-house",
    // The dining chair at the table (the sit clip seats it on its measured pad).
    label: "Dining chair",
    x: 10.35,
    z: 11.05,
    yaw: Math.PI,
    useX: 10.35,
    // Behind the chair with a body's room: the walk ends here and the sit draws it in.
    useZ: 11.72,
    block: { sx: 0.46, sz: 0.46 },
    servings: null,
  },
  {
    id: "ash-toilet",
    kind: "toilet",
    chunkId: "ash-house",
    label: "Toilet",
    x: 14.7,
    z: 12.15,
    yaw: Math.PI,
    useX: 14.7,
    useZ: 11.35,
    block: { sx: 0.4, sz: 0.6 },
    servings: null,
  },
  {
    id: "ash-sink",
    kind: "sink",
    chunkId: "ash-house",
    label: "Sink",
    x: 15.25,
    z: 10.7,
    yaw: -Math.PI / 2,
    useX: 14.45,
    useZ: 10.7,
    block: { sx: 0.4, sz: 0.54 },
    servings: null,
  },
  {
    id: "ash-shower",
    kind: "shower",
    chunkId: "ash-house",
    label: "Shower",
    x: 13.55,
    z: 11.85,
    yaw: Math.PI,
    useX: 13.55,
    // A body's width clear of the stall, in the middle of the room.
    useZ: 10.9,
    block: { sx: 1, sz: 0.92 },
    servings: null,
  },
  {
    id: "ash-tub",
    kind: "tub",
    chunkId: "ash-house",
    label: "Tub",
    // Along the hall wall, so the room between it and the shower is wide enough to walk.
    x: 14.15,
    z: 8.86,
    yaw: 0,
    // At its west end: the soak lies along the tub, legs toward this end, not out through a side.
    useX: 12.85,
    useZ: 8.86,
    block: { sx: 1.7, sz: 0.82 },
    servings: null,
  },
  {
    id: "ash-stereo",
    kind: "bench",
    chunkId: "ash-house",
    label: "Stereo",
    x: 7.8,
    z: 9.55,
    yaw: 0,
    useX: 7.8,
    // Clear of the hall partition behind (a body's width), facing the deck.
    useZ: 8.7,
    block: { sx: 0.78, sz: 0.36 },
    servings: null,
  },
  {
    id: "ash-desk-chair",
    kind: "sofa",
    chunkId: "ash-house",
    label: "Desk chair",
    x: 13.95,
    z: 7.15,
    yaw: Math.PI / 2,
    // Behind the chair: the clip turns the sitter along the approach, so it faces the desk,
    // and a body standing beside the chair would overlap the desk.
    useX: 13.3,
    useZ: 7.15,
    block: { sx: 0.42, sz: 0.46 },
    servings: null,
  },
  {
    id: "birch-bed",
    kind: "bed",
    chunkId: "birch-house",
    label: "Birch bed",
    x: -10.2,
    z: 10.15,
    yaw: 0,
    useX: -12.15,
    useZ: 10.15,
    block: { sx: 1.9, sz: 1.15 },
    servings: null,
  },
  {
    id: "birch-cupboard",
    kind: "cupboard",
    chunkId: "birch-house",
    label: "Birch cupboard",
    x: -16.35,
    z: 4.35,
    yaw: 0,
    useX: -14.7,
    useZ: 4.35,
    block: { sx: 0.7, sz: 0.55 },
    servings: 8,
  },
  {
    // Birch's wash: a basin on the north room's east wall, clear of the bed. (No mesh yet: the
    // view draws nothing here.)
    id: "birch-sink",
    kind: "sink",
    chunkId: "birch-house",
    label: "Birch sink",
    x: -7.45,
    z: 11.2,
    yaw: -Math.PI / 2,
    useX: -8.25,
    useZ: 11.2,
    block: { sx: 0.4, sz: 0.54 },
    servings: null,
  },
  {
    id: "cedar-bench",
    kind: "bench",
    chunkId: "cedar-house",
    label: "Cedar bench",
    x: -29,
    z: 8.3,
    yaw: 0,
    useX: -29,
    useZ: 6.85,
    block: { sx: 1.25, sz: 0.48 },
    servings: null,
  },
  {
    id: "cedar-cupboard",
    kind: "cupboard",
    chunkId: "cedar-house",
    label: "Cedar cupboard",
    x: -32.2,
    z: 5.35,
    yaw: 0,
    useX: -30.6,
    useZ: 5.35,
    block: { sx: 0.7, sz: 0.55 },
    servings: 6,
  },
  {
    id: "green-counter",
    kind: "counter",
    chunkId: "cinder-green",
    label: "Cafe counter",
    x: 25.6,
    z: 12.7,
    yaw: 0,
    useX: 25.6,
    useZ: 11.15,
    block: { sx: 2.2, sz: 0.62 },
    servings: null,
  },
  {
    id: "green-bench",
    kind: "bench",
    chunkId: "cinder-green",
    label: "Park bench",
    x: 22.4,
    z: 4.15,
    yaw: 0,
    useX: 22.4,
    useZ: 3.15,
    block: { sx: 1.3, sz: 0.48 },
    servings: null,
  },
  {
    id: "maple-bed",
    kind: "bed",
    chunkId: "maple-house",
    label: "Maple bed",
    x: 13.4,
    z: -21.2,
    yaw: 0,
    useX: 13.4,
    useZ: -19.3,
    block: { sx: 1.15, sz: 1.85 },
    servings: null,
  },
  {
    id: "maple-cupboard",
    kind: "cupboard",
    chunkId: "maple-house",
    label: "Maple cupboard",
    x: 5.6,
    z: -21.6,
    yaw: 0,
    useX: 7.1,
    useZ: -21.6,
    block: { sx: 0.7, sz: 0.55 },
    servings: 6,
  },
  {
    // Maple's wash: a basin on the west wall, between the door and the cupboard. (No mesh yet:
    // the view draws nothing here.)
    id: "maple-sink",
    kind: "sink",
    chunkId: "maple-house",
    label: "Maple sink",
    x: 4.55,
    z: -17.4,
    yaw: Math.PI / 2,
    useX: 5.35,
    useZ: -17.4,
    block: { sx: 0.4, sz: 0.54 },
    servings: null,
  },
  {
    id: "willow-bed",
    kind: "bed",
    chunkId: "willow-house",
    label: "Willow bed",
    x: -9.2,
    z: -21.1,
    yaw: 0,
    useX: -9.2,
    useZ: -19.2,
    block: { sx: 1.15, sz: 1.85 },
    servings: null,
  },
  {
    id: "willow-cupboard",
    kind: "cupboard",
    chunkId: "willow-house",
    label: "Willow cupboard",
    x: -16.3,
    z: -21.5,
    yaw: 0,
    useX: -14.7,
    useZ: -21.5,
    block: { sx: 0.7, sz: 0.55 },
    servings: 6,
  },
  {
    id: "moss-bed",
    kind: "bed",
    chunkId: "moss-house",
    label: "Moss bed",
    x: -25.6,
    z: -20.2,
    yaw: 0,
    useX: -25.6,
    useZ: -18.3,
    block: { sx: 1.15, sz: 1.85 },
    servings: null,
  },
  {
    id: "moss-cupboard",
    kind: "cupboard",
    chunkId: "moss-house",
    label: "Moss cupboard",
    x: -32.3,
    z: -20.5,
    yaw: 0,
    useX: -30.7,
    useZ: -20.5,
    block: { sx: 0.7, sz: 0.55 },
    servings: 5,
  },
  {
    id: "orchard-bed",
    kind: "bed",
    chunkId: "orchard-house",
    label: "Orchard bed",
    x: 29.4,
    z: -20.2,
    yaw: 0,
    useX: 29.4,
    useZ: -18.3,
    block: { sx: 1.15, sz: 1.85 },
    servings: null,
  },
  {
    id: "orchard-cupboard",
    kind: "cupboard",
    chunkId: "orchard-house",
    label: "Orchard cupboard",
    x: 21.6,
    z: -20.5,
    yaw: 0,
    useX: 23.2,
    useZ: -20.5,
    block: { sx: 0.7, sz: 0.55 },
    servings: 5,
  },
  {
    id: "ash-bedroom-bookcase",
    kind: "bookcase",
    chunkId: "ash-house",
    label: "Bedroom bookcase",
    x: 16,
    z: 3.2,
    yaw: 0,
    useX: 15.2,
    useZ: 3.2,
    block: { sx: BOOKCASE.sx, sz: BOOKCASE.sz },
    servings: null,
  },
] satisfies PropTemplate[]).map(seatProp).concat(
  // Up in the Ash loft (its footprints block the upper story's walk, not the ground grid).
  ASH_LOFT_PIECES.map((piece) => ({ ...piece, chunkId: "ash-house", block: { ...piece.block }, servings: null, story: 1 })),
);

/** The authored pieces that stand on the ground story. */
export const GROUND_PROPS: readonly PropTemplate[] = PROP_TEMPLATES.filter((prop) => (prop.story ?? 0) === 0);

/**
 * Ash House pieces that are not usable props. The kitchen counter, the dining table and the
 * chair pulled up to it are usable props now (ash-counter, ash-table, ash-seat) and block
 * through their own footprints.
 */
export const ASH_SOLIDS: { x: number; z: number; sx: number; sz: number }[] = [
  // The front lawn's flower beds, the curb bin and the planter pot: nobody walks through them
  // or stands in them to use the grill or the bench.
  ...ASH_FLOWER_BEDS.map((bed) => ({ x: bed.x, z: bed.z, ...FLOWER_BED_SIZE })),
  { x: 12.55, z: 1.78, sx: 0.52, sz: 0.46 },
  { x: 6.55, z: 2.6, sx: 0.5, sz: 0.5 },
];

type Footprint = { x: number; z: number; sx: number; sz: number };

const SOLID_FOOTPRINTS: Footprint[] = [
  ...GROUND_PROPS.flatMap((prop) => (prop.block ? [{ x: prop.x, z: prop.z, sx: prop.block.sx, sz: prop.block.sz }] : [])),
  ...ASH_SOLIDS,
];

function circleHitsFootprint(x: number, z: number, radius: number, box: Footprint): boolean {
  const nearestX = Math.max(box.x - box.sx / 2, Math.min(x, box.x + box.sx / 2));
  const nearestZ = Math.max(box.z - box.sz / 2, Math.min(z, box.z + box.sz / 2));
  const dx = x - nearestX;
  const dz = z - nearestZ;
  return dx * dx + dz * dz <= radius * radius;
}

/** True when a body overlaps a furnishing footprint. Radius 0 is the box itself. */
export function footprintBlocks(x: number, z: number, radius = 0): boolean {
  for (const box of SOLID_FOOTPRINTS) {
    if (radius <= 0) {
      if (Math.abs(x - box.x) <= box.sx / 2 && Math.abs(z - box.z) <= box.sz / 2) return true;
    } else if (circleHitsFootprint(x, z, radius, box)) return true;
  }
  return false;
}

/**
 * The street, matching art/blender/build_assets.py: asphalt from lip to lip
 * (NORTH_LIP, SOUTH_LIP), then a gutter, the curb and the walk slab out to the
 * lawn (WALK_REACH 2.18 m north, SOUTH_WALK_REACH 1.05 m south). The verge is
 * the lawn strip just behind each walk.
 */
export const ASPHALT = { minX: -42, maxX: 120, minZ: -9.5, maxZ: -3.18 };
export const NORTH_WALK = { minZ: -3.18, maxZ: -1.0 };
export const SOUTH_WALK = { minZ: -10.55, maxZ: -9.5 };
/** Lawn between the back of the north walk and the shared lane's edge. */
export const NORTH_VERGE = { minZ: -1.0, maxZ: 0.7 };
/** Lawn between the back of the south walk and the south facades. */
export const SOUTH_VERGE = { minZ: -11.85, maxZ: -10.6 };

/** Trunks only. Canopies are visual. Street trunks sit in the lawn strip just behind the north walk slab, clear of the lamp posts, never in a room or on asphalt. */
export const TREES: { x: number; z: number; scale: number }[] = [
  { x: 1.6, z: 8.2, scale: 1.05 },
  { x: 18.4, z: 10.2, scale: 1.15 },
  { x: -21.4, z: 6.4, scale: 0.95 },
  { x: -21.2, z: 12.4, scale: 1.2 },
  { x: 34.2, z: 9.2, scale: 1.25 },
  { x: 29.5, z: 18.4, scale: 1.05 },
  { x: 37.2, z: 16.2, scale: 0.9 },
  { x: 8.6, z: -0.1, scale: 1.05 },
  { x: 14.2, z: -0.4, scale: 0.9 },
  { x: -16.4, z: 0.05, scale: 1.1 },
  { x: -10.6, z: -0.3, scale: 0.95 },
  { x: -32.2, z: 0, scale: 1.05 },
  { x: 22.4, z: -0.2, scale: 1 },
  { x: 30.6, z: -0.4, scale: 1.15 },
  { x: -40, z: -0.05, scale: 1.2 },
  { x: 44, z: 0.1, scale: 1.1 },
  { x: 56, z: -0.25, scale: 1.05 },
  { x: 72, z: 0.05, scale: 0.95 },
  { x: 88, z: -0.45, scale: 1.1 },
  { x: 106.4, z: -0.15, scale: 1 },
  { x: 84.2, z: 9.35, scale: 0.85 },
  { x: 89.2, z: 9.45, scale: 0.95 },
];

/**
 * Stem positions for yard shrubs, as plant_yard and the open yards in
 * art/blender/build_assets.py place them. The mesh stem meets the ground here.
 */
export const SHRUBS: { x: number; z: number }[] = STRUCTURES.flatMap((structure) => {
  if (structure.kind !== "house" || structure.doorX === null) return [];
  const south = structure.minZ < 0;
  const sign = south ? 1 : -1;
  const front = south ? structure.maxZ : structure.minZ;
  const open = OPEN_YARD_SHRUB[structure.id];
  if (open) return [{ x: structure.doorX + open.dx, z: front + sign * open.out }];
  const span = structure.maxX - structure.minX;
  const spots: { x: number; z: number }[] = [];
  for (const t of [0.07, 0.18, 0.82, 0.94]) {
    const x = structure.minX + span * t;
    if (Math.abs(x - structure.doorX) < 1.5) continue;
    // Ash's two west shrubs stand back from the yard bench (the view moves them the same).
    const back = structure.id === "ash-house" && x < structure.doorX ? ASH_BENCH_SHRUB_SHIFT : 0;
    spots.push({ x, z: front + sign * (SHRUB_SETBACK + fenceOffset(structure.id) - HEDGE_SETBACK + back) });
  }
  spots.push({ x: structure.minX - 0.55, z: front + sign * SHRUB_END_SETBACK });
  spots.push({ x: structure.maxX + 0.55, z: front + sign * SHRUB_END_SETBACK });
  return spots;
});

/** On the verge, north of the walk and the shared lane. Kept in step with art/blender/build_assets.py. */
export const LAMPS: { x: number; z: number }[] = [
  { x: -26, z: 1.35 },
  { x: -8, z: 1.35 },
  { x: 6, z: 1.35 },
  { x: 20, z: 1.35 },
  { x: 34, z: 1.35 },
  { x: 48, z: 1.35 },
  { x: 62, z: 1.35 },
  { x: 76, z: 1.35 },
  { x: 90, z: 1.35 },
  { x: 104, z: 1.35 },
  { x: 118, z: 1.35 },
];

export const PLAY_STREAM_RADIUS = 70;
export const PLAY_STREAM_MARGIN = 12;

export function structureById(id: string): Structure | undefined {
  return STRUCTURES.find((s) => s.id === id);
}

export function chunkById(id: string): Chunk | undefined {
  return CHUNKS.find((c) => c.id === id);
}

export function distanceToAabb(x: number, z: number, box: Aabb): number {
  const dx = x < box.minX ? box.minX - x : x > box.maxX ? x - box.maxX : 0;
  const dz = z < box.minZ ? box.minZ - z : z > box.maxZ ? z - box.maxZ : 0;
  return Math.hypot(dx, dz);
}

export function chunkContaining(x: number, z: number): Chunk | null {
  let best: Chunk | null = null;
  let bestArea = Infinity;
  for (const chunk of CHUNKS) {
    const b = chunk.bounds;
    if (x >= b.minX && x <= b.maxX && z >= b.minZ && z <= b.maxZ) {
      const area = (b.maxX - b.minX) * (b.maxZ - b.minZ);
      if (area < bestArea) {
        best = chunk;
        bestArea = area;
      }
    }
  }
  return best;
}

export function insidePavilion(x: number, z: number): Structure | null {
  for (const s of STRUCTURES) {
    if (s.kind !== "pavilion") continue;
    if (x > s.minX && x < s.maxX && z > s.minZ && z < s.maxZ) return s;
  }
  return null;
}

export function insideClosedHouse(x: number, z: number): Structure | null {
  for (const s of STRUCTURES) {
    if (s.kind !== "house") continue;
    if (x > s.minX + 0.2 && x < s.maxX - 0.2 && z > s.minZ + 0.28 && z < s.maxZ - 0.2) return s;
  }
  return null;
}

export function pointBlocked(x: number, z: number): boolean {
  return pointBlockedExcept(x, z, null);
}

function circleHits(x: number, z: number, radius: number, cx: number, cz: number, sx: number, sz: number): boolean {
  const dx = Math.max(Math.abs(x - cx) - sx / 2, 0);
  const dz = Math.max(Math.abs(z - cz) - sz / 2, 0);
  return dx * dx + dz * dz <= radius * radius;
}

/**
 * The figure's body overlaps a baked obstacle. Door gaps stay open:
 * a circle at the middle of an Ash doorway does not reach the jambs.
 */
export function circleBlocked(x: number, z: number, radius: number, structureId: string | null = null): boolean {
  if (radius <= 0) return pointBlockedExcept(x, z, structureId);
  if (x < BOUNDS.minX || x >= BOUNDS.maxX || z < BOUNDS.minZ || z >= BOUNDS.maxZ) return true;
  for (const w of WALLS) {
    if (structureId && w.structureId === structureId) continue;
    if (circleHits(x, z, radius, w.x, w.z, w.sx, w.sz)) return true;
  }
  // Prop blocks and the Ash House solids that are not usable props.
  if (footprintBlocks(x, z, radius)) return true;
  for (const tree of TREES) {
    if (Math.hypot(x - tree.x, z - tree.z) < 0.32 + radius) return true;
  }
  for (const lamp of LAMPS) {
    if (Math.hypot(x - lamp.x, z - lamp.z) < 0.18 + radius) return true;
  }
  return false;
}

/** Skip one structure's baked walls. The edited shell supplies those instead. */
export function pointBlockedExcept(x: number, z: number, structureId: string | null): boolean {
  if (x < BOUNDS.minX || x >= BOUNDS.maxX || z < BOUNDS.minZ || z >= BOUNDS.maxZ) return true;
  for (const w of WALLS) {
    if (structureId && w.structureId === structureId) continue;
    if (Math.abs(x - w.x) <= w.sx / 2 && Math.abs(z - w.z) <= w.sz / 2) return true;
  }
  if (footprintBlocks(x, z)) return true;
  for (const tree of TREES) {
    if (Math.hypot(x - tree.x, z - tree.z) < 0.32) return true;
  }
  for (const shrub of SHRUBS) {
    if (Math.hypot(x - shrub.x, z - shrub.z) < 0.12) return true;
  }
  for (const lamp of LAMPS) {
    if (Math.hypot(x - lamp.x, z - lamp.z) < 0.18) return true;
  }
  return false;
}
