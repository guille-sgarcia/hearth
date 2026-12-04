import { beforeAll, describe, expect, it } from "vitest";
import { makeAppearance } from "../src/sim/appearance";
import { buildFigure } from "../src/view/figure/build";
import { loadHumanAsset } from "../src/view/figure/human";
import { hairInBounds } from "../src/creator/stage/stage";

beforeAll(async () => {
  await loadHumanAsset();
});

describe("creator stage hair bounds", () => {
  it("long hair on the extremes of height and weight stays by the body", () => {
    for (const shape of [{ weight: 1, muscle: 0, height: 1 }, { weight: 0, muscle: 0, height: 0 }, { weight: 0.5, muscle: 1, height: 0.5 }]) {
      const figure = buildFigure(makeAppearance({ hair: "long", ...shape }));
      expect(hairInBounds(figure), JSON.stringify(shape)).toBe(true);
      // A pole of hair through the floor is caught.
      const hair = figure.group.getObjectByName("hair");
      if (hair) {
        hair.position.y -= 3;
        expect(hairInBounds(figure)).toBe(false);
        hair.position.y += 3;
      }
      figure.dispose();
    }
  });
});
