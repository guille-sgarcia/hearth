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
  jaw: [["chin-width", ["decr", "incr"], 1], ["chin-bones", ["decr", "incr"], 0.7], ["head-square", 1, 0.6], ["head-oval", -1, 0.5], ["head-invertedtriangular", -1, 0.35]],
  chin: [["chin-prominent", ["decr", "incr"], 0.8], ["chin-height", ["decr", "incr"], 0.6]],
  cheeks: [["cheek-bones", ["decr", "incr"], 0.9], ["cheek-volume", ["decr", "incr"], 0.6]],
  eyeSize: [["eye-scale", ["decr", "incr"], 0.8]],
  eyeSpacing: [["eye-trans", ["in", "out"], 0.7]],
  eyeTilt: [["eye-eyefold-angle", ["down", "up"], 1], ["eye-corner2", ["down", "up"], 0.5]],
  browArch: [["eyebrows-angle", ["down", "up"], 0.6]],
  noseSize: [["nose-scale-vert", ["decr", "incr"], 0.8], ["nose-scale-depth", ["decr", "incr"], 0.7], ["nose-volume", ["decr", "incr"], 0.4]],
  noseWidth: [["nose-scale-horiz", ["decr", "incr"], 0.7], ["nose-nostrils-width", ["decr", "incr"], 0.5]],
  lips: [["upperlip-volume", ["decr", "incr"], 0.8], ["lowerlip-volume", ["decr", "incr"], 0.7], ["cupidsbow", ["decr", "incr"], 0.5]],
  mouthWidth: [["mouth-scale-horiz", ["decr", "incr"], 0.9]],
  smile: [["mouth-angles", ["down", "up"], 0.7]],
  ears: [["ear-scale", ["decr", "incr"], 0.8]],
};

/** Face targets every person of a frame carries, under the face sliders. */
export const HOUSE_FACE: Record<"feminine" | "masculine", Record<string, number>> = {
  // Larger almond eyes whose upper lid covers the top of the iris; a short, narrow nose with a
  // neat tip; full lips with a clear bow; a soft oval narrowing to a small chin.
  feminine: {
    "eye-scale-incr": 0.6,
    "eye-corner2-up": 0.3,
    "eye-bag-decr": 0.8,
    "nose-scale-vert-decr": 0.6,
    "nose-volume-decr": 0.3,
    "nose-point-width-decr": 0.4,
    "nose-nostrils-width-decr": 0.3,
    "nose-flaring-decr": 0.3,
    "nose-hump-decr": 0.4,
    "nose-point-up": 0.3,
    "upperlip-volume-incr": 0.4,
    "lowerlip-volume-incr": 0.4,
    "cupidsbow-incr": 0.6,
    "mouth-scale-horiz-incr": 0.12,
    "mouth-angles-up": 0.8,
    "chin-width-decr": 0.5,
    "chin-height-decr": 0.25,
    "chin-bones-decr": 0.3,
    "cheek-volume-decr": 0.2,
    "head-scale-horiz-decr": 0.15,
    "chin-prominent-incr": 0.6,
    "mouth-depth-backward": 0.5,
    "mouth-scale-depth-decr": 0.3,
    "cheek-bones-incr": 0.15,
    "head-fat-decr": 0.5,
    "head-oval": 0.4,
    "head-invertedtriangular": 0.55,
  },
  // A lean, square face: a heavier brow, a shorter, broader nose, natural lips, flat cheeks over
  // a defined jaw angle, and a firm chin that stands forward of the lips in profile.
  masculine: {
    "eye-scale-incr": 0.4,
    "eye-height2-decr": 0.1,
    "eye-bag-decr": 0.5,
    "nose-scale-vert-decr": 0.4,
    "nose-scale-horiz-incr": 0.15,
    "head-square": 0.15,
    "head-scale-horiz-decr": 0.2,
    "chin-bones-incr": 0.55,
    "chin-prominent-incr": 0.5,
    "mouth-depth-backward": 0.3,
    "chin-width-incr": 0.1,
    "chin-height-decr": 0.2,
    "cheek-volume-decr": 0.3,
    "head-fat-decr": 0.5,
    "eyebrows-trans-forward": 0.4,
    "upperlip-volume-incr": 0.65,
    "lowerlip-volume-incr": 0.25,
    "cupidsbow-incr": 0.4,
    "mouth-scale-horiz-incr": 0.1,
    "mouth-angles-up": 0.2,
  },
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
const MOVE_UNITS: Record<HumanMove, [string, number][]> = {
  jaw: [["expr-jaw", 1]],
  smile: [["expr-smile", 1]],
  frown: [["expr-frown", 1], ["expr-browDown", 0.4]],
  // (MakeHuman's brow raise furrows the forehead hard; a little over its unit lifts the brows
  // well without ridging it.)
  browUp: [["expr-browUp", 1.15]],
  browDown: [["expr-browDown", 1]],
  pucker: [["expr-pucker", 1]],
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
  // Stand on the soles.
  let sole = Infinity, crown = -Infinity;
  for (let i = 1; i < positions.length; i += 3) {
    if (positions[i] < sole) sole = positions[i];
    if (positions[i] > crown) crown = positions[i];
  }
  for (let i = 1; i < positions.length; i += 3) positions[i] -= sole;
  for (let i = 1; i < joints.length; i += 3) joints[i] -= sole;
  return { asset, positions, normals: weldedNormals(asset, positions), joints, height: crown - sole, weights };
}

/** Area-weighted smooth normals on the welded mesh, so uv seams do not show. */
export function weldedNormals(asset: HumanAsset, positions: Float32Array): Float32Array {
  const normals = new Float32Array(positions.length);
  const { index, remap } = asset;
  for (let t = 0; t < index.length; t += 3) {
    const a = remap[index[t]] * 3, b = remap[index[t + 1]] * 3, c = remap[index[t + 2]] * 3;
    const ux = positions[b] - positions[a], uy = positions[b + 1] - positions[a + 1], uz = positions[b + 2] - positions[a + 2];
    const vx = positions[c] - positions[a], vy = positions[c + 1] - positions[a + 1], vz = positions[c + 2] - positions[a + 2];
    const nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
    for (const p of [a, b, c]) {
      normals[p] += nx;
      normals[p + 1] += ny;
      normals[p + 2] += nz;
    }
  }
  for (let i = 0; i < normals.length; i += 3) {
    const l = Math.hypot(normals[i], normals[i + 1], normals[i + 2]) || 1;
    normals[i] /= l;
    normals[i + 1] /= l;
    normals[i + 2] /= l;
  }
  return normals;
}

/** A joint or landmark point by name. */
export function jointOf(m: MorphedHuman, name: string): [number, number, number] {
  const i = m.asset.joint[name];
  if (i === undefined) throw new Error(`no joint ${name}`);
  return [m.joints[i * 3], m.joints[i * 3 + 1], m.joints[i * 3 + 2]];
}

/** Welded deltas of one face move (metres), the same for every person. */
export function moveDeltas(move: HumanMove, asset: HumanAsset = humanAsset()): Float32Array {
  const out = new Float32Array(asset.positions.length);
  for (const [name, k] of MOVE_UNITS[move]) addTarget(asset, asset.targetByName.get(name)!, k, out);
  return out;
}

/** The welded positions with one move applied at `amount`. */
export function withMove(m: MorphedHuman, move: HumanMove, amount: number): Float32Array {
  const out = Float32Array.from(m.positions);
  const d = moveDeltas(move, m.asset);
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
    const d = moveDeltas(move, asset);
    // Where the skin has been scaled up (Hearth's house style), the move scales with it.
    if (gain) for (let i = 0; i < d.length; i++) d[i] *= gain[(i / 3) | 0];
    const moved = new Float32Array(m.positions.length);
    for (let i = 0; i < moved.length; i++) moved[i] = m.positions[i] + d[i];
    const normals = weldedNormals(asset, moved);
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
