import { localToCity } from "../building/geom.ts";
import { cloneModel, type FurnitureKind, type FurniturePiece, type HouseholdModel, type Vec2, type WallSegment } from "../building/model.ts";
import { fieldFromModel, heightStepBlocked, publishModel, setWalkField } from "../building/occupy.ts";
import { addAshLoft } from "../building/ash-loft.ts";
import { coverClosedRooms } from "../building/stories.ts";
import { tryAddWall } from "../building/validate.ts";
import { CITY_SHELF, KIT_SHELF } from "../building/catalog.ts";
import type { PursePort } from "../building/play.ts";
import { creditMarks, drawMarks } from "../economy/money.ts";
import { BOUNDS, CELL, STRUCTURES, WALLS, type Wall } from "./layout";
import { BODY_RADIUS, bodyBlocked, cellBlocked, cellCenter, cellOf } from "./grid";
import { doorFacesNorth } from "./steps";
import { promoteQueue, releaseObject, stopAction } from "./actions";
import { dropTargeted } from "./channels";
import type { Fixture, ObjectKind, SimObject, World } from "./types";

const HOUSEHOLD_ID = "ash";
const BUILT = "raised-";

const USE: Record<FurnitureKind, { kind: ObjectKind; fixture: Fixture; servings: number | null; verbLabel: string }> = {
  bed: { kind: "bed", fixture: "bed", servings: null, verbLabel: "Bed" },
  food_storage: { kind: "fridge", fixture: "larder", servings: 8, verbLabel: "Larder" },
  seat: { kind: "sofa", fixture: "seat", servings: null, verbLabel: "Seat" },
  table: { kind: "counter", fixture: "table", servings: null, verbLabel: "Table" },
  desk: { kind: "desk", fixture: "desk", servings: null, verbLabel: "Desk" },
  counter: { kind: "counter", fixture: "counter", servings: null, verbLabel: "Counter" },
  bench: { kind: "bench", fixture: "bench", servings: null, verbLabel: "Bench" },
  cupboard: { kind: "cupboard", fixture: "cupboard", servings: 6, verbLabel: "Cupboard" },
  sofa: { kind: "sofa", fixture: "lounge", servings: null, verbLabel: "Lounge" },
  prop: { kind: "bench", fixture: "bench", servings: null, verbLabel: "Prop" },
};

/**
 * Placed kitchen and yard props that do something, by their shelf stem. A prop not listed here
 * (a plant, a hood, a bin, a stem dropped into the props folder) is decor: it stands in the way
 * but offers nothing, so it is not published as a usable piece.
 */
const PROP_USE: Record<string, { kind: ObjectKind; fixture: Fixture; servings: number | null }> = {
  fridge: { kind: "fridge", fixture: "larder", servings: 8 },
  range: { kind: "counter", fixture: "counter", servings: null },
  microwave: { kind: "counter", fixture: "counter", servings: null },
  sink: { kind: "sink", fixture: "sink", servings: null },
  "lidded-grill": { kind: "grill", fixture: "grill", servings: null },
  "garden-bench": { kind: "bench", fixture: "bench", servings: null },
};

let SHELF: readonly (typeof KIT_SHELF)[number][] | null = null;

/** The name the shelf gave the piece (Writing desk, Garden bench), else its kind's. */
function pieceLabel(piece: FurniturePiece, fallback: string): string {
  const shelf = (SHELF ??= [...KIT_SHELF, ...CITY_SHELF]);
  const entry = shelf.find((item) => item.kind === piece.kind && (item.catalog ?? item.id) === (piece.catalog ?? item.id));
  return entry?.label ?? fallback;
}

/** How far out from the piece's edge the middle of a body stands to use it. */
const USE_REACH = 0.47;

/** The side a placed piece is used from: +1 the way it faces, -1 for the kit seat, whose backrest stands on its local +z side. */
function openSide(piece: FurniturePiece): 1 | -1 {
  return piece.kind === "seat" ? -1 : 1;
}

/** Where a placed piece is used from (local to the plot) when there is room: square on to the middle of its open side. */
export function useOffset(piece: FurniturePiece): { x: number; z: number } {
  const reach = (piece.footprint.depth / 2 + USE_REACH) * openSide(piece);
  return {
    x: piece.position.x + Math.sin(piece.rotation) * reach,
    z: piece.position.z + Math.cos(piece.rotation) * reach,
  };
}

/**
 * Where a body stands to use a placed piece, in the plan's own frame: in front of it, else at
 * either side, else behind it, the first spot with room for a whole body (checked against the
 * published walls and pieces). Null when none has room: the piece stands in a corner nobody can
 * get to.
 */
function useSpot(model: HouseholdModel, piece: FurniturePiece, walkable: Reach | null): Vec2 | null {
  const story = piece.story ?? 0;
  const sin = Math.sin(piece.rotation);
  const cos = Math.cos(piece.rotation);
  const halfD = piece.footprint.depth / 2;
  const halfW = piece.footprint.width / 2;
  const open = openSide(piece);
  // Front (its open side), then its sides, then the back.
  const sides: [number, number, number][] = [
    [sin * open, cos * open, halfD],
    [cos, -sin, halfW],
    [-cos, sin, halfW],
    [-sin * open, -cos * open, halfD],
  ];
  // Square on to the middle of a side first; then a little further out, or slid along it.
  for (const [dx, dz, half] of sides) {
    for (const out of [0, 0.12, 0.25]) {
      for (const slide of [0, -0.15, 0.15, -0.3, 0.3]) {
        const reach = half + USE_REACH + out;
        const local = { x: piece.position.x + dx * reach - dz * slide, z: piece.position.z + dz * reach + dx * slide };
        const city = localToCity(model.cityAnchor, local);
        if (bodyBlocked(city.x, city.z, BODY_RADIUS, story)) continue;
        // Room for a body is not enough: the spot must be one a walk from the door gets to
        // (not the far side of a wall, nor a pocket closed in by other pieces).
        if (walkable && story === 0 && !walkable.has(city.x, city.z)) continue;
        return local;
      }
    }
  }
  return null;
}

/** The ground-story cells a walk from the house's door reaches, round one house. */
export type Reach = { has(x: number, z: number): boolean };

/** How far round the house's walls the reach is measured (its yard). */
const REACH_YARD = 4;

/**
 * Flood the walk grid from just inside the adopted house's front door, over the house and its
 * yard, with the same rules a path keeps (no blocked cell, no step too high). Null when the plan
 * is no authored house with a door (its pieces are then judged by room for a body alone).
 */
export function houseReach(model: HouseholdModel): Reach | null {
  const structure = STRUCTURES.find((item) => item.id === model.adoptedStructureId);
  if (!structure || structure.doorX === null) return null;
  const north = doorFacesNorth(structure);
  const start = cellOf(structure.doorX, north ? structure.maxZ - 0.8 : structure.minZ + 0.8);
  const lo = cellOf(structure.minX - REACH_YARD, structure.minZ - REACH_YARD);
  const hi = cellOf(structure.maxX + REACH_YARD, structure.maxZ + REACH_YARD);
  const cols = hi.ix - lo.ix + 1;
  const rows = hi.iz - lo.iz + 1;
  const seen = new Uint8Array(cols * rows);
  const key = (ix: number, iz: number) => (ix < lo.ix || ix > hi.ix || iz < lo.iz || iz > hi.iz ? -1 : (iz - lo.iz) * cols + (ix - lo.ix));
  const stack: [number, number][] = [];
  // A cell is shut when a wall or piece comes within half a cell of its middle: a thin wall
  // between two cell centres still cuts the flood (the walk itself checks the whole body).
  const shut = (ix: number, iz: number) => {
    if (cellBlocked(ix, iz)) return true;
    const center = cellCenter(ix, iz);
    return bodyBlocked(center.x, center.z, CELL / 2, 0);
  };
  if (!shut(start.ix, start.iz)) {
    seen[key(start.ix, start.iz)] = 1;
    stack.push([start.ix, start.iz]);
  }
  while (stack.length > 0) {
    const [cx, cz] = stack.pop()!;
    for (const [dx, dz] of [[1, 0], [-1, 0], [0, 1], [0, -1]] as const) {
      const nx = cx + dx;
      const nz = cz + dz;
      const at = key(nx, nz);
      if (at < 0 || seen[at] || shut(nx, nz)) continue;
      if (heightStepBlocked(cellCenter(cx, cz), cellCenter(nx, nz))) continue;
      seen[at] = 1;
      stack.push([nx, nz]);
    }
  }
  return {
    has(x: number, z: number) {
      const cell = cellOf(x, z);
      const at = key(cell.ix, cell.iz);
      // Off the measured yard: not judged here.
      return at < 0 || seen[at] === 1;
    },
  };
}

/** The carriageway. Yard paths and rails stay off it. The verge can still be claimed. */
export function onSharedLane(point: Vec2): boolean {
  return point.x >= -42 && point.x <= 122 && point.z <= 0.7 && point.z >= -9.2;
}

export function addressRefusal(point: Vec2): string | null {
  if (point.x < BOUNDS.minX + 1 || point.x > BOUNDS.maxX - 1 || point.z < BOUNDS.minZ + 1 || point.z > BOUNDS.maxZ - 1) {
    return "That ground is off the city";
  }
  if (onSharedLane(point)) return "That is the shared lane";
  for (const structure of STRUCTURES) {
    if (point.x > structure.minX - 0.4 && point.x < structure.maxX + 0.4 && point.z > structure.minZ - 0.4 && point.z < structure.maxZ + 0.4) {
      return "That ground already has a house";
    }
  }
  return null;
}

export function toCity(model: HouseholdModel, point: Vec2): Vec2 {
  return localToCity(model.cityAnchor, point);
}

export function pursePort(world: World): PursePort {
  return {
    charge: (marks) => chargePurse(world, marks),
    refund: (marks) => refundPurse(world, marks),
  };
}

function purseHousehold(world: World) {
  const player = world.agents.find((agent) => agent.role === "player");
  const id = player?.householdId ?? HOUSEHOLD_ID;
  return (
    world.economy.households.find((item) => item.id === id) ??
    world.economy.households.find((item) => item.id === HOUSEHOLD_ID)
  );
}

export function chargePurse(world: World, marks: number): boolean {
  if (marks <= 0) return true;
  const household = purseHousehold(world);
  if (!household) return false;
  const drawn = drawMarks(household, marks);
  if (drawn.unpaid > 0) return false;
  world.economy = {
    ...world.economy,
    households: world.economy.households.map((item) => (item.id === household.id ? drawn.household : item)),
  };
  mirror(world);
  return true;
}

export function refundPurse(world: World, marks: number): void {
  if (marks <= 0) return;
  const household = purseHousehold(world);
  if (!household) return;
  const next = creditMarks(household, marks);
  world.economy = {
    ...world.economy,
    households: world.economy.households.map((item) => (item.id === household.id ? next : item)),
  };
  mirror(world);
}

function mirror(world: World): void {
  for (const home of world.economy.households) {
    for (const agent of world.agents) {
      if (agent.householdId === home.id) agent.money = home.marks;
    }
  }
}

function objectFromPiece(model: HouseholdModel, piece: FurniturePiece, walkable: Reach | null): SimObject | null {
  const prop = piece.kind === "prop" ? PROP_USE[piece.catalog ?? ""] : undefined;
  if (piece.kind === "prop" && !prop) return null;
  const at = localToCity(model.cityAnchor, piece.position);
  const spot = useSpot(model, piece, walkable);
  const reach = piece.footprint.depth / 2 + USE_REACH;
  const use = localToCity(model.cityAnchor, spot ?? { x: piece.position.x + Math.sin(piece.rotation) * reach, z: piece.position.z + Math.cos(piece.rotation) * reach });
  const spec = prop ? { ...prop, verbLabel: USE.prop.verbLabel } : USE[piece.kind];
  return {
    id: `${BUILT}${piece.id}`,
    kind: spec.kind,
    chunkId: model.adoptedStructureId ?? model.residencePlaceId,
    label: pieceLabel(piece, spec.verbLabel),
    fixture: spec.fixture,
    x: at.x,
    z: at.z,
    yaw: piece.rotation + model.cityAnchor.yaw,
    useX: use.x,
    useZ: use.z,
    block: { sx: piece.footprint.width, sz: piece.footprint.depth },
    servings: spec.servings,
    occupantId: null,
    story: piece.story ?? 0,
    ...(spot ? {} : { unreachable: true }),
  };
}

/**
 * The edit is the house: walls block steps, doors stay open, and a placed
 * bed, larder, desk, or seat is something a resident can walk to.
 */
export function publishHousehold(world: World): void {
  const model = world.building;
  // Nothing changed since this world last published (the same plan, at the same revision): the
  // walls, the walk field and the placed pieces stand as they are.
  const key = {
    world,
    model,
    revision: world.buildRevision,
    walls: model?.walls,
    furniture: model?.furniture,
    addresses: model?.addresses,
    terrain: model?.terrain,
    floors: model?.floors,
    stairs: model?.stairs,
  };
  const last = PUBLISHED;
  if (last && (Object.keys(key) as (keyof typeof key)[]).every((name) => last[name] === key[name])) return;
  PUBLISHED = key;
  const shell =
    (model?.walls.length ?? 0) +
    (model?.terrain?.length ?? 0) +
    (model?.addresses?.length ?? 0) +
    (model?.floors?.length ?? 0) +
    (model?.stairs.length ?? 0);
  if (!model || shell === 0) {
    setWalkField(null);
    world.objects = world.objects.filter((object) => !object.id.startsWith(BUILT));
    return;
  }
  publishModel(model);
  const before = new Map(world.objects.filter((object) => object.id.startsWith(BUILT)).map((object) => [object.id, object]));
  const walkable = model.furniture.length > 0 ? houseReach(model) : null;
  const built = model.furniture.map((piece) => objectFromPiece(model, piece, walkable)).filter((object): object is SimObject => object !== null);
  for (const claim of model.addresses ?? []) {
    built.push({
      id: `${BUILT}address-${claim.id}`,
      kind: "bench",
      chunkId: "cinder-street",
      label: claim.name,
      x: claim.x,
      z: claim.z,
      yaw: 0,
      useX: claim.x,
      useZ: claim.z + 0.8,
      block: null,
      servings: null,
      occupantId: null,
      story: 0,
    });
  }
  const moved = new Set<string>();
  for (const object of built) {
    const was = before.get(object.id);
    if (!was) continue;
    const same = Math.abs(was.x - object.x) < 1e-6 && Math.abs(was.z - object.z) < 1e-6 && Math.abs(was.yaw - object.yaw) < 1e-6 && (was.story ?? 0) === (object.story ?? 0);
    if (same) object.occupantId = was.occupantId;
    else moved.add(object.id);
  }
  for (const id of before.keys()) if (!built.some((object) => object.id === id)) moved.add(id);
  world.objects = world.objects.filter((object) => !object.id.startsWith(BUILT)).concat(built);
  if (moved.size > 0) letGoOf(world, moved, before);
}

/**
 * A placed piece was moved or taken away: whoever was walking to it, waiting for it, or using
 * it stops where they are (no use is played out on a piece that is somewhere else now).
 */
function letGoOf(world: World, ids: ReadonlySet<string>, before: ReadonlyMap<string, SimObject>): void {
  for (const agent of world.agents) {
    if (agent.queue?.some((item) => ids.has(item.objectId))) agent.queue = agent.queue.filter((item) => !ids.has(item.objectId));
    const action = agent.action;
    if (action?.type === "use" && ids.has(action.objectId)) {
      // Got up from where they were with the piece's own get-up (a sleeper wakes and dresses),
      // not snapped to standing; the piece is let go at once so it can be used where it is now.
      const queue = agent.queue;
      const was = before.get(action.objectId);
      stopAction(world, agent);
      agent.queue = queue;
      releaseObject(world, agent);
      if (agent.action?.type === "use" && was) agent.action.from = { ...was, occupantId: null };
    } else if (action?.type === "go" && action.next.type === "use" && ids.has(action.next.objectId)) {
      releaseObject(world, agent);
      dropTargeted(agent, ids);
      promoteQueue(world, agent);
    } else {
      // A meal in the hands can end when its table is taken away, and the sit stays.
      dropTargeted(agent, ids);
    }
  }
}

let PUBLISHED: Record<string, unknown> | null = null;

export function adoptWalls(structureId: string): Wall[] {
  return WALLS.filter((wall) => wall.structureId === structureId);
}

/** The baked house the player is standing in becomes the shell they edit. */
export function adoptStructure(model: HouseholdModel, structureId: string): HouseholdModel {
  let next = cloneModel(model);
  next.cityAnchor = { x: 0, z: 0, yaw: 0 };
  next.residencePlaceId = structureId;
  next.walls = [];
  next.openings = [];
  next.adoptedStructureId = structureId;
  for (const wall of adoptWalls(structureId)) {
    const alongX = wall.sx >= wall.sz;
    const a = alongX ? { x: wall.x - wall.sx / 2, z: wall.z } : { x: wall.x, z: wall.z - wall.sz / 2 };
    const b = alongX ? { x: wall.x + wall.sx / 2, z: wall.z } : { x: wall.x, z: wall.z + wall.sz / 2 };
    const length = Math.hypot(b.x - a.x, b.z - a.z);
    if (length < 0.35 || length > 40) continue;
    const segment: WallSegment = {
      id: `kept-${structureId}-${next.walls.length}`,
      a,
      b,
      thickness: Math.min(0.4, Math.max(0.12, Math.min(wall.sx, wall.sz))),
      height: Math.min(4.2, Math.max(0.9, wall.h)),
      exterior: wall.exterior ? "clapboard" : undefined,
      interior: "plaster",
      story: 0,
      paid: 0,
    };
    const added = tryAddWall(next, segment);
    if (added.ok) next = added.value;
  }
  next.adoptedStructureId = structureId;
  const covered = coverClosedRooms(next);
  for (const roof of covered.roofs ?? []) {
    if (roof.roomId) roof.paid = 0;
  }
  if (structureId === "ash-house") return addAshLoft(covered);
  return covered;
}

export { fieldFromModel };
