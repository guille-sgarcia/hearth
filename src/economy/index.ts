/**
 * Household economy for one continuous city.
 *
 * Workplaces, shops, and the residence are places in `City` (meters on one plane).
 * `advance` takes character positions; wages accrue only inside the assigned
 * workplace during that career's shift. Rent comes out of the household budget
 * when the simulation clock hits a due time. `openActions` and `trySpend` say
 * what money still allows. This module never loads a separate lot.
 */
export { CAREERS, CINDER_REACH, DEFAULT_BUDGET_SHARES, ELLISON_STARTING_MARKS, ELLISON_WEEKLY_RENT, ellisonHousehold, SPEND_ACTIONS } from './catalog.ts';
export { addEnvelopes, allocate, assertFunds, buildHousehold, envelopeSum } from './money.ts';
export { distanceBetween, isInsidePlace, placeById } from './places.ts';
export { blockReason, householdOf, openActions, trySpend } from './spend.ts';
export { advance, createEconomy } from './simulate.ts';
export { DAY_SIM_SECONDS, HOUR_SIM_SECONDS, rentDueTimes, shiftSecondsInInterval, WEEK_SIM_SECONDS } from './time.ts';
export { ECONOMY_SCHEMA_VERSION } from './types.ts';
export type {
  BudgetShares,
  Career,
  CareerStep,
  City,
  CityPlace,
  EconomyState,
  Employment,
  Envelopes,
  EnvelopeId,
  Household,
  LedgerEntry,
  Marks,
  PlaceKind,
  Point,
  Presence,
  SpendAction,
  SpendRefusal,
  SpendResult,
} from './types.ts';
