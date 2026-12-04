import { describe, expect, it } from "vitest";
import { iconSvg, silhouetteSvg } from "../src/creator/icons";
import { CATALOGUE } from "../src/sim/look/catalogue";
import { BODY_PRESETS } from "../src/sim/look/presets/body";
import type { IconSpec } from "../src/sim/look/types";

function check(svgText: string, what: string): void {
  expect(svgText.startsWith("<svg "), what).toBe(true);
  expect(svgText.endsWith("</svg>"), what).toBe(true);
  expect(svgText, what).toMatch(/viewBox="0 0 64 64"/);
  expect(svgText, what).not.toMatch(/NaN|undefined|Infinity/);
  // No external references: no links, no images, no url(), no scripts.
  expect(svgText, what).not.toMatch(/href|<image|url\(|<script|on[a-z]+=|@import/i);
  // Balanced tags.
  const opens = (svgText.match(/<[a-z][^>]*[^/]>/g) ?? []).length;
  const closes = (svgText.match(/<\/[a-z]+>/g) ?? []).length;
  expect(opens, what).toBe(closes);
  // Every colour is a plain hex or none.
  for (const m of svgText.matchAll(/(?:fill|stroke)="([^"]*)"/g)) expect(m[1], what).toMatch(/^(#[0-9a-f]{6}|none)$/);
}

const GARMENTS = ["tee", "tank", "knit", "crop", "open", "shirt", "hood", "dress", "trousers", "jeans", "leggings", "shorts",
  "skirt", "mini", "shoe", "boot", "heel", "flat", "bare", "sock", "tights"] as const;

describe("icons", () => {
  it("draws every catalogue item's icon as a valid self-contained SVG", () => {
    for (const item of CATALOGUE.items) {
      check(iconSvg(item.icon, item.channels.map((c) => c.default)), item.id);
    }
  });

  it("draws every IconSpec kind and garment shape, with odd parameters and colours", () => {
    const specs: IconSpec[] = [
      ...GARMENTS.map((shape) => ({ kind: "garment" as const, shape })),
      ...GARMENTS.map((shape) => ({ kind: "garment" as const, shape, sleeve: NaN, length: 7 })),
      { kind: "hair", style: "unknown-style" },
      { kind: "glyph", glyph: "no-such-glyph" },
      { kind: "thumb", file: "http://example.com/x.png" },
    ];
    for (const spec of specs) {
      check(iconSvg(spec, []), JSON.stringify(spec));
      check(iconSvg(spec, ["javascript:alert(1)", "#12345g\"/><script>", "#ABCDEF"]), JSON.stringify(spec));
    }
  });

  it("uses the colours it is given", () => {
    const svgText = iconSvg({ kind: "garment", shape: "tee" }, ["#123456", "#abcdef"]);
    expect(svgText).toContain("#123456");
    expect(svgText).toContain("#abcdef");
    expect(iconSvg({ kind: "hair", style: "bob" }, ["#c9416b"])).toContain("#c9416b");
  });

  it("draws silhouettes that respond to the patch", () => {
    for (const p of BODY_PRESETS) check(silhouetteSvg(p.patch, p.frames?.[0] ?? "feminine"), p.id);
    check(silhouetteSvg({}, "masculine"), "empty");
    check(silhouetteSvg({ weight: NaN, height: 5 }, "feminine"), "junk");
    expect(silhouetteSvg({ weight: 0.1 }, "feminine")).not.toBe(silhouetteSvg({ weight: 0.9 }, "feminine"));
    expect(silhouetteSvg({}, "feminine")).not.toBe(silhouetteSvg({}, "masculine"));
  });
});
