import { MindInputError } from './errors.ts';
import { routeFor } from './pathing.ts';
import { activeWindow, assertScheduleBlock } from './schedule.ts';
import { assertClockBound, inTimeWindow, secondOfDay } from './time.ts';
import type {
  ActionScore,
  Affordance,
  CityPoint,
  CompiledCity,
  MindState,
  NeedId,
  NeedValues,
  ResolvedPersonality,
  ScheduleBlock,
} from './types.ts';
import { NEED_IDS } from './types.ts';
import { needUrgency, staminaTimeFactor } from './needs.ts';

export interface ScoreInput {
  simSecond: number;
  city: CompiledCity;
  from: CityPoint;
  homePlaceId: string;
  needs: NeedValues;
  actions: readonly Affordance[];
  schedule: readonly ScheduleBlock[];
  keptAt: Readonly<Record<string, number>>;
  personality: ResolvedPersonality;
  marks?: number;
  spendableActionIds?: readonly string[];
  socialBias?: Readonly<Record<string, number>>;
  walkMetersPerSecond: number;
}

function blankScore(actionId: string | null): ActionScore {
  return {
    actionId,
    eligible: false,
    score: 0,
    needUtility: 0,
    scheduleUtility: 0,
    socialUtility: 0,
    travelMeters: 0,
    travelSeconds: 0,
    travelCost: 0,
    motiveNeed: null,
    blockId: null,
    destinationId: null,
  };
}

function needParts(
  needs: NeedValues,
  effects: Partial<NeedValues>,
  personality: ResolvedPersonality,
  secondOfDayValue: number,
): { utility: number; motive: NeedId | null } {
  const staminaFactor = staminaTimeFactor(secondOfDayValue, personality.nightOwl);
  let utility = 0;
  let motive: NeedId | null = null;
  let motiveValue = 0;
  for (const need of NEED_IDS) {
    const delta = effects[need] ?? 0;
    if (delta === 0) continue;
    const value = needs[need];
    const weight = personality.needWeights[need] * (need === 'stamina' ? staminaFactor : 1);
    let contribution = 0;
    if (delta > 0) {
      const applied = Math.min(delta, 100 - value);
      contribution = weight * needUrgency(value) * (applied / 100);
    } else {
      const hurt = Math.min(-delta, value);
      const fragility = 0.25 + 0.75 * ((100 - value) / 100);
      contribution = -weight * (hurt / 100) * fragility;
    }
    utility += contribution;
    if (contribution > motiveValue) {
      motive = need;
      motiveValue = contribution;
    }
  }
  return { utility, motive };
}

function scheduleParts(
  action: Affordance,
  schedule: readonly ScheduleBlock[],
  simSecond: number,
  keptAt: Readonly<Record<string, number>>,
  scheduleWeight: number,
): { utility: number; blockId: string | null } {
  let utility = 0;
  let blockId: string | null = null;
  let best = 0;
  for (const block of schedule) {
    if (block.placeId !== action.placeId || !action.tags.includes(block.actionTag)) continue;
    const hit = activeWindow(simSecond, block, keptAt[block.id]);
    if (!hit || hit.presence <= 0) continue;
    const part = scheduleWeight * block.priority * hit.presence;
    utility += part;
    if (part > best || (part === best && (blockId === null || block.id < blockId))) {
      best = part;
      blockId = block.id;
    }
  }
  return { utility, blockId };
}

export function assertAffordance(action: Affordance): void {
  if (!action || typeof action !== 'object') throw new MindInputError('affordance must be an object');
  if (typeof action.id !== 'string' || action.id.length === 0) {
    throw new MindInputError('affordance id must be a non-empty string');
  }
  if (typeof action.placeId !== 'string' || action.placeId.length === 0) {
    throw new MindInputError(`affordance "${action.id}" needs a place`);
  }
  if (!Array.isArray(action.tags) || action.tags.some((tag) => typeof tag !== 'string' || tag.length === 0)) {
    throw new MindInputError(`affordance "${action.id}" tags must be non-empty strings`);
  }
  if (!Number.isSafeInteger(action.durationSeconds) || action.durationSeconds < 1) {
    throw new MindInputError(`affordance "${action.id}" durationSeconds must be an integer of at least 1`);
  }
  if (!action.effects || typeof action.effects !== 'object') {
    throw new MindInputError(`affordance "${action.id}" needs effects`);
  }
  for (const [key, value] of Object.entries(action.effects)) {
    if (!(NEED_IDS as readonly string[]).includes(key)) {
      throw new MindInputError(`affordance "${action.id}" has unknown need "${key}"`);
    }
    if (typeof value !== 'number' || !Number.isFinite(value)) {
      throw new MindInputError(`affordance "${action.id}" effect on ${key} must be finite`);
    }
  }
  if (action.marksCost !== undefined && (!Number.isSafeInteger(action.marksCost) || action.marksCost < 0)) {
    throw new MindInputError(`affordance "${action.id}" marksCost must be a non-negative integer`);
  }
  if (action.access !== undefined && action.access !== 'public' && action.access !== 'household') {
    throw new MindInputError(`affordance "${action.id}" access must be public or household`);
  }
  if (action.open) {
    assertClockBound(action.open.startSeconds, `affordance "${action.id}" open start`);
    assertClockBound(action.open.endSeconds, `affordance "${action.id}" open end`);
    if (action.open.startSeconds === action.open.endSeconds) {
      throw new MindInputError(`affordance "${action.id}" has an empty opening window`);
    }
  }
  if (action.spotId !== undefined && (typeof action.spotId !== 'string' || action.spotId.length === 0)) {
    throw new MindInputError(`affordance "${action.id}" spotId must be a non-empty string`);
  }
}

export function assertScoreContext(input: ScoreInput): void {
  const seenActions = new Set<string>();
  for (const action of input.actions) {
    assertAffordance(action);
    if (seenActions.has(action.id)) throw new MindInputError(`duplicate affordance "${action.id}"`);
    seenActions.add(action.id);
  }
  const seenBlocks = new Set<string>();
  for (const block of input.schedule) {
    assertScheduleBlock(block);
    if (seenBlocks.has(block.id)) throw new MindInputError(`duplicate schedule block "${block.id}"`);
    seenBlocks.add(block.id);
  }
  if (input.marks !== undefined && (!Number.isSafeInteger(input.marks) || input.marks < 0)) {
    throw new MindInputError('marks must be a non-negative integer');
  }
  if (input.socialBias) {
    for (const [id, bias] of Object.entries(input.socialBias)) {
      if (!Number.isFinite(bias)) throw new MindInputError(`social bias for "${id}" must be finite`);
    }
  }
}

function refusesPurse(action: Affordance, input: ScoreInput): boolean {
  if (action.marksCost === undefined || action.marksCost === 0) return false;
  if (input.spendableActionIds && !input.spendableActionIds.includes(action.id)) return true;
  if (input.marks !== undefined && input.marks < action.marksCost) return true;
  return false;
}

export function scoreActions(input: ScoreInput): ActionScore[] {
  const tod = secondOfDay(input.simSecond);
  const scores: ActionScore[] = [];
  for (const action of input.actions) {
    const score = blankScore(action.id);
    score.destinationId = action.placeId;
    if (!input.city.places.has(action.placeId)) {
      score.reject = 'unknown-place';
      scores.push(score);
      continue;
    }
    if (action.access === 'household') {
      const home = action.householdPlaceId ?? action.placeId;
      if (home !== input.homePlaceId) {
        score.reject = 'household';
        scores.push(score);
        continue;
      }
    }
    if (action.open && !inTimeWindow(tod, action.open.startSeconds, action.open.endSeconds)) {
      score.reject = 'closed';
      scores.push(score);
      continue;
    }
    if (refusesPurse(action, input)) {
      score.reject = 'purse';
      scores.push(score);
      continue;
    }
    const route = routeFor(input.city, input.from, action);
    if (!route) {
      score.reject = 'unreachable';
      scores.push(score);
      continue;
    }
    const needs = needParts(input.needs, action.effects, input.personality, tod);
    const schedule = scheduleParts(
      action,
      input.schedule,
      input.simSecond,
      input.keptAt,
      input.personality.scheduleWeight,
    );
    const social = input.socialBias?.[action.id] ?? 0;
    const travelSeconds = route.meters / input.walkMetersPerSecond;
    const travelCost = (travelSeconds / 60) * input.personality.travelWeight;
    score.eligible = true;
    score.needUtility = needs.utility;
    score.scheduleUtility = schedule.utility;
    score.socialUtility = social;
    score.travelMeters = route.meters;
    score.travelSeconds = travelSeconds;
    score.travelCost = travelCost;
    score.motiveNeed = needs.motive;
    score.blockId = schedule.blockId;
    score.score = needs.utility + schedule.utility + social - travelCost;
    scores.push(score);
  }

  const wait = blankScore(null);
  wait.eligible = true;
  scores.push(wait);
  return scores;
}
