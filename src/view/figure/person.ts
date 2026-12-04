/**
 * One person's body, made from the baked MakeHuman mesh (human.ts): the morph
 * for their look, Hearth's house style laid over it (a slightly larger head and
 * eyes), the shoe lift, and the measurements the clothes, the hair and the
 * poses are cut to. Also the runtime distance field of the body that clothes
 * are cut from, and the bone weights a garment takes from the skin under it.
 */
import type { Appearance } from "../../sim/appearance";
import { BONE, BONE_NAMES, tri, type BodyPlan, type Landmarks } from "./body";
import { createField, sample, type Field, type Shape, type V3 } from "./field";
import { airbrushField, humanAsset, jointOf, morphHuman, relaxUnderEye, weldedNormals, type HumanAsset, type MorphedHuman } from "./human";

/**
 * Hearth's house style over MakeHuman's realistic proportions: the head (all
 * that the head bone carries, blending down the neck) a little larger, and the
 * eyes, with their lids and sockets, larger again (a feminine face's more so).
 */
// (Masculine eyes 1.36, a step past 1.32: at 1.48 they sat large and pasted on in a broad, flat face.)
export const HOUSE_STYLE = { head: 1.17, eyes: 1.36, feminineEyes: 1.45 };
// (Feminine eyes at 1.52, was 1.36: at game distance they still read small next to face_ref_f's.)
/**
 * The house body's long legs (HOUSE_BODY) and trunk (HOUSE_TRUNK) make people about seven and a quarter heads tall, as
 * in the references, but also some 10 cm taller than MakeHuman's; each frame is scaled back to
 * about its old height in the world (beds, doors and seats were laid out for that).
 */
export const HOUSE_SCALE = { feminine: 0.945, masculine: 0.95 };

export type Person = {
  look: Appearance;
  human: MorphedHuman;
  /** Per welded vertex: how much the house style scales the skin locally, so the face moves scale with it. */
  gain: Float32Array;
  lift: number;
  plan: BodyPlan;
  /** Per welded vertex, the bone carrying most of its weight. */
  major: Uint8Array;
  /** Eye centres and ball radius, body metres. */
  eyes: { centre: [V3, V3]; radius: number };
  /** Per welded vertex, 0..1: how much it is ear (from the ear-size target), so hair is never painted there. */
  ear: Float32Array;
};

/**
 * How much each welded vertex belongs to the ears (the pinna, the concha inside
 * it and a 2-3 mm feather round it), so hair is never painted there.
 *
 * The ear-size target alone marks too much: it swells the ear about its root and
 * drags the temple, the skin behind the ear and the mastoid with it. So it only
 * finds the neighbourhood. In there, the side of the skull is fitted by a plane,
 * the pinna is what stands out of that plane, and the mask is the outline of the
 * pinna seen from the side, which takes in the hollow of the concha too.
 */
function earWeights(asset: HumanAsset): Float32Array {
  const n = asset.header.welded;
  const out = new Float32Array(n);
  const t = asset.targetByName.get("ear-scale-incr");
  if (t === undefined) return out;
  const P = asset.positions;
  const near = new Float32Array(n);
  const { offset, count } = asset.targets[t];
  let most = 0;
  for (let e = offset; e < offset + count; e++) {
    const d = Math.hypot(asset.targetDelta[e * 3], asset.targetDelta[e * 3 + 1], asset.targetDelta[e * 3 + 2]);
    near[asset.targetIndex[e]] = d;
    most = Math.max(most, d);
  }
  if (most === 0) return out;
  for (const side of [1, -1]) {
    // The skull's side round the ear: |x| = a + b y + c z, by least squares.
    const A = [0, 0, 0, 0, 0, 0, 0, 0, 0], B = [0, 0, 0];
    for (let v = 0; v < n; v++) {
      const w = near[v] / most;
      if (w < 0.03 || w > 0.3 || Math.sign(P[v * 3]) !== side) continue;
      const row = [1, P[v * 3 + 1], P[v * 3 + 2]], ax = Math.abs(P[v * 3]);
      for (let i = 0; i < 3; i++) {
        B[i] += row[i] * ax;
        for (let j = 0; j < 3; j++) A[i * 3 + j] += row[i] * row[j];
      }
    }
    const plane = solve3(A, B);
    if (!plane) continue;
    const out3 = (v: number) => Math.abs(P[v * 3]) - (plane[0] + plane[1] * P[v * 3 + 1] + plane[2] * P[v * 3 + 2]);
    // The pinna's outline, seen from the side: what stands 4 mm or more out of the skull.
    let y0 = Infinity, y1 = -Infinity, z0 = Infinity, z1 = -Infinity;
    for (let v = 0; v < n; v++) {
      if (near[v] / most < 0.2 || Math.sign(P[v * 3]) !== side || out3(v) < 0.004) continue;
      y0 = Math.min(y0, P[v * 3 + 1]);
      y1 = Math.max(y1, P[v * 3 + 1]);
      z0 = Math.min(z0, P[v * 3 + 2]);
      z1 = Math.max(z1, P[v * 3 + 2]);
    }
    if (!(y1 > y0 && z1 > z0)) continue;
    const cy = (y0 + y1) / 2, cz = (z0 + z1) / 2, ry = (y1 - y0) / 2 + 0.002, rz = (z1 - z0) / 2 + 0.002;
    for (let v = 0; v < n; v++) {
      if (near[v] === 0 || Math.sign(P[v * 3]) !== side || out3(v) < -0.012) continue;
      const r = Math.hypot((P[v * 3 + 1] - cy) / ry, (P[v * 3 + 2] - cz) / rz);
      // (Feathered over the outer few millimetres.)
      out[v] = 1 - ease(0.9, 1.1, r);
    }
  }
  return out;
}

/** Solve a 3x3 system (row-major), or null if it is singular. */
function solve3(A: number[], b: number[]): [number, number, number] | null {
  const det = (m: number[]) => m[0] * (m[4] * m[8] - m[5] * m[7]) - m[1] * (m[3] * m[8] - m[5] * m[6]) + m[2] * (m[3] * m[7] - m[4] * m[6]);
  const d = det(A);
  if (Math.abs(d) < 1e-12) return null;
  const col = (i: number) => A.map((value, k) => (k % 3 === i ? b[Math.floor(k / 3)] : value));
  return [det(col(0)) / d, det(col(1)) / d, det(col(2)) / d];
}

const ease = (lo: number, hi: number, v: number): number => {
  const t = Math.min(1, Math.max(0, (v - lo) / (hi - lo)));
  return t * t * (3 - 2 * t);
};

/** Weight of bone `b` at welded vertex `v`, 0..1. */
function boneWeight(asset: HumanAsset, v: number, b: number): number {
  let w = 0;
  for (let k = 0; k < 4; k++) if (asset.skinIndex[v * 4 + k] === b) w += asset.skinWeight[v * 4 + k] / 255;
  return w;
}

/**
 * Scale the head about the head joint by its bone weight, and each eye (with
 * lids and socket) about its centre with a soft falloff. Positions, joint
 * points and the local gain for the face moves all follow.
 */
function applyHouseStyle(m: MorphedHuman, gain: Float32Array, feminine: boolean): void {
  const { asset, positions: P, joints: J } = m;
  const head = jointOf(m, "head");
  const eyeL = jointOf(m, "eyeL"), eyeR = jointOf(m, "eyeR"), top = jointOf(m, "eyeTopL");
  const r = Math.hypot(top[0] - eyeL[0], top[1] - eyeL[1], top[2] - eyeL[2]);
  const H = HOUSE_STYLE.head, E = feminine ? HOUSE_STYLE.feminineEyes : HOUSE_STYLE.eyes;
  const eyeWeight = (x: number, y: number, z: number, c: number[]): number => {
    const d = Math.hypot(x - c[0], (y - c[1]) * 1.15, z - c[2]);
    // Only the front of the socket: the brow and cheek round it grow less, the skull behind not at all.
    // (A wide, gentle falloff: a narrow one pinches a ring into the cheek and brow round the eye.)
    return 1 - ease(r * 1.05, r * 3.6, d);
  };
  const move = (p: Float32Array, i: number, wHead: number): number => {
    let x = p[i], y = p[i + 1], z = p[i + 2];
    let g = 1;
    for (const c of [eyeL, eyeR]) {
      const w = eyeWeight(x, y, z, c);
      if (w <= 0) continue;
      const k = 1 + (E - 1) * w;
      x = c[0] + (x - c[0]) * k;
      y = c[1] + (y - c[1]) * k;
      z = c[2] + (z - c[2]) * k;
      g *= k;
    }
    const k = 1 + (H - 1) * wHead;
    p[i] = head[0] + (x - head[0]) * k;
    p[i + 1] = head[1] + (y - head[1]) * k;
    p[i + 2] = head[2] + (z - head[2]) * k;
    return g * k;
  };
  for (let v = 0; v < asset.header.welded; v++) gain[v] = move(P, v * 3, boneWeight(asset, v, BONE.head));
  // Joint points on the head ride the head fully; the rest stay.
  const onHead = ["head", "headTop", "eyeL", "eyeR", "eyeFrontL", "eyeFrontR", "eyeTopL", "eyeTopR", "jaw", "teethUpper", "teethUpperFront", "teethLower", "mouth"];
  for (const name of onHead) {
    const i = asset.joint[name] * 3;
    if (name.startsWith("eye")) {
      // The eye centre itself does not move with its own scaling; its top and front do.
      const c = name.endsWith("L") ? eyeL : eyeR;
      const k = E;
      J[i] = c[0] + (J[i] - c[0]) * k;
      J[i + 1] = c[1] + (J[i + 1] - c[1]) * k;
      J[i + 2] = c[2] + (J[i + 2] - c[2]) * k;
    }
    J[i] = head[0] + (J[i] - head[0]) * H;
    J[i + 1] = head[1] + (J[i + 1] - head[1]) * H;
    J[i + 2] = head[2] + (J[i + 2] - head[2]) * H;
  }
}

/**
 * The inside of the mouth reaches down nearly to the skin under the chin; on
 * some faces it shows through there. Draw it in a little toward the lips.
 */
function tuckMouth(m: MorphedHuman): void {
  const P = m.positions;
  const lips = m.asset.landmarks.lipLoop;
  const c = [0, 0, 0];
  for (const v of lips) for (let a = 0; a < 3; a++) c[a] += P[v * 3 + a] / lips.length;
  const onLoop = new Set(lips);
  for (const v of m.asset.landmarks.mouthInterior) {
    if (onLoop.has(v)) continue;
    // Only the deep parts: near the lips it stays where it meets them.
    const d = Math.hypot(P[v * 3] - c[0], P[v * 3 + 1] - c[1], P[v * 3 + 2] - c[2]);
    // Fuller, wider lips (the house face) leave the cheek's inner wall where it was, and near the
    // corners it can poke through the skin as a dotted dark line: all of the inside a few
    // millimetres past the lips is drawn in a little too.
    let near = Infinity;
    for (const u of lips) near = Math.min(near, Math.hypot(P[v * 3] - P[u * 3], P[v * 3 + 1] - P[u * 3 + 1], P[v * 3 + 2] - P[u * 3 + 2]));
    const k = 1 - 0.18 * ease(0.012, 0.03, d) - 0.1 * ease(0.002, 0.008, near);
    for (let a = 0; a < 3; a++) P[v * 3 + a] = c[a] + (P[v * 3 + a] - c[a]) * k;
  }
}

/** Shift every point of the person (positions and joints) by d. */
function shift(m: MorphedHuman, dx: number, dy: number, dz: number): void {
  for (const arr of [m.positions, m.joints])
    for (let i = 0; i < arr.length; i += 3) {
      arr[i] += dx;
      arr[i + 1] += dy;
      arr[i + 2] += dz;
    }
}

/**
 * Point both feet down at the ankle by the angle that lowers the ball of the foot by
 * `drop`, blended by each vertex's weight on the foot bone (so the ankle bends
 * smoothly), then turn the toes back level about the ball.
 */
function tipFeet(m: MorphedHuman, drop: number, major: Uint8Array): void {
  const P = m.positions;
  const n = m.asset.header.welded;
  for (const [bone, name] of [[BONE.footL, "footL"], [BONE.footR, "footR"]] as const) {
    const [, ay, az] = jointOf(m, name);
    // The foot's length: the front of its vertices.
    let front = -Infinity;
    for (let v = 0; v < n; v++) if (major[v] === bone) front = Math.max(front, P[v * 3 + 2]);
    const ballZ = front - 0.062;
    // The ball's underside, before the turn.
    let ballY = Infinity;
    for (let v = 0; v < n; v++) if (major[v] === bone && Math.abs(P[v * 3 + 2] - ballZ) < 0.01) ballY = Math.min(ballY, P[v * 3 + 1]);
    if (!Number.isFinite(ballY)) continue;
    const dy = ballY - ay, dz = ballZ - az;
    // (The ball drops fastest until it is straight under the ankle.)
    let lo = 0, hi = Math.atan2(dz, -dy);
    for (let i = 0; i < 30; i++) {
      const t = (lo + hi) / 2;
      if (dy * Math.cos(t) - dz * Math.sin(t) > dy - drop) lo = t;
      else hi = t;
    }
    const turn = (lo + hi) / 2;
    const by = ay + dy * Math.cos(turn) - dz * Math.sin(turn), bz = az + dy * Math.sin(turn) + dz * Math.cos(turn);
    const w = new Float32Array(n);
    for (let v = 0; v < n; v++) {
      for (let q = 0; q < 4; q++) if (m.asset.skinIndex[v * 4 + q] === bone) w[v] += m.asset.skinWeight[v * 4 + q] / 255;
    }
    for (let v = 0; v < n; v++) {
      if (w[v] <= 0) continue;
      const t = turn * w[v];
      const y = P[v * 3 + 1] - ay, z = P[v * 3 + 2] - az;
      let ny = ay + y * Math.cos(t) - z * Math.sin(t), nz = az + y * Math.sin(t) + z * Math.cos(t);
      // The toes: back up level, about the ball.
      const k = Math.min(1, Math.max(0, (nz - (bz - 0.012)) / 0.03));
      const back = -turn * k * k * (3 - 2 * k) * w[v];
      if (back !== 0) {
        const ry = ny - by, rz = nz - bz;
        ny = by + ry * Math.cos(back) - rz * Math.sin(back);
        nz = bz + ry * Math.sin(back) + rz * Math.cos(back);
      }
      P[v * 3 + 1] = ny;
      P[v * 3 + 2] = nz;
    }
  }
}

/** The skin of one foot and the lower shin over it (welded), for shoes to be cut round. */
export function footMesh(person: Person, side: 1 | -1, top = person.plan.marks.ankle[1] + 0.13): MeshInput & { top: number } {
  const { asset, positions: P, normals } = person.human;
  const all = skinTriangles(asset);
  const kept: number[] = [];
  for (let t = 0; t < all.length; t += 3) {
    let keep = true;
    for (let c = 0; c < 3; c++) {
      const v = all[t + c];
      if (P[v * 3 + 1] > top || P[v * 3] * side < 0.02) keep = false;
    }
    if (keep) kept.push(all[t], all[t + 1], all[t + 2]);
  }
  return { positions: P, normals, triangles: new Uint32Array(kept), top };
}

/**
 * The house trunk: how much longer (metres, before HOUSE_SCALE) the body is from the tops of the
 * thighs to the base of the neck, and the neck itself. MakeHuman has no clean target for a longer
 * trunk; with only longer legs, the people read as short above the waist on stilts. The references
 * are about seven and a quarter heads tall with the crotch a little under half way up.
 * (A neck stretch moves the underside of the jaw, carried partly by the neck, less than the crown:
 * it would squash the chin, so it is left at 0.)
 */
export const HOUSE_TRUNK = { feminine: { trunk: 0.05, neck: 0 }, masculine: { trunk: 0.045, neck: 0 } };

/**
 * Lengthen the trunk and neck in place: a vertical stretch from the hip joints up to the neck's
 * base and again up the neck, carried by the skin weights, so the arms and head ride up whole
 * with the shoulders and skull and the legs stay as they are. The joint points move with it.
 */
export function stretchTrunk(human: MorphedHuman, trunk: number, neck: number): void {
  if (trunk === 0 && neck === 0) return;
  const { asset, positions: P, joints: J } = human;
  const y0 = jointOf(human, "legL")[1] + 0.015;
  const y1 = jointOf(human, "neck")[1];
  const y2 = jointOf(human, "head")[1];
  const ys = jointOf(human, "armL")[1];
  const lift = (y: number): number => (y <= y0 ? 0 : y < y1 ? (trunk * (y - y0)) / (y1 - y0) : y < y2 ? trunk + (neck * (y - y1)) / (y2 - y1) : trunk + neck);
  const shoulder = lift(ys), crown = trunk + neck;
  const byBone = (bone: number, y: number): number =>
    bone <= BONE.neck ? lift(y) : bone === BONE.head ? crown : bone <= BONE.handR ? shoulder : 0;
  const n = asset.header.welded;
  for (let v = 0; v < n; v++) {
    const y = P[v * 3 + 1];
    let d = 0;
    for (let k = 0; k < 4; k++) {
      const w = asset.skinWeight[v * 4 + k];
      if (w) d += (w / 255) * byBone(asset.skinIndex[v * 4 + k], y);
    }
    P[v * 3 + 1] = y + d;
  }
  // The joint points: a bone's own head moves as its bone does; landmarks with the head, hands or feet.
  for (const [name, i] of Object.entries(asset.joint)) {
    const bone = (BONE as Record<string, number>)[name];
    const y = J[i * 3 + 1];
    let d: number;
    if (bone !== undefined) d = bone <= BONE.neck ? lift(y) : byBone(bone, y);
    else if (/^(handTip)/.test(name)) d = shoulder;
    else if (/^(toe)/.test(name)) d = 0;
    else d = crown;
    J[i * 3 + 1] = y + d;
  }
  human.height += crown;
}

type Slab = { minX: number; maxX: number; minZ: number; maxZ: number; n: number };

export function shapePerson(look: Appearance, lift = 0, asset: HumanAsset = humanAsset()): Person {
  const human = morphHuman(look, asset);
  stretchTrunk(human, HOUSE_TRUNK[look.frame].trunk, HOUSE_TRUNK[look.frame].neck);
  const gain = new Float32Array(asset.header.welded);
  applyHouseStyle(human, gain, look.frame === "feminine");
  // The under-eye is evened out after the house eye has grown: evened out before, the lower lid's
  // roll came back larger with the eye, a bag over a groove (see relaxUnderEye).
  relaxUnderEye(human, HOUSE_STYLE.head * (look.frame === "feminine" ? HOUSE_STYLE.feminineEyes : HOUSE_STYLE.eyes), look.frame === "feminine");
  tuckMouth(human);
  // The bigger head may reach a little lower at the chin, never below the soles.
  const P = human.positions;
  const n = asset.header.welded;
  const major = new Uint8Array(n);
  for (let v = 0; v < n; v++) major[v] = asset.skinIndex[v * 4];
  const isTorso = (v: number) => major[v] <= BONE.chest;
  const isArm = (v: number) => major[v] >= BONE.armL && major[v] <= BONE.handR;

  const slab = (y: number, half: number, keep: (v: number) => boolean): Slab => {
    const s: Slab = { minX: Infinity, maxX: -Infinity, minZ: Infinity, maxZ: -Infinity, n: 0 };
    for (let v = 0; v < n; v++) {
      const py = P[v * 3 + 1];
      if (Math.abs(py - y) > half || !keep(v)) continue;
      const x = P[v * 3], z = P[v * 3 + 2];
      if (x < s.minX) s.minX = x;
      if (x > s.maxX) s.maxX = x;
      if (z < s.minZ) s.minZ = z;
      if (z > s.maxZ) s.maxZ = z;
      s.n++;
    }
    return s;
  };

  // Centre the body front to back at the waist, as Hearth's sculpted people were.
  const hips0 = jointOf(human, "hips"), chest0 = jointOf(human, "chest");
  let waistY = hips0[1], waistHalf = Infinity;
  // (From well above the hip joints, where the trunk is no longer mostly the thighs' skin.)
  for (let y = hips0[1] + 0.07; y < chest0[1] + 0.06; y += 0.005) {
    const s = slab(y, 0.006, isTorso);
    if (s.n > 12 && s.maxX < waistHalf) {
      waistHalf = s.maxX;
      waistY = y;
    }
  }
  if (!Number.isFinite(waistHalf)) {
    // (Never on the bodies tried, but the clothes need a waist whatever the mesh does.)
    waistY = jointOf(human, "spine")[1];
    waistHalf = slab(waistY, 0.015, isTorso).maxX;
  }
  const waist = slab(waistY, 0.006, isTorso);
  shift(human, 0, lift, -(waist.minZ + waist.maxZ) / 2);
  waistY += lift;
  // In heels the foot points down from the ankle until the ball is back on the sole,
  // and the toes bend up flat again from the ball.
  if (lift > 0.03) tipFeet(human, lift - 0.0065, major);
  human.airbrush = airbrushField(human, look.frame === "feminine");
  human.normals = weldedNormals(asset, P, human.faceMask, human.airbrush);

  const J = (name: string): V3 => jointOf(human, name);
  const fem = look.frame === "feminine";
  const fat = (look.weight - 0.4) / 0.6;
  const muscle = (look.muscle - 0.4) / 0.6;
  const shoulder = J("armL"), elbow = J("foreL"), wrist = J("handL");
  const hip = J("legL"), knee = J("shinL"), ankle = J("footL");
  const headPivot = J("head");
  const neckJ = J("neck");

  /** Mean distance of the verts of `bones` from the segment a-b, over the part of it from t0 to t1. */
  const radiusAlong = (a: V3, b: V3, t0: number, t1: number, keep: (v: number) => boolean): number => {
    const ux = b[0] - a[0], uy = b[1] - a[1], uz = b[2] - a[2];
    const l2 = ux * ux + uy * uy + uz * uz;
    let sum = 0, count = 0;
    for (let v = 0; v < n; v++) {
      if (!keep(v)) continue;
      const wx = P[v * 3] - a[0], wy = P[v * 3 + 1] - a[1], wz = P[v * 3 + 2] - a[2];
      const t = (wx * ux + wy * uy + wz * uz) / l2;
      if (t < t0 || t > t1) continue;
      const dx = wx - ux * t, dy = wy - uy * t, dz = wz - uz * t;
      sum += Math.sqrt(dx * dx + dy * dy + dz * dz);
      count++;
    }
    return count ? sum / count : 0.03;
  };
  const leftArm = (v: number) => P[v * 3] > 0 && isArm(v);
  const armRadius = radiusAlong(shoulder, elbow, 0.3, 0.6, (v) => leftArm(v) && major[v] === BONE.armL) * 1.1;
  const wristRadius = radiusAlong(elbow, wrist, 0.85, 1.0, (v) => leftArm(v) && major[v] === BONE.foreL) * 1.05;
  const thighSlab = slab(hip[1] + (knee[1] - hip[1]) * 0.15, 0.01, (v) => P[v * 3] > 0.005 && !isArm(v));
  const thighRadius = Number.isFinite(thighSlab.minX) ? (thighSlab.maxX - thighSlab.minX) / 2 : 0.08;
  const ankleRadius = radiusAlong([ankle[0], ankle[1] + 0.06, ankle[2]], ankle, 0, 0.4, (v) => P[v * 3] > 0 && major[v] === BONE.shinL) * 1.04;

  // Hips and seat: the widest the body reaches round the pelvis, arms aside.
  const notArm = (v: number) => !isArm(v);
  const hipSlab = slab(hip[1] + 0.04, 0.012, notArm);
  let seatHalf = 0;
  for (let y = hip[1] - 0.12; y < hip[1] + 0.06; y += 0.01) seatHalf = Math.max(seatHalf, slab(y, 0.006, notArm).maxX);
  // The chest: the front of the bust (or the pectorals) between the chest joint and the shoulders.
  let ribY = chest0[1] + lift, chestFront = -Infinity;
  for (let y = J("chest")[1]; y < shoulder[1] - 0.02; y += 0.005) {
    const s = slab(y, 0.004, isTorso);
    if (s.n && s.maxZ > chestFront) {
      chestFront = s.maxZ;
      ribY = y;
    }
  }
  const rib = slab(ribY, 0.006, (v) => isTorso(v));
  // The crotch: the lowest point of the trunk between the legs.
  let crotchY = Infinity;
  for (let v = 0; v < n; v++) if (isTorso(v) && Math.abs(P[v * 3]) < 0.015 && P[v * 3 + 1] < hip[1] + 0.05) crotchY = Math.min(crotchY, P[v * 3 + 1]);
  if (!Number.isFinite(crotchY)) crotchY = hip[1] - 0.065;
  const neckSlab = slab((neckJ[1] + headPivot[1]) / 2, 0.006, (v) => major[v] === BONE.neck);
  const neckRadius = Number.isFinite(neckSlab.minX) ? (neckSlab.maxX - neckSlab.minX) / 2 : 0.045;
  const neckBase: V3 = [0, neckJ[1], Number.isFinite(neckSlab.minZ) ? (neckSlab.minZ + neckSlab.maxZ) / 2 : neckJ[2]];

  // The top of the shoulder over the arm's joint (Hearth's sculpt set necklines and armholes from it).
  let shoulderTop = shoulder[1];
  for (let v = 0; v < n; v++) if (Math.abs(P[v * 3] - shoulder[0]) < 0.02 && Math.abs(P[v * 3 + 2] - shoulder[2]) < 0.05 && !(major[v] === BONE.head || major[v] === BONE.neck)) shoulderTop = Math.max(shoulderTop, P[v * 3 + 1]);

  // Feet: the toe tips and the back of the heel, for shoes sculpted round them.
  let footMin = Infinity, footMax = -Infinity;
  for (let v = 0; v < n; v++) {
    if (major[v] !== BONE.footL) continue;
    footMin = Math.min(footMin, P[v * 3 + 2]);
    footMax = Math.max(footMax, P[v * 3 + 2]);
  }
  const toe: V3 = [ankle[0] + 0.012, 0.026, footMax - 0.012];
  // The heel: its back, and how high its underside stands (raised in heels).
  let heelLow = Infinity;
  for (let v = 0; v < n; v++) if (major[v] === BONE.footL && P[v * 3 + 2] < footMin + 0.03) heelLow = Math.min(heelLow, P[v * 3 + 1]);
  const heel: V3 = [ankle[0], 0.034 + (Number.isFinite(heelLow) ? Math.max(0, heelLow) : lift), footMin + 0.032];

  // Seated, the thighs lie level and the body rests on their backs: the hips' joint stands
  // above the seat by the depth of thigh behind the hip joint, plus the hips' own height over it.
  const seatSlab = slab(hip[1] - 0.06, 0.012, (v) => P[v * 3] > 0.01 && !isArm(v));
  const backDepth = Number.isFinite(seatSlab.minZ) ? hip[2] - seatSlab.minZ : thighRadius;
  const sitHeight = backDepth + (J("hips")[1] - hip[1]);

  const marks: Landmarks = {
    feminine: fem,
    fat,
    muscle,
    lift,
    hipY: hip[1],
    crotchY,
    waistY,
    ribY,
    shoulderY: shoulderTop - 0.014,
    neckBase,
    headPivot,
    neckRadius,
    shoulder,
    elbow,
    wrist,
    wristRadius,
    armRadius,
    armAngle: Math.atan2(wrist[0] - shoulder[0], shoulder[1] - wrist[1]),
    hip,
    knee,
    ankle,
    thighRadius,
    ankleRadius,
    toe,
    heel,
    waistHalf,
    hipHalf: hipSlab.maxX,
    seatHalf,
    chestHalf: rib.maxX,
    chestFront,
    chestBack: -rib.minZ,
    sitHeight,
    scale: worldScale(look),
  };
  const joints = BONE_NAMES.map((name) => J(name));
  const lo = [Infinity, Infinity, Infinity], hi = [-Infinity, -Infinity, -Infinity];
  for (let v = 0; v < n; v++)
    for (let a = 0; a < 3; a++) {
      lo[a] = Math.min(lo[a], P[v * 3 + a]);
      hi[a] = Math.max(hi[a], P[v * 3 + a]);
    }
  const min: V3 = [lo[0] - 0.09, -0.03, lo[2] - 0.1];
  const max: V3 = [hi[0] + 0.09, hi[1] + 0.06, hi[2] + 0.1];
  const plan: BodyPlan = { marks, joints, min, max };
  const eyeL = J("eyeL"), eyeR = J("eyeR"), eyeTop = J("eyeTopL");
  return {
    look,
    human,
    gain,
    lift,
    plan,
    major,
    eyes: { centre: [eyeL, eyeR], radius: Math.hypot(eyeTop[0] - eyeL[0], eyeTop[1] - eyeL[1], eyeTop[2] - eyeL[2]) },
    ear: earWeights(asset),
  };
}

// ------------------------------------------------------------------ distance field

/** Closest point on triangle abc to p (Ericson), written into out; returns barycentrics u, v, w in bary. */
function closest(px: number, py: number, pz: number, t: Float64Array, bary: Float64Array): void {
  const ax = t[0], ay = t[1], az = t[2];
  const abx = t[3] - ax, aby = t[4] - ay, abz = t[5] - az;
  const acx = t[6] - ax, acy = t[7] - ay, acz = t[8] - az;
  const apx = px - ax, apy = py - ay, apz = pz - az;
  const d1 = abx * apx + aby * apy + abz * apz, d2 = acx * apx + acy * apy + acz * apz;
  if (d1 <= 0 && d2 <= 0) return void ((bary[0] = 1), (bary[1] = 0), (bary[2] = 0));
  const bpx = px - t[3], bpy = py - t[4], bpz = pz - t[5];
  const d3 = abx * bpx + aby * bpy + abz * bpz, d4 = acx * bpx + acy * bpy + acz * bpz;
  if (d3 >= 0 && d4 <= d3) return void ((bary[0] = 0), (bary[1] = 1), (bary[2] = 0));
  const vc = d1 * d4 - d3 * d2;
  if (vc <= 0 && d1 >= 0 && d3 <= 0) {
    const v = d1 / (d1 - d3);
    return void ((bary[0] = 1 - v), (bary[1] = v), (bary[2] = 0));
  }
  const cpx = px - t[6], cpy = py - t[7], cpz = pz - t[8];
  const d5 = abx * cpx + aby * cpy + abz * cpz, d6 = acx * cpx + acy * cpy + acz * cpz;
  if (d6 >= 0 && d5 <= d6) return void ((bary[0] = 0), (bary[1] = 0), (bary[2] = 1));
  const vb = d5 * d2 - d1 * d6;
  if (vb <= 0 && d2 >= 0 && d6 <= 0) {
    const w = d2 / (d2 - d6);
    return void ((bary[0] = 1 - w), (bary[1] = 0), (bary[2] = w));
  }
  const va = d3 * d6 - d5 * d4;
  if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0) {
    const w = (d4 - d3) / (d4 - d3 + (d5 - d6));
    return void ((bary[0] = 0), (bary[1] = 1 - w), (bary[2] = w));
  }
  const denom = 1 / (va + vb + vc);
  const v = vb * denom, w = vc * denom;
  bary[0] = 1 - v - w;
  bary[1] = v;
  bary[2] = w;
}

export type MeshInput = {
  /** Welded positions and smooth normals. */
  positions: Float32Array;
  normals: Float32Array;
  /** Triangles over welded vertices. */
  triangles: Uint32Array;
};

/**
 * A narrow-band signed distance field of a closed-enough triangle mesh, in the
 * sculpt's Field layout: exact within `band` cells of the skin (signed by the
 * smooth normal at the nearest point), and filled further out by a chamfer
 * sweep, its sign by a flood from the box's sides. `closers` (negative inside)
 * are joined in to seal holes such as the eyes. `openBottom` leaves the floor
 * of the box out of the flood, for a mesh cut through there (a head's neck).
 *
 * Triangles are measured exactly only within `exact` cells; from there out to `band` each cell
 * takes the nearest of its neighbours' nearest points on the skin (and that point's normal for
 * its sign). For a fine mesh that is the same field to within a few microns, at a fraction of
 * the cost: each small triangle no longer visits every cell within the whole band of it.
 */
export function meshDistanceField(mesh: MeshInput, min: V3, max: V3, cell: number, closers: Shape[] = [], band = 2, openBottom = false, exact = 1.5): Field {
  const f = createField(min, max, cell);
  const { nx, ny, nz, data } = f;
  const sy = nx, sz = nx * ny;
  const FAR = 1e3;
  const full = band * cell;
  const extend = band > exact;
  const reach = (extend ? exact : band) * cell;
  const known = new Uint8Array(data.length);
  // For the cells measured exactly: the nearest point on the skin, and the smooth normal there.
  const near = extend ? new Float32Array(data.length * 3) : null;
  const facing = extend ? new Float32Array(data.length * 3) : null;
  const P = mesh.positions, N = mesh.normals, T = mesh.triangles;
  const tri = new Float64Array(9);
  const bary = new Float64Array(3);
  for (let t = 0; t < T.length; t += 3) {
    const a = T[t] * 3, b = T[t + 1] * 3, c = T[t + 2] * 3;
    tri[0] = P[a]; tri[1] = P[a + 1]; tri[2] = P[a + 2];
    tri[3] = P[b]; tri[4] = P[b + 1]; tri[5] = P[b + 2];
    tri[6] = P[c]; tri[7] = P[c + 1]; tri[8] = P[c + 2];
    const i0 = Math.max(0, Math.floor((Math.min(tri[0], tri[3], tri[6]) - reach - f.ox) / cell));
    const i1 = Math.min(nx - 1, Math.ceil((Math.max(tri[0], tri[3], tri[6]) + reach - f.ox) / cell));
    const j0 = Math.max(0, Math.floor((Math.min(tri[1], tri[4], tri[7]) - reach - f.oy) / cell));
    const j1 = Math.min(ny - 1, Math.ceil((Math.max(tri[1], tri[4], tri[7]) + reach - f.oy) / cell));
    const k0 = Math.max(0, Math.floor((Math.min(tri[2], tri[5], tri[8]) - reach - f.oz) / cell));
    const k1 = Math.min(nz - 1, Math.ceil((Math.max(tri[2], tri[5], tri[8]) + reach - f.oz) / cell));
    // The triangle's plane: no point is nearer the triangle than the plane, so cells
    // further from the plane than the band (or than what they already hold) are skipped
    // without the full closest-point test.
    let px = (tri[4] - tri[1]) * (tri[8] - tri[2]) - (tri[5] - tri[2]) * (tri[7] - tri[1]);
    let py = (tri[5] - tri[2]) * (tri[6] - tri[0]) - (tri[3] - tri[0]) * (tri[8] - tri[2]);
    let pz = (tri[3] - tri[0]) * (tri[7] - tri[1]) - (tri[4] - tri[1]) * (tri[6] - tri[0]);
    const pl = Math.sqrt(px * px + py * py + pz * pz);
    const flat = pl > 1e-12;
    if (flat) {
      px /= pl;
      py /= pl;
      pz /= pl;
    }
    const pd = px * tri[0] + py * tri[1] + pz * tri[2];
    for (let k = k0; k <= k1; k++) {
      const z = f.oz + k * cell;
      for (let j = j0; j <= j1; j++) {
        const y = f.oy + j * cell;
        let at = i0 + j * sy + k * sz;
        for (let i = i0; i <= i1; i++, at++) {
          const x = f.ox + i * cell;
          if (flat) {
            const off = Math.abs(px * x + py * y + pz * z - pd);
            if (off > reach || off >= Math.abs(data[at])) continue;
          }
          closest(x, y, z, tri, bary);
          const u = bary[0], v = bary[1], w = bary[2];
          const qx = tri[0] * u + tri[3] * v + tri[6] * w, qy = tri[1] * u + tri[4] * v + tri[7] * w, qz = tri[2] * u + tri[5] * v + tri[8] * w;
          const dx = x - qx, dy = y - qy, dz = z - qz;
          const d = Math.sqrt(dx * dx + dy * dy + dz * dz);
          // (Written so a degenerate triangle's NaN never gets in.)
          if (!(d <= reach && d < Math.abs(data[at]))) continue;
          const sx = N[a] * u + N[b] * v + N[c] * w, sY = N[a + 1] * u + N[b + 1] * v + N[c + 1] * w, sZ = N[a + 2] * u + N[b + 2] * v + N[c + 2] * w;
          data[at] = dx * sx + dy * sY + dz * sZ < 0 ? -d : d;
          known[at] = 1;
          if (near && facing) {
            near[at * 3] = qx;
            near[at * 3 + 1] = qy;
            near[at * 3 + 2] = qz;
            facing[at * 3] = sx;
            facing[at * 3 + 1] = sY;
            facing[at * 3 + 2] = sZ;
          }
        }
      }
    }
  }
  if (near && facing) {
    // Out from the exact shell a layer at a time, each new cell taking the nearest of its
    // neighbours' nearest points.
    const offsets: number[] = [];
    for (let dk = -1; dk <= 1; dk++) for (let dj = -1; dj <= 1; dj++) for (let di = -1; di <= 1; di++) if (di || dj || dk) offsets.push(di, dj, dk);
    let front: number[] = [];
    for (let at = 0; at < data.length; at++) if (known[at]) front.push(at);
    const queued = new Uint8Array(data.length);
    const layers = Math.ceil(band - exact) + 1;
    for (let layer = 0; layer < layers && front.length; layer++) {
      const candidates: number[] = [];
      for (const at of front) {
        const i = at % nx, j = ((at / nx) | 0) % ny, k = (at / sz) | 0;
        for (let o = 0; o < offsets.length; o += 3) {
          const ii = i + offsets[o], jj = j + offsets[o + 1], kk = k + offsets[o + 2];
          if (ii < 0 || jj < 0 || kk < 0 || ii >= nx || jj >= ny || kk >= nz) continue;
          const nb = ii + jj * sy + kk * sz;
          if (known[nb] || queued[nb]) continue;
          queued[nb] = 1;
          candidates.push(nb);
        }
      }
      const next: number[] = [];
      const found: number[] = [];
      for (const at of candidates) {
        const i = at % nx, j = ((at / nx) | 0) % ny, k = (at / sz) | 0;
        const x = f.ox + i * cell, y = f.oy + j * cell, z = f.oz + k * cell;
        let best = Infinity, from = -1;
        for (let o = 0; o < offsets.length; o += 3) {
          const ii = i + offsets[o], jj = j + offsets[o + 1], kk = k + offsets[o + 2];
          if (ii < 0 || jj < 0 || kk < 0 || ii >= nx || jj >= ny || kk >= nz) continue;
          const nb = ii + jj * sy + kk * sz;
          if (!known[nb]) continue;
          const dx = x - near[nb * 3], dy = y - near[nb * 3 + 1], dz = z - near[nb * 3 + 2];
          const d2 = dx * dx + dy * dy + dz * dz;
          if (d2 < best) {
            best = d2;
            from = nb;
          }
        }
        const d = Math.sqrt(best);
        if (from < 0 || !(d <= full)) continue;
        found.push(at, from);
      }
      // (Written after the layer is measured, so a layer never reads its own cells.)
      for (let q = 0; q < found.length; q += 2) {
        const at = found[q], from = found[q + 1];
        const i = at % nx, j = ((at / nx) | 0) % ny, k = (at / sz) | 0;
        const dx = f.ox + i * cell - near[from * 3], dy = f.oy + j * cell - near[from * 3 + 1], dz = f.oz + k * cell - near[from * 3 + 2];
        const d = Math.sqrt(dx * dx + dy * dy + dz * dz);
        data[at] = dx * facing[from * 3] + dy * facing[from * 3 + 1] + dz * facing[from * 3 + 2] < 0 ? -d : d;
        known[at] = 1;
        for (let c = 0; c < 3; c++) {
          near[at * 3 + c] = near[from * 3 + c];
          facing[at * 3 + c] = facing[from * 3 + c];
        }
        next.push(at);
      }
      front = next;
    }
  }
  for (const shape of closers) {
    const i0 = Math.max(0, Math.floor((shape.min[0] - full - f.ox) / cell)), i1 = Math.min(nx - 1, Math.ceil((shape.max[0] + full - f.ox) / cell));
    const j0 = Math.max(0, Math.floor((shape.min[1] - full - f.oy) / cell)), j1 = Math.min(ny - 1, Math.ceil((shape.max[1] + full - f.oy) / cell));
    const k0 = Math.max(0, Math.floor((shape.min[2] - full - f.oz) / cell)), k1 = Math.min(nz - 1, Math.ceil((shape.max[2] + full - f.oz) / cell));
    for (let k = k0; k <= k1; k++)
      for (let j = j0; j <= j1; j++)
        for (let i = i0; i <= i1; i++) {
          const at = i + j * sy + k * sz;
          const d = shape.dist(f.ox + i * cell, f.oy + j * cell, f.oz + k * cell);
          if (d > full) continue;
          if (!known[at] || d < data[at]) {
            data[at] = known[at] ? Math.min(data[at], d) : d;
            known[at] = 1;
          }
        }
  }
  // Outside: everything the box's sides reach without crossing the band.
  let outside = floodOutside(known, nx, ny, nz, openBottom, false);
  // A mesh cut through the box's floor that also runs out through its sides low down (a very muscular
  // neck's trapezius out of the head's box) lets the flood in through the cut, and the whole head read
  // as outside: next to no cell inside (the eyes' closers leave a few), the hair's shapes built round
  // it were NaN and the head drew black. Then the sides low down are left out of the flood too.
  if (openBottom) {
    let inside = 0, open = 0;
    for (let at = 0; at < known.length; at++) {
      if (known[at]) continue;
      open++;
      if (!outside[at]) inside++;
    }
    if (inside < open * 0.03) outside = floodOutside(known, nx, ny, nz, openBottom, true);
  }
  // Magnitudes beyond the band by a two-pass chamfer from the band.
  const mag = new Float32Array(data.length);
  for (let at = 0; at < data.length; at++) mag[at] = known[at] ? Math.abs(data[at]) : FAR;
  const c1 = cell, c2 = cell * Math.SQRT2, c3 = cell * Math.sqrt(3);
  // The 13 neighbours already visited in a forward sweep, as offsets into the grid, and their distances.
  const step: number[] = [], cost: number[] = [];
  for (let dk = -1; dk <= 1; dk++)
    for (let dj = -1; dj <= 1; dj++)
      for (let di = -1; di <= 1; di++) {
        const o = di + dj * sy + dk * sz;
        if (o >= 0) continue;
        const m = Math.abs(di) + Math.abs(dj) + Math.abs(dk);
        step.push(o);
        cost.push(m === 1 ? c1 : m === 2 ? c2 : c3);
      }
  const steps = Int32Array.from(step), costs = Float32Array.from(cost);
  // Cells on the box's faces keep what they have; the sweeps run inside them.
  // (The 13 neighbours are held in locals rather than looked up from the arrays: about twice as fast.)
  const pass = (forward: boolean) => {
    const dir = forward ? 1 : -1;
    const [o0, o1, o2, o3, o4, o5, o6, o7, o8, o9, o10, o11, o12] = Array.from(steps, (o) => o * dir);
    const [c0, c1, c2, c3, c4, c5, c6, c7, c8, c9, c10, c11, c12] = costs;
    for (let kk = 1; kk < nz - 1; kk++) {
      const k = forward ? kk : nz - 1 - kk;
      for (let jj = 1; jj < ny - 1; jj++) {
        const j = forward ? jj : ny - 1 - jj;
        let at = (forward ? 1 : nx - 2) + j * sy + k * sz;
        for (let ii = 1; ii < nx - 1; ii++, at += dir) {
          if (known[at]) continue;
          let best = mag[at], m: number;
          if ((m = mag[at + o0] + c0) < best) best = m;
          if ((m = mag[at + o1] + c1) < best) best = m;
          if ((m = mag[at + o2] + c2) < best) best = m;
          if ((m = mag[at + o3] + c3) < best) best = m;
          if ((m = mag[at + o4] + c4) < best) best = m;
          if ((m = mag[at + o5] + c5) < best) best = m;
          if ((m = mag[at + o6] + c6) < best) best = m;
          if ((m = mag[at + o7] + c7) < best) best = m;
          if ((m = mag[at + o8] + c8) < best) best = m;
          if ((m = mag[at + o9] + c9) < best) best = m;
          if ((m = mag[at + o10] + c10) < best) best = m;
          if ((m = mag[at + o11] + c11) < best) best = m;
          if ((m = mag[at + o12] + c12) < best) best = m;
          mag[at] = best;
        }
      }
    }
  };
  pass(true);
  pass(false);
  // The sweeps leave the box's faces alone, so a face cell the band never reached kept FAR. That is
  // harmless outside, but where the mesh is cut through a face (a heavy neck at the floor of the head
  // box) it read as a kilometre inside, and anything pushed out along the field (hanging hair) was
  // thrown hundreds of metres. Such a cell takes its inward neighbour's distance plus a cell.
  for (let k = 0; k < nz; k++)
    for (let j = 0; j < ny; j++)
      for (let i = 0; i < nx; i++) {
        if (i > 0 && j > 0 && k > 0 && i < nx - 1 && j < ny - 1 && k < nz - 1) continue;
        const at = i + j * sy + k * sz;
        if (known[at] || mag[at] < FAR) continue;
        const ii = Math.min(nx - 2, Math.max(1, i)), jj = Math.min(ny - 2, Math.max(1, j)), kk = Math.min(nz - 2, Math.max(1, k));
        const inner = mag[ii + jj * sy + kk * sz];
        if (inner < FAR) mag[at] = inner + c1;
      }
  for (let at = 0; at < data.length; at++) if (!known[at]) data[at] = outside[at] ? mag[at] : -mag[at];
  return f;
}

/**
 * The cells the box's sides reach without crossing a known (band) cell: a flood from the faces
 * (all but the bottom when `openBottom`). The faces are expanded with bounds checks; every cell
 * they lead into lies inside the box, so the rest of the flood needs none (and no divisions).
 */
function floodOutside(known: Uint8Array, nx: number, ny: number, nz: number, openBottom: boolean, lowSidesOpen: boolean): Uint8Array {
  const sy = nx, sz = nx * ny;
  const outside = new Uint8Array(known.length);
  const queue = new Int32Array(known.length);
  let tail = 0;
  const faces: number[] = [];
  // (`lowSidesOpen`: the sides low down are not seeded either, the air there reached from above. Marked
  // 2, as walls: never seeded and never entered, so the flood never steps off the box through them.)
  const low = lowSidesOpen ? Math.floor(ny * 0.3) : 0;
  for (let k = 0; k < nz; k++)
    for (let j = 0; j < low; j++)
      for (let i = 0; i < nx; i++) if ((i === 0 || i === nx - 1 || k === 0 || k === nz - 1) && !known[i + j * sy + k * sz]) outside[i + j * sy + k * sz] = 2;
  for (let k = 0; k < nz; k++)
    for (let j = 0; j < ny; j++) {
      if (j < low) continue;
      const rowFace = k === 0 || k === nz - 1 || j === ny - 1 || (j === 0 && !openBottom);
      for (let i = 0; i < nx; i++) {
        if (!rowFace && i !== 0 && i !== nx - 1) continue;
        const at = i + j * sy + k * sz;
        if (known[at] || outside[at]) continue;
        outside[at] = 1;
        faces.push(at);
      }
    }
  for (const at of faces) {
    const i = at % nx, j = ((at / nx) | 0) % ny, k = (at / sz) | 0;
    const near = [i > 0 ? at - 1 : -1, i < nx - 1 ? at + 1 : -1, j > 0 ? at - sy : -1, j < ny - 1 ? at + sy : -1, k > 0 ? at - sz : -1, k < nz - 1 ? at + sz : -1];
    for (const nb of near) {
      if (nb < 0 || known[nb] || outside[nb]) continue;
      outside[nb] = 1;
      queue[tail++] = nb;
    }
  }
  // (Everything queued from here is off the faces: with an open bottom, the bottom row's cells are
  // not seeded, but are only ever reached from inside, and their neighbour below is checked.)
  const bottom = openBottom ? sy : 0;
  for (let head = 0; head < tail; head++) {
    const at = queue[head];
    let nb = at - 1;
    if (!known[nb] && !outside[nb]) (outside[nb] = 1), (queue[tail++] = nb);
    nb = at + 1;
    if (!known[nb] && !outside[nb]) (outside[nb] = 1), (queue[tail++] = nb);
    nb = at + sy;
    if (!known[nb] && !outside[nb]) (outside[nb] = 1), (queue[tail++] = nb);
    nb = at + sz;
    if (!known[nb] && !outside[nb]) (outside[nb] = 1), (queue[tail++] = nb);
    nb = at - sz;
    if (!known[nb] && !outside[nb]) (outside[nb] = 1), (queue[tail++] = nb);
    nb = at - sy;
    if ((bottom === 0 || (at % sz) >= sy) && !known[nb] && !outside[nb]) (outside[nb] = 1), (queue[tail++] = nb);
  }
  for (let at = 0; at < outside.length; at++) if (outside[at] === 2) outside[at] = 0;
  return outside;
}

/** The welded triangles of the skin, leaving out the regions listed (by render-vertex region of each corner). */
export function skinTriangles(asset: HumanAsset, skip: string[] = []): Uint32Array {
  const skipIds = new Set(skip.map((name) => asset.header.regions.indexOf(name)));
  const out: number[] = [];
  const { index, remap, region } = asset;
  for (let t = 0; t < index.length; t += 3) {
    if (skipIds.has(region[index[t]]) || skipIds.has(region[index[t + 1]]) || skipIds.has(region[index[t + 2]])) continue;
    out.push(remap[index[t]], remap[index[t + 1]], remap[index[t + 2]]);
  }
  return new Uint32Array(out);
}

/** A sphere as a closer. */
export function ball(c: V3, r: number): Shape {
  return { min: [c[0] - r, c[1] - r, c[2] - r], max: [c[0] + r, c[1] + r, c[2] + r], dist: (x, y, z) => Math.hypot(x - c[0], y - c[1], z - c[2]) - r };
}

/** What the body's field is measured from: the skin without the eye sockets and mouth, and balls sealing them. */
export function bodyFieldInput(person: Person): { mesh: MeshInput; balls: { c: V3; r: number }[]; band: number } {
  const { asset } = person.human;
  const triangles = skinTriangles(asset, ["socketL", "socketR", "mouth"]);
  const r = person.eyes.radius * 1.12;
  const balls = person.eyes.centre.map((c) => ({ c, r }));
  const lips = asset.landmarks.lipLoop;
  let mx = 0, my = 0, mz = 0;
  for (const v of lips) {
    mx += person.human.positions[v * 3];
    my += person.human.positions[v * 3 + 1];
    mz += person.human.positions[v * 3 + 2];
  }
  const k = 1 / lips.length;
  balls.push({ c: [mx * k, my * k, mz * k - 0.012], r: 0.016 });
  // (A band of 1.5 cells is watertight for the sign flood and a third cheaper than 2.)
  return { mesh: { positions: person.human.positions, normals: person.human.normals, triangles }, balls, band: 1.5 };
}

/** The person's body as a distance field in body metres, eyes and mouth sealed, for clothes and hair to be cut against. */
export function bodyField(person: Person, cell: number): Field {
  const { mesh, balls, band } = bodyFieldInput(person);
  return meshDistanceField(mesh, person.plan.min, person.plan.max, cell, balls.map(({ c, r }) => ball(c, r)), band);
}

/**
 * A softened copy of a field (box blur along each axis, `passes` times): cloth
 * bridges the body's small forms (nipples, navel, the creases of the skin)
 * rather than showing every one through.
 */
export function smoothField(f: Field, passes = 2): Field {
  const { nx, ny, nz } = f;
  let src = new Float32Array(f.data);
  let dst = new Float32Array(src.length);
  const strides = [1, nx, nx * ny];
  const counts = [nx, ny, nz];
  for (let p = 0; p < passes; p++)
    for (let axis = 0; axis < 3; axis++) {
      const s = strides[axis], c = counts[axis];
      // (Whole rows along x at a time; the cells at the two ends of the axis are done apart, so
      // the inner loop has no tests.)
      for (let k = 0; k < nz; k++)
        for (let j = 0; j < ny; j++) {
          const row = j * nx + k * nx * ny;
          if (axis === 0) {
            const end = row + nx - 1;
            dst[row] = (3 * src[row] + src[row + 1]) * 0.25;
            for (let at = row + 1; at < end; at++) dst[at] = (src[at - 1] + 2 * src[at] + src[at + 1]) * 0.25;
            dst[end] = (src[end - 1] + 3 * src[end]) * 0.25;
            continue;
          }
          const i = axis === 1 ? j : k;
          const end = row + nx;
          if (i === 0) for (let at = row; at < end; at++) dst[at] = (3 * src[at] + src[at + s]) * 0.25;
          else if (i === c - 1) for (let at = row; at < end; at++) dst[at] = (src[at - s] + 3 * src[at]) * 0.25;
          else for (let at = row; at < end; at++) dst[at] = (src[at - s] + 2 * src[at] + src[at + s]) * 0.25;
        }
      [src, dst] = [dst, src];
    }
  return { ...f, data: src };
}

// ------------------------------------------------------------------ weights for clothes

/**
 * Bone weights for a point near the skin, taken from the nearest few skin
 * vertices, so cloth moves exactly as the body under it does.
 */
export function skinWeigher(person: Person): (x: number, y: number, z: number, bones: number[], weights: number[]) => void {
  const { asset, positions: P } = person.human;
  const n = asset.header.welded;
  const size = 0.03;
  const cells = new Map<number, number[]>();
  const key = (i: number, j: number, k: number) => (i + 512) * 1048576 + (j + 512) * 1024 + (k + 512);
  for (let v = 0; v < n; v++) {
    const id = key(Math.floor(P[v * 3] / size), Math.floor(P[v * 3 + 1] / size), Math.floor(P[v * 3 + 2] / size));
    let list = cells.get(id);
    if (!list) cells.set(id, (list = []));
    list.push(v);
  }
  const best = [-1, -1, -1, -1];
  const bestD = [Infinity, Infinity, Infinity, Infinity];
  const per = new Float64Array(BONE_NAMES.length);
  return (x, y, z, bones, weights) => {
    bestD.fill(Infinity);
    best.fill(-1);
    const ci = Math.floor(x / size), cj = Math.floor(y / size), ck = Math.floor(z / size);
    for (let ring = 1; ring <= 4 && best[0] < 0; ring++) {
      for (let k = ck - ring; k <= ck + ring; k++)
        for (let j = cj - ring; j <= cj + ring; j++)
          for (let i = ci - ring; i <= ci + ring; i++) {
            const list = cells.get(key(i, j, k));
            if (!list) continue;
            for (const v of list) {
              const d = (P[v * 3] - x) ** 2 + (P[v * 3 + 1] - y) ** 2 + (P[v * 3 + 2] - z) ** 2;
              if (d >= bestD[3]) continue;
              let s = 3;
              while (s > 0 && bestD[s - 1] > d) {
                bestD[s] = bestD[s - 1];
                best[s] = best[s - 1];
                s--;
              }
              bestD[s] = d;
              best[s] = v;
            }
          }
    }
    per.fill(0);
    let total = 0;
    for (let s = 0; s < 4; s++) {
      const v = best[s];
      if (v < 0) continue;
      const w = 1 / (Math.sqrt(bestD[s]) + 0.004);
      total += w;
      for (let q = 0; q < 4; q++) per[asset.skinIndex[v * 4 + q]] += (w * asset.skinWeight[v * 4 + q]) / 255;
    }
    if (!total) per[0] = 1;
    let sum = 0;
    for (let slot = 0; slot < 4; slot++) {
      let b = 0;
      for (let q = 1; q < per.length; q++) if (per[q] > per[b]) b = q;
      bones[slot] = b;
      weights[slot] = per[b];
      sum += per[b];
      per[b] = 0;
    }
    for (let slot = 0; slot < 4; slot++) {
      weights[slot] /= sum || 1;
      if (weights[slot] === 0) bones[slot] = 0;
    }
  };
}

/** How far a point lies inside the body (negative) or out from it, by the field. */
export function bodyDistance(field: Field): (x: number, y: number, z: number) => number {
  return (x, y, z) => sample(field, x, y, z);
}

/** How much the figure is scaled in the world: the height slider and the frame's house scale (the body's own shape does not change with it). */
export function worldScale(look: Appearance): number {
  return tri(look.height, 0.92, 1, 1.08) * HOUSE_SCALE[look.frame];
}
