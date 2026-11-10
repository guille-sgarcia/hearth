import { mkdtemp, rm } from 'node:fs/promises'
import os from 'node:os'
import path from 'node:path'
import { afterEach, describe, expect, it } from 'vitest'
import {
  CityRelationshipError,
  addPerson,
  advanceCity,
  arrive,
  bondsCrossingHouseholds,
  deserializeCity,
  getBond,
  influenceOn,
  loadCity,
  saveCity,
  serializeCity,
} from '../src/index.ts'
import { at, blankCity, interact } from './helpers.ts'

const directories: string[] = []

afterEach(async () => {
  await Promise.all(directories.splice(0).map((directory) => rm(directory, { recursive: true, force: true })))
})

async function tempDir(): Promise<string> {
  const directory = await mkdtemp(path.join(os.tmpdir(), 'hearth-relationships-'))
  directories.push(directory)
  return directory
}

function livedInCity() {
  let city = interact(
    at(blankCity(), 'kiln-market', ['ada', 'beck'], 100),
    'kiln-market',
    'ada',
    'beck',
    'pleasant_talk',
    120,
  ).city
  city = addPerson(city, { id: 'cho', householdId: 'east-lane' })
  return arrive(city, 'ada', 'ada-home', 200)
}

describe('relationship persistence', () => {
  it('round-trips one city document and the behavior that document implies', async () => {
    const city = livedInCity()
    const directory = await tempDir()
    const filePath = path.join(directory, 'cinder.relationships.json')
    await saveCity(city, filePath)
    const loaded = await loadCity(filePath)

    expect(serializeCity(loaded)).toBe(serializeCity(city))
    expect(influenceOn(loaded, 'beck', 'ada')).toEqual(influenceOn(city, 'beck', 'ada'))
    expect(getBond(loaded, 'beck', 'ada')).toEqual(getBond(city, 'beck', 'ada'))
    expect(bondsCrossingHouseholds(loaded)).toHaveLength(2)
    expect(loaded.people.find((person) => person.id === 'ada')?.placeId).toBe('ada-home')
    expect(loaded.people.find((person) => person.id === 'beck')?.householdId).toBe('cinder-court')

    const saved = JSON.parse(serializeCity(loaded)) as { cityId: string; places: { kind: string }[] }
    expect(saved.cityId).toBe('cinder-reach')
    expect(saved.places.map((place) => place.kind).sort()).toEqual(['residence', 'residence', 'shop'])
    expect(JSON.stringify(saved)).not.toMatch(/lotId|activeLot|switchLot|householdGraph/)
  })

  it('is stable across a second save and does not mutate the city it serialized', async () => {
    const city = livedInCity()
    const once = serializeCity(city)
    const twice = serializeCity(deserializeCity(once))
    expect(twice).toBe(once)
    expect(serializeCity(city)).toBe(once)

    const directory = await tempDir()
    const filePath = path.join(directory, 'again.json')
    await saveCity(city, filePath)
    await saveCity(advanceCity(city, 0), filePath)
    expect(serializeCity(await loadCity(filePath))).toBe(once)
  })

  it('rejects a save that is not this city schema', () => {
    const good = JSON.parse(serializeCity(livedInCity())) as Record<string, unknown>
    expect(() => deserializeCity(JSON.stringify({ ...good, schemaVersion: 2 }))).toThrow(CityRelationshipError)
    expect(() => deserializeCity(JSON.stringify({ ...good, lotId: 'ellison' }))).toThrow(/unknown field lotId/)
    expect(() => deserializeCity('{')).toThrow(/not valid JSON/)

    const bonds = good.bonds as unknown[]
    expect(() => deserializeCity(JSON.stringify({ ...good, bonds: bonds.slice(0, 1) }))).toThrow(/missing its pair/)
  })
})
