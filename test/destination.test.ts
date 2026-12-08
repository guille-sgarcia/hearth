import { describe, expect, it } from "vitest";
import { bodyClearance } from "../src/sim/bodies";
import { dropQueued, queueUse, queueWalk, stopAction } from "../src/sim/actions";
import { simulate } from "../src/sim/simulate";
import { createWorld } from "../src/sim/world";
import type { Agent, World } from "../src/sim/types";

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
});
