import { describe, expect, it } from "vitest";
import { createWorld } from "../src/sim/world";
import { simulate } from "../src/sim/simulate";
import { serializeWorld } from "../src/sim/save";

describe("simulation", () => {
  it("is deterministic for a shared seed and elapsed time", () => {
    const a = createWorld(42);
    const b = createWorld(42);
    simulate(a, 18);
    simulate(b, 18);
    expect(serializeWorld(a, "t")).toBe(serializeWorld(b, "t"));
  });

  it("spends a serving when someone eats", () => {
    const world = createWorld(8);
    const jonah = world.agents.find((agent) => agent.id === "jonah")!;
    jonah.needs = { hunger: 4, energy: 90, social: 90, purpose: 90 };
    jonah.socialCooldown = 40;
    for (const agent of world.agents) {
      if (agent.id === "jonah") continue;
      agent.needs = { hunger: 95, energy: 95, social: 95, purpose: 95 };
      agent.socialCooldown = 40;
    }
    const before = world.objects.find((object) => object.id === "ash-fridge")!.servings!;
    // Jonah starts mid-stride on the south sidewalk, so he finishes that walk before the fridge.
    simulate(world, 24);
    const fridge = world.objects.find((object) => object.id === "ash-fridge")!;
    expect(fridge.servings).toBeLessThan(before);
    expect(jonah.needs.hunger).toBeGreaterThan(4);
  });

  it("advances a measured stretch of the day without diverging", () => {
    const world = createWorld(9);
    const started = performance.now();
    simulate(world, 120);
    const elapsed = performance.now() - started;
    expect(world.clock.minute).toBeGreaterThan(9 * 60 + 24);
    expect(elapsed).toBeLessThan(8000);
    expect(world.agents).toHaveLength(4);
    // Logged for the status note. Not a quality claim about the renderer.
    console.info(`sim 120s real (${(120 * world.clock.timeScale).toFixed(0)} sim-min) in ${elapsed.toFixed(1)} ms`);
  });

  it("holds the clock, the walk, and a pressed interaction while paused", () => {
    const world = createWorld(3);
    const mira = world.agents.find((agent) => agent.id === "mira")!;
    const minute = world.clock.minute;
    const hunger = mira.needs.hunger;
    const x = mira.x;
    world.clock.timeScale = 0;
    world.control.wishX = 1;
    world.control.interact = true;
    simulate(world, 2);
    expect(world.clock.minute).toBe(minute);
    expect(mira.needs.hunger).toBe(hunger);
    expect(mira.x).toBe(x);
    expect(world.control.interact).toBe(false);
  });

  it("advances the day further at a faster pace", () => {
    const calm = createWorld(4);
    const rush = createWorld(4);
    rush.clock.timeScale = 4.5;
    simulate(calm, 2);
    simulate(rush, 2);
    const start = 1 * 1440 + 9 * 60 + 24;
    const calmMinutes = calm.clock.day * 1440 + calm.clock.minute - start;
    const rushMinutes = rush.clock.day * 1440 + rush.clock.minute - start;
    expect(rushMinutes).toBeGreaterThan(calmMinutes * 2);
  });

  it("walks a resident farther when the pace is higher", () => {
    const calm = createWorld(1);
    const rush = createWorld(1);
    const park = (world: ReturnType<typeof createWorld>) => {
      const jonah = world.agents.find((agent) => agent.id === "jonah")!;
      jonah.action = { type: "go", waypoints: [{ x: jonah.x + 4, z: jonah.z }], next: { type: "idle" }, stuck: 0 };
      return jonah;
    };
    const slow = park(calm);
    const fast = park(rush);
    const slowStart = slow.x;
    const fastStart = fast.x;
    rush.clock.timeScale = 4.5;
    simulate(calm, 0.5);
    simulate(rush, 0.5);
    expect(fast.x - fastStart).toBeGreaterThan((slow.x - slowStart) * 2);
  });
});
