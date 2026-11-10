import { describe, expect, it } from 'vitest'
import {
  NEIGHBORHOOD,
  addPerson,
  addPlace,
  arrangeNeighborhood,
  deserializeCity,
  getBond,
  influenceOn,
  planGathering,
  renderNeighborhoodSvg,
  romanticWith,
  serializeCity,
} from '../src/index.ts'
import type { CityRelationships, NeighborhoodMap } from '../src/index.ts'
import { at, blankCity, interact } from './helpers.ts'
import { showcaseMap } from '../src/showcase.ts'

function courtship(): CityRelationships {
  let city = at(blankCity(), 'kiln-market', ['ada', 'beck'], 100)
  city = interact(city, 'kiln-market', 'ada', 'beck', 'pleasant_talk', 120).city
  city = interact(city, 'kiln-market', 'ada', 'beck', 'flirt', 160).city
  return city
}

describe('romance, breakup, and a hosted gathering', () => {
  it('a welcome romance puts them in the same house', () => {
    const before = courtship()
    expect(romanticWith(before, 'ada', 'beck')).toBe(false)
    expect(arrangeNeighborhood(before, showcaseMap(['ada', 'beck'])).visits).toEqual([])

    const cold = interact(at(blankCity(), 'kiln-market', ['ada', 'beck'], 100), 'kiln-market', 'ada', 'beck', 'romance', 140)
    expect(cold.memory.note).toBe('Romance did not land at Kiln market')
    expect(romanticWith(cold.city, 'ada', 'beck')).toBe(false)

    const begun = interact(before, 'kiln-market', 'ada', 'beck', 'romance', 200)
    expect(begun.memory.note).toBe('Began a romance at Kiln market')
    expect(romanticWith(begun.city, 'ada', 'beck')).toBe(true)
    expect(getBond(begun.city, 'beck', 'ada')?.attraction).toBeGreaterThan(getBond(before, 'beck', 'ada')?.attraction ?? 0)
    expect(influenceOn(begun.city, 'beck', 'ada', { situation: 'romance' }).tone).toBe('fond')

    const scene = arrangeNeighborhood(begun.city, showcaseMap(['ada', 'beck']))
    expect(scene.lines).toContain('ada visits beck at Cinder Court house')
    expect(scene.lines).toContain('ada is romantic with beck at Cinder Court house')
    expect(scene.romances[0]?.reasons).toEqual(expect.arrayContaining(['affection', 'attraction']))
    expect(scene.visits[0]?.reasons).toContain('attraction')
    expect(scene.presence.find((row) => row.personId === 'ada')?.posture).toBe('visiting')
    expect(renderNeighborhoodSvg(scene, showcaseMap(['ada', 'beck']), 'Romance')).toContain('data-romance="ada beck"')
  })

  it('a breakup leaves resentment and stops the visits', () => {
    const together = interact(courtship(), 'kiln-market', 'ada', 'beck', 'romance', 200).city
    const before = arrangeNeighborhood(together, showcaseMap(['ada', 'beck']))
    expect(before.visits.length).toBe(1)
    const resentmentBefore = getBond(together, 'beck', 'ada')?.resentment ?? 0

    expect(() => interact(at(blankCity(), 'kiln-market', ['ada', 'beck'], 100), 'kiln-market', 'ada', 'beck', 'breakup', 140)).toThrow(
      /not romantic/,
    )

    const ended = interact(together, 'kiln-market', 'ada', 'beck', 'breakup', 260)
    expect(ended.memory.note).toBe('Ended the romance at Kiln market')
    expect(romanticWith(ended.city, 'ada', 'beck')).toBe(false)
    const left = getBond(ended.city, 'beck', 'ada')
    expect(left?.resentment).toBeGreaterThanOrEqual(NEIGHBORHOOD.welcomeResentment)
    expect(left?.resentment).toBeGreaterThan(resentmentBefore)
    expect(getBond(ended.city, 'ada', 'beck')?.resentment).toBeGreaterThan(resentmentBefore)

    const scene = arrangeNeighborhood(ended.city, showcaseMap(['ada', 'beck']))
    expect(scene.visits).toEqual([])
    expect(scene.romances).toEqual([])
    expect(scene.together).toEqual([])
    expect(scene.lines).toContain('ada ended the romance with beck')
    expect(scene.partings[0]).toMatchObject({ actorId: 'ada', otherId: 'beck' })
    expect(scene.partings[0]?.resentment).toBe(left?.resentment)
    expect(scene.presence.find((row) => row.personId === 'ada')?.placeId).toBe('ada-home')
    expect(scene.presence.find((row) => row.personId === 'beck')?.placeId).toBe('beck-home')
    expect(scene.lines.some((line) => line.includes('visits'))).toBe(false)

    const restored = arrangeNeighborhood(deserializeCity(serializeCity(ended.city)), showcaseMap(['ada', 'beck']))
    expect(restored.lines).toEqual(scene.lines)
    expect(renderNeighborhoodSvg(scene, showcaseMap(['ada', 'beck']), 'Breakup')).toContain('data-parting="ada beck"')
  })

  it('invites one gathering from affection, respect, and a grudge', () => {
    let city = blankCity()
    city = addPerson(city, { id: 'cho', householdId: 'east-lane' })
    city = addPerson(city, { id: 'dee', householdId: 'south-walk' })
    city = addPlace(city, { id: 'cho-home', name: 'East Lane house', kind: 'residence', householdId: 'east-lane' })
    city = addPlace(city, { id: 'dee-home', name: 'South Walk house', kind: 'residence', householdId: 'south-walk' })
    city = addPlace(city, { id: 'harbor-desk', name: 'Harbor desk', kind: 'workplace' })
    city = addPlace(city, { id: 'cinder-park', name: 'Cinder Park', kind: 'park' })

    city = at(city, 'kiln-market', ['ada', 'beck'], 1000)
    city = interact(city, 'kiln-market', 'ada', 'beck', 'pleasant_talk', 1100).city
    city = interact(city, 'kiln-market', 'ada', 'beck', 'pleasant_talk', 1300).city
    for (let shift = 0; shift < 5; shift += 1) {
      const simSeconds = 2000 + shift * 400
      city = at(city, 'harbor-desk', ['ada', 'cho'], simSeconds)
      city = interact(city, 'harbor-desk', 'ada', 'cho', 'shared_work', simSeconds + 30).city
    }
    city = at(city, 'kiln-market', ['ada', 'dee'], 5000)
    city = interact(city, 'kiln-market', 'ada', 'dee', 'insult', 5100).city
    city = interact(city, 'kiln-market', 'ada', 'dee', 'insult', 5300).city

    const people = ['ada', 'beck', 'cho', 'dee']
    const map: NeighborhoodMap = {
      ...showcaseMap(people),
      homes: [
        ...showcaseMap(people).homes,
        { personId: 'dee', placeId: 'dee-home' },
      ],
      places: [
        ...showcaseMap(people).places,
        { id: 'dee-home', name: 'South Walk house', kind: 'residence', x: 240, z: 230 },
      ],
      seats: [
        ...showcaseMap(people).seats,
        { id: 'dee-0', placeId: 'dee-home', clusterId: 'dee-sofa', index: 0 },
        { id: 'dee-1', placeId: 'dee-home', clusterId: 'dee-sofa', index: 1 },
      ],
      gathering: { hostId: 'ada', placeId: 'cinder-park' },
    }
    const planned = planGathering(city, 'ada', 'cinder-park', people, map)
    expect(planned.guests.map((guest) => guest.personId)).toEqual(['beck', 'cho'])
    expect(planned.guests.find((guest) => guest.personId === 'beck')?.reasons).toContain('affection')
    expect(planned.guests.find((guest) => guest.personId === 'cho')?.reasons).toEqual(['respect'])
    expect(planned.excluded.find((row) => row.personId === 'dee')?.reasons).toContain('resentment')

    const before = serializeCity(city)
    const scene = arrangeNeighborhood(city, map)
    expect(serializeCity(city)).toBe(before)
    expect(scene.gathering).toEqual(planned)
    expect(scene.lines).toContain('ada gathers beck and cho at Cinder Park')
    expect(scene.lines.some((line) => line.includes('gathers') && line.includes('dee'))).toBe(false)
    for (const personId of ['ada', 'beck', 'cho']) {
      expect(scene.presence.find((row) => row.personId === personId)).toMatchObject({
        placeId: 'cinder-park',
        posture: 'gathered',
      })
    }
    expect(scene.presence.find((row) => row.personId === 'dee')).toMatchObject({ placeId: 'dee-home', posture: 'home' })
    expect(renderNeighborhoodSvg(scene, map, 'Gathering')).toContain('data-gather="ada beck cho"')
  })
})