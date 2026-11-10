export const NEED_IDS = [
  'appetite',
  'stamina',
  'relief',
  'freshness',
  'company',
  'spark',
  'comfort',
  'purpose',
] as const;

export type NeedId = (typeof NEED_IDS)[number];

export type NeedValues = Record<NeedId, number>;

/** Places on the single city plane. The first three match the household economy. */
export type PlaceKind = 'residence' | 'workplace' | 'shop' | 'commons';

export interface CityPoint {
  x: number;
  z: number;
}

export interface CityPlace {
  id: string;
  name: string;
  kind: PlaceKind;
  /** Meters on the city plane. Y is up; the ground axes are x and z. */
  x: number;
  z: number;
  /** Inside this radius the person is at the place. */
  radius: number;
  /** Street node the door opens onto. Used when the city has a walk network. */
  gateNodeId?: string;
}

export interface WalkNode {
  id: string;
  x: number;
  z: number;
}

/** A directed street. Omit `meters` to use the horizontal distance. */
export interface WalkLink {
  from: string;
  to: string;
  meters?: number;
}

/** A room on the city plane. Bounds are closed and axis-aligned. */
export interface FloorRoom {
  id: string;
  placeId: string;
  name: string;
  minX: number;
  minZ: number;
  maxX: number;
  maxZ: number;
}

/**
 * A passage between two rooms, or between a room and the street.
 * One side may be `outside`. The point is the place a walker steps through.
 */
export interface Doorway {
  id: string;
  x: number;
  z: number;
  a: string;
  b: string;
}

/** Where an action is performed: a bed, a pantry, a desk, a chair. */
export interface RoomSpot {
  id: string;
  placeId: string;
  roomId: string;
  name: string;
  x: number;
  z: number;
}

/** Rooms, doors, and use-spots sharing the city plane. Omit on a city that has no interiors yet. */
export interface InteriorMap {
  rooms: FloorRoom[];
  doors: Doorway[];
  spots: RoomSpot[];
}

/** A solid wall span. Gaps are open intervals along the wall, doorways the walker may use. */
export interface SolidWall {
  axis: 'x' | 'z';
  /** The constant coordinate. For `z`, this is the wall's z. */
  at: number;
  from: number;
  to: number;
  gaps: readonly (readonly [number, number])[];
}

export interface CompiledRooms {
  rooms: Map<string, FloorRoom>;
  doors: Map<string, Doorway>;
  spots: Map<string, RoomSpot>;
  nodes: Map<string, WalkNode>;
  out: Map<string, { to: string; meters: number }[]>;
}

/**
 * One continuous city. Homes, workplaces, shops, and commons share this plane.
 * A lot, scene, or second coordinate space is rejected.
 */
export interface CityMap {
  places: CityPlace[];
  walk: WalkNode[];
  links: WalkLink[];
  interiors?: InteriorMap;
}

export interface CompiledCity {
  readonly compiled: true;
  places: Map<string, CityPlace>;
  nodes: Map<string, WalkNode>;
  out: Map<string, { to: string; meters: number }[]>;
  interior: CompiledRooms | null;
}

export interface RouteSegment {
  from: CityPoint;
  to: CityPoint;
  meters: number;
}

export interface Route {
  destinationId: string | null;
  /**
   * When set, the walk ends on this spot inside a room.
   * When null, arriving anywhere inside the place radius is enough.
   */
  spotId: string | null;
  segments: RouteSegment[];
  meters: number;
  points: CityPoint[];
}

export interface ScheduleBlock {
  id: string;
  placeId: string;
  actionTag: string;
  /** Seconds after local midnight, half-open. `start > end` wraps past midnight. */
  startSeconds: number;
  endSeconds: number;
  /** Weekdays 0–6 from epoch day 0. Omit to repeat every day. */
  days?: number[];
  priority: number;
  leadSeconds?: number;
}

export interface Affordance {
  id: string;
  placeId: string;
  tags: string[];
  durationSeconds: number;
  /** Satisfaction added when the action completes. Negative values drain a need. */
  effects: Partial<NeedValues>;
  /** Household marks. Leave unset for an action that does not spend money. */
  marksCost?: number;
  /** `household` is usable only by someone whose home is that residence. */
  access?: 'public' | 'household';
  householdPlaceId?: string;
  /** Daily opening window. Same half-open clock as a schedule block, without weekdays. */
  open?: { startSeconds: number; endSeconds: number };
  /**
   * Use-spot inside the place. When set, the walk continues through doorways
   * to this spot instead of stopping on the place radius.
   */
  spotId?: string;
}

export interface Personality {
  needWeights?: Partial<NeedValues>;
  scheduleWeight?: number;
  /** Keep the previous choice when it is within this many utility points of the best. */
  stickiness?: number;
  /** A need at or below this interrupts travel and the current action. */
  criticalThreshold?: number;
  /** Utility removed per minute of walking. */
  travelWeight?: number;
  /** 0 is indifferent to the hour. 1 delays sleep pressure at night and raises it in the morning. */
  nightOwl?: number;
}

export interface ResolvedPersonality {
  needWeights: NeedValues;
  scheduleWeight: number;
  stickiness: number;
  criticalThreshold: number;
  travelWeight: number;
  nightOwl: number;
}

export type GoalKind = 'satisfy_need' | 'keep_schedule' | 'idle';
export type MindPhase = 'idle' | 'travel' | 'perform';

export interface Goal {
  kind: GoalKind;
  needId: NeedId | null;
  blockId: string | null;
  placeId: string | null;
  actionId: string | null;
  phase: MindPhase;
}

export type RejectReason = 'unknown-place' | 'unreachable' | 'closed' | 'purse' | 'household';

export interface ActionScore {
  actionId: string | null;
  eligible: boolean;
  reject?: RejectReason;
  score: number;
  needUtility: number;
  scheduleUtility: number;
  socialUtility: number;
  travelMeters: number;
  travelSeconds: number;
  travelCost: number;
  motiveNeed: NeedId | null;
  blockId: string | null;
  destinationId: string | null;
}

export interface Decision {
  goal: Goal;
  actionId: string | null;
  placeId: string | null;
  phase: MindPhase;
  route: Route;
  scores: ActionScore[];
}

export interface MindState {
  schemaVersion: 1;
  personId: string;
  homePlaceId: string;
  x: number;
  z: number;
  needs: NeedValues;
  phase: MindPhase;
  goal: Goal | null;
  route: Route | null;
  metersAlong: number;
  actionId: string | null;
  secondsOnAction: number;
  actionDuration: number;
  pendingEffects: Partial<NeedValues> | null;
  pendingBlockId: string | null;
  pendingPlaceId: string | null;
  /** Block id -> sim second the block was last kept. */
  scheduleKeptAt: Record<string, number>;
  commitment: { actionId: string | null } | null;
}

export interface DecisionContext {
  simSecond: number;
  city: CityMap;
  actions: readonly Affordance[];
  schedule: readonly ScheduleBlock[];
  personality?: Personality;
  /** Household marks still available. Omit when the economy module is not wired. */
  marks?: number;
  /**
   * Action ids the economy module already approved (`openActions`).
   * When set, a priced action absent from the list is refused.
   */
  spendableActionIds?: readonly string[];
  /** Extra utility per action id, supplied by the relationship module. */
  socialBias?: Readonly<Record<string, number>>;
  decayPerSecond?: Partial<NeedValues>;
  /** Ground speed. Defaults to a walking pace. */
  walkMetersPerSecond?: number;
}

export interface MindEvent {
  second: number;
  type: 'choose' | 'arrive' | 'complete' | 'interrupt';
  x: number;
  z: number;
  actionId: string | null;
  placeId: string | null;
  decision: Decision | null;
}

export interface AdvanceResult {
  state: MindState;
  events: MindEvent[];
}

export const MIND_SCHEMA_VERSION = 1 as const;

export const PLACE_KINDS: readonly PlaceKind[] = ['residence', 'workplace', 'shop', 'commons'];

export const DEFAULT_NEED = 80;

export const DEFAULT_WALK_METERS_PER_SECOND = 1.4;

/** Utility subtracted for each minute spent walking. */
export const DEFAULT_TRAVEL_WEIGHT = 0.004;

export const DEFAULT_CRITICAL = 15;

export const DEFAULT_STICKINESS = 0.05;

export const HOUR_SIM_SECONDS = 60 * 60;

export const DAY_SIM_SECONDS = 24 * HOUR_SIM_SECONDS;

export const WEEK_SIM_SECONDS = 7 * DAY_SIM_SECONDS;
