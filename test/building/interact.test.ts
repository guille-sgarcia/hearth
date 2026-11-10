import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import {
  deserializeBuilding,
  nearestFurniture,
  sampleHousehold,
  serializeBuilding,
  sleepInBed,
  storeFood,
  takeFood,
  wakeFromBed,
} from '../../src/building/index.ts';

describe('bed and pantry', () => {
  it('lets one resident sleep and refuses a second', () => {
    const model = sampleHousehold();
    assert.equal(model.beds.bed?.occupantId, null);
    const slept = sleepInBed(model, 'bed', 'resident', 30);
    assert.equal(slept.ok, true);
    if (!slept.ok) return;
    assert.equal(slept.value.energyRestored, 120);
    assert.equal(slept.value.model.beds.bed?.occupantId, 'resident');
    assert.equal(model.beds.bed?.occupantId, null);

    const other = sleepInBed(slept.value.model, 'bed', 'guest', 10);
    assert.equal(other.ok, false);
    if (!other.ok) assert.equal(other.issues[0]?.code, 'occupied');

    const more = sleepInBed(slept.value.model, 'bed', 'resident', 5);
    assert.equal(more.ok, true);
    if (more.ok) assert.equal(more.value.energyRestored, 20);

    const woke = wakeFromBed(slept.value.model, 'bed', 'resident');
    assert.equal(woke.ok, true);
    if (woke.ok) assert.equal(woke.value.beds.bed?.occupantId, null);
    const stranger = wakeFromBed(slept.value.model, 'bed', 'guest');
    assert.equal(stranger.ok, false);
  });

  it('stores food up to capacity and takes portions back out', () => {
    const model = sampleHousehold();
    assert.equal(model.storage.pantry?.items.reduce((sum, item) => sum + item.portions, 0), 7);
    const stored = storeFood(model, 'pantry', { id: 'loaf', name: 'Oat loaf', portions: 4 });
    assert.equal(stored.ok, true);
    if (!stored.ok) return;
    const loaf = stored.value.storage.pantry?.items.find((item) => item.id === 'loaf');
    assert.equal(loaf?.portions, 8);
    assert.equal(model.storage.pantry?.items.find((item) => item.id === 'loaf')?.portions, 4);

    const overflow = storeFood(stored.value, 'pantry', { id: 'apples', name: 'Orchard apples', portions: 5 });
    assert.equal(overflow.ok, false);
    if (!overflow.ok) assert.equal(overflow.issues[0]?.code, 'capacity');

    const taken = takeFood(stored.value, 'pantry', 'apples', 2);
    assert.equal(taken.ok, true);
    if (!taken.ok) return;
    assert.equal(taken.value.item.portions, 2);
    assert.equal(taken.value.model.storage.pantry?.items.find((item) => item.id === 'apples')?.portions, 1);
    const tooMany = takeFood(taken.value.model, 'pantry', 'apples', 4);
    assert.equal(tooMany.ok, false);
    if (!tooMany.ok) assert.equal(tooMany.issues[0]?.code, 'empty');
  });

  it('round-trips the lived-in shell and rejects another schema', () => {
    const slept = sleepInBed(sampleHousehold(), 'bed', 'resident', 10);
    assert.equal(slept.ok, true);
    if (!slept.ok) return;
    const raw = serializeBuilding(slept.value.model);
    assert.equal(raw.includes('lotScene'), false);
    assert.equal(raw.includes('"mode"'), false);
    const back = deserializeBuilding(raw);
    assert.equal(back.schema, 1);
    assert.equal(back.residencePlaceId, 'cinder-lane-house');
    assert.equal(back.cityAnchor.x, 0);
    assert.equal(back.beds.bed?.occupantId, 'resident');
    assert.equal(back.storage.pantry?.capacity, 12);
    assert.throws(() => deserializeBuilding('{"schema":2}'), /schema/i);
  });

  it('finds the bed or the pantry from a city position', () => {
    const model = sampleHousehold();
    assert.equal(nearestFurniture(model, { x: -1, z: 1.7 }, 1.6)?.id, 'bed');
    assert.equal(nearestFurniture(model, { x: -2.5, z: -1.5 }, 1.6)?.id, 'pantry');
    assert.equal(nearestFurniture(model, { x: 20, z: 20 }, 1.6), undefined);
  });
});
