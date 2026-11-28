export { CityRelationshipError } from './errors.ts'
export { compatibilityFromTraits } from './compatibility.ts'
export { BEHAVIOR_THRESHOLDS } from './constants.ts'
export {
  addPerson,
  addPlace,
  areCoPresent,
  arrive,
  bondsCrossingHouseholds,
  coPresent,
  createCity,
  getBond,
  getPerson,
  getPlace,
  listBonds,
  listPeople,
  listPlaces,
  memoriesBetween,
  peopleInHousehold,
  setHomeHousehold,
} from './city.ts'
export { influenceOn } from './behavior.ts'
export {
  NEIGHBORHOOD,
  arrangeNeighborhood,
  describeScene,
  planGathering,
  renderNeighborhoodSvg,
} from './neighborhood.ts'
export type {
  Avoidance,
  GatheringExclusion,
  GatheringGuest,
  HostedGathering,
  NeighborhoodHome,
  NeighborhoodMap,
  NeighborhoodPlace,
  NeighborhoodScene,
  Jealousy,
  Parting,
  Posture,
  Presence,
  RomancePair,
  SeatSpot,
  SharedHome,
  Seating,
  SittingTogether,
  Visit,
} from './neighborhood.ts'
export {
  JEALOUSY_TRUST_LOSS,
  REASSURE_TRUST_RESTORE,
  introduced,
  jealousOf,
  marriedWith,
  romanticWith,
  snubbed,
  takingSpace,
} from './romance.ts'
export { advanceCity, applyInteraction } from './interactions.ts'
export { deserializeCity, loadCity, saveCity, serializeCity } from './persist.ts'
export { RELATIONSHIP_SCHEMA_VERSION, SHARED_PLACE_KINDS, isSharedPlaceKind } from './types.ts'
export type {
  BehaviorContext,
  BehaviorInfluence,
  Bond,
  CityRelationships,
  Interaction,
  InteractionKind,
  InteractionResult,
  NewPerson,
  NewPlace,
  Person,
  Place,
  PlaceKind,
  RelationshipLabel,
  SharedMemory,
  SharedPlaceKind,
  Situation,
  Tone,
} from './types.ts'
