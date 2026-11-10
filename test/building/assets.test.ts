import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import { BUILDING_ASSET_FILES } from '../../src/building/assets.ts';
import { gltfDocument } from './assets.ts';

describe('Blender household assets', () => {
  it('exports walls, doors, windows, rooms, and furniture from Blender', () => {
    for (const file of Object.values(BUILDING_ASSET_FILES)) {
      const document = gltfDocument(file);
      assert.match(document.asset?.generator ?? '', /Blender/, file);
    }
    const house = gltfDocument(BUILDING_ASSET_FILES.house);
    const names = new Set((house.nodes ?? []).map((node) => node.name));
    for (const name of ['Wall.south', 'Door.front-door', 'Window.bay-window-a', 'Room.room-0', 'Bed.bed', 'Pantry.pantry', 'Sleeper.bed', 'Food.pantry.loaf']) {
      assert.equal(names.has(name), true, name);
    }
    const vertices = (house.accessors ?? []).reduce((sum, accessor) => sum + (accessor.count ?? 0), 0);
    assert.ok(vertices > 1000, `expected a modeled house, got ${vertices} accessor elements`);
  });
});