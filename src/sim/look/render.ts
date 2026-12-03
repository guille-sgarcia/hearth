/**
 * The flat look the figure renders: today's `Appearance` plus every key the figure will learn.
 * The extra keys are declared now with "off" values, so an untouched look renders exactly as
 * today and catalogue items for planned features type-check from day one. The figure ignores
 * them until `support.ts` marks them live.
 */
import type { Appearance } from "../appearance";
import {
  BELTS, BOTTOM_STYLES, DEFAULT_APPEARANCE, EARRINGS, HAIR_STYLES, NECKLACES, PRINTS, SHOE_STYLES, TOP_STYLES,
} from "../appearance";
import type { NewShapeKey } from "./shape-keys";
import { NEW_SHAPE_KEYS, shapeDefault } from "./shape-keys";

export const BROW_SHAPES = ["natural", "straight", "arched", "angled", "thin", "full", "none"] as const;
export const FACIAL_HAIR = ["none", "stubble", "moustache", "goatee", "strap", "sideburns", "short", "full"] as const;
export const SHADOW_STYLES = ["none", "wash", "crease", "halo", "smoky", "cut"] as const;
export const LINER_STYLES = ["none", "tight", "classic", "wing", "graphic", "lower"] as const;
export const LIP_FINISHES = ["sheer", "satin", "matte", "gloss"] as const;
export const FACE_ART = ["none", "stripes", "dots", "stars", "band", "freckle-paint"] as const;
export const NAIL_FINISHES = ["sheer", "gloss", "matte"] as const;
export const EAR_ITEMS = ["none", "stud", "hoop", "drop", "huggie", "chain"] as const;
export const EAR_UPPER = ["none", "helix", "cuff", "tragus"] as const;
export const FACE_PIERCE = ["none", "stud", "ring"] as const;
export const LIP_PIERCE = ["none", "stud", "ring", "side"] as const;
export const WRIST_ITEMS = ["none", "bangle", "cuff", "beads", "watch-round", "watch-square"] as const;
export const RING_ITEMS = ["none", "band", "gem"] as const;
export const GLASSES = ["none", "round", "rect", "cat", "aviator"] as const;
export const HATS = ["none", "knit", "cap", "brim"] as const;
export const SOCKS = ["none", "trainer", "crew", "knee", "over"] as const;
export const TIGHTS = ["none", "sheer", "opaque"] as const;
export const TOP_SLEEVE = ["std", "none", "cap", "short", "elbow", "three-quarter", "long"] as const;
export const TOP_NECK = ["std", "crew", "scoop", "vee", "deep-vee", "boat", "square", "mock"] as const;
export const TOP_LENGTH = ["std", "crop", "waist", "hip", "tunic"] as const;
export const TOP_FIT = ["std", "fitted", "regular", "loose", "oversized"] as const;
export const BOTTOM_LENGTH = ["std", "micro", "short", "bermuda", "capri", "full"] as const;
export const BOTTOM_CUT = ["std", "skinny", "straight", "wide", "flare"] as const;

type E<T extends readonly string[]> = T[number];

/** Keys the figure will learn. Declared now with "off" defaults; ignored by the figure until WP5 makes them live. */
export type RenderExtras = { [K in NewShapeKey]: number } & {
  skinShade: number;                 // 0..1, 0.5 = tone as is
  eyeR: string;                      // "" = same as eye
  browShape: E<typeof BROW_SHAPES>; browColor: string;          // "" = derived from hair (today's behaviour)
  facialHair: E<typeof FACIAL_HAIR>; beardColor: string;        // "" = derived from hair
  shadowStyle: E<typeof SHADOW_STYLES>; shadowColor: string; shadowAmount: number;
  linerStyle: E<typeof LINER_STYLES>; linerColor: string;      // `liner` (v1) stays the amount; "" = today's colour
  blushColor: string;                                          // `blush` (v1) stays the amount; "" = today's tint
  lipFinish: E<typeof LIP_FINISHES>;
  faceArt: E<typeof FACE_ART>; faceArtColor: string; faceArtAmount: number;
  contour: number;
  nailColor: string; nailFinish: E<typeof NAIL_FINISHES>; nailToes: number;   // "" = bare; toes 0|1
  marks: string;                     // canonical encoding of skin details (encode.ts)
  tattoos: string;                   // canonical encoding of tattoos (encode.ts)
  earL: E<typeof EAR_ITEMS>; earR: E<typeof EAR_ITEMS>; earLColor: string; earRColor: string;
  necklaceColor: string;             // "" = today's gold/pearl
  earUpL: E<typeof EAR_UPPER>; earUpR: E<typeof EAR_UPPER>; earUpColor: string;
  noseL: E<typeof FACE_PIERCE>; noseR: E<typeof FACE_PIERCE>; septum: E<typeof FACE_PIERCE>;
  browPierceL: E<typeof FACE_PIERCE>; browPierceR: E<typeof FACE_PIERCE>; lipPierce: E<typeof LIP_PIERCE>;
  facePierceColor: string;
  wristL: E<typeof WRIST_ITEMS>; wristR: E<typeof WRIST_ITEMS>; wristLColor: string; wristRColor: string;
  ringL: E<typeof RING_ITEMS>; ringR: E<typeof RING_ITEMS>; ringColor: string;
  glasses: E<typeof GLASSES>; glassesColor: string; lensTint: string; lensShade: number;
  hat: E<typeof HATS>; hatColor: string; hatAccent: string;
  socks: E<typeof SOCKS>; socksColor: string; tights: E<typeof TIGHTS>; tightsColor: string;
  topSleeve: E<typeof TOP_SLEEVE>; topNeck: E<typeof TOP_NECK>; topLength: E<typeof TOP_LENGTH>; topFit: E<typeof TOP_FIT>;
  bottomLength: E<typeof BOTTOM_LENGTH>; bottomCut: E<typeof BOTTOM_CUT>;
};

/** The flat look the figure renders. */
export type RenderLook = Appearance & RenderExtras;
export type RenderKey = keyof RenderLook;

type NonShapeExtras = Omit<RenderExtras, NewShapeKey>;

const SHAPE_EXTRAS = Object.fromEntries(NEW_SHAPE_KEYS.map((key) => [key, shapeDefault(key)])) as { [K in NewShapeKey]: number };

const OTHER_EXTRAS: NonShapeExtras = {
  skinShade: 0.5,
  eyeR: "",
  browShape: "natural", browColor: "",
  facialHair: "none", beardColor: "",
  shadowStyle: "none", shadowColor: "#8a6a5a", shadowAmount: 0,
  linerStyle: "classic", linerColor: "",
  blushColor: "",
  lipFinish: "satin",
  faceArt: "none", faceArtColor: "#f4f1ec", faceArtAmount: 0,
  contour: 0,
  nailColor: "", nailFinish: "gloss", nailToes: 0,
  marks: "",
  tattoos: "",
  earL: "none", earR: "none", earLColor: "#d4b26a", earRColor: "#d4b26a",
  necklaceColor: "",
  earUpL: "none", earUpR: "none", earUpColor: "#c9ccd2",
  noseL: "none", noseR: "none", septum: "none",
  browPierceL: "none", browPierceR: "none", lipPierce: "none",
  facePierceColor: "#c9ccd2",
  wristL: "none", wristR: "none", wristLColor: "#d4b26a", wristRColor: "#d4b26a",
  ringL: "none", ringR: "none", ringColor: "#d4b26a",
  glasses: "none", glassesColor: "#1f1d22", lensTint: "#a8b8c8", lensShade: 0,
  hat: "none", hatColor: "#2c3e6b", hatAccent: "#f4f1ec",
  socks: "none", socksColor: "#f4f1ec", tights: "none", tightsColor: "#1f1d22",
  topSleeve: "std", topNeck: "std", topLength: "std", topFit: "std",
  bottomLength: "std", bottomCut: "std",
};

/** "Off" values: an untouched look renders exactly as today. */
export const EXTRA_DEFAULTS: RenderExtras = Object.freeze({ ...SHAPE_EXTRAS, ...OTHER_EXTRAS });
export const DEFAULT_RENDER: RenderLook = Object.freeze({ ...DEFAULT_APPEARANCE, ...EXTRA_DEFAULTS });
export const RENDER_KEYS: readonly RenderKey[] = Object.freeze(Object.keys(DEFAULT_RENDER) as RenderKey[]);
/** The keys of today's flat Appearance. */
export const V1_KEYS: readonly (keyof Appearance)[] = Object.freeze(Object.keys(DEFAULT_APPEARANCE) as (keyof Appearance)[]);

/** Every key holding a hex colour. */
export const COLOUR_KEYS: ReadonlySet<RenderKey> = new Set<RenderKey>([
  "skin", "eye", "lipColor", "hairColor", "top", "topAccent", "bottom", "shoes",
  "eyeR", "browColor", "beardColor", "shadowColor", "linerColor", "blushColor", "faceArtColor", "nailColor",
  "earLColor", "earRColor", "necklaceColor", "earUpColor", "facePierceColor", "wristLColor", "wristRColor",
  "ringColor", "glassesColor", "lensTint", "hatColor", "hatAccent", "socksColor", "tightsColor",
]);
/** Colour keys where "" is allowed (meaning "derived" or "today's behaviour", see RenderExtras). */
export const COLOUR_MAY_BE_EMPTY: ReadonlySet<RenderKey> = new Set<RenderKey>([
  "eyeR", "browColor", "beardColor", "linerColor", "blushColor", "nailColor", "necklaceColor",
]);

/** The allowed values of every enum-valued render key (v1 enums included). */
export const RENDER_ENUMS: { readonly [K in RenderKey]?: readonly string[] } = {
  frame: ["feminine", "masculine"], hair: HAIR_STYLES, topStyle: TOP_STYLES, bottomStyle: BOTTOM_STYLES,
  shoeStyle: SHOE_STYLES, print: PRINTS, belt: BELTS, necklace: NECKLACES, earrings: EARRINGS,
  browShape: BROW_SHAPES, facialHair: FACIAL_HAIR, shadowStyle: SHADOW_STYLES, linerStyle: LINER_STYLES,
  lipFinish: LIP_FINISHES, faceArt: FACE_ART, nailFinish: NAIL_FINISHES,
  earL: EAR_ITEMS, earR: EAR_ITEMS, earUpL: EAR_UPPER, earUpR: EAR_UPPER,
  noseL: FACE_PIERCE, noseR: FACE_PIERCE, septum: FACE_PIERCE, browPierceL: FACE_PIERCE, browPierceR: FACE_PIERCE,
  lipPierce: LIP_PIERCE, wristL: WRIST_ITEMS, wristR: WRIST_ITEMS, ringL: RING_ITEMS, ringR: RING_ITEMS,
  glasses: GLASSES, hat: HATS, socks: SOCKS, tights: TIGHTS,
  topSleeve: TOP_SLEEVE, topNeck: TOP_NECK, topLength: TOP_LENGTH, topFit: TOP_FIT,
  bottomLength: BOTTOM_LENGTH, bottomCut: BOTTOM_CUT,
};
