import type { Appearance } from "../../sim/appearance";
import type { BodyPlan } from "./body";
import type { Surface } from "./field";
import type { MeshInput } from "./person";
import { makeShoe } from "./shoes";

/**
 * Shoes are made round the person's own foot (shoes.ts), one foot at a time; the right is the
 * left's mirror image. They are skinned to the body like its clothes, so the collar and a boot's
 * shaft follow the ankle and the shin. In heels the foot itself is tipped (person.ts): the rear
 * lifts while the toes stay flat on the ground.
 */

type RGB = { r: number; g: number; b: number };

export type FootPiece = {
  name: string;
  surface: Surface;
  color: (x: number, y: number, z: number, out: RGB) => void;
  roughness: number;
  kind: "shoe" | "metal";
  /** Seen from inside as well (an open shoe's lining). */
  twoSided?: boolean;
  /** Whether a point of the left foot's skin lies inside the shoe (it is not drawn). */
  inside?: (x: number, y: number, z: number) => boolean;
};

function hexToLinear(color: string): RGB {
  const n = parseInt(color.slice(1), 16);
  const lin = (v: number): number => {
    const c = v / 255;
    return c <= 0.04045 ? c / 12.92 : Math.pow((c + 0.055) / 1.055, 2.4);
  };
  return { r: lin((n >> 16) & 255), g: lin((n >> 8) & 255), b: lin(n & 255) };
}

// (A live view, so a recoloured shoe carries its darker parts with it.)
const tone = (c: RGB, by: number): RGB => ({ get r() { return c.r * by; }, get g() { return c.g * by; }, get b() { return c.b * by; } });

/** One foot's shoe, in pieces. Positions are in the body's space. */
export function buildFoot(look: Appearance, plan: BodyPlan, s: 1 | -1, skin: MeshInput & { top: number }, shoeColor: RGB = hexToLinear(look.shoes)): FootPiece[] {
  if (look.shoeStyle === "barefoot") return [];
  const m = plan.marks;
  const shoe = makeShoe({
    style: look.shoeStyle,
    bottom: look.bottomStyle,
    s,
    skin,
    ankle: m.ankle,
    knee: m.knee,
    lift: m.lift,
    shoe: shoeColor,
    tone: (by) => tone(shoeColor, by),
    white: hexToLinear("#f3f0ea"),
  });
  return shoe.parts.map((part) => ({ ...part, kind: "shoe" as const, inside: shoe.inside }));
}
