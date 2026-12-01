import * as THREE from "three";
import { describe, expect, it } from "vitest";
import { makeAppearance, type Appearance } from "../src/sim/appearance";
import { BONE_NAMES, BONE_PARENT, planBody, skinWeights } from "../src/view/figure/body";
import { buildField, meshField } from "../src/view/figure/field";
import { buildOutfit, shoeLift } from "../src/view/figure/outfit";
import { DESK_CHAIR_CUSHION, DINING_CUSHION, LOUNGE_CUSHION, cushionAboveFloor, foldSeat, soleLocal } from "../src/view/seat-contact";

const MIRA = makeAppearance({
  frame: "feminine", height: 0.48, weight: 0.42, muscle: 0.35, chest: 0.55, waist: 0.42, hips: 0.6,
  topStyle: "croptop", bottomStyle: "jeans", shoeStyle: "sneakers",
});

const SOLES: Appearance[] = [
  MIRA,
  makeAppearance({
    frame: "feminine", height: 0.3, weight: 0.3, muscle: 0.45, chest: 0.4, waist: 0.4, hips: 0.45,
    topStyle: "collar", bottomStyle: "skirt", shoeStyle: "flats",
  }),
  makeAppearance({
    frame: "masculine", height: 0.72, weight: 0.36, muscle: 0.7, shoulders: 0.68, chest: 0.6, waist: 0.42, hips: 0.4,
    topStyle: "tee", bottomStyle: "trousers", shoeStyle: "sneakers",
  }),
];

function bonesFor(plan: ReturnType<typeof planBody>): THREE.Bone[] {
  const bones = BONE_NAMES.map((name) => {
    const bone = new THREE.Bone();
    bone.name = name;
    return bone;
  });
  bones.forEach((bone, index) => {
    const parent = BONE_PARENT[index];
    const at = plan.joints[index];
    if (parent < 0) bone.position.set(at[0], at[1], at[2]);
    else {
      const from = plan.joints[parent];
      bone.position.set(at[0] - from[0], at[1] - from[1], at[2] - from[2]);
      bones[parent].add(bone);
    }
  });
  return bones;
}

describe("sit clip contact", () => {
  it("names a cushion for the lounge, the dining chair, and the desk chair", () => {
    expect(cushionAboveFloor({ id: "ash-sofa", kind: "sofa", label: "Lounge" })).toBe(LOUNGE_CUSHION);
    expect(cushionAboveFloor({ id: "ash-chair", kind: "sofa", label: "Dining chair" })).toBe(DINING_CUSHION);
    expect(cushionAboveFloor({ id: "ash-desk-chair", kind: "sofa", label: "Desk chair" })).toBe(DESK_CHAIR_CUSHION);
  });

  it("puts the clothed seat on each cushion and the sole on the floor", () => {
    const plan = planBody(MIRA, shoeLift(MIRA.shoeStyle));
    const field = buildField(plan.min, plan.max, 0.014, plan.ops);
    const outfit = buildOutfit(MIRA, plan, field);
    const bones = bonesFor(plan);
    bones[0].updateMatrixWorld(true);
    const inverse = bones.map((bone) => bone.matrixWorld.clone().invert());
    const hipY = plan.marks.hipY;
    const v = new THREE.Vector3();
    const m = new THREE.Matrix4();
    const ids = [0, 0, 0, 0];
    const weights = [0, 0, 0, 0];
    const layers = [
      { positions: meshField(field).positions, weigh: undefined as ((x: number, y: number, z: number, b: number[], w: number[]) => void) | undefined },
      ...outfit.garments.map((garment) => ({ positions: garment.surface.positions, weigh: garment.weights })),
    ];
    for (const cushion of [LOUNGE_CUSHION, DINING_CUSHION, DESK_CHAIR_CUSHION]) {
      foldSeat(bones, plan, cushion);
      let low = Infinity;
      for (const layer of layers) {
        const positions = layer.positions;
        for (let i = 0; i < positions.length; i += 3) {
          const x = positions[i], y = positions[i + 1], z = positions[i + 2];
          if (y < hipY - 0.09 || y > hipY + 0.05 || Math.abs(x) > plan.marks.hipHalf + 0.02 || z > 0.04) continue;
          if (layer.weigh) layer.weigh(x, y, z, ids, weights);
          else skinWeights(plan, x, y, z, ids, weights);
          v.set(0, 0, 0);
          for (let k = 0; k < 4; k++) {
            if (weights[k] < 1e-4) continue;
            m.multiplyMatrices(bones[ids[k]].matrixWorld, inverse[ids[k]]);
            v.addScaledVector(new THREE.Vector3(x, y, z).applyMatrix4(m), weights[k]);
          }
          if (v.y < low) low = v.y;
        }
      }
      expect(Math.abs(low * plan.marks.scale - cushion)).toBeLessThan(0.02);
      expect(Math.abs(soleLocal(bones, plan) * plan.marks.scale)).toBeLessThan(0.015);
    }
    for (const look of SOLES) {
      const body = planBody(look, shoeLift(look.shoeStyle));
      const posed = bonesFor(body);
      for (const cushion of [LOUNGE_CUSHION, DINING_CUSHION, DESK_CHAIR_CUSHION]) {
        foldSeat(posed, body, cushion);
        expect(Math.abs(soleLocal(posed, body) * body.marks.scale)).toBeLessThan(0.015);
      }
    }
  });
});
