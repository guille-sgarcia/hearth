import * as THREE from "three";
import { beforeAll, describe, expect, it } from "vitest";
import { makeAppearance } from "../src/sim/appearance";
import { BONE } from "../src/view/figure/body";
import { loadHumanAsset } from "../src/view/figure/human";
import { buildFigure } from "../src/view/figure/build";
import { poseFigure, walkRate, WALK_STRIDE_SPEED } from "../src/view/character";

beforeAll(async () => {
  await loadHumanAsset();
});

/**
 * Walks a figure in a straight line at the game's walking speed, the way the game advances its
 * phase, and measures how far the planted foot's ankle moves along the ground while it bears the
 * weight (the lower ankle, while it is within 2 cm of its lowest).
 */
function slide(frame: "feminine" | "masculine", speed: number): { perStep: number; worst: number } {
  const figure = buildFigure(makeAppearance({ frame, hair: "bald", shoeStyle: "barefoot" }));
  const root = new THREE.Group();
  root.add(figure.group);
  const dt = 1 / 120;
  let phase = 0, z = 0;
  const at = new THREE.Vector3();
  const samples: { t: number; l: THREE.Vector3; r: THREE.Vector3 }[] = [];
  for (let i = 0; i < 600; i++) {
    z += speed * dt;
    phase += dt * walkRate(figure, speed);
    root.position.z = z;
    poseFigure(figure, "walk", phase, Math.min(1.4, speed / WALK_STRIDE_SPEED));
    root.updateMatrixWorld(true);
    const l = figure.bones[BONE.footL].getWorldPosition(at).clone();
    const r = figure.bones[BONE.footR].getWorldPosition(at).clone();
    samples.push({ t: i * dt, l, r });
  }
  figure.dispose();
  let low = Infinity;
  for (const s of samples) low = Math.min(low, s.l.y, s.r.y);
  // Each stance: a run of frames where that foot is the lower and near the ground.
  const runs: number[] = [];
  let worst = 0;
  for (const side of ["l", "r"] as const) {
    let start: THREE.Vector3 | null = null;
    let prev: THREE.Vector3 | null = null;
    for (const s of samples.slice(120)) {
      const foot = s[side], other = s[side === "l" ? "r" : "l"];
      const planted = foot.y <= other.y && foot.y < low + 0.02;
      if (planted) {
        if (!start) start = foot;
        if (prev) worst = Math.max(worst, Math.abs(foot.z - prev.z) / dt);
        prev = foot;
      } else if (start && prev) {
        runs.push(Math.abs(prev.z - start.z));
        start = prev = null;
      }
    }
  }
  return { perStep: runs.reduce((a, b) => a + b, 0) / Math.max(1, runs.length), worst };
}

describe("walk", () => {
  it("keeps the planted foot nearly still on the ground at the game's walking speed", () => {
    for (const frame of ["feminine", "masculine"] as const) {
      const { perStep, worst } = slide(frame, 1.65);
      console.log(`walk ${frame}: planted ankle moves ${(perStep * 100).toFixed(1)} cm per step, fastest ${worst.toFixed(2)} m/s`);
      // (About 8 cm a step before the phase was paced by the leg.)
      expect(perStep).toBeLessThan(0.025);
    }
  }, 120000);
});
