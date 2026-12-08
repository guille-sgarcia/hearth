import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import { cycleFinish, hitWall, openingAt, otherExterior, rayOnFloor, ridgeDistance, roofAt, roomAt, snap, stairAt } from '../../src/building/edit.ts';
import {
  brickHouse,
  createHousehold,
  deriveRooms,
  sampleHousehold,
  stoneNeighbor,
  timberHouse,
  tryAddRoom,
  tryAddStair,
  tryAddWall,
  tryAddOpening,
  tryAddRoof,
  trySetExterior,
  trySetOpeningStyle,
  trySetRoofForm,
  trySetStairForm,
  trySetStoryRoofCovering,
  trySetStoryRoofForm,
  trySetWallRunHeight,
  wallRun,
} from '../../src/building/index.ts';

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
    assert.equal(cycleFinish('painted'), 'brick');
    assert.equal(cycleFinish('brick'), 'oak');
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

  it('adds a timber house and a brick row on the same street, and stamps a room', () => {
    const timber = timberHouse();
    const brick = brickHouse();
    assert.equal(timber.cityAnchor.x < -8, true);
    assert.equal(brick.cityAnchor.x > 18, true);
    assert.notEqual(timber.cityAnchor.x, brick.cityAnchor.x);
    assert.equal(timber.walls.every((wall) => wall.exterior === 'timber'), true);
    assert.equal(brick.walls.every((wall) => wall.exterior === 'brick'), true);
    assert.equal(brick.roofs[0]?.form, 'shed');
    assert.equal(timber.openings.find((opening) => opening.id === 't-door')?.style, 'plank');
    assert.equal(timber.openings.find((opening) => opening.id === 't-window')?.style, 'casement');

    const empty = createHousehold('room-test', 'room-test');
    const stamped = tryAddRoom(empty, { id: 'sun', a: { x: 0, z: 0 }, b: { x: 6, z: 5 } });
    assert.equal(stamped.ok, true);
    if (!stamped.ok) return;
    assert.equal(stamped.value.walls.length, 4);
    assert.ok(deriveRooms(stamped.value).length >= 1);

    const glazed = trySetOpeningStyle(sampleHousehold(), 'front-door', 'plank');
    assert.equal(glazed.ok, true);
    if (glazed.ok) assert.equal(glazed.value.openings.find((opening) => opening.id === 'front-door')?.style, 'plank');
    const shed = trySetRoofForm(sampleHousehold(), 'main', 'shed');
    assert.equal(shed.ok, true);
    if (shed.ok) assert.equal(shed.value.roofs.find((roof) => roof.id === 'main')?.form, 'shed');

    const withStair = tryAddStair(stamped.value, {
      id: 'turn',
      position: { x: 3, z: 2.5 },
      rotation: 0,
      width: 1.7,
      run: 1.8,
      rise: 1.6,
      steps: 8,
      form: 'return',
    });
    assert.equal(withStair.ok, true);
    if (!withStair.ok) return;
    const straight = trySetStairForm(withStair.value, 'turn', 'straight');
    assert.equal(straight.ok, true);
    if (straight.ok) assert.equal(straight.value.stairs[0]?.form, 'straight');
  });

  it('changes the height of a straight wall run and leaves the corner and the floor', () => {
    let model = createHousehold('run', 'run');
    const southA = tryAddWall(model, { id: 'south-a', a: { x: 0, z: 0 }, b: { x: 3, z: 0 }, thickness: 0.22, height: 2.4 });
    assert.equal(southA.ok, true);
    if (!southA.ok) return;
    const southB = tryAddWall(southA.value, { id: 'south-b', a: { x: 3, z: 0 }, b: { x: 6, z: 0 }, thickness: 0.22, height: 2.4 });
    assert.equal(southB.ok, true);
    if (!southB.ok) return;
    const east = tryAddWall(southB.value, { id: 'east', a: { x: 6, z: 0 }, b: { x: 6, z: 4 }, thickness: 0.22, height: 2.4 });
    assert.equal(east.ok, true);
    if (!east.ok) return;
    const upstairs = tryAddWall(east.value, { id: 'up', a: { x: 0, z: 0 }, b: { x: 3, z: 0 }, thickness: 0.22, height: 2.4, story: 1 });
    assert.equal(upstairs.ok, true);
    if (!upstairs.ok) return;
    model = upstairs.value;
    assert.deepEqual(wallRun(model, 'south-a').sort(), ['south-a', 'south-b']);
    const raised = trySetWallRunHeight(model, 'south-b', 3.6);
    assert.equal(raised.ok, true);
    if (!raised.ok) return;
    assert.equal(raised.value.walls.find((wall) => wall.id === 'south-a')?.height, 3.6);
    assert.equal(raised.value.walls.find((wall) => wall.id === 'south-b')?.height, 3.6);
    assert.equal(raised.value.walls.find((wall) => wall.id === 'east')?.height, 2.4);
    assert.equal(raised.value.walls.find((wall) => wall.id === 'up')?.height, 2.4);
    assert.equal(model.walls.find((wall) => wall.id === 'south-a')?.height, 2.4);

    const door = tryAddOpening(model, { id: 'front', wallId: 'south-a', kind: 'door', along: 0.4, width: 0.9, height: 2.05, sill: 0 });
    assert.equal(door.ok, true);
    if (!door.ok) return;
    const low = trySetWallRunHeight(door.value, 'south-a', 1.1);
    assert.equal(low.ok, false);
    if (!low.ok) assert.equal(low.issues[0]?.code, 'opening-fit');
  });

  it('switches roof material or shape on one story and leaves the other', () => {
    let model = createHousehold('roofs', 'roofs');
    const span = (id: string, story: number, covering: 'shingle' | 'slate', form: 'gable' | 'shed') =>
      tryAddRoof(model, {
        id,
        a: { x: 0, z: story * 8 },
        b: { x: 4, z: story * 8 },
        depth: 3,
        rise: 1.2,
        eave: 2.4 + story * 2.4,
        covering,
        form,
        story,
      });
    const ground = span('ground', 0, 'shingle', 'gable');
    assert.equal(ground.ok, true);
    if (!ground.ok) return;
    model = ground.value;
    const upper = span('upper', 1, 'slate', 'shed');
    assert.equal(upper.ok, true);
    if (!upper.ok) return;
    model = upper.value;
    const tiled = trySetStoryRoofCovering(model, 1, 'tile');
    assert.equal(tiled.ok, true);
    if (!tiled.ok) return;
    assert.equal(tiled.value.roofs.find((roof) => roof.id === 'upper')?.covering, 'tile');
    assert.equal(tiled.value.roofs.find((roof) => roof.id === 'ground')?.covering, 'shingle');
    const hip = trySetStoryRoofForm(tiled.value, 0, 'hip');
    assert.equal(hip.ok, true);
    if (!hip.ok) return;
    assert.equal(hip.value.roofs.find((roof) => roof.id === 'ground')?.form, 'hip');
    assert.equal(hip.value.roofs.find((roof) => roof.id === 'upper')?.form, 'shed');
    const missing = trySetStoryRoofForm(hip.value, 2, 'flat');
    assert.equal(missing.ok, false);
  });
});