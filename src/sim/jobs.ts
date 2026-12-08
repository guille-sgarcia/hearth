import { CAREERS } from "../economy/catalog.ts";
import { creditWage } from "./link";
import { LANE_JOBS, type LaneJob } from "./lane-jobs";
import { ECONOMY_SECONDS_PER_SIM_MINUTE, minutesInShift } from "./shift";
import type { World } from "./types";
import { workSiteById } from "./workplaces";

export type MoneyMode = "simple" | "tracked";

export function jobFor(characterId: string): LaneJob | undefined {
  return LANE_JOBS.find((job) => job.characterId === characterId);
}

/** Missing or anything else is the casual purse. */
export function moneyModeOf(world: World): MoneyMode {
  return world.moneyMode === "tracked" ? "tracked" : "simple";
}

export function setMoneyMode(world: World, mode: MoneyMode): void {
  world.moneyMode = mode;
}

export function lettingShiftRun(world: World, characterId: string): boolean {
  return world.shiftRun.includes(characterId);
}

export function setShiftRun(world: World, characterId: string, run: boolean): void {
  const has = world.shiftRun.includes(characterId);
  if (run && !has) world.shiftRun.push(characterId);
  if (!run && has) world.shiftRun = world.shiftRun.filter((id) => id !== characterId);
}

/**
 * Simple money, and this person is letting the shift run: bank the open hours and pay the
 * entry wage of their workplace. Standing the shift as well does not pay a second time.
 * Tracked money pays only from being inside the workplace, in the economy clock.
 */
export function settleRunningShifts(world: World, simMinutes: number): void {
  if (moneyModeOf(world) !== "simple" || !(simMinutes > 0)) return;
  for (const agent of world.agents) {
    if (!lettingShiftRun(world, agent.id)) continue;
    const job = jobFor(agent.id);
    const site = job ? workSiteById(job.workplaceId) : undefined;
    const career = CAREERS.find((item) => item.id === job?.careerId);
    const step = career?.steps[0];
    if (!job || !site || !career || !step) continue;
    const now = world.clock.day * 1440 + world.clock.minute;
    const worked = minutesInShift(now - simMinutes, simMinutes, career.shiftStartSeconds / 60, career.shiftEndSeconds / 60);
    if (agent.action?.type !== "shift" && worked > 0) {
      agent.needs.purpose = Math.min(100, agent.needs.purpose + 1.2 * worked);
    }
    if (worked <= 0) continue;
    let banked = (world.shiftBank[agent.id] ?? 0) + worked * ECONOMY_SECONDS_PER_SIM_MINUTE;
    let paid = 0;
    while (banked + 1e-2 >= step.blockSimSeconds) {
      banked -= step.blockSimSeconds;
      paid += step.marks;
      creditWage(world, agent, step.marks, site.id, step.id, step.blockSimSeconds);
    }
    world.shiftBank[agent.id] = Math.max(0, banked);
    if (paid > 0) {
      agent.memory.push({
        minute: world.clock.minute,
        day: world.clock.day,
        text: `Earned ${paid} marks from the ${site.name}`,
      });
      if (agent.memory.length > 10) agent.memory.shift();
    }
  }
}
