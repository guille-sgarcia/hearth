import { boundaryPoint, distance, isInsidePlace, placeContaining } from './city.ts';
import { MindInputError } from './errors.ts';
import { doorNodeId, roomsAt, sharesRoom, spotNodeId } from './rooms.ts';
import type { Affordance, CityPoint, CompiledCity, Route, RouteSegment, WalkNode } from './types.ts';

interface PathPick {
  meters: number;
  hops: number;
  key: string;
  ids: string[];
  linkMeters: number[];
}

function betterPath(next: PathPick, prev: PathPick): boolean {
  if (next.meters !== prev.meters) return next.meters < prev.meters;
  if (next.hops !== prev.hops) return next.hops < prev.hops;
  return next.key < prev.key;
}

function nearestNode(city: CompiledCity, point: CityPoint): WalkNode | undefined {
  let best: WalkNode | undefined;
  let bestDist = Infinity;
  for (const node of city.nodes.values()) {
    const dist = distance(node, point);
    if (
      dist < bestDist ||
      (dist === bestDist && (best === undefined || node.id < best.id))
    ) {
      best = node;
      bestDist = dist;
    }
  }
  return best;
}

function entryNode(city: CompiledCity, from: CityPoint): WalkNode | undefined {
  const here = placeContaining(city, from);
  if (here?.gateNodeId) return city.nodes.get(here.gateNodeId);
  return nearestNode(city, from);
}

/**
 * Shortest path on a directed graph. Lower meters win, then fewer nodes, then
 * the lexicographically smaller sequence of node ids. Link meters are positive,
 * so the first time a node is popped it is final.
 */
function searchGraph(
  hasNode: (id: string) => boolean,
  edgesFrom: (id: string) => readonly { to: string; meters: number }[],
  startId: string,
  goalId: string,
): PathPick | null {
  if (!hasNode(startId) || !hasNode(goalId)) return null;
  if (startId === goalId) {
    return { meters: 0, hops: 1, key: startId, ids: [startId], linkMeters: [] };
  }

  const best = new Map<string, PathPick>();
  const start: PathPick = { meters: 0, hops: 1, key: startId, ids: [startId], linkMeters: [] };
  best.set(startId, start);
  const queue: PathPick[] = [start];

  while (queue.length > 0) {
    let pickIndex = 0;
    for (let index = 1; index < queue.length; index += 1) {
      const candidate = queue[index];
      const current = queue[pickIndex];
      if (candidate && current && betterPath(candidate, current)) pickIndex = index;
    }
    const current = queue.splice(pickIndex, 1)[0];
    if (!current) break;
    const nodeId = current.ids[current.ids.length - 1];
    if (nodeId === undefined) break;
    const recorded = best.get(nodeId);
    if (!recorded || recorded.key !== current.key || recorded.meters !== current.meters) continue;
    if (nodeId === goalId) return current;

    for (const edge of edgesFrom(nodeId)) {
      const nextIds = current.ids.concat(edge.to);
      const next: PathPick = {
        meters: current.meters + edge.meters,
        hops: nextIds.length,
        key: nextIds.join('\0'),
        ids: nextIds,
        linkMeters: current.linkMeters.concat(edge.meters),
      };
      const previous = best.get(edge.to);
      if (previous && !betterPath(next, previous)) continue;
      best.set(edge.to, next);
      queue.push(next);
    }
  }
  return null;
}

function shortest(city: CompiledCity, startId: string, goalId: string): PathPick | null {
  return searchGraph(
    (id) => city.nodes.has(id),
    (id) => city.out.get(id) ?? [],
    startId,
    goalId,
  );
}

function pushSegment(segments: RouteSegment[], from: CityPoint, to: CityPoint, meters: number): void {
  if (meters <= 1e-9) return;
  segments.push({
    from: { x: from.x, z: from.z },
    to: { x: to.x, z: to.z },
    meters,
  });
}

export function finishRoute(
  destinationId: string | null,
  segments: RouteSegment[],
  fallback: CityPoint,
  spotId: string | null = null,
): Route {
  const points: CityPoint[] = [];
  const first = segments[0];
  if (!first) points.push({ x: fallback.x, z: fallback.z });
  else {
    points.push({ x: first.from.x, z: first.from.z });
    for (const segment of segments) points.push({ x: segment.to.x, z: segment.to.z });
  }
  let meters = 0;
  for (const segment of segments) meters += segment.meters;
  return { destinationId, spotId, segments, meters, points };
}

/**
 * Door-to-door route on the city plane.
 * With a walk network, the person leaves through the door of the place they
 * are in, follows directed streets, and stops on the destination radius.
 * Without streets, they walk the straight line on the same plane.
 * Returns null when the streets do not connect the two places.
 */
export function findRoute(city: CompiledCity, from: CityPoint, destinationId: string): Route | null {
  const dest = city.places.get(destinationId);
  if (!dest) throw new MindInputError(`unknown place "${destinationId}"`);
  if (isInsidePlace(dest, from)) return finishRoute(destinationId, [], from);

  if (city.nodes.size === 0) {
    const stop = boundaryPoint(from, dest);
    const segments: RouteSegment[] = [];
    pushSegment(segments, from, stop, distance(from, stop));
    return finishRoute(destinationId, segments, from);
  }

  const entry = entryNode(city, from);
  const exit = dest.gateNodeId ? city.nodes.get(dest.gateNodeId) : nearestNode(city, dest);
  if (!entry || !exit) return null;
  const path = shortest(city, entry.id, exit.id);
  if (!path) return null;

  const segments: RouteSegment[] = [];
  pushSegment(segments, from, entry, distance(from, entry));
  for (let index = 0; index < path.linkMeters.length; index += 1) {
    const fromId = path.ids[index];
    const toId = path.ids[index + 1];
    const meters = path.linkMeters[index];
    if (fromId === undefined || toId === undefined || meters === undefined) {
      throw new MindInputError('street path was incomplete');
    }
    const left = city.nodes.get(fromId);
    const right = city.nodes.get(toId);
    if (!left || !right) throw new MindInputError('street path names a missing node');
    pushSegment(segments, left, right, meters);
  }
  if (!isInsidePlace(dest, exit)) {
    const stop = boundaryPoint(exit, dest);
    pushSegment(segments, exit, stop, distance(exit, stop));
  }
  return finishRoute(destinationId, segments, from);
}

export function pointAlong(route: Route, meters: number): CityPoint {
  const origin = route.points[0];
  if (!origin) throw new MindInputError('route has no points');
  if (meters <= 0 || route.segments.length === 0) return { x: origin.x, z: origin.z };
  let left = meters;
  for (const segment of route.segments) {
    if (left <= segment.meters || segment.meters === 0) {
      const t = segment.meters === 0 ? 0 : left / segment.meters;
      return {
        x: segment.from.x + (segment.to.x - segment.from.x) * t,
        z: segment.from.z + (segment.to.z - segment.from.z) * t,
      };
    }
    left -= segment.meters;
  }
  const last = route.segments[route.segments.length - 1];
  if (!last) return { x: origin.x, z: origin.z };
  return { x: last.to.x, z: last.to.z };
}

const HERE = '__here__';

function coincident(nodes: Iterable<WalkNode>, point: CityPoint): WalkNode | undefined {
  let best: WalkNode | undefined;
  for (const node of nodes) {
    if (distance(node, point) > 1e-6) continue;
    if (!best || node.id < best.id) best = node;
  }
  return best;
}

/**
 * Walk from a point on the city plane to a bed, pantry, desk, or chair.
 * The route uses doorways between rooms and the street graph between buildings.
 * Returns null when no interior is compiled or the spot cannot be reached.
 */
export function findRoomRoute(city: CompiledCity, from: CityPoint, spotId: string): Route | null {
  const interior = city.interior;
  if (!interior) return null;
  const spot = interior.spots.get(spotId);
  if (!spot) return null;
  const goalId = spotNodeId(spotId);
  if (distance(from, spot) <= 1e-6) return finishRoute(spot.placeId, [], from, spotId);

  const standing = coincident(interior.nodes.values(), from);
  const startId = standing?.id ?? HERE;
  if (startId === goalId) return finishRoute(spot.placeId, [], from, spotId);

  const nodes = new Map(interior.nodes);
  const out = new Map<string, { to: string; meters: number }[]>();
  for (const [id, edges] of interior.out) out.set(id, edges.map((edge) => ({ to: edge.to, meters: edge.meters })));

  if (startId === HERE) {
    nodes.set(HERE, { id: HERE, x: from.x, z: from.z });
    const hereEdges: { to: string; meters: number }[] = [];
    const inside = roomsAt(city, from);
    if (inside.length > 0) {
      for (const node of interior.nodes.values()) {
        if (!sharesRoom(interior, node.id, inside)) continue;
        hereEdges.push({ to: node.id, meters: distance(from, node) });
      }
    } else if (city.nodes.size > 0) {
      const street = nearestNode(city, from);
      if (street) hereEdges.push({ to: street.id, meters: distance(from, street) });
    } else {
      for (const door of interior.doors.values()) {
        if (door.a !== 'outside' && door.b !== 'outside') continue;
        const node = interior.nodes.get(doorNodeId(door.id));
        if (!node) continue;
        hereEdges.push({ to: node.id, meters: distance(from, node) });
      }
      hereEdges.sort((left, right) => left.meters - right.meters || (left.to < right.to ? -1 : 1));
      const closest = hereEdges[0];
      hereEdges.length = 0;
      if (closest && closest.meters > 0) hereEdges.push(closest);
    }
    hereEdges.sort((left, right) => (left.to < right.to ? -1 : left.to > right.to ? 1 : 0));
    out.set(HERE, hereEdges.filter((edge) => edge.meters > 0));
  }

  const path = searchGraph(
    (id) => nodes.has(id),
    (id) => out.get(id) ?? [],
    startId,
    goalId,
  );
  if (!path) return null;

  const segments: RouteSegment[] = [];
  for (let index = 0; index < path.linkMeters.length; index += 1) {
    const fromId = path.ids[index];
    const toId = path.ids[index + 1];
    const meters = path.linkMeters[index];
    if (fromId === undefined || toId === undefined || meters === undefined) {
      throw new MindInputError('room path was incomplete');
    }
    const left = fromId === HERE ? from : nodes.get(fromId);
    const right = nodes.get(toId);
    if (!left || !right) throw new MindInputError('room path names a missing node');
    pushSegment(segments, left, right, meters);
  }
  return finishRoute(spot.placeId, segments, from, spotId);
}

/** Street route, or a room route when the action names a spot. */
export function routeFor(city: CompiledCity, from: CityPoint, action: Affordance): Route | null {
  if (action.spotId !== undefined) {
    const spot = city.interior?.spots.get(action.spotId);
    if (!spot || spot.placeId !== action.placeId) return null;
    return findRoomRoute(city, from, action.spotId);
  }
  return findRoute(city, from, action.placeId);
}
