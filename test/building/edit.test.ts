import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import { cycleFinish, hitWall, openingAt, otherExterior, rayOnFloor, ridgeDistance, roofAt, roomAt, snap, stairAt } from '../../src/building/edit.ts';
import { sampleHousehold, stoneNeighbor, tryAddStair, tryAddWall, trySetExterior } from '../../src/building/index.ts';

describe('in-world construction', () => {
  it('snaps a freeform wall onto the build grid and still accepts a diagonal', () => {
    const start = snap({ x: 6.08, z: -2.22 });
    const end = snap({ x: 7.71, z: -0.41 });
    assert.deepEqual(start, { x: 6, z: -2.25 });
    assert.deepEqual(end, { x: 7.75, z: -0.5 });
    const added = tryAddWall(sampleHousehold(), {
      id: 'drawn',
      a: start,
      b: end,
      thickness: 0.22,
      height: 2.4,
    });
    assert.equal(added.ok, true, added.ok ? '' : added.issues.map((item) => item.message).join('; '));
  });

  it('picks the south wall, its door, and the room under a click', () => {
    const model = sampleHousehold();
    const floor = rayOnFloor({ origin: { x: 1, y: 8, z: -1.5 }, direction: { x: 0, y: -1, z: 0 } });
    assert.deepEqual(floor, { x: 1, z: -1.5 });
    const hit = hitWall(model, { origin: { x: 0, y: 1.2, z: -5 }, direction: { x: 0, y: 0, z: 1 } });
    assert.equal(hit?.wallId, 'south');
    assert.ok(hit && Math.abs(hit.along - 4) < 0.05);
    assert.equal(openingAt(model, 'south', 4)?.id, 'front-door');
    assert.equal(roomAt(model, { x: 1, z: -1.5 })?.id.length ? true : false, true);
    assert.equal(stairAt(model, { x: 2.15, z: 1.55 })?.id, 'hall-stair');
  });

  it('rejects a stair that leaves the room and cycles floor finishes', () => {
    const outside = tryAddStair(sampleHousehold(), {
      id: 'yard-stair',
      position: { x: 0, z: -6 },
      rotation: 0,
      width: 0.9,
      run: 2.2,
      rise: 1.6,
      steps: 8,
    });
    assert.equal(outside.ok, false);
    if (!outside.ok) assert.equal(outside.issues[0]?.code, 'furniture-outside');
    assert.equal(cycleFinish('oak'), 'tile');
    assert.equal(cycleFinish('painted'), 'oak');
    assert.equal(cycleFinish(undefined), 'tile');
  });

  it('gives the cottage a shingle roof and the neighbor a stone slate roof', () => {
    const cottage = sampleHousehold();
    const main = roofAt(cottage, { x: 0, z: 0.2 });
    assert.equal(main?.id, 'main');
    assert.equal(main?.covering, 'shingle');
    assert.ok(main && ridgeDistance(main, { x: 0, z: 0.2 }) < 0.3);
    assert.equal(cottage.walls.find((wall) => wall.id === 'south')?.exterior, 'clapboard');
    const flipped = trySetExterior(cottage, 'south', otherExterior('clapboard'));
    assert.equal(flipped.ok, true);
    if (flipped.ok) assert.equal(flipped.value.walls.find((wall) => wall.id === 'south')?.exterior, 'stone');

    const neighbor = stoneNeighbor();
    assert.equal(neighbor.cityAnchor.x > 8, true);
    assert.equal(neighbor.walls.every((wall) => wall.exterior === 'stone'), true);
    assert.equal(neighbor.roofs[0]?.covering, 'slate');
    assert.equal(neighbor.roofs[0]?.chimney, true);
    assert.notEqual(neighbor.roofs[0]?.rise, cottage.roofs[0]?.rise);
  });
});