import { describe, expect, it } from "vitest";
import { cellBlocked, cellOf, findPath } from "../src/sim/grid";
import { CHUNKS, PROP_TEMPLATES, WALLS, insideClosedHouse, pointBlocked } from "../src/sim/layout";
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

  it("keeps every footprint inside the room and off the walls", () => {
    const bookcase = PROP_TEMPLATES.find((prop) => prop.id === "ash-bookcase");
    expect(bookcase).toBeTruthy();
    for (const prop of PROP_TEMPLATES) {
      if (!prop.block) continue;
      for (const wall of WALLS) {
        if (wall.structureId !== prop.chunkId || wall.surface === "hedge") continue;
        const overlapX = (prop.block.sx + wall.sx) / 2 - Math.abs(prop.x - wall.x);
        const overlapZ = (prop.block.sz + wall.sz) / 2 - Math.abs(prop.z - wall.z);
        expect(overlapX > 0.001 && overlapZ > 0.001, prop.id).toBe(false);
      }
    }
    expect(bookcase!.x).toBeLessThan(16);
    expect(bookcase!.z).toBeGreaterThan(3.2);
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
