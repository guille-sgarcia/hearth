import { findBond, memoriesBetween } from './city.ts'
import type { CityRelationships, SharedMemory } from './types.ts'

/** Feelings that still count as a romance, once a welcome memory exists. */
export const ROMANCE = {
  affection: 40,
  attraction: 35,
  resentment: 20,
} as const

/** Trust the existing partner loses when a romance happens in front of them. */
export const JEALOUSY_TRUST_LOSS = 24
/** Trust a reassurance gives back to the partner who was jealous. */
export const REASSURE_TRUST_RESTORE = 28

/**
 * True when the latest romance or breakup memory is a welcome romance
 * and both people still feel enough affection and attraction, without a grudge.
 */
export function romanticWith(city: CityRelationships, a: string, b: string): boolean {
  const latest = latestRomanceMemory(city, a, b)
  if (!latest || latest.kind !== 'romance' || latest.valence <= 0) return false
  const left = findBond(city, a, b)
  const right = findBond(city, b, a)
  if (!left || !right) return false
  return [left, right].every(
    (bond) =>
      bond.affection >= ROMANCE.affection &&
      bond.attraction >= ROMANCE.attraction &&
      bond.resentment < ROMANCE.resentment,
  )
}

/** True after a wedding, until something else is recorded as the latest marriage memory. */
export function marriedWith(city: CityRelationships, a: string, b: string): boolean {
  const latest = latestOf(city, a, b, ['marry'])
  return latest?.kind === 'marry' && latest.valence > 0
}

/**
 * A partner saw a romance, and nobody has reassured them since.
 * The shared seat stays refused until that later reassurance.
 */
export function jealousOf(city: CityRelationships, a: string, b: string): boolean {
  const latest = latestOf(city, a, b, ['jealousy', 'reassure'])
  return latest?.kind === 'jealousy' && latest.intensity >= 20
}

/** They were introduced, so a gathering can include them before real friendship. */
export function introduced(city: CityRelationships, a: string, b: string): boolean {
  return memoriesBetween(city, a, b).some((memory) => memory.kind === 'introduce' && memory.valence > 0 && memory.intensity >= 15)
}

/** A snub blocks a visit and a guest list spot while the memory is still sharp. */
export function snubbed(city: CityRelationships, a: string, b: string): boolean {
  return memoriesBetween(city, a, b).some((memory) => memory.kind === 'snub' && memory.intensity >= 20)
}

/** A romance that is taking space does not turn into a home visit. */
export function takingSpace(city: CityRelationships, a: string, b: string): boolean {
  const latest = latestOf(city, a, b, ['distance', 'reach_out'])
  return latest?.kind === 'distance' && latest.intensity >= 15
}

export function latestRomanceMemory(city: CityRelationships, a: string, b: string): SharedMemory | null {
  const memories = memoriesBetween(city, a, b)
    .filter((memory) => memory.kind === 'romance' || memory.kind === 'breakup')
    .sort((left, right) => left.simSeconds - right.simSeconds || left.id.localeCompare(right.id))
  return memories.at(-1) ?? null
}

function latestOf(city: CityRelationships, a: string, b: string, kinds: SharedMemory['kind'][]): SharedMemory | null {
  const memories = memoriesBetween(city, a, b)
    .filter((memory) => kinds.includes(memory.kind))
    .sort((left, right) => left.simSeconds - right.simSeconds || left.id.localeCompare(right.id))
  return memories.at(-1) ?? null
}
