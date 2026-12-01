import { reservedBy } from "./object-actions";
import { isDayWork, isNight } from "./time";
import type { Agent, ObjectKind, SimObject, World } from "./types";
import { affinityBetween } from "./relationships";

export type Intent =
  | { type: "wander" }
  | { type: "eat"; objectId: string }
  | { type: "sleep"; objectId: string }
  | { type: "work"; objectId: string }
  | { type: "social"; objectId: string }
  | { type: "seek"; partnerId: string };

const FOOD: ObjectKind[] = ["fridge", "cupboard"];
const SOCIAL: ObjectKind[] = ["sofa", "bench", "counter"];

function urge(value: number): number {
  return 100 - value;
}

function dist(agent: Agent, x: number, z: number): number {
  return Math.hypot(agent.x - x, agent.z - z);
}

function usable(world: World, agent: Agent, kind: ObjectKind[]): SimObject[] {
  return world.objects.filter((object) => {
    if (!kind.includes(object.kind)) return false;
    if (reservedBy(world, object.id, agent.id)) return false;
    if (object.servings !== null && object.servings <= 0) return false;
    return true;
  });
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
    let score = hunger * 1.35 - dist(agent, object.useX, object.useZ) * 0.45;
    if (agent.needs.hunger < 35) score += 25;
    if (object.chunkId === agent.homeChunkId) score += 4;
    consider(score, { type: "eat", objectId: object.id });
  }

  for (const object of usable(world, agent, ["bed"])) {
    const tired = urge(agent.needs.energy);
    let score = tired * 1.2 - dist(agent, object.useX, object.useZ) * 0.35;
    if (night) score += 28;
    if (agent.traits.nightOwl && night) score += 16;
    if (!night && agent.needs.energy > 45) score -= 22;
    if (object.chunkId === agent.homeChunkId) score += 10;
    consider(score, { type: "sleep", objectId: object.id });
  }

  for (const object of usable(world, agent, ["desk"])) {
    const restless = urge(agent.needs.purpose);
    let score = restless * (0.55 + agent.traits.diligence) - dist(agent, object.useX, object.useZ) * 0.3;
    score += workHours ? 12 : -8;
    consider(score, { type: "work", objectId: object.id });
  }

  if (agent.socialCooldown <= 0) {
    for (const other of world.agents) {
      if (other.id === agent.id) continue;
      const affinity = affinityBetween(world, agent.id, other.id);
      let score =
        urge(agent.needs.social) * (0.45 + agent.traits.sociability) +
        affinity * 0.35 -
        dist(agent, other.x, other.z) * 0.32;
      if (affinity >= 55) score += 22;
      consider(score, { type: "seek", partnerId: other.id });
    }
    for (const object of usable(world, agent, SOCIAL)) {
      const score =
        urge(agent.needs.social) * (0.45 + agent.traits.sociability) +
        6 -
        dist(agent, object.useX, object.useZ) * 0.4;
      consider(score, { type: "social", objectId: object.id });
    }
  }

  return best;
}
