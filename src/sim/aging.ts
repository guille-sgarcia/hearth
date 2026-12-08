import { recordMemory } from "./memory";
import type { Agent, LifeStage, World } from "./types";

/** One sim day is one day of age, unless a world sets another speed. */
export const DEFAULT_YEARS_PER_DAY = 1 / 365;

/** A person with no recorded age starts here, which is an adult. */
export const DEFAULT_ADULT_YEARS = 32;

const KNOWN_AGE: Record<string, number> = {
  mira: 29,
  jonah: 31,
  adele: 44,
  ren: 27,
};

export function knownAge(id: string): number {
  return KNOWN_AGE[id] ?? DEFAULT_ADULT_YEARS;
}

export function yearsOf(agent: Pick<Agent, "id" | "ageYears">): number {
  const years = agent.ageYears;
  if (typeof years === "number" && Number.isFinite(years) && years >= 0) return years;
  return knownAge(agent.id);
}

/** Under 18 is a child, from 18 until 65 an adult, and 65 on an elder. */
export function lifeStageOf(years: number): LifeStage {
  if (years < 18) return "child";
  if (years < 65) return "adult";
  return "elder";
}

export function stageLabel(stage: LifeStage): string {
  if (stage === "child") return "Child";
  if (stage === "elder") return "Elder";
  return "Adult";
}

export function setAgeSpeed(world: World, yearsPerDay: number): void {
  world.ageYearsPerDay = cleanAgeSpeed(yearsPerDay);
}

export function cleanAgeSpeed(value: unknown): number {
  if (typeof value === "number" && Number.isFinite(value) && value >= 0) return value;
  return DEFAULT_YEARS_PER_DAY;
}

/** Fill a missing or broken age, then set the stage from that age. */
export function cleanAgentLife(agent: Agent): void {
  agent.ageYears = yearsOf(agent);
  agent.lifeStage = lifeStageOf(agent.ageYears);
}

/**
 * Add age for the sim-minutes the clock just moved.
 * The speed is years per sim day. A held clock never reaches this.
 * Nothing here writes where someone stands or what they are holding.
 */
export function agePeople(world: World, simMinutes: number): void {
  const speed = world.ageYearsPerDay;
  if (!Number.isFinite(speed) || speed <= 0 || !Number.isFinite(simMinutes) || simMinutes <= 0) return;
  const gained = (simMinutes / 1440) * speed;
  for (const agent of world.agents) {
    const beforeYears = yearsOf(agent);
    const before = agent.lifeStage ?? lifeStageOf(beforeYears);
    agent.ageYears = beforeYears + gained;
    const after = lifeStageOf(agent.ageYears);
    agent.lifeStage = after;
    if (after === before) continue;
    const first = agent.name.split(" ")[0] || agent.name;
    const article = after === "child" ? "a" : "an";
    recordMemory(world, agent, {
      text: `${first} is ${article} ${after} now`,
      participants: [agent.id],
      place: agent.homeChunkId,
      weight: 70,
    });
  }
}
