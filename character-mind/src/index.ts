/**
 * Local utility decisions for people who live in one continuous city.
 *
 * Needs decay, schedules pull someone toward a place anywhere in the city,
 * and the chosen errand walks the street graph and then the rooms of that
 * building, through doorways, to the bed, pantry, desk, or chair.
 * Routine choices are pure functions of that state. This module never calls
 * a language model and never loads a separate lot.
 */
export { advanceMind, cloneMind, createMind } from './advance.ts';
export { boundaryPoint, compileCity, distance, isInsidePlace, placeById, placeContaining } from './city.ts';
export { decide, decideWithCity } from './decide.ts';
export { MindInputError } from './errors.ts';
export {
  DEFAULT_DECAY_PER_HOUR,
  DEFAULT_DECAY_PER_SECOND,
  blankNeeds,
  decayNeeds,
  fillNeeds,
  needUrgency,
  staminaTimeFactor,
  worstCritical,
} from './needs.ts';
export { findRoomRoute, findRoute, finishRoute, pointAlong, routeFor } from './pathing.ts';
export { OUTSIDE, roomsAt, segmentHitsWall } from './rooms.ts';
export { LANE_MORNING, LANE_WALLS, laneActions, laneCity, laneResidents, laneWorkBlock } from './lane.ts';
export { dayActions, dayPeople, formatDay, runDay } from './day.ts';
export { personalityFromTraits, resolvePersonality, resolveWalkSpeed } from './personality.ts';
export { canonicalMind, parseMind, serializeMind } from './schema.ts';
export { activeWindow } from './schedule.ts';
export { scoreActions } from './score.ts';
export { assertSimSecond, dayIndex, hourOfDay, inTimeWindow, secondOfDay, weekday } from './time.ts';
export {
  DAY_SIM_SECONDS,
  DEFAULT_CRITICAL,
  DEFAULT_NEED,
  DEFAULT_STICKINESS,
  DEFAULT_TRAVEL_WEIGHT,
  DEFAULT_WALK_METERS_PER_SECOND,
  HOUR_SIM_SECONDS,
  MIND_SCHEMA_VERSION,
  NEED_IDS,
  PLACE_KINDS,
  WEEK_SIM_SECONDS,
} from './types.ts';

export type {
  ActionScore,
  AdvanceResult,
  Affordance,
  CityMap,
  CityPlace,
  CityPoint,
  CompiledCity,
  CompiledRooms,
  Doorway,
  FloorRoom,
  InteriorMap,
  RoomSpot,
  SolidWall,
  Decision,
  DecisionContext,
  Goal,
  GoalKind,
  MindEvent,
  MindPhase,
  MindState,
  NeedId,
  NeedValues,
  Personality,
  PlaceKind,
  RejectReason,
  ResolvedPersonality,
  Route,
  RouteSegment,
  ScheduleBlock,
  WalkLink,
  WalkNode,
} from './types.ts';

export type { LaneResident } from './lane.ts';
export type { DayLeg, DayPerson } from './day.ts';
