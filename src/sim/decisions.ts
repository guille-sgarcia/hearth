import { dayPlan } from "./calendar";
import { insideClosedHouse, insidePavilion } from "./layout";
import { fixtureOf, offersFor, reservedBy, type ObjectOffer } from "./object-actions";
import { motiveLevels, useGain } from "./needs";
import { isDayWork, isNight } from "./time";
import type { Agent, Fixture, ObjectKind, SimObject, World } from "./types";
import { affinityBetween, isBusy } from "./relationships";
import { weatherAt } from "./weather";
import { insideWorkplace } from "./workplaces";

/**
 * What a resident sets out to do. An object intent names the piece and, where the piece has
 * several uses, which one (its offer id); without one the first use that fits is taken.
 */
export type Intent =
  | { type: "wander" }
  | { type: "eat"; objectId: string; offerId?: string }
  | { type: "sleep"; objectId: string; offerId?: string }
  | { type: "work"; objectId: string; offerId?: string }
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

/** The person's own lot and the shared places, not a neighbour's house. */
function mayUse(agent: Agent, object: SimObject): boolean {
  return object.chunkId === agent.homeChunkId || !object.chunkId.endsWith("-house");
}

function usable(world: World, agent: Agent, kind: ObjectKind[]): SimObject[] {
  return world.objects.filter((object) => kind.includes(object.kind) && mayUse(agent, object) && free(world, agent, object));
}

/** Pieces whose use feeds one motive well, with the use that does it best. */
function feeding(world: World, agent: Agent, motive: "fun" | "hygiene" | "social", least: number): { object: SimObject; offer: ObjectOffer; gain: number }[] {
  const found: { object: SimObject; offer: ObjectOffer; gain: number }[] = [];
  for (const object of world.objects) {
    if (!mayUse(agent, object)) continue;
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
function sheltered(x: number, z: number): boolean {
  return Boolean(insideClosedHouse(x, z) || insidePavilion(x, z) || insideWorkplace(x, z));
}

export function chooseIntent(world: World, agent: Agent): Intent {
  if (agent.role === "player") return { type: "wander" };
  const plan = dayPlan(world.clock.day, world.clock.minute);
  const weather = weatherAt(world.seed, world.clock.day, world.clock.minute);
  const night = isNight(world.clock.minute);
  // A weekend afternoon is not a shift. Monday morning still is.
  const workHours = !plan.weekend && isDayWork(world.clock.minute);
  const motives = motiveLevels(agent);
  const placeAdjust = (x: number, z: number, home: boolean) => {
    let extra = home ? plan.home : plan.outing;
    // A step already being taken in the rain stays. A walk out into it does not.
    if (weather.indoor > 0 && !sheltered(x, z) && dist(agent, x, z) > 2) extra -= weather.indoor;
    return extra;
  };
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
    score += placeAdjust(object.useX, object.useZ, object.chunkId === agent.homeChunkId);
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
    score += placeAdjust(object.useX, object.useZ, true);
    consider(score, { type: "eat", objectId: object.id, offerId: "eat" });
  }

  // Rested: no getting straight back into bed (a sleep ends once rest is full).
  const rested = agent.needs.energy > 88;
  for (const object of rested ? [] : usable(world, agent, ["bed"])) {
    const tired = urge(agent.needs.energy);
    let score = tired * 1.2 - dist(agent, object.useX, object.useZ) * 0.35;
    if (night) score += plan.nightRest;
    if (agent.traits.nightOwl && night) score += 16;
    if (!night && agent.needs.energy > 45) score -= 22;
    if (object.chunkId === agent.homeChunkId) score += 10;
    score += placeAdjust(object.useX, object.useZ, object.chunkId === agent.homeChunkId);
    // A night's sleep at night; a nap through the day.
    consider(score, { type: "sleep", objectId: object.id, offerId: night || agent.needs.energy < 25 ? "sleep" : "nap" });
  }

  for (const object of usable(world, agent, ["desk"])) {
    const restless = urge(agent.needs.purpose);
    let score = restless * (0.55 + agent.traits.diligence) - dist(agent, object.useX, object.useZ) * 0.3;
    score += workHours ? 12 : -8;
    score += plan.work + placeAdjust(object.useX, object.useZ, object.chunkId === agent.homeChunkId);
    consider(score, { type: "work", objectId: object.id, offerId: "work" });
  }

  // Something to enjoy when bored: the television, the stereo, a book, the computer.
  for (const { object, offer, gain } of feeding(world, agent, "fun", 1.5)) {
    let score = urge(motives.fun) * (0.7 + gain * 0.15) - dist(agent, object.useX, object.useZ) * 0.35 - staleness(world, agent, object.id);
    if (motives.fun < 30) score += 18;
    if (night && !agent.traits.nightOwl) score -= 10;
    score += plan.fun + placeAdjust(object.useX, object.useZ, object.chunkId === agent.homeChunkId);
    consider(score, { type: "fun", objectId: object.id, offerId: offer.id });
  }

  // A wash when grubby: the shower first, the tub, the sink for a quick one.
  for (const { object, offer, gain } of feeding(world, agent, "hygiene", 4)) {
    let score = urge(motives.hygiene) * (0.75 + gain * 0.05) - dist(agent, object.useX, object.useZ) * 0.35 - staleness(world, agent, object.id) * 0.5;
    if (motives.hygiene < 30) score += 20;
    score += placeAdjust(object.useX, object.useZ, object.chunkId === agent.homeChunkId);
    consider(score, { type: "wash", objectId: object.id, offerId: offer.id });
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
      score += plan.social;
      if (weather.indoor > 0 && !sheltered(other.x, other.z) && dist(agent, other.x, other.z) > 2) score -= weather.indoor;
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
      consider(score + plan.social + placeAdjust(object.useX, object.useZ, object.chunkId === agent.homeChunkId), {
        type: "social",
        objectId: object.id,
        offerId: offer.id,
      });
    }
  }

  return best;
}
