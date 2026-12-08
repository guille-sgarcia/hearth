import type { DutyOrder } from "./duties";
import type { Occasion } from "./look/types";
import type { SimTick } from "./live-tick";

export type UseResult = { ok: true } | { ok: false; reason: string };

type TickHandler = (tick: SimTick) => void;
type ResultHandler = (result: UseResult) => void;

export type SimThread = {
  readonly paused: boolean;
  readonly paceStamp: number;
  input(wishX: number, wishZ: number): void;
  /** Where the camera is, so people far from it run as timed events. */
  watch(x: number, z: number): void;
  interact(): void;
  pace(scale: number): void;
  use(agentId: string, objectId: string, actionId: string): void;
  stop(agentId: string): void;
  drop(agentId: string, index: number): void;
  stairs(agentId: string, stairId: string): void;
  walk(agentId: string, x: number, z: number, story: number): void;
  social(agentId: string, targetId: string, offerId: string): void;
  dress(agentId: string, occasion: Occasion): void;
  duty(order: DutyOrder): void;
  pause(): void;
  replace(raw: string): void;
  onTick(handler: TickHandler): void;
  onResult(handler: ResultHandler): void;
};

/**
 * The simulation clock. The window thread renders the latest tick while this worker steps the world.
 */
export function startSimThread(raw: string, startPaused: boolean): SimThread {
  const worker = new Worker(new URL("./tick-worker.ts", import.meta.url), { type: "module" });
  let generation = 1;
  let paused = startPaused;
  let paceStamp = 0;
  let onTick: TickHandler | null = null;
  let onResult: ResultHandler | null = null;

  worker.onmessage = (event: MessageEvent<{ type: "tick"; tick: SimTick } | { type: "result"; result: UseResult }>) => {
    const message = event.data;
    if (message.type === "tick") {
      if (paused || message.tick.generation !== generation) return;
      onTick?.(message.tick);
      return;
    }
    onResult?.(message.result);
  };

  worker.postMessage({ type: "start", raw, generation, paused, paceStamp });

  return {
    get paused() {
      return paused;
    },
    get paceStamp() {
      return paceStamp;
    },
    input(wishX, wishZ) {
      if (paused) return;
      worker.postMessage({ type: "input", wishX, wishZ });
    },
    watch(x, z) {
      worker.postMessage({ type: "watch", x, z });
    },
    interact() {
      if (paused) return;
      worker.postMessage({ type: "interact" });
    },
    pace(scale) {
      paceStamp += 1;
      if (paused) return;
      worker.postMessage({ type: "pace", scale, stamp: paceStamp });
    },
    use(agentId, objectId, actionId) {
      if (paused) return;
      worker.postMessage({ type: "use", agentId, objectId, actionId });
    },
    stop(agentId) {
      if (paused) return;
      worker.postMessage({ type: "stop", agentId });
    },
    drop(agentId, index) {
      if (paused) return;
      worker.postMessage({ type: "drop", agentId, index });
    },
    stairs(agentId, stairId) {
      if (paused) return;
      worker.postMessage({ type: "stairs", agentId, stairId });
    },
    walk(agentId, x, z, story) {
      if (paused) return;
      worker.postMessage({ type: "walk", agentId, x, z, story });
    },
    social(agentId, targetId, offerId) {
      if (paused) return;
      worker.postMessage({ type: "social", agentId, targetId, offerId });
    },
    dress(agentId, occasion) {
      if (paused) return;
      worker.postMessage({ type: "dress", agentId, occasion });
    },
    duty(order) {
      if (paused) return;
      worker.postMessage({ type: "duty", order });
    },
    pause() {
      paused = true;
      generation += 1;
      worker.postMessage({ type: "pause", generation });
    },
    replace(next) {
      paused = false;
      generation += 1;
      worker.postMessage({ type: "replace", raw: next, generation, paceStamp });
    },
    onTick(handler) {
      onTick = handler;
    },
    onResult(handler) {
      onResult = handler;
    },
  };
}
