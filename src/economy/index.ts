/**
 * Household economy for one continuous city.
 *
 * Workplaces, shops, and homes are places in `City` (meters on one plane).
 * `advance` takes character positions; wages accrue only inside the assigned
 * workplace during that career's shift. Rent is billed against the home they
 * occupy. A missed bill, or a job that can no longer carry the lease, moves
 * the household to another residence in the same city. `openHomes` is where
 * they are allowed to live. `openActions` and `trySpend` are what money, the
 * job, and that rent still let them buy. Harbor stall prices, and the
 * Ellison stall's, are the city's current hourly wage. The bakery, the ferry,
 * and the dye works are further jobs on the same plane; their shops list a
 * price or charge hours of that wage. The Ellisons own the stall: it hires a
 * keeper and pays the wage from takings. A purse that cannot cover payroll
 * closes it. This module never loads a separate lot.
 */
export {
  BRIAR_RENT,
  CAREERS,
  CINDER_LANE_RENT,
  CINDER_REACH,
  DEFAULT_BUDGET_SHARES,
  DEFAULT_LEASES,
  ELLISON_STARTING_MARKS,
  ELLISON_WEEKLY_RENT,
  HIGH_GABLE_RENT,
  MILL_LOFT_RENT,
  MOVE_COST_MARKS,
  ORCHARD_RENT,
  RENT_LOAD_LIMIT_PERCENT,
  SPEND_ACTIONS,
  DEFAULT_STALLS,
  ellisonHousehold,
  keelHousehold,
  leasesFor,
  stallsFor,
} from './catalog.ts';
export { homeOf, householdOf, openHomes, releaseJob, rentBlocksPurchase, tryMoveHome, weeklyJobIncome } from './housing.ts';
export { addEnvelopes, allocate, assertFunds, buildHousehold, drawMarks, envelopeSum } from './money.ts';
export { distanceBetween, isInsidePlace, placeById } from './places.ts';
export { cityHourlyWage, hourlyMarks, quotedPrice } from './prices.ts';
export { blockReason, openActions, trySpend } from './spend.ts';
export { reopenStall, reopenStalls, stallStake } from './stall.ts';
export { advance, createEconomy } from './simulate.ts';
export { DAY_SIM_SECONDS, HOUR_SIM_SECONDS, rentDueTimes, shiftSecondsInInterval, WEEK_SIM_SECONDS } from './time.ts';
export { ECONOMY_SCHEMA_VERSION } from './types.ts';
export { validateEconomy } from './validate.ts';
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
  MoveCause,
  MoveRefusal,
  MoveResult,
  PlaceKind,
  Point,
  Presence,
  ResidenceLease,
  SpendAction,
  SpendRefusal,
  Stall,
  SpendResult,
} from './types.ts';
