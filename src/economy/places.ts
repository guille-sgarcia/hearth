import type { City, CityPlace, Point } from './types.ts';

export function placeById(city: City, id: string): CityPlace | undefined {
  return city.places.find((place) => place.id === id);
}

/** Squared distance keeps the radius boundary exact for integer coordinates. */
export function isInsidePlace(place: CityPlace, point: Point): boolean {
  const dx = point.x - place.x;
  const dz = point.z - place.z;
  return dx * dx + dz * dz <= place.radius * place.radius;
}

export function distanceBetween(left: CityPlace, right: CityPlace): number {
  return Math.hypot(left.x - right.x, left.z - right.z);
}
