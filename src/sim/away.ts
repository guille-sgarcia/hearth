import { progressAction, WALK_SPEED } from "./actions";
import { emptyChannels, ensureChannels, mirror } from "./channels";
import type { Action, Agent, World } from "./types";

/**
 * People the camera cannot see keep one life on the same ground. A walk is one
 * timed step along the route already chosen. A use keeps running, so a held
 * object stays in the hands. Crossing into view continues that same step.
 * It does not start a new route and it does not let go.
 *
 * The city is still one world. This does not load a lot or remove a person.
 */

/** Inside this distance a person is drawn in full. Past the far distance they are an event. */
export const VIEW_NEAR = 16;
export const VIEW_FAR = 21;

const presence = new WeakMap<Agent, boolean>();
const CHANNELS = ["posture", "hands", "attention"] as const;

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
