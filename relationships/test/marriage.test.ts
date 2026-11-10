import { describe, expect, it } from 'vitest'
import {
  JEALOUSY_TRUST_LOSS,
  addPerson,
  addPlace,
  arrangeNeighborhood,
  deserializeCity,
  getBond,
  getPerson,
  jealousOf,
  peopleInHousehold,
  renderNeighborhoodSvg,
  serializeCity,
} from '../src/index.ts'
import type { CityRelationships, NeighborhoodMap } from '../src/index.ts'
import { at, blankCity, interact } from './helpers.ts'
import { showcaseMap } from '../src/showcase.ts'

function romance(city: CityRelationships, actorId: string, targetId: string, start: number): CityRelationships {
  let next = at(city, 'kiln-market', [actorId, targetId], start)
  next = interact(next, 'kiln-market', actorId, targetId, 'pleasant_talk', start + 20).city
  next = interact(next, 'kiln-market', actorId, targetId, 'flirt', start + 60).city
  return next
}

describe('marriage and jealousy', () => {
  it('moves a married couple into one home', () => {
    let city = romance(blankCity(), 'ada', 'beck', 100)
    city = interact(city, 'kiln-market', 'ada', 'beck', 'romance', 200).city
    const map = showcaseMap(['ada', 'beck'])
    const visiting = arrangeNeighborhood(city, map)
    expect(visiting.lines).toContain('ada visits beck at Cinder Court house')
    expect(getPerson(city, 'ada')?.householdId).toBe('north-walk')

    expect(() => interact(city, 'kiln-market', 'ada', 'beck', 'marry', 240)).toThrow(/at a home/)
    expect(() => interact(at(blankCity(), 'kiln-market', ['ada', 'beck'], 100), 'kiln-market', 'ada', 'beck', 'marry', 140)).toThrow(
      /not romantic/,
    )

    city = at(city, 'beck-home', ['ada', 'beck'], 400)
    const married = interact(city, 'beck-home', 'ada', 'beck', 'marry', 430)
    expect(married.memory.note).toBe('Married at Cinder Court house')
    expect(getPerson(married.city, 'ada')?.householdId).toBe('cinder-court')
    expect(getPerson(married.city, 'beck')?.householdId).toBe('cinder-court')
    expect(peopleInHousehold(married.city, 'cinder-court').map((person) => person.id)).toEqual(['ada', 'beck'])
    expect(peopleInHousehold(married.city, 'north-walk')).toEqual([])

    const scene = arrangeNeighborhood(married.city, map)
    expect(scene.visits).toEqual([])
    expect(scene.lines).toContain('ada lives with beck at Cinder Court house')
    expect(scene.lines).toContain('ada sits with beck at Cinder Court house')
    expect(scene.presence.find((row) => row.personId === 'ada')).toMatchObject({ placeId: 'beck-home', posture: 'home' })
    expect(scene.presence.find((row) => row.personId === 'beck')).toMatchObject({ placeId: 'beck-home', posture: 'home' })
    expect(scene.seats.find((seat) => seat.personId === 'ada')?.beside).toContain('beck')
    expect(renderNeighborhoodSvg(scene, map, 'Marriage')).toContain('data-lives="ada beck"')

    const restored = arrangeNeighborhood(deserializeCity(serializeCity(married.city)), map)
    expect(restored.lines).toEqual(scene.lines)
  })

  it('cuts trust and the shared seat when a romance happens in front of a partner', () => {
    let city = romance(blankCity(), 'ada', 'beck', 100)
    city = interact(city, 'kiln-market', 'ada', 'beck', 'romance', 200).city
    city = addPerson(city, { id: 'cho', householdId: 'east-lane' })
    city = addPlace(city, { id: 'cho-home', name: 'East Lane house', kind: 'residence', householdId: 'east-lane' })
    city = addPlace(city, { id: 'cinder-park', name: 'Cinder Park', kind: 'park' })
    city = at(city, 'beck-home', ['beck'], 300)
    city = romance(city, 'ada', 'cho', 400)
    const trustBefore = getBond(city, 'beck', 'ada')?.trust ?? 0
    const adaTrustBefore = getBond(city, 'ada', 'beck')?.trust ?? 0

    const quiet = interact(city, 'kiln-market', 'ada', 'cho', 'romance', 500)
    expect(jealousOf(quiet.city, 'beck', 'ada')).toBe(false)
    expect(getBond(quiet.city, 'beck', 'ada')?.trust).toBe(trustBefore)

    const witnessed = at(city, 'kiln-market', ['beck'], 520)
    const exposed = interact(witnessed, 'kiln-market', 'ada', 'cho', 'romance', 540)
    expect(exposed.memory.note).toBe('Began a romance at Kiln market')
    expect(getBond(exposed.city, 'beck', 'ada')?.trust).toBe(trustBefore - JEALOUSY_TRUST_LOSS)
    expect(getBond(exposed.city, 'ada', 'beck')?.trust).toBe(adaTrustBefore)
    expect(jealousOf(exposed.city, 'beck', 'ada')).toBe(true)

    const map: NeighborhoodMap = {
      ...showcaseMap(['ada', 'beck', 'cho']),
      gathering: { hostId: 'ada', placeId: 'cinder-park' },
    }
    const before = arrangeNeighborhood(quiet.city, map)
    const after = arrangeNeighborhood(exposed.city, map)
    expect(before.seats.find((seat) => seat.personId === 'ada')?.beside).toContain('beck')
    expect(before.lines.some((line) => line.startsWith('ada sits with beck') || line.startsWith('beck sits with ada'))).toBe(true)
    expect(after.seats.find((seat) => seat.personId === 'ada')?.beside ?? []).not.toContain('beck')
    expect(after.seats.find((seat) => seat.personId === 'beck')?.beside ?? []).not.toContain('ada')
    expect(after.together.some((pair) => pair.a === 'ada' && pair.b === 'beck')).toBe(false)
    expect(after.lines).toContain('beck is jealous of ada')
    expect(after.presence.filter((row) => row.placeId === 'cinder-park').map((row) => row.personId).sort()).toEqual([
      'ada',
      'beck',
      'cho',
    ])
    expect(renderNeighborhoodSvg(after, map, 'Jealousy')).toContain('data-jealous="beck ada"')
  })
})