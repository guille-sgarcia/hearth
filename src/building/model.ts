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

export type Exterior = 'clapboard' | 'stone' | 'timber' | 'brick';

export interface WallSegment {
  id: string;
  a: Vec2;
  b: Vec2;
  thickness: number;
  height: number;
  /** Missing means clapboard. Stone is the other street-facing skin. */
  exterior?: Exterior;
  /** Missing means the ground story. */
  story?: StoryIndex;
  /** Missing means plaster. */
  interior?: InteriorFinish;
  /** Marks already taken from the purse for this wall. A kept city wall is 0. */
  paid?: number;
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
  /** Glazed is the paneled door. Plank is boarded. Sash is the multi-pane window. Casement is two tall lights. */
  style?: 'glazed' | 'plank' | 'sash' | 'casement';
  paid?: number;
}

export type FurnitureKind =
  | 'bed'
  | 'food_storage'
  | 'seat'
  | 'table'
  | 'desk'
  | 'counter'
  | 'bench'
  | 'cupboard'
  | 'sofa'
  | 'prop';

export type FloorFinish = 'oak' | 'tile' | 'painted' | 'brick';

/**
 * A walkable floor the player placed. `a` and `b` are opposite corners, in
 * household-local meters. Story 0 is the ground floor. Story 2 is the third.
 */
export interface FloorSpan {
  id: string;
  a: Vec2;
  b: Vec2;
  /** Missing means the ground story. */
  story?: StoryIndex;
  finish?: FloorFinish;
  paid?: number;
}

/** The face you see from inside the room. Paints are Hearth mixes, named for the pigment. */
export type InteriorFinish = 'plaster' | 'limewash' | 'paper' | 'board' | 'clay' | 'sage' | 'milk' | 'soot' | 'ochre';

/** Wood or cloth on a placed piece. */
export type PieceFinish = 'oak' | 'walnut' | 'cloth' | 'paint';

export type RoofCovering = 'shingle' | 'slate' | 'tile';

/** A slope color taken from a kit material. Missing keeps the authored pair on that mesh. */
export type RoofColor = 'shingle' | 'shingle-dark' | 'slate' | 'slate-dark' | 'tile' | 'grout';

export type RoofForm = 'gable' | 'shed' | 'hip' | 'flat';

/** Ground is 0. A positive story is above it. A negative story is below it. */
export type StoryIndex = number;

/**
 * A gable along `a` to `b`. The ridge is centered across `depth`.
 * `eave` is the height where the slopes meet the walls.
 */
export interface RoofSpan {
  id: string;
  a: Vec2;
  b: Vec2;
  depth: number;
  rise: number;
  eave: number;
  covering: RoofCovering;
  /** Original kit color on the slope. Tile uses the floor tile; grout is its darker pair. */
  color?: RoofColor;
  /** A stack on the ridge. Used so the stone house does not copy the clapboard one. */
  chimney?: boolean;
  /** Missing means a gable. A shed has one slope. A hip brings the ends in. */
  form?: RoofForm;
  /** A windowed box breaking the slope. */
  dormer?: boolean;
  /** Missing means the ground story. The eave rises with the story under it. */
  story?: StoryIndex;
  /** Set when the roof was generated for a closed room. */
  roomId?: string;
  paid?: number;
}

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
  /** Missing means a straight run. A return turns at a landing. */
  form?: 'straight' | 'return';
  /** Story the run starts on. Missing means the ground. */
  story?: StoryIndex;
  /** Missing means the run climbs. Down opens the story below. */
  direction?: 'up' | 'down';
  paid?: number;
}

export interface FurniturePiece {
  id: string;
  kind: FurnitureKind;
  /** Center, in household-local meters. */
  position: Vec2;
  /** Yaw in radians. This TypeScript module uses a Three.js object rotation.y. The Godot project does not. */
  rotation: number;
  footprint: { width: number; depth: number };
  story?: StoryIndex;
  finish?: PieceFinish;
  /** Shelf id for a city prop or a glTF stem under public/models/props. */
  catalog?: string;
  /** Shared by a run of counters or seats that meet along an edge. */
  join?: string;
  paid?: number;
}

export interface YardPath {
  id: string;
  a: Vec2;
  b: Vec2;
  width: number;
  paid?: number;
}

export interface YardRail {
  id: string;
  a: Vec2;
  b: Vec2;
  paid?: number;
}

/** A run of fence. Posts repeat along the span and continue below the ground. */
export interface YardFence {
  id: string;
  a: Vec2;
  b: Vec2;
  kind: 'picket' | 'wood';
  paid?: number;
}

/** A trimmed hedge run. The mesh sits on the ground and can edge a yard. */
export interface YardHedge {
  id: string;
  a: Vec2;
  b: Vec2;
  paid?: number;
}

export interface Yard {
  paths: YardPath[];
  rails: YardRail[];
  fences?: YardFence[];
  hedges?: YardHedge[];
  /** Missing means the yard is still bare ground. */
  plant?: 'lawn' | 'herb';
  plantPaid?: number;
}

/** A change to the shared city ground, in city meters, not household-local. */
export interface TerrainPatch {
  id: string;
  kind: 'rise' | 'dip' | 'terrace';
  x: number;
  z: number;
  radius: number;
  /** Meters above the street. A dip is negative. */
  height: number;
  paid?: number;
}

/** A residence claimed on empty lane ground. Other households can walk to it. */
export interface AddressClaim {
  id: string;
  name: string;
  x: number;
  z: number;
  paid?: number;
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
  /** Player-placed walkable floors. Missing on older saves. */
  floors?: FloorSpan[];
  roofs: RoofSpan[];
  /** Finish for each derived room id. Missing rooms use oak planks. */
  floorFinishes: Record<string, FloorFinish>;
  storage: Record<string, FoodStorageState>;
  beds: Record<string, BedState>;
  /** The city structure whose baked walls this shell replaces. */
  adoptedStructureId?: string;
  /** Lift under the shell. The lane beside it is not part of the pad. */
  foundation?: { height: number; paid?: number } | null;
  yard?: Yard;
  terrain?: TerrainPatch[];
  addresses?: AddressClaim[];
}

export interface BuildingIssue {
  code: string;
  message: string;
}

export type BuildingResult<T> = { ok: true; value: T } | { ok: false; issues: BuildingIssue[] };

export type BuildTool =
  | 'walk'
  | 'wall'
  | 'room'
  | 'roof'
  | 'exterior'
  | 'floor'
  | 'slab'
  | 'door'
  | 'window'
  | 'stairs'
  | 'bed'
  | 'seat'
  | 'table'
  | 'pantry'
  | 'desk'
  | 'counter'
  | 'bench'
  | 'cupboard'
  | 'sofa'
  | 'prop'
  | 'foundation'
  | 'path'
  | 'rail'
  | 'picket'
  | 'wood-fence'
  | 'hedge'
  | 'plant'
  | 'terrain'
  | 'address'
  | 'copy'
  | 'interior'
  | 'cloth'
  | 'wall-height'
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
