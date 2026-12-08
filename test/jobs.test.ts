import { describe, expect, it } from "vitest";
import { WEEK_SIM_SECONDS } from "../src/economy/time.ts";
import { promptFor } from "../src/hud/hud";
import { attendWork } from "../src/sim/actions";
import { chooseIntent } from "../src/sim/decisions";
import { chooseDuty, dutyView, rollDuties } from "../src/sim/duties";
import { setMoneyMode } from "../src/sim/jobs";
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
    expect(mira.money).toBe(before + wageOf(harbor) + 3);
    const paid = world.economy.ledger.find((entry) => entry.kind === "wage" && entry.characterId === "mira");
    expect(paid && paid.kind === "wage" ? paid.placeId : "").toBe("harbor");
    expect(promptFor(world, mira)).toContain("Harbor");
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
    attendWork(running, away, "harbor", "alone");
    away.x = 12.9;
    away.z = 6.45;
    away.action = null;
    running.clock.timeScale = 90;
    simulate(running, 1.2);
    expect(away.money - 40).toBe(playedPay);
    expect(playedPay).toBe(wageOf(harbor) + 3);
    chooseDuty(running, "harbor", "clear");
    rollDuties(running);
    expect(dutyView(running, "harbor")?.demand).toContain("coaster");
    expect(dutyView(running, "harbor")?.choices.find((choice) => choice.id === "clear")?.label).toBe("File the new coaster slip");

    const both = createWorld(2);
    holdOthers(both, "mira");
    const standing = both.agents.find((agent) => agent.id === "mira")!;
    attendWork(both, standing, "harbor", "alone");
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
    attendWork(world, mira, "harbor", "alone");
    world.clock.minute = 20 * 60;
    world.clock.timeScale = 90;
    simulate(world, 1.2);
    expect(mira.money).toBe(40);
  });

  it("bills rent on simple money and pays tracked money only inside the workplace", () => {
    const simple = createWorld(4);
    syncPurse(simple, WEEK_SIM_SECONDS);
    expect(simple.economy.ledger.some((entry) => entry.kind === "rent")).toBe(true);
    expect(simple.economy.ledger.some((entry) => entry.kind === "wage")).toBe(false);

    const tracked = createWorld(4);
    holdOthers(tracked, "mira");
    setMoneyMode(tracked, "tracked");
    const mira = tracked.agents.find((agent) => agent.id === "mira")!;
    const harbor = WORK_SITES.find((site) => site.id === "harbor")!;
    mira.x = 13.15;
    mira.z = 7.15;
    mira.action = { type: "shift", workplaceId: "harbor", banked: 0 };
    tracked.clock.minute = 20 * 60;
    tracked.clock.timeScale = 90;
    simulate(tracked, 1.2);
    expect(mira.money).toBe(40);

    tracked.clock.minute = 10 * 60;
    mira.x = harbor.useX;
    mira.z = harbor.useZ;
    simulate(tracked, 1.2);
    expect(mira.money).toBe(40 + wageOf(harbor) + 3);
    expect(worldWageCount(tracked, "mira")).toBe(1);
  });

  it("sends a resident to their workplace during the shift and does not send the player", () => {
    const world = createWorld(5);
    const adele = world.agents.find((agent) => agent.id === "adele")!;
    adele.needs = { hunger: 90, energy: 90, social: 90, purpose: 40 };
    adele.action = null;
    adele.thinkAt = 0;
    holdOthers(world, "adele");
    expect(LANE_JOBS.find((job) => job.characterId === "adele")?.workplaceId).toBe("press");
    chooseDuty(world, "press", "notice");
    rollDuties(world);
    expect(dutyView(world, "press")?.demand).toContain("lane notice");
    const mira = world.agents.find((agent) => agent.id === "mira")!;
    expect(chooseIntent(world, mira)).toEqual({ type: "wander" });
  });

  it("remembers simple or tracked money and yesterday's workplace choice", () => {
    const world = createWorld(6);
    setMoneyMode(world, "tracked");
    chooseDuty(world, "harbor", "hold");
    rollDuties(world);
    const loaded = deserializeWorld(serializeWorld(world, "2026-11-10T00:00:00.000Z"));
    expect(loaded.moneyMode).toBe("tracked");
    expect(dutyView(loaded, "harbor")?.demand).toContain("late boat");
    expect(loaded.agents.find((agent) => agent.id === "mira")!.money).toBe(40);
  });
});

function worldWageCount(world: World, characterId: string): number {
  return world.economy.ledger.filter((entry) => entry.kind === "wage" && entry.characterId === characterId).length;
}
