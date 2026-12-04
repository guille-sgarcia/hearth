import * as THREE from "three";
import { beforeAll, describe, expect, it } from "vitest";
import { makeAppearance, type Appearance } from "../src/sim/appearance";
import { loadHumanAsset } from "../src/view/figure/human";
import { MATTRESS_ABOVE_FLOOR, lieSupport, poseFigure, type Pose } from "../src/view/character";
import { figureFor, inGroup, posedVertices, wrapped } from "./posed-figure";

beforeAll(async () => {
  await loadHumanAsset();
});

function posed(name: string, look: Appearance, pose: Pose) {
  const figure = figureFor(`bed-${name}`, look);
  if (!figure.group.parent) wrapped(figure);
  poseFigure(figure, pose, 0, 0, 0);
  figure.group.parent!.updateMatrixWorld(true);
  return { figure };
}

/** The lowest posed point (in the group's metres) of the skin and cloth the given bones move most. */
function lowestOf(vertices: ReturnType<typeof posedVertices>, figure: ReturnType<typeof posed>["figure"], bones: string[]): THREE.Vector3 {
  let low: THREE.Vector3 | null = null;
  for (const vertex of vertices) {
    if (!bones.includes(vertex.bone)) continue;
    const point = inGroup(figure, vertex.world);
    if (!low || point.y < low.y) low = point;
  }
  return low!;
}

describe("bed contact", () => {
  const people: { name: string; look: Appearance }[] = [
    { name: "mira", look: makeAppearance({ frame: "feminine", height: 0.48, weight: 0.42, hips: 0.6, shoeStyle: "sneakers" }) },
    { name: "jonah", look: makeAppearance({ frame: "masculine", height: 0.72, weight: 0.36, muscle: 0.7, shoulders: 0.68, hips: 0.4, shoeStyle: "sneakers" }) },
    { name: "adele", look: makeAppearance({ frame: "feminine", height: 0.3, weight: 0.3, hips: 0.45, shoeStyle: "flats" }) },
  ];

  for (const pose of ["sleep", "nap"] as const) {
    for (const person of people) {
      it(`${person.name} ${pose} rests hips and feet on one plane`, () => {
        const { figure } = posed(person.name, person.look, pose);
        const support = lieSupport(figure);
        const vertices = posedVertices(figure);
        const seat = lowestOf(vertices, figure, ["hips"]);
        const lowerShoe = lowestOf(vertices, figure, ["footL", "footR"]);
        const footMesh = lowerShoe.y;
        const footZ = lowerShoe.z;
        expect(Math.abs(seat.y - footMesh)).toBeLessThan(0.02);
        expect(Math.abs(support.hipY - support.footY)).toBeLessThan(0.025);
        expect(seat.y - support.hipY).toBeGreaterThan(-0.008);
        expect(seat.y - support.hipY).toBeLessThan(0.025);
        expect(Math.abs(support.footY - footMesh)).toBeLessThan(0.02);
        expect(footZ).toBeGreaterThan(0.1);
        expect(footZ).toBeLessThan(0.75);
        expect(MATTRESS_ABOVE_FLOOR).toBeGreaterThan(0.5);
        expect(MATTRESS_ABOVE_FLOOR).toBeLessThan(0.58);
      }, 120000);
    }
  }
});
