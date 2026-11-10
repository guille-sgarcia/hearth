import { describe, expect, it } from "vitest";
import { householdMarks } from "../src/hud/hud";
import { createWorld } from "../src/sim/world";
import { matchingPace } from "../src/sim/time";

describe("household plate", () => {
  it("sums the marks each member already holds", () => {
    const world = createWorld(1);
    const purse = householdMarks(world, "mira");
    const members = world.agents.filter((agent) => agent.householdId === "ash");
    expect(purse.household).toBe("Ash House");
    expect(purse.marks).toBe(members.reduce((sum, agent) => sum + agent.money, 0));
    expect(purse.marks).toBe(24 + 18 + 42 + 15);
  });

  it("names the normal day as pace 1", () => {
    expect(matchingPace(1.5)).toBe(1);
    expect(matchingPace(0)).toBe(0);
    expect(matchingPace(9)).toBe(3);
  });
});