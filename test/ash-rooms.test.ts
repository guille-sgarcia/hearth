import { describe, expect, it } from "vitest";
import { adoptStructure } from "../src/sim/build-life";
import { createHousehold } from "../src/building/sample";
import { deriveRooms, tryAddFurniture } from "../src/building/index";

describe("adopted Ash House rooms", () => {
  it("derives the ground-floor rooms through the doorways, so furniture can go in them", () => {
    const model = adoptStructure(createHousehold("ash", "ash-house"), "ash-house");
    const rooms = deriveRooms(model, 0);
    expect(rooms.length).toBeGreaterThan(0);
    const placed = tryAddFurniture(model, {
      id: "probe-seat",
      kind: "seat",
      position: { x: 6.5, z: 5.5 },
      rotation: 0,
      footprint: { width: 0.5, depth: 0.5 },
      story: 0,
    } as Parameters<typeof tryAddFurniture>[1]);
    const issues = placed.ok ? [] : placed.issues.map((item) => item.message);
    expect(issues).not.toContain("Furniture needs a closed room");
    expect(placed.ok, issues.join("; ")).toBe(true);
  });
});
