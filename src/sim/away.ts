import { progressAction, WALK_SPEED } from "./actions";
import type { Agent, World } from "./types";

/**
 * People the camera cannot see keep one life on the same ground. Each current
 * action is an event played out over sim time: a walk along the route already
 * chosen, or a use that keeps its object in the hands. Crossing into view
 * samples that event. It does not start a new route and it does not let go.
 *
 * The city is still one world. This does not load a lot or remove a person.
 */

/** Inside this distance a person is drawn in full. Past the far distance they are an event. */
export const VIEW_NEAR = 16;
export const VIEW_FAR = 21;

const presence = new WeakMap<Agent, boolean>();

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
 * Advance one off-screen event by the same step the full sim would walk.
 * Position stays on the route. A use in progress is the same action, so a
 * book, fork, or handset is still held when the camera arrives.
 */
export function advanceAway(world: World, agent: Agent, realSeconds: number, simMinutes: number): void {
  const action = agent.action;
  if (!action) return;
  if (action.type === "go") {
    stepRoute(world, agent, realSeconds);
    return;
  }
  progressAction(world, agent, realSeconds, simMinutes);
}

function stepRoute(world: World, agent: Agent, realSeconds: number): void {
  const action = agent.action;
  if (!action || action.type !== "go") return;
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
  if (agent.action === action && action.waypoints.length === 0) progressAction(world, agent, 0, 0);
}
