import * as THREE from "three";
import type { Appearance } from "../../sim/appearance";
import { DEFAULT_RENDER, RENDER_KEYS, type RenderExtras, type RenderKey, type RenderLook } from "../../sim/look/render";
import { KEY_STAGE, keysAt, type KeyStage } from "../../sim/look/stages";
import { BONE, HIP_REST_DROP, type BodyPlan } from "./body";
import { buildField, dropCrumbs, mapField, meshField, occlusion, sample, type Field, type Surface, type V3 } from "./field";
import { clothMaterial, hairDepthMaterial, hairMaterial, skinMaterial, skinTone, type ClothDetail, type Scalp, type Sway, type Weave } from "./materials";
import { Swing, makeChain } from "./swing";
import { HairRig, RIG_STYLES, fitRig, rigUniforms, type BoneCapsule, type HairRigSpec, type HairRigUniforms } from "./hairrig";
import { beardCover, beardOf, faceUv, paintFace, paintIris, paintLashes, paintTeeth } from "./facepaint";
import { buildFoot, type FootPiece } from "./foot";
import { HAIR_CELL, combDepth, hairline, planHair, strandRidge } from "./hair";
import { meshLocks, planLocks, type Obstacle } from "./locks";
import { buildOutfit, paletteOf, shoeLift, type Weigh } from "./outfit";
import { HUMAN_MOVES, handMorph, humanBones, humanGeometry, jointOf, moveDeltas, type HandMorph, type HandShape, type HumanMove } from "./human";
import { bodyField, bodyFieldInput, footMesh, shapePerson, skinWeigher, smoothField, worldScale, type Person } from "./person";
import type { FieldJob } from "./fieldworker";
import { fitHeadSpace, headField, planHeadFor, type HeadPlan, type HeadSpace } from "./headplan";
import { buildWear, type WearContext } from "./wear";

/** The face's moves, in the order `express` takes them. */
export const FACE_MOVES = ["jaw", "smile", "frown", "browUp", "browDown", "pucker"] as const;
export type FaceMove = (typeof FACE_MOVES)[number];

export type Figure = {
  group: THREE.Group;
  bones: THREE.Bone[];
  plan: BodyPlan;
  /** Close the eyes: 0 open, 1 shut. */
  blink: (amount: number) => void;
  /** Turn the eyes: `across` to the person's left, `up` toward the brow, in radians. */
  gaze: (across: number, up: number) => void;
  /** Set how far the face has moved into an expression. 0 is at rest; 1 is the full move. Jaw below 0 is held shut. */
  express: (move: FaceMove, amount: number) => void;
  /** Shape the hands: relaxed (the rest hand), open, flat or a loose grip, the left then the right. */
  hands: (left: HandShape, right: HandShape) => void;
  /** Call after the pendulums move, to pass their positions to the surfaces. */
  settle: () => void;
  /**
   * Pendulums for the hair (its rig, see hairrig.ts) and for a skirt's hem, or null where there is nothing
   * to swing; tick takes the frame's time for the hanging jewellery (wear/hang.ts), hair or no hair.
   */
  swing: { hair: HairRig | null; cloth: Swing | null; headScale: number; tick: (dt: number) => void };
  /**
   * Take a new look by repainting the clothes and shoes in place, when only their colours
   * changed. Returns false (and changes nothing) when the look needs a rebuild.
   */
  recolor: (look: LookInput) => boolean;
  /**
   * Take a new look by putting on other jewellery or piercings (or the same in another metal),
   * when only those changed: they alone are made again. Returns false (and changes nothing) when
   * the look needs more than that.
   */
  dress: (look: LookInput) => boolean;
  dispose: () => void;
};

const BODY_CELL = 0.008;
/** Hearth's resting jaw is a little shut (-0.1); the mesh's rest mouth is already closed, so the jaw opens only past it. */
const JAW_REST = -0.1;

const WEAVES: Record<string, Weave> = {
  sweater: "knit", croptop: "knit", cardigan: "knit", hoodie: "knit",
  tee: "fine", tank: "fine", under: "fine", shirt: "fine", dress: "fine", mini: "fine", skirt: "fine", trousers: "fine", leggings: "plain",
  jeans: "denim", shorts: "denim",
};

/** What a crease does to colour: skin warms and darkens, cloth and hair just darken. */
type Shade = { fields: Field[]; reach: number; into: THREE.Color; depth: number };

export function toGeometry(
  surface: Surface,
  color: (x: number, y: number, z: number, out: THREE.Color) => void,
  weigh?: Weigh,
  shade?: Shade,
  shut?: Float32Array,
): THREE.BufferGeometry {
  const geometry = new THREE.BufferGeometry();
  const count = surface.positions.length / 3;
  // (A crease shade already worked out for this surface, kept with it.)
  if (shut) geometry.userData.shut = shut;
  geometry.setAttribute("position", new THREE.BufferAttribute(surface.positions, 3));
  geometry.setAttribute("normal", new THREE.BufferAttribute(surface.normals, 3));
  geometry.setAttribute("color", new THREE.BufferAttribute(new Float32Array(count * 3), 3));
  paintGeometry(geometry, color, shade);
  if (weigh) {
    const [index, weight] = skinAttributes(surface.positions, weigh);
    geometry.setAttribute("skinIndex", index);
    geometry.setAttribute("skinWeight", weight);
  }
  geometry.setIndex(new THREE.BufferAttribute(surface.indices, 1));
  geometry.computeBoundingSphere();
  return geometry;
}

/** Skin indices and weights for every point of `positions`. */
function skinAttributes(positions: Float32Array, weigh: Weigh): [THREE.BufferAttribute, THREE.BufferAttribute] {
  const count = positions.length / 3;
  const index = new Uint16Array(count * 4);
  const weight = new Float32Array(count * 4);
  const bones = [0, 0, 0, 0];
  const weights = [0, 0, 0, 0];
  for (let i = 0; i < count; i++) {
    weigh(positions[i * 3], positions[i * 3 + 1], positions[i * 3 + 2], bones, weights);
    index.set(bones, i * 4);
    weight.set(weights, i * 4);
  }
  return [new THREE.BufferAttribute(index, 4), new THREE.BufferAttribute(weight, 4)];
}

/**
 * Seated, the seat is pressed flat onto the chair. Without it the buttocks, carried by the hips
 * while the thighs come forward, hang below the backs of the thighs as a round bag, and every
 * skirt or pair of trousers over them follows. For each vertex of a skinned geometry (in rest
 * space) whose weight is the hips' rather than the legs', and that lies behind the hip joints
 * and below the plane the backs of the level thighs make, the lift up to that plane (`below`
 * metres under it for cloth, which lies between the skin and the chair). Sparse: vertex, lift.
 */
function seatPress(geometry: THREE.BufferGeometry, plan: BodyPlan, below: number): { verts: Uint32Array; lift: Float32Array } {
  const P = geometry.getAttribute("position").array as Float32Array;
  const bones = geometry.getAttribute("skinIndex").array as ArrayLike<number>;
  const weights = geometry.getAttribute("skinWeight").array as ArrayLike<number>;
  const hip = plan.joints[BONE.legL];
  const seat = plan.joints[BONE.hips][1] - plan.marks.sitHeight - below;
  const legBones = new Set<number>([BONE.legL, BONE.legR, BONE.shinL, BONE.shinR, BONE.footL, BONE.footR]);
  const verts: number[] = [], lift: number[] = [];
  for (let i = 0; i < P.length / 3; i++) {
    const y = P[i * 3 + 1], z = P[i * 3 + 2];
    if (y >= seat) continue;
    const b0 = Math.min(1, Math.max(0, (hip[2] + 0.01 - z) / 0.05));
    const behind = b0 * b0 * (3 - 2 * b0);
    if (behind <= 0) continue;
    let legs = 0;
    for (let k = 0; k < 4; k++) if (legBones.has(bones[i * 4 + k])) legs += weights[i * 4 + k];
    const up = (seat - y) * Math.max(0, 1 - legs) * behind;
    if (up < 1e-4) continue;
    verts.push(i);
    lift.push(up);
  }
  return { verts: Uint32Array.from(verts), lift: Float32Array.from(lift) };
}

/**
 * Seated, a skirt below the hips goes with the thigh under it, wholly, and the cloth between the
 * thighs half with each: the body's own weights there are partly the hips' and the spine's, and
 * cloth carried by them stayed upright as the thighs came forward, standing out at the sides
 * below the lap as a flared rim.
 */
function lapWeigher(plan: BodyPlan, weigh: Weigh): Weigh {
  const hip = plan.joints[BONE.legL];
  const hx = Math.abs(hip[0]);
  const crotch = plan.marks.crotchY;
  const share = new Map<number, number>();
  return (x, y, z, bones, weights) => {
    weigh(x, y, z, bones, weights);
    // (The seat, behind the hip joints, stays with the hips on the chair: only the backs of the
    // thighs, below the crotch, go with them.)
    const f0 = Math.min(1, Math.max(0, (z - hip[2] + 0.05) / 0.07));
    const front = f0 * f0 * (3 - 2 * f0);
    // (Behind, the change from the hips to the leg is short and just under the crotch: cloth there
    // shared between them hung below the thighs as a bag.)
    const top = crotch + (hip[1] + 0.03 - crotch) * front;
    const full = crotch - 0.03 + (hip[1] - 0.05 - crotch + 0.03) * front;
    const u = Math.min(1, Math.max(0, (top - y) / (top - full)));
    // (Cloth well behind the hip joints lies on the buttocks, which stay with the hips, pressed
    // onto the seat: given to the leg it swung down under the thigh, a bag below the lap.)
    // (Wholly the hips', not the skin's mix there: half carried by the leg, it still sagged.)
    const b0 = Math.min(1, Math.max(0, (z - (hip[2] - 0.115)) / 0.045));
    const seatOnly = y < hip[1] ? 1 - Math.max(front, b0 * b0 * (3 - 2 * b0)) : 0;
    const t = u * u * (3 - 2 * u) * (1 - seatOnly);
    if (t <= 0 && seatOnly <= 0) return;
    share.clear();
    for (let k = 0; k < 4; k++) if (weights[k] > 0) share.set(bones[k], (share.get(bones[k]) ?? 0) + weights[k] * (1 - t) * (1 - seatOnly));
    share.set(BONE.hips, (share.get(BONE.hips) ?? 0) + seatOnly);
    // (Half and half on the centre line, all to one side by about two thirds of the way out to the hip joint.)
    const c = Math.min(1, Math.max(0, x / (hx * 1.3) + 0.5));
    const left = hip[0] > 0 ? c : 1 - c;
    share.set(BONE.legL, (share.get(BONE.legL) ?? 0) + t * left);
    share.set(BONE.legR, (share.get(BONE.legR) ?? 0) + t * (1 - left));
    const top4 = [...share].sort((a, b) => b[1] - a[1]).slice(0, 4);
    const sum = top4.reduce((acc, [, w]) => acc + w, 0) || 1;
    for (let k = 0; k < 4; k++) {
      bones[k] = top4[k]?.[0] ?? 0;
      weights[k] = (top4[k]?.[1] ?? 0) / sum;
    }
  };
}

/**
 * A skirt's seated shape, in rest space: below the crotch the cloth is wrapped round the thighs
 * (a few millimetres off the skin, closer at the hem), with a web across between them that sags
 * toward the knees; the hem's underside outside that web is dropped. Skinned to the legs, it
 * then lies on the lap instead of standing out from it as a drum.
 */
const _lieQ = new THREE.Quaternion();
const _bent = new THREE.Vector3();
const _lieUp = new THREE.Vector3();

/**
 * A standing skirt is a shell, not a filled bell: the cloth field is solid, so its cut hem closed
 * in a flat disc that read from any low view as a painted drum with the legs through it. Here the
 * disc is kept only as a thin rim (a few millimetres in from the outside) and the rest of it is
 * raised up inside the skirt to just under the crotch, so from below the hem is a fine edge round
 * a shadowed opening. (Only the standing shape: the seated and lying shapes are made from the
 * closed form and keep their own hem.) Works in place on `position` and `normal`.
 */
function hollowHem(position: Float32Array, normal: Float32Array, _index: ArrayLike<number>, roof: number): Float32Array | null {
  const count = position.length / 3;
  let hemY = Infinity;
  for (let i = 0; i < count; i++) hemY = Math.min(hemY, position[i * 3 + 1]);
  if (!(roof > hemY + 0.03)) return null;
  const cap: number[] = [], rim: number[] = [];
  for (let i = 0; i < count; i++) {
    const y = position[i * 3 + 1];
    if (y > hemY + 0.02) continue;
    if (normal[i * 3 + 1] < -0.7 && y < hemY + 0.012) cap.push(i);
    else if (normal[i * 3 + 1] > -0.5) rim.push(i);
  }
  if (!cap.length || !rim.length) return null;
  // The outer shell's radius round its axis at the roof's height, per direction. A flared skirt is
  // narrower there than at its hem, so a cap point raised straight up came out through the shell
  // (dark flaps down both hips of a midi, speckle down the sides of a mini). Each raised point is
  // also drawn in toward the axis, along a straight line that stays inside the shell's cone.
  const BINS = 72;
  const shellR = new Float32Array(BINS);
  let cx = 0, cz = 0, cn = 0;
  const ring: number[] = [];
  for (let i = 0; i < count; i++) {
    if (Math.abs(position[i * 3 + 1] - roof) > 0.012 || normal[i * 3 + 1] < -0.5) continue;
    ring.push(i);
    cx += position[i * 3];
    cz += position[i * 3 + 2];
    cn++;
  }
  if (!cn) return null;
  cx /= cn;
  cz /= cn;
  const binOf = (x: number, z: number): number => ((Math.round(((Math.atan2(x - cx, z - cz) / (2 * Math.PI)) * BINS) % BINS) + BINS) % BINS);
  for (const i of ring) {
    const x = position[i * 3], z = position[i * 3 + 2];
    const b = binOf(x, z);
    shellR[b] = Math.max(shellR[b], Math.hypot(x - cx, z - cz));
  }
  // (Directions with no shell point at that height take their nearest neighbour's radius.)
  for (let pass = 0; pass < BINS; pass++) {
    let empty = false;
    for (let b = 0; b < BINS; b++) {
      if (shellR[b] > 0) continue;
      const near = Math.max(shellR[(b + 1) % BINS], shellR[(b + BINS - 1) % BINS]);
      if (near > 0) shellR[b] = near;
      else empty = true;
    }
    if (!empty) break;
  }
  const moved = new Float32Array(count);
  const inside = new Float32Array(count);
  for (const i of cap) {
    const x = position[i * 3], z = position[i * 3 + 2];
    let d = Infinity;
    for (const r of rim) d = Math.min(d, Math.hypot(position[r * 3] - x, position[r * 3 + 2] - z));
    // (The whole cap is lining, fading in across the flat turned edge: left in the outside's pattern,
    // each long inner-wall triangle shaded from it up to the dark, in pale streaks.)
    const w = Math.min(1, Math.max(0, (d - 0.002) / 0.007));
    inside[i] = w * w * (3 - 2 * w);
    // (A flat turned edge about a centimetre wide stays at the hem, all round, between the outside
    // and the lining: raised from the rim itself, the long faces between ran up the lining in spikes.)
    const u = Math.min(1, Math.max(0, (d - 0.009) / 0.012));
    const t = u * u * (3 - 2 * u);
    if (t <= 0) continue;
    const r = Math.hypot(x - cx, z - cz);
    // (Six millimetres inside the shell: its cloth is about that thick at the roof.)
    const s = r > 1e-6 ? Math.min(1, Math.max(0, shellR[binOf(x, z)] - 0.008) / r) : 1;
    const k = 1 - t * (1 - s);
    position[i * 3] = cx + (x - cx) * k;
    position[i * 3 + 2] = cz + (z - cz) * k;
    position[i * 3 + 1] += (roof - position[i * 3 + 1]) * t;
    moved[i] = t;
  }
  // The lining's normals face down and in toward the axis, smoothly: from its own long, thin faces
  // they came out in facets, lit as pale stripes up the inner wall.
  for (let i = 0; i < count; i++) {
    if (!moved[i]) continue;
    const dx = position[i * 3] - cx, dz = position[i * 3 + 2] - cz;
    const r = Math.hypot(dx, dz) || 1;
    const nx = (-dx / r) * 0.35, nz = (-dz / r) * 0.35;
    const m = Math.hypot(nx, 1, nz);
    normal.set([nx / m, -1 / m, nz / m], i * 3);
  }
  return inside;
}

function lapShape(geometry: THREE.BufferGeometry, plan: BodyPlan, field: Field): { position: Float32Array; normal: Float32Array; index: Uint32Array } {
  const N = geometry.getAttribute("normal").array as Float32Array;
  const I = geometry.getIndex()!.array as ArrayLike<number>;
  const m = plan.marks;
  const hip = plan.joints[BONE.legL], knee = plan.joints[BONE.shinL];
  const yTop = hip[1] + 0.03;
  // A skirt longer than the thigh rides up when seated: below the crotch its length is taken in so
  // the hem ends just short of the knee (past the knee it stood out in front of them as a box, its
  // hem face hanging between the knees).
  const P = Float32Array.from(geometry.getAttribute("position").array as Float32Array);
  const count = P.length / 3;
  let hemY = Infinity;
  for (let i = 0; i < count; i++) hemY = Math.min(hemY, P[i * 3 + 1]);
  const hemTo = knee[1] + 0.045;
  if (hemY < hemTo && m.crotchY > hemTo + 0.05) {
    const k = (m.crotchY - hemTo) / (m.crotchY - hemY);
    for (let i = 0; i < count; i++) {
      const y = P[i * 3 + 1];
      if (y < m.crotchY) P[i * 3 + 1] = m.crotchY - (m.crotchY - y) * k;
    }
    hemY = hemTo;
  }
  // The leg's axis (left side; the right is its mirror) at a height.
  const axis = (y: number): [number, number] => {
    const t = Math.min(1, Math.max(0, (hip[1] - y) / (hip[1] - knee[1])));
    return [hip[0] + (knee[0] - hip[0]) * t, hip[2] + (knee[2] - hip[2]) * t];
  };
  // The hem's underside, told before the front is let down (below).
  const underside = new Uint8Array(count);
  for (let i = 0; i < count; i++) underside[i] = P[i * 3 + 1] < hemY + 0.03 ? (N[i * 3 + 1] < -0.55 ? 1 : 2) : 0;
  // A short skirt's front is let down along the lap, to about the middle of the thigh: taken up as
  // far as it hangs standing, seen from above it covered only the top of the thigh. (The back keeps
  // its length, under the seat.)
  if (hemY > hemTo + 0.02) {
    const reach = Math.min(1.45, (m.crotchY - hemTo) / Math.max(0.02, m.crotchY - hemY));
    let low = Infinity;
    for (let i = 0; i < count; i++) {
      const y = P[i * 3 + 1];
      if (y >= m.crotchY) continue;
      const f0 = Math.min(1, Math.max(0, (P[i * 3 + 2] - axis(y)[1] + 0.01) / 0.05));
      const f = f0 * f0 * (3 - 2 * f0);
      P[i * 3 + 1] = m.crotchY - (m.crotchY - y) * (1 + (reach - 1) * f);
      low = Math.min(low, P[i * 3 + 1]);
    }
    hemY = low;
  }
  // How far the thigh's skin lies from its axis, in a direction (cached by 5 mm and 10 degrees).
  const radii = new Map<number, number>();
  const radius = (y: number, dx: number, dz: number): number => {
    const a = Math.round(Math.atan2(dz, dx) / (Math.PI / 18));
    const j = Math.round(y / 0.005);
    const key = j * 64 + a + 32;
    let r = radii.get(key);
    if (r === undefined) {
      const yy = j * 0.005, ang = a * (Math.PI / 18);
      const [cx, cz] = axis(yy);
      const ux = Math.cos(ang), uz = Math.sin(ang);
      r = 0.02;
      while (r < 0.2 && sample(field, cx + ux * r, yy, cz + uz * r) < 0) r += 0.002;
      radii.set(key, r);
    }
    return r;
  };
  const out = new Float32Array(P);
  const cap = new Uint8Array(count);
  // How deep the hem's underside reaches from the leg axis, front and back, to map it onto the web.
  let depth = 0.05;
  for (let i = 0; i < count; i++) if (underside[i] === 2 && N[i * 3 + 1] > -0.55) depth = Math.max(depth, Math.abs(P[i * 3 + 2] - axis(P[i * 3 + 1])[1]));
  for (let i = 0; i < count; i++) {
    const x = P[i * 3], y = P[i * 3 + 1], z = P[i * 3 + 2];
    const w = Math.min(1, Math.max(0, (yTop - y) / (yTop - m.crotchY)));
    if (w <= 0) continue;
    const ax = Math.abs(x);
    const [cx, cz] = axis(y);
    const off = 0.0075 + 0.007 * Math.min(1, Math.max(0, (y - hemY) / Math.max(0.01, yTop - hemY)));
    const under = underside[i] === 1;
    if (ax < cx && y < m.crotchY) {
      // Between the thighs: the web across from one to the other, the front sagging toward the knees.
      const front = radius(y, 0, 1) + off, back = radius(y, 0, -1) + off;
      const along = Math.min(1, Math.max(0, (m.crotchY - y) / (m.crotchY - knee[1])));
      const sag = 0.55 * front * along * (1 - (ax / cx) ** 2);
      const s = under ? Math.max(-1, Math.min(1, (z - cz) / depth)) : z > cz ? 1 : -1;
      // (Toward the knees the web is one thin sheet: its back comes up under the front.)
      const low = cz + front - sag - 0.006;
      const rear = cz - back + (low - (cz - back)) * Math.min(1, along * 1.6);
      const tz = s > 0 ? cz + s * (front - sag) : cz + (rear - cz) * -s;
      out[i * 3 + 2] = z + (tz - z) * w;
      continue;
    }
    if (under && y < m.crotchY) cap[i] = 1;
    // Elsewhere the cloth is drawn in onto the skin (the thigh, the seat), so it moves as the skin does.
    let px = x, py = y, pz = z;
    for (let it = 0; it < 4; it++) {
      const d = sample(field, px, py, pz) - off;
      const gx = sample(field, px + 0.002, py, pz) - sample(field, px - 0.002, py, pz);
      const gy = sample(field, px, py + 0.002, pz) - sample(field, px, py - 0.002, pz);
      const gz = sample(field, px, py, pz + 0.002) - sample(field, px, py, pz - 0.002);
      const l = Math.hypot(gx, gy, gz);
      if (l < 1e-6) break;
      // (Only inward, and level: the hem keeps its height.)
      const step = Math.max(0, d) / l;
      px -= gx * step;
      pz -= gz * step;
      py -= gy * step * 0.3;
    }
    out[i * 3] = x + (px - x) * w;
    out[i * 3 + 1] = y + (py - y) * w;
    out[i * 3 + 2] = z + (pz - z) * w;
  }
  // Below the crotch the cloth over both thighs is laid on the hull round them: a flat top across
  // the fronts of the thighs (the lap, seated), round over their outer sides, and a flat underside
  // on the plane of their backs (the seat). Wrapped round each thigh, the skirt read as a padded
  // pair of shorts. The inner face keeps its depth under the outer.
  {
    // (From just under the hip joints: higher up, the flare of the hips stood out at the seat's sides as a cushion.)
    const lean = (y: number): number => Math.min(1, Math.max(0, (hip[1] - 0.01 - y) / Math.max(0.02, hip[1] - 0.01 - m.crotchY)));
    for (let i = 0; i < count; i++) {
      const y = P[i * 3 + 1];
      const k = lean(y);
      if (k <= 0) continue;
      const [cx, cz] = axis(y);
      const acx = Math.abs(cx);
      const front = radius(y, 0, 1), back = radius(y, 0, -1), side = radius(y, 1, 0);
      const x = out[i * 3], z = out[i * 3 + 2];
      // (The inner face: its normal points back toward the middle. The hem's underside lies
      // halfway between the faces, so the hem is a thin closed edge with no hole into the cloth.)
      const c = Math.max(-acx, Math.min(acx, x));
      const inner = N[i * 3] * (x - c) + N[i * 3 + 2] * (z - cz) < 0;
      const shrink = cap[i] ? 0.0018 : inner ? 0.0035 : 0;
      // The hull of the two thighs: flat across the lap and the seat between their middles, round
      // over their outsides, close on the skin. (A box with square corners stood off the thighs as
      // a padded slab.)
      const dx = x - c, dz = z - cz;
      const ex = side + 0.0065 - shrink, ez = (dz > 0 ? front + 0.006 : back + 0.008) - shrink;
      const l = Math.hypot(dx / ex, dz / ez) || 1;
      const tx = c + dx / l;
      let tz = cz + dz / l;
      // Between the thighs nothing holds the lap up: the front sags there, more toward the hem,
      // but never below the thighs' own round fronts. (Sagging all the way out to the leg axes, the
      // inner half of each thigh came up through the lap.)
      if (Math.abs(x) < acx && dz > 0) {
        const along = Math.min(1, Math.max(0, (m.crotchY - y) / Math.max(0.02, m.crotchY - hemY)));
        const q = Math.abs(x) / acx;
        const sag = front * 0.3 * along * (1 - q * q);
        const inner = Math.max(0.02, radius(y, -1, 0));
        const u = Math.min(1, (acx - Math.abs(x)) / inner);
        const skinTop = cz + front * Math.sqrt(Math.max(0, 1 - u * u)) + 0.006 - shrink;
        const k2 = Math.min(1, (dz / l) / ez);
        tz = Math.max(tz - sag * k2, Math.min(tz, skinTop));
      }
      out[i * 3] = x + (tx - x) * k;
      out[i * 3 + 2] = z + (tz - z) * k;
    }
  }
  // (The hem's underside is kept: laid between the two faces it closes the hem.)
  const kept = Uint32Array.from(I);
  const temp = new THREE.BufferGeometry();
  temp.setAttribute("position", new THREE.BufferAttribute(out, 3));
  temp.setIndex(new THREE.BufferAttribute(kept, 1));
  temp.computeVertexNormals();
  const computed = temp.getAttribute("normal").array as Float32Array;
  const normals = new Float32Array(N);
  for (let i = 0; i < count; i++) {
    const w = Math.min(1, Math.max(0, (yTop - P[i * 3 + 1]) / 0.03));
    if (w <= 0) continue;
    const nx = N[i * 3] + (computed[i * 3] - N[i * 3]) * w, ny = N[i * 3 + 1] + (computed[i * 3 + 1] - N[i * 3 + 1]) * w, nz = N[i * 3 + 2] + (computed[i * 3 + 2] - N[i * 3 + 2]) * w;
    const l = Math.hypot(nx, ny, nz) || 1;
    normals.set([nx / l, ny / l, nz / l], i * 3);
  }
  temp.dispose();
  return { position: out, normal: normals, index: kept };
}

/**
 * A skirt lying down (the person on the back): below the hips its cloth falls along the body's
 * -z (toward the mattress) onto the legs, instead of standing off them as a drum. Front cloth
 * lies on the fronts of the thighs, sagging across between them; back cloth is pressed under
 * them; the sides fall in to the outsides of the thighs. Skinned to the body like trousers.
 */
function lieShape(geometry: THREE.BufferGeometry, plan: BodyPlan, field: Field): { position: Float32Array; normal: Float32Array; index: Uint32Array } {
  const P = geometry.getAttribute("position").array as Float32Array;
  const N = geometry.getAttribute("normal").array as Float32Array;
  const I = geometry.getIndex()!.array as ArrayLike<number>;
  const count = P.length / 3;
  const m = plan.marks;
  const hip = plan.joints[BONE.legL], knee = plan.joints[BONE.shinL];
  const yTop = m.hipY + 0.02;
  let hemY = Infinity;
  for (let i = 0; i < count; i++) hemY = Math.min(hemY, P[i * 3 + 1]);
  const axisZ = (y: number): number => {
    const t = Math.min(1, Math.max(0, (hip[1] - y) / (hip[1] - knee[1])));
    return hip[2] + (knee[2] - hip[2]) * t;
  };
  const G = 0.004;
  // The front and back of the body along z through (x, y), on a 4 mm grid (NaN where the line misses).
  const spans = new Map<number, [number, number]>();
  const span = (x: number, y: number): [number, number] => {
    const i = Math.round(x / G), j = Math.round(y / G);
    const key = (j + 2048) * 4096 + i + 2048;
    let got = spans.get(key);
    if (got) return got;
    const cx = i * G, cy = j * G, cz = axisZ(cy);
    const edge = (from: number, to: number): number => {
      const dir = Math.sign(to - from);
      let z = from;
      while ((to - z) * dir > 0 && sample(field, cx, cy, z) > 0) z += dir * 0.006;
      if ((to - z) * dir <= 0) return NaN;
      // (Back a step, then in by millimetres.)
      z -= dir * 0.006;
      while (sample(field, cx, cy, z) > 0) z += dir * 0.0015;
      return z;
    };
    const front = edge(cz + 0.2, cz - 0.2);
    got = [front, Number.isNaN(front) ? NaN : edge(cz - 0.2, cz + 0.2)];
    spans.set(key, got);
    return got;
  };
  // Per row (4 mm): the leg's inner and outer edges across x, the top of the thigh (its highest
  // front point and where it is), and the thigh's middle in z (left side; the right is its mirror).
  type Row = { inner: number; outer: number; top: number; topX: number; mid: number };
  const rows = new Map<number, Row>();
  const row = (y: number): Row => {
    const j = Math.round(y / G);
    let got = rows.get(j);
    if (got) return got;
    got = { inner: NaN, outer: NaN, top: -1, topX: 0, mid: axisZ(j * G) };
    for (let x = 0; x < 0.3; x += G) {
      const [f, b] = span(x, j * G);
      if (Number.isNaN(f)) continue;
      if (Number.isNaN(got.inner)) got.inner = x;
      got.outer = x;
      if (f > got.top) {
        got.top = f;
        got.topX = x;
        got.mid = (f + b) / 2;
      }
    }
    rows.set(j, got);
    return got;
  };
  // The skirt's own depth per row: where its front and back are, to say how far toward either a vertex lies.
  const depth = new Map<number, [number, number]>();
  for (let i = 0; i < count; i++) {
    const j = Math.round(P[i * 3 + 1] / G);
    const d = depth.get(j) ?? [Infinity, -Infinity];
    d[0] = Math.min(d[0], P[i * 3 + 2]);
    d[1] = Math.max(d[1], P[i * 3 + 2]);
    depth.set(j, d);
  }
  const out = new Float32Array(P);
  const cap = new Uint8Array(count);
  // Each vertex's move, smoothed over the mesh before it is made (the rows are 4 mm apart, and a
  // move taken row by row left steps and spikes).
  const move = new Float32Array(count * 2);
  const moved = new Uint8Array(count);
  for (let i = 0; i < count; i++) {
    const x = P[i * 3], y = P[i * 3 + 1], z = P[i * 3 + 2];
    const w = Math.min(1, Math.max(0, (yTop - y) / (yTop - m.crotchY)));
    if (w <= 0) continue;
    const ax = Math.abs(x), sx = Math.sign(x) || 1;
    const under = N[i * 3 + 1] < -0.55 && y < hemY + 0.03;
    if (under && y < m.crotchY) cap[i] = 1;
    const off = 0.013 - 0.001 * Math.min(1, Math.max(0, (y - hemY) / Math.max(0.01, yTop - hemY)));
    const r = row(y);
    if (Number.isNaN(r.inner)) {
      moved[i] = 2;
      continue;
    }
    // How far toward the front the vertex lies on the skirt (0 back, 1 front), sharpened so the
    // front and back each lie on the legs and only the sides run between them.
    const [d0, d1] = depth.get(Math.round(y / G)) ?? [z - 1, z + 1];
    const u = Math.min(1, Math.max(0, (z - d0) / Math.max(1e-4, d1 - d0)));
    const t = u * u * (3 - 2 * u);
    // The front: on the thigh, bridged from the top of one thigh across to the other with a slight
    // sag; past the top of the thigh toward the outside it follows the thigh down.
    const into = Math.min(1, Math.max(0, (m.crotchY - y) / 0.06));
    const sagAt = (v: number): number => 0.22 * (r.top - r.mid) * into * (1 - Math.min(1, v / Math.max(G, r.topX))) ** 2;
    let tx = x, frontZ: number, backZ: number;
    if (ax <= r.topX) {
      const [f, b] = span(ax, y);
      frontZ = Math.max(Number.isNaN(f) ? -1 : f, r.top - sagAt(ax)) + off;
      backZ = (Number.isNaN(b) ? span(Math.max(ax, r.inner), y)[1] : b) - off;
    } else if (ax <= r.outer) {
      // (The skirt's sides go out to the thigh's outer edge, so they never run through the leg.)
      const side = 1 - Math.abs(2 * u - 1);
      const s2 = Math.min(1, side * 1.6);
      const xr = ax + (r.outer - ax) * s2;
      tx = sx * (xr + off * s2);
      const [f, b] = span(xr, y);
      frontZ = f + off;
      backZ = b - off;
    } else {
      // Outside the thigh: the side falls in onto the thigh's outside.
      tx = sx * (r.outer + off);
      const [f, b] = span(r.outer, y);
      frontZ = f + off;
      backZ = b - off;
    }
    if (Number.isNaN(frontZ) || Number.isNaN(backZ)) {
      moved[i] = 2;
      continue;
    }
    const tz = backZ + (frontZ - backZ) * t;
    move[i * 2] = tx - x;
    move[i * 2 + 1] = tz - z;
    moved[i] = 1;
  }
  const next = new Float32Array(move.length);
  const sum = new Float32Array(count * 2), n = new Uint16Array(count);
  for (let pass = 0; pass < 10; pass++) {
    sum.fill(0);
    n.fill(0);
    for (let t = 0; t < I.length; t += 3)
      for (let e = 0; e < 3; e++) {
        const a = I[t + e], b = I[t + ((e + 1) % 3)];
        sum[a * 2] += move[b * 2];
        sum[a * 2 + 1] += move[b * 2 + 1];
        n[a]++;
        sum[b * 2] += move[a * 2];
        sum[b * 2 + 1] += move[a * 2 + 1];
        n[b]++;
      }
    next.set(move);
    for (let i = 0; i < count; i++) {
      if (!moved[i] || !n[i]) continue;
      // (A vertex with no target of its own, where the leg was missed, just follows its neighbours.)
      const keep = moved[i] === 2 ? 0 : 0.5;
      next[i * 2] = move[i * 2] * keep + (sum[i * 2] / n[i]) * (1 - keep);
      next[i * 2 + 1] = move[i * 2 + 1] * keep + (sum[i * 2 + 1] / n[i]) * (1 - keep);
    }
    move.set(next);
  }
  for (let i = 0; i < count; i++) {
    if (!moved[i]) continue;
    const w = Math.min(1, Math.max(0, (yTop - P[i * 3 + 1]) / (yTop - m.crotchY)));
    out[i * 3] = P[i * 3] + move[i * 2] * w;
    out[i * 3 + 2] = P[i * 3 + 2] + move[i * 2 + 1] * w;
  }
  const kept = new Uint32Array(I.length);
  for (let t = 0; t < I.length; t += 3) {
    const drop = cap[I[t]] && cap[I[t + 1]] && cap[I[t + 2]];
    kept[t] = I[t];
    kept[t + 1] = drop ? I[t] : I[t + 1];
    kept[t + 2] = drop ? I[t] : I[t + 2];
  }
  const temp = new THREE.BufferGeometry();
  temp.setAttribute("position", new THREE.BufferAttribute(out, 3));
  temp.setIndex(new THREE.BufferAttribute(kept, 1));
  temp.computeVertexNormals();
  const computed = temp.getAttribute("normal").array as Float32Array;
  const normals = new Float32Array(N);
  for (let i = 0; i < count; i++) {
    const w = Math.min(1, Math.max(0, (yTop - P[i * 3 + 1]) / 0.03));
    if (w <= 0) continue;
    const nx = N[i * 3] + (computed[i * 3] - N[i * 3]) * w, ny = N[i * 3 + 1] + (computed[i * 3 + 1] - N[i * 3 + 1]) * w, nz = N[i * 3 + 2] + (computed[i * 3 + 2] - N[i * 3 + 2]) * w;
    const l = Math.hypot(nx, ny, nz) || 1;
    normals.set([nx / l, ny / l, nz / l], i * 3);
  }
  temp.dispose();
  return { position: out, normal: normals, index: kept };
}

/**
 * (Re)paint a geometry's vertex colours from `color`, darkened in its creases. The
 * crease shade is worked out once and kept (userData.shut), so a repaint is cheap.
 */
function paintGeometry(geometry: THREE.BufferGeometry, color: (x: number, y: number, z: number, out: THREE.Color) => void, shade?: Shade): void {
  // (A skirt seated swaps in its lap shape; it is painted from where its cloth hangs standing.)
  const positions = (geometry.userData.paintAt as Float32Array | undefined) ?? (geometry.getAttribute("position").array as Float32Array);
  const normals = (geometry.userData.paintNormals as Float32Array | undefined) ?? (geometry.getAttribute("normal").array as Float32Array);
  const attribute = geometry.getAttribute("color") as THREE.BufferAttribute;
  const colors = attribute.array as Float32Array;
  const count = positions.length / 3;
  let shuts = geometry.userData.shut as Float32Array | undefined;
  // (The inside of a hollow skirt: see `hollowHem`.)
  const inside = geometry.userData.inside as Float32Array | undefined;
  if (shade && !shuts) {
    shuts = new Float32Array(count);
    for (let i = 0; i < count; i++) {
      const x = positions[i * 3], y = positions[i * 3 + 1], z = positions[i * 3 + 2];
      let shut = 0;
      for (const field of shade.fields) shut = Math.max(shut, occlusion(field, x, y, z, normals[i * 3], normals[i * 3 + 1], normals[i * 3 + 2], shade.reach));
      shuts[i] = shut;
    }
    geometry.userData.shut = shuts;
  }
  const tint = new THREE.Color();
  const mean = [0, 0, 0];
  let seen = 0;
  for (let i = 0; i < count; i++) {
    color(positions[i * 3], positions[i * 3 + 1], positions[i * 3 + 2], tint);
    if (inside && !inside[i]) {
      mean[0] += tint.r;
      mean[1] += tint.g;
      mean[2] += tint.b;
      seen++;
    }
    if (shade && shuts) tint.lerp(shade.into, shuts[i] * shade.depth);
    colors[i * 3] = tint.r;
    colors[i * 3 + 1] = tint.g;
    colors[i * 3 + 2] = tint.b;
  }
  if (inside && seen) {
    // The lining is one plain shaded tone: the outside's pattern, stretched up the inner wall, ran
    // in streaks.
    for (let a = 0; a < 3; a++) mean[a] *= 0.22 / seen;
    for (let i = 0; i < count; i++) {
      const t = inside[i];
      if (!t) continue;
      for (let a = 0; a < 3; a++) colors[i * 3 + a] += (mean[a] - colors[i * 3 + a]) * t;
    }
  }
  attribute.needsUpdate = true;
}

/** Look keys a figure can take by repainting its cloth, without being built again. */
export const CLOTH_COLOURS: ReadonlySet<string> = keysAt("colour");
/** Look keys a figure can take by making its jewellery and piercings again (Figure.dress). */
export const JEWEL: ReadonlySet<string> = keysAt("jewel");

type Disposable = { dispose: () => void };

/**
 * One eye, riding the head bone: the white, the iris set a little into it, a
 * clear cornea over the iris, a soft shade under the upper lid, and a catch-light.
 * The ball turns to look about; the lids are the skin's own (they close by the blink morph).
 */
function buildEye(look: Appearance, r: number, feminine: boolean, owned: Disposable[]): { eye: THREE.Group; ball: THREE.Group; glint: THREE.Mesh; shadow: THREE.Mesh } {
  const eye = new THREE.Group();
  const ball = new THREE.Group();
  eye.add(ball);
  // A large iris, in the house style: it fills most of the opening's height.
  // (Larger again, so the eyes read as eyes and not white ovals at game distance.)
  // (Then back a step: at 0.67 / 0.62 with the lids raised, every face stared, white all round.)
  // (Then larger again, 0.65 / 0.63, now the lids cover the iris's top and bottom edges: at 0.61 /
  // 0.58 the whites either side read as a pale band at game distance.)
  const reach = feminine ? 0.65 : 0.63;
  const whiteGeometry = new THREE.SphereGeometry(r, 40, 24, 0, Math.PI * 2, reach - 0.01, Math.PI - reach + 0.01);
  whiteGeometry.rotateX(Math.PI / 2);
  const at = whiteGeometry.getAttribute("position");
  const tones = new Float32Array(at.count * 3);
  const clear = new THREE.Color("#ccc2b8"), corner = new THREE.Color("#c29a92"), rim = new THREE.Color("#9e9292"), tone = new THREE.Color();
  // On the deepest skin a pure white glares as two bright ovals: there the white is a little
  // deeper and warmer, as it is in life, and so is its catch-light.
  const deepSkin = Math.min(1, Math.max(0, (0.45 - new THREE.Color(look.skin).getHSL({ h: 0, s: 0, l: 0 }).l) / 0.25));
  for (const c of [clear, corner, rim]) c.multiplyScalar(1 - 0.3 * deepSkin).lerp(new THREE.Color("#c9b08e"), 0.18 * deepSkin);
  for (let i = 0; i < at.count; i++) {
    const out = Math.abs(at.getX(i)) / r, front = at.getZ(i) / r;
    tone.copy(clear).lerp(corner, Math.max(0, out - 0.5) * 1.1).lerp(rim, Math.max(0, 0.75 - front) * 0.5);
    tones.set([tone.r, tone.g, tone.b], i * 3);
  }
  whiteGeometry.setAttribute("color", new THREE.BufferAttribute(tones, 3));
  const white = new THREE.Mesh(whiteGeometry, new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.3, emissive: "#efe8e2", emissiveIntensity: 0.03 * (1 - 0.7 * deepSkin) }));
  ball.add(white);

  const irisGeometry = new THREE.SphereGeometry(r, 48, 12, 0, Math.PI * 2, 0, reach);
  irisGeometry.rotateX(Math.PI / 2);
  {
    const iris = irisGeometry.getAttribute("position");
    const rimZ = r * Math.cos(reach);
    for (let i = 0; i < iris.count; i++) iris.setZ(i, rimZ + (iris.getZ(i) - rimZ) * 0.4 - r * 0.004);
  }
  const drawn = paintIris(look.eye);
  let irisMaterial: THREE.MeshStandardMaterial;
  if (drawn) {
    const map = new THREE.CanvasTexture(drawn);
    map.colorSpace = THREE.SRGBColorSpace;
    map.wrapS = THREE.RepeatWrapping;
    owned.push(map);
    irisMaterial = new THREE.MeshStandardMaterial({ map, roughness: 0.25 });
  } else irisMaterial = new THREE.MeshStandardMaterial({ color: look.eye, roughness: 0.25 });
  const iris = new THREE.Mesh(irisGeometry, irisMaterial);
  ball.add(iris);

  const corneaGeometry = new THREE.SphereGeometry(r * 1.035, 32, 12, 0, Math.PI * 2, 0, reach + 0.14);
  corneaGeometry.rotateX(Math.PI / 2);
  const cornea = new THREE.Mesh(
    corneaGeometry,
    new THREE.MeshPhysicalMaterial({ color: "#ffffff", transparent: true, opacity: 0.08, roughness: 0.03, metalness: 0, clearcoat: 1, clearcoatRoughness: 0.03, depthWrite: false }),
  );
  ball.add(cornea);

  // The upper lid's shadow across the top of the ball and the iris, and the corners in shade.
  const shadowGeometry = new THREE.SphereGeometry(r * 1.03, 40, 20, 0, Math.PI * 2, 0, Math.PI * 0.62);
  shadowGeometry.rotateX(Math.PI / 2);
  {
    const shadeAt = shadowGeometry.getAttribute("position");
    const shades = new Float32Array(shadeAt.count * 4);
    for (let i = 0; i < shadeAt.count; i++) {
      const up = shadeAt.getY(i) / r, out = Math.abs(shadeAt.getX(i)) / r;
      // (Deeper and reaching further down: the upper lid casts a soft shadow over the top of the
      // iris and the white, which sets the eye under the lid instead of on the face.)
      const fromLid = Math.min(1, Math.max(0, (up + 0.2) / 0.5));
      const alpha = Math.min(0.85, fromLid * fromLid * 0.72 + Math.max(0, out - 0.6) * 0.5);
      shades.set([0.16, 0.1, 0.09, alpha], i * 4);
    }
    shadowGeometry.setAttribute("color", new THREE.BufferAttribute(shades, 4));
  }
  const shadowMaterial = new THREE.MeshBasicMaterial({ vertexColors: true, transparent: true, depthWrite: false });
  const shadow = new THREE.Mesh(shadowGeometry, shadowMaterial);
  shadow.renderOrder = 1;
  eye.add(shadow);

  const glintMaterial = new THREE.MeshBasicMaterial({ color: "#ffffff", transparent: true, opacity: 0.8 * (1 - 0.3 * deepSkin) });
  const glint = new THREE.Mesh(new THREE.SphereGeometry(r * (feminine ? 0.075 : 0.06), 10, 8), glintMaterial);
  glint.position.set(-r * 0.18, r * 0.12, r * 1.0);
  glint.scale.set(1.2, 0.95, 0.5);
  glint.renderOrder = 2;
  eye.add(glint);
  for (const mesh of [white, iris, cornea, shadow, glint]) owned.push(mesh.geometry);
  owned.push(white.material as THREE.Material, irisMaterial, cornea.material as THREE.Material, shadowMaterial, glintMaterial);
  return { eye, ball, glint, shadow };
}

/**
 * The upper lashes: a thin strip standing out from the upper lid's margin, in the
 * head bone's space, carried down with the lid by its own copy of the blink.
 */
function buildLashes(look: Appearance, person: Person, side: 1 | -1, headAt: readonly number[], blinkDelta: Float32Array, owned: Disposable[]): THREE.Mesh | null {
  const fem = look.frame === "feminine";
  const drawn = paintLashes(side === 1 ? 17 : 29, fem ? 1.3 : 0.35, !fem);
  if (!drawn) return null;
  const { human } = person;
  const P = human.positions, N = human.normals;
  const loop = Array.from(human.asset.landmarks[side === 1 ? "eyeLidL" : "eyeLidR"]);
  const centre = person.eyes.centre[side === 1 ? 0 : 1];
  // The upper half of the margin, from the inner corner out.
  let inner = loop[0], outer = loop[0];
  for (const v of loop) {
    if (side * P[v * 3] < side * P[inner * 3]) inner = v;
    if (side * P[v * 3] > side * P[outer * 3]) outer = v;
  }
  const ax = P[inner * 3], ay = P[inner * 3 + 1], bx = P[outer * 3], by = P[outer * 3 + 1];
  const lineY = (x: number) => ay + ((x - ax) / (bx - ax)) * (by - ay);
  const upper = loop.filter((v) => P[v * 3 + 1] >= lineY(P[v * 3]) - 1e-5).sort((a, b) => side * (P[a * 3] - P[b * 3]));
  if (upper.length < 3) return null;
  const length = fem ? 0.0074 + 0.0012 * look.liner : 0.0011;
  const rows = 4;
  const positions: number[] = [];
  const deltas: number[] = [];
  const uvs: number[] = [];
  const root = new THREE.Vector3(), out = new THREE.Vector3(), c = new THREE.Vector3(centre[0], centre[1], centre[2]);
  const steps = upper.length - 1;
  upper.forEach((v, i) => {
    const u = i / steps;
    root.set(P[v * 3] + N[v * 3] * 0.0004, P[v * 3 + 1] + N[v * 3 + 1] * 0.0004, P[v * 3 + 2] + N[v * 3 + 2] * 0.0004);
    const line = root.clone().add(new THREE.Vector3(0, fem ? -0.0012 : -0.0004, -0.0006));
    out.copy(root).sub(c).normalize().multiplyScalar(0.7);
    out.z += 0.55;
    out.y += 0.45;
    out.x += side * ((u - 0.45) * 0.05 + (fem ? 0.6 * Math.max(0, u - 0.6) ** 2 : 0));
    out.normalize();
    const end = Math.min(1, Math.max(0, (u - 0.82) / 0.18));
    // (A feminine fringe is short and sparse at the inner corner and longest over the outer third,
    // where it sweeps up and out: lashes of one length read as a thick black bar along the lid.)
    const rise = Math.min(1, Math.max(0, (u - 0.05) / 0.7));
    const grow = fem
      ? (0.16 + 0.84 * rise * rise * (3 - 2 * rise)) * length * (1 - 0.15 * end * end)
      : (0.3 + 0.7 * Math.sin(Math.min(1, u * 1.05) * Math.PI * 0.62)) * length * (1 - 0.45 * end * end);
    const pts = [line, root.clone(), root.clone().addScaledVector(out, grow * 0.45), root.clone().addScaledVector(out, grow)];
    pts[2].y += grow * 0.08;
    pts[3].y += grow * (0.4 + (fem ? 0.35 * end : 0));
    pts[3].z -= grow * 0.05;
    const vs = [0, 0.2, 0.55, 1];
    for (let k = 0; k < rows; k++) {
      positions.push(pts[k].x - headAt[0], pts[k].y - headAt[1], pts[k].z - headAt[2]);
      deltas.push(blinkDelta[v * 3], blinkDelta[v * 3 + 1], blinkDelta[v * 3 + 2]);
      uvs.push(u, 1 - vs[k]);
    }
  });
  // (A margin too short or folded to grow along gives no strip, rather than a broken one.)
  if (!positions.every(Number.isFinite)) return null;
  const index: number[] = [];
  for (let i = 0; i < steps; i++)
    for (let k = 0; k < rows - 1; k++) {
      const a = i * rows + k, b = a + rows;
      index.push(a, b, a + 1, b, b + 1, a + 1);
    }
  const geometry = new THREE.BufferGeometry();
  geometry.setAttribute("position", new THREE.Float32BufferAttribute(positions, 3));
  geometry.setAttribute("uv", new THREE.Float32BufferAttribute(uvs, 2));
  geometry.setIndex(index);
  geometry.computeVertexNormals();
  geometry.morphAttributes.position = [new THREE.Float32BufferAttribute(deltas, 3)];
  geometry.morphTargetsRelative = true;
  const map = new THREE.CanvasTexture(drawn);
  map.colorSpace = THREE.SRGBColorSpace;
  map.flipY = false;
  map.anisotropy = 4;
  // (A man's strip is fainter: over a closed lid a darker one read as a drawn seam.)
  // (Then darker again: at 0.38 his eyes had no upper line at all and read as pale ovals at game distance.)
  const material = new THREE.MeshBasicMaterial({ map, color: fem ? "#404040" : "#6a5446", opacity: fem ? 1 : 0.7, transparent: true, alphaTest: 0.04, side: THREE.DoubleSide, depthWrite: false });
  owned.push(geometry, map, material);
  const lashes = new THREE.Mesh(geometry, material);
  lashes.renderOrder = 3;
  lashes.name = "lashes";
  lashes.updateMorphTargets();
  return lashes;
}

/** The hair, in head space: the layer over the scalp and the locks over it, and their pendulums. */
type HairBuild = { meshes: THREE.Mesh[]; field: Field | null; scalp?: Scalp; rig: { spec: HairRigSpec; uniforms: HairRigUniforms } | null };

/**
 * The hair's form (its field, the locks and their meshes) for one key: everything the hair's shape
 * depends on (see `hairKey`). Kept across builds, so a change of clothes, shoes, paint or legs
 * reuses the hair; its colours are worked out again each build. What is kept is only read.
 */
type HairForm = { field: Field; lockSet: ReturnType<typeof planLocks>; cap: Surface; mesh: ReturnType<typeof meshLocks> | null; capShut?: Float32Array; near?: Float32Array; rig?: ReturnType<typeof fitRig> };

function buildHair(look: Appearance, headPlan: HeadPlan, skin: THREE.Color, obstacle: Obstacle, skullDist: Obstacle, owned: Disposable[], formKey = ""): HairBuild {
  const dark = new THREE.Color(0, 0, 0);
  const hairPlan = planHair(look, headPlan);
  if (!hairPlan) return { meshes: [], field: null, rig: null };
  const meshes: THREE.Mesh[] = [];
  const make = (): HairForm => {
  const field = buildField(hairPlan.min, hairPlan.max, HAIR_CELL, hairPlan.ops);
  if (hairPlan.strands > 0 || hairPlan.wave > 0) mapField(field, (d, x, y, z) => d - combDepth(hairPlan, x, y, z), 0.03);
  if (look.hair === "crop" || look.hair === "sidepart" || look.hair === "buzz") {
    // A short cut ends at a clean adult hairline: the temple and the cheek below it are bare skin.
    const masc = look.frame !== "feminine";
    const ease = (v: number): number => {
      const t = Math.min(1, Math.max(0, v));
      return t * t * (3 - 2 * t);
    };
    mapField(field, (d, x, y, z) => {
      const ax = Math.abs(x);
      const side = masc
        ? ease((ax - 0.02) / 0.02) * ease((z - (0.002 + (y - 0.1) * 1.1)) / 0.008)
        : ease((ax - 0.024) / 0.016) * ease((z - (0.006 + (y - 0.098) * 1.25)) / 0.007);
      return d + 0.01 * side;
    }, 0.03);
  }
  const lockSet = planLocks(look, headPlan, obstacle, skullDist);
  return { field, lockSet, cap: meshField(field), mesh: lockSet ? meshLocks(lockSet) : null };
  };
  const form = formKey ? remember("hair", 4, formKey, make) : make();
  const { field, lockSet } = form;
  const tone = new THREE.Color(look.hairColor);
  {
    // Very dark hair is never quite black, so its form shades.
    const lum = tone.r * 0.3 + tone.g * 0.59 + tone.b * 0.11;
    if (lum < 0.012) tone.lerp(new THREE.Color(0.012, 0.0105, 0.0105), 1 - lum / 0.012);
    // (A short cut in black is drawn a dark brown-black: at the swatch it read as a flat plastic cap,
    // with no strand direction or form showing.)
    const cut = look.hair === "crop" || look.hair === "sidepart";
    const l2 = tone.r * 0.3 + tone.g * 0.59 + tone.b * 0.11;
    if (cut && l2 < 0.024) tone.lerp(new THREE.Color(0.03, 0.022, 0.017), 1 - l2 / 0.024);
  }
  const lum = tone.getHSL({ h: 0, s: 0, l: 0 }).l;
  const buzz = look.hair === "buzz";
  const shortCut = buzz || look.hair === "crop" || look.hair === "sidepart";
  const tied = look.hair === "pony" || look.hair === "tie";
  const root = tone.clone().multiplyScalar(shortCut ? (buzz ? 0.2 : 1.3) - (buzz ? 0 : 0.15) * Math.min(1, Math.max(0, (lum - 0.1) / 0.4)) : (tied ? 1.45 : 2.1) - (tied ? 0.85 : 1.5) * Math.min(1, Math.max(0, (lum - 0.04) / 0.4)) - (tied ? 0 : 0.18 * Math.min(1, Math.max(0, (lum - 0.35) / 0.4))));
  // (Under fair hair that hangs from a part the scalp is drawn deeper still, so the part reads as a fine shadowed line, never a pale gap.)
  if (buzz) {
    // Stubble keeps the hair's own hue: darkened (the cut ends and the skin between them read
    // deeper than the hair), but no less saturated, so a red buzz reads red, not brown.
    const hsl = tone.getHSL({ h: 0, s: 0, l: 0 });
    root.setHSL(hsl.h, Math.min(1, hsl.s * 1.12), hsl.l * (0.62 - 0.12 * Math.min(1, Math.max(0, (hsl.l - 0.5) / 0.3))));
  }
  // (Painted under light curls, the short hair at the temple and sideburn takes on some of the skin's
  // tone: in the hair's own pale colour it showed as a flat pale patch in front of the ear.)
  if (look.hair === "curls") root.lerp(skin.clone().multiplyScalar(0.8), 0.55 * Math.min(1, Math.max(0, (lum - 0.2) / 0.35)));
  const scalp: Scalp = { color: root, cover: buzz ? 0.97 : 1, soft: buzz ? 0.01 : shortCut ? 0.0085 : tied ? 0.0055 : 0.008, reach: buzz ? 0.004 : shortCut ? 0.002 : tied ? 0.0026 : 0.0032, glow: shortCut && !buzz ? 2.2 : 1 };

  const fair = Math.min(1, Math.max(0, (lum - 0.35) / 0.4));
  const hangs = look.hair === "long" || look.hair === "waves" || look.hair === "bob";
  const short = look.hair === "crop" || look.hair === "sidepart";
  const close = short || tied;
  const deep = tone.clone().multiplyScalar(lockSet ? (hangs ? 0.68 : short ? 1.3 : close ? 1.0 : 0.32) + 0.2 * fair : 0.5);
  const light = tone.clone().lerp(new THREE.Color("#fff4e0"), 0.3);
  const capColor = (x: number, y: number, z: number, out: THREE.Color): void => {
    if (lockSet && !buzz) {
      // (Under a short cut the body is the tufts' own colour, so the tufts over it read as brushed hair, not as scales on a paler cap.)
      // (A shade under the hair's own tone, as the tufts over it are once shaded: matched, the gaps between them never show as darker shapes.)
      if (short) out.copy(tone).multiplyScalar(1.14 + 0.06 * fair);
      else out.copy(scalp.color);
      // (Under curls the body is deep, so between the coils it reads as shadowed depth, never a smooth dome.)
      if (look.hair === "curls") out.copy(tone).multiplyScalar(0.42);
      if (hangs && y > 0.12) out.copy(tone).multiplyScalar(0.62 - 0.22 * fair);
      else if (hangs && skullDist(x, y, z) > 0.006) out.copy(tone).multiplyScalar(0.7 - 0.12 * fair);
      if (look.hair === "sidepart" && y > 0.16 && z > -0.04) {
        // (A fine line only, and deep: a wide pale stripe of scalp read as a cut.)
        const t = Math.max(0, 1 - Math.abs(x - hairPlan.part) / 0.002);
        out.lerp(skin.clone().multiplyScalar(0.55), 0.3 * t * t);
      }
      return;
    }
    if (buzz) {
      out.copy(scalp.color).lerp(skin, 1 - scalp.cover);
      return;
    }
    const ridge = strandRidge(hairPlan, x, y, z);
    out.copy(tone);
    if (ridge > 0) out.lerp(light, ridge * 0.45);
    else out.lerp(deep, -ridge * 0.7);
  };
  // (The kept form's arrays are shared, read only, by every figure built from it.)
  const hairGeometry = toGeometry(form.cap, capColor, undefined, { fields: [field], reach: 0.03, into: dark, depth: lockSet ? 0.3 : 0.75 }, form.capShut);
  form.capShut = hairGeometry.userData.shut as Float32Array;
  let lockGeometry: THREE.BufferGeometry | null = null;
  let lowest = hairPlan.min[1];
  if (lockSet && form.mesh) {
    const mesh = form.mesh;
    const nearSkull = (form.near ??= Float32Array.from({ length: mesh.positions.length / 3 }, (_, i) => skullDist(mesh.positions[i * 3], mesh.positions[i * 3 + 1], mesh.positions[i * 3 + 2])));
    lockGeometry = new THREE.BufferGeometry();
    lockGeometry.setAttribute("position", new THREE.BufferAttribute(mesh.positions, 3));
    lockGeometry.setAttribute("normal", new THREE.BufferAttribute(mesh.normals, 3));
    const tangents = new Float32Array((mesh.tangents.length / 4) * 3);
    for (let i = 0; i < tangents.length / 3; i++) tangents.set(mesh.tangents.subarray(i * 4, i * 4 + 3), i * 3);
    lockGeometry.setAttribute("hairTangent", new THREE.BufferAttribute(tangents, 3));
    lockGeometry.setAttribute("hairStrand", new THREE.BufferAttribute(mesh.strand, 4));
    lockGeometry.setAttribute("hairLock", new THREE.BufferAttribute(mesh.lock, 4));
    const count = mesh.positions.length / 3;
    const colors = new Float32Array(count * 3);
    const tint = new THREE.Color();
    const warm = tone.clone().lerp(new THREE.Color("#ffe2b0"), 0.25);
    const under = fair > 0 ? tone.clone().multiply(new THREE.Color(0.8, 0.66, 0.56)).lerp(deep, 1 - fair) : deep;
    for (let i = 0; i < count; i++) {
      const seed = mesh.lock[i * 4], layer = mesh.lock[i * 4 + 1];
      const y = mesh.positions[i * 3 + 1];
      lowest = Math.min(lowest, y);
      tint.copy(tone).lerp(seed > 0.5 ? warm : under, Math.abs(seed - 0.5) * (0.06 + 0.3 * fair) * (short ? 0.4 : hangs ? 0.35 : 1));
      // (Hanging hair varies only a little from lock to lock and layer to layer: more, and from across a
      // room the fall read as streaks of light and dark locks instead of one soft mass.)
      const near = nearSkull[i];
      const shut = (1 - Math.min(1, Math.max(0, near / 0.014))) * (hangs ? 0.35 : short ? 0.35 : 1);
      const along = mesh.strand[i * 4 + 1];
      if (!buzz) tint.lerp(under, fair * Math.min(1, 0.18 + (hangs ? 0.22 : 0.5) * Math.max(shut, 1 - layer) + 0.35 * Math.max(0, 1 - along / 0.25)));
      tint.multiplyScalar(buzz ? 0.95 + 0.15 * layer : (0.95 + 0.05 * layer) * (1 - (0.18 + 0.42 * fair) * shut) * (1 - 0.32 * fair));
      tint.multiplyScalar(1 - (hangs ? 0.08 : 0.42) * fair * (1 - layer));
      if (hangs) tint.multiplyScalar(0.95 + 0.05 * layer);
      // (Coils deep in the mass are in each other's shade: darker toward the head, so the curls show depth between them.)
      if (look.hair === "curls") tint.multiplyScalar(0.5 + 0.5 * Math.min(1, Math.max(0, (near - 0.004) / 0.022)));
      // (A short cut's tufts are drawn up to the tone of the body under them, so none reads as a darker smudge on it.)
      // (And a little lighter than the hair's swatch, so the top never reads darker than the faded sides.)
      if (short) tint.multiplyScalar(1.22);
      // (Fair hair varies from lock to lock, or it reads as one flat pale sheet.)
      // (And it is drawn a little deeper and more golden than its swatch: under daylight a pale
      // blonde otherwise washes out to cream, with no tone left to show its form.)
      if (fair > 0) tint.multiplyScalar(1 + fair * (hangs ? 0.06 : 0.16) * (seed - 0.5)).multiply(new THREE.Color(1 - 0.1 * fair, 1 - 0.16 * fair, 1 - 0.3 * fair));
      colors.set([tint.r, tint.g, tint.b], i * 3);
    }
    lockGeometry.setAttribute("color", new THREE.BufferAttribute(colors, 3));
    // Hair drawn back from the face fades in by how far inside the hairline it lies, so its
    // front edge is one soft line with the painted hairline, never a row of lock ends.
    const edge = new Float32Array(count);
    if (tied || short) {
      const inside = hairline(look.hair, headPlan.feminine);
      for (let i = 0; i < count; i++) {
        // (Only the hair lying on the scalp: the tail and the bun stand off it.)
        if (mesh.edge[i] < 0.5 && !short) continue;
        const x = mesh.positions[i * 3], y = mesh.positions[i * 3 + 1], z = mesh.positions[i * 3 + 2];
        const d = inside(x, y, z);
        // (A short cut's front fades in over a wider band, so its hairline is soft, not a hard edge.)
        const fadeIn = short ? 0.024 : 0.017;
        let e = d >= fadeIn ? 0 : (fadeIn - d) / (short ? 0.02 : 0.013);
        // A short cut's tufts thin out low on the back and sides, where the short hair painted on
        // the scalp is the cut: their ends fade into it, never stopping on it as dark points.
        // (Over a broad band, so where they stop no line shows across the back.)
        if (short) e = Math.max(e * 0.8, Math.min(1, Math.max(0, (0.16 - y) / 0.045)) * Math.min(1, Math.max(0, (0.02 - z) / 0.04)));
        edge[i] = e <= 0 ? 0 : Math.min(1, Math.max(1e-3, e));
      }
    }
    lockGeometry.setAttribute("hairEdge", new THREE.BufferAttribute(edge, 1));
    lockGeometry.setIndex(new THREE.BufferAttribute(mesh.indices, 1));
    lockGeometry.computeBoundingSphere();
  }
  // Hair that hangs is rigged (see hairrig.ts): chains hung in it bend it as the head moves, and
  // with gravity. Short hair, curls and a bun are drawn as built, held by the head.
  const from = 0.105;
  const rigKind = lockSet && form.mesh ? (hangs ? "hanging" : look.hair === "pony" ? "tail" : null) : null;
  let rig: HairBuild["rig"] = null;
  if (rigKind && form.mesh) {
    const capPositions = hairGeometry.getAttribute("position").array as Float32Array;
    // (Pony: the tail hangs from just behind its tie; see locks.ts. A bob ends above the shoulders, so
    // nothing parts it front from back: it swings as one sheet, never torn open over the ear.)
    form.rig ??= fitRig(rigKind, [{ positions: form.mesh.positions, free: form.mesh.free, col: form.mesh.col }, { positions: capPositions }], from, rigKind === "tail" ? { root: [0, 0.158, -0.116] } : { parting: look.hair === "bob" ? undefined : form.mesh.parting });
    const uniforms = rigUniforms(form.rig.chains, form.rig.ends, form.rig.front);
    const style = RIG_STYLES[rigKind === "tail" ? "tail" : look.hair === "bob" ? "bob" : headPlan.feminine ? "long" : "short"];
    rig = { spec: { chains: form.rig.chains, ends: form.rig.ends, front: form.rig.front, joined: form.rig.joined, samples: form.rig.samples, style, centre: [0, 0.115, -0.014], radius: 0.068 }, uniforms };
    hairGeometry.setAttribute("hairRig", new THREE.BufferAttribute(form.rig.rig[1], 4));
    lockGeometry?.setAttribute("hairRig", new THREE.BufferAttribute(form.rig.rig[0], 4));
  }
  const sway: Sway = { kind: "hair", offsets: [], from, length: 1, rig: rig?.uniforms };
  const hair = new THREE.Mesh(hairGeometry, hairMaterial(sway, false, false, true, short && Boolean(lockSet)));
  // (As much light back out of it as the short hair painted on the scalp below, so where the body ends over the paint no edge shows.)
  if (short && lockSet) (hair.material as THREE.MeshPhysicalMaterial).emissive.copy(tone).multiplyScalar(0.75);
  else if (hangs && lockSet) (hair.material as THREE.MeshPhysicalMaterial).emissive.copy(tone).multiplyScalar(0.12).add(tone.clone().lerp(new THREE.Color("#fff4e0"), 0.25).multiplyScalar(0.05 * (1 - fair)));
  owned.push(hairGeometry, hair.material as THREE.Material);
  hair.name = "hair";
  hair.castShadow = true;
  if (rig) {
    hair.customDepthMaterial = hairDepthMaterial(rig.uniforms);
    owned.push(hair.customDepthMaterial);
  }
  hair.receiveShadow = !short;
  meshes.push(hair);
  if (lockGeometry) {
    const strands = new THREE.Mesh(lockGeometry, hairMaterial(sway, true, false, hangs));
    owned.push(lockGeometry, strands.material as THREE.Material);
    strands.name = "hair-locks";
    strands.castShadow = !short;
    if (rig) {
      strands.customDepthMaterial = hairDepthMaterial(rig.uniforms);
      owned.push(strands.customDepthMaterial);
    }
    strands.receiveShadow = !short;
    const glow = tone.clone().multiplyScalar(short ? 0.6 : 0.14 * (1 - 0.7 * fair));
    const blackish = 1 - Math.min(1, Math.max(0, (tone.r * 0.3 + tone.g * 0.59 + tone.b * 0.11 - 0.012) / 0.05));
    if (hangs) glow.add(tone.clone().lerp(new THREE.Color("#fff4e0"), 0.25).multiplyScalar((0.05 - 0.03 * blackish) * (1 - fair)));
    (strands.material as THREE.MeshPhysicalMaterial).emissive.copy(glow);
    const sheenTone = tone.clone().lerp(new THREE.Color("#fff4e0"), 0.25);
    (strands.material as THREE.MeshPhysicalMaterial).sheenColor.copy(sheenTone);
    meshes.push(strands);
    const fringe = new THREE.Mesh(lockGeometry, hairMaterial(sway, true, true, hangs));
    owned.push(fringe.material as THREE.Material);
    fringe.name = "hair-fringe";
    fringe.receiveShadow = !short;
    (fringe.material as THREE.MeshPhysicalMaterial).sheenColor.copy(sheenTone);
    (fringe.material as THREE.MeshPhysicalMaterial).emissive.copy(glow);
    meshes.push(fringe);
  }
  return { meshes, field, scalp, rig };
}

/** The upper lid's margin as a curve in head space: its height at a point `lx` out from the opening's centre. */
function lidEdgeOf(person: Person, space: HeadSpace, plan: HeadPlan, lower = false): (lx: number) => number {
  const P = person.human.positions;
  // (The lower margin, seen from the front, is the seam against the eyeball: the forward-most ring
  // of the lower lid lies below the opening, on the lid's ledge.)
  const pts = Array.from(person.human.asset.landmarks[lower ? "eyeLoopL" : "eyeLidL"], (v) => space.toHead(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]));
  const o = plan.opening, sn = Math.sin(plan.eye.tilt);
  const upper = pts.filter((p) => (p[1] >= o.y + (p[0] - plan.eye.x) * sn) !== lower).map((p) => [p[0] - plan.eye.x, p[1]] as [number, number]).sort((a, b) => a[0] - b[0]);
  return (lx) => {
    if (upper.length < 2) return o.y;
    if (lx <= upper[0][0]) return upper[0][1];
    for (let i = 1; i < upper.length; i++) {
      if (lx <= upper[i][0]) {
        const t = (lx - upper[i - 1][0]) / (upper[i][0] - upper[i - 1][0] || 1);
        return upper[i - 1][1] + (upper[i][1] - upper[i - 1][1]) * t;
      }
    }
    return upper[upper.length - 1][1];
  };
}

/** Milliseconds each stage of the last buildFigure took, and the total. */
export const lastBuild: Record<string, number> = {};

/**
 * Recent build stages, kept for the next build that needs the same one: a change in the look
 * editor usually leaves most of a person as it was (a new hairstyle keeps the body, its field,
 * the clothes and the head space; new clothes keep the body, its field and the head space).
 * Each kind keeps its last few, oldest dropped first. What is kept is only read afterwards.
 */
const memos = new Map<string, Map<string, unknown>>();
let cacheScale = 1;
/**
 * Keep `k` times as many of each build stage (at least 1): the person creator raises it while it
 * is open, so stepping back and forth between looks rebuilds less; `forgetBuilds` frees them.
 */
export function setBuildCacheScale(k: number): void {
  cacheScale = Math.max(1, Math.round(k));
}
function remember<T>(kind: string, size: number, key: string, make: () => T): T {
  size *= cacheScale;
  let memo = memos.get(kind);
  if (!memo) memos.set(kind, (memo = new Map()));
  if (memo.has(key)) {
    const hit = memo.get(key) as T;
    memo.delete(key);
    memo.set(key, hit);
    return hit;
  }
  const made = make();
  memo.set(key, made);
  while (memo.size > size) memo.delete(memo.keys().next().value as string);
  return made;
}
/** A kept build stage, if there is one (it is not marked as used). */
function recall(kind: string, key: string): unknown {
  return memos.get(kind)?.get(key);
}

/**
 * Field bakes in a worker: the job's field and softened copy arrive in `field` and `soft`, and
 * `done` is set (also when the worker failed, with no field: the caller bakes it itself).
 */
type Bake = { done: boolean; field?: Field; soft?: Field };
let bakers: Worker[] | null = null;
let bakeTurn = 0;
const bakes = new Map<number, Bake>();
function bakeAway(person: Person, cell: number): Bake | null {
  if (typeof Worker === "undefined" || typeof window === "undefined") return null;
  if (!bakers) {
    try {
      // (Two, so two people's fields bake at once at the game's start.)
      bakers = [0, 1].map(() => {
        const worker = new Worker(new URL("./fieldworker.ts", import.meta.url), { type: "module" });
        worker.onmessage = (event: MessageEvent<{ id: number; field: Field; soft: Field }>) => {
          const bake = bakes.get(event.data.id);
          bakes.delete(event.data.id);
          if (bake) Object.assign(bake, { done: true, field: event.data.field, soft: event.data.soft });
        };
        worker.onerror = () => {
          for (const bake of bakes.values()) bake.done = true;
          bakes.clear();
        };
        return worker;
      });
    } catch {
      bakers = [];
    }
  }
  if (!bakers.length) return null;
  const { mesh, balls, band } = bodyFieldInput(person);
  const id = bakeTurn++;
  const bake: Bake = { done: false };
  bakes.set(id, bake);
  const positions = mesh.positions.slice(), normals = mesh.normals.slice();
  const job: FieldJob = { id, positions, normals, triangles: mesh.triangles, min: person.plan.min, max: person.plan.max, cell, band, balls, soften: 3 };
  bakers[id % bakers.length].postMessage(job, [positions.buffer, normals.buffer]);
  return bake;
}

/**
 * What the figure is built from: today's flat look, with any of the extra render keys (a key left
 * out takes its "off" value, so a plain `Appearance` builds exactly as before).
 */
export type LookInput = Appearance & Partial<RenderExtras>;
/** The full flat look for an input: every render key present. */
export function renderLookOf(look: LookInput): RenderLook {
  return { ...DEFAULT_RENDER, ...look };
}
const notAt = (...stages: KeyStage[]): Set<string> => {
  const skip = new Set(stages);
  return new Set(RENDER_KEYS.filter((key) => !skip.has(KEY_STAGE[key])));
};
/**
 * Look keys that never change the body's shape: every key whose stage is not a morph (colours,
 * paint, hair, clothes, jewellery), and height, which only scales the figure in the world.
 */
export const NOT_SHAPE: ReadonlySet<string> = new Set([...notAt("shape", "head"), "height"]);
/** Look keys the clothes are cut by (their colours are repainted, not cut): the cut and the shoes. */
export const CUT: readonly RenderKey[] = [...keysAt("cut", "feet")];
function shapeKey(look: RenderLook, lift: number): string {
  const parts: string[] = [String(lift)];
  for (const key of Object.keys(look).sort()) if (!NOT_SHAPE.has(key)) parts.push(`${key}=${String(look[key as RenderKey])}`);
  return parts.join("|");
}
/**
 * The skull's field is in head space, so it is kept while the head's own shape there is unchanged
 * (to a fifth of a millimetre), whatever the body below it does: a new lift, longer legs.
 */
const skulls: { shape: Float32Array; field: Field }[] = [];
/** The last skull field made for each cranium (the first part of a hair key), newest last. */
const skullsByCranium = new Map<string, Field>();
function skullFor(person: Person, space: HeadSpace): Field {
  const P = person.human.positions;
  const n = P.length / 3;
  const shape = new Float32Array(n * 3 + 7);
  for (let v = 0; v < n; v++) shape.set(space.toHead(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]), v * 3);
  person.eyes.centre.forEach((c, i) => shape.set(space.toHead(c[0], c[1], c[2]), n * 3 + i * 3));
  shape[n * 3 + 6] = person.eyes.radius / Math.min(...space.scale);
  const same = (other: Float32Array): boolean => {
    if (other.length !== shape.length) return false;
    for (let v = 0; v < n; v++) {
      const at = v * 3;
      // (Only the head and neck count: the field is cut off below them.)
      if (shape[at + 1] < -0.07 && other[at + 1] < -0.07) continue;
      if (Math.abs(shape[at] - other[at]) > 2e-4 || Math.abs(shape[at + 1] - other[at + 1]) > 2e-4 || Math.abs(shape[at + 2] - other[at + 2]) > 2e-4) return false;
    }
    for (let i = n * 3; i < shape.length; i++) if (Math.abs(shape[i] - other[i]) > 2e-4) return false;
    return true;
  };
  const at = skulls.findIndex((kept) => same(kept.shape));
  if (at >= 0) {
    const [kept] = skulls.splice(at, 1);
    skulls.push(kept);
    return kept.field;
  }
  const field = headField(person, space);
  skulls.push({ shape, field });
  if (skulls.length > 3) skulls.shift();
  return field;
}

/**
 * Keys outside the hair's own stage that its form still reads by name: the frame, the skin (the
 * scalp's colour), the top (the hair rests on its collar) and, as before, the earrings.
 */
const HAIR_READS: ReadonlySet<string> = new Set(["frame", "skin", "topStyle", "earrings", "topSleeve", "topNeck", "topLength", "topFit"]);
/**
 * Look keys the hair's form never depends on by name: the body and face sliders (their shapes are
 * measured instead, see `hairKey`), paint, colours and clothes other than the top.
 */
export const NOT_HAIR: ReadonlySet<string> = new Set([...notAt("hair")].filter((key) => !HAIR_READS.has(key)));
/**
 * What the hair's form depends on: the look's own hair, head and top keys, and the shape of the
 * body from the chest up, taken from the head's joint (to a quarter millimetre). So longer legs,
 * a heel or new trousers keep the hair; a heavier body that broadens the shoulders does not.
 */
/**
 * A number for a shape (an array of coordinates), the same for any shape within `tolerance` of
 * it in every coordinate: the last few shapes are remembered in `store`. (A hash of rounded
 * values would split on micron-sized noise across a rounding edge.)
 */
type ShapeIds = { kept: { shape: Float32Array; id: number }[]; next: number };
function shapeId(store: ShapeIds, shape: Float32Array, tolerance: number): number {
  let kept = store.kept.find((other) => {
    if (other.shape.length !== shape.length) return false;
    for (let i = 0; i < shape.length; i++) if (Math.abs(other.shape[i] - shape[i]) > tolerance) return false;
    return true;
  });
  if (!kept) {
    store.kept.push((kept = { shape, id: store.next++ }));
    if (store.kept.length > 4) store.kept.shift();
  }
  return kept.id;
}
const crania: ShapeIds = { kept: [], next: 0 };
const napes: ShapeIds = { kept: [], next: 0 };
const shoulders: ShapeIds = { kept: [], next: 0 };
const footShapes: ShapeIds = { kept: [], next: 0 };
/** Hairstyles that hang onto the shoulders and the back, and so are shaped round them. */
const HANGING = new Set<string>(["long", "waves", "curls", "pony", "tie"]);
/**
 * What the hair's form depends on: the look's own hair, head and top keys, and the shape of the
 * skull it sits on: the cranium, forehead, temples and ears in head space to a quarter millimetre, the
 * back of the neck to a millimetre and a half, and for hair that hangs onto them the neck and
 * shoulders to 8 mm (from the head's joint). The face below the brows, the jaw and the throat do not
 * count, so a new chin, cheeks or nose or a heavier body (which moves the shoulders only a few
 * millimetres) keep the hair. (Keyed on everything from the chest up, they rebuilt it every time.
 * The jaw slider still does: its MakeHuman head-square and head-oval targets reshape the temples.)
 */
/**
 * Which part of the hair's key each vertex belongs to (0 the skull, 1 the nape, 2 the neck and
 * shoulders, 3 none), decided once on the rest mesh so that no vertex changes part with the shape.
 */
const hairParts = new WeakMap<object, Uint8Array>();
function hairPartsOf(person: Person): Uint8Array {
  const asset = person.human.asset;
  let parts = hairParts.get(asset);
  if (parts) return parts;
  const R = asset.positions, J = asset.jointBase;
  const at = (name: string): number[] => [0, 1, 2].map((a) => J[asset.joint[name] * 3 + a]);
  const head = at("head"), eye = at("eyeL");
  const n = R.length / 3;
  parts = new Uint8Array(n);
  for (let v = 0; v < n; v++) {
    const y = R[v * 3 + 1], z = R[v * 3 + 2];
    // (Above the brows, or well behind the face: the ears and the sides of the head, not the jaw.)
    const skull = person.major[v] === BONE.head && (y > eye[1] + 0.02 || (y > eye[1] - 0.045 && z < eye[2] - 0.075));
    // (The back of the neck under the skull, where short hair fades out.)
    const back = y > head[1] - 0.06 && z < head[2] - 0.01;
    // (Where hanging hair lies: the neck's sides and back and the shoulders, not the throat or the chin.)
    const below = y - head[1] > -0.3 && (y < head[1] - 0.12 || z < head[2] - 0.01);
    parts[v] = skull ? 0 : back ? 1 : below ? 2 : 3;
  }
  hairParts.set(asset, parts);
  return parts;
}
export function hairKey(input: LookInput, person: Person, space: HeadSpace = fitHeadSpace(person)): string {
  const look = renderLookOf(input);
  const P = person.human.positions;
  const head = jointOf(person.human, "head");
  const n = P.length / 3;
  const part = hairPartsOf(person);
  const cranium = new Float32Array(n * 3), nape = new Float32Array(n * 3);
  const shoulder = HANGING.has(look.hair) ? new Float32Array(n * 3) : null;
  for (let v = 0; v < n; v++) {
    // (The skull in head space, where the hair is made; the rest from the head's joint, as the body.)
    if (part[v] === 0) cranium.set(space.toHead(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]), v * 3);
    const target = part[v] === 1 ? nape : part[v] === 2 ? shoulder : null;
    if (!target) continue;
    for (let a = 0; a < 3; a++) target[v * 3 + a] = P[v * 3 + a] - head[a];
  }
  const parts: string[] = [`${shapeId(crania, cranium, 2.5e-4)}.${shapeId(napes, nape, 1.5e-3)}.${shoulder ? shapeId(shoulders, shoulder, 8e-3) : "-"}`];
  for (const key of Object.keys(look).sort()) if (!NOT_HAIR.has(key)) parts.push(`${key}=${String(look[key as RenderKey])}`);
  return parts.join("|");
}

/** The shoes for a look on a person: kept by style, lift and the foot's own shape (to 0.3 mm; the shoe is cut on a 3 mm grid). */
function feetFor(look: Appearance, person: Person): { pieces: FootPiece[]; color: { r: number; g: number; b: number } } {
  // (A boot's shaft is made round the leg up to below the knee.)
  const boots = look.shoeStyle === "boots";
  const skin = footMesh(person, 1, boots ? person.plan.marks.knee[1] - 0.08 : undefined);
  const P = skin.positions, T = skin.triangles;
  const m = person.plan.marks;
  const shape: number[] = [];
  for (let t = 0; t < T.length; t++) for (let a = 0; a < 3; a++) shape.push(P[T[t] * 3 + a]);
  shape.push(...m.ankle, ...m.toe, ...m.heel, m.ankleRadius, m.lift, skin.top);
  const id = shapeId(footShapes, Float32Array.from(shape), 3e-4);
  const under = boots && (look.bottomStyle === "jeans" || look.bottomStyle === "trousers" || look.bottomStyle === "leggings");
  return remember("feet", 4, `${look.shoeStyle}|${under}|${id}`, () => {
    const color = { ...paletteOf(look).shoes };
    return { pieces: buildFoot(look, person.plan, 1, skin, color), color };
  });
}

/** A skirt's shapes seated and lying down: skin, weights and triangles. */
type LapState = { position: Float32Array; normal: Float32Array; skinIndex: Float32Array | Uint16Array; skinWeight: Float32Array | Uint16Array; index: Uint32Array };
/** A garment's geometry as built (read only), kept with the garment for the next figure that wears it. */
type ClothForm = { position: Float32Array; normal: Float32Array; skinIndex: Uint16Array; skinWeight: Float32Array; index: Uint32Array; shut: Float32Array; shapes?: { sit: LapState; lie: LapState }; fixes?: Float32Array[]; hollow?: boolean; inside?: Float32Array };
const clothForms = new WeakMap<object, ClothForm>();

/**
 * Joint correctives: the skin round a hinge, where it is shared between the two bones, is given a
 * shape for the joint fully bent, so a bent elbow or knee keeps a point and a crease instead of
 * folding like a rubber hose. `back` is the side (in rest space) the joint points to when bent:
 * there the skin is pushed out into the point; on the other side the crease is drawn in.
 */
type Corrective = {
  upper: number;
  lower: number;
  back: readonly [number, number, number];
  point: number;
  crease: number;
  /** What drives it: any bend of the joint (the default), the limb raised (y), or brought forward (z). */
  drive?: "raise" | "forward";
  /** How far from the joint, along the lower bone, it reaches (metres). */
  reach?: number;
};
const CORRECTIVES: Corrective[] = [
  // The elbows bend the forearm forward: the point is behind.
  { upper: BONE.armL, lower: BONE.foreL, back: [0, 0, -1], point: 0.009, crease: 0.005 },
  { upper: BONE.armR, lower: BONE.foreR, back: [0, 0, -1], point: 0.009, crease: 0.005 },
  // The knees bend the shin back: the kneecap is in front.
  { upper: BONE.legL, lower: BONE.shinL, back: [0, 0, 1], point: 0.007, crease: 0.006 },
  { upper: BONE.legR, lower: BONE.shinR, back: [0, 0, 1], point: 0.007, crease: 0.006 },
  // A raised arm: the top of the shoulder keeps its round (it caved in) and the armpit draws in.
  { upper: BONE.chest, lower: BONE.armL, back: [0, 1, 0], point: 0.011, crease: 0.006, drive: "raise", reach: 0.09 },
  { upper: BONE.chest, lower: BONE.armR, back: [0, 1, 0], point: 0.011, crease: 0.006, drive: "raise", reach: 0.09 },
  // A thigh brought forward (seated): the fold at the front of the hip draws in, and the seat keeps a little round.
  { upper: BONE.hips, lower: BONE.legL, back: [0, 0, -1], point: 0.003, crease: 0.008, drive: "forward", reach: 0.08 },
  { upper: BONE.hips, lower: BONE.legR, back: [0, 0, -1], point: 0.003, crease: 0.008, drive: "forward", reach: 0.08 },
];
function correctiveMorph(geometry: THREE.BufferGeometry, fix: Corrective, centre: readonly number[], axis: readonly number[]): THREE.BufferAttribute {
  const P = geometry.getAttribute("position").array as Float32Array;
  const N = geometry.getAttribute("normal").array as Float32Array;
  const bones = geometry.getAttribute("skinIndex").array as ArrayLike<number>;
  const weights = geometry.getAttribute("skinWeight").array as ArrayLike<number>;
  const count = P.length / 3;
  const out = new Float32Array(count * 3);
  const [bx, by, bz] = fix.back;
  for (let i = 0; i < count; i++) {
    let wu = 0, wl = 0;
    for (let k = 0; k < 4; k++) {
      if (bones[i * 4 + k] === fix.upper) wu += weights[i * 4 + k];
      if (bones[i * 4 + k] === fix.lower) wl += weights[i * 4 + k];
    }
    if (wu + wl < 0.6 || wl <= 0 || wu <= 0) continue;
    const f = wl / (wu + wl);
    // (Most where the two bones share the skin evenly, nothing where one carries it all.)
    const mix = Math.min(1, 4 * f * (1 - f) * 1.15);
    // (And only near the joint itself: shared weights can run far up a limb.)
    const along = (P[i * 3] - centre[0]) * axis[0] + (P[i * 3 + 1] - centre[1]) * axis[1] + (P[i * 3 + 2] - centre[2]) * axis[2];
    const near = Math.max(0, 1 - (along / (fix.reach ?? 0.06)) ** 2);
    const k = mix * near;
    if (k <= 0) continue;
    const facing = N[i * 3] * bx + N[i * 3 + 1] * by + N[i * 3 + 2] * bz;
    if (facing > 0) {
      const t = facing * facing;
      out[i * 3] = bx * fix.point * k * t;
      out[i * 3 + 1] = by * fix.point * k * t;
      out[i * 3 + 2] = bz * fix.point * k * t;
    } else {
      const t = facing * facing;
      out[i * 3] = N[i * 3] * -fix.crease * k * t;
      out[i * 3 + 1] = N[i * 3 + 1] * -fix.crease * k * t;
      out[i * 3 + 2] = N[i * 3 + 2] * -fix.crease * k * t;
    }
  }
  return new THREE.BufferAttribute(out, 3);
}

/** A surface's own copy: a figure's geometry takes over its arrays (seated skirts rewrite them). */
function copySurface(surface: Surface): Surface {
  return { ...surface, positions: surface.positions.slice(), normals: surface.normals.slice(), indices: surface.indices.slice() };
}

/** Forget every kept build stage. */
export function forgetBuilds(): void {
  memos.clear();
  skulls.length = 0;
  skullsByCranium.clear();
  for (const ids of [crania, napes, shoulders]) ids.kept.length = 0;
  footShapes.kept.length = 0;
}

export function buildFigure(look: LookInput): Figure {
  const steps = figureSteps(look, false);
  for (;;) {
    const step = steps.next();
    if (step.done) return step.value;
  }
}

/**
 * Build a figure a stage at a time: each `next()` runs one stage (from a few tens to a few
 * hundred milliseconds), so a caller can spread a build over frames and keep showing the old
 * figure until the new one is done. With `away` (where workers exist), the body's field is
 * baked off the main thread while the head space and the shoes are worked out; until it is back
 * each `next()` yields "wait" at once.
 */
export function* figureSteps(input: LookInput, away = true): Generator<string, Figure, void> {
  const started = performance.now();
  const look = renderLookOf(input);
  // The look this figure shows now (a recolour moves it on).
  const built: RenderLook = { ...look };
  let lap = started;
  // (Time between steps, spent elsewhere, is not counted.)
  const stages: Record<string, number> = {};
  let spent = 0;
  const mark = (stage: string) => {
    const now = performance.now();
    stages[stage] = Math.round(now - lap);
    spent += now - lap;
    lap = now;
  };
  const lift = shoeLift(look.shoeStyle);
  const shaped = shapeKey(look, lift);
  const kept = remember("person", 8, shaped, () => shapePerson(look, lift));
  // (Its plan is the figure's own: the hand's rest on the hip is measured into it below.)
  const person: Person = { ...kept, plan: { ...kept.plan, marks: { ...kept.plan.marks, scale: worldScale(look) } } };
  const { human } = person;
  const { asset } = human;
  const plan = person.plan;
  const group = new THREE.Group();
  group.scale.setScalar(plan.marks.scale);
  const bones = humanBones(human);
  group.add(bones[0]);
  group.updateMatrixWorld(true);
  const skeleton = new THREE.Skeleton(bones);
  // (Disposed with the rest: it owns the bone texture on the GPU.)
  const owned: Disposable[] = [skeleton];
  const skin = skinTone(look.skin);
  const skinDeep = skin.clone().multiply(new THREE.Color(0.5, 0.3, 0.27));
  const dark = new THREE.Color(0, 0, 0);
  const swing: Figure["swing"] = { hair: null, cloth: null, headScale: 1, tick: () => {} };
  const hems: THREE.Vector3[] = [];
  // Skirts seated: skinned to the body like the rest of the clothes (they follow the thighs onto the lap),
  // in place of hanging from the hips with the hem turned by the shader.
  const laps: { geometry: THREE.BufferGeometry; stand: LapState; sit: LapState; lie: LapState; rows?: number[]; hem?: number }[] = [];
  // Standing, seated, or lying down (asleep): which shape the skirts are in.
  let seated: "stand" | "sit" | "lie" = "stand";

  mark("shape");
  yield "shape";
  lap = performance.now();
  // Cloth bridges the body's small forms, so it is cut from a softened copy of the body.
  // (A shoe's lift raises the whole body; below a heel's it changes nothing else, so the body's
  // field is shared across flat shoes and moved up or down to this lift.)
  const flatKey = lift > 0.03 ? shaped : shapeKey(look, -1);
  // (Baked by a worker while the head space and the shoes, which need only the body's shape, are done here.)
  const baking = away && !recall("field", flatKey) ? bakeAway(person, BODY_CELL) : null;

  // ------------------------------------------------------------- head space, for the hair and the face painting
  const space = fitHeadSpace(person);
  // The skull's field serves only the hair. When the hair's form is kept for this look (its key
  // measures the cranium), a kept skull of the same cranium does as well: the face and neck below
  // it, which a weight change reshapes, made a new field of it every time (about 150 ms).
  const hairFormKey = hairKey(look, person, space);
  const cranium = hairFormKey.slice(0, hairFormKey.indexOf("."));
  const keptSkull = recall("hair", hairFormKey) ? skullsByCranium.get(cranium) : undefined;
  const skull = keptSkull ?? skullFor(person, space);
  skullsByCranium.set(cranium, skull);
  while (skullsByCranium.size > 4) skullsByCranium.delete(skullsByCranium.keys().next().value as string);
  const headPlan = planHeadFor(look, person, space, skull);
  const hs = (space.scale[0] + space.scale[1] + space.scale[2]) / 3;
  const headAt = jointOf(human, "head");
  mark("head space");
  yield "head space";
  lap = performance.now();
  // (Kept by the foot's own shape, so a new top, longer legs or a new face keep the shoes. Their
  // colour is a copy of the palette's, followed on a recolour.)
  const shod = look.shoeStyle !== "barefoot";
  const shoeKit = shod ? feetFor(look, person) : null;
  mark("shoes");
  yield "shoes";

  // ------------------------------------------------------------- the body's field, and clothes cut from it
  while (baking && !baking.done) yield "wait";
  lap = performance.now();
  const bodies = remember("field", 3, flatKey, () => {
    if (baking?.field && baking.soft) return { field: baking.field, soft: baking.soft, lift };
    const field = bodyField(person, BODY_CELL);
    return { field, soft: smoothField(field, 3), lift };
  });
  const raise = (f: Field): Field => (bodies.lift === lift ? f : { ...f, oy: f.oy + lift - bodies.lift });
  const field = raise(bodies.field);
  const weigh = remember("weigh", 3, shaped, () => skinWeigher(person));
  mark("body field");
  yield "body field";
  lap = performance.now();
  const cutKey = shaped + CUT.map((key) => `|${key}=${look[key]}`).join("");
  const outfit = remember("outfit", 4, cutKey, () => buildOutfit(look, plan, raise(bodies.soft), weigh));
  // (Kept clothes take this look's colours: the garments' colours are live views of the palette.)
  const palette = paletteOf(look);
  for (const key of ["top", "accent", "bottom", "shoes"] as const) Object.assign(outfit.palette[key], palette[key]);

  // ------------------------------------------------------------- the hair
  mark("outfit");
  yield "outfit";
  lap = performance.now();
  const solids = [field, ...outfit.garments.filter((garment) => garment.name !== "shaft").map((garment) => garment.field)];
  {
    // Where a hand rests on the hip: the outside of the body or of the clothes over it.
    const y = plan.marks.waistY - HIP_REST_DROP;
    let x = plan.marks.hipHalf + 0.08;
    const inside = () => solids.some((s) => y > s.oy + s.cell && y < s.oy + (s.ny - 2) * s.cell && x > s.ox && x < s.ox + (s.nx - 1) * s.cell && sample(s, x, y, -0.005) < 0);
    while (x > 0.02 && !inside()) x -= 0.002;
    plan.marks.hipReach = x;
  }
  // The upper arms as they hang in a standing pose: the body and clothes are measured with the arms
  // out, so where a lowered arm's shoulder and sleeve swing in under the hair they were not in the
  // field, and in three-quarter and profile the top cut notches through the hair over the shoulder.
  // A rounded capsule per arm, from the shoulder joint down to the elbow as it hangs, sleeve included.
  const hangingArms = (() => {
    const m = plan.marks;
    const s = m.shoulder, e = m.elbow;
    const reach = Math.hypot(e[0] - s[0], e[1] - s[1]);
    const out = m.feminine ? 0.05 : 0.02;
    const r0 = m.armRadius * 1.3 + 0.008, r1 = m.armRadius + 0.006;
    return (bx: number, by: number, bz: number): number => {
      const ax = Math.abs(bx) - Math.abs(s[0]), ay = by - s[1], az = bz - s[2];
      const ux = Math.sin(out) * reach, uy = -Math.cos(out) * reach, uz = e[2] - s[2];
      const t = Math.min(1, Math.max(0, (ax * ux + ay * uy + az * uz) / (ux * ux + uy * uy + uz * uz)));
      return Math.hypot(ax - ux * t, ay - uy * t, az - uz * t) - (r0 + (r1 - r0) * t);
    };
  })();
  const obstacle: Obstacle = (x, y, z) => {
    const [bx, by, bz] = space.toBody(x, y, z);
    let d = hangingArms(bx, by, bz);
    for (const solid of solids) {
      const inside = bx > solid.ox && by > solid.oy && bz > solid.oz && bx < solid.ox + (solid.nx - 1) * solid.cell && by < solid.oy + (solid.ny - 1) * solid.cell && bz < solid.oz + (solid.nz - 1) * solid.cell;
      if (inside) d = Math.min(d, sample(solid, bx, by, bz));
    }
    return d / hs;
  };
  const skullDist: Obstacle = (x, y, z) => {
    const inside = x > skull.ox && y > skull.oy && z > skull.oz && x < skull.ox + (skull.nx - 1) * skull.cell && y < skull.oy + (skull.ny - 1) * skull.cell && z < skull.oz + (skull.nz - 1) * skull.cell;
    if (inside) return sample(skull, x, y, z);
    const [bx, by, bz] = space.toBody(x, y, z);
    return sample(field, bx, by, bz) / hs;
  };
  const hair = buildHair(look, headPlan, skin, obstacle, skullDist, owned, hairFormKey);
  const headSpaceGroup = new THREE.Group();
  headSpaceGroup.name = "head-shape";
  headSpaceGroup.position.set(space.origin[0] - headAt[0], space.origin[1] - headAt[1], space.origin[2] - headAt[2]);
  headSpaceGroup.scale.set(space.scale[0], space.scale[1], space.scale[2]);
  for (const mesh of hair.meshes) headSpaceGroup.add(mesh);
  bones[BONE.head].add(headSpaceGroup);
  if (hair.rig) {
    // The body the hanging hair must not pass through, as capsules on the bones: the neck, a bar over
    // the shoulders, the chest as two upright capsules side by side, and the upper arms. Each is a little
    // inside the body, so hair lying on it at rest is not moved.
    const m = plan.marks;
    const J = (name: string) => jointOf(human, name);
    const on = (bone: number, name: string, a: V3, b: V3, r: number): BoneCapsule => {
      const j = J(name);
      return { bone: bones[bone], a: new THREE.Vector3(a[0] - j[0], a[1] - j[1], a[2] - j[2]), b: new THREE.Vector3(b[0] - j[0], b[1] - j[1], b[2] - j[2]), r };
    };
    const neck = J("neck"), head = J("head"), armL = J("armL"), armR = J("armR"), foreL = J("foreL"), foreR = J("foreR");
    const depth = (m.chestFront + m.chestBack) / 2;
    const rc = depth * 0.8;
    const zc = (m.chestFront - m.chestBack) / 2 - depth * 0.08;
    const xc = Math.max(0.01, m.chestHalf * 0.92 - rc);
    const topY = m.shoulderY - rc * 0.9;
    const sr = Math.max(0.03, (m.shoulderY + 0.014 - armL[1]) * 0.9);
    const caps: BoneCapsule[] = [
      on(BONE.neck, "neck", [0, neck[1] - 0.02, m.neckBase[2]], [0, head[1], head[2]], m.neckRadius * 0.78),
      { ...on(BONE.chest, "chest", [armL[0], armL[1], armL[2]], [armR[0], armR[1], armR[2]], sr * 1.12), bar: true },
      { ...on(BONE.chest, "chest", [xc, m.ribY - 0.06, zc], [xc, topY, zc], rc), keep: true },
      { ...on(BONE.chest, "chest", [-xc, m.ribY - 0.06, zc], [-xc, topY, zc], rc), keep: true },
      { ...on(BONE.armL, "armL", armL, foreL, m.armRadius * 1.0), arm: true },
      { ...on(BONE.armR, "armR", armR, foreR, m.armRadius * 1.0), arm: true },
      // (The skull, in the hair's own head space: a tail swung down by a bowed head lies on it, not through it.)
      // (Kept to only as far as the hair lay off it: the hair on the scalp lies in it, and pushed out of it
      // vertex by vertex a bob laid on the pillow tore into shards.)
      { bone: headSpaceGroup, a: new THREE.Vector3(0, 0.1, -0.02), b: new THREE.Vector3(0, 0.14, -0.02), r: 0.06, cheek: true },
      // (The cheeks, from the jaw up to the cheekbone, head space: hair swinging in at the face on a tilt stays on it, not in it.)
      ...([1, -1] as const).map((side): BoneCapsule => {
        // (Its round at the skin of the cheek: a little inside, the cheek showed through the hair swung onto it.)
        const r = 0.018;
        return {
          bone: headSpaceGroup,
          a: new THREE.Vector3(side * Math.max(0.02, headPlan.sides.jaw - 0.019), headPlan.mouth.y - 0.012, headPlan.mouth.z - 0.05),
          b: new THREE.Vector3(side * Math.max(0.02, headPlan.sides.cheek - 0.019), headPlan.eye.y - 0.03, headPlan.eye.z - 0.035),
          r,
          cheek: true,
        };
      }),
      // (The face, brow to chin, its round as wide as the cheeks and its front at the face: hair at the
      // temple swung in by a tilt slides round it to the side, never across the eyes and mouth.)
      {
        bone: headSpaceGroup,
        a: new THREE.Vector3(0, headPlan.mouth.y - 0.025, headPlan.eye.z - Math.max(0.03, headPlan.sides.cheek - 0.012)),
        b: new THREE.Vector3(0, headPlan.eye.y + 0.025, headPlan.eye.z - Math.max(0.03, headPlan.sides.cheek - 0.012)),
        r: Math.max(0.03, headPlan.sides.cheek - 0.004),
        cheek: true,
      },
    ];
    // (And the clothed body itself, over the chest and back: see HairRigBody.)
    const clothed = (bx: number, by: number, bz: number): number => {
      let d = 1;
      for (const solid of solids) {
        const within = bx > solid.ox && by > solid.oy && bz > solid.oz && bx < solid.ox + (solid.nx - 1) * solid.cell && by < solid.oy + (solid.ny - 1) * solid.cell && bz < solid.oz + (solid.nz - 1) * solid.cell;
        if (within) d = Math.min(d, sample(solid, bx, by, bz));
      }
      return d;
    };
    const chestJoint = J("chest");
    const body = { distance: clothed, chest: chestJoint, half: Math.abs(armL[0]), low: m.ribY - 0.08, high: m.shoulderY + 0.03 };
    swing.hair = new HairRig(hair.rig.spec, hair.rig.uniforms, headSpaceGroup, bones[BONE.chest], caps, [bones[BONE.handL], bones[BONE.handR]], body);
    swing.headScale = hs;
  }
  // The frame's time for the jewellery that hangs (wear/hang.ts): passed every frame (character.ts
  // swingFigure), with or without hair, and spent when the figure settles.
  let wearTime = 0;
  swing.tick = (dt) => {
    wearTime += dt;
  };

  // ------------------------------------------------------------- the skin
  mark("hair");
  yield "hair";
  lap = performance.now();
  const geometry = humanGeometry(human, person.gain);
  owned.push(geometry);
  // The joint correctives go after the face's moves, driven each frame by how far each joint is bent (`settle`).
  const fixAt = HUMAN_MOVES.length;
  const fixRest = CORRECTIVES.map((fix) => {
    const centre = plan.joints[fix.lower];
    const next = plan.joints[fix.lower + 1];
    const axis = [next[0] - centre[0], next[1] - centre[1], next[2] - centre[2]];
    const l = Math.hypot(axis[0], axis[1], axis[2]) || 1;
    return axis.map((v) => v / l);
  });
  CORRECTIVES.forEach((fix, k) => {
    geometry.morphAttributes.position.push(correctiveMorph(geometry, fix, plan.joints[fix.lower], fixRest[k]));
    geometry.morphAttributes.normal.push(new THREE.BufferAttribute(new Float32Array(geometry.getAttribute("normal").count * 3), 3));
  });
  const n = asset.remap.length;
  const P = human.positions, N = human.normals;
  const regions = asset.header.regions;
  const regionOf = (r: number) => regions[asset.region[r]];
  // Skin well under cloth, and feet in shoes, are not drawn.
  const covered = new Uint8Array(asset.header.welded);
  // Closed shoes hide the foot; heels and flats show the person's own foot in them.
  const enclosed = look.shoeStyle === "sneakers" || look.shoeStyle === "boots";
  const ankleTop = plan.marks.ankle[1] + 0.03;
  // (Cut round the left foot; the right is its mirror.)
  if (shoeKit) Object.assign(shoeKit.color, outfit.palette.shoes);
  const footPieces = shoeKit ? shoeKit.pieces : [];
  // In heels and flats, the foot's skin inside the shoe is not drawn, so it never shows through the shoe's edge.
  // (And the leg's skin inside a boot's shaft.)
  const inShoe = (x: number, y: number, z: number): boolean => y < plan.marks.knee[1] && Boolean(footPieces[0]?.inside?.(Math.abs(x), y, z));
  for (let v = 0; v < covered.length; v++) {
    const x = P[v * 3], y = P[v * 3 + 1], z = P[v * 3 + 2];
    covered[v] = outfit.covered(x, y, z) || (enclosed && y < ankleTop) || inShoe(x, y, z) ? 1 : 0;
  }
  if (!enclosed && footPieces.length) {
    // The foot's skin under an open shoe's upper is drawn in a few millimetres from it: a triangle
    // reaching from under the topline to above it is still drawn, and its lower corner came out
    // through the shoe as ragged patches at the heel and along the sides.
    const at = geometry.getAttribute("position") as THREE.BufferAttribute;
    const A = at.array as Float32Array;
    for (let r = 0; r < n; r++) {
      const v = asset.remap[r];
      if (!inShoe(P[v * 3], P[v * 3 + 1], P[v * 3 + 2])) continue;
      // (Nine millimetres: at six the heel still came through a flat's counter in patches.)
      for (let a = 0; a < 3; a++) A[r * 3 + a] -= N[v * 3 + a] * 0.009;
    }
    at.needsUpdate = true;
  }
  {
    const kept: number[] = [];
    const idx = asset.index;
    for (let t = 0; t < idx.length; t += 3) {
      const a = asset.remap[idx[t]], b = asset.remap[idx[t + 1]], c = asset.remap[idx[t + 2]];
      if (covered[a] && covered[b] && covered[c]) continue;
      if (enclosed && (regionOf(idx[t]) === "footL" || regionOf(idx[t]) === "footR")) continue;
      kept.push(idx[t], idx[t + 1], idx[t + 2]);
    }
    geometry.setIndex(kept);
  }
  // Per render vertex: colour (with the shade of creases), head-space rest position, and the face painting's place and strength.
  const colors = new Float32Array(n * 3);
  const headRest = new Float32Array(n * 3);
  const paintUv = new Float32Array(n * 2);
  const paintMask = new Float32Array(n);
  const overMask = new Float32Array(n);
  const lidBlink = new Float32Array(n);
  const lidUv = new Float32Array(n * 4);
  const lidMix = new Float32Array(n);
  const mouthShut = new Float32Array(n);
  // How far a blink moves each welded vertex (the lid), for the face painting.
  const lidMove = moveDeltas("blink", asset, human.weights);
  const scalpLine = new Float32Array(n).fill(-0.03);
  // Facial hair painted on the skin (facepaint.ts beardCover; materials.ts).
  const beardStyle = look.facialHair;
  const beardAt = beardStyle !== "none" ? new Float32Array(n) : null;
  const line = hair.scalp ? hairline(look.hair, headPlan.feminine) : null;
  const tint = new THREE.Color();
  // (A masculine mouth wears no lip colour: its inner lip is the skin's own deeper rose.)
  // (Deep: an open "oh" showed the inner faces as a pink band round the opening, not a dark oval.)
  // (Darker again, and from nearer the front: the rolled inner face of the upper lip still showed as a
  // rose band over the opening of an "oh".)
  const lipInside = headPlan.feminine ? new THREE.Color(look.lipColor).lerp(skin, 0.5).multiplyScalar(0.3) : skin.clone().multiply(new THREE.Color(0.34, 0.22, 0.23));
  // (Deeper: the lower lip's inner rim, turned up to the light, read as a pale crescent along the mouth.)
  const lipFront = headPlan.feminine ? new THREE.Color(look.lipColor).lerp(skin, 0.45).multiplyScalar(0.68) : skin.clone().multiply(new THREE.Color(0.6, 0.42, 0.46));
  const o = headPlan.opening, e = headPlan.eye;
  const sn = Math.sin(e.tilt);
  const s = space.scale;
  for (let r = 0; r < n; r++) {
    const v = asset.remap[r];
    const x = P[v * 3], y = P[v * 3 + 1], z = P[v * 3 + 2];
    const [hx, hy, hz] = space.toHead(x, y, z);
    headRest.set([hx, hy, hz], r * 3);
    const region = regionOf(r);
    if (beardAt && (person.major[v] === BONE.head || person.major[v] === BONE.neck) && region !== "mouth") beardAt[r] = beardCover(beardStyle, headPlan, hx, hy, hz) * (1 - person.ear[v]);
    const onHead = person.major[v] === BONE.head || region === "head";
    // Normal in head space.
    let nx = N[v * 3] * s[0], ny = N[v * 3 + 1] * s[1], nz = N[v * 3 + 2] * s[2];
    const nl = Math.hypot(nx, ny, nz) || 1;
    nx /= nl;
    ny /= nl;
    nz /= nl;
    tint.copy(skin);
    let shut = 0;
    if (onHead) {
      shut = Math.max(occlusion(skull, hx, hy, hz, nx, ny, nz, 0.024), hair.field ? occlusion(hair.field, hx, hy, hz, nx, ny, nz, 0.024) : 0) * 0.65;
      // The front of the face is lit softly from all round in the references: the sockets round the
      // eyes and the sides of the nose keep only a little of their occlusion, or they ring the eyes dark.
      if (nz > 0) shut *= 1 - 0.7 * Math.min(1, nz / 0.6);
      // The upper lid's skin that a blink unrolls lies deep in the fold while the eye is open, and
      // took that fold's occlusion into its colour: closed, the lid read as a dark almond of
      // eyeshadow. It keeps none of it (hidden while open, it needs none).
      const blinkMove = Math.hypot(lidMove[v * 3], lidMove[v * 3 + 1], lidMove[v * 3 + 2]);
      if (blinkMove > 0.0005 && hy > o.y + (Math.abs(hx) - e.x) * sn) shut *= 1 - Math.min(1, (blinkMove - 0.0005) / 0.001);
    } else shut = occlusion(field, x, y, z, N[v * 3], N[v * 3 + 1], N[v * 3 + 2], 0.05);
    tint.lerp(skinDeep, shut * 0.85);
    // The inner walls of the lids, behind the eyes, lie in shade.
    if (region === "socketL" || region === "socketR") tint.multiplyScalar(0.55);
    // The lips' own inner faces, tucked behind the line between them at rest, and the inside of
    // the mouth turn dark with depth, so an open mouth reads as a dark opening, not as skin.
    const innerLip = onHead && region === "head" && Math.abs(hx) < headPlan.mouth.half * 0.95 && Math.abs(hy - headPlan.mouth.y) < 0.006 && Math.abs(ny) > 0.4;
    // (Not in the corners: there the lips' inner faces show at rest, and dark they read as ticks.)
    const cornerOut = Math.min(1, Math.max(0, (Math.abs(hx) / headPlan.mouth.half - 0.72) / 0.22));
    const deep = region === "mouth" || innerLip ? Math.min(1, Math.max(0, (headPlan.mouth.z - hz - 0.0012) / 0.003)) : 0;
    const inside = region === "mouth" ? deep : deep * (1 - cornerOut * cornerOut * (3 - 2 * cornerOut));
    // The front of a lip's inner face, which full lips roll out past the painted line, takes the lip's
    // own colour rather than the skin's (the painting does not reach faces turned up or down).
    // (Only faces turned toward the line between the lips: the top of the upper lip faces up too.)
    // (Every test fades in over a little range: on the fine head mesh a hard cut-off leaves
    // single vertices dark or light, and the open lips' inner edges read as a row of dots.)
    if (innerLip) {
      const facing = Math.min(1, Math.max(0, (-(hy - headPlan.mouth.y) * ny) / 0.0008));
      const near = Math.min(1, Math.max(0, (0.0045 - Math.abs(hy - headPlan.mouth.y)) / 0.0015));
      const steep = Math.min(1, Math.max(0, (Math.abs(ny) - 0.4) / 0.2));
      tint.lerp(lipFront, Math.max(0, 1 - deep * 2) * (1 - cornerOut) * facing * near * steep);
    }
    if (deep > 0) tint.lerp(lipInside, Math.min(1, deep * 2) * (region === "mouth" ? 1 : Math.min(1, Math.max(0, (Math.abs(ny) - 0.4) / 0.2))));
    mouthShut[r] = inside;
    colors.set([tint.r, tint.g, tint.b], r * 3);
    // The painted face: front-projected in head space, on skin that faces forward.
    const [u, w] = faceUv(hx, hy);
    paintUv[r * 2] = u;
    paintUv[r * 2 + 1] = w;
    if (onHead && inside < 0.5 && region !== "mouth" && region !== "socketL" && region !== "socketR") {
      // (Reaching round the turn of the face: cut off at nz 0.1-0.42 the paint's side shade stopped
      // short of the outline, and a lighter band ran down each side of the face from cheek to jaw.)
      let turned = Math.min(1, Math.max(0, (nz + 0.15) / 0.4));
      // The upper lid above its margin rolls up under the brow when open. Front-projected, that
      // hidden skin takes the paint of the fold, the socket and even the brow, and a blink unrolls
      // it as a dark band over the closed lid. So paint fades off skin a blink moves, above the margin.
      let lidFade = 0;
      const moves = Math.hypot(lidMove[v * 3], lidMove[v * 3 + 1], lidMove[v * 3 + 2]);
      if (moves > 0.0005) {
        const lx = Math.abs(hx) - e.x;
        const arc = Math.sqrt(Math.max(0, 1 - (lx / (o.a * 1.18)) ** 2));
        const over = hy - (o.y + lx * sn - o.upOff + o.upR * arc);
        lidFade = Math.min(1, (moves - 0.0005) / 0.001) * Math.min(1, Math.max(0, (over + 0.004) / 0.002));
      }
      // The lid's margin and its inner face, painted from the front with whatever lies over the open
      // eye (the liner, the lid's shade), turn forward as the lid closes and showed as a dark almond of
      // eyeshadow: a blink fades the paint off everything it moves far (materials.ts, uLidBlink), so a
      // closed lid is bare skin under the lash strip. (Not the brows, which a blink moves only a little.)
      // (Not the brows, which a blink moves only a little: bare of paint, a man's brow lost its lower half.)
      {
        const lx = Math.abs(hx) - e.x;
        const arc = Math.sqrt(Math.max(0, 1 - (lx / (o.a * 1.18)) ** 2));
        const top = o.y + lx * sn - o.upOff + o.upR * arc, low = o.y + lx * sn + o.lowOff - o.lowR * arc;
        const closedY = hy + lidMove[v * 3 + 1] * person.gain[v] * s[1];
        // Only skin that closes over the opening: the lower lid and the skin under the eye, which a
        // blink also moves a little, keep their own painting (taking the lid's, they framed it in a patch).
        const over = Math.min(1, Math.max(0, (closedY - low + 0.0015) / 0.001)) * Math.min(1, Math.max(0, (top + 0.002 - closedY) / 0.001));
        const across = Math.min(1, Math.max(0, (o.a * 1.2 - Math.abs(lx)) / (o.a * 0.15)));
        lidBlink[r] = Math.min(1, Math.max(0, (moves - 0.0007) / 0.001)) * (1 - Math.min(1, Math.max(0, (hy - top - 0.007) / 0.003))) * over * across;
        // A closed lid is not bare skin, which read as an almond darker or paler than the painted
        // skin round it whatever its shade: it takes the painting of the skin round the closed eye,
        // the socket just over the open lid for its upper part and the lower lid's skin for the rest,
        // meeting under the lash line. (lidUv; materials.ts.)
        const t = Math.min(1, Math.max(0, ((closedY - low) / Math.max(0.002, top - low) - 0.3) / 0.4));
        // (Two samples blended, not one sample sliding between them, which ran over the painted lash
        // line and liner of the open eye.)
        lidUv.set([...faceUv(hx, top + 0.0035), ...faceUv(hx, low - 0.003)], r * 4);
        lidMix[r] = 1 - t * t * (3 - 2 * t);
      }
      // (No longer a darker shade of its own in the colour: with the painting of the skin round it, a
      // closed lid matches that skin.)
      const px = Math.abs(hx);
      // The nostrils face down but carry their paint from the front.
      if (px < 0.017 && hy > headPlan.nose.y - 0.006 && hy < headPlan.nose.y + 0.004 && hz > e.z + 0.02) turned = Math.max(turned, 0.9);
      // The roll of the upper lid up to the brow, and the ledge of the lower lid, carry the lash lines.
      const lx = px - e.x;
      if (Math.abs(lx) < o.a * 1.25 && hz > e.z) {
        const reachA = o.a * 1.18;
        const arc = Math.sqrt(Math.max(0, 1 - (lx / reachA) ** 2));
        const lidTop = o.y + lx * sn - o.upOff + o.upR * arc;
        const over = hy - lidTop;
        if (over > -0.0015 && over < 0.017) turned = Math.max(turned, 0.95 * Math.min(1, (0.017 - over) / 0.004));
        const lowTop = o.y + lx * sn + o.lowOff - o.lowR * arc;
        const under = lowTop - hy;
        if (under > -0.0004 && under < 0.003) turned = Math.max(turned, 0.9 * Math.min(1, (0.003 - under) / 0.001));
      }
      // The lips' line carries the paint of the mouth, but not the lips' inner faces behind it.
      if (px < headPlan.mouth.half * 1.1 && Math.abs(hy - headPlan.mouth.y) < 0.004 && hz > headPlan.mouth.z - 0.004) turned = Math.max(turned, 0.6);
      let mask = Math.min(1, Math.max(0, (hz - 0.014) / 0.02)) * turned * turned * (3 - 2 * turned);
      mask *= Math.min(1, Math.max(0, (hy - headPlan.chinY + 0.004) / 0.01));
      paintMask[r] = mask * (1 - lidFade);
      // Makeup is worn on the lid itself, so its painting stays on the lid as it rolls and blinks.
      overMask[r] = mask;
    }
    // Hair painted on the scalp, never on the ears.
    if (line && (onHead || person.major[v] === BONE.neck) && hy > -0.06) {
      const d = Math.max(-0.03, Math.min(0.03, line(hx, hy, hz)));
      scalpLine[r] = d + (-0.03 - d) * person.ear[v];
    }
  }
  geometry.setAttribute("color", new THREE.BufferAttribute(colors, 3));
  geometry.setAttribute("headRest", new THREE.BufferAttribute(headRest, 3));
  geometry.setAttribute("faceUv", new THREE.BufferAttribute(paintUv, 2));
  geometry.setAttribute("faceMask", new THREE.BufferAttribute(paintMask, 1));
  geometry.setAttribute("lidBlink", new THREE.BufferAttribute(lidBlink, 1));
  geometry.setAttribute("lidUv", new THREE.BufferAttribute(lidUv, 4));
  geometry.setAttribute("lidMix", new THREE.BufferAttribute(lidMix, 1));
  geometry.setAttribute("mouthShut", new THREE.BufferAttribute(mouthShut, 1));
  if (hair.scalp) geometry.setAttribute("scalpLine", new THREE.BufferAttribute(scalpLine, 1));
  if (beardAt) geometry.setAttribute("beardCover", new THREE.BufferAttribute(beardAt, 1));
  const painted = paintFace(look, headPlan, lidEdgeOf(person, space, headPlan), lidEdgeOf(person, space, headPlan, true));
  let faceMap: THREE.CanvasTexture | null = null;
  let overMap: THREE.CanvasTexture | null = null;
  if (painted) {
    faceMap = new THREE.CanvasTexture(painted.base);
    faceMap.colorSpace = THREE.NoColorSpace;
    faceMap.anisotropy = 8;
    owned.push(faceMap);
    if (painted.over) {
      // (Makeup in its own colours, laid over the skin: an sRGB painting with alpha.)
      overMap = new THREE.CanvasTexture(painted.over);
      overMap.colorSpace = THREE.SRGBColorSpace;
      overMap.anisotropy = 8;
      owned.push(overMap);
      geometry.setAttribute("overMask", new THREE.BufferAttribute(overMask, 1));
    }
  }
  const material = skinMaterial(look.freckles, faceMap, hair.scalp, true, look.skin, beardAt ? beardOf(look) : undefined, overMap);
  owned.push(material);
  const body = new THREE.SkinnedMesh(geometry, material);
  body.name = "body";
  // (The head's measured plan, for pieces and tools that place things on the face.)
  body.userData.headPlan = headPlan;
  body.castShadow = true;
  body.receiveShadow = true;
  body.frustumCulled = false;
  group.add(body);
  // Bound at the mesh's world matrix (the group's height scale), so the skin keeps that scale.
  body.bind(skeleton);
  const influences = body.morphTargetInfluences!;
  const moveAt = (move: HumanMove) => HUMAN_MOVES.indexOf(move);
  // The hands' shapes (left, right), each made the first time it is asked for.
  const handNow: HandShape[] = ["relaxed", "relaxed"];
  const handMorphs = new Map<string, HandMorph>();

  mark("skin");
  yield "skin";
  lap = performance.now();
  // ------------------------------------------------------------- clothes
  const repaints: (() => void)[] = [];
  // Skinned cloth whose seat is pressed flat when seated.
  const pressable: THREE.BufferGeometry[] = [];
  // Cloth that bends at the joints with the skin's correctives.
  const fixed: THREE.SkinnedMesh[] = [];
  // Each garment's surface as drawn, at rest (body frame): what a necklace lies on.
  const clothRest: { name: string; position: Float32Array; index: Uint32Array; skinIndex: Uint16Array; skinWeight: Float32Array }[] = [];
  for (const garment of outfit.garments) {
    // (Legs: the inner thighs shade each other at rest, which reads as a stain once the legs part.)
    const legged = garment.name === "jeans" || garment.name === "trousers" || garment.name === "shorts" || garment.name === "leggings";
    const clothShade: Shade = { fields: [garment.field], reach: legged ? 0.03 : 0.05, into: dark, depth: legged ? 0.35 : 0.6 };
    // (Up to 3% of the garment: a cuff ring left round the hand by the sleeve's cut is about 1.5-2%.)
    // (Kept with the garment, which is kept with the outfit: a rebuild that keeps the clothes copies
    // their geometry instead of cutting, weighting and shading it again.)
    let form = clothForms.get(garment);
    let clothGeometry: THREE.BufferGeometry;
    if (form) {
      clothGeometry = new THREE.BufferGeometry();
      const count = form.position.length / 3;
      clothGeometry.setAttribute("position", new THREE.BufferAttribute(form.position.slice(), 3));
      clothGeometry.setAttribute("normal", new THREE.BufferAttribute(form.normal.slice(), 3));
      clothGeometry.setAttribute("color", new THREE.BufferAttribute(new Float32Array(count * 3), 3));
      clothGeometry.setAttribute("skinIndex", new THREE.BufferAttribute(form.skinIndex.slice(), 4));
      clothGeometry.setAttribute("skinWeight", new THREE.BufferAttribute(form.skinWeight.slice(), 4));
      clothGeometry.setIndex(new THREE.BufferAttribute(form.index.slice(), 1));
      clothGeometry.userData.shut = form.shut;
      paintGeometry(clothGeometry, (x, y, z, out) => garment.color(x, y, z, out), clothShade);
      clothGeometry.computeBoundingSphere();
    } else {
      clothGeometry = toGeometry(copySurface(dropCrumbs(garment.surface, 0.03, 4000)), (x, y, z, out) => garment.color(x, y, z, out), garment.weights ?? weigh, clothShade);
      const array = (name: string) => (clothGeometry.getAttribute(name).array as Float32Array).slice();
      form = { position: array("position"), normal: array("normal"), skinIndex: clothGeometry.getAttribute("skinIndex").array.slice() as Uint16Array, skinWeight: array("skinWeight"), index: (clothGeometry.getIndex()!.array as Uint32Array).slice(), shut: clothGeometry.userData.shut as Float32Array };
      clothForms.set(garment, form);
    }
    const spec = garment.detail;
    const detail: ClothDetail | undefined = spec && {
      rows: spec.rows,
      seam: spec.seam,
      jeans: spec.jeans,
      band: spec.band && { lo: spec.band.lo, hi: spec.band.hi, skip: spec.band.skip ?? 0, color: new THREE.Color(spec.band.color.r, spec.band.color.g, spec.band.color.b) },
      thread: spec.goldThread ? new THREE.Color("#c99a3a") : undefined,
      print: spec.print && look.print !== "none" ? { kind: look.print, color: new THREE.Color(look.topAccent), ...spec.print } : undefined,
    };
    repaints.push(() => {
      paintGeometry(clothGeometry, (x, y, z, out) => garment.color(x, y, z, out), clothShade);
      // (A band's colour is a live view of the palette: the material's copy follows it.)
      if (spec?.band && detail?.band) detail.band.color.setRGB(spec.band.color.r, spec.band.color.g, spec.band.color.b);
    });
    let hemSway: Sway | undefined;
    if (garment.sway) {
      const hips = plan.joints[BONE.hips];
      const { from, length } = garment.sway;
      const top = from - hips[1], drop = top - length;
      const reach = plan.marks.seatHalf;
      const inward = (dx: number, dz: number) => (offset: THREE.Vector3) => {
        const into = -(offset.x * dx + offset.z * dz);
        if (into > 0.012) offset.addScaledVector(new THREE.Vector3(dx, 0, dz), into - 0.012);
        offset.y = Math.max(-0.01, Math.min(0.05, offset.y));
      };
      const sides: [number, number][] = [[0, 1], [0, -1], [1, 0], [-1, 0]];
      const chains = sides.map(([dx, dz]) => makeChain(new THREE.Vector3(dx * reach * 0.8, top, dz * reach * 0.7), [new THREE.Vector3(dx * reach, drop, dz * reach * 0.8)], inward(dx, dz)));
      swing.cloth = new Swing(chains);
      const legs = new THREE.Vector3(0, 0, plan.joints[BONE.legL][1]);
      hems.push(legs);
      const hip = plan.joints[BONE.legL], knee = plan.joints[BONE.shinL];
      const thigh = new THREE.Vector3(hip[2], Math.hypot(knee[1] - hip[1], knee[2] - hip[2]), plan.marks.sitHeight - (hips[1] - hip[1]) - 0.01);
      // (Seated, the sides are gathered in over the outsides of the thighs.)
      const seat = new THREE.Vector3(Math.min(plan.marks.seatHalf + 0.025, Math.abs(hip[0]) + plan.marks.thighRadius + 0.02), plan.marks.thighRadius + 0.012, Math.abs(hip[0]));
      hemSway = { kind: "cloth", offsets: [...chains.map((chain) => chain.offsets[0]), legs, thigh, seat], from, length };
      // Both shapes, standing and seated, are kept as data; a change copies one into the same buffers.
      // (The kept form's arrays are only read: copied into the geometry's own buffers on a change.)
      const kept = form;
      kept.shapes ??= (() => {
        const lap = lapShape(clothGeometry, plan, field);
        const [sitIndex, sitWeight] = skinAttributes(lap.position, lapWeigher(plan, weigh));
        const lain = lieShape(clothGeometry, plan, field);
        const [lieIndex, lieWeight] = skinAttributes(lain.position, weigh);
        return {
          sit: { position: lap.position, normal: lap.normal, skinIndex: sitIndex.array as Uint16Array, skinWeight: sitWeight.array as Float32Array, index: lap.index },
          lie: { position: lain.position, normal: lain.normal, skinIndex: lieIndex.array as Uint16Array, skinWeight: lieWeight.array as Float32Array, index: lain.index },
        };
      })();
      if (!kept.hollow) {
        const inside = hollowHem(kept.position, kept.normal, kept.index, plan.marks.crotchY - 0.012);
        kept.hollow = true;
        (clothGeometry.getAttribute("position").array as Float32Array).set(kept.position);
        (clothGeometry.getAttribute("normal").array as Float32Array).set(kept.normal);
        clothGeometry.computeBoundingSphere();
        // (The inside of the skirt is in its own shadow.)
        kept.inside = inside ?? undefined;
      }
      clothGeometry.userData.inside = kept.inside;
      if (kept.inside) paintGeometry(clothGeometry, (x, y, z, out) => garment.color(x, y, z, out), clothShade);
      clothGeometry.userData.paintAt = kept.position;
      clothGeometry.userData.paintNormals = kept.normal;
      laps.push({
        geometry: clothGeometry,
        stand: { position: kept.position, normal: kept.normal, skinIndex: kept.skinIndex, skinWeight: kept.skinWeight, index: kept.index },
        ...kept.shapes,
      });
    }
    pressable.push(clothGeometry);
    // Sleeves and trouser legs take the joints' correctives too (not a skirt: its shapes are swapped seated).
    if (!garment.sway) {
      const kept = form;
      kept.fixes ??= CORRECTIVES.map((fix, k) => correctiveMorph(clothGeometry, fix, plan.joints[fix.lower], fixRest[k]).array as Float32Array);
      clothGeometry.morphAttributes.position = kept.fixes.map((d) => new THREE.BufferAttribute(d, 3));
      clothGeometry.morphAttributes.normal = kept.fixes.map((d) => new THREE.BufferAttribute(new Float32Array(d.length), 3));
      clothGeometry.morphTargetsRelative = true;
    }
    const cloth = new THREE.SkinnedMesh(clothGeometry, clothMaterial(WEAVES[garment.name] ?? "plain", garment.roughness, detail, hemSway));
    if (!garment.sway) fixed.push(cloth);
    else {
      // (Its hem's stitching, hidden while the skirt is in its seated or lying shape.)
      const lap = laps[laps.length - 1];
      lap.rows = (cloth.material as THREE.Material).userData.rows as number[] | undefined;
      lap.hem = lap.rows?.[0];
    }
    owned.push(clothGeometry, cloth.material as THREE.Material);
    cloth.name = garment.name;
    if (garment.twoSided) (cloth.material as THREE.Material).side = THREE.DoubleSide;
    cloth.castShadow = true;
    cloth.receiveShadow = true;
    cloth.frustumCulled = false;
    group.add(cloth);
    cloth.bind(skeleton);
    clothRest.push({ name: garment.name, position: form.position, index: form.index, skinIndex: form.skinIndex, skinWeight: form.skinWeight });
  }

  mark("clothes");
  yield "clothes";
  lap = performance.now();
  // ------------------------------------------------------------- feet in shoes
  if (shod) {
    // (The kept shoes' colour follows this figure's palette on a recolour, before they repaint.)
    if (shoeKit) repaints.push(() => Object.assign(shoeKit.color, outfit.palette.shoes));
    // The left shoe is made round the left foot; the right is its mirror image (the body is
    // symmetric), which halves the cost of the feet. Both are skinned to the body as its
    // clothes are, so a collar or a boot's shaft goes with the ankle and the shin.
    const materials = new Map<string, THREE.Material>();
    const material = (roughness: number, twoSided: boolean): THREE.Material => {
      const key = `${roughness}|${twoSided}`;
      let made = materials.get(key);
      if (!made) {
        made = clothMaterial("plain", roughness);
        if (twoSided) made.side = THREE.DoubleSide;
        owned.push(made);
        materials.set(key, made);
      }
      return made;
    };
    const place = (geometry: THREE.BufferGeometry, name: string, made: THREE.Material): void => {
      const shoe = new THREE.SkinnedMesh(geometry, made);
      shoe.name = name;
      shoe.castShadow = true;
      shoe.receiveShadow = true;
      shoe.frustumCulled = false;
      group.add(shoe);
      shoe.bind(skeleton);
    };
    for (const piece of footPieces) {
      const left = toGeometry(copySurface(piece.surface), (x, y, z, out) => piece.color(x, y, z, out), weigh);
      repaints.push(() => paintGeometry(left, (x, y, z, out) => piece.color(x, y, z, out)));
      const { positions, normals, indices } = piece.surface;
      const mirror = { positions: new Float32Array(positions), normals: new Float32Array(normals), indices: new Uint32Array(indices) };
      for (let i = 0; i < mirror.positions.length; i += 3) {
        mirror.positions[i] = -mirror.positions[i];
        mirror.normals[i] = -mirror.normals[i];
      }
      for (let t = 0; t < mirror.indices.length; t += 3) {
        mirror.indices[t + 1] = indices[t + 2];
        mirror.indices[t + 2] = indices[t + 1];
      }
      const mirrored = (x: number, y: number, z: number, out: THREE.Color) => piece.color(-x, y, z, out);
      const right = toGeometry(mirror, mirrored, weigh);
      repaints.push(() => paintGeometry(right, mirrored));
      owned.push(left, right);
      // (Both shoes share one material.)
      const made = material(piece.roughness, Boolean(piece.twoSided));
      place(left, piece.name, made);
      place(right, piece.name, made);
    }
  }

  // ------------------------------------------------------------- eyes, lashes, teeth: rigid on the head bone
  const headBone = bones[BONE.head];
  const balls: THREE.Group[] = [];
  const glints: THREE.Mesh[] = [];
  const lidShades: THREE.Mesh[] = [];
  const lashes: THREE.Mesh[] = [];
  const blinkDelta = moveDeltas("blink", asset, person.human.weights);
  for (let v = 0; v < person.gain.length; v++) for (let a = 0; a < 3; a++) blinkDelta[v * 3 + a] *= person.gain[v];
  person.eyes.centre.forEach((c, i) => {
    const { eye, ball, glint, shadow } = buildEye(look, person.eyes.radius, plan.marks.feminine, owned);
    lidShades.push(shadow);
    eye.position.set(c[0] - headAt[0], c[1] - headAt[1], c[2] - headAt[2]);
    eye.name = "eye";
    headBone.add(eye);
    balls.push(ball);
    glints.push(glint);
    const strip = buildLashes(look, person, i === 0 ? 1 : -1, headAt, blinkDelta, owned);
    if (strip) {
      headBone.add(strip);
      lashes.push(strip);
    }
  });
  // Upper teeth, seen when the jaw drops.
  const teethAt = jointOf(human, "teethUpper"), teethFront = jointOf(human, "teethUpperFront");
  const arch = Math.max(0.012, teethFront[2] - teethAt[2]) * 1.0;
  // The row wraps only as far round as the mouth is wide, so its ends never show past the corners.
  let cornerHalf = 0;
  for (const v of asset.landmarks.mouthCorners) cornerHalf = Math.max(cornerHalf, Math.abs(P[v * 3] - teethAt[0]));
  const wrap = Math.min(0.95, Math.asin(Math.min(1, (cornerHalf * 0.8) / arch)));
  const teethGeometry = new THREE.CylinderGeometry(arch, arch, 0.011, 24, 1, true, -wrap, 2 * wrap);
  // Painted: a pink gum along the top, each tooth a soft ivory shape with a shaded gap either side,
  // and the row darkening toward the back of the mouth.
  const teethMap = paintTeeth(false);
  const lowerMap = paintTeeth(true);
  const teethMaterial = new THREE.MeshStandardMaterial({ color: "#ffffff", map: teethMap, roughness: 0.45, side: THREE.DoubleSide });
  const lowerMaterial = new THREE.MeshStandardMaterial({ color: "#ffffff", map: lowerMap, roughness: 0.5, side: THREE.DoubleSide });
  owned.push(teethGeometry, teethMaterial, lowerMaterial);
  if (teethMap) owned.push(teethMap);
  if (lowerMap) owned.push(lowerMap);
  const teeth = new THREE.Mesh(teethGeometry, teethMaterial);
  teeth.name = "teeth";
  // The lower row rides the jaw: it follows the lowest point of the lower lip as the jaw move opens.
  const lowerTeeth = new THREE.Mesh(teethGeometry, lowerMaterial);
  lowerTeeth.name = "teeth";
  lowerTeeth.scale.set(0.9, 0.8, 0.9);
  const tongueGeometry = new THREE.SphereGeometry(1, 16, 10);
  // (Matte and shaded: a glossier tongue caught the room's light as a pale lilac blob in an open mouth.)
  const tongueMaterial = new THREE.MeshStandardMaterial({ color: "#3a1418", roughness: 0.9, envMapIntensity: 0.15 });
  owned.push(tongueGeometry, tongueMaterial);
  const tongue = new THREE.Mesh(tongueGeometry, tongueMaterial);
  tongue.name = "teeth";
  const jawAt = moveAt("jaw");
  {
    // Just behind the lips, their edges a little below the line between them.
    const lips = asset.landmarks.lipLoop;
    let seam = 0, front = -Infinity;
    for (const v of lips) {
      seam += P[v * 3 + 1];
      front = Math.max(front, P[v * 3 + 2]);
    }
    seam /= lips.length;
    // (A masculine mouth rests more shut, its upper lip lower over the teeth: they sit lower to show.)
    teeth.position.set(teethAt[0] - headAt[0], seam - (plan.marks.feminine ? 0.0012 : 0.0032) - headAt[1], Math.min(teethFront[2] + 0.008, front - 0.001) - arch - headAt[2]);
    // The lower row starts just under the upper, a little further back, and moves with the chin of the lower lip.
    let low = lips[0];
    for (const v of lips) if (P[v * 3 + 1] < P[low * 3 + 1]) low = v;
    const jawMove = moveDeltas("jaw", asset);
    const g = person.gain[low];
    const drop = new THREE.Vector3(jawMove[low * 3] * g, jawMove[low * 3 + 1] * g, jawMove[low * 3 + 2] * g);
    // (Back behind the lower lip, so the lip covers the lower gum however far the jaw opens.)
    const rest = teeth.position.clone().add(new THREE.Vector3(0, -0.0165, -0.0075));
    // Pursed lips round an "oh" over the teeth: the upper row goes back and up into the dark of the
    // mouth with the pucker, so the opening reads as a dark oval, not a strip of teeth.
    const upperRest = teeth.position.clone();
    const puckerAt = moveAt("pucker");
    teeth.onBeforeRender = () => {
      teeth.position.copy(upperRest).add(new THREE.Vector3(0, 0.0025, -0.007).multiplyScalar(Math.min(1, influences[puckerAt] ?? 0)));
      // (The renderer has already taken the world matrix this frame; bring it up to date, or the
      // move shows one frame late, and never in a single still.)
      teeth.updateMatrixWorld();
    };
    lowerTeeth.position.copy(rest);
    lowerTeeth.onBeforeRender = () => {
      lowerTeeth.position.copy(rest).addScaledVector(drop, influences[jawAt] ?? 0).add(new THREE.Vector3(0, -0.001, -0.006).multiplyScalar(Math.min(1, influences[puckerAt] ?? 0)));
      lowerTeeth.updateMatrixWorld();
    };
    // The tongue: a dark, soft mass lying in the floor of the mouth behind the lower teeth.
    const tongueRest = rest.clone().add(new THREE.Vector3(0, 0.0015, -0.002));
    tongue.position.copy(tongueRest);
    tongue.scale.set(arch * 0.6, 0.0045, arch * 0.8);
    tongue.onBeforeRender = () => {
      tongue.position.copy(tongueRest).addScaledVector(drop, (influences[jawAt] ?? 0) * 0.8).add(new THREE.Vector3(0, -0.001, -0.006).multiplyScalar(Math.min(1, influences[puckerAt] ?? 0)));
      tongue.updateMatrixWorld();
    };
  }
  // (Behind pursed lips the teeth and tongue are out of sight: an "oh" is a dark oval, and their rims
  // showed in it as a strip.)
  const pursed = () => (influences[moveAt("pucker")] ?? 0) > 0.6;
  Object.defineProperty(teeth, "visible", { get: () => (influences[jawAt] ?? 0) > 0.06 && !pursed(), set: () => {} });
  Object.defineProperty(lowerTeeth, "visible", { get: () => (influences[jawAt] ?? 0) > 0.2 && !pursed(), set: () => {} });
  Object.defineProperty(tongue, "visible", { get: () => (influences[jawAt] ?? 0) > 0.15 && !pursed(), set: () => {} });
  headBone.add(teeth, lowerTeeth, tongue);
  // ------------------------------------------------------------- jewellery and piercings (wear/)
  // Whether the hair, as it falls at rest, passes within a few millimetres of a point (body frame),
  // for what goes under the hair (the glasses' arms): the hair's meshes (the cap, the locks, the
  // fringe) binned into 3 mm cells round the head, made the first time it is asked.
  const HAIR_CELL = 0.003;
  let hairCells: Set<number> | null = null;
  const cellKey = (x: number, y: number, z: number): number =>
    ((Math.floor(x / HAIR_CELL) + 256) * 512 + (Math.floor((y - headAt[1]) / HAIR_CELL) + 256)) * 512 + (Math.floor((z - headAt[2]) / HAIR_CELL) + 256);
  const hairInside = hair.meshes.length
    ? (x: number, y: number, z: number): boolean => {
        if (!hairCells) {
          hairCells = new Set();
          const p = new THREE.Vector3();
          for (const mesh of hair.meshes) {
            mesh.updateMatrix();
            const position = mesh.geometry.getAttribute("position");
            for (let i = 0; i < position.count; i++) {
              p.fromBufferAttribute(position, i).applyMatrix4(mesh.matrix);
              const [bx, by, bz] = space.toBody(p.x, p.y, p.z);
              if (Math.abs(by - headAt[1]) > 0.2) continue;
              // (A cell either way up and across too: a lock's vertices lie a few millimetres apart.)
              for (const dy of [-HAIR_CELL, 0, HAIR_CELL]) for (const dz of [-HAIR_CELL, 0, HAIR_CELL]) hairCells.add(cellKey(bx, by + dy, bz + dz));
            }
          }
        }
        return hairCells.has(cellKey(x, y, z));
      }
    : undefined;
  const skinRest = {
    position: (geometry.getAttribute("position").array as Float32Array).slice(),
    skinIndex: geometry.getAttribute("skinIndex").array as ArrayLike<number>,
    skinWeight: geometry.getAttribute("skinWeight").array as ArrayLike<number>,
  };
  const skinOn: WearContext["skin"] = { skeleton, bindMatrix: body.bindMatrix.clone(), group, pieces: [skinRest, ...clothRest] };
  const wearOn: WearContext = { person, plan, bones, solids, cloth: clothRest, skin: skinOn, influences: () => influences, hairInside, hairLies: look.hair === "bob" || look.hair === "long" || look.hair === "waves" || look.hair === "curls", buckles: outfit.buckles };
  group.userData.wear = wearOn;
  let worn = buildWear(look, wearOn);

  // Seated, the seat of the body and of the clothes over it is pressed flat (made the first time).
  let presses: { geometry: THREE.BufferGeometry; verts: Uint32Array; lift: Float32Array }[] | null = null;
  const pressSeat = (sign: number): void => {
    presses ??= [body.geometry, ...pressable].map((g) => ({ geometry: g, ...seatPress(g, plan, g === body.geometry ? 0 : 0.006) }));
    for (const { geometry: g, verts, lift } of presses) {
      if (!verts.length) continue;
      const position = g.getAttribute("position") as THREE.BufferAttribute;
      const array = position.array as Float32Array;
      for (let k = 0; k < verts.length; k++) array[verts[k] * 3 + 1] += sign * lift[k];
      position.needsUpdate = true;
    }
  };

  const blinkAt = moveAt("blink");
  mark("feet, jewellery, eyes");
  for (const key of Object.keys(lastBuild)) delete lastBuild[key];
  // (`wall`: from the first step to the last, waits and other work between steps included.)
  Object.assign(lastBuild, stages, { total: Math.round(spent), wall: Math.round(performance.now() - started) });
  return {
    group,
    bones,
    plan,
    blink: (amount) => {
      const k = Math.min(1, Math.max(0, amount));
      influences[blinkAt] = k;
      const lidPaint = (body.material as THREE.Material).userData.lidBlink as THREE.IUniform | undefined;
      if (lidPaint) lidPaint.value = k;
      for (const strip of lashes) strip.morphTargetInfluences![0] = k;
      // The catch-light is on the wet ball: a shut lid hides it.
      for (const glint of glints) glint.visible = k < 0.6;
      // So is the lid's shadow on the ball: it stands a little off the ball, and a closed lid that
      // comes down closer than that showed it through as a dark almond of eyeshadow.
      for (const shade of lidShades) {
        (shade.material as THREE.MeshBasicMaterial).opacity = 1 - Math.min(1, k / 0.7);
        shade.visible = k < 0.7;
      }
    },
    gaze: (across, up) => {
      for (const ball of balls) ball.rotation.set(-up, across, 0);
    },
    swing,
    settle: () => {
      // How far each hinge is bent: the angle its lower bone has turned from its rest direction
      // (a turn about the bone's own length, as the forearm's, does not count).
      CORRECTIVES.forEach((fix, k) => {
        _bent.set(fixRest[k][0], fixRest[k][1], fixRest[k][2]).applyQuaternion(bones[fix.lower].quaternion);
        const r = fixRest[k];
        // (A shoulder or a hip only by the way it goes: a hanging arm or a leg swung back is not helped by it.)
        const angle =
          fix.drive === "raise" ? Math.asin(Math.min(1, Math.max(-1, _bent.y))) - Math.asin(Math.min(1, Math.max(-1, r[1])))
          : fix.drive === "forward" ? Math.asin(Math.min(1, Math.max(-1, _bent.z))) - Math.asin(Math.min(1, Math.max(-1, r[2])))
          : Math.acos(Math.min(1, Math.max(-1, _bent.x * r[0] + _bent.y * r[1] + _bent.z * r[2])));
        const t = Math.min(1, Math.max(0, (angle - 0.25) / 1.3));
        influences[fixAt + k] = t * t * (3 - 2 * t);
        for (const cloth of fixed) cloth.morphTargetInfluences![k] = influences[fixAt + k];
      });
      const left = bones[BONE.legL].rotation.x, right = bones[BONE.legR].rotation.x;
      // Seated (both thighs well forward), skirts ride the thighs and the shader leaves them be.
      // Lying down (the figure turned well off upright), they fall onto the legs.
      const sitting = Math.max(left, right) < -0.9;
      group.getWorldQuaternion(_lieQ);
      const lying = _lieUp.set(0, 1, 0).applyQuaternion(_lieQ).y < 0.5;
      for (const legs of hems) {
        // The front goes with the leg further forward, the back with the one further back.
        legs.x = sitting || lying ? 0 : Math.min(left, right, 0);
        legs.y = sitting || lying ? 0 : Math.max(left, right);
      }
      const state = lying ? "lie" : sitting ? "sit" : "stand";
      if (state !== seated) {
        if (seated === "sit") pressSeat(-1);
        seated = state;
        for (const lap of laps) {
          const shape = lap[state];
          for (const name of ["position", "normal", "skinIndex", "skinWeight"] as const) {
            const attribute = lap.geometry.getAttribute(name) as THREE.BufferAttribute;
            (attribute.array as Float32Array).set(shape[name]);
            attribute.needsUpdate = true;
          }
          const index = lap.geometry.getIndex()!;
          (index.array as Uint32Array).set(shape.index);
          index.needsUpdate = true;
          if (lap.rows && lap.hem !== undefined) lap.rows[0] = state === "stand" ? lap.hem : -99;
        }
        if (state === "sit") pressSeat(1);
      }
      // Hanging jewellery swings on by the time the pendulums were stepped since the last settle.
      worn.hang(wearTime);
      wearTime = 0;
    },
    express: (move, amount) => {
      influences[moveAt(move)] = move === "jaw" ? Math.max(0, amount - JAW_REST) : amount;
    },
    hands: (left, right) => {
      const want = [left, right];
      let changed = false;
      for (const k of [0, 1]) {
        if (handNow[k] === want[k]) continue;
        const side = k ? "R" : "L";
        const shift = (shape: HandShape, sign: number) => {
          if (shape === "relaxed") return;
          const key = shape + side;
          let morph = handMorphs.get(key);
          if (!morph) handMorphs.set(key, (morph = handMorph(human, shape, side)));
          const pos = geometry.getAttribute("position").array as Float32Array, nrm = geometry.getAttribute("normal").array as Float32Array;
          const { verts, position, normal } = morph;
          for (let i = 0; i < verts.length; i++) {
            const r = verts[i] * 3;
            for (let c = 0; c < 3; c++) {
              pos[r + c] += sign * position[i * 3 + c];
              nrm[r + c] += sign * normal[i * 3 + c];
            }
          }
        };
        shift(handNow[k], -1);
        shift(want[k], 1);
        handNow[k] = want[k];
        changed = true;
      }
      if (changed) {
        geometry.getAttribute("position").needsUpdate = true;
        geometry.getAttribute("normal").needsUpdate = true;
      }
    },
    recolor: (input) => {
      const next = renderLookOf(input);
      for (const key of RENDER_KEYS) if (built[key] !== next[key] && !CLOTH_COLOURS.has(key)) return false;
      // (A print is drawn in the accent colour by the cloth material: rebuild for that.)
      if (built.topAccent !== next.topAccent && look.print !== "none") return false;
      const fresh = paletteOf(next);
      for (const key of ["top", "accent", "bottom", "shoes"] as const) Object.assign(outfit.palette[key], fresh[key]);
      for (const repaint of repaints) repaint();
      Object.assign(built, next);
      return true;
    },
    dress: (input) => {
      const next = renderLookOf(input);
      // The hair is shaped around the earrings (locks.ts): a change there rebuilds the hair too.
      if (built.earrings !== next.earrings) return false;
      let changed = false;
      for (const key of RENDER_KEYS) {
        if (built[key] === next[key]) continue;
        if (!JEWEL.has(key)) return false;
        changed = true;
      }
      if (!changed) return true;
      worn.dispose();
      worn = buildWear(next, wearOn);
      Object.assign(built, next);
      return true;
    },
    dispose: () => {
      worn.dispose();
      for (const item of owned) item.dispose();
    },
  };
}
