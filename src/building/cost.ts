import type {
  AddressClaim,
  FurnitureKind,
  FurniturePiece,
  HouseholdModel,
  Opening,
  RoofSpan,
  FloorSpan,
  StairRun,
  TerrainPatch,
  WallSegment,
  YardFence,
  YardPath,
  YardHedge,
  YardRail,
} from './model.ts';
import { dist } from './geom.ts';

/** Marks, kept small enough that a household purse can start a room. */
export const MARKS = {
  wallPerMeter: 2,
  door: 8,
  window: 6,
  stair: 14,
  floorPerSquare: 2,
  roofPerMeter: 3,
  hip: 4,
  dormer: 6,
  chimney: 5,
  bed: 12,
  food: 10,
  seat: 4,
  table: 6,
  desk: 8,
  counter: 7,
  bench: 4,
  cupboard: 9,
  sofa: 8,
  prop: 5,
  foundation: 10,
  path: 3,
  rail: 4,
  picket: 6,
  woodFence: 5,
  hedge: 4,
  plant: 5,
  terrain: 8,
  address: 15,
} as const;

export function wallPrice(wall: Pick<WallSegment, 'a' | 'b'>): number {
  return Math.max(MARKS.wallPerMeter, Math.round(dist(wall.a, wall.b) * MARKS.wallPerMeter));
}

export function openingPrice(opening: Pick<Opening, 'kind'>): number {
  return opening.kind === 'door' ? MARKS.door : MARKS.window;
}

export function stairPrice(): number {
  return MARKS.stair;
}

export function floorPrice(span: Pick<FloorSpan, 'a' | 'b'>): number {
  const area = Math.abs(span.b.x - span.a.x) * Math.abs(span.b.z - span.a.z);
  return Math.max(4, Math.round(area * MARKS.floorPerSquare));
}

export function roofPrice(roof: Pick<RoofSpan, 'a' | 'b' | 'form' | 'dormer' | 'chimney'>): number {
  const span = Math.max(1, Math.round(dist(roof.a, roof.b) * MARKS.roofPerMeter));
  return span + (roof.form === 'hip' ? MARKS.hip : 0) + (roof.dormer ? MARKS.dormer : 0) + (roof.chimney ? MARKS.chimney : 0);
}

export function furniturePrice(kind: FurnitureKind): number {
  if (kind === 'bed') return MARKS.bed;
  if (kind === 'food_storage') return MARKS.food;
  if (kind === 'table') return MARKS.table;
  if (kind === 'desk') return MARKS.desk;
  if (kind === 'counter') return MARKS.counter;
  if (kind === 'bench') return MARKS.bench;
  if (kind === 'cupboard') return MARKS.cupboard;
  if (kind === 'sofa') return MARKS.sofa;
  if (kind === 'prop') return MARKS.prop;
  return MARKS.seat;
}

export function pathPrice(): number {
  return MARKS.path;
}

export function railPrice(): number {
  return MARKS.rail;
}

export function fencePrice(kind: YardFence['kind']): number {
  return kind === 'picket' ? MARKS.picket : MARKS.woodFence;
}

export function hedgePrice(): number {
  return MARKS.hedge;
}

export function piecePaid(piece: { paid?: number }, price: number): number {
  return piece.paid ?? price;
}

/** Marks already taken for this shell. Kept city walls store paid 0. */
export function chargedTotal(model: HouseholdModel): number {
  let sum = 0;
  for (const wall of model.walls) sum += wall.paid ?? 0;
  for (const opening of model.openings) sum += opening.paid ?? 0;
  for (const stair of model.stairs) sum += stair.paid ?? 0;
  for (const floor of model.floors ?? []) sum += floor.paid ?? 0;
  for (const roof of model.roofs ?? []) sum += roof.paid ?? 0;
  for (const piece of model.furniture) sum += piece.paid ?? 0;
  sum += model.foundation?.paid ?? 0;
  for (const path of model.yard?.paths ?? []) sum += path.paid ?? 0;
  for (const rail of model.yard?.rails ?? []) sum += rail.paid ?? 0;
  for (const fence of model.yard?.fences ?? []) sum += fence.paid ?? 0;
  for (const hedge of model.yard?.hedges ?? []) sum += hedge.paid ?? 0;
  sum += model.yard?.plantPaid ?? 0;
  for (const patch of model.terrain ?? []) sum += patch.paid ?? 0;
  for (const claim of model.addresses ?? []) sum += claim.paid ?? 0;
  return sum;
}

export function withPaid<T extends { paid?: number }>(piece: T, paid: number): T {
  return { ...piece, paid };
}

export type Priced =
  | WallSegment
  | Opening
  | StairRun
  | RoofSpan
  | FurniturePiece
  | YardFence
  | YardPath
  | YardRail
  | YardHedge
  | TerrainPatch
  | AddressClaim;
