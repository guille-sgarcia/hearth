import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import { BUILDING_ASSET_FILES } from '../../src/building/assets.ts';
import { gltfDocument } from './assets.ts';

describe('Blender household assets', () => {
  it('exports walls, doors, windows, rooms, and furniture from Blender', () => {
    for (const file of Object.values(BUILDING_ASSET_FILES)) {
      const document = gltfDocument(file);
      if (file === 'table.glb') assert.equal(document.asset?.generator, 'Hearth fittings');
      else assert.match(document.asset?.generator ?? '', /Blender/, file);
    }
    const house = gltfDocument(BUILDING_ASSET_FILES.house);
    const names = new Set((house.nodes ?? []).map((node) => node.name));
    for (const name of ['Wall.south', 'Wall.south.clapboard', 'Wall.south.stone', 'Roof.main', 'Roof.main.shingle', 'Door.front-door', 'Window.bay-window-a', 'Room.room-0', 'Bed.bed', 'Pantry.pantry', 'Sleeper.bed', 'Food.pantry.loaf']) {
      assert.equal(names.has(name), true, name);
    }
    const neighbor = gltfDocument(BUILDING_ASSET_FILES.stoneHouse);
    const neighborNames = new Set((neighbor.nodes ?? []).map((node) => node.name));
    for (const name of ['Wall.n-south.stone', 'Roof.n-main.slate', 'Door.n-door']) {
      assert.equal(neighborNames.has(name), true, name);
    }
    const vertices = (house.accessors ?? []).reduce((sum, accessor) => sum + (accessor.count ?? 0), 0);
    assert.ok(vertices > 1000, `expected a modeled house, got ${vertices} accessor elements`);
  });

  it('exports the bathroom fixtures with their kit names', () => {
    for (const [file, node] of [
      ['toilet.glb', 'Toilet.kit'],
      ['bathroom-sink.glb', 'Sink.kit'],
      ['shower.glb', 'Shower.kit'],
      ['tub.glb', 'Tub.kit'],
    ] as const) {
      const document = gltfDocument(file);
      if (file === 'shower.glb') {
        assert.equal(document.asset?.generator, 'Hearth fittings');
        assert.ok(document.nodes?.some((item) => item.name === 'ShowerDoor'));
      } else if (file === 'tub.glb' || file === 'toilet.glb') {
        assert.equal(document.asset?.generator, 'Hearth fittings');
      } else assert.match(document.asset?.generator ?? '', /Blender/, file);
      assert.equal((document.nodes ?? []).some((item) => item.name === node), true, node);
    }
  });

  it('sets the yard tree and shrub on the ground', () => {
    for (const [file, nodeName] of [
      ['yard-tree.glb', 'Trunk'],
      ['shrub.glb', 'Stem'],
    ] as const) {
      const document = gltfDocument(file) as {
        nodes?: { name?: string; mesh?: number }[];
        meshes?: { primitives: { attributes: { POSITION: number } }[] }[];
        accessors?: { min?: number[] }[];
      };
      const node = document.nodes?.find((item) => item.name === nodeName);
      assert.ok(node && node.mesh !== undefined, nodeName);
      const position = document.meshes?.[node.mesh]?.primitives[0]?.attributes.POSITION;
      assert.equal(document.accessors?.[position ?? -1]?.min?.[1], 0, file);
    }
  });
});