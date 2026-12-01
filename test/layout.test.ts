import { describe, expect, it } from "vitest";
import { cellBlocked, cellOf, findPath } from "../src/sim/grid";
import {
  ASPHALT,
  CHUNKS,
  NORTH_VERGE,
  NORTH_WALK,
  PROP_TEMPLATES,
  SHRUBS,
  SOUTH_VERGE,
  SOUTH_WALK,
  TREES,
  WALLS,
  insideClosedHouse,
  pointBlocked,
} from "../src/sim/layout";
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

  it("sets trunks and stems on the ground outside rooms and off the asphalt", () => {
    const onAsphalt = (x: number, z: number) =>
      x >= ASPHALT.minX && x <= ASPHALT.maxX && z >= ASPHALT.minZ && z <= ASPHALT.maxZ;
    const onWalk = (z: number) =>
      (z >= NORTH_WALK.minZ && z <= NORTH_WALK.maxZ) || (z >= SOUTH_WALK.minZ && z <= SOUTH_WALK.maxZ);
    const onVerge = (z: number) =>
      (z >= NORTH_VERGE.minZ && z <= NORTH_VERGE.maxZ) || (z >= SOUTH_VERGE.minZ && z <= SOUTH_VERGE.maxZ);

    for (const tree of TREES) {
      expect(insideClosedHouse(tree.x, tree.z), `${tree.x},${tree.z}`).toBeNull();
      expect(onAsphalt(tree.x, tree.z), `${tree.x},${tree.z}`).toBe(false);
      expect(onWalk(tree.z), `${tree.x},${tree.z}`).toBe(false);
      if (tree.z < 2.5) {
        expect(onVerge(tree.z), `${tree.x},${tree.z}`).toBe(true);
        for (const edge of [tree.z - 0.28, tree.z + 0.28]) {
          expect(onAsphalt(tree.x, edge), `trunk ${tree.x},${edge}`).toBe(false);
          expect(onWalk(edge), `trunk ${tree.x},${edge}`).toBe(false);
        }
      }
      expect(pointBlocked(tree.x, tree.z), `trunk ${tree.x}`).toBe(true);
    }

    for (const shrub of SHRUBS) {
      expect(insideClosedHouse(shrub.x, shrub.z), `${shrub.x},${shrub.z}`).toBeNull();
      expect(onAsphalt(shrub.x, shrub.z)).toBe(false);
      expect(onWalk(shrub.z), `${shrub.x},${shrub.z}`).toBe(false);
      expect(pointBlocked(shrub.x, shrub.z)).toBe(true);
    }

    for (const hedge of WALLS.filter((wall) => wall.surface === "hedge")) {
      expect(insideClosedHouse(hedge.x, hedge.z)).toBeNull();
      expect(onAsphalt(hedge.x, hedge.z)).toBe(false);
      expect(onWalk(hedge.z)).toBe(false);
      expect(onWalk(hedge.z - hedge.sz / 2)).toBe(false);
      expect(onWalk(hedge.z + hedge.sz / 2)).toBe(false);
      expect(pointBlocked(hedge.x, hedge.z)).toBe(true);
    }
  });
});
