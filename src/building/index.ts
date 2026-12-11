/**
 * In-world household building for Hearth.
 *
 * The shell lives at `cityAnchor` on the city plane (meters, Y up). Edits rebuild
 * meshes inside the city object the resident is already walking. Nothing here
 * loads a lot or swaps scenes. Freeform walls close into rooms; doors and windows
 * punch those walls; a bed sleeps one resident; a pantry stores food.
 *
 * Mount the result with `syncHouseholdView(city, model, assets)` on the streaming city scene.
 * Walls, floors, doors, windows, stairs, roofs, and furniture are edited in that same scene.
 * A wall is clapboard, stone, timber, or brick. A straight wall run can change height.
 * A roof is a gable, a shed, a hip, or flat, in shingle, slate, or tile, on the story being viewed.
 * The kit is still growing.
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
  Exterior,
  FloorFinish,
  FloorSpan,
  FurnitureKind,
  FurniturePiece,
  HouseholdModel,
  Opening,
  OpeningKind,
  RoofColor,
  RoofCovering,
  RoofSpan,
  StairRun,
  StoredFood,
  Vec2,
  WallSegment,
} from './model.ts';
export { deriveRooms, migrateRoomIds, roomFinish } from './rooms.ts';
export type { Room } from './rooms.ts';
export { brickHouse, createHousehold, sampleHousehold, stoneNeighbor, timberHouse } from './sample.ts';
export { BuildingSession } from './session.ts';
export {
  tryAddFurniture,
  tryAddOpening,
  tryAddRoom,
  tryAddRoof,
  tryAddFloor,
  tryAddStair,
  tryAddWall,
  tryRemoveFurniture,
  tryRemoveOpening,
  tryRemoveRoof,
  tryRemoveFloor,
  tryRemoveStair,
  tryRemoveWall,
  trySetExterior,
  trySetFloor,
  trySetOpeningStyle,
  trySetRoofColor,
  trySetRoofCovering,
  trySetRoofForm,
  trySetStairForm,
  trySetStoryRoofColor,
  trySetStoryRoofCovering,
  trySetStoryRoofForm,
  trySetWallRunHeight,
  wallRun,
} from './validate.ts';
export { ensureCityWalkSurface, syncHouseholdView } from './view.ts';
export { MARKS, chargedTotal, floorPrice, furniturePrice, roofPrice, stairPrice, wallPrice } from './cost.ts';
export { buildShelf, propsOnShelf, CITY_SHELF, KIT_SHELF, STRUCTURE_SHELF } from './catalog.ts';
export { applyEdit, redoEdit, undoEdit } from './play.ts';
export { fieldFromModel, liveBlocked, publishModel, terrainHeight } from './occupy.ts';
export { canonicalFloorY, coverClosedRooms, EXTERIOR_GROUND, MAX_STORY, raiseForStair, STORY_HEIGHT, UPPER_SLAB_TOP } from './stories.ts';
export {
  tryAddFence,
  tryAddHedge,
  tryAddPath,
  tryAddRail,
  tryAddTerrain,
  tryClaimAddress,
  tryCopyRoom,
  tryJoinNeighbors,
  tryMoveFurniture,
  tryMoveOpeningAlong,
  tryMoveStair,
  tryMoveWallEnd,
  trySetChimney,
  trySetDormer,
  trySetFoundation,
  trySetInterior,
  trySetPieceFinish,
  trySetPlant,
} from './revise.ts';

import type { HouseholdModel } from './model.ts';
import { BUILDING_SCHEMA } from './model.ts';
import { migrateRoomIds } from './rooms.ts';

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
  const house = model as HouseholdModel;
  if (!Array.isArray(house.stairs)) house.stairs = [];
  if (!Array.isArray(house.floors)) house.floors = [];
  if (!Array.isArray(house.roofs)) house.roofs = [];
  if (!house.floorFinishes || typeof house.floorFinishes !== 'object') house.floorFinishes = {};
  migrateRoomIds(house);
  return house;
}
