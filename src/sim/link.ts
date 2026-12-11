import { localToCity } from "../building/geom.ts";
import { publishHousehold } from "./build-life";
import { createHousehold } from "../building/sample.ts";
import { BuildingSession } from "../building/session.ts";
import type { FloorFinish, HouseholdModel, WallSegment } from "../building/model.ts";
import { deriveRooms } from "../building/rooms.ts";
import {
  CAREERS,
  DEFAULT_BUDGET_SHARES,
  ELLISON_STARTING_MARKS,
} from "../economy/catalog.ts";
import { HOME_RENT_PERIOD, rentMarks } from "./housing";
import { addEnvelopes, allocate, buildHousehold, drawMarks } from "../economy/money.ts";
import { advance, createEconomy } from "../economy/simulate.ts";
import type { EconomyState, Presence } from "../economy/types.ts";
import { influenceOn } from "../../relationships/src/behavior.ts";
import { addPerson, addPlace, arrive, createCity } from "../../relationships/src/city.ts";
import { applyInteraction } from "../../relationships/src/interactions.ts";
import type { CityRelationships, InteractionKind } from "../../relationships/src/types.ts";
import { LANE_JOBS, WORKPLACE_PLACES } from "./lane-jobs";
import { STRUCTURES, chunkContaining } from "./layout";
import type { Agent, World } from "./types";
import { workSiteById } from "./workplaces";

const HOUSEHOLD_ID = "ash";
const STREET_PLACE = "cinder-street";

const LOT_ANCHOR = { x: 34, z: 9, yaw: 0 };

/**
 * Purse, bonds, and the build lot for the neighborhood the player is walking.
 * Routes live in `street-map`. This does not load a second scene.
 */
export function attachModules(world: World): void {
  world.economy = createNeighborhoodEconomy(world);
  world.economyRemainder = 0;
  world.bondCity = createNeighborhoodBonds(world);
  world.building = emptyLot();
  world.buildRevision = 0;
  mirrorPurse(world);
}

function careerAt(workplaceId: string): string | undefined {
  return workSiteById(workplaceId)?.careerId;
}

/**
 * The street already pays this career for the hour.
 * Standing the station does, and so does leaving that shift running.
 * The economy must not pay the same hour again for being in the room.
 */
function streetPaysCareer(world: World, careerId: string): boolean {
  for (const agent of world.agents) {
    const action = agent.action;
    if (action?.type === "shift" && careerAt(action.workplaceId) === careerId) return true;
  }
  for (const post of world.duties?.posts ?? []) {
    if (post.attendance !== "alone" || careerAt(post.workplaceId) !== careerId) continue;
    const stood = world.agents.some(
      (agent) => agent.action?.type === "shift" && agent.action.workplaceId === post.workplaceId,
    );
    if (!stood) return true;
  }
  return false;
}

/** Positions for economy wages. Skip a worker whose street shift already pays that career. */
function wagePresences(world: World): Presence[] {
  const paidOnStreet = new Set<string>();
  for (const home of world.economy.households) {
    for (const job of home.employments) {
      if (streetPaysCareer(world, job.careerId)) paidOnStreet.add(job.characterId);
    }
  }
  return world.agents
    .filter((agent) => !paidOnStreet.has(agent.id))
    .map((agent) => ({ characterId: agent.id, x: agent.x, z: agent.z }));
}

/** Hand elapsed neighborhood time to the economy and copy the purse onto the household. */
export function syncPurse(world: World, elapsedSimSeconds: number): void {
  if (!Number.isFinite(elapsedSimSeconds) || elapsedSimSeconds < 0) return;
  // Simple money is one purse. The shift pays the wage. Rent still comes due.
  // Tracked money also pays for standing inside the workplace, once.
  world.economyRemainder += elapsedSimSeconds;
  const whole = Math.floor(world.economyRemainder);
  if (whole > 0) {
    world.economyRemainder -= whole;
    // Tracked money pays for standing inside the workplace.
    // Simple money pays that same hour from the shift, so the economy skips a career the street already paid.
    const presences = world.moneyMode === "tracked"
      ? world.agents.map((agent) => ({ characterId: agent.id, x: agent.x, z: agent.z }))
      : wagePresences(world);
    world.economy = advance(world.economy, presences, whole);
  }
  mirrorPurse(world);
}

/**
 * Pay a wage into the purse the agent's household shares, and write it on the ledger.
 * `simSeconds` is the block of work the marks came from.
 */
export function creditWage(
  world: World,
  agent: Agent,
  marks: number,
  placeId: string,
  stepId: string,
  simSeconds: number,
): void {
  depositWage(world, agent, marks);
  if (!world.economy || marks <= 0) return;
  const at = Math.max(0, Math.floor(((world.clock.day - 1) * 1440 + world.clock.minute) * 60));
  world.economy = {
    ...world.economy,
    ledger: world.economy.ledger.concat({
      kind: "wage",
      at,
      householdId: agent.householdId,
      characterId: agent.id,
      placeId,
      stepId,
      marks,
      simSeconds,
    }),
  };
}

/** Pay a wage earned on the street into the purse the agent's household shares. */
export function depositWage(world: World, agent: Agent, marks: number): void {
  const household = world.economy?.households.find((item) => item.id === agent.householdId);
  if (!household) {
    agent.money += marks;
    return;
  }
  const paid = {
    ...household,
    marks: household.marks + marks,
    envelopes: addEnvelopes(household.envelopes, allocate(marks, household.budgetShares)),
  };
  world.economy = {
    ...world.economy,
    households: world.economy.households.map((item) => (item.id === household.id ? paid : item)),
  };
  mirrorPurse(world);
}

/**
 * Take marks from the purse the agent's household shares.
 * A short purse is left as it was.
 */
export function spendPurse(world: World, agent: Agent, marks: number, placeId: string, actionId: string): boolean {
  if (!world.economy || !Number.isSafeInteger(marks) || marks <= 0) return false;
  const household = world.economy.households.find((item) => item.id === agent.householdId);
  if (!household) return false;
  const drawn = drawMarks(household, marks);
  if (drawn.unpaid > 0) return false;
  const at = Math.max(0, Math.floor(((world.clock.day - 1) * 1440 + world.clock.minute) * 60));
  world.economy = {
    ...world.economy,
    households: world.economy.households.map((item) => (item.id === household.id ? drawn.household : item)),
    ledger: world.economy.ledger.concat({
      kind: "spend",
      at,
      householdId: household.id,
      characterId: agent.id,
      actionId,
      placeId,
      marks,
    }),
  };
  mirrorPurse(world);
  return true;
}

export function purseMarks(world: World): number {
  return world.economy.households.find((household) => household.id === HOUSEHOLD_ID)?.marks ?? 0;
}

/** Label from the relationship graph, for the existing bonds list. */
export function bondTitle(world: World, fromId: string, toId: string): string {
  let label: string;
  try {
    label = influenceOn(world.bondCity, fromId, toId).label;
  } catch {
    // Someone the graph does not know yet: a neutral label rather than a stopped frame.
    return "Acquaintance";
  }
  return label.charAt(0).toUpperCase() + label.slice(1);
}

function bondTraits(agent: Agent) {
  return {
    sociability: agent.traits.sociability * 2 - 1,
    diligence: agent.traits.diligence * 2 - 1,
    nightOwl: agent.traits.nightOwl ? 0.6 : -0.4,
  };
}

/** Put a new resident into the relationship graph, at home. A person already there is left alone. */
export function addBondPerson(world: World, agent: Agent): void {
  if (!world.bondCity) return;
  if (world.bondCity.people.some((p) => p.id === agent.id)) return;
  let city = addPerson(world.bondCity, { id: agent.id, householdId: agent.householdId, traits: bondTraits(agent) });
  city = arrive(city, agent.id, agent.homeChunkId, clockSeconds(world));
  world.bondCity = city;
}

/** Every agent of the world is in the relationship graph (repairs saves made before residents were added to it). */
export function ensureBondPeople(world: World): void {
  for (const agent of world.agents) addBondPerson(world, agent);
}

/** Record a meeting where the two people already are. `kind` is the bond-graph name for it. */
export function noteMeeting(world: World, actorId: string, targetId: string, kind: InteractionKind = "pleasant_talk"): void {
  const actor = world.agents.find((agent) => agent.id === actorId);
  const target = world.agents.find((agent) => agent.id === targetId);
  if (!actor || !target) return;
  addBondPerson(world, actor);
  addBondPerson(world, target);
  const placeId = meetingPlace(actor, target);
  // The graph's time only runs forward: a clock set back (a loaded save, a debug jump) is
  // recorded at the latest time either person was placed, not before it.
  let simSeconds = clockSeconds(world);
  for (const person of world.bondCity.people) {
    if (person.id === actorId || person.id === targetId) simSeconds = Math.max(simSeconds, person.placeSinceSeconds ?? 0);
  }
  let city = arrive(world.bondCity, actorId, placeId, simSeconds);
  city = arrive(city, targetId, placeId, simSeconds);
  world.bondCity = applyInteraction(city, {
    placeId,
    actorId,
    targetId,
    kind,
    simSeconds,
  }).city;
}

/**
 * Call the building tools without leaving the street.
 * The first call closes a room on Cinder Green and sets a seat in it.
 * Later calls add a table, then change the floor the player can see.
 * (No key calls it any more: B opens build mode, which replaced it in play. It stays as the
 * scripted path the link tests drive the building tools through.)
 */
export function callStreetTool(world: World): string {
  const session = new BuildingSession("cinder-lane", world.building);
  let message: string;
  if (session.model.walls.length === 0) {
    session.setTool("wall");
    for (const wall of lotWalls()) {
      const added = session.addWall(wall);
      if (!added.ok) return added.issues.map((issue) => issue.message).join("; ");
    }
    const room = deriveRooms(session.model)[0];
    if (!room) return "The walls did not close a room";
    session.setTool("floor");
    const floored = session.setFloor(room.id, "oak");
    if (!floored.ok) return floored.issues.map((issue) => issue.message).join("; ");
    session.setTool("seat");
    const seat = session.addFurniture({
      id: "lane-seat",
      kind: "seat",
      position: { x: 2, z: 2 },
      rotation: 0,
      footprint: { width: 0.6, depth: 0.6 },
    });
    if (!seat.ok) return seat.issues.map((issue) => issue.message).join("; ");
    message = "Seat placed on Cinder Green";
  } else if (!session.model.furniture.some((piece) => piece.id === "lane-table")) {
    session.setTool("table");
    const table = session.addFurniture({
      id: "lane-table",
      kind: "table",
      position: { x: 2, z: 1.15 },
      rotation: 0,
      footprint: { width: 0.7, depth: 0.7 },
    });
    if (!table.ok) return table.issues.map((issue) => issue.message).join("; ");
    message = "Table placed on Cinder Green";
  } else {
    const room = deriveRooms(session.model)[0];
    if (!room) return "No room to refinish";
    const current = session.model.floorFinishes[room.id] ?? "oak";
    const next: FloorFinish = current === "oak" ? "tile" : current === "tile" ? "painted" : "oak";
    session.setTool("floor");
    const floored = session.setFloor(room.id, next);
    if (!floored.ok) return floored.issues.map((issue) => issue.message).join("; ");
    message = `Floor changed to ${next}`;
  }
  world.building = session.model;
  world.buildRevision += 1;
  publishHousehold(world);
  return message;
}

export function streetPieceCity(model: HouseholdModel, local: { x: number; z: number }): { x: number; z: number } {
  return localToCity(model.cityAnchor, local);
}

function mirrorPurse(world: World): void {
  if (!world.economy) return;
  for (const home of world.economy.households) {
    for (const agent of world.agents) {
      if (agent.householdId === home.id) agent.money = home.marks;
    }
  }
}

function clockSeconds(world: World): number {
  return Math.max(0, Math.floor(((world.clock.day - 1) * 1440 + world.clock.minute) * 60));
}

function meetingPlace(actor: Agent, target: Agent): string {
  const left = chunkContaining(actor.x, actor.z)?.id ?? STREET_PLACE;
  const right = chunkContaining(target.x, target.z)?.id ?? STREET_PLACE;
  return left === right ? left : STREET_PLACE;
}

const BIRCH_STARTING_MARKS = 22;
const MAPLE_MARKS = 22;

function employmentFor(memberIds: readonly string[]) {
  return LANE_JOBS.filter((job) => memberIds.includes(job.characterId)).map((job) => ({
    characterId: job.characterId,
    careerId: job.careerId,
    workplacePlaceId: job.workplaceId,
    stepIndex: 0,
    blocksOnStep: 0,
    bankedSimSeconds: 0,
  }));
}

function billedRent(world: World, homeChunkId: string): number {
  const home = world.households.find((item) => item.homeChunkId === homeChunkId);
  if (home?.tenure === "own") return 0;
  return rentMarks(homeChunkId);
}

function residencePoint(id: string): { x: number; z: number } {
  const structure = STRUCTURES.find((item) => item.id === id);
  if (!structure) return { x: 0, z: 0 };
  return { x: (structure.minX + structure.maxX) / 2, z: (structure.minZ + structure.maxZ) / 2 };
}

function createNeighborhoodEconomy(world: World): EconomyState {
  const minute = ((world.clock.day - 1) * 1440 + world.clock.minute) * 60;
  const members = (id: string): string[] => world.households.find((item) => item.id === id)?.memberIds ?? [];
  const ashRent = billedRent(world, "ash-house");
  const birchRent = billedRent(world, "birch-house");
  const mapleRent = billedRent(world, "maple-house");
  const ashMembers = members(HOUSEHOLD_ID);
  const birchMembers = members("birch");
  const ash = buildHousehold({
    id: HOUSEHOLD_ID,
    residencePlaceId: "ash-house",
    memberIds: ashMembers,
    marks: ELLISON_STARTING_MARKS,
    weeklyRentMarks: ashRent,
    budgetShares: DEFAULT_BUDGET_SHARES,
    employments: employmentFor(ashMembers),
  });
  const birch = buildHousehold({
    id: "birch",
    residencePlaceId: "birch-house",
    memberIds: birchMembers,
    marks: BIRCH_STARTING_MARKS,
    weeklyRentMarks: birchRent,
    budgetShares: DEFAULT_BUDGET_SHARES,
    employments: employmentFor(birchMembers),
  });
  const maple = buildHousehold({
    id: "maple",
    residencePlaceId: "maple-house",
    memberIds: members("maple"),
    marks: MAPLE_MARKS,
    weeklyRentMarks: mapleRent,
    budgetShares: DEFAULT_BUDGET_SHARES,
    employments: [],
  });
  const ashAt = residencePoint("ash-house");
  const mapleAt = residencePoint("maple-house");
  return createEconomy({
    clockSimSeconds: Math.floor(minute),
    rentPeriodSimSeconds: HOME_RENT_PERIOD,
    city: {
      id: "cinder-lane",
      name: "Cinder Lane",
      places: [
        { id: "ash-house", name: "Ash House", kind: "residence", x: ashAt.x, z: ashAt.z, radius: 8 },
        { id: "birch-house", name: "Birch House", kind: "residence", x: residencePoint("birch-house").x, z: residencePoint("birch-house").z, radius: 8 },
        { id: "maple-house", name: "Maple House", kind: "residence", x: mapleAt.x, z: mapleAt.z, radius: 8 },
        ...WORKPLACE_PLACES,
      ],
    },
    careers: CAREERS,
    actions: [],
    households: [ash, birch, maple],
    leases: [
      { placeId: "ash-house", weeklyRentMarks: ashRent, occupantHouseholdId: HOUSEHOLD_ID },
      { placeId: "birch-house", weeklyRentMarks: birchRent, occupantHouseholdId: "birch" },
      { placeId: "maple-house", weeklyRentMarks: mapleRent, occupantHouseholdId: "maple" },
    ],
    stalls: [],
  });
}

function createNeighborhoodBonds(world: World): CityRelationships {
  let city = createCity("cinder-lane");
  const houses = ["ash-house", "birch-house", "cedar-house", "maple-house", "willow-house", "moss-house", "orchard-house"];
  for (const id of houses) {
    const home = world.households.find((item) => item.homeChunkId === id);
    city = addPlace(city, { id, name: id, kind: "residence", householdId: home?.id ?? HOUSEHOLD_ID });
  }
  city = addPlace(city, { id: STREET_PLACE, name: "Cinder Lane", kind: "park" });
  city = addPlace(city, { id: "cinder-green", name: "Cinder Green", kind: "park" });
  for (const agent of world.agents) {
    city = addPerson(city, { id: agent.id, householdId: agent.householdId, traits: bondTraits(agent) });
    const visiting = world.visits.find((visit) => visit.guestId === agent.id);
    const host = visiting ? world.households.find((home) => home.id === visiting.hostHouseholdId) : undefined;
    city = arrive(city, agent.id, host?.homeChunkId ?? agent.homeChunkId, 0);
  }
  const meet = (actorId: string, targetId: string, kind: InteractionKind, simSeconds: number) => {
    city = applyInteraction(city, { placeId: "ash-house", actorId, targetId, kind, simSeconds }).city;
  };
  meet("jonah", "mira", "pleasant_talk", 1);
  meet("jonah", "mira", "pleasant_talk", 2);
  meet("adele", "mira", "pleasant_talk", 3);
  meet("mira", "ren", "greet", 4);
  meet("adele", "jonah", "greet", 5);
  meet("jonah", "ren", "greet", 6);
  meet("adele", "ren", "greet", 7);
  return city;
}

function emptyLot(): HouseholdModel {
  const model = createHousehold("lane-tools", "cinder-green");
  model.cityAnchor = { ...LOT_ANCHOR };
  return model;
}

function lotWalls(): WallSegment[] {
  const span = (id: string, x1: number, z1: number, x2: number, z2: number): WallSegment => ({
    id,
    a: { x: x1, z: z1 },
    b: { x: x2, z: z2 },
    thickness: 0.22,
    height: 2.4,
    exterior: "clapboard",
  });
  return [
    span("lot-south", 0.5, 0.5, 3.5, 0.5),
    span("lot-east", 3.5, 0.5, 3.5, 3.5),
    span("lot-north", 3.5, 3.5, 0.5, 3.5),
    span("lot-west", 0.5, 3.5, 0.5, 0.5),
  ];
}
