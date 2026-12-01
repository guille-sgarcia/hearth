import type { Agent, NeedId } from "./types";

const DECAY: Record<NeedId, number> = {
  hunger: 0.16,
  energy: 0.1,
  social: 0.07,
  purpose: 0.08,
};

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
      (need === "energy" && (verb === "sleep" || verb === "nap")) ||
      (need === "purpose" && verb === "work") ||
      (need === "social" && (verb === "sit" || talking));
    if (paused) return;
    agent.needs[need] = clampNeed(agent.needs[need] - DECAY[need] * simMinutes);
  });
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
