import * as THREE from "three";
import { describe, expect, it } from "vitest";
import { canopyHides, cutsSightline, isWallDressing, stairHides, wallCap } from "../src/view/neighborhood";
import { createStairMesh } from "../src/building/view";
import { ASH_STAIR, ashSlabTop } from "../src/building/ash-loft";
import { FINISHED_FLOOR } from "../src/building/stories";

/** A partition 4 m long running north-south at x = 10, from z = 8 to z = 12. */
function partition(name = "ash-house_wall_3"): THREE.Mesh {
  const mesh = new THREE.Mesh(new THREE.BoxGeometry(0.12, 2.6, 4));
  mesh.name = name;
  mesh.position.set(10, 1.3, 10);
  mesh.updateMatrixWorld(true);
  return mesh;
}

describe("cutaway", () => {
  it("cuts a partition standing between the camera and the person", () => {
    expect(cutsSightline(partition(), 5, 10, 12, 10)).toBe(true);
    // Through a doorway just past its end still counts: no stub left framing the view.
    expect(cutsSightline(partition(), 5, 13, 12, 13)).toBe(true);
  });

  it("keeps a partition on the person's own side, or far along from the sightline", () => {
    expect(cutsSightline(partition(), 5, 10, 8, 10)).toBe(false);
    expect(cutsSightline(partition(), 5, 30, 12, 30)).toBe(false);
  });

  it("lifts a porch roof only while it hides the person's head from the camera", () => {
    // The Ash porch roof: 2.4 to 2.64 m up over x 8.5..11.5, z 1.5..3.1.
    const roof = new THREE.Box3(new THREE.Vector3(8.2, 2.35, 1.2), new THREE.Vector3(11.8, 2.69, 3.4));
    // Camera up and to the west of a person standing just east of the porch.
    expect(canopyHides(roof, 5, 6, 2.3, 11.7, 1.5, 2.3)).toBe(true);
    // Out on the lawn, well clear of it.
    expect(canopyHides(roof, 5, 6, -2, 9, 1.5, -1)).toBe(false);
    // A camera to the east looks past it.
    expect(canopyHides(roof, 17, 6, 2.3, 12.2, 1.5, 2.3)).toBe(false);
  });

  it("knows a gable end and a coping from a plain wall", () => {
    expect(wallCap(partition("ash-house_gable_e"))).toBe("gable");
    expect(wallCap(partition("ash-house_coping_s"))).toBe("cap");
    expect(wallCap(partition())).toBeNull();
  });

  it("ties the curtains, their rods, the corner trims and the downspout to the walls they hang on", () => {
    for (const name of ["WindowBox.ash-3", "ash_curtain_e_0", "ash_curtain_s_1_rod", "ash-house_corner_2", "birch-house_corner_0", "ash-house_downspout"]) {
      expect(isWallDressing(name), name).toBe(true);
    }
    for (const name of ["ash-house_wall_e_4_solid", "ash_curtain", "ash-house_gutter", "bed_head", "ash-house_coping_4"]) {
      expect(isWallDressing(name), name).toBe(false);
    }
  });

  it("puts the loft stair away only while it stands between the camera and the person", () => {
    const stair = createStairMesh(ASH_STAIR, FINISHED_FLOOR, ashSlabTop());
    stair.updateMatrixWorld(true);
    // Asleep in the Ash bed: the head and the hips, a little over the mattress.
    const sleeper = [new THREE.Vector3(13.37, 1.0, 3.95), new THREE.Vector3(13.37, 1.0, 4.55)];
    // The camera out past the stair, low, looking across the flight at the bed.
    expect(stairHides(stair, new THREE.Vector3(17.2, 1.4, 7.0), sleeper)).toBe(true);
    // From the west, or from over the bed's foot, the flight is off to the side.
    expect(stairHides(stair, new THREE.Vector3(9.5, 3.5, 4.2), sleeper)).toBe(false);
    expect(stairHides(stair, new THREE.Vector3(13.4, 4.0, 8.5), sleeper)).toBe(false);
  });
});
