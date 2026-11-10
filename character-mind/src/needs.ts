import { MindInputError } from './errors.ts';
import {
  DEFAULT_NEED,
  HOUR_SIM_SECONDS,
  NEED_IDS,
  type NeedId,
  type NeedValues,
} from './types.ts';

/** Satisfaction lost per sim hour, before it is scaled to seconds. */
export const DEFAULT_DECAY_PER_HOUR: NeedValues = {
  appetite: 5,
  stamina: 4,
  relief: 6,
  freshness: 3,
  company: 3,
  spark: 4,
  comfort: 2,
  purpose: 3,
};

export const DEFAULT_DECAY_PER_SECOND: NeedValues = {
  appetite: DEFAULT_DECAY_PER_HOUR.appetite / HOUR_SIM_SECONDS,
  stamina: DEFAULT_DECAY_PER_HOUR.stamina / HOUR_SIM_SECONDS,
  relief: DEFAULT_DECAY_PER_HOUR.relief / HOUR_SIM_SECONDS,
  freshness: DEFAULT_DECAY_PER_HOUR.freshness / HOUR_SIM_SECONDS,
  company: DEFAULT_DECAY_PER_HOUR.company / HOUR_SIM_SECONDS,
  spark: DEFAULT_DECAY_PER_HOUR.spark / HOUR_SIM_SECONDS,
  comfort: DEFAULT_DECAY_PER_HOUR.comfort / HOUR_SIM_SECONDS,
  purpose: DEFAULT_DECAY_PER_HOUR.purpose / HOUR_SIM_SECONDS,
};

export function isNeedId(value: string): value is NeedId {
  return (NEED_IDS as readonly string[]).includes(value);
}

export function clampNeed(value: number): number {
  if (value < 0) return 0;
  if (value > 100) return 100;
  return value;
}

export function needUrgency(value: number): number {
  const deficit = (100 - value) / 100;
  return deficit * deficit;
}

export function blankNeeds(value = DEFAULT_NEED): NeedValues {
  const needs = {} as NeedValues;
  for (const id of NEED_IDS) needs[id] = value;
  return needs;
}

export function assertNeedValue(value: number, label: string): void {
  if (typeof value !== 'number' || !Number.isFinite(value) || value < 0 || value > 100) {
    throw new MindInputError(`${label} must be a finite satisfaction from 0 to 100`);
  }
}

export function fillNeeds(partial?: Partial<NeedValues>): NeedValues {
  const needs = blankNeeds();
  if (!partial) return needs;
  for (const id of NEED_IDS) {
    const value = partial[id];
    if (value === undefined) continue;
    assertNeedValue(value, id);
    needs[id] = value;
  }
  return needs;
}

export function decayNeeds(
  needs: NeedValues,
  seconds: number,
  rates: Partial<NeedValues> = {},
): NeedValues {
  if (!Number.isFinite(seconds) || seconds < 0) {
    throw new MindInputError('decay seconds must be a non-negative finite number');
  }
  const next = { ...needs };
  for (const id of NEED_IDS) {
    const rate = rates[id] ?? DEFAULT_DECAY_PER_SECOND[id];
    if (!Number.isFinite(rate) || rate < 0) {
      throw new MindInputError(`decay for ${id} must be a non-negative finite number`);
    }
    next[id] = clampNeed(next[id] - rate * seconds);
  }
  return next;
}

/** Night owls feel stamina loss less overnight and more in the morning. */
export function staminaTimeFactor(secondOfDayValue: number, nightOwl: number): number {
  const hour = Math.floor(secondOfDayValue / HOUR_SIM_SECONDS);
  if (hour >= 23 || hour < 6) return 1 - 0.5 * nightOwl;
  if (hour >= 7 && hour < 11) return 1 + 0.5 * nightOwl;
  return 1;
}

export function worstCritical(needs: NeedValues, threshold: number): NeedId | null {
  let worst: NeedId | null = null;
  let worstValue = threshold;
  for (const id of NEED_IDS) {
    const value = needs[id];
    if (value > threshold) continue;
    if (worst === null || value < worstValue || (value === worstValue && id < worst)) {
      worst = id;
      worstValue = value;
    }
  }
  return worst;
}
