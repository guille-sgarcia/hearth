import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import {
  advance,
  cityHourlyWage,
  createEconomy,
  hourlyMarks,
  DAY_SIM_SECONDS,
  HIGH_GABLE_RENT,
  homeOf,
  HOUR_SIM_SECONDS,
  openHomes,
  placeById,
  quotedPrice,
  tryMoveHome,
  trySpend,
  weeklyJobIncome,
} from '../../src/economy/index.ts';
import type { EconomyState, LedgerEntry } from '../../src/economy/index.ts';

function ellison(state: EconomyState) {
  const found = state.households.find((item) => item.id === 'ellison');
  assert.ok(found);
  return found;
}

function miraJob(state: EconomyState) {
  const job = ellison(state).employments.find((item) => item.characterId === 'mira-ellison');
  assert.ok(job);
  return job;
}

function wages(state: EconomyState): Extract<LedgerEntry, { kind: 'wage' }>[] {
  return state.ledger.filter(
    (entry): entry is Extract<LedgerEntry, { kind: 'wage' }> =>
      entry.kind === 'wage' && entry.characterId === 'mira-ellison',
  );
}

/** Stand Mira on the harbor desk for `hours` of shift time, and nowhere during the gaps. */
function workHarborHours(state: EconomyState, hours: number): EconomyState {
  const career = state.careers.find((item) => item.id === 'harbor-clerk');
  const desk = placeById(state.city, 'harbor-desk');
  assert.ok(career && desk);
  const atDesk = { characterId: 'mira-ellison', x: desk.x, z: desk.z };
  let next = state;
  let left = hours * HOUR_SIM_SECONDS;
  while (left > 0) {
    const day = Math.floor(next.clockSimSeconds / DAY_SIM_SECONDS) * DAY_SIM_SECONDS;
    const into = next.clockSimSeconds - day;
    if (into < career.shiftStartSeconds) {
      next = advance(next, [], career.shiftStartSeconds - into);
      continue;
    }
    if (into >= career.shiftEndSeconds) {
      next = advance(next, [], DAY_SIM_SECONDS - into);
      continue;
    }
    const slice = Math.min(career.shiftEndSeconds - into, left);
    next = advance(next, [atDesk], slice);
    left -= slice;
  }
  return next;
}

describe('harbor ladder and stall prices', () => {
  it('promotes up the ladder, reprices the stall from the new wage, and still allows a move', () => {
    const start = createEconomy();
    const harbor = start.careers.find((item) => item.id === 'harbor-clerk');
    const runner = harbor?.steps[0];
    const clerk = harbor?.steps[1];
    const officer = harbor?.steps[2];
    const tea = start.actions.find((action) => action.id === 'wharf-tea');
    const glass = start.actions.find((action) => action.id === 'tide-glass');
    const bread = start.actions.find((action) => action.id === 'buy-bread');
    assert.ok(harbor && runner && clerk && officer && tea && glass && bread);
    const press = start.careers.find((item) => item.id === 'print-shop');
    const apprentice = press?.steps[0];
    const keeper = start.careers.find((item) => item.id === 'stall-keeper')?.steps[0];
    const shiftHours = (harbor.shiftEndSeconds - harbor.shiftStartSeconds) / HOUR_SIM_SECONDS;
    assert.ok(apprentice);
    assert.ok(keeper);
    assert.ok((runner.blocksToPromote ?? 0) > shiftHours * 7);
    assert.ok(clerk.marks > runner.marks);
    assert.ok(officer.marks > clerk.marks);
    assert.equal(bread.wageHours, undefined);
    assert.equal(quotedPrice(start, bread), bread.cost);
    assert.equal(tea.wageHours, 1);
    assert.equal(glass.wageHours, 1);
    assert.equal(tea.shopPlaceId, 'harbor-stall');
    assert.equal(glass.shopPlaceId, 'harbor-stall');

    const openingWage = cityHourlyWage(start);
    assert.equal(
      openingWage,
      Math.floor((hourlyMarks(runner) + hourlyMarks(apprentice) + hourlyMarks(keeper)) / 3),
    );
    assert.equal(quotedPrice(start, tea), openingWage);
    assert.equal(quotedPrice(start, glass), openingWage);
    assert.notEqual(quotedPrice(start, tea), tea.cost);
    assert.ok(!openHomes(start, 'ellison').includes('high-gable'));
    assert.ok(weeklyJobIncome(start, ellison(start)) < HIGH_GABLE_RENT);

    const rung = runner.blocksToPromote;
    assert.ok(rung);
    let state = workHarborHours(start, rung);
    assert.equal(miraJob(state).stepIndex, 1);
    assert.equal(wages(state).length, rung);
    assert.ok(wages(state).every((entry) => entry.stepId === runner.id && entry.marks === runner.marks));
    const clerkWage = cityHourlyWage(state);
    assert.ok(clerkWage > openingWage);
    assert.equal(quotedPrice(state, tea), clerkWage * (tea.wageHours ?? 1));
    assert.equal(ellison(state).residencePlaceId, 'cinder-lane-house');

    const second = clerk.blocksToPromote;
    assert.ok(second);
    state = workHarborHours(state, second);
    assert.equal(miraJob(state).stepIndex, 2);
    const paid = wages(state);
    assert.equal(paid.length, rung + second);
    assert.ok(paid.slice(rung).every((entry) => entry.stepId === clerk.id && entry.marks === clerk.marks));
    const officerWage = cityHourlyWage(state);
    assert.ok(officerWage > clerkWage);
    assert.equal(quotedPrice(state, tea), officerWage);
    assert.equal(quotedPrice(state, glass), officerWage);

    state = workHarborHours(state, 1);
    const last = wages(state).at(-1);
    assert.ok(last);
    assert.equal(last.stepId, officer.id);
    assert.equal(last.marks, officer.marks);
    assert.equal(miraJob(state).stepIndex, 2);
    assert.ok(weeklyJobIncome(state, ellison(state)) >= HIGH_GABLE_RENT);
    assert.ok(openHomes(state, 'ellison').includes('high-gable'));

    const rents = state.ledger.filter((entry) => entry.kind === 'rent');
    assert.ok(rents.length >= 1);
    assert.ok(rents.every((entry) => entry.kind === 'rent' && entry.unpaid === 0 && entry.residencePlaceId === 'cinder-lane-house'));
    assert.equal(state.ledger.some((entry) => entry.kind === 'move'), false);
    assert.equal(ellison(state).residencePlaceId, 'cinder-lane-house');

    const stall = placeById(state.city, 'harbor-stall');
    assert.ok(stall);
    const price = quotedPrice(state, tea);
    const before = ellison(state).marks;
    const bought = trySpend(state, 'mira-ellison', 'wharf-tea', { x: stall.x, z: stall.z });
    assert.equal(bought.accepted, true);
    if (bought.accepted) {
      state = bought.state;
      assert.equal(ellison(state).marks, before - price);
      const spend = state.ledger.filter((entry) => entry.kind === 'spend');
      assert.equal(spend.at(-1)?.kind, 'spend');
      if (spend.at(-1)?.kind === 'spend') {
        assert.equal(spend.at(-1)?.marks, price);
        assert.equal(spend.at(-1)?.placeId, 'harbor-stall');
      }
      assert.equal(quotedPrice(state, tea), price);
    }

    const moved = tryMoveHome(state, 'ellison', 'high-gable');
    assert.equal(moved.accepted, true);
    if (moved.accepted) {
      const home = homeOf(moved.state, 'mira-ellison');
      const gable = placeById(moved.state.city, 'high-gable');
      const lane = placeById(moved.state.city, 'cinder-lane-house');
      assert.ok(home && gable && lane);
      assert.equal(home.id, 'high-gable');
      assert.equal(home.x, gable.x);
      assert.equal(home.z, gable.z);
      assert.ok(Math.hypot(gable.x - lane.x, gable.z - lane.z) > gable.radius + lane.radius);
      assert.equal(ellison(moved.state).weeklyRentMarks, HIGH_GABLE_RENT);
      assert.equal(moved.state.leases.find((lease) => lease.placeId === 'high-gable')?.occupantHouseholdId, 'ellison');
      assert.equal(moved.state.leases.find((lease) => lease.placeId === 'cinder-lane-house')?.occupantHouseholdId, null);
      const move = moved.state.ledger.filter((entry) => entry.kind === 'move');
      assert.equal(move.length, 1);
      if (move[0]?.kind === 'move') {
        assert.equal(move[0].cause, 'choice');
        assert.equal(move[0].fromPlaceId, 'cinder-lane-house');
        assert.equal(move[0].toPlaceId, 'high-gable');
      }
    }
  });
});
