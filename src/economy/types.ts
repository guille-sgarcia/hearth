/** Integer household currency. One mark is the smallest unit. */
export type Marks = number;

export type EnvelopeId = 'shelter' | 'provisions' | 'leisure';

/** Places sit on one city plane. There is no separate loaded lot. */
export type PlaceKind = 'residence' | 'workplace' | 'shop';

export interface BudgetShares {
  shelter: number;
  provisions: number;
  leisure: number;
}

export interface Envelopes {
  shelter: Marks;
  provisions: Marks;
  leisure: Marks;
}

export interface CareerStep {
  id: string;
  title: string;
  /** Marks paid each time `blockSimSeconds` accrue at the workplace. */
  marks: Marks;
  blockSimSeconds: number;
  /** Completed blocks on this step before the next step. `null` stays here. */
  blocksToPromote: number | null;
}

export interface Career {
  id: string;
  name: string;
  /** Shift window in sim seconds after local midnight. Half-open, same every day. */
  shiftStartSeconds: number;
  shiftEndSeconds: number;
  steps: CareerStep[];
}

export interface CityPlace {
  id: string;
  name: string;
  kind: PlaceKind;
  /** Meters on the single city plane. */
  x: number;
  z: number;
  /** Inside this radius the character is at the place. */
  radius: number;
}

export interface City {
  id: string;
  name: string;
  places: CityPlace[];
}

export interface Employment {
  characterId: string;
  careerId: string;
  workplacePlaceId: string;
  stepIndex: number;
  blocksOnStep: number;
  bankedSimSeconds: number;
}

export interface Household {
  id: string;
  residencePlaceId: string;
  memberIds: string[];
  marks: Marks;
  arrears: Marks;
  weeklyRentMarks: Marks;
  budgetShares: BudgetShares;
  envelopes: Envelopes;
  employments: Employment[];
}

export interface SpendAction {
  id: string;
  label: string;
  cost: Marks;
  envelope: EnvelopeId;
  placeKind: PlaceKind;
  /** Essentials stay available while the household is behind on rent. */
  essential: boolean;
  /** When set, the character must be inside this shop, not just any shop. */
  shopPlaceId?: string;
  /** When set, the household must live at this residence. */
  homePlaceId?: string;
  /** Closed unless weekly job income is at least this many marks. */
  minWeeklyIncome?: Marks;
  /**
   * When set, the price is this many hours of the city's current hourly wage.
   * `cost` is not used.
   */
  wageHours?: number;
}

export interface ResidenceLease {
  placeId: string;
  weeklyRentMarks: Marks;
  /** Household living here, or null when the home is empty. */
  occupantHouseholdId: string | null;
}

export type MoveCause = 'arrears' | 'job' | 'choice';

/**
 * A shop owned by one household. The clerk is an NPC. Their wage is paid from
 * `purse` (sales), not from the owner's household. If a payroll cannot be met,
 * the stall closes and stops selling.
 */
export interface Stall {
  id: string;
  placeId: string;
  ownerHouseholdId: string;
  clerkId: string;
  careerId: string;
  stepIndex: number;
  /** Takings not yet paid out. This is not the owner's household purse. */
  purse: Marks;
  open: boolean;
  /** Shift seconds the clerk has stood the stall since the last payroll. */
  workedSimSeconds: number;
}

export type LedgerEntry =
  | {
      kind: 'wage';
      at: number;
      householdId: string;
      characterId: string;
      placeId: string;
      stepId: string;
      marks: Marks;
      simSeconds: number;
    }
  | {
      kind: 'rent';
      at: number;
      householdId: string;
      residencePlaceId: string;
      /** Marks actually taken from the household. */
      marks: Marks;
      unpaid: Marks;
    }
  | {
      kind: 'spend';
      at: number;
      householdId: string;
      characterId: string;
      actionId: string;
      placeId: string;
      marks: Marks;
    }
  | {
      kind: 'move';
      at: number;
      householdId: string;
      fromPlaceId: string;
      toPlaceId: string;
      /** Rent of the home they moved into. */
      weeklyRentMarks: Marks;
      /** Marks paid to move. A forced move costs nothing. */
      marks: Marks;
      cause: MoveCause;
    }
  | {
      kind: 'payroll';
      at: number;
      stallId: string;
      ownerHouseholdId: string;
      clerkId: string;
      householdId: string;
      placeId: string;
      marks: Marks;
    }
  | {
      kind: 'close';
      at: number;
      stallId: string;
      /** Wage the stall owed and could not pay. */
      owed: Marks;
      /** Takings on hand when payroll failed. They went to the clerk as part pay. */
      purse: Marks;
      /** Wage the clerk worked for and was not paid. Older saves lack it. */
      unpaid?: Marks;
    }
  | {
      kind: 'reopen';
      at: number;
      stallId: string;
      /** The owner household that staked the purse. */
      householdId: string;
      /** Marks moved from the owner's purse into the stall's. */
      marks: Marks;
    };

export interface EconomyState {
  schemaVersion: 1;
  /** Absolute sim seconds from an arbitrary epoch. */
  clockSimSeconds: number;
  /** Rent comes due each time the clock reaches a multiple of this period. */
  rentPeriodSimSeconds: number;
  city: City;
  careers: Career[];
  actions: SpendAction[];
  /** Every residence in the city. Rent and who lives there. */
  leases: ResidenceLease[];
  /** Player-owned shops. Empty when this city has none. */
  stalls: Stall[];
  households: Household[];
  ledger: LedgerEntry[];
}

export interface Presence {
  characterId: string;
  x: number;
  z: number;
}

export interface Point {
  x: number;
  z: number;
}

export type SpendRefusal =
  | 'unknown-character'
  | 'unknown-action'
  | 'away'
  | 'arrears'
  | 'purse'
  | 'budget'
  | 'job'
  | 'rent'
  | 'home'
  | 'closed';

export type MoveRefusal = 'unknown-household' | 'unknown-home' | 'occupied' | 'job' | 'purse' | 'arrears' | 'same';

export type MoveResult =
  | { accepted: true; state: EconomyState }
  | { accepted: false; reason: MoveRefusal; state: EconomyState };

export type SpendResult =
  | { accepted: true; state: EconomyState }
  | { accepted: false; reason: SpendRefusal; state: EconomyState };

export const ECONOMY_SCHEMA_VERSION = 1 as const;
