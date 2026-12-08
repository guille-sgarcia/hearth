import { describe, expect, it } from "vitest";
import { beginIntent, progressAction, queueUse } from "../src/sim/actions";
import { readChannels } from "../src/sim/channels";
import { EXIT_SECONDS, approachOf } from "../src/sim/object-actions";
import { createWorld } from "../src/sim/world";
import { simulate } from "../src/sim/simulate";
import type { Action, Agent, World } from "../src/sim/types";

function playerOf(world: World): Agent {
  const player = world.agents.find((agent) => agent.role === "player");
  if (!player) throw new Error("missing player");
  return player;
}

/** Keep the other people from taking a piece or starting their own day. */
function park(world: World, exceptId: string): void {
  for (const agent of world.agents) {
    if (agent.id === exceptId) continue;
    agent.action = { type: "talk", partnerId: exceptId, remaining: 8000 };
    delete agent.channels;
    agent.socialCooldown = 400;
    agent.queue = [];
    agent.thinkAt = 9_000_000;
  }
}

function kinds(agent: Agent): { posture: string | null; hands: string | null; attention: string | null; paused: string[] } {
  const body = readChannels(agent);
  const name = (action: Action | null): string | null => {
    if (!action) return null;
    if (action.type === "talk") return "talk";
    if (action.type === "go") return "walk";
    if (action.type === "shift") return "shift";
    if (action.type === "ride") return "ride";
    return action.verb;
  };
  return {
    posture: name(body.posture),
    hands: name(body.hands),
    attention: name(body.attention),
    paused: (agent.channels?.paused ?? []).map((item) => `${item.channel}:${name(item.action)}`),
  };
}

describe("action channels", () => {
  it("sits and eats at the same time", () => {
    const world = createWorld(3);
    const mira = playerOf(world);
    park(world, mira.id);
    const table = world.objects.find((object) => object.id === "ash-table");
    const seat = world.objects.find((object) => object.id === "ash-seat");
    if (!table || !seat) throw new Error("missing dining furniture");
    const approach = approachOf(world, table, mira.id, "eat");
    mira.x = approach.x;
    mira.z = approach.z;
    mira.story = table.story ?? 0;
    mira.action = {
      type: "use",
      objectId: seat.id,
      verb: "sit",
      clip: "sit",
      remaining: 30,
      stage: "hold",
      stageTime: 0,
      label: "Sit",
    };
    seat.occupantId = mira.id;
    const started = queueUse(world, mira, table.id, "eat");
    expect(started).toEqual({ ok: true });
    expect(kinds(mira)).toMatchObject({ posture: "sit", hands: "eat", attention: null });

    const sit = mira.channels?.posture;
    const eat = mira.channels?.hands;
    if (sit?.type !== "use" || eat?.type !== "use") throw new Error("channels were not split");
    const sitLeft = sit.remaining;
    const eatLeft = eat.remaining;
    // The meal is still being sat down to. The next step holds it, and both clocks move.
    progressAction(world, mira, 1, 0);
    expect(eat.stage).toBe("hold");
    progressAction(world, mira, 0.1, 1);
    expect(sit.remaining).toBeLessThan(sitLeft);
    expect(eat.remaining).toBeLessThan(eatLeft);
    expect(kinds(mira).posture).toBe("sit");
    expect(kinds(mira).hands).toBe("eat");
  });

  it("walks and talks at the same time", () => {
    const world = createWorld(4);
    const mira = playerOf(world);
    const jonah = world.agents.find((agent) => agent.id === "jonah");
    if (!jonah) throw new Error("missing jonah");
    park(world, mira.id);
    jonah.action = null;
    jonah.queue = [];
    jonah.x = mira.x + 0.9;
    jonah.z = mira.z;
    jonah.socialCooldown = 0;
    mira.action = { type: "go", waypoints: [{ x: mira.x + 6, z: mira.z, story: 0 }], next: { type: "idle" }, stuck: 0 };
    const x = mira.x;
    beginIntent(world, mira, { type: "seek", partnerId: jonah.id });
    expect(kinds(mira)).toMatchObject({ posture: "walk", attention: "talk" });
    const talk = mira.channels?.attention;
    if (talk?.type !== "talk") throw new Error("talk did not start");
    const left = talk.remaining;
    simulate(world, 0.45);
    expect(mira.x).toBeGreaterThan(x + 0.2);
    expect(kinds(mira).posture).toBe("walk");
    expect(kinds(mira).attention).toBe("talk");
    expect(talk.remaining).toBeLessThan(left);
    expect(kinds(jonah).attention).toBe("talk");
  });

  it("pauses hands and attention for sleep, then resumes them", () => {
    const world = createWorld(5);
    const mira = playerOf(world);
    park(world, mira.id);
    const table = world.objects.find((object) => object.id === "ash-table");
    const seat = world.objects.find((object) => object.id === "ash-seat");
    const bed = world.objects.find((object) => object.id === "ash-bed");
    if (!table || !seat || !bed) throw new Error("missing furniture");
    const approach = approachOf(world, table, mira.id, "eat");
    mira.x = approach.x;
    mira.z = approach.z;
    mira.story = seat.story ?? 0;
    mira.needs.energy = 40;
    mira.needs.hunger = 40;
    mira.action = {
      type: "use",
      objectId: seat.id,
      verb: "sit",
      clip: "sit",
      remaining: 22,
      stage: "hold",
      stageTime: 0,
      label: "Sit",
    };
    seat.occupantId = mira.id;
    expect(queueUse(world, mira, table.id, "eat").ok).toBe(true);
    progressAction(world, mira, 1, 0);
    const sit = mira.channels?.posture;
    const eat = mira.channels?.hands;
    if (sit?.type !== "use" || eat?.type !== "use") throw new Error("expected to be sitting and eating");
    expect(eat.stage).toBe("hold");
    const sitLeft = sit.remaining;
    const eatLeft = eat.remaining;

    beginIntent(world, mira, { type: "sleep", objectId: bed.id, offerId: "sleep" });
    const during = kinds(mira);
    expect(during.hands).toBeNull();
    expect(during.attention).toBeNull();
    expect(during.posture === "walk" || during.posture === "sleep").toBe(true);
    expect(during.paused).toContain("hands:eat");
    expect(during.paused).toContain("posture:sit");
    expect(sit.remaining).toBe(sitLeft);
    expect(eat.remaining).toBe(eatLeft);

    const sleep: Action = {
      type: "use",
      objectId: bed.id,
      verb: "sleep",
      clip: "sleep",
      remaining: 4,
      stage: "exit",
      stageTime: EXIT_SECONDS.sleep - 0.04,
      untilRested: false,
      label: "Sleep",
    };
    const channels = mira.channels;
    if (!channels) throw new Error("missing channels");
    channels.posture = sleep;
    channels.hands = null;
    channels.attention = null;
    mira.action = sleep;
    bed.occupantId = mira.id;
    simulate(world, 0.2);

    expect(kinds(mira).posture).toBe("sit");
    expect(kinds(mira).hands).toBe("eat");
    // The same sit and the same meal carry on. They are not started over.
    expect(mira.channels?.posture).toBe(sit);
    expect(mira.channels?.hands).toBe(eat);
    expect(sit.remaining).toBeLessThanOrEqual(sitLeft);
    expect(sit.remaining).toBeGreaterThan(sitLeft - 1);
    expect(eat.remaining).toBeLessThanOrEqual(eatLeft);
    expect(eat.remaining).toBeGreaterThan(eatLeft - 1);
    const afterSit = sit.remaining;
    const afterEat = eat.remaining;
    progressAction(world, mira, 0.05, 0.4);
    expect(sit.remaining).toBeLessThan(afterSit);
    expect(eat.remaining).toBeLessThan(afterEat);
  });

  it("keeps sitting while a later choice waits", () => {
    const world = createWorld(6);
    const mira = playerOf(world);
    park(world, mira.id);
    const seat = world.objects.find((object) => object.id === "ash-seat");
    const desk = world.objects.find((object) => object.id === "ash-desk");
    if (!seat || !desk) throw new Error("missing furniture");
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
    seat.occupantId = mira.id;
    expect(queueUse(world, mira, desk.id, "work").ok).toBe(true);
    expect(kinds(mira)).toMatchObject({ posture: "sit", hands: null });
    expect(mira.queue?.map((item) => item.label)).toEqual(["Work"]);
    expect(desk.occupantId).toBeNull();
    expect(seat.occupantId).toBe(mira.id);
    const sit = mira.channels?.posture;
    if (sit?.type !== "use") throw new Error("sit did not stay");
    progressAction(world, mira, 0.2, 0.2);
    expect(sit.stage).toBe("hold");
    expect(kinds(mira).posture).toBe("sit");
    expect(mira.queue?.map((item) => item.label)).toEqual(["Work"]);
    expect(desk.occupantId).toBeNull();
    expect(seat.occupantId).toBe(mira.id);
  });
});
