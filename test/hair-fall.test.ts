import * as THREE from "three";
import { beforeAll, describe, expect, it } from "vitest";
import { makeAppearance, type HairStyle } from "../src/sim/appearance";
import { loadHumanAsset } from "../src/view/figure/human";
import { buildFigure } from "../src/view/figure/build";

beforeAll(async () => {
  await loadHumanAsset();
});

describe("long hair down the back", () => {
  // Behind, below the nape, long hair hangs down the back: in profile it never stands off the
  // shoulder blades as a stiff lobe with daylight under it. (Built drifting back all the way down,
  // it stood 12 to 14 cm off the back here; the layers of hair over one another make up a few.)
  for (const hair of ["long", "waves"] as HairStyle[]) {
    it(`${hair} lies within a few centimetres of the back`, () => {
      const figure = buildFigure(makeAppearance({ hair, frame: "feminine", weight: 0.5 }));
      figure.group.updateMatrixWorld(true);
      const head = figure.group.getObjectByName("head-shape")!;
      const inv = head.matrixWorld.clone().invert();
      // The back of the body, in head space.
      const body = figure.group.getObjectByName("body") as THREE.SkinnedMesh;
      const bp = body.geometry.getAttribute("position");
      const backAt = (x: number, y: number): number => {
        let z = 9;
        const v = new THREE.Vector3();
        for (let i = 0; i < bp.count; i += 2) {
          v.fromBufferAttribute(bp, i);
          body.applyBoneTransform(i, v);
          v.applyMatrix4(body.matrixWorld).applyMatrix4(inv);
          if (Math.abs(v.y - y) < 0.02 && Math.abs(v.x - x) < 0.02) z = Math.min(z, v.z);
        }
        return z;
      };
      const locks = figure.group.getObjectByName("hair-locks") as THREE.Mesh;
      const lp = locks.geometry.getAttribute("position");
      for (const y of [-0.15, -0.2]) {
        for (const x of [-0.08, -0.04, 0, 0.04, 0.08]) {
          let z = 9;
          for (let i = 0; i < lp.count; i++) {
            if (Math.abs(lp.getY(i) - y) < 0.02 && Math.abs(lp.getX(i) - x) < 0.02) z = Math.min(z, lp.getZ(i));
          }
          if (z === 9) continue;
          const back = backAt(x, y);
          expect(back, `body behind at ${x}, ${y}`).toBeLessThan(1);
          expect(back - z, `${hair} at ${x}, ${y}`).toBeLessThan(0.095);
        }
      }
      figure.dispose();
    }, 120000);
  }
});
