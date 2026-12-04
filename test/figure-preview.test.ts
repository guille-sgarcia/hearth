import type * as THREE from "three";
import { beforeAll, describe, expect, it } from "vitest";
import { makeAppearance } from "../src/sim/appearance";
import { buildFigure } from "../src/view/figure/build";
import { loadHumanAsset } from "../src/view/figure/human";
import { previewShape, previewing } from "../src/view/figure/preview";
import { BODY_REGIONS, FACE_REGIONS, regionOfHit, regionOfVertex, regionVertices } from "../src/view/figure/regions";

beforeAll(async () => {
  await loadHumanAsset();
});

describe("shape preview and regions", () => {
  it("finds every body and face region on the skin, symmetric and in the right place", () => {
    const figure = buildFigure(makeAppearance({ hair: "buzz", topStyle: "tank", bottomStyle: "shorts", shoeStyle: "barefoot" }));
    const body = figure.group.getObjectByName("body") as THREE.SkinnedMesh;
    const P = body.geometry.getAttribute("position");
    for (const region of [...BODY_REGIONS, ...FACE_REGIONS]) expect(regionVertices(figure, region).length, region).toBeGreaterThan(0);
    const meanY = (region: (typeof BODY_REGIONS)[number] | (typeof FACE_REGIONS)[number]) => {
      const list = regionVertices(figure, region);
      let y = 0;
      for (const r of list) y += P.getY(r) / list.length;
      return y;
    };
    // Head over chest over belly over thigh over calf over foot; brow over eye over nose over mouth over chin.
    const order = ["forehead", "brow", "eye", "nose", "mouth", "chin", "neck", "chest", "belly", "thigh", "calf", "foot"] as const;
    for (let i = 1; i < order.length; i++) expect(meanY(order[i - 1]), `${order[i - 1]} above ${order[i]}`).toBeGreaterThan(meanY(order[i]));
    // Both arms are one region.
    let left = 0, right = 0;
    for (const r of regionVertices(figure, "upperArm")) (P.getX(r) > 0 ? left++ : right++);
    expect(left).toBeGreaterThan(50);
    expect(right).toBeGreaterThan(50);
    // A hit on the skin names the vertex's region.
    const r = regionVertices(figure, "calf")[10];
    expect(regionOfHit(figure, { object: body, face: { a: r, b: r, c: r, normal: null as never, materialIndex: 0 }, distance: 1, point: null as never })).toBe("calf");
    expect(regionOfVertex(figure, r)).toBe("calf");
    figure.dispose();
  });

  it("morphs the skin alone to a new shape and puts it back exactly", () => {
    const look = makeAppearance({ topStyle: "tank", bottomStyle: "shorts", shoeStyle: "barefoot" });
    const figure = buildFigure(look);
    const body = figure.group.getObjectByName("body") as THREE.SkinnedMesh;
    const P = body.geometry.getAttribute("position");
    const before = Float32Array.from(P.array as Float32Array);
    const arm = regionVertices(figure, "upperArm");
    const reach = () => {
      let sum = 0;
      for (const r of arm) sum += Math.abs(P.getX(r)) + Math.abs(P.getZ(r));
      return sum / arm.length;
    };
    const lean = reach();
    const t0 = performance.now();
    expect(previewShape(figure, { ...look, upperArmFat: 1, upperArmMuscle: 1 })).toBe(true);
    const took = performance.now() - t0;
    expect(previewing(figure)).toBe(true);
    expect(reach()).toBeGreaterThan(lean + 0.004);
    // (Only the skin moves: well under a full build.)
    expect(took).toBeLessThan(1500);
    previewShape(figure, null);
    expect(previewing(figure)).toBe(false);
    expect(Array.from(P.array as Float32Array)).toEqual(Array.from(before));
    figure.dispose();
  }, 60000);
});
