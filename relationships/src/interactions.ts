import { influenceOn } from './behavior.ts'
import {
  clone,
  findBond,
  newPairBonds,
  requirePerson,
  requirePlace,
} from './city.ts'
import {
  AFFECTION_DRIFT_PER_HOUR,
  BEHAVIOR_THRESHOLDS,
  INTERACTION_RULES,
  MEMORY_CAP_PER_PAIR,
  MEMORY_FADE_PER_HOUR,
  RESENTMENT_DECAY_PER_HOUR,
  situationFor,
} from './constants.ts'
import type { FeelingDelta } from './constants.ts'
import { CityRelationshipError } from './errors.ts'
import { orderedPair } from './compatibility.ts'
import {
  JEALOUSY_TRUST_LOSS,
  REASSURE_TRUST_RESTORE,
  jealousOf,
  marriedWith,
  romanticWith,
  takingSpace,
} from './romance.ts'
import { nudge, round2 } from './num.ts'
import { assertMinute } from './check.ts'
import type { Bond, CityRelationships, Interaction, InteractionResult, Place, SharedMemory } from './types.ts'

/**
 * Record a meeting where both people already are.
 * Call `arrive` as they move through the city; this does not teleport them
 * and does not switch lots. The returned city is the whole city, not a household.
 */
export function applyInteraction(city: CityRelationships, interaction: Interaction): InteractionResult {
  const { placeId, actorId, targetId, kind, simSeconds } = interaction
  assertMinute(simSeconds, 'simSeconds')
  if (actorId === targetId) {
    throw new CityRelationshipError('self', `${actorId} cannot form a relationship with themself`)
  }
  const place = requirePlace(city, placeId)
  const actor = requirePerson(city, actorId)
  const target = requirePerson(city, targetId)
  if (actor.placeId !== placeId || target.placeId !== placeId) {
    throw new CityRelationshipError(
      'not-together',
      `${actorId} and ${targetId} are not both at ${placeId}. They have to meet in the city; nothing is loaded for them.`,
    )
  }
  if (
    (actor.placeSinceSeconds !== null && simSeconds < actor.placeSinceSeconds) ||
    (target.placeSinceSeconds !== null && simSeconds < target.placeSinceSeconds)
  ) {
    throw new CityRelationshipError('time-rewind', `Interaction at sim second ${simSeconds} is before someone arrived at ${placeId}`)
  }
  const rule = INTERACTION_RULES[kind]
  if (!rule) {
    throw new CityRelationshipError('invalid-save', `Unknown interaction ${kind}`)
  }

  const context = { placeId, situation: situationFor(kind), simSeconds }
  const actorBefore = influenceOn(city, actorId, targetId, context)
  const targetBefore = influenceOn(city, targetId, actorId, context)

  const next = clone(city)
  const [createdFrom, createdTo] = ensureBonds(next, actorId, targetId, placeId, simSeconds)
  const fromBond = findBond(next, actorId, targetId) ?? createdFrom
  const toBond = findBond(next, targetId, actorId) ?? createdTo
  if (simSeconds < fromBond.lastSimSeconds && fromBond.meetingCount > 0) {
    throw new CityRelationshipError('time-rewind', `${actorId} and ${targetId} already met at sim second ${fromBond.lastSimSeconds}`)
  }

  const resolved = resolveFeelings(kind, next, actorId, targetId, toBond, place, simSeconds)
  writeBond(next, applyDelta(fromBond, resolved.actor, simSeconds, placeId))
  writeBond(next, applyDelta(toBond, resolved.target, simSeconds, placeId))
  if (resolved.compatibility) {
    const current = round2((fromBond.compatibility + toBond.compatibility) / 2)
    const compatibility = nudge(current, resolved.compatibility)
    const actorBond = findBond(next, actorId, targetId)
    const targetBond = findBond(next, targetId, actorId)
    if (actorBond) actorBond.compatibility = compatibility
    if (targetBond) targetBond.compatibility = compatibility
  }

  const memory = remember(next, {
    actorId,
    targetId,
    placeId,
    placeName: place.name,
    kind,
    simSeconds,
    valence: resolved.valence,
    intensity: resolved.intensity,
    note: resolved.note,
  })
  if (kind === 'romance' && resolved.valence > 0) {
    witnessJealousy(next, actorId, targetId, place, simSeconds)
  }

  return {
    city: next,
    memory,
    actor: { before: actorBefore, after: influenceOn(next, actorId, targetId, context) },
    target: { before: targetBefore, after: influenceOn(next, targetId, actorId, context) },
  }
}

function ensureBonds(
  city: CityRelationships,
  actorId: string,
  targetId: string,
  placeId: string,
  simSeconds: number,
): [Bond, Bond] {
  const existingFrom = findBond(city, actorId, targetId)
  const existingTo = findBond(city, targetId, actorId)
  if (existingFrom && existingTo) return [existingFrom, existingTo]
  const [from, to] = newPairBonds(requirePerson(city, actorId), requirePerson(city, targetId), placeId, simSeconds)
  if (!existingFrom) city.bonds.push(from)
  if (!existingTo) city.bonds.push(to)
  return [findBond(city, actorId, targetId) ?? from, findBond(city, targetId, actorId) ?? to]
}

function applyDelta(bond: Bond, delta: FeelingDelta, simSeconds: number, placeId: string): Bond {
  return {
    ...bond,
    affection: nudge(bond.affection, delta.affection ?? 0),
    trust: nudge(bond.trust, delta.trust ?? 0),
    attraction: nudge(bond.attraction, delta.attraction ?? 0),
    respect: nudge(bond.respect, delta.respect ?? 0),
    familiarity: nudge(bond.familiarity, delta.familiarity ?? 0),
    resentment: nudge(bond.resentment, delta.resentment ?? 0),
    meetingCount: bond.meetingCount + 1,
    lastMetPlaceId: placeId,
    lastSimSeconds: simSeconds,
  }
}

function writeBond(city: CityRelationships, bond: Bond): void {
  const index = city.bonds.findIndex((entry) => entry.fromId === bond.fromId && entry.toId === bond.toId)
  if (index === -1) city.bonds.push(bond)
  else city.bonds[index] = bond
}

function resolveFeelings(
  kind: Interaction['kind'],
  city: CityRelationships,
  actorId: string,
  targetId: string,
  targetBond: Bond,
  place: Place,
  simSeconds: number,
): {
  actor: FeelingDelta
  target: FeelingDelta
  compatibility?: number
  valence: number
  intensity: number
  note: string
} {
  if (kind === 'romance') return resolveRomance(targetBond)
  if (kind === 'marry') return resolveMarriage(city, actorId, targetId, place)
  if (kind === 'breakup') return resolveBreakup(city, actorId, targetId)
  if (kind === 'jealousy') {
    throw new CityRelationshipError('jealousy', 'Jealousy follows a romance that happens in front of a partner. It is not something you start.')
  }
  if (kind === 'introduce') return resolveIntroduce(city, actorId, targetId, place, simSeconds)
  if (kind === 'reassure') return resolveReassure(city, actorId, targetId)
  if (kind === 'distance') return resolveDistance(city, actorId, targetId)
  if (kind === 'reach_out') return resolveReachOut(city, actorId, targetId)
  return resolveRule(kind, targetBond)
}

/**
 * The actor introduces the target to friends who are already in the room.
 * Those new pairs can be invited to a gathering before they are close.
 */
function resolveIntroduce(
  city: CityRelationships,
  actorId: string,
  targetId: string,
  place: Place,
  simSeconds: number,
): {
  actor: FeelingDelta
  target: FeelingDelta
  valence: number
  intensity: number
  note: string
} {
  const present = city.people.filter((person) => person.placeId === place.id && person.id !== actorId && person.id !== targetId)
  const friends = present.filter((person) => {
    const bond = findBond(city, actorId, person.id)
    return bond !== undefined && bond.affection >= 40 && bond.resentment < 20
  })
  if (friends.length === 0) {
    throw new CityRelationshipError(
      'nobody-to-introduce',
      `${actorId} has nobody else at ${place.id} to introduce ${targetId} to`,
    )
  }
  for (const friend of friends) {
    ensureBonds(city, targetId, friend.id, place.id, simSeconds)
    const towardFriend = findBond(city, targetId, friend.id)
    const towardTarget = findBond(city, friend.id, targetId)
    if (!towardFriend || !towardTarget) continue
    writeBond(city, applyDelta(towardFriend, { affection: 14, trust: 10, familiarity: 12 }, simSeconds, place.id))
    writeBond(city, applyDelta(towardTarget, { affection: 14, trust: 10, familiarity: 12 }, simSeconds, place.id))
    remember(city, {
      actorId: targetId,
      targetId: friend.id,
      placeId: place.id,
      placeName: place.name,
      kind: 'introduce',
      simSeconds,
      valence: 0.55,
      intensity: 42,
      note: `Introduced by ${actorId}`,
    })
  }
  return {
    actor: { familiarity: 2 },
    target: { familiarity: 2 },
    valence: 0.45,
    intensity: 28,
    note: 'Made an introduction',
  }
}

/** The partner who caused the jealousy gives trust back, and the shared seat can return. */
function resolveReassure(city: CityRelationships, actorId: string, targetId: string): {
  actor: FeelingDelta
  target: FeelingDelta
  valence: number
  intensity: number
  note: string
} {
  const targetJealous = jealousOf(city, targetId, actorId)
  const actorJealous = jealousOf(city, actorId, targetId)
  if (!targetJealous && !actorJealous) {
    throw new CityRelationshipError('not-jealous', `${actorId} cannot reassure ${targetId}, who is not jealous`)
  }
  const jealousId = targetJealous ? targetId : actorId
  const partnerId = jealousId === targetId ? actorId : targetId
  const bond = findBond(city, jealousId, partnerId)
  if (bond) bond.trust = nudge(bond.trust, REASSURE_TRUST_RESTORE)
  return {
    actor: { familiarity: 2 },
    target: { familiarity: 2, resentment: -2 },
    valence: 0.7,
    intensity: 42,
    note: 'Reassured',
  }
}

/** Stay romantic, but stop coming over. */
function resolveDistance(city: CityRelationships, actorId: string, targetId: string): {
  actor: FeelingDelta
  target: FeelingDelta
  valence: number
  intensity: number
  note: string
} {
  if (!romanticWith(city, actorId, targetId)) {
    throw new CityRelationshipError('not-romantic', `${actorId} and ${targetId} are not romantic, so there is no closeness to step back from`)
  }
  return {
    actor: { affection: -2, familiarity: 2 },
    target: { affection: -2, familiarity: 2 },
    valence: -0.2,
    intensity: 40,
    note: 'Took some space',
  }
}

/** End the space. Visits can start again. */
function resolveReachOut(city: CityRelationships, actorId: string, targetId: string): {
  actor: FeelingDelta
  target: FeelingDelta
  valence: number
  intensity: number
  note: string
} {
  if (!takingSpace(city, actorId, targetId)) {
    throw new CityRelationshipError('not-apart', `${actorId} and ${targetId} are not taking space`)
  }
  return {
    actor: { affection: 4, trust: 2, familiarity: 2 },
    target: { affection: 4, trust: 2, familiarity: 2 },
    valence: 0.55,
    intensity: 36,
    note: 'Reached out',
  }
}

/** A wedding is at a home. Both people move into that household. */
function resolveMarriage(
  city: CityRelationships,
  actorId: string,
  targetId: string,
  place: Place,
): {
  actor: FeelingDelta
  target: FeelingDelta
  valence: number
  intensity: number
  note: string
} {
  if (!romanticWith(city, actorId, targetId)) {
    throw new CityRelationshipError('not-romantic', `${actorId} and ${targetId} are not romantic, so there is no one to marry`)
  }
  if (place.kind !== 'residence' || place.householdId === undefined) {
    throw new CityRelationshipError('invalid-place', `A marriage has to happen at a home, not at ${place.id}`)
  }
  const householdId = place.householdId
  requirePerson(city, actorId).householdId = householdId
  requirePerson(city, targetId).householdId = householdId
  return {
    actor: { affection: 8, trust: 10, familiarity: 6 },
    target: { affection: 8, trust: 10, familiarity: 6 },
    valence: 0.9,
    intensity: 70,
    note: 'Married',
  }
}

/**
 * Someone already partnered is in the room. Their trust in that partner drops.
 * The seat they shared is refused later, from this memory.
 */
function witnessJealousy(
  city: CityRelationships,
  actorId: string,
  targetId: string,
  place: Place,
  simSeconds: number,
): void {
  const present = city.people.filter(
    (person) => person.placeId === place.id && person.id !== actorId && person.id !== targetId,
  )
  for (const witness of present) {
    for (const partnerId of [actorId, targetId]) {
      if (!romanticWith(city, witness.id, partnerId) && !marriedWith(city, witness.id, partnerId)) continue
      const bond = findBond(city, witness.id, partnerId)
      if (!bond) continue
      bond.trust = nudge(bond.trust, -JEALOUSY_TRUST_LOSS)
      remember(city, {
        actorId: witness.id,
        targetId: partnerId,
        placeId: place.id,
        placeName: place.name,
        kind: 'jealousy',
        simSeconds,
        valence: -0.5,
        intensity: 36,
        note: 'Jealous of a romance',
      })
    }
  }
}

/** A welcome romance needs warmth already. A cold confession does not start one. */
function resolveRomance(targetBond: Bond): {
  actor: FeelingDelta
  target: FeelingDelta
  valence: number
  intensity: number
  note: string
} {
  const welcome = targetBond.affection >= 40 && targetBond.compatibility >= 45 && targetBond.attraction >= 24 && targetBond.resentment < 15
  if (welcome) {
    return {
      actor: { affection: 14, trust: 8, attraction: 26, familiarity: 4 },
      target: { affection: 14, trust: 8, attraction: 26, familiarity: 4 },
      valence: 0.8,
      intensity: 58,
      note: 'Began a romance',
    }
  }
  return {
    actor: { attraction: 1, familiarity: 1 },
    target: { resentment: 8, familiarity: 1, attraction: -2 },
    valence: -0.35,
    intensity: 32,
    note: 'Romance did not land',
  }
}

/**
 * Ending a romance leaves a grudge on both sides.
 * The person who was left carries more of it. Visits read that resentment.
 */
function resolveBreakup(city: CityRelationships, actorId: string, targetId: string): {
  actor: FeelingDelta
  target: FeelingDelta
  compatibility: number
  valence: number
  intensity: number
  note: string
} {
  if (!romanticWith(city, actorId, targetId)) {
    throw new CityRelationshipError('not-romantic', `${actorId} and ${targetId} are not romantic, so there is no romance to end`)
  }
  return {
    actor: { affection: -12, trust: -4, attraction: -10, familiarity: 2, resentment: 26 },
    target: { affection: -22, trust: -10, attraction: -18, familiarity: 2, resentment: 30 },
    compatibility: -4,
    valence: -0.7,
    intensity: 48,
    note: 'Ended the romance',
  }
}

function resolveRule(kind: Interaction['kind'], targetBond: Bond): {
  actor: FeelingDelta
  target: FeelingDelta
  compatibility?: number
  valence: number
  intensity: number
  note: string
} {
  const rule = INTERACTION_RULES[kind]
  if (kind === 'flirt') {
    const welcome = targetBond.affection >= 40 && targetBond.compatibility >= 45
    if (welcome) {
      return {
        actor: { attraction: 12, affection: 4, familiarity: 2 },
        target: { attraction: 12, affection: 4, familiarity: 2 },
        valence: 0.55,
        intensity: 40,
        note: 'Flirted',
      }
    }
    return {
      actor: { attraction: 2, familiarity: 1 },
      target: { attraction: 1, resentment: 10, familiarity: 1 },
      valence: -0.45,
      intensity: 50,
      note: 'Unwanted flirtation',
    }
  }
  if (kind === 'apologize') {
    if (targetBond.resentment >= 10) {
      return {
        actor: { ...rule.actor },
        target: { resentment: -14, trust: 6, affection: 3, familiarity: 1 },
        valence: rule.valence,
        intensity: rule.intensity,
        note: rule.note,
      }
    }
    return {
      actor: { ...rule.actor },
      target: { resentment: -4, trust: 2, affection: 1, familiarity: 1 },
      valence: rule.valence,
      intensity: rule.intensity,
      note: rule.note,
    }
  }
  return {
    actor: rule.actor,
    target: rule.target,
    compatibility: rule.compatibility,
    valence: rule.valence,
    intensity: rule.intensity,
    note: rule.note,
  }
}

function remember(
  city: CityRelationships,
  input: {
    actorId: string
    targetId: string
    placeId: string
    placeName: string
    kind: Interaction['kind']
    simSeconds: number
    valence: number
    intensity: number
    note: string
  },
): SharedMemory {
  const [participantA, participantB] = orderedPair(input.actorId, input.targetId)
  const memory: SharedMemory = {
    id: `mem-${String(city.nextMemorySeq).padStart(4, '0')}`,
    participantA,
    participantB,
    actorId: input.actorId,
    placeId: input.placeId,
    kind: input.kind,
    simSeconds: input.simSeconds,
    valence: round2(input.valence),
    intensity: round2(input.intensity),
    note: `${input.note} at ${input.placeName}`,
  }
  city.nextMemorySeq += 1
  city.memories.push(memory)
  const pair = city.memories.filter(
    (entry) => entry.participantA === participantA && entry.participantB === participantB,
  )
  if (pair.length > MEMORY_CAP_PER_PAIR) {
    const drop = [...pair].sort(
      (a, b) => a.intensity - b.intensity || a.simSeconds - b.simSeconds || a.id.localeCompare(b.id),
    )[0]
    if (drop) city.memories = city.memories.filter((entry) => entry.id !== drop.id)
  }
  return memory
}

/** `simSeconds` uses the city clock. One hour is 3600 seconds. */
export function advanceCity(city: CityRelationships, simSeconds: number): CityRelationships {
  assertMinute(simSeconds, 'Elapsed sim seconds')
  if (simSeconds === 0) return clone(city)
  const hours = simSeconds / 3600
  const next = clone(city)
  for (const bond of next.bonds) {
    bond.resentment = nudge(bond.resentment, -hours * RESENTMENT_DECAY_PER_HOUR)
    if (bond.familiarity >= BEHAVIOR_THRESHOLDS.driftFamiliarity) {
      const target = bond.compatibility * 0.65 + 15
      const step = hours * AFFECTION_DRIFT_PER_HOUR
      if (bond.affection < target) bond.affection = round2(Math.min(target, bond.affection + step))
      else if (bond.affection > target) bond.affection = round2(Math.max(target, bond.affection - step))
    }
  }
  next.memories = next.memories
    .map((memory) => ({ ...memory, intensity: round2(memory.intensity - hours * MEMORY_FADE_PER_HOUR) }))
    .filter((memory) => memory.intensity >= 1)
  return next
}
