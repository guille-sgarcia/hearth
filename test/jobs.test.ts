import { describe, expect, it } from "vitest";
import { WEEK_SIM_SECONDS } from "../src/economy/time.ts";
import { promptFor } from "../src/hud/hud";
import { chooseIntent } from "../src/sim/decisions";
import { setMoneyMode, setShiftRun } from "../src/sim/jobs";
import { LANE_JOBS } from "../src/sim/lane-jobs";
import { syncPurse } from "../src/sim/link";
import { deserializeWorld, serializeWorld } from "../src/sim/save";
import { simulate } from "../src/sim/simulate";
import type { World } from "../src/sim/types";
import { createWorld } from "../src/sim/world";
import { insideWorkplace, WORK_SITES, wageOf } from "../src/sim/workplaces";

function holdOthers(world: World, id: string): void {
  for (const agent of world.agents) {
    if (agent.id === id) continue;
    agent.action = { type: "talk", partnerId: id, remaining: 100000 };
  }
}

describe("jobs on Cinder Lane", () => {
  it("gives each person a workplace that already stands on the lane", () => {
    const world = createWorld(1);
    expect(LANE_JOBS.map((job) => job.characterId).sort()).toEqual(["adele", "jonah", "mira", "ren"]);
    for (const job of LANE_JOBS) {
      const site = WORK_SITES.find((item) => item.id === job.workplaceId);
      expect(site, job.workplaceId).toBeTruthy();
      expect(site!.careerId).toBe(job.careerId);
      expect(insideWorkplace(site!.useX, site!.useZ)?.id).toBe(site!.id);
      const employment = world.economy.households.flatMap((home) => home.employments).find((item) => item.characterId === job.characterId);
      expect(employment?.workplacePlaceId).toBe(site!.id);
      expect(employment?.careerId).toBe(job.careerId);
    }
  });

  it("pays for playing the harbor shift and not for a shift at someone else's workplace", () => {
    const world = createWorld(1);
    holdOthers(world, "mira");
    const mira = world.agents.find((agent) => agent.id === "mira")!;
    const harbor = WORK_SITES.find((site) => site.id === "harbor")!;
    const bakery = WORK_SITES.find((site) => site.id === "bakery")!;
    mira.x = bakery.useX;
    mira.z = bakery.useZ;
    mira.action = null;
    world.control.interact = true;
    simulate(world, 0.05);
    expect(mira.action).toBeNull();

    mira.x = harbor.useX;
    mira.z = harbor.useZ;
    world.control.interact = true;
    simulate(world, 0.05);
    expect(mira.action).toMatchObject({ type: "shift", workplaceId: "harbor" });
    const before = mira.money;
    world.clock.timeScale = 90;
    simulate(world, 1.2);
    expect(mira.money).toBe(before + wageOf(harbor));
    const paid = world.economy.ledger.find((entry) => entry.kind === "wage" && entry.characterId === "mira");
    expect(paid && paid.kind === "wage" ? paid.placeId : "").toBe("harbor");
    expect(promptFor(world, mira)).toBe(`Keep the ledger · Harbor · ${wageOf(harbor)} marks an hour`);
  });

  it("lets the shift run away from the workplace and does not pay that hour twice", () => {
    const harbor = WORK_SITES.find((site) => site.id === "harbor")!;
    const played = createWorld(2);
    holdOthers(played, "mira");
    const player = played.agents.find((agent) => agent.id === "mira")!;
    player.x = harbor.useX;
    player.z = harbor.useZ;
    player.action = { type: "shift", workplaceId: "harbor", banked: 0 };
    played.clock.timeScale = 90;
    simulate(played, 1.2);
    const playedPay = player.money - 40;

    const running = createWorld(2);
    holdOthers(running, "mira");
    const away = running.agents.find((agent) => agent.id === "mira")!;
    setShiftRun(running, "mira", true);
    away.x = 12.9;
    away.z = 6.45;
    away.action = null;
    running.clock.timeScale = 90;
    simulate(running, 1.2);
    expect(away.money - 40).toBe(playedPay);
    expect(playedPay).toBe(wageOf(harbor));
    expect(promptFor(running, away)).toMatch(/Harbor shift running/);

    const both = createWorld(2);
    holdOthers(both, "mira");
    const standing = both.agents.find((agent) => agent.id === "mira")!;
    setShiftRun(both, "mira", true);
    standing.x = harbor.useX;
    standing.z = harbor.useZ;
    standing.action = { type: "shift", workplaceId: "harbor", banked: 0 };
    both.clock.timeScale = 90;
    simulate(both, 1.2);
    expect(standing.money - 40).toBe(playedPay);
    expect(worldWageCount(both, "mira")).toBe(1);
  });

  it("pays a running shift only while that workplace is open", () => {
    const world = createWorld(3);
    holdOthers(world, "mira");
    const mira = world.agents.find((agent) => agent.id === "mira")!;
    setShiftRun(world, "mira", true);
    world.clock.minute = 20 * 60;
    world.clock.timeScale = 90;
    simulate(world, 1.2);
    expect(mira.money).toBe(40);
    expect(promptFor(world, mira)).toBe("Harbor · runs when the shift opens");
  });

  it("keeps rent off simple money and pays tracked money only inside the workplace", () => {
    const simple = createWorld(4);
    const started = simple.economy.clockSimSeconds;
    syncPurse(simple, WEEK_SIM_SECONDS);
    expect(simple.economy.ledger.some((entry) => entry.kind === "rent")).toBe(false);
    expect(simple.economy.clockSimSeconds).toBe(started);
    expect(simple.agents.find((agent) => agent.id === "mira")!.money).toBe(40);

    const tracked = createWorld(4);
    holdOthers(tracked, "mira");
    setMoneyMode(tracked, "tracked");
    const mira = tracked.agents.find((agent) => agent.id === "mira")!;
    const harbor = WORK_SITES.find((site) => site.id === "harbor")!;
    mira.x = 13.15;
    mira.z = 7.15;
    mira.action = { type: "shift", workplaceId: "harbor", banked: 0 };
    tracked.clock.timeScale = 90;
    simulate(tracked, 1.2);
    expect(mira.money).toBe(40);

    mira.x = harbor.useX;
    mira.z = harbor.useZ;
    simulate(tracked, 1.2);
    expect(mira.money).toBe(40 + wageOf(harbor));
    expect(worldWageCount(tracked, "mira")).toBe(1);
  });

  it("sends a resident to their workplace during the shift and does not send the player", () => {
    const world = createWorld(5);
    const adele = world.agents.find((agent) => agent.id === "adele")!;
    adele.needs = { hunger: 90, energy: 90, social: 90, purpose: 40 };
    adele.action = null;
    adele.thinkAt = 0;
    holdOthers(world, "adele");
    expect(chooseIntent(world, adele)).toMatchObject({ type: "job", workplaceId: "press" });
    simulate(world, 0.2);
    const going = world.agents.find((agent) => agent.id === "adele")?.action ?? null;
    expect(going !== null && (going.type === "go" || going.type === "shift")).toBe(true);
    if (going && going.type === "go") expect(going.next).toMatchObject({ type: "shift", workplaceId: "press" });
    const mira = world.agents.find((agent) => agent.id === "mira")!;
    expect(chooseIntent(world, mira)).toEqual({ type: "wander" });
  });

  it("remembers simple or tracked money and a shift left running", () => {
    const world = createWorld(6);
    setMoneyMode(world, "tracked");
    setShiftRun(world, "mira", true);
    world.shiftBank.mira = 12;
    const loaded = deserializeWorld(serializeWorld(world, "2026-11-10T00:00:00.000Z"));
    expect(loaded.moneyMode).toBe("tracked");
    expect(loaded.shiftRun).toEqual(["mira"]);
    expect(loaded.shiftBank.mira).toBe(12);
    expect(loaded.agents.find((agent) => agent.id === "mira")!.money).toBe(40);
  });
});

function worldWageCount(world: World, characterId: string): number {
  return world.economy.ledger.filter((entry) => entry.kind === "wage" && entry.characterId === characterId).length;
}
