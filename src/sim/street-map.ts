import { compileCity, placeContaining } from "../../character-mind/src/city.ts";
import { findRoomRoute, findRoute } from "../../character-mind/src/pathing.ts";
import type { CityMap, CityPlace, CompiledCity, Doorway, FloorRoom, RoomSpot, WalkLink, WalkNode } from "../../character-mind/src/types.ts";
import { PROP_TEMPLATES, STRUCTURES } from "./layout";

/** Carriageway the street graph follows. A ride stays on this line. */
export const LANE_Z = -4.2;

export interface Point {
  x: number;
  z: number;
}

let compiled: CompiledCity | null = null;

/** Street graph and rooms on the same plane as the playable neighborhood. */
export function laneCity(): CompiledCity {
  if (!compiled) compiled = compileCity(laneMap());
  return compiled;
}

/**
 * Waypoints from character-mind. A room spot walks through doorways.
 * Anywhere else follows the lane, then the last step to the exact point.
 * Null means the streets do not connect and the caller should use the grid.
 */
export function routeTo(from: Point, to: Point, spotId: string | null): Point[] | null {
  if (spotId === null && Math.hypot(to.x - from.x, to.z - from.z) <= 6) return null;
  const city = laneCity();
  const room = spotId ? findRoomRoute(city, from, spotId) : null;
  const route = room ?? routeOnLane(city, from, to);
  if (!route) return null;
  const points = route.points.map((point) => ({ x: point.x, z: point.z }));
  const last = points[points.length - 1];
  const endsOnSpot = room !== null && room.spotId === spotId;
  if (!endsOnSpot && (!last || Math.hypot(last.x - to.x, last.z - to.z) > 0.2)) {
    points.push({ x: to.x, z: to.z });
  }
  while (points.length > 0) {
    const first = points[0];
    if (!first || Math.hypot(first.x - from.x, first.z - from.z) >= 0.2) break;
    points.shift();
  }
  return points.length > 0 ? points : null;
}

function routeOnLane(city: CompiledCity, from: Point, to: Point): ReturnType<typeof findRoute> {
  const place = placeContaining(city, to) ?? nearestPlace(city, to);
  if (!place) return null;
  return findRoute(city, from, place.id);
}

function nearestPlace(city: CompiledCity, point: Point): CityPlace | undefined {
  let best: CityPlace | undefined;
  let bestDist = Infinity;
  for (const place of city.places.values()) {
    const dist = Math.hypot(place.x - point.x, place.z - point.z);
    if (dist < bestDist) {
      best = place;
      bestDist = dist;
    }
  }
  return best;
}

function laneMap(): CityMap {
  const places: CityPlace[] = [];
  const walk: WalkNode[] = [];
  const links: WalkLink[] = [];
  const rooms: FloorRoom[] = [];
  const doors: Doorway[] = [];
  const spots: RoomSpot[] = [];

  const spineX = [-40, -29, -12.5, 10, 20, 26, 36];
  for (const x of spineX) walk.push({ id: spineId(x), x, z: LANE_Z });
  for (let index = 0; index < spineX.length - 1; index += 1) {
    const left = spineX[index];
    const right = spineX[index + 1];
    if (left === undefined || right === undefined) continue;
    links.push({ from: spineId(left), to: spineId(right) }, { from: spineId(right), to: spineId(left) });
  }
  for (const x of spineX) {
    const side = `side-${x}`;
    walk.push({ id: side, x, z: 1.6 });
    links.push({ from: side, to: spineId(x) }, { from: spineId(x), to: side });
  }

  for (const structure of STRUCTURES) {
    if (structure.kind !== "house" || structure.doorX === null) continue;
    const southSide = structure.minZ > 0;
    const curbZ = southSide ? structure.minZ - 1.4 : structure.maxZ + 1.4;
    const curbId = `${structure.id}-curb`;
    walk.push({ id: curbId, x: structure.doorX, z: curbZ });
    const spine = nearestSpine(spineX, structure.doorX);
    links.push({ from: curbId, to: spineId(spine) }, { from: spineId(spine), to: curbId });

    const centerX = (structure.minX + structure.maxX) / 2;
    const centerZ = (structure.minZ + structure.maxZ) / 2;
    places.push({
      id: structure.id,
      name: structure.name,
      kind: "residence",
      x: centerX,
      z: centerZ,
      radius: 6.4,
      gateNodeId: curbId,
    });

    if (structure.id === "ash-house") addAshRooms(rooms, doors, spots);
    else if (structure.id === "birch-house") addBirchRooms(rooms, doors, spots);
    else addShell(structure.id, structure, southSide, rooms, doors, spots);
  }

  places.push({
    id: "cinder-green",
    name: "Cinder Green",
    kind: "commons",
    x: 25.5,
    z: 10.5,
    radius: 6,
    gateNodeId: "green-curb",
  });
  walk.push({ id: "green-curb", x: 25.6, z: 4.6 });
  links.push({ from: "green-curb", to: spineId(26) }, { from: spineId(26), to: "green-curb" });
  rooms.push({ id: "green-floor", placeId: "cinder-green", name: "Cafe", minX: 21, minZ: 6.4, maxX: 30, maxZ: 14.4 });
  doors.push({ id: "green-door", x: 25.6, z: 6.4, a: "outside", b: "green-floor" });
  const counter = PROP_TEMPLATES.find((prop) => prop.id === "green-counter");
  if (counter) {
    spots.push({
      id: counter.id,
      placeId: "cinder-green",
      roomId: "green-floor",
      name: counter.label,
      x: counter.useX,
      z: counter.useZ,
    });
  }

  return { places, walk, links, interiors: { rooms, doors, spots } };
}

function spineId(x: number): string {
  return `lane-${x}`;
}

function nearestSpine(xs: number[], x: number): number {
  let best = xs[0] ?? 0;
  let bestDist = Infinity;
  for (const candidate of xs) {
    const dist = Math.abs(candidate - x);
    if (dist < bestDist) {
      best = candidate;
      bestDist = dist;
    }
  }
  return best;
}

function addSpot(spots: RoomSpot[], id: string, placeId: string, roomId: string): void {
  const prop = PROP_TEMPLATES.find((item) => item.id === id);
  if (!prop) return;
  spots.push({ id, placeId, roomId, name: prop.label, x: prop.useX, z: prop.useZ });
}

function addAshRooms(rooms: FloorRoom[], doors: Doorway[], spots: RoomSpot[]): void {
  rooms.push(
    { id: "ash-east", placeId: "ash-house", name: "Ash east", minX: 9.05, minZ: 3.25, maxX: 15.7, maxZ: 8.15 },
    { id: "ash-west", placeId: "ash-house", name: "Ash west", minX: 4.4, minZ: 3.25, maxX: 9.05, maxZ: 8.15 },
    { id: "ash-north", placeId: "ash-house", name: "Ash north", minX: 4.4, minZ: 8.15, maxX: 15.7, maxZ: 12.65 },
  );
  doors.push(
    { id: "ash-front", x: 10, z: 3.25, a: "outside", b: "ash-east" },
    { id: "ash-mid", x: 9.05, z: 5.8, a: "ash-east", b: "ash-west" },
    { id: "ash-hall", x: 10, z: 8.15, a: "ash-east", b: "ash-north" },
  );
  addSpot(spots, "ash-fridge", "ash-house", "ash-west");
  addSpot(spots, "ash-washer", "ash-house", "ash-west");
  addSpot(spots, "ash-dryer", "ash-house", "ash-west");
  addSpot(spots, "ash-bookcase", "ash-house", "ash-north");
  addSpot(spots, "ash-bed", "ash-house", "ash-east");
  addSpot(spots, "ash-desk", "ash-house", "ash-east");
  addSpot(spots, "ash-desk-chair", "ash-house", "ash-east");
  addSpot(spots, "ash-sofa", "ash-house", "ash-north");
  addSpot(spots, "ash-toilet", "ash-house", "ash-north");
  addSpot(spots, "ash-sink", "ash-house", "ash-north");
  addSpot(spots, "ash-shower", "ash-house", "ash-north");
  addSpot(spots, "ash-tub", "ash-house", "ash-north");
  addSpot(spots, "ash-television", "ash-house", "ash-north");
  addSpot(spots, "ash-phone", "ash-house", "ash-north");
  addSpot(spots, "ash-seat", "ash-house", "ash-north");
}

function addBirchRooms(rooms: FloorRoom[], doors: Doorway[], spots: RoomSpot[]): void {
  rooms.push(
    { id: "birch-south", placeId: "birch-house", name: "Birch south", minX: -17.6, minZ: 3.25, maxX: -7.4, maxZ: 8 },
    { id: "birch-north", placeId: "birch-house", name: "Birch north", minX: -17.6, minZ: 8, maxX: -7.4, maxZ: 11.6 },
  );
  doors.push(
    { id: "birch-front", x: -12.5, z: 3.25, a: "outside", b: "birch-south" },
    { id: "birch-hall", x: -12.5, z: 8, a: "birch-south", b: "birch-north" },
  );
  addSpot(spots, "birch-cupboard", "birch-house", "birch-south");
  addSpot(spots, "birch-bed", "birch-house", "birch-north");
}

function addShell(
  placeId: string,
  structure: { minX: number; minZ: number; maxX: number; maxZ: number; doorX: number | null },
  southSide: boolean,
  rooms: FloorRoom[],
  doors: Doorway[],
  spots: RoomSpot[],
): void {
  const roomId = `${placeId}-floor`;
  const minX = structure.minX + 0.45;
  const maxX = structure.maxX - 0.45;
  const minZ = structure.minZ + 0.45;
  const maxZ = structure.maxZ - 0.45;
  rooms.push({ id: roomId, placeId, name: placeId, minX, minZ, maxX, maxZ });
  if (structure.doorX !== null) {
    doors.push({
      id: `${placeId}-door`,
      x: structure.doorX,
      z: southSide ? minZ : maxZ,
      a: "outside",
      b: roomId,
    });
  }
  for (const prop of PROP_TEMPLATES) {
    if (prop.chunkId !== placeId || (prop.story ?? 0) !== 0) continue;
    if (prop.useX <= minX || prop.useX >= maxX || prop.useZ <= minZ || prop.useZ >= maxZ) continue;
    spots.push({ id: prop.id, placeId, roomId, name: prop.label, x: prop.useX, z: prop.useZ });
  }
}
