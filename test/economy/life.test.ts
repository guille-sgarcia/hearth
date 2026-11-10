import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import {
  advance,
  blockReason,
  createEconomy,
  homeOf,
  MOVE_COST_MARKS,
  openActions,
  openHomes,
  placeById,
  releaseJob,
  RENT_LOAD_LIMIT_PERCENT,
  tryMoveHome,
  validateEconomy,
  WEEK_SIM_SECONDS,
  weeklyJobIncome,
} from '../../src/economy/index.ts';
import type { EconomyState, Point } from '../../src/economy/index.ts';

function ellison(state: EconomyState) {
  const found = state.households.find((item) => item.id === 'ellison');
  assert.ok(found);
  return found;
}

function at(state: EconomyState, placeId: string): Point {
  const place = placeById(state.city, placeId);
  assert.ok(place);
  return { x: place.x, z: place.z };
}

function leaseRent(state: EconomyState, placeId: string): number {
  const lease = state.leases.find((item) => item.placeId === placeId);
  assert.ok(lease);
  return lease.weeklyRentMarks;
}

describe('jobs and rent across the city', () => {
  it('closes the tide glass and the orchard when one paycheck is gone', () => {
    const both = createEconomy();
    const stall = at(both, 'harbor-stall');
    const income = weeklyJobIncome(both, ellison(both));
    const tide = both.actions.find((action) => action.id === 'tide-glass');
    assert.ok(tide?.minWeeklyIncome !== undefined);
    assert.ok(income >= tide.minWeeklyIncome);
    assert.ok(openActions(both, 'mira-ellison', stall).includes('tide-glass'));
    assert.ok(openActions(both, 'mira-ellison', stall).includes('wharf-tea'));
    assert.ok(openHomes(both, 'ellison').includes('orchard-house'));
    assert.ok(!openHomes(both, 'ellison').includes('high-gable'));

    const oneJob = releaseJob(both, 'jonah-ellison');
    const reduced = weeklyJobIncome(oneJob, ellison(oneJob));
    assert.ok(reduced < tide.minWeeklyIncome);
    assert.ok(leaseRent(oneJob, 'orchard-house') > reduced);
    assert.ok(leaseRent(oneJob, 'cinder-lane-house') <= reduced);
    assert.equal(homeOf(oneJob, 'mira-ellison')?.id, 'cinder-lane-house');
    assert.equal(homeOf(oneJob, 'jonah-ellison')?.id, 'cinder-lane-house');
    assert.equal(blockReason(oneJob, 'mira-ellison', 'tide-glass', stall), 'job');
    assert.equal(blockReason(oneJob, 'mira-ellison', 'wharf-tea', stall), undefined);
    assert.ok(!openHomes(oneJob, 'ellison').includes('orchard-house'));
    const moved = tryMoveHome(oneJob, 'ellison', 'orchard-house');
    assert.equal(moved.accepted, false);
    if (!moved.accepted) assert.equal(moved.reason, 'job');
    assert.equal(moved.state, oneJob);
    const gable = tryMoveHome(both, 'ellison', 'high-gable');
    assert.equal(gable.accepted, false);
    if (!gable.accepted) assert.equal(gable.reason, 'job');
  });

  it('moves house when the jobs can carry it, then moves again when they cannot', () => {
    const start = createEconomy();
    const bothIncome = weeklyJobIncome(start, ellison(start));
    const orchardRent = leaseRent(start, 'orchard-house');
    const laneRent = leaseRent(start, 'cinder-lane-house');
    assert.ok(orchardRent <= bothIncome);
    assert.ok(orchardRent * 100 > bothIncome * RENT_LOAD_LIMIT_PERCENT);
    assert.ok(laneRent * 100 <= bothIncome * RENT_LOAD_LIMIT_PERCENT);

    const stall = at(start, 'harbor-stall');
    const lane = at(start, 'cinder-lane-house');
    const market = at(start, 'kiln-market');
    assert.equal(blockReason(start, 'mira-ellison', 'wharf-tea', stall), undefined);
    assert.equal(blockReason(start, 'mira-ellison', 'buy-bread', market), undefined);
    assert.equal(blockReason(start, 'mira-ellison', 'orchard-lamp', at(start, 'orchard-house')), 'home');

    const choice = tryMoveHome(start, 'ellison', 'orchard-house');
    assert.equal(choice.accepted, true);
    if (!choice.accepted) return;
    let state = choice.state;
    const orchard = at(state, 'orchard-house');
    assert.equal(homeOf(state, 'mira-ellison')?.id, 'orchard-house');
    assert.equal(homeOf(state, 'jonah-ellison')?.x, orchard.x);
    assert.equal(homeOf(state, 'jonah-ellison')?.z, orchard.z);
    assert.notEqual(orchard.x, lane.x);
    assert.equal(ellison(state).weeklyRentMarks, orchardRent);
    assert.equal(ellison(state).marks, ellison(start).marks - MOVE_COST_MARKS);
    assert.equal(blockReason(state, 'mira-ellison', 'wharf-tea', stall), 'rent');
    assert.equal(blockReason(state, 'mira-ellison', 'tide-glass', stall), 'rent');
    assert.equal(blockReason(state, 'mira-ellison', 'buy-bread', market), undefined);
    assert.equal(blockReason(state, 'mira-ellison', 'orchard-lamp', orchard), 'rent');
    assert.equal(blockReason(state, 'mira-ellison', 'lane-mat', lane), 'home');
    assert.equal(state.leases.find((item) => item.placeId === 'cinder-lane-house')?.occupantHouseholdId, null);
    assert.equal(state.leases.find((item) => item.placeId === 'orchard-house')?.occupantHouseholdId, 'ellison');

    const harbor = placeById(state.city, 'harbor-desk');
    const press = placeById(state.city, 'press-room');
    assert.ok(harbor && press);
    state = advance(
      state,
      [
        { characterId: 'mira-ellison', x: harbor.x, z: harbor.z },
        { characterId: 'jonah-ellison', x: press.x, z: press.z },
      ],
      WEEK_SIM_SECONDS,
    );
    assert.equal(ellison(state).residencePlaceId, 'orchard-house');
    assert.equal(ellison(state).arrears, 0);
    const paidRent = state.ledger.filter((entry) => entry.kind === 'rent');
    assert.equal(paidRent.length, 1);
    if (paidRent[0]?.kind === 'rent') {
      assert.equal(paidRent[0].residencePlaceId, 'orchard-house');
      assert.equal(paidRent[0].marks, orchardRent);
      assert.equal(paidRent[0].unpaid, 0);
    }
    assert.equal(
      ellison(state).marks,
      ellison(start).marks - MOVE_COST_MARKS + bothIncome - orchardRent,
    );

    state = releaseJob(state, 'jonah-ellison');
    const oneIncome = weeklyJobIncome(state, ellison(state));
    assert.ok(oneIncome < orchardRent);
    assert.ok(laneRent <= oneIncome);
    assert.equal(homeOf(state, 'mira-ellison')?.id, 'cinder-lane-house');
    assert.equal(homeOf(state, 'jonah-ellison')?.x, lane.x);
    assert.equal(homeOf(state, 'jonah-ellison')?.z, lane.z);
    assert.equal(ellison(state).weeklyRentMarks, laneRent);
    assert.equal(ellison(state).arrears, 0);
    assert.equal(ellison(state).marks, ellison(start).marks - MOVE_COST_MARKS + bothIncome - orchardRent);
    assert.equal(blockReason(state, 'mira-ellison', 'tide-glass', stall), 'job');
    assert.equal(blockReason(state, 'mira-ellison', 'wharf-tea', stall), undefined);
    assert.equal(blockReason(state, 'mira-ellison', 'lane-mat', lane), undefined);
    assert.equal(blockReason(state, 'jonah-ellison', 'orchard-lamp', orchard), 'home');
    assert.equal(blockReason(state, 'mira-ellison', 'buy-bread', market), undefined);

    const moves = state.ledger.filter((entry) => entry.kind === 'move');
    assert.deepEqual(
      moves.map((entry) => (entry.kind === 'move' ? [entry.cause, entry.fromPlaceId, entry.toPlaceId] : [])),
      [
        ['choice', 'cinder-lane-house', 'orchard-house'],
        ['job', 'orchard-house', 'cinder-lane-house'],
      ],
    );
    assert.equal(state.clockSimSeconds, WEEK_SIM_SECONDS);
    validateEconomy(state);
  });
});
