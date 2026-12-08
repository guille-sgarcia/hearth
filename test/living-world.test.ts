import { describe, expect, it } from "vitest";
import { CHUNKS } from "../src/sim/layout";
import { dayPlan, placeOpen, weekdayName } from "../src/sim/calendar";
import { chooseIntent } from "../src/sim/decisions";
import { refreshDistrict } from "../src/sim/life";
import { simulate } from "../src/sim/simulate";
import { createWorld } from "../src/sim/world";
import { skyLook, weatherAt, type Weather } from "../src/sim/weather";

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

  it("changes the lane's line when the shops shut, someone leaves, or a wall goes up", () => {
    const world = createWorld(2);
    expect(world.district.line).toContain("Ash House");
    expect(world.district.line).toContain("4 adults");
    expect(world.district.drift).toEqual([]);
    world.clock.minute = 3 * 60;
    refreshDistrict(world);
    expect(world.district.line).toContain("shops shut");
    world.clock.day = 6;
    world.clock.minute = 19 * 60;
    refreshDistrict(world);
    expect(world.district.line).toContain("Cinder Green open");
    expect(world.district.line).toContain("Saturday");
    world.agents.pop();
    refreshDistrict(world);
    expect(world.district.drift).toContain("Someone left the lane");
    world.building.walls.push({
      id: "raised",
      a: { x: 0, z: 0 },
      b: { x: 1, z: 0 },
      thickness: 0.2,
      height: 2.4,
    });
    refreshDistrict(world);
    expect(world.district.drift).toContain("New building on the lane");
  });

  it("ages a resident by a day when the clock passes midnight", () => {
    const world = createWorld(1);
    const mira = world.agents.find((agent) => agent.id === "mira")!;
    const age = mira.ageYears ?? 0;
    world.clock.minute = 1430;
    simulate(world, 20);
    expect(world.clock.day).toBe(2);
    expect(weekdayName(world.clock.day)).toBe("Tuesday");
    expect(mira.ageYears).toBeCloseTo(age + 1 / 365, 5);
    expect(world.district.drift).toEqual([]);
  });
});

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
    expect(world.agents).toHaveLength(4);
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
});
