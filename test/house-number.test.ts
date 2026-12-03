import * as THREE from "three";
import { describe, expect, it } from "vitest";
import { houseNumberPlaque, mountHouseNumbers } from "../src/view/house-number";

describe("house number plaque", () => {
  it("builds a small original board with raised strokes", () => {
    const plaque = houseNumberPlaque("12");
    const box = new THREE.Box3().setFromObject(plaque);
    const size = box.getSize(new THREE.Vector3());
    expect(plaque.name).toBe("house-number");
    expect(plaque.children.length).toBeGreaterThan(4);
    expect(size.x).toBeLessThan(0.5);
    expect(size.y).toBeLessThan(0.35);
    expect(size.z).toBeLessThan(0.08);
  });

  it("sits on the street side of the front door, clear of the opening", () => {
    const city = new THREE.Group();
    const door = new THREE.Group();
    door.userData.hearth_kind = "door";
    door.userData.hearth_structure = "ash-house";
    door.position.set(9.48, 0, 3);
    city.add(door);
    mountHouseNumbers(city);
    const plaque = city.getObjectByName("house-number");
    expect(plaque).toBeTruthy();
    expect(plaque!.position.x).toBeGreaterThan(11);
    expect(plaque!.position.y).toBeGreaterThan(1.2);
    expect(plaque!.position.z).toBeLessThan(3);
  });
});
