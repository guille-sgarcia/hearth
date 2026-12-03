import * as THREE from "three";
import { describe, expect, it } from "vitest";
import { makeAppearance, type Appearance } from "../src/sim/appearance";
import { BONE, BONE_NAMES, BONE_PARENT, planBody } from "../src/view/figure/body";
import { buildFoot } from "../src/view/figure/foot";
import { shoeLift } from "../src/view/figure/outfit";
import { poseFigure, soleAboveOrigin, surfaceY, type Pose } from "../src/view/character";
import type { Figure } from "../src/view/figure/build";

function rigOf(look: Appearance) {
  const plan = planBody(look, shoeLift(look.shoeStyle));
  const group = new THREE.Group();
  group.scale.setScalar(plan.marks.scale);
  const bones = BONE_NAMES.map((name) => {
    const bone = new THREE.Bone();
    bone.name = name;
    return bone;
  });
  bones.forEach((bone, i) => {
    const parent = BONE_PARENT[i];
    const at = plan.joints[i];
    if (parent < 0) bone.position.set(at[0], at[1], at[2]);
    else {
      const from = plan.joints[parent];
      bone.position.set(at[0] - from[0], at[1] - from[1], at[2] - from[2]);
      bones[parent].add(bone);
    }
  });
  group.add(bones[0]);
  const wrapper = new THREE.Group();
  wrapper.add(group);
  for (const side of [1, -1] as const) {
    const bone = side === 1 ? BONE.footL : BONE.footR;
    const joint = plan.joints[bone];
    for (const piece of buildFoot(look, plan, side)) {
      const geometry = new THREE.BufferGeometry();
      geometry.setAttribute("position", new THREE.BufferAttribute(piece.surface.positions.slice(), 3));
      const mesh = new THREE.Mesh(geometry);
      mesh.name = piece.name;
      mesh.position.set(-joint[0], -joint[1], -joint[2]);
      bones[bone].add(mesh);
    }
  }
  return { wrapper, figure: { bones, plan } as unknown as Figure };
}

/** Lowest vertex of either shoe, including the upper, in world space. */
function lowestShoe(wrapper: THREE.Object3D): number {
  wrapper.updateMatrixWorld(true);
  const at = new THREE.Vector3();
  let min = Infinity;
  wrapper.traverse((obj) => {
    const mesh = obj as THREE.Mesh;
    if (!mesh.isMesh) return;
    const pos = mesh.geometry.getAttribute("position") as THREE.BufferAttribute;
    for (let i = 0; i < pos.count; i++) {
      at.fromBufferAttribute(pos, i).applyMatrix4(mesh.matrixWorld);
      if (at.y < min) min = at.y;
    }
  });
  return min;
}

const LOOKS: Record<string, Appearance> = {
  mira: makeAppearance({ frame: "feminine", height: 0.48, weight: 0.42, muscle: 0.35, shoeStyle: "sneakers" }),
  jonah: makeAppearance({ frame: "masculine", height: 0.72, weight: 0.36, muscle: 0.7, shoeStyle: "sneakers" }),
  adele: makeAppearance({ frame: "feminine", height: 0.3, weight: 0.3, shoeStyle: "flats" }),
  ren: makeAppearance({ frame: "masculine", height: 0.5, weight: 0.5, shoeStyle: "boots" }),
  heels: makeAppearance({ frame: "feminine", shoeStyle: "heels" }),
  bare: makeAppearance({ shoeStyle: "barefoot" }),
};

function plant(wrapper: THREE.Group, figure: Figure, surface: number, pose: Pose, phase: number, manner: number) {
  poseFigure(figure, pose, phase, pose === "walk" ? 1 : 0, manner);
  wrapper.position.set(0, surface, 0);
  wrapper.position.y = surface - soleAboveOrigin(wrapper, figure.bones);
}

describe("feet on the surface", () => {
  it("uses the finished floor indoors and the ground outdoors", () => {
    // Mira starts in Ash House. Jonah starts on the sidewalk east of it.
    expect(surfaceY(12.9, 6.45)).toBeCloseTo(0.34, 5);
    expect(surfaceY(24, 1.05)).toBeCloseTo(0, 5);
  });

  it("rests the lower shoe on the floor and on the sidewalk while idle and walking", () => {
    const surfaces = [0.34, 0];
    const samples: [Pose, number][] = [
      ["idle", 0.4],
      ["idle", 2.2],
      ["walk", 0],
      ["walk", 0.6],
      ["walk", 1.1],
      ["walk", 1.7],
      ["walk", 2.4],
      ["walk", 3.1],
      ["talk", 1.2],
      ["work", 0.8],
    ];
    for (const [name, look] of Object.entries(LOOKS)) {
      const { wrapper, figure } = rigOf(look);
      for (const surface of surfaces) {
        for (const [pose, phase] of samples) {
          plant(wrapper, figure, surface, pose, phase, name.length % 4);
          const sole = lowestShoe(wrapper);
          expect(sole, `${name} ${pose} @${phase} on ${surface}`).toBeGreaterThan(surface - 0.0015);
          expect(sole, `${name} ${pose} @${phase} on ${surface}`).toBeLessThan(surface + 0.0015);
        }
      }
    }
  });
});
