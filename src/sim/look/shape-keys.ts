/**
 * Every body and face shape key a person can have, with the words the creator shows for it.
 * The first eight body keys and fifteen face keys exist on the flat `Appearance` today; the rest
 * are declared now so content and saves can use them, and go live as the figure learns them
 * (see `support.ts`).
 */
import type { Frame } from "../appearance";
import { SLIDER_LABELS } from "../appearance";

/** Body keys that exist on the flat Appearance today (live now). */
export const BODY_KEYS_V1 = ["height", "weight", "muscle", "shoulders", "chest", "waist", "hips", "legs"] as const;
/** Face keys that exist on the flat Appearance today (live now). */
export const FACE_KEYS_V1 = [
  "headSize", "jaw", "chin", "cheeks", "eyeSize", "eyeSpacing", "eyeTilt", "browWeight", "browArch",
  "noseSize", "noseWidth", "lips", "mouthWidth", "smile", "ears",
] as const;

/** New body keys (body.md §3a). Tier A bake unless noted. */
export const BODY_KEYS_NEW = [
  "neckWidth", "doubleChin", "torsoLength", "vShape", "ribcage", "belly", "buttocks", "waistHeight",
  "breastLift", "breastSpacing", "breastShape",
  "upperArmFat", "upperArmMuscle", "forearmFat", "forearmMuscle",
  "thighFat", "thighMuscle", "calfFat", "calfMuscle", "handSize", "footSize",
  "neckLength",      // tier C1 (moves the head): later
  "armLength",       // tier C2: later
  "breastFirmness",  // tier C3: later (or faked with breast-trans)
] as const;

/** New face keys whose MakeHuman targets are ALREADY baked: they need only SLIDER_TARGETS rows (tier "rows"). */
export const FACE_KEYS_BAKED = [
  "temples", "faceFat", "cheekHeight", "cheekHollow", "browHeight", "browDepth",
  "lidHeight", "lidFold", "eyeInner", "underEye",
  "noseProjection", "bridgeWidth", "bridgeProfile", "tipLift", "tipWidth", "nostrilFlare",
  "mouthHeight", "mouthDepth", "upperLip", "lowerLip", "bowShape", "philtrum",
  "chinWidth", "chinLength", "jawAngle", "jawLine", "underbite",
  "outlineOval", "outlineRound", "outlineSquare", "outlineDiamond", "outlineHeart",   // unipolar, default 0
] as const;
/** New face keys that need the tier B bake. */
export const FACE_KEYS_BAKE_B = [
  "foreheadHeight", "foreheadSlope", "skullBack", "eyeHeight", "eyeDepth", "noseHeight", "nostrilTilt",
  "earHeight", "earAngle", "earTilt", "earLobe",
  "dimples", "chinCleft", "earPoint", "outlineLong", "outlineTriangle",               // last five unipolar
] as const;

export const BODY_KEYS = [...BODY_KEYS_V1, ...BODY_KEYS_NEW] as const;
export const FACE_KEYS = [...FACE_KEYS_V1, ...FACE_KEYS_BAKED, ...FACE_KEYS_BAKE_B] as const;
export type BodyKey = (typeof BODY_KEYS)[number];
export type FaceKey = (typeof FACE_KEYS)[number];
export type ShapeKey = BodyKey | FaceKey;
export const SHAPE_KEYS: readonly ShapeKey[] = [...BODY_KEYS, ...FACE_KEYS];
export type NewShapeKey = Exclude<ShapeKey, (typeof BODY_KEYS_V1)[number] | (typeof FACE_KEYS_V1)[number]>;
export const NEW_SHAPE_KEYS: readonly NewShapeKey[] = [...BODY_KEYS_NEW, ...FACE_KEYS_BAKED, ...FACE_KEYS_BAKE_B];

export const UNIPOLAR: ReadonlySet<ShapeKey> = new Set<ShapeKey>([
  "outlineOval", "outlineRound", "outlineSquare", "outlineDiamond", "outlineHeart",
  "outlineLong", "outlineTriangle", "dimples", "chinCleft", "earPoint",
]);

export type ShapeGroup =
  | "build" | "neck" | "torso" | "bust" | "arms" | "legs" | "hands-feet"
  | "head" | "forehead" | "brow" | "eyes" | "nose" | "mouth" | "cheeks" | "jaw" | "chin" | "ears";

export const BODY_GROUPS: readonly ShapeGroup[] = ["build", "neck", "torso", "bust", "arms", "legs", "hands-feet"];
export const FACE_GROUPS: readonly ShapeGroup[] = ["head", "forehead", "brow", "eyes", "nose", "mouth", "cheeks", "jaw", "chin", "ears"];

export type ShapeTier = "v1" | "rows" | "A" | "B" | "C";

export type ShapeDef = {
  key: ShapeKey;
  label: string;                 // our own words, from body.md §3 ("Upper arm, soft")
  group: ShapeGroup;
  tier: ShapeTier;               // what the figure needs before the key is live
  frames?: readonly Frame[];     // bust keys: ["feminine"] (hidden on the other frame)
  unipolar?: true;
  spread: number;                // randomizer σ around the centre: 0.17 macros, 0.10 body detail, 0.08 face detail
  simple?: true;                 // a v1 composite ("jaw", "lips"...) shown first in its group
};

const MACRO = 0.17, BODY = 0.1, FACE = 0.08;
const FEM: readonly Frame[] = ["feminine"];

type Row = { label: string; group: ShapeGroup; spread?: number; frames?: readonly Frame[] };

/** One row per key: a missing or extra key is a compile error. */
const ROWS: { readonly [K in ShapeKey]: Row } = {
  // body, v1
  height: { label: SLIDER_LABELS.height, group: "build", spread: MACRO },
  weight: { label: SLIDER_LABELS.weight, group: "build", spread: MACRO },
  muscle: { label: SLIDER_LABELS.muscle, group: "build", spread: MACRO },
  shoulders: { label: SLIDER_LABELS.shoulders, group: "torso" },
  chest: { label: SLIDER_LABELS.chest, group: "torso" },
  waist: { label: SLIDER_LABELS.waist, group: "torso" },
  hips: { label: SLIDER_LABELS.hips, group: "torso" },
  legs: { label: SLIDER_LABELS.legs, group: "legs" },
  // body, new
  neckWidth: { label: "Neck thickness", group: "neck" },
  doubleChin: { label: "Under-chin fullness", group: "neck" },
  neckLength: { label: "Neck length", group: "neck" },
  torsoLength: { label: "Torso length", group: "torso" },
  vShape: { label: "Back taper", group: "torso" },
  ribcage: { label: "Ribcage", group: "torso" },
  belly: { label: "Belly", group: "torso" },
  buttocks: { label: "Seat", group: "torso" },
  waistHeight: { label: "Waist height", group: "torso" },
  breastLift: { label: "Bust lift", group: "bust", frames: FEM },
  breastSpacing: { label: "Bust spacing", group: "bust", frames: FEM },
  breastShape: { label: "Bust shape", group: "bust", frames: FEM },
  breastFirmness: { label: "Bust firmness", group: "bust", frames: FEM },
  upperArmFat: { label: "Upper arm, soft", group: "arms" },
  upperArmMuscle: { label: "Upper arm, muscle", group: "arms" },
  forearmFat: { label: "Forearm, soft", group: "arms" },
  forearmMuscle: { label: "Forearm, muscle", group: "arms" },
  armLength: { label: "Arm length", group: "arms" },
  thighFat: { label: "Thigh, soft", group: "legs" },
  thighMuscle: { label: "Thigh, muscle", group: "legs" },
  calfFat: { label: "Calf, soft", group: "legs" },
  calfMuscle: { label: "Calf, muscle", group: "legs" },
  handSize: { label: "Hand size", group: "hands-feet" },
  footSize: { label: "Foot size", group: "hands-feet" },
  // face, v1
  headSize: { label: SLIDER_LABELS.headSize, group: "head" },
  jaw: { label: SLIDER_LABELS.jaw, group: "jaw" },
  chin: { label: SLIDER_LABELS.chin, group: "chin" },
  cheeks: { label: SLIDER_LABELS.cheeks, group: "cheeks" },
  eyeSize: { label: SLIDER_LABELS.eyeSize, group: "eyes" },
  eyeSpacing: { label: SLIDER_LABELS.eyeSpacing, group: "eyes" },
  eyeTilt: { label: SLIDER_LABELS.eyeTilt, group: "eyes" },
  browWeight: { label: SLIDER_LABELS.browWeight, group: "brow" },
  browArch: { label: SLIDER_LABELS.browArch, group: "brow" },
  noseSize: { label: SLIDER_LABELS.noseSize, group: "nose" },
  noseWidth: { label: SLIDER_LABELS.noseWidth, group: "nose" },
  lips: { label: SLIDER_LABELS.lips, group: "mouth" },
  mouthWidth: { label: SLIDER_LABELS.mouthWidth, group: "mouth" },
  smile: { label: SLIDER_LABELS.smile, group: "mouth" },
  ears: { label: SLIDER_LABELS.ears, group: "ears" },
  // face, already baked
  temples: { label: "Temples", group: "forehead" },
  faceFat: { label: "Face fullness", group: "head" },
  cheekHeight: { label: "Cheekbone height", group: "cheeks" },
  cheekHollow: { label: "Under-cheek", group: "cheeks" },
  browHeight: { label: "Brow height", group: "brow" },
  browDepth: { label: "Brow ridge", group: "brow" },
  lidHeight: { label: "Upper lid", group: "eyes" },
  lidFold: { label: "Lid fold", group: "eyes" },
  eyeInner: { label: "Inner corner", group: "eyes" },
  underEye: { label: "Under-eye", group: "eyes" },
  noseProjection: { label: "Nose projection", group: "nose" },
  bridgeWidth: { label: "Bridge width", group: "nose" },
  bridgeProfile: { label: "Bridge profile", group: "nose" },
  tipLift: { label: "Tip up or down", group: "nose" },
  tipWidth: { label: "Tip width", group: "nose" },
  nostrilFlare: { label: "Nostril flare", group: "nose" },
  mouthHeight: { label: "Mouth position", group: "mouth" },
  mouthDepth: { label: "Mouth projection", group: "mouth" },
  upperLip: { label: "Upper lip fullness", group: "mouth" },
  lowerLip: { label: "Lower lip fullness", group: "mouth" },
  bowShape: { label: "Lip bow", group: "mouth" },
  philtrum: { label: "Groove above the lip", group: "mouth" },
  chinWidth: { label: "Chin width", group: "chin" },
  chinLength: { label: "Chin length", group: "chin" },
  jawAngle: { label: "Jaw corners", group: "jaw" },
  jawLine: { label: "Jaw line height", group: "jaw" },
  underbite: { label: "Jaw projection", group: "jaw" },
  outlineOval: { label: "Outline: oval", group: "head" },
  outlineRound: { label: "Outline: round", group: "head" },
  outlineSquare: { label: "Outline: square", group: "head" },
  outlineDiamond: { label: "Outline: diamond", group: "head" },
  outlineHeart: { label: "Outline: heart", group: "head" },
  // face, tier B bake
  foreheadHeight: { label: "Forehead height", group: "forehead" },
  foreheadSlope: { label: "Forehead slope", group: "forehead" },
  skullBack: { label: "Back of head", group: "head" },
  eyeHeight: { label: "Eye height", group: "eyes" },
  eyeDepth: { label: "Eye depth", group: "eyes" },
  noseHeight: { label: "Nose position", group: "nose" },
  nostrilTilt: { label: "Nostril angle", group: "nose" },
  earHeight: { label: "Ear height", group: "ears" },
  earAngle: { label: "Ear stick-out", group: "ears" },
  earTilt: { label: "Ear tilt", group: "ears" },
  earLobe: { label: "Ear lobe", group: "ears" },
  dimples: { label: "Dimples", group: "cheeks" },
  chinCleft: { label: "Chin cleft", group: "chin" },
  earPoint: { label: "Pointed ears", group: "ears" },
  outlineLong: { label: "Outline: long", group: "head" },
  outlineTriangle: { label: "Outline: triangle", group: "head" },
};

const TIER_C: ReadonlySet<ShapeKey> = new Set<ShapeKey>(["neckLength", "armLength", "breastFirmness"]);
const V1: ReadonlySet<ShapeKey> = new Set<ShapeKey>([...BODY_KEYS_V1, ...FACE_KEYS_V1]);
const FACE_V1: ReadonlySet<ShapeKey> = new Set<ShapeKey>(FACE_KEYS_V1);
const BODY_SET: ReadonlySet<ShapeKey> = new Set<ShapeKey>(BODY_KEYS);
const BAKED: ReadonlySet<ShapeKey> = new Set<ShapeKey>(FACE_KEYS_BAKED);

function tierOf(key: ShapeKey): ShapeTier {
  if (V1.has(key)) return "v1";
  if (TIER_C.has(key)) return "C";
  if (BAKED.has(key)) return "rows";
  return BODY_SET.has(key) ? "A" : "B";
}

/** One row per ShapeKey, in SHAPE_KEYS order. Labels and groups come from body.md §3a/§3b. */
export const SHAPE_DEFS: readonly ShapeDef[] = SHAPE_KEYS.map((key): ShapeDef => {
  const row = ROWS[key];
  const def: ShapeDef = {
    key,
    label: row.label,
    group: row.group,
    tier: tierOf(key),
    spread: row.spread ?? (BODY_SET.has(key) ? BODY : FACE),
  };
  if (row.frames) def.frames = row.frames;
  if (UNIPOLAR.has(key)) def.unipolar = true;
  if (FACE_V1.has(key)) def.simple = true;
  return Object.freeze(def);
});
export const SHAPE_DEF: ReadonlyMap<ShapeKey, ShapeDef> = new Map(SHAPE_DEFS.map((def) => [def.key, def]));

/** 0 if UNIPOLAR, else 0.5. */
export function shapeDefault(key: ShapeKey): number {
  return UNIPOLAR.has(key) ? 0 : 0.5;
}

/** The keys of one group, in SHAPE_KEYS order. */
export function shapesIn(group: ShapeGroup): readonly ShapeKey[] {
  return SHAPE_DEFS.filter((def) => def.group === group).map((def) => def.key);
}
