import { describe, expect, it } from "vitest";
import { cellBlocked, cellOf, findPath } from "../src/sim/grid";
import { CHUNKS, PROP_TEMPLATES, STRUCTURES, WALLS, insideClosedHouse, pointBlocked } from "../src/sim/layout";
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

  it("keeps the Ash fence at least 0.6 m off the siding, with the gate on the walk", () => {
    const ash = STRUCTURES.find((structure) => structure.id === "ash-house");
    expect(ash).toBeTruthy();
    const siding = WALLS.filter(
      (wall) => wall.structureId === "ash-house" && wall.exterior && wall.surface === "plaster" && wall.facing === "s",
    );
    const fences = WALLS.filter((wall) => wall.structureId === "ash-house" && wall.surface === "hedge");
    expect(siding.length).toBeGreaterThan(0);
    expect(fences.length).toBeGreaterThan(1);
    const wallFace = Math.min(...siding.map((wall) => wall.z - wall.sz / 2));
    for (const fence of fences) {
      const nearFace = fence.z + fence.sz / 2;
      expect(wallFace - nearFace).toBeGreaterThanOrEqual(0.6);
    }
    const doorX = ash!.doorX ?? 10;
    expect(fences.some((fence) => Math.abs(doorX - fence.x) <= fence.sx / 2)).toBe(false);
    expect(pointBlocked(doorX, wallFace - 0.3)).toBe(false);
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
