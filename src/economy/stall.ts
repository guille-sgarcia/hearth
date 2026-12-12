import { addEnvelopes, allocate, assertFunds, drawMarks } from './money.ts';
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

function payClerk(state: EconomyState, stall: Stall, marks: number, at: number): EconomyState {
  if (marks <= 0) return state;
  const household = state.households.find((item) => item.memberIds.includes(stall.clerkId));
  if (!household) throw new Error(`stall ${stall.id} clerk has no household`);
  const paid: Household = {
    ...household,
    marks: household.marks + marks,
    envelopes: addEnvelopes(household.envelopes, allocate(marks, household.budgetShares)),
  };
  assertFunds(paid);
  return {
    ...state,
    households: state.households.map((item) => (item.id === household.id ? paid : item)),
    ledger: state.ledger.concat({
      kind: 'payroll',
      at,
      stallId: stall.id,
      ownerHouseholdId: stall.ownerHouseholdId,
      clerkId: stall.clerkId,
      householdId: household.id,
      placeId: stall.placeId,
      marks,
    }),
  };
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
    // The clerk takes everything the purse holds as part pay; the rest of the wage is written
    // down as unpaid. The stall shuts until its owner can stake it again (`reopenStalls`).
    const paid = payClerk(state, stall, stall.purse, at);
    const closed: Stall = {
      ...stall,
      open: false,
      purse: 0,
      workedSimSeconds: stall.workedSimSeconds - hours * HOUR_SIM_SECONDS,
    };
    return {
      ...paid,
      stalls: paid.stalls.map((item) => (item.id === stallId ? closed : item)),
      ledger: paid.ledger.concat({
        kind: 'close',
        at,
        stallId,
        owed,
        purse: stall.purse,
        unpaid: owed - stall.purse,
      }),
    };
  }

  const paid = payClerk(state, stall, owed, at);
  const settled: Stall = {
    ...stall,
    purse: stall.purse - owed,
    workedSimSeconds: stall.workedSimSeconds - hours * HOUR_SIM_SECONDS,
  };
  return { ...paid, stalls: paid.stalls.map((item) => (item.id === stallId ? settled : item)) };
}

/** Pay each open stall's clerk from its takings. A short purse pays what it holds and closes the stall. */
export function settleStallPayroll(state: EconomyState, at: number): EconomyState {
  let next = state;
  for (const stall of state.stalls) {
    next = settleOne(next, stall.id, at);
  }
  return next;
}

/** Marks a closed stall needs in its purse to open again: one full shift of its clerk's wage. */
export function stallStake(state: EconomyState, stall: Stall): number {
  const career = state.careers.find((item) => item.id === stall.careerId);
  const step = career?.steps[stall.stepIndex];
  if (!career || !step) return 0;
  const shiftHours = Math.max(0, Math.floor((career.shiftEndSeconds - career.shiftStartSeconds) / HOUR_SIM_SECONDS));
  return shiftHours * hourlyMarks(step);
}

/**
 * Open a closed stall again when its owner can stake a shift's wage and still cover the week's
 * rent with nothing owing. The stake moves from the owner's purse into the stall's, so no money is
 * made or lost. Returns the same state when the stall stays shut.
 */
export function reopenStall(state: EconomyState, stallId: string, at: number): EconomyState {
  const stall = state.stalls.find((item) => item.id === stallId);
  if (!stall || stall.open) return state;
  const owner = state.households.find((item) => item.id === stall.ownerHouseholdId);
  if (!owner || owner.arrears > 0) return state;
  const stake = Math.max(0, stallStake(state, stall) - stall.purse);
  if (owner.marks - stake < owner.weeklyRentMarks) return state;
  const drawn = drawMarks(owner, stake);
  if (drawn.unpaid > 0) return state;
  const opened: Stall = { ...stall, open: true, purse: stall.purse + drawn.paid };
  return {
    ...state,
    stalls: state.stalls.map((item) => (item.id === stallId ? opened : item)),
    households: state.households.map((item) => (item.id === owner.id ? drawn.household : item)),
    ledger: state.ledger.concat({ kind: 'reopen', at, stallId, householdId: owner.id, marks: drawn.paid }),
  };
}

/** Each morning, a closed stall whose owner can fund it opens again. */
export function reopenStalls(state: EconomyState, at: number): EconomyState {
  let next = state;
  for (const stall of state.stalls) {
    if (!stall.open) next = reopenStall(next, stall.id, at);
  }
  return next;
}
