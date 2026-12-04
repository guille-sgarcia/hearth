import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import { centroid, deriveRooms, pointInPolygon, sampleHousehold, tryAddWall, type HouseholdModel } from '../../src/building/index.ts';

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
