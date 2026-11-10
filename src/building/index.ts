/**
 * In-world household building for Hearth.
 *
 * The shell lives at `cityAnchor` on the city plane (meters, Y up). Edits rebuild
 * meshes inside the city object the resident is already walking. Nothing here
 * loads a lot or swaps scenes. Freeform walls close into rooms; doors and windows
 * punch those walls; a bed sleeps one resident; a pantry stores food.
 *
 * Mount the result with `syncHouseholdView(city, model, assets)` on the streaming city scene.
 * `loadBuildingAssets` reads the glTF Blender exports. The Cinder Lane sample sits at
 * the origin, the residence place `cinder-lane-house`.
 */

export { loadBuildingAssets, BUILDING_ASSET_FILES } from './assets.ts';
export type { BuildingAssets } from './assets.ts';
export { pointBlockedInCity, slideInCity } from './collision.ts';
export { centroid, cityToLocal, dist, localToCity, pointInPolygon, polygonArea } from './geom.ts';
export { nearestFurniture, sleepInBed, storeFood, takeFood, wakeFromBed } from './interact.ts';
export type { SleepValue, TakeValue } from './interact.ts';
export { BUILDING_SCHEMA, cloneModel } from './model.ts';
export type {
  BedState,
  BuildTool,
  BuildingIssue,
  BuildingResult,
  CityAnchor,
  FoodStorageState,
  FurnitureKind,
  FurniturePiece,
  HouseholdModel,
  Opening,
  OpeningKind,
  StoredFood,
  Vec2,
  WallSegment,
} from './model.ts';
export { deriveRooms } from './rooms.ts';
export type { Room } from './rooms.ts';
export { createHousehold, sampleHousehold } from './sample.ts';
export { BuildingSession } from './session.ts';
export { tryAddFurniture, tryAddOpening, tryAddWall, tryRemoveFurniture, tryRemoveWall } from './validate.ts';
export { ensureCityWalkSurface, syncHouseholdView } from './view.ts';

import type { HouseholdModel } from './model.ts';
import { BUILDING_SCHEMA } from './model.ts';

export function serializeBuilding(model: HouseholdModel): string {
  return JSON.stringify(model);
}

function isPoint(value: unknown): value is { x: number; z: number } {
  if (!value || typeof value !== 'object') return false;
  const point = value as { x?: unknown; z?: unknown };
  return typeof point.x === 'number' && typeof point.z === 'number';
}

export function deserializeBuilding(raw: string): HouseholdModel {
  const data: unknown = JSON.parse(raw);
  if (!data || typeof data !== 'object') throw new Error('Invalid building save');
  const model = data as Partial<HouseholdModel>;
  if (model.schema !== BUILDING_SCHEMA) throw new Error('Unsupported building schema');
  if (typeof model.id !== 'string' || typeof model.residencePlaceId !== 'string') throw new Error('Invalid building save');
  if (!model.cityAnchor || typeof model.cityAnchor !== 'object') throw new Error('Invalid building save');
  if (!isPoint(model.cityAnchor) || typeof model.cityAnchor.yaw !== 'number') throw new Error('Invalid building save');
  if (!Array.isArray(model.walls) || !Array.isArray(model.openings) || !Array.isArray(model.furniture)) {
    throw new Error('Invalid building save');
  }
  if (!model.storage || !model.beds) throw new Error('Invalid building save');
  return model as HouseholdModel;
}
