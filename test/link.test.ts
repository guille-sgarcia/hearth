import { describe, expect, it } from "vitest";
import { callStreetTool, bondTitle, purseMarks, streetPieceCity } from "../src/sim/link";
import { routeTo } from "../src/sim/street-map";
import { createWorld } from "../src/sim/world";
import { simulate } from "../src/sim/simulate";
import { deserializeWorld, serializeWorld } from "../src/sim/save";

describe("neighborhood modules", () => {
  it("shows the household purse and does not pay the desk at home", () => {
    const world = createWorld(3);
    const mira = world.agents.find((agent) => agent.id === "mira")!;
    expect(purseMarks(world)).toBe(40);
    expect(mira.money).toBe(40);
    expect(world.moneyMode).toBe("simple");
    for (const agent of world.agents) {
      if (agent.id === "mira") continue;
      agent.action = { type: "talk", partnerId: "mira", remaining: 100000 };
    }
    mira.x = 13.15;
    mira.z = 7.15;
    mira.action = { type: "use", objectId: "ash-desk", verb: "work", remaining: 5000 };
    world.clock.minute = 20 * 60;
    world.clock.timeScale = 90;
    simulate(world, 1.2);
    expect(mira.money).toBe(40);
    expect(world.economy.ledger.some((entry) => entry.kind === "wage")).toBe(false);
  });

  it("reads bonds from the relationship graph and changes them when people talk", () => {
    const world = createWorld(4);
    expect(bondTitle(world, "mira", "jonah")).toBe("Close");
    expect(bondTitle(world, "mira", "ren")).toBe("Acquaintance");
    const mira = world.agents.find((agent) => agent.id === "mira")!;
    const ren = world.agents.find((agent) => agent.id === "ren")!;
    mira.x = ren.x;
    mira.z = ren.z + 0.4;
    mira.action = { type: "talk", partnerId: "ren", remaining: 0.2 };
    ren.action = { type: "talk", partnerId: "mira", remaining: 0.2 };
    simulate(world, 0.4);
    expect(bondTitle(world, "mira", "ren")).not.toBe("Acquaintance");
  });

  it("walks the lane from character-mind instead of cutting across the block", () => {
    const points = routeTo({ x: 21.2, z: 3.3 }, { x: 6.55, z: 4.15 }, "ash-fridge");
    expect(points).not.toBeNull();
    expect(points!.some((point) => point.z < 0)).toBe(true);
    const last = points![points!.length - 1]!;
    expect(last.x).toBeCloseTo(6.55, 1);
    expect(last.z).toBeCloseTo(4.15, 1);
  });

  it("places a seat on the street with the building tools", () => {
    const world = createWorld(2);
    expect(world.building.walls).toHaveLength(0);
    expect(callStreetTool(world)).toMatch(/Seat placed/);
    expect(world.building.furniture.map((piece) => piece.id)).toContain("lane-seat");
    const seat = world.building.furniture.find((piece) => piece.id === "lane-seat")!;
    const at = streetPieceCity(world.building, seat.position);
    expect(at.x).toBeGreaterThan(30);
    expect(at.z).toBeGreaterThan(8);
    expect(callStreetTool(world)).toMatch(/Table placed/);
    expect(callStreetTool(world)).toMatch(/Floor changed to tile/);
  });

  it("keeps the purse and the new bond after a save", () => {
    const world = createWorld(6);
    const mira = world.agents.find((agent) => agent.id === "mira")!;
    mira.x = 13.15;
    mira.z = 7.15;
    mira.action = { type: "use", objectId: "ash-desk", verb: "work", remaining: 5000 };
    world.clock.timeScale = 90;
    simulate(world, 1.2);
    callStreetTool(world);
    const loaded = deserializeWorld(serializeWorld(world, "2026-11-10T00:00:00.000Z"));
    expect(loaded.agents.find((agent) => agent.id === "mira")?.money).toBe(mira.money);
    expect(bondTitle(loaded, "mira", "jonah")).toBe(bondTitle(world, "mira", "jonah"));
    expect(loaded.building.furniture.map((piece) => piece.id)).toEqual(world.building.furniture.map((piece) => piece.id));
  });
});
