import { dayPlan, morningLean, morningWindow } from "./calendar";
import { goalBias } from "./goals";
import { doorStep, mayEnter, visitingHours } from "./households";
import { tendOffer } from "./lane-shop";
import { motiveLevels, needSetOf, readEmotion, traitAxis, useGain } from "./needs";
import { fixtureOf, offersFor, reservedBy, type ObjectOffer } from "./object-actions";
import { nextRng } from "./rng";
import { affinityBetween, isBusy } from "./relationships";
import { seekBias } from "./social/day";
import { studyOffer } from "./study";
import { isDayWork, isNight } from "./time";
import type { Agent, EmotionName, Fixture, ObjectKind, SimObject, World } from "./types";
import { isSheltered, weatherAt } from "./weather";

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
  | { type: "comfort"; objectId: string; offerId?: string }
  | { type: "seek"; partnerId: string }
  | { type: "tend" }
  | { type: "study" };

const FOOD: ObjectKind[] = ["fridge", "cupboard"];

/** Sim-minutes a piece just used stays less appealing, so a day is not one piece over and over. */
const STALE_MINUTES = 150;
const STALE_COST = 14;

/** Scores within this many points of the best can all be chosen. The top number does not always win. */
const TIE_BAND = 3;

/** What a visit to a neighbour scores before the social urge, closeness, and the walk. */
export const VISIT_BASE = 30;

/** Doing the same kind of thing again, on top of the per-piece staleness. */
const REPEAT_COST = 9;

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
/** Chores stand behind a desk to reach: they are for a home that has none, or when it is taken. */
const CHORE_BELOW_DESK = 14;

function feeding(world: World, agent: Agent, motive: "fun" | "hygiene" | "social" | "comfort" | "purpose", least: number): { object: SimObject; offer: ObjectOffer; gain: number }[] {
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
 * Personality shifts which kind of action scores highest. Values sit around 0 at a middling
 * trait, so two people in one room do not rank the same menu.
 */
function personalityBias(agent: Agent, kind: Intent["type"], night: boolean): number {
  const sociability = traitAxis(agent.traits.sociability, 0.5);
  const diligence = traitAxis(agent.traits.diligence, 0.5);
  const play = traitAxis(agent.traits.playfulness, 1 - diligence * 0.45);
  const neat = traitAxis(agent.traits.neatness, 0.5);
  switch (kind) {
    case "work":
      return (diligence - 0.5) * 26;
    case "fun":
      return (play - 0.5) * 26;
    case "wash":
      return (neat - 0.5) * 26;
    case "social":
    case "seek":
      return (sociability - 0.5) * 18;
    case "sleep":
      if (agent.traits.nightOwl && night) return 6;
      if (agent.traits.nightOwl) return -4;
      return 0;
    default:
      return 0;
  }
}

/** Emotion nudges a kind. It is smaller than a need that is actually low. */
function emotionBias(emotion: { name: EmotionName; strength: number }, kind: Intent["type"]): number {
  if (emotion.strength < 0.35) return 0;
  const table: Partial<Record<EmotionName, Partial<Record<Intent["type"], number>>>> = {
    hungry: { eat: 6 },
    tired: { sleep: 6 },
    lonely: { social: 6, seek: 6 },
    bored: { fun: 6 },
    grubby: { wash: 6 },
    restless: { work: 6 },
    uneasy: { comfort: 6 },
    cheerful: { fun: 3, work: -2 },
  };
  return (table[emotion.name]?.[kind] ?? 0) * emotion.strength;
}

/**
 * Among scores near the best, any of them may be next. A lone leader is kept.
 * Wander stays out of that band when a real action is up there with it.
 * This is local arithmetic. A language model must not move the body, change money, or set an object.
 */
export function pickIntent(world: World, options: { score: number; intent: Intent }[]): Intent {
  if (options.length === 0) return { type: "wander" };
  let best = -Infinity;
  for (const option of options) if (option.score > best) best = option.score;
  let band = options.filter((option) => best - option.score <= TIE_BAND);
  const acted = band.filter((option) => option.intent.type !== "wander" && option.score > 9);
  if (acted.length > 0) band = acted;
  if (band.length === 1) return band[0].intent;
  const roll = nextRng(world.rng);
  world.rng = roll.state;
  const index = Math.min(band.length - 1, Math.floor(roll.value * band.length));
  return band[index].intent;
}

/**
 * Local utility choice. No scripted story chain and no language model.
 * Need, personality, emotion, and unfinished goals raise a score. Distance and
 * doing the same thing again lower it. High scores close together may tie.
 */
function sheltered(x: number, z: number): boolean {
  return isSheltered(x, z);
}

/** How much a walk out into rain or a storm costs. A step already underway is left alone. */
function wetCost(kind: string): number {
  if (kind === "storm") return 28;
  if (kind === "rain") return 22;
  return 0;
}

/**
 * Yesterday's first stop of the morning. A different spot, or a real hunger, can still win.
 * Outside the morning window this is nothing.
 */
function repeatedMorning(world: World, agent: Agent, kind: string, objectId: string): number {
  if (!morningWindow(world.clock.minute)) return 0;
  const dawn = agent.dawn;
  if (!dawn || dawn.day !== world.clock.day - 1) return 0;
  if (dawn.kind !== kind || dawn.objectId !== objectId) return 0;
  return 18;
}

/** The piece, person, workplace, or household a stop is aimed at. */
function morningStop(intent: Intent): string | undefined {
  switch (intent.type) {
    case "seek":
      return intent.partnerId;
    case "job":
      return intent.workplaceId;
    case "visit":
      return intent.hostHouseholdId;
    case "wander":
    case "tend":
    case "study":
      return undefined;
    default:
      return intent.objectId;
  }
}

export function chooseIntent(world: World, agent: Agent): Intent {
  if (agent.role === "player") return { type: "wander" };
  const plan = dayPlan(world.clock.day, world.clock.minute);
  const weather = weatherAt(world.seed, world.clock.day, world.clock.minute);
  const night = isNight(world.clock.minute);
  // A weekend afternoon is not a shift. Monday morning still is.
  const workHours = !plan.weekend && isDayWork(world.clock.minute);
  const full = needSetOf(agent) === "wellbeing";
  const emotion = readEmotion(agent);
  agent.emotion = emotion;
  const motives = motiveLevels(agent);
  const placeAdjust = (x: number, z: number, home: boolean) => {
    let extra = home ? plan.home : plan.outing;
    // A step already being taken in the rain stays. A walk out into it does not.
    const soaked = wetCost(weather.kind);
    if (soaked > 0 && !sheltered(x, z) && dist(agent, x, z) > 2) extra -= soaked;
    else if (weather.kind === "clear" && !sheltered(x, z) && dist(agent, x, z) > 2) extra += 8;
    return extra;
  };
  const options: { score: number; intent: Intent }[] = [];

  const lean = morningWindow(world.clock.minute) ? morningLean(world.seed, world.clock.day, agent.id) : null;
  const adjust = (score: number, intent: Intent): number => {
    let total = score + personalityBias(agent, intent.type, night) + emotionBias(emotion, intent.type);
    total += goalBias(agent, intent.type);
    if (agent.lastAct === intent.type) total -= REPEAT_COST;
    if (lean && intent.type === lean.up) total += 4;
    if (lean && intent.type === lean.down) total -= 3;
    return total;
  };
  const consider = (score: number, intent: Intent) => {
    const stop = morningStop(intent);
    const next = stop ? score - repeatedMorning(world, agent, intent.type, stop) : score;
    options.push({ score: adjust(next, intent), intent });
  };

  consider(9, { type: "wander" });

  for (const object of usable(world, agent, FOOD)) {
    if (object.fixture === "bookcase") continue;
    // Food already in the hands is eaten later, not taken again from the fridge.
    if (agent.carried?.kind === "food" && object.kind === "fridge") continue;
    const hunger = urge(agent.needs.hunger);
    let score = hunger * 1.35 - dist(agent, object.useX, object.useZ) * 0.45 - staleness(world, agent, object.id);
    if (agent.needs.hunger < 35) score += 25;
    // A snack tops up; a proper hunger wants a meal at the table.
    if (agent.needs.hunger < 45) score -= 10;
    if (object.chunkId === agent.homeChunkId) score += 4;
    score += plan.meal;
    // Between meals a mild appetite waits. Breakfast, lunch, and supper do not.
    if (plan.meal === 0 && agent.needs.hunger > 56) score -= 26;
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
    score += plan.meal;
    if (plan.meal === 0 && agent.needs.hunger > 56) score -= 26;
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

  // Purpose, company, and comfort are the wellbeing set. A simple need set leaves them out.
  if (full) {
    for (const object of usable(world, agent, ["desk"])) {
      const restless = urge(agent.needs.purpose);
      let score = restless * (0.55 + agent.traits.diligence) - dist(agent, object.useX, object.useZ) * 0.3;
      score += workHours ? 12 : -8;
      score += plan.work + placeAdjust(object.useX, object.useZ, object.chunkId === agent.homeChunkId);
      consider(score, { type: "work", objectId: object.id, offerId: "work" });
    }
    // Chores give purpose too (cooking, tidying, the laundry): a home with no desk still has work to do.
    for (const { object, offer, gain } of feeding(world, agent, "purpose", 1.5)) {
      if (object.kind === "desk") continue;
      const restless = urge(agent.needs.purpose);
      let score = restless * (0.45 + agent.traits.diligence * 0.8) * (gain / 2.4) - dist(agent, object.useX, object.useZ) * 0.3;
      score -= staleness(world, agent, object.id) + CHORE_BELOW_DESK;
      score += placeAdjust(object.useX, object.useZ, object.chunkId === agent.homeChunkId);
      consider(score, { type: "work", objectId: object.id, offerId: offer.id });
    }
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

  // Nobody goes knocking late at night (visits end then too: endVisits).
  if (agent.socialCooldown <= 0 && agent.needs.social < 70 && visitingHours(world.clock.minute)) {
    for (const home of world.households) {
      if (home.id === agent.householdId) continue;
      if (world.visits.some((visit) => visit.guestId === agent.id && visit.hostHouseholdId === home.id)) continue;
      const door = doorStep(home.homeChunkId);
      if (!door) continue;
      const hostNearby = home.memberIds.some((id) => {
        const person = world.agents.find((person) => person.id === id);
        return person !== undefined && dist(agent, person.x, person.z) < 12;
      });
      // Someone from that house is already here: talk, rather than walk over to knock.
      if (hostNearby) continue;
      let affinity = 0;
      for (const id of home.memberIds) affinity = Math.max(affinity, affinityBetween(world, agent.id, id));
      if (affinity < 8) continue;
      // A base of 30 plus the social urge: company matters, but not over a real hunger or a bedtime.
      const score = VISIT_BASE + urge(agent.needs.social) * 0.6 + affinity * 0.15 - dist(agent, door.x, door.z) * 0.2;
      consider(score, { type: "visit", hostHouseholdId: home.id });
    }
  }

  if (full && motives.comfort < 62) {
    for (const { object, offer } of feeding(world, agent, "comfort", 0.6)) {
      let score = urge(motives.comfort) * 0.8 - dist(agent, object.useX, object.useZ) * 0.35 - staleness(world, agent, object.id);
      if (motives.comfort < 30) score += 16;
      score += placeAdjust(object.useX, object.useZ, object.chunkId === agent.homeChunkId);
      consider(score, { type: "comfort", objectId: object.id, offerId: offer.id });
    }
  }

  const study = studyOffer(world, agent);
  if (study !== null) consider(study, { type: "study" });
  const tend = tendOffer(world, agent);
  if (tend !== null) consider(tend, { type: "tend" });

  if (full && agent.socialCooldown <= 0) {
    for (const other of world.agents) {
      if (other.id === agent.id) continue;
      // Not someone asleep, busy at something, on the way to something, or out at work.
      if (isBusy(other)) continue;
      const affinity = affinityBetween(world, agent.id, other.id);
      let score =
        urge(agent.needs.social) * (0.45 + agent.traits.sociability) +
        affinity * 0.35 -
        dist(agent, other.x, other.z) * 0.32 +
        seekBias(world, agent.id, other.id);
      if (affinity >= 55) score += 22;
      score += plan.social;
      const soaked = wetCost(weather.kind);
      if (soaked > 0 && !sheltered(other.x, other.z) && dist(agent, other.x, other.z) > 2) score -= soaked;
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

  return pickIntent(world, options);
}

/** Remember the first real stop of this morning, so tomorrow does not open on the same one. */
export function noteDawn(world: World, agent: Agent, intent: Intent): void {
  if (!morningWindow(world.clock.minute)) return;
  if (agent.dawn?.day === world.clock.day) return;
  const objectId = morningStop(intent);
  if (!objectId) return;
  agent.dawn = { day: world.clock.day, kind: intent.type, objectId };
}
