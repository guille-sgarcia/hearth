import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import {
  advance,
  BRIAR_RENT,
  buildHousehold,
  cityHourlyWage,
  createEconomy,
  DAY_SIM_SECONDS,
  ellisonHousehold,
  ELLISON_STARTING_MARKS,
  ELLISON_WEEKLY_RENT,
  hourlyMarks,
  HOUR_SIM_SECONDS,
  keelHousehold,
  placeById,
  quotedPrice,
  trySpend,
  WEEK_SIM_SECONDS,
} from '../../src/economy/index.ts';
import type { CareerStep, EconomyState, Household } from '../../src/economy/index.ts';

const BUYER_MARKS = 2000;

function household(state: EconomyState, id: string): Household {
  const found = state.households.find((item) => item.id === id);
  assert.ok(found);
  return found;
}

function stallOf(state: EconomyState) {
  const stall = state.stalls.find((item) => item.id === 'ellison-stall');
  assert.ok(stall);
  return stall;
}

function buyerHousehold(): Household {
  return buildHousehold({
    id: 'buyer',
    residencePlaceId: 'briar-room',
    memberIds: ['ada-vell'],
    marks: BUYER_MARKS,
    weeklyRentMarks: BRIAR_RENT,
    budgetShares: { shelter: 0, provisions: 100, leisure: 0 },
    employments: [],
  });
}

function world(): EconomyState {
  return createEconomy({
    households: [ellisonHousehold(), keelHousehold(), buyerHousehold()],
  });
}

function meanOf(steps: CareerStep[]): number {
  const rates = steps.map((step) => hourlyMarks(step));
  return Math.floor(rates.reduce((sum, rate) => sum + rate, 0) / rates.length);
}

/** Stand Bram on the stall for `shifts` full shifts. Nights are empty. */
function workStallShifts(state: EconomyState, shifts: number): EconomyState {
  const career = state.careers.find((item) => item.id === 'stall-keeper');
  const place = placeById(state.city, 'ellison-stall');
  assert.ok(career && place);
  const atStall = { characterId: 'bram-keel', x: place.x, z: place.z };
  let next = state;
  let left = shifts * (career.shiftEndSeconds - career.shiftStartSeconds);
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
    next = advance(next, [atStall], slice);
    left -= slice;
  }
  return next;
}

function sellBroth(state: EconomyState, sales: number): EconomyState {
  const place = placeById(state.city, 'ellison-stall');
  assert.ok(place);
  let next = state;
  for (let sold = 0; sold < sales; sold += 1) {
    const result = trySpend(next, 'ada-vell', 'stall-broth', { x: place.x, z: place.z });
    assert.equal(result.accepted, true);
    next = result.state;
  }
  return next;
}

function finishWeek(state: EconomyState): EconomyState {
  const rest = WEEK_SIM_SECONDS - state.clockSimSeconds;
  assert.ok(rest > 0);
  const next = advance(state, [], rest);
  assert.equal(next.clockSimSeconds, WEEK_SIM_SECONDS);
  return next;
}

describe('player-owned stall', () => {
  it('pays the hired keeper from a profitable week of takings', () => {
    const start = world();
    const broth = start.actions.find((action) => action.id === 'stall-broth');
    const tea = start.actions.find((action) => action.id === 'wharf-tea');
    const keeper = start.careers.find((item) => item.id === 'stall-keeper')?.steps[0];
    const runner = start.careers.find((item) => item.id === 'harbor-clerk')?.steps[0];
    const apprentice = start.careers.find((item) => item.id === 'print-shop')?.steps[0];
    assert.ok(broth && tea && keeper && runner && apprentice);
    const owned = stallOf(start);
    assert.equal(owned.ownerHouseholdId, 'ellison');
    assert.equal(owned.clerkId, 'bram-keel');
    assert.equal(owned.open, true);
    assert.equal(owned.purse, 0);
    assert.equal(household(start, 'keel').employments.length, 0);

    const price = quotedPrice(start, broth);
    assert.equal(price, cityHourlyWage(start));
    assert.equal(price, meanOf([runner, apprentice, keeper]));
    assert.notEqual(price, broth.cost);
    assert.equal(quotedPrice(start, tea), price);

    const shiftHours = 8;
    const payroll = hourlyMarks(keeper) * shiftHours * 7;
    const sales = Math.floor(payroll / price) + 1;
    const revenue = sales * price;
    assert.ok(revenue > payroll);
    assert.ok(household(start, 'buyer').marks >= revenue + BRIAR_RENT);

    let state = workStallShifts(start, 7);
    assert.equal(stallOf(state).workedSimSeconds, shiftHours * 7 * HOUR_SIM_SECONDS);
    assert.equal(stallOf(state).open, true);
    state = sellBroth(state, sales);
    assert.equal(stallOf(state).purse, revenue);
    assert.equal(household(state, 'buyer').marks, BUYER_MARKS - revenue);
    assert.equal(household(state, 'ellison').marks, ELLISON_STARTING_MARKS);

    state = finishWeek(state);
    const stall = stallOf(state);
    assert.equal(stall.open, true);
    assert.equal(stall.purse, revenue - payroll);
    assert.ok(stall.purse > 0);
    assert.equal(household(state, 'keel').marks, payroll);
    assert.equal(household(state, 'ellison').marks, 0);
    assert.equal(household(state, 'ellison').arrears, ELLISON_WEEKLY_RENT - ELLISON_STARTING_MARKS);
    assert.equal(household(state, 'ellison').residencePlaceId, 'cinder-lane-house');
    assert.equal(household(state, 'keel').residencePlaceId, 'wharf-cot');
    assert.equal(quotedPrice(state, broth), cityHourlyWage(state));

    const payrolls = state.ledger.filter((entry) => entry.kind === 'payroll');
    assert.equal(payrolls.length, 1);
    const paid = payrolls[0];
    assert.ok(paid && paid.kind === 'payroll');
    assert.equal(paid.marks, payroll);
    assert.equal(paid.clerkId, 'bram-keel');
    assert.equal(paid.householdId, 'keel');
    assert.equal(paid.ownerHouseholdId, 'ellison');
    assert.equal(paid.placeId, 'ellison-stall');
    assert.equal(
      state.ledger.some((entry) => entry.kind === 'wage' && entry.characterId === 'bram-keel'),
      false,
    );
    assert.equal(
      state.ledger.some((entry) => entry.kind === 'close'),
      false,
    );
  });

  it('closes the stall when a week of wages is more than the purse', () => {
    const start = world();
    const broth = start.actions.find((action) => action.id === 'stall-broth');
    const tea = start.actions.find((action) => action.id === 'wharf-tea');
    const keeper = start.careers.find((item) => item.id === 'stall-keeper')?.steps[0];
    const runner = start.careers.find((item) => item.id === 'harbor-clerk')?.steps[0];
    const apprentice = start.careers.find((item) => item.id === 'print-shop')?.steps[0];
    assert.ok(broth && tea && keeper && runner && apprentice);

    const price = quotedPrice(start, broth);
    const payroll = hourlyMarks(keeper) * 8 * 7;
    assert.ok(payroll > 0);
    assert.ok(price > 0);

    let state = workStallShifts(start, 7);
    assert.equal(stallOf(state).purse, 0);
    state = finishWeek(state);

    const closed = stallOf(state);
    assert.equal(closed.open, false);
    assert.equal(closed.purse, 0);
    assert.equal(closed.clerkId, 'bram-keel');
    assert.equal(household(state, 'keel').marks, 0);
    assert.equal(household(state, 'ellison').marks, 0);
    assert.equal(household(state, 'ellison').residencePlaceId, 'cinder-lane-house');
    assert.equal(cityHourlyWage(state), meanOf([runner, apprentice]));
    assert.equal(quotedPrice(state, tea), cityHourlyWage(state));
    assert.equal(quotedPrice(state, broth), cityHourlyWage(state));
    assert.ok(quotedPrice(state, tea) !== price);

    const closings = state.ledger.filter((entry) => entry.kind === 'close');
    assert.equal(closings.length, 1);
    const closing = closings[0];
    assert.ok(closing && closing.kind === 'close');
    assert.equal(closing.owed, payroll);
    assert.equal(closing.purse, 0);
    assert.equal(closing.stallId, 'ellison-stall');
    assert.equal(
      state.ledger.some((entry) => entry.kind === 'payroll'),
      false,
    );

    const place = placeById(state.city, 'ellison-stall');
    assert.ok(place);
    const refused = trySpend(state, 'ada-vell', 'stall-broth', { x: place.x, z: place.z });
    assert.equal(refused.accepted, false);
    if (!refused.accepted) assert.equal(refused.reason, 'closed');
    assert.equal(refused.state, state);
    assert.equal(household(refused.state, 'buyer').marks, BUYER_MARKS - BRIAR_RENT);
  });
});

/** Marks in every household purse and every stall purse. */
function heldMarks(state: EconomyState): number {
  return (
    state.households.reduce((sum, item) => sum + item.marks, 0) + state.stalls.reduce((sum, item) => sum + item.purse, 0)
  );
}

/** Marks that came into or left the city's purses, from the ledger. Stall takings stay inside. */
function ledgerFlow(state: EconomyState): number {
  const stallPlaces = new Set(state.stalls.map((stall) => stall.placeId));
  let flow = 0;
  for (const entry of state.ledger) {
    if (entry.kind === 'wage') flow += entry.marks;
    else if (entry.kind === 'rent' || entry.kind === 'move') flow -= entry.marks;
    else if (entry.kind === 'spend' && !stallPlaces.has(entry.placeId)) flow -= entry.marks;
  }
  return flow;
}

describe('a stall short of payroll', () => {
  it('pays the keeper what the purse holds, closes, and reopens once its owner can fund it', () => {
    const rich = ellisonHousehold();
    const richMarks = 5000;
    const start = createEconomy({
      households: [
        buildHousehold({ ...rich, marks: richMarks }),
        keelHousehold(),
        buyerHousehold(),
      ],
    });
    const initial = heldMarks(start);
    const broth = start.actions.find((action) => action.id === 'stall-broth');
    const keeper = start.careers.find((item) => item.id === 'stall-keeper')?.steps[0];
    assert.ok(broth && keeper);
    const price = quotedPrice(start, broth);
    const payroll = hourlyMarks(keeper) * 8 * 7;
    const sales = Math.max(1, Math.floor(payroll / price / 2));
    const revenue = sales * price;
    assert.ok(revenue < payroll);

    let state = workStallShifts(start, 7);
    state = sellBroth(state, sales);
    assert.equal(heldMarks(state), initial + ledgerFlow(state));
    state = finishWeek(state);

    const closed = stallOf(state);
    assert.equal(closed.open, false);
    assert.equal(closed.purse, 0);
    // The keeper gets every mark the purse held, not nothing.
    assert.equal(household(state, 'keel').marks, revenue);
    const closing = state.ledger.find((entry) => entry.kind === 'close');
    assert.ok(closing && closing.kind === 'close');
    assert.equal(closing.purse, revenue);
    assert.equal(closing.unpaid, payroll - revenue);
    assert.equal(heldMarks(state), initial + ledgerFlow(state));

    // The next morning the owners, who can still cover rent, stake a shift and it opens again.
    state = advance(state, [], DAY_SIM_SECONDS);
    const reopened = stallOf(state);
    assert.equal(reopened.open, true);
    assert.ok(reopened.purse > 0);
    const reopen = state.ledger.find((entry) => entry.kind === 'reopen');
    assert.ok(reopen && reopen.kind === 'reopen');
    assert.equal(reopen.householdId, 'ellison');
    assert.equal(reopen.marks, reopened.purse);
    assert.equal(heldMarks(state), initial + ledgerFlow(state));

    const place = placeById(state.city, 'ellison-stall');
    assert.ok(place);
    assert.equal(trySpend(state, 'ada-vell', 'stall-broth', { x: place.x, z: place.z }).accepted, true);
  });

  it('stays shut while its owner cannot fund it', () => {
    let state = finishWeek(workStallShifts(world(), 7));
    assert.equal(stallOf(state).open, false);
    const before = heldMarks(state) - ledgerFlow(state);
    state = advance(state, [], DAY_SIM_SECONDS * 3);
    assert.equal(stallOf(state).open, false);
    assert.equal(state.ledger.some((entry) => entry.kind === 'reopen'), false);
    assert.equal(heldMarks(state) - ledgerFlow(state), before);
  });
});
