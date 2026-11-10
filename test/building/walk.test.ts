import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import {
  BuildingSession,
  cityToLocal,
  localToCity,
  pointBlockedInCity,
  sampleHousehold,
  slideInCity,
  tryAddWall,
} from '../../src/building/index.ts';

describe('walking the same city', () => {
  it('stops at a wall and passes the front door', () => {
    const model = sampleHousehold();
    assert.equal(pointBlockedInCity(model, { x: -2, z: -3 }, 0.2), true);
    assert.equal(pointBlockedInCity(model, { x: 0, z: -3 }, 0.2), false);
    assert.equal(pointBlockedInCity(model, { x: -7.5, z: 0.6 }, 0.15), true);

    const intoWall = slideInCity(model, { x: -2, z: -4.2 }, { x: 0, z: 2.4 }, 0.2);
    assert.ok(intoWall.z < -3.2, `z ${intoWall.z}`);
    assert.ok(intoWall.z > -4.3);

    const throughDoor = slideInCity(model, { x: 0, z: -4.2 }, { x: 0, z: 2.6 }, 0.2);
    assert.ok(throughDoor.z > -2.2, `z ${throughDoor.z}`);
  });

  it('keeps a rotated shell in city space', () => {
    const base = sampleHousehold();
    const model = {
      ...base,
      walls: [{ id: 'only', a: { x: 0, z: 0 }, b: { x: 2, z: 0 }, thickness: 0.2, height: 2.4 }],
      openings: [],
      cityAnchor: { x: 10, z: 10, yaw: Math.PI / 2 },
    };
    const city = localToCity(model.cityAnchor, { x: 1, z: 0 });
    assert.ok(Math.abs(city.x - 10) < 1e-6);
    assert.ok(Math.abs(city.z - 9) < 1e-6);
    const back = cityToLocal(model.cityAnchor, city);
    assert.ok(Math.abs(back.x - 1) < 1e-6);
    assert.ok(Math.abs(back.z) < 1e-6);
    assert.equal(pointBlockedInCity(model, city, 0.05), true);
    assert.equal(pointBlockedInCity(model, { x: 12, z: 10 }, 0.05), false);
  });

  it('edits the yard without changing the city id', () => {
    const session = new BuildingSession('cinder-reach', sampleHousehold());
    const before = session.model;
    const sceneKey = session.worldId;
    session.setTool('wall');
    const added = session.addWall({
      id: 'extra-yard',
      a: { x: 6.4, z: -2.2 },
      b: { x: 7.8, z: -0.4 },
      thickness: 0.16,
      height: 1,
    });
    assert.equal(added.ok, true);
    assert.equal(session.worldId, sceneKey);
    assert.notEqual(session.model, before);
    assert.equal(session.model.cityAnchor.x, 0);
    assert.equal(session.model.residencePlaceId, 'cinder-lane-house');
    const blocked = session.addWall({
      id: 'slash',
      a: { x: 0, z: -2 },
      b: { x: 0, z: 2 },
      thickness: 0.2,
      height: 2.4,
    });
    assert.equal(blocked.ok, false);
    assert.equal(session.model.walls.some((wall) => wall.id === 'slash'), false);
    assert.equal(tryAddWall(before, { id: 'nope', a: { x: 0, z: 0 }, b: { x: 0, z: 0.1 }, thickness: 0.2, height: 2.4 }).ok, false);
  });
});
