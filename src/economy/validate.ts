import { envelopeSum } from './money.ts';
import { DAY_SIM_SECONDS } from './time.ts';
import type { EconomyState, EnvelopeId, PlaceKind } from './types.ts';

const ENVELOPES: readonly EnvelopeId[] = ['shelter', 'provisions', 'leisure'];
const PLACE_KINDS: readonly PlaceKind[] = ['residence', 'workplace', 'shop'];

function bad(message: string): never {
  throw new Error(message);
}

export function validateEconomy(state: EconomyState): void {
  if (state.schemaVersion !== 1) bad('economy schemaVersion must be 1');
  if (!Number.isSafeInteger(state.clockSimSeconds) || state.clockSimSeconds < 0) {
    bad('clockSimSeconds must be a non-negative integer');
  }
  if (!Number.isSafeInteger(state.rentPeriodSimSeconds) || state.rentPeriodSimSeconds <= 0) {
    bad('rentPeriodSimSeconds must be a positive integer');
  }

  const placeIds = new Set<string>();
  for (const place of state.city.places) {
    if (placeIds.has(place.id)) bad(`duplicate place ${place.id}`);
    placeIds.add(place.id);
    if (!PLACE_KINDS.includes(place.kind)) bad(`place ${place.id} has an unknown kind`);
    if (!Number.isFinite(place.x) || !Number.isFinite(place.z)) bad(`place ${place.id} is not on the city plane`);
    if (!(place.radius > 0)) bad(`place ${place.id} needs a positive radius`);
  }

  const careerIds = new Set<string>();
  for (const career of state.careers) {
    if (careerIds.has(career.id)) bad(`duplicate career ${career.id}`);
    careerIds.add(career.id);
    if (career.steps.length === 0) bad(`career ${career.id} has no steps`);
    if (
      !Number.isSafeInteger(career.shiftStartSeconds) ||
      !Number.isSafeInteger(career.shiftEndSeconds) ||
      career.shiftStartSeconds < 0 ||
      career.shiftEndSeconds > DAY_SIM_SECONDS ||
      career.shiftStartSeconds >= career.shiftEndSeconds
    ) {
      bad(`career ${career.id} shift must sit inside one day`);
    }
    const stepIds = new Set<string>();
    for (const step of career.steps) {
      if (stepIds.has(step.id)) bad(`duplicate step ${step.id} on ${career.id}`);
      stepIds.add(step.id);
      if (!Number.isSafeInteger(step.marks) || step.marks <= 0) bad(`step ${step.id} wage must be a positive integer`);
      if (!Number.isSafeInteger(step.blockSimSeconds) || step.blockSimSeconds <= 0) {
        bad(`step ${step.id} block must be a positive integer`);
      }
      if (step.blocksToPromote !== null && (!Number.isSafeInteger(step.blocksToPromote) || step.blocksToPromote <= 0)) {
        bad(`step ${step.id} promotion threshold must be a positive integer or null`);
      }
    }
  }

  const actionIds = new Set<string>();
  for (const action of state.actions) {
    if (actionIds.has(action.id)) bad(`duplicate action ${action.id}`);
    actionIds.add(action.id);
    if (!Number.isSafeInteger(action.cost) || action.cost <= 0) bad(`action ${action.id} cost must be a positive integer`);
    if (!ENVELOPES.includes(action.envelope)) bad(`action ${action.id} envelope is unknown`);
    if (!PLACE_KINDS.includes(action.placeKind)) bad(`action ${action.id} place kind is unknown`);
    if (action.homePlaceId !== undefined) {
      const home = state.city.places.find((place) => place.id === action.homePlaceId);
      if (!home || home.kind !== 'residence') bad(`action ${action.id} home is not a residence in the city`);
    }
    if (action.shopPlaceId !== undefined) {
      const shop = state.city.places.find((place) => place.id === action.shopPlaceId);
      if (!shop || shop.kind !== 'shop') bad(`action ${action.id} shop is not a shop in the city`);
    }
    if (
      action.minWeeklyIncome !== undefined &&
      (!Number.isSafeInteger(action.minWeeklyIncome) || action.minWeeklyIncome < 0)
    ) {
      bad(`action ${action.id} income gate must be a non-negative integer`);
    }
    if (action.wageHours !== undefined && (!Number.isSafeInteger(action.wageHours) || action.wageHours <= 0)) {
      bad(`action ${action.id} wage hours must be a positive integer`);
    }
  }

  const residences = state.city.places.filter((place) => place.kind === 'residence');
  if (state.leases.length !== residences.length) bad('every residence needs one lease');
  const leased = new Set<string>();
  const housed = new Set<string>();
  for (const lease of state.leases) {
    const place = state.city.places.find((item) => item.id === lease.placeId);
    if (!place || place.kind !== 'residence') bad(`lease ${lease.placeId} is not a residence`);
    if (leased.has(lease.placeId)) bad(`duplicate lease ${lease.placeId}`);
    leased.add(lease.placeId);
    if (!Number.isSafeInteger(lease.weeklyRentMarks) || lease.weeklyRentMarks < 0) {
      bad(`lease ${lease.placeId} rent must be a non-negative integer`);
    }
    if (lease.occupantHouseholdId !== null) {
      if (housed.has(lease.occupantHouseholdId)) bad(`household ${lease.occupantHouseholdId} has two homes`);
      housed.add(lease.occupantHouseholdId);
    }
  }

  const members = new Set<string>();
  for (const household of state.households) {
    if (!placeIds.has(household.residencePlaceId)) bad(`household ${household.id} residence is not in the city`);
    const home = state.city.places.find((place) => place.id === household.residencePlaceId);
    if (home?.kind !== 'residence') bad(`household ${household.id} residence is not a residence place`);
    const lease = state.leases.find((item) => item.placeId === household.residencePlaceId);
    if (!lease || lease.occupantHouseholdId !== household.id || lease.weeklyRentMarks !== household.weeklyRentMarks) {
      bad(`household ${household.id} is not the occupant of its residence lease`);
    }
    if (!Number.isSafeInteger(household.weeklyRentMarks) || household.weeklyRentMarks < 0) {
      bad(`household ${household.id} rent must be a non-negative integer`);
    }
    if (envelopeSum(household.envelopes) !== household.marks) {
      bad(`household ${household.id} envelopes do not match its marks`);
    }
    const shareTotal =
      household.budgetShares.shelter + household.budgetShares.provisions + household.budgetShares.leisure;
    if (shareTotal !== 100) bad(`household ${household.id} budget shares must sum to 100`);
    for (const memberId of household.memberIds) {
      if (members.has(memberId)) bad(`character ${memberId} is in more than one household`);
      members.add(memberId);
    }
    for (const job of household.employments) {
      if (!household.memberIds.includes(job.characterId)) {
        bad(`${job.characterId} works but is not a member of ${household.id}`);
      }
      const career = state.careers.find((item) => item.id === job.careerId);
      if (!career) bad(`employment ${job.characterId} career is missing`);
      if (job.stepIndex < 0 || job.stepIndex >= (career?.steps.length ?? 0)) {
        bad(`employment ${job.characterId} step is outside the career`);
      }
      const workplace = state.city.places.find((place) => place.id === job.workplacePlaceId);
      if (!workplace || workplace.kind !== 'workplace') {
        bad(`${job.characterId} workplace must be a workplace place in the city`);
      }
      if (!Number.isSafeInteger(job.bankedSimSeconds) || job.bankedSimSeconds < 0) {
        bad(`${job.characterId} banked time must be a non-negative integer`);
      }
      if (!Number.isSafeInteger(job.blocksOnStep) || job.blocksOnStep < 0) {
        bad(`${job.characterId} blocks on step must be a non-negative integer`);
      }
    }
  }

  const stallIds = new Set<string>();
  const stallPlaces = new Set<string>();
  for (const stall of state.stalls) {
    if (stallIds.has(stall.id)) bad(`duplicate stall ${stall.id}`);
    stallIds.add(stall.id);
    if (stallPlaces.has(stall.placeId)) bad(`two stalls share ${stall.placeId}`);
    stallPlaces.add(stall.placeId);
    const place = state.city.places.find((item) => item.id === stall.placeId);
    if (!place || place.kind !== 'shop') bad(`stall ${stall.id} is not a shop in the city`);
    if (!state.households.some((household) => household.id === stall.ownerHouseholdId)) {
      bad(`stall ${stall.id} owner is not a household`);
    }
    if (!members.has(stall.clerkId)) bad(`stall ${stall.id} clerk is not in a household`);
    const career = state.careers.find((item) => item.id === stall.careerId);
    if (!career) bad(`stall ${stall.id} career is missing`);
    if (stall.stepIndex < 0 || stall.stepIndex >= (career?.steps.length ?? 0)) {
      bad(`stall ${stall.id} step is outside the career`);
    }
    if (!Number.isSafeInteger(stall.purse) || stall.purse < 0) bad(`stall ${stall.id} purse must be a non-negative integer`);
    if (!Number.isSafeInteger(stall.workedSimSeconds) || stall.workedSimSeconds < 0) {
      bad(`stall ${stall.id} worked time must be a non-negative integer`);
    }
    if (typeof stall.open !== 'boolean') bad(`stall ${stall.id} open flag must be boolean`);
  }
}
