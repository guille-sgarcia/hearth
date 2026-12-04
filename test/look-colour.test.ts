import { describe, expect, it } from "vitest";
import { distance, drawScheme, familyOf, hexToHsl, hslToHex, isNeutral, mix, schemeHues, scoreSwatch, shade } from "../src/sim/look/colour";
import { streamFrom } from "../src/sim/look/rand";
import { isColor } from "../src/sim/look/types";

describe("colour", () => {
  it("converts hex ↔ HSL round trip", () => {
    for (const hex of ["#000000", "#ffffff", "#c8202c", "#3f8a5c", "#2c3e6b", "#f0c94a", "#7a5a9a", "#808080"]) {
      const [h, s, l] = hexToHsl(hex);
      expect(h).toBeGreaterThanOrEqual(0);
      expect(h).toBeLessThan(360);
      expect(hslToHex(h, s, l)).toBe(hex);
    }
    expect(hexToHsl("#ff0000")).toEqual([0, 1, 0.5]);
    expect(hslToHex(120, 1, 0.5)).toBe("#00ff00");
    expect(isColor(hslToHex(NaN, 2, -1))).toBe(true);
  });

  it("names colour families", () => {
    const cases: [string, string][] = [
      ["#c8202c", "red"], ["#ff7a3d", "orange"], ["#f0c94a", "yellow"], ["#3f8a5c", "green"], ["#1fb58f", "teal"],
      ["#2c3e6b", "blue"], ["#4f7fae", "blue"], ["#7a5a9a", "purple"], ["#e86a9a", "pink"], ["#f2a7c0", "pink"],
      ["#5a3a22", "brown"], ["#8a5a3a", "brown"], ["#8a8a8a", "neutral"], ["#1f1d22", "dark"], ["#f4f1ec", "light"],
    ];
    for (const [hex, fam] of cases) expect(familyOf(hex), hex).toBe(fam);
  });

  it("measures distance in OKLab", () => {
    expect(distance("#123456", "#123456")).toBe(0);
    expect(distance("#000000", "#ffffff")).toBeCloseTo(1, 2);
    expect(distance("#c8202c", "#c8302c")).toBeLessThan(distance("#c8202c", "#2c3e6b"));
  });

  it("shades skin: 0.5 keeps the tone, lower is darker, higher is lighter, monotonic", () => {
    const tone = "#cf9468";
    expect(shade(tone, 0.5)).toBe(tone);
    const l = (h: string): number => hexToHsl(h)[2];
    let prev = -1;
    for (let t = 0; t <= 1.0001; t += 0.1) {
      const now = l(shade(tone, t));
      expect(now).toBeGreaterThanOrEqual(prev - 1e-9);
      prev = now;
    }
    expect(l(shade(tone, 0))).toBeLessThan(l(tone));
    expect(l(shade(tone, 1))).toBeGreaterThan(l(tone));
    expect(distance(shade(tone, 0.4), tone)).toBeLessThan(0.05);
  });

  it("mixes in OKLab", () => {
    expect(mix("#000000", "#ffffff", 0)).toBe("#000000");
    expect(mix("#000000", "#ffffff", 1)).toBe("#ffffff");
    expect(isColor(mix("#c8202c", "#2c3e6b", 0.5))).toBe(true);
  });

  it("draws schemes and scores swatches by harmony", () => {
    const next = streamFrom(42).next;
    const seen = new Set<string>();
    for (let i = 0; i < 200; i++) {
      const s = drawScheme(next);
      seen.add(s.harmony);
      expect(s.anchor).toBeGreaterThanOrEqual(0);
      expect(s.anchor).toBeLessThan(360);
      expect(isColor(s.neutral)).toBe(true);
    }
    expect(seen.size).toBe(4);
    const blue = { anchor: 220, harmony: "mono" as const, neutral: "#f4f1ec" };
    expect(scoreSwatch("#2c3e6b", blue)).toBeGreaterThan(scoreSwatch("#c8202c", blue));
    const comp = { anchor: 220, harmony: "complement" as const, neutral: "#f4f1ec" };
    expect(schemeHues(comp)).toEqual([220, 40]);
    expect(scoreSwatch("#ff9a3d", comp)).toBeGreaterThan(scoreSwatch("#3f8a5c", comp));
    // Neutrals always fit fairly well.
    expect(isNeutral("#1f1d22")).toBe(true);
    expect(scoreSwatch("#1f1d22", blue)).toBeGreaterThanOrEqual(0.5);
    for (const h of ["#c8202c", "#1f1d22", "#ffffff"]) {
      const sc = scoreSwatch(h, comp);
      expect(sc).toBeGreaterThan(0);
      expect(sc).toBeLessThanOrEqual(1);
    }
    expect(scoreSwatch("nope", blue)).toBe(0);
  });
});
