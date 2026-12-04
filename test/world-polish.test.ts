import { describe, expect, it } from "vitest";
import { queueUse, stairWay, takeStairs } from "../src/sim/actions";
import { adoptStructure, publishHousehold } from "../src/sim/build-life";
import { ashStairRails } from "../src/building/ash-loft";
import { BODY_RADIUS, bodyBlocked } from "../src/sim/grid";
import { useGain } from "../src/sim/needs";
import { approachOf, bedSide, offersFor } from "../src/sim/object-actions";
import { simulate } from "../src/sim/simulate";
import type { Agent, SimObject, World } from "../src/sim/types";
import { createWorld } from "../src/sim/world";

const player = (world: World): Agent => world.agents.find((agent) => agent.role === "player")!;
const action = (agent: Agent): Agent["action"] => agent.action;

function alone(world: World, keepId: string): void {
  for (const agent of world.agents) {
    if (agent.id === keepId) continue;
    agent.x += 60;
    agent.action = { type: "talk", partnerId: keepId === agent.id ? "x" : agent.id === "jonah" ? "ren" : "jonah", remaining: 8000 };
    agent.socialCooldown = 400;
  }
  for (const object of world.objects) if (object.occupantId !== keepId) object.occupantId = null;
}

function holdOn(world: World, agent: Agent, seconds = 120): boolean {
  for (let t = 0; t < seconds; t += 0.05) {
    simulate(world, 0.05);
    const now = action(agent);
    if (now?.type === "use" && now.stage === "hold") return true;
    if (!now) return false;
  }
  return false;
}

describe("making the bed", () => {
  it("is done from beside the mattress, facing it, not from the foot where it is got into", () => {
    const world = createWorld(1);
    const bed = world.objects.find((object) => object.id === "ash-bed")!;
    const side = bedSide(bed)!;
    expect(side).not.toBeNull();
    expect(bodyBlocked(side.x, side.z, BODY_RADIUS, 0)).toBe(false);
    const spot = approachOf(world, bed, "mira", "tidy");
    expect(spot).toEqual(side);
    // Within reach of the mattress edge: the body's middle is at most 0.8 m out from it.
    const halfX = bed.block!.sx / 2;
    const halfZ = bed.block!.sz / 2;
    const outX = Math.max(0, Math.abs(spot.x - bed.x) - halfX);
    const outZ = Math.max(0, Math.abs(spot.z - bed.z) - halfZ);
    expect(Math.hypot(outX, outZ)).toBeLessThan(0.8);
    expect(Math.hypot(outX, outZ)).toBeGreaterThanOrEqual(BODY_RADIUS);

    const me = player(world);
    alone(world, me.id);
    expect(queueUse(world, me, bed.id, "tidy").ok).toBe(true);
    expect(holdOn(world, me)).toBe(true);
    expect(Math.hypot(me.x - spot.x, me.z - spot.z)).toBeLessThan(0.1);
    // Facing the bed's middle within 30 degrees.
    const toBed = Math.atan2(bed.x - me.x, bed.z - me.z);
    const off = Math.abs(Math.atan2(Math.sin(me.yaw - toBed), Math.cos(me.yaw - toBed)));
    expect(off).toBeLessThan(Math.PI / 6);
  });
});

describe("the player's list", () => {
  it("does not take the same piece twice, nor its chair and its desk", () => {
    const world = createWorld(1);
    const me = player(world);
    alone(world, me.id);
    expect(queueUse(world, me, "ash-bookcase", "read").ok).toBe(true);
    const again = queueUse(world, me, "ash-bookcase", "read");
    expect(again.ok).toBe(false);
    expect(again.ok ? "" : again.reason).toBe("Already on your list");
    expect(queueUse(world, me, "ash-desk", "work").ok).toBe(true);
    expect(queueUse(world, me, "ash-desk-chair", "sit").ok).toBe(false);
    expect((me.queue ?? []).map((item) => item.objectId)).toEqual(["ash-desk"]);
  });

  it("gets up with the get-up when E is pressed while seated", () => {
    const world = createWorld(1);
    const me = player(world);
    alone(world, me.id);
    const seat = world.objects.find((object) => object.id === "ash-seat")!;
    me.x = seat.useX;
    me.z = seat.useZ;
    expect(queueUse(world, me, seat.id, "sit").ok).toBe(true);
    expect(holdOn(world, me)).toBe(true);
    world.control.interact = true;
    simulate(world, 0.05);
    const now = action(me);
    expect(now?.type).toBe("use");
    expect(now?.type === "use" && now.stage).toBe("exit");
  });
});

describe("the house phone", () => {
  it("is answered only by a resident standing by, never the player", () => {
    const world = createWorld(1);
    const me = player(world);
    const jonah = world.agents.find((agent) => agent.id === "jonah")!;
    const ren = world.agents.find((agent) => agent.id === "ren")!;
    const adele = world.agents.find((agent) => agent.id === "adele")!;
    const phone = world.objects.find((object) => object.id === "ash-phone")!;
    for (const agent of world.agents) {
      agent.action = null;
      agent.queue = [];
      agent.socialCooldown = 400;
      agent.needs = { hunger: 95, energy: 95, social: 95, purpose: 95 };
      agent.motives = { fun: 95, hygiene: 95 };
    }
    for (const object of world.objects) object.occupantId = null;
    jonah.x = phone.useX;
    jonah.z = phone.useZ;
    // The player is right beside the caller; Ren is rooms away; Adele is a step away.
    me.x = phone.useX + 0.6;
    me.z = phone.useZ - 0.3;
    ren.x = 13;
    ren.z = 4.5;
    adele.x = phone.useX - 0.7;
    adele.z = phone.useZ - 0.4;
    jonah.action = { type: "use", objectId: phone.id, verb: "sit", clip: "call", remaining: 5, stage: "enter", stageTime: 0, label: "Chat" };
    phone.occupantId = jonah.id;
    // Adele stands about chatting with Ren (free to answer); the player stands idle.
    adele.action = { type: "talk", partnerId: ren.id, remaining: 999 };
    ren.action = { type: "talk", partnerId: adele.id, remaining: 999 };
    for (let t = 0; t < 1.2; t += 0.05) simulate(world, 0.05);
    expect(action(me)).toBeNull();
    expect((ren.action as { clip?: string } | null)?.clip).not.toBe("answer");
    expect((adele.action as { clip?: string } | null)?.clip).toBe("answer");
  });
});

describe("needs from chores", () => {
  it("does not wash the person when the clothes are washed", () => {
    expect(useGain("work", "wash").hygiene ?? 0).toBe(0);
    expect(useGain("work", "wash").purpose ?? 0).toBeGreaterThan(0);
  });
});

describe("pieces placed in build mode", () => {
  function place(world: World, pieces: { id: string; kind: "seat" | "desk"; x: number; z: number; rotation: number }[]): void {
    const model = adoptStructure(world.building, "ash-house");
    model.furniture = pieces.map((piece) => ({
      id: piece.id,
      kind: piece.kind,
      position: { x: piece.x, z: piece.z },
      rotation: piece.rotation,
      footprint: piece.kind === "desk" ? { width: 1.1, depth: 0.55 } : { width: 0.5, depth: 0.5 },
    }));
    world.building = model;
    world.buildRevision += 1;
    publishHousehold(world);
  }

  it("are used from a spot with room for a body, or say there is none", () => {
    const world = createWorld(1);
    // Facing straight into the back wall of the living room, and in the open.
    place(world, [
      { id: "wall-seat", kind: "seat", x: 9.2, z: 12.45, rotation: 0 },
      { id: "open-seat", kind: "seat", x: 7.0, z: 7.0, rotation: Math.PI / 2 },
    ]);
    for (const id of ["raised-wall-seat", "raised-open-seat"]) {
      const piece = world.objects.find((object) => object.id === id) as SimObject;
      expect(piece, id).toBeDefined();
      if (piece.unreachable) continue;
      expect(bodyBlocked(piece.useX, piece.useZ, BODY_RADIUS, 0), id).toBe(false);
    }
    const open = world.objects.find((object) => object.id === "raised-open-seat")!;
    expect(open.unreachable).toBeFalsy();
  });

  it("refuses a piece with nowhere to stand, with a reason", () => {
    const world = createWorld(1);
    const me = player(world);
    place(world, [{ id: "boxed", kind: "seat", x: 7.0, z: 7.0, rotation: 0 }]);
    const piece = world.objects.find((object) => object.id === "raised-boxed")!;
    piece.unreachable = true;
    const result = queueUse(world, me, piece.id, offersFor(piece)[0].id);
    expect(result.ok).toBe(false);
    expect(result.ok ? "" : result.reason).toMatch(/Nowhere to stand/);
  });

  it("lets someone sat on a piece that is moved get up with the get-up, from where it was", () => {
    const world = createWorld(1);
    const me = player(world);
    alone(world, me.id);
    place(world, [{ id: "new-seat", kind: "seat", x: 7.0, z: 7.0, rotation: Math.PI / 2 }]);
    const seat = world.objects.find((object) => object.id === "raised-new-seat")!;
    me.x = seat.useX;
    me.z = seat.useZ;
    expect(queueUse(world, me, seat.id, "sit").ok).toBe(true);
    expect(holdOn(world, me)).toBe(true);
    const was = { x: seat.x, z: seat.z };
    world.building = { ...world.building, furniture: world.building.furniture.map((piece) => (piece.id === "new-seat" ? { ...piece, position: { x: 6.2, z: 7.0 } } : piece)) };
    publishHousehold(world);
    const now = action(me);
    expect(now?.type).toBe("use");
    if (now?.type !== "use") return;
    expect(now.stage).toBe("exit");
    expect(now.from?.x).toBeCloseTo(was.x, 5);
    expect(now.from?.z).toBeCloseTo(was.z, 5);
    expect(world.objects.find((object) => object.id === seat.id)?.occupantId ?? null).toBeNull();
    for (let t = 0; t < 4 && me.action; t += 0.05) simulate(world, 0.05);
    expect(me.action).toBeNull();
  });
});

describe("the stairs", () => {
  it("take the person up to the loft from its foot and back down from its top", () => {
    const world = createWorld(1);
    const me = player(world);
    alone(world, me.id);
    publishHousehold(world);
    me.story = 0;
    me.action = null;
    me.queue = [];
    const up = stairWay(me, "ash-stair")!;
    expect(up.label).toBe("Go upstairs");
    expect(takeStairs(world, me, "ash-stair")).toBe(true);
    for (let t = 0; t < 40 && me.action; t += 0.05) simulate(world, 0.05);
    expect(me.action).toBeNull();
    expect(me.story).toBe(1);
    expect(Math.hypot(me.x - up.x, me.z - up.z)).toBeLessThan(0.3);

    const down = stairWay(me, "ash-stair")!;
    expect(down.label).toBe("Go downstairs");
    expect(takeStairs(world, me, "ash-stair")).toBe(true);
    for (let t = 0; t < 40 && me.action; t += 0.05) simulate(world, 0.05);
    expect(me.action).toBeNull();
    expect(me.story).toBe(0);
    expect(Math.hypot(me.x - down.x, me.z - down.z)).toBeLessThan(0.3);
  });

  it("have a railing round the hole in the loft floor that no one walks through", () => {
    const world = createWorld(1);
    publishHousehold(world);
    const rails = ashStairRails();
    // The low end and the open west side; the east side is the shell wall itself.
    expect(rails.length).toBe(2);
    for (const rail of rails) {
      const mx = (rail.a.x + rail.b.x) / 2;
      const mz = (rail.a.z + rail.b.z) / 2;
      expect(bodyBlocked(mx, mz, BODY_RADIUS, 1)).toBe(true);
    }
    // From the loft floor west of the hole, no step in reaches the treads below.
    expect(bodyBlocked(14.5, 6.1, BODY_RADIUS, 1)).toBe(true);
    expect(bodyBlocked(13.6, 6.1, BODY_RADIUS, 1)).toBe(false);
  });

  it("are not taken out of the middle of a use: the get-up is never skipped", () => {
    const world = createWorld(1);
    const me = player(world);
    alone(world, me.id);
    const seat = world.objects.find((object) => object.id === "ash-lounge" || object.id === "ash-sofa") ?? world.objects.find((object) => offersFor(object).some((offer) => offer.verb === "sit"))!;
    expect(queueUse(world, me, seat.id, offersFor(seat)[0].id).ok).toBe(true);
    expect(holdOn(world, me)).toBe(true);
    expect(takeStairs(world, me, "ash-stair")).toBe(false);
    expect(action(me)?.type).toBe("use");
  });
});
