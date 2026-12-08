import { doorStep, mayEnter } from "./households";
import { LANE_JOBS } from "./lane-jobs";
import { fixtureOf, offersFor, reservedBy, type ObjectOffer } from "./object-actions";
import { motiveLevels, useGain } from "./needs";
import { careerWindowOpen } from "./shift";
import { isDayWork, isNight } from "./time";
import type { Agent, Fixture, ObjectKind, SimObject, World } from "./types";
import { affinityBetween, isBusy } from "./relationships";
import { workSiteById } from "./workplaces";

/**
 * What a resident sets out to do. An object intent names the piece and, where the piece has
 * several uses, which one (its offer id); without one the first use that fits is taken.
 */
export type Intent =
  | { type: "wander" }
  | { type: "eat"; objectId: string; offerId?: string }
  | { type: "sleep"; objectId: string; offerId?: string }
  | { type: "work"; objectId: string; offerId?: string }
  | { type: "job"; workplaceId: string }
  | { type: "visit"; hostHouseholdId: string }
  | { type: "social"; objectId: string; offerId?: string }
  | { type: "fun"; objectId: string; offerId?: string }
  | { type: "wash"; objectId: string; offerId?: string }
  | { type: "seek"; partnerId: string };

const FOOD: ObjectKind[] = ["fridge", "cupboard"];

/** Sim-minutes a piece just used stays less appealing, so a day is not one piece over and over. */
const STALE_MINUTES = 150;
const STALE_COST = 14;

/** What each person used last, and when (absolute sim-minutes). Not saved: a reload starts fresh. */
const RECENT = new WeakMap<Agent, Map<string, number>>();

export function noteUsed(world: World, agent: Agent, objectId: string): void {
  const map = RECENT.get(agent) ?? new Map<string, number>();
  map.set(objectId, world.clock.day * 1440 + world.clock.minute);
  RECENT.set(agent, map);
}

/** How much less a piece appeals because this person used it lately. */
function staleness(world: World, agent: Agent, objectId: string): number {
  const at = RECENT.get(agent)?.get(objectId);
  if (at === undefined) return 0;
  const ago = world.clock.day * 1440 + world.clock.minute - at;
  return ago >= STALE_MINUTES ? 0 : STALE_COST * (1 - ago / STALE_MINUTES);
}
/** Public pieces a person sits at for company. */
const PUBLIC_SEATS = new Set<Fixture>(["seat", "bench", "lounge", "counter", "table"]);

function urge(value: number): number {
  return 100 - value;
}

function dist(agent: Agent, x: number, z: number): number {
  return Math.hypot(agent.x - x, agent.z - z);
}

/** A piece someone could start on now: nobody has it, and food is left in it. */
function free(world: World, agent: Agent, object: SimObject): boolean {
  if (object.unreachable || reservedBy(world, object.id, agent.id)) return false;
  if (object.servings !== null && object.servings <= 0) return false;
  return true;
}

/** The person's own rooms, a household they are visiting, and the shared places. */
function mayUse(world: World, agent: Agent, object: SimObject): boolean {
  return mayEnter(world, agent, object);
}

function usable(world: World, agent: Agent, kind: ObjectKind[]): SimObject[] {
  return world.objects.filter((object) => kind.includes(object.kind) && mayUse(world, agent, object) && free(world, agent, object));
}

/** Pieces whose use feeds one motive well, with the use that does it best. */
function feeding(world: World, agent: Agent, motive: "fun" | "hygiene" | "social", least: number): { object: SimObject; offer: ObjectOffer; gain: number }[] {
  const found: { object: SimObject; offer: ObjectOffer; gain: number }[] = [];
  for (const object of world.objects) {
    if (!mayUse(world, agent, object)) continue;
    let best: ObjectOffer | null = null;
    let bestGain = least;
    for (const offer of offersFor(object)) {
      if (offer.light !== undefined) continue;
      const gain = useGain(offer.verb, offer.clip)[motive] ?? 0;
      if (gain >= bestGain) {
        best = offer;
        bestGain = gain;
      }
    }
    if (best && free(world, agent, object)) found.push({ object, offer: best, gain: bestGain });
  }
  return found;
}

/**
 * Local utility choice. No scripted story chain. Distance is a cost, so a
 * close fridge beats a far one, and a close bond can still pull someone
 * across Cinder Lane.
 */
export function chooseIntent(world: World, agent: Agent): Intent {
  if (agent.role === "player") return { type: "wander" };
  const night = isNight(world.clock.minute);
  const workHours = isDayWork(world.clock.minute);
  const motives = motiveLevels(agent);
  let best: Intent = { type: "wander" };
  let bestScore = 9;

  const consider = (score: number, intent: Intent) => {
    if (score > bestScore) {
      bestScore = score;
      best = intent;
    }
  };

  for (const object of usable(world, agent, FOOD)) {
    if (object.fixture === "bookcase") continue;
    const hunger = urge(agent.needs.hunger);
    let score = hunger * 1.35 - dist(agent, object.useX, object.useZ) * 0.45 - staleness(world, agent, object.id);
    if (agent.needs.hunger < 35) score += 25;
    // A snack tops up; a proper hunger wants a meal at the table.
    if (agent.needs.hunger < 45) score -= 10;
    if (object.chunkId === agent.homeChunkId) score += 4;
    consider(score, { type: "eat", objectId: object.id });
  }

  // A meal sat at the table at home, when properly hungry.
  for (const object of world.objects) {
    if (object.chunkId !== agent.homeChunkId || fixtureOf(object) !== "table" || !free(world, agent, object)) continue;
    const hunger = urge(agent.needs.hunger);
    let score = hunger * 1.35 - dist(agent, object.useX, object.useZ) * 0.45 - staleness(world, agent, object.id);
    if (agent.needs.hunger < 35) score += 25;
    if (agent.needs.hunger < 45) score += 6;
    else score -= 12;
    consider(score, { type: "eat", objectId: object.id, offerId: "eat" });
  }

  // Rested: no getting straight back into bed (a sleep ends once rest is full).
  const rested = agent.needs.energy > 88;
  for (const object of rested ? [] : usable(world, agent, ["bed"])) {
    const tired = urge(agent.needs.energy);
    let score = tired * 1.2 - dist(agent, object.useX, object.useZ) * 0.35;
    if (night) score += 28;
    if (agent.traits.nightOwl && night) score += 16;
    if (!night && agent.needs.energy > 45) score -= 22;
    if (object.chunkId === agent.homeChunkId) score += 10;
    // A night's sleep at night; a nap through the day.
    consider(score, { type: "sleep", objectId: object.id, offerId: night || agent.needs.energy < 25 ? "sleep" : "nap" });
  }

  const laneJob = LANE_JOBS.find((item) => item.characterId === agent.id);
  const laneSite = laneJob ? workSiteById(laneJob.workplaceId) : undefined;
  const attend =
    laneJob &&
    laneSite &&
    !world.shiftRun.includes(agent.id) &&
    // Still hungry or worn out: eat or rest before the walk to work.
    agent.needs.hunger >= 60 &&
    agent.needs.energy >= 40 &&
    motives.fun >= 30 &&
    motives.hygiene >= 30 &&
    careerWindowOpen(world.clock.minute, laneJob.careerId);
  if (attend && laneSite) {
    const travel = dist(agent, laneSite.useX, laneSite.useZ);
    const score = 168 + agent.traits.diligence * 24 - travel * 0.22;
    consider(score, { type: "job", workplaceId: laneSite.id });
  }

  for (const object of usable(world, agent, ["desk"])) {
    const restless = urge(agent.needs.purpose);
    let score = restless * (0.55 + agent.traits.diligence) - dist(agent, object.useX, object.useZ) * 0.3;
    score += workHours ? 12 : -8;
    consider(score, { type: "work", objectId: object.id, offerId: "work" });
  }

  // Something to enjoy when bored: the television, the stereo, a book, the computer.
  for (const { object, offer, gain } of feeding(world, agent, "fun", 1.5)) {
    let score = urge(motives.fun) * (0.7 + gain * 0.15) - dist(agent, object.useX, object.useZ) * 0.35 - staleness(world, agent, object.id);
    if (motives.fun < 30) score += 18;
    if (night && !agent.traits.nightOwl) score -= 10;
    consider(score, { type: "fun", objectId: object.id, offerId: offer.id });
  }

  // A wash when grubby: the shower first, the tub, the sink for a quick one.
  for (const { object, offer, gain } of feeding(world, agent, "hygiene", 4)) {
    let score = urge(motives.hygiene) * (0.75 + gain * 0.05) - dist(agent, object.useX, object.useZ) * 0.35 - staleness(world, agent, object.id) * 0.5;
    if (motives.hygiene < 30) score += 20;
    consider(score, { type: "wash", objectId: object.id, offerId: offer.id });
  }

  if (agent.socialCooldown <= 0 && agent.needs.social < 70) {
    for (const home of world.households) {
      if (home.id === agent.householdId) continue;
      if (world.visits.some((visit) => visit.guestId === agent.id && visit.hostHouseholdId === home.id)) continue;
      const door = doorStep(home.homeChunkId);
      if (!door) continue;
      const hostNearby = home.memberIds.some((id) => {
        const person = world.agents.find((agent) => agent.id === id);
        return person !== undefined && dist(agent, person.x, person.z) < 12;
      });
      // Someone from that house is already here: talk, rather than walk over to knock.
      if (hostNearby) continue;
      let affinity = 0;
      for (const id of home.memberIds) affinity = Math.max(affinity, affinityBetween(world, agent.id, id));
      if (affinity < 8) continue;
      const score = 90 + urge(agent.needs.social) * 0.35 + affinity * 0.15 - dist(agent, door.x, door.z) * 0.2;
      consider(score, { type: "visit", hostHouseholdId: home.id });
    }
  }

  if (agent.socialCooldown <= 0) {
    for (const other of world.agents) {
      if (other.id === agent.id) continue;
      // Not someone asleep, busy at something, on the way to something, or out at work.
      if (isBusy(other)) continue;
      const affinity = affinityBetween(world, agent.id, other.id);
      let score =
        urge(agent.needs.social) * (0.45 + agent.traits.sociability) +
        affinity * 0.35 -
        dist(agent, other.x, other.z) * 0.32;
      if (affinity >= 55) score += 22;
      consider(score, { type: "seek", partnerId: other.id });
    }
    // A call on the house phone, or a seat out on the green among people.
    const company = [
      ...feeding(world, agent, "social", 2),
      ...world.objects
        .filter((object) => !object.chunkId.endsWith("-house") && PUBLIC_SEATS.has(fixtureOf(object)) && free(world, agent, object))
        .flatMap((object) => offersFor(object).filter((offer) => offer.verb === "sit").slice(0, 1).map((offer) => ({ object, offer }))),
    ];
    for (const { object, offer } of company) {
      const score =
        urge(agent.needs.social) * (0.45 + agent.traits.sociability) +
        6 -
        dist(agent, object.useX, object.useZ) * 0.4 -
        staleness(world, agent, object.id);
      consider(score, { type: "social", objectId: object.id, offerId: offer.id });
    }
  }

  return best;
}
