import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import {
  advance,
  BRIAR_RENT,
  createEconomy,
  DAY_SIM_SECONDS,
  ELLISON_STARTING_MARKS,
  ELLISON_WEEKLY_RENT,
  openActions,
  placeById,
  trySpend,
  WEEK_SIM_SECONDS,
} from '../../src/economy/index.ts';
import type { EconomyState, LedgerEntry, Point } from '../../src/economy/index.ts';

function household(state: EconomyState) {
  const found = state.households.find((item) => item.id === 'ellison');
  assert.ok(found);
  return found;
}

function at(placeId: string, state: EconomyState): Point {
  const place = placeById(state.city, placeId);
  assert.ok(place);
  return { x: place.x, z: place.z };
}

function wages(state: EconomyState): Extract<LedgerEntry, { kind: 'wage' }>[] {
  return state.ledger.filter((entry): entry is Extract<LedgerEntry, { kind: 'wage' }> => entry.kind === 'wage');
}

function liveWeek(atWork: boolean): EconomyState {
  let state = createEconomy();
  const career = state.careers.find((item) => item.id === 'harbor-clerk');
  assert.ok(career);
  const home = { characterId: 'mira-ellison', ...at('cinder-lane-house', state) };
  const desk = { characterId: 'mira-ellison', ...at('harbor-desk', state) };
  const duringShift = atWork ? desk : home;
  const morning = career.shiftStartSeconds;
  const shift = career.shiftEndSeconds - career.shiftStartSeconds;
  const evening = DAY_SIM_SECONDS - career.shiftEndSeconds;

  for (let day = 0; day < 7; day += 1) {
    state = advance(state, [home], morning);
    state = advance(state, [duringShift], shift);
    state = advance(state, [home], evening);
  }
  return state;
}

describe('a week of city income and rent', () => {
  it('pays the harbor shift, charges the house rent once, and blocks an unaffordable table', () => {
    const started = createEconomy();
    const career = started.careers.find((item) => item.id === 'harbor-clerk');
    const step = career?.steps[0];
    assert.ok(career && step);

    const state = liveWeek(true);
    const home = at('cinder-lane-house', state);
    const market = at('kiln-market', state);
    const ellison = household(state);
    const desk = placeById(state.city, 'harbor-desk');
    const house = placeById(state.city, 'cinder-lane-house');
    assert.ok(desk && house);
    assert.ok(Math.hypot(desk.x - house.x, desk.z - house.z) > desk.radius + house.radius);

    const shiftSeconds = career.shiftEndSeconds - career.shiftStartSeconds;
    const blocks = (shiftSeconds / step.blockSimSeconds) * 7;
    const expectedWages = blocks * step.marks;
    const paid = wages(state);
    assert.equal(state.clockSimSeconds, WEEK_SIM_SECONDS);
    assert.equal(WEEK_SIM_SECONDS, 7 * DAY_SIM_SECONDS);
    assert.equal(paid.reduce((sum, entry) => sum + entry.marks, 0), expectedWages);
    assert.ok(paid.every((entry) => entry.placeId === 'harbor-desk' && entry.stepId === step.id));
    assert.ok(paid.every((entry) => entry.characterId === 'mira-ellison'));

    const rent = state.ledger.filter((entry) => entry.kind === 'rent');
    assert.equal(rent.length, 1);
    assert.equal(rent[0]?.kind, 'rent');
    if (rent[0]?.kind === 'rent') {
      assert.equal(rent[0].marks, ELLISON_WEEKLY_RENT);
      assert.equal(rent[0].unpaid, 0);
      assert.equal(rent[0].at, WEEK_SIM_SECONDS);
      assert.equal(rent[0].residencePlaceId, 'cinder-lane-house');
    }

    assert.equal(ellison.marks, ELLISON_STARTING_MARKS + expectedWages - ELLISON_WEEKLY_RENT);
    assert.equal(ellison.arrears, 0);
    assert.equal(ellison.residencePlaceId, 'cinder-lane-house');
    assert.equal(state.ledger.some((entry) => entry.kind === 'move'), false);
    assert.equal(ellison.envelopes.shelter, 8);
    assert.equal(ellison.envelopes.provisions, 124);
    assert.equal(ellison.envelopes.leisure, 64);
    assert.equal(ellison.marks, 196);

    const saved = JSON.parse(JSON.stringify(state)) as EconomyState;
    assert.equal(saved.schemaVersion, 1);
    assert.equal(saved.households[0]?.marks, ellison.marks);
    assert.equal(saved.city.places.find((place) => place.id === 'harbor-desk')?.x, desk.x);

    const atHome = openActions(state, 'mira-ellison', home);
    assert.ok(!atHome.includes('lay-a-table'));
    const blocked = trySpend(state, 'mira-ellison', 'lay-a-table', home);
    assert.equal(blocked.accepted, false);
    if (!blocked.accepted) assert.equal(blocked.reason, 'purse');
    assert.equal(blocked.state, state);
    assert.equal(household(blocked.state).marks, ellison.marks);
    assert.equal(
      blocked.state.ledger.some((entry) => entry.kind === 'spend' && entry.actionId === 'lay-a-table'),
      false,
    );

    assert.equal(blockAway(state, market), 'away');
    const atMarket = openActions(state, 'mira-ellison', market);
    assert.ok(atMarket.includes('buy-bread'));
    assert.ok(atMarket.includes('stock-staples'));
    assert.ok(atMarket.includes('fill-the-pantry'));
    assert.ok(!atMarket.includes('ride-the-loop'));
    const loop = trySpend(state, 'mira-ellison', 'ride-the-loop', market);
    assert.equal(loop.accepted, false);
    if (!loop.accepted) assert.equal(loop.reason, 'budget');

    const beforePantry = openActions(state, 'jonah-ellison', market);
    assert.ok(beforePantry.includes('stock-staples'));
    const pantry = trySpend(state, 'mira-ellison', 'fill-the-pantry', market);
    assert.equal(pantry.accepted, true);
    if (pantry.accepted) {
      const after = household(pantry.state);
      assert.equal(after.marks, ellison.marks - 100);
      assert.equal(after.envelopes.provisions, 24);
      const jonah = openActions(pantry.state, 'jonah-ellison', market);
      assert.ok(!jonah.includes('stock-staples'));
      assert.ok(jonah.includes('buy-bread'));
      const staples = trySpend(pantry.state, 'jonah-ellison', 'stock-staples', market);
      assert.equal(staples.accepted, false);
      if (!staples.accepted) assert.equal(staples.reason, 'budget');
      assert.equal(household(staples.state).marks, after.marks);
    }
  });

  it('moves the household to a cheaper city home when rent goes unpaid', () => {
    const state = liveWeek(false);
    const ellison = household(state);
    assert.equal(wages(state).length, 0);
    assert.equal(ellison.marks, 0);
    assert.equal(ellison.arrears, ELLISON_WEEKLY_RENT - ELLISON_STARTING_MARKS);
    assert.equal(ellison.residencePlaceId, 'briar-room');
    assert.equal(ellison.weeklyRentMarks, BRIAR_RENT);
    const rent = state.ledger.filter((entry) => entry.kind === 'rent');
    assert.equal(rent.length, 1);
    if (rent[0]?.kind === 'rent') {
      assert.equal(rent[0].marks, ELLISON_STARTING_MARKS);
      assert.equal(rent[0].unpaid, ELLISON_WEEKLY_RENT - ELLISON_STARTING_MARKS);
      assert.equal(rent[0].residencePlaceId, 'cinder-lane-house');
    }
    const move = state.ledger.find((entry) => entry.kind === 'move');
    assert.equal(move?.kind, 'move');
    if (move?.kind === 'move') {
      assert.equal(move.fromPlaceId, 'cinder-lane-house');
      assert.equal(move.toPlaceId, 'briar-room');
      assert.equal(move.cause, 'arrears');
      assert.equal(move.marks, 0);
    }
    const briar = placeById(state.city, 'briar-room');
    const lane = placeById(state.city, 'cinder-lane-house');
    assert.ok(briar && lane);
    assert.ok(Math.hypot(briar.x - lane.x, briar.z - lane.z) > briar.radius + lane.radius);
    assert.equal(state.leases.find((lease) => lease.placeId === 'briar-room')?.occupantHouseholdId, 'ellison');
    assert.equal(state.leases.find((lease) => lease.placeId === 'cinder-lane-house')?.occupantHouseholdId, null);
    const market = at('kiln-market', state);
    const bread = trySpend(state, 'mira-ellison', 'buy-bread', market);
    assert.equal(bread.accepted, false);
    if (!bread.accepted) assert.equal(bread.reason, 'purse');
    const loop = trySpend(state, 'mira-ellison', 'ride-the-loop', market);
    assert.equal(loop.accepted, false);
    if (!loop.accepted) assert.equal(loop.reason, 'arrears');
  });
});

function blockAway(state: EconomyState, market: Point): string | undefined {
  const bread = trySpend(state, 'mira-ellison', 'buy-bread', { x: market.x + 1000, z: market.z });
  return bread.accepted ? undefined : bread.reason;
}
