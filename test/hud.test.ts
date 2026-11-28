import { describe, expect, it } from "vitest";
import { householdMarks } from "../src/hud/hud";
import { ELLISON_STARTING_MARKS } from "../src/economy/catalog.ts";
import { createWorld } from "../src/sim/world";
import { matchingPace } from "../src/sim/time";

describe("household plate", () => {
  it("shows the purse the household shares", () => {
    const world = createWorld(1);
    const purse = householdMarks(world, "mira");
    const members = world.agents.filter((agent) => agent.householdId === "ash");
    expect(purse.household).toBe("Ash House");
    expect(members.length).toBeGreaterThan(1);
    for (const member of members) expect(member.money).toBe(purse.marks);
    expect(purse.marks).toBe(ELLISON_STARTING_MARKS);
  });

  it("names the normal day as pace 1", () => {
    expect(matchingPace(1.5)).toBe(1);
    expect(matchingPace(0)).toBe(0);
    expect(matchingPace(9)).toBe(3);
  });
});