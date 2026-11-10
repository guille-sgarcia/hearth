import { compileCity } from './city.ts';
import { MindInputError } from './errors.ts';
import { worstCritical } from './needs.ts';
import { findRoute, finishRoute } from './pathing.ts';
import { resolvePersonality, resolveWalkSpeed } from './personality.ts';
import { assertScoreContext, scoreActions } from './score.ts';
import { assertSimSecond } from './time.ts';
import type {
  ActionScore,
  Affordance,
  CompiledCity,
  Decision,
  DecisionContext,
  Goal,
  MindState,
  NeedId,
} from './types.ts';

function compareScores(left: ActionScore, right: ActionScore): number {
  if (left.score !== right.score) return left.score > right.score ? -1 : 1;
  if ((left.actionId === null) !== (right.actionId === null)) return left.actionId === null ? 1 : -1;
  const leftId = left.actionId ?? '';
  const rightId = right.actionId ?? '';
  if (leftId < rightId) return -1;
  if (leftId > rightId) return 1;
  return 0;
}

function helps(action: Affordance | undefined, need: NeedId): boolean {
  return (action?.effects[need] ?? 0) > 0;
}

function goalFor(score: ActionScore, phase: Goal['phase']): Goal {
  let kind: Goal['kind'] = 'idle';
  if (score.blockId) kind = 'keep_schedule';
  else if (score.motiveNeed) kind = 'satisfy_need';
  return {
    kind,
    needId: score.motiveNeed,
    blockId: score.blockId,
    placeId: score.destinationId,
    actionId: score.actionId,
    phase,
  };
}

export function decideWithCity(state: MindState, ctx: DecisionContext, city: CompiledCity): Decision {
  assertSimSecond(ctx.simSecond, 'simSecond');
  const personality = resolvePersonality(ctx.personality);
  const speed = resolveWalkSpeed(ctx.walkMetersPerSecond);
  const from = { x: state.x, z: state.z };
  const scoreInput = {
    simSecond: ctx.simSecond,
    city,
    from,
    homePlaceId: state.homePlaceId,
    needs: state.needs,
    actions: ctx.actions,
    schedule: ctx.schedule,
    keptAt: state.scheduleKeptAt,
    personality,
    marks: ctx.marks,
    spendableActionIds: ctx.spendableActionIds,
    socialBias: ctx.socialBias,
    walkMetersPerSecond: speed,
  };
  assertScoreContext(scoreInput);
  const scores = scoreActions(scoreInput);
  const ranked = scores.filter((score) => score.eligible).sort(compareScores);
  const best = ranked[0];
  if (!best) throw new MindInputError('decision produced no eligible choice');

  const byId = new Map(ctx.actions.map((action) => [action.id, action]));
  let chosen = best;
  const critical = worstCritical(state.needs, personality.criticalThreshold);
  if (critical) {
    const helpers = ranked.filter((score) => score.actionId !== null && helps(byId.get(score.actionId), critical));
    const helper = helpers[0];
    if (helper) chosen = helper;
  } else if (state.commitment?.actionId) {
    const committedId = state.commitment.actionId;
    const committed = ranked.find((score) => score.actionId === committedId);
    if (committed && committed.score >= 0 && committed.score >= best.score - personality.stickiness) {
      chosen = committed;
    }
  }

  const action = chosen.actionId ? byId.get(chosen.actionId) : undefined;
  let route = finishRoute(null, [], from);
  if (action) {
    const found = findRoute(city, from, action.placeId);
    if (!found) throw new MindInputError(`chosen action "${action.id}" has no route`);
    route = found;
  }
  const phase = route.meters > 0 ? 'travel' : action ? 'perform' : 'idle';
  return {
    goal: goalFor(chosen, phase),
    actionId: chosen.actionId,
    placeId: chosen.destinationId,
    phase,
    route,
    scores,
  };
}

export function decide(state: MindState, ctx: DecisionContext): Decision {
  return decideWithCity(state, ctx, compileCity(ctx.city));
}
