import { applyGroupShift, finishSocial, progressAction, beginIntent, startPlayerUse, syncHands, updateCommutes } from "./actions";
import { advanceAway, inCameraRange } from "./away";
import { advanceDuties, rollDuties } from "./duties";
import { agePeople } from "./aging";
import { driftNeighborhood } from "./block";
import { runningActivities } from "./channels";
import { markSpeaking, tickConversations } from "./social/model";
import { chooseIntent } from "./decisions";
import { publishHousehold } from "./build-life";
import { maintainGoals } from "./goals";
import { operateShop } from "./lane-shop";
import { syncPurse } from "./link";
import { fadeMemories } from "./memory";
import { decayNeeds } from "./needs";
import { applyStream } from "./stream";
import { practiceSkill } from "./study";
import { DEFAULT_TIMESCALE, SUBSTEP, advanceClock } from "./time";
import type { Agent, World } from "./types";
import { servingsHeld } from "./object-actions";

function nowMinutes(world: World): number {
  return world.clock.day * 1440 + world.clock.minute;
}

function maybeDecide(world: World, agent: Agent): void {
  if (agent.role !== "resident") return;
  const running = runningActivities(agent);
  const wandering = running.length === 1 && running[0].type === "go" && running[0].next.type === "idle";
  // Walking and talking, or sitting and eating, is not a free moment to pick something else.
  const idle = running.length === 0 || (wandering && nowMinutes(world) >= agent.thinkAt);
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
  // Residents walk with the pace. The controlled person keeps a real-time step.
  const residentMotion = realSeconds * (pace / DEFAULT_TIMESCALE);
  const before = nowMinutes(world);
  const day = world.clock.day;
  advanceClock(world.clock, realSeconds);
  const newDay = world.clock.day !== day;
  if (newDay) rollDuties(world);
  agePeople(world, simMinutes);
  driftNeighborhood(world, simMinutes, newDay);
  maintainGoals(world);
  restock(world, before);
  markSpeaking(world);
  const player = world.agents.find((agent) => agent.role === "player");
  if (player && world.control.interact) {
    world.control.interact = false;
    startPlayerUse(world);
  }
  updateCommutes(world);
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
    fadeMemories(agent, simMinutes);
  }
  for (const groupId of tickConversations(world, simMinutes)) finishSocial(world, groupId);
  applyGroupShift(world);
  operateShop(world, simMinutes);
  practiceSkill(world, simMinutes);
  syncPurse(world, simMinutes * 60);
  advanceDuties(world, simMinutes);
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
