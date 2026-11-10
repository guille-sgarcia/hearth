import type { Affordance, CityMap, ScheduleBlock, SolidWall } from './types.ts';
import { HOUR_SIM_SECONDS, type NeedValues } from './types.ts';

/**
 * One continuous lane: two houses with interior doors, a workshop, and a market.
 * The same coordinates drive the headless life test and the lane preview.
 */

export const LANE_MORNING = 10 * HOUR_SIM_SECONDS;

const link = (from: string, to: string): { from: string; to: string }[] => [
  { from, to },
  { from: to, to: from },
];

export function laneCity(): CityMap {
  return {
    places: [
      { id: 'house-ash', name: 'Ash House', kind: 'residence', x: 5, z: 9, radius: 8, gateNodeId: 'ash-curb' },
      { id: 'house-birch', name: 'Birch House', kind: 'residence', x: 29, z: 9, radius: 8, gateNodeId: 'birch-curb' },
      { id: 'workshop', name: 'Lane Workshop', kind: 'workplace', x: 4, z: -9, radius: 6, gateNodeId: 'work-curb' },
      { id: 'market', name: 'Lane Market', kind: 'shop', x: 20, z: -9, radius: 6, gateNodeId: 'market-curb' },
    ],
    walk: [
      { id: 'ash-curb', x: 5, z: 1 },
      { id: 'mid', x: 16, z: 1 },
      { id: 'birch-curb', x: 29, z: 1 },
      { id: 'work-curb', x: 4, z: -2 },
      { id: 'market-curb', x: 20, z: -2 },
    ],
    links: [
      ...link('ash-curb', 'mid'),
      ...link('mid', 'birch-curb'),
      ...link('ash-curb', 'work-curb'),
      ...link('mid', 'market-curb'),
    ],
    interiors: {
      rooms: [
        { id: 'ash-hall', placeId: 'house-ash', name: 'Ash hall', minX: 0, minZ: 4, maxX: 10, maxZ: 9 },
        { id: 'ash-bedroom', placeId: 'house-ash', name: 'Ash bedroom', minX: 0, minZ: 9, maxX: 5, maxZ: 14 },
        { id: 'ash-kitchen', placeId: 'house-ash', name: 'Ash kitchen', minX: 5, minZ: 9, maxX: 10, maxZ: 14 },
        { id: 'birch-hall', placeId: 'house-birch', name: 'Birch hall', minX: 24, minZ: 4, maxX: 34, maxZ: 9 },
        { id: 'birch-parlor', placeId: 'house-birch', name: 'Birch parlor', minX: 24, minZ: 9, maxX: 34, maxZ: 14 },
        { id: 'work-room', placeId: 'workshop', name: 'Workshop floor', minX: 0, minZ: -12, maxX: 8, maxZ: -6 },
        { id: 'market-room', placeId: 'market', name: 'Market stall', minX: 16, minZ: -12, maxX: 24, maxZ: -6 },
      ],
      doors: [
        { id: 'ash-front', x: 5, z: 4, a: 'outside', b: 'ash-hall' },
        { id: 'ash-bedroom-door', x: 2.5, z: 9, a: 'ash-hall', b: 'ash-bedroom' },
        { id: 'ash-kitchen-door', x: 7.5, z: 9, a: 'ash-hall', b: 'ash-kitchen' },
        { id: 'birch-front', x: 29, z: 4, a: 'outside', b: 'birch-hall' },
        { id: 'birch-parlor-door', x: 29, z: 9, a: 'birch-hall', b: 'birch-parlor' },
        { id: 'work-door', x: 4, z: -6, a: 'outside', b: 'work-room' },
        { id: 'market-door', x: 20, z: -6, a: 'outside', b: 'market-room' },
      ],
      spots: [
        { id: 'ash-bed', placeId: 'house-ash', roomId: 'ash-bedroom', name: 'Bed', x: 1.5, z: 12 },
        { id: 'ash-pantry', placeId: 'house-ash', roomId: 'ash-kitchen', name: 'Pantry', x: 8, z: 12 },
        { id: 'birch-seat', placeId: 'house-birch', roomId: 'birch-parlor', name: 'Parlor chair', x: 27, z: 12 },
        { id: 'work-desk', placeId: 'workshop', roomId: 'work-room', name: 'Desk', x: 4, z: -9 },
        { id: 'market-counter', placeId: 'market', roomId: 'market-room', name: 'Counter', x: 20, z: -9 },
      ],
    },
  };
}

export const LANE_WALLS: readonly SolidWall[] = [
  { axis: 'z', at: 4, from: 0, to: 10, gaps: [[4.5, 5.5]] },
  { axis: 'z', at: 14, from: 0, to: 10, gaps: [] },
  { axis: 'x', at: 0, from: 4, to: 14, gaps: [] },
  { axis: 'x', at: 10, from: 4, to: 14, gaps: [] },
  { axis: 'z', at: 9, from: 0, to: 10, gaps: [[2, 3], [7, 8]] },
  { axis: 'x', at: 5, from: 9, to: 14, gaps: [] },
  { axis: 'z', at: 4, from: 24, to: 34, gaps: [[28.5, 29.5]] },
  { axis: 'z', at: 14, from: 24, to: 34, gaps: [] },
  { axis: 'x', at: 24, from: 4, to: 14, gaps: [] },
  { axis: 'x', at: 34, from: 4, to: 14, gaps: [] },
  { axis: 'z', at: 9, from: 24, to: 34, gaps: [[28.5, 29.5]] },
  { axis: 'z', at: -6, from: 0, to: 8, gaps: [[3.5, 4.5]] },
  { axis: 'z', at: -12, from: 0, to: 8, gaps: [] },
  { axis: 'x', at: 0, from: -12, to: -6, gaps: [] },
  { axis: 'x', at: 8, from: -12, to: -6, gaps: [] },
  { axis: 'z', at: -6, from: 16, to: 24, gaps: [[19.5, 20.5]] },
  { axis: 'z', at: -12, from: 16, to: 24, gaps: [] },
  { axis: 'x', at: 16, from: -12, to: -6, gaps: [] },
  { axis: 'x', at: 24, from: -12, to: -6, gaps: [] },
];

export function laneActions(): Affordance[] {
  return [
    {
      id: 'sleep',
      placeId: 'house-ash',
      spotId: 'ash-bed',
      tags: ['sleep'],
      durationSeconds: 90,
      effects: { stamina: 35, comfort: 10 },
      access: 'household',
    },
    {
      id: 'cook',
      placeId: 'house-ash',
      spotId: 'ash-pantry',
      tags: ['meal'],
      durationSeconds: 70,
      effects: { appetite: 45 },
      access: 'household',
    },
    {
      id: 'work-shift',
      placeId: 'workshop',
      spotId: 'work-desk',
      tags: ['work'],
      durationSeconds: 160,
      effects: { purpose: 20, stamina: -4 },
    },
    {
      id: 'visit-birch',
      placeId: 'house-birch',
      spotId: 'birch-seat',
      tags: ['visit'],
      durationSeconds: 90,
      effects: { company: 35 },
    },
  ];
}

export function laneWorkBlock(): ScheduleBlock {
  return {
    id: 'desk-shift',
    placeId: 'workshop',
    actionTag: 'work',
    startSeconds: 9 * HOUR_SIM_SECONDS,
    endSeconds: 17 * HOUR_SIM_SECONDS,
    priority: 1.4,
  };
}

export interface LaneResident {
  id: string;
  name: string;
  homePlaceId: string;
  x: number;
  z: number;
  color: string;
  needs: Partial<NeedValues>;
  schedule: ScheduleBlock[];
}

export function laneResidents(): LaneResident[] {
  return [
    {
      id: 'mira',
      name: 'Mira',
      homePlaceId: 'house-ash',
      x: 6,
      z: 1,
      color: '#9c3b2e',
      needs: { stamina: 10 },
      schedule: [],
    },
    {
      id: 'jonah',
      name: 'Jonah',
      homePlaceId: 'house-ash',
      x: 3,
      z: 1.4,
      color: '#2f5c49',
      needs: { appetite: 10 },
      schedule: [],
    },
    {
      id: 'ada',
      name: 'Ada',
      homePlaceId: 'house-ash',
      x: 4,
      z: -0.5,
      color: '#244e7a',
      needs: {},
      schedule: [laneWorkBlock()],
    },
    {
      id: 'bo',
      name: 'Bo',
      homePlaceId: 'house-ash',
      x: 12,
      z: 1,
      color: '#6b4c9a',
      needs: { company: 10 },
      schedule: [],
    },
  ];
}
