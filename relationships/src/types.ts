/**
 * Relationships for one continuous city.
 * A household is where a person lives. It is not a relationship silo,
 * and there is no lot to load or unload.
 */

export const RELATIONSHIP_SCHEMA_VERSION = 1 as const

export const DIMENSIONS = [
  'affection',
  'trust',
  'attraction',
  'respect',
  'familiarity',
  'resentment',
  'compatibility',
] as const

export type Dimension = (typeof DIMENSIONS)[number]

export type InteractionKind =
  | 'greet'
  | 'pleasant_talk'
  | 'deep_talk'
  | 'argument'
  | 'compliment'
  | 'insult'
  | 'help'
  | 'betray'
  | 'gift'
  | 'shared_meal'
  | 'shared_work'
  | 'flirt'
  | 'romance'
  | 'marry'
  | 'breakup'
  | 'jealousy'
  | 'introduce'
  | 'snub'
  | 'reassure'
  | 'distance'
  | 'reach_out'
  | 'reject_advance'
  | 'apologize'
  | 'compete'
  | 'support'
  | 'ignore'

export type Situation = 'social' | 'meal' | 'work' | 'romance' | 'help' | 'conflict'

export type Tone = 'warm' | 'neutral' | 'wary' | 'hostile' | 'admiring' | 'fond'

export type RelationshipLabel =
  | 'stranger'
  | 'acquaintance'
  | 'friendly'
  | 'close'
  | 'strained'
  | 'hostile'

/**
 * Residences are homes. Workplaces, shops, and parks belong to the city,
 * so people from different households can meet there without loading a lot.
 * These kinds line up with the rest of Hearth's single city plane.
 */
export const SHARED_PLACE_KINDS = ['workplace', 'shop', 'park'] as const
export type SharedPlaceKind = (typeof SHARED_PLACE_KINDS)[number]
export type PlaceKind = 'residence' | SharedPlaceKind

export function isSharedPlaceKind(kind: string): kind is SharedPlaceKind {
  return (SHARED_PLACE_KINDS as readonly string[]).includes(kind)
}

export interface Person {
  id: string
  /** Home household. Bonds are not grouped by this id. */
  householdId: string
  /** Trait values are about -1..1. Missing traits are treated as neutral. */
  traits: Record<string, number>
  /** Where this person is right now. One body, one city. */
  placeId: string | null
  /** Sim seconds, the same clock as the rest of the city. */
  placeSinceSeconds: number | null
}

export interface Place {
  id: string
  name: string
  kind: PlaceKind
  /** Present only for a residence. */
  householdId?: string
}

export interface Bond {
  fromId: string
  toId: string
  affection: number
  trust: number
  attraction: number
  respect: number
  familiarity: number
  resentment: number
  compatibility: number
  meetingCount: number
  firstMetPlaceId: string
  lastMetPlaceId: string
  lastSimSeconds: number
}

/** One memory of something two people did together, wherever in the city it was. */
export interface SharedMemory {
  id: string
  participantA: string
  participantB: string
  /** Who did this. Both people remember it; the other person carries the harm. */
  actorId: string
  placeId: string
  kind: InteractionKind
  simSeconds: number
  /** -1..1 */
  valence: number
  /** 0..100. Fades as city time passes. */
  intensity: number
  note: string
}

export interface CityRelationships {
  schemaVersion: typeof RELATIONSHIP_SCHEMA_VERSION
  cityId: string
  people: Person[]
  places: Place[]
  bonds: Bond[]
  memories: SharedMemory[]
  nextMemorySeq: number
}

export interface NewPerson {
  id: string
  householdId: string
  traits?: Record<string, number>
}

export interface NewPlace {
  id: string
  name: string
  kind: PlaceKind
  householdId?: string
}

export interface Interaction {
  placeId: string
  actorId: string
  targetId: string
  kind: InteractionKind
  simSeconds: number
}

export interface BehaviorContext {
  situation?: Situation
  /**
   * Place to test for co-presence. A bonus applies only when both people are
   * actually there. Naming a place does not load it.
   */
  placeId?: string
  simSeconds?: number
}

export interface BehaviorInfluence {
  actorId: string
  otherId: string
  actorHouseholdId: string
  otherHouseholdId: string
  crossHousehold: boolean
  met: boolean
  lastMetPlaceId: string | null
  willingness: number
  acceptSocial: boolean
  seekCompany: boolean
  avoid: boolean
  tone: Tone
  label: RelationshipLabel
  reasons: string[]
}

export interface InteractionResult {
  city: CityRelationships
  memory: SharedMemory
  actor: { before: BehaviorInfluence; after: BehaviorInfluence }
  target: { before: BehaviorInfluence; after: BehaviorInfluence }
}
