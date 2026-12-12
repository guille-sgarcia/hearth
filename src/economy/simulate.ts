import { CAREERS, CINDER_REACH, ellisonHousehold, keelHousehold, leasesFor, SPEND_ACTIONS, stallsFor } from './catalog.ts';
import { settleHousing } from './housing.ts';
import { addEnvelopes, allocate, assertFunds, drawMarks } from './money.ts';
import { isInsidePlace, placeById } from './places.ts';
import { accrueStallWork, reopenStalls, settleStallPayroll } from './stall.ts';
import { DAY_SIM_SECONDS, rentDueTimes, shiftSecondsInInterval, WEEK_SIM_SECONDS } from './time.ts';
import type { Career, CareerStep, EconomyState, Employment, Household, Marks, Presence, ResidenceLease, Stall } from './types.ts';
import { ECONOMY_SCHEMA_VERSION } from './types.ts';
import { validateEconomy } from './validate.ts';

export interface EconomyOptions {
  clockSimSeconds?: number;
  rentPeriodSimSeconds?: number;
  city?: EconomyState['city'];
  careers?: EconomyState['careers'];
  actions?: EconomyState['actions'];
  households?: Household[];
  leases?: ResidenceLease[];
  stalls?: Stall[];
}

export function createEconomy(options: EconomyOptions = {}): EconomyState {
  const households = structuredClone(options.households ?? [ellisonHousehold(), keelHousehold()]);
  const state: EconomyState = {
    schemaVersion: ECONOMY_SCHEMA_VERSION,
    clockSimSeconds: options.clockSimSeconds ?? 0,
    rentPeriodSimSeconds: options.rentPeriodSimSeconds ?? WEEK_SIM_SECONDS,
    city: structuredClone(options.city ?? CINDER_REACH),
    careers: structuredClone(options.careers ?? CAREERS),
    actions: structuredClone(options.actions ?? SPEND_ACTIONS),
    leases: leasesFor(households, options.leases),
    stalls: stallsFor(households, options.stalls),
    households,
    ledger: [],
  };
  validateEconomy(state);
  return state;
}

function presenceMap(presences: readonly Presence[]): Map<string, Presence> {
  const map = new Map<string, Presence>();
  for (const presence of presences) {
    if (map.has(presence.characterId)) {
      throw new Error(`duplicate presence for ${presence.characterId}`);
    }
    map.set(presence.characterId, presence);
  }
  return map;
}

interface PaidBlock {
  stepId: string;
  marks: Marks;
  simSeconds: number;
}

function payBlocks(job: Employment, career: Career, seconds: number): { job: Employment; wages: PaidBlock[] } {
  let banked = job.bankedSimSeconds + seconds;
  let stepIndex = job.stepIndex;
  let blocksOnStep = job.blocksOnStep;
  const wages: PaidBlock[] = [];

  while (banked > 0) {
    const step: CareerStep | undefined = career.steps[stepIndex];
    if (!step || banked < step.blockSimSeconds) break;
    banked -= step.blockSimSeconds;
    wages.push({ stepId: step.id, marks: step.marks, simSeconds: step.blockSimSeconds });
    blocksOnStep += 1;
    const next = career.steps[stepIndex + 1];
    if (step.blocksToPromote !== null && blocksOnStep >= step.blocksToPromote && next) {
      stepIndex += 1;
      blocksOnStep = 0;
    }
  }

  return {
    job: { ...job, bankedSimSeconds: banked, stepIndex, blocksOnStep },
    wages,
  };
}

function applyWork(state: EconomyState, presences: readonly Presence[], from: number, to: number): EconomyState {
  if (to <= from) return state;
  const where = presenceMap(presences);
  const ledger = state.ledger.slice();
  let any = false;

  const households = state.households.map((household) => {
    let marks = household.marks;
    let envelopes = household.envelopes;
    let employmentChanged = false;

    const employments = household.employments.map((job) => {
      const career = state.careers.find((item) => item.id === job.careerId);
      const place = placeById(state.city, job.workplacePlaceId);
      if (!career || !place || place.kind !== 'workplace') return job;

      const presence = where.get(job.characterId);
      const atWorkplace = presence !== undefined && isInsidePlace(place, presence);
      const seconds = atWorkplace
        ? shiftSecondsInInterval(from, to, career.shiftStartSeconds, career.shiftEndSeconds)
        : 0;
      if (seconds === 0) return job;

      const paid = payBlocks(job, career, seconds);
      if (paid.wages.length === 0 && paid.job.bankedSimSeconds === job.bankedSimSeconds) return job;
      employmentChanged = true;
      any = true;

      for (const wage of paid.wages) {
        marks += wage.marks;
        envelopes = addEnvelopes(envelopes, allocate(wage.marks, household.budgetShares));
        ledger.push({
          kind: 'wage',
          at: to,
          householdId: household.id,
          characterId: job.characterId,
          placeId: place.id,
          stepId: wage.stepId,
          marks: wage.marks,
          simSeconds: wage.simSeconds,
        });
      }
      return paid.job;
    });

    if (!employmentChanged) return household;
    const next: Household = { ...household, marks, envelopes, employments };
    assertFunds(next);
    return next;
  });

  if (!any) return state;
  return { ...state, households, ledger };
}

function chargeRent(state: EconomyState, householdId: string, at: number): EconomyState {
  const household = state.households.find((item) => item.id === householdId);
  if (!household || household.weeklyRentMarks <= 0) return state;
  const drawn = drawMarks(household, household.weeklyRentMarks);
  let charged: Household = { ...drawn.household, arrears: drawn.household.arrears + drawn.unpaid };
  // With this week paid in full, what is left in the purse goes to the back rent. (Arrears were only
  // ever added to: a household that fell short once was barred from every non-essential purchase,
  // and from moving, for good, however much it earned afterwards.)
  let backPaid = 0;
  if (drawn.unpaid === 0 && charged.arrears > 0) {
    const back = drawMarks(charged, charged.arrears);
    backPaid = back.paid;
    charged = { ...back.household, arrears: back.unpaid };
  }
  assertFunds(charged);
  const billed: EconomyState = {
    ...state,
    households: state.households.map((item) => (item.id === householdId ? charged : item)),
    ledger: state.ledger.concat({
      kind: 'rent',
      at,
      householdId,
      residencePlaceId: household.residencePlaceId,
      marks: drawn.paid + backPaid,
      unpaid: drawn.unpaid,
    }),
  };
  if (drawn.unpaid === 0) return billed;
  return settleHousing(billed, householdId, at, 'arrears');
}

function applyRent(state: EconomyState, at: number): EconomyState {
  let next = state;
  for (const household of state.households) {
    next = chargeRent(next, household.id, at);
  }
  return next;
}

/**
 * Move the city clock forward by `elapsedSimSeconds`.
 * `presences` are positions on the same city plane for this whole interval.
 * Wages count only while someone is inside their workplace during the shift.
 * Rent is taken when the clock reaches a due time, before later wages.
 */
export function advance(state: EconomyState, presences: readonly Presence[], elapsedSimSeconds: number): EconomyState {
  if (!Number.isSafeInteger(elapsedSimSeconds) || elapsedSimSeconds < 0) {
    throw new Error('elapsedSimSeconds must be a non-negative integer');
  }
  if (elapsedSimSeconds === 0) return state;

  const end = state.clockSimSeconds + elapsedSimSeconds;
  const dues = new Set(rentDueTimes(state.clockSimSeconds, end, state.rentPeriodSimSeconds));
  const mornings = new Set(rentDueTimes(state.clockSimSeconds, end, DAY_SIM_SECONDS));
  const marks = [...new Set([...dues, ...mornings])].sort((a, b) => a - b);
  let next = state;
  let cursor = state.clockSimSeconds;
  for (const at of marks) {
    next = applyWork(next, presences, cursor, at);
    next = accrueStallWork(next, presences, cursor, at);
    // A stall shut by an earlier payroll opens again at the start of a day its owner can fund it.
    if (mornings.has(at)) next = reopenStalls(next, at);
    if (dues.has(at)) {
      next = applyRent(next, at);
      next = settleStallPayroll(next, at);
    }
    cursor = at;
  }
  next = applyWork(next, presences, cursor, end);
  next = accrueStallWork(next, presences, cursor, end);
  return { ...next, clockSimSeconds: end };
}
