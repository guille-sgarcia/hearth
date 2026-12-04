import * as THREE from "three";
import { beforeAll, describe, expect, it } from "vitest";
import { makeAppearance, type Appearance } from "../src/sim/appearance";
import { loadHumanAsset } from "../src/view/figure/human";
import { poseFigure, soleAboveOrigin, surfaceY, type Pose } from "../src/view/character";
import type { Figure } from "../src/view/figure/build";
import { figureFor, posedVertices, wrapped } from "./posed-figure";

beforeAll(async () => {
  await loadHumanAsset();
});

function rigOf(name: string, look: Appearance) {
  const figure = figureFor(`grounding-${name}`, look);
  return { wrapper: wrapped(figure), figure };
}

/** Lowest vertex of either foot (the shoe, or the bare foot), including the upper, in world space. */
function lowestShoe(figure: Figure): number {
  let min = Infinity;
  for (const vertex of posedVertices(figure)) {
    if (vertex.bone !== "footL" && vertex.bone !== "footR") continue;
    if (vertex.world.y < min) min = vertex.world.y;
  }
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
  wrapper.position.y = surface - soleAboveOrigin(wrapper, figure);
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
      const { wrapper, figure } = rigOf(name, look);
      for (const surface of surfaces) {
        for (const [pose, phase] of samples) {
          plant(wrapper, figure, surface, pose, phase, name.length % 4);
          const sole = lowestShoe(figure);
          expect(sole, `${name} ${pose} @${phase} on ${surface}`).toBeGreaterThan(surface - 0.0015);
          expect(sole, `${name} ${pose} @${phase} on ${surface}`).toBeLessThan(surface + 0.0015);
        }
      }
    }
  }, 600000);
});
