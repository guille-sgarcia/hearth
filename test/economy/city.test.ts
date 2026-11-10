import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import {
  advance,
  buildHousehold,
  CINDER_REACH,
  createEconomy,
  DAY_SIM_SECONDS,
  DEFAULT_BUDGET_SHARES,
  distanceBetween,
  ELLISON_STARTING_MARKS,
  HOUR_SIM_SECONDS,
  isInsidePlace,
  placeById,
  WEEK_SIM_SECONDS,
} from '../../src/economy/index.ts';
import type { Career, City, Presence } from '../../src/economy/index.ts';

function ellison(state: ReturnType<typeof createEconomy>) {
  const found = state.households.find((item) => item.id === 'ellison');
  assert.ok(found);
  return found;
}

describe('workplaces in one city', () => {
  it('keeps every job site on the same plane, outside the house', () => {
    const state = createEconomy();
    const places = state.city.places;
    assert.equal(state.city.id, 'cinder-reach');
    assert.ok(places.filter((place) => place.kind === 'workplace').length >= 2);
    for (let i = 0; i < places.length; i += 1) {
      for (let j = i + 1; j < places.length; j += 1) {
        const left = places[i];
        const right = places[j];
        assert.ok(left && right);
        assert.ok(distanceBetween(left, right) > left.radius + right.radius);
      }
    }
  });

  it('pays only inside the workplace and only during the shift', () => {
    const fresh = createEconomy();
    const desk = placeById(fresh.city, 'harbor-desk');
    assert.ok(desk);
    const onEdge: Presence = { characterId: 'mira-ellison', x: desk.x + desk.radius, z: desk.z };
    const outside: Presence = { characterId: 'mira-ellison', x: desk.x + desk.radius + 1, z: desk.z };
    assert.equal(isInsidePlace(desk, onEdge), true);
    assert.equal(isInsidePlace(desk, outside), false);

    const beforeShift = advance(fresh, [onEdge], 8 * HOUR_SIM_SECONDS);
    assert.equal(ellison(beforeShift).marks, ELLISON_STARTING_MARKS);
    assert.equal(ellison(beforeShift).employments[0]?.bankedSimSeconds, 0);
    assert.equal(beforeShift.ledger.length, 0);

    const half = advance(beforeShift, [onEdge], HOUR_SIM_SECONDS / 2);
    assert.equal(ellison(half).marks, ELLISON_STARTING_MARKS);
    assert.equal(ellison(half).employments[0]?.bankedSimSeconds, HOUR_SIM_SECONDS / 2);

    const hour = advance(half, [onEdge], HOUR_SIM_SECONDS / 2);
    assert.equal(ellison(hour).marks, ELLISON_STARTING_MARKS + 6);
    assert.equal(ellison(hour).employments[0]?.bankedSimSeconds, 0);
    assert.equal(hour.ledger[0]?.kind, 'wage');
    if (hour.ledger[0]?.kind === 'wage') {
      assert.equal(hour.ledger[0].placeId, 'harbor-desk');
      assert.equal(hour.ledger[0].marks, 6);
    }
    assert.equal(fresh.clockSimSeconds, 0);
    assert.equal(ellison(fresh).marks, ELLISON_STARTING_MARKS);

    const missed = advance(hour, [outside], HOUR_SIM_SECONDS);
    assert.equal(ellison(missed).marks, ELLISON_STARTING_MARKS + 6);
    assert.equal(missed.ledger.filter((entry) => entry.kind === 'wage').length, 1);
  });

  it('pays both jobs into one household budget', () => {
    let state = createEconomy();
    const harbor = placeById(state.city, 'harbor-desk');
    const press = placeById(state.city, 'press-room');
    assert.ok(harbor && press);
    state = advance(state, [], 8 * HOUR_SIM_SECONDS);
    state = advance(
      state,
      [
        { characterId: 'mira-ellison', x: harbor.x, z: harbor.z },
        { characterId: 'jonah-ellison', x: press.x, z: press.z },
      ],
      8 * HOUR_SIM_SECONDS,
    );
    const paid = state.ledger.filter((entry) => entry.kind === 'wage');
    const mira = paid.filter((entry) => entry.kind === 'wage' && entry.characterId === 'mira-ellison');
    const jonah = paid.filter((entry) => entry.kind === 'wage' && entry.characterId === 'jonah-ellison');
    assert.equal(mira.reduce((sum, entry) => sum + (entry.kind === 'wage' ? entry.marks : 0), 0), 48);
    assert.equal(jonah.reduce((sum, entry) => sum + (entry.kind === 'wage' ? entry.marks : 0), 0), 32);
    assert.ok(mira.every((entry) => entry.kind === 'wage' && entry.placeId === 'harbor-desk'));
    assert.ok(jonah.every((entry) => entry.kind === 'wage' && entry.placeId === 'press-room'));
    assert.equal(ellison(state).marks, ELLISON_STARTING_MARKS + 48 + 32);
    assert.equal(state.ledger.some((entry) => entry.kind === 'rent'), false);
    assert.ok(state.clockSimSeconds < WEEK_SIM_SECONDS);
  });

  it('promotes to the next career step and pays the new wage after that', () => {
    const career: Career = {
      id: 'harbor-clerk',
      name: 'Harbor clerk',
      shiftStartSeconds: 8 * HOUR_SIM_SECONDS,
      shiftEndSeconds: 16 * HOUR_SIM_SECONDS,
      steps: [
        {
          id: 'slip-runner',
          title: 'Slip runner',
          marks: 6,
          blockSimSeconds: HOUR_SIM_SECONDS,
          blocksToPromote: 1,
        },
        {
          id: 'desk-clerk',
          title: 'Desk clerk',
          marks: 9,
          blockSimSeconds: HOUR_SIM_SECONDS,
          blocksToPromote: null,
        },
      ],
    };
    const city: City = structuredClone(CINDER_REACH);
    let state = createEconomy({
      careers: [career],
      city,
      households: [
        buildHousehold({
          id: 'ellison',
          residencePlaceId: 'cinder-lane-house',
          memberIds: ['mira-ellison'],
          marks: 40,
          weeklyRentMarks: 180,
          budgetShares: DEFAULT_BUDGET_SHARES,
          employments: [
            {
              characterId: 'mira-ellison',
              careerId: 'harbor-clerk',
              workplacePlaceId: 'harbor-desk',
              stepIndex: 0,
              blocksOnStep: 0,
              bankedSimSeconds: 0,
            },
          ],
        }),
      ],
    });
    const desk = placeById(state.city, 'harbor-desk');
    assert.ok(desk);
    state = advance(state, [{ characterId: 'mira-ellison', x: desk.x, z: desk.z }], 10 * HOUR_SIM_SECONDS);
    const paid = state.ledger.filter((entry) => entry.kind === 'wage');
    assert.deepEqual(
      paid.map((entry) => (entry.kind === 'wage' ? entry.stepId : '')),
      ['slip-runner', 'desk-clerk'],
    );
    assert.deepEqual(
      paid.map((entry) => (entry.kind === 'wage' ? entry.marks : 0)),
      [6, 9],
    );
    assert.equal(ellison(state).employments[0]?.stepIndex, 1);
    assert.equal(ellison(state).marks, 40 + 6 + 9);
    assert.ok(state.clockSimSeconds < DAY_SIM_SECONDS);
  });
});
