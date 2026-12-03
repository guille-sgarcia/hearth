import assert from 'node:assert/strict';
import { describe, it } from 'vitest';

import { propsOnShelf } from '../src/building/catalog.ts';
import { wallPrice } from '../src/building/cost.ts';
import { localToCity } from '../src/building/geom.ts';
import { heightStepBlocked, terrainHeight } from '../src/building/occupy.ts';
import { applyEdit, redoEdit, undoEdit } from '../src/building/play.ts';
import {
  tryAddFence,
  tryAddPath,
  tryAddRail,
  tryAddTerrain,
  tryClaimAddress,
  tryCopyRoom,
  tryJoinNeighbors,
  tryMoveWallEnd,
  trySetChimney,
  trySetDormer,
  trySetFoundation,
  trySetInterior,
  trySetPieceFinish,
  trySetPlant,
} from '../src/building/revise.ts';
import { BuildingSession } from '../src/building/session.ts';
import { coverClosedRooms, raiseForStair } from '../src/building/stories.ts';
import { deriveRooms } from '../src/building/rooms.ts';
import {
  tryAddFurniture,
  tryAddOpening,
  tryAddWall,
  trySetFloor,
  trySetRoofColor,
  trySetRoofCovering,
  trySetRoofForm,
} from '../src/building/validate.ts';
import { creditMarks } from '../src/economy/money.ts';
import { beginIntent } from '../src/sim/actions.ts';
import { addressRefusal, onSharedLane, publishHousehold, pursePort } from '../src/sim/build-life.ts';
import { bodyBlocked, findPath } from '../src/sim/grid.ts';
import { createWorld } from '../src/sim/world.ts';
import type { HouseholdModel, WallSegment } from '../src/building/model.ts';

function fund(world: ReturnType<typeof createWorld>, marks: number) {
  const household = world.economy.households[0];
  if (!household) throw new Error('no household');
  const next = creditMarks(household, marks);
  world.economy = { ...world.economy, households: [next] };
}

function wall(id: string, x1: number, z1: number, x2: number, z2: number): WallSegment {
  const piece = { id, a: { x: x1, z: z1 }, b: { x: x2, z: z2 }, thickness: 0.22, height: 2.4, exterior: 'clapboard' as const, interior: 'plaster' as const, paid: 0 };
  piece.paid = wallPrice(piece);
  return piece;
}

function closeRoom(model: HouseholdModel): HouseholdModel {
  let next = model;
  for (const piece of [
    wall('south', 1, 2, 5, 2),
    wall('east', 5, 2, 5, 5),
    wall('north', 5, 5, 1, 5),
    wall('west', 1, 5, 1, 2),
  ]) {
    const added = tryAddWall(next, piece);
    if (!added.ok) throw new Error(added.issues.map((issue) => issue.message).join('; '));
    next = added.value;
  }
  return coverClosedRooms(next);
}

describe('live build mode', () => {
  it('spends the purse, blocks steps, and sends a resident to a new bed', () => {
    const world = createWorld(8);
    const session = new BuildingSession('cinder-lane', world.building);
    const purse = pursePort(world);
    const tooLong = wall('ruin', 0, 0, 30, 0);
    const refused = applyEdit(session, tryAddWall(session.model, tooLong), purse);
    assert.equal(refused.ok, false);
    assert.equal(session.model.walls.length, 0);

    fund(world, 400);
    const closed = applyEdit(session, { ok: true, value: closeRoom(session.model) }, purse);
    assert.equal(closed.ok, true);
    const before = world.economy.households[0]?.marks ?? 0;
    world.building = session.model;
    const room = deriveRooms(session.model)[0];
    assert.ok(room);
    const floored = applyEdit(session, trySetFloor(session.model, room.id, 'tile'), purse);
    assert.equal(floored.ok, true);
    assert.equal(session.model.floorFinishes[room.id], 'tile');

    const door = applyEdit(
      session,
      tryAddOpening(session.model, {
        id: 'front',
        wallId: 'south',
        kind: 'door',
        along: 1.4,
        width: 0.9,
        height: 2.05,
        sill: 0,
        style: 'glazed',
        paid: 8,
      }),
      purse,
    );
    assert.equal(door.ok, true);
    const bed = applyEdit(
      session,
      tryAddFurniture(session.model, {
        id: 'new-bed',
        kind: 'bed',
        position: { x: 3, z: 3.6 },
        rotation: 0,
        footprint: { width: 1.1, depth: 1.6 },
        catalog: 'bed',
        finish: 'oak',
        paid: 12,
      }),
      purse,
    );
    assert.equal(bed.ok, true);
    world.building = session.model;
    publishHousehold(world);
    assert.ok((world.economy.households[0]?.marks ?? 0) < before);

    const gap = localToCity(session.model.cityAnchor, { x: 2.85, z: 2 });
    const solid = localToCity(session.model.cityAnchor, { x: 4.2, z: 2 });
    assert.equal(bodyBlocked(gap.x, gap.z, 0.05), false);
    assert.equal(bodyBlocked(solid.x, solid.z, 0.05), true);

    const target = world.objects.find((object) => object.id === 'raised-new-bed');
    assert.ok(target);
    assert.equal(target.kind, 'bed');
    const walker = world.agents.find((agent) => agent.id === 'jonah');
    assert.ok(walker);
    walker.x = gap.x;
    walker.z = gap.z - 1.2;
    walker.action = null;
    walker.story = 0;
    beginIntent(world, walker, { type: 'sleep', objectId: target.id });
    const sent = world.agents.find((agent) => agent.id === 'jonah');
    assert.equal(sent?.action?.type, 'go');

    const moved = applyEdit(session, tryMoveWallEnd(session.model, 'north', 'b', { x: 1, z: 5.5 }), purse);
    assert.equal(moved.ok, true);
    assert.equal(undoEdit(session, purse), true);
    assert.equal(session.model.walls.find((item) => item.id === 'north')?.b.z, 5);
    assert.equal(redoEdit(session, purse), true);

    const interior = applyEdit(session, trySetInterior(session.model, 'west', 'paper'), purse);
    assert.equal(interior.ok, true);
    assert.equal(session.model.walls.find((item) => item.id === 'west')?.interior, 'paper');
    const cloth = applyEdit(session, trySetPieceFinish(session.model, 'new-bed', 'cloth'), purse);
    assert.equal(cloth.ok, true);
    assert.equal(session.model.furniture.find((item) => item.id === 'new-bed')?.finish, 'cloth');
  });

  it('opens a walkable story, covers it, and lifts the roof', () => {
    const world = createWorld(9);
    fund(world, 500);
    const session = new BuildingSession('cinder-lane', world.building);
    const purse = pursePort(world);
    const closed = applyEdit(session, { ok: true, value: closeRoom(session.model) }, purse);
    assert.equal(closed.ok, true);
    assert.ok(session.model.roofs.some((roof) => roof.roomId));
    const groundEave = session.model.roofs[0]?.eave ?? 0;
    const stair = {
      id: 'up',
      position: { x: 2.2, z: 3.4 },
      rotation: 0,
      width: 0.9,
      run: 2.2,
      rise: 2.4,
      steps: 12,
      form: 'straight' as const,
      direction: 'up' as const,
      story: 0,
      paid: 14,
    };
    const withStair = { ...session.model, stairs: [stair] };
    const raised = raiseForStair(withStair);
    assert.ok(raised.walls.some((item) => item.story === 1));
    assert.ok(raised.roofs.some((roof) => (roof.eave ?? 0) > groundEave));
    const committed = applyEdit(session, { ok: true, value: raised }, purse);
    assert.equal(committed.ok, true);
    world.building = session.model;
    publishHousehold(world);
    const upper = localToCity(session.model.cityAnchor, { x: 3.2, z: 4.2 });
    assert.equal(bodyBlocked(upper.x, upper.z, 0.05, 1), false);
    const hip = applyEdit(session, trySetRoofForm(session.model, session.model.roofs[0]?.id ?? '', 'hip'), purse);
    assert.equal(hip.ok, true);
    const roofId = session.model.roofs[0]?.id ?? '';
    const dormer = applyEdit(session, trySetDormer(session.model, roofId, true), purse);
    assert.equal(dormer.ok, true);
    const chimney = applyEdit(session, trySetChimney(session.model, roofId, true), purse);
    assert.equal(chimney.ok, true);
    assert.equal(session.model.roofs[0]?.form, 'hip');
    assert.equal(session.model.roofs[0]?.dormer, true);
    assert.equal(session.model.roofs[0]?.chimney, true);
    const tile = applyEdit(session, trySetRoofCovering(session.model, roofId, 'tile'), purse);
    assert.equal(tile.ok, true);
    assert.equal(session.model.roofs[0]?.covering, 'tile');
    assert.equal(session.model.roofs[0]?.color, 'tile');
    const dark = applyEdit(session, trySetRoofColor(session.model, roofId, 'grout'), purse);
    assert.equal(dark.ok, true);
    assert.equal(session.model.roofs[0]?.color, 'grout');
    const flat = applyEdit(session, trySetRoofForm(session.model, roofId, 'flat'), purse);
    assert.equal(flat.ok, true);
    assert.equal(session.model.roofs[0]?.form, 'flat');
    assert.ok((session.model.roofs[0]?.rise ?? 1) < 0.4);
    const shingle = applyEdit(session, trySetRoofColor(session.model, roofId, 'shingle-dark'), purse);
    assert.equal(shingle.ok, true);
    assert.equal(session.model.roofs[0]?.covering, 'shingle');
    assert.equal(session.model.roofs[0]?.color, 'shingle-dark');
  });

  it('keeps the lane, claims an address, and follows shaped ground', () => {
    const world = createWorld(10);
    fund(world, 400);
    const session = new BuildingSession('cinder-lane', world.building);
    const purse = pursePort(world);
    applyEdit(session, { ok: true, value: closeRoom(session.model) }, purse);
    const lane = applyEdit(
      session,
      tryAddPath(session.model, { id: 'lane-path', a: { x: 0, z: -13 }, b: { x: 2, z: -13 }, width: 0.9, paid: 3 }, (point) => onSharedLane(localToCity(session.model.cityAnchor, point))),
      purse,
    );
    assert.equal(lane.ok, false);
    const path = applyEdit(
      session,
      tryAddPath(session.model, { id: 'yard-path', a: { x: 1, z: 1.2 }, b: { x: 4, z: 1.2 }, width: 0.9, paid: 3 }, (point) => onSharedLane(localToCity(session.model.cityAnchor, point))),
      purse,
    );
    assert.equal(path.ok, true);
    const rail = applyEdit(
      session,
      tryAddRail(session.model, { id: 'yard-rail', a: { x: 1, z: 1.5 }, b: { x: 4, z: 1.5 }, paid: 4 }, () => false),
      purse,
    );
    assert.equal(rail.ok, true);
    const picket = applyEdit(
      session,
      tryAddFence(session.model, { id: 'yard-picket', kind: 'picket', a: { x: 1, z: 2 }, b: { x: 4, z: 2 }, paid: 6 }, () => false),
      purse,
    );
    assert.equal(picket.ok, true);
    const wood = applyEdit(
      session,
      tryAddFence(session.model, { id: 'yard-wood', kind: 'wood', a: { x: 1, z: 2.4 }, b: { x: 4, z: 2.4 }, paid: 5 }, () => false),
      purse,
    );
    assert.equal(wood.ok, true);
    const planted = applyEdit(session, trySetPlant(session.model, 'lawn'), purse);
    assert.equal(planted.ok, true);
    if (planted.ok && planted.value.yard) planted.value.yard.plantPaid = 5;
    const lifted = applyEdit(session, trySetFoundation(session.model, 0.4), purse);
    assert.equal(lifted.ok, true);
    if (lifted.ok && lifted.value.foundation) lifted.value.foundation.paid = 10;

    const claimPoint = { x: 44, z: 1.5 };
    assert.equal(addressRefusal(claimPoint), null);
    const claimed = applyEdit(session, tryClaimAddress(session.model, { id: 'new', name: 'New address', ...claimPoint, paid: 15 }, addressRefusal), purse);
    assert.equal(claimed.ok, true);
    world.building = session.model;
    publishHousehold(world);
    assert.ok(world.objects.some((object) => object.label === 'New address'));
    const route = findPath(10, 6, 44, 2.2);
    assert.ok(route);

    const shaped = applyEdit(
      session,
      tryAddTerrain(session.model, { id: 'rise', kind: 'rise', x: 46, z: -4, radius: 3, height: 1.2, paid: 8 }),
      purse,
    );
    assert.equal(shaped.ok, true);
    world.building = session.model;
    publishHousehold(world);
    assert.ok(terrainHeight(46, -4) > 0.6);
    assert.equal(heightStepBlocked({ x: 46, z: -7.2 }, { x: 46, z: -4 }), true);
  });

  it('joins counters and copies a finished room', () => {
    const world = createWorld(11);
    fund(world, 500);
    const session = new BuildingSession('cinder-lane', world.building);
    const purse = pursePort(world);
    applyEdit(session, { ok: true, value: closeRoom(session.model) }, purse);
    const left = applyEdit(
      session,
      tryAddFurniture(session.model, {
        id: 'counter-a',
        kind: 'counter',
        position: { x: 2.2, z: 3.4 },
        rotation: 0,
        footprint: { width: 1.2, depth: 0.6 },
        paid: 7,
      }),
      purse,
    );
    assert.equal(left.ok, true);
    const right = tryAddFurniture(session.model, {
      id: 'counter-b',
      kind: 'counter',
      position: { x: 3.42, z: 3.4 },
      rotation: 0,
      footprint: { width: 1.2, depth: 0.6 },
      paid: 7,
    });
    assert.equal(right.ok, true);
    if (!right.ok) return;
    const joined = applyEdit(session, tryJoinNeighbors(right.value, 'counter-b'), purse);
    assert.equal(joined.ok, true);
    const ids = session.model.furniture.map((piece) => piece.join);
    assert.equal(ids[0], ids[1]);
    const before = session.model.walls.length;
    const room = deriveRooms(session.model)[0];
    assert.ok(room);
    const copied = applyEdit(session, tryCopyRoom(session.model, room.id), purse);
    assert.equal(copied.ok, true);
    assert.ok(session.model.walls.length > before);
  });

  it('lists city props and any glTF stem without a new shelf entry', () => {
    const shelf = propsOnShelf(['lantern', 'gate']);
    assert.deepEqual(shelf.map((entry) => entry.catalog), ['lantern', 'gate']);
    assert.equal(shelf[0]?.tool, 'prop');
  });
});
