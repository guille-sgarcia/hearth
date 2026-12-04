import type { Exterior, InteriorFinish } from './model.ts';

/** Street-facing skins already in the wall kit. */
export const EXTERIOR_MATERIALS: readonly Exterior[] = ['clapboard', 'stone', 'timber', 'brick'];

/** Inside faces. The first four are the older finishes. The rest are paint. */
export const INTERIOR_PAINTS: readonly InteriorFinish[] = [
  'plaster',
  'limewash',
  'paper',
  'board',
  'clay',
  'sage',
  'milk',
  'soot',
  'ochre',
];

export const EXTERIOR_COLOR: Record<Exterior, string> = {
  clapboard: '#e4d0bc',
  stone: '#b7b2a8',
  timber: '#6b4226',
  brick: '#a85e4a',
};

export const INTERIOR_COLOR: Record<InteriorFinish, string> = {
  plaster: '#efe6d8',
  limewash: '#f7f3e6',
  paper: '#d9c7b0',
  board: '#c4a574',
  clay: '#c4785a',
  sage: '#8fa58a',
  milk: '#f4f1ea',
  soot: '#4a463f',
  ochre: '#d4a24a',
};

export const WALL_LABEL: Record<Exterior | InteriorFinish, string> = {
  clapboard: 'Clapboard',
  stone: 'Stone',
  timber: 'Timber',
  brick: 'Brick',
  plaster: 'Plaster',
  limewash: 'Limewash',
  paper: 'Paper',
  board: 'Board',
  clay: 'Clay',
  sage: 'Sage',
  milk: 'Milk',
  soot: 'Soot',
  ochre: 'Ochre',
};
