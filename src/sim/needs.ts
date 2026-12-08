import { isSpeaking } from "./social/model";
import type { Agent, ClipId, NeedId, UseVerb } from "./types";

const DECAY: Record<NeedId, number> = {
  hunger: 0.16,
  energy: 0.1,
  social: 0.07,
  purpose: 0.08,
};

/** Motives shown on the HUD. Hunger and energy are needs; fun and hygiene are kept beside them. */
export type MotiveId = "hunger" | "energy" | "fun" | "hygiene";

const MOTIVE_DECAY: Record<"fun" | "hygiene", number> = {
  fun: 0.09,
  hygiene: 0.06,
};

/**
 * Fun and hygiene for a person who has none yet (a save from before they were kept, or a
 * person just added). Seeded from their needs, so the same person always starts the same.
 */
export function startingMotives(agent: Pick<Agent, "needs">): { fun: number; hygiene: number } {
  return {
    fun: clampNeed(68 + (agent.needs.social % 17)),
    hygiene: clampNeed(74 - (agent.needs.purpose % 13)),
  };
}

function sideMotives(agent: Agent): { fun: number; hygiene: number } {
  if (!agent.motives) agent.motives = startingMotives(agent);
  return agent.motives;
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

/** Energy per sim minute of a nap; a night's sleep gives 2.2. */
export const NAP_ENERGY = 1.4;

export type Gain = Partial<Record<MotiveId | "social" | "purpose", number>>;

/**
 * What a minute of an activity gives, by the clip played (the verb decides only where the clip
 * alone does not: eating, sleeping, and a desk used for work or for play).
 * Eating fills hunger; sleep and naps fill energy; the sink, shower and tub fill hygiene;
 * the television, stereo, books, a computer and sitting back fill fun; a call fills social;
 * chores and desk work fill purpose.
 */
export function useGain(verb: UseVerb, clip: ClipId | UseVerb | string): Gain {
  switch (String(clip)) {
    case "eat":
    case "snack":
    case "dish":
      return { hunger: 8.4 };
    case "cook":
      return { hunger: 1.6, purpose: 1.8 };
    case "sleep":
      return verb === "sleep" ? { energy: 2.2 } : { energy: 0.4 };
    case "nap":
      return { energy: NAP_ENERGY };
    case "recline":
      return verb === "sleep" ? { energy: NAP_ENERGY } : { fun: 1.4, energy: 0.3 };
    case "tidy":
      return { purpose: 1.6 };
    case "work":
      // The desk: work feeds purpose; the computer used for play feeds fun.
      return verb === "work" ? { purpose: 2.4 } : { fun: 2.3, purpose: 0.4 };
    case "wash":
      // Washing clothes is a chore: it does not wash the person.
      return { purpose: 1.6 };
    case "dry":
      return { purpose: 1.6 };
    case "rinse":
      return { hygiene: 4.5 };
    case "bathe":
      return { hygiene: 7 };
    case "soak":
      return { hygiene: 5.5, fun: 1, energy: 0.3 };
    case "toilet":
      return { hygiene: 0.6 };
    case "watch":
      return { fun: 2.6 };
    case "listen":
      return { fun: 2.4 };
    case "read":
      return { fun: 1.6, purpose: 1.2 };
    case "call":
      return { social: 3.2, fun: 0.5 };
    case "answer":
      return { social: 1.2 };
    case "sit":
      return { fun: 1.1, energy: 0.2 };
    default:
      if (verb === "eat") return { hunger: 8.4 };
      if (verb === "sleep") return { energy: 2.2 };
      if (verb === "work") return { purpose: 2.4 };
      return { fun: 1.1 };
  }
}

/** Sitting out on the green or at the cafe is company: this much social a minute. */
export const PUBLIC_SOCIAL = 1.3;

/**
 * Object actions feed the motives their activity gives (see useGain). A sit in a public place
 * (`outside` the home) feeds social as well.
 */
export function applyUseNeeds(agent: Agent, verb: UseVerb, clip: ClipId | UseVerb | string, simMinutes: number, outside = false): void {
  const gain = outside && verb === "sit" ? { ...useGain(verb, clip), social: PUBLIC_SOCIAL } : useGain(verb, clip);
  if (gain.hunger) agent.needs.hunger = clampNeed(agent.needs.hunger + gain.hunger * simMinutes);
  if (gain.energy) agent.needs.energy = clampNeed(agent.needs.energy + gain.energy * simMinutes);
  if (gain.social) agent.needs.social = clampNeed(agent.needs.social + gain.social * simMinutes);
  if (gain.purpose) agent.needs.purpose = clampNeed(agent.needs.purpose + gain.purpose * simMinutes);
  if (gain.fun || gain.hygiene) {
    const side = sideMotives(agent);
    if (gain.fun) side.fun = clampNeed(side.fun + gain.fun * simMinutes);
    if (gain.hygiene) side.hygiene = clampNeed(side.hygiene + gain.hygiene * simMinutes);
  }
}

export function clampNeed(value: number): number {
  if (!Number.isFinite(value)) return 0;
  return Math.max(0, Math.min(100, value));
}

export function decayNeeds(agent: Agent, simMinutes: number): void {
  const use = agent.action?.type === "use" ? agent.action : null;
  const talking = agent.action?.type === "talk" || isSpeaking(agent);
  // Only the hold feeds a motive, so only the hold pauses its decay.
  const gain = use && (use.stage ?? "hold") === "hold" ? useGain(use.verb, use.clip ?? use.verb) : null;
  (Object.keys(DECAY) as NeedId[]).forEach((need) => {
    const paused = Boolean(gain?.[need]) || (need === "social" && talking);
    if (paused) return;
    agent.needs[need] = clampNeed(agent.needs[need] - DECAY[need] * simMinutes);
  });
  const side = sideMotives(agent);
  if (!gain?.fun) side.fun = clampNeed(side.fun - MOTIVE_DECAY.fun * simMinutes);
  if (!gain?.hygiene) side.hygiene = clampNeed(side.hygiene - MOTIVE_DECAY.hygiene * simMinutes);
}

export function moodLabel(agent: Agent): string {
  const { hunger, energy, social, purpose } = agent.needs;
  const { fun, hygiene } = sideMotives(agent);
  if (hunger < 28) return "Hungry";
  if (energy < 24) return "Worn out";
  if (hygiene < 22) return "Grubby";
  if (social < 28) return "Lonely";
  if (fun < 22) return "Bored";
  if (purpose < 26) return "Restless";
  const average = (hunger + energy + social + purpose + fun + hygiene) / 6;
  if (average > 72) return "Content";
  return "Steady";
}
