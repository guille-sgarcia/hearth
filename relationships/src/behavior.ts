import { findBond, memoriesBetween, requirePerson } from './city.ts'
import {
  BEHAVIOR_THRESHOLDS,
  BASE_FEELING,
} from './constants.ts'
import { compatibilityFromTraits, initialAttraction } from './compatibility.ts'
import { CityRelationshipError } from './errors.ts'
import { clamp, round4 } from './num.ts'
import type {
  BehaviorContext,
  BehaviorInfluence,
  Bond,
  CityRelationships,
  RelationshipLabel,
  SharedMemory,
  Situation,
  Tone,
} from './types.ts'

interface ScoredFeelings {
  affection: number
  trust: number
  attraction: number
  respect: number
  familiarity: number
  resentment: number
  compatibility: number
}

/**
 * How `actorId` treats `otherId` anywhere in the city.
 * Co-presence can add a small bonus. It is not required, and a place id
 * does nothing unless both people are actually standing there.
 */
export function influenceOn(
  city: CityRelationships,
  actorId: string,
  otherId: string,
  context: BehaviorContext = {},
): BehaviorInfluence {
  const actor = requirePerson(city, actorId)
  const other = requirePerson(city, otherId)
  if (actorId === otherId) {
    throw new CityRelationshipError('self', `${actorId} cannot form a relationship with themself`)
  }
  const bond = findBond(city, actorId, otherId)
  const feelings = bond ? feelingsFromBond(bond) : unmetFeelings(actor.traits, other.traits)
  const memories = bond ? memoriesBetween(city, actorId, otherId) : []
  const together =
    context.placeId !== undefined &&
    actor.placeId === context.placeId &&
    other.placeId === context.placeId
  const scored = scoreFeelings(feelings, memories, context.situation ?? 'social', together, actorId)
  const met = bond !== undefined
  const scar = memories.some(
    (memory) =>
      memory.kind === 'betray' &&
      memory.intensity >= BEHAVIOR_THRESHOLDS.scarIntensity &&
      memory.actorId !== actorId,
  )
  const avoid =
    scar ||
    feelings.resentment >= BEHAVIOR_THRESHOLDS.avoidResentment ||
    scored.willingness < BEHAVIOR_THRESHOLDS.avoidWillingness
  const acceptSocial = met && !avoid && scored.willingness >= BEHAVIOR_THRESHOLDS.acceptWillingness
  const seekCompany =
    met &&
    !avoid &&
    feelings.familiarity >= BEHAVIOR_THRESHOLDS.seekFamiliarity &&
    scored.willingness >= BEHAVIOR_THRESHOLDS.seekWillingness
  const reasons = [...scored.reasons]
  reasons.push(met ? 'met' : 'never-met')
  reasons.push(actor.householdId === other.householdId ? 'same-household' : 'cross-household')
  if (together) reasons.push('together-now')
  if (scar) reasons.push('betrayal-scar')
  const tone = chooseTone(feelings, avoid, context.situation ?? 'social')
  const label = chooseLabel(met, feelings, avoid, scored.willingness)
  return {
    actorId,
    otherId,
    actorHouseholdId: actor.householdId,
    otherHouseholdId: other.householdId,
    crossHousehold: actor.householdId !== other.householdId,
    met,
    lastMetPlaceId: bond?.lastMetPlaceId ?? null,
    willingness: scored.willingness,
    acceptSocial,
    seekCompany,
    avoid,
    tone,
    label,
    reasons: [...new Set(reasons)].sort(),
  }
}

function feelingsFromBond(bond: Bond): ScoredFeelings {
  return {
    affection: bond.affection,
    trust: bond.trust,
    attraction: bond.attraction,
    respect: bond.respect,
    familiarity: bond.familiarity,
    resentment: bond.resentment,
    compatibility: bond.compatibility,
  }
}

function unmetFeelings(actorTraits: Record<string, number>, otherTraits: Record<string, number>): ScoredFeelings {
  const compatibility = compatibilityFromTraits(actorTraits, otherTraits)
  return {
    ...BASE_FEELING,
    attraction: initialAttraction(compatibility),
    compatibility,
  }
}

function scoreFeelings(
  feelings: ScoredFeelings,
  memories: SharedMemory[],
  situation: Situation,
  together: boolean,
  viewerId: string,
): { willingness: number; reasons: string[] } {
  const reasons: string[] = []
  let raw =
    feelings.affection * 0.34 +
    feelings.trust * 0.28 +
    feelings.respect * 0.14 +
    feelings.familiarity * 0.08 +
    feelings.compatibility * 0.1 +
    feelings.attraction * 0.06 -
    feelings.resentment * 0.45

  if (
    feelings.familiarity >= BEHAVIOR_THRESHOLDS.warmthFamiliarity &&
    feelings.affection >= BEHAVIOR_THRESHOLDS.warmthAffection &&
    feelings.resentment < BEHAVIOR_THRESHOLDS.warmthResentment
  ) {
    raw += BEHAVIOR_THRESHOLDS.warmthBonus
    reasons.push('familiarity-warmth')
  }
  if (feelings.resentment >= BEHAVIOR_THRESHOLDS.strainedResentment) reasons.push('resentment')

  const recent = [...memories]
    .sort((a, b) => a.simSeconds - b.simSeconds || a.id.localeCompare(b.id))
    .slice(-6)
  recent.forEach((memory, index) => {
    const recency = 1 - (recent.length - 1 - index) * 0.12
    const weight = memory.actorId === viewerId && memory.valence < 0 ? 0.25 : 1
    const contribution =
      memory.valence * weight * (memory.intensity / 100) * BEHAVIOR_THRESHOLDS.memoryScale * recency
    raw += contribution
    if (Math.abs(contribution) >= 3) reasons.push(`memory:${memory.kind}`)
  })

  if (situation === 'meal' && recent.some((memory) => memory.kind === 'shared_meal' && memory.intensity >= 15)) {
    raw += 6
    reasons.push('memory:shared_meal')
  }
  if (situation === 'work' && recent.some((memory) => memory.kind === 'shared_work' && memory.intensity >= 15)) {
    raw += 5
    reasons.push('memory:shared_work')
  }
  if (situation === 'romance' && recent.some((memory) => memory.kind === 'reject_advance' && memory.intensity >= 20)) {
    raw -= 8
    reasons.push('memory:reject_advance')
  }
  if (situation === 'romance' && recent.some((memory) => memory.kind === 'breakup' && memory.intensity >= 20 && memory.actorId !== viewerId)) {
    raw -= 10
    reasons.push('memory:breakup')
  }
  if (together) raw += BEHAVIOR_THRESHOLDS.togetherBonus

  const willingness = round4(clamp(raw, 0, 100) / 100)
  return { willingness, reasons }
}

function chooseTone(feelings: ScoredFeelings, avoid: boolean, situation: Situation): Tone {
  if (feelings.resentment >= BEHAVIOR_THRESHOLDS.hostileResentment) return 'hostile'
  if (avoid || feelings.resentment >= BEHAVIOR_THRESHOLDS.strainedResentment) return 'wary'
  if (
    situation === 'romance' &&
    feelings.attraction >= 55 &&
    feelings.affection >= 40 &&
    feelings.resentment < 20
  ) {
    return 'fond'
  }
  if (feelings.respect >= 70 && feelings.respect >= feelings.affection && feelings.respect >= feelings.trust) {
    return 'admiring'
  }
  if (feelings.affection >= 55 && feelings.trust >= 45) return 'warm'
  return 'neutral'
}

function chooseLabel(
  met: boolean,
  feelings: ScoredFeelings,
  avoid: boolean,
  willingness: number,
): RelationshipLabel {
  if (!met) return 'stranger'
  if (
    feelings.resentment >= BEHAVIOR_THRESHOLDS.hostileResentment ||
    (avoid && feelings.resentment >= BEHAVIOR_THRESHOLDS.avoidResentment)
  ) {
    return 'hostile'
  }
  if (feelings.resentment >= BEHAVIOR_THRESHOLDS.strainedResentment || (avoid && met)) return 'strained'
  if (willingness >= BEHAVIOR_THRESHOLDS.seekWillingness && !avoid) return 'close'
  if (willingness >= BEHAVIOR_THRESHOLDS.acceptWillingness && !avoid) return 'friendly'
  return 'acquaintance'
}
