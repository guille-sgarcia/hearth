import { MindInputError } from './errors.ts';
import type {
  CityMap,
  CityPlace,
  CityPoint,
  CompiledCity,
  CompiledRooms,
  Doorway,
  FloorRoom,
  RoomSpot,
  SolidWall,
  WalkNode,
} from './types.ts';

export const OUTSIDE = 'outside';

const LOT_KEYS = ['lot', 'lotId', 'lots', 'scene', 'scenes', 'lotScene', 'lotScenes'] as const;

function rejectLotKeys(value: object, label: string): void {
  for (const key of LOT_KEYS) {
    if (key in value) {
      throw new MindInputError(`${label} uses "${key}"; rooms stay on the city plane`);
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

export function doorNodeId(id: string): string {
  return `door:${id}`;
}

export function spotNodeId(id: string): string {
  return `spot:${id}`;
}

export function roomContains(room: FloorRoom, x: number, z: number): boolean {
  return x >= room.minX - 1e-9 && x <= room.maxX + 1e-9 && z >= room.minZ - 1e-9 && z <= room.maxZ + 1e-9;
}

function onBoundary(room: FloorRoom, x: number, z: number): boolean {
  if (!roomContains(room, x, z)) return false;
  const onX = Math.abs(x - room.minX) <= 1e-6 || Math.abs(x - room.maxX) <= 1e-6;
  const onZ = Math.abs(z - room.minZ) <= 1e-6 || Math.abs(z - room.maxZ) <= 1e-6;
  return onX || onZ;
}

function strictlyInside(room: FloorRoom, x: number, z: number): boolean {
  return x > room.minX + 1e-6 && x < room.maxX - 1e-6 && z > room.minZ + 1e-6 && z < room.maxZ - 1e-6;
}

function hypot(left: CityPoint, right: CityPoint): number {
  return Math.hypot(left.x - right.x, left.z - right.z);
}

/** Room ids that contain the point, smallest id first. A point on a shared wall is in both rooms. */
export function roomsAt(city: CompiledCity, point: CityPoint): string[] {
  const interior = city.interior;
  if (!interior) return [];
  const ids: string[] = [];
  for (const room of interior.rooms.values()) {
    if (roomContains(room, point.x, point.z)) ids.push(room.id);
  }
  ids.sort((left, right) => (left < right ? -1 : left > right ? 1 : 0));
  return ids;
}

function addLink(
  out: Map<string, { to: string; meters: number }[]>,
  from: string,
  to: string,
  meters: number,
): void {
  if (!(meters > 0) || from === to) return;
  const list = out.get(from) ?? [];
  const prior = list.find((edge) => edge.to === to);
  if (!prior) list.push({ to, meters });
  else if (meters < prior.meters) prior.meters = meters;
  out.set(from, list);
}

function nearest(
  nodes: readonly WalkNode[],
  point: CityPoint,
): WalkNode | undefined {
  let best: WalkNode | undefined;
  let bestDist = Infinity;
  for (const node of nodes) {
    const dist = hypot(node, point);
    if (dist < bestDist || (dist === bestDist && (best === undefined || node.id < best.id))) {
      best = node;
      bestDist = dist;
    }
  }
  return best;
}

function nodeRooms(interior: CompiledRooms, nodeId: string): string[] {
  if (nodeId.startsWith('spot:')) {
    const spot = interior.spots.get(nodeId.slice('spot:'.length));
    return spot ? [spot.roomId] : [];
  }
  if (nodeId.startsWith('door:')) {
    const door = interior.doors.get(nodeId.slice('door:'.length));
    if (!door) return [];
    return [door.a, door.b].filter((side) => side !== OUTSIDE);
  }
  return [];
}

export function sharesRoom(interior: CompiledRooms, nodeId: string, roomIds: readonly string[]): boolean {
  const rooms = nodeRooms(interior, nodeId);
  return rooms.some((roomId) => roomIds.includes(roomId));
}

/**
 * True when the open segment crosses a solid part of the wall.
 * Ending on the wall, or passing through a door gap, is not a hit.
 */
export function segmentHitsWall(from: CityPoint, to: CityPoint, wall: SolidWall): boolean {
  const alongStart = wall.axis === 'z' ? from.x : from.z;
  const alongEnd = wall.axis === 'z' ? to.x : to.z;
  const crossStart = wall.axis === 'z' ? from.z : from.x;
  const crossEnd = wall.axis === 'z' ? to.z : to.x;
  const delta = crossEnd - crossStart;
  if (Math.abs(delta) <= 1e-12) return false;
  if ((crossStart - wall.at) * (crossEnd - wall.at) >= 0) return false;
  const t = (wall.at - crossStart) / delta;
  const along = alongStart + t * (alongEnd - alongStart);
  const spanFrom = Math.min(wall.from, wall.to);
  const spanTo = Math.max(wall.from, wall.to);
  if (along < spanFrom - 1e-6 || along > spanTo + 1e-6) return false;
  for (const gap of wall.gaps) {
    const gapFrom = Math.min(gap[0], gap[1]);
    const gapTo = Math.max(gap[0], gap[1]);
    if (along >= gapFrom - 1e-6 && along <= gapTo + 1e-6) return false;
  }
  return true;
}

function readRoom(room: FloorRoom, places: Map<string, CityPlace>, seen: Set<string>): FloorRoom {
  if (!room || typeof room !== 'object') throw new MindInputError('each room must be an object');
  rejectLotKeys(room, `room "${room.id ?? '?'}"`);
  assertId(room.id, 'room id');
  if (room.id === OUTSIDE) throw new MindInputError('room id "outside" is reserved for the street');
  assertId(room.name, `name for room "${room.id}"`);
  if (!places.has(room.placeId)) throw new MindInputError(`room "${room.id}" is in an unknown place`);
  assertMeters(room.minX, `room "${room.id}" minX`);
  assertMeters(room.maxX, `room "${room.id}" maxX`);
  assertMeters(room.minZ, `room "${room.id}" minZ`);
  assertMeters(room.maxZ, `room "${room.id}" maxZ`);
  if (room.minX >= room.maxX || room.minZ >= room.maxZ) {
    throw new MindInputError(`room "${room.id}" has an empty floor`);
  }
  if (seen.has(room.id)) throw new MindInputError(`duplicate room "${room.id}"`);
  seen.add(room.id);
  return {
    id: room.id,
    placeId: room.placeId,
    name: room.name,
    minX: room.minX,
    minZ: room.minZ,
    maxX: room.maxX,
    maxZ: room.maxZ,
  };
}

function readDoor(door: Doorway, rooms: Map<string, FloorRoom>, seen: Set<string>): Doorway {
  if (!door || typeof door !== 'object') throw new MindInputError('each door must be an object');
  rejectLotKeys(door, `door "${door.id ?? '?'}"`);
  assertId(door.id, 'door id');
  if (seen.has(door.id) || rooms.has(door.id)) throw new MindInputError(`duplicate door "${door.id}"`);
  assertId(door.a, `door "${door.id}" side`);
  assertId(door.b, `door "${door.id}" side`);
  if (door.a === door.b) throw new MindInputError(`door "${door.id}" opens onto the same side twice`);
  assertMeters(door.x, `door "${door.id}" x`);
  assertMeters(door.z, `door "${door.id}" z`);
  for (const side of [door.a, door.b]) {
    if (side === OUTSIDE) continue;
    const room = rooms.get(side);
    if (!room) throw new MindInputError(`door "${door.id}" opens onto unknown room "${side}"`);
    if (!onBoundary(room, door.x, door.z)) {
      throw new MindInputError(`door "${door.id}" is not on the boundary of room "${side}"`);
    }
  }
  if (door.a !== OUTSIDE && door.b !== OUTSIDE) {
    const left = rooms.get(door.a);
    const right = rooms.get(door.b);
    if (left && right && left.placeId !== right.placeId) {
      throw new MindInputError(`door "${door.id}" joins rooms in different places`);
    }
  }
  seen.add(door.id);
  return { id: door.id, x: door.x, z: door.z, a: door.a, b: door.b };
}

function readSpot(spot: RoomSpot, rooms: Map<string, FloorRoom>, seen: Set<string>): RoomSpot {
  if (!spot || typeof spot !== 'object') throw new MindInputError('each spot must be an object');
  rejectLotKeys(spot, `spot "${spot.id ?? '?'}"`);
  assertId(spot.id, 'spot id');
  if (seen.has(spot.id) || rooms.has(spot.id)) throw new MindInputError(`duplicate spot "${spot.id}"`);
  assertId(spot.name, `name for spot "${spot.id}"`);
  const room = rooms.get(spot.roomId);
  if (!room) throw new MindInputError(`spot "${spot.id}" is in an unknown room`);
  if (spot.placeId !== room.placeId) {
    throw new MindInputError(`spot "${spot.id}" place does not match its room`);
  }
  assertMeters(spot.x, `spot "${spot.id}" x`);
  assertMeters(spot.z, `spot "${spot.id}" z`);
  if (!strictlyInside(room, spot.x, spot.z)) {
    throw new MindInputError(`spot "${spot.id}" is not inside room "${room.id}"`);
  }
  seen.add(spot.id);
  return { id: spot.id, placeId: spot.placeId, roomId: spot.roomId, name: spot.name, x: spot.x, z: spot.z };
}

/**
 * Build the room graph on the same plane as the streets.
 * Street edges are copied in, and every outside door is tied to the nearest street node.
 * Inside a room, doors and spots connect in straight lines that stay on that floor.
 */
export function compileInterior(
  map: CityMap,
  places: Map<string, CityPlace>,
  streetNodes: Map<string, WalkNode>,
  streetOut: Map<string, { to: string; meters: number }[]>,
): CompiledRooms | null {
  if (map.interiors === undefined) return null;
  const interiors = map.interiors;
  if (!interiors || typeof interiors !== 'object') throw new MindInputError('interiors must be an object');
  rejectLotKeys(interiors, 'interiors');
  if (!Array.isArray(interiors.rooms) || !Array.isArray(interiors.doors) || !Array.isArray(interiors.spots)) {
    throw new MindInputError('interiors need rooms, doors, and spots arrays');
  }
  if (interiors.rooms.length === 0) throw new MindInputError('interiors need at least one room');

  const seen = new Set<string>();
  const rooms = new Map<string, FloorRoom>();
  for (const room of interiors.rooms) {
    const stored = readRoom(room, places, seen);
    rooms.set(stored.id, stored);
  }

  const doors = new Map<string, Doorway>();
  for (const door of interiors.doors) {
    const stored = readDoor(door, rooms, seen);
    doors.set(stored.id, stored);
  }

  const spots = new Map<string, RoomSpot>();
  for (const spot of interiors.spots) {
    const stored = readSpot(spot, rooms, seen);
    spots.set(stored.id, stored);
  }

  for (const node of streetNodes.values()) {
    if (node.id.startsWith('door:') || node.id.startsWith('spot:') || node.id.startsWith('room:')) {
      throw new MindInputError(`walk node "${node.id}" uses a room prefix`);
    }
  }

  const nodes = new Map<string, WalkNode>();
  const out = new Map<string, { to: string; meters: number }[]>();
  for (const [id, node] of streetNodes) {
    nodes.set(id, { id: node.id, x: node.x, z: node.z });
    out.set(id, (streetOut.get(id) ?? []).map((edge) => ({ to: edge.to, meters: edge.meters })));
  }

  for (const door of doors.values()) {
    nodes.set(doorNodeId(door.id), { id: doorNodeId(door.id), x: door.x, z: door.z });
    out.set(doorNodeId(door.id), []);
  }
  for (const spot of spots.values()) {
    nodes.set(spotNodeId(spot.id), { id: spotNodeId(spot.id), x: spot.x, z: spot.z });
    out.set(spotNodeId(spot.id), []);
  }

  const byRoom = new Map<string, string[]>();
  for (const room of rooms.values()) byRoom.set(room.id, []);
  for (const spot of spots.values()) byRoom.get(spot.roomId)?.push(spotNodeId(spot.id));
  for (const door of doors.values()) {
    for (const side of [door.a, door.b]) {
      if (side === OUTSIDE) continue;
      byRoom.get(side)?.push(doorNodeId(door.id));
    }
  }
  for (const room of rooms.values()) {
    const members = byRoom.get(room.id) ?? [];
    members.sort((left, right) => (left < right ? -1 : left > right ? 1 : 0));
    const center = { x: (room.minX + room.maxX) / 2, z: (room.minZ + room.maxZ) / 2 };
    // Walk via the middle of the floor so a shortcut cannot ride a partition.
    let hub = members.find((id) => {
      const node = nodes.get(id);
      return node !== undefined && hypot(node, center) <= 1e-4;
    });
    if (hub === undefined) {
      hub = `room:${room.id}`;
      nodes.set(hub, { id: hub, x: center.x, z: center.z });
      out.set(hub, []);
    }
    for (const member of members) {
      if (member === hub) continue;
      const node = nodes.get(member);
      const hubNode = nodes.get(hub);
      if (!node || !hubNode) continue;
      const meters = hypot(node, hubNode);
      addLink(out, member, hub, meters);
      addLink(out, hub, member, meters);
    }
  }

  const outsideDoors: WalkNode[] = [];
  for (const door of doors.values()) {
    if (door.a !== OUTSIDE && door.b !== OUTSIDE) continue;
    const doorNode = nodes.get(doorNodeId(door.id));
    if (!doorNode) continue;
    outsideDoors.push(doorNode);
    const street = nearest([...streetNodes.values()], door);
    if (!street) continue;
    const meters = hypot(doorNode, street);
    addLink(out, doorNode.id, street.id, meters);
    addLink(out, street.id, doorNode.id, meters);
  }

  if (streetNodes.size === 0 && outsideDoors.length > 1) {
    for (let left = 0; left < outsideDoors.length; left += 1) {
      for (let right = left + 1; right < outsideDoors.length; right += 1) {
        const a = outsideDoors[left];
        const b = outsideDoors[right];
        if (!a || !b) continue;
        const meters = hypot(a, b);
        addLink(out, a.id, b.id, meters);
        addLink(out, b.id, a.id, meters);
      }
    }
  }

  for (const edges of out.values()) {
    edges.sort((left, right) => (left.to < right.to ? -1 : left.to > right.to ? 1 : 0));
  }

  return { rooms, doors, spots, nodes, out };
}
