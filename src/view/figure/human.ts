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
export const SLIDER_TARGETS: Partial<Record<keyof Appearance, Drive[]>> = {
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
  // (Full cheeks come mostly from the bones standing out and less from volume, which bulged into a ball.)
  cheeks: [["cheek-bones", ["decr", "incr"], 0.8], ["cheek-volume-incr", 1, 0.28], ["cheek-volume-decr", -1, 0.4]],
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
};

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
    "eye-height1-decr": 1,
    "eye-corner2-up": 0.45,
    "eye-bag-decr": 0.8,
    "nose-scale-vert-decr": 0.3,
    "nose-volume-decr": 0.3,
    "nose-point-width-decr": 0.4,
    "nose-nostrils-width-decr": 0.3,
    "nose-flaring-decr": 0.3,
    "nose-hump-decr": 0.4,
    "nose-point-up": 0.3,
    "upperlip-volume-incr": 0.4,
    "lowerlip-volume-incr": 0.45,
    "cupidsbow-incr": 0.6,
    "mouth-scale-horiz-incr": 0.2,
    "mouth-angles-up": 0.7,
    "chin-width-decr": 0.2,
    "chin-height-decr": 0.15,
    "head-scale-horiz-decr": 0.15,
    "chin-prominent-incr": 0.2,
    "mouth-depth-backward": 0.9,
    "mouth-scale-depth-decr": 1,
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
    "eye-scale-incr": 0.8,
    "eye-height2-incr": 0.35,
    "eye-height1-decr": 0.5,
    "eye-corner2-up": 0.25,
    "eye-eyefold-angle-up": 0.2,
    "eye-bag-decr": 0.8,
    "nose-scale-vert-decr": 0.25,
    "nose-point-width-decr": 0.5,
    "nose-volume-decr": 0.25,
    "nose-flaring-decr": 0.5,
    "head-scale-horiz-decr": 0.1,
    "head-scale-vert-decr": 0.45,
    "forehead-temple-incr": 0.5,
    // (Little cheek-bone and some oval: more bone bent the outline at mid-cheek into a box.)
    "cheek-bones-incr": 0.1,
    "head-oval": 0.35,
    "head-invertedtriangular": 0.35,
    "chin-prominent-incr": 0.3,
    "mouth-depth-backward": 0.3,
    "mouth-trans-up": 0.55,
    "chin-width-decr": 0.3,
    "chin-height-decr": 0.6,
    "chin-jaw-drop-decr": 0.6,
    "cheek-inner-decr": 0.5,
    "cheek-volume-decr": 0.3,
    "head-fat-decr": 0.5,
    "eyebrows-trans-forward": 0.15,
    "eyebrows-height-up": 0.6,
    "upperlip-volume-incr": 0.65,
    "lowerlip-volume-incr": 0.45,
    "cupidsbow-incr": 0.7,
    "mouth-scale-horiz-decr": 0.15,
    "mouth-angles-up": 0.2,
  },
};

/**
 * Hearth's house body over MakeHuman's average, before the sliders: longer legs and a narrower
 * waist over the hips for the feminine frame, broader shoulders over a trimmer waist for the
 * masculine, so the default people read long-limbed rather than boxy.
 */
export const HOUSE_BODY: Record<"feminine" | "masculine", Record<string, number>> = {
  feminine: { "upperleg-height-incr": 0.55, "lowerleg-height-incr": 0.42, "waist-circ-decr": 0.3, "hips-circ-incr": 0.12 },
  masculine: { "shoulder-dist-incr": 0.5, "upperleg-height-incr": 0.1, "lowerleg-height-incr": 0.08, "waist-circ-decr": 0.15 },
};

/** Weight of every shape target (and the closed rest mouth) for a look. */
export function lookWeights(look: Appearance): Map<string, number> {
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
  for (const [key, drives] of Object.entries(SLIDER_TARGETS) as [keyof Appearance, Drive[]][]) {
    const v = 2 * (look[key] as number) - 1;
    for (const drive of drives) {
      if (Array.isArray(drive[1])) put(`${drive[0]}-${v < 0 ? drive[1][0] : drive[1][1]}`, Math.abs(v) * drive[2]);
      else if (Math.sign(v) === drive[1]) put(drive[0], Math.abs(v) * drive[2]);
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
  smile: [["expr-smile", 0.35], ["mouth-angles-up", 0.25], ["mouth-scale-horiz-incr", 0.6], ["cheek-volume-incr", 0.15]],
  frown: [["expr-frown", 1], ["expr-browDown", 0.4]],
  // (MakeHuman's brow raise furrows the forehead hard; a little over its unit lifts the brows
  // well without ridging it.)
  browUp: [["expr-browUp", 1.15]],
  browDown: [["expr-browDown", 1]],
  // (Pursing alone on an open jaw rolls the lips out; pursed lips also thin, turn in and draw the
  // corners toward the middle, so the mouth rounds into a small "o" instead of opening.)
  // (MakeHuman's pursing unit pushes the lips out into a ring, so only a little of it; the rest is
  // thinner lips and the corners drawn well in, with the opening a little taller than wide.)
  pucker: [["expr-pucker", 0.3], ["upperlip-volume-decr", 1.2], ["lowerlip-volume-decr", 1.2], ["mouth-scale-horiz-decr", 1.5], ["mouth-scale-vert-incr", 0.5]],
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
};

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

export function morphHuman(look: Appearance, asset: HumanAsset = humanAsset()): MorphedHuman {
  const positions = Float32Array.from(asset.positions);
  const joints = Float32Array.from(asset.jointBase);
  const weights = lookWeights(look);
  for (const [name, w] of weights) {
    const t = asset.targetByName.get(name);
    if (t === undefined) throw new Error(`human.bin has no target ${name}`);
    addTarget(asset, t, w, positions, joints);
  }
  const faceMask = smoothFace(asset, positions, joints, look.frame === "feminine" ? FACE_SMOOTH.feminine : 1);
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
  for (let v = 0; v < n; v++)
    for (let k = 0; k < 4; k++) if (asset.skinIndex[v * 4 + k] === head) hit[v] = (asset.skinWeight[v * 4 + k] / 255) ** 2;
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
  const mouth = asset.joint.mouth * 3;
  const mask = new Float32Array(n);
  const ease = (a: number, b: number, x: number) => {
    const t = Math.min(1, Math.max(0, (x - a) / (b - a)));
    return t * t * (3 - 2 * t);
  };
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
    m *= 0.35 + 0.65 * ease(0.006, 0.016, Math.hypot((x - joints[mouth]) * 0.55, y - joints[mouth + 1], (z - joints[mouth + 2]) * 0.5));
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
  const shade = new Float32Array(n);
  for (let v = 0; v < n; v++) {
    if (skin[v] <= 0) continue;
    shade[v] = skin[v] * strength * ease(eyes[0][2] - 0.075, eyes[0][2] - 0.055, positions[v * 3 + 2]);
  }
  return shade;
}
/**
 * How hard the face is smoothed (rounds of Taubin smoothing, and of normal softening); the studio
 * tunes it with ?smooth=, ?nsmooth= and ?fsmooth=. A feminine face is smoothed at `feminine` of the
 * strength: at full strength its cheekbones, jaw and the turn from nose to cheek melted into one
 * soft, puffy mass.
 */
export const FACE_SMOOTH = { rounds: 14, normals: 14, feminine: 0.75, lowLid: [0.012, 0.0165] as [number, number] };

/** Area-weighted smooth normals on the welded mesh, so uv seams do not show. */
export function weldedNormals(asset: HumanAsset, positions: Float32Array, soften?: Float32Array): Float32Array {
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
  return normals;
}

/** Average each masked normal with its neighbours' a few times (Laplacian smoothing of the normals). */
function softenNormals(asset: HumanAsset, normals: Float32Array, mask: Float32Array): void {
  const { start, list } = neighbours(asset);
  const next = new Float32Array(normals.length);
  for (let round = 0; round < FACE_SMOOTH.normals; round++) {
    next.set(normals);
    for (let v = 0; v < mask.length; v++) {
      const w = mask[v] * 0.8;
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
    const normals = weldedNormals(asset, moved, m.faceMask);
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
  const normals = weldedNormals(asset, moved);
  const verts: number[] = [], position: number[] = [], normal: number[] = [];
  for (let r = 0; r < asset.remap.length; r++) {
    const v = asset.remap[r] * 3;
    const dn = [normals[v] - m.normals[v], normals[v + 1] - m.normals[v + 1], normals[v + 2] - m.normals[v + 2]];
    if (!d[v] && !d[v + 1] && !d[v + 2] && Math.abs(dn[0]) + Math.abs(dn[1]) + Math.abs(dn[2]) < 1e-5) continue;
    verts.push(r);
    position.push(d[v], d[v + 1], d[v + 2]);
    normal.push(...dn);
  }
  return { verts: Uint32Array.from(verts), position: Float32Array.from(position), normal: Float32Array.from(normal) };
}
