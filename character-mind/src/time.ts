import { MindInputError } from './errors.ts';
import { DAY_SIM_SECONDS, HOUR_SIM_SECONDS } from './types.ts';

export function assertSimSecond(value: number, label: string): void {
  if (!Number.isSafeInteger(value) || value < 0) {
    throw new MindInputError(`${label} must be a non-negative integer sim second`);
  }
}

export function secondOfDay(simSecond: number): number {
  return simSecond % DAY_SIM_SECONDS;
}

export function dayIndex(simSecond: number): number {
  return Math.floor(simSecond / DAY_SIM_SECONDS);
}

export function weekday(day: number): number {
  return ((day % 7) + 7) % 7;
}

export function hourOfDay(simSecond: number): number {
  return Math.floor(secondOfDay(simSecond) / HOUR_SIM_SECONDS);
}

/** Half-open daily window. `start > end` wraps past midnight. Equal bounds match nothing. */
export function inTimeWindow(secondOfDayValue: number, start: number, end: number): boolean {
  if (start === end) return false;
  if (start < end) return secondOfDayValue >= start && secondOfDayValue < end;
  return secondOfDayValue >= start || secondOfDayValue < end;
}

export function assertClockBound(value: number, label: string): void {
  if (!Number.isSafeInteger(value) || value < 0 || value >= DAY_SIM_SECONDS) {
    throw new MindInputError(`${label} must be an integer sim second in [0, ${DAY_SIM_SECONDS})`);
  }
}
