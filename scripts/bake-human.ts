/**
 * Bake the MakeHuman base mesh, rig and the targets Hearth uses into one
 * compact binary, public/models/human.bin, read at runtime by
 * src/view/figure/human.ts.
 *
 *   MAKEHUMAN_DATA=/path/to/makehuman/data npm run bake:human
 *
 * Source: the MakeHuman community data (base mesh hm08, targets, the default
 * skeleton and its weights), released CC0 by Data Collection AB, Joel Palmius
 * and Jonas Hauquier (2020). Only those CC0 data files are read. This script
 * is written for Hearth and shares no code with MakeHuman's (AGPL) program.
 *
 * What the bake does:
 *  - keeps the body group (vertices 0..13379, faces 0..13377) as the render
 *    mesh, split by (vertex, uv) corner into render vertices, quads into
 *    triangles;
 *  - merges the 163-bone default rig into Hearth's 17 bones, top-4 weights;
 *  - averages the three race targets (1/3 each) and fixes age at young adult;
 *  - re-poses the MakeHuman rest (arms 40 degrees out, elbows bent forward)
 *    into Hearth's A-pose (arms 0.56 rad out in the frontal plane, elbows
 *    straight) with fixed per-bone rotations under linear blend skinning,
 *    which is affine in positions and joints, so every target stays exactly
 *    additive after re-posing;
 *  - stores each target sparse (u16 index + 3 x i16 at a per-target scale)
 *    over the body vertices, plus a dense table of how far it moves every
 *    joint and landmark point;
 *  - stores landmark vertex lists found from the uv islands (eye openings,
 *    lip line, sockets, mouth interior) and from targets (brows, ear lobes).
 *
 * Everything is converted from MakeHuman decimetres to metres.
 */
import { readFileSync, writeFileSync, mkdirSync } from "node:fs";
import { dirname, join } from "node:path";
import { gzipSync } from "node:zlib";

const DATA = process.env.MAKEHUMAN_DATA ?? "/home/user/makehumancommunity/makehuman/makehuman/data";
const OUT = process.argv[2] ?? "public/models/human.bin";
const TO_M = 0.1;
const BODY_VERTS = 13380;
const BODY_FACES = 13378;
/** Hearth's rest: arms this far out from straight down, in the frontal plane. */
const ARM_ANGLE = 0.56;
/** How much of MakeHuman's forward elbow bend the rest pose takes out (1 = straight arm). */
const ELBOW_UNBEND = Number(process.env.ELBOW_UNBEND ?? 1);

// ---------------------------------------------------------------- small maths
type V3 = [number, number, number];
type M3 = number[]; // row-major 3x3

const sub = (a: V3, b: V3): V3 => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
const add = (a: V3, b: V3): V3 => [a[0] + b[0], a[1] + b[1], a[2] + b[2]];
const dot = (a: V3, b: V3) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
const cross = (a: V3, b: V3): V3 => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
const norm = (a: V3): V3 => {
  const l = Math.hypot(a[0], a[1], a[2]) || 1;
  return [a[0] / l, a[1] / l, a[2] / l];
};
const IDENTITY: M3 = [1, 0, 0, 0, 1, 0, 0, 0, 1];
const mulMV = (m: M3, v: V3): V3 => [
  m[0] * v[0] + m[1] * v[1] + m[2] * v[2],
  m[3] * v[0] + m[4] * v[1] + m[5] * v[2],
  m[6] * v[0] + m[7] * v[1] + m[8] * v[2],
];
const mulMM = (a: M3, b: M3): M3 => {
  const out: M3 = new Array(9).fill(0);
  for (let r = 0; r < 3; r++) for (let c = 0; c < 3; c++) for (let k = 0; k < 3; k++) out[r * 3 + c] += a[r * 3 + k] * b[k * 3 + c];
  return out;
};
/** Rotation about a unit axis (Rodrigues). */
function axisAngle(axis: V3, angle: number): M3 {
  const [x, y, z] = norm(axis);
  const c = Math.cos(angle), s = Math.sin(angle), t = 1 - c;
  return [t * x * x + c, t * x * y - s * z, t * x * z + s * y, t * x * y + s * z, t * y * y + c, t * y * z - s * x, t * x * z - s * y, t * y * z + s * x, t * z * z + c];
}
/** The smallest rotation taking direction a onto direction b, scaled by `fraction`. */
function rotateOnto(a: V3, b: V3, fraction = 1): M3 {
  const u = norm(a), v = norm(b);
  const axis = cross(u, v);
  const angle = Math.atan2(Math.hypot(axis[0], axis[1], axis[2]), dot(u, v));
  if (angle < 1e-9) return IDENTITY.slice();
  return axisAngle(axis, angle * fraction);
}

// ---------------------------------------------------------------- base mesh
type Face = { v: number[]; t: number[]; group: string };
function loadObj(path: string): { pos: Float64Array; uv: number[]; faces: Face[] } {
  const pos: number[] = [];
  const uv: number[] = [];
  const faces: Face[] = [];
  let group = "";
  for (const line of readFileSync(path, "utf8").split("\n")) {
    if (line.startsWith("v ")) {
      const [, x, y, z] = line.trim().split(/\s+/);
      pos.push(+x, +y, +z);
    } else if (line.startsWith("vt ")) {
      const [, u, v] = line.trim().split(/\s+/);
      uv.push(+u, +v);
    } else if (line.startsWith("g ")) group = line.slice(2).trim();
    else if (line.startsWith("f ")) {
      const corners = line.trim().split(/\s+/).slice(1);
      faces.push({ v: corners.map((c) => +c.split("/")[0] - 1), t: corners.map((c) => +(c.split("/")[1] ?? 0) - 1), group });
    }
  }
  return { pos: Float64Array.from(pos), uv, faces };
}

const obj = loadObj(join(DATA, "3dobjs/base.obj"));
const NV = obj.pos.length / 3;
console.log(`base.obj: ${NV} vertices, ${obj.uv.length / 2} uvs, ${obj.faces.length} faces`);
for (let f = 0; f < BODY_FACES; f++) if (obj.faces[f].group !== "body" || obj.faces[f].v.length !== 4) throw new Error(`face ${f} is not a body quad`);
if (obj.faces[BODY_FACES].group === "body") throw new Error("body has more faces than expected");
const groupVerts = (name: string): number[] => {
  const set = new Set<number>();
  for (const f of obj.faces) if (f.group === name) for (const v of f.v) set.add(v);
  return [...set].sort((a, b) => a - b);
};

// ---------------------------------------------------------------- targets
function loadTarget(rel: string): Float64Array {
  const delta = new Float64Array(NV * 3);
  for (const line of readFileSync(join(DATA, "targets", rel), "utf8").split("\n")) {
    if (!line || line[0] === "#") continue;
    const parts = line.trim().split(/\s+/);
    if (parts.length !== 4) continue;
    const i = +parts[0];
    delta[i * 3] += +parts[1];
    delta[i * 3 + 1] += +parts[2];
    delta[i * 3 + 2] += +parts[3];
  }
  return delta;
}
function sumTargets(parts: [string, number][]): Float64Array {
  const out = new Float64Array(NV * 3);
  for (const [rel, k] of parts) {
    const d = loadTarget(rel);
    for (let i = 0; i < out.length; i++) out[i] += d[i] * k;
  }
  return out;
}
const RACES = ["african", "asian", "caucasian"];
const raceAverage = (fn: (race: string) => string): [string, number][] => RACES.map((race) => [fn(race), 1 / 3]);
const both = (dir: string, name: string): [string, number][] => [[`${dir}/l-${name}.target`, 1], [`${dir}/r-${name}.target`, 1]];
const one = (dir: string, name: string): [string, number][] => [[`${dir}/${name}.target`, 1]];

// The house hand: MakeHuman's fingers are long for Hearth's people (the open hand read as a claw),
// so a part of its own finger-length target is folded into the base mesh.
const HOUSE_FINGERS = 0.45;
{
  const d = sumTargets(both("armslegs", "hand-fingers-length-decr"));
  for (let i = 0; i < d.length; i++) obj.pos[i] += d[i] * HOUSE_FINGERS;
}

type Spec = { name: string; group: "macro" | "breast" | "detail" | "expression"; parts: [string, number][] };
const specs: Spec[] = [];
for (const gender of ["female", "male"]) specs.push({ name: `race-${gender}`, group: "macro", parts: raceAverage((race) => `macrodetails/${race}-${gender}-young.target`) });
const LEVELS = ["min", "average", "max"];
for (const gender of ["female", "male"])
  for (const m of LEVELS)
    for (const w of LEVELS) {
      if (m === "average" && w === "average") continue; // the base itself; the file is empty
      specs.push({ name: `universal-${gender}-${m}muscle-${w}weight`, group: "macro", parts: one("macrodetails", `universal-${gender}-young-${m}muscle-${w}weight`) });
    }
for (const m of LEVELS)
  for (const w of LEVELS)
    for (const cup of ["min", "max"])
      specs.push({ name: `breast-${m}muscle-${w}weight-${cup}cup`, group: "breast", parts: one("breast", `female-young-${m}muscle-${w}weight-${cup}cup-averagefirmness`) });

/** Bipolar detail targets, one entry per end, l/r pairs summed into one symmetric target. */
const details: [string, [string, number][]][] = [];
const pair = (name: string, dir: string, stem: string, ends: [string, string], sided = false) => {
  for (const end of ends) details.push([`${name}-${end}`, sided ? both(dir, `${stem}-${end}`) : one(dir, `${stem}-${end}`)]);
};
pair("shoulder-dist", "measure", "measure-shoulder-dist", ["decr", "incr"]);
pair("waist-circ", "measure", "measure-waist-circ", ["decr", "incr"]);
pair("hips-circ", "measure", "measure-hips-circ", ["decr", "incr"]);
pair("hip-scale-horiz", "hip", "hip-scale-horiz", ["decr", "incr"]);
pair("upperleg-height", "measure", "measure-upperleg-height", ["decr", "incr"]);
pair("lowerleg-height", "measure", "measure-lowerleg-height", ["decr", "incr"]);
pair("pectoral", "torso", "torso-muscle-pectoral", ["decr", "incr"]);
pair("head-scale-horiz", "head", "head-scale-horiz", ["decr", "incr"]);
pair("head-scale-vert", "head", "head-scale-vert", ["decr", "incr"]);
pair("head-scale-depth", "head", "head-scale-depth", ["decr", "incr"]);
details.push(["head-square", one("head", "head-square")]);
details.push(["head-oval", one("head", "head-oval")]);
details.push(["head-round", one("head", "head-round")]);
pair("chin-width", "chin", "chin-width", ["decr", "incr"]);
pair("chin-prominent", "chin", "chin-prominent", ["decr", "incr"]);
pair("chin-height", "chin", "chin-height", ["decr", "incr"]);
pair("cheek-bones", "cheek", "cheek-bones", ["decr", "incr"], true);
pair("cheek-volume", "cheek", "cheek-volume", ["decr", "incr"], true);
pair("eye-scale", "eyes", "eye-scale", ["decr", "incr"], true);
pair("eye-trans", "eyes", "eye-trans", ["in", "out"], true);
pair("eye-eyefold-angle", "eyes", "eye-eyefold-angle", ["down", "up"], true);
pair("eye-corner1", "eyes", "eye-corner1", ["down", "up"], true);
pair("eye-corner2", "eyes", "eye-corner2", ["down", "up"], true);
pair("eyebrows-angle", "eyebrows", "eyebrows-angle", ["down", "up"]);
pair("nose-scale-vert", "nose", "nose-scale-vert", ["decr", "incr"]);
pair("nose-scale-depth", "nose", "nose-scale-depth", ["decr", "incr"]);
pair("nose-scale-horiz", "nose", "nose-scale-horiz", ["decr", "incr"]);
pair("nose-nostrils-width", "nose", "nose-nostrils-width", ["decr", "incr"]);
pair("upperlip-volume", "mouth", "mouth-upperlip-volume", ["decr", "incr"]);
pair("lowerlip-volume", "mouth", "mouth-lowerlip-volume", ["decr", "incr"]);
pair("mouth-scale-horiz", "mouth", "mouth-scale-horiz", ["decr", "incr"]);
pair("mouth-angles", "mouth", "mouth-angles", ["down", "up"]);
pair("ear-scale", "ears", "ear-scale", ["decr", "incr"], true);
// Finer face targets, for Hearth's house face and for faces that differ from person to person.
pair("nose-point-width", "nose", "nose-point-width", ["decr", "incr"]);
pair("nose-volume", "nose", "nose-volume", ["decr", "incr"]);
pair("nose-hump", "nose", "nose-hump", ["decr", "incr"]);
pair("nose-base", "nose", "nose-base", ["down", "up"]);
pair("nose-point", "nose", "nose-point", ["down", "up"]);
pair("nose-flaring", "nose", "nose-flaring", ["decr", "incr"]);
pair("nose-width1", "nose", "nose-width1", ["decr", "incr"]);
pair("cupidsbow", "mouth", "mouth-cupidsbow", ["decr", "incr"]);
pair("upperlip-height", "mouth", "mouth-upperlip-height", ["decr", "incr"]);
pair("lowerlip-height", "mouth", "mouth-lowerlip-height", ["decr", "incr"]);
pair("philtrum-volume", "mouth", "mouth-philtrum-volume", ["decr", "incr"]);
pair("eye-height1", "eyes", "eye-height1", ["decr", "incr"], true);
pair("eye-height2", "eyes", "eye-height2", ["decr", "incr"], true);
pair("eye-height3", "eyes", "eye-height3", ["decr", "incr"], true);
pair("eye-bag", "eyes", "eye-bag", ["decr", "incr"], true);
pair("eye-eyefold", "eyes", "eye-eyefold", ["down", "up"], true);
pair("eye-epicanthus", "eyes", "eye-epicanthus", ["in", "out"], true);
pair("chin-jaw-drop", "chin", "chin-jaw-drop", ["decr", "incr"]);
pair("chin-bones", "chin", "chin-bones", ["decr", "incr"]);
details.push(["chin-triangle", one("chin", "chin-triangle")]);
details.push(["head-invertedtriangular", one("head", "head-invertedtriangular")]);
details.push(["head-diamond", one("head", "head-diamond")]);
pair("head-fat", "head", "head-fat", ["decr", "incr"]);
pair("eyebrows-trans", "eyebrows", "eyebrows-trans", ["backward", "forward"]);
pair("eyebrows-height", "eyebrows", "eyebrows-trans", ["down", "up"]);
pair("forehead-temple", "forehead", "forehead-temple", ["decr", "incr"]);
pair("cheek-inner", "cheek", "cheek-inner", ["decr", "incr"], true);
pair("mouth-trans", "mouth", "mouth-trans", ["down", "up"]);
pair("mouth-scale-vert", "mouth", "mouth-scale-vert", ["decr", "incr"]);
// Depth in profile: how far the lips stand forward of the line from the nose tip to the chin.
pair("mouth-depth", "mouth", "mouth-trans", ["backward", "forward"]);
pair("mouth-scale-depth", "mouth", "mouth-scale-depth", ["decr", "incr"]);
pair("chin-prognathism", "chin", "chin-prognathism", ["decr", "incr"]);
pair("upperlip-ext", "mouth", "mouth-upperlip-ext", ["down", "up"]);
pair("lowerlip-ext", "mouth", "mouth-lowerlip-ext", ["down", "up"]);
pair("cheek-trans", "cheek", "cheek-trans", ["down", "up"], true);
// Regional body shape (tier A): limb fat and muscle, hands and feet, neck, torso, belly, seat and bust.
pair("upperarm-fat", "armslegs", "upperarm-fat", ["decr", "incr"], true);
pair("upperarm-muscle", "armslegs", "upperarm-muscle", ["decr", "incr"], true);
pair("upperarm-shoulder-muscle", "armslegs", "upperarm-shoulder-muscle", ["decr", "incr"], true);
pair("lowerarm-fat", "armslegs", "lowerarm-fat", ["decr", "incr"], true);
pair("lowerarm-muscle", "armslegs", "lowerarm-muscle", ["decr", "incr"], true);
pair("upperleg-fat", "armslegs", "upperleg-fat", ["decr", "incr"], true);
pair("upperleg-muscle", "armslegs", "upperleg-muscle", ["decr", "incr"], true);
pair("lowerleg-fat", "armslegs", "lowerleg-fat", ["decr", "incr"], true);
pair("lowerleg-muscle", "armslegs", "lowerleg-muscle", ["decr", "incr"], true);
pair("hand-scale", "armslegs", "hand-scale", ["decr", "incr"], true);
pair("foot-scale", "armslegs", "foot-scale", ["decr", "incr"], true);
pair("neck-circ", "measure", "measure-neck-circ", ["decr", "incr"]);
pair("neck-scale-horiz", "neck", "neck-scale-horiz", ["decr", "incr"]);
pair("neck-double", "neck", "neck-double", ["decr", "incr"]);
pair("torso-vshape", "torso", "torso-vshape", ["decr", "incr"]);
pair("dorsi", "torso", "torso-muscle-dorsi", ["decr", "incr"]);
pair("underbust-circ", "measure", "measure-underbust-circ", ["decr", "incr"]);
pair("waisttohip", "measure", "measure-waisttohip-dist", ["decr", "incr"]);
pair("hip-waist", "hip", "hip-waist", ["down", "up"]);
pair("stomach-pregnant", "stomach", "stomach-pregnant", ["decr", "incr"]);
pair("stomach-tone", "stomach", "stomach-tone", ["decr", "incr"]);
pair("buttocks-volume", "buttocks", "buttocks-volume", ["decr", "incr"]);
pair("breast-dist", "breast", "breast-dist", ["decr", "incr"]);
pair("breast-point", "breast", "breast-point", ["decr", "incr"]);
pair("breast-trans", "breast", "breast-trans", ["down", "up"]);
pair("breast-volume-vert", "breast", "breast-volume-vert", ["down", "up"]);
// More of the face (tier B): forehead, back of the head, eye and nose position, lips, ears.
pair("forehead-scale-vert", "forehead", "forehead-scale-vert", ["decr", "incr"]);
pair("forehead-trans", "forehead", "forehead-trans", ["backward", "forward"]);
pair("head-back-scale-depth", "head", "head-back-scale-depth", ["decr", "incr"]);
details.push(["head-rectangular", one("head", "head-rectangular")]);
details.push(["head-triangular", one("head", "head-triangular")]);
pair("eye-trans-vert", "eyes", "eye-trans", ["down", "up"], true);
pair("eye-push1", "eyes", "eye-push1", ["in", "out"], true);
pair("eye-bag-height", "eyes", "eye-bag-height", ["decr", "incr"], true);
pair("eye-eyefold-curve", "eyes", "eye-eyefold", ["concave", "convex"], true);
pair("nose-trans-vert", "nose", "nose-trans", ["down", "up"]);
pair("nose-trans-depth", "nose", "nose-trans", ["backward", "forward"]);
pair("nose-width2", "nose", "nose-width2", ["decr", "incr"]);
pair("nose-curve", "nose", "nose-curve", ["concave", "convex"]);
pair("nose-septumangle", "nose", "nose-septumangle", ["decr", "incr"]);
pair("nose-nostrils-angle", "nose", "nose-nostrils-angle", ["down", "up"]);
pair("upperlip-width", "mouth", "mouth-upperlip-width", ["decr", "incr"]);
pair("lowerlip-width", "mouth", "mouth-lowerlip-width", ["decr", "incr"]);
pair("cupidsbow-width", "mouth", "mouth-cupidsbow-width", ["decr", "incr"]);
details.push(["dimples-in", one("mouth", "mouth-dimples-in")]);
details.push(["chin-cleft-incr", one("chin", "chin-cleft-incr")]);
pair("ear-trans-vert", "ears", "ear-trans", ["down", "up"], true);
pair("ear-wing", "ears", "ear-wing", ["decr", "incr"], true);
pair("ear-rot", "ears", "ear-rot", ["backward", "forward"], true);
pair("ear-lobe", "ears", "ear-lobe", ["decr", "incr"], true);
details.push(["ear-shape-pointed", both("ears", "ear-shape-pointed")]);
for (const [name, parts] of details) specs.push({ name, group: "detail", parts });

const expr = (name: string, files: string[]) =>
  specs.push({ name: `expr-${name}`, group: "expression", parts: files.flatMap((file) => raceAverage((race) => `expression/units/${race}/${file}.target`)) });
expr("jaw", ["mouth-open"]);
expr("smile", ["mouth-corner-puller"]);
expr("frown", ["mouth-depression"]);
expr("browUp", ["eyebrows-left-up", "eyebrows-right-up"]);
expr("browDown", ["eyebrows-left-down", "eyebrows-right-down"]);
expr("pucker", ["mouth-pursing"]);
expr("protrude", ["mouth-protusion"]);
expr("blink", ["eye-left-closure", "eye-right-closure"]);

// ---------------------------------------------------------------- rig
type Skel = { bones: Record<string, { parent: string | null }>; joints: Record<string, number[]> };
const skel = JSON.parse(readFileSync(join(DATA, "rigs/default.mhskel"), "utf8")) as Skel;
const mhw = JSON.parse(readFileSync(join(DATA, "rigs/default_weights.mhw"), "utf8")) as { weights: Record<string, [number, number][]> };

const BONES = ["hips", "spine", "chest", "neck", "head", "armL", "foreL", "handL", "armR", "foreR", "handR", "legL", "shinL", "footL", "legR", "shinR", "footR"];
const PARENT = [-1, 0, 1, 2, 3, 2, 5, 6, 2, 8, 9, 0, 11, 12, 0, 14, 15];
const B = Object.fromEntries(BONES.map((n, i) => [n, i])) as Record<string, number>;

/** Which of Hearth's bones a MakeHuman bone's weight goes to. */
function hearthBone(name: string): number {
  const side = name.endsWith(".L") ? "L" : name.endsWith(".R") ? "R" : "";
  const stem = name.replace(/\.[LR]$/, "");
  if (stem === "root" || stem === "pelvis") return B.hips;
  if (/^spine0[345]$/.test(stem)) return B.spine;
  if (/^spine0[12]$/.test(stem) || stem === "breast" || stem === "clavicle" || stem === "shoulder01") return B.chest;
  if (/^neck0\d$/.test(stem)) return B.neck;
  if (side && /^upperarm0\d$/.test(stem)) return B[`arm${side}`];
  if (side && /^lowerarm0\d$/.test(stem)) return B[`fore${side}`];
  if (side && (stem === "wrist" || /^metacarpal\d$/.test(stem) || /^finger\d-\d$/.test(stem))) return B[`hand${side}`];
  if (side && /^upperleg0\d$/.test(stem)) return B[`leg${side}`];
  if (side && /^lowerleg0\d$/.test(stem)) return B[`shin${side}`];
  if (side && (stem === "foot" || /^toe\d-\d$/.test(stem))) return B[`foot${side}`];
  // The head, the jaw, the eyes, the tongue and the facial muscles all ride Hearth's head bone.
  if (/^(head|jaw|eye|tongue0\d|levator0\d|oculi0\d|orbicularis0\d|oris0\d|risorius0\d|special0\d|temporalis0\d)$/.test(stem)) return B.head;
  // Anything else is a rig this bake does not know: fail rather than skin a body bone to the head.
  throw new Error(`bake-human: no Hearth bone for MakeHuman bone "${name}"`);
}
// (Every bone of the rig is checked up front, not only those that carry weights.)
for (const name of Object.keys(skel.bones)) hearthBone(name);

// Per-vertex weights: normalise the raw weights, merge into 17, keep the top 4, renormalise.
const rawSum = new Float64Array(NV);
for (const list of Object.values(mhw.weights)) for (const [v, w] of list) rawSum[v] += w;
const merged: Map<number, number>[] = Array.from({ length: NV }, () => new Map());
for (const [bone, list] of Object.entries(mhw.weights)) {
  const h = hearthBone(bone);
  for (const [v, w] of list) {
    const k = w / rawSum[v];
    if (k <= 1e-4) continue;
    merged[v].set(h, (merged[v].get(h) ?? 0) + k);
  }
}
const skinIdx = new Uint8Array(NV * 4);
const skinW = new Float64Array(NV * 4);
let worstLoss = 0;
for (let v = 0; v < NV; v++) {
  const entries = [...merged[v].entries()].sort((a, b) => b[1] - a[1]);
  if (!entries.length) entries.push([B.hips, 1]);
  const total = entries.reduce((s, e) => s + e[1], 0);
  const kept = entries.slice(0, 4);
  const keptSum = kept.reduce((s, e) => s + e[1], 0);
  if (v < BODY_VERTS) worstLoss = Math.max(worstLoss, 1 - keptSum / total);
  kept.forEach(([b, w], k) => {
    skinIdx[v * 4 + k] = b;
    skinW[v * 4 + k] = w / keptSum;
  });
}
// Quantise body weights to bytes that sum to exactly 255.
const skinW8 = new Uint8Array(BODY_VERTS * 4);
for (let v = 0; v < BODY_VERTS; v++) {
  const q = [0, 1, 2, 3].map((k) => Math.round(skinW[v * 4 + k] * 255));
  const diff = 255 - q.reduce((s, x) => s + x, 0);
  q[0] += diff;
  for (let k = 0; k < 4; k++) {
    skinW8[v * 4 + k] = q[k];
    skinW[v * 4 + k] = q[k] / 255; // re-posing uses exactly the weights the runtime skins with
  }
}
console.log(`skin: worst top-4 loss on the body ${(worstLoss * 100).toFixed(2)}%`);

// ---------------------------------------------------------------- joints and landmark points
type JointDef = { name: string; verts: number[]; via: number };
const J = (name: string) => {
  const verts = skel.joints[name];
  if (!verts) throw new Error(`no joint ${name}`);
  return verts;
};
const jointDefs: JointDef[] = [];
// The 17 bone heads. A bone's head is carried by its parent's motion when re-posing.
const BONE_JOINTS = ["spine05____head", "spine04____head", "spine02____head", "neck01____head", "head____head",
  "upperarm01.L____head", "lowerarm01.L____head", "wrist.L____head", "upperarm01.R____head", "lowerarm01.R____head", "wrist.R____head",
  "upperleg01.L____head", "lowerleg01.L____head", "foot.L____head", "upperleg01.R____head", "lowerleg01.R____head", "foot.R____head"];
BONE_JOINTS.forEach((name, i) => jointDefs.push({ name: BONES[i], verts: J(name), via: Math.max(PARENT[i], 0) }));
const helperL = groupVerts("helper-l-eye"), helperR = groupVerts("helper-r-eye");
const upperTeeth = groupVerts("helper-upper-teeth"), lowerTeeth = groupVerts("helper-lower-teeth");
const extremal = (verts: number[], axis: number, sign: number, within: number) => {
  const vals = verts.map((v) => obj.pos[v * 3 + axis] * sign);
  const top = Math.max(...vals);
  return verts.filter((_, i) => vals[i] >= top - within);
};
const extras: [string, number[], number][] = [
  ["headTop", J("head____tail"), B.head],
  ["eyeL", J("eye.L____head"), B.head],
  ["eyeR", J("eye.R____head"), B.head],
  ["eyeFrontL", extremal(helperL, 2, 1, 0.004), B.head],
  ["eyeFrontR", extremal(helperR, 2, 1, 0.004), B.head],
  ["eyeTopL", extremal(helperL, 1, 1, 0.004), B.head],
  ["eyeTopR", extremal(helperR, 1, 1, 0.004), B.head],
  ["jaw", J("jaw____head"), B.head],
  ["toeL", J("toe3-1.L____head"), B.footL],
  ["toeR", J("toe3-1.R____head"), B.footR],
  ["handTipL", J("finger3-1.L____head"), B.handL],
  ["handTipR", J("finger3-1.R____head"), B.handR],
  ["teethUpper", upperTeeth, B.head],
  ["teethUpperFront", extremal(upperTeeth, 2, 1, 0.05), B.head],
  ["teethLower", lowerTeeth, B.head],
  ["mouth", J("jaw____tail"), B.head],
];
for (const [name, verts, via] of extras) jointDefs.push({ name, verts, via });
const NJ = jointDefs.length;

function jointsOf(pos: Float64Array): V3[] {
  return jointDefs.map(({ verts }) => {
    const p: V3 = [0, 0, 0];
    for (const v of verts) for (let k = 0; k < 3; k++) p[k] += pos[v * 3 + k];
    return [p[0] / verts.length, p[1] / verts.length, p[2] / verts.length];
  });
}

// ---------------------------------------------------------------- re-pose into Hearth's A-pose
/** Fixed world rotations per Hearth bone, found once on the default human. */
function restRotations(joints: V3[]): M3[] {
  const R: M3[] = BONES.map(() => IDENTITY.slice());
  for (const [side, sx] of [["L", 1], ["R", -1]] as const) {
    const arm = B[`arm${side}`], fore = B[`fore${side}`], hand = B[`hand${side}`];
    const want: V3 = [sx * Math.sin(ARM_ANGLE), -Math.cos(ARM_ANGLE), 0];
    const upper = sub(joints[fore], joints[arm]);
    const lower = sub(joints[hand], joints[fore]);
    const Ra = rotateOnto(upper, want);
    const bent = mulMV(Ra, lower);
    const Rf = mulMM(rotateOnto(bent, want, ELBOW_UNBEND), Ra);
    R[arm] = Ra;
    R[fore] = Rf;
    R[hand] = Rf;
  }
  return R;
}

/** Bone transforms p -> R p + c for one shape: each bone turns about its own head, carried by its parent. */
function boneTransforms(R: M3[], joints: V3[]): { R: M3[]; c: V3[]; head: V3[] } {
  const head: V3[] = [];
  const c: V3[] = [];
  BONES.forEach((_, b) => {
    const parent = PARENT[b];
    const j = joints[b];
    const moved = parent < 0 ? j : add(mulMV(R[parent], j), c[parent]);
    head[b] = moved;
    c[b] = sub(moved, mulMV(R[b], j));
  });
  return { R, c, head };
}

function repose(pos: Float64Array, R: M3[]): { pos: Float64Array; joints: V3[] } {
  const joints = jointsOf(pos);
  const T = boneTransforms(R, joints);
  const out = new Float64Array(pos.length);
  for (let v = 0; v < NV; v++) {
    const p: V3 = [pos[v * 3], pos[v * 3 + 1], pos[v * 3 + 2]];
    for (let k = 0; k < 4; k++) {
      const w = skinW[v * 4 + k];
      if (!w) continue;
      const b = skinIdx[v * 4 + k];
      const q = add(mulMV(T.R[b], p), T.c[b]);
      out[v * 3] += w * q[0];
      out[v * 3 + 1] += w * q[1];
      out[v * 3 + 2] += w * q[2];
    }
  }
  const moved = jointDefs.map((def, i) => (i < BONES.length ? T.head[i] : add(mulMV(T.R[def.via], joints[i]), T.c[def.via])));
  if (FINGERS) relaxFingers(out, FINGERS);
  return { pos: out, joints: moved };
}

// ---------------------------------------------------------------- relaxed fingers
// MakeHuman's rest hand is flat with the fingers spread. Hearth's rest curls each finger a
// little at every joint (more toward the little finger), draws the fingers together and
// brings the thumb in toward the palm, using MakeHuman's own finger weights. The rotations
// are fixed (found once on the default human) and each joint turns about its own head as
// carried by the joint before it, so this too is affine and the targets stay additive.
type Segment = { head: number[]; verts: number[]; w: number[]; R: M3 };
type Finger = Segment[];
let FINGERS: Finger[] | null = null;
const centre = (pos: Float64Array, verts: number[]): V3 => {
  const p: V3 = [0, 0, 0];
  for (const v of verts) for (let k = 0; k < 3; k++) p[k] += pos[v * 3 + k] / verts.length;
  return p;
};
function relaxFingers(pos: Float64Array, fingers: Finger[]): void {
  const src = Float64Array.from(pos);
  for (const finger of fingers) {
    // Each segment's map p -> R p + c, chained: a joint's head goes where the segment before put it.
    let prev: { R: M3; c: V3 } = { R: IDENTITY, c: [0, 0, 0] };
    for (const seg of finger) {
      const h = centre(src, seg.head);
      const moved = add(mulMV(prev.R, h), prev.c);
      const c = sub(moved, mulMV(seg.R, h));
      for (let i = 0; i < seg.verts.length; i++) {
        const v = seg.verts[i], w = seg.w[i];
        const p: V3 = [src[v * 3], src[v * 3 + 1], src[v * 3 + 2]];
        const q = add(mulMV(seg.R, p), c);
        for (let k = 0; k < 3; k++) pos[v * 3 + k] += w * (q[k] - p[k]);
      }
      prev = { R: seg.R, c };
    }
  }
}
/**
 * A hand shape: curl per joint (radians) for the index to the little finger, how far each finger is
 * drawn toward the middle finger's line (1 = onto it; below 0 fans them out), the thumb's straight
 * line before its joints bend (along the hand, across it toward the little finger, toward the palm),
 * and the bend at the thumb's two outer joints.
 */
type HandShape = { curl: number[][]; adduct: number; thumbAim: V3; thumbBend: [number, number] };
const scale3 = (a: V3, k: number): V3 => [a[0] * k, a[1] * k, a[2] * k];
/**
 * Hearth's rest hand, relaxed as a hand hangs: the fingers curl more from the index to the little
 * finger, most of it at the knuckles and the middle joints, and the thumb lies in front of the
 * index finger with its pad toward it.
 */
const RELAXED: HandShape = {
  // (A cascade: the index nearly straight, each finger toward the little one curled further, the
  // middle joint about 1.5 times the knuckle and the outer joint a little over half the middle.
  // An even curl with the fingers drawn tight read as one paddle cupped into a scoop.)
  curl: [[0.16, 0.24, 0.13], [0.24, 0.34, 0.19], [0.33, 0.44, 0.24], [0.42, 0.52, 0.28]],
  // (Nearly together, with a little of MakeHuman's fan left so each finger reads on its own.)
  adduct: 0.88,
  // (Turned in toward the palm at its root and bent at the outer joint, so from the side the thumb
  // is short and tucked, not a second long finger hanging beside the index.)
  thumbAim: [8.8, -3, -1.5],
  thumbBend: [0.12, 0.2],
};
/** Open, for a gesture: the fingers nearly straight and a little fanned, the thumb out from the palm. */
/** (A small, even flex down each finger: held straight or bent back, palm up the tips read as a claw.) */
const OPEN: HandShape = {
  // (MakeHuman's own fingers are already a little curled: the open hand only eases the knuckles,
  // more toward the little finger, and takes back some of that curl at the outer joints. The
  // even flex of every joint, seen palm up, read as a claw.)
  // (Held quite straight and fanned, the open hand read as a stiff paddle: here each finger keeps a
  // soft bend at the knuckle and the middle joint, a little more toward the little finger, and the
  // fingers stay loosely together.)
  curl: [[0.1, 0.1, 0.03], [0.13, 0.13, 0.04], [0.17, 0.17, 0.05], [0.22, 0.21, 0.07]],
  adduct: 0.72,
  thumbAim: [7.6, -5.4, -0.8],
  thumbBend: [0.07, 0.1],
};
/** Flat, for a hand laid on the hip or the thigh: the fingers straight and together, the thumb along the index finger. */
const FLAT: HandShape = {
  // (Curled just enough that the fingertips meet a rounded surface: the hip, a thigh, the belly.)
  curl: [[0.2, 0.16, 0.07], [0.21, 0.17, 0.08], [0.23, 0.18, 0.09], [0.26, 0.2, 0.1]],
  adduct: 0.95,
  thumbAim: [9.3, -3.4, -1.2],
  thumbBend: [0.05, 0.1],
};
/** A loose grip, for working hands: the fingers curled round as if on a handle, the thumb over them. */
const GRIP: HandShape = {
  curl: [[0.72, 0.9, 0.4], [0.8, 0.95, 0.45], [0.86, 1.0, 0.45], [0.92, 1.0, 0.45]],
  adduct: 0.9,
  thumbAim: [8, -1.4, 1.8],
  thumbBend: [0.2, 0.35],
};
/** Per side (L, then R), five fingers each: index to little finger, then the thumb. */
function fingerRotations(posed: Float64Array, shape: HandShape): Finger[] {
  const fingers: Finger[] = [];
  const jp = (name: string) => centre(posed, J(name));
  for (const [side] of [["L", 1], ["R", -1]] as const) {
    const bone = (f: number, s: number) => `finger${f}-${s}.${side}`;
    const dir = (f: number, s: number) => norm(sub(jp(`${bone(f, s)}____tail`), jp(`${bone(f, s)}____head`)));
    const d3 = dir(3, 1);
    const across = sub(jp(`${bone(5, 1)}____head`), jp(`${bone(2, 1)}____head`));
    let n = norm(cross(across, d3));
    // The palm is the side the rest fingers already lean toward.
    const lean = sub(jp(`${bone(3, 3)}____tail`), jp(`${bone(3, 1)}____head`));
    if (dot(lean, n) < 0) n = [-n[0], -n[1], -n[2]];
    /** A rotation about `axis` by `angle`, its sign chosen so that `d` turns toward `toward`. */
    const toward = (axis: V3, angle: number, d: V3, to: V3): M3 => {
      const plus = mulMV(axisAngle(axis, angle), d);
      return axisAngle(axis, dot(plus, to) >= dot(d, to) ? angle : -angle);
    };
    const weightsOf = (name: string): [number[], number[]] => {
      const list = mhw.weights[name] ?? [];
      const verts: number[] = [], w: number[] = [];
      for (const [v, raw] of list) {
        const k = raw / rawSum[v];
        if (k > 1e-4) {
          verts.push(v);
          w.push(k);
        }
      }
      return [verts, w];
    };
    for (let f = 2; f <= 5; f++) {
      const d = dir(f, 1);
      // Draw the finger toward the middle finger's line, about the palm's normal.
      const off = Math.atan2(dot(cross(d3, d), n), dot(d3, d));
      const adduct = f === 3 ? IDENTITY : axisAngle(n, -off * shape.adduct);
      const axis = norm(cross(mulMV(adduct, d), n));
      let total = 0;
      const chain: Finger = [];
      for (let s = 1; s <= 3; s++) {
        total += shape.curl[f - 2][s - 1];
        const [verts, w] = weightsOf(bone(f, s));
        chain.push({ head: J(`${bone(f, s)}____head`), verts, w, R: mulMM(toward(axis, total, mulMV(adduct, d), n), adduct) });
      }
      fingers.push(chain);
    }
    // The thumb: MakeHuman's stands out of the palm, nearly square to it. It is turned at its root
    // onto the shape's line (in the hand's own frame), then bent a little at each outer joint.
    const ax = norm(across);
    const aim = shape.thumbAim;
    const want = norm(add(add(scale3(d3, aim[0]), scale3(ax, aim[1])), scale3(n, aim[2])));
    const inward = rotateOnto(sub(jp(`${bone(1, 3)}____tail`), jp(`${bone(1, 1)}____head`)), want);
    const tAxis = norm(cross(mulMV(inward, dir(1, 2)), n));
    const thumb: Finger = [];
    let bend = 0;
    [0, ...shape.thumbBend].forEach((angle, i) => {
      bend += angle;
      const [verts, w] = weightsOf(bone(1, i + 1));
      thumb.push({ head: J(`${bone(1, i + 1)}____head`), verts, w, R: bend ? mulMM(toward(tAxis, bend, mulMV(inward, dir(1, 2)), n), inward) : inward });
    });
    fingers.push(thumb);
  }
  return fingers;
}

console.log(`loading ${specs.length} targets`);
const raw = specs.map((s) => sumTargets(s.parts));
const byName = (name: string) => raw[specs.findIndex((s) => s.name === name)];

// The default human (gender 0.5, average everything) decides the fixed rotations.
const defaultShape = Float64Array.from(obj.pos);
for (const g of ["race-female", "race-male"]) {
  const d = byName(g);
  for (let i = 0; i < d.length; i++) defaultShape[i] += d[i] * 0.5;
}
const R = restRotations(jointsOf(defaultShape));
{
  const j = jointsOf(defaultShape);
  const a = sub(j[B.foreL], j[B.armL]), f = sub(j[B.handL], j[B.foreL]);
  console.log(`MakeHuman rest: upper arm ${(Math.atan2(a[0], -a[1])).toFixed(3)} rad out, elbow bend ${(Math.acos(dot(norm(a), norm(f)))).toFixed(3)} rad`);
}
const unrelaxed = repose(defaultShape, R).pos;
FINGERS = fingerRotations(unrelaxed, RELAXED);
const RELAXED_FINGERS = FINGERS;
/** The other hand shapes, per side: one side takes the shape, the other keeps the relaxed hand. */
const handShapes: [string, Finger[]][] = [];
for (const [name, shape] of [["open", OPEN], ["flat", FLAT], ["grip", GRIP]] as const) {
  const all = fingerRotations(unrelaxed, shape);
  handShapes.push([`hand-${name}L`, [...all.slice(0, 5), ...RELAXED_FINGERS.slice(5)]]);
  handShapes.push([`hand-${name}R`, [...RELAXED_FINGERS.slice(0, 5), ...all.slice(5)]]);
}
// Each is stored as an expression target: how far the shape moves the hand from the relaxed rest.
const handFingers = new Map(handShapes);
for (const [name] of handShapes) specs.push({ name, group: "expression", parts: [] });
if (process.env.HAND_DEBUG) {
  // Where the thumb and finger tips sit in the hand's frame (cm): along the middle finger, across, and toward the palm.
  const flat = (() => { const f = FINGERS; FINGERS = null; const p = repose(defaultShape, R).pos; FINGERS = f; return p; })();
  const at = (pos: Float64Array, n: string) => centre(pos, J(n));
  const o = at(flat, "finger3-1.L____head");
  const d3 = norm(sub(at(flat, "finger3-1.L____tail"), o));
  const across = norm(sub(at(flat, "finger5-1.L____head"), at(flat, "finger2-1.L____head")));
  const nrm = norm(cross(across, d3));
  for (const [label, fingers] of [["relaxed", RELAXED_FINGERS], ...handShapes.filter(([n]) => n.endsWith("L"))] as const) {
    FINGERS = fingers;
    const shaped = repose(defaultShape, R).pos;
    FINGERS = RELAXED_FINGERS;
    console.log(` ${label}:`);
    for (const n of ["finger1-1.L____head", "finger1-3.L____tail", "finger2-1.L____head", "finger2-2.L____head", "finger2-3.L____tail", "finger3-3.L____tail", "finger5-3.L____tail"]) {
      const p = sub(at(shaped, n), o), q = sub(at(flat, n), o);
      const f = (v: V3) => [dot(v, d3), dot(v, across), dot(v, nrm)].map((x) => (x * 10).toFixed(1)).join(",");
      console.log(`  ${n}: ${f(p)}  (MakeHuman ${f(q)})`);
    }
  }
}
const base = repose(obj.pos, R);
{
  const j = base.joints;
  const a = sub(j[B.foreL], j[B.armL]), f = sub(j[B.handL], j[B.foreL]);
  console.log(`re-posed base: upper arm ${(Math.atan2(a[0], -a[1])).toFixed(3)} rad out (z ${a[2].toFixed(3)}), elbow bend ${(Math.acos(dot(norm(a), norm(f)))).toFixed(3)} rad`);
}

// UV islands of the body (faces joined when they share a uv), to find seams.
const parentOf = new Int32Array(obj.uv.length / 2).map((_, i) => i);
const find = (i: number): number => {
  while (parentOf[i] !== i) i = parentOf[i] = parentOf[parentOf[i]];
  return i;
};
for (let f = 0; f < BODY_FACES; f++) {
  const { t } = obj.faces[f];
  for (let k = 1; k < t.length; k++) parentOf[find(t[k])] = find(t[0]);
}
const islandFaces = new Map<number, number[]>();
for (let f = 0; f < BODY_FACES; f++) {
  const root = find(obj.faces[f].t[0]);
  if (!islandFaces.has(root)) islandFaces.set(root, []);
  islandFaces.get(root)!.push(f);
}
const islandVerts = (faces: number[]) => {
  const s = new Set<number>();
  for (const f of faces) for (const v of obj.faces[f].v) s.add(v);
  return s;
};
const islandOf = (vertex: number) => [...islandFaces.entries()].find(([, faces]) => faces.some((f) => obj.faces[f].v.includes(vertex)))![0];
const headIsland = islandOf(297); // nose tip
const islands = [...islandFaces.entries()].map(([root, faces]) => {
  const verts = islandVerts(faces);
  let cx = 0, cy = 0;
  for (const v of verts) {
    cx += obj.pos[v * 3];
    cy += obj.pos[v * 3 + 1];
  }
  return { root, faces, verts, cx: cx / verts.size, cy: cy / verts.size };
});
const isle = (pred: (i: (typeof islands)[number]) => boolean, label: string) => {
  const hits = islands.filter(pred);
  if (hits.length !== 1) throw new Error(`expected one ${label} island, found ${hits.length}`);
  return hits[0];
};
const headI = isle((i) => i.root === headIsland, "head");
const socketL = isle((i) => i.faces.length < 400 && i.cy > 7 && i.cx > 0.1, "left socket");
const socketR = isle((i) => i.faces.length < 400 && i.cy > 7 && i.cx < -0.1, "right socket");
const mouthI = isle((i) => i.faces.length < 450 && i.cy > 6 && i.cy < 7 && Math.abs(i.cx) < 0.05, "mouth");
const handL = isle((i) => i.faces.length > 1000 && i.faces.length < 2000 && i.cx > 3, "left hand");
const handR = isle((i) => i.faces.length > 1000 && i.faces.length < 2000 && i.cx < -3, "right hand");
const footL = isle((i) => i.faces.length > 1000 && i.faces.length < 1200 && i.cy < -6 && i.cx > 0, "left foot");
const footR = isle((i) => i.faces.length > 1000 && i.faces.length < 1200 && i.cy < -6 && i.cx < 0, "right foot");
console.log(`uv islands: ${islands.length}; head ${headI.faces.length} faces, sockets ${socketL.faces.length}/${socketR.faces.length}, mouth ${mouthI.faces.length}`);
const REGIONS = ["body", "head", "socketL", "socketR", "mouth", "handL", "handR", "footL", "footR"];
const regionOfFace = new Uint8Array(BODY_FACES);
[headI, socketL, socketR, mouthI, handL, handR, footL, footR].forEach((i, k) => {
  for (const f of i.faces) regionOfFace[f] = k + 1;
});
const seam = (a: Set<number>, b: Set<number>) => [...a].filter((v) => b.has(v));
/** Order a closed loop of vertices by angle about its centre in the x-y plane, starting at the outer (+|x|) end. */
function ringOrder(verts: number[], sx: number): number[] {
  let cx = 0, cy = 0;
  for (const v of verts) {
    cx += base.pos[v * 3];
    cy += base.pos[v * 3 + 1];
  }
  cx /= verts.length;
  cy /= verts.length;
  const angle = (v: number) => Math.atan2(base.pos[v * 3 + 1] - cy, (base.pos[v * 3] - cx) * sx);
  return verts.slice().sort((a, b) => angle(a) - angle(b));
}
const eyeLoopL = ringOrder(seam(headI.verts, socketL.verts), 1);
const eyeLoopR = ringOrder(seam(headI.verts, socketR.verts), -1);
const lipLoop = ringOrder(seam(headI.verts, mouthI.verts), 1);
// The seam with the socket lies behind the lids, against the eyeball. The lid margin is the
// ring of head vertices around it that reaches furthest forward.
const neighbours: Set<number>[] = Array.from({ length: BODY_VERTS }, () => new Set());
for (let f = 0; f < BODY_FACES; f++) {
  const { v } = obj.faces[f];
  for (let k = 0; k < 4; k++) {
    neighbours[v[k]].add(v[(k + 1) % 4]);
    neighbours[v[(k + 1) % 4]].add(v[k]);
  }
}
function lidMargin(loop: number[], eye: V3, sx: number): number[] {
  const seen = new Set(loop);
  let ring = loop, best = loop, bestZ = -Infinity;
  for (let step = 0; step < 6; step++) {
    const z = ring.reduce((s, v) => s + base.pos[v * 3 + 2], 0) / ring.length - eye[2];
    if (z > bestZ) [bestZ, best] = [z, ring];
    const next: number[] = [];
    for (const v of ring) for (const n of neighbours[v]) if (!seen.has(n) && headI.verts.has(n)) {
      seen.add(n);
      next.push(n);
    }
    ring = next;
  }
  return ringOrder(best, sx);
}
const eyeLidL = lidMargin(eyeLoopL, base.joints[jointDefs.findIndex((d) => d.name === "eyeL")], 1);
const eyeLidR = lidMargin(eyeLoopR, base.joints[jointDefs.findIndex((d) => d.name === "eyeR")], -1);
const lipX = lipLoop.map((v) => base.pos[v * 3]);
const mouthCorners = [lipLoop[lipX.indexOf(Math.max(...lipX))], lipLoop[lipX.indexOf(Math.min(...lipX))]];
console.log(`eye loops ${eyeLoopL.length}/${eyeLoopR.length}, lid margins ${eyeLidL.length}/${eyeLidR.length}, lip loop ${lipLoop.length}`);
const mostMoved = (delta: Float64Array, frac: number, pred: (v: number) => boolean) => {
  const len = (v: number) => Math.hypot(delta[v * 3], delta[v * 3 + 1], delta[v * 3 + 2]);
  let top = 0;
  for (let v = 0; v < BODY_VERTS; v++) if (pred(v)) top = Math.max(top, len(v));
  const out: number[] = [];
  for (let v = 0; v < BODY_VERTS; v++) if (pred(v) && len(v) >= top * frac) out.push(v);
  return out;
};
const browMove = sumTargets(one("eyebrows", "eyebrows-trans-up"));
const browL = mostMoved(browMove, 0.6, (v) => obj.pos[v * 3] > 0);
const browR = mostMoved(browMove, 0.6, (v) => obj.pos[v * 3] < 0);
const earLobeL = mostMoved(loadTarget("ears/l-ear-lobe-incr.target"), 0.7, () => true);
const earLobeR = mostMoved(loadTarget("ears/r-ear-lobe-incr.target"), 0.7, () => true);
const landmarks: Record<string, number[]> = {
  eyeLoopL, eyeLoopR, eyeLidL, eyeLidR, lipLoop, mouthCorners, browL, browR, earLobeL, earLobeR,
  socketL: [...socketL.verts].sort((a, b) => a - b),
  socketR: [...socketR.verts].sort((a, b) => a - b),
  mouthInterior: [...mouthI.verts].sort((a, b) => a - b),
};
for (const [k, list] of Object.entries(landmarks)) if (!list.length) throw new Error(`empty landmark ${k}`);

// ---------------------------------------------------------------- re-posed targets (float, on the base mesh)
const posedDeltas: Float64Array[] = [];
const posedJoints: Float32Array[] = [];
specs.forEach((spec, t) => {
  const shape = Float64Array.from(obj.pos);
  const d = raw[t];
  if (d) for (let i = 0; i < shape.length; i++) shape[i] += d[i];
  const fingers = handFingers.get(spec.name);
  if (fingers) FINGERS = fingers;
  const posed = repose(shape, R);
  FINGERS = RELAXED_FINGERS;
  const delta = new Float64Array(BODY_VERTS * 3);
  for (let i = 0; i < BODY_VERTS * 3; i++) delta[i] = (posed.pos[i] - base.pos[i]) * TO_M;
  posedDeltas.push(delta);
  const joints = new Float32Array(NJ * 3);
  posed.joints.forEach((j, i) => {
    for (let k = 0; k < 3; k++) joints[i * 3 + k] = (j[k] - base.joints[i][k]) * TO_M;
  });
  posedJoints.push(joints);
});

// ---------------------------------------------------------------- one Catmull-Clark level over the head
// The head (with the eye sockets and the inside of the mouth) is subdivided once, so its
// silhouette and shading are smooth close up. Subdivision is linear in the control points,
// so every new point is a fixed stencil (a weighted sum) of base vertices: the same stencil
// carries the rest positions, every target's delta and the skin weights, and targets stay
// exactly additive. Vertices on the region's edge (where it meets the unsubdivided neck)
// stay put and the edge points there are midpoints; the neck faces along that edge take
// those midpoints into their own triangles, so no crack or T-junction can open.
const inRegion = new Uint8Array(BODY_FACES);
for (let f = 0; f < BODY_FACES; f++) inRegion[f] = regionOfFace[f] >= 1 && regionOfFace[f] <= 4 ? 1 : 0;
const edgeKey = (a: number, b: number) => (a < b ? a * BODY_VERTS + b : b * BODY_VERTS + a);
const edgeFaces = new Map<number, number[]>();
for (let f = 0; f < BODY_FACES; f++) {
  const { v } = obj.faces[f];
  for (let k = 0; k < 4; k++) {
    const key = edgeKey(v[k], v[(k + 1) % 4]);
    let list = edgeFaces.get(key);
    if (!list) edgeFaces.set(key, (list = []));
    list.push(f);
  }
}
type Stencil = Map<number, number>;
const stencils: Stencil[] = []; // the new vertices, numbered from BODY_VERTS on
const facePoint = new Int32Array(BODY_FACES).fill(-1);
const edgePoint = new Map<number, number>();
const touchesOutside = new Uint8Array(BODY_VERTS);
const regionVert = new Uint8Array(BODY_VERTS);
for (let f = 0; f < BODY_FACES; f++) for (const v of obj.faces[f].v) (inRegion[f] ? regionVert : touchesOutside)[v] = 1;
const addTo = (s: Stencil, v: number, w: number) => s.set(v, (s.get(v) ?? 0) + w);
const faceStencil = (f: number): Stencil => {
  const s: Stencil = new Map();
  for (const v of obj.faces[f].v) addTo(s, v, 0.25);
  return s;
};
for (let f = 0; f < BODY_FACES; f++) {
  if (!inRegion[f]) continue;
  facePoint[f] = BODY_VERTS + stencils.length;
  stencils.push(faceStencil(f));
}
for (let f = 0; f < BODY_FACES; f++) {
  if (!inRegion[f]) continue;
  const { v } = obj.faces[f];
  for (let k = 0; k < 4; k++) {
    const a = v[k], b = v[(k + 1) % 4], key = edgeKey(a, b);
    if (edgePoint.has(key)) continue;
    const faces = edgeFaces.get(key)!;
    const s: Stencil = new Map();
    if (faces.length === 2 && inRegion[faces[0]] && inRegion[faces[1]]) {
      // Inside: the mean of the two ends and the two face points.
      addTo(s, a, 0.25);
      addTo(s, b, 0.25);
      for (const g of faces) for (const [u, w] of faceStencil(g)) addTo(s, u, w * 0.25);
    } else {
      // On the mesh's own boundary, or the edge of the region: the midpoint.
      addTo(s, a, 0.5);
      addTo(s, b, 0.5);
    }
    edgePoint.set(key, BODY_VERTS + stencils.length);
    stencils.push(s);
  }
}
// Base vertices inside the region move by the vertex rule, or the crease rule on the mesh's boundary.
const vertexStencil = new Map<number, Stencil>();
const facesOf: number[][] = Array.from({ length: BODY_VERTS }, () => []);
for (let f = 0; f < BODY_FACES; f++) for (const v of obj.faces[f].v) facesOf[v].push(f);
let creased = 0;
for (let v = 0; v < BODY_VERTS; v++) {
  if (!regionVert[v] || touchesOutside[v]) continue;
  const around = [...neighbours[v]];
  const open = around.filter((u) => edgeFaces.get(edgeKey(v, u))!.length === 1);
  const s: Stencil = new Map();
  if (open.length) {
    if (open.length !== 2) continue; // a corner stays
    addTo(s, v, 0.75);
    addTo(s, open[0], 0.125);
    addTo(s, open[1], 0.125);
    creased++;
  } else {
    const n = around.length;
    const fs = facesOf[v];
    // (F + 2R + (n - 3) P) / n, with F the mean face point and R the mean edge midpoint.
    for (const f of fs) for (const [u, w] of faceStencil(f)) addTo(s, u, w / fs.length / n);
    for (const u of around) {
      addTo(s, v, 1 / around.length / n);
      addTo(s, u, 1 / around.length / n);
    }
    addTo(s, v, (n - 3) / n);
  }
  vertexStencil.set(v, s);
}
const NW = BODY_VERTS + stencils.length;
if (NW > 65535) throw new Error(`subdivided mesh has ${NW} vertices, over u16`);
console.log(`subdivision: ${stencils.length} new vertices (${NW} welded), ${vertexStencil.size} moved, ${creased} on a crease`);
/** Apply the subdivision to one per-vertex array of `dim` values. */
function subdivide(src: ArrayLike<number>, dim: number): Float64Array {
  const out = new Float64Array(NW * dim);
  for (let v = 0; v < BODY_VERTS; v++) {
    const s = vertexStencil.get(v);
    if (!s) for (let k = 0; k < dim; k++) out[v * dim + k] = src[v * dim + k];
    else for (const [u, w] of s) for (let k = 0; k < dim; k++) out[v * dim + k] += src[u * dim + k] * w;
  }
  stencils.forEach((s, i) => {
    const o = (BODY_VERTS + i) * dim;
    for (const [u, w] of s) for (let k = 0; k < dim; k++) out[o + k] += src[u * dim + k] * w;
  });
  return out;
}
const finePos = subdivide(base.pos, 3);

// Skin weights: subdivided as dense per-bone weights, then the top 4 again, quantised to sum to 255.
const dense = new Float64Array(BODY_VERTS * BONES.length);
for (let v = 0; v < BODY_VERTS; v++) for (let k = 0; k < 4; k++) dense[v * BONES.length + skinIdx[v * 4 + k]] += skinW8[v * 4 + k] / 255;
const fineDense = subdivide(dense, BONES.length);
const fineSkinIndex = new Uint8Array(NW * 4);
const fineSkinWeight = new Uint8Array(NW * 4);
for (let v = 0; v < NW; v++) {
  if (v < BODY_VERTS && !vertexStencil.has(v)) {
    fineSkinIndex.set(skinIdx.subarray(v * 4, v * 4 + 4), v * 4);
    fineSkinWeight.set(skinW8.subarray(v * 4, v * 4 + 4), v * 4);
    continue;
  }
  const row = Array.from(fineDense.subarray(v * BONES.length, (v + 1) * BONES.length), (w, b) => [b, w] as [number, number]).sort((a, b) => b[1] - a[1]).slice(0, 4);
  const sum = row.reduce((s, e) => s + e[1], 0);
  const q = row.map((e) => Math.round((e[1] / sum) * 255));
  q[0] += 255 - q.reduce((s, x) => s + x, 0);
  row.forEach(([b], k) => {
    fineSkinIndex[v * 4 + k] = q[k] ? b : row[0][0];
    fineSkinWeight[v * 4 + k] = q[k];
  });
}

// ---------------------------------------------------------------- render mesh
// Corners are split by (vertex, uv) into render vertices. The uvs of new points are taken
// per face, so the uv seams stay seams.
const renderKey = new Map<string, number>();
const remap: number[] = [];
const uvs: number[] = [];
const region: number[] = [];
const uvOf = (t: number): [number, number] => [obj.uv[t * 2], obj.uv[t * 2 + 1]];
const corner = (w: number, key: string, uv: [number, number], reg: number): number => {
  let r = renderKey.get(key);
  if (r === undefined) {
    r = remap.length;
    renderKey.set(key, r);
    remap.push(w);
    uvs.push(uv[0], uv[1]);
    region.push(reg);
  }
  return r;
};
const tris: number[] = [];
const FP = (w: number): V3 => [finePos[w * 3], finePos[w * 3 + 1], finePos[w * 3 + 2]];
const dist = (a: number, b: number) => Math.hypot(...sub(FP(a), FP(b)));
/** A quad (welded w, render c), split along its shorter diagonal. */
const quad = (w: number[], c: number[]) => {
  if (dist(w[0], w[2]) <= dist(w[1], w[3])) tris.push(c[0], c[1], c[2], c[0], c[2], c[3]);
  else tris.push(c[0], c[1], c[3], c[1], c[2], c[3]);
};
const edgeCorner = (f: number, k: number): [number, number] => {
  const { v, t } = obj.faces[f];
  const a = v[k], b = v[(k + 1) % 4], ta = t[k], tb = t[(k + 1) % 4];
  const w = edgePoint.get(edgeKey(a, b))!;
  const [ua, va] = uvOf(ta), [ub, vb] = uvOf(tb);
  return [w, corner(w, `e${w}:${Math.min(ta, tb)}:${Math.max(ta, tb)}`, [(ua + ub) / 2, (va + vb) / 2], regionOfFace[f])];
};
for (let f = 0; f < BODY_FACES; f++) {
  const { v, t } = obj.faces[f];
  const reg = regionOfFace[f];
  const cv = v.map((vi, k) => corner(vi, `${vi}:${t[k]}`, uvOf(t[k]), reg));
  if (inRegion[f]) {
    const fw = facePoint[f];
    const uv: [number, number] = [0, 0];
    for (const tk of t) {
      uv[0] += obj.uv[tk * 2] / 4;
      uv[1] += obj.uv[tk * 2 + 1] / 4;
    }
    const cf = corner(fw, `f${fw}`, uv, reg);
    const e = [0, 1, 2, 3].map((k) => edgeCorner(f, k));
    for (let k = 0; k < 4; k++) {
      const p = (k + 3) % 4;
      quad([v[k], e[k][0], fw, e[p][0]], [cv[k], e[k][1], cf, e[p][1]]);
    }
    continue;
  }
  // A face outside the region takes in the midpoints of the edges it shares with the region.
  const ring: [number, number][] = [];
  let first = -1;
  for (let k = 0; k < 4; k++) {
    ring.push([v[k], cv[k]]);
    if (edgePoint.has(edgeKey(v[k], v[(k + 1) % 4]))) {
      if (first < 0) first = ring.length;
      ring.push(edgeCorner(f, k));
    }
  }
  if (first < 0) {
    quad(v, cv);
    continue;
  }
  // Fanned from the first midpoint, so no triangle lies flat along a split edge.
  for (let k = 1; k < ring.length - 1; k++) tris.push(ring[first][1], ring[(first + k) % ring.length][1], ring[(first + k + 1) % ring.length][1]);
}
for (const w of remap) if (w >= NW) throw new Error("render vertex past the welded mesh");
if (remap.length > 65535) throw new Error(`render mesh has ${remap.length} vertices, over u16`);
console.log(`render mesh: ${remap.length} vertices, ${tris.length / 3} triangles`);

// Landmarks on the finer mesh: loops take the midpoints of their own edges, islands their new points.
const refineLoop = (loop: number[]) => {
  const out: number[] = [];
  loop.forEach((a, i) => {
    out.push(a);
    const b = loop[(i + 1) % loop.length];
    const e = edgePoint.get(edgeKey(a, b));
    if (e !== undefined && neighbours[a].has(b)) out.push(e);
  });
  return out;
};
for (const name of ["eyeLoopL", "eyeLoopR", "eyeLidL", "eyeLidR", "lipLoop"]) landmarks[name] = refineLoop(landmarks[name]);
const islandNew = (faces: number[]) => {
  const set = new Set(faces);
  const out: number[] = [];
  for (const f of faces) if (facePoint[f] >= 0) out.push(facePoint[f]);
  for (const [key, w] of edgePoint) if (edgeFaces.get(key)!.some((f) => set.has(f))) out.push(w);
  return out;
};
landmarks.socketL = [...landmarks.socketL, ...islandNew(socketL.faces)].sort((a, b) => a - b);
landmarks.socketR = [...landmarks.socketR, ...islandNew(socketR.faces)].sort((a, b) => a - b);
landmarks.mouthInterior = [...landmarks.mouthInterior, ...islandNew(mouthI.faces)].sort((a, b) => a - b);

// ---------------------------------------------------------------- pack the targets
type Packed = { name: string; group: string; count: number; scale: number; index: Uint16Array; delta: Int16Array; joints: Float32Array };
const packed: Packed[] = specs.map((spec, t) => {
  const delta = subdivide(posedDeltas[t], 3);
  let maxAbs = 0;
  for (let i = 0; i < delta.length; i++) maxAbs = Math.max(maxAbs, Math.abs(delta[i]));
  const scale = maxAbs / 32767 || 1;
  const idx: number[] = [];
  const q: number[] = [];
  for (let v = 0; v < NW; v++) {
    // Drop movements under 0.02 mm.
    if (Math.max(Math.abs(delta[v * 3]), Math.abs(delta[v * 3 + 1]), Math.abs(delta[v * 3 + 2])) < 2e-5) continue;
    idx.push(v);
    q.push(Math.round(delta[v * 3] / scale), Math.round(delta[v * 3 + 1] / scale), Math.round(delta[v * 3 + 2] / scale));
  }
  return { name: spec.name, group: spec.group, count: idx.length, scale, index: Uint16Array.from(idx), delta: Int16Array.from(q), joints: posedJoints[t] };
});

// ---------------------------------------------------------------- write
const chunks: { name: string; data: ArrayBufferView }[] = [];
const positions = new Float32Array(NW * 3);
for (let i = 0; i < positions.length; i++) positions[i] = finePos[i] * TO_M;
const jointBase = new Float32Array(NJ * 3);
base.joints.forEach((j, i) => j.forEach((x, k) => (jointBase[i * 3 + k] = x * TO_M)));
const landmarkPool: number[] = [];
const landmarkTable: Record<string, [number, number]> = {};
for (const [name, list] of Object.entries(landmarks)) {
  landmarkTable[name] = [landmarkPool.length, list.length];
  landmarkPool.push(...list);
}
let entries = 0;
const targetTable = packed.map((p) => {
  const row = { name: p.name, group: p.group, offset: entries, count: p.count, scale: p.scale };
  entries += p.count;
  return row;
});
const allIndex = new Uint16Array(entries);
const allDelta = new Int16Array(entries * 3);
const allJoints = new Float32Array(packed.length * NJ * 3);
packed.forEach((p, t) => {
  allIndex.set(p.index, targetTable[t].offset);
  allDelta.set(p.delta, targetTable[t].offset * 3);
  allJoints.set(p.joints, t * NJ * 3);
});
chunks.push(
  { name: "positions", data: positions },
  { name: "remap", data: Uint16Array.from(remap) },
  { name: "uvs", data: Float32Array.from(uvs) },
  { name: "region", data: Uint8Array.from(region) },
  { name: "index", data: Uint16Array.from(tris) },
  { name: "skinIndex", data: fineSkinIndex },
  { name: "skinWeight", data: fineSkinWeight },
  { name: "jointBase", data: jointBase },
  { name: "targetIndex", data: allIndex },
  { name: "targetDelta", data: allDelta },
  { name: "targetJoints", data: allJoints },
  { name: "landmarks", data: Uint16Array.from(landmarkPool) },
);
let offset = 0;
const chunkTable: Record<string, [number, number]> = {};
for (const c of chunks) {
  chunkTable[c.name] = [offset, c.data.byteLength];
  offset += Math.ceil(c.data.byteLength / 4) * 4;
}
const header = {
  format: "hearth-human",
  version: 1,
  source: "MakeHuman community data: 3dobjs/base.obj (hm08), targets/*, rigs/default.mhskel, rigs/default_weights.mhw",
  license: "CC0 1.0. MakeHuman assets released CC0 in September 2020 by Data Collection AB, Joel Palmius and Jonas Hauquier; original targets (C) 2014 Manuel Bastioni. Baked for Hearth by scripts/bake-human.ts.",
  units: "metres; +y up, +z forward, +x the person's left; rest is Hearth's A-pose, feet not yet on the ground",
  rest: { armAngle: ARM_ANGLE, elbowUnbend: ELBOW_UNBEND, age: "young adult (25)", race: "african, asian, caucasian 1/3 each" },
  welded: NW,
  render: remap.length,
  triangles: tris.length / 3,
  bones: BONES,
  parents: PARENT,
  joints: jointDefs.map((d) => d.name),
  regions: REGIONS,
  targets: targetTable,
  landmarks: landmarkTable,
  chunks: chunkTable,
};
const json = new TextEncoder().encode(JSON.stringify(header));
const jsonPad = Math.ceil(json.length / 4) * 4;
const out = new Uint8Array(16 + jsonPad + offset);
out.set(new TextEncoder().encode("HEARTHMH"), 0);
const dv = new DataView(out.buffer);
dv.setUint32(8, 1, true);
dv.setUint32(12, json.length, true);
out.set(json, 16);
out.fill(0x20, 16 + json.length, 16 + jsonPad);
for (const c of chunks) out.set(new Uint8Array(c.data.buffer, c.data.byteOffset, c.data.byteLength), 16 + jsonPad + chunkTable[c.name][0]);
mkdirSync(dirname(OUT), { recursive: true });
writeFileSync(OUT, out);
const kb = (n: number) => `${(n / 1024).toFixed(0)} KB`;
console.log(`${OUT}: ${kb(out.length)} raw, ${kb(gzipSync(out, { level: 9 }).length)} gzip; ${packed.length} targets, ${entries} entries, ${NJ} joints`);
for (const g of ["macro", "breast", "detail", "expression"]) {
  const rows = packed.filter((p) => p.group === g);
  console.log(`  ${g}: ${rows.length} targets, ${rows.reduce((s, p) => s + p.count, 0)} entries`);
}
