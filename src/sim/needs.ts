import { memorySlant } from "./memory";
import { isSpeaking } from "./social/model";
import type { Agent, ClipId, EmotionName, NeedId, NeedSet, UseVerb } from "./types";

const DECAY: Record<NeedId, number> = {
  hunger: 0.16,
  energy: 0.1,
  social: 0.07,
  purpose: 0.08,
};

/** Motives shown on the HUD. Hunger and energy are needs; fun and hygiene are kept beside them. */
export type MotiveId = "hunger" | "energy" | "fun" | "hygiene";

const MOTIVE_DECAY: Record<"fun" | "hygiene" | "comfort", number> = {
  fun: 0.09,
  hygiene: 0.06,
  comfort: 0.045,
};

/**
 * Fun and hygiene for a person who has none yet (a save from before they were kept, or a
 * person just added). Seeded from their needs, so the same person always starts the same.
 */
export function startingMotives(agent: Pick<Agent, "needs">): { fun: number; hygiene: number; comfort: number } {
  return {
    fun: clampNeed(68 + (agent.needs.social % 17)),
    hygiene: clampNeed(74 - (agent.needs.purpose % 13)),
    comfort: clampNeed(76 - (agent.needs.energy % 11)),
  };
}

export function traitAxis(value: number | undefined, fallback: number): number {
  if (typeof value !== "number" || !Number.isFinite(value)) return fallback;
  return Math.max(0, Math.min(1, value));
}

/** The player uses the four motives unless a save says otherwise. Residents keep the wellbeing set. */
export function needSetOf(agent: Pick<Agent, "role" | "needSet">): NeedSet {
  if (agent.needSet === "simple" || agent.needSet === "wellbeing") return agent.needSet;
  return agent.role === "player" ? "simple" : "wellbeing";
}

export function setNeedSet(agent: Agent, needSet: NeedSet): void {
  agent.needSet = needSet;
}

export type ShownNeed = MotiveId | "social" | "purpose" | "comfort";

/** What the HUD lists. Simple is the four motives. Wellbeing adds the later set. */
export function shownNeedIds(agent: Agent): ShownNeed[] {
  const simple: ShownNeed[] = ["hunger", "energy", "fun", "hygiene"];
  if (needSetOf(agent) === "simple") return simple;
  return [...simple, "social", "purpose", "comfort"];
}

function sideMotives(agent: Agent): { fun: number; hygiene: number; comfort: number } {
  if (!agent.motives) agent.motives = startingMotives(agent);
  if (typeof agent.motives.comfort !== "number" || !Number.isFinite(agent.motives.comfort)) {
    agent.motives.comfort = startingMotives(agent).comfort;
  }
  return agent.motives as { fun: number; hygiene: number; comfort: number };
}

export function motiveLevels(agent: Agent): Record<MotiveId, number> & { comfort: number } {
  const side = sideMotives(agent);
  return {
    hunger: agent.needs.hunger,
    energy: agent.needs.energy,
    fun: side.fun,
    hygiene: side.hygiene,
    comfort: side.comfort,
  };
}

export function shownNeedValue(agent: Agent, id: ShownNeed): number {
  if (id === "social") return agent.needs.social;
  if (id === "purpose") return agent.needs.purpose;
  if (id === "comfort") return motiveLevels(agent).comfort;
  return motiveLevels(agent)[id];
}

/** Energy per sim minute of a nap; a night's sleep gives 2.2. */
export const NAP_ENERGY = 1.4;

export type Gain = Partial<Record<MotiveId | "social" | "purpose" | "comfort", number>>;

/**
 * What a minute of an activity gives, by the clip played (the verb decides only where the clip
 * alone does not: eating, sleeping, and a desk used for work or for play).
 * Eating fills hunger. Taking food from a fridge or cooking it does not: that food stays in the hands.
 * Sleep and naps fill energy; the sink, shower and tub fill hygiene;
 * the television, stereo, books, a computer and sitting back fill fun; a call fills social;
 * chores and desk work fill purpose.
 */
export function useGain(verb: UseVerb, clip: ClipId | UseVerb | string): Gain {
  switch (String(clip)) {
    case "eat":
    case "dish":
      return { hunger: 8.4 };
    case "snack":
      // The snack is only taken. Eating it is a later action.
      return {};
    case "cook":
      return { purpose: 1.8 };
    case "sleep":
      return verb === "sleep" ? { energy: 2.2, comfort: 0.35 } : { energy: 0.4, comfort: 0.2 };
    case "nap":
      return { energy: NAP_ENERGY, comfort: 0.5 };
    case "recline":
      return verb === "sleep" ? { energy: NAP_ENERGY, comfort: 0.8 } : { fun: 1.4, energy: 0.3, comfort: 1.1 };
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
      return { hygiene: 5.5, fun: 1, energy: 0.3, comfort: 1.2 };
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
      return { fun: 1.1, energy: 0.2, comfort: 0.7 };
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
  if (gain.fun || gain.hygiene || gain.comfort) {
    const side = sideMotives(agent);
    if (gain.fun) side.fun = clampNeed(side.fun + gain.fun * simMinutes);
    if (gain.hygiene) side.hygiene = clampNeed(side.hygiene + gain.hygiene * simMinutes);
    if (gain.comfort) side.comfort = clampNeed(side.comfort + gain.comfort * simMinutes);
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
  if (!gain?.comfort) side.comfort = clampNeed(side.comfort - MOTIVE_DECAY.comfort * simMinutes);
  agent.emotion = readEmotion(agent);
}

export function moodLabel(agent: Agent): string {
  const { hunger, energy, social, purpose } = agent.needs;
  const { fun, hygiene, comfort } = sideMotives(agent);
  if (hunger < 28) return "Hungry";
  if (energy < 24) return "Worn out";
  if (hygiene < 22) return "Grubby";
  if (needSetOf(agent) === "wellbeing" && social < 28) return "Lonely";
  if (fun < 22) return "Bored";
  if (needSetOf(agent) === "wellbeing" && purpose < 26) return "Restless";
  if (needSetOf(agent) === "wellbeing" && comfort < 24) return "Unsettled";
  const average = (hunger + energy + social + purpose + fun + hygiene + comfort) / 7;
  if (average > 72) return "Content";
  return "Steady";
}

/**
 * A reading of how this person feels, from what is low and from the slant of memory.
 * It biases a score. It does not choose the action, spend money, or change an object.
 */
export function readEmotion(agent: Agent): { name: EmotionName; strength: number } {
  const levels = motiveLevels(agent);
  const full = needSetOf(agent) === "wellbeing";
  const candidates: [EmotionName, number][] = [
    ["hungry", levels.hunger],
    ["tired", levels.energy],
    ["bored", levels.fun],
    ["grubby", levels.hygiene],
  ];
  if (full) {
    candidates.push(["lonely", agent.needs.social], ["restless", agent.needs.purpose], ["uneasy", levels.comfort]);
  }
  let name: EmotionName = "content";
  let worst = 100;
  for (const [candidate, value] of candidates) {
    if (value < worst) {
      worst = value;
      name = candidate;
    }
  }
  if (worst >= 62) {
    const slant = memorySlant(agent);
    if (slant > 0.2 && levels.fun > 58) return { name: "cheerful", strength: Math.min(1, slant) };
    return { name: "content", strength: Math.max(0, Math.min(1, (worst - 62) / 38)) };
  }
  return { name, strength: Math.max(0, Math.min(1, (62 - worst) / 40)) };
}
