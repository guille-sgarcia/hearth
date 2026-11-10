import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import { advanceMind, createMind } from '../src/advance.ts';
import { MindInputError } from '../src/errors.ts';
import { parseMind, serializeMind } from '../src/schema.ts';
import { HOUR_SIM_SECONDS } from '../src/types.ts';
import { ashRow, districtActions } from './fixture.ts';

describe('versioned mind saves', () => {
  it('round-trips a person who is already on the street', () => {
    const state = createMind({ personId: 'ada', homePlaceId: 'house-ash', x: 0, z: 6, needs: { appetite: 0 } });
    const walking = advanceMind(state, 12 * HOUR_SIM_SECONDS, 4, {
      city: ashRow(),
      actions: districtActions().filter((action) => action.id === 'buy-meal'),
      schedule: [],
      walkMetersPerSecond: 1,
      decayPerSecond: { appetite: 0 },
    }).state;
    const raw = serializeMind(walking);
    const loaded = parseMind(raw);
    assert.deepEqual(loaded, parseMind(serializeMind(loaded)));
    assert.equal(loaded.phase, 'travel');
    assert.equal(loaded.x, walking.x);
    assert.equal(loaded.z, walking.z);
    assert.equal(loaded.schemaVersion, 1);
    assert.ok(loaded.route && loaded.route.meters > 0);
    assert.equal(loaded.route?.spotId, null);
    const older = JSON.parse(raw) as { route: { spotId?: string | null } };
    delete older.route.spotId;
    const legacy = parseMind(JSON.stringify(older));
    assert.equal(legacy.route?.spotId, null);
    assert.equal(legacy.x, walking.x);
  });

  it('rejects a different schema version and unknown fields', () => {
    const raw = serializeMind(createMind({ personId: 'ada', homePlaceId: 'house-ash', x: 1, z: 2 }));
    const parsed = JSON.parse(raw) as Record<string, unknown>;
    parsed.schemaVersion = 2;
    assert.throws(() => parseMind(JSON.stringify(parsed)), MindInputError);
    parsed.schemaVersion = 1;
    parsed.lotId = 'house-ash';
    assert.throws(() => parseMind(JSON.stringify(parsed)), MindInputError);
    assert.throws(() => parseMind('{'), MindInputError);
  });
});
