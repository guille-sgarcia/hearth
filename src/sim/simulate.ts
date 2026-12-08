import { progressAction, beginIntent, cancelAction, moveAgent, startPlayerUse, stopAction, syncHands } from "./actions";
import { advanceAway, inCameraRange } from "./away";
import { chooseIntent } from "./decisions";
import { publishHousehold } from "./build-life";
import { ageResidents, refreshDistrict } from "./life";
import { syncPurse } from "./link";
import { decayNeeds } from "./needs";
import { applyStream } from "./stream";
import { DEFAULT_TIMESCALE, SUBSTEP, advanceClock } from "./time";
import type { Agent, World } from "./types";
import { servingsHeld } from "./object-actions";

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

/** Sim-minutes for a larder or cupboard to get one serving back (the household shops). */
export const RESTOCK_MINUTES = 40;

/** Food pieces fill back up slowly, one serving at a time, to what they hold. */
function restock(world: World, before: number): void {
  const now = nowMinutes(world);
  const crossed = Math.floor(now / RESTOCK_MINUTES) - Math.floor(before / RESTOCK_MINUTES);
  if (crossed <= 0) return;
  for (const object of world.objects) {
    if (object.servings === null) continue;
    const full = servingsHeld(object);
    if (object.servings < full) object.servings = Math.min(full, object.servings + crossed);
  }
}

function substep(world: World, realSeconds: number): void {
  publishHousehold(world);
  const pace = world.clock.timeScale;
  if (pace <= 0) return;
  const simMinutes = realSeconds * pace;
  // Residents walk with the pace. The controlled person keeps a real-time step so steering stays usable.
  const residentMotion = realSeconds * (pace / DEFAULT_TIMESCALE);
  const before = nowMinutes(world);
  const dayBefore = world.clock.day;
  advanceClock(world.clock, realSeconds);
  if (world.clock.day > dayBefore) ageResidents(world, world.clock.day - dayBefore);
  restock(world, before);
  const player = world.agents.find((agent) => agent.role === "player");
  if (player) {
    const moving = Math.abs(world.control.wishX) + Math.abs(world.control.wishZ) > 0.12;
    // Steering off a piece in use gets up first (its get-up clip), then walks.
    const using = player.action?.type === "use" && player.action.clip !== "answer";
    if (moving && using) stopAction(world, player);
    else if (moving) {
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
    const seen = inCameraRange(world, agent);
    maybeDecide(world, agent);
    const step = agent.role === "player" ? realSeconds : residentMotion;
    // Off camera, the current action is one timed event. On camera, the same action continues.
    if (seen) {
      if (agent.action) progressAction(world, agent, step, simMinutes);
    } else advanceAway(world, agent, step, simMinutes);
    syncHands(agent);
    decayNeeds(agent, simMinutes);
  }
  syncPurse(world, simMinutes * 60);
  applyStream(world);
}

export function simulate(world: World, realSeconds: number): void {
  if (realSeconds > 0 && world.clock.timeScale <= 0) {
    world.clock.accumulator = 0;
    world.control.interact = false;
  } else if (realSeconds > 0) {
    world.clock.accumulator += realSeconds;
    let guard = 0;
    const guardMax = Math.ceil(realSeconds / SUBSTEP) + 2;
    while (world.clock.accumulator >= SUBSTEP - 1e-9 && guard < guardMax) {
      substep(world, SUBSTEP);
      world.clock.accumulator -= SUBSTEP;
      guard += 1;
    }
  }
  // A held clock still rewrites who is open. A zero-length frame must not skip that.
  refreshDistrict(world);
}
