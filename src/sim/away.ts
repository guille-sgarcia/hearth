import { beginIntent, progressAction, WALK_SPEED } from "./actions";
import { dayPlan, hourClock } from "./calendar";
import { emptyChannels, ensureChannels, mirror, runningActivities } from "./channels";
import { workTrip } from "./commute";
import { chooseIntent, noteDawn } from "./decisions";
import type { Action, Agent, World } from "./types";
import { isSheltered, weatherAt, type WeatherKind } from "./weather";

/**
 * People the camera cannot see keep one life on the same ground. A walk is one
 * timed step along the route already chosen. A use keeps running, so a held
 * object stays in the hands. Crossing into view continues that same step.
 * When the hour or the sky changes, a pose that no longer fits is chosen again.
 * A commute and a book still in the hands are left as they are.
 *
 * The city is still one world. This does not load a lot or remove a person.
 */

/** Inside this distance a person is drawn in full. Past the far distance they are an event. */
export const VIEW_NEAR = 16;
export const VIEW_FAR = 21;

const presence = new WeakMap<Agent, boolean>();
const CHANNELS = ["posture", "hands", "attention"] as const;

type Stamp = { day: number; band: number; sky: WeatherKind };
const posed = new WeakMap<Agent, Stamp>();

function stampOf(world: World): Stamp {
  return {
    day: world.clock.day,
    band: Math.floor(hourClock(world.clock.minute)),
    sky: weatherAt(world.seed, world.clock.day, world.clock.minute).kind,
  };
}

function spotOf(world: World, action: Action): { x: number; z: number } | null {
  if (action.type === "use") {
    const object = world.objects.find((item) => item.id === action.objectId);
    return object ? { x: object.useX, z: object.useZ } : null;
  }
  if (action.type === "go") {
    const next = action.next;
    if (next.type === "use") {
      const object = world.objects.find((item) => item.id === next.objectId);
      return object ? { x: object.useX, z: object.useZ } : null;
    }
  }
  if (action.type === "go" && action.waypoints.length > 0) {
    const last = action.waypoints[action.waypoints.length - 1];
    return last ? { x: last.x, z: last.z } : null;
  }
  return null;
}

function onCommute(action: Action): boolean {
  return action.type === "ride" || action.type === "shift" || workTrip(action);
}

/** The pose still belongs to this hour and this sky. A wander does not. */
function poseFits(world: World, agent: Agent): boolean {
  const running = runningActivities(agent);
  if (running.length === 0) return true;
  if (running.some(onCommute)) return true;
  const plan = dayPlan(world.clock.day, world.clock.minute);
  const weather = weatherAt(world.seed, world.clock.day, world.clock.minute);
  if (running.every((action) => action.type === "go" && action.next.type === "idle")) return false;
  if (weather.wet) {
    for (const action of running) {
      const at = spotOf(world, action);
      if (at && !isSheltered(at.x, at.z)) return false;
    }
  }
  const sleeping = (action: Action): boolean =>
    (action.type === "use" && action.verb === "sleep") ||
    (action.type === "go" && action.next.type === "use" && action.next.verb === "sleep");
  if (plan.nightRest > 10 && !running.some(sleeping)) return false;
  for (const action of running) {
    if (action.type === "use" && (action.clip === "read" || action.clip === "call") && action.stage === "hold" && action.remaining > 0) return true;
    if (sleeping(action) && (plan.nightRest > 0 || agent.needs.energy < 40)) return true;
  }
  return true;
}

/**
 * The hour or the sky changed while this person was off camera.
 * A route already underway is kept until then. A held book is kept.
 * A commute is left to the trip. Anything else is chosen again, so they are
 * not still standing in the pose the camera last saw.
 */
export function catchUpDay(world: World, agent: Agent): void {
  const now = stampOf(world);
  const was = posed.get(agent);
  if (!was) {
    posed.set(agent, now);
    return;
  }
  if (was.day === now.day && was.band === now.band && was.sky === now.sky) return;
  if (poseFits(world, agent)) {
    posed.set(agent, now);
    return;
  }
  const intent = chooseIntent(world, agent);
  beginIntent(world, agent, intent);
  noteDawn(world, agent, intent);
  posed.set(agent, now);
}

/**
 * True when this person should be simulated step by step. The player always is.
 * With no camera, everyone is, so a headless run stays in full. Leaving view
 * waits until the far distance; coming back waits until the near one, so a
 * doorway does not flicker.
 */
export function inCameraRange(world: World, agent: Agent): boolean {
  if (agent.role === "player" || !world.watch) {
    presence.set(agent, true);
    return true;
  }
  const distance = Math.hypot(agent.x - world.watch.x, agent.z - world.watch.z);
  const was = presence.get(agent);
  const seen = was === false ? distance <= VIEW_NEAR : distance <= VIEW_FAR;
  presence.set(agent, seen);
  return seen;
}

/**
 * Advance one off-screen moment by the same step the full sim would walk.
 * Walks move along their waypoints. Other channels keep playing, so a book
 * or a handset is still held when the camera arrives.
 */
export function advanceAway(world: World, agent: Agent, realSeconds: number, simMinutes: number): void {
  ensureChannels(agent);
  const channels = agent.channels ?? emptyChannels();
  agent.channels = channels;
  for (const id of CHANNELS) {
    const action = channels[id];
    if (action?.type === "go" && action.waypoints.length > 0) stepAlong(agent, action, realSeconds);
  }
  const parked: { id: (typeof CHANNELS)[number]; action: Action }[] = [];
  for (const id of CHANNELS) {
    const action = channels[id];
    if (action?.type === "go" && action.waypoints.length > 0) {
      channels[id] = null;
      parked.push({ id, action });
    }
  }
  const parkedActions = new Set(parked.map((item) => item.action));
  if (agent.action && parkedActions.has(agent.action)) {
    const other = CHANNELS.map((id) => channels[id]).find((action) => action && !parkedActions.has(action));
    if (other) agent.action = other;
  }
  if (CHANNELS.some((id) => channels[id])) progressAction(world, agent, realSeconds, simMinutes);
  const live = agent.channels ?? emptyChannels();
  agent.channels = live;
  for (const item of parked) {
    if (!live[item.id]) live[item.id] = item.action;
  }
  mirror(agent);
}

function stepAlong(agent: Agent, action: Extract<Action, { type: "go" }>, realSeconds: number): void {
  let left = WALK_SPEED * Math.max(0, realSeconds);
  while (left > 1e-6 && action.waypoints.length > 0) {
    const target = action.waypoints[0];
    const dx = target.x - agent.x;
    const dz = target.z - agent.z;
    const distance = Math.hypot(dx, dz);
    if (distance <= 0.02) {
      agent.x = target.x;
      agent.z = target.z;
      if (target.story !== undefined) agent.story = target.story;
      action.waypoints.shift();
      continue;
    }
    const step = Math.min(left, distance);
    agent.x += (dx / distance) * step;
    agent.z += (dz / distance) * step;
    agent.yaw = Math.atan2(dx, dz);
    left -= step;
    if (step >= distance - 1e-6) {
      agent.x = target.x;
      agent.z = target.z;
      if (target.story !== undefined) agent.story = target.story;
      action.waypoints.shift();
    }
  }
}
