import assert from "node:assert/strict";
import { describe, it } from "vitest";
import * as THREE from "three";

import { ASH_STAIR, ASH_WALL_TOP, ashSlabBottom, ashSlabPolygon, ashSlabTop } from "../src/building/ash-loft.ts";
import { adoptStructure } from "../src/sim/build-life.ts";
import { createHousehold } from "../src/building/sample.ts";
import { createFloorSlab, createStairMesh } from "../src/building/view.ts";
import { pointInPolygon } from "../src/building/geom.ts";
import { applyStairStep, treadHeight, walkField } from "../src/building/occupy.ts";
import { bodyBlocked } from "../src/sim/grid.ts";
import { FINISHED_FLOOR, finishedFloorY, stairOpening, STORY_HEIGHT } from "../src/building/stories.ts";
import { surfaceY } from "../src/view/character.ts";

describe("Ash House upper floor", () => {
  it("sits the second floor on a slab and ends the stairs flush with it", () => {
    assert.equal(FINISHED_FLOOR, 0.34);
    assert.equal(ashSlabBottom(), ASH_WALL_TOP);
    assert.equal(ashSlabTop(), ASH_WALL_TOP + 0.18);
    assert.equal(finishedFloorY(0), 0.34);
    const top = ashSlabTop();
    const bottom = ashSlabBottom();
    const field = walkField();
    const stair = field.stairs.find((item) => item.id === "ash-stair");
    assert.ok(stair);
    assert.equal(stair.fromY, 0.34);
    assert.equal(stair.toY, top);
    assert.ok(stair.steps >= 8);

    const opening = stairOpening(ASH_STAIR);
    const riser = (top - 0.34) / stair.steps;
    for (let index = 0; index < stair.steps; index += 1) {
      const along = (index + 0.5) / stair.steps;
      const y = treadHeight(stair.fromY, stair.toY, stair.steps, along);
      const z = stair.foot.z + (stair.land.z - stair.foot.z) * (0.45 + along * stair.run) / (stair.run + 0.9);
      const point: { x: number; z: number } = { x: stair.position.x, z };
      if (y + 1.8 > bottom && y < top - 1e-6) assert.equal(pointInPolygon(point, opening), true, `tread ${index} leaves the well`);
      assert.ok(y <= top + 1e-6);
      assert.ok(Math.abs(y - (0.34 + (index + 1) * riser)) < 1e-6);
    }
    assert.equal(treadHeight(stair.fromY, stair.toY, stair.steps, 1), top);

    const deck = { x: 11.4, z: 11.1 };
    assert.equal(surfaceY(deck.x, deck.z, 1), top);
    assert.ok(surfaceY(deck.x, deck.z, 1) > bottom);
    assert.equal(bodyBlocked(deck.x, deck.z, 0.2, 1), false);
    assert.equal(surfaceY(10, 6, 0), 0.34);

    const mid = { x: stair.position.x, z: (stair.foot.z + stair.land.z) / 2 };
    const midY = surfaceY(mid.x, mid.z, 0);
    assert.ok(midY > 0.34);
    assert.ok(midY < top);
    assert.equal(pointInPolygon(mid, opening), true);

    const person = { x: stair.position.x, z: stair.foot.z + 0.2, story: 0 };
    for (let guard = 0; guard < 80 && person.story === 0; guard += 1) {
      const nextZ = person.z + 0.12;
      if (bodyBlocked(person.x, nextZ, 0.2, person.story)) break;
      person.z = nextZ;
      applyStairStep(person);
    }
    assert.equal(person.story, 1);
    assert.ok(Math.abs(surfaceY(person.x, person.z, person.story) - top) < 0.02);
    assert.ok(person.z > stair.foot.z);
  });

  it("cuts the stairwell out of the slab and keeps the roof on the upper walls", () => {
    const top = ashSlabTop();
    const slab = createFloorSlab(ashSlabPolygon(), [stairOpening(ASH_STAIR)], ashSlabBottom(), top, "#c4a574");
    assert.ok(slab);
    const down = new THREE.Vector3(0, -1, 0);
    const well = new THREE.Raycaster(new THREE.Vector3(ASH_STAIR.position.x, top + 1, ASH_STAIR.position.z), down);
    assert.equal(well.intersectObject(slab).length, 0);
    const deck = new THREE.Raycaster(new THREE.Vector3(8, top + 1, 8), down);
    const hit = deck.intersectObject(slab);
    assert.equal(hit.length, 1);
    assert.ok(Math.abs((hit[0]?.point.y ?? 0) - top) < 0.02);

    const mesh = createStairMesh(ASH_STAIR, FINISHED_FLOOR, top);
    const box = new THREE.Box3().setFromObject(mesh);
    assert.ok(Math.abs(box.min.y - FINISHED_FLOOR) < 0.001);
    assert.ok(Math.abs(box.max.y - top) < 0.001);

    const adopted = adoptStructure(createHousehold("ash", "ash-house"), "ash-house");
    assert.ok(adopted.stairs.some((stair) => stair.id === "ash-stair"));
    assert.ok(adopted.walls.some((wall) => wall.story === 1));
    const roof = adopted.roofs.find((item) => item.story === 1);
    assert.ok(roof);
    assert.ok(Math.abs((roof?.eave ?? 0) - (top + STORY_HEIGHT)) < 0.02);
    assert.equal(bodyBlocked(8, 8, 0), false);
  });
});
