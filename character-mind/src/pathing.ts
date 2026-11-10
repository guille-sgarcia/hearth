import { boundaryPoint, distance, isInsidePlace, placeContaining } from './city.ts';
import { MindInputError } from './errors.ts';
import type { CityPoint, CompiledCity, Route, RouteSegment, WalkNode } from './types.ts';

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
 * Shortest street path. Lower meters win, then fewer nodes, then the
 * lexicographically smaller sequence of node ids. Link meters are positive,
 * so the first time a node is popped it is final.
 */
function shortest(city: CompiledCity, startId: string, goalId: string): PathPick | null {
  if (!city.nodes.has(startId) || !city.nodes.has(goalId)) return null;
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

    const edges = city.out.get(nodeId) ?? [];
    for (const edge of edges) {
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
  return { destinationId, segments, meters, points };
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
