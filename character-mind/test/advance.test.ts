import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import { advanceMind, createMind } from '../src/advance.ts';
import { isInsidePlace } from '../src/city.ts';
import { compileCity } from '../src/city.ts';
import { HOUR_SIM_SECONDS } from '../src/types.ts';
import { ashRow, districtActions, workBlock } from './fixture.ts';

describe('movement through the city', () => {
  it('does not mutate the caller and leaves a zero-length advance unchanged', () => {
    const state = createMind({ personId: 'ada', homePlaceId: 'house-ash', x: 0, z: 6, needs: { appetite: 5 } });
    const before = JSON.stringify(state);
    const ctx = {
      city: ashRow(),
      actions: districtActions(),
      schedule: [],
      walkMetersPerSecond: 1,
    };
    const stayed = advanceMind(state, 12 * HOUR_SIM_SECONDS, 0, ctx);
    assert.equal(JSON.stringify(state), before);
    assert.equal(stayed.events.length, 0);
    assert.notEqual(stayed.state, state);
    assert.equal(stayed.state.x, 0);
  });

  it('walks one meter per second along the street from the house', () => {
    const state = createMind({ personId: 'ada', homePlaceId: 'house-ash', x: 0, z: 6, needs: { appetite: 0 } });
    const stepped = advanceMind(state, 12 * HOUR_SIM_SECONDS, 1, {
      city: ashRow(),
      actions: districtActions().filter((action) => action.id === 'buy-meal'),
      schedule: [],
      walkMetersPerSecond: 1,
    });
    assert.equal(stepped.state.x, 0);
    assert.equal(stepped.state.z, 5);
    assert.equal(stepped.state.phase, 'travel');
    assert.equal(stepped.events[0]?.type, 'choose');
    assert.equal(stepped.events[0]?.decision?.placeId, 'market');
  });

  it('arrives at the market and then eats', () => {
    const state = createMind({ personId: 'ada', homePlaceId: 'house-ash', x: 0, z: 6, needs: { appetite: 0 } });
    const city = compileCity(ashRow());
    const market = city.places.get('market');
    assert.ok(market);
    const done = advanceMind(state, 12 * HOUR_SIM_SECONDS, 55, {
      city: ashRow(),
      actions: districtActions().filter((action) => action.id === 'buy-meal'),
      schedule: [],
      walkMetersPerSecond: 1,
      decayPerSecond: { appetite: 0 },
    });
    assert.equal(isInsidePlace(market, done.state), true);
    const arrived = done.events.find((item) => item.type === 'arrive' && item.placeId === 'market');
    const finished = done.events.find((item) => item.type === 'complete' && item.actionId === 'buy-meal');
    assert.ok(arrived && finished);
    assert.ok(done.state.needs.appetite > 40);
  });

  it('leaves work for food once appetite is critical, and stays on the commute when food is shut', () => {
    const hungry = createMind({ personId: 'ada', homePlaceId: 'house-ash', x: 0, z: 6, needs: { appetite: 20 } });
    const open = districtActions().map((action) =>
      action.id === 'buy-meal' ? { ...action, open: undefined } : action,
    );
    const diverted = advanceMind(hungry, 10 * HOUR_SIM_SECONDS, 30, {
      city: ashRow(),
      actions: open.filter((action) => action.id === 'work-shift' || action.id === 'buy-meal'),
      schedule: [workBlock()],
      walkMetersPerSecond: 1,
      decayPerSecond: { appetite: 3 },
    });
    const interrupt = diverted.events.find((item) => item.type === 'interrupt');
    const meal = diverted.events.find((item) => item.type === 'choose' && item.placeId === 'market');
    assert.ok(interrupt && meal);
    assert.ok((interrupt.second ?? 0) < (meal.second ?? 0) || interrupt.second === meal.second);

    const shutMeal = districtActions()
      .filter((action) => action.id === 'work-shift' || action.id === 'buy-meal')
      .map((action) =>
        action.id === 'buy-meal'
          ? { ...action, open: { startSeconds: 20 * HOUR_SIM_SECONDS, endSeconds: 21 * HOUR_SIM_SECONDS } }
          : action,
      );
    const shut = advanceMind(hungry, 10 * HOUR_SIM_SECONDS, 25, {
      city: ashRow(),
      actions: shutMeal,
      schedule: [workBlock()],
      walkMetersPerSecond: 1,
      decayPerSecond: { appetite: 3 },
    });
    assert.equal(
      shut.events.some((item) => item.type === 'interrupt'),
      false,
    );
    assert.equal(shut.state.phase, 'travel');
    assert.equal(shut.state.pendingPlaceId, 'workshop');
  });
});
