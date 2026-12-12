import { CAREERS } from "../economy/catalog.ts";
import { wageAllowed } from "./commute";
import { dutyPost, dutyWindow } from "./duties";
import { ensureChannels, mirror, place } from "./channels";
import { redress } from "./dress";
import { creditWage } from "./link";
import { LANE_JOBS } from "./lane-jobs";
import type { Agent, World } from "./types";
import { workSiteById } from "./workplaces";

/** Neighborhood minutes are economy seconds at one sim-minute per minute of the wage clock. */
export const ECONOMY_SECONDS_PER_SIM_MINUTE = 60;

/**
 * Minutes of [start, start + elapsed) that fall inside the half-open daily window.
 * `start` is absolute sim-minutes (day * 1440 + minute). The window does not wrap midnight.
 */
export function minutesInShift(start: number, elapsed: number, open: number, close: number): number {
  if (!(elapsed > 0) || !(close > open)) return 0;
  let total = 0;
  let cursor = start;
  let left = elapsed;
  let guard = 0;
  while (left > 1e-6 && guard < 64) {
    guard += 1;
    const day = Math.floor(cursor / 1440);
    const openAt = day * 1440 + open;
    const closeAt = day * 1440 + close;
    if (cursor >= closeAt) {
      const skip = Math.min(left, openAt + 1440 - cursor);
      cursor += skip;
      left -= skip;
      continue;
    }
    if (cursor < openAt) {
      const skip = Math.min(left, openAt - cursor);
      cursor += skip;
      left -= skip;
      continue;
    }
    const slice = Math.min(left, closeAt - cursor);
    total += slice;
    cursor += slice;
    left -= slice;
  }
  return total;
}

/** True when `minuteOfDay` sits in the career's half-open shift. */
export function careerWindowOpen(minuteOfDay: number, careerId: string): boolean {
  const career = CAREERS.find((item) => item.id === careerId);
  if (!career) return false;
  const minute = ((minuteOfDay % 1440) + 1440) % 1440;
  return minute >= career.shiftStartSeconds / 60 && minute < career.shiftEndSeconds / 60;
}

/**
 * Bank shift time and pay whole hour-blocks from the career's entry wage.
 * Returns marks just paid. Tracked money pays from presence instead, and a shift
 * that is already running pays once in `settleRunningShifts`.
 */
export function accrueShift(world: World, agent: Agent, simMinutes: number): number {
  const action = agent.action;
  if (action?.type !== "shift") return 0;
  const site = workSiteById(action.workplaceId);
  const career = CAREERS.find((item) => item.id === site?.careerId);
  const step = career?.steps[0];
  agent.needs.purpose = Math.min(100, agent.needs.purpose + 2.4 * simMinutes);
  if (!site || !career || !step) return 0;
  // Tracked money pays from presence. A shift left running pays once elsewhere.
  // A trip that was left or missed does not pay, even if they stand the station later.
  if (world.moneyMode === "tracked" || paidWhileRunning(world, agent.id)) return 0;
  if (!wageAllowed(world, agent, action.workplaceId)) return 0;
  const now = world.clock.day * 1440 + world.clock.minute;
  const late = dutyPost(world, action.workplaceId)?.late ?? false;
  const window = dutyWindow(action.workplaceId, late);
  const open = window?.open ?? career.shiftStartSeconds / 60;
  const close = window?.close ?? career.shiftEndSeconds / 60;
  const worked = minutesInShift(now - simMinutes, simMinutes, open, close);
  action.banked += worked * ECONOMY_SECONDS_PER_SIM_MINUTE;
  let paid = 0;
  while (action.banked + 1e-2 >= step.blockSimSeconds) {
    action.banked -= step.blockSimSeconds;
    creditWage(world, agent, step.marks, site.id, step.id, step.blockSimSeconds);
    paid += step.marks;
  }
  return paid;
}

/**
 * A shift left running is paid by `settleRunningShifts` (each substep), but only for a person with
 * a lane job. Anyone else on the list is paid here as usual, so a running shift always pays.
 */
function paidWhileRunning(world: World, agentId: string): boolean {
  return (world.shiftRun?.includes(agentId) ?? false) && LANE_JOBS.some((job) => job.characterId === agentId);
}

/** `world`, when given, lets the person change for the shift (active wear at physical sites). */
export function beginShift(agent: Agent, workplaceId: string, world?: World): void {
  const site = workSiteById(workplaceId);
  // A shift is a posture. A walk it replaces is dropped; a sit it interrupts can resume.
  place(ensureChannels(agent), { type: "shift", workplaceId, banked: 0 }, true);
  mirror(agent);
  if (world) redress(world, agent);
  if (!site) return;
  agent.yaw = Math.atan2(site.focusX - agent.x, site.focusZ - agent.z);
}
