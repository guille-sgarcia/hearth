import { queueWalk } from "../src/sim/actions";
import { describe, expect, it } from "vitest";
import { CAREERS } from "../src/economy/catalog.ts";
import { findPath } from "../src/sim/grid";
import { pointBlocked } from "../src/sim/layout";
import { minutesInShift } from "../src/sim/shift";
import { simulate } from "../src/sim/simulate";
import { createWorld } from "../src/sim/world";
import type { Action } from "../src/sim/types";
import { wageOf, WORK_SITES } from "../src/sim/workplaces";

function readAction(action: Action | null): Action | null {
  return action;
}

const NAMED = ["Harbor", "Bakery", "Ferry", "Dye works", "Orchard", "Kiln market", "Ellison stall", "Print shop", "Lane clinic", "Reading room"];

describe("workplaces on Cinder Lane", () => {
  it("gives every catalog career a station inside its own building", () => {
    expect(WORK_SITES.map((site) => site.name)).toEqual(NAMED);
    const careers = new Set(WORK_SITES.map((site) => site.careerId));
    for (const career of CAREERS) {
      expect(careers.has(career.id), career.id).toBe(true);
    }
    for (const site of WORK_SITES) {
      expect(wageOf(site), site.id).toBeGreaterThan(0);
      expect(site.useZ).toBeGreaterThan(site.minZ + 0.5);
      expect(site.useZ).toBeLessThan(site.maxZ);
      expect(pointBlocked(site.useX, site.useZ), `${site.id} station`).toBe(false);
      expect(pointBlocked(site.doorX, site.minZ), `${site.id} door`).toBe(false);
      expect(pointBlocked(site.doorX, 1.7), `${site.id} approach`).toBe(false);
      const into = findPath(site.doorX, 1.7, site.useX, site.useZ);
      expect(into, `${site.id} door to station`).not.toBeNull();
    }
    const harbor = WORK_SITES[0];
    const press = WORK_SITES[WORK_SITES.length - 1];
    expect(harbor && press).toBeTruthy();
    expect(press!.useX).toBeGreaterThan(harbor!.useX);
    expect(wageOf(harbor!)).toBe(6);
    expect(wageOf(WORK_SITES.find((site) => site.id === "press")!)).toBe(4);
    expect(wageOf(WORK_SITES.find((site) => site.id === "ellison-stall")!)).toBe(3);
  });

  it("walks from Ash along the lane to the harbor and on to the press", () => {
    const harbor = WORK_SITES[0]!;
    const fromAsh = findPath(10.4, 10.35, harbor.useX, harbor.useZ);
    expect(fromAsh).not.toBeNull();
    expect(fromAsh!.some((point) => point.z < 2.2)).toBe(true);
    expect(fromAsh!.every((point) => point.z > -12 && point.z < 14)).toBe(true);
    for (let i = 0; i < WORK_SITES.length - 1; i += 1) {
      const left = WORK_SITES[i]!;
      const right = WORK_SITES[i + 1]!;
      const path = findPath(left.useX, left.useZ, right.useX, right.useZ);
      expect(path, `${left.id} to ${right.id}`).not.toBeNull();
      expect(path!.some((point) => point.z < left.minZ - 0.3), `${left.id} returns to the street`).toBe(true);
    }
  });

  it("pays the harbor wage for an hour on shift and banks a partial hour", () => {
    const world = createWorld(1);
    const player = world.agents.find((agent) => agent.role === "player")!;
    const harbor = WORK_SITES[0]!;
    player.x = harbor.useX;
    player.z = harbor.useZ;
    player.action = null;
    world.control.interact = true;
    simulate(world, 0.05);
    const started = readAction(player.action);
    if (!started || started.type !== "shift") throw new Error("expected a harbor shift");
    expect(started.workplaceId).toBe("harbor");
    const before = player.money;
    simulate(world, 20);
    expect(player.money).toBe(before);
    const banking = readAction(player.action);
    if (!banking || banking.type !== "shift") throw new Error("shift ended early");
    expect(banking.banked).toBeGreaterThan(1500);
    simulate(world, 20.5);
    const stall = WORK_SITES.find((site) => site.id === "ellison-stall")!;
    expect(player.money).toBe(before + wageOf(harbor) + wageOf(stall));
    expect(player.memory.some((item) => item.text.includes("Harbor"))).toBe(true);
  });

  it("pays nothing outside the shift and stops when the player walks off", () => {
    const world = createWorld(2);
    const player = world.agents.find((agent) => agent.role === "player")!;
    const ferry = WORK_SITES.find((site) => site.id === "ferry")!;
    player.x = ferry.useX;
    player.z = ferry.useZ;
    world.clock.minute = 20 * 60;
    player.action = { type: "shift", workplaceId: "ferry", banked: 0 };
    const before = player.money;
    simulate(world, 40.5);
    expect(player.money).toBe(before);
    const night = readAction(player.action);
    if (!night || night.type !== "shift") throw new Error("night shift ended");
    expect(night.banked).toBe(0);

    world.clock.minute = 10 * 60;
    player.action = { type: "shift", workplaceId: "ferry", banked: 0 };
    const stood = player.x;
    expect(queueWalk(world, player, player.x + 4, player.z, 0).ok).toBe(true);
    simulate(world, 0.2);
    expect(player.action?.type).not.toBe("shift");
    expect(Math.abs(player.x - stood)).toBeLessThan(2);
    const left = player.money;
    simulate(world, 40);
    // The ferry shift has ended. The Ellison stall is open, so that hour still pays.
    const stall = WORK_SITES.find((site) => site.id === "ellison-stall")!;
    expect(player.money).toBe(left + wageOf(stall));
  });

  it("counts only the open hours of a shift", () => {
    expect(minutesInShift(9 * 60, 60, 8 * 60, 16 * 60)).toBe(60);
    expect(minutesInShift(15 * 60 + 30, 60, 8 * 60, 16 * 60)).toBe(30);
    expect(minutesInShift(20 * 60, 60, 8 * 60, 16 * 60)).toBe(0);
  });
});
