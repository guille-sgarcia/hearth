import { describe, expect, it } from "vitest";
import { BODY_SLIDERS, FACE_SLIDERS, MAKEUP_SLIDERS, type Appearance } from "../src/sim/appearance";
import { V1_KEYS, RENDER_KEYS } from "../src/sim/look/render";
import { KEY_STAGE } from "../src/sim/look/stages";
import { CLOTH_COLOURS, CUT, NOT_HAIR, NOT_SHAPE } from "../src/view/figure/build";

/** The hand-written lists build.ts used before they were derived from KEY_STAGE (at 53a7c6a). */
const HAND = {
  NOT_SHAPE: [
    "blush", "lipTint", "liner", "freckles", "print", "belt", "necklace", "earrings", "skin", "eye", "lipColor",
    "hair", "hairColor", "topStyle", "top", "topAccent", "bottomStyle", "bottom", "shoeStyle", "shoes", "height",
  ],
  CUT: ["topStyle", "bottomStyle", "shoeStyle", "print", "belt"],
  NOT_HAIR: [
    ...BODY_SLIDERS, ...MAKEUP_SLIDERS, ...FACE_SLIDERS, "eye", "lipColor", "top", "topAccent", "print", "belt", "necklace",
    "bottomStyle", "bottom", "shoeStyle", "shoes",
  ],
  CLOTH_COLOURS: ["top", "topAccent", "bottom", "shoes"],
};

const v1 = new Set<string>(V1_KEYS);
const onV1 = (keys: Iterable<string>): string[] => [...keys].filter((key) => v1.has(key)).sort();

describe("figure deny-lists derived from KEY_STAGE", () => {
  it("match today's hand lists on every v1 key", () => {
    expect(onV1(NOT_SHAPE)).toEqual([...HAND.NOT_SHAPE].sort());
    expect(onV1(CUT)).toEqual([...HAND.CUT].sort());
    expect(onV1(NOT_HAIR)).toEqual([...HAND.NOT_HAIR].sort());
    expect(onV1(CLOTH_COLOURS)).toEqual([...HAND.CLOTH_COLOURS].sort());
  });

  it("classify every v1 key the same way, key by key", () => {
    for (const key of V1_KEYS as readonly (keyof Appearance)[]) {
      expect(NOT_SHAPE.has(key), key).toBe(HAND.NOT_SHAPE.includes(key));
      expect(NOT_HAIR.has(key), key).toBe((HAND.NOT_HAIR as string[]).includes(key));
    }
  });

  it("put every new shape key in the shape key and none of the paint or jewellery", () => {
    for (const key of RENDER_KEYS) {
      const stage = KEY_STAGE[key];
      if (stage === "shape" || stage === "head") expect(NOT_SHAPE.has(key) && key !== "height", key).toBe(false);
      if (stage === "jewel" || stage === "facePaint" || stage === "colour") expect(NOT_SHAPE.has(key), key).toBe(true);
    }
  });
});
