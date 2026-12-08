import { describe, expect, it } from "vitest";
import { deserializeWorld, serializeWorld } from "../src/sim/save";
import { insideClosedHouse, pointBlocked } from "../src/sim/layout";
import { drawMarks } from "../src/economy/money";
import { purchaseMarks, rentMarks, rentNote, setTenure, switchHousehold } from "../src/sim/housing";
import { simulate } from "../src/sim/simulate";
import { createWorld } from "../src/sim/world";
import type { World } from "../src/sim/types";

function marksOf(world: World, householdId: string): number {
  return world.economy.households.find((item) => item.id === householdId)?.marks ?? -1;
}

/** Put the economy clock just before the next rent bill and keep the day clock with it. */
function armRent(world: World, secondsBefore: number): void {
  const period = world.economy.rentPeriodSimSeconds;
  const due = (Math.floor(world.economy.clockSimSeconds / period) + 1) * period;
  const at = due - secondsBefore;
  world.economy = { ...world.economy, clockSimSeconds: at };
  world.economyRemainder = 0;
  const minutes = at / 60;
  world.clock.day = 1 + Math.floor(minutes / 1440);
  world.clock.minute = minutes % 1440;
  world.clock.accumulator = 0;
  world.clock.timeScale = 1;
}

describe("rent or own", () => {
  it("charges more for the larger house", () => {
    expect(rentMarks("maple-house")).toBeGreaterThan(rentMarks("ash-house"));
    expect(purchaseMarks("maple-house")).toBeGreaterThan(purchaseMarks("ash-house"));
    expect(purchaseMarks("maple-house")).toBe(rentMarks("maple-house") * 4);
  });

  it("starts Ash renting and Maple owning, and the larger house costs more than the purse can buy", () => {
    const world = createWorld(1);
    const ash = world.households.find((item) => item.id === "ash")!;
    const maple = world.households.find((item) => item.id === "maple")!;
    expect(ash.tenure).toBe("rent");
    expect(maple.tenure).toBe("own");
    expect(world.economy.households.find((item) => item.id === "ash")?.weeklyRentMarks).toBe(rentMarks("ash-house"));
    expect(world.economy.households.find((item) => item.id === "maple")?.weeklyRentMarks).toBe(0);
    expect(marksOf(world, "ash")).toBeLessThan(purchaseMarks("maple-house"));
    const nia = world.agents.find((agent) => agent.id === "nia")!;
    expect(insideClosedHouse(nia.x, nia.z)?.id).toBe("maple-house");
    expect(pointBlocked(nia.x, nia.z)).toBe(false);
  });

  it("takes rent from the purse when the clock is due, and leaves an owned home alone", () => {
    const world = createWorld(2);
    armRent(world, 20);
    const ashBefore = marksOf(world, "ash");
    const mapleBefore = marksOf(world, "maple");
    const mira = world.agents.find((agent) => agent.id === "mira")!;
    simulate(world, 1);
    const rent = rentMarks("ash-house");
    expect(marksOf(world, "ash")).toBe(ashBefore - rent);
    expect(mira.money).toBe(ashBefore - rent);
    expect(marksOf(world, "maple")).toBe(mapleBefore);
    const bill = world.economy.ledger.find((entry) => entry.kind === "rent" && entry.householdId === "ash");
    expect(bill && bill.kind === "rent" ? bill.marks : 0).toBe(rent);
    expect(bill && bill.kind === "rent" ? bill.unpaid : 1).toBe(0);
    expect(world.economy.ledger.some((entry) => entry.kind === "rent" && entry.householdId === "maple")).toBe(false);
    expect(rentNote(world, "ash")).toBe("");
    expect(rentNote(world, "maple")).toBe("");
  });

  it("shows a missed rent payment inside the rented home, and not on an owned one", () => {
    const world = createWorld(7);
    world.economy = {
      ...world.economy,
      households: world.economy.households.map((item) =>
        item.id === "ash" ? drawMarks(item, item.marks).household : item,
      ),
    };
    armRent(world, 20);
    const mira = world.agents.find((agent) => agent.id === "mira")!;
    simulate(world, 1);
    const rent = rentMarks("ash-house");
    const ash = world.economy.households.find((item) => item.id === "ash")!;
    expect(ash.marks).toBe(0);
    expect(ash.arrears).toBe(rent);
    expect(ash.residencePlaceId).toBe("ash-house");
    expect(world.households.find((item) => item.id === "ash")?.tenure).toBe("rent");
    expect(rentNote(world, "ash")).toBe(`Rent unpaid · ${rent}`);
    expect(rentNote(world, "maple")).toBe("");
    const homeX = mira.x;
    const homeZ = mira.z;
    mira.x = 10;
    mira.z = 0;
    expect(rentNote(world, "ash")).toBe("");
    mira.x = homeX;
    mira.z = homeZ;
    expect(rentNote(world, "ash")).toBe(`Rent unpaid · ${rent}`);
  });

  it("stops the clock bill after the purse buys the house", () => {
    const world = createWorld(3);
    const bought = setTenure(world, "ash", "own");
    expect(bought.ok).toBe(true);
    expect(marksOf(world, "ash")).toBe(40 - purchaseMarks("ash-house"));
    expect(world.households.find((item) => item.id === "ash")?.tenure).toBe("own");
    armRent(world, 20);
    const before = marksOf(world, "ash");
    simulate(world, 1);
    expect(marksOf(world, "ash")).toBe(before);
    expect(world.economy.ledger.some((entry) => entry.kind === "rent" && entry.householdId === "ash")).toBe(false);
  });

  it("refuses a house the purse cannot buy, and can go back to rent", () => {
    const world = createWorld(4);
    const rented = setTenure(world, "maple", "rent");
    expect(rented.ok).toBe(true);
    expect(world.economy.households.find((item) => item.id === "maple")?.weeklyRentMarks).toBe(rentMarks("maple-house"));
    const before = marksOf(world, "maple");
    const refused = setTenure(world, "maple", "own");
    expect(refused.ok).toBe(false);
    expect(marksOf(world, "maple")).toBe(before);
    expect(world.households.find((item) => item.id === "maple")?.tenure).toBe("rent");
  });

  it("switches household without moving anyone or loading another city", () => {
    const world = createWorld(5);
    const placed = world.agents.map((agent) => ({ id: agent.id, x: agent.x, z: agent.z }));
    const objects = world.objects;
    const minute = world.clock.minute;
    const mira = world.agents.find((agent) => agent.id === "mira")!;
    const nia = world.agents.find((agent) => agent.id === "nia")!;
    const switched = switchHousehold(world, "maple");
    expect(switched.ok).toBe(true);
    expect(world.agents.find((agent) => agent.role === "player")?.id).toBe("nia");
    expect(mira.role).toBe("resident");
    expect(nia.x).toBe(placed.find((agent) => agent.id === "nia")?.x);
    expect(mira.x).toBe(placed.find((agent) => agent.id === "mira")?.x);
    expect(world.agents.map((agent) => ({ id: agent.id, x: agent.x, z: agent.z }))).toEqual(placed);
    expect(world.objects).toBe(objects);
    expect(world.clock.minute).toBe(minute);
    expect(world.activeChunks).toContain("maple-house");
    const home = switchHousehold(world, "ash");
    expect(home.ok).toBe(true);
    expect(world.agents.find((agent) => agent.role === "player")?.id).toBe("mira");
    expect(nia.role).toBe("resident");
  });

  it("keeps tenure and the other household in a save", () => {
    const world = createWorld(6);
    setTenure(world, "ash", "own");
    const loaded = deserializeWorld(serializeWorld(world, "2026-12-07T00:00:00.000Z"));
    expect(loaded.households.find((item) => item.id === "ash")?.tenure).toBe("own");
    expect(loaded.households.find((item) => item.id === "maple")?.tenure).toBe("own");
    expect(loaded.agents.find((agent) => agent.id === "nia")?.householdId).toBe("maple");
    expect(loaded.economy.households.find((item) => item.id === "ash")?.weeklyRentMarks).toBe(0);
  });
});
