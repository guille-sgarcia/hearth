import {
  addPerson,
  addPlace,
  applyInteraction,
  arrive,
  createCity,
  type CityRelationships,
  type InteractionKind,
} from '../src/index.ts'

export function blankCity(): CityRelationships {
  let city = createCity('cinder-reach')
  city = addPerson(city, { id: 'ada', householdId: 'north-walk' })
  city = addPerson(city, { id: 'beck', householdId: 'cinder-court' })
  city = addPlace(city, { id: 'kiln-market', name: 'Kiln market', kind: 'shop' })
  city = addPlace(city, { id: 'ada-home', name: 'North Walk house', kind: 'residence', householdId: 'north-walk' })
  city = addPlace(city, { id: 'beck-home', name: 'Cinder Court house', kind: 'residence', householdId: 'cinder-court' })
  return city
}

export function at(
  city: CityRelationships,
  placeId: string,
  people: string[],
  simSeconds: number,
): CityRelationships {
  return people.reduce((current, personId) => arrive(current, personId, placeId, simSeconds), city)
}

export function interact(
  city: CityRelationships,
  placeId: string,
  actorId: string,
  targetId: string,
  kind: InteractionKind,
  simSeconds: number,
) {
  return applyInteraction(city, { placeId, actorId, targetId, kind, simSeconds })
}
