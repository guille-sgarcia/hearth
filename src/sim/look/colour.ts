/**
 * Colour maths for swatches, the picker and the randomizer. Pure and node-safe.
 *
 * Conventions: HSL is [hue 0..360, saturation 0..1, lightness 0..1]. `distance` is the
 * Euclidean distance in OKLab (about 0 for equal colours, about 1 for black against white).
 */
import type { ColourFamily, Hex } from "./types";
import { isColor } from "./types";

const clamp = (v: number, lo: number, hi: number): number => Math.min(hi, Math.max(lo, v));

/** "#rrggbb" → [r, g, b] in 0..1. Bad input reads as mid grey. */
export function hexToRgb(h: Hex): [number, number, number] {
  if (!isColor(h)) return [0.5, 0.5, 0.5];
  const n = parseInt(h.slice(1), 16);
  return [((n >> 16) & 255) / 255, ((n >> 8) & 255) / 255, (n & 255) / 255];
}

export function rgbToHex(r: number, g: number, b: number): Hex {
  const to = (v: number): string => Math.round(clamp(Number.isFinite(v) ? v : 0, 0, 1) * 255).toString(16).padStart(2, "0");
  return `#${to(r)}${to(g)}${to(b)}`;
}

export function hexToHsl(h: Hex): [number, number, number] {
  const [r, g, b] = hexToRgb(h);
  const max = Math.max(r, g, b);
  const min = Math.min(r, g, b);
  const l = (max + min) / 2;
  const d = max - min;
  if (d === 0) return [0, 0, l];
  const s = d / (1 - Math.abs(2 * l - 1));
  let hue: number;
  if (max === r) hue = ((g - b) / d) % 6;
  else if (max === g) hue = (b - r) / d + 2;
  else hue = (r - g) / d + 4;
  hue *= 60;
  if (hue < 0) hue += 360;
  return [hue, clamp(s, 0, 1), l];
}

export function hslToHex(h: number, s: number, l: number): Hex {
  const hue = (((Number.isFinite(h) ? h : 0) % 360) + 360) % 360;
  const sat = clamp(Number.isFinite(s) ? s : 0, 0, 1);
  const lig = clamp(Number.isFinite(l) ? l : 0, 0, 1);
  const c = (1 - Math.abs(2 * lig - 1)) * sat;
  const x = c * (1 - Math.abs(((hue / 60) % 2) - 1));
  const m = lig - c / 2;
  let rgb: [number, number, number];
  if (hue < 60) rgb = [c, x, 0];
  else if (hue < 120) rgb = [x, c, 0];
  else if (hue < 180) rgb = [0, c, x];
  else if (hue < 240) rgb = [0, x, c];
  else if (hue < 300) rgb = [x, 0, c];
  else rgb = [c, 0, x];
  return rgbToHex(rgb[0] + m, rgb[1] + m, rgb[2] + m);
}

// ── OKLab ───────────────────────────────────────────────────────────────────

const toLinear = (v: number): number => (v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4);
const fromLinear = (v: number): number => (v <= 0.0031308 ? v * 12.92 : 1.055 * v ** (1 / 2.4) - 0.055);

export function hexToOklab(h: Hex): [number, number, number] {
  const [r, g, b] = hexToRgb(h).map(toLinear) as [number, number, number];
  const l = Math.cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
  const m = Math.cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
  const s = Math.cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
  return [
    0.2104542553 * l + 0.793617785 * m - 0.0040720468 * s,
    1.9779984951 * l - 2.428592205 * m + 0.4505937099 * s,
    0.0259040371 * l + 0.7827717662 * m - 0.808675766 * s,
  ];
}

export function oklabToHex(L: number, a: number, b: number): Hex {
  const l = (L + 0.3963377774 * a + 0.2158037573 * b) ** 3;
  const m = (L - 0.1055613458 * a - 0.0638541728 * b) ** 3;
  const s = (L - 0.0894841775 * a - 1.291485548 * b) ** 3;
  const r = 4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s;
  const g = -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s;
  const bb = -0.0041960863 * l - 0.7034186147 * m + 1.707614701 * s;
  return rgbToHex(fromLinear(clamp(r, 0, 1)), fromLinear(clamp(g, 0, 1)), fromLinear(clamp(bb, 0, 1)));
}

/** OKLab ΔE. */
export function distance(a: Hex, b: Hex): number {
  const p = hexToOklab(a);
  const q = hexToOklab(b);
  return Math.hypot(p[0] - q[0], p[1] - q[1], p[2] - q[2]);
}

/** Mix two colours in OKLab (t = 0 → a, 1 → b). */
export function mix(a: Hex, b: Hex, t: number): Hex {
  const p = hexToOklab(a);
  const q = hexToOklab(b);
  const k = clamp(t, 0, 1);
  return oklabToHex(p[0] + (q[0] - p[0]) * k, p[1] + (q[1] - p[1]) * k, p[2] + (q[2] - p[2]) * k);
}

// ── families ────────────────────────────────────────────────────────────────

/** The colour family a filter chip groups a colour under. */
export function familyOf(h: Hex): ColourFamily {
  const [hue, s, l] = hexToHsl(h);
  if (l < 0.16) return "dark";
  if (l > 0.9) return "light";
  if (s < 0.14 || (s < 0.22 && (l < 0.3 || l > 0.8))) {
    if (l < 0.25) return "dark";
    if (l > 0.82) return "light";
    return "neutral";
  }
  // Browns and tans: warm hues that are dark or muted.
  if (hue >= 12 && hue < 50 && (l < 0.42 || (s < 0.5 && l < 0.72))) return "brown";
  if (hue < 12 || hue >= 345) return l > 0.72 ? "pink" : "red";
  if (hue < 40) return "orange";
  if (hue < 68) return "yellow";
  if (hue < 160) return "green";
  if (hue < 195) return "teal";
  if (hue < 255) return "blue";
  if (hue < 290) return "purple";
  return "pink";
}

/** Skin fine slider: t = 0.5 keeps the tone, lower darkens, higher lightens (OKLab lightness ±0.12). */
export function shade(h: Hex, t: number): Hex {
  const k = clamp(Number.isFinite(t) ? t : 0.5, 0, 1);
  if (Math.abs(k - 0.5) < 1e-6) return isColor(h) ? h.toLowerCase() : rgbToHex(0.5, 0.5, 0.5);
  const [L, a, b] = hexToOklab(h);
  const dL = (k - 0.5) * 0.24;
  const chroma = 1 - Math.abs(k - 0.5) * 0.2;
  return oklabToHex(clamp(L + dL, 0, 1), a * chroma, b * chroma);
}

// ── schemes ─────────────────────────────────────────────────────────────────

export type Scheme = { anchor: number; harmony: "mono" | "analogous" | "complement" | "neutral-pop"; neutral: Hex };

const SCHEME_NEUTRALS: readonly Hex[] = ["#f4f1ec", "#1f1d22", "#8a7a66", "#d9cdb8", "#4a5a7a", "#7f8e9c"];

/** One colour scheme per outfit: an anchor hue, a harmony and a neutral to ground it. */
export function drawScheme(next: () => number): Scheme {
  const anchor = Math.floor(next() * 360) % 360;
  const roll = next();
  const harmony: Scheme["harmony"] = roll < 0.25 ? "mono" : roll < 0.55 ? "analogous" : roll < 0.75 ? "complement" : "neutral-pop";
  const neutral = SCHEME_NEUTRALS[Math.floor(next() * SCHEME_NEUTRALS.length) % SCHEME_NEUTRALS.length];
  return { anchor, harmony, neutral };
}

function hueGap(a: number, b: number): number {
  const d = Math.abs(a - b) % 360;
  return d > 180 ? 360 - d : d;
}

/** The hues a scheme welcomes. */
export function schemeHues(s: Scheme): number[] {
  switch (s.harmony) {
    case "mono": return [s.anchor];
    case "analogous": return [s.anchor - 30, s.anchor, s.anchor + 30].map((h) => (h + 360) % 360);
    case "complement": return [s.anchor, (s.anchor + 180) % 360];
    case "neutral-pop": return [s.anchor];
  }
}

/** Is the colour a quiet neutral (greys, creams, near-black, muted browns)? */
export function isNeutral(h: Hex): boolean {
  const f = familyOf(h);
  if (f === "neutral" || f === "dark" || f === "light") return true;
  const [, s] = hexToHsl(h);
  return f === "brown" && s < 0.35;
}

/** How well a swatch fits a scheme, 0..1. Neutrals always fit fairly well; hues fit by closeness. */
export function scoreSwatch(h: Hex, s: Scheme): number {
  if (!isColor(h)) return 0;
  const near = Math.max(0, 1 - distance(h, s.neutral) * 3);
  if (isNeutral(h)) return Math.max(s.harmony === "neutral-pop" ? 0.8 : 0.55, near);
  const [hue] = hexToHsl(h);
  const gap = Math.min(...schemeHues(s).map((x) => hueGap(hue, x)));
  const fit = Math.max(0, 1 - gap / 45);
  return Math.max(0.03, s.harmony === "neutral-pop" ? fit * 0.7 : fit);
}
