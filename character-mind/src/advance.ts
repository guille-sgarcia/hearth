import { compileCity, isInsidePlace, placeById } from './city.ts';
import { decideWithCity } from './decide.ts';
import { MindInputError } from './errors.ts';
import { clampNeed, decayNeeds, fillNeeds, worstCritical } from './needs.ts';
import { pointAlong } from './pathing.ts';
import { resolvePersonality, resolveWalkSpeed } from './personality.ts';
import { assertSimSecond } from './time.ts';
import {
  DAY_SIM_SECONDS,
  NEED_IDS,
  type AdvanceResult,
  type CityPlace,
  type DecisionContext,
  type MindEvent,
  type MindState,
  type NeedId,
  type NeedValues,
} from './types.ts';

const MAX_ELAPSED = 7 * DAY_SIM_SECONDS;

export function createMind(input: {
  personId: string;
  homePlaceId: string;
  x: number;
  z: number;
  needs?: Partial<NeedValues>;
}): MindState {
  if (typeof input.personId !== 'string' || input.personId.length === 0) {
    throw new MindInputError('personId must be a non-empty string');
  }
  if (typeof input.homePlaceId !== 'string' || input.homePlaceId.length === 0) {
    throw new MindInputError('homePlaceId must be a non-empty string');
  }
  if (!Number.isFinite(input.x) || !Number.isFinite(input.z)) {
    throw new MindInputError('a person needs a finite position on the city plane');
  }
  return {
    schemaVersion: 1,
    personId: input.personId,
    homePlaceId: input.homePlaceId,
    x: input.x,
    z: input.z,
    needs: fillNeeds(input.needs),
    phase: 'idle',
    goal: null,
    route: null,
    metersAlong: 0,
    actionId: null,
    secondsOnAction: 0,
    actionDuration: 0,
    pendingEffects: null,
    pendingBlockId: null,
    pendingPlaceId: null,
    scheduleKeptAt: {},
    commitment: null,
  };
}

export function cloneMind(state: MindState): MindState {
  return {
    schemaVersion: 1,
    personId: state.personId,
    homePlaceId: state.homePlaceId,
    x: state.x,
    z: state.z,
    needs: { ...state.needs },
    phase: state.phase,
    goal: state.goal ? { ...state.goal } : null,
    route: state.route
      ? {
          destinationId: state.route.destinationId,
          meters: state.route.meters,
          points: state.route.points.map((point) => ({ x: point.x, z: point.z })),
          segments: state.route.segments.map((segment) => ({
            meters: segment.meters,
            from: { x: segment.from.x, z: segment.from.z },
            to: { x: segment.to.x, z: segment.to.z },
          })),
        }
      : null,
    metersAlong: state.metersAlong,
    actionId: state.actionId,
    secondsOnAction: state.secondsOnAction,
    actionDuration: state.actionDuration,
    pendingEffects: state.pendingEffects ? { ...state.pendingEffects } : null,
    pendingBlockId: state.pendingBlockId,
    pendingPlaceId: state.pendingPlaceId,
    scheduleKeptAt: { ...state.scheduleKeptAt },
    commitment: state.commitment ? { ...state.commitment } : null,
  };
}

function clearActivity(state: MindState): void {
  state.phase = 'idle';
  state.goal = null;
  state.route = null;
  state.metersAlong = 0;
  state.actionId = null;
  state.secondsOnAction = 0;
  state.actionDuration = 0;
  state.pendingEffects = null;
  state.pendingBlockId = null;
  state.pendingPlaceId = null;
  state.commitment = null;
}

function helpsPending(state: MindState, need: NeedId): boolean {
  return (state.pendingEffects?.[need] ?? 0) > 0;
}

function applyPending(state: MindState): void {
  const effects = state.pendingEffects;
  if (!effects) return;
  for (const need of NEED_IDS) {
    const delta = effects[need];
    if (delta === undefined) continue;
    state.needs[need] = clampNeed(state.needs[need] + delta);
  }
}

function moveOneSecond(state: MindState, speed: number, destination: CityPlace | undefined): boolean {
  const route = state.route;
  if (!route || route.meters <= 0) {
    return destination ? isInsidePlace(destination, state) : true;
  }
  let left = speed;
  while (left > 1e-9) {
    const chunk = Math.min(0.5, left);
    const nextAlong = Math.min(route.meters, state.metersAlong + chunk);
    const moved = nextAlong - state.metersAlong;
    if (moved <= 1e-12) break;
    state.metersAlong = nextAlong;
    const point = pointAlong(route, state.metersAlong);
    state.x = point.x;
    state.z = point.z;
    left -= moved;
    if (state.metersAlong >= route.meters - 1e-9) return true;
    if (destination && isInsidePlace(destination, point)) return true;
  }
  return false;
}

function event(
  second: number,
  type: MindEvent['type'],
  state: MindState,
  actionId: string | null,
  placeId: string | null,
  decision: MindEvent['decision'],
): MindEvent {
  return { second, type, x: state.x, z: state.z, actionId, placeId, decision };
}

function commitChoice(state: MindState, ctx: DecisionContext, city: ReturnType<typeof compileCity>): MindEvent {
  const decision = decideWithCity(state, ctx, city);
  const action = decision.actionId ? ctx.actions.find((item) => item.id === decision.actionId) : undefined;
  state.goal = { ...decision.goal };
  state.commitment = { actionId: decision.actionId };
  state.route = {
    destinationId: decision.route.destinationId,
    meters: decision.route.meters,
    points: decision.route.points.map((point) => ({ ...point })),
    segments: decision.route.segments.map((segment) => ({
      meters: segment.meters,
      from: { ...segment.from },
      to: { ...segment.to },
    })),
  };
  state.metersAlong = 0;
  state.actionId = decision.actionId;
  state.secondsOnAction = 0;
  state.actionDuration = action?.durationSeconds ?? 0;
  state.pendingEffects = action ? { ...action.effects } : null;
  state.pendingBlockId = decision.goal.blockId;
  state.pendingPlaceId = decision.placeId;
  state.phase = decision.phase;
  if (decision.phase === 'idle') {
    state.route = null;
    state.actionId = null;
    state.pendingEffects = null;
  }
  return event(ctx.simSecond, 'choose', state, decision.actionId, decision.placeId, decision);
}

function finishAction(state: MindState, second: number): MindEvent {
  applyPending(state);
  if (state.pendingBlockId) state.scheduleKeptAt[state.pendingBlockId] = second;
  const actionId = state.actionId;
  const placeId = state.pendingPlaceId;
  clearActivity(state);
  return event(second, 'complete', state, actionId, placeId, null);
}

function tickPerform(state: MindState, second: number): MindEvent | null {
  state.secondsOnAction += 1;
  if (state.secondsOnAction >= state.actionDuration) return finishAction(state, second);
  return null;
}

/**
 * Advance one person along the city.
 * Each sim second decays needs, keeps or interrupts the current plan, then
 * either walks the street route or performs the action at a place.
 * The input state is not mutated.
 */
export function advanceMind(
  original: MindState,
  startSecond: number,
  elapsedSeconds: number,
  ctx: Omit<DecisionContext, 'simSecond'>,
): AdvanceResult {
  assertSimSecond(startSecond, 'startSecond');
  if (!Number.isSafeInteger(elapsedSeconds) || elapsedSeconds < 0 || elapsedSeconds > MAX_ELAPSED) {
    throw new MindInputError(`elapsedSeconds must be an integer from 0 to ${MAX_ELAPSED}`);
  }
  const state = cloneMind(original);
  const events: MindEvent[] = [];
  if (elapsedSeconds === 0) return { state, events };

  const personality = resolvePersonality(ctx.personality);
  const speed = resolveWalkSpeed(ctx.walkMetersPerSecond);
  const city = compileCity(ctx.city);
  const rates = ctx.decayPerSecond;

  for (let offset = 0; offset < elapsedSeconds; offset += 1) {
    const simSecond = startSecond + offset;
    state.needs = decayNeeds(state.needs, 1, rates);
    const live: DecisionContext = { ...ctx, simSecond };

    const critical = worstCritical(state.needs, personality.criticalThreshold);
    if ((state.phase === 'travel' || state.phase === 'perform') && critical && !helpsPending(state, critical)) {
      const preview = decideWithCity(state, live, city);
      const next = preview.actionId ? ctx.actions.find((item) => item.id === preview.actionId) : undefined;
      if (next && (next.effects[critical] ?? 0) > 0 && preview.actionId !== state.actionId) {
        const actionId = state.actionId;
        const placeId = state.pendingPlaceId;
        clearActivity(state);
        events.push(event(simSecond, 'interrupt', state, actionId, placeId, null));
      }
    }

    if (state.phase === 'travel') {
      const destination = state.pendingPlaceId ? placeById(city, state.pendingPlaceId) : undefined;
      if (moveOneSecond(state, speed, destination)) {
        state.phase = state.actionId ? 'perform' : 'idle';
        state.metersAlong = state.route?.meters ?? state.metersAlong;
        events.push(event(simSecond, 'arrive', state, state.actionId, state.pendingPlaceId, null));
      }
    } else if (state.phase === 'perform') {
      const done = tickPerform(state, simSecond);
      if (done) events.push(done);
    } else {
      const choice = commitChoice(state, live, city);
      events.push(choice);
      const chosenPhase = choice.decision?.phase;
      if (chosenPhase === 'travel') {
        const destination = state.pendingPlaceId ? placeById(city, state.pendingPlaceId) : undefined;
        if (moveOneSecond(state, speed, destination)) {
          state.phase = state.actionId ? 'perform' : 'idle';
          events.push(event(simSecond, 'arrive', state, state.actionId, state.pendingPlaceId, null));
        }
      } else if (chosenPhase === 'perform') {
        const done = tickPerform(state, simSecond);
        if (done) events.push(done);
      }
    }
  }

  return { state, events };
}
