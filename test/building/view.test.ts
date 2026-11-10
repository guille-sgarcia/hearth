import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import * as THREE from 'three';

import { loadBuildingAssets } from '../../src/building/assets.ts';
import {
  BuildingSession,
  ensureCityWalkSurface,
  brickHouse,
  sampleHousehold,
  stoneNeighbor,
  syncHouseholdView,
  timberHouse,
} from '../../src/building/index.ts';
import { readBuildingAssets } from './assets.ts';

function meshVertexCount(object: THREE.Object3D): number {
  let count = 0;
  object.traverse((child) => {
    const mesh = child as THREE.Mesh;
    const position = mesh.geometry?.getAttribute('position');
    if (position) count += position.count;
  });
  return count;
}

describe('3D household in the city scene', () => {
  it('places the Blender house, a kit yard wall, and a sleeper without leaving the city', async () => {
    const files = readBuildingAssets();
    const assets = await loadBuildingAssets(files);
    assert.ok(meshVertexCount(assets.house) > 500);
    assert.ok(meshVertexCount(assets.wall) > 24);
    assert.ok(meshVertexCount(assets.floor) > 4);

    const city = new THREE.Scene();
    city.name = 'cinder-reach';
    const walker = new THREE.Object3D();
    walker.name = 'walker';
    walker.position.set(0, 0, -4.3);
    city.add(walker);
    const session = new BuildingSession('cinder-reach', sampleHousehold());
    const cityId = city.uuid;
    syncHouseholdView(city, session.model, assets);
    ensureCityWalkSurface(city);

    const before = city.getObjectByName('hearth-household');
    assert.equal(before?.getObjectByName('Sleeper.bed')?.visible, false);
    const bay = before?.getObjectByName('Window.bay-window-a');
    assert.ok(bay);
    const baySize = new THREE.Box3().setFromObject(bay).getSize(new THREE.Vector3());
    assert.ok(baySize.x > 0.45 && baySize.z > 0.45, `bay window should sit on the diagonal, got ${baySize.x}, ${baySize.z}`);

    session.setTool('wall');
    const added = session.addWall({
      id: 'extra-yard',
      a: { x: 6.4, z: -2.2 },
      b: { x: 7.8, z: -0.4 },
      thickness: 0.16,
      height: 1,
    });
    assert.equal(added.ok, true);
    session.sleep('bed', 'resident', 15);
    syncHouseholdView(city, session.model, assets);
    ensureCityWalkSurface(city);

    assert.equal(city.uuid, cityId);
    assert.equal(city.name, 'cinder-reach');
    assert.equal(walker.parent, city);
    const household = city.getObjectByName('hearth-household');
    assert.ok(household);
    assert.equal(household?.parent, city);
    assert.equal(household?.position.x, 0);
    assert.equal(household?.position.z, 0);
    assert.equal(session.worldId, 'cinder-reach');
    assert.equal(city.children.filter((child) => child.name === 'hearth-household').length, 1);
    assert.equal(city.children.filter((child) => child.name === 'hearth-city-ground').length, 1);
    assert.equal(household?.getObjectByName('Sleeper.bed')?.visible, true);
    assert.equal(household?.getObjectByName('Food.pantry.loaf')?.visible, true);
    assert.equal(household?.getObjectByName('Stair.hall-stair')?.visible, true);
    assert.equal(household?.getObjectByName('Seat.bedroom-seat')?.visible, true);
    const floorNames: string[] = [];
    household?.traverse((child) => {
      if (child.name.startsWith('Floor.')) floorNames.push(child.name);
    });
    assert.ok(floorNames.length >= 3, floorNames.join(','));
    assert.equal(household?.getObjectByName('Roof.main')?.visible, true);
    assert.equal(household?.getObjectByName('Roof.main.shingle')?.visible, true);
    assert.equal(household?.getObjectByName('Roof.main.slate')?.visible, false);
    assert.equal(household?.getObjectByName('Wall.south.clapboard')?.visible, true);
    assert.equal(household?.getObjectByName('Wall.south.stone')?.visible, false);

    const neighbor = syncHouseholdView(city, stoneNeighbor(), assets, {
      groupName: 'hearth-neighbor',
      house: assets.stoneHouse,
    });
    assert.equal(neighbor.parent, city);
    assert.ok(Math.abs(neighbor.position.x - 12.5) < 0.01);
    assert.equal(neighbor.getObjectByName('Wall.n-south.stone')?.visible, true);
    assert.equal(neighbor.getObjectByName('Wall.n-south.clapboard')?.visible, false);
    assert.equal(neighbor.getObjectByName('Roof.n-main.slate')?.visible, true);
    assert.equal(neighbor.getObjectByName('Roof.n-main.shingle')?.visible, false);

    const timber = syncHouseholdView(city, timberHouse(), assets, {
      groupName: 'hearth-timber',
      house: assets.timberHouse,
    });
    assert.equal(timber.parent, city);
    assert.ok(timber.position.x < -8);
    assert.equal(timber.getObjectByName('Wall.t-south.timber')?.visible, true);
    assert.equal(timber.getObjectByName('Wall.t-south.clapboard')?.visible, false);
    assert.equal(timber.getObjectByName('Wall.t-south.brick')?.visible, false);
    assert.equal(timber.getObjectByName('Door.t-door')?.visible, true);

    const brick = syncHouseholdView(city, brickHouse(), assets, {
      groupName: 'hearth-brick',
      house: assets.brickHouse,
    });
    assert.equal(brick.parent, city);
    assert.ok(brick.position.x > 18);
    assert.equal(brick.getObjectByName('Wall.b-south.brick')?.visible, true);
    assert.equal(brick.getObjectByName('Wall.b-south.stone')?.visible, false);
    assert.equal(brick.getObjectByName('Roof.b-main.slate')?.visible, true);
    assert.equal(city.children.filter((child) => child.name === 'hearth-household').length, 1);

    household?.updateWorldMatrix(true, true);
    const yard = household?.getObjectByName('Wall.extra-yard');
    assert.ok(yard);
    const start = new THREE.Vector3().setFromMatrixPosition(yard.matrixWorld);
    const end = new THREE.Vector3(1, 0, 0).applyMatrix4(yard.matrixWorld);
    assert.ok(Math.abs(start.x - 6.4) < 0.05 && Math.abs(start.z + 2.2) < 0.05, `${start.x}, ${start.z}`);
    assert.ok(Math.abs(end.x - 7.8) < 0.08 && Math.abs(end.z + 0.4) < 0.08, `${end.x}, ${end.z}`);

    household?.traverse((child) => {
      const mesh = child as THREE.Mesh;
      if (!mesh.isMesh) return;
      assert.notEqual(mesh.geometry.type, 'BoxGeometry');
      assert.notEqual(mesh.geometry.type, 'ShapeGeometry');
    });
  });
});
