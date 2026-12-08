import type { Agent, Memory, World } from "./types";

/** How much importance a memory loses each sim-minute. A middling one lasts about a day. */
const FADE_PER_MINUTE = 0.035;

const MEMORY_CAP = 16;

export interface MemoryInput {
  text: string;
  participants?: string[];
  place?: string;
  weight?: number;
  slant?: number;
}

export function clampWeight(value: number): number {
  if (!Number.isFinite(value)) return 0;
  return Math.max(0, Math.min(100, value));
}

export function clampSlant(value: number): number {
  if (!Number.isFinite(value)) return 0;
  return Math.max(-1, Math.min(1, value));
}

/** Average slant of what this person still remembers. 0 when nothing weighs on them. */
export function memorySlant(agent: Agent): number {
  let mass = 0;
  let slant = 0;
  for (const item of agent.memory) {
    const weight = item.weight ?? 0;
    if (weight <= 0) continue;
    mass += weight;
    slant += weight * (item.slant ?? 0);
  }
  return mass > 0 ? slant / mass : 0;
}

/**
 * One person's record of an event. The other person gets their own call, with their own
 * words, weight, and slant. Nothing here is shared storage.
 */
export function recordMemory(world: World, agent: Agent, input: MemoryInput): void {
  const slant = clampSlant(input.slant ?? 0);
  const weight = clampWeight(input.weight ?? 34 + Math.abs(slant) * 18);
  const participants = (input.participants ?? [agent.id]).filter((id) => id.length > 0);
  const place = input.place && input.place.length > 0 ? input.place : agent.homeChunkId;
  const memory: Memory = {
    minute: world.clock.minute,
    day: world.clock.day,
    text: input.text,
    participants: participants.length > 0 ? participants : [agent.id],
    place,
    weight,
    slant,
  };
  agent.memory.push(memory);
  trimMemories(agent);
}

/** Drop what has faded, then the lightest leftovers past the cap. The newest record stays. */
export function fadeMemories(agent: Agent, simMinutes: number): void {
  if (simMinutes <= 0 || agent.memory.length === 0) return;
  const next: Memory[] = [];
  for (const item of agent.memory) {
    const weight = clampWeight((item.weight ?? 40) - FADE_PER_MINUTE * simMinutes);
    if (weight <= 0.5) continue;
    next.push({ ...item, weight });
  }
  agent.memory = next;
  trimMemories(agent);
}

function trimMemories(agent: Agent): void {
  while (agent.memory.length > MEMORY_CAP) {
    let low = 0;
    const last = agent.memory.length - 1;
    for (let i = 1; i < last; i++) {
      if ((agent.memory[i].weight ?? 0) < (agent.memory[low].weight ?? 0)) low = i;
    }
    agent.memory.splice(low, 1);
  }
}
