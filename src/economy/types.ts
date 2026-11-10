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

export type SpendRefusal = 'unknown-character' | 'unknown-action' | 'away' | 'arrears' | 'purse' | 'budget';

export type SpendResult =
  | { accepted: true; state: EconomyState }
  | { accepted: false; reason: SpendRefusal; state: EconomyState };

export const ECONOMY_SCHEMA_VERSION = 1 as const;
