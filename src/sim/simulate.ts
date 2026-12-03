import { progressAction, beginIntent, cancelAction, moveAgent, startPlayerUse } from "./actions";
import { chooseIntent } from "./decisions";
import { publishHousehold } from "./build-life";
import { syncPurse } from "./link";
import { decayNeeds } from "./needs";
import { applyStream } from "./stream";
import { DEFAULT_TIMESCALE, SUBSTEP, advanceClock } from "./time";
import type { Agent, World } from "./types";

function nowMinutes(world: World): number {
  return world.clock.day * 1440 + world.clock.minute;
}

function maybeDecide(world: World, agent: Agent): void {
  if (agent.role !== "resident") return;
  const wandering = agent.action?.type === "go" && agent.action.next.type === "idle";
  const idle = !agent.action || (wandering && nowMinutes(world) >= agent.thinkAt);
  if (!idle) return;
  beginIntent(world, agent, chooseIntent(world, agent));
  if (agent.action?.type === "go" && agent.action.next.type === "idle") {
    agent.thinkAt = nowMinutes(world) + 3;
  }
}

function substep(world: World, realSeconds: number): void {
  publishHousehold(world);
  const pace = world.clock.timeScale;
  if (pace <= 0) return;
  const simMinutes = realSeconds * pace;
  // Residents walk with the pace. The controlled person keeps a real-time step so steering stays usable.
  const residentMotion = realSeconds * (pace / DEFAULT_TIMESCALE);
  advanceClock(world.clock, realSeconds);
  const player = world.agents.find((agent) => agent.role === "player");
  if (player) {
    const moving = Math.abs(world.control.wishX) + Math.abs(world.control.wishZ) > 0.12;
    if (moving) {
      cancelAction(world, player);
      moveAgent(world, player, world.control.wishX, world.control.wishZ, realSeconds);
    }
    if (world.control.interact) {
      world.control.interact = false;
      if (!moving) startPlayerUse(world);
    }
  }
  for (const agent of world.agents) {
    if (agent.socialCooldown > 0) agent.socialCooldown = Math.max(0, agent.socialCooldown - simMinutes);
    maybeDecide(world, agent);
    if (agent.action) progressAction(world, agent, agent.role === "player" ? realSeconds : residentMotion, simMinutes);
    decayNeeds(agent, simMinutes);
  }
  syncPurse(world, simMinutes * 60);
  applyStream(world);
}

export function simulate(world: World, realSeconds: number): void {
  if (realSeconds <= 0) return;
  if (world.clock.timeScale <= 0) {
    world.clock.accumulator = 0;
    world.control.interact = false;
    return;
  }
  world.clock.accumulator += realSeconds;
  let guard = 0;
  const guardMax = Math.ceil(realSeconds / SUBSTEP) + 2;
  while (world.clock.accumulator >= SUBSTEP - 1e-9 && guard < guardMax) {
    substep(world, SUBSTEP);
    world.clock.accumulator -= SUBSTEP;
    guard += 1;
  }
}
