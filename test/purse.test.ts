import { describe, expect, it } from "vitest";
import { attendWork } from "../src/sim/actions";
import { buyFromOpenStall, shopHourlyMarks } from "../src/sim/lane-shop";
import { purseMarks } from "../src/sim/link";
import { simulate } from "../src/sim/simulate";
import type { World } from "../src/sim/types";
import { createWorld } from "../src/sim/world";
import { wageOf, WORK_SITES } from "../src/sim/workplaces";

function holdOthers(world: World, id: string): void {
  for (const agent of world.agents) {
    if (agent.id === id) continue;
    agent.action = { type: "talk", partnerId: id, remaining: 100000 };
  }
}

function hourAtWork(alone: boolean): World {
  const world = createWorld(1);
  const mira = world.agents.find((agent) => agent.id === "mira")!;
  const harbor = WORK_SITES.find((site) => site.id === "harbor")!;
  holdOthers(world, "mira");
  if (alone) attendWork(world, mira, "harbor", "alone");
  // The harbor station is the workplace. The writing desk is not.
  mira.x = harbor.useX;
  mira.z = harbor.useZ;
  mira.action = { type: "use", objectId: "ash-desk", verb: "work", remaining: 5000 };
  world.clock.timeScale = 60;
  simulate(world, 1);
  return world;
}

function marksOf(world: World, householdId: string): number {
  return world.economy.households.find((home) => home.id === householdId)?.marks ?? -1;
}

describe("one purse per household", () => {
  it("pays a workplace hour once when the shift is also left running", () => {
    const harbor = WORK_SITES.find((site) => site.id === "harbor")!;
    const stall = WORK_SITES.find((site) => site.id === "ellison-stall")!;
    const stood = hourAtWork(false);
    const both = hourAtWork(true);
    const hour = wageOf(harbor) + wageOf(stall);
    expect(purseMarks(stood) - 40).toBe(hour);
    expect(purseMarks(both) - 40).toBe(hour);
    const stoodWages = stood.economy.ledger.filter((entry) => entry.kind === "wage").reduce((sum, entry) => sum + entry.marks, 0);
    expect(stoodWages).toBe(wageOf(harbor));
    const mira = both.agents.find((agent) => agent.id === "mira")!;
    const jonah = both.agents.find((agent) => agent.id === "jonah")!;
    expect(mira.money).toBe(purseMarks(both));
    expect(jonah.money).toBe(mira.money);
    const paid = both.economy.ledger.filter((entry) => entry.kind === "wage").reduce((sum, entry) => sum + entry.marks, 0);
    expect(paid).toBe(0);
  });

  it("takes a purchase at the open stall from that household's purse", () => {
    const world = createWorld(2);
    const nia = world.agents.find((agent) => agent.id === "nia")!;
    const stall = WORK_SITES.find((site) => site.id === "ellison-stall")!;
    const price = shopHourlyMarks();
    expect(price).toBe(3);
    expect(marksOf(world, "maple")).toBe(22);
    nia.x = stall.useX;
    nia.z = stall.useZ;
    expect(buyFromOpenStall(world, nia)).toBe(price);
    expect(marksOf(world, "maple")).toBe(22 - price);
    expect(nia.money).toBe(22 - price);
    expect(purseMarks(world)).toBe(40);
    expect(world.economy.ledger.some((entry) => entry.kind === "spend" && entry.characterId === "nia" && entry.marks === price)).toBe(true);

    world.clock.minute = 22 * 60;
    expect(buyFromOpenStall(world, nia)).toBe(0);
    expect(marksOf(world, "maple")).toBe(22 - price);

    world.clock.minute = 10 * 60;
    nia.x = 0;
    nia.z = 0;
    expect(buyFromOpenStall(world, nia)).toBe(0);
    expect(marksOf(world, "maple")).toBe(22 - price);

    world.economy = {
      ...world.economy,
      households: world.economy.households.map((home) =>
        home.id === "maple" ? { ...home, marks: 2, envelopes: { shelter: 2, provisions: 0, leisure: 0 } } : home,
      ),
    };
    nia.x = stall.useX;
    nia.z = stall.useZ;
    expect(buyFromOpenStall(world, nia)).toBe(0);
    expect(marksOf(world, "maple")).toBe(2);
  });
});
