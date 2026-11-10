import { findBond, memoriesBetween } from './city.ts'
import type { CityRelationships, SharedMemory } from './types.ts'

/** Feelings that still count as a romance, once a welcome memory exists. */
export const ROMANCE = {
  affection: 40,
  attraction: 35,
  resentment: 20,
} as const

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

export function latestRomanceMemory(city: CityRelationships, a: string, b: string): SharedMemory | null {
  const memories = memoriesBetween(city, a, b)
    .filter((memory) => memory.kind === 'romance' || memory.kind === 'breakup')
    .sort((left, right) => left.simSeconds - right.simSeconds || left.id.localeCompare(right.id))
  return memories.at(-1) ?? null
}
