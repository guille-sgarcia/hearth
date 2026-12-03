import * as THREE from "three";
import { describe, expect, it } from "vitest";

import { createHousehold } from "../src/building/sample.ts";
import { settlePieceBase } from "../src/building/settle.ts";
import { FINISHED_FLOOR, floorRest } from "../src/building/stories.ts";
import { tryAddFurniture, tryAddRoom, tryAddWall } from "../src/building/validate.ts";

function baseY(object: THREE.Object3D): number {
  return new THREE.Box3().setFromObject(object).min.y;
}

function kitPiece(): THREE.Mesh {
  const geometry = new THREE.BoxGeometry(0.6, 0.8, 0.5);
  geometry.translate(0, 0.4, 0);
  return new THREE.Mesh(geometry);
}

describe("placement rest", () => {
  it("sets a buried or hovering base on the finished floor", () => {
    const parent = new THREE.Group();
    const buried = kitPiece();
    buried.position.y = -0.2;
    parent.add(buried);
    settlePieceBase(buried, 0);
    expect(baseY(buried)).toBeCloseTo(FINISHED_FLOOR, 3);

    const hovering = kitPiece();
    hovering.position.y = 0.9;
    parent.add(hovering);
    settlePieceBase(hovering, 0);
    expect(baseY(hovering)).toBeCloseTo(FINISHED_FLOOR, 3);

    const upper = kitPiece();
    parent.add(upper);
    settlePieceBase(upper, 1);
    expect(baseY(upper)).toBeCloseTo(floorRest(1), 3);
  });

  it("raises the floor with the foundation and leaves a wall-mounted hood", () => {
    const parent = new THREE.Group();
    parent.position.y = 0.4;
    const piece = kitPiece();
    parent.add(piece);
    settlePieceBase(piece, 0);
    expect(baseY(piece)).toBeCloseTo(0.4 + FINISHED_FLOOR, 3);

    const hood = kitPiece();
    hood.userData.hearth_mount = "wall";
    hood.position.y = 1.84;
    parent.add(hood);
    settlePieceBase(hood, 0);
    expect(hood.position.y).toBeCloseTo(1.84, 3);
  });

  it("refuses a desk whose top enters an exterior wall", () => {
    let model = createHousehold("ash", "ash-house");
    const room = tryAddRoom(model, { id: "box", a: { x: 10, z: 4 }, b: { x: 14, z: 8 } });
    expect(room.ok).toBe(true);
    if (!room.ok) return;
    model = room.value;
    const crossing = tryAddFurniture(model, {
      id: "desk-x",
      kind: "desk",
      position: { x: 13.45, z: 6 },
      rotation: 0,
      footprint: { width: 1.08, depth: 0.56 },
      story: 0,
    });
    expect(crossing.ok).toBe(false);
    if (!crossing.ok) expect(crossing.issues[0]?.message).toMatch(/intersects/);
    const flush = tryAddFurniture(model, {
      id: "desk-f",
      kind: "desk",
      position: { x: 13.35, z: 6 },
      rotation: 0,
      footprint: { width: 1.08, depth: 0.56 },
      story: 0,
    });
    expect(flush.ok).toBe(true);
  });

  it("refuses a pose whose body enters a wall between the corner samples", () => {
    let model = createHousehold("lot", "lot");
    const wall = tryAddWall(model, {
      id: "stub",
      a: { x: 1.3, z: 0 },
      b: { x: 1.7, z: 0 },
      thickness: 0.2,
      height: 2.4,
    });
    expect(wall.ok).toBe(true);
    if (!wall.ok) return;
    model = wall.value;
    const inside = tryAddFurniture(model, {
      id: "counter",
      kind: "prop",
      position: { x: 1.5, z: 0.4 },
      rotation: 0,
      footprint: { width: 2, depth: 0.7 },
    });
    expect(inside.ok).toBe(false);
    if (!inside.ok) expect(inside.issues[0]?.message).toMatch(/intersects/);

    const flush = tryAddFurniture(model, {
      id: "bin",
      kind: "prop",
      position: { x: 1.5, z: 0.4 },
      rotation: 0,
      footprint: { width: 0.6, depth: 0.6 },
    });
    expect(flush.ok).toBe(true);
  });
});
