import { describe, expect, it } from "vitest";
import { bodyClearance } from "../src/sim/bodies";
import { BODY_RADIUS, bodyBlocked } from "../src/sim/grid";
import { beginIntent, dropQueued, progressAction, queueUse, queueWalk, stopAction } from "../src/sim/actions";
import { approachOf } from "../src/sim/object-actions";
import { simulate } from "../src/sim/simulate";
import { createWorld } from "../src/sim/world";
import type { Agent, World } from "../src/sim/types";

function lineClear(ax: number, az: number, bx: number, bz: number, radius = BODY_RADIUS): boolean {
  const length = Math.hypot(bx - ax, bz - az);
  const slices = Math.max(1, Math.ceil(length / 0.1));
  for (let i = 1; i < slices; i += 1) {
    const t = i / slices;
    if (bodyBlocked(ax + (bx - ax) * t, az + (bz - az) * t, radius, 0)) return false;
  }
  return true;
}

function playerOf(world: World): Agent {
  const player = world.agents.find((agent) => agent.role === "player");
  if (!player) throw new Error("missing player");
  return player;
}

function parkOthers(world: World, exceptId: string): void {
  for (const agent of world.agents) {
    if (agent.id === exceptId) continue;
    agent.action = { type: "talk", partnerId: exceptId, remaining: 8000 };
    agent.socialCooldown = 400;
    agent.queue = [];
  }
}

describe("destination movement", () => {
  it("does not walk the player from a held direction key", () => {
    const world = createWorld(1);
    const mira = playerOf(world);
    parkOthers(world, mira.id);
    const x = mira.x;
    world.control.wishX = 1;
    world.control.wishZ = 0;
    simulate(world, 1);
    expect(mira.x).toBe(x);
    expect(mira.action).toBeNull();
  });

  it("queues a walk that turns, advances, and idles short of a teleport", () => {
    const world = createWorld(1);
    const mira = playerOf(world);
    parkOthers(world, mira.id);
    mira.action = null;
    mira.queue = [];
    const fromX = mira.x;
    const goalX = mira.x - 3;
    const goalZ = mira.z;
    expect(queueWalk(world, mira, goalX, goalZ, 0).ok).toBe(true);
    const going = mira.action as Agent["action"];
    if (!going || going.type !== "go") throw new Error("walk did not start");
    expect(going.next).toMatchObject({ type: "idle", label: "Go here" });
    const yaw = mira.yaw;
    simulate(world, 0.35);
    expect((mira.action as Agent["action"])?.type).toBe("go");
    expect(mira.x).not.toBe(fromX);
    expect(Math.hypot(mira.x - goalX, mira.z - goalZ)).toBeGreaterThan(0.4);
    expect(mira.yaw).not.toBe(yaw);
    let idle = false;
    for (let t = 0; t < 80 && !idle; t += 1) {
      simulate(world, 0.1);
      idle = mira.action === null;
    }
    expect(idle).toBe(true);
    expect(Math.hypot(mira.x - goalX, mira.z - goalZ)).toBeLessThan(0.75);
  });

  it("finishes the walk before a queued sit, and stop leaves the spot free", () => {
    const world = createWorld(1);
    const mira = playerOf(world);
    parkOthers(world, mira.id);
    mira.action = null;
    mira.queue = [];
    const seat = world.objects.find((object) => object.id === "ash-seat");
    if (!seat) throw new Error("missing seat");
    expect(queueWalk(world, mira, 10.2, 5.2, 0).ok).toBe(true);
    expect(queueUse(world, mira, seat.id, "sit").ok).toBe(true);
    expect(mira.queue?.map((item) => item.label)).toEqual(["Sit"]);
    const going = mira.action as Agent["action"];
    if (!going || going.type !== "go") throw new Error("walk did not start");
    expect(going.next.type).toBe("idle");
    const walking = mira.x;
    stopAction(world, mira);
    expect(mira.action).toBeNull();
    expect(mira.queue).toEqual([]);
    expect(mira.x).toBe(walking);
    expect(seat.occupantId).toBeNull();
  });

  it("does not send a second person to a spot someone is already bound for", () => {
    const world = createWorld(1);
    const mira = playerOf(world);
    const adele = world.agents.find((agent) => agent.id === "adele");
    if (!adele) throw new Error("missing adele");
    parkOthers(world, mira.id);
    adele.action = null;
    adele.queue = [];
    adele.story = 0;
    const spot = { x: 11.2, z: 7.4 };
    adele.x = spot.x;
    adele.z = spot.z;
    mira.action = null;
    mira.queue = [];
    expect(queueWalk(world, mira, spot.x, spot.z, 0).ok).toBe(true);
    const action = mira.action as Agent["action"];
    if (!action || action.type !== "go") throw new Error("walk did not start");
    const last = action.waypoints[action.waypoints.length - 1];
    const apart = bodyClearance(mira.appearance, adele.appearance);
    expect(Math.hypot(last.x - adele.x, last.z - adele.z)).toBeGreaterThanOrEqual(apart - 0.02);
  });

  it("keeps a later walk when an earlier one is taken off the list", () => {
    const world = createWorld(1);
    const mira = playerOf(world);
    parkOthers(world, mira.id);
    mira.action = { type: "use", objectId: "ash-seat", verb: "sit", clip: "sit", remaining: 30, stage: "hold", stageTime: 0, label: "Sit" };
    const seat = world.objects.find((object) => object.id === "ash-seat");
    if (seat) seat.occupantId = mira.id;
    expect(queueWalk(world, mira, 9.2, 6.2, 0).ok).toBe(true);
    expect(queueUse(world, mira, "ash-bed", "nap").ok).toBe(true);
    expect(mira.queue?.map((item) => item.label)).toEqual(["Go here", "Nap"]);
    dropQueued(mira, 0);
    expect(mira.queue?.map((item) => item.label)).toEqual(["Nap"]);
    expect(seat?.occupantId).toBe(mira.id);
  });

  it("crosses open floor in one straight walk", () => {
    const world = createWorld(1);
    const mira = playerOf(world);
    parkOthers(world, mira.id);
    mira.action = null;
    mira.queue = [];
    const goalX = mira.x - 1.6;
    const goalZ = mira.z + 0.35;
    expect(lineClear(mira.x, mira.z, goalX, goalZ)).toBe(true);
    expect(queueWalk(world, mira, goalX, goalZ, 0).ok).toBe(true);
    const going = mira.action as Agent["action"];
    if (!going || going.type !== "go") throw new Error("walk did not start");
    expect(going.waypoints.length).toBeLessThanOrEqual(2);
    let ax = mira.x;
    let az = mira.z;
    for (const point of going.waypoints) {
      expect(lineClear(ax, az, point.x, point.z)).toBe(true);
      ax = point.x;
      az = point.z;
    }
  });

  it("goes around the bed instead of cutting through it", () => {
    const world = createWorld(1);
    const mira = playerOf(world);
    parkOthers(world, mira.id);
    mira.action = null;
    mira.queue = [];
    mira.x = 12.9;
    mira.z = 6.5;
    const goalX = 13.5;
    const goalZ = 3.35;
    expect(lineClear(mira.x, mira.z, goalX, goalZ, 0.2)).toBe(false);
    expect(queueWalk(world, mira, goalX, goalZ, 0).ok).toBe(true);
    const going = mira.action as Agent["action"];
    if (!going || going.type !== "go") throw new Error("walk did not start");
    let ax = mira.x;
    let az = mira.z;
    for (const point of going.waypoints) {
      expect(lineClear(ax, az, point.x, point.z, 0.28), `${ax},${az} -> ${point.x},${point.z}`).toBe(true);
      ax = point.x;
      az = point.z;
    }
  });

  it("frees the table and the chair when the walk to eat is stopped", () => {
    const world = createWorld(1);
    const mira = playerOf(world);
    parkOthers(world, mira.id);
    mira.action = null;
    mira.queue = [];
    const table = world.objects.find((object) => object.id === "ash-table");
    const seat = world.objects.find((object) => object.id === "ash-seat");
    if (!table || !seat) throw new Error("missing dining furniture");
    expect(queueUse(world, mira, table.id, "eat").ok).toBe(true);
    expect(table.occupantId).toBe(mira.id);
    expect(seat.occupantId).toBe(mira.id);
    const x = mira.x;
    const z = mira.z;
    stopAction(world, mira);
    expect(mira.x).toBe(x);
    expect(mira.z).toBe(z);
    expect(mira.action).toBeNull();
    expect(mira.queue).toEqual([]);
    expect(table.occupantId).toBeNull();
    expect(seat.occupantId).toBeNull();
  });

  it("frees a paused seat and the bed when sleep is cancelled on the way", () => {
    const world = createWorld(1);
    const mira = playerOf(world);
    parkOthers(world, mira.id);
    const table = world.objects.find((object) => object.id === "ash-table");
    const seat = world.objects.find((object) => object.id === "ash-seat");
    const bed = world.objects.find((object) => object.id === "ash-bed");
    if (!table || !seat || !bed) throw new Error("missing furniture");
    const approach = approachOf(world, table, mira.id, "eat");
    mira.x = approach.x;
    mira.z = approach.z;
    mira.story = table.story ?? 0;
    mira.action = null;
    mira.queue = [];
    expect(queueUse(world, mira, seat.id, "sit").ok).toBe(true);
    expect(queueUse(world, mira, table.id, "eat").ok).toBe(true);
    beginIntent(world, mira, { type: "sleep", objectId: bed.id, offerId: "sleep" });
    expect(seat.occupantId).toBe(mira.id);
    expect(bed.occupantId).toBe(mira.id);
    stopAction(world, mira);
    expect(seat.occupantId).toBeNull();
    expect(table.occupantId).toBeNull();
    expect(bed.occupantId).toBeNull();
    expect(mira.queue).toEqual([]);
  });

  it("frees the chair when sleep takes over the walk, and stop frees the bed", () => {
    const world = createWorld(1);
    const mira = playerOf(world);
    const adele = world.agents.find((agent) => agent.id === "adele");
    if (!adele) throw new Error("missing adele");
    parkOthers(world, mira.id);
    adele.action = null;
    adele.queue = [];
    adele.story = 0;
    const seat = world.objects.find((object) => object.id === "ash-seat");
    const bed = world.objects.find((object) => object.id === "ash-bed");
    if (!seat || !bed) throw new Error("missing furniture");
    mira.action = null;
    mira.queue = [];
    expect(queueUse(world, mira, seat.id, "sit").ok).toBe(true);
    expect(seat.occupantId).toBe(mira.id);
    beginIntent(world, mira, { type: "sleep", objectId: bed.id, offerId: "sleep" });
    expect(seat.occupantId).toBeNull();
    expect(bed.occupantId).toBe(mira.id);
    expect(queueUse(world, adele, seat.id, "sit").ok).toBe(true);
    expect(seat.occupantId).toBe(adele.id);
    stopAction(world, mira);
    expect(bed.occupantId).toBeNull();
    expect(seat.occupantId).toBe(adele.id);
  });

  it("keeps a seat sleep had paused until that sleep is cancelled", () => {
    const world = createWorld(1);
    const mira = playerOf(world);
    const adele = world.agents.find((agent) => agent.id === "adele");
    if (!adele) throw new Error("missing adele");
    parkOthers(world, mira.id);
    adele.action = null;
    adele.queue = [];
    adele.story = 0;
    const seat = world.objects.find((object) => object.id === "ash-seat");
    const bed = world.objects.find((object) => object.id === "ash-bed");
    if (!seat || !bed) throw new Error("missing furniture");
    const approach = approachOf(world, seat, mira.id, "sit");
    mira.x = approach.x;
    mira.z = approach.z;
    mira.story = seat.story ?? 0;
    mira.action = {
      type: "use",
      objectId: seat.id,
      verb: "sit",
      clip: "sit",
      remaining: 20,
      stage: "hold",
      stageTime: 1,
      label: "Sit",
    };
    mira.queue = [];
    seat.occupantId = mira.id;
    beginIntent(world, mira, { type: "sleep", objectId: bed.id, offerId: "sleep" });
    expect(seat.occupantId).toBe(mira.id);
    expect(bed.occupantId).toBe(mira.id);
    expect(queueUse(world, adele, seat.id, "sit").ok).toBe(false);
    stopAction(world, mira);
    expect(seat.occupantId).toBeNull();
    expect(bed.occupantId).toBeNull();
    expect(mira.queue).toEqual([]);
    expect(queueUse(world, adele, seat.id, "sit").ok).toBe(true);
  });

  it("does not send a second person to a standing spot waiting on the list", () => {
    const world = createWorld(1);
    const mira = playerOf(world);
    const adele = world.agents.find((agent) => agent.id === "adele");
    if (!adele) throw new Error("missing adele");
    parkOthers(world, mira.id);
    adele.action = null;
    adele.queue = [];
    adele.story = 0;
    adele.x = mira.x;
    adele.z = mira.z + 3;
    mira.action = null;
    mira.queue = [];
    const first = { x: mira.x - 1.4, z: mira.z + 0.2 };
    const second = { x: mira.x + 1.5, z: mira.z + 0.15 };
    expect(queueWalk(world, mira, first.x, first.z, 0).ok).toBe(true);
    expect(queueWalk(world, mira, second.x, second.z, 0).ok).toBe(true);
    const waiting = mira.queue?.find((item) => item.to)?.to;
    if (!waiting) throw new Error("second walk was not queued");
    expect(queueWalk(world, adele, waiting.x, waiting.z, waiting.story).ok).toBe(true);
    const going = adele.action as Agent["action"];
    if (!going || going.type !== "go") throw new Error("walk did not start");
    const last = going.waypoints[going.waypoints.length - 1];
    const apart = bodyClearance(mira.appearance, adele.appearance);
    expect(Math.hypot(last.x - waiting.x, last.z - waiting.z)).toBeGreaterThanOrEqual(apart - 0.02);
  });

  it("does not start a use on a standing spot someone already has", () => {
    const world = createWorld(1);
    const mira = playerOf(world);
    const adele = world.agents.find((agent) => agent.id === "adele");
    if (!adele) throw new Error("missing adele");
    parkOthers(world, mira.id);
    const seat = world.objects.find((object) => object.id === "ash-seat");
    if (!seat) throw new Error("missing seat");
    adele.action = null;
    adele.queue = [];
    adele.story = 0;
    mira.action = null;
    mira.queue = [];
    expect(queueUse(world, mira, seat.id, "sit").ok).toBe(true);
    const going = mira.action as Agent["action"];
    if (!going || going.type !== "go") throw new Error("walk did not start");
    const last = going.waypoints[going.waypoints.length - 1];
    adele.x = last.x;
    adele.z = last.z;
    adele.story = last.story ?? 0;
    adele.queue = [{ objectId: "", verb: "sit", clip: "sit", label: "Go here", hold: 0, to: { x: adele.x + 4, z: adele.z, story: 0 } }];
    for (let step = 0; step < 400; step += 1) {
      const action = mira.action as Agent["action"];
      if (!action || action.type !== "go") break;
      progressAction(world, mira, 0.2, 0);
    }
    const after = mira.action as Agent["action"];
    const started = Boolean(after && after.type === "use" && after.objectId === seat.id);
    expect(started).toBe(false);
    expect(seat.occupantId).not.toBe(mira.id);
  });

  it("does not let a second person take a chair someone is walking to", () => {
    const world = createWorld(1);
    const mira = playerOf(world);
    const adele = world.agents.find((agent) => agent.id === "adele");
    if (!adele) throw new Error("missing adele");
    parkOthers(world, mira.id);
    adele.action = null;
    adele.queue = [];
    adele.story = 0;
    mira.action = null;
    mira.queue = [];
    expect(queueUse(world, mira, "ash-seat", "sit").ok).toBe(true);
    const seat = world.objects.find((object) => object.id === "ash-seat");
    expect(seat?.occupantId).toBe(mira.id);
    const second = queueUse(world, adele, "ash-seat", "sit");
    expect(second.ok).toBe(false);
    expect(seat?.occupantId).toBe(mira.id);
  });

  it("does not stand a second person on the spot the chair is used from", () => {
    const world = createWorld(1);
    const mira = playerOf(world);
    const adele = world.agents.find((agent) => agent.id === "adele");
    if (!adele) throw new Error("missing adele");
    parkOthers(world, mira.id);
    const seat = world.objects.find((object) => object.id === "ash-seat");
    if (!seat) throw new Error("missing seat");
    adele.action = null;
    adele.queue = [];
    adele.story = 0;
    adele.x = seat.useX;
    adele.z = seat.useZ;
    mira.action = null;
    mira.queue = [];
    const sent = queueUse(world, mira, seat.id, "sit");
    const apart = bodyClearance(mira.appearance, adele.appearance);
    if (!sent.ok) {
      expect(seat.occupantId).toBeNull();
      return;
    }
    const going = mira.action as Agent["action"];
    if (!going || going.type !== "go") throw new Error("walk did not start");
    const last = going.waypoints[going.waypoints.length - 1];
    expect(Math.hypot(last.x - adele.x, last.z - adele.z)).toBeGreaterThanOrEqual(apart - 0.02);
  });

  it("keeps the first walk while a second one waits, then does the second", () => {
    const world = createWorld(1);
    const mira = playerOf(world);
    parkOthers(world, mira.id);
    mira.action = null;
    mira.queue = [];
    const first = { x: mira.x - 1.4, z: mira.z + 0.2 };
    const second = { x: mira.x + 1.5, z: mira.z + 0.15 };
    expect(queueWalk(world, mira, first.x, first.z, 0).ok).toBe(true);
    expect(queueWalk(world, mira, second.x, second.z, 0).ok).toBe(true);
    expect(mira.queue?.map((item) => item.label)).toEqual(["Go here"]);
    const going = mira.action as Agent["action"];
    if (!going || going.type !== "go") throw new Error("walk did not start");
    const last = going.waypoints[going.waypoints.length - 1];
    expect(Math.hypot(last.x - first.x, last.z - first.z)).toBeLessThan(0.75);
    expect(Math.hypot(last.x - second.x, last.z - second.z)).toBeGreaterThan(1);
    let reachedFirst = false;
    for (let t = 0; t < 80 && !reachedFirst; t += 1) {
      simulate(world, 0.1);
      reachedFirst = Math.hypot(mira.x - first.x, mira.z - first.z) < 0.75;
      if (!reachedFirst) expect(Math.hypot(mira.x - second.x, mira.z - second.z)).toBeGreaterThan(1);
    }
    expect(reachedFirst).toBe(true);
    let reachedSecond = false;
    for (let t = 0; t < 80 && !reachedSecond; t += 1) {
      simulate(world, 0.1);
      reachedSecond = Math.hypot(mira.x - second.x, mira.z - second.z) < 0.75;
    }
    expect(reachedSecond).toBe(true);
  });
});
