import { copyTraits, initialAttraction, compatibilityFromTraits, orderedPair } from './compatibility.ts'
import { assertId, assertMinute } from './check.ts'
import { CityRelationshipError } from './errors.ts'
import { BASE_FEELING } from './constants.ts'
import { RELATIONSHIP_SCHEMA_VERSION, isSharedPlaceKind } from './types.ts'
import type {
  Bond,
  CityRelationships,
  NewPerson,
  NewPlace,
  Person,
  Place,
  SharedMemory,
} from './types.ts'

/**
 * One continuous city. People keep a home household id, but every bond lives
 * on this single graph. Moving between a residence and a shared place does
 * not load or drop relationships.
 */
export function createCity(cityId: string): CityRelationships {
  assertId(cityId, 'City id')
  return {
    schemaVersion: RELATIONSHIP_SCHEMA_VERSION,
    cityId,
    people: [],
    places: [],
    bonds: [],
    memories: [],
    nextMemorySeq: 1,
  }
}

export function addPerson(city: CityRelationships, person: NewPerson): CityRelationships {
  assertId(person.id, 'Person id')
  assertId(person.householdId, 'Household id')
  if (city.people.some((entry) => entry.id === person.id)) {
    throw new CityRelationshipError('duplicate', `Person ${person.id} is already in ${city.cityId}`)
  }
  const next = clone(city)
  next.people.push({
    id: person.id,
    householdId: person.householdId,
    traits: copyTraits(person.traits),
    placeId: null,
    placeSinceSeconds: null,
  })
  next.people.sort((a, b) => a.id.localeCompare(b.id))
  return next
}

export function addPlace(city: CityRelationships, place: NewPlace): CityRelationships {
  assertId(place.id, 'Place id')
  if (typeof place.name !== 'string' || place.name.trim().length === 0 || place.name.trim() !== place.name) {
    throw new CityRelationshipError('invalid-place', 'Place name must be a non-empty string')
  }
  if (city.places.some((entry) => entry.id === place.id)) {
    throw new CityRelationshipError('duplicate', `Place ${place.id} is already in ${city.cityId}`)
  }
  let stored: Place
  if (isSharedPlaceKind(place.kind)) {
    if (place.householdId !== undefined) {
      throw new CityRelationshipError(
        'invalid-place',
        `City place ${place.id} belongs to the city, not a household`,
      )
    }
    stored = { id: place.id, name: place.name, kind: place.kind }
  } else if (place.kind === 'residence') {
    if (place.householdId === undefined) {
      throw new CityRelationshipError('invalid-place', `Residence ${place.id} needs a household id`)
    }
    assertId(place.householdId, 'Household id')
    stored = { id: place.id, name: place.name, kind: 'residence', householdId: place.householdId }
  } else {
    throw new CityRelationshipError('invalid-place', `Unknown place kind for ${place.id}`)
  }
  const next = clone(city)
  next.places.push(stored)
  next.places.sort((a, b) => a.id.localeCompare(b.id))
  return next
}

/**
 * Move a person through the city. Their bonds stay on the city graph.
 * This does not switch lots; the person is simply in a different place.
 */
export function arrive(
  city: CityRelationships,
  personId: string,
  placeId: string,
  simSeconds: number,
): CityRelationships {
  assertId(personId, 'Person id')
  assertId(placeId, 'Place id')
  assertMinute(simSeconds, 'simSeconds')
  const person = requirePerson(city, personId)
  requirePlace(city, placeId)
  if (person.placeSinceSeconds !== null && simSeconds < person.placeSinceSeconds) {
    throw new CityRelationshipError(
      'time-rewind',
      `${personId} cannot arrive at sim second ${simSeconds} after being placed at ${person.placeSinceSeconds}`,
    )
  }
  if (person.placeId === placeId) return clone(city)
  const next = clone(city)
  const moving = requirePerson(next, personId)
  moving.placeId = placeId
  moving.placeSinceSeconds = simSeconds
  return next
}

/** Change where someone lives. Existing bonds, memories, and meetings stay. */
export function setHomeHousehold(
  city: CityRelationships,
  personId: string,
  householdId: string,
): CityRelationships {
  assertId(personId, 'Person id')
  assertId(householdId, 'Household id')
  requirePerson(city, personId)
  const next = clone(city)
  requirePerson(next, personId).householdId = householdId
  return next
}

export function listPeople(city: CityRelationships): Person[] {
  return city.people.map((person) => ({ ...person, traits: { ...person.traits } }))
}

export function listPlaces(city: CityRelationships): Place[] {
  return city.places.map((place) => ({ ...place }))
}

export function listBonds(city: CityRelationships): Bond[] {
  return city.bonds.map((bond) => ({ ...bond }))
}

export function getPerson(city: CityRelationships, personId: string): Person | null {
  const person = city.people.find((entry) => entry.id === personId)
  return person ? { ...person, traits: { ...person.traits } } : null
}

export function getPlace(city: CityRelationships, placeId: string): Place | null {
  const place = city.places.find((entry) => entry.id === placeId)
  return place ? { ...place } : null
}

export function findPerson(city: CityRelationships, personId: string): Person | undefined {
  return city.people.find((entry) => entry.id === personId)
}

export function findPlace(city: CityRelationships, placeId: string): Place | undefined {
  return city.places.find((entry) => entry.id === placeId)
}

export function findBond(city: CityRelationships, fromId: string, toId: string): Bond | undefined {
  return city.bonds.find((bond) => bond.fromId === fromId && bond.toId === toId)
}

export function getBond(city: CityRelationships, fromId: string, toId: string): Bond | null {
  const bond = findBond(city, fromId, toId)
  return bond ? { ...bond } : null
}

export function peopleInHousehold(city: CityRelationships, householdId: string): Person[] {
  assertId(householdId, 'Household id')
  return listPeople(city)
    .filter((person) => person.householdId === householdId)
    .sort((a, b) => a.id.localeCompare(b.id))
}

export function coPresent(city: CityRelationships, placeId: string): string[] {
  requirePlace(city, placeId)
  return city.people
    .filter((person) => person.placeId === placeId)
    .map((person) => person.id)
    .sort()
}

export function areCoPresent(city: CityRelationships, a: string, b: string): string | null {
  const left = requirePerson(city, a)
  const right = requirePerson(city, b)
  if (left.placeId !== null && left.placeId === right.placeId) return left.placeId
  return null
}

export function memoriesBetween(city: CityRelationships, a: string, b: string): SharedMemory[] {
  const [participantA, participantB] = orderedPair(a, b)
  return city.memories
    .filter((memory) => memory.participantA === participantA && memory.participantB === participantB)
    .map((memory) => ({ ...memory }))
    .sort((left, right) => left.simSeconds - right.simSeconds || left.id.localeCompare(right.id))
}

export function requirePerson(city: CityRelationships, personId: string): Person {
  const person = findPerson(city, personId)
  if (!person) {
    throw new CityRelationshipError('unknown-person', `No person ${personId} in ${city.cityId}`)
  }
  return person
}

export function requirePlace(city: CityRelationships, placeId: string): Place {
  const place = findPlace(city, placeId)
  if (!place) {
    throw new CityRelationshipError('unknown-place', `No place ${placeId} in ${city.cityId}`)
  }
  return place
}

export function bondsCrossingHouseholds(city: CityRelationships): Bond[] {
  return listBonds(city).filter((bond) => {
    const from = requirePerson(city, bond.fromId)
    const to = requirePerson(city, bond.toId)
    return from.householdId !== to.householdId
  })
}

export function newPairBonds(
  from: Person,
  to: Person,
  placeId: string,
  simSeconds: number,
): [Bond, Bond] {
  const compatibility = compatibilityFromTraits(from.traits, to.traits)
  const attraction = initialAttraction(compatibility)
  const base = {
    ...BASE_FEELING,
    attraction,
    compatibility,
    meetingCount: 0,
    firstMetPlaceId: placeId,
    lastMetPlaceId: placeId,
    lastSimSeconds: simSeconds,
  }
  return [
    { fromId: from.id, toId: to.id, ...base },
    { fromId: to.id, toId: from.id, ...base },
  ]
}

export function clone(city: CityRelationships): CityRelationships {
  return structuredClone(city)
}
