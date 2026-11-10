import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import { createMind } from '../src/advance.ts';
import { decide } from '../src/decide.ts';
import { HOUR_SIM_SECONDS } from '../src/types.ts';
import { ashRow, districtActions } from './fixture.ts';

function scoreOf(decision: ReturnType<typeof decide>, id: string | null) {
  const found = decision.scores.find((score) => score.actionId === id);
  assert.ok(found);
  return found;
}

describe('local utility decisions', () => {
  it('is a pure function of the same city state', () => {
    const state = createMind({
      personId: 'ada',
      homePlaceId: 'house-ash',
      x: 0,
      z: 6,
      needs: { appetite: 10 },
    });
    const ctx = {
      simSecond: 12 * HOUR_SIM_SECONDS,
      city: ashRow(),
      actions: districtActions(),
      schedule: [],
      walkMetersPerSecond: 1,
    };
    assert.equal(JSON.stringify(decide(state, ctx)), JSON.stringify(decide(state, ctx)));
    assert.equal(state.x, 0);
  });

  it('feeds a critical appetite even when the walk is costly', () => {
    const state = createMind({
      personId: 'ada',
      homePlaceId: 'house-ash',
      x: 0,
      z: 6,
      needs: { appetite: 0 },
    });
    const decision = decide(state, {
      simSecond: 12 * HOUR_SIM_SECONDS,
      city: ashRow(),
      actions: districtActions().filter((action) => action.id === 'buy-meal'),
      schedule: [],
      personality: { travelWeight: 10 },
      walkMetersPerSecond: 1,
    });
    assert.equal(decision.actionId, 'buy-meal');
    assert.equal(decision.phase, 'travel');
    assert.equal(decision.goal.kind, 'satisfy_need');
    assert.equal(decision.goal.needId, 'appetite');
    assert.ok(scoreOf(decision, 'buy-meal').score < 0);
  });

  it('waits when a mild errand is not worth a long walk', () => {
    const state = createMind({
      personId: 'ada',
      homePlaceId: 'house-ash',
      x: 0,
      z: 6,
      needs: { spark: 70 },
    });
    const decision = decide(state, {
      simSecond: 12 * HOUR_SIM_SECONDS,
      city: ashRow(),
      actions: districtActions().filter((action) => action.id === 'stroll-green'),
      schedule: [],
      personality: { travelWeight: 50 },
      walkMetersPerSecond: 1,
    });
    assert.equal(decision.actionId, null);
    assert.equal(decision.phase, 'idle');
    assert.equal(decision.goal.kind, 'idle');
  });

  it('keeps a committed action inside the stickiness margin', () => {
    const inside = createMind({ personId: 'ada', homePlaceId: 'house-ash', x: 20, z: -16, needs: { appetite: 40 } });
    const actions = [
      { id: 'loaf', placeId: 'market', tags: ['meal'], durationSeconds: 5, effects: { appetite: 40 } },
      { id: 'pastry', placeId: 'market', tags: ['meal'], durationSeconds: 5, effects: { appetite: 36 } },
    ];
    const ctx = {
      simSecond: 12 * HOUR_SIM_SECONDS,
      city: ashRow(),
      actions,
      schedule: [],
    };
    const open = decide(inside, ctx);
    assert.equal(open.actionId, 'loaf');
    const gap = scoreOf(open, 'loaf').score - scoreOf(open, 'pastry').score;
    const held = decide(
      { ...inside, commitment: { actionId: 'pastry' } },
      { ...ctx, personality: { stickiness: gap + 0.01 } },
    );
    assert.equal(held.actionId, 'pastry');
    const freed = decide({ ...inside, commitment: { actionId: 'pastry' } }, { ...ctx, personality: { stickiness: 0 } });
    assert.equal(freed.actionId, 'loaf');
  });

  it('lets a relationship bias break a tie', () => {
    const inside = createMind({ personId: 'ada', homePlaceId: 'house-ash', x: 20, z: -16, needs: { company: 30 } });
    const actions = [
      { id: 'ada-chat', placeId: 'market', tags: ['talk'], durationSeconds: 5, effects: { company: 20 } },
      { id: 'bo-chat', placeId: 'market', tags: ['talk'], durationSeconds: 5, effects: { company: 20 } },
    ];
    const ctx = { simSecond: 15 * HOUR_SIM_SECONDS, city: ashRow(), actions, schedule: [] };
    assert.equal(decide(inside, ctx).actionId, 'ada-chat');
    assert.equal(decide(inside, { ...ctx, socialBias: { 'bo-chat': 0.5 } }).actionId, 'bo-chat');
  });

  it('refuses a closed shop, an empty purse, and someone else\'s bed', () => {
    const ada = createMind({ personId: 'ada', homePlaceId: 'house-ash', x: 0, z: 0, needs: { appetite: 5, stamina: 5 } });
    const night = decide(ada, {
      simSecond: 3 * HOUR_SIM_SECONDS,
      city: ashRow(),
      actions: districtActions(),
      schedule: [],
      marks: 4,
    });
    assert.equal(scoreOf(night, 'buy-meal').reject, 'closed');
    const day = decide(ada, {
      simSecond: 12 * HOUR_SIM_SECONDS,
      city: ashRow(),
      actions: districtActions(),
      schedule: [],
      marks: 4,
    });
    assert.equal(scoreOf(day, 'buy-meal').reject, 'purse');
    assert.equal(scoreOf(day, 'sleep-birch').reject, 'household');
    assert.equal(scoreOf(day, 'sleep-ash').eligible, true);

    const bo = createMind({ personId: 'bo', homePlaceId: 'house-birch', x: 0, z: 0, needs: { stamina: 5 } });
    const homeward = decide(bo, {
      simSecond: 23 * HOUR_SIM_SECONDS,
      city: ashRow(),
      actions: districtActions(),
      schedule: [],
      walkMetersPerSecond: 1,
    });
    assert.equal(homeward.placeId, 'house-birch');
    assert.equal(homeward.actionId, 'sleep-birch');
  });

  it('lowers sleep pressure for a night owl after midnight', () => {
    const tired = createMind({ personId: 'ada', homePlaceId: 'house-ash', x: 0, z: 6, needs: { stamina: 30 } });
    const sleep = districtActions().filter((action) => action.id === 'sleep-ash');
    const personality = { nightOwl: 1 };
    const night = decide(tired, {
      simSecond: 2 * HOUR_SIM_SECONDS,
      city: ashRow(),
      actions: sleep,
      schedule: [],
      personality,
    });
    const morning = decide(tired, {
      simSecond: 9 * HOUR_SIM_SECONDS,
      city: ashRow(),
      actions: sleep,
      schedule: [],
      personality,
    });
    assert.ok(scoreOf(morning, 'sleep-ash').score > scoreOf(night, 'sleep-ash').score);
  });
});
