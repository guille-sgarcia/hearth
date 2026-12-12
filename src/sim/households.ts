import { STRUCTURES } from "./layout";
import { affinityBetween } from "./relationships";
import { cancelAction, notify } from "./actions";
import { phaseOf } from "./time";
import type { Agent, Household, SimObject, Visit, World } from "./types";

/** A neighbour lets you in when someone there already knows you at least this well. */
export const WELCOME_AFFINITY = 8;

export function householdById(world: World, id: string): Household | undefined {
  return world.households.find((home) => home.id === id);
}

export function householdOf(world: World, agentId: string): Household | undefined {
  const agent = world.agents.find((person) => person.id === agentId);
  return world.households.find((home) => home.id === agent?.householdId || home.memberIds.includes(agentId));
}

export function isGuest(world: World, guestId: string, hostHouseholdId: string): boolean {
  return world.visits.some((visit) => visit.guestId === guestId && visit.hostHouseholdId === hostHouseholdId);
}

/** Own rooms, a house they are visiting, or anywhere that is not a house. */
export function mayEnter(world: World, agent: Agent, object: SimObject): boolean {
  if (!object.chunkId.endsWith("-house")) return true;
  if (object.chunkId === agent.homeChunkId) return true;
  const host = world.households.find((home) => home.homeChunkId === object.chunkId);
  return host !== undefined && isGuest(world, agent.id, host.id);
}

/** Just outside the front door, on the lane side of the house. */
export function doorStep(chunkId: string): { x: number; z: number } | null {
  const house = STRUCTURES.find((item) => item.id === chunkId && item.kind === "house");
  if (!house || house.doorX === null) return null;
  const northOfLane = house.minZ > 0;
  return {
    x: house.doorX,
    z: northOfLane ? house.minZ - 1.15 : house.maxZ + 1.15,
  };
}

export function welcome(world: World, guest: Agent, hostHouseholdId: string): boolean {
  const home = householdById(world, hostHouseholdId);
  if (!home || home.memberIds.includes(guest.id)) return false;
  let best = 0;
  for (const id of home.memberIds) best = Math.max(best, affinityBetween(world, guest.id, id));
  return best >= WELCOME_AFFINITY;
}

/** One visit at a time. Arriving ends wherever they were a guest before. */
export function arriveGuest(world: World, guest: Agent, hostHouseholdId: string): boolean {
  if (!welcome(world, guest, hostHouseholdId)) return false;
  const home = householdById(world, hostHouseholdId);
  world.visits = world.visits.filter((visit) => visit.guestId !== guest.id);
  world.visits.push({ guestId: guest.id, hostHouseholdId, since: nowMinutes(world) });
  guest.memory.push({
    minute: world.clock.minute,
    day: world.clock.day,
    text: `Visiting ${home?.name ?? "a household"}`,
  });
  if (guest.memory.length > 10) guest.memory.shift();
  return true;
}

export function leaveGuest(world: World, guestId: string): void {
  world.visits = world.visits.filter((visit) => visit.guestId !== guestId);
}

/** Sim-minutes a visit lasts before the guest is seen out. */
export const VISIT_MINUTES = 180;

function nowMinutes(world: World): number {
  return world.clock.day * 1440 + world.clock.minute;
}

/** Late at night nobody is asked in, and every guest goes home. */
export function visitingHours(minute: number): boolean {
  return phaseOf(minute) !== "night";
}

/**
 * Visits end after VISIT_MINUTES, and at night. Once over, the guest no longer chooses the
 * host's beds or food; what they are doing there now is let finish. Deterministic: clock only.
 */
export function endVisits(world: World): void {
  if (world.visits.length === 0) return;
  const now = nowMinutes(world);
  const late = !visitingHours(world.clock.minute);
  const kept: Visit[] = [];
  for (const visit of world.visits) {
    // A visit from an older save, or seeded at the start, is timed from now.
    if (typeof visit.since !== "number" || !Number.isFinite(visit.since)) visit.since = now;
    if (!late && now - visit.since < VISIT_MINUTES) {
      kept.push(visit);
      continue;
    }
    const guest = world.agents.find((agent) => agent.id === visit.guestId);
    if (guest?.role === "player") notify(world, `Time to head home from ${householdById(world, visit.hostHouseholdId)?.name ?? "the visit"}`);
  }
  if (kept.length !== world.visits.length) world.visits = kept;
}

export type HostDoor = { householdId: string; name: string; x: number; z: number };

/** A neighbour's door close enough to knock. Their own front door does not count. */
export function nearestHostDoor(world: World, agent: Agent, reach = 1.8): HostDoor | null {
  let best: HostDoor | null = null;
  let bestDistance = reach;
  for (const home of world.households) {
    if (home.id === agent.householdId || isGuest(world, agent.id, home.id)) continue;
    const step = doorStep(home.homeChunkId);
    if (!step) continue;
    const distance = Math.hypot(step.x - agent.x, step.z - agent.z);
    if (distance < bestDistance) {
      bestDistance = distance;
      best = { householdId: home.id, name: home.name, x: step.x, z: step.z };
    }
  }
  return best;
}

/**
 * Play another household in the same street. The people, the clock, and anyone
 * already on a shift stay where they are. There is no second scene to load.
 * Returns the person now controlled.
 */
export function switchHousehold(world: World, householdId: string): Agent | null {
  const home = householdById(world, householdId);
  if (!home) return null;
  const next = home.memberIds
    .map((id) => world.agents.find((agent) => agent.id === id))
    .find((agent): agent is Agent => agent !== undefined);
  if (!next) return null;
  const current = world.agents.find((agent) => agent.role === "player");
  if (current && current.id !== next.id) {
    current.role = "resident";
    if (current.action?.type === "go" && current.action.next.type === "idle") current.action = null;
  }
  // (Through cancelAction, so a claimed piece at the walk's end is let go.)
  if (next.action?.type === "go") cancelAction(world, next);
  next.role = "player";
  world.control.wishX = 0;
  world.control.wishZ = 0;
  return next;
}
