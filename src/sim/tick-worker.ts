import { dropQueued, offerSocial, performDuty, queueUse, queueWalk, stopAction, takeNotices, takeStairs } from "./actions";
import type { DutyOrder } from "./duties";
import { changeInto } from "./dress";
import { captureTick } from "./live-tick";
import type { Occasion } from "./look/types";
import { deserializeWorld } from "./save";
import { simulate } from "./simulate";
import type { World } from "./types";

type Incoming =
  | { type: "start"; raw: string; generation: number; paused: boolean; paceStamp: number }
  | { type: "replace"; raw: string; generation: number; paceStamp: number }
  | { type: "pause"; generation: number }
  | { type: "input"; wishX: number; wishZ: number }
  | { type: "watch"; x: number; z: number }
  | { type: "interact" }
  | { type: "pace"; scale: number; stamp: number }
  | { type: "use"; agentId: string; objectId: string; actionId: string }
  | { type: "stop"; agentId: string }
  | { type: "drop"; agentId: string; index: number }
  | { type: "stairs"; agentId: string; stairId: string }
  | { type: "walk"; agentId: string; x: number; z: number; story: number }
  | { type: "social"; agentId: string; targetId: string; offerId: string }
  | { type: "dress"; agentId: string; occasion: Occasion }
  | { type: "duty"; order: DutyOrder };

const scope = self as unknown as {
  onmessage: ((event: MessageEvent<Incoming>) => void) | null;
  postMessage(message: unknown): void;
};

let world: World | null = null;
let generation = 0;
let paused = false;
let wishX = 0;
let wishZ = 0;
let interact = false;
let paceStamp = 0;
let last = performance.now();

function player(id: string) {
  return world?.agents.find((agent) => agent.id === id) ?? null;
}

function postTick(): void {
  if (!world) return;
  scope.postMessage({ type: "tick", tick: captureTick(world, generation, takeNotices(world), paceStamp) });
}

/** Something a message changed (an order, a pace): the window must hear it even if no substep runs. */
let dirty = false;

scope.onmessage = (event) => {
  const message = event.data;
  dirty = true;
  if (message.type === "start" || message.type === "replace") {
    world = deserializeWorld(message.raw);
    generation = message.generation;
    paceStamp = message.paceStamp;
    paused = message.type === "start" ? message.paused : false;
    if (!paused) postTick();
    return;
  }
  if (message.type === "pause") {
    paused = true;
    generation = message.generation;
    return;
  }
  if (!world) return;
  if (message.type === "input") {
    wishX = message.wishX;
    wishZ = message.wishZ;
    return;
  }
  if (message.type === "watch") {
    world.watch = { x: message.x, z: message.z };
    return;
  }
  if (message.type === "interact") {
    interact = true;
    return;
  }
  if (message.type === "pace") {
    world.clock.timeScale = message.scale;
    paceStamp = message.stamp;
    return;
  }
  if (message.type === "use") {
    const agent = player(message.agentId);
    const result = agent ? queueUse(world, agent, message.objectId, message.actionId) : { ok: false as const, reason: "Nobody to play" };
    scope.postMessage({ type: "result", result });
    return;
  }
  if (message.type === "stop") {
    const agent = player(message.agentId);
    if (agent) stopAction(world, agent);
    return;
  }
  if (message.type === "drop") {
    const agent = player(message.agentId);
    if (agent) dropQueued(agent, message.index);
    return;
  }
  if (message.type === "stairs") {
    const agent = player(message.agentId);
    if (agent) takeStairs(world, agent, message.stairId);
    return;
  }
  if (message.type === "walk") {
    const agent = player(message.agentId);
    const result = agent ? queueWalk(world, agent, message.x, message.z, message.story) : { ok: false as const, reason: "Nobody to play" };
    scope.postMessage({ type: "result", result });
    return;
  }
  if (message.type === "social") {
    const agent = player(message.agentId);
    if (agent) offerSocial(world, agent, message.targetId, message.offerId);
    return;
  }
  if (message.type === "dress") {
    const agent = player(message.agentId);
    if (agent) changeInto(world, agent, message.occasion, "player");
    return;
  }
  if (message.type === "duty") {
    const agent = world.agents.find((person) => person.role === "player");
    if (agent) performDuty(world, agent, message.order);
  }
};

function loop(): void {
  const now = performance.now();
  const dt = Math.min(0.05, (now - last) / 1000);
  last = now;
  if (world && !paused) {
    world.control.wishX = wishX;
    world.control.wishZ = wishZ;
    if (interact) {
      world.control.interact = true;
      interact = false;
    }
    const before = world.clock.day * 1440 + world.clock.minute;
    simulate(world, dt);
    // The sim moves in 50 ms substeps and this loop runs every 16: a snapshot (tens of KB, cloned and
    // applied on the window's side) goes only when a substep ran or a message changed something.
    if (dirty || world.clock.day * 1440 + world.clock.minute !== before) {
      dirty = false;
      postTick();
    }
  }
  setTimeout(loop, 16);
}

loop();
