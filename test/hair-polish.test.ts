import * as THREE from "three";
import { beforeAll, describe, expect, it } from "vitest";
import { makeAppearance } from "../src/sim/appearance";
import { BONE } from "../src/view/figure/body";
import { loadHumanAsset } from "../src/view/figure/human";
import { buildFigure, type Figure } from "../src/view/figure/build";
import { RIG_LINKS, type HairRig } from "../src/view/figure/hairrig";
import { poseFigure, swingFigure } from "../src/view/character";

beforeAll(async () => {
  await loadHumanAsset();
});

const L = RIG_LINKS;

function settle(figure: Figure, frames = 90): void {
  for (let i = 0; i < frames; i++) swingFigure(figure, figure.group, figure.group.rotation.y, 1 / 60);
}

/** How far `p` (head space) lies inside capsule `c` of the rig's proxies (negative: outside), head units. */
function depth(rig: HairRig, p: THREE.Vector3, c: number): number {
  const a = rig.uniforms.caps[c * 2], b = rig.uniforms.caps[c * 2 + 1];
  if (b.w < 0.5) return -1;
  const seg = new THREE.Line3(new THREE.Vector3(a.x, a.y, a.z), new THREE.Vector3(b.x, b.y, b.z));
  return a.w - seg.closestPointToPoint(p, true, new THREE.Vector3()).distanceTo(p);
}

describe("hair polish", () => {
  it("keeps the solid hair of a short cut on the head on a heavy, muscular body: no shards out beside the neck", () => {
    for (const hair of ["buzz", "crop", "sidepart"] as const) {
      for (const [weight, muscle] of [[1, 1], [1, 0.8]]) {
        const figure = buildFigure(makeAppearance({ frame: "masculine", hair, weight, muscle }));
        const pos = (figure.group.getObjectByName("hair") as THREE.Mesh).geometry.getAttribute("position");
        let far = 0;
        // (Head space: the middle of the skull is about 0.115 up and 1.4 cm back.)
        for (let i = 0; i < pos.count; i++) far = Math.max(far, Math.hypot(pos.getX(i), pos.getY(i) - 0.115, pos.getZ(i) + 0.014));
        expect(far, `${hair} weight ${weight} muscle ${muscle}`).toBeLessThan(0.11);
        figure.dispose();
      }
    }
  }, 300000);

  it("napping on the side, lets long hair fall off the head onto the mattress, never through the body or up over the shoulder", () => {
    for (const [hair, frame] of [["long", "feminine"], ["waves", "feminine"], ["waves", "masculine"]] as const) {
      const figure = buildFigure(makeAppearance({ hair, frame, weight: 0.5 }));
      const rig = figure.swing.hair as HairRig;
      poseFigure(figure, "nap", 0, 0, 0);
      figure.group.position.y = 0.6;
      settle(figure, 150);
      figure.group.updateMatrixWorld(true);
      const head = figure.group.getObjectByName("head-shape")!;
      const shoulders = [BONE.armL, BONE.armR].map((b) => figure.bones[b].getWorldPosition(new THREE.Vector3()).y);
      const upper = Math.max(...shoulders);
      rig.spec.chains.forEach((_, k) => {
        if (rig.spec.front[k]) return;
        for (let j = 2; j <= L; j++) {
          const p = rig.uniforms.joints[k * (L + 1) + j];
          // (Proxies 0 to 5 are the body's: neck, shoulders, chest, arms; the rest are the head's own.)
          for (let c = 0; c < 6; c++) expect(depth(rig, p, c), `${hair} ${frame}: chain ${k} joint ${j} in capsule ${c}`).toBeLessThan(0.02);
          const w = p.clone().applyMatrix4(head.matrixWorld);
          expect(w.y - upper, `${hair} ${frame}: chain ${k} joint ${j} above the upper shoulder`).toBeLessThan(0.01);
        }
      });
      figure.dispose();
    }
  }, 240000);
});
