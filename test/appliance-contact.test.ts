import * as THREE from "three";
import { describe, expect, it } from "vitest";

import { seatApplianceContact } from "../src/view/appliance-contact.ts";

function solid(size: [number, number, number], at: [number, number, number], kind?: string): THREE.Mesh {
  const mesh = new THREE.Mesh(new THREE.BoxGeometry(size[0], size[1], size[2]));
  mesh.position.set(at[0], at[1], at[2]);
  if (kind) mesh.userData.hearth_kind = kind;
  return mesh;
}

function appliance(kind: string, at: [number, number, number], size: [number, number, number]): THREE.Group {
  const root = new THREE.Group();
  root.name = `AshKitchen.${kind}`;
  root.userData.hearth_id = `ash-kitchen-${kind}`;
  root.userData.hearth_kind = "prop";
  root.position.set(at[0], at[1], at[2]);
  // Box is centered, so the mesh origin sits at half the height and depth.
  root.add(solid(size, [0, size[1] / 2, 0]));
  return root;
}

function bounds(obj: THREE.Object3D): THREE.Box3 {
  obj.updateMatrixWorld(true);
  return new THREE.Box3().setFromObject(obj);
}

describe("kitchen contact", () => {
  it("sets floor-appliance bases on the finished floor and leaves the microwave", () => {
    const city = new THREE.Group();
    const floor = new THREE.Box3(new THREE.Vector3(4, 0.26, 3), new THREE.Vector3(16, 0.34, 13));
    city.add(appliance("fridge", [4.55, 0, 7.7], [0.7, 1.76, 0.66]));
    city.add(appliance("range", [7.88, 0.9, 7.71], [0.76, 1.07, 0.66]));
    city.add(appliance("wall-oven", [5.23, 0.1, 7.74], [0.62, 1.37, 0.6]));
    city.add(appliance("dishwasher", [5.86, 0.5, 7.74], [0.6, 0.88, 0.58]));
    city.add(appliance("sink", [6.83, 0, 7.74], [1.3, 0.9, 0.58]));
    city.add(appliance("bin", [8.49, 0.2, 7.84], [0.42, 0.64, 0.4]));
    const microwave = appliance("microwave", [7.17, 1.24, 7.72], [0.46, 0.3, 0.34]);
    city.add(microwave);

    seatApplianceContact(city, [floor]);

    for (const kind of ["fridge", "range", "wall-oven", "dishwasher", "sink", "bin"]) {
      const piece = city.getObjectByName(`AshKitchen.${kind}`);
      expect(piece, kind).toBeTruthy();
      const box = bounds(piece!);
      expect(box.min.y, kind).toBeCloseTo(0.34, 4);
    }
    expect(bounds(microwave).min.y).toBeCloseTo(1.24, 4);
  });

  it("keeps the correction in world up when the parent is turned", () => {
    const city = new THREE.Group();
    city.rotation.y = Math.PI / 2;
    city.add(appliance("fridge", [0, 0, 0], [0.7, 1.7, 0.6]));
    const floor = new THREE.Box3(new THREE.Vector3(-2, 0.26, -2), new THREE.Vector3(2, 0.34, 2));
    seatApplianceContact(city, [floor]);
    expect(bounds(city.getObjectByName("AshKitchen.fridge")!).min.y).toBeCloseTo(0.34, 4);
  });

  it("drops a narrow-footed cabinet until the body meets the floor", () => {
    const city = new THREE.Group();
    const floor = new THREE.Box3(new THREE.Vector3(4, 0.26, 3), new THREE.Vector3(16, 0.34, 13));
    const bin = new THREE.Group();
    bin.name = "AshKitchen.bin";
    bin.userData.hearth_id = "ash-kitchen-bin";
    bin.position.set(8.49, 0.34, 7.84);
    const foot = solid([0.28, 0.02, 0.24], [0, 0.01, 0]);
    const body = solid([0.4, 0.5, 0.36], [0, 0.31, 0]);
    bin.add(foot, body);
    city.add(bin);

    seatApplianceContact(city, [floor]);

    expect(bounds(body).min.y).toBeCloseTo(0.34, 1);
  });

  it("sits the hood on the plaster and pulls a buried hood back out", () => {
    const city = new THREE.Group();
    const wall = solid([5, 2.7, 0.22], [6.5, 1.35, 8.15], "wall");
    city.add(wall);
    const wallBox = bounds(wall);
    expect(wallBox.min.z).toBeCloseTo(8.04, 4);

    const sunk = appliance("hood", [7.88, 2.02, 7.9], [0.78, 0.5, 0.48]);
    city.add(sunk);
    expect(bounds(sunk).max.z).toBeGreaterThan(8.04);

    seatApplianceContact(city, []);

    const seated = bounds(sunk);
    expect(seated.max.z).toBeCloseTo(8.04, 4);
    expect(seated.min.y).toBeCloseTo(2.02, 4);
  });

  it("pushes the canopy body onto the plaster when only the lower lip touches", () => {
    const city = new THREE.Group();
    city.add(solid([5, 2.7, 0.22], [6.5, 1.35, 8.15], "wall"));
    const range = appliance("range", [7.88, 0.34, 7.71], [0.76, 1.07, 0.66]);
    const hood = new THREE.Group();
    hood.userData.hearth_id = "ash-kitchen-hood";
    hood.position.set(7.2, 1.7, 7.7);
    const lip = solid([0.7, 0.04, 0.3], [0, 0.02, 0.08]);
    const canopy = solid([0.7, 0.22, 0.36], [0, 0.2, -0.02]);
    hood.add(lip, canopy);
    city.add(range, hood);

    seatApplianceContact(city, []);

    const seated = bounds(canopy);
    expect(seated.max.z).toBeCloseTo(8.04, 2);
    expect((seated.min.x + seated.max.x) / 2).toBeCloseTo(7.88, 2);
  });

  it("closes a small gap in front of the plaster and ignores a far wall", () => {
    const city = new THREE.Group();
    city.add(solid([5, 2.7, 0.22], [6.5, 1.35, 8.15], "wall"));
    city.add(solid([12, 2.7, 0.22], [10, 1.35, 13], "wall"));
    const hood = appliance("hood", [7.88, 2.02, 7.6], [0.78, 0.5, 0.4]);
    city.add(hood);
    const before = bounds(hood).max.z;
    expect(before).toBeLessThan(8.04);
    expect(8.04 - before).toBeLessThan(0.25);

    seatApplianceContact(city, []);

    expect(bounds(hood).max.z).toBeCloseTo(8.04, 4);
  });
});
