import { localToCity } from "../building/geom.ts";
import { cloneModel, type FurnitureKind, type FurniturePiece, type HouseholdModel, type Vec2, type WallSegment } from "../building/model.ts";
import { fieldFromModel, publishModel, setWalkField } from "../building/occupy.ts";
import { addAshLoft } from "../building/ash-loft.ts";
import { coverClosedRooms } from "../building/stories.ts";
import { tryAddWall } from "../building/validate.ts";
import { CITY_SHELF, KIT_SHELF } from "../building/catalog.ts";
import type { PursePort } from "../building/play.ts";
import { creditMarks, drawMarks } from "../economy/money.ts";
import { BOUNDS, STRUCTURES, WALLS, type Wall } from "./layout";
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

/** The name the shelf gave the piece (Writing desk, Garden bench), else its kind's. */
function pieceLabel(piece: FurniturePiece, fallback: string): string {
  const entry = [...KIT_SHELF, ...CITY_SHELF].find((item) => item.kind === piece.kind && (item.catalog ?? item.id) === (piece.catalog ?? item.id));
  return entry?.label ?? fallback;
}

function useOffset(piece: FurniturePiece): { x: number; z: number } {
  const reach = piece.footprint.depth / 2 + 0.45;
  return {
    x: piece.position.x + Math.sin(piece.rotation) * reach,
    z: piece.position.z + Math.cos(piece.rotation) * reach,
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

export function chargePurse(world: World, marks: number): boolean {
  if (marks <= 0) return true;
  const household = world.economy.households.find((item) => item.id === HOUSEHOLD_ID);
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
  const household = world.economy.households.find((item) => item.id === HOUSEHOLD_ID);
  if (!household) return;
  const next = creditMarks(household, marks);
  world.economy = {
    ...world.economy,
    households: world.economy.households.map((item) => (item.id === household.id ? next : item)),
  };
  mirror(world);
}

function mirror(world: World): void {
  const marks = world.economy.households.find((item) => item.id === HOUSEHOLD_ID)?.marks ?? 0;
  for (const agent of world.agents) {
    if (agent.householdId === HOUSEHOLD_ID) agent.money = marks;
  }
}

function objectFromPiece(model: HouseholdModel, piece: FurniturePiece): SimObject | null {
  const at = localToCity(model.cityAnchor, piece.position);
  const use = localToCity(model.cityAnchor, useOffset(piece));
  const prop = piece.kind === "prop" ? PROP_USE[piece.catalog ?? ""] : undefined;
  if (piece.kind === "prop" && !prop) return null;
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
  };
}

/**
 * The edit is the house: walls block steps, doors stay open, and a placed
 * bed, larder, desk, or seat is something a resident can walk to.
 */
export function publishHousehold(world: World): void {
  const model = world.building;
  if (!model || model.walls.length + (model.terrain?.length ?? 0) + (model.addresses?.length ?? 0) === 0) {
    setWalkField(null);
    world.objects = world.objects.filter((object) => !object.id.startsWith(BUILT));
    return;
  }
  publishModel(model);
  const before = new Map(world.objects.filter((object) => object.id.startsWith(BUILT)).map((object) => [object.id, object]));
  const built = model.furniture.map((piece) => objectFromPiece(model, piece)).filter((object): object is SimObject => object !== null);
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
  if (moved.size > 0) letGoOf(world, moved);
}

/**
 * A placed piece was moved or taken away: whoever was walking to it, waiting for it, or using
 * it stops where they are (no use is played out on a piece that is somewhere else now).
 */
function letGoOf(world: World, ids: ReadonlySet<string>): void {
  for (const agent of world.agents) {
    if (agent.queue?.some((item) => ids.has(item.objectId))) agent.queue = agent.queue.filter((item) => !ids.has(item.objectId));
    const action = agent.action;
    const target = action?.type === "use" ? action.objectId : action?.type === "go" && action.next.type === "use" ? action.next.objectId : null;
    if (target && ids.has(target)) agent.action = null;
  }
}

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
