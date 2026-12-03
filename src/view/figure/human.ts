/**
 * People built on the MakeHuman base mesh (CC0), baked by scripts/bake-human.ts
 * into public/models/human.bin.
 *
 * Load the asset once with `await loadHumanAsset()` before any figure is built;
 * after that everything here is synchronous. `morphHuman(look)` turns an
 * Appearance into target weights, sums the targets into the welded rest mesh
 * (Hearth's A-pose, metres, soles on y = 0), and moves every joint and landmark
 * point with them. `humanGeometry` unwelds that into a skinned BufferGeometry
 * for Hearth's 17 bones, with the face moves and the blink as relative morphs.
 */
import * as THREE from "three";
import type { Appearance } from "../../sim/appearance";
import type { RenderExtras } from "../../sim/look/render";
import { UNIPOLAR, type ShapeKey } from "../../sim/look/shape-keys";

/** A look as the body reads it: today's sliders plus any of the extra shape keys (missing = untouched). */
export type ShapeLook = Appearance & Partial<RenderExtras>;

export type HumanTarget = { name: string; group: "macro" | "breast" | "detail" | "expression"; offset: number; count: number; scale: number };

type Header = {
  format: string;
  version: number;
  source: string;
  license: string;
  units: string;
  rest: { armAngle: number; elbowUnbend: number; age: string; race: string };
  welded: number;
  render: number;
  triangles: number;
  bones: string[];
  parents: number[];
  joints: string[];
  regions: string[];
  targets: HumanTarget[];
  landmarks: Record<string, [number, number]>;
  chunks: Record<string, [number, number]>;
};

export type HumanAsset = {
  header: Header;
  /** Welded rest positions (metres), `welded` x 3. */
  positions: Float32Array;
  /** Render vertex -> welded vertex. */
  remap: Uint16Array;
  uvs: Float32Array;
  /** Per render vertex: index into header.regions (body, head, socketL/R, mouth, handL/R, footL/R). */
  region: Uint8Array;
  /** Triangles over render vertices. */
  index: Uint16Array;
  /** Per welded vertex, 4 bone indices and 4 byte weights summing to 255. */
  skinIndex: Uint8Array;
  skinWeight: Uint8Array;
  /** Rest joint and landmark points (metres), `joints.length` x 3. */
  jointBase: Float32Array;
  targets: HumanTarget[];
  targetIndex: Uint16Array;
  targetDelta: Int16Array;
  /** Per target, how far it moves every joint point (metres). */
  targetJoints: Float32Array;
  /** Welded vertex lists: eyeLoopL/R, lipLoop, mouthCorners, browL/R, earLobeL/R, socketL/R, mouthInterior. */
  landmarks: Record<string, Uint16Array>;
  targetByName: Map<string, number>;
  joint: Record<string, number>;
};

const MAGIC = "HEARTHMH";
const ASSET_PATH = "models/human.bin";

export function parseHumanAsset(buffer: ArrayBuffer): HumanAsset {
  const bytes = new Uint8Array(buffer);
  const magic = new TextDecoder().decode(bytes.subarray(0, 8));
  if (magic !== MAGIC) throw new Error("human.bin: not a Hearth human asset");
  const view = new DataView(buffer);
  const version = view.getUint32(8, true);
  if (version !== 1) throw new Error(`human.bin: unsupported version ${version}`);
  const jsonLength = view.getUint32(12, true);
  const header = JSON.parse(new TextDecoder().decode(bytes.subarray(16, 16 + jsonLength))) as Header;
  const start = 16 + Math.ceil(jsonLength / 4) * 4;
  const chunk = <T>(name: string, Kind: { new (b: ArrayBuffer, o: number, n: number): T; BYTES_PER_ELEMENT: number }): T => {
    const [offset, length] = header.chunks[name];
    return new Kind(buffer, start + offset, length / Kind.BYTES_PER_ELEMENT);
  };
  const pool = chunk("landmarks", Uint16Array);
  const landmarks: Record<string, Uint16Array> = {};
  for (const [name, [offset, count]] of Object.entries(header.landmarks)) landmarks[name] = pool.subarray(offset, offset + count);
  return {
    header,
    positions: chunk("positions", Float32Array),
    remap: chunk("remap", Uint16Array),
    uvs: chunk("uvs", Float32Array),
    region: chunk("region", Uint8Array),
    index: chunk("index", Uint16Array),
    skinIndex: chunk("skinIndex", Uint8Array),
    skinWeight: chunk("skinWeight", Uint8Array),
    jointBase: chunk("jointBase", Float32Array),
    targets: header.targets,
    targetIndex: chunk("targetIndex", Uint16Array),
    targetDelta: chunk("targetDelta", Int16Array),
    targetJoints: chunk("targetJoints", Float32Array),
    landmarks,
    targetByName: new Map(header.targets.map((t, i) => [t.name, i])),
    joint: Object.fromEntries(header.joints.map((name, i) => [name, i])),
  };
}

let cached: HumanAsset | null = null;
let loading: Promise<HumanAsset> | null = null;

/** Fetch (browser) or read (Node, for tests) the baked human once. */
export function loadHumanAsset(): Promise<HumanAsset> {
  if (cached) return Promise.resolve(cached);
  loading ??= (async () => {
    let buffer: ArrayBuffer;
    if (typeof window === "undefined") {
      // Node: read the committed file from the repository. The module name is
      // kept out of the bundler's sight so the browser build never sees it.
      const fsName = "node:fs";
      const fs = (await import(/* @vite-ignore */ fsName)) as typeof import("node:fs");
      const file = fs.readFileSync(`${process.cwd()}/public/${ASSET_PATH}`);
      buffer = file.buffer.slice(file.byteOffset, file.byteOffset + file.byteLength) as ArrayBuffer;
    } else {
      const response = await fetch(`${import.meta.env.BASE_URL}${ASSET_PATH}`);
      if (!response.ok) throw new Error(`human.bin: ${response.status}`);
      buffer = await response.arrayBuffer();
    }
    cached = parseHumanAsset(buffer);
    return cached;
  })();
  return loading;
}

/** The loaded asset; throws if `loadHumanAsset` has not finished. */
export function humanAsset(): HumanAsset {
  if (!cached) throw new Error("human asset not loaded: await loadHumanAsset() first");
  return cached;
}

// ------------------------------------------------------------ appearance -> target weights

/** MakeHuman gender for each frame (0 female, 1 male). */
export const FRAME_GENDER = { feminine: 0, masculine: 1 } as const;

/** Hearth's weight and muscle sliders default to 0.4; that is MakeHuman's average (0.5). */
export function macroValue(slider: number): number {
  return slider >= 0.4 ? 0.5 + (slider - 0.4) * (0.5 / 0.6) : (0.5 * slider) / 0.4;
}

/** MakeHuman's min/average/max split of a 0..1 macro value. */
function levels(value: number): Record<"min" | "average" | "max", number> {
  const max = Math.max(0, 2 * value - 1);
  const min = Math.max(0, 1 - 2 * value);
  return { min, average: 1 - max - min, max };
}

/** Each shape slider, as MakeHuman targets: a bipolar pair (from 2s-1) or a single target on one side. */
type Drive = [stem: string, ends: [string, string], k: number] | [single: string, side: 1 | -1, k: number];
export const SLIDER_TARGETS: Partial<Record<ShapeKey, Drive[]>> = {
  shoulders: [["shoulder-dist", ["decr", "incr"], 1]],
  waist: [["waist-circ", ["decr", "incr"], 1]],
  hips: [["hips-circ", ["decr", "incr"], 1], ["hip-scale-horiz", ["decr", "incr"], 0.5]],
  // (At full reach these change the standing height by about 30 cm; Hearth's legs slider is a few centimetres.)
  legs: [["upperleg-height", ["decr", "incr"], 0.2], ["lowerleg-height", ["decr", "incr"], 0.2]],
  // MakeHuman's face sliders at full reach are caricatures; Hearth's 0..1 spans a natural range.
  headSize: [["head-scale-horiz", ["decr", "incr"], 0.35], ["head-scale-vert", ["decr", "incr"], 0.35], ["head-scale-depth", ["decr", "incr"], 0.35]],
  // (The narrow ends are gentler than the wide ones: at full reach jaw 0 fell into a V round a small
  // chin, and chin 0 into a weak chin with lumps below the mouth corners.)
  jaw: [["chin-width-incr", 1, 0.7], ["chin-width-decr", -1, 0.3], ["chin-bones-incr", 1, 0.5], ["chin-bones-decr", -1, 0.3], ["head-square", 1, 0.6], ["head-oval", -1, 0.4]],
  chin: [["chin-prominent-incr", 1, 0.6], ["chin-prominent-decr", -1, 0.3], ["chin-height-incr", 1, 0.6], ["chin-height-decr", -1, 0.3]],
  // (Full cheeks come mostly from the bones standing out and less from volume, which bulged into a ball.
  // The face smoothing takes some of either back, so they reach a little further than they look.)
  // (Then less bone and a little more volume at the full end: the bone target at 1 bent the outline
  // at mid-cheek into a corner.)
  // (Then less bone again, 0.4: over the broader masculine house cheekbones the
  // bone target at 1 still bent the outline at mid-cheek. Not more volume either: the fuller cheek pushed into the bob.)
  cheeks: [["cheek-bones-decr", -1, 1], ["cheek-bones-incr", 1, 0.4], ["cheek-volume-incr", 1, 0.6], ["cheek-volume-decr", -1, 0.4]],
  eyeSize: [["eye-scale", ["decr", "incr"], 0.8]],
  eyeSpacing: [["eye-trans", ["in", "out"], 0.7]],
  eyeTilt: [["eye-eyefold-angle", ["down", "up"], 1], ["eye-corner2", ["down", "up"], 0.5]],
  browArch: [["eyebrows-angle", ["down", "up"], 0.6]],
  noseSize: [["nose-scale-vert", ["decr", "incr"], 0.8], ["nose-scale-depth", ["decr", "incr"], 0.7], ["nose-volume", ["decr", "incr"], 0.4]],
  noseWidth: [["nose-scale-horiz", ["decr", "incr"], 0.7], ["nose-nostrils-width", ["decr", "incr"], 0.5]],
  lips: [["upperlip-volume", ["decr", "incr"], 0.8], ["lowerlip-volume", ["decr", "incr"], 0.7], ["cupidsbow", ["decr", "incr"], 0.5]],
  mouthWidth: [["mouth-scale-horiz", ["decr", "incr"], 0.6]],
  smile: [["mouth-angles", ["down", "up"], 0.7]],
  ears: [["ear-scale", ["decr", "incr"], 0.8]],

  // ---- regional body shape (tier A). Each adds on top of the weight and muscle macros.
  neckWidth: [["neck-circ", ["decr", "incr"], 0.6], ["neck-scale-horiz", ["decr", "incr"], 0.3]],
  doubleChin: [["neck-double", ["decr", "incr"], 0.8]],
  torsoLength: [["waisttohip", ["decr", "incr"], 0.5]],
  vShape: [["torso-vshape", ["decr", "incr"], 0.6], ["dorsi-incr", 1, 0.4]],
  ribcage: [["underbust-circ", ["decr", "incr"], 0.6]],
  // (A flat, toned belly one way; a soft, rounded one the other.)
  belly: [["stomach-pregnant-decr", -1, 0.6], ["stomach-tone-incr", -1, 0.5], ["stomach-pregnant-incr", 1, 0.35], ["stomach-tone-decr", 1, 0.6]],
  buttocks: [["buttocks-volume", ["decr", "incr"], 0.8]],
  waistHeight: [["hip-waist", ["down", "up"], 0.6]],
  breastLift: [["breast-trans", ["down", "up"], 0.7]],
  breastSpacing: [["breast-dist", ["decr", "incr"], 0.7]],
  breastShape: [["breast-point", ["decr", "incr"], 0.7], ["breast-volume-vert", ["down", "up"], 0.35]],
  upperArmFat: [["upperarm-fat", ["decr", "incr"], 0.9]],
  upperArmMuscle: [["upperarm-muscle", ["decr", "incr"], 0.9], ["upperarm-shoulder-muscle-decr", -1, 0.45], ["upperarm-shoulder-muscle-incr", 1, 0.63]],
  forearmFat: [["lowerarm-fat", ["decr", "incr"], 0.8]],
  forearmMuscle: [["lowerarm-muscle", ["decr", "incr"], 0.8]],
  thighFat: [["upperleg-fat", ["decr", "incr"], 0.9]],
  thighMuscle: [["upperleg-muscle", ["decr", "incr"], 0.9]],
  calfFat: [["lowerleg-fat", ["decr", "incr"], 0.9]],
  calfMuscle: [["lowerleg-muscle", ["decr", "incr"], 0.9]],
  handSize: [["hand-scale", ["decr", "incr"], 0.5]],
  footSize: [["foot-scale", ["decr", "incr"], 0.5]],

  // ---- the face in detail, from targets the house face already uses.
  temples: [["forehead-temple", ["decr", "incr"], 0.6]],
  faceFat: [["head-fat", ["decr", "incr"], 0.6]],
  cheekHeight: [["cheek-trans", ["down", "up"], 0.7]],
  cheekHollow: [["cheek-inner", ["decr", "incr"], 0.6]],
  browHeight: [["eyebrows-height", ["down", "up"], 0.6]],
  browDepth: [["eyebrows-trans", ["backward", "forward"], 0.6]],
  lidHeight: [["eye-height1", ["decr", "incr"], 0.6], ["eye-height2", ["decr", "incr"], 0.3]],
  lidFold: [["eye-eyefold", ["down", "up"], 0.7]],
  eyeInner: [["eye-epicanthus", ["in", "out"], 0.7], ["eye-corner1", ["down", "up"], 0.4]],
  underEye: [["eye-bag", ["decr", "incr"], 0.7], ["eye-bag-height", ["decr", "incr"], 0.3]],
  noseProjection: [["nose-trans-depth", ["backward", "forward"], 0.5]],
  bridgeWidth: [["nose-width1", ["decr", "incr"], 0.7], ["nose-width2", ["decr", "incr"], 0.5]],
  bridgeProfile: [["nose-hump", ["decr", "incr"], 0.6], ["nose-curve", ["concave", "convex"], 0.3]],
  // (Down only half as far as up: at the full target the tip hooked down over the lip.)
  tipLift: [["nose-point-down", -1, 0.35], ["nose-point-up", 1, 0.7]],
  tipWidth: [["nose-point-width", ["decr", "incr"], 0.7], ["nose-volume", ["decr", "incr"], 0.3]],
  nostrilFlare: [["nose-flaring", ["decr", "incr"], 0.7]],
  mouthHeight: [["mouth-trans", ["down", "up"], 0.5]],
  mouthDepth: [["mouth-depth", ["backward", "forward"], 0.5]],
  upperLip: [["upperlip-volume", ["decr", "incr"], 0.8], ["upperlip-height", ["decr", "incr"], 0.4]],
  lowerLip: [["lowerlip-volume", ["decr", "incr"], 0.8], ["lowerlip-height", ["decr", "incr"], 0.4]],
  bowShape: [["cupidsbow", ["decr", "incr"], 0.7], ["cupidsbow-width", ["decr", "incr"], 0.4]],
  philtrum: [["philtrum-volume", ["decr", "incr"], 0.8]],
  chinWidth: [["chin-width", ["decr", "incr"], 0.6]],
  chinLength: [["chin-height", ["decr", "incr"], 0.6]],
  jawAngle: [["chin-bones", ["decr", "incr"], 0.6]],
  jawLine: [["chin-jaw-drop", ["decr", "incr"], 0.7]],
  underbite: [["chin-prognathism", ["decr", "incr"], 0.5]],
  // (Outlines are unipolar: 0 adds nothing, 1 the outline at 0.6 of MakeHuman's reach.)
  outlineOval: [["head-oval", 1, 0.6]],
  outlineRound: [["head-round", 1, 0.6]],
  outlineSquare: [["head-square", 1, 0.6]],
  outlineDiamond: [["head-diamond", 1, 0.6]],
  outlineHeart: [["head-invertedtriangular", 1, 0.6]],

  // ---- the face in detail, from the second bake (tier B).
  // (Taller by less than shorter: at 0.6 the full height read as a domed, egg-shaped skull.)
  foreheadHeight: [["forehead-scale-vert-decr", -1, 0.6], ["forehead-scale-vert-incr", 1, 0.35]],
  foreheadSlope: [["forehead-trans", ["backward", "forward"], 0.6]],
  skullBack: [["head-back-scale-depth", ["decr", "incr"], 0.5]],
  eyeHeight: [["eye-trans-vert", ["down", "up"], 0.5]],
  eyeDepth: [["eye-push1", ["in", "out"], 0.6]],
  noseHeight: [["nose-trans-vert", ["down", "up"], 0.4]],
  nostrilTilt: [["nose-nostrils-angle", ["down", "up"], 0.6]],
  earHeight: [["ear-trans-vert", ["down", "up"], 0.5]],
  earAngle: [["ear-wing", ["decr", "incr"], 0.7]],
  earTilt: [["ear-rot", ["backward", "forward"], 0.5]],
  earLobe: [["ear-lobe", ["decr", "incr"], 0.8]],
  dimples: [["dimples-in", 1, 1]],
  chinCleft: [["chin-cleft-incr", 1, 1]],
  earPoint: [["ear-shape-pointed", 1, 1]],
  outlineLong: [["head-rectangular", 1, 0.6]],
  outlineTriangle: [["head-triangular", 1, 0.6]],
};

/** Shape keys that only the feminine frame carries (MakeHuman's breast targets, times gender.female). */
const FEMININE_ONLY: ReadonlySet<ShapeKey> = new Set<ShapeKey>(["breastLift", "breastSpacing", "breastShape"]);

/** Face targets every person of a frame carries, under the face sliders. */
export const HOUSE_FACE: Record<"feminine" | "masculine", Record<string, number>> = {
  // Larger almond eyes whose upper lid covers the top of the iris; a short, narrow nose with a
  // neat tip; full lips with a clear bow; a soft oval with full cheeks over a neat chin.
  // (No inverted-triangle, cheek-hollowing or chin-bone narrowing: with the jaw slider low they
  // pinched the lower face into a muzzle round the mouth.)
  feminine: {
    "eye-scale-incr": 0.5,
    // (The upper lid rests on the top of the iris and the outer corner lifts: without them the eyes
    // stared round, white showing above the iris.)
    // (Only a touch over the top of the iris: at 1 with eye-height2-decr 0.35 on top the eyes read
    // half-lidded, drowsy and sullen.)
    // (Then back over the top of the iris: with the lid only touching it every face stared.)
    "eye-height1-decr": 0.9,
    // (Then lower again, over the top eighth of the iris, with a smaller house eye (1.45, was 1.52):
    // round and opened wide, the eyes read bulging and pasted on, white all round the iris.)
    "eye-height2-decr": 0.32,
    // (The lower lid a little higher, over the bottom edge of the iris, so no white rings it.)
    "eye-height3-decr": 0.35,
    "eye-corner2-up": 0.6,
    "eye-bag-decr": 0.8,
    "nose-scale-vert-decr": 0.6,
    // (A shorter midface and a rounder, fuller lower face, as face_ref_f: the mouth closer under the
    // nose, the chin shorter, fuller cheeks. Without them the feminine faces read long and plain.)
    "mouth-trans-up": 0.3,
    "cheek-volume-incr": 0.4,
    "nose-volume-decr": 0.3,
    "nose-point-width-decr": 0.4,
    "nose-nostrils-width-decr": 0.3,
    "nose-flaring-decr": 0.3,
    "nose-hump-decr": 0.4,
    "nose-point-up": 0.3,
    // (The lower lip fuller and a little taller, so the mouth rests soft and full, not pressed.)
    "upperlip-volume-incr": 0.5,
    "lowerlip-volume-incr": 0.75,
    "lowerlip-height-incr": 0.3,
    "cupidsbow-incr": 0.6,
    // (A relaxed mouth: wider, the lips resting together rather than the upper pushed out over a
    // tight lower; tighter and narrower, the feminine faces read stiff and pursed.)
    // (A touch narrower and less lifted again: wide and turned up, the mouth read stretched and tight.)
    "mouth-scale-horiz-incr": 0.15,
    // (The corners sit level to a touch up, at rest: at 0.7 they still read turned down and sulky.)
    "mouth-angles-up": 0.8,
    "chin-width-decr": 0.2,
    "chin-height-decr": 0.4,
    "head-scale-horiz-decr": 0.15,
    "chin-prominent-incr": 0.2,
    "mouth-depth-backward": 0.7,
    "mouth-scale-depth-decr": 0.8,
    "cheek-inner-incr": 0.4,
    "cheek-bones-incr": 0.15,
    "head-fat-decr": 0.2,
    "head-oval": 0.6,
  },
  // A lean face: open almond eyes under a straight brow, a straight nose with a rounded tip and
  // neat wings, natural lips close under it, flat cheeks, and a clean jaw tapering to a firm chin.
  // (No jaw-corner or square-head targets here: on this mesh they read as jowls and a box.)
  masculine: {
    // (Almond, not round: at eye-scale 0.95 with the lids opened wide the eyes stared and bulged.
    // The upper lid comes down over the top of the iris, and the outer corner lifts a little.)
    // (Open almonds a step larger than before, the lid touching only the top of the iris: at
    // eye-scale 0.8 with the lid at 0.9 they read small and heavy-lidded at game distance.)
    // (Then the lid back over the top of the iris: opened to just touch it, with a larger iris, the
    // eyes stared bug-eyed; face_ref_m's are calm and a little hooded.)
    // (Then opened a step again, with a larger house eye (HOUSE_STYLE.eyes): with the lid at 0.9 and
    // the lower lid at 0.5 they read small, sleepy and half-closed next to face_ref_m.)
    "eye-scale-incr": 1,
    // (Opened only a step past where they were, 0.1 / 0.9 / 0.5 with a 1.32 house eye: opened to
    // 0.55 / 0.5 / 0.2 with a 1.48 eye, they sat in pale lid patches on a flat face.)
    "eye-height2-incr": 0.2,
    "eye-height1-decr": 0.8,
    // (The lower lid higher, over the bottom edge of the iris: low, it left a heavy roll and a
    // white rim under the iris, a goggled look at game distance.)
    "eye-height3-decr": 0.45,
    "eye-corner2-up": 0.25,
    "eye-eyefold-angle-up": 0.2,
    "eye-bag-decr": 0.8,
    // (A straight nose of natural length with a defined, rounded tip and wings: the shortened,
    // pinched nose of earlier passes read blunt and small.)
    // (Narrower at the bridge, tip and wings than MakeHuman's: at its own width it read a broad bulb.)
    // (Narrower again, with the base lifted a little, so the tip reads defined and not a blunt ball.)
    "nose-point-width-decr": 1,
    "nose-volume-decr": 0.6,
    "nose-scale-horiz-decr": 0.5,
    "nose-nostrils-width-decr": 0.5,
    "nose-base-up": 0.3,
    "nose-hump-decr": 0.3,
    "nose-flaring-decr": 0.6,
    "nose-width1-decr": 0.6,
    // (Back to the narrower head and tapered jaw it had: a fifth wider, with the jaw untapered and the
    // hollows under the cheekbones filled, the masculine face read pudgy, flat and lumpy, its
    // cheekbones bulging out of the outline at the temple.)
    "head-scale-horiz-decr": 0.1,
    "head-scale-vert-decr": 0.45,
    "forehead-temple-incr": 0.5,
    // (Little cheek-bone and some oval: more bone bent the outline at mid-cheek into a box.)
    "cheek-bones-incr": 0.1,
    "head-oval": 0.35,
    // The lower face tapers from the cheekbones to a firm chin, with the jaw angle defined and the
    // soft fill beside the mouth (the jowl corners) taken in.
    "head-invertedtriangular": 0.6,
    "chin-bones-incr": 0.3,
    "chin-prominent-incr": 0.6,
    "mouth-depth-backward": 0.3,
    "mouth-trans-up": 0.3,
    // (The chin kept at its own width, so it reads square and firm, not pointed; the soft fill
    // under the cheekbones and along the jaw taken in further, the jaw line raised.)
    "chin-height-decr": 0.6,
    "chin-jaw-drop-decr": 1,
    "cheek-inner-decr": 0.8,
    "cheek-volume-decr": 0.85,
    "cheek-trans-up": 0.4,
    "head-fat-decr": 0.7,
    "eyebrows-trans-forward": 0.15,
    "eyebrows-height-up": 0.6,
    // Natural lips, as wide as the gap between the pupils, the upper a little thinner than the lower,
    // the corners level.
    // (Not thinner: a thinner upper lip pressed the mouth into a tight, flat seam.)
    // (Then the lower lip fuller than the upper, as in face_ref_m: with the upper at full volume
    // the mouth read as a pale slab.)
    "upperlip-volume-incr": 0.5,
    "upperlip-height-incr": 0.3,
    "lowerlip-volume-incr": 0.85,
    "lowerlip-height-incr": 0.3,
    "cupidsbow-incr": 0.7,
    "mouth-scale-horiz-incr": 0.3,
    "mouth-angles-up": 0.5,
  },
};

/**
 * Hearth's house body over MakeHuman's average, before the sliders: longer legs and a narrower
 * waist over the hips for the feminine frame, broader shoulders over a trimmer waist for the
 * masculine, so the default people read long-limbed rather than boxy.
 */
export const HOUSE_BODY: Record<"feminine" | "masculine", Record<string, number>> = {
  feminine: { "upperleg-height-incr": 0.95, "lowerleg-height-incr": 0.95, "waist-circ-decr": 0.3, "hips-circ-incr": 0.12 },
  masculine: { "shoulder-dist-incr": 0.6, "upperleg-height-incr": 0.35, "lowerleg-height-incr": 0.3, "waist-circ-decr": 0.15 },
};

/** Weight of every shape target (and the closed rest mouth) for a look. */
export function lookWeights(look: ShapeLook): Map<string, number> {
  const out = new Map<string, number>();
  const put = (name: string, w: number) => {
    if (w) out.set(name, (out.get(name) ?? 0) + w);
  };
  const male = FRAME_GENDER[look.frame];
  const gender = { female: 1 - male, male };
  // (Hearth's lowest muscle is MakeHuman's 0.25, not 0: below that MakeHuman's bodies go soft
  // and paunchy, and the muscle slider would read as weight.)
  const muscle = levels(Math.max(macroValue(look.muscle), 0.25 + 0.625 * look.muscle));
  const weight = levels(macroValue(look.weight));
  // MakeHuman's weight macro moves the belly only a few centimetres; Hearth's weight slider also
  // takes the waist in or out, so a heavy and a slight person read apart at a glance.
  const heft = (look.weight - 0.4) / (look.weight >= 0.4 ? 0.6 : 0.4);
  put(heft >= 0 ? "waist-circ-incr" : "waist-circ-decr", Math.abs(heft) * (heft >= 0 ? 0.8 : 0.4));
  for (const g of ["female", "male"] as const) {
    put(`race-${g}`, gender[g]);
    for (const m of ["min", "average", "max"] as const)
      for (const w of ["min", "average", "max"] as const) {
        if (m === "average" && w === "average") continue;
        put(`universal-${g}-${m}muscle-${w}weight`, gender[g] * muscle[m] * weight[w]);
      }
  }
  // Breasts: MakeHuman's BreastSize macro on the chest slider (firmness average).
  const cup = levels(look.chest);
  for (const m of ["min", "average", "max"] as const)
    for (const w of ["min", "average", "max"] as const)
      for (const c of ["min", "max"] as const) put(`breast-${m}muscle-${w}weight-${c}cup`, gender.female * muscle[m] * weight[w] * cup[c]);
  // Hearth's house face over MakeHuman's neutral one, before the sliders: larger eyes, a
  // smaller nose, and a softer feminine and a squarer masculine outline.
  for (const [name, w] of Object.entries(HOUSE_FACE.feminine)) put(name, gender.female * w);
  for (const [name, w] of Object.entries(HOUSE_FACE.masculine)) put(name, gender.male * w);
  for (const [name, w] of Object.entries(HOUSE_BODY.feminine)) put(name, gender.female * w);
  for (const [name, w] of Object.entries(HOUSE_BODY.masculine)) put(name, gender.male * w);
  // A masculine chest is the pectoral muscle.
  const chest = 2 * look.chest - 1;
  put(chest < 0 ? "pectoral-decr" : "pectoral-incr", gender.male * Math.abs(chest));
  for (const [key, drives] of Object.entries(SLIDER_TARGETS) as [ShapeKey, Drive[]][]) {
    const value = (look as Partial<Record<ShapeKey, number>>)[key];
    // (A key the look does not carry is untouched: a plain Appearance has none of the extra keys.)
    if (typeof value !== "number" || !Number.isFinite(value)) continue;
    // Bipolar keys centre on 0.5; unipolar keys (outlines, dimples...) start at 0.
    const v = UNIPOLAR.has(key) ? Math.min(1, Math.max(0, value)) : 2 * Math.min(1, Math.max(0, value)) - 1;
    const k = FEMININE_ONLY.has(key) ? gender.female : 1;
    for (const drive of drives) {
      if (Array.isArray(drive[1])) put(`${drive[0]}-${v < 0 ? drive[1][0] : drive[1][1]}`, Math.abs(v) * drive[2] * k);
      else if (Math.sign(v) === drive[1]) put(drive[0], Math.abs(v) * drive[2] * k);
    }
  }
  // MakeHuman's neutral face rests with the lips a little apart (a masculine one more so).
  // A touch of the jaw unit run backwards closes them; the jaw move opens from there.
  put("expr-jaw", -(0.12 + 0.13 * male));
  return out;
}

// ------------------------------------------------------------ morphing

/** The animated morphs, in this order on the geometry: Hearth's six face moves, then the blink. */
export const HUMAN_MOVES = ["jaw", "smile", "frown", "browUp", "browDown", "pucker", "blink"] as const;
export type HumanMove = (typeof HUMAN_MOVES)[number];
/** How each move is made from the baked expression units. */
export const MOVE_UNITS: Record<HumanMove, [string, number][]> = {
  jaw: [["expr-jaw", 1]],
  // (MakeHuman's corner puller alone digs a hard fold from nose to mouth; part of the lift comes
  // from the corners' own shape target and a little cheek fill, so the smile stays soft.)
  // (Less of the puller and the corner lift, and more width: at 0.6 of each the folds dug hard and
  // the mouth curled into a U; a smile mostly widens the mouth and lifts its corners up and out.)
  // (No corner-lift target at all: over the house face's own lifted corners it curled the mouth
  // into a U. The smile widens, rises a little as a whole and lifts the cheeks; the lower lip thins
  // as it stretches.)
  // (Then the smile carried in the cheeks and eyes: the cheeks fill and rise, the lower lids lift a
  // little, and the corners come up only gently; a smile made of the mouth alone stretched it into a
  // thin banana or a flat line.)
  smile: [["expr-smile", 0.35], ["mouth-scale-horiz-incr", 0.6], ["cheek-volume-incr", 0.5], ["cheek-trans-up", 0.6], ["mouth-trans-up", 0.2], ["eye-height3-decr", 0.6], ["mouth-angles-up", 0.5], ["upperlip-volume-decr", 0.2]],
  frown: [["expr-frown", 1], ["expr-browDown", 0.4]],
  // (MakeHuman's brow raise furrows the forehead hard; a little over its unit lifts the brows
  // well without ridging it.)
  browUp: [["expr-browUp", 1.15]],
  browDown: [["expr-browDown", 1]],
  // (Pursing alone on an open jaw rolls the lips out; pursed lips also thin, turn in and draw the
  // corners toward the middle, so the mouth rounds into a small "o" instead of opening.)
  // (MakeHuman's pursing unit pushes the lips out into a ring, so only a little of it; the rest is
  // thinner lips and the corners drawn well in, with the opening a little taller than wide.)
  // (The corners come in further and the opening is taller, so over the small jaw drop the mouth is
  // a small dark oval rather than a wide slit; the teeth go back out of sight with it, build.ts.)
  // (Less of the pursing unit and a shorter opening again: the lips everted into a pink funnel.)
  // (The lower lip thinner and shorter, not the mouth squeezed narrow: squeezed to 2.2 the lower lip
  // stood out below the opening as a long pink tongue. A touch of the jaw is part of the move, so the
  // lips part into an oval of their own.)
  pucker: [["expr-pucker", 0.1], ["upperlip-volume-decr", 1], ["lowerlip-volume-decr", 2], ["lowerlip-height-decr", 2], ["mouth-scale-horiz-decr", 1.6], ["expr-jaw", 0.06]],
  // (The house face opens the eyes wider than the closure unit was made for; a little of the
  // lids-height target run with it brings the margins together.)
  blink: [["expr-blink", 1], ["eye-height2-decr", 0.35]],
};

export type MorphedHuman = {
  asset: HumanAsset;
  /** Welded positions in metres, rest A-pose, soles on y = 0. */
  positions: Float32Array;
  /** Welded smooth normals. */
  normals: Float32Array;
  /** Joint and landmark points (asset.header.joints order) in metres, same frame as positions. */
  joints: Float32Array;
  /** Height from sole to crown, before Hearth's height scale. */
  height: number;
  weights: Map<string, number>;
  /** Per welded vertex, 0..1: how much of it is the front of the face, whose shading normals are softened. */
  faceMask: Float32Array;
  /** The airbrushed face (see airbrushField): a low-frequency normal per vertex and how far to turn to it. */
  airbrush?: Airbrush;
};
export type Airbrush = { normals: Float32Array; weight: Float32Array };

/** Add `amount` of target `t` into welded positions and joint points. */
function addTarget(asset: HumanAsset, t: number, amount: number, positions: Float32Array, joints?: Float32Array): void {
  const { offset, count, scale } = asset.targets[t];
  const k = amount * scale;
  const index = asset.targetIndex, delta = asset.targetDelta;
  for (let e = offset; e < offset + count; e++) {
    const v = index[e] * 3, d = e * 3;
    positions[v] += delta[d] * k;
    positions[v + 1] += delta[d + 1] * k;
    positions[v + 2] += delta[d + 2] * k;
  }
  if (joints) {
    const nj = asset.header.joints.length;
    const table = asset.targetJoints;
    for (let i = 0; i < nj * 3; i++) joints[i] += table[t * nj * 3 + i] * amount;
  }
}

export function morphHuman(look: ShapeLook, asset: HumanAsset = humanAsset()): MorphedHuman {
  const positions = Float32Array.from(asset.positions);
  const joints = Float32Array.from(asset.jointBase);
  const weights = lookWeights(look);
  for (const [name, w] of weights) {
    const t = asset.targetByName.get(name);
    if (t === undefined) throw new Error(`human.bin has no target ${name}`);
    addTarget(asset, t, w, positions, joints);
  }
  const fem = look.frame === "feminine";
  const faceMask = smoothFace(asset, positions, joints, fem ? FACE_SMOOTH.feminine : 1);
  // Stand on the soles.
  let sole = Infinity, crown = -Infinity;
  for (let i = 1; i < positions.length; i += 3) {
    if (positions[i] < sole) sole = positions[i];
    if (positions[i] > crown) crown = positions[i];
  }
  for (let i = 1; i < positions.length; i += 3) positions[i] -= sole;
  for (let i = 1; i < joints.length; i += 3) joints[i] -= sole;
  return { asset, positions, normals: weldedNormals(asset, positions, faceMask), joints, height: crown - sole, weights, faceMask };
}

/** Welded vertex neighbours (compressed rows: `start[v]..start[v+1]` into `list`). */
const neighbourCache = new WeakMap<HumanAsset, { start: Uint32Array; list: Uint16Array }>();
function neighbours(asset: HumanAsset): { start: Uint32Array; list: Uint16Array } {
  let hit = neighbourCache.get(asset);
  if (hit) return hit;
  const n = asset.header.welded;
  const sets: Set<number>[] = Array.from({ length: n }, () => new Set());
  const { index, remap } = asset;
  for (let t = 0; t < index.length; t += 3) {
    const a = remap[index[t]], b = remap[index[t + 1]], c = remap[index[t + 2]];
    sets[a].add(b).add(c);
    sets[b].add(a).add(c);
    sets[c].add(a).add(b);
  }
  const start = new Uint32Array(n + 1);
  for (let v = 0; v < n; v++) start[v + 1] = start[v] + sets[v].size;
  const list = new Uint16Array(start[n]);
  for (let v = 0; v < n; v++) list.set([...sets[v]], start[v]);
  hit = { start, list };
  neighbourCache.set(asset, hit);
  return hit;
}

/** Per welded vertex, how much of it is the head's skin (its head-bone weight; 0 inside the sockets and mouth). */
const faceCache = new WeakMap<HumanAsset, Float32Array>();
function faceSkin(asset: HumanAsset): Float32Array {
  let hit = faceCache.get(asset);
  if (hit) return hit;
  const n = asset.header.welded;
  hit = new Float32Array(n);
  const head = asset.header.bones.indexOf("head");
  // (Summed over the four slots: unused slots are padded with bone index 4, the head, at weight 0,
  // and taking the last match zeroed nearly the whole face, so the smoothing never reached it.)
  for (let v = 0; v < n; v++) {
    let w = 0;
    for (let k = 0; k < 4; k++) if (asset.skinIndex[v * 4 + k] === head) w += asset.skinWeight[v * 4 + k] / 255;
    hit[v] = w * w;
  }
  const regions = asset.header.regions;
  for (let r = 0; r < asset.remap.length; r++) {
    const name = regions[asset.region[r]];
    if (name !== "head" && name !== "body") hit[asset.remap[r]] = 0;
  }
  faceCache.set(asset, hit);
  return hit;
}

/**
 * The references' faces are airbrushed: smooth planes from brow to jaw. MakeHuman's face, with
 * several targets summed, carries small lumps over the cheeks, under the eyes, beside the nose
 * and round the mouth. A few rounds of Taubin smoothing (a Laplacian step in, a slightly larger
 * one back out, so the head does not shrink) take out those lumps and keep the larger forms.
 * The lids, which must hug the eyeball, are left alone, and the lips only lightly softened.
 */
function smoothFace(asset: HumanAsset, positions: Float32Array, joints: Float32Array, strength = 1): Float32Array {
  const { start, list } = neighbours(asset);
  const skin = faceSkin(asset);
  const n = asset.header.welded;
  const eyes = ["eyeL", "eyeR"].map((name) => asset.joint[name] * 3).map((j) => [joints[j], joints[j + 1], joints[j + 2]]);
  // The middle of the line between the lips. (Not MakeHuman's mouth joint, which sits nearly 4 cm
  // lower, in the chin: the lips' lightly smoothed patch lay over the chin, which kept MakeHuman's
  // small forms and a seam round them, and the lips were smoothed flat.)
  const mouthAt = [0, 0, 0];
  for (const v of asset.landmarks.lipLoop) for (let k = 0; k < 3; k++) mouthAt[k] += positions[v * 3 + k] / asset.landmarks.lipLoop.length;
  const mask = new Float32Array(n);
  const ease = (a: number, b: number, x: number) => {
    const t = Math.min(1, Math.max(0, (x - a) / (b - a)));
    return t * t * (3 - 2 * t);
  };
  // The tip of the nose: the face's most forward point between the eyes and the mouth.
  const tip = [0, 0, -Infinity];
  for (let v = 0; v < n; v++) {
    const x = positions[v * 3], y = positions[v * 3 + 1], z = positions[v * 3 + 2];
    if (skin[v] > 0 && Math.abs(x - mouthAt[0]) < 0.004 && y < eyes[0][1] - 0.01 && y > mouthAt[1] + 0.008 && z > tip[2]) tip.splice(0, 3, x, y, z);
  }
  const active: number[] = [];
  for (let v = 0; v < n; v++) {
    if (skin[v] <= 0) continue;
    const x = positions[v * 3], y = positions[v * 3 + 1], z = positions[v * 3 + 2];
    let m = skin[v] * strength;
    // Only the face: the ears and the back of the head keep their forms.
    m *= ease(eyes[0][2] - 0.075, eyes[0][2] - 0.055, z);
    // Below the eye the smoothing reaches closer in, to the lower lid's own roll, which otherwise
    // stands out as a puffy bag under a larger eye; the upper lid and the corners are left alone.
    for (const e of eyes) {
      const below = ease(0.002, 0.008, e[1] - y) * ease(0.017, 0.011, Math.abs(x - e[0]));
      const [r0, r1] = [0.0165 + (FACE_SMOOTH.lowLid[0] - 0.0165) * below, 0.026 + (FACE_SMOOTH.lowLid[1] - 0.026) * below];
      m *= ease(r0, r1, Math.hypot(x - e[0], (y - e[1]) * 1.2, z - e[2]));
    }
    // The lips keep their edges and bow; only their surroundings are evened out.
    m *= 0.35 + 0.65 * ease(FACE_SMOOTH.lips[0], FACE_SMOOTH.lips[1], Math.hypot((x - mouthAt[0]) * FACE_SMOOTH.lips[2], y - mouthAt[1], (z - mouthAt[2]) * 0.5));
    // So do the tip and wings of the nose, and the jaw's edge below the cheek: smoothed with the
    // rest, the crease round each wing and the angle of the jaw melted into soft, rounded masses.
    m *= 1 - FACE_SMOOTH.keep * (1 - ease(0.011, 0.02, Math.hypot(x - tip[0], (y - tip[1]) * 1.3, (z - tip[2]) * 0.8)));
    // (The jaw's edge is no longer spared: with stronger smoothing the edge of that spared patch
    // stood as a crease from each mouth corner down to the jaw, a muzzle box round the mouth.)
    if (m > 0) {
      mask[v] = m;
      active.push(v);
    }
  }
  const step = new Float32Array(n * 3);
  const pass = (k: number) => {
    for (const v of active) {
      let sx = 0, sy = 0, sz = 0;
      const a = start[v], b = start[v + 1];
      for (let i = a; i < b; i++) {
        const u = list[i] * 3;
        sx += positions[u];
        sy += positions[u + 1];
        sz += positions[u + 2];
      }
      const c = 1 / (b - a), w = k * mask[v];
      step[v * 3] = (sx * c - positions[v * 3]) * w;
      step[v * 3 + 1] = (sy * c - positions[v * 3 + 1]) * w;
      step[v * 3 + 2] = (sz * c - positions[v * 3 + 2]) * w;
    }
    for (const v of active) {
      positions[v * 3] += step[v * 3];
      positions[v * 3 + 1] += step[v * 3 + 1];
      positions[v * 3 + 2] += step[v * 3 + 2];
    }
  };
  for (let i = 0; i < FACE_SMOOTH.rounds; i++) {
    pass(0.5);
    pass(-0.53);
  }
  // The shading is softened over the whole front of the face, the lids and lips included, so the
  // light turns over it as over an airbrushed form; the silhouette keeps the mesh's own shape.
  // Round each eye the shading is softened further (the part of the mask over 1, see softenNormals):
  // the lower lid's roll, the groove below it and the fold above drew a dark ring round the eye at
  // game distance, like a pair of glasses, even where the close-up read smooth.
  const radius = asset.joint.eyeTopL !== undefined ? Math.hypot(...[0, 1, 2].map((k) => joints[asset.joint.eyeTopL * 3 + k] - eyes[0][k])) : 0.012;
  const [ringIn, ringOut] = FACE_SMOOTH.eyeRing;
  const shade = new Float32Array(n);
  for (let v = 0; v < n; v++) {
    if (skin[v] <= 0) continue;
    const x = positions[v * 3], y = positions[v * 3 + 1], z = positions[v * 3 + 2];
    shade[v] = skin[v] * strength * ease(eyes[0][2] - 0.075, eyes[0][2] - 0.055, z);
    let ring = 0;
    for (const e of eyes) {
      const d = Math.hypot(x - e[0], (y - e[1]) * 1.1, z - e[2]) - radius;
      ring = Math.max(ring, ease(ringIn - 0.003, ringIn + 0.001, d) * (1 - ease(ringOut - 0.006, ringOut, d)));
    }
    shade[v] += ring * skin[v];
  }
  return shade;
}
/**
 * How hard the face is smoothed (rounds of Taubin smoothing, and of normal softening); the studio
 * tunes it with ?smooth=, ?nsmooth= and ?fsmooth=. A feminine face is smoothed at `feminine` of the
 * strength: at full strength its cheekbones, jaw and the turn from nose to cheek melted into one
 * soft, puffy mass.
 */
export const FACE_SMOOTH = {
  // (Stronger again, 24 rounds of each and the feminine face at 0.85: at 14 and 0.75 the cheeks,
  // forehead and chin still carried MakeHuman's small real-life forms, not airbrushed planes.)
  rounds: 24,
  /** How much of the smoothing the nose tip and wings and the jaw's edge are spared, 0..1; studio ?keep=. */
  keep: 0.6,
  /** The lips' lightly smoothed patch: from and to this far from the mouth (metres), and the weight of the sideways distance; studio ?lips=. */
  lips: [0.006, 0.016, 0.55] as [number, number, number],
  normals: 24,
  feminine: 0.85,
  lowLid: [0.012, 0.0165] as [number, number],
  /** How far the under-eye is flattened (masculine, feminine), 0..1; studio ?undereye=m:f. */
  underEye: [1, 0.85] as [number, number],
  /**
   * The under-eye patch below each eye centre (metres, before the house style): its centre's drop,
   * half-width, half-height and where it starts below the centre; then where its edge starts to fade
   * (0..1), the rounds, and the mode (-1: all three axes evenly; 0..1: depth only, weighted that much
   * toward upright edges). Studio ?uepatch=.
   */
  underEyePatch: [0.02, 0.021, 0.016, 0.0045, 0.55, 40, -1] as number[],
  /** The ring round each eye whose shading is softened further: from and to this far out of the eyeball (metres), and how many more rounds; studio ?eyering=in:out:rounds. */
  eyeRing: [0.002, 0.02, 24] as [number, number, number],
};

/**
 * MakeHuman's lower lid stands about 4 mm proud of the eyeball, and below it the face falls into a
 * groove (the tear trough) before rising onto the cheek: under a larger house eye that reads as a
 * puffy bag over a dark crease. The references' under-eye is one flat plane from the lash line to
 * the cheek. Over a patch below each eye the skin is relaxed toward a membrane spanning its rim,
 * Jacobi rounds of a Laplacian with the lid's seam to the eyeball pinned. It runs after the house
 * style has grown the eye (person.ts): run before, the larger eye grew the lid's roll back into a bag.
 * (Depth only, as an earlier pass did, left the bag's crease and rippled; all three axes together
 * even it out.)
 */
export function relaxUnderEye(m: MorphedHuman, scale: number, feminine: boolean): void {
  flattenUnderEye(m.asset, m.positions, m.joints, faceSkin(m.asset), FACE_SMOOTH.underEye[feminine ? 1 : 0], scale);
}
function flattenUnderEye(asset: HumanAsset, positions: Float32Array, joints: Float32Array, skin: Float32Array, strength: number, scale = 1): void {
  if (strength <= 0) return;
  const { start, list } = neighbours(asset);
  const n = asset.header.welded;
  const [drop, rx, ry, top, soft = 0.55, rounds = 120, upright = 1] = FACE_SMOOTH.underEyePatch.map((v, i) => (i < 4 ? v * scale : v));
  const ease = (a: number, b: number, x: number) => {
    const t = Math.min(1, Math.max(0, (x - a) / (b - a)));
    return t * t * (3 - 2 * t);
  };
  const mask = new Float32Array(n);
  const pinned = new Set<number>([...asset.landmarks.eyeLoopL, ...asset.landmarks.eyeLoopR]);
  const active: number[] = [];
  for (const [name, side] of [["eyeL", 1], ["eyeR", -1]] as const) {
    const j = asset.joint[name] * 3;
    const ex = joints[j], ey = joints[j + 1], ez = joints[j + 2];
    for (let v = 0; v < n; v++) {
      if (skin[v] <= 0 || pinned.has(v)) continue;
      // (side: + is toward the outer corner; the patch reaches a little further out than in.)
      const dx = (positions[v * 3] - ex) * side, dy = positions[v * 3 + 1] - ey, dz = positions[v * 3 + 2] - ez;
      if (dz < -0.004) continue;
      const q = Math.hypot((dx - 0.0015) / rx, (dy + drop) / ry);
      const m = (1 - ease(soft, 1, q)) * ease(-top, -top - 0.0035, dy) * skin[v];
      if (m > 0) {
        mask[v] = Math.max(mask[v], m * strength);
        active.push(v);
      }
    }
  }
  // Neighbours weigh by how upright the edge between them is: the depth is evened out down each
  // column from the lid to the cheek, so the face keeps its curve round from the nose to the temple.
  const weight = new Float32Array(list.length);
  for (const v of active)
    for (let i = start[v]; i < start[v + 1]; i++) {
      const u = list[i];
      const dx = positions[u * 3] - positions[v * 3], dy = positions[u * 3 + 1] - positions[v * 3 + 1];
      weight[i] = upright > 0 ? upright * (dy * dy) / (dx * dx + dy * dy + 1e-12) + (1 - upright) : 1;
    }
  for (const axis of upright < 0 ? [0, 1, 2] : [2]) {
    const z = new Float32Array(n);
    for (let v = 0; v < n; v++) z[v] = positions[v * 3 + axis];
    const next = Float32Array.from(z);
    for (let round = 0; round < rounds; round++) {
      for (const v of active) {
        let s = 0, w = 0;
        for (let i = start[v]; i < start[v + 1]; i++) {
          s += z[list[i]] * weight[i];
          w += weight[i];
        }
        if (w > 1e-6) next[v] = z[v] + (s / w - z[v]) * mask[v] * 0.9;
      }
      for (const v of active) z[v] = next[v];
    }
    for (const v of active) positions[v * 3 + axis] = z[v];
  }
}

/** Area-weighted smooth normals on the welded mesh, so uv seams do not show. */
export function weldedNormals(asset: HumanAsset, positions: Float32Array, soften?: Float32Array, airbrush?: Airbrush): Float32Array {
  const normals = new Float32Array(positions.length);
  const { index, remap } = asset;
  for (let t = 0; t < index.length; t += 3) {
    const a = remap[index[t]] * 3, b = remap[index[t + 1]] * 3, c = remap[index[t + 2]] * 3;
    const ux = positions[b] - positions[a], uy = positions[b + 1] - positions[a + 1], uz = positions[b + 2] - positions[a + 2];
    const vx = positions[c] - positions[a], vy = positions[c + 1] - positions[a + 1], vz = positions[c + 2] - positions[a + 2];
    const nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
    // (Unrolled: this runs once per face move on every build.)
    normals[a] += nx;
    normals[a + 1] += ny;
    normals[a + 2] += nz;
    normals[b] += nx;
    normals[b + 1] += ny;
    normals[b + 2] += nz;
    normals[c] += nx;
    normals[c + 1] += ny;
    normals[c + 2] += nz;
  }
  for (let i = 0; i < normals.length; i += 3) {
    const l = Math.hypot(normals[i], normals[i + 1], normals[i + 2]) || 1;
    normals[i] /= l;
    normals[i + 1] /= l;
    normals[i + 2] /= l;
  }
  if (soften) softenNormals(asset, normals, soften);
  if (airbrush) {
    const { normals: low, weight } = airbrush;
    for (let v = 0; v < weight.length; v++) {
      const w = weight[v];
      if (w <= 0) continue;
      const i = v * 3;
      const x = normals[i] + (low[i] - normals[i]) * w, y = normals[i + 1] + (low[i + 1] - normals[i + 1]) * w, z = normals[i + 2] + (low[i + 2] - normals[i + 2]) * w;
      const l = Math.hypot(x, y, z) || 1;
      normals[i] = x / l;
      normals[i + 1] = y / l;
      normals[i + 2] = z / l;
    }
  }
  return normals;
}

/**
 * The references' faces are lit as one simple airbrushed form: forehead, cheeks and chin turn
 * from the light as smooth planes, and only the lids, the nose and the lips carry their own
 * shading. Smoothing the mesh itself harder never got there (MakeHuman's real-life forms are
 * larger than a smoothing step can reach without melting the features). Instead the face's shading
 * normals are taken from a heavily relaxed copy of the head, a smooth egg with the face's broad
 * planes, and every vertex outside the lids, the nose and the lips turns fully onto it.
 * Run on the final rest positions (person.ts); the face moves keep the same field.
 */
export function airbrushField(m: MorphedHuman, feminine: boolean): Airbrush {
  const { asset, positions } = m;
  const skin = faceSkin(asset);
  const n = asset.header.welded;
  const ease = (a: number, b: number, x: number) => {
    const t = Math.min(1, Math.max(0, (x - a) / (b - a)));
    return t * t * (3 - 2 * t);
  };
  const eye = jointOf(m, "eyeL");
  // The mouth: the middle of the line between the lips. (Not the mouth joint, which after the trunk
  // and head are reshaped sits some 4 cm below the lips: the lips' mask never reached them, and the
  // airbrush flattened them into a painted sticker.)
  const mouth: [number, number, number] = [0, 0, 0];
  for (const v of asset.landmarks.lipLoop) for (let a = 0; a < 3; a++) mouth[a] += positions[v * 3 + a] / asset.landmarks.lipLoop.length;
  // The region relaxed: the skin of the head, front and sides.
  const region: number[] = [];
  for (let v = 0; v < n; v++) if (skin[v] > 0.05) region.push(v);
  // The insides of the mouth and the sockets are left out of the averaging altogether (not held
  // fixed): held, they anchor the lips and lids deep in the head and the relaxed face keeps its muzzle.
  const inside = new Uint8Array(n);
  const regions = asset.header.regions;
  for (let r = 0; r < asset.remap.length; r++) {
    const name = regions[asset.region[r]];
    if (name !== "head" && name !== "body") inside[asset.remap[r]] = 1;
  }
  // The shading normal of the airbrushed form is the head's own surface direction averaged over a
  // ball a few centimetres across (area-weighted, Gaussian), so the muzzle, the cheek pads and the
  // chin's corners melt into one rounded form. (Not by relaxing the mesh, which drags its vertices
  // sideways and crumples it, and not by diffusing normals along the mesh: round the mouth the mesh
  // is so fine that a few hundred rounds still reached only a centimetre, and the muzzle stayed a box.)
  const raw = new Float32Array(n * 3);
  {
    const { index, remap } = asset;
    for (let t = 0; t < index.length; t += 3) {
      const a = remap[index[t]], b = remap[index[t + 1]], c = remap[index[t + 2]];
      if (inside[a] || inside[b] || inside[c] || (skin[a] <= 0.05 && skin[b] <= 0.05 && skin[c] <= 0.05)) continue;
      const ux = positions[b * 3] - positions[a * 3], uy = positions[b * 3 + 1] - positions[a * 3 + 1], uz = positions[b * 3 + 2] - positions[a * 3 + 2];
      const vx = positions[c * 3] - positions[a * 3], vy = positions[c * 3 + 1] - positions[a * 3 + 1], vz = positions[c * 3 + 2] - positions[a * 3 + 2];
      const nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
      for (const v of [a, b, c]) {
        raw[v * 3] += nx;
        raw[v * 3 + 1] += ny;
        raw[v * 3 + 2] += nz;
      }
    }
  }
  // How far each vertex turns onto the relaxed form: all of the front of the face, but none of the
  // lids, little of the lips and only part of the nose, which keep their crisp edges.
  const weight = new Float32Array(n);
  // The front of the face before the lids, lips and nose are spared: the broad form is worked out over
  // all of it, so a closed lid can be shaded as a smooth part of the socket (humanGeometry).
  const front = new Float32Array(n);
  const near = (v: number, loop: Uint16Array): number => {
    let d = Infinity;
    const x = positions[v * 3], y = positions[v * 3 + 1], z = positions[v * 3 + 2];
    for (const u of loop) {
      const dx = positions[u * 3] - x, dy = positions[u * 3 + 1] - y, dz = positions[u * 3 + 2] - z;
      d = Math.min(d, dx * dx + dy * dy + dz * dz);
    }
    return Math.sqrt(d);
  };
  // The tip of the nose: the face's most forward point between the eyes and the mouth.
  let tip = -1;
  for (const v of region) {
    const x = positions[v * 3], y = positions[v * 3 + 1], z = positions[v * 3 + 2];
    if (Math.abs(x - mouth[0]) < 0.004 && y < eye[1] - 0.01 && y > mouth[1] + 0.008 && (tip < 0 || z > positions[tip * 3 + 2])) tip = v;
  }
  const L = asset.landmarks;
  const [lidIn, lidOut, lipUp, lipDown, noseKeep] = AIRBRUSH.masks;
  // The lips are spared inside an oval from corner to corner, as tall as the upper and the lower lip.
  // (Spared by distance from the line between the lips, the cheek beside each corner kept its own
  // normals too, and the masculine fold from the corner down to the jaw stood out.)
  let lipHalf = 0;
  for (const v of L.mouthCorners) lipHalf = Math.max(lipHalf, Math.abs(positions[v * 3] - mouth[0]));
  for (const v of region) {
    const z = positions[v * 3 + 2];
    let w = Math.min(1, skin[v] * 1.5) * ease(eye[2] - AIRBRUSH.front[0], eye[2] - AIRBRUSH.front[1], z) * (feminine ? AIRBRUSH.feminine : 1);
    front[v] = w;
    if (w <= 0) continue;
    // (The loops are only searched near the eyes and the mouth.)
    const x = positions[v * 3], y = positions[v * 3 + 1];
    if (Math.abs(y - eye[1]) < 0.04) w *= ease(lidIn, lidOut, Math.min(near(v, L.eyeLoopL), near(v, L.eyeLoopR)));
    if (Math.abs(y - mouth[1]) < 0.035 && Math.abs(x - mouth[0]) < 0.05) {
      const dy = y - mouth[1];
      w *= 0.1 + 0.9 * ease(0.72, 1.08, Math.hypot((x - mouth[0]) / lipHalf, dy / (dy > 0 ? lipUp : lipDown)));
    }
    if (tip >= 0) {
      const d = Math.hypot(positions[v * 3] - positions[tip * 3], (positions[v * 3 + 1] - positions[tip * 3 + 1]) * 1.2, positions[v * 3 + 2] - positions[tip * 3 + 2]);
      w *= 1 - noseKeep * (1 - ease(0.012, 0.026, d));
    }
    weight[v] = w * AIRBRUSH.strength;
  }
  // (Summed first into small cells, each a few millimetres across: the broad average runs from cell
  // to cell, and each vertex then takes the average of the cells round it.)
  const R = AIRBRUSH.radius, c = R / 4;
  const key = (x: number, y: number, z: number): number => (x + 1024) * 4194304 + (y + 1024) * 2048 + (z + 1024);
  const cells = new Map<number, number>();
  const sums: number[] = [];
  for (const v of region) {
    if (inside[v]) continue;
    const x = positions[v * 3], y = positions[v * 3 + 1], z = positions[v * 3 + 2];
    const k = key(Math.floor(x / c), Math.floor(y / c), Math.floor(z / c));
    let i = cells.get(k);
    if (i === undefined) {
      i = sums.length;
      cells.set(k, i);
      sums.push(0, 0, 0, 0, 0, 0, 0, 0); // normal, centre, count, spare
    }
    sums[i] += raw[v * 3];
    sums[i + 1] += raw[v * 3 + 1];
    sums[i + 2] += raw[v * 3 + 2];
    sums[i + 3] += x;
    sums[i + 4] += y;
    sums[i + 5] += z;
    sums[i + 6]++;
  }
  // The cells, by coarse buckets one radius across.
  const buckets = new Map<number, number[]>();
  for (let i = 0; i < sums.length; i += 8) {
    const x = (sums[i + 3] /= sums[i + 6]), y = (sums[i + 4] /= sums[i + 6]), z = (sums[i + 5] /= sums[i + 6]);
    const k = key(Math.floor(x / R), Math.floor(y / R), Math.floor(z / R));
    let l = buckets.get(k);
    if (!l) buckets.set(k, (l = []));
    l.push(i);
  }
  // Each cell's broad direction, worked out when a vertex of the airbrushed face first asks for it.
  const broad = new Float32Array((sums.length / 8) * 3);
  const done = new Uint8Array(sums.length / 8);
  const s2 = 1 / (2 * (R / 2) ** 2);
  const broadOf = (p: number): number => {
    const b = (p / 8) * 3;
    if (done[p / 8]) return b;
    done[p / 8] = 1;
    const x = sums[p + 3], y = sums[p + 4], z = sums[p + 5];
    const bx = Math.floor(x / R), by = Math.floor(y / R), bz = Math.floor(z / R);
    let sx = 0, sy = 0, sz = 0;
    for (let i = -1; i <= 1; i++)
      for (let j = -1; j <= 1; j++)
        for (let k = -1; k <= 1; k++) {
          const l = buckets.get(key(bx + i, by + j, bz + k));
          if (!l) continue;
          for (const q of l) {
            const dx = sums[q + 3] - x, dy = sums[q + 4] - y, dz = sums[q + 5] - z;
            const d2 = dx * dx + dy * dy + dz * dz;
            if (d2 > R * R) continue;
            const g = Math.exp(-d2 * s2);
            sx += sums[q] * g;
            sy += sums[q + 1] * g;
            sz += sums[q + 2] * g;
          }
        }
    const l = Math.hypot(sx, sy, sz) || 1;
    broad[b] = sx / l;
    broad[b + 1] = sy / l;
    broad[b + 2] = sz / l;
    return b;
  };
  const low = new Float32Array(n * 3);
  const f2 = 1 / (2 * c * c);
  for (const v of region) {
    if (front[v] <= 0) continue;
    const x = positions[v * 3], y = positions[v * 3 + 1], z = positions[v * 3 + 2];
    const cx = Math.floor(x / c), cy = Math.floor(y / c), cz = Math.floor(z / c);
    let sx = 0, sy = 0, sz = 0;
    for (let i = -1; i <= 1; i++)
      for (let j = -1; j <= 1; j++)
        for (let k = -1; k <= 1; k++) {
          const q = cells.get(key(cx + i, cy + j, cz + k));
          if (q === undefined) continue;
          const dx = sums[q + 3] - x, dy = sums[q + 4] - y, dz = sums[q + 5] - z;
          const g = Math.exp(-(dx * dx + dy * dy + dz * dz) * f2) * sums[q + 6];
          const b = broadOf(q);
          sx += broad[b] * g;
          sy += broad[b + 1] * g;
          sz += broad[b + 2] * g;
        }
    const l = Math.hypot(sx, sy, sz);
    if (l > 0) {
      low[v * 3] = sx / l;
      low[v * 3 + 1] = sy / l;
      low[v * 3 + 2] = sz / l;
    }
  }
  return { normals: low, weight };
}

/**
 * The airbrushed face (airbrushField): the radius it averages over (metres), overall strength, the
 * feminine share, and the masks (lid from/to, the lips' oval above and below the line between them,
 * in metres, and how much of the nose is kept, 0..1; all of it now, or the nostrils and wings melted
 * into a blob); studio ?airbrush=, ?abmask=.
 */
export const AIRBRUSH = {
  radius: 0.026,
  strength: 1,
  feminine: 1,
  masks: [0.005, 0.015, 0.0085, 0.0105, 1] as number[],
  /** How far behind the eyes the airbrushed front fades out, from and to (metres); studio ?abfront=. */
  front: [0.085, 0.06] as [number, number],
};

/** Average each masked normal with its neighbours' a few times (Laplacian smoothing of the normals). */
function softenNormals(asset: HumanAsset, normals: Float32Array, mask: Float32Array): void {
  const { start, list } = neighbours(asset);
  const next = new Float32Array(normals.length);
  // (A mask over 1 marks the ring round the eyes, which takes more rounds after the face's own.)
  const rounds = FACE_SMOOTH.normals + FACE_SMOOTH.eyeRing[2];
  for (let round = 0; round < rounds; round++) {
    next.set(normals);
    const extra = round >= FACE_SMOOTH.normals;
    for (let v = 0; v < mask.length; v++) {
      const w = (extra ? mask[v] - 1 : Math.min(1, mask[v])) * 0.8;
      if (w <= 0) continue;
      let sx = 0, sy = 0, sz = 0;
      for (let i = start[v]; i < start[v + 1]; i++) {
        const u = list[i] * 3;
        sx += normals[u];
        sy += normals[u + 1];
        sz += normals[u + 2];
      }
      const c = 1 / Math.max(1, start[v + 1] - start[v]);
      const x = normals[v * 3] + (sx * c - normals[v * 3]) * w;
      const y = normals[v * 3 + 1] + (sy * c - normals[v * 3 + 1]) * w;
      const z = normals[v * 3 + 2] + (sz * c - normals[v * 3 + 2]) * w;
      const l = Math.hypot(x, y, z) || 1;
      next[v * 3] = x / l;
      next[v * 3 + 1] = y / l;
      next[v * 3 + 2] = z / l;
    }
    normals.set(next);
  }
}

/** A joint or landmark point by name. */
export function jointOf(m: MorphedHuman, name: string): [number, number, number] {
  const i = m.asset.joint[name];
  if (i === undefined) throw new Error(`no joint ${name}`);
  return [m.joints[i * 3], m.joints[i * 3 + 1], m.joints[i * 3 + 2]];
}

/**
 * Welded deltas of one face move (metres). Given the person's target weights, a blink also takes
 * back whatever the house face did to open the lids (`eye-height2-incr`), so the lids still meet.
 */
export function moveDeltas(move: HumanMove, asset: HumanAsset = humanAsset(), weights?: Map<string, number>): Float32Array {
  const out = new Float32Array(asset.positions.length);
  for (const [name, k] of MOVE_UNITS[move]) addTarget(asset, asset.targetByName.get(name)!, k, out);
  const opened = move === "blink" ? weights?.get("eye-height2-incr") ?? 0 : 0;
  if (opened > 0) addTarget(asset, asset.targetByName.get("eye-height2-incr")!, -opened, out);
  // Lids the house face already lowered (a feminine eye rests with the lid over the iris) have
  // that much less to close.
  const lowered = move === "blink" ? Math.min(weights?.get("eye-height2-decr") ?? 0, 0.35) : 0;
  if (lowered > 0) addTarget(asset, asset.targetByName.get("eye-height2-decr")!, -lowered, out);
  // A masculine smile is broad and level: over his own lifted corners the puller hooked them up
  // into a U, a smirk, so part of the lift is taken back.
  const male = move === "smile" ? weights?.get("race-male") ?? 0 : 0;
  if (male > 0) addTarget(asset, asset.targetByName.get("mouth-angles-down")!, 0.4 * male, out);
  // A masculine mouth rests closed further (lookWeights); pursed, it opens that much more, or his
  // "oh" barely parts the lips.
  const shut = move === "pucker" ? weights?.get("race-male") ?? 0 : 0;
  // (Less than it was, 0.13, and the corners in less, 0.9: the masculine "oh" dropped the chin into a
  // long face with hollow cheeks.)
  if (shut > 0) addTarget(asset, asset.targetByName.get("expr-jaw")!, 0.1 * shut, out);
  // (And his corners come in further: over his wider house mouth the opening read as a wide slot,
  // not an "o".)
  if (shut > 0) addTarget(asset, asset.targetByName.get("mouth-scale-horiz-decr")!, 0.9 * shut, out);
  return out;
}

/** The welded positions with one move applied at `amount`. */
export function withMove(m: MorphedHuman, move: HumanMove, amount: number): Float32Array {
  const out = Float32Array.from(m.positions);
  const d = moveDeltas(move, m.asset, m.weights);
  for (let i = 0; i < out.length; i++) out[i] += d[i] * amount;
  return out;
}

/**
 * Unweld into a three.js geometry: position, normal, uv, skinIndex/skinWeight
 * for Hearth's 17 bones, and one relative morph (position and normal) per HUMAN_MOVES entry.
 */
export function humanGeometry(m: MorphedHuman, gain?: Float32Array): THREE.BufferGeometry {
  const { asset } = m;
  const n = asset.remap.length;
  const scatter = (welded: Float32Array): Float32Array => {
    const out = new Float32Array(n * 3);
    for (let r = 0; r < n; r++) {
      const v = asset.remap[r] * 3;
      out[r * 3] = welded[v];
      out[r * 3 + 1] = welded[v + 1];
      out[r * 3 + 2] = welded[v + 2];
    }
    return out;
  };
  const geometry = new THREE.BufferGeometry();
  geometry.setAttribute("position", new THREE.BufferAttribute(scatter(m.positions), 3));
  geometry.setAttribute("normal", new THREE.BufferAttribute(scatter(m.normals), 3));
  geometry.setAttribute("uv", new THREE.BufferAttribute(asset.uvs.slice(), 2));
  const skinIndex = new Uint16Array(n * 4);
  const skinWeight = new Float32Array(n * 4);
  for (let r = 0; r < n; r++) {
    const v = asset.remap[r] * 4;
    for (let k = 0; k < 4; k++) {
      skinIndex[r * 4 + k] = asset.skinIndex[v + k];
      skinWeight[r * 4 + k] = asset.skinWeight[v + k] / 255;
    }
  }
  geometry.setAttribute("skinIndex", new THREE.BufferAttribute(skinIndex, 4));
  geometry.setAttribute("skinWeight", new THREE.BufferAttribute(skinWeight, 4));
  geometry.setIndex(new THREE.BufferAttribute(asset.index.slice(), 1));
  const morphPositions: THREE.BufferAttribute[] = [];
  const morphNormals: THREE.BufferAttribute[] = [];
  for (const move of HUMAN_MOVES) {
    const d = moveDeltas(move, asset, m.weights);
    // Where the skin has been scaled up (Hearth's house style), the move scales with it.
    if (gain) for (let i = 0; i < d.length; i++) d[i] *= gain[(i / 3) | 0];
    const moved = new Float32Array(m.positions.length);
    for (let i = 0; i < moved.length; i++) moved[i] = m.positions[i] + d[i];
    const normals = weldedNormals(asset, moved, m.faceMask, m.airbrush);
    // A closed lid is shaded as a smooth continuation of the socket round it: it takes the face's
    // broad airbrushed form there (airbrushField), not its own folded normals (a masculine lid sat
    // recessed and facing down, a dark almond) nor a dome over the ball (a puffy, outlined bulge).
    if (move === "blink" && m.airbrush) {
      const low = m.airbrush.normals;
      // (The broad form where the lid closes, not where it lies rolled up under the brow while open:
      // the form there faces down, and the closed lid read as a darker almond than the skin round it.
      // It is the broad normal of the still skin nearest each lid vertex's closed place, averaged.)
      const lid: number[] = [], still: number[] = [];
      const box = [Infinity, Infinity, Infinity, -Infinity, -Infinity, -Infinity];
      for (let v = 0; v < asset.header.welded; v++) {
        if (low[v * 3] === 0 && low[v * 3 + 1] === 0 && low[v * 3 + 2] === 0) continue;
        const len = Math.hypot(d[v * 3], d[v * 3 + 1], d[v * 3 + 2]);
        if (len > 0.0005) {
          lid.push(v);
          for (let k = 0; k < 3; k++) {
            box[k] = Math.min(box[k], moved[v * 3 + k] - 0.012);
            box[k + 3] = Math.max(box[k + 3], moved[v * 3 + k] + 0.012);
          }
        }
      }
      for (let v = 0; v < asset.header.welded; v++) {
        if (low[v * 3] === 0 && low[v * 3 + 1] === 0 && low[v * 3 + 2] === 0) continue;
        if (Math.hypot(d[v * 3], d[v * 3 + 1], d[v * 3 + 2]) > 0.0003) continue;
        let inside = true;
        for (let k = 0; k < 3; k++) if (moved[v * 3 + k] < box[k] || moved[v * 3 + k] > box[k + 3]) inside = false;
        if (inside) still.push(v);
      }
      for (const v of lid) {
        const len = Math.hypot(d[v * 3], d[v * 3 + 1], d[v * 3 + 2]);
        // (Fading in over the lid's own travel, so the brow and the skin under it, which a blink moves
        // only a little, keep their own shading.)
        const w = Math.min(1, Math.max(0, (len - 0.0008) / 0.0017));
        if (w <= 0) continue;
        let bx = 0, by = 0, bz = 0;
        for (const u of still) {
          const dx = moved[u * 3] - moved[v * 3], dy = moved[u * 3 + 1] - moved[v * 3 + 1], dz = moved[u * 3 + 2] - moved[v * 3 + 2];
          const g = Math.exp(-(dx * dx + dy * dy + dz * dz) / (2 * 0.006 * 0.006));
          bx += low[u * 3] * g;
          by += low[u * 3 + 1] * g;
          bz += low[u * 3 + 2] * g;
        }
        const bl = Math.hypot(bx, by, bz);
        if (bl > 1e-9) [bx, by, bz] = [bx / bl, by / bl, bz / bl];
        else [bx, by, bz] = [low[v * 3], low[v * 3 + 1], low[v * 3 + 2]];
        let x = normals[v * 3], y = normals[v * 3 + 1], z = normals[v * 3 + 2];
        x += (bx - x) * w;
        y += (by - y) * w;
        z += (bz - z) * w;
        const l = Math.hypot(x, y, z) || 1;
        normals[v * 3] = x / l;
        normals[v * 3 + 1] = y / l;
        normals[v * 3 + 2] = z / l;
      }
    }
    for (let i = 0; i < normals.length; i++) normals[i] -= m.normals[i];
    morphPositions.push(new THREE.BufferAttribute(scatter(d), 3));
    morphNormals.push(new THREE.BufferAttribute(scatter(normals), 3));
  }
  geometry.morphAttributes.position = morphPositions;
  geometry.morphAttributes.normal = morphNormals;
  geometry.morphTargetsRelative = true;
  geometry.computeBoundingSphere();
  return geometry;
}

/** Hearth's 17 bones at the person's joints: translation only, rest rotation identity. */
export function humanBones(m: MorphedHuman): THREE.Bone[] {
  const { bones: names, parents } = m.asset.header;
  const bones = names.map((name) => {
    const bone = new THREE.Bone();
    bone.name = name;
    return bone;
  });
  bones.forEach((bone, i) => {
    const p = parents[i];
    const j = i * 3;
    if (p < 0) bone.position.set(m.joints[j], m.joints[j + 1], m.joints[j + 2]);
    else {
      bone.position.set(m.joints[j] - m.joints[p * 3], m.joints[j + 1] - m.joints[p * 3 + 1], m.joints[j + 2] - m.joints[p * 3 + 2]);
      bones[p].add(bone);
    }
  });
  return bones;
}

// ------------------------------------------------------------ hand shapes

/** The hand shapes baked besides the relaxed rest hand: open for a gesture, flat for a hand laid on something, a loose grip. */
export const HAND_SHAPES = ["open", "flat", "grip"] as const;
export type HandShape = "relaxed" | (typeof HAND_SHAPES)[number];
/** One hand's shape as sparse moves of render vertices from the relaxed hand: position and normal deltas, 3 per vertex. */
export type HandMorph = { verts: Uint32Array; position: Float32Array; normal: Float32Array };

/**
 * How a hand shape (on the person's left or right hand) moves the person's render vertices. The shape
 * is baked on the default human, so its moves are the same for everyone; only the normals are the
 * person's own.
 */
export function handMorph(m: MorphedHuman, shape: Exclude<HandShape, "relaxed">, side: "L" | "R"): HandMorph {
  const { asset } = m;
  const t = asset.targetByName.get(`hand-${shape}${side}`);
  if (t === undefined) throw new Error(`no hand shape ${shape}${side} in the human asset`);
  const d = new Float32Array(m.positions.length);
  addTarget(asset, t, 1, d);
  const moved = Float32Array.from(m.positions);
  for (let i = 0; i < moved.length; i++) moved[i] += d[i];
  // The normals' change is taken between plain normals of the moved and the rest hand. (Against the
  // person's own rest normals, every vertex of the smoothed, airbrushed face differed, and a person
  // with a hand shape showed MakeHuman's raw, creased face: three of every four people in a row.)
  const normals = weldedNormals(asset, moved);
  const plain = weldedNormals(asset, m.positions);
  const verts: number[] = [], position: number[] = [], normal: number[] = [];
  for (let r = 0; r < asset.remap.length; r++) {
    const v = asset.remap[r] * 3;
    const dn = [normals[v] - plain[v], normals[v + 1] - plain[v + 1], normals[v + 2] - plain[v + 2]];
    if (!d[v] && !d[v + 1] && !d[v + 2] && Math.abs(dn[0]) + Math.abs(dn[1]) + Math.abs(dn[2]) < 1e-5) continue;
    verts.push(r);
    position.push(d[v], d[v + 1], d[v + 2]);
    normal.push(...dn);
  }
  return { verts: Uint32Array.from(verts), position: Float32Array.from(position), normal: Float32Array.from(normal) };
}
