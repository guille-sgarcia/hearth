import { addEnvelopes, allocate, assertFunds } from './money.ts';
import { isInsidePlace, placeById } from './places.ts';
import { hourlyMarks } from './prices.ts';
import { HOUR_SIM_SECONDS, shiftSecondsInInterval } from './time.ts';
import type { EconomyState, Household, Presence, Stall } from './types.ts';

/** Shift time the hired clerk actually stood an open stall. */
export function accrueStallWork(
  state: EconomyState,
  presences: readonly Presence[],
  from: number,
  to: number,
): EconomyState {
  const present = new Map(presences.map((presence) => [presence.characterId, presence]));
  let changed = false;
  const stalls = state.stalls.map((stall) => {
    if (!stall.open) return stall;
    const career = state.careers.find((item) => item.id === stall.careerId);
    const place = placeById(state.city, stall.placeId);
    const where = present.get(stall.clerkId);
    if (!career || !place || !where || !isInsidePlace(place, where)) return stall;
    const seconds = shiftSecondsInInterval(from, to, career.shiftStartSeconds, career.shiftEndSeconds);
    if (seconds <= 0) return stall;
    changed = true;
    return { ...stall, workedSimSeconds: stall.workedSimSeconds + seconds };
  });
  if (!changed) return state;
  return { ...state, stalls };
}

function settleOne(state: EconomyState, stallId: string, at: number): EconomyState {
  const stall = state.stalls.find((item) => item.id === stallId);
  if (!stall || !stall.open) return state;
  const career = state.careers.find((item) => item.id === stall.careerId);
  const step = career?.steps[stall.stepIndex];
  if (!step) return state;
  const hourly = hourlyMarks(step);
  const hours = Math.floor(stall.workedSimSeconds / HOUR_SIM_SECONDS);
  if (hours <= 0 || hourly <= 0) return state;
  const owed = hours * hourly;
  if (stall.purse < owed) {
    const closed: Stall = { ...stall, open: false };
    return {
      ...state,
      stalls: state.stalls.map((item) => (item.id === stallId ? closed : item)),
      ledger: state.ledger.concat({
        kind: 'close',
        at,
        stallId,
        owed,
        purse: stall.purse,
      }),
    };
  }

  const household = state.households.find((item) => item.memberIds.includes(stall.clerkId));
  if (!household) throw new Error(`stall ${stallId} clerk has no household`);
  const paid: Household = {
    ...household,
    marks: household.marks + owed,
    envelopes: addEnvelopes(household.envelopes, allocate(owed, household.budgetShares)),
  };
  assertFunds(paid);
  const settled: Stall = {
    ...stall,
    purse: stall.purse - owed,
    workedSimSeconds: stall.workedSimSeconds - hours * HOUR_SIM_SECONDS,
  };
  return {
    ...state,
    stalls: state.stalls.map((item) => (item.id === stallId ? settled : item)),
    households: state.households.map((item) => (item.id === household.id ? paid : item)),
    ledger: state.ledger.concat({
      kind: 'payroll',
      at,
      stallId,
      ownerHouseholdId: stall.ownerHouseholdId,
      clerkId: stall.clerkId,
      householdId: household.id,
      placeId: stall.placeId,
      marks: owed,
    }),
  };
}

/** Pay each open stall's clerk from its takings. A short purse closes the stall. */
export function settleStallPayroll(state: EconomyState, at: number): EconomyState {
  let next = state;
  for (const stall of state.stalls) {
    next = settleOne(next, stall.id, at);
  }
  return next;
}
