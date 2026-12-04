import { describe, expect, it } from "vitest";
import { STRUCTURES } from "../src/sim/layout";
import { entryContact, HOUSE_FLOOR, OWN_ENTRY } from "../src/sim/steps";

describe("own front entries", () => {
  it("stands a walker on Ash's stoop treads and deck", () => {
    expect(entryContact(10, 1.3)).toBeCloseTo(0.06 * (0.335 / 0.24), 6);
    expect(entryContact(10, 1.65)).toBeCloseTo(0.12 * (0.335 / 0.24), 6);
    expect(entryContact(10, 2.6)).toBeCloseTo(0.335, 6);
    expect(entryContact(10, 0.5)).toBeUndefined();
  });

  it("puts the seated houses' pad, path, and floor under the walker", () => {
    for (const id of ["birch-house", "cedar-house"]) {
      expect(OWN_ENTRY.has(id)).toBe(true);
      const house = STRUCTURES.find((item) => item.id === id);
      if (!house || house.doorX === null) throw new Error(id);
      expect(entryContact(house.doorX, (house.minZ + house.maxZ) / 2)).toBe(HOUSE_FLOOR);
      expect(entryContact(house.doorX, house.minZ - 0.18)).toBe(0.18);
      expect(entryContact(house.doorX, house.minZ - 0.5)).toBe(0.04);
    }
  });
});
