import { describe, expect, it } from 'vitest'
import {
  JEALOUSY_TRUST_LOSS,
  REASSURE_TRUST_RESTORE,
  addPerson,
  addPlace,
  arrangeNeighborhood,
  getBond,
  influenceOn,
  jealousOf,
  planGathering,
  romanticWith,
} from '../src/index.ts'
import type { CityRelationships, NeighborhoodMap } from '../src/index.ts'
import { at, blankCity, interact } from './helpers.ts'
import { showcaseMap } from '../src/showcase.ts'

function talks(city: CityRelationships, a: string, b: string, start: number): CityRelationships {
  let next = at(city, 'kiln-market', [a, b], start)
  next = interact(next, 'kiln-market', a, b, 'pleasant_talk', start + 20).city
  return interact(next, 'kiln-market', a, b, 'pleasant_talk', start + 80).city
}

function court(city: CityRelationships, a: string, b: string, start: number): CityRelationships {
  let next = talks(city, a, b, start)
  next = interact(next, 'kiln-market', a, b, 'flirt', start + 140).city
  return interact(next, 'kiln-market', a, b, 'romance', start + 180).city
}

describe('later behavior from social situations', () => {
  it('an introduction lets a new pair be invited before they are close', () => {
    let city = talks(blankCity(), 'ada', 'beck', 100)
    expect(() => interact(city, 'kiln-market', 'ada', 'beck', 'introduce', 240)).toThrow(/nobody else/)

    city = addPerson(city, { id: 'cho', householdId: 'east-lane' })
    city = addPlace(city, { id: 'cho-home', name: 'East Lane house', kind: 'residence', householdId: 'east-lane' })
    city = addPlace(city, { id: 'cinder-park', name: 'Cinder Park', kind: 'park' })
    city = at(city, 'beck-home', ['beck'], 300)
    city = talks(city, 'ada', 'cho', 400)
    const people = ['ada', 'beck', 'cho']
    const before = planGathering(city, 'beck', 'cinder-park', people)
    expect(before.excluded.find((row) => row.personId === 'cho')?.reasons).toEqual(['never-met'])

    city = at(city, 'kiln-market', ['ada', 'beck', 'cho'], 700)
    const introduced = interact(city, 'kiln-market', 'ada', 'beck', 'introduce', 740)
    expect(introduced.memory.note).toBe('Made an introduction at Kiln market')
    const bond = getBond(introduced.city, 'beck', 'cho')
    expect(bond?.affection).toBeLessThan(40)
    const after = planGathering(introduced.city, 'beck', 'cinder-park', people)
    expect(after.guests.find((guest) => guest.personId === 'cho')?.reasons).toEqual(['introduced'])
  })

  it('a snub stops the visit and the invitation without becoming avoidance', () => {
    let city = talks(blankCity(), 'ada', 'beck', 100)
    city = addPlace(city, { id: 'cinder-park', name: 'Cinder Park', kind: 'park' })
    const map = showcaseMap(['ada', 'beck'])
    expect(arrangeNeighborhood(city, map).lines).toContain('ada visits beck at Cinder Court house')
    expect(planGathering(city, 'ada', 'cinder-park', ['ada', 'beck']).guests.map((guest) => guest.personId)).toEqual(['beck'])

    city = at(city, 'kiln-market', ['ada', 'beck'], 400)
    const snubbed = interact(city, 'kiln-market', 'ada', 'beck', 'snub', 440)
    expect(snubbed.memory.note).toBe('Snubbed at Kiln market')
    expect(influenceOn(snubbed.city, 'beck', 'ada').avoid).toBe(false)
    expect(influenceOn(snubbed.city, 'ada', 'beck').avoid).toBe(false)
    expect(arrangeNeighborhood(snubbed.city, map).visits).toEqual([])
    expect(planGathering(snubbed.city, 'ada', 'cinder-park', ['ada', 'beck']).excluded[0]?.reasons).toContain('snub')
  })

  it('taking space stops a romantic visit until someone reaches out', () => {
    let city = court(blankCity(), 'ada', 'beck', 100)
    const map = showcaseMap(['ada', 'beck'])
    const resentment = getBond(city, 'beck', 'ada')?.resentment ?? 0
    expect(arrangeNeighborhood(city, map).visits).toHaveLength(1)
    expect(romanticWith(city, 'ada', 'beck')).toBe(true)

    city = at(city, 'kiln-market', ['ada', 'beck'], 400)
    const apart = interact(city, 'kiln-market', 'ada', 'beck', 'distance', 440)
    expect(romanticWith(apart.city, 'ada', 'beck')).toBe(true)
    expect(getBond(apart.city, 'beck', 'ada')?.resentment).toBe(resentment)
    expect(arrangeNeighborhood(apart.city, map).visits).toEqual([])

    const back = interact(apart.city, 'kiln-market', 'beck', 'ada', 'reach_out', 500)
    expect(romanticWith(back.city, 'ada', 'beck')).toBe(true)
    expect(arrangeNeighborhood(back.city, map).visits).toHaveLength(1)
    expect(() => interact(city, 'kiln-market', 'ada', 'beck', 'reach_out', 460)).toThrow(/not taking space/)
  })

  it('reassurance restores the trust jealousy took, and the shared seat', () => {
    let city = court(blankCity(), 'ada', 'beck', 100)
    city = addPerson(city, { id: 'cho', householdId: 'east-lane' })
    city = addPlace(city, { id: 'cho-home', name: 'East Lane house', kind: 'residence', householdId: 'east-lane' })
    city = addPlace(city, { id: 'cinder-park', name: 'Cinder Park', kind: 'park' })
    const trustAfterRomance = getBond(city, 'beck', 'ada')?.trust ?? 0
    city = at(city, 'beck-home', ['beck'], 400)
    city = talks(city, 'ada', 'cho', 500)
    city = interact(city, 'kiln-market', 'ada', 'cho', 'flirt', 700).city
    const quiet = interact(city, 'kiln-market', 'ada', 'cho', 'romance', 760)
    expect(getBond(quiet.city, 'beck', 'ada')?.trust).toBe(trustAfterRomance)

    const witnessed = at(city, 'kiln-market', ['beck'], 800)
    const exposed = interact(witnessed, 'kiln-market', 'ada', 'cho', 'romance', 840)
    const jealousTrust = getBond(exposed.city, 'beck', 'ada')?.trust ?? 0
    expect(jealousTrust).toBe(trustAfterRomance - JEALOUSY_TRUST_LOSS)
    expect(jealousOf(exposed.city, 'beck', 'ada')).toBe(true)

    const map: NeighborhoodMap = {
      ...showcaseMap(['ada', 'beck', 'cho']),
      gathering: { hostId: 'ada', placeId: 'cinder-park' },
    }
    const jealousScene = arrangeNeighborhood(exposed.city, map)
    expect(jealousScene.seats.find((seat) => seat.personId === 'ada')?.beside ?? []).not.toContain('beck')

    expect(() => interact(talks(blankCity(), 'ada', 'beck', 100), 'kiln-market', 'ada', 'beck', 'reassure', 400)).toThrow(/not jealous/)

    const together = at(exposed.city, 'kiln-market', ['ada', 'beck'], 900)
    const reassured = interact(together, 'kiln-market', 'ada', 'beck', 'reassure', 940)
    expect(getBond(reassured.city, 'beck', 'ada')?.trust).toBe(jealousTrust + REASSURE_TRUST_RESTORE)
    expect(jealousOf(reassured.city, 'beck', 'ada')).toBe(false)
    const scene = arrangeNeighborhood(reassured.city, map)
    expect(scene.seats.find((seat) => seat.personId === 'ada')?.beside).toContain('beck')
  })
})