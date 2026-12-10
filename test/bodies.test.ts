import { describe, expect, it } from "vitest";
import { moveAgent } from "../src/sim/actions";
import { makeAppearance } from "../src/sim/appearance";
import { bodyClearance, bodyRadius } from "../src/sim/bodies";
import { bodyBlocked } from "../src/sim/grid";
import { simulate } from "../src/sim/simulate";
import { createWorld } from "../src/sim/world";

function standInBedroom(world: ReturnType<typeof createWorld>) {
  const mira = world.agents.find((agent) => agent.id === "mira")!;
  const adele = world.agents.find((agent) => agent.id === "adele")!;
  const bed = world.objects.find((object) => object.id === "ash-bed");
  if (bed) bed.occupantId = null;
  mira.action = null;
  adele.action = null;
  mira.story = 0;
  adele.story = 0;
  mira.x = 11.2;
  mira.z = 6.6;
  adele.x = 13.2;
  adele.z = 6.6;
  return { mira, adele };
}

describe("body clearance", () => {
  it("uses a body-sized radius that grows with the sculpted torso", () => {
    const world = createWorld(1);
    const mira = world.agents.find((agent) => agent.id === "mira")!;
    const radius = bodyRadius(mira.appearance);
    expect(radius).toBeGreaterThan(0.14);
    expect(radius).toBeLessThan(0.45);
    const slim = makeAppearance({ frame: "feminine", weight: 0, hips: 0, shoulders: 0, chest: 0 });
    const wide = makeAppearance({ frame: "feminine", weight: 1, hips: 1, shoulders: 1, chest: 1 });
    expect(bodyRadius(wide)).toBeGreaterThan(bodyRadius(slim) + 0.02);
  });

  it("stops a walker at another body instead of stepping onto them", () => {
    const world = createWorld(1);
    const { mira, adele } = standInBedroom(world);
    expect(bodyBlocked(mira.x, mira.z, 0.2)).toBe(false);
    expect(bodyBlocked(adele.x, adele.z, 0.2)).toBe(false);
    const need = bodyClearance(mira.appearance, adele.appearance);
    for (let i = 0; i < 80; i += 1) moveAgent(world, mira, 1, 0, 0.05);
    const gap = Math.hypot(mira.x - adele.x, mira.z - adele.z);
    expect(gap).toBeGreaterThanOrEqual(need - 1e-6);
    expect(gap).toBeLessThan(need + 0.12);
    expect(mira.x).toBeLessThan(adele.x);
  });

  it("does not let two walkers pass through each other", () => {
    const world = createWorld(1);
    const { mira, adele } = standInBedroom(world);
    const need = bodyClearance(mira.appearance, adele.appearance);
    for (let i = 0; i < 80; i += 1) {
      moveAgent(world, mira, 1, 0, 0.05);
      moveAgent(world, adele, -1, 0, 0.05);
    }
    expect(Math.hypot(mira.x - adele.x, mira.z - adele.z)).toBeGreaterThanOrEqual(need - 1e-6);
    expect(mira.x).toBeLessThan(adele.x);
  });

  it("lets two people on different stories share a plan position", () => {
    const world = createWorld(1);
    const { mira, adele } = standInBedroom(world);
    adele.story = 1;
    const before = mira.x;
    moveAgent(world, mira, 1, 0, 0.05);
    expect(mira.x).toBeGreaterThan(before);
  });

  it("ends a walk at body clearance when the waypoint is another person", () => {
    const world = createWorld(1);
    // After the shift, so the approach is not cut short by leaving for work. Still visiting hours,
    // and Adele's visit at Ash is fresh: once it ends she goes home to Birch instead of staying.
    world.clock.minute = 17 * 60;
    for (const visit of world.visits) visit.since = world.clock.day * 1440 + world.clock.minute;
    const { mira, adele } = standInBedroom(world);
    adele.needs = { hunger: 90, energy: 90, social: 90, purpose: 90 };
    for (const agent of world.agents) {
      if (agent.id === "adele" || agent.id === "mira") continue;
      agent.action = { type: "use", objectId: "ash-sofa", verb: "sit", remaining: 400 };
      agent.thinkAt = 1e9;
    }
    mira.x = 11.2;
    mira.z = 6.6;
    adele.x = 12.6;
    adele.z = 6.6;
    adele.action = { type: "go", waypoints: [{ x: mira.x, z: mira.z }], next: { type: "idle" }, stuck: 0 };
    adele.thinkAt = 1e9;
    const need = bodyClearance(mira.appearance, adele.appearance);
    let minGap = Infinity;
    for (let i = 0; i < 80; i += 1) {
      simulate(world, 0.05);
      minGap = Math.min(minGap, Math.hypot(mira.x - adele.x, mira.z - adele.z));
    }
    expect(minGap).toBeGreaterThanOrEqual(need - 1e-6);
    expect(adele.x).toBeGreaterThan(mira.x);
  });
});
