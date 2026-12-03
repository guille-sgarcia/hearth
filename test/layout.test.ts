import { describe, expect, it } from "vitest";
import { moveAgent } from "../src/sim/actions";
import { BODY_RADIUS, bodyBlocked, cellBlocked, cellOf, findPath } from "../src/sim/grid";
import {
  ASPHALT,
  CHUNKS,
  LAMPS,
  NORTH_VERGE,
  NORTH_WALK,
  PROP_TEMPLATES,
  SHRUBS,
  SOUTH_VERGE,
  SOUTH_WALK,
  STRUCTURES,
  TREES,
  WALLS,
  insideClosedHouse,
  pointBlocked,
} from "../src/sim/layout";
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

  it("stops a body on the plaster and still walks the Ash doorways", () => {
    expect(bodyBlocked(12, 3.05, BODY_RADIUS)).toBe(true);
    expect(bodyBlocked(10, 3.05, BODY_RADIUS)).toBe(false);
    expect(bodyBlocked(10, 8.15, BODY_RADIUS)).toBe(false);
    expect(bodyBlocked(9.05, 5.85, BODY_RADIUS)).toBe(false);
    expect(bodyBlocked(6, 8.15, BODY_RADIUS)).toBe(true);

    const world = createWorld(1);
    const mira = world.agents.find((agent) => agent.id === "mira");
    if (!mira) throw new Error("missing mira");
    mira.action = null;
    mira.x = 15.2;
    mira.z = 6;
    for (let i = 0; i < 80; i += 1) moveAgent(world, mira, 0, -1, 0.05);
    expect(mira.z).toBeGreaterThan(3.45);
    expect(bodyBlocked(mira.x, mira.z - 0.02, BODY_RADIUS)).toBe(true);

    mira.x = 10;
    mira.z = 5;
    for (let i = 0; i < 80; i += 1) moveAgent(world, mira, 0, -1, 0.05);
    expect(mira.z).toBeLessThan(2.2);

    mira.x = 7;
    mira.z = 5.85;
    for (let i = 0; i < 40; i += 1) moveAgent(world, mira, 1, 0, 0.05);
    expect(mira.x).toBeGreaterThan(10);

    mira.x = 10;
    mira.z = 6.4;
    for (let i = 0; i < 50; i += 1) moveAgent(world, mira, 0, 1, 0.3);
    expect(mira.z).toBeGreaterThan(9);
    expect(mira.z).toBeLessThan(12.7);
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

    // Beside the stereo's reach, in front of the sofa.
    walker.x = 6.6;
    walker.z = 9.5;
    moveAgent(world, walker, 0, 1, 4);
    expect(walker.z).toBeGreaterThan(9.5);
    expect(walker.z).toBeLessThan(10.91);
    expect(pointBlocked(walker.x, walker.z)).toBe(false);

    walker.x = 10.35;
    walker.z = 9.2;
    moveAgent(world, walker, 0, 1, 4);
    expect(walker.z).toBeGreaterThan(9.2);
    expect(walker.z).toBeLessThan(9.9);
    expect(pointBlocked(walker.x, walker.z)).toBe(false);

    // The television stands behind the chair, so walk into its side.
    walker.x = 11.5;
    walker.z = 11.05;
    moveAgent(world, walker, -1, 0, 4);
    expect(walker.x).toBeLessThan(11.5);
    expect(walker.x).toBeGreaterThan(10.58);
    expect(pointBlocked(walker.x, walker.z)).toBe(false);

    walker.x = 6.83;
    walker.z = 6.6;
    moveAgent(world, walker, 0, 1, 4);
    expect(walker.z).toBeGreaterThan(6.6);
    expect(walker.z).toBeLessThan(7.43);
    expect(pointBlocked(walker.x, walker.z)).toBe(false);
  });
});
