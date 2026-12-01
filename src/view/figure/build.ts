import * as THREE from "three";
import type { Appearance } from "../../sim/appearance";
import { BONE, HIP_REST_DROP, type BodyPlan } from "./body";
import { buildField, dropCrumbs, mapField, meshField, occlusion, sample, type Field, type Surface } from "./field";
import { clothMaterial, hairMaterial, metalMaterial, pearlMaterial, skinMaterial, skinTone, type ClothDetail, type Scalp, type Sway, type Weave } from "./materials";
import { Swing, makeChain } from "./swing";
import { faceUv, paintFace, paintIris, paintLashes, paintTeeth } from "./facepaint";
import { buildFoot, type FootPiece } from "./foot";
import { HAIR_CELL, combDepth, hairline, planHair, strandRidge } from "./hair";
import { meshLocks, planLocks, stampMantle, type Obstacle } from "./locks";
import { buildOutfit, paletteOf, shoeLift, type Weigh } from "./outfit";
import { HUMAN_MOVES, handMorph, humanBones, humanGeometry, jointOf, moveDeltas, type HandMorph, type HandShape, type HumanMove } from "./human";
import { bodyField, footMesh, shapePerson, skinWeigher, smoothField, type Person } from "./person";
import { fitHeadSpace, headField, planHeadFor, type HeadPlan, type HeadSpace } from "./headplan";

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
  /** Pendulums for the hair and for a skirt's hem, or null where there is nothing to swing. */
  swing: { hair: Swing | null; cloth: Swing | null; headScale: number };
  /**
   * Take a new look by repainting the clothes and shoes in place, when only their colours
   * changed. Returns false (and changes nothing) when the look needs a rebuild.
   */
  recolor: (look: Appearance) => boolean;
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
): THREE.BufferGeometry {
  const geometry = new THREE.BufferGeometry();
  const count = surface.positions.length / 3;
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
 * A skirt's seated shape, in rest space: below the crotch the cloth is wrapped round the thighs
 * (a few millimetres off the skin, closer at the hem), with a web across between them that sags
 * toward the knees; the hem's underside outside that web is dropped. Skinned to the legs, it
 * then lies on the lap instead of standing out from it as a drum.
 */
const _lieQ = new THREE.Quaternion();
const _lieUp = new THREE.Vector3();

function lapShape(geometry: THREE.BufferGeometry, plan: BodyPlan, field: Field): { position: Float32Array; normal: Float32Array; index: Uint32Array } {
  const P = geometry.getAttribute("position").array as Float32Array;
  const N = geometry.getAttribute("normal").array as Float32Array;
  const I = geometry.getIndex()!.array as ArrayLike<number>;
  const count = P.length / 3;
  const m = plan.marks;
  const hip = plan.joints[BONE.legL], knee = plan.joints[BONE.shinL];
  const yTop = hip[1] + 0.03;
  let hemY = Infinity;
  for (let i = 0; i < count; i++) hemY = Math.min(hemY, P[i * 3 + 1]);
  // The leg's axis (left side; the right is its mirror) at a height.
  const axis = (y: number): [number, number] => {
    const t = Math.min(1, Math.max(0, (hip[1] - y) / (hip[1] - knee[1])));
    return [hip[0] + (knee[0] - hip[0]) * t, hip[2] + (knee[2] - hip[2]) * t];
  };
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
  for (let i = 0; i < count; i++) if (P[i * 3 + 1] < hemY + 0.03 && N[i * 3 + 1] > -0.55) depth = Math.max(depth, Math.abs(P[i * 3 + 2] - axis(P[i * 3 + 1])[1]));
  for (let i = 0; i < count; i++) {
    const x = P[i * 3], y = P[i * 3 + 1], z = P[i * 3 + 2];
    const w = Math.min(1, Math.max(0, (yTop - y) / (yTop - m.crotchY)));
    if (w <= 0) continue;
    const ax = Math.abs(x);
    const [cx, cz] = axis(y);
    const off = 0.0075 + 0.007 * Math.min(1, Math.max(0, (y - hemY) / Math.max(0.01, yTop - hemY)));
    const under = N[i * 3 + 1] < -0.55 && y < hemY + 0.03;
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
  // (Same length as the standing index, so it can be copied into the same buffer: dropped triangles collapse to a point.)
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
    const off = 0.0075 + 0.005 * Math.min(1, Math.max(0, (y - hemY) / Math.max(0.01, yTop - hemY)));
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
  for (let i = 0; i < count; i++) {
    color(positions[i * 3], positions[i * 3 + 1], positions[i * 3 + 2], tint);
    if (shade && shuts) tint.lerp(shade.into, shuts[i] * shade.depth);
    colors[i * 3] = tint.r;
    colors[i * 3 + 1] = tint.g;
    colors[i * 3 + 2] = tint.b;
  }
  attribute.needsUpdate = true;
}

/** Look keys a figure can take by repainting its cloth, without being built again. */
const CLOTH_COLOURS = ["top", "topAccent", "bottom", "shoes"] as const;

type Disposable = { dispose: () => void };

/**
 * One eye, riding the head bone: the white, the iris set a little into it, a
 * clear cornea over the iris, a soft shade under the upper lid, and a catch-light.
 * The ball turns to look about; the lids are the skin's own (they close by the blink morph).
 */
function buildEye(look: Appearance, r: number, feminine: boolean, owned: Disposable[]): { eye: THREE.Group; ball: THREE.Group; glint: THREE.Mesh } {
  const eye = new THREE.Group();
  const ball = new THREE.Group();
  eye.add(ball);
  // A large iris, in the house style: it fills most of the opening's height.
  const reach = feminine ? 0.6 : 0.55;
  const whiteGeometry = new THREE.SphereGeometry(r, 40, 24, 0, Math.PI * 2, reach - 0.01, Math.PI - reach + 0.01);
  whiteGeometry.rotateX(Math.PI / 2);
  const at = whiteGeometry.getAttribute("position");
  const tones = new Float32Array(at.count * 3);
  const clear = new THREE.Color("#f1ece6"), corner = new THREE.Color("#dcb3ac"), rim = new THREE.Color("#b9aeb0"), tone = new THREE.Color();
  // On the deepest skin a pure white glares as two bright ovals: there the white is a little
  // deeper and warmer, as it is in life, and so is its catch-light.
  const deepSkin = Math.min(1, Math.max(0, (0.45 - new THREE.Color(look.skin).getHSL({ h: 0, s: 0, l: 0 }).l) / 0.25));
  for (const c of [clear, corner, rim]) c.multiplyScalar(1 - 0.17 * deepSkin).lerp(new THREE.Color("#c9b08e"), 0.14 * deepSkin);
  for (let i = 0; i < at.count; i++) {
    const out = Math.abs(at.getX(i)) / r, front = at.getZ(i) / r;
    tone.copy(clear).lerp(corner, Math.max(0, out - 0.5) * 1.1).lerp(rim, Math.max(0, 0.75 - front) * 0.5);
    tones.set([tone.r, tone.g, tone.b], i * 3);
  }
  whiteGeometry.setAttribute("color", new THREE.BufferAttribute(tones, 3));
  const white = new THREE.Mesh(whiteGeometry, new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.3, emissive: "#efe8e2", emissiveIntensity: 0.06 * (1 - 0.7 * deepSkin) }));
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
      const fromLid = Math.min(1, Math.max(0, (up + 0.05) / 0.45));
      const alpha = Math.min(0.8, fromLid * fromLid * 0.6 + Math.max(0, out - 0.6) * 0.5);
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
  return { eye, ball, glint };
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
  const length = fem ? 0.0066 + 0.0012 * look.liner : 0.0011;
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
    out.x += side * ((u - 0.45) * 0.05 + (fem ? 0.15 * Math.max(0, u - 0.6) ** 2 : 0));
    out.normalize();
    const end = Math.min(1, Math.max(0, (u - 0.82) / 0.18));
    const grow = (0.3 + 0.7 * Math.sin(Math.min(1, u * 1.05) * Math.PI * 0.62)) * length * (1 - (fem ? 0.25 : 0.45) * end * end);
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
  const material = new THREE.MeshBasicMaterial({ map, color: fem ? "#404040" : "#9a9086", opacity: fem ? 1 : 0.7, transparent: true, alphaTest: 0.04, side: THREE.DoubleSide, depthWrite: false });
  owned.push(geometry, map, material);
  const lashes = new THREE.Mesh(geometry, material);
  lashes.renderOrder = 3;
  lashes.name = "lashes";
  lashes.updateMorphTargets();
  return lashes;
}

/** The hair, in head space: the layer over the scalp and the locks over it, and their pendulums. */
type HairBuild = { meshes: THREE.Mesh[]; field: Field | null; scalp?: Scalp; swing: Swing | null; bends: { bend: THREE.Vector3; mid: THREE.Vector3; tip: THREE.Vector3 }[] };

function buildHair(look: Appearance, headPlan: HeadPlan, skin: THREE.Color, obstacle: Obstacle, skullDist: Obstacle, owned: Disposable[]): HairBuild {
  const dark = new THREE.Color(0, 0, 0);
  const hairPlan = planHair(look, headPlan);
  if (!hairPlan) return { meshes: [], field: null, swing: null, bends: [] };
  const meshes: THREE.Mesh[] = [];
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
  const tone = new THREE.Color(look.hairColor);
  {
    // Very dark hair is never quite black, so its form shades.
    const lum = tone.r * 0.3 + tone.g * 0.59 + tone.b * 0.11;
    if (lum < 0.012) tone.lerp(new THREE.Color(0.012, 0.0105, 0.0105), 1 - lum / 0.012);
  }
  const lum = tone.getHSL({ h: 0, s: 0, l: 0 }).l;
  const buzz = look.hair === "buzz";
  const shortCut = buzz || look.hair === "crop" || look.hair === "sidepart";
  const tied = look.hair === "pony" || look.hair === "tie";
  const root = tone.clone().multiplyScalar(shortCut ? (buzz ? 0.2 : 1.12) - (buzz ? 0 : 0.15) * Math.min(1, Math.max(0, (lum - 0.1) / 0.4)) : (tied ? 1.45 : 2.1) - (tied ? 0.85 : 1.5) * Math.min(1, Math.max(0, (lum - 0.04) / 0.4)) - (tied ? 0 : 0.18 * Math.min(1, Math.max(0, (lum - 0.35) / 0.4))));
  // (Under fair hair that hangs from a part the scalp is drawn deeper still, so the part reads as a fine shadowed line, never a pale gap.)
  if (buzz) {
    // Stubble keeps the hair's own hue: darkened (the cut ends and the skin between them read
    // deeper than the hair), but no less saturated, so a red buzz reads red, not brown.
    const hsl = tone.getHSL({ h: 0, s: 0, l: 0 });
    root.setHSL(hsl.h, Math.min(1, hsl.s * 1.12), hsl.l * (0.62 - 0.12 * Math.min(1, Math.max(0, (hsl.l - 0.5) / 0.3))));
  }
  const scalp: Scalp = { color: root, cover: buzz ? 0.97 : 1, soft: buzz ? 0.008 : shortCut ? 0.0085 : tied ? 0.0055 : 0.008, reach: buzz ? 0.0065 : shortCut ? 0.002 : tied ? 0.0026 : 0.0032, glow: shortCut && !buzz ? 2.2 : 1 };

  const lockSet = planLocks(look, headPlan, obstacle, skullDist);
  if (lockSet && (look.hair === "long" || look.hair === "waves" || look.hair === "bob")) {
    stampMantle(field, lockSet, (p) => (p[2] < 0.012 || Math.abs(p[0]) > 0.085 || p[1] < -0.05));
  }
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
      if (short) out.copy(tone).multiplyScalar(1.02 + 0.06 * fair);
      else out.copy(scalp.color);
      if (look.hair === "curls") out.copy(tone).multiplyScalar(0.78);
      if (hangs && y > 0.12) out.copy(tone).multiplyScalar(0.62 - 0.22 * fair);
      else if (hangs && skullDist(x, y, z) > 0.006) out.copy(tone).multiplyScalar(0.7 - 0.12 * fair);
      if (look.hair === "sidepart" && y > 0.16 && z > -0.04) {
        const t = Math.max(0, 1 - Math.abs(x - hairPlan.part) / 0.0035);
        out.lerp(skin, 0.55 * t * t);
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
  const hairGeometry = toGeometry(meshField(field), capColor, undefined, { fields: [field], reach: 0.03, into: dark, depth: lockSet ? 0.3 : 0.75 });
  let lockGeometry: THREE.BufferGeometry | null = null;
  let lowest = hairPlan.min[1];
  if (lockSet) {
    const mesh = meshLocks(lockSet);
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
      const x = mesh.positions[i * 3], y = mesh.positions[i * 3 + 1], z = mesh.positions[i * 3 + 2];
      lowest = Math.min(lowest, y);
      tint.copy(tone).lerp(seed > 0.5 ? warm : under, Math.abs(seed - 0.5) * (0.06 + 0.3 * fair) * (short ? 0.4 : 1));
      const near = skullDist(x, y, z);
      const shut = (1 - Math.min(1, Math.max(0, near / 0.014))) * (hangs ? 0.35 : short ? 0.35 : 1);
      const along = mesh.strand[i * 4 + 1];
      if (!buzz) tint.lerp(under, fair * Math.min(1, 0.18 + 0.5 * Math.max(shut, 1 - layer) + 0.35 * Math.max(0, 1 - along / 0.25)));
      tint.multiplyScalar(buzz ? 0.95 + 0.15 * layer : (0.95 + 0.05 * layer) * (1 - (0.18 + 0.42 * fair) * shut) * (1 - 0.32 * fair));
      tint.multiplyScalar(1 - (hangs ? 0.2 : 0.42) * fair * (1 - layer));
      if (hangs) tint.multiplyScalar(0.92 + 0.08 * layer);
      // (A short cut's tufts are drawn up to the tone of the body under them, so none reads as a darker smudge on it.)
      if (short) tint.multiplyScalar(1.1);
      // (Fair hair varies from lock to lock, or it reads as one flat pale sheet.)
      // (And it is drawn a little deeper and more golden than its swatch: under daylight a pale
      // blonde otherwise washes out to cream, with no tone left to show its form.)
      if (fair > 0) tint.multiplyScalar(1 + fair * 0.16 * (seed - 0.5)).multiply(new THREE.Color(1 - 0.1 * fair, 1 - 0.16 * fair, 1 - 0.3 * fair));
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
        let e = d >= 0.017 ? 0 : (0.017 - d) / 0.013;
        // A short cut's tufts thin out low on the back and sides, where the short hair painted on
        // the scalp is the cut: their ends fade into it, never stopping on it as dark points.
        if (short) e = Math.max(e * 0.8, Math.min(1, Math.max(0, (0.148 - y) / 0.03)) * Math.min(1, Math.max(0, (0.02 - z) / 0.04)));
        edge[i] = e <= 0 ? 0 : Math.min(1, Math.max(1e-3, e));
      }
    }
    lockGeometry.setAttribute("hairEdge", new THREE.BufferAttribute(edge, 1));
    lockGeometry.setIndex(new THREE.BufferAttribute(mesh.indices, 1));
    lockGeometry.computeBoundingSphere();
  }
  // Eight locks round the head, each a chain of two weights, no two quite alike.
  const from = 0.105;
  const length = Math.max(0.05, from - lowest - 0.012);
  const keepOut = (dx: number, dz: number) => (offset: THREE.Vector3) => {
    const into = -(offset.x * dx + offset.z * dz);
    if (into > 0.008) offset.addScaledVector(new THREE.Vector3(dx, 0, dz), into - 0.008);
    offset.y = Math.max(-0.004, Math.min(length * 0.5, offset.y));
  };
  const around: [number, number][] = Array.from({ length: 8 }, (_, i) => [Math.sin((i * Math.PI) / 4), Math.cos((i * Math.PI) / 4)]);
  const chains = around.map(([dx, dz], i) =>
    makeChain(
      new THREE.Vector3(dx * 0.07, from, dz * 0.08 - 0.01),
      [new THREE.Vector3(dx * 0.08, from - length * 0.5, dz * 0.09 - 0.01), new THREE.Vector3(dx * 0.08, from - length, dz * 0.09 - 0.01)],
      keepOut(dx, dz),
      0.78 + 0.5 * Math.abs(Math.sin(i * 2.4 + 0.7)),
    ),
  );
  const swing = new Swing(chains);
  const bends = chains.map(() => new THREE.Vector3());
  const offsets = chains.flatMap((chain, i) => [bends[i], chain.offsets[1]]);
  const sway: Sway = { kind: "hair", offsets, from, length };
  const hair = new THREE.Mesh(hairGeometry, hairMaterial(sway, false, false, true, short && Boolean(lockSet)));
  // (As much light back out of it as the short hair painted on the scalp below, so where the body ends over the paint no edge shows.)
  if (short && lockSet) (hair.material as THREE.MeshPhysicalMaterial).emissive.copy(tone).multiplyScalar(0.52);
  else if (hangs && lockSet) (hair.material as THREE.MeshPhysicalMaterial).emissive.copy(tone).multiplyScalar(0.12).add(tone.clone().lerp(new THREE.Color("#fff4e0"), 0.25).multiplyScalar(0.05 * (1 - fair)));
  owned.push(hairGeometry, hair.material as THREE.Material);
  hair.name = "hair";
  hair.castShadow = true;
  hair.receiveShadow = !short;
  meshes.push(hair);
  if (lockGeometry) {
    const strands = new THREE.Mesh(lockGeometry, hairMaterial(sway, true, false, hangs));
    owned.push(lockGeometry, strands.material as THREE.Material);
    strands.name = "hair-locks";
    strands.castShadow = !short;
    strands.receiveShadow = !short;
    const glow = tone.clone().multiplyScalar(short ? 0.38 : 0.14 * (1 - 0.7 * fair));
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
  return { meshes, field, scalp, swing, bends: chains.map((chain, i) => ({ bend: bends[i], mid: chain.offsets[0], tip: chain.offsets[1] })) };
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

export function buildFigure(look: Appearance): Figure {
  const started = performance.now();
  // The look this figure shows now (a recolour moves it on).
  const built: Appearance = { ...look };
  let lap = started;
  for (const key of Object.keys(lastBuild)) delete lastBuild[key];
  const mark = (stage: string) => {
    const now = performance.now();
    lastBuild[stage] = Math.round(now - lap);
    lap = now;
  };
  const lift = shoeLift(look.shoeStyle);
  const person = shapePerson(look, lift);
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
  const swing: Figure["swing"] = { hair: null, cloth: null, headScale: 1 };
  const hems: THREE.Vector3[] = [];
  // Skirts seated: skinned to the body like the rest of the clothes (they follow the thighs onto the lap),
  // in place of hanging from the hips with the hem turned by the shader.
  type LapState = { position: Float32Array; normal: Float32Array; skinIndex: Float32Array | Uint16Array; skinWeight: Float32Array | Uint16Array; index: Uint32Array };
  const laps: { geometry: THREE.BufferGeometry; stand: LapState; sit: LapState; lie: LapState }[] = [];
  // Standing, seated, or lying down (asleep): which shape the skirts are in.
  let seated: "stand" | "sit" | "lie" = "stand";

  // ------------------------------------------------------------- the body's field, and clothes cut from it
  mark("shape");
  const field = bodyField(person, BODY_CELL);
  const weigh = skinWeigher(person);
  // Cloth bridges the body's small forms, so it is cut from a softened copy of the body.
  mark("body field");
  const outfit = buildOutfit(look, plan, smoothField(field, 3), weigh);

  // ------------------------------------------------------------- head space: the hair and the face painting
  mark("outfit");
  const space = fitHeadSpace(person);
  const skull = headField(person, space);
  const headPlan = planHeadFor(look, person, space, skull);
  const hs = (space.scale[0] + space.scale[1] + space.scale[2]) / 3;
  const headAt = jointOf(human, "head");
  const solids = [field, ...outfit.garments.filter((garment) => garment.name !== "shaft").map((garment) => garment.field)];
  {
    // Where a hand rests on the hip: the outside of the body or of the clothes over it.
    const y = plan.marks.waistY - HIP_REST_DROP;
    let x = plan.marks.hipHalf + 0.08;
    const inside = () => solids.some((s) => y > s.oy + s.cell && y < s.oy + (s.ny - 2) * s.cell && x > s.ox && x < s.ox + (s.nx - 1) * s.cell && sample(s, x, y, -0.005) < 0);
    while (x > 0.02 && !inside()) x -= 0.002;
    plan.marks.hipReach = x;
  }
  const obstacle: Obstacle = (x, y, z) => {
    const [bx, by, bz] = space.toBody(x, y, z);
    let d = 1;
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
  mark("head space");
  const hair = buildHair(look, headPlan, skin, obstacle, skullDist, owned);
  const headSpaceGroup = new THREE.Group();
  headSpaceGroup.name = "head-shape";
  headSpaceGroup.position.set(space.origin[0] - headAt[0], space.origin[1] - headAt[1], space.origin[2] - headAt[2]);
  headSpaceGroup.scale.set(space.scale[0], space.scale[1], space.scale[2]);
  for (const mesh of hair.meshes) headSpaceGroup.add(mesh);
  bones[BONE.head].add(headSpaceGroup);
  if (hair.swing) {
    swing.hair = hair.swing;
    swing.headScale = hs;
  }

  // ------------------------------------------------------------- the skin
  mark("hair");
  const geometry = humanGeometry(human, person.gain);
  owned.push(geometry);
  const n = asset.remap.length;
  const P = human.positions, N = human.normals;
  const regions = asset.header.regions;
  const regionOf = (r: number) => regions[asset.region[r]];
  // Skin well under cloth, and feet in shoes, are not drawn.
  const covered = new Uint8Array(asset.header.welded);
  const shod = look.shoeStyle !== "barefoot";
  // Closed shoes hide the foot; heels and flats show the person's own foot in them.
  const enclosed = look.shoeStyle === "sneakers" || look.shoeStyle === "boots";
  const ankleTop = plan.marks.ankle[1] + 0.03;
  // (Cut round the left foot; the right is its mirror.)
  const footPieces = shod ? buildFoot(look, plan, 1, footMesh(person, 1), outfit.palette.shoes) : [];
  // In heels and flats, the foot's skin inside the shoe is not drawn, so it never shows through the shoe's edge.
  const inShoe = (x: number, y: number, z: number): boolean =>
    !enclosed && y < ankleTop + 0.03 && footPieces.some(({ field: f }) => {
      const ax = Math.abs(x);
      const within = ax > f.ox && y > f.oy && z > f.oz && ax < f.ox + (f.nx - 1) * f.cell && y < f.oy + (f.ny - 1) * f.cell && z < f.oz + (f.nz - 1) * f.cell;
      return within && sample(f, ax, y, z) < 0.0015;
    });
  for (let v = 0; v < covered.length; v++) {
    const x = P[v * 3], y = P[v * 3 + 1], z = P[v * 3 + 2];
    covered[v] = outfit.covered(x, y, z) || (enclosed && y < ankleTop) || inShoe(x, y, z) ? 1 : 0;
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
  const mouthShut = new Float32Array(n);
  // How far a blink moves each welded vertex (the lid), for the face painting.
  const lidMove = moveDeltas("blink", asset, human.weights);
  const scalpLine = new Float32Array(n).fill(-0.03);
  const line = hair.scalp ? hairline(look.hair, headPlan.feminine) : null;
  const tint = new THREE.Color();
  // (A masculine mouth wears no lip colour: its inner lip is the skin's own deeper rose.)
  const lipInside = headPlan.feminine ? new THREE.Color(look.lipColor).lerp(skin, 0.5).multiplyScalar(0.8) : skin.clone().multiply(new THREE.Color(0.74, 0.54, 0.58));
  const lipFront = headPlan.feminine ? new THREE.Color(look.lipColor).lerp(skin, 0.45).multiplyScalar(0.85) : skin.clone().multiply(new THREE.Color(0.72, 0.5, 0.55));
  const o = headPlan.opening, e = headPlan.eye;
  const sn = Math.sin(e.tilt);
  const s = space.scale;
  for (let r = 0; r < n; r++) {
    const v = asset.remap[r];
    const x = P[v * 3], y = P[v * 3 + 1], z = P[v * 3 + 2];
    const [hx, hy, hz] = space.toHead(x, y, z);
    headRest.set([hx, hy, hz], r * 3);
    const region = regionOf(r);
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
    } else shut = occlusion(field, x, y, z, N[v * 3], N[v * 3 + 1], N[v * 3 + 2], 0.05);
    tint.lerp(skinDeep, shut * 0.85);
    // The inner walls of the lids, behind the eyes, lie in shade.
    if (region === "socketL" || region === "socketR") tint.multiplyScalar(0.55);
    // The lips' own inner faces, tucked behind the line between them at rest, and the inside of
    // the mouth turn dark with depth, so an open mouth reads as a dark opening, not as skin.
    const innerLip = onHead && region === "head" && Math.abs(hx) < headPlan.mouth.half * 0.95 && Math.abs(hy - headPlan.mouth.y) < 0.006 && Math.abs(ny) > 0.4;
    // (Not in the corners: there the lips' inner faces show at rest, and dark they read as ticks.)
    const cornerOut = Math.min(1, Math.max(0, (Math.abs(hx) / headPlan.mouth.half - 0.72) / 0.22));
    const deep = region === "mouth" || innerLip ? Math.min(1, Math.max(0, (headPlan.mouth.z - hz - 0.003) / 0.005)) : 0;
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
      let turned = Math.min(1, Math.max(0, (nz - 0.1) / 0.32));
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
      // That skin, bare of paint, would close over the eye as a band paler than the painted lid
      // round it; it carries the lid's own soft warm shade in its colour instead (hidden while open).
      if (lidFade > 0) {
        const k = lidFade * (headPlan.feminine ? 0.85 : 0.7);
        colors[r * 3] *= 1 - k * 0.12;
        colors[r * 3 + 1] *= 1 - k * 0.2;
        colors[r * 3 + 2] *= 1 - k * 0.21;
      }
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
      let mask = Math.min(1, Math.max(0, (hz - 0.014) / 0.02)) * turned * turned * (3 - 2 * turned) * (1 - lidFade);
      mask *= Math.min(1, Math.max(0, (hy - headPlan.chinY + 0.004) / 0.01));
      paintMask[r] = mask;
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
  geometry.setAttribute("mouthShut", new THREE.BufferAttribute(mouthShut, 1));
  if (hair.scalp) geometry.setAttribute("scalpLine", new THREE.BufferAttribute(scalpLine, 1));
  const painted = paintFace(look, headPlan, lidEdgeOf(person, space, headPlan), lidEdgeOf(person, space, headPlan, true));
  let faceMap: THREE.CanvasTexture | null = null;
  if (painted) {
    faceMap = new THREE.CanvasTexture(painted);
    faceMap.colorSpace = THREE.NoColorSpace;
    faceMap.anisotropy = 8;
    owned.push(faceMap);
  }
  const material = skinMaterial(look.freckles, faceMap, hair.scalp, true);
  owned.push(material);
  const body = new THREE.SkinnedMesh(geometry, material);
  body.name = "body";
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
  // ------------------------------------------------------------- clothes
  const repaints: (() => void)[] = [];
  for (const garment of outfit.garments) {
    // (Legs: the inner thighs shade each other at rest, which reads as a stain once the legs part.)
    const legged = garment.name === "jeans" || garment.name === "trousers" || garment.name === "shorts" || garment.name === "leggings";
    const clothShade: Shade = { fields: [garment.field], reach: legged ? 0.03 : 0.05, into: dark, depth: legged ? 0.35 : 0.6 };
    const clothGeometry = toGeometry(dropCrumbs(garment.surface), (x, y, z, out) => garment.color(x, y, z, out), garment.weights ?? weigh, clothShade);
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
      const lap = lapShape(clothGeometry, plan, field);
      const [sitIndex, sitWeight] = skinAttributes(lap.position, weigh);
      const lain = lieShape(clothGeometry, plan, field);
      const [lieIndex, lieWeight] = skinAttributes(lain.position, weigh);
      const now = (name: string) => clothGeometry.getAttribute(name).array as Float32Array | Uint16Array;
      const keep = (name: string) => now(name).slice();
      clothGeometry.userData.paintAt = keep("position");
      clothGeometry.userData.paintNormals = keep("normal");
      laps.push({
        geometry: clothGeometry,
        stand: { position: keep("position") as Float32Array, normal: keep("normal") as Float32Array, skinIndex: keep("skinIndex"), skinWeight: keep("skinWeight"), index: (clothGeometry.getIndex()!.array as Uint32Array).slice() },
        sit: { position: lap.position, normal: lap.normal, skinIndex: sitIndex.array as Uint16Array, skinWeight: sitWeight.array as Float32Array, index: lap.index },
        lie: { position: lain.position, normal: lain.normal, skinIndex: lieIndex.array as Uint16Array, skinWeight: lieWeight.array as Float32Array, index: lain.index },
      });
    }
    const cloth = new THREE.SkinnedMesh(clothGeometry, clothMaterial(WEAVES[garment.name] ?? "plain", garment.roughness, detail, hemSway));
    owned.push(clothGeometry, cloth.material as THREE.Material);
    cloth.name = garment.name;
    if (garment.twoSided) (cloth.material as THREE.Material).side = THREE.DoubleSide;
    cloth.castShadow = true;
    cloth.receiveShadow = true;
    cloth.frustumCulled = false;
    group.add(cloth);
    cloth.bind(skeleton);
  }

  mark("clothes");
  // ------------------------------------------------------------- feet in shoes
  if (shod) {
    // The left shoe is cut round the left foot; the right is its mirror image (the body is
    // symmetric), which halves the cost of the feet.
    const material = (roughness: number, band?: FootPiece["band"]): THREE.Material => {
      // (A sole band's colour is a live view of the shoe's: the material's copy follows a recolour.)
      const color = band && new THREE.Color(band.color.r, band.color.g, band.color.b);
      if (band && color) repaints.push(() => color.setRGB(band.color.r, band.color.g, band.color.b));
      const made = clothMaterial("plain", roughness, band && color ? { band: { lo: band.lo, hi: band.hi, skip: 0, color } } : undefined);
      owned.push(made);
      return made;
    };
    const place = (geometry: THREE.BufferGeometry, name: string, made: THREE.Material, bone: number): void => {
      const joint = plan.joints[bone];
      const foot = new THREE.Mesh(geometry, made);
      foot.name = name;
      foot.position.set(-joint[0], -joint[1], -joint[2]);
      foot.castShadow = true;
      foot.receiveShadow = true;
      bones[bone].add(foot);
    };
    for (const piece of footPieces) {
      const shoeShade: Shade = { fields: [piece.field], reach: 0.014, into: dark, depth: 0.6 };
      const left = toGeometry(piece.surface, (x, y, z, out) => piece.color(x, y, z, out), undefined, shoeShade);
      repaints.push(() => paintGeometry(left, (x, y, z, out) => piece.color(x, y, z, out), shoeShade));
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
      const right = toGeometry(mirror, mirrored, undefined);
      // (The crease shade is the left's, vertex for vertex.)
      right.userData.shut = left.userData.shut;
      paintGeometry(right, mirrored, shoeShade);
      repaints.push(() => paintGeometry(right, mirrored, shoeShade));
      owned.push(left, right);
      // (Both shoes share one material.)
      const made = material(piece.roughness, piece.band);
      place(left, piece.name, made, BONE.footL);
      place(right, piece.name, made, BONE.footR);
    }
  }

  // ------------------------------------------------------------- jewellery
  if (look.necklace !== "none") {
    const chest = plan.joints[BONE.chest];
    const layers = solids;
    const front = (x: number, y: number): number => {
      let z = 0.3;
      const inside = (): boolean => layers.some((layer) => y > layer.oy + layer.cell && y < layer.oy + (layer.ny - 2) * layer.cell && sample(layer, x, y, z) < 0);
      while (z > -0.05 && !inside()) z -= 0.002;
      return z;
    };
    const drop = look.necklace === "pendant" ? 0.085 : look.necklace === "chain" ? 0.06 : 0.05;
    const r = plan.marks.neckRadius;
    const base = plan.marks.neckBase;
    const top = base[1] + 0.012;
    const points: THREE.Vector3[] = [];
    const count = 44;
    for (let i = 0; i < count; i++) {
      const turn = (i / count) * Math.PI * 2;
      const fall = (1 - Math.cos(turn)) / 2;
      const x = Math.sin(turn) * r * (1.25 + 0.5 * fall);
      const y = top - drop * fall ** 1.4;
      const rest = Math.max(front(x, y), front(x, y - 0.01), front(x, y + 0.008), front(x + 0.008, y), front(x - 0.008, y));
      const z = Math.max(base[2] - Math.cos(turn) * r * 1.3, fall > 0.15 ? rest + 0.011 : -1);
      points.push(new THREE.Vector3(x - chest[0], y - chest[1], z - chest[2]));
    }
    const loop = new THREE.CatmullRomCurve3(points, true);
    const gold = metalMaterial("#e2b64e");
    owned.push(gold);
    const chestBone = bones[BONE.chest];
    if (look.necklace === "pearls") {
      const pearl = pearlMaterial();
      const bead = new THREE.SphereGeometry(0.0054, 12, 8);
      owned.push(pearl, bead);
      const strand = new THREE.InstancedMesh(bead, pearl, 46);
      const place = new THREE.Matrix4();
      for (let i = 0; i < 46; i++) {
        const at = loop.getPointAt(i / 46);
        strand.setMatrixAt(i, place.makeTranslation(at.x, at.y, at.z));
      }
      strand.castShadow = true;
      owned.push(strand);
      chestBone.add(strand);
    } else {
      const chainGeometry = new THREE.TubeGeometry(loop, 96, 0.0019, 6, true);
      owned.push(chainGeometry);
      chestBone.add(new THREE.Mesh(chainGeometry, gold));
      if (look.necklace === "pendant") {
        const low = points[count / 2];
        const charmGeometry = new THREE.OctahedronGeometry(0.0075);
        owned.push(charmGeometry);
        const charm = new THREE.Mesh(charmGeometry, gold);
        charm.position.set(low.x, low.y - 0.008, low.z + 0.003);
        charm.scale.set(0.8, 1.2, 0.5);
        chestBone.add(charm);
      }
    }
  }

  // ------------------------------------------------------------- eyes, lashes, teeth, earrings: rigid on the head bone
  const headBone = bones[BONE.head];
  const balls: THREE.Group[] = [];
  const glints: THREE.Mesh[] = [];
  const lashes: THREE.Mesh[] = [];
  const blinkDelta = moveDeltas("blink", asset, person.human.weights);
  for (let v = 0; v < person.gain.length; v++) for (let a = 0; a < 3; a++) blinkDelta[v * 3 + a] *= person.gain[v];
  person.eyes.centre.forEach((c, i) => {
    const { eye, ball, glint } = buildEye(look, person.eyes.radius, plan.marks.feminine, owned);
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
  const tongueMaterial = new THREE.MeshStandardMaterial({ color: "#4a1a1e", roughness: 0.6 });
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
    lowerTeeth.position.copy(rest);
    lowerTeeth.onBeforeRender = () => {
      lowerTeeth.position.copy(rest).addScaledVector(drop, influences[jawAt] ?? 0);
    };
    // The tongue: a dark, soft mass lying in the floor of the mouth behind the lower teeth.
    const tongueRest = rest.clone().add(new THREE.Vector3(0, 0.0015, -0.002));
    tongue.position.copy(tongueRest);
    tongue.scale.set(arch * 0.6, 0.0045, arch * 0.8);
    tongue.onBeforeRender = () => {
      tongue.position.copy(tongueRest).addScaledVector(drop, (influences[jawAt] ?? 0) * 0.8);
    };
  }
  Object.defineProperty(teeth, "visible", { get: () => (influences[jawAt] ?? 0) > 0.06, set: () => {} });
  Object.defineProperty(lowerTeeth, "visible", { get: () => (influences[jawAt] ?? 0) > 0.2, set: () => {} });
  Object.defineProperty(tongue, "visible", { get: () => (influences[jawAt] ?? 0) > 0.15, set: () => {} });
  headBone.add(teeth, lowerTeeth, tongue);
  if (look.earrings !== "none") {
    const gold = metalMaterial("#e2b64e");
    const hoop = look.earrings === "hoops";
    const earGeometry = hoop ? new THREE.TorusGeometry(0.0095, 0.0011, 8, 24) : new THREE.SphereGeometry(0.0034, 12, 8);
    owned.push(gold, earGeometry);
    for (const [side, name] of [[1, "earLobeL"], [-1, "earLobeR"]] as const) {
      const lobe = asset.landmarks[name];
      let x = 0, y = 0, z = 0;
      for (const v of lobe) {
        x += P[v * 3];
        y += P[v * 3 + 1];
        z += P[v * 3 + 2];
      }
      const k = 1 / lobe.length;
      const ring = new THREE.Mesh(earGeometry, gold);
      ring.position.set(x * k - headAt[0] + side * 0.001, y * k - headAt[1] - (hoop ? 0.009 : 0.001), z * k - headAt[2]);
      if (hoop) ring.rotation.y = Math.PI / 2 - side * 0.25;
      headBone.add(ring);
    }
  }

  const blinkAt = moveAt("blink");
  mark("feet, jewellery, eyes");
  lastBuild.total = Math.round(performance.now() - started);
  return {
    group,
    bones,
    plan,
    blink: (amount) => {
      const k = Math.min(1, Math.max(0, amount));
      influences[blinkAt] = k;
      for (const strip of lashes) strip.morphTargetInfluences![0] = k;
      // The catch-light is on the wet ball: a shut lid hides it.
      for (const glint of glints) glint.visible = k < 0.6;
    },
    gaze: (across, up) => {
      for (const ball of balls) ball.rotation.set(-up, across, 0);
    },
    swing,
    settle: () => {
      for (const { bend, mid, tip } of hair.bends) bend.copy(mid).multiplyScalar(2).addScaledVector(tip, -0.5);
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
        }
      }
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
    recolor: (next) => {
      const keys = Object.keys(built) as (keyof Appearance)[];
      for (const key of keys) if (built[key] !== next[key] && !(CLOTH_COLOURS as readonly string[]).includes(key)) return false;
      // (A print is drawn in the accent colour by the cloth material: rebuild for that.)
      if (built.topAccent !== next.topAccent && look.print !== "none") return false;
      const fresh = paletteOf(next);
      for (const key of ["top", "accent", "bottom", "shoes"] as const) Object.assign(outfit.palette[key], fresh[key]);
      for (const repaint of repaints) repaint();
      Object.assign(built, next);
      return true;
    },
    dispose: () => {
      for (const item of owned) item.dispose();
    },
  };
}
