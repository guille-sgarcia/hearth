import { describe, expect, it } from 'vitest'
import * as api from '../src/index.ts'
import {
  addPerson,
  addPlace,
  advanceCity,
  arrive,
  bondsCrossingHouseholds,
  createCity,
  getBond,
  influenceOn,
  peopleInHousehold,
  setHomeHousehold,
} from '../src/index.ts'
import { at, blankCity, interact } from './helpers.ts'

describe('one city, many households', () => {
  it('does not expose a lot switch or a per-household graph', () => {
    expect(Object.keys(api)).not.toContain('switchLot')
    expect(Object.keys(api)).not.toContain('loadLot')
    expect(Object.keys(api)).not.toContain('householdGraph')
  })

  it('lets people from different households meet in a shared place and keep that bond at home', () => {
    let city = at(blankCity(), 'kiln-market', ['ada', 'beck'], 9 * 60)
    expect(influenceOn(city, 'beck', 'ada').acceptSocial).toBe(false)

    const met = interact(city, 'kiln-market', 'ada', 'beck', 'pleasant_talk', 9 * 60 + 10)
    expect(met.target.before.acceptSocial).toBe(false)
    expect(met.target.after.acceptSocial).toBe(true)
    expect(met.memory.placeId).toBe('kiln-market')
    expect(met.target.after.crossHousehold).toBe(true)
    expect(met.target.after.lastMetPlaceId).toBe('kiln-market')

    const together = influenceOn(met.city, 'beck', 'ada', { placeId: 'kiln-market', situation: 'social' })
    city = arrive(met.city, 'ada', 'ada-home', 10 * 60)
    city = arrive(city, 'beck', 'beck-home', 10 * 60)
    const apart = influenceOn(city, 'beck', 'ada', { situation: 'social' })
    const phantomLot = influenceOn(city, 'beck', 'ada', { placeId: 'kiln-market', situation: 'social' })

    expect(apart.acceptSocial).toBe(true)
    expect(apart.seekCompany).toBe(false)
    expect(apart.reasons).not.toContain('together-now')
    expect(together.willingness).toBeGreaterThan(apart.willingness)
    expect(phantomLot).toEqual(apart)
    expect(getBond(city, 'beck', 'ada')).toMatchObject(getBond(met.city, 'beck', 'ada') ?? {})
    expect(peopleInHousehold(city, 'north-walk').map((person) => person.id)).toEqual(['ada'])
    expect(peopleInHousehold(city, 'cinder-court').map((person) => person.id)).toEqual(['beck'])
    expect(bondsCrossingHouseholds(city)).toHaveLength(2)
  })

  it('treats same-household and cross-household meetings with the same feelings', () => {
    const cross = interact(
      at(blankCity(), 'kiln-market', ['ada', 'beck'], 50),
      'kiln-market',
      'ada',
      'beck',
      'pleasant_talk',
      60,
    ).city
    let same = createCity('cinder')
    same = addPerson(same, { id: 'ada', householdId: 'north-walk' })
    same = addPerson(same, { id: 'beck', householdId: 'north-walk' })
    same = addPlace(same, { id: 'kiln-market', name: 'Kiln market', kind: 'shop' })
    same = interact(at(same, 'kiln-market', ['ada', 'beck'], 50), 'kiln-market', 'ada', 'beck', 'pleasant_talk', 60).city

    const crossBond = getBond(cross, 'ada', 'beck')
    const sameBond = getBond(same, 'ada', 'beck')
    expect(sameBond).toMatchObject({
      affection: crossBond?.affection,
      trust: crossBond?.trust,
      familiarity: crossBond?.familiarity,
      resentment: crossBond?.resentment,
      compatibility: crossBond?.compatibility,
    })
    expect(influenceOn(cross, 'ada', 'beck').willingness).toBe(influenceOn(same, 'ada', 'beck').willingness)
    expect(influenceOn(cross, 'ada', 'beck').crossHousehold).toBe(true)
    expect(influenceOn(same, 'ada', 'beck').crossHousehold).toBe(false)
  })

  it('keeps every household on one graph when a third person meets them somewhere else', () => {
    let city = blankCity()
    city = addPerson(city, { id: 'cho', householdId: 'east-lane', traits: { sociability: 0.7 } })
    city = addPlace(city, { id: 'cho-home', name: 'East Lane house', kind: 'residence', householdId: 'east-lane' })
    city = addPlace(city, { id: 'cinder-park', name: 'Cinder Park', kind: 'park' })

    city = interact(at(city, 'kiln-market', ['ada', 'beck'], 100), 'kiln-market', 'ada', 'beck', 'pleasant_talk', 110).city
    const afterMarket = getBond(city, 'ada', 'beck')

    city = arrive(city, 'ada', 'cinder-park', 200)
    city = arrive(city, 'cho', 'cinder-park', 200)
    city = interact(city, 'cinder-park', 'cho', 'ada', 'shared_meal', 220).city

    expect(getBond(city, 'ada', 'beck')).toEqual(afterMarket)
    expect(getBond(city, 'beck', 'cho')).toBeNull()
    expect(influenceOn(city, 'beck', 'cho').met).toBe(false)
    expect(influenceOn(city, 'beck', 'cho').acceptSocial).toBe(false)
    expect(getBond(city, 'ada', 'cho')?.firstMetPlaceId).toBe('cinder-park')

    const meal = influenceOn(city, 'ada', 'cho', { situation: 'meal' })
    const social = influenceOn(city, 'ada', 'cho', { situation: 'social' })
    expect(meal.willingness).toBeGreaterThan(social.willingness)
    expect(meal.reasons).toContain('memory:shared_meal')

    city = arrive(city, 'ada', 'ada-home', 300)
    city = arrive(city, 'cho', 'cho-home', 300)
    city = arrive(city, 'beck', 'beck-home', 300)
    expect(influenceOn(city, 'beck', 'ada').acceptSocial).toBe(true)
    expect(getBond(city, 'ada', 'cho')).not.toBeNull()
    expect(bondsCrossingHouseholds(city).length).toBeGreaterThanOrEqual(4)
  })

  it('remembers the first meeting place after they talk again across town', () => {
    let city = interact(
      at(blankCity(), 'kiln-market', ['ada', 'beck'], 100),
      'kiln-market',
      'ada',
      'beck',
      'pleasant_talk',
      110,
    ).city
    city = addPlace(city, { id: 'cinder-park', name: 'Cinder Park', kind: 'park' })
    city = interact(at(city, 'cinder-park', ['ada', 'beck'], 400), 'cinder-park', 'ada', 'beck', 'pleasant_talk', 420).city
    expect(getBond(city, 'ada', 'beck')).toMatchObject({
      firstMetPlaceId: 'kiln-market',
      lastMetPlaceId: 'cinder-park',
      meetingCount: 2,
    })
  })

  it('allows a guest in a residence without splitting the graph, and refuses a meeting they did not attend', () => {
    let city = interact(
      at(blankCity(), 'kiln-market', ['ada', 'beck'], 100),
      'kiln-market',
      'ada',
      'beck',
      'greet',
      110,
    ).city
    const greeted = getBond(city, 'ada', 'beck')
    city = at(city, 'ada-home', ['ada', 'beck'], 180)
    const visit = interact(city, 'ada-home', 'beck', 'ada', 'help', 190)
    expect(getBond(visit.city, 'ada', 'beck')?.familiarity).toBeGreaterThan(greeted?.familiarity ?? 0)
    expect(getBond(visit.city, 'ada', 'beck')?.firstMetPlaceId).toBe('kiln-market')
    expect(visit.memory.placeId).toBe('ada-home')

    expect(() => interact(visit.city, 'kiln-market', 'ada', 'beck', 'pleasant_talk', 200)).toThrow(
      /not both at kiln-market/,
    )
    expect(getBond(visit.city, 'ada', 'beck')?.lastMetPlaceId).toBe('ada-home')
  })

  it('moving house does not clear who they have met', () => {
    let city = interact(
      at(blankCity(), 'kiln-market', ['ada', 'beck'], 100),
      'kiln-market',
      'ada',
      'beck',
      'pleasant_talk',
      120,
    ).city
    const before = getBond(city, 'beck', 'ada')
    city = setHomeHousehold(city, 'ada', 'east-lane')
    expect(getBond(city, 'beck', 'ada')).toEqual(before)
    expect(influenceOn(city, 'beck', 'ada').acceptSocial).toBe(true)
    expect(influenceOn(city, 'beck', 'ada').crossHousehold).toBe(true)
  })

  it('a shared meal is remembered later as a meal, including after a grudge fades only partway', () => {
    let city = interact(
      at(blankCity(), 'kiln-market', ['ada', 'beck'], 100),
      'kiln-market',
      'ada',
      'beck',
      'shared_meal',
      130,
    ).city
    city = arrive(city, 'ada', 'ada-home', 200)
    city = arrive(city, 'beck', 'beck-home', 200)
    const laterMeal = influenceOn(city, 'beck', 'ada', { situation: 'meal' })
    const laterSocial = influenceOn(city, 'beck', 'ada', { situation: 'social' })
    expect(laterMeal.willingness).toBeGreaterThan(laterSocial.willingness)

    city = at(city, 'kiln-market', ['ada', 'beck'], 300)
    city = interact(city, 'kiln-market', 'ada', 'beck', 'pleasant_talk', 310).city
    city = interact(city, 'kiln-market', 'ada', 'beck', 'pleasant_talk', 340).city
    city = interact(city, 'kiln-market', 'ada', 'beck', 'betray', 400).city
    const trust = getBond(city, 'beck', 'ada')?.trust
    city = arrive(city, 'ada', 'ada-home', 420)
    city = arrive(city, 'beck', 'beck-home', 420)
    expect(influenceOn(city, 'beck', 'ada').avoid).toBe(true)

    const faded = advanceCity(city, 40 * 3600)
    expect(getBond(faded, 'beck', 'ada')?.trust).toBe(trust)
    expect(getBond(faded, 'beck', 'ada')?.resentment).toBe(0)
    expect(influenceOn(faded, 'beck', 'ada').avoid).toBe(false)
    expect(influenceOn(faded, 'beck', 'ada').acceptSocial).toBe(false)
  })

  it('refuses a shared place owned by a household, a self meeting, and time that runs backward', () => {
    const city = blankCity()
    expect(() => addPlace(city, { id: 'plaza', name: 'Plaza', kind: 'shop', householdId: 'north-walk' })).toThrow(
      /belongs to the city/,
    )
    expect(() => interact(at(city, 'kiln-market', ['ada'], 10), 'kiln-market', 'ada', 'ada', 'greet', 11)).toThrow(
      /themself/,
    )
    expect(() => arrive(at(city, 'kiln-market', ['ada'], 50), 'ada', 'ada-home', 40)).toThrow(/cannot arrive/)
  })
})
