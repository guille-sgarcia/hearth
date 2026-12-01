import { describe, expect, it } from "vitest";
import { cellBlocked, cellOf, findPath } from "../src/sim/grid";
import { CHUNKS, LAMPS, PROP_TEMPLATES, insideClosedHouse, pointBlocked } from "../src/sim/layout";
import { onSharedLane } from "../src/sim/build-life";
import { nextActiveChunks } from "../src/sim/stream";
import { createWorld } from "../src/sim/world";

describe("continuous neighborhood", () => {
  it("stands the lamp posts on the verge, off the carriageway", () => {
    for (const lamp of LAMPS) {
      expect(onSharedLane(lamp)).toBe(false);
      expect(lamp.z).toBeGreaterThan(1.3);
      expect(lamp.z).toBeLessThan(2.1);
      expect(pointBlocked(lamp.x, lamp.z)).toBe(true);
    }
  });

  it("keeps every spawn and use-point on open ground", () => {
    const world = createWorld(3);
    for (const agent of world.agents) {
      expect(pointBlocked(agent.x, agent.z), agent.id).toBe(false);
    }
    for (const prop of PROP_TEMPLATES) {
      expect(pointBlocked(prop.useX, prop.useZ), prop.id).toBe(false);
    }
  });

  it("leaves doorways open and walls shut", () => {
    const door = cellOf(10, 3);
    expect(cellBlocked(door.ix, door.iz)).toBe(false);
    const wall = cellOf(6, 3);
    expect(cellBlocked(wall.ix, wall.iz)).toBe(true);
  });

  it("walks from the Ash interior to the cafe without a lot change", () => {
    const path = findPath(10.4, 10.35, 25.6, 11.15);
    expect(path).not.toBeNull();
    expect(path!.length).toBeGreaterThan(4);
    expect(path!.some((point) => point.z < 2.2)).toBe(true);
    for (const point of path!) {
      const cell = cellOf(point.x, point.z);
      expect(cellBlocked(cell.ix, cell.iz), `${point.x},${point.z}`).toBe(false);
    }
    expect(insideClosedHouse(10.4, 10.35)?.id).toBe("ash-house");
    expect(insideClosedHouse(25.6, 11.15)).toBeNull();
  });

  it("streams chunks of one city instead of swapping lots", () => {
    const atAsh = nextActiveChunks([], 10, 8, 9, 2);
    const atCedar = nextActiveChunks([], -29, 8, 9, 2);
    expect(atAsh).toContain("ash-house");
    expect(atAsh).toContain("cinder-street");
    expect(atAsh).not.toContain("cedar-house");
    expect(atCedar).toContain("cedar-house");
    expect(atCedar).not.toContain("ash-house");
    expect(CHUNKS.length).toBeGreaterThanOrEqual(5);

    const held = nextActiveChunks(atAsh, 10, 8 + 0.2, 9, 4);
    expect(held).toEqual(atAsh);
  });
});
