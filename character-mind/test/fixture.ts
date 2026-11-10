import type { Affordance, CityMap, ScheduleBlock } from '../src/types.ts';
import { HOUR_SIM_SECONDS } from '../src/types.ts';

export function ashRow(): CityMap {
  const pairs: [string, string][] = [
    ['ash-door', 'corner'],
    ['corner', 'market-door'],
    ['market-door', 'east'],
    ['east', 'birch-door'],
    ['birch-door', 'work-door'],
  ];
  const links: CityMap['links'] = [];
  for (const [from, to] of pairs) {
    links.push({ from, to }, { from: to, to: from });
  }
  return {
    places: [
      { id: 'house-ash', name: 'Ash house', kind: 'residence', x: 0, z: 6, radius: 2, gateNodeId: 'ash-door' },
      { id: 'house-birch', name: 'Birch house', kind: 'residence', x: 40, z: 6, radius: 2, gateNodeId: 'birch-door' },
      { id: 'market', name: 'Market', kind: 'shop', x: 20, z: -16, radius: 2, gateNodeId: 'market-door' },
      { id: 'workshop', name: 'Workshop', kind: 'workplace', x: 40, z: 18, radius: 2, gateNodeId: 'work-door' },
      { id: 'green', name: 'Green', kind: 'commons', x: -8, z: -10, radius: 2, gateNodeId: 'corner' },
    ],
    walk: [
      { id: 'ash-door', x: 0, z: 0 },
      { id: 'corner', x: 0, z: -10 },
      { id: 'market-door', x: 20, z: -10 },
      { id: 'east', x: 40, z: -10 },
      { id: 'birch-door', x: 40, z: 0 },
      { id: 'work-door', x: 40, z: 12 },
    ],
    links,
  };
}

export function districtActions(): Affordance[] {
  return [
    {
      id: 'work-shift',
      placeId: 'workshop',
      tags: ['work'],
      durationSeconds: 30,
      effects: { purpose: 20, stamina: -5 },
      access: 'public',
    },
    {
      id: 'buy-meal',
      placeId: 'market',
      tags: ['meal'],
      durationSeconds: 10,
      effects: { appetite: 55 },
      marksCost: 8,
      access: 'public',
      open: { startSeconds: 8 * HOUR_SIM_SECONDS, endSeconds: 18 * HOUR_SIM_SECONDS },
    },
    {
      id: 'sleep-ash',
      placeId: 'house-ash',
      tags: ['sleep'],
      durationSeconds: 20,
      effects: { stamina: 60 },
      access: 'household',
      householdPlaceId: 'house-ash',
    },
    {
      id: 'sleep-birch',
      placeId: 'house-birch',
      tags: ['sleep'],
      durationSeconds: 20,
      effects: { stamina: 60 },
      access: 'household',
      householdPlaceId: 'house-birch',
    },
    {
      id: 'stroll-green',
      placeId: 'green',
      tags: ['stroll'],
      durationSeconds: 10,
      effects: { spark: 30, company: 10 },
      access: 'public',
    },
    {
      id: 'visit-birch',
      placeId: 'house-birch',
      tags: ['visit'],
      durationSeconds: 15,
      effects: { company: 40 },
      access: 'public',
    },
  ];
}

export function workBlock(): ScheduleBlock {
  return {
    id: 'day-shift',
    placeId: 'workshop',
    actionTag: 'work',
    startSeconds: 9 * HOUR_SIM_SECONDS,
    endSeconds: 17 * HOUR_SIM_SECONDS,
    priority: 0.9,
    leadSeconds: 30 * 60,
  };
}

export function hasPoint(points: { x: number; z: number }[], x: number, z: number): boolean {
  return points.some((point) => point.x === x && point.z === z);
}
