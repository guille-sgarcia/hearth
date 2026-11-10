import { MindInputError } from './errors.ts';
import { compileInterior } from './rooms.ts';
import {
  PLACE_KINDS,
  type CityMap,
  type CityPlace,
  type CityPoint,
  type CompiledCity,
  type PlaceKind,
} from './types.ts';

const LOT_KEYS = ['lot', 'lotId', 'lots', 'scene', 'scenes', 'lotScene', 'lotScenes'] as const;

function rejectLotKeys(value: object, label: string): void {
  for (const key of LOT_KEYS) {
    if (key in value) {
      throw new MindInputError(`${label} uses "${key}"; homes and public places stay on one city plane`);
    }
  }
}

function assertId(value: string, label: string): void {
  if (typeof value !== 'string' || value.length === 0) {
    throw new MindInputError(`${label} must be a non-empty id`);
  }
}

function assertMeters(value: number, label: string): void {
  if (typeof value !== 'number' || !Number.isFinite(value)) {
    throw new MindInputError(`${label} must be a finite number of meters`);
  }
}

function isPlaceKind(value: string): value is PlaceKind {
  return (PLACE_KINDS as readonly string[]).includes(value);
}

export function distance(left: CityPoint, right: CityPoint): number {
  return Math.hypot(left.x - right.x, left.z - right.z);
}

export function isInsidePlace(place: CityPlace, point: CityPoint): boolean {
  const dx = point.x - place.x;
  const dz = point.z - place.z;
  return dx * dx + dz * dz <= place.radius * place.radius;
}

/** The point where the segment from `from` toward the place center meets the radius. */
export function boundaryPoint(from: CityPoint, place: CityPlace): CityPoint {
  const dx = place.x - from.x;
  const dz = place.z - from.z;
  const dist = Math.hypot(dx, dz);
  if (dist <= place.radius || dist === 0) return { x: from.x, z: from.z };
  // A hair inside the radius, so rounding cannot leave the walker on the outside of the door.
  const inset = Math.min(1e-6, place.radius * 0.01);
  const travel = (dist - place.radius + inset) / dist;
  return { x: from.x + dx * travel, z: from.z + dz * travel };
}

export function compileCity(map: CityMap): CompiledCity {
  if (!map || typeof map !== 'object') throw new MindInputError('city map must be an object');
  rejectLotKeys(map, 'city map');
  if (!Array.isArray(map.places) || map.places.length === 0) {
    throw new MindInputError('a city needs at least one place');
  }
  if (!Array.isArray(map.walk) || !Array.isArray(map.links)) {
    throw new MindInputError('city walk nodes and links must be arrays');
  }

  const places = new Map<string, CityPlace>();
  for (const place of map.places) {
    if (!place || typeof place !== 'object') throw new MindInputError('each place must be an object');
    rejectLotKeys(place, `place "${place.id ?? '?'}"`);
    assertId(place.id, 'place id');
    assertId(place.name, `name for place "${place.id}"`);
    if (!isPlaceKind(place.kind)) {
      throw new MindInputError(`place "${place.id}" has unknown kind "${String(place.kind)}"`);
    }
    assertMeters(place.x, `place "${place.id}" x`);
    assertMeters(place.z, `place "${place.id}" z`);
    if (!Number.isFinite(place.radius) || place.radius <= 0) {
      throw new MindInputError(`place "${place.id}" radius must be greater than 0`);
    }
    if (places.has(place.id)) throw new MindInputError(`duplicate place "${place.id}"`);
    const stored: CityPlace = {
      id: place.id,
      name: place.name,
      kind: place.kind,
      x: place.x,
      z: place.z,
      radius: place.radius,
    };
    if (place.gateNodeId !== undefined) {
      assertId(place.gateNodeId, `gate for place "${place.id}"`);
      stored.gateNodeId = place.gateNodeId;
    }
    places.set(place.id, stored);
  }

  const nodes = new Map<string, { id: string; x: number; z: number }>();
  for (const node of map.walk) {
    if (!node || typeof node !== 'object') throw new MindInputError('each walk node must be an object');
    assertId(node.id, 'walk node id');
    assertMeters(node.x, `walk node "${node.id}" x`);
    assertMeters(node.z, `walk node "${node.id}" z`);
    if (nodes.has(node.id) || places.has(node.id)) {
      throw new MindInputError(`duplicate walk node "${node.id}"`);
    }
    nodes.set(node.id, { id: node.id, x: node.x, z: node.z });
  }

  for (const place of places.values()) {
    if (place.gateNodeId === undefined) continue;
    if (!nodes.has(place.gateNodeId)) {
      throw new MindInputError(`place "${place.id}" opens onto unknown street node "${place.gateNodeId}"`);
    }
  }

  const out = new Map<string, { to: string; meters: number }[]>();
  for (const id of nodes.keys()) out.set(id, []);

  for (const link of map.links) {
    if (!link || typeof link !== 'object') throw new MindInputError('each walk link must be an object');
    const from = nodes.get(link.from);
    const to = nodes.get(link.to);
    if (!from || !to) {
      throw new MindInputError(`walk link "${link.from}" -> "${link.to}" is missing a node`);
    }
    if (link.from === link.to) throw new MindInputError(`walk link "${link.from}" cannot loop`);
    const meters = link.meters ?? distance(from, to);
    if (!Number.isFinite(meters) || meters <= 0) {
      throw new MindInputError(`walk link "${link.from}" -> "${link.to}" must be longer than 0 meters`);
    }
    const edges = out.get(from.id);
    if (!edges) throw new MindInputError(`walk node "${from.id}" is missing its edge list`);
    const prior = edges.find((edge) => edge.to === to.id);
    if (!prior) edges.push({ to: to.id, meters });
    else if (meters < prior.meters) prior.meters = meters;
  }

  for (const edges of out.values()) edges.sort((left, right) => (left.to < right.to ? -1 : left.to > right.to ? 1 : 0));

  const interior = compileInterior(map, places, nodes, out);
  return { compiled: true, places, nodes, out, interior };
}

export function placeById(city: CompiledCity, id: string): CityPlace | undefined {
  return city.places.get(id);
}

/** Smallest containing place, then the lexicographically smaller id. */
export function placeContaining(city: CompiledCity, point: CityPoint): CityPlace | undefined {
  let best: CityPlace | undefined;
  for (const place of city.places.values()) {
    if (!isInsidePlace(place, point)) continue;
    if (!best || place.radius < best.radius || (place.radius === best.radius && place.id < best.id)) {
      best = place;
    }
  }
  return best;
}
