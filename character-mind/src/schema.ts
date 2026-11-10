import { MindInputError } from './errors.ts';
import { assertNeedValue, isNeedId } from './needs.ts';
import { finishRoute } from './pathing.ts';
import {
  MIND_SCHEMA_VERSION,
  NEED_IDS,
  type Goal,
  type MindPhase,
  type MindState,
  type NeedValues,
  type Route,
  type RouteSegment,
} from './types.ts';

const PHASES: readonly MindPhase[] = ['idle', 'travel', 'perform'];
const GOAL_KINDS = ['satisfy_need', 'keep_schedule', 'idle'] as const;

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function exactKeys(value: Record<string, unknown>, keys: readonly string[], label: string): void {
  for (const key of Object.keys(value)) {
    if (!keys.includes(key)) throw new MindInputError(`${label} has unknown field "${key}"`);
  }
  for (const key of keys) {
    if (!(key in value)) throw new MindInputError(`${label} is missing "${key}"`);
  }
}

function finite(value: unknown, label: string): number {
  if (typeof value !== 'number' || !Number.isFinite(value)) {
    throw new MindInputError(`${label} must be a finite number`);
  }
  return value;
}

function point(value: unknown, label: string): { x: number; z: number } {
  if (!isRecord(value)) throw new MindInputError(`${label} must be a point`);
  exactKeys(value, ['x', 'z'], label);
  return { x: finite(value.x, `${label}.x`), z: finite(value.z, `${label}.z`) };
}

function readRoute(value: unknown): Route | null {
  if (value === null) return null;
  if (!isRecord(value)) throw new MindInputError('route must be an object or null');
  const allowed = ['destinationId', 'segments', 'meters', 'points', 'spotId'];
  for (const key of Object.keys(value)) {
    if (!allowed.includes(key)) throw new MindInputError(`route has unknown field "${key}"`);
  }
  for (const key of ['destinationId', 'segments', 'meters', 'points']) {
    if (!(key in value)) throw new MindInputError(`route is missing "${key}"`);
  }
  if (value.destinationId !== null && typeof value.destinationId !== 'string') {
    throw new MindInputError('route destination must be a string or null');
  }
  let spotId: string | null = null;
  if ('spotId' in value && value.spotId !== undefined) {
    if (value.spotId !== null && (typeof value.spotId !== 'string' || value.spotId.length === 0)) {
      throw new MindInputError('route spotId must be a string or null');
    }
    spotId = value.spotId as string | null;
  }
  if (!Array.isArray(value.segments)) throw new MindInputError('route segments must be an array');
  const segments: RouteSegment[] = value.segments.map((segment, index) => {
    if (!isRecord(segment)) throw new MindInputError(`route segment ${index} must be an object`);
    exactKeys(segment, ['from', 'to', 'meters'], `route segment ${index}`);
    const meters = finite(segment.meters, `route segment ${index} meters`);
    if (meters < 0) throw new MindInputError(`route segment ${index} meters cannot be negative`);
    return {
      from: point(segment.from, `route segment ${index} from`),
      to: point(segment.to, `route segment ${index} to`),
      meters,
    };
  });
  const fallback = Array.isArray(value.points) ? value.points[0] : undefined;
  const rebuilt = finishRoute(
    typeof value.destinationId === 'string' ? value.destinationId : null,
    segments,
    fallback === undefined ? { x: 0, z: 0 } : point(fallback, 'route point'),
    spotId,
  );
  if (segments.length === 0 && Array.isArray(value.points) && value.points.length > 0) {
    const stay = point(value.points[0], 'route point');
    return finishRoute(rebuilt.destinationId, [], stay, spotId);
  }
  return rebuilt;
}

function readGoal(value: unknown): Goal | null {
  if (value === null) return null;
  if (!isRecord(value)) throw new MindInputError('goal must be an object or null');
  exactKeys(value, ['kind', 'needId', 'blockId', 'placeId', 'actionId', 'phase'], 'goal');
  if (typeof value.kind !== 'string' || !(GOAL_KINDS as readonly string[]).includes(value.kind)) {
    throw new MindInputError('goal kind is not recognized');
  }
  if (typeof value.phase !== 'string' || !(PHASES as readonly string[]).includes(value.phase)) {
    throw new MindInputError('goal phase is not recognized');
  }
  if (value.needId !== null && (typeof value.needId !== 'string' || !isNeedId(value.needId))) {
    throw new MindInputError('goal need is not recognized');
  }
  for (const key of ['blockId', 'placeId', 'actionId'] as const) {
    const field = value[key];
    if (field !== null && typeof field !== 'string') throw new MindInputError(`goal ${key} must be a string or null`);
  }
  return {
    kind: value.kind as Goal['kind'],
    needId: value.needId as Goal['needId'],
    blockId: value.blockId as string | null,
    placeId: value.placeId as string | null,
    actionId: value.actionId as string | null,
    phase: value.phase as MindPhase,
  };
}

function readNeeds(value: unknown): NeedValues {
  if (!isRecord(value)) throw new MindInputError('needs must be an object');
  exactKeys(value, NEED_IDS, 'needs');
  const needs = {} as NeedValues;
  for (const id of NEED_IDS) {
    const amount = finite(value[id], `needs.${id}`);
    assertNeedValue(amount, `needs.${id}`);
    needs[id] = amount;
  }
  return needs;
}

function readEffects(value: unknown): Partial<NeedValues> | null {
  if (value === null) return null;
  if (!isRecord(value)) throw new MindInputError('pending effects must be an object or null');
  const effects: Partial<NeedValues> = {};
  for (const [key, amount] of Object.entries(value)) {
    if (!isNeedId(key)) throw new MindInputError(`pending effect has unknown need "${key}"`);
    const parsed = finite(amount, `pending effect ${key}`);
    effects[key] = parsed;
  }
  return effects;
}

export function canonicalMind(value: unknown): MindState {
  if (!isRecord(value)) throw new MindInputError('mind save must be an object');
  exactKeys(
    value,
    [
      'schemaVersion',
      'personId',
      'homePlaceId',
      'x',
      'z',
      'needs',
      'phase',
      'goal',
      'route',
      'metersAlong',
      'actionId',
      'secondsOnAction',
      'actionDuration',
      'pendingEffects',
      'pendingBlockId',
      'pendingPlaceId',
      'scheduleKeptAt',
      'commitment',
    ],
    'mind',
  );
  if (value.schemaVersion !== MIND_SCHEMA_VERSION) {
    throw new MindInputError(`mind schema version ${String(value.schemaVersion)} is not supported`);
  }
  if (typeof value.personId !== 'string' || value.personId.length === 0) {
    throw new MindInputError('personId must be a non-empty string');
  }
  if (typeof value.homePlaceId !== 'string' || value.homePlaceId.length === 0) {
    throw new MindInputError('homePlaceId must be a non-empty string');
  }
  if (typeof value.phase !== 'string' || !(PHASES as readonly string[]).includes(value.phase)) {
    throw new MindInputError('phase is not recognized');
  }
  if (!isRecord(value.scheduleKeptAt)) throw new MindInputError('scheduleKeptAt must be an object');
  const scheduleKeptAt: Record<string, number> = {};
  for (const [id, at] of Object.entries(value.scheduleKeptAt)) {
    if (typeof at !== 'number' || !Number.isSafeInteger(at) || at < 0) {
      throw new MindInputError(`scheduleKeptAt.${id} must be a non-negative integer sim second`);
    }
    scheduleKeptAt[id] = at;
  }
  let commitment: MindState['commitment'] = null;
  if (value.commitment !== null) {
    if (!isRecord(value.commitment)) throw new MindInputError('commitment must be an object or null');
    exactKeys(value.commitment, ['actionId'], 'commitment');
    if (value.commitment.actionId !== null && typeof value.commitment.actionId !== 'string') {
      throw new MindInputError('commitment actionId must be a string or null');
    }
    commitment = { actionId: value.commitment.actionId as string | null };
  }
  for (const key of ['actionId', 'pendingBlockId', 'pendingPlaceId'] as const) {
    const field = value[key];
    if (field !== null && typeof field !== 'string') {
      throw new MindInputError(`${key} must be a string or null`);
    }
  }
  const secondsOnAction = finite(value.secondsOnAction, 'secondsOnAction');
  const actionDuration = finite(value.actionDuration, 'actionDuration');
  const metersAlong = finite(value.metersAlong, 'metersAlong');
  if (!Number.isSafeInteger(secondsOnAction) || secondsOnAction < 0) {
    throw new MindInputError('secondsOnAction must be a non-negative integer');
  }
  if (!Number.isSafeInteger(actionDuration) || actionDuration < 0) {
    throw new MindInputError('actionDuration must be a non-negative integer');
  }
  if (metersAlong < 0) throw new MindInputError('metersAlong cannot be negative');
  const phase = value.phase as MindPhase;
  const route = readRoute(value.route);
  if (phase === 'travel' && !route) throw new MindInputError('travel requires a route');

  return {
    schemaVersion: 1,
    personId: value.personId,
    homePlaceId: value.homePlaceId as string,
    x: finite(value.x, 'x'),
    z: finite(value.z, 'z'),
    needs: readNeeds(value.needs),
    phase,
    goal: readGoal(value.goal),
    route,
    metersAlong,
    actionId: value.actionId as string | null,
    secondsOnAction,
    actionDuration,
    pendingEffects: readEffects(value.pendingEffects),
    pendingBlockId: value.pendingBlockId as string | null,
    pendingPlaceId: value.pendingPlaceId as string | null,
    scheduleKeptAt,
    commitment,
  };
}

export function serializeMind(state: MindState): string {
  return JSON.stringify(canonicalMind(state));
}

export function parseMind(raw: string): MindState {
  let parsed: unknown;
  try {
    parsed = JSON.parse(raw);
  } catch {
    throw new MindInputError('mind save is not JSON');
  }
  return canonicalMind(parsed);
}
