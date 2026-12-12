import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import { tryAddFurniture, tryAddOpening, tryAddRoom, tryAddWall, type HouseholdModel } from '../../src/building/index.ts';
import { tryMoveWallEnd } from '../../src/building/revise.ts';

function must(result: { ok: true; value: HouseholdModel } | { ok: false; issues: { message: string }[] }): HouseholdModel {
  assert.equal(result.ok, true, result.ok ? '' : result.issues.map((item) => item.message).join('; '));
  if (!result.ok) throw new Error('edit');
  return result.value;
}

function furnishedRoom(): HouseholdModel {
  let model: HouseholdModel = {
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
  model = must(tryAddRoom(model, { id: 'room-1', a: { x: 0, z: 0 }, b: { x: 6, z: 5 } }));
  // A bed from x 0.5 to 1.5 and z 1.5 to 3.5.
  model = must(
    tryAddFurniture(model, { id: 'bed', kind: 'bed', position: { x: 1, z: 2.5 }, rotation: 0, footprint: { width: 1, depth: 2 } }),
  );
  model = must(tryAddOpening(model, { id: 'door', wallId: 'room-1-south', kind: 'door', along: 4, width: 0.9, height: 2, sill: 0 }));
  // A stair from x 2.8 to 5.2 and z 3.05 to 3.95.
  model.stairs.push({ id: 'stair', position: { x: 4, z: 3.5 }, rotation: 0, width: 0.9, run: 2.4, rise: 2.88, steps: 16 });
  return model;
}

const wall = (id: string, ax: number, az: number, bx: number, bz: number) => ({
  id,
  a: { x: ax, z: az },
  b: { x: bx, z: bz },
  thickness: 0.12,
  height: 2.4,
});

describe('walls against what already stands', () => {
  it('refuses a wall drawn through a bed', () => {
    const result = tryAddWall(furnishedRoom(), wall('cut', 0, 2.5, 2.5, 2.5));
    assert.equal(result.ok, false);
    if (!result.ok) assert.equal(result.issues[0]?.code, 'wall-blocked');
  });

  it('refuses a wall drawn through a stair', () => {
    const result = tryAddWall(furnishedRoom(), wall('cut', 4, 5, 4, 3.2));
    assert.equal(result.ok, false);
    if (!result.ok) assert.equal(result.issues[0]?.code, 'wall-blocked');
  });

  it('refuses a wall that ends in a doorway', () => {
    const result = tryAddWall(furnishedRoom(), wall('cut', 4.45, 0, 4.45, 1.2));
    assert.equal(result.ok, false);
    if (!result.ok) assert.equal(result.issues[0]?.code, 'wall-blocked');
  });

  it('refuses moving a wall end through a bed', () => {
    const model = must(tryAddWall(furnishedRoom(), wall('cut', 0, 4.2, 2, 4.2)));
    const moved = tryMoveWallEnd(model, 'cut', 'b', { x: 2, z: 2.5 });
    assert.equal(moved.ok, false);
  });

  it('allows a wall that clears them, and one on another story', () => {
    const model = furnishedRoom();
    assert.equal(tryAddWall(model, wall('clear', 0, 4.2, 2, 4.2)).ok, true);
    assert.equal(tryAddWall(model, { ...wall('upper', 0, 2.5, 2.5, 2.5), story: 1 }).ok, true);
  });
});
