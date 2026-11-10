import { buildHousehold } from './money.ts';
import { HOUR_SIM_SECONDS } from './time.ts';
import type { Career, City, Household, SpendAction } from './types.ts';

export const DEFAULT_BUDGET_SHARES = { shelter: 50, provisions: 30, leisure: 20 } as const;

/**
 * One district of the continuous city. The house, the harbor desk, the press,
 * and the market are places on the same plane — going to work is travel, not a lot load.
 */
export const CINDER_REACH: City = {
  id: 'cinder-reach',
  name: 'Cinder Reach',
  places: [
    {
      id: 'cinder-lane-house',
      name: 'Ellison house on Cinder Lane',
      kind: 'residence',
      x: 0,
      z: 0,
      radius: 16,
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
  ],
};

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
        blocksToPromote: 400,
      },
      {
        id: 'desk-clerk',
        title: 'Desk clerk',
        marks: 9,
        blockSimSeconds: HOUR_SIM_SECONDS,
        blocksToPromote: 800,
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
        blocksToPromote: 20,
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
];

export const ELLISON_STARTING_MARKS = 40;
export const ELLISON_WEEKLY_RENT = 180;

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
