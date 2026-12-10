import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import {
  BuildingSession,
  centroid,
  coverClosedRooms,
  deriveRooms,
  deserializeBuilding,
  pointInPolygon,
  sampleHousehold,
  serializeBuilding,
  tryAddRoom,
  tryAddWall,
  trySetFloor,
  type HouseholdModel,
} from '../../src/building/index.ts';

function shell(): HouseholdModel {
  return {
    schema: 1,
    id: 'test',
    residencePlaceId: 'cinder-lane-house',
    cityAnchor: { x: 0, z: 0, yaw: 0 },
    walls: [],
    openings: [],
    furniture: [],
    stairs: [],
    roofs: [],
    floorFinishes: {},
    storage: {},
    beds: {},
  };
}

function add(model: HouseholdModel, id: string, x1: number, z1: number, x2: number, z2: number) {
  const result = tryAddWall(model, { id, a: { x: x1, z: z1 }, b: { x: x2, z: z2 }, thickness: 0.2, height: 2.4 });
  assert.equal(result.ok, true, result.ok ? '' : result.issues.map((item) => item.message).join('; '));
  if (!result.ok) throw new Error('wall');
  return result.value;
}

describe('freeform rooms', () => {
  it('closes a room across a doorway gap between two walls on one line', () => {
    let model = shell();
    model = add(model, 's1', 0, 0, 1.5, 0);
    model = add(model, 's2', 2.4, 0, 4, 0);
    model = add(model, 'e', 4, 0, 4, 3);
    model = add(model, 'n', 4, 3, 0, 3);
    model = add(model, 'w', 0, 3, 0, 0);
    const rooms = deriveRooms(model);
    assert.equal(rooms.length, 1);
    assert.ok(Math.abs((rooms[0]?.area ?? 0) - 12) < 0.05);
  });

  it('leaves a side open past a doorway width (over 2.4 m)', () => {
    let model = shell();
    model = add(model, 's1', 0, 0, 0.6, 0);
    model = add(model, 's2', 3.2, 0, 4, 0);
    model = add(model, 'e', 4, 0, 4, 3);
    model = add(model, 'n', 4, 3, 0, 3);
    model = add(model, 'w', 0, 3, 0, 0);
    assert.equal(deriveRooms(model).length, 0);
  });

  it('closes a rectangle into one room', () => {
    let model = shell();
    model = add(model, 's', 0, 0, 4, 0);
    model = add(model, 'e', 4, 0, 4, 3);
    model = add(model, 'n', 4, 3, 0, 3);
    model = add(model, 'w', 0, 3, 0, 0);
    const rooms = deriveRooms(model);
    assert.equal(rooms.length, 1);
    assert.ok(Math.abs((rooms[0]?.area ?? 0) - 12) < 0.05);
    assert.equal(pointInPolygon({ x: 2, z: 1.5 }, rooms[0]?.polygon ?? []), true);
    assert.equal(pointInPolygon({ x: 6, z: 1.5 }, rooms[0]?.polygon ?? []), false);
  });

  it('splits a rectangle when a wall joins both sides', () => {
    let model = shell();
    model = add(model, 's', 0, 0, 4, 0);
    model = add(model, 'e', 4, 0, 4, 3);
    model = add(model, 'n', 4, 3, 0, 3);
    model = add(model, 'w', 0, 3, 0, 0);
    model = add(model, 'mid', 0, 1, 4, 1);
    const rooms = deriveRooms(model);
    assert.equal(rooms.length, 2);
    const areas = rooms.map((room) => room.area).sort((a, b) => a - b);
    assert.ok(Math.abs((areas[0] ?? 0) - 4) < 0.05);
    assert.ok(Math.abs((areas[1] ?? 0) - 8) < 0.05);
  });

  it('keeps a diagonal triangle as one room', () => {
    let model = shell();
    model = add(model, 'a', 0, 0, 4, 0);
    model = add(model, 'b', 4, 0, 1, 3);
    model = add(model, 'c', 1, 3, 0, 0);
    const rooms = deriveRooms(model);
    assert.equal(rooms.length, 1);
    assert.ok(Math.abs((rooms[0]?.area ?? 0) - 6) < 0.08);
  });

  it('reads the Cinder Lane cottage as three rooms, including the sunroom', () => {
    const rooms = deriveRooms(sampleHousehold());
    assert.equal(rooms.length, 3);
    const sum = rooms.reduce((total, room) => total + room.area, 0);
    assert.ok(Math.abs(sum - 50) < 0.6, `area ${sum}`);
    const bay = rooms.find((room) => centroid(room.polygon).x > 4.2);
    assert.ok(bay);
    assert.equal(pointInPolygon({ x: 5.2, z: 0 }, bay.polygon), true);
  });
});

function room(model: HouseholdModel, id: string, x0: number, z0: number, x1: number, z1: number) {
  const result = tryAddRoom(model, { id, a: { x: x0, z: z0 }, b: { x: x1, z: z1 } });
  assert.equal(result.ok, true, result.ok ? '' : result.issues.map((item) => item.message).join('; '));
  if (!result.ok) throw new Error('room');
  return coverClosedRooms(result.value);
}

function roomContaining(model: HouseholdModel, x: number, z: number) {
  const found = deriveRooms(model).find((item) => pointInPolygon({ x, z }, item.polygon));
  assert.ok(found, `no room at ${x}, ${z}`);
  return found;
}

describe('stable room ids', () => {
  it('keeps a finished floor and gives both rooms a roof when a room is added to the south', () => {
    let model = room(shell(), 'room-1', 0, 0, 4, 4);
    const first = roomContaining(model, 2, 2);
    const floored = trySetFloor(model, first.id, 'tile');
    assert.equal(floored.ok, true);
    if (!floored.ok) return;
    model = room(floored.value, 'room-2', 0, -6, 4, -2);

    const rooms = deriveRooms(model);
    assert.equal(rooms.length, 2);
    const north = roomContaining(model, 2, 2);
    const south = roomContaining(model, 2, -4);
    assert.equal(north.id, first.id);
    assert.equal(model.floorFinishes[north.id], 'tile');
    assert.equal(model.floorFinishes[south.id], undefined);
    const roofed = model.roofs.filter((roof) => roof.roomId);
    assert.equal(roofed.length, 2);
    assert.deepEqual(roofed.map((roof) => roof.roomId).sort(), [north.id, south.id].sort());
    assert.equal(new Set(model.roofs.map((roof) => roof.id)).size, model.roofs.length);
  });

  it('keeps the id when a wall pokes into the room from one side', () => {
    let model = room(shell(), 'room-1', 0, 0, 4, 4);
    const before = roomContaining(model, 2, 2).id;
    model = add(model, 'stub', 0, 2, 1.5, 2);
    assert.equal(roomContaining(model, 3, 3).id, before);
  });

  it("moves a save's positional floor keys and roof rooms to the stable ids on load", () => {
    let model = room(shell(), 'room-1', 0, 0, 4, 4);
    model = room(model, 'room-2', 0, -6, 4, -2);
    const south = roomContaining(model, 2, -4);
    const north = roomContaining(model, 2, 2);
    // As the old code wrote it: rooms numbered by centroid z, south first.
    assert.equal(south.legacyId, 'room-0');
    assert.equal(north.legacyId, 'room-1');
    const old = structuredClone(model);
    old.floorFinishes = { 'room-0': 'brick', 'room-1': 'tile' };
    for (const roof of old.roofs) roof.roomId = roof.roomId === south.id ? 'room-0' : 'room-1';

    const loaded = deserializeBuilding(serializeBuilding(old));
    assert.deepEqual(loaded.floorFinishes, { [south.id]: 'brick', [north.id]: 'tile' });
    assert.deepEqual(loaded.roofs.map((roof) => roof.roomId).sort(), [north.id, south.id].sort());

    // A save handed straight to a session (as the world holds it) is moved too.
    const session = new BuildingSession('test', structuredClone(old));
    assert.equal(session.model.floorFinishes[north.id], 'tile');
    assert.equal(session.model.floorFinishes['room-1'], undefined);
  });
});

describe('doorway spans between buildings', () => {
  it('does not read the gap between two separate rooms 2 m apart as a third room', () => {
    let model = shell();
    model = add(model, 'a-s', 0, 0, 4, 0);
    model = add(model, 'a-e', 4, 0, 4, 4);
    model = add(model, 'a-n', 4, 4, 0, 4);
    model = add(model, 'a-w', 0, 4, 0, 0);
    model = add(model, 'b-s', 0, 6, 4, 6);
    model = add(model, 'b-e', 4, 6, 4, 10);
    model = add(model, 'b-n', 4, 10, 0, 10);
    model = add(model, 'b-w', 0, 10, 0, 6);
    const rooms = deriveRooms(model);
    assert.equal(rooms.length, 2);
    assert.equal(rooms.some((item) => pointInPolygon({ x: 2, z: 5 }, item.polygon)), false);
    model = coverClosedRooms(model);
    assert.equal(model.roofs.length, 2);
  });

  it('still closes a room whose walls are cut apart by two doorways', () => {
    let model = shell();
    // Two L-shaped runs that never touch: a doorway in the south wall and one in the north.
    model = add(model, 'l1-s', 0, 0, 1.5, 0);
    model = add(model, 'l1-w', 0, 0, 0, 3);
    model = add(model, 'l1-n', 0, 3, 1.5, 3);
    model = add(model, 'l2-s', 2.4, 0, 4, 0);
    model = add(model, 'l2-e', 4, 0, 4, 3);
    model = add(model, 'l2-n', 4, 3, 2.4, 3);
    const rooms = deriveRooms(model);
    assert.equal(rooms.length, 1);
    assert.ok(Math.abs((rooms[0]?.area ?? 0) - 12) < 0.05);
  });
});
