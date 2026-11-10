import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import { advanceMind, createMind } from '../src/advance.ts';
import { compileCity, isInsidePlace } from '../src/city.ts';
import { decide } from '../src/decide.ts';
import { HOUR_SIM_SECONDS } from '../src/types.ts';
import { ashRow, districtActions, hasPoint, workBlock } from './fixture.ts';

describe('two households in one city', () => {
  it('sends each person across streets to a different public place', () => {
    const city = ashRow();
    const compiled = compileCity(city);
    const ada = createMind({
      personId: 'ada',
      homePlaceId: 'house-ash',
      x: 0,
      z: 6,
      needs: { appetite: 90, stamina: 90, spark: 90, purpose: 70 },
    });
    const bo = createMind({
      personId: 'bo',
      homePlaceId: 'house-birch',
      x: 40,
      z: 6,
      needs: { spark: 20, purpose: 90 },
    });
    const actions = districtActions();
    const atTen = 10 * HOUR_SIM_SECONDS;
    const adaChoice = decide(ada, {
      simSecond: atTen,
      city,
      actions,
      schedule: [workBlock()],
      walkMetersPerSecond: 1,
    });
    const boChoice = decide(bo, {
      simSecond: atTen,
      city,
      actions,
      schedule: [],
      walkMetersPerSecond: 1,
    });

    assert.equal(adaChoice.placeId, 'workshop');
    assert.equal(adaChoice.goal.kind, 'keep_schedule');
    assert.equal(adaChoice.phase, 'travel');
    assert.ok(hasPoint(adaChoice.route.points, 0, -10));
    assert.ok(hasPoint(adaChoice.route.points, 20, -10));
    assert.ok(adaChoice.route.points.some((point) => point.x >= 40));

    assert.equal(boChoice.placeId, 'green');
    assert.equal(boChoice.goal.kind, 'satisfy_need');
    assert.equal(boChoice.goal.needId, 'spark');
    assert.ok(boChoice.route.points.some((point) => point.x < 0));
    assert.equal(hasPoint(boChoice.route.points, 0, 6), false);

    const adaWalk = advanceMind(ada, atTen, 90, {
      city,
      actions,
      schedule: [workBlock()],
      walkMetersPerSecond: 1,
      decayPerSecond: {},
    });
    const workshop = compiled.places.get('workshop');
    assert.ok(workshop);
    assert.equal(isInsidePlace(workshop, adaWalk.state), true);
    assert.equal(ada.x, 0);
    assert.equal(bo.x, 40);

    const boWalk = advanceMind(bo, atTen, 70, {
      city,
      actions,
      schedule: [],
      walkMetersPerSecond: 1,
      decayPerSecond: { spark: 0 },
    });
    const green = compiled.places.get('green');
    assert.ok(green);
    assert.equal(isInsidePlace(green, boWalk.state), true);
    assert.equal(isInsidePlace(workshop, boWalk.state), false);
  });

  it('visits another home without treating either house as its own lot', () => {
    const ada = createMind({
      personId: 'ada',
      homePlaceId: 'house-ash',
      x: 0,
      z: 6,
      needs: { company: 5 },
    });
    const decision = decide(ada, {
      simSecond: 18 * HOUR_SIM_SECONDS,
      city: ashRow(),
      actions: districtActions().filter((action) => action.id === 'visit-birch'),
      schedule: [],
      walkMetersPerSecond: 1,
    });
    assert.equal(decision.placeId, 'house-birch');
    assert.ok(hasPoint(decision.route.points, 20, -10));
    const arrived = advanceMind(ada, 18 * HOUR_SIM_SECONDS, 80, {
      city: ashRow(),
      actions: districtActions().filter((action) => action.id === 'visit-birch'),
      schedule: [],
      walkMetersPerSecond: 1,
      decayPerSecond: { company: 0 },
    });
    const birch = compileCity(ashRow()).places.get('house-birch');
    assert.ok(birch);
    assert.equal(isInsidePlace(birch, arrived.state), true);
  });
});
