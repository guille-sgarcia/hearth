import { describe, expect, it } from "vitest";
import { moveAgent } from "../src/sim/actions";
import { bodyBlocked, cellBlocked, cellOf, findPath } from "../src/sim/grid";
import { CHUNKS, PROP_TEMPLATES, insideClosedHouse, pointBlocked } from "../src/sim/layout";
import { nextActiveChunks } from "../src/sim/stream";
import { createWorld } from "../src/sim/world";

describe("continuous neighborhood", () => {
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

  it("keeps a walker out of Ash House beds, sofas, tables, chairs, and counters", () => {
    const inside = [
      [13.55, 4.55, "bed"],
      [7.1, 11.35, "sofa"],
      [14.55, 7.15, "desk"],
      [10.35, 10.25, "table"],
      [10.35, 11.05, "chair"],
      [6.83, 7.725, "counter"],
    ] as const;
    for (const [x, z, name] of inside) {
      expect(pointBlocked(x, z), name).toBe(true);
      expect(bodyBlocked(x, z, 0.2), name).toBe(true);
    }
    expect(pointBlocked(13.55, 6.35)).toBe(false);
    expect(pointBlocked(7.1, 10.05)).toBe(false);
    expect(pointBlocked(13.15, 7.15)).toBe(false);

    const world = createWorld(1);
    const walker = world.agents.find((agent) => agent.role === "player")!;
    walker.action = null;
    walker.story = 0;

    walker.x = 7.1;
    walker.z = 9.5;
    moveAgent(walker, 0, 1, 4);
    expect(walker.z).toBeGreaterThan(9.5);
    expect(walker.z).toBeLessThan(10.91);
    expect(pointBlocked(walker.x, walker.z)).toBe(false);

    walker.x = 10.35;
    walker.z = 9.2;
    moveAgent(walker, 0, 1, 4);
    expect(walker.z).toBeGreaterThan(9.2);
    expect(walker.z).toBeLessThan(9.9);
    expect(pointBlocked(walker.x, walker.z)).toBe(false);

    walker.x = 10.35;
    walker.z = 11.7;
    moveAgent(walker, 0, -1, 4);
    expect(walker.z).toBeLessThan(11.7);
    expect(walker.z).toBeGreaterThan(11.26);
    expect(pointBlocked(walker.x, walker.z)).toBe(false);

    walker.x = 6.83;
    walker.z = 6.6;
    moveAgent(walker, 0, 1, 4);
    expect(walker.z).toBeGreaterThan(6.6);
    expect(walker.z).toBeLessThan(7.43);
    expect(pointBlocked(walker.x, walker.z)).toBe(false);
  });
});
