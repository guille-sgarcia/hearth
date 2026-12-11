import { MARKS } from './cost.ts';
import type { BuildTool, FurnitureKind } from './model.ts';

export interface ShelfEntry {
  id: string;
  label: string;
  group: 'structure' | 'kit' | 'city' | 'prop';
  tool: BuildTool;
  price: number;
  kind?: FurnitureKind;
  /** Matches a neighborhood prop or a glTF stem. */
  catalog?: string;
  footprint?: { width: number; depth: number };
}

export const STRUCTURE_SHELF: readonly ShelfEntry[] = [
  { id: 'wall', label: 'Wall', group: 'structure', tool: 'wall', price: MARKS.wallPerMeter },
  { id: 'slab', label: 'Floor', group: 'structure', tool: 'slab', price: MARKS.floorPerSquare },
  { id: 'room', label: 'Room', group: 'structure', tool: 'room', price: MARKS.wallPerMeter * 4 },
  { id: 'door', label: 'Door', group: 'structure', tool: 'door', price: MARKS.door },
  { id: 'window', label: 'Window', group: 'structure', tool: 'window', price: MARKS.window },
  { id: 'stairs', label: 'Stair', group: 'structure', tool: 'stairs', price: MARKS.stair },
  { id: 'roof', label: 'Roof', group: 'structure', tool: 'roof', price: MARKS.roofPerMeter },
  { id: 'foundation', label: 'Foundation', group: 'structure', tool: 'foundation', price: MARKS.foundation },
  { id: 'path', label: 'Path', group: 'structure', tool: 'path', price: MARKS.path },
  { id: 'rail', label: 'Rail', group: 'structure', tool: 'rail', price: MARKS.rail },
  { id: 'picket', label: 'Picket fence', group: 'structure', tool: 'picket', price: MARKS.picket },
  { id: 'wood-fence', label: 'Wood fence', group: 'structure', tool: 'wood-fence', price: MARKS.woodFence },
  { id: 'hedge', label: 'Hedge', group: 'structure', tool: 'hedge', price: MARKS.hedge },
  { id: 'plant', label: 'Plant', group: 'structure', tool: 'plant', price: MARKS.plant },
  { id: 'terrain', label: 'Ground', group: 'structure', tool: 'terrain', price: MARKS.terrain },
  { id: 'address', label: 'Address', group: 'structure', tool: 'address', price: MARKS.address },
  { id: 'copy', label: 'Copy room', group: 'structure', tool: 'copy', price: 0 },
  { id: 'floor', label: 'Floor', group: 'structure', tool: 'floor', price: 0 },
  { id: 'exterior', label: 'Outside', group: 'structure', tool: 'exterior', price: 0 },
  { id: 'interior', label: 'Inside', group: 'structure', tool: 'interior', price: 0 },
  { id: 'cloth', label: 'Piece', group: 'structure', tool: 'cloth', price: 0 },
  { id: 'erase', label: 'Erase', group: 'structure', tool: 'erase', price: 0 },
];

export const KIT_SHELF: readonly ShelfEntry[] = [
  { id: 'bed', label: 'Bed', group: 'kit', tool: 'bed', price: MARKS.bed, kind: 'bed', footprint: { width: 2, depth: 1.2 } },
  { id: 'pantry', label: 'Pantry', group: 'kit', tool: 'pantry', price: MARKS.food, kind: 'food_storage', footprint: { width: 0.8, depth: 0.6 } },
  { id: 'seat', label: 'Seat', group: 'kit', tool: 'seat', price: MARKS.seat, kind: 'seat', footprint: { width: 0.6, depth: 0.6 } },
  { id: 'table', label: 'Table', group: 'kit', tool: 'table', price: MARKS.table, kind: 'table', footprint: { width: 1.1, depth: 0.7 } },
  { id: 'fridge', label: 'Fridge', group: 'kit', tool: 'prop', price: MARKS.prop, kind: 'prop', catalog: 'fridge', footprint: { width: 0.7, depth: 0.68 } },
  { id: 'range', label: 'Range', group: 'kit', tool: 'prop', price: MARKS.prop, kind: 'prop', catalog: 'range', footprint: { width: 0.76, depth: 0.66 } },
  { id: 'wall-oven', label: 'Wall oven', group: 'kit', tool: 'prop', price: MARKS.prop, kind: 'prop', catalog: 'wall-oven', footprint: { width: 0.62, depth: 0.62 } },
  { id: 'dishwasher', label: 'Dishwasher', group: 'kit', tool: 'prop', price: MARKS.prop, kind: 'prop', catalog: 'dishwasher', footprint: { width: 0.6, depth: 0.6 } },
  { id: 'microwave', label: 'Microwave', group: 'kit', tool: 'prop', price: MARKS.prop, kind: 'prop', catalog: 'microwave', footprint: { width: 0.48, depth: 0.42 } },
  { id: 'sink', label: 'Sink', group: 'kit', tool: 'prop', price: MARKS.prop, kind: 'prop', catalog: 'sink', footprint: { width: 1.3, depth: 0.58 } },
  { id: 'hood', label: 'Hood', group: 'kit', tool: 'prop', price: MARKS.prop, kind: 'prop', catalog: 'hood', footprint: { width: 0.78, depth: 0.5 } },
  { id: 'bin', label: 'Bin', group: 'kit', tool: 'prop', price: MARKS.prop, kind: 'prop', catalog: 'bin', footprint: { width: 0.42, depth: 0.42 } },
  { id: 'grill', label: 'Grill', group: 'kit', tool: 'prop', price: MARKS.prop, kind: 'prop', catalog: 'lidded-grill', footprint: { width: 0.7, depth: 0.62 } },
  { id: 'step-stool', label: 'Step stool', group: 'kit', tool: 'prop', price: MARKS.prop, kind: 'prop', catalog: 'step-stool', footprint: { width: 0.42, depth: 0.3 } },
];

/**
 * The neighborhood objects that already have use points.
 * Placing one makes a resident walk to it the same day.
 */
export const CITY_SHELF: readonly ShelfEntry[] = [
  { id: 'city-larder', label: 'Larder', group: 'city', tool: 'pantry', price: MARKS.food, kind: 'food_storage', catalog: 'larder', footprint: { width: 0.78, depth: 0.7 } },
  { id: 'city-bed', label: 'Bed', group: 'city', tool: 'bed', price: MARKS.bed, kind: 'bed', catalog: 'bed', footprint: { width: 1.15, depth: 1.85 } },
  { id: 'city-desk', label: 'Writing desk', group: 'city', tool: 'desk', price: MARKS.desk, kind: 'desk', catalog: 'desk', footprint: { width: 1.05, depth: 0.58 } },
  { id: 'city-lounge', label: 'Lounge', group: 'city', tool: 'sofa', price: MARKS.sofa, kind: 'sofa', catalog: 'sofa', footprint: { width: 1.7, depth: 0.72 } },
  { id: 'city-cupboard', label: 'Cupboard', group: 'city', tool: 'cupboard', price: MARKS.cupboard, kind: 'cupboard', catalog: 'cupboard', footprint: { width: 0.7, depth: 0.55 } },
  { id: 'city-counter', label: 'Counter', group: 'city', tool: 'counter', price: MARKS.counter, kind: 'counter', catalog: 'counter', footprint: { width: 1.4, depth: 0.62 } },
  { id: 'city-bench', label: 'Bench', group: 'city', tool: 'bench', price: MARKS.bench, kind: 'bench', catalog: 'bench', footprint: { width: 1.25, depth: 0.48 } },
  { id: 'garden-bench', label: 'Garden bench', group: 'city', tool: 'prop', price: MARKS.prop, kind: 'prop', catalog: 'garden-bench', footprint: { width: 1.4, depth: 0.62 } },
];

/** Every glTF stem under public/models/props. New files show up without a code change. */
export function propsOnShelf(stems: readonly string[]): ShelfEntry[] {
  return stems.map((stem) => ({
    id: `prop-${stem}`,
    label: stem.replace(/[-_]/g, ' '),
    group: 'prop' as const,
    tool: 'prop' as const,
    price: MARKS.prop,
    kind: 'prop' as const,
    catalog: stem,
    footprint: { width: 0.6, depth: 0.6 },
  }));
}

export function buildShelf(propStems: readonly string[]): ShelfEntry[] {
  return [...STRUCTURE_SHELF, ...KIT_SHELF, ...CITY_SHELF, ...propsOnShelf(propStems)];
}

export function shelfEntry(id: string, propStems: readonly string[] = []): ShelfEntry | undefined {
  return buildShelf(propStems).find((entry) => entry.id === id);
}
