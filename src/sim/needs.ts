import type { Agent, ClipId, NeedId, UseVerb } from "./types";

const DECAY: Record<NeedId, number> = {
  hunger: 0.16,
  energy: 0.1,
  social: 0.07,
  purpose: 0.08,
};

/** Motives shown on the HUD. Hunger and energy live on the agent; fun and hygiene tick beside them. */
export type MotiveId = "hunger" | "energy" | "fun" | "hygiene";

const MOTIVE_DECAY: Record<"fun" | "hygiene", number> = {
  fun: 0.09,
  hygiene: 0.06,
};

const motives = new Map<string, { fun: number; hygiene: number }>();

function sideMotives(agent: Agent): { fun: number; hygiene: number } {
  const found = motives.get(agent.id);
  if (found) return found;
  const created = {
    fun: clampNeed(68 + (agent.needs.social % 17)),
    hygiene: clampNeed(74 - (agent.needs.purpose % 13)),
  };
  motives.set(agent.id, created);
  return created;
}

export function motiveLevels(agent: Agent): Record<MotiveId, number> {
  const side = sideMotives(agent);
  return {
    hunger: agent.needs.hunger,
    energy: agent.needs.energy,
    fun: side.fun,
    hygiene: side.hygiene,
  };
}

function raise(agent: Agent, motive: MotiveId, amount: number): void {
  if (motive === "hunger" || motive === "energy") {
    agent.needs[motive] = clampNeed(agent.needs[motive] + amount);
    return;
  }
  const side = sideMotives(agent);
  side[motive] = clampNeed(side[motive] + amount);
}

/** Energy per sim minute of a nap; a night's sleep gives 2.2. */
export const NAP_ENERGY = 1.4;

/** Clips that keep a person clean: the laundry wash, the sink, the shower, and the tub. */
const WASHING = new Set(["wash", "rinse", "bathe", "soak"]);

/**
 * Object actions feed the motive they match.
 * Eat and snack fill hunger, sleep and nap fill energy, washing up fills hygiene.
 * Sitting and reclining fill fun.
 */
export function applyUseNeeds(agent: Agent, verb: UseVerb, clip: ClipId | UseVerb | string, simMinutes: number): void {
  const pose = String(clip);
  if (pose === "eat" || pose === "snack" || verb === "eat") raise(agent, "hunger", 8.4 * simMinutes);
  if (pose === "cook") raise(agent, "hunger", 1.6 * simMinutes);
  // A nap rests less than a night's sleep.
  if (pose === "nap" || (verb === "sleep" && pose === "recline")) raise(agent, "energy", NAP_ENERGY * simMinutes);
  else if (pose === "sleep" || verb === "sleep") raise(agent, "energy", 2.2 * simMinutes);
  if (WASHING.has(pose)) raise(agent, "hygiene", 6 * simMinutes);
  if (pose === "sit" || pose === "recline" || verb === "sit") raise(agent, "fun", 2.1 * simMinutes);
  if (verb === "work") agent.needs.purpose = clampNeed(agent.needs.purpose + 2.4 * simMinutes);
  if (verb === "sit") agent.needs.social = clampNeed(agent.needs.social + 1.3 * simMinutes);
}

export function clampNeed(value: number): number {
  if (!Number.isFinite(value)) return 0;
  return Math.max(0, Math.min(100, value));
}

export function decayNeeds(agent: Agent, simMinutes: number): void {
  const verb = agent.action?.type === "use" ? agent.action.verb : null;
  const talking = agent.action?.type === "talk";
  (Object.keys(DECAY) as NeedId[]).forEach((need) => {
    const paused =
      (need === "hunger" && verb === "eat") ||
      (need === "energy" && verb === "sleep") ||
      (need === "purpose" && verb === "work") ||
      (need === "social" && (verb === "sit" || talking));
    if (paused) return;
    agent.needs[need] = clampNeed(agent.needs[need] - DECAY[need] * simMinutes);
  });
  const side = sideMotives(agent);
  const clip = agent.action?.type === "use" ? (agent.action.clip ?? agent.action.verb) : null;
  const washing = clip !== null && WASHING.has(String(clip));
  const playing = clip === "sit" || clip === "recline" || verb === "sit";
  if (!playing) side.fun = clampNeed(side.fun - MOTIVE_DECAY.fun * simMinutes);
  if (!washing) side.hygiene = clampNeed(side.hygiene - MOTIVE_DECAY.hygiene * simMinutes);
}

export function moodLabel(agent: Agent): string {
  const { hunger, energy, social, purpose } = agent.needs;
  if (hunger < 28) return "Hungry";
  if (energy < 24) return "Worn out";
  if (social < 28) return "Lonely";
  if (purpose < 26) return "Restless";
  const average = (hunger + energy + social + purpose) / 4;
  if (average > 72) return "Content";
  return "Steady";
}
