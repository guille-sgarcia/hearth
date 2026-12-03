import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import { createHousehold, sampleHousehold, tryAddFurniture, tryAddOpening, tryAddWall } from '../../src/building/index.ts';

describe('placement validation', () => {
  it('rejects a wall that crosses another wall', () => {
    const model = sampleHousehold();
    const result = tryAddWall(model, {
      id: 'slash',
      a: { x: 0, z: -2 },
      b: { x: 0, z: 2 },
      thickness: 0.2,
      height: 2.4,
    });
    assert.equal(result.ok, false);
    if (!result.ok) assert.equal(result.issues[0]?.code, 'wall-crosses');
  });

  it('rejects overlapping runs and a zero-length wall', () => {
    const model = sampleHousehold();
    const overlap = tryAddWall(model, {
      id: 'again',
      a: { x: -4, z: -3 },
      b: { x: 0, z: -3 },
      thickness: 0.22,
      height: 2.4,
    });
    assert.equal(overlap.ok, false);
    if (!overlap.ok) assert.equal(overlap.issues[0]?.code, 'wall-overlaps');

    const stub = tryAddWall(model, {
      id: 'stub',
      a: { x: 1, z: 1 },
      b: { x: 1.05, z: 1 },
      thickness: 0.2,
      height: 2.4,
    });
    assert.equal(stub.ok, false);
    if (!stub.ok) assert.equal(stub.issues[0]?.code, 'wall-too-short');
  });

  it('rejects openings that leave the wall or overlap', () => {
    const model = sampleHousehold();
    const past = tryAddOpening(model, {
      id: 'past',
      wallId: 'south',
      kind: 'window',
      along: 7.2,
      width: 1,
      height: 1,
      sill: 1,
    });
    assert.equal(past.ok, false);
    if (!past.ok) assert.equal(past.issues[0]?.code, 'opening-fit');

    const tall = tryAddOpening(model, {
      id: 'tall',
      wallId: 'north',
      kind: 'window',
      along: 5,
      width: 0.8,
      height: 3.8,
      sill: 0.5,
    });
    assert.equal(tall.ok, false);
    if (!tall.ok) assert.equal(tall.issues[0]?.code, 'opening-fit');

    const crowded = tryAddOpening(model, {
      id: 'crowded',
      wallId: 'south',
      kind: 'window',
      along: 3.4,
      width: 0.8,
      height: 1,
      sill: 1,
    });
    assert.equal(crowded.ok, false);
    if (!crowded.ok) assert.equal(crowded.issues[0]?.code, 'opening-overlap');
  });

  it('rejects a door on the low yard fence', () => {
    const model = sampleHousehold();
    const result = tryAddOpening(model, {
      id: 'fence-door',
      wallId: 'yard-fence',
      kind: 'door',
      along: 0.4,
      width: 0.8,
      height: 2.05,
      sill: 0,
    });
    assert.equal(result.ok, false);
    if (!result.ok) assert.equal(result.issues[0]?.code, 'opening-fit');
  });

  it('rejects furniture outside the room, in a doorway, or on another piece', () => {
    const model = sampleHousehold();
    const outside = tryAddFurniture(model, {
      id: 'curb',
      kind: 'food_storage',
      position: { x: 0, z: -6 },
      rotation: 0,
      footprint: { width: 0.8, depth: 0.6 },
    });
    assert.equal(outside.ok, false);
    if (!outside.ok) assert.equal(outside.issues[0]?.code, 'furniture-outside');

    const yardBench = tryAddFurniture(model, {
      id: 'garden-bench',
      kind: 'prop',
      catalog: 'garden-bench',
      position: { x: 0, z: -6 },
      rotation: 0,
      footprint: { width: 1.4, depth: 0.62 },
    });
    assert.equal(yardBench.ok, true);

    const stacked = tryAddFurniture(model, {
      id: 'second-bed',
      kind: 'bed',
      position: { x: -1, z: 1.7 },
      rotation: 0,
      footprint: { width: 2, depth: 1.2 },
    });
    assert.equal(stacked.ok, false);
    if (!stacked.ok) assert.equal(stacked.issues[0]?.code, 'furniture-overlap');

    const blocking = tryAddFurniture(model, {
      id: 'in-door',
      kind: 'food_storage',
      position: { x: 0, z: -2.7 },
      rotation: 0,
      footprint: { width: 0.8, depth: 0.6 },
    });
    assert.equal(blocking.ok, false);
    if (!blocking.ok) assert.ok(blocking.issues[0]?.code === 'furniture-blocks-door' || blocking.issues[0]?.code === 'furniture-outside');
  });

  it('refuses a footprint that enters a wall between the sample points, and allows a flush face', () => {
    let model = createHousehold('lot', 'lot');
    const wall = tryAddWall(model, {
      id: 'stub',
      a: { x: 1.3, z: 0 },
      b: { x: 1.7, z: 0 },
      thickness: 0.2,
      height: 2.4,
    });
    assert.equal(wall.ok, true);
    if (!wall.ok) return;
    model = wall.value;
    const inside = tryAddFurniture(model, {
      id: 'counter',
      kind: 'prop',
      position: { x: 1.5, z: 0.4 },
      rotation: 0,
      footprint: { width: 2, depth: 0.7 },
    });
    assert.equal(inside.ok, false);
    if (!inside.ok) assert.equal(inside.issues[0]?.code, 'furniture-outside');

    const flush = tryAddFurniture(model, {
      id: 'bin',
      kind: 'prop',
      position: { x: 1.5, z: 0.4 },
      rotation: 0,
      footprint: { width: 0.6, depth: 0.6 },
    });
    assert.equal(flush.ok, true);
  });
});
