import { MindInputError } from './errors.ts';
import { assertClockBound, dayIndex, weekday } from './time.ts';
import { DAY_SIM_SECONDS, type ScheduleBlock } from './types.ts';

export interface WindowHit {
  start: number;
  end: number;
  presence: number;
}

export function assertScheduleBlock(block: ScheduleBlock): void {
  if (!block || typeof block !== 'object') throw new MindInputError('schedule block must be an object');
  if (typeof block.id !== 'string' || block.id.length === 0) {
    throw new MindInputError('schedule block id must be a non-empty string');
  }
  if (typeof block.placeId !== 'string' || block.placeId.length === 0) {
    throw new MindInputError(`schedule block "${block.id}" needs a place`);
  }
  if (typeof block.actionTag !== 'string' || block.actionTag.length === 0) {
    throw new MindInputError(`schedule block "${block.id}" needs an action tag`);
  }
  assertClockBound(block.startSeconds, `schedule block "${block.id}" start`);
  assertClockBound(block.endSeconds, `schedule block "${block.id}" end`);
  if (block.startSeconds === block.endSeconds) {
    throw new MindInputError(`schedule block "${block.id}" has an empty window`);
  }
  if (!Number.isFinite(block.priority) || block.priority < 0) {
    throw new MindInputError(`schedule block "${block.id}" priority must be a non-negative finite number`);
  }
  if (block.leadSeconds !== undefined) {
    if (!Number.isSafeInteger(block.leadSeconds) || block.leadSeconds < 0) {
      throw new MindInputError(`schedule block "${block.id}" leadSeconds must be a non-negative integer`);
    }
  }
  if (block.days !== undefined) {
    if (!Array.isArray(block.days) || block.days.length === 0) {
      throw new MindInputError(`schedule block "${block.id}" days must be a non-empty list`);
    }
    for (const day of block.days) {
      if (!Number.isSafeInteger(day) || day < 0 || day > 6) {
        throw new MindInputError(`schedule block "${block.id}" has a weekday outside 0..6`);
      }
    }
  }
}

function occurrence(startDay: number, block: ScheduleBlock): { start: number; end: number } {
  const start = startDay * DAY_SIM_SECONDS + block.startSeconds;
  const end =
    block.startSeconds < block.endSeconds
      ? startDay * DAY_SIM_SECONDS + block.endSeconds
      : (startDay + 1) * DAY_SIM_SECONDS + block.endSeconds;
  return { start, end };
}

/**
 * The current or imminent occurrence of a block.
 * Presence is 1 inside an unkept window, 0 when that occurrence was already kept,
 * and a ramp from 0 to 1 during the lead.
 */
export function activeWindow(
  simSecond: number,
  block: ScheduleBlock,
  keptAt: number | undefined,
): WindowHit | null {
  assertScheduleBlock(block);
  const lead = block.leadSeconds ?? 0;
  const day = dayIndex(simSecond);
  let best: WindowHit | null = null;
  for (const startDay of [day - 1, day]) {
    if (startDay < 0) continue;
    if (block.days && !block.days.includes(weekday(startDay))) continue;
    const { start, end } = occurrence(startDay, block);
    let presence: number | null = null;
    if (simSecond >= start && simSecond < end) {
      const kept = keptAt !== undefined && keptAt >= start && keptAt < end;
      presence = kept ? 0 : 1;
    } else if (lead > 0 && simSecond >= start - lead && simSecond < start) {
      presence = (simSecond - (start - lead)) / lead;
    }
    if (presence === null) continue;
    const hit = { start, end, presence };
    if (!best || hit.presence > best.presence || (hit.presence === best.presence && hit.start < best.start)) {
      best = hit;
    }
  }
  return best;
}
