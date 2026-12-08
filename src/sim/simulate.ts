import { applyGroupShift, cancelAction, finishSocial, progressAction, beginIntent, queueWalk, startPlayerUse, syncHands, updateCommutes } from "./actions";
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
import { decayNeeds, motiveLevels } from "./needs";
import { applyStream } from "./stream";
import { practiceSkill } from "./study";
import { DEFAULT_TIMESCALE, SUBSTEP, advanceClock, isNight } from "./time";
import type { Agent, World } from "./types";
import { visitSteps } from "./visit";
import { servingsHeld } from "./object-actions";

function nowMinutes(world: World): number {
  return world.clock.day * 1440 + world.clock.minute;
}

/**
 * A stroll can be cut short for a meal, a bed, or something fun.
 * The same lines the scores already use: hunger under 35, fun under 30,
 * energy under 45 by day, and any energy that is not already full at night.
 */
function motivePull(world: World, agent: Agent): boolean {
  if (agent.needs.hunger < 35) return true;
  if (motiveLevels(agent).fun < 30) return true;
  if (agent.needs.energy > 88) return false;
  if (isNight(world.clock.minute)) return true;
  return agent.needs.energy < 45;
}

function maybeDecide(world: World, agent: Agent): void {
  if (agent.role !== "resident") return;
  const running = runningActivities(agent);
  const stroll = running.length === 1 && running[0].type === "go" && running[0].next.type === "idle" ? running[0] : null;
  const due = nowMinutes(world) >= agent.thinkAt;
  // Walking and talking, or sitting and eating, is not a free moment to pick something else.
  // A stroll whose timer has not come up still gives way when hunger, energy, or fun is pressing.
  if (running.length > 0 && !(stroll && (due || motivePull(world, agent)))) return;
  const intent = chooseIntent(world, agent);
  // Work, company, weather, and the cab keep the stroll's timer. Only these three may end it early.
  if (stroll && !due && intent.type !== "eat" && intent.type !== "sleep" && intent.type !== "fun") {
    agent.thinkAt = nowMinutes(world) + 3;
    return;
  }
  beginIntent(world, agent, intent);
  if (stroll && agent.action === stroll) agent.thinkAt = nowMinutes(world) + 3;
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
  if (world.clock.day !== day) rollDuties(world);
  agePeople(world, simMinutes);
  driftNeighborhood(world, simMinutes);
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
  for (const step of visitSteps(world)) {
    const agent = world.agents.find((item) => item.id === step.agentId);
    if (!agent) continue;
    cancelAction(world, agent);
    queueWalk(world, agent, step.x, step.z, 0);
  }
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
