/**
 * What a person looks like. Every shape value is a slider from 0 to 1 with
 * 0.5 as the plain middle, so two people can differ by any amount.
 */

export type Frame = "feminine" | "masculine";

export const HAIR_STYLES = ["long", "waves", "bob", "pony", "tie", "curls", "crop", "sidepart", "buzz", "bald"] as const;
export type HairStyle = (typeof HAIR_STYLES)[number];

export const TOP_STYLES = ["tee", "tank", "sweater", "croptop", "cardigan", "collar", "hoodie", "dress"] as const;
export type TopStyle = (typeof TOP_STYLES)[number];

export const BOTTOM_STYLES = ["jeans", "trousers", "leggings", "shorts", "mini", "skirt"] as const;
export type BottomStyle = (typeof BOTTOM_STYLES)[number];

export const SHOE_STYLES = ["sneakers", "flats", "heels", "boots", "barefoot"] as const;
export type ShoeStyle = (typeof SHOE_STYLES)[number];

export const PRINTS = ["none", "stripes", "dots", "heart", "star"] as const;
export type Print = (typeof PRINTS)[number];

export const BELTS = ["none", "brown", "black", "white", "pink"] as const;
export type Belt = (typeof BELTS)[number];

export const NECKLACES = ["none", "chain", "pendant", "pearls"] as const;
export type Necklace = (typeof NECKLACES)[number];

export const EARRINGS = ["none", "studs", "hoops"] as const;
export type Earrings = (typeof EARRINGS)[number];

export const BODY_SLIDERS = ["height", "weight", "muscle", "shoulders", "chest", "waist", "hips", "legs"] as const;
export const FACE_SLIDERS = [
  "headSize",
  "jaw",
  "chin",
  "cheeks",
  "eyeSize",
  "eyeSpacing",
  "eyeTilt",
  "browWeight",
  "browArch",
  "noseSize",
  "noseWidth",
  "lips",
  "mouthWidth",
  "smile",
  "ears",
] as const;
export const MAKEUP_SLIDERS = ["blush", "lipTint", "liner", "freckles"] as const;

export type BodySlider = (typeof BODY_SLIDERS)[number];
export type FaceSlider = (typeof FACE_SLIDERS)[number];
export type MakeupSlider = (typeof MAKEUP_SLIDERS)[number];
export type Slider = BodySlider | FaceSlider | MakeupSlider;

export type Appearance = { [K in Slider]: number } & {
  frame: Frame;
  skin: string;
  eye: string;
  lipColor: string;
  hair: HairStyle;
  hairColor: string;
  topStyle: TopStyle;
  /** Colour of the top. */
  top: string;
  /** Second colour on the top: an inner layer, trim, or stripe. */
  topAccent: string;
  /** A pattern or emblem on the top, drawn in the second colour. */
  print: Print;
  belt: Belt;
  necklace: Necklace;
  earrings: Earrings;
  bottomStyle: BottomStyle;
  /** Colour of the bottom. */
  bottom: string;
  shoeStyle: ShoeStyle;
  /** Colour of the shoes. */
  shoes: string;
};

export const SLIDERS: readonly Slider[] = [...BODY_SLIDERS, ...FACE_SLIDERS, ...MAKEUP_SLIDERS];

export const SLIDER_LABELS: Record<Slider, string> = {
  height: "Height",
  weight: "Weight",
  muscle: "Muscle",
  shoulders: "Shoulders",
  chest: "Chest",
  waist: "Waist",
  hips: "Hips",
  legs: "Leg length",
  headSize: "Head size",
  jaw: "Jaw width",
  chin: "Chin",
  cheeks: "Cheeks",
  eyeSize: "Eye size",
  eyeSpacing: "Eye spacing",
  eyeTilt: "Eye tilt",
  browWeight: "Brow weight",
  browArch: "Brow arch",
  noseSize: "Nose length",
  noseWidth: "Nose width",
  lips: "Lip fullness",
  mouthWidth: "Mouth width",
  smile: "Smile",
  ears: "Ears",
  blush: "Blush",
  lipTint: "Lip colour",
  liner: "Eyeliner",
  freckles: "Freckles",
};

export const SKIN_TONES = ["#f6d7c3", "#efc4a4", "#e2ab85", "#cf9468", "#b57a4f", "#94603c", "#6f432b", "#4a2c1e"] as const;
export const HAIR_COLORS = ["#17120f", "#3a2619", "#5a3a22", "#8a5a2e", "#b5522a", "#d9a860", "#efe0b4", "#8c8c92", "#c9416b", "#3f6fb0"] as const;
export const EYE_COLORS = ["#4a2c17", "#6b4a26", "#5d7a3c", "#3f7f6a", "#4f7fae", "#7f8e9c", "#2a2420"] as const;
export const LIP_COLORS = ["#b8615c", "#c9425a", "#a8323a", "#d98a7e", "#8a3d52", "#e06a8c"] as const;
export const CLOTH_COLORS = [
  "#f4f1ec", "#1f1d22", "#c8202c", "#f2a7c0", "#e86a9a", "#f0c94a", "#3f8a5c", "#2f6f8f",
  "#2c3e6b", "#4a5a7a", "#7a5a9a", "#b0623a", "#8a7a66", "#d9cdb8",
] as const;

export const DEFAULT_APPEARANCE: Appearance = {
  frame: "feminine",
  height: 0.5,
  weight: 0.4,
  muscle: 0.4,
  shoulders: 0.5,
  chest: 0.5,
  waist: 0.5,
  hips: 0.5,
  legs: 0.5,
  headSize: 0.5,
  jaw: 0.5,
  chin: 0.5,
  cheeks: 0.5,
  eyeSize: 0.5,
  eyeSpacing: 0.5,
  eyeTilt: 0.5,
  browWeight: 0.5,
  browArch: 0.5,
  noseSize: 0.5,
  noseWidth: 0.5,
  lips: 0.5,
  mouthWidth: 0.5,
  smile: 0.5,
  ears: 0.5,
  blush: 0.45,
  lipTint: 0.4,
  liner: 0.4,
  freckles: 0,
  skin: "#e2ab85",
  eye: "#6b4a26",
  lipColor: "#c2525a",
  hair: "long",
  hairColor: "#3a2619",
  topStyle: "tee",
  top: "#f4f1ec",
  topAccent: "#f4f1ec",
  print: "none",
  belt: "none",
  necklace: "none",
  earrings: "none",
  bottomStyle: "jeans",
  bottom: "#4a5a7a",
  shoeStyle: "sneakers",
  shoes: "#f4f1ec",
};

export function makeAppearance(patch: Partial<Appearance> = {}): Appearance {
  return { ...DEFAULT_APPEARANCE, ...patch };
}

function clamp01(value: number): number {
  return Math.min(1, Math.max(0, value));
}

function isColor(value: unknown): value is string {
  return typeof value === "string" && /^#[0-9a-fA-F]{6}$/.test(value);
}

function pick<T extends string>(value: unknown, options: readonly T[], fallback: T): T {
  return typeof value === "string" && (options as readonly string[]).includes(value) ? (value as T) : fallback;
}

const THIRDS: Record<string, number> = {
  short: 0.2, lean: 0.2, soft: 0.2, narrow: 0.2, flat: 0.2, small: 0.25, button: 0.25, slight: 0.3,
  average: 0.5, fit: 0.5, round: 0.5, straight: 0.5, steady: 0.5,
  tall: 0.8, heavy: 0.8, muscular: 0.85, wide: 0.8, full: 0.8, strong: 0.8, broad: 0.7,
};

function level(value: unknown, fallback: number): number {
  if (typeof value === "number" && Number.isFinite(value)) return clamp01(value);
  if (typeof value === "string" && value in THIRDS) return THIRDS[value];
  return fallback;
}

/**
 * Read a look from a save. Saves from before the sliders used words such as
 * "tall" or "narrow" and one garment name; those are carried across.
 */
export function normalizeAppearance(raw: unknown): Appearance {
  const src = (raw && typeof raw === "object" ? raw : {}) as Record<string, unknown>;
  const base = DEFAULT_APPEARANCE;
  const out = { ...base };
  for (const key of SLIDERS) out[key] = level(src[key], base[key]);

  // Words the old look used under other names.
  if (src.weight === undefined && src.fat !== undefined) out.weight = level(src.fat, base.weight);
  if (src.eyeSize === undefined && src.eyes !== undefined) out.eyeSize = level(src.eyes, base.eyeSize);
  if (src.noseSize === undefined && src.nose !== undefined) out.noseSize = level(src.nose, base.noseSize);
  if (src.lips === undefined && src.mouth !== undefined) out.lips = level(src.mouth, base.lips);
  if (src.jaw === undefined && typeof src.face === "string") out.jaw = src.face === "angular" ? 0.3 : src.face === "round" ? 0.75 : 0.5;

  out.frame = pick(src.frame ?? (src.sex === "male" ? "masculine" : src.sex === "female" ? "feminine" : undefined), ["feminine", "masculine"] as const, base.frame);
  out.hair = pick(src.hair, HAIR_STYLES, base.hair);
  out.topStyle = pick(src.topStyle ?? oldTop(src.clothes), TOP_STYLES, base.topStyle);
  out.bottomStyle = pick(src.bottomStyle, BOTTOM_STYLES, base.bottomStyle);
  out.shoeStyle = pick(src.shoeStyle, SHOE_STYLES, base.shoeStyle);
  out.print = pick(src.print, PRINTS, base.print);
  out.belt = pick(src.belt, BELTS, base.belt);
  out.necklace = pick(src.necklace, NECKLACES, base.necklace);
  out.earrings = pick(src.earrings, EARRINGS, base.earrings);
  // Freckles are off unless a save asks for them.
  if (src.freckles === undefined) out.freckles = 0;
  for (const key of ["skin", "eye", "lipColor", "hairColor", "top", "topAccent", "bottom", "shoes"] as const) {
    if (isColor(src[key])) out[key] = src[key];
  }
  return out;
}

function oldTop(clothes: unknown): TopStyle | undefined {
  if (clothes === "collar") return "collar";
  if (clothes === "wrap") return "cardigan";
  if (clothes === "tunic") return "sweater";
  if (clothes === "tee") return "tee";
  return undefined;
}

/** A deterministic stranger. `next` returns numbers in [0, 1). */
export function randomAppearance(next: () => number): Appearance {
  const one = <T>(list: readonly T[]): T => list[Math.floor(next() * list.length) % list.length];
  // Two draws lean toward the middle, so most faces are plausible.
  const mid = (): number => clamp01(0.5 + (next() + next() - 1) * 0.42);
  const frame: Frame = next() < 0.5 ? "feminine" : "masculine";
  const out = makeAppearance({ frame });
  for (const key of SLIDERS) out[key] = mid();
  out.blush = frame === "feminine" ? next() * 0.6 : next() * 0.15;
  out.lipTint = frame === "feminine" ? 0.2 + next() * 0.7 : next() * 0.15;
  out.liner = frame === "feminine" ? 0.2 + next() * 0.6 : next() * 0.2;
  out.freckles = next() < 0.3 ? 0.4 + next() * 0.6 : 0;
  out.print = next() < 0.45 ? one(PRINTS) : "none";
  out.belt = next() < 0.5 ? one(BELTS) : "none";
  out.necklace = frame === "feminine" && next() < 0.6 ? one(NECKLACES) : next() < 0.15 ? "chain" : "none";
  out.earrings = frame === "feminine" && next() < 0.6 ? one(EARRINGS) : "none";
  out.skin = one(SKIN_TONES);
  out.eye = one(EYE_COLORS);
  out.lipColor = one(LIP_COLORS);
  out.hairColor = one(HAIR_COLORS.slice(0, 8));
  out.hair = frame === "feminine" ? one(["long", "waves", "bob", "pony", "tie", "curls"] as const) : one(["crop", "sidepart", "buzz", "curls", "crop"] as const);
  out.topStyle = frame === "feminine" ? one(TOP_STYLES) : one(["tee", "sweater", "collar", "hoodie", "tank"] as const);
  out.bottomStyle = frame === "feminine" ? one(BOTTOM_STYLES) : one(["jeans", "trousers", "shorts"] as const);
  if (out.topStyle === "dress") out.bottomStyle = "leggings";
  out.shoeStyle = frame === "feminine" ? one(["sneakers", "flats", "heels", "boots"] as const) : one(["sneakers", "boots", "sneakers"] as const);
  out.top = one(CLOTH_COLORS);
  out.topAccent = one(CLOTH_COLORS);
  out.bottom = one(CLOTH_COLORS.slice(0, 2).concat(CLOTH_COLORS.slice(7)));
  out.shoes = one(["#f4f1ec", "#1f1d22", "#8a5a3a", "#c8202c", "#f2a7c0"] as const);
  return out;
}

/** Stable text for an appearance, used to tell whether a mesh needs rebuilding. */
export function appearanceKey(look: Appearance, keys: readonly (keyof Appearance)[]): string {
  return keys.map((key) => {
    const value = look[key];
    return typeof value === "number" ? value.toFixed(3) : value;
  }).join("|");
}
