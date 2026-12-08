import { shopOpen } from "./block";
import type { Agent, Skill, World } from "./types";

/**
 * The reading room is the Ash bookcase. Adele goes there.
 * The reading skill has one part, the page. Its tick rises while she is in
 * the room and the bookcase is open, and fades slowly once she leaves or it shuts.
 */
export const TRAINING_ROOM = {
  id: "reading-room",
  name: "Reading room",
  objectId: "ash-bookcase",
  x: 5.35,
  z: 9.3,
  radius: 1.6,
} as const;

export const STUDENT_ID = "adele";

/** One tick per sim-minute in the room. */
export const SKILL_GAIN_PER_MINUTE = 1;

/** Unused pages fade much more slowly than they were learned. */
export const SKILL_FADE_PER_MINUTE = 0.04;

export function readingSkill(agent: Agent): Skill | undefined {
  return agent.skills?.find((skill) => skill.id === "reading" && skill.part === "page");
}

export function inTrainingRoom(agent: Agent): boolean {
  return Math.hypot(agent.x - TRAINING_ROOM.x, agent.z - TRAINING_ROOM.z) <= TRAINING_ROOM.radius;
}

/** The Ash bookcase teaches while the reading room's door is open. */
export function bookcaseOpen(day: number, minute: number): boolean {
  return shopOpen("reading-room", day, minute);
}

/**
 * How much the reading room appeals. Null for anyone else, when the bookcase
 * is shut, or when hunger or sleep should win. Standing in the room is not a new errand.
 */
export function studyOffer(world: World, agent: Agent): number | null {
  if (agent.id !== STUDENT_ID || !bookcaseOpen(world.clock.day, world.clock.minute)) return null;
  if (agent.needs.hunger < 40 || agent.needs.energy < 35) return null;
  if (inTrainingRoom(agent)) return null;
  const distance = Math.hypot(TRAINING_ROOM.x - agent.x, TRAINING_ROOM.z - agent.z);
  return 64 - distance * 0.2;
}

function ensureReading(agent: Agent): Skill {
  const found = readingSkill(agent);
  if (found) return found;
  const skill: Skill = { id: "reading", part: "page", tick: 0 };
  agent.skills = [...(agent.skills ?? []), skill];
  return skill;
}

/** Raise the page tick in the room while the bookcase is open. Fade it slowly otherwise. */
export function practiceSkill(world: World, simMinutes: number): void {
  if (!(simMinutes > 0)) return;
  const teaching = bookcaseOpen(world.clock.day, world.clock.minute);
  for (const agent of world.agents) {
    const present = agent.id === STUDENT_ID && inTrainingRoom(agent) && teaching;
    if (!present && !readingSkill(agent)) continue;
    const skill = ensureReading(agent);
    if (present) skill.tick = Math.min(100, skill.tick + simMinutes * SKILL_GAIN_PER_MINUTE);
    else skill.tick = Math.max(0, skill.tick - simMinutes * SKILL_FADE_PER_MINUTE);
  }
}
