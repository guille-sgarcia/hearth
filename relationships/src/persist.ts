import { readFile, rename, unlink, writeFile } from 'node:fs/promises'
import path from 'node:path'
import { INTERACTION_RULES } from './constants.ts'
import { CityRelationshipError } from './errors.ts'
import { RELATIONSHIP_SCHEMA_VERSION, isSharedPlaceKind } from './types.ts'
import type {
  Bond,
  CityRelationships,
  Person,
  Place,
  PlaceKind,
  SharedMemory,
} from './types.ts'

const PERSON_KEYS = ['householdId', 'id', 'placeId', 'placeSinceSeconds', 'traits']
const PLACE_KEYS = ['householdId', 'id', 'kind', 'name']
const BOND_KEYS = [
  'affection',
  'attraction',
  'compatibility',
  'familiarity',
  'firstMetPlaceId',
  'fromId',
  'lastMetPlaceId',
  'lastSimSeconds',
  'meetingCount',
  'resentment',
  'respect',
  'toId',
  'trust',
]
const MEMORY_KEYS = [
  'actorId',
  'id',
  'intensity',
  'kind',
  'note',
  'participantA',
  'participantB',
  'placeId',
  'simSeconds',
  'valence',
]
const CITY_KEYS = ['bonds', 'cityId', 'memories', 'nextMemorySeq', 'people', 'places', 'schemaVersion']

/**
 * Versioned JSON for the whole city. Households are fields on people, not
 * separate save files, and there is no lot id.
 */
export function serializeCity(city: CityRelationships): string {
  const normalized = assertCity(city)
  return `${JSON.stringify(canonical(normalized), null, 2)}\n`
}

export function deserializeCity(json: string): CityRelationships {
  let parsed: unknown
  try {
    parsed = JSON.parse(json)
  } catch {
    throw new CityRelationshipError('invalid-save', 'Relationship save is not valid JSON')
  }
  return assertCity(parsed)
}

export async function saveCity(city: CityRelationships, filePath: string): Promise<void> {
  const json = serializeCity(city)
  const temporary = path.join(path.dirname(filePath), `.${path.basename(filePath)}.${process.pid}.tmp`)
  await writeFile(temporary, json, 'utf8')
  try {
    await rename(temporary, filePath)
  } catch (error) {
    const code = (error as NodeJS.ErrnoException).code
    // Windows refuses to rename over a file that is already there.
    if (code === 'EEXIST' || code === 'EPERM') {
      await unlink(filePath)
      await rename(temporary, filePath)
      return
    }
    await unlink(temporary).catch(() => undefined)
    throw error
  }
}

export async function loadCity(filePath: string): Promise<CityRelationships> {
  const json = await readFile(filePath, 'utf8')
  return deserializeCity(json)
}

function canonical(city: CityRelationships): Record<string, unknown> {
  return {
    bonds: [...city.bonds]
      .sort((a, b) => a.fromId.localeCompare(b.fromId) || a.toId.localeCompare(b.toId))
      .map(canonicalBond),
    cityId: city.cityId,
    memories: [...city.memories]
      .sort((a, b) => a.id.localeCompare(b.id))
      .map(canonicalMemory),
    nextMemorySeq: city.nextMemorySeq,
    people: [...city.people].sort((a, b) => a.id.localeCompare(b.id)).map(canonicalPerson),
    places: [...city.places].sort((a, b) => a.id.localeCompare(b.id)).map(canonicalPlace),
    schemaVersion: city.schemaVersion,
  }
}

function canonicalPerson(person: Person): Record<string, unknown> {
  return {
    householdId: person.householdId,
    id: person.id,
    placeId: person.placeId,
    placeSinceSeconds: person.placeSinceSeconds,
    traits: sortedTraits(person.traits),
  }
}

function canonicalPlace(place: Place): Record<string, unknown> {
  return {
    ...(place.kind === 'residence' ? { householdId: place.householdId } : {}),
    id: place.id,
    kind: place.kind,
    name: place.name,
  }
}

function canonicalBond(bond: Bond): Record<string, unknown> {
  return {
    affection: bond.affection,
    attraction: bond.attraction,
    compatibility: bond.compatibility,
    familiarity: bond.familiarity,
    firstMetPlaceId: bond.firstMetPlaceId,
    fromId: bond.fromId,
    lastMetPlaceId: bond.lastMetPlaceId,
    lastSimSeconds: bond.lastSimSeconds,
    meetingCount: bond.meetingCount,
    resentment: bond.resentment,
    respect: bond.respect,
    toId: bond.toId,
    trust: bond.trust,
  }
}

function canonicalMemory(memory: SharedMemory): Record<string, unknown> {
  return {
    actorId: memory.actorId,
    id: memory.id,
    intensity: memory.intensity,
    kind: memory.kind,
    note: memory.note,
    participantA: memory.participantA,
    participantB: memory.participantB,
    placeId: memory.placeId,
    simSeconds: memory.simSeconds,
    valence: memory.valence,
  }
}

function sortedTraits(traits: Record<string, number>): Record<string, number> {
  const copy: Record<string, number> = {}
  for (const key of Object.keys(traits).sort()) {
    const value = traits[key]
    if (value !== undefined) copy[key] = value
  }
  return copy
}

function assertCity(value: unknown): CityRelationships {
  const record = recordOf(value, 'City')
  assertExactKeys(record, CITY_KEYS, 'City')
  if (record.schemaVersion !== RELATIONSHIP_SCHEMA_VERSION) {
    throw new CityRelationshipError(
      'invalid-save',
      `Unsupported relationship schema ${String(record.schemaVersion)}; expected ${RELATIONSHIP_SCHEMA_VERSION}`,
    )
  }
  const cityId = stringId(record.cityId, 'City id')
  const people = arrayOf(record.people, 'people').map((entry) => parsePerson(entry))
  const places = arrayOf(record.places, 'places').map((entry) => parsePlace(entry))
  const bonds = arrayOf(record.bonds, 'bonds').map((entry) => parseBond(entry))
  const memories = arrayOf(record.memories, 'memories').map((entry) => parseMemory(entry))
  const nextMemorySeq = integer(record.nextMemorySeq, 'nextMemorySeq', 1)

  const city: CityRelationships = {
    schemaVersion: RELATIONSHIP_SCHEMA_VERSION,
    cityId,
    people,
    places,
    bonds,
    memories,
    nextMemorySeq,
  }
  assertUnique(people.map((person) => person.id), 'person')
  assertUnique(places.map((place) => place.id), 'place')
  assertUnique(
    bonds.map((bond) => `${bond.fromId}\u0000${bond.toId}`),
    'bond',
  )
  assertUnique(memories.map((memory) => memory.id), 'memory')

  const personIds = new Set(people.map((person) => person.id))
  const placeIds = new Set(places.map((place) => place.id))
  for (const person of people) {
    if (person.placeId !== null && !placeIds.has(person.placeId)) {
      throw new CityRelationshipError('invalid-save', `${person.id} is at unknown place ${person.placeId}`)
    }
  }
  for (const bond of bonds) {
    if (!personIds.has(bond.fromId) || !personIds.has(bond.toId)) {
      throw new CityRelationshipError('invalid-save', `Bond ${bond.fromId} → ${bond.toId} names an unknown person`)
    }
    if (!placeIds.has(bond.firstMetPlaceId) || !placeIds.has(bond.lastMetPlaceId)) {
      throw new CityRelationshipError('invalid-save', `Bond ${bond.fromId} → ${bond.toId} names an unknown place`)
    }
    const reverse = bonds.find((entry) => entry.fromId === bond.toId && entry.toId === bond.fromId)
    if (!reverse) {
      throw new CityRelationshipError('invalid-save', `Bond ${bond.fromId} → ${bond.toId} is missing its pair`)
    }
    if (
      reverse.compatibility !== bond.compatibility ||
      reverse.meetingCount !== bond.meetingCount ||
      reverse.firstMetPlaceId !== bond.firstMetPlaceId ||
      reverse.lastMetPlaceId !== bond.lastMetPlaceId ||
      reverse.lastSimSeconds !== bond.lastSimSeconds
    ) {
      throw new CityRelationshipError('invalid-save', `Bond ${bond.fromId} → ${bond.toId} does not match its pair`)
    }
  }
  for (const memory of memories) {
    if (!personIds.has(memory.participantA) || !personIds.has(memory.participantB)) {
      throw new CityRelationshipError('invalid-save', `Memory ${memory.id} names an unknown person`)
    }
    if (!placeIds.has(memory.placeId)) {
      throw new CityRelationshipError('invalid-save', `Memory ${memory.id} names an unknown place`)
    }
    if (!(memory.participantA < memory.participantB)) {
      throw new CityRelationshipError('invalid-save', `Memory ${memory.id} participants are out of order`)
    }
    if (memory.actorId !== memory.participantA && memory.actorId !== memory.participantB) {
      throw new CityRelationshipError('invalid-save', `Memory ${memory.id} actor is not part of it`)
    }
    const seqMatch = /^mem-(\d+)$/.exec(memory.id)
    const seq = seqMatch ? Number(seqMatch[1]) : Number.NaN
    if (!seqMatch || seq < 1 || seq >= nextMemorySeq) {
      throw new CityRelationshipError('invalid-save', `Memory ${memory.id} is outside nextMemorySeq`)
    }
  }
  return city
}

function parsePerson(value: unknown): Person {
  const record = recordOf(value, 'Person')
  assertExactKeys(record, PERSON_KEYS, 'Person')
  const placeId = record.placeId
  const placeSinceSeconds = record.placeSinceSeconds
  if (!((placeId === null && placeSinceSeconds === null) || (typeof placeId === 'string' && typeof placeSinceSeconds === 'number'))) {
    throw new CityRelationshipError('invalid-save', 'A person is either nowhere or in one place since a sim second')
  }
  return {
    id: stringId(record.id, 'Person id'),
    householdId: stringId(record.householdId, 'Household id'),
    traits: parseTraits(record.traits),
    placeId: placeId === null ? null : stringId(placeId, 'Place id'),
    placeSinceSeconds: placeSinceSeconds === null ? null : minute(placeSinceSeconds, 'placeSinceSeconds'),
  }
}

function parsePlace(value: unknown): Place {
  const record = recordOf(value, 'Place')
  const kind = record.kind
  if (typeof kind !== 'string' || (kind !== 'residence' && !isSharedPlaceKind(kind))) {
    throw new CityRelationshipError('invalid-save', 'Place kind must be residence, workplace, shop, or park')
  }
  assertExactKeys(record, kind === 'residence' ? PLACE_KEYS : PLACE_KEYS.filter((key) => key !== 'householdId'), 'Place')
  const name = record.name
  if (typeof name !== 'string' || name.trim() === '' || name.trim() !== name) {
    throw new CityRelationshipError('invalid-save', 'Place name must be a non-empty string')
  }
  if (isSharedPlaceKind(kind)) {
    return { id: stringId(record.id, 'Place id'), name, kind }
  }
  return {
    id: stringId(record.id, 'Place id'),
    name,
    kind: 'residence' satisfies PlaceKind,
    householdId: stringId(record.householdId, 'Household id'),
  }
}

function parseBond(value: unknown): Bond {
  const record = recordOf(value, 'Bond')
  assertExactKeys(record, BOND_KEYS, 'Bond')
  const fromId = stringId(record.fromId, 'Person id')
  const toId = stringId(record.toId, 'Person id')
  if (fromId === toId) throw new CityRelationshipError('invalid-save', 'A bond cannot point at the same person')
  return {
    fromId,
    toId,
    affection: unit(record.affection, 'affection'),
    trust: unit(record.trust, 'trust'),
    attraction: unit(record.attraction, 'attraction'),
    respect: unit(record.respect, 'respect'),
    familiarity: unit(record.familiarity, 'familiarity'),
    resentment: unit(record.resentment, 'resentment'),
    compatibility: unit(record.compatibility, 'compatibility'),
    meetingCount: integer(record.meetingCount, 'meetingCount', 0),
    firstMetPlaceId: stringId(record.firstMetPlaceId, 'Place id'),
    lastMetPlaceId: stringId(record.lastMetPlaceId, 'Place id'),
    lastSimSeconds: minute(record.lastSimSeconds, 'lastSimSeconds'),
  }
}

function parseMemory(value: unknown): SharedMemory {
  const record = recordOf(value, 'Memory')
  assertExactKeys(record, MEMORY_KEYS, 'Memory')
  const kind = record.kind
  if (typeof kind !== 'string' || !(kind in INTERACTION_RULES)) {
    throw new CityRelationshipError('invalid-save', 'Memory kind is unknown')
  }
  const note = record.note
  if (typeof note !== 'string' || note.trim() === '') {
    throw new CityRelationshipError('invalid-save', 'Memory note must be a non-empty string')
  }
  return {
    id: stringId(record.id, 'Memory id'),
    participantA: stringId(record.participantA, 'Person id'),
    participantB: stringId(record.participantB, 'Person id'),
    actorId: stringId(record.actorId, 'Person id'),
    placeId: stringId(record.placeId, 'Place id'),
    kind: kind as SharedMemory['kind'],
    simSeconds: minute(record.simSeconds, 'simSeconds'),
    valence: range(record.valence, 'valence', -1, 1),
    intensity: unit(record.intensity, 'intensity'),
    note,
  }
}

function parseTraits(value: unknown): Record<string, number> {
  const record = recordOf(value, 'Traits')
  const traits: Record<string, number> = {}
  for (const key of Object.keys(record).sort()) {
    stringId(key, 'Trait name')
    const trait = record[key]
    if (typeof trait !== 'number' || !Number.isFinite(trait) || trait < -1 || trait > 1) {
      throw new CityRelationshipError('invalid-save', `Trait ${key} must be from -1 to 1`)
    }
    traits[key] = trait
  }
  return traits
}

function recordOf(value: unknown, label: string): Record<string, unknown> {
  if (typeof value !== 'object' || value === null || Array.isArray(value)) {
    throw new CityRelationshipError('invalid-save', `${label} must be an object`)
  }
  return value as Record<string, unknown>
}

function arrayOf(value: unknown, label: string): unknown[] {
  if (!Array.isArray(value)) throw new CityRelationshipError('invalid-save', `${label} must be an array`)
  return value
}

function assertExactKeys(record: Record<string, unknown>, allowed: string[], label: string): void {
  const keys = Object.keys(record)
  for (const key of keys) {
    if (!allowed.includes(key)) {
      throw new CityRelationshipError('invalid-save', `${label} has unknown field ${key}`)
    }
  }
  for (const key of allowed) {
    if (!Object.hasOwn(record, key)) {
      throw new CityRelationshipError('invalid-save', `${label} is missing ${key}`)
    }
  }
}

function assertUnique(ids: string[], label: string): void {
  const seen = new Set<string>()
  for (const id of ids) {
    if (seen.has(id)) throw new CityRelationshipError('invalid-save', `Duplicate ${label} ${id}`)
    seen.add(id)
  }
}

function stringId(value: unknown, label: string): string {
  if (typeof value !== 'string' || value.length === 0 || value.length > 80 || value.trim() !== value) {
    throw new CityRelationshipError('invalid-save', `${label} must be a non-empty id up to 80 characters`)
  }
  if (/[\u0000-\u001f]/.test(value)) {
    throw new CityRelationshipError('invalid-save', `${label} cannot contain control characters`)
  }
  return value
}

function minute(value: unknown, label: string): number {
  if (typeof value !== 'number' || !Number.isFinite(value) || value < 0) {
    throw new CityRelationshipError('invalid-save', `${label} must be a non-negative finite number`)
  }
  return value
}

function integer(value: unknown, label: string, min: number): number {
  if (typeof value !== 'number' || !Number.isInteger(value) || value < min) {
    throw new CityRelationshipError('invalid-save', `${label} must be an integer >= ${min}`)
  }
  return value
}

function unit(value: unknown, label: string): number {
  return range(value, label, 0, 100)
}

function range(value: unknown, label: string, min: number, max: number): number {
  if (typeof value !== 'number' || !Number.isFinite(value) || value < min || value > max) {
    throw new CityRelationshipError('invalid-save', `${label} must be from ${min} to ${max}`)
  }
  return value
}
