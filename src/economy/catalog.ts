import { buildHousehold } from './money.ts';
import { HOUR_SIM_SECONDS } from './time.ts';
import type { Career, City, Household, ResidenceLease, SpendAction, Stall } from './types.ts';

export const DEFAULT_BUDGET_SHARES = { shelter: 50, provisions: 30, leisure: 20 } as const;

/** A nonessential purchase closes when rent is more than this percent of job income. */
export const RENT_LOAD_LIMIT_PERCENT = 60;

/** Paid from the household purse when they choose a new home. Forced moves are free. */
export const MOVE_COST_MARKS = 24;

export const CINDER_LANE_RENT = 180;
export const BRIAR_RENT = 40;
export const ORCHARD_RENT = 400;
export const HIGH_GABLE_RENT = 900;
/** Above one harbor wage, so a missed Cinder Lane bill still moves to the Briar room. */
export const MILL_LOFT_RENT = 350;

/**
 * One district of the continuous city. Homes, jobs, and shops share this plane.
 * Going to work or moving house is travel, not a lot load.
 */
export const CINDER_REACH: City = {
  id: 'cinder-reach',
  name: 'Cinder Reach',
  places: [
    {
      id: 'wharf-cot',
      name: 'Wharf cot',
      kind: 'residence',
      x: 240,
      z: -120,
      radius: 10,
    },
    {
      id: 'briar-room',
      name: 'Briar room',
      kind: 'residence',
      x: -200,
      z: -140,
      radius: 12,
    },
    {
      id: 'cinder-lane-house',
      name: 'Ellison house on Cinder Lane',
      kind: 'residence',
      x: 0,
      z: 0,
      radius: 16,
    },
    {
      id: 'orchard-house',
      name: 'Orchard house',
      kind: 'residence',
      x: 120,
      z: -180,
      radius: 14,
    },
    {
      id: 'high-gable',
      name: 'High Gable',
      kind: 'residence',
      x: 400,
      z: -220,
      radius: 12,
    },
    {
      id: 'harbor-desk',
      name: 'Harbor desk',
      kind: 'workplace',
      x: 240,
      z: 60,
      radius: 8,
    },
    {
      id: 'press-room',
      name: 'Press room',
      kind: 'workplace',
      x: -180,
      z: 90,
      radius: 6,
    },
    {
      id: 'kiln-market',
      name: 'Kiln market',
      kind: 'shop',
      x: 48,
      z: -36,
      radius: 10,
    },
    {
      id: 'harbor-stall',
      name: 'Harbor stall',
      kind: 'shop',
      x: 320,
      z: 60,
      radius: 8,
    },
    {
      id: 'ellison-stall',
      name: 'Ellison stall',
      kind: 'shop',
      x: -320,
      z: 40,
      radius: 8,
    },
    {
      id: 'bakery-oven',
      name: 'Bakery oven',
      kind: 'workplace',
      x: 61.6,
      z: 5.85,
      radius: 3,
    },
    {
      id: 'ferry-landing',
      name: 'Ferry landing',
      kind: 'workplace',
      x: 70,
      z: 5.85,
      radius: 3,
    },
    {
      id: 'dye-vats',
      name: 'Dye vats',
      kind: 'workplace',
      x: 78.4,
      z: 5.85,
      radius: 3,
    },
    {
      id: 'orchard-rows',
      name: 'Orchard rows',
      kind: 'workplace',
      x: 86.8,
      z: 5.85,
      radius: 3,
    },
    {
      id: 'kiln-yard',
      name: 'Kiln yard',
      kind: 'workplace',
      x: 95.2,
      z: 5.85,
      radius: 3,
    },
    {
      id: 'mill-loft',
      name: 'Mill loft',
      kind: 'residence',
      x: 0,
      z: 440,
      radius: 10,
    },
    {
      id: 'ferry-shed',
      name: 'Ferry shed',
      kind: 'workplace',
      x: -160,
      z: 440,
      radius: 8,
    },
    {
      id: 'dye-works',
      name: 'Dye works',
      kind: 'workplace',
      x: 0,
      z: 600,
      radius: 8,
    },
    {
      id: 'oven-counter',
      name: 'Oven counter',
      kind: 'shop',
      x: 160,
      z: 520,
      radius: 8,
    },
    {
      id: 'ferry-kiosk',
      name: 'Ferry kiosk',
      kind: 'shop',
      x: -160,
      z: 520,
      radius: 8,
    },
    {
      id: 'dye-stall',
      name: 'Dye stall',
      kind: 'shop',
      x: 80,
      z: 600,
      radius: 8,
    },
  ],
};

export const DEFAULT_LEASES: ResidenceLease[] = [
  { placeId: 'wharf-cot', weeklyRentMarks: 0, occupantHouseholdId: null },
  { placeId: 'briar-room', weeklyRentMarks: BRIAR_RENT, occupantHouseholdId: null },
  { placeId: 'cinder-lane-house', weeklyRentMarks: CINDER_LANE_RENT, occupantHouseholdId: null },
  { placeId: 'orchard-house', weeklyRentMarks: ORCHARD_RENT, occupantHouseholdId: null },
  { placeId: 'high-gable', weeklyRentMarks: HIGH_GABLE_RENT, occupantHouseholdId: null },
  { placeId: 'mill-loft', weeklyRentMarks: MILL_LOFT_RENT, occupantHouseholdId: null },
];

/** Occupants follow the households unless the caller passes an explicit lease table. */
export function leasesFor(households: readonly Household[], leases?: readonly ResidenceLease[]): ResidenceLease[] {
  const next = structuredClone(leases ?? DEFAULT_LEASES) as ResidenceLease[];
  if (leases) return next;
  for (const lease of next) lease.occupantHouseholdId = null;
  for (const household of households) {
    const lease = next.find((item) => item.placeId === household.residencePlaceId);
    if (lease) lease.occupantHouseholdId = household.id;
  }
  return next;
}

export const CAREERS: Career[] = [
  {
    id: 'harbor-clerk',
    name: 'Harbor clerk',
    shiftStartSeconds: 8 * HOUR_SIM_SECONDS,
    shiftEndSeconds: 16 * HOUR_SIM_SECONDS,
    steps: [
      {
        id: 'slip-runner',
        title: 'Slip runner',
        marks: 6,
        blockSimSeconds: HOUR_SIM_SECONDS,
        /** Ten shifts. A seven-day week of shifts is 56 hours, so a week does not promote. */
        blocksToPromote: 80,
      },
      {
        id: 'desk-clerk',
        title: 'Desk clerk',
        marks: 9,
        blockSimSeconds: HOUR_SIM_SECONDS,
        blocksToPromote: 80,
      },
      {
        id: 'tide-officer',
        title: 'Tide officer',
        marks: 13,
        blockSimSeconds: HOUR_SIM_SECONDS,
        blocksToPromote: null,
      },
    ],
  },
  {
    id: 'print-shop',
    name: 'Print shop',
    shiftStartSeconds: 8 * HOUR_SIM_SECONDS,
    shiftEndSeconds: 16 * HOUR_SIM_SECONDS,
    steps: [
      {
        id: 'apprentice',
        title: 'Apprentice',
        marks: 4,
        blockSimSeconds: HOUR_SIM_SECONDS,
        blocksToPromote: 400,
      },
      {
        id: 'compositor',
        title: 'Compositor',
        marks: 7,
        blockSimSeconds: HOUR_SIM_SECONDS,
        blocksToPromote: null,
      },
    ],
  },
  {
    id: 'stall-keeper',
    name: 'Stall keeper',
    shiftStartSeconds: 8 * HOUR_SIM_SECONDS,
    shiftEndSeconds: 16 * HOUR_SIM_SECONDS,
    steps: [
      {
        id: 'keeper',
        title: 'Keeper',
        marks: 3,
        blockSimSeconds: HOUR_SIM_SECONDS,
        blocksToPromote: null,
      },
    ],
  },
  {
    id: 'bakery',
    name: 'Bakery',
    shiftStartSeconds: 5 * HOUR_SIM_SECONDS,
    shiftEndSeconds: 13 * HOUR_SIM_SECONDS,
    steps: [
      {
        id: 'oven-hand',
        title: 'Oven hand',
        marks: 5,
        blockSimSeconds: HOUR_SIM_SECONDS,
        blocksToPromote: 20,
      },
      {
        id: 'loaf-baker',
        title: 'Loaf baker',
        marks: 8,
        blockSimSeconds: HOUR_SIM_SECONDS,
        blocksToPromote: 24,
      },
      {
        id: 'master-baker',
        title: 'Master baker',
        marks: 12,
        blockSimSeconds: HOUR_SIM_SECONDS,
        blocksToPromote: null,
      },
    ],
  },
  {
    id: 'ferry',
    name: 'Ferry',
    shiftStartSeconds: 9 * HOUR_SIM_SECONDS,
    shiftEndSeconds: 17 * HOUR_SIM_SECONDS,
    steps: [
      {
        id: 'pole-hand',
        title: 'Pole hand',
        marks: 4,
        blockSimSeconds: HOUR_SIM_SECONDS,
        blocksToPromote: 40,
      },
      {
        id: 'coxswain',
        title: 'Coxswain',
        marks: 7,
        blockSimSeconds: HOUR_SIM_SECONDS,
        blocksToPromote: 48,
      },
      {
        id: 'ferry-pilot',
        title: 'Ferry pilot',
        marks: 11,
        blockSimSeconds: HOUR_SIM_SECONDS,
        blocksToPromote: null,
      },
    ],
  },
  {
    id: 'dye-works',
    name: 'Dye works',
    shiftStartSeconds: 10 * HOUR_SIM_SECONDS,
    shiftEndSeconds: 18 * HOUR_SIM_SECONDS,
    steps: [
      {
        id: 'vat-hand',
        title: 'Vat hand',
        marks: 5,
        blockSimSeconds: HOUR_SIM_SECONDS,
        blocksToPromote: 32,
      },
      {
        id: 'colorist',
        title: 'Colorist',
        marks: 9,
        blockSimSeconds: HOUR_SIM_SECONDS,
        blocksToPromote: 40,
      },
      {
        id: 'master-dyer',
        title: 'Master dyer',
        marks: 14,
        blockSimSeconds: HOUR_SIM_SECONDS,
        blocksToPromote: null,
      },
    ],
  },
  {
    id: 'orchard',
    name: 'Orchard',
    shiftStartSeconds: 8 * HOUR_SIM_SECONDS,
    shiftEndSeconds: 16 * HOUR_SIM_SECONDS,
    steps: [
      {
        id: 'picker',
        title: 'Picker',
        marks: 4,
        blockSimSeconds: HOUR_SIM_SECONDS,
        blocksToPromote: null,
      },
    ],
  },
  {
    id: 'kiln-tender',
    name: 'Kiln market',
    shiftStartSeconds: 8 * HOUR_SIM_SECONDS,
    shiftEndSeconds: 16 * HOUR_SIM_SECONDS,
    steps: [
      {
        id: 'kiln-hand',
        title: 'Kiln hand',
        marks: 6,
        blockSimSeconds: HOUR_SIM_SECONDS,
        blocksToPromote: null,
      },
    ],
  },
  {
    id: 'clinic',
    name: 'Lane clinic',
    shiftStartSeconds: 9 * HOUR_SIM_SECONDS,
    shiftEndSeconds: 17 * HOUR_SIM_SECONDS,
    steps: [
      {
        id: 'visitor',
        title: 'Visitor',
        marks: 7,
        blockSimSeconds: HOUR_SIM_SECONDS,
        blocksToPromote: null,
      },
    ],
  },
  {
    id: 'reading-room',
    name: 'Reading room',
    shiftStartSeconds: 10 * HOUR_SIM_SECONDS,
    shiftEndSeconds: 16 * HOUR_SIM_SECONDS,
    steps: [
      {
        id: 'reader',
        title: 'Reader',
        marks: 5,
        blockSimSeconds: HOUR_SIM_SECONDS,
        blocksToPromote: null,
      },
    ],
  },
];

export const SPEND_ACTIONS: SpendAction[] = [
  {
    id: 'buy-bread',
    label: 'Buy a loaf',
    cost: 8,
    envelope: 'provisions',
    placeKind: 'shop',
    essential: true,
  },
  {
    id: 'stock-staples',
    label: 'Stock staples',
    cost: 30,
    envelope: 'provisions',
    placeKind: 'shop',
    essential: true,
  },
  {
    id: 'fill-the-pantry',
    label: 'Fill the pantry',
    cost: 100,
    envelope: 'provisions',
    placeKind: 'shop',
    essential: true,
  },
  {
    id: 'ride-the-loop',
    label: 'Ride the loop',
    cost: 70,
    envelope: 'leisure',
    placeKind: 'shop',
    essential: false,
  },
  {
    id: 'lay-a-table',
    label: 'Lay a table for guests',
    cost: 500,
    envelope: 'leisure',
    placeKind: 'residence',
    essential: false,
  },
  {
    id: 'wharf-tea',
    label: 'Buy wharf tea',
    cost: 1,
    envelope: 'leisure',
    placeKind: 'shop',
    essential: false,
    shopPlaceId: 'harbor-stall',
    wageHours: 1,
  },
  {
    id: 'tide-glass',
    label: 'Buy a tide glass',
    cost: 1,
    envelope: 'leisure',
    placeKind: 'shop',
    essential: false,
    shopPlaceId: 'harbor-stall',
    minWeeklyIncome: 500,
    wageHours: 1,
  },
  {
    id: 'lane-mat',
    label: 'Buy a lane mat',
    cost: 4,
    envelope: 'leisure',
    placeKind: 'residence',
    essential: false,
    homePlaceId: 'cinder-lane-house',
  },
  {
    id: 'orchard-lamp',
    label: 'Buy an orchard lamp',
    cost: 4,
    envelope: 'leisure',
    placeKind: 'residence',
    essential: false,
    homePlaceId: 'orchard-house',
  },
  {
    id: 'stall-broth',
    label: 'Buy stall broth',
    /** Listed cost is unused. The quote is one hour of the city wage. */
    cost: 1,
    envelope: 'provisions',
    placeKind: 'shop',
    essential: true,
    shopPlaceId: 'ellison-stall',
    wageHours: 1,
  },
  {
    id: 'morning-loaf',
    label: 'Buy a morning loaf',
    cost: 12,
    envelope: 'provisions',
    placeKind: 'shop',
    essential: true,
    shopPlaceId: 'oven-counter',
  },
  {
    id: 'seed-cake',
    label: 'Buy a seed cake',
    cost: 28,
    envelope: 'provisions',
    placeKind: 'shop',
    essential: true,
    shopPlaceId: 'oven-counter',
  },
  {
    id: 'oven-tart',
    label: 'Buy an oven tart',
    cost: 1,
    envelope: 'provisions',
    placeKind: 'shop',
    essential: true,
    shopPlaceId: 'oven-counter',
    wageHours: 2,
  },
  {
    id: 'ferry-pass',
    label: 'Buy a ferry pass',
    cost: 1,
    envelope: 'leisure',
    placeKind: 'shop',
    essential: true,
    shopPlaceId: 'ferry-kiosk',
    wageHours: 1,
  },
  {
    id: 'vat-skein',
    label: 'Buy a dyed skein',
    cost: 16,
    envelope: 'provisions',
    placeKind: 'shop',
    essential: true,
    shopPlaceId: 'dye-stall',
  },
];

export const ELLISON_STARTING_MARKS = 40;
export const ELLISON_WEEKLY_RENT = CINDER_LANE_RENT;

/** The Ellisons own this stall and pay Bram Keel from its takings. */
export const DEFAULT_STALLS: Stall[] = [
  {
    id: 'ellison-stall',
    placeId: 'ellison-stall',
    ownerHouseholdId: 'ellison',
    clerkId: 'bram-keel',
    careerId: 'stall-keeper',
    stepIndex: 0,
    purse: 0,
    open: true,
    workedSimSeconds: 0,
  },
];

/** Drop a stall whose owner or clerk is not in this set of households. */
export function stallsFor(households: readonly Household[], stalls?: readonly Stall[]): Stall[] {
  const next = structuredClone(stalls ?? DEFAULT_STALLS) as Stall[];
  if (stalls) return next;
  const owners = new Set(households.map((household) => household.id));
  const members = new Set(households.flatMap((household) => household.memberIds));
  return next.filter((stall) => owners.has(stall.ownerHouseholdId) && members.has(stall.clerkId));
}

/** Bram keeps the Ellison stall. The cot is free, so the job does not change their rent. */
export function keelHousehold(): Household {
  return buildHousehold({
    id: 'keel',
    residencePlaceId: 'wharf-cot',
    memberIds: ['bram-keel'],
    marks: 0,
    weeklyRentMarks: 0,
    budgetShares: DEFAULT_BUDGET_SHARES,
    employments: [],
  });
}

export function ellisonHousehold(): Household {
  return buildHousehold({
    id: 'ellison',
    residencePlaceId: 'cinder-lane-house',
    memberIds: ['mira-ellison', 'jonah-ellison'],
    marks: ELLISON_STARTING_MARKS,
    weeklyRentMarks: ELLISON_WEEKLY_RENT,
    budgetShares: DEFAULT_BUDGET_SHARES,
    employments: [
      {
        characterId: 'mira-ellison',
        careerId: 'harbor-clerk',
        workplacePlaceId: 'harbor-desk',
        stepIndex: 0,
        blocksOnStep: 0,
        bankedSimSeconds: 0,
      },
      {
        characterId: 'jonah-ellison',
        careerId: 'print-shop',
        workplacePlaceId: 'press-room',
        stepIndex: 0,
        blocksOnStep: 0,
        bankedSimSeconds: 0,
      },
    ],
  });
}
