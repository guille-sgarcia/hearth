import { drawMarks } from "../economy/money.ts";
import { DAY_SIM_SECONDS, WEEK_SIM_SECONDS } from "../economy/time.ts";
import { insideClosedHouse, STRUCTURES } from "./layout";
import { applyStream } from "./stream";
import { cancelAction } from "./actions";
import type { Tenure, World } from "./types";

/**
 * A household rents or owns the house it already lives in.
 * Rent leaves the purse when the city clock reaches the next due time.
 * A bill the purse cannot meet stays visible inside that home.
 * A larger footprint costs more to rent and more to buy.
 * Playing another household stays in this city. Nothing loads a lot.
 */

/** How often the neighborhood clock bills a rented home. */
export const HOME_RENT_PERIOD = DAY_SIM_SECONDS;

/** Floor area of a house, in square metres. Zero when the id is not a house. */
export function houseSpan(homeChunkId: string): number {
  const structure = STRUCTURES.find((item) => item.id === homeChunkId && item.kind === "house");
  if (!structure) return 0;
  const width = structure.maxX - structure.minX;
  const depth = structure.maxZ - structure.minZ;
  return Math.round(width * depth);
}

/** Marks the clock takes each rent period. A larger house costs more. */
export function rentMarks(homeChunkId: string): number {
  const span = houseSpan(homeChunkId);
  if (span <= 0) return 1;
  return Math.max(1, Math.round(span / 12));
}

/** Marks to buy the house. The same size order as the rent. */
export function purchaseMarks(homeChunkId: string): number {
  return rentMarks(homeChunkId) * 4;
}

export function rentPeriodLabel(periodSeconds: number): string {
  if (periodSeconds === DAY_SIM_SECONDS) return "a day";
  if (periodSeconds === WEEK_SIM_SECONDS) return "a week";
  return "each bill";
}

/**
 * Missed rent, while the played member of that home is inside it.
 * Empty when the purse met the bill, the home is owned, or they are not in the house.
 * The amount is what the household purse still owes.
 */
export function rentNote(world: World, householdId: string): string {
  const home = world.households.find((item) => item.id === householdId);
  if (!home || home.tenure !== "rent") return "";
  const shared = world.economy?.households.find((item) => item.id === householdId);
  if (!shared || shared.weeklyRentMarks <= 0 || shared.arrears <= 0) return "";
  const player = world.agents.find((agent) => agent.role === "player" && agent.householdId === householdId);
  if (!player || insideClosedHouse(player.x, player.z)?.id !== home.homeChunkId) return "";
  return `Rent unpaid · ${shared.arrears}`;
}

export type TenureResult = { ok: true; detail: string } | { ok: false; reason: string };

function mirrorPurses(world: World): void {
  for (const home of world.economy.households) {
    for (const agent of world.agents) {
      if (agent.householdId === home.id) agent.money = home.marks;
    }
  }
}

/** Rent this home, or buy it from the purse. The household does not move. */
export function setTenure(world: World, householdId: string, tenure: Tenure): TenureResult {
  const home = world.households.find((item) => item.id === householdId);
  const economyHome = world.economy?.households.find((item) => item.id === householdId);
  if (!home || !economyHome) return { ok: false, reason: "No such household" };
  const rent = rentMarks(home.homeChunkId);
  const already =
    home.tenure === tenure && (tenure === "own" ? economyHome.weeklyRentMarks === 0 : economyHome.weeklyRentMarks === rent);
  if (already) return { ok: true, detail: tenure === "own" ? `${home.name} is owned` : `${home.name} is rented` };

  let next = economyHome;
  if (tenure === "own") {
    const cost = purchaseMarks(home.homeChunkId);
    if (next.marks < cost) return { ok: false, reason: `The purse cannot buy ${home.name}` };
    next = { ...drawMarks(next, cost).household, weeklyRentMarks: 0 };
  } else {
    next = { ...next, weeklyRentMarks: rent };
  }
  world.economy = {
    ...world.economy,
    leases: world.economy.leases.map((lease) =>
      lease.placeId === next.residencePlaceId ? { ...lease, weeklyRentMarks: next.weeklyRentMarks } : lease,
    ),
    households: world.economy.households.map((item) => (item.id === next.id ? next : item)),
  };
  home.tenure = tenure;
  mirrorPurses(world);
  return { ok: true, detail: tenure === "own" ? `Bought ${home.name}` : `${home.name} is rented` };
}

/**
 * Play another household in the same city.
 * People stay where they are. The camera follows the new player. No lot loads.
 */
export function switchHousehold(world: World, householdId: string): TenureResult {
  const home = world.households.find((item) => item.id === householdId);
  if (!home) return { ok: false, reason: "No such household" };
  const next = world.agents.find((agent) => home.memberIds.includes(agent.id));
  if (!next) return { ok: false, reason: `${home.name} is empty` };
  if (next.role !== "player") {
    for (const agent of world.agents) {
      if (agent.role === "player") agent.role = "resident";
    }
    next.role = "player";
    // Cancelled properly: cleared by hand, the piece they were walking to stayed claimed for good.
    cancelAction(world, next);
    next.queue = undefined;
  }
  applyStream(world);
  return { ok: true, detail: `Playing ${home.name}` };
}

/** Saves from before tenure: a free lease is owned, anything else is rented. */
export function ensureTenure(world: World): void {
  for (const home of world.households) {
    if (home.tenure === "rent" || home.tenure === "own") continue;
    const shared = world.economy?.households.find((item) => item.id === home.id);
    home.tenure = shared && shared.weeklyRentMarks === 0 ? "own" : "rent";
  }
}
