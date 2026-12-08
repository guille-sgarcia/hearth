import { describe, expect, it } from "vitest";
import { dayPlan, placeOpen, weekdayName } from "../src/sim/calendar";
import { chooseIntent } from "../src/sim/decisions";
import { CHUNKS } from "../src/sim/layout";
import { simulate } from "../src/sim/simulate";
import type { Agent, World } from "../src/sim/types";
import { createWorld } from "../src/sim/world";
import { isSheltered, skyLook, weatherAt, type Weather } from "../src/sim/weather";

const clear: Weather = { kind: "clear", sun: 1, gloom: 0, wet: false, indoor: 0, label: "Clear" };
const rain: Weather = { kind: "rain", sun: 0.46, gloom: 0.28, wet: true, indoor: 6, label: "Rain" };

describe("clock, weather, and the lane", () => {
  it("names Monday and Saturday, and does not treat Saturday evening as a Monday night", () => {
    expect(weekdayName(1)).toBe("Monday");
    expect(weekdayName(6)).toBe("Saturday");
    expect(weekdayName(7)).toBe("Sunday");
    const mondayNight = dayPlan(1, 3 * 60);
    const saturdayEvening = dayPlan(6, 19 * 60);
    expect(mondayNight.nightRest).toBeGreaterThan(20);
    expect(saturdayEvening.nightRest).toBeLessThan(0);
    expect(saturdayEvening.social).toBeGreaterThan(mondayNight.social);
    expect(placeOpen("harbor", 1, 3 * 60)).toBe(false);
    expect(placeOpen("harbor", 1, 10 * 60)).toBe(true);
    expect(placeOpen("harbor", 6, 19 * 60)).toBe(false);
    expect(placeOpen("cinder-green", 6, 19 * 60)).toBe(true);
  });

  it("sends the same person to bed at 3 AM and not to bed on Saturday evening", () => {
    const asleep = createWorld(4);
    const out = createWorld(4);
    asleep.clock.day = 1;
    asleep.clock.minute = 3 * 60;
    out.clock.day = 6;
    out.clock.minute = 19 * 60;
    for (const world of [asleep, out]) {
      const ren = world.agents.find((agent) => agent.id === "ren")!;
      ren.x = 13.55;
      ren.z = 6.35;
      ren.needs = { hunger: 78, energy: 50, social: 80, purpose: 82 };
      ren.motives = { fun: 28, hygiene: 80 };
      ren.traits = { sociability: 0.4, diligence: 0.4, nightOwl: false };
      ren.socialCooldown = 40;
      ren.action = null;
    }
    expect(chooseIntent(asleep, asleep.agents.find((agent) => agent.id === "ren")!).type).toBe("sleep");
    const evening = chooseIntent(out, out.agents.find((agent) => agent.id === "ren")!);
    expect(evening.type).not.toBe("sleep");
    expect(evening.type).not.toBe("work");
  });

  it("dims the sun at night and again in the rain", () => {
    expect(skyLook(3 * 60, clear).sun).toBeLessThan(skyLook(12 * 60, clear).sun);
    expect(skyLook(12 * 60, rain).sun).toBeLessThan(skyLook(12 * 60, clear).sun);
    expect(skyLook(18 * 60 + 30, rain).zenith).not.toBe(skyLook(12 * 60, clear).zenith);
    const once = weatherAt(3, 2, 8 * 60);
    expect(weatherAt(3, 2, 8 * 60 + 20)).toEqual(once);
  });

  it("sends a mild hunger to breakfast and not to the same meal in the afternoon", () => {
    const world = createWorld(8);
    const ren = world.agents.find((agent) => agent.id === "ren")!;
    calm(ren);
    ren.needs = { hunger: 58, energy: 82, social: 84, purpose: 70 };
    ren.motives = { fun: 80, hygiene: 78, comfort: 80 };
    ren.x = 10;
    ren.z = 8;
    world.clock.day = 1;
    world.clock.minute = 8 * 60;
    const morning = chooseIntent(world, ren);
    world.clock.minute = 15 * 60;
    const afternoon = chooseIntent(world, ren);
    expect(morning.type).toBe("eat");
    expect(afternoon.type).not.toBe("eat");
  });

  it("keeps a walk out of the rain and allows it when the sky is clear", () => {
    const minute = 15 * 60;
    const dryDay = skyDay(5, minute, false);
    const wetDay = skyDay(5, minute, true);
    const dry = createWorld(5);
    const wet = createWorld(5);
    for (const world of [dry, wet]) {
      const ren = world.agents.find((agent) => agent.id === "ren")!;
      calm(ren);
      ren.needs = { hunger: 88, energy: 86, social: 86, purpose: 86 };
      ren.motives = { fun: 86, hygiene: 86, comfort: 28 };
      ren.x = 9;
      ren.z = 1.2;
      world.clock.minute = minute;
    }
    dry.clock.day = dryDay;
    wet.clock.day = wetDay;
    const outside = chooseIntent(dry, dry.agents.find((agent) => agent.id === "ren")!);
    const inside = chooseIntent(wet, wet.agents.find((agent) => agent.id === "ren")!);
    expect(outside.type === "comfort" || outside.type === "fun" || outside.type === "social").toBe(true);
    expect(spotSheltered(dry, outside)).toBe(false);
    expect(spotSheltered(wet, inside)).toBe(true);
    expect(intentSpot(outside)).not.toBe(intentSpot(inside));
  });

  it("does not open the next morning on yesterday's first stop", () => {
    const seen = new Set<string>();
    let previous: { kind: string; objectId: string } | null = null;
    for (let day = 1; day <= 8; day += 1) {
      const world = createWorld(6);
      const ren = world.agents.find((agent) => agent.id === "ren")!;
      calm(ren);
      ren.x = 10;
      ren.z = 8;
      world.clock.day = day;
      world.clock.minute = 8 * 60;
      if (previous) ren.dawn = { day: day - 1, kind: previous.kind, objectId: previous.objectId };
      const intent = chooseIntent(world, ren);
      const spot = intentSpot(intent);
      expect(spot.length).toBeGreaterThan(0);
      if (previous) expect(`${intent.type}:${spot}`).not.toBe(`${previous.kind}:${previous.objectId}`);
      seen.add(`${intent.type}:${spot}`);
      previous = { kind: intent.type, objectId: spot };
    }
    expect(seen.size).toBeGreaterThan(1);
  });

});

function goingToSleep(agent: Agent): boolean {
  const action = agent.action;
  return (
    (action?.type === "use" && action.verb === "sleep") ||
    (action?.type === "go" && action.next.type === "use" && action.next.verb === "sleep")
  );
}

function calm(agent: Agent): void {
  agent.action = null;
  delete agent.channels;
  agent.goals = [];
  delete agent.lastAct;
  delete agent.dawn;
  agent.socialCooldown = 40;
  agent.traits = { sociability: 0.4, diligence: 0.4, nightOwl: false, playfulness: 0.4, neatness: 0.4 };
}

function skyDay(seed: number, minute: number, wet: boolean): number {
  for (let day = 1; day < 80; day += 1) {
    const sky = weatherAt(seed, day, minute);
    if (wet ? sky.wet : sky.kind === "clear") return day;
  }
  throw new Error(wet ? "rain" : "clear");
}

function intentSpot(intent: { type: string; objectId?: string; partnerId?: string }): string {
  if ("objectId" in intent && intent.objectId) return intent.objectId;
  if ("partnerId" in intent && intent.partnerId) return intent.partnerId;
  return intent.type;
}

function spotSheltered(world: World, intent: { type: string; objectId?: string; partnerId?: string }): boolean {
  if ("partnerId" in intent && intent.partnerId) {
    const partner = world.agents.find((agent) => agent.id === intent.partnerId);
    return partner ? isSheltered(partner.x, partner.z) : false;
  }
  if (!("objectId" in intent) || !intent.objectId) return false;
  const object = world.objects.find((item) => item.id === intent.objectId);
  return object ? isSheltered(object.useX, object.useZ) : false;
}

describe("off-screen lives", () => {
  it("walks along the route and does not jump when the camera arrives", () => {
    const world = createWorld(1);
    const jonah = world.agents.find((agent) => agent.id === "jonah")!;
    jonah.action = { type: "go", waypoints: [{ x: jonah.x + 20, z: jonah.z }], next: { type: "idle" }, stuck: 0 };
    world.watch = { x: jonah.x + 80, z: jonah.z + 80 };
    let previous = jonah.x;
    for (let i = 0; i < 20; i++) {
      simulate(world, 0.05);
      const step = jonah.x - previous;
      expect(step).toBeGreaterThanOrEqual(-0.001);
      expect(step).toBeLessThanOrEqual(1.65 * 0.05 + 0.02);
      previous = jonah.x;
    }
    expect(jonah.x).toBeGreaterThan(24);
    const at = { x: jonah.x, z: jonah.z };
    world.watch = { x: jonah.x, z: jonah.z };
    simulate(world, 0.05);
    expect(Math.hypot(jonah.x - at.x, jonah.z - at.z)).toBeLessThanOrEqual(1.65 * 0.05 + 0.05);
    expect(world.agents.map((agent) => agent.id)).toContain("jonah");
    expect(world.activeChunks.every((id) => CHUNKS.some((chunk) => chunk.id === id))).toBe(true);
  });

  it("keeps a held book when the reader comes into view", () => {
    const world = createWorld(1);
    const ren = world.agents.find((agent) => agent.id === "ren")!;
    const book = world.objects.find((object) => object.id === "ash-bookcase")!;
    ren.x = book.useX;
    ren.z = book.useZ;
    ren.action = { type: "use", objectId: book.id, verb: "work", clip: "read", remaining: 12, stage: "hold", label: "Read" };
    book.occupantId = ren.id;
    world.watch = { x: ren.x + 60, z: ren.z - 40 };
    simulate(world, 2);
    expect(ren.action).toMatchObject({ type: "use", clip: "read", objectId: book.id, stage: "hold" });
    expect(ren.hands).toEqual({ objectId: book.id, clip: "read" });
    expect(book.occupantId).toBe(ren.id);
    expect(Math.hypot(ren.x - book.useX, ren.z - book.useZ)).toBeLessThan(0.05);
    const at = { x: ren.x, z: ren.z };
    world.watch = { x: ren.x, z: ren.z };
    simulate(world, 0.05);
    expect(Math.hypot(ren.x - at.x, ren.z - at.z)).toBeLessThan(0.05);
    expect(ren.action).toMatchObject({ type: "use", clip: "read", objectId: book.id });
    expect(ren.hands).toEqual({ objectId: book.id, clip: "read" });
    expect(book.occupantId).toBe(ren.id);
  });

  it("puts an unseen person to bed at night instead of leaving them in the yard", () => {
    const world = createWorld(2);
    const ren = world.agents.find((agent) => agent.id === "ren")!;
    ren.x = 9;
    ren.z = 1.2;
    ren.action = null;
    delete ren.channels;
    ren.needs = { hunger: 78, energy: 46, social: 76, purpose: 74 };
    ren.motives = { fun: 70, hygiene: 70, comfort: 70 };
    ren.socialCooldown = 10;
    const start = { x: ren.x, z: ren.z };
    world.watch = { x: 220, z: 180 };
    world.clock.minute = 22 * 60 + 30;
    world.clock.timeScale = 6;
    simulate(world, 3);
    expect(goingToSleep(ren)).toBe(true);
    expect(Math.hypot(ren.x - start.x, ren.z - start.z)).toBeGreaterThan(0.3);
  });
});
