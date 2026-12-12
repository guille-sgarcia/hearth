import { describe, expect, it } from "vitest";
import { applyPreset, DEFAULT_GRAPHICS, resolutionScale } from "../src/view/graphics";

describe("picture settings", () => {
  it("caps the pixel ratio unless full resolution is on", () => {
    expect(resolutionScale(false, 2)).toBe(1.5);
    expect(resolutionScale(false, 1)).toBe(1);
    expect(resolutionScale(true, 2)).toBe(2);
    expect(resolutionScale(true, 3)).toBe(3);
    expect(resolutionScale(true, 0)).toBe(1);
  });

  it("turns on full resolution and MSAA with the high quality preset", () => {
    const next = applyPreset(DEFAULT_GRAPHICS, { highQuality: true });
    expect(next).toEqual({ fullResolution: true, antialias: "msaa", highQuality: true, ambientOcclusion: true });
    const eased = applyPreset(next, { highQuality: false, antialias: "fxaa" });
    expect(eased.highQuality).toBe(false);
    expect(eased.fullResolution).toBe(true);
    expect(eased.antialias).toBe("fxaa");
  });
});
