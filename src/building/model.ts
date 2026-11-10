/**
 * Household shell edited inside the continuous city.
 * Coordinates are meters. X and Z are the ground plane, Y is up.
 * `cityAnchor` places the shell in the same space the resident walks.
 * There is no lot id and no scene to load.
 */

export const BUILDING_SCHEMA = 1 as const;

export interface Vec2 {
  x: number;
  z: number;
}

export interface CityAnchor {
  x: number;
  z: number;
  yaw: number;
}

export interface WallSegment {
  id: string;
  a: Vec2;
  b: Vec2;
  thickness: number;
  height: number;
}

export type OpeningKind = 'door' | 'window';

export interface Opening {
  id: string;
  wallId: string;
  kind: OpeningKind;
  /** Meters from endpoint `a` to the near jamb. */
  along: number;
  width: number;
  height: number;
  /** Meters from the floor. Doors sit on the floor. */
  sill: number;
}

export type FurnitureKind = 'bed' | 'food_storage' | 'seat' | 'table';

export type FloorFinish = 'oak' | 'tile' | 'painted';

/** A straight run. Local +X is the climb, from the bottom of the first step. */
export interface StairRun {
  id: string;
  /** Center of the footprint, in household-local meters. */
  position: Vec2;
  rotation: number;
  width: number;
  /** Horizontal length of the run. */
  run: number;
  /** Total rise. */
  rise: number;
  steps: number;
}

export interface FurniturePiece {
  id: string;
  kind: FurnitureKind;
  /** Center, in household-local meters. */
  position: Vec2;
  /** Yaw in radians, same convention as a Three.js object rotation.y. */
  rotation: number;
  footprint: { width: number; depth: number };
}

export interface StoredFood {
  id: string;
  name: string;
  portions: number;
}

export interface FoodStorageState {
  capacity: number;
  items: StoredFood[];
}

export interface BedState {
  occupantId: string | null;
  /** Energy returned to the sleeper per simulated minute. */
  restPerMinute: number;
}

export interface HouseholdModel {
  schema: typeof BUILDING_SCHEMA;
  id: string;
  /** City place this shell belongs to, when the city catalog is present. */
  residencePlaceId: string;
  cityAnchor: CityAnchor;
  walls: WallSegment[];
  openings: Opening[];
  furniture: FurniturePiece[];
  stairs: StairRun[];
  /** Finish for each derived room id. Missing rooms use oak planks. */
  floorFinishes: Record<string, FloorFinish>;
  storage: Record<string, FoodStorageState>;
  beds: Record<string, BedState>;
}

export interface BuildingIssue {
  code: string;
  message: string;
}

export type BuildingResult<T> = { ok: true; value: T } | { ok: false; issues: BuildingIssue[] };

export type BuildTool =
  | 'walk'
  | 'wall'
  | 'floor'
  | 'door'
  | 'window'
  | 'stairs'
  | 'bed'
  | 'seat'
  | 'table'
  | 'pantry'
  | 'erase';

export function issue(code: string, message: string): BuildingIssue {
  return { code, message };
}

export function fail(code: string, message: string): BuildingResult<never> {
  return { ok: false, issues: [issue(code, message)] };
}

export function cloneModel(model: HouseholdModel): HouseholdModel {
  return structuredClone(model);
}
