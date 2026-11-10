import { MOVE_COST_MARKS, RENT_LOAD_LIMIT_PERCENT } from './catalog.ts';
import { drawMarks } from './money.ts';
import { placeById } from './places.ts';
import { DAY_SIM_SECONDS } from './time.ts';
import type {
  CityPlace,
  EconomyState,
  Household,
  Marks,
  MoveCause,
  MoveResult,
  ResidenceLease,
} from './types.ts';

export function householdOf(state: EconomyState, characterId: string): Household | undefined {
  return state.households.find((household) => household.memberIds.includes(characterId));
}

export function homeOf(state: EconomyState, characterId: string): CityPlace | undefined {
  const household = householdOf(state, characterId);
  if (!household) return undefined;
  return placeById(state.city, household.residencePlaceId);
}

/** Marks the household's jobs would pay for a full shift on every day of the rent period. */
export function weeklyJobIncome(state: EconomyState, household: Household): Marks {
  const days = state.rentPeriodSimSeconds / DAY_SIM_SECONDS;
  if (!Number.isInteger(days) || days <= 0) {
    throw new Error('rent period must cover a whole number of days');
  }
  let total = 0;
  for (const job of household.employments) {
    const career = state.careers.find((item) => item.id === job.careerId);
    const step = career?.steps[job.stepIndex];
    if (!career || !step) continue;
    const shift = career.shiftEndSeconds - career.shiftStartSeconds;
    const blocks = Math.floor(shift / step.blockSimSeconds);
    total += blocks * step.marks * days;
  }
  return total;
}

/** Nonessential goods close when the lease eats too much of what the jobs pay. */
export function rentBlocksPurchase(state: EconomyState, household: Household): boolean {
  if (household.weeklyRentMarks <= 0) return false;
  const income = weeklyJobIncome(state, household);
  if (income <= 0) return true;
  return household.weeklyRentMarks * 100 > income * RENT_LOAD_LIMIT_PERCENT;
}

function requireHousehold(state: EconomyState, householdId: string): Household | undefined {
  return state.households.find((household) => household.id === householdId);
}

function commitMove(
  state: EconomyState,
  household: Household,
  placeId: string,
  at: number,
  cause: MoveCause,
  cost: Marks,
): EconomyState {
  const destination = state.leases.find((lease) => lease.placeId === placeId);
  if (!destination) throw new Error(`no lease for ${placeId}`);
  const leases: ResidenceLease[] = state.leases.map((lease) => {
    if (lease.placeId === household.residencePlaceId) return { ...lease, occupantHouseholdId: null };
    if (lease.placeId === placeId) return { ...lease, occupantHouseholdId: household.id };
    return lease;
  });
  let nextHousehold: Household = {
    ...household,
    residencePlaceId: placeId,
    weeklyRentMarks: destination.weeklyRentMarks,
  };
  if (cost > 0) {
    const drawn = drawMarks(nextHousehold, cost);
    if (drawn.unpaid > 0) throw new Error(`household ${household.id} cannot pay the move`);
    nextHousehold = drawn.household;
  }
  return {
    ...state,
    leases,
    households: state.households.map((item) => (item.id === household.id ? nextHousehold : item)),
    ledger: state.ledger.concat({
      kind: 'move',
      at,
      householdId: household.id,
      fromPlaceId: household.residencePlaceId,
      toPlaceId: placeId,
      weeklyRentMarks: destination.weeklyRentMarks,
      marks: cost,
      cause,
    }),
  };
}

/**
 * Leave a home the jobs can no longer carry, or a home the purse just failed to pay.
 * The next home is the dearest vacant place that is cheaper than the old one and
 * still within job income. Coordinates change; nobody loads a new lot.
 */
export function settleHousing(
  state: EconomyState,
  householdId: string,
  at: number,
  cause: 'arrears' | 'job',
): EconomyState {
  const household = requireHousehold(state, householdId);
  if (!household) return state;
  const income = weeklyJobIncome(state, household);
  if (cause === 'job' && household.weeklyRentMarks <= income) return state;

  const candidates = state.leases.filter(
    (lease) =>
      lease.occupantHouseholdId === null &&
      lease.weeklyRentMarks < household.weeklyRentMarks &&
      lease.weeklyRentMarks <= income,
  );
  candidates.sort(
    (left, right) => right.weeklyRentMarks - left.weeklyRentMarks || left.placeId.localeCompare(right.placeId),
  );
  const chosen = candidates[0];
  if (!chosen) return state;
  return commitMove(state, household, chosen.placeId, at, cause, 0);
}

/** Drop a job. If the remaining wages cannot carry the lease, the household moves the same hour. */
export function releaseJob(state: EconomyState, characterId: string): EconomyState {
  const household = householdOf(state, characterId);
  if (!household) throw new Error(`no household for ${characterId}`);
  if (!household.employments.some((job) => job.characterId === characterId)) {
    throw new Error(`${characterId} does not hold a job`);
  }
  const nextHousehold: Household = {
    ...household,
    employments: household.employments.filter((job) => job.characterId !== characterId),
  };
  const stripped: EconomyState = {
    ...state,
    households: state.households.map((item) => (item.id === household.id ? nextHousehold : item)),
  };
  return settleHousing(stripped, household.id, state.clockSimSeconds, 'job');
}

export function tryMoveHome(state: EconomyState, householdId: string, placeId: string): MoveResult {
  const household = requireHousehold(state, householdId);
  if (!household) return { accepted: false, reason: 'unknown-household', state };
  const lease = state.leases.find((item) => item.placeId === placeId);
  const place = placeById(state.city, placeId);
  if (!lease || !place || place.kind !== 'residence') return { accepted: false, reason: 'unknown-home', state };
  if (placeId === household.residencePlaceId) return { accepted: false, reason: 'same', state };
  if (lease.occupantHouseholdId !== null) return { accepted: false, reason: 'occupied', state };
  if (lease.weeklyRentMarks > weeklyJobIncome(state, household)) return { accepted: false, reason: 'job', state };
  if (household.arrears > 0 && lease.weeklyRentMarks >= household.weeklyRentMarks) {
    return { accepted: false, reason: 'arrears', state };
  }
  if (household.marks < MOVE_COST_MARKS) return { accepted: false, reason: 'purse', state };
  return {
    accepted: true,
    state: commitMove(state, household, placeId, state.clockSimSeconds, 'choice', MOVE_COST_MARKS),
  };
}

/** Homes this household can move into right now. */
export function openHomes(state: EconomyState, householdId: string): string[] {
  return state.leases
    .filter((lease) => tryMoveHome(state, householdId, lease.placeId).accepted)
    .map((lease) => lease.placeId);
}
