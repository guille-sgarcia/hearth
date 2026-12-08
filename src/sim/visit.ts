import { runningActivities } from "./channels";
import { homeDoor } from "./commute";
import { chunkContaining, insideClosedHouse, STRUCTURES } from "./layout";
import { feelings } from "./social/model";
import type { Agent, World } from "./types";

/**
 * The menu calls a familiarity under 20 New.
 * A new neighbor is not asked in. The household already knows anyone at or above it.
 */
const KNOWN = 20;

/** Just inside a house's front door, the spot an asked-in neighbor walks to. */
export function doorInside(chunkId: string): { x: number; z: number } | null {
  const home = STRUCTURES.find((item) => item.id === chunkId && item.kind === "house" && item.doorX !== null);
  if (!home || home.doorX === null) return null;
  const south = home.minZ >= 0;
  return { x: home.doorX, z: south ? home.minZ + 0.75 : home.maxZ - 0.75 };
}

/** Their own house, or the one they were asked into. */
export function welcomedAt(agent: Agent, chunkId: string): boolean {
  return chunkId === agent.homeChunkId || agent.visit?.homeChunkId === chunkId;
}

/** Some member of this household already knows them. Housemates are not neighbors. */
export function householdKnows(world: World, householdId: string, personId: string): boolean {
  const home = world.households.find((item) => item.id === householdId);
  if (!home || home.memberIds.includes(personId)) return false;
  return home.memberIds.some((id) => feelings(world, id, personId).familiarity >= KNOWN);
}

/** The actor is home, and the household already knows this neighbor. */
export function canAskIn(world: World, actor: Agent, guest: Agent): boolean {
  if (actor.id === guest.id || actor.householdId === guest.householdId) return false;
  if (guest.visit?.homeChunkId === actor.homeChunkId) return false;
  if (chunkContaining(actor.x, actor.z)?.id !== actor.homeChunkId) return false;
  return householdKnows(world, actor.householdId, guest.id);
}

export function grantVisit(guest: Agent, homeChunkId: string): void {
  guest.visit = { homeChunkId };
}

function headingToward(agent: Agent, spot: { x: number; z: number } | null): boolean {
  if (!spot) return false;
  const near = (x: number, z: number) => Math.hypot(x - spot.x, z - spot.z) < 2.5;
  for (const action of runningActivities(agent)) {
    if (action.type !== "go") continue;
    const last = action.waypoints[action.waypoints.length - 1];
    if (last && near(last.x, last.z)) return true;
  }
  for (const item of agent.queue ?? []) {
    if (item.to && near(item.to.x, item.to.z)) return true;
  }
  return false;
}

/** Using, talking, or on the way to either. A stroll can still be sent home. */
function occupied(agent: Agent): boolean {
  for (const action of runningActivities(agent)) {
    if (action.type === "go" && action.next.type === "idle") continue;
    return true;
  }
  return false;
}

export type VisitStep = { agentId: string; x: number; z: number };

/**
 * Visitors who have stepped outside are done.
 * Someone still inside with nothing to do is walked to their own door, so leaving does not leave them in the house.
 */
export function visitSteps(world: World): VisitStep[] {
  const steps: VisitStep[] = [];
  for (const agent of world.agents) {
    const visit = agent.visit;
    if (!visit) continue;
    const inside = insideClosedHouse(agent.x, agent.z)?.id === visit.homeChunkId;
    if (!inside) {
      if (!headingToward(agent, doorInside(visit.homeChunkId))) delete agent.visit;
      continue;
    }
    if (occupied(agent) || headingToward(agent, doorInside(visit.homeChunkId))) continue;
    const door = homeDoor(agent);
    if (headingToward(agent, door)) continue;
    steps.push({ agentId: agent.id, x: door.x, z: door.z });
  }
  return steps;
}
