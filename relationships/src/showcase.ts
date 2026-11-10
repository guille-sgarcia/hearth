import { addPerson, addPlace, arrive, createCity } from './city.ts'
import { applyInteraction } from './interactions.ts'
import { arrangeNeighborhood, renderNeighborhoodSvg } from './neighborhood.ts'
import type { NeighborhoodMap } from './neighborhood.ts'
import type { CityRelationships } from './types.ts'

const MAP: NeighborhoodMap = {
  places: [
    { id: 'ada-home', name: 'North Walk house', kind: 'residence', x: 40, z: 50 },
    { id: 'beck-home', name: 'Cinder Court house', kind: 'residence', x: 240, z: 50 },
    { id: 'cho-home', name: 'East Lane house', kind: 'residence', x: 40, z: 230 },
    { id: 'kiln-market', name: 'Kiln market', kind: 'shop', x: 140, z: 140 },
    { id: 'harbor-desk', name: 'Harbor desk', kind: 'workplace', x: 250, z: 220 },
    { id: 'cinder-park', name: 'Cinder Park', kind: 'park', x: 140, z: 250 },
  ],
  homes: [
    { personId: 'ada', placeId: 'ada-home' },
    { personId: 'beck', placeId: 'beck-home' },
    { personId: 'cho', placeId: 'cho-home' },
  ],
  seats: [
    { id: 'ada-0', placeId: 'ada-home', clusterId: 'ada-sofa', index: 0 },
    { id: 'ada-1', placeId: 'ada-home', clusterId: 'ada-sofa', index: 1 },
    { id: 'beck-0', placeId: 'beck-home', clusterId: 'beck-sofa', index: 0 },
    { id: 'beck-1', placeId: 'beck-home', clusterId: 'beck-sofa', index: 1 },
    { id: 'cho-0', placeId: 'cho-home', clusterId: 'cho-sofa', index: 0 },
    { id: 'cho-1', placeId: 'cho-home', clusterId: 'cho-sofa', index: 1 },
    { id: 'market-0', placeId: 'kiln-market', clusterId: 'market-bench', index: 0 },
    { id: 'market-1', placeId: 'kiln-market', clusterId: 'market-bench', index: 1 },
    { id: 'market-2', placeId: 'kiln-market', clusterId: 'market-bench', index: 2 },
    { id: 'desk-0', placeId: 'harbor-desk', clusterId: 'harbor-desk', index: 0 },
    { id: 'desk-1', placeId: 'harbor-desk', clusterId: 'harbor-desk', index: 1 },
    { id: 'park-0', placeId: 'cinder-park', clusterId: 'park-bench', index: 0 },
    { id: 'park-1', placeId: 'cinder-park', clusterId: 'park-bench', index: 1 },
    { id: 'park-2', placeId: 'cinder-park', clusterId: 'park-side', index: 0 },
  ],
}

export function showcaseMap(people: string[] = ['ada', 'beck', 'cho']): NeighborhoodMap {
  return {
    places: MAP.places.map((place) => ({ ...place })),
    homes: MAP.homes.filter((home) => people.includes(home.personId)).map((home) => ({ ...home })),
    seats: MAP.seats.map((seat) => ({ ...seat })),
  }
}

function cityWith(people: string[]): CityRelationships {
  let city = createCity('cinder-reach')
  const households: Record<string, string> = {
    ada: 'north-walk',
    beck: 'cinder-court',
    cho: 'east-lane',
  }
  for (const personId of people) {
    const householdId = households[personId]
    if (!householdId) throw new Error(`unknown person ${personId}`)
    city = addPerson(city, { id: personId, householdId })
  }
  city = addPlace(city, { id: 'ada-home', name: 'North Walk house', kind: 'residence', householdId: 'north-walk' })
  city = addPlace(city, { id: 'beck-home', name: 'Cinder Court house', kind: 'residence', householdId: 'cinder-court' })
  city = addPlace(city, { id: 'cho-home', name: 'East Lane house', kind: 'residence', householdId: 'east-lane' })
  city = addPlace(city, { id: 'kiln-market', name: 'Kiln market', kind: 'shop' })
  city = addPlace(city, { id: 'harbor-desk', name: 'Harbor desk', kind: 'workplace' })
  city = addPlace(city, { id: 'cinder-park', name: 'Cinder Park', kind: 'park' })
  return city
}

function meet(
  city: CityRelationships,
  placeId: string,
  a: string,
  b: string,
  kind: 'pleasant_talk' | 'shared_work' | 'betray',
  simSeconds: number,
): CityRelationships {
  let next = arrive(city, a, placeId, simSeconds)
  next = arrive(next, b, placeId, simSeconds)
  return applyInteraction(next, { placeId, actorId: a, targetId: b, kind, simSeconds: simSeconds + 30 }).city
}

/** Two long talks. One of them goes to the other's house and they share the sofa. */
export function friendsVisit(): CityRelationships {
  let city = cityWith(['ada', 'beck'])
  city = meet(city, 'kiln-market', 'ada', 'beck', 'pleasant_talk', 1000)
  city = meet(city, 'kiln-market', 'ada', 'beck', 'pleasant_talk', 2000)
  return city
}

/** The same warmth, then a broken promise. The harmed person stays away. */
export function afterBetrayal(): CityRelationships {
  let city = friendsVisit()
  city = meet(city, 'kiln-market', 'ada', 'beck', 'betray', 4000)
  return city
}

/** Shared work builds respect. They sit at the desk and do not visit a home. */
export function colleagues(): CityRelationships {
  let city = cityWith(['ada', 'beck'])
  for (let shift = 0; shift < 5; shift += 1) {
    city = meet(city, 'harbor-desk', 'ada', 'beck', 'shared_work', 5000 + shift * 1000)
  }
  return city
}

export function renderShowcaseSvg(): string {
  const panels = [
    { title: 'Who visits', city: friendsVisit(), people: ['ada', 'beck'] },
    { title: 'Who avoids', city: afterBetrayal(), people: ['ada', 'beck'] },
    { title: 'Who sits together', city: colleagues(), people: ['ada', 'beck'] },
  ]
  const width = 640
  const height = 420
  const gap = 20
  const body = panels
    .map((panel, index) => {
      const scene = arrangeNeighborhood(panel.city, showcaseMap(panel.people))
      const svg = renderNeighborhoodSvg(scene, showcaseMap(panel.people), panel.title)
      return `<g transform="translate(${index * (width + gap)} 0)">${svg}</g>`
    })
    .join('')
  const total = panels.length * width + (panels.length - 1) * gap
  return `<svg xmlns="http://www.w3.org/2000/svg" width="${total}" height="${height}" viewBox="0 0 ${total} ${height}">${body}</svg>\n`
}
