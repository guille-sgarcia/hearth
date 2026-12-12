import * as THREE from "three";
import type { V3 } from "./field";
import { localWind, windTime } from "../wind";

/**
 * Hanging hair, rigged.
 *
 * The hair is drawn in the head's own space, as a rigid part of the head. Below where it leaves
 * the head (`from`), a hanging style is bent by a row of chains of a few links each, hung across the
 * hair like the ribs of a fan: each chain runs from a root on the head down through the middle of the
 * hair over it, so at rest the chains lie in the hair and bend nothing.
 *
 * The chains are placed by where the hair lies round the head as it was combed (`Ribbon.col`), not by
 * direction from the middle of the head: at the side, the hair that goes forward over a shoulder and
 * the hair beside it that goes down the back face the same way from the head, but each follows its
 * own chain, so neither is dragged through the shoulder by the other.
 *
 * Each frame the chains are stepped as light damped pendulums in the world, at a fixed rate:
 *  - the links aim where the hair hangs: the head's own rest shape for the hair, eased toward how the
 *    chest is turned lower down, then swung toward gravity (a tilted or bowed head lets the hair fall
 *    rather than stand off like a board; lying down, the hair in front lies down the chest);
 *  - they lag and swing with the head's motion, so a walk, a stop or a turn sets the hair moving;
 *  - neighbouring chains of one sheet are held near their rest spacing, so a sheet bends as one;
 *  - they are kept out of simple proxies of the head, face, neck, shoulders, chest and upper arms (by
 *    the hair's own thickness, so the hair round a chain clears them too) and, lying down, the hair
 *    behind is kept off the pillow.
 * The result goes to the hair's shader as one turn and offset per link: every hair vertex is skinned to
 * the links at its height on its two neighbouring chains, its normal and strand turned with it. No vertex
 * is pushed on its own (that folded locks over a shoulder like a clamshell): the chains carry the hair
 * clear, ring by ring.
 *
 * All per-frame work is on a few dozen points with preallocated vectors: nothing is allocated after
 * the rig is made.
 */

/** Chains across the hair (the shader's arrays are this long, whatever a style uses). */
export const RIG_CHAINS = 9;
/** Links per chain. */
export const RIG_LINKS = 4;
/** Body proxies: neck, shoulder bar, the chest as two upright capsules, both upper arms, the back of the skull, both cheeks and the face. */
export const RIG_CAPSULES = 10;
/** The most a chain's root may speed up or slow down as the hair feels it, m/s²: a sharper change carries the hair with it. */
const RIG_ACCEL = 5;
/** The fixed step the chains are simulated at, in seconds. */
export const RIG_STEP = 1 / 120;

/** What the hair's shader reads each frame, all in the head's space (the hair mesh's own units). */
export type HairRigUniforms = {
  /** Per chain and link: the link's turn, then (xyz) where it carries the head-space origin. */
  links: THREE.Vector4[];
  /**
   * Per chain and link: how far the hair round the link is moved out of the body (xyz, head space), one
   * offset for the whole link so the sheet moves out as one: pushed vertex by vertex, neighbours were
   * moved by different amounts and the hair tore into shards against a cheek or a full chest.
   */
  push: THREE.Vector4[];
  /** Per chain (four to a vector): how far down the hanging hair (`hairRig.w`) the chain ends, negative on a chain in front of the shoulder. */
  ends: THREE.Vector4[];
  /** Per chain: its joints now, root first (RIG_LINKS + 1 each). For measuring: not in the shader. */
  joints: THREE.Vector3[];
  /** Per chain: its joints at rest. */
  rest: THREE.Vector3[];
  /** Per capsule: one end and its radius, then the other end and (in w) 1 if it is in use, 2 if it is an arm. */
  caps: THREE.Vector4[];
  /** The chest's forward, in head space (an arm pushes hair only along it). */
  fwd: THREE.Vector4;
  /** The pillow under a lying head: its up direction and height along it; far below when standing. */
  floor: THREE.Vector4;
};

export type HairRigStyle = {
  /** How far the first and last links follow the chest's turn rather than the head's (0 head, 1 chest). */
  follow: [number, number];
  /** How far the first and last links are swung from their rest direction toward gravity (0 rigid, 1 plumb). */
  hang: [number, number];
  /** Spring toward where each link hangs, per second squared, and the damping, per second (first and last link; between, eased). */
  stiff: [number, number];
  drag: [number, number];
  /** How firmly the lowest joints keep where they lie on the body at rest (in the chest's frame), the hair resting on the back staying there when only the head turns. */
  pin?: number;
  /** A little sway driven by the walk (metres at the tip, per metre of the body's bob): hair cut short of the shoulder hardly swings on its own. */
  sway?: number;
  /**
   * Swing from side to side with the walk: how far the tips are carried against the body's sideways
   * pace (metres per metre a second). Hair as stiff as the rig's hangs still on its own through a walk:
   * a real fall is a pendulum about as quick as a step, so it swings with the hips.
   */
  swing?: number;
  /** Cut short of the shoulders: lying down, the hair in front falls back to the pillow as the rest does, never down the chest. */
  short?: boolean;
  /**
   * The most a link may bend from the one above it beyond how it bends at rest, radians: hair has some
   * stiffness, so pushed up round a cheek or the jaw a lock's end curls, it never folds back up on itself.
   */
  bend?: number;
};

// (Long hair and a bob are damped close to critically, so a step off from standing makes them trail
// a few centimetres and settle, not fly out; a tail is left freer to swing.)
export const RIG_STYLES: Record<"long" | "short" | "bob" | "tail", HairRigStyle> = {
  long: { follow: [0.55, 0.92], hang: [0.3, 0.8], stiff: [150, 60], drag: [20, 14], pin: 0.8, sway: 0.25, swing: 0.32 },
  // (A man's long hair, cut about the shoulder: looser at its ends, so it answers the walk.)
  short: { follow: [0.2, 0.45], hang: [0.3, 0.7], stiff: [140, 45], drag: [18, 9], sway: 0.35, pin: 0.25, swing: 0.25 },
  // (A bob is short and holds its shape: set off walking, a softer one swung its ends back several
  // centimetres and its hem rolled up into a puff behind.)
  // (Tilted, a bob hung half way to plumb swung its high side in across the cheek: it keeps more of the head's own shape.)
  bob: { follow: [0.05, 0.15], hang: [0.15, 0.32], stiff: [400, 260], drag: [38, 31], sway: 0.12, swing: 0.12, short: true, bend: 0.6 },
  tail: { follow: [0, 0.1], hang: [0.55, 0.85], stiff: [110, 55], drag: [12, 9], swing: 0.5 },
};

/** Lying on the side, how much less the hair in front falls toward plumb (it keeps to the head's shape). */
export const SIDE_HOLD = 0.6;

/** The shader's uniforms for these chains, at rest (nothing bent). */
export function rigUniforms(chains: V3[][], ends: number[], front: boolean[] = []): HairRigUniforms {
  const rest = Array.from({ length: RIG_CHAINS * (RIG_LINKS + 1) }, (_, i) => {
    const chain = chains[Math.floor(i / (RIG_LINKS + 1))];
    return chain ? new THREE.Vector3(...chain[i % (RIG_LINKS + 1)]) : new THREE.Vector3(0, 10 - (i % (RIG_LINKS + 1)), 0);
  });
  const links: THREE.Vector4[] = [];
  for (let i = 0; i < RIG_CHAINS * RIG_LINKS; i++) links.push(new THREE.Vector4(0, 0, 0, 1), new THREE.Vector4(0, 0, 0, 0));
  const e = Array.from({ length: RIG_CHAINS }, (_, k) => (ends[k] ?? 1) * (front[k] ? -1 : 1));
  return {
    links,
    push: Array.from({ length: RIG_CHAINS * RIG_LINKS }, () => new THREE.Vector4()),
    ends: Array.from({ length: Math.ceil(RIG_CHAINS / 4) }, (_, i) => new THREE.Vector4(e[i * 4] ?? 1, e[i * 4 + 1] ?? 1, e[i * 4 + 2] ?? 1, e[i * 4 + 3] ?? 1)),
    joints: rest.map((p) => p.clone()),
    rest,
    caps: Array.from({ length: RIG_CAPSULES * 2 }, () => new THREE.Vector4(0, -100, 0, 0)),
    fwd: new THREE.Vector4(0, 0, 1, 0),
    floor: new THREE.Vector4(0, 1, 0, -1e4),
  };
}

/** The uniforms a material bending hair with this rig declares (see RIG_DECLARE). */
export function rigShaderUniforms(rig: HairRigUniforms | undefined): Record<string, { value: unknown }> {
  return {
    uRigLink: { value: rig?.links ?? [] },
    uRigPush: { value: rig?.push ?? [] },
    uRigEnd: { value: rig?.ends ?? [] },
    uRigCaps: { value: rig?.caps ?? [] },
    uRigFwd: { value: rig?.fwd ?? new THREE.Vector4() },
    uRigFloor: { value: rig?.floor ?? new THREE.Vector4(0, 1, 0, -1e4) },
  };
}

/** A capsule fixed to a bone: its ends in the bone's own frame (body units) and its radius. */
export type BoneCapsule = {
  bone: THREE.Object3D;
  a: THREE.Vector3;
  b: THREE.Vector3;
  r: number;
  /** An upper arm: it swings by, so it only ever pushes hair forward or back (never out to the side), and stills it. */
  arm?: boolean;
  /** Hair over it at rest is kept nearly as far off it as it hangs at rest. */
  keep?: boolean;
  /** The bar over the shoulders: hair that hangs in front of it at rest stays in front of it, and hair behind, behind. */
  bar?: boolean;
  /** A cheek (or the face, or the skull): hair is eased out of it only as far as it lay off it at rest (hair laid on the cheek stays). */
  cheek?: boolean;
};

/**
 * The clothed body itself, in its rest pose (body space): the hair is kept out of it over the chest and
 * the back, where the bones' round proxies lie well inside a broad, heavy or muscled body.
 */
export type HairRigBody = {
  /** Signed distance to the clothed body's surface (negative inside), body metres. */
  distance: (x: number, y: number, z: number) => number;
  /** The chest joint (body space): the chest bone carries this part of the body. */
  chest: V3;
  /** How far out to either side the chest bone carries the body (the shoulder joints): further out, the arms move it. */
  half: number;
  /** The lowest and highest the chest bone carries it (body space y). */
  low: number;
  high: number;
};

export type HairRigSpec = {
  /** Head-space rest joints of each chain, root first (RIG_LINKS + 1 each; at most RIG_CHAINS chains). */
  chains: V3[][];
  /** Per chain: how far down the hanging hair (0 to 1) it ends. */
  ends: number[];
  /** Per chain: hair that falls in front of the shoulder (it lies down the chest lying down, and is never laid on the pillow). */
  front: boolean[];
  /** Per chain: whether it and the next are one sheet of hair, held at their spacing. */
  joined: boolean[];
  style: HairRigStyle;
  /**
   * Points of the hair (head space), eight numbers each: where it lies, then its `hairRig`, then one
   * unused. Bent each frame to find how far the hair round each link lies in the body (see `push`).
   */
  samples?: Float32Array;
  /** The middle of the head and the radius of a ball inside it, head space: links never enter it. */
  centre: V3;
  radius: number;
};

const L = RIG_LINKS;

/**
 * How finely to step a person's hair (HairRig.update's `quality`), from where the head is on the
 * camera: in full close by or big on the screen, half beyond, a quarter off the screen (it is not seen,
 * but keeps moving so it is not caught at rest when the camera turns to it).
 */
export function hairQuality(head: THREE.Vector3, camera: THREE.PerspectiveCamera, screenHeight: number): number {
  camera.updateMatrixWorld();
  const distance = head.distanceTo(_qCam.setFromMatrixPosition(camera.matrixWorld));
  _qNdc.copy(head).project(camera);
  if (_qNdc.z > 1 || Math.abs(_qNdc.x) > 1.15 || Math.abs(_qNdc.y) > 1.15) return 0.25;
  // (A head about a quarter of a metre tall, in pixels.)
  const pixels = (0.25 / Math.max(1e-3, distance * 2 * Math.tan((camera.fov * Math.PI) / 360))) * screenHeight;
  return distance < 4 || pixels > 60 ? 1 : 0.5;
}
const _qCam = new THREE.Vector3();
const _qNdc = new THREE.Vector3();

/** How far over a body proxy a hair vertex the chains leave in it is eased out to, head units. */
export const RIG_SKIN = 0.005;
/**
 * How deep in a proxy a hair vertex is still pushed out of it on its own, head units: deeper than twice
 * this it is left where it is, inside the body and out of sight. (Pushed out from deep inside, near the
 * proxy's axis, neighbouring vertices went out on opposite sides and the hair was torn into spikes.)
 */
const RIG_DEEP = 0.015;
/** How far round a chain its hair reaches toward the body: proxies keep the chain this much further off (head units). */
const RIG_PAD = 0.012;

const _m = new THREE.Matrix4();
const _inv = new THREE.Matrix4();
const _pos = new THREE.Vector3();
const _scl = new THREE.Vector3();
const _headQ = new THREE.Quaternion();
const _chestQ = new THREE.Quaternion();
const _g = new THREE.Quaternion();
const _id = new THREE.Quaternion();
const _a = new THREE.Vector3();
const _b = new THREE.Vector3();
const _c = new THREE.Vector3();
const _d = new THREE.Vector3();
const _e = new THREE.Vector3();
const _t = new THREE.Vector3();
const _f = new THREE.Vector3();
const _down = new THREE.Vector3(0, -1, 0);
const _up = new THREE.Vector3(0, 1, 0);
const _fd = new THREE.Vector3();
const _q = new THREE.Quaternion();
const _rel = new THREE.Quaternion();
const _m3 = new THREE.Matrix3();
const _fwd = new THREE.Vector3();
const _v = new THREE.Vector3();
const _chestDown = new THREE.Vector3();
const _chestUp = new THREE.Vector3();
const _lieDown = new THREE.Vector3();
const _right = new THREE.Vector3();
const _chestP = new THREE.Vector3();
/** The most a link's hair is turned about the link to lie across the sheet as it does now, radians. */
const RIG_TWIST = 0.6;
/** Per link, how far back (along the chest's forward) and in toward the spine hair swept behind the shoulder aims, against its fall. */
const RIG_TUCK_BACK = [0.7, 0.9, 0.7, 0.45];
const RIG_TUCK_IN = [0.3, 0.2, 0.05, 0];
/** How far apart the sheets either side of a parting may draw, standing, against their spacing at rest. */
const RIG_PART = 1.3;
/** How far behind the chest's proxies the back (clothed) is, head units: a backrest lies there. */
const RIG_BACK = 0.016;
/** The most the hair round a link is moved out of the body as one, head units. */
const RIG_PUSH = 0.03;

function distanceToSegment(p: THREE.Vector3, a: THREE.Vector3, b: THREE.Vector3): number {
  const ex = b.x - a.x, ey = b.y - a.y, ez = b.z - a.z;
  const l2 = ex * ex + ey * ey + ez * ez;
  const t = l2 > 1e-12 ? Math.min(1, Math.max(0, ((p.x - a.x) * ex + (p.y - a.y) * ey + (p.z - a.z) * ez) / l2)) : 0;
  return Math.hypot(p.x - a.x - ex * t, p.y - a.y - ey * t, p.z - a.z - ez * t);
}

/** Push `p` out of the capsule a-b of radius r; returns true if it moved. */
export function pushOutOfCapsule(p: THREE.Vector3, a: THREE.Vector3, b: THREE.Vector3, r: number): boolean {
  _e.subVectors(b, a);
  const l2 = _e.lengthSq();
  const t = l2 > 1e-12 ? Math.min(1, Math.max(0, _t.subVectors(p, a).dot(_e) / l2)) : 0;
  _t.copy(a).addScaledVector(_e, t);
  _e.subVectors(p, _t);
  const d = _e.length();
  if (d >= r) return false;
  if (d < 1e-9) _e.set(0, 0, 1);
  else _e.multiplyScalar(1 / d);
  p.copy(_t).addScaledVector(_e, r);
  return true;
}

/**
 * Push `p` out of the capsule a-b of radius r moving it only along `dir` (unit), forward or back
 * by `sign` (0: whichever side it is on). Returns true if it moved.
 */
function pushAlong(p: THREE.Vector3, a: THREE.Vector3, b: THREE.Vector3, r: number, dir: THREE.Vector3, sign: number): boolean {
  if (distanceToSegment(p, a, b) >= r) return false;
  _e.subVectors(b, a);
  const l2 = Math.max(1e-12, _e.lengthSq());
  const t = Math.min(1, Math.max(0, _t.subVectors(p, a).dot(_e) / l2));
  _t.copy(a).addScaledVector(_e, t);
  // Across the axis only (the capsule's round): solve |w + s dir⊥| = r for the step s along dir.
  _e.multiplyScalar(1 / Math.sqrt(l2));
  const w = _f.subVectors(p, _t);
  w.addScaledVector(_e, -w.dot(_e));
  const dx = dir.x - _e.x * dir.dot(_e), dy = dir.y - _e.y * dir.dot(_e), dz = dir.z - _e.z * dir.dot(_e);
  const dd = dx * dx + dy * dy + dz * dz;
  if (dd < 1e-6) return false;
  const wd = w.x * dx + w.y * dy + w.z * dz;
  const sgn = sign !== 0 ? sign : wd >= 0 ? 1 : -1;
  const disc = wd * wd - dd * (w.lengthSq() - r * r);
  const s = (-wd + sgn * Math.sqrt(Math.max(0, disc))) / dd;
  p.addScaledVector(dir, s);
  return true;
}

/** How far (m) the tip of a lock is blown out per m/s of wind on the person. */
export const HAIR_WIND = 0.0055;

export class HairRig {
  private readonly n: number;
  /** Per link: its rest span (head units), and its length in the world this frame. */
  private readonly restVec: THREE.Vector3[] = [];
  private readonly restDir: THREE.Vector3[] = [];
  private readonly len: number[] = [];
  /** Per link (below the first): how far it bends from the link above it at rest, radians. */
  private readonly restBend: number[] = [];
  /** Per chain: its joints in the world (root first), where they were a step ago, and where each link aims. */
  private readonly p: THREE.Vector3[] = [];
  private readonly prev: THREE.Vector3[] = [];
  private readonly aim: THREE.Vector3[] = [];
  /** Where each link aimed at the end of the last step (the aim is eased from it through a frame's steps). */
  private readonly aimWas: THREE.Vector3[] = [];
  private readonly anchorWas: THREE.Vector3[] = [];
  /** Per chain: how fast its root has been moving, as the hair feels it (m/s, its changes eased): the rest of the root's motion carries the hair rigidly. */
  private readonly frame: THREE.Vector3[] = [];
  private readonly anchor: THREE.Vector3[] = [];
  /** Per joint: where it lies at rest in the chest's frame, and there in the world this frame. */
  private readonly onChest: THREE.Vector3[] = [];
  private readonly onChestNow: THREE.Vector3[] = [];
  private readonly onChestWas: THREE.Vector3[] = [];
  /** Per joint: how far apart it and the same joint of the next chain lie at rest (head units). */
  private readonly spacing: number[] = [];
  /** The same across a parting (front and back sheets over the shoulder), -1 within a sheet. */
  private readonly parting: number[] = [];
  private readonly capsW: { a: THREE.Vector3; b: THREE.Vector3; r: number }[];
  /** The proxies where they were at the end of the last step, and where they are at this step (eased through a frame, as the roots are). */
  private readonly capsWas: { a: THREE.Vector3; b: THREE.Vector3 }[];
  private readonly capsAt: { a: THREE.Vector3; b: THREE.Vector3; r: number }[];
  /** Per joint and capsule: the radius it is kept out of, as a share of the capsule's (with the hair's thickness). */
  private readonly room: Float32Array;
  private readonly headRoom: number[] = [];
  /** Per joint: how far in front of the shoulders (+) or behind them (-) it hangs at rest, head units. */
  private readonly side: number[] = [];
  private readonly bar: number;
  private readonly centre: THREE.Vector3;
  /** How far each chain reaches from its root (head units): a proxy further than that from the root is never touched. */
  private readonly reach: number[] = [];
  /** Per capsule, while one chain is checked: beyond its reach. */
  private readonly far = new Uint8Array(RIG_CAPSULES);
  private started = false;
  /** The length of the last step (s). */
  private hWas = RIG_STEP;
  private readonly lastM = new THREE.Matrix4();
  private readonly lastHead = new THREE.Vector3();
  private readonly lastHeadQ = new THREE.Quaternion();
  private lastLying = 0;
  /** Lying on the back (0 to 1): lying, with the chest's front turned up. On the side it is 0. */
  private onBack = 0;
  /** The top of what the head lies on (world y), when the caller knows it: see setSupport. */
  private support: number | null = null;
  /** Leaning back against something (a lounge's back, a tub's end): see setBackrest. */
  private backrest = false;
  /** How far behind the chest's middle the back is, along the chest's forward (head units), as built. */
  private backAt = 0;
  /** How far the backrest is in (0 to 1), and where it is this frame along the chest's forward from its middle (m). */
  private restW = 0;
  private backD = 0;
  /** The walk's bob: the head's height a moment ago and its smoothed speed up and down. */
  private bobWas = 0;
  private bobVel = 0;
  /** The chest a frame ago, its sideways pace (smoothed, and once more, a little later), and its pace over the ground. */
  private readonly chestWas = new THREE.Vector3();
  private latVel = 0;
  private latLag = 0;
  private pace = 0;
  /** Sample points of the hair, to find how far each link's hair is in the body (see `pushOut`). */
  private readonly samples: Float32Array;
  private readonly sampleLink: Int32Array;
  private readonly sampleShare: Float32Array;
  /** Per sample and capsule: how far off the capsule it lies at rest (head units), for the proxies hair laid on at rest keeps to. */
  private readonly sampleRoom: Float32Array;
  private readonly pushNow: THREE.Vector3[] = [];
  /** Per chain: how far it is swept back behind the shoulder by a hand raised beside the head (0 to 1). */
  private readonly tuck: number[] = [];
  /** Per chain: the chain behind the shoulder next to it, on its side (where a tucked chain hangs), or -1. */
  private readonly behind: number[] = [];

  constructor(
    readonly spec: HairRigSpec,
    /** Made with `rigUniforms` for the same chains, and handed to the hair's materials. */
    readonly uniforms: HairRigUniforms,
    /** The hair's own frame (head space), a child of the head bone. */
    private readonly headSpace: THREE.Object3D,
    /** The chest bone: what the lower hair follows. */
    private readonly chest: THREE.Object3D,
    private readonly capsules: BoneCapsule[],
    /**
     * The hands (left, right), if known: a hand raised to the side of the head (a phone at the ear, a
     * hand run through the hair) sweeps the hair in front on that side back behind the shoulder, as
     * hair is tucked behind the ear, rather than the arm coming up through it.
     */
    private readonly hands: THREE.Object3D[] = [],
    /** The clothed body, if known: see HairRigBody. */
    private readonly body: HairRigBody | null = null,
  ) {
    this.n = Math.min(RIG_CHAINS, spec.chains.length);
    const rest = uniforms.rest;
    for (let k = 0; k < this.n; k++) {
      for (let j = 0; j <= L; j++) {
        this.p.push(new THREE.Vector3());
        this.prev.push(new THREE.Vector3());
        this.aim.push(new THREE.Vector3());
        this.aimWas.push(new THREE.Vector3());
        if (j < L) {
          const d = rest[k * (L + 1) + j + 1].clone().sub(rest[k * (L + 1) + j]);
          this.restVec.push(d.clone());
          this.restDir.push(d.lengthSq() > 1e-12 ? d.normalize() : new THREE.Vector3(0, -1, 0));
          this.len.push(0);
        }
        const joined = k + 1 < this.n && spec.joined[k];
        const at = rest[k * (L + 1) + j];
        this.spacing.push(joined ? rest[(k + 1) * (L + 1) + j].distanceTo(at) : -1);
        this.parting.push(k + 1 < this.n && !joined ? rest[(k + 1) * (L + 1) + j].distanceTo(at) : -1);
      }
      for (let j = 0; j < L; j++) this.restBend.push(j > 0 ? this.restDir[k * L + j].angleTo(this.restDir[k * L + j - 1]) : 0);
      this.anchor.push(new THREE.Vector3());
      this.anchorWas.push(new THREE.Vector3());
      this.frame.push(new THREE.Vector3());
      let reach = 0;
      for (let j = 0; j < L; j++) reach += this.restVec[k * L + j].length();
      this.reach.push(reach);
    }
    for (let l = 0; l < RIG_CHAINS * L; l++) this.pushNow.push(new THREE.Vector3());
    for (let k = 0; k < this.n; k++) {
      this.tuck.push(0);
      let near = -1;
      if (spec.front[k]) {
        const x = rest[k * (L + 1)].x - spec.centre[0];
        for (let m = 0; m < this.n; m++) {
          if (spec.front[m] || (rest[m * (L + 1)].x - spec.centre[0]) * x <= 0) continue;
          if (near < 0 || Math.abs(m - k) < Math.abs(near - k)) near = m;
        }
      }
      this.behind.push(near);
    }
    this.capsW = capsules.map(() => ({ a: new THREE.Vector3(), b: new THREE.Vector3(), r: 0 }));
    this.capsWas = capsules.map(() => ({ a: new THREE.Vector3(), b: new THREE.Vector3() }));
    this.capsAt = capsules.map(() => ({ a: new THREE.Vector3(), b: new THREE.Vector3(), r: 0 }));
    this.centre = new THREE.Vector3(...spec.centre);
    this.bar = capsules.findIndex((cap) => cap.bar);
    // Where a chain hangs at rest it may lie a little into a proxy (the proxies are rough): there it is
    // kept out only as far as it lies at rest, so at rest the rig bends nothing; never less than most
    // of the proxy, so collision is never lost where the hair lies close.
    // (Made while the skeleton is in its rest pose, as it is while the figure is built.)
    headSpace.updateWorldMatrix(true, false);
    for (const cap of capsules) cap.bone.updateWorldMatrix(true, false);
    this.headSpace.matrixWorld.decompose(_pos, _headQ, _scl);
    const s = (_scl.x + _scl.y + _scl.z) / 3;
    this.room = new Float32Array(this.n * (L + 1) * capsules.length).fill(1);
    for (let k = 0; k < this.n; k++) {
      for (let j = 0; j <= L; j++) {
        const p = _d.copy(rest[k * (L + 1) + j]).applyMatrix4(this.headSpace.matrixWorld);
        // (And the middle of the link down to it, which is kept out with it.)
        const mid = _t.copy(rest[k * (L + 1) + Math.max(0, j - 1)]).applyMatrix4(this.headSpace.matrixWorld).add(p).multiplyScalar(0.5);
        capsules.forEach((cap, c) => {
          _a.copy(cap.a).applyMatrix4(cap.bone.matrixWorld);
          _b.copy(cap.b).applyMatrix4(cap.bone.matrixWorld);
          cap.bone.matrixWorld.decompose(_c, _q, _fd);
          const r = cap.r * (_fd.x + _fd.y + _fd.z) / 3;
          const dist = Math.min(distanceToSegment(p, _a, _b), distanceToSegment(mid, _a, _b));
          // (Over the chest the proxy lies well inside the clothes: hair hanging over it keeps most of the
          // way off it it hangs at rest, or lying down it sank into the top.)
          const full = cap.keep ? Math.max(r + RIG_PAD * s, Math.min(dist - 0.01 * s, r + 0.02 * s)) : r + RIG_PAD * s;
          // (The face and cheeks are kept to only as far as the hair lay off them: the hair by the temple lies in their round.)
          this.room[(k * (L + 1) + j) * capsules.length + c] = Math.min(full, Math.max(dist - 1e-4, cap.cheek ? 0 : 0.6 * r)) / r;
        });
        _c.copy(this.centre).applyMatrix4(this.headSpace.matrixWorld);
        this.headRoom.push(Math.max(0, Math.min(1, p.distanceTo(_c) / (spec.radius * s) - 0.01)));
        this.onChest.push(_e.copy(p).applyMatrix4(_inv.copy(chest.matrixWorld).invert()).clone());
        this.onChestNow.push(new THREE.Vector3());
        this.onChestWas.push(new THREE.Vector3());
        const bar = capsules.find((cap) => cap.bar);
        if (bar) {
          _a.copy(bar.a).add(bar.b).multiplyScalar(0.5).applyMatrix4(bar.bone.matrixWorld);
          chest.matrixWorld.decompose(_c, _q, _fd);
          _fwd.set(0, 0, 1).applyQuaternion(_q);
          this.side.push(_fwd.dot(_b.copy(p).sub(_a)) / s);
        } else this.side.push(0);
      }
    }
    // The back, as built: just behind the chest's proxies (they lie inside the body), along the chest's forward.
    {
      chest.matrixWorld.decompose(_chestP, _q, _fd);
      _fwd.set(0, 0, 1).applyQuaternion(_q);
      let back = Infinity;
      for (const cap of capsules) {
        if (!cap.keep) continue;
        _a.copy(cap.a).add(cap.b).multiplyScalar(0.5).applyMatrix4(cap.bone.matrixWorld);
        cap.bone.matrixWorld.decompose(_c, _q, _fd);
        back = Math.min(back, _fwd.dot(_a.sub(_chestP)) - (cap.r * (_fd.x + _fd.y + _fd.z)) / 3);
      }
      this.backAt = Number.isFinite(back) ? back / s - RIG_BACK : -0.12;
    }
    // The samples: which link each mostly follows, and how far off each proxy it lies at rest (head space).
    this.samples = spec.samples ?? new Float32Array(0);
    const ns = this.samples.length / 8;
    this.sampleLink = new Int32Array(ns);
    this.sampleShare = new Float32Array(ns);
    this.sampleRoom = new Float32Array(ns * capsules.length);
    _inv.copy(this.headSpace.matrixWorld).invert();
    for (let i = 0; i < ns; i++) {
      const o = i * 8;
      const second = this.samples[o + 5] >= 0.5;
      const k = Math.round(second ? this.samples[o + 4] : this.samples[o + 3]);
      const share = second ? this.samples[o + 5] : 1 - this.samples[o + 5];
      const [j0, j1, t, a] = linkAt((this.samples[o + 6] / Math.max(1e-4, spec.ends[k] ?? 1)) * L);
      this.sampleLink[i] = k < this.n ? k * L + (t < 0.5 ? j0 : j1) : RIG_CHAINS * L;
      this.sampleShare[i] = share * a * (t < 0.5 ? 1 - t : t);
      _d.set(this.samples[o], this.samples[o + 1], this.samples[o + 2]);
      capsules.forEach((cap, c) => {
        _a.copy(cap.a).applyMatrix4(cap.bone.matrixWorld).applyMatrix4(_inv);
        _b.copy(cap.b).applyMatrix4(cap.bone.matrixWorld).applyMatrix4(_inv);
        this.sampleRoom[i * capsules.length + c] = distanceToSegment(_d, _a, _b);
      });
    }
  }

  /** Forget the motion: the next step starts with the hair hanging at rest where it is. */
  reset(): void {
    this.started = false;
  }

  /** Whether chain `k` hangs in front of the shoulder now (not swept back behind it by a raised hand). */
  private inFront(k: number): boolean {
    return this.spec.front[k] && this.tuck[k] < 0.5;
  }

  /** How far each chain in front is swept back by a hand raised beside the head (see `hands`); the shader told which hang in front. */
  private tuckHair(): void {
    _inv.copy(_m).invert();
    const cx = this.spec.centre[0], cy = this.spec.centre[1], cz = this.spec.centre[2];
    let left = 0, right = 0;
    for (const hand of this.hands) {
      _a.setFromMatrixPosition(hand.matrixWorld).applyMatrix4(_inv);
      const x = _a.x - cx;
      const d = Math.hypot(x, _a.y - cy, _a.z - cz);
      // (Near the head, and out to its side: a hand at the mouth or on the chin leaves the hair be.)
      const near = Math.min(1, Math.max(0, (0.27 - d) / 0.08)) * Math.min(1, Math.max(0, (Math.abs(x) - 0.02) / 0.04));
      if (x > 0) left = Math.max(left, near);
      else right = Math.max(right, near);
    }
    const u = this.uniforms;
    for (let k = 0; k < this.n; k++) {
      const x = u.rest[k * (L + 1)].x - cx;
      const w = this.spec.front[k] && this.behind[k] >= 0 ? (x > 0 ? left : right) : 0;
      const t = w * w * (3 - 2 * w);
      this.tuck[k] = t;
      const e = u.ends[k >> 2];
      const end = Math.abs(e.getComponent(k & 3));
      e.setComponent(k & 3, this.inFront(k) ? -end : end);
    }
  }

  /**
   * The top of the pillow or mattress the head lies on (world y), or null when not lying on anything
   * known. Lying down, the hair rests on it rather than on a plane guessed from the head (eased to
   * within a few centimetres of that guess, so a support given wrongly never lifts the hair off the head).
   */
  setSupport(y: number | null): void {
    this.support = y !== null && Number.isFinite(y) ? y : null;
  }

  /**
   * Leaning back against a lounge's back or a tub's end: the hair behind lies on what the back rests on
   * (the plane of the back, carried up behind the head), never through it or hanging out behind it.
   */
  setBackrest(on: boolean): void {
    this.backrest = on;
  }

  /** Whether this style's long hair behind is held to the body (to the back standing, under it lying on the back). */
  private get pinned(): boolean {
    return (this.spec.style.pin ?? 0) > 0;
  }

  /**
   * Step by `dt` seconds. (The middle arguments are those of the cloth's pendulums, kept for the
   * caller: the rig reads where the head and chest are from their world matrices, which the caller
   * has brought up to date.) `quality` (a quarter to 1) is how finely the frame is stepped: 1 at
   * RIG_STEP, a half at twice that, so a person in the background costs about half as much (never
   * fewer than one step a frame).
   */
  update(dt: number, _place?: THREE.Vector3, _yaw?: number, _scale?: number, quality = 1): void {
    const style = this.spec.style;
    this.headSpace.matrixWorld.decompose(_pos, _headQ, _scl);
    const s = (_scl.x + _scl.y + _scl.z) / 3;
    this.chest.matrixWorld.decompose(_chestP, _chestQ, _b);
    _m.copy(this.headSpace.matrixWorld);
    // Lying down (the chest's up well off the world's).
    _d.set(0, 1, 0).applyQuaternion(_chestQ);
    const lying = Math.min(1, Math.max(0, (0.55 - _d.y) / 0.3));
    // A cut, not a whip: placed somewhere new (faster than anyone runs), turned right round or laid down
    // at once, or a long pause (a hidden tab), the hair starts again at rest where it now is. Turned
    // fast (a look round in a slow frame), the hair is carried round with the head, not reset (a pop).
    let carry = false;
    if (this.started) {
      const moved = this.lastHead.distanceTo(_pos);
      const turned = 2 * Math.acos(Math.min(1, Math.abs(this.lastHeadQ.dot(_headQ))));
      const laid = Math.abs(lying - this.lastLying);
      if (dt > 0.25 || moved > Math.max(0.12, 12 * dt) * s || turned > 0.7 || laid > 0.5) this.started = false;
      else carry = turned > 0.3 || laid > 0.2;
    }
    if (carry) {
      // (Every joint, where it was, and where the roots were, as the head has moved since.)
      _inv.copy(this.lastM).invert().premultiply(_m);
      for (let i = 0; i < this.p.length; i++) {
        this.p[i].applyMatrix4(_inv);
        this.prev[i].applyMatrix4(_inv);
        this.aimWas[i].transformDirection(_inv);
      }
      for (let k = 0; k < this.n; k++) {
        this.anchorWas[k].applyMatrix4(_inv);
        this.frame[k].set(0, 0, 0);
      }
    }
    this.lastM.copy(_m);
    this.lastHead.copy(_pos);
    this.lastHeadQ.copy(_headQ);
    this.lastLying = lying;

    // The body proxies, in the world.
    for (let i = 0; i < this.capsules.length; i++) {
      const cap = this.capsules[i], w = this.capsW[i];
      w.a.copy(cap.a).applyMatrix4(cap.bone.matrixWorld);
      w.b.copy(cap.b).applyMatrix4(cap.bone.matrixWorld);
      cap.bone.matrixWorld.decompose(_c, _q, _d);
      w.r = (cap.r * (_d.x + _d.y + _d.z)) / 3;
    }
    _fwd.set(0, 0, 1).applyQuaternion(_chestQ);
    _right.set(1, 0, 0).applyQuaternion(_chestQ);
    _chestDown.set(0, -1, 0).applyQuaternion(_chestQ);
    _chestUp.copy(_chestDown).negate();
    _c.copy(this.centre).applyMatrix4(_m);
    // On the back, or (the chest's front level) on the side.
    this.onBack = lying * Math.min(1, Math.max(0, (_fwd.y - 0.35) / 0.3));
    // The pillow, under the back of the head: the real one where the caller gives it, near where the head lies.
    const guess = _c.y - this.spec.radius * 1.12 * s;
    // (Leaning back on a backrest, that is what the head and the hair behind lie on, not a pillow.)
    const floorY = this.backrest ? -1e4 : this.support === null ? guess : Math.min(guess + 0.01 * s, Math.max(guess - 0.05 * s, this.support));
    // The backrest: the plane of the back, eased in and out.
    this.restW += ((this.backrest ? 1 : 0) - this.restW) * (this.started ? Math.min(1, Math.max(0, dt) * 5) : 1);
    if (this.restW < 1e-3) this.restW = 0;
    this.backD = this.backAt * s;
    // Lying on the back, hair in front lies down the chest toward the hips, pressed onto it: gravity as it
    // falls along the chest, the chest's own down where gravity is straight into it. (On the side it
    // simply falls, toward the mattress: pressed "onto the chest" there, it was driven sideways into it.)
    _lieDown.copy(_down).addScaledVector(_fwd, -_down.dot(_fwd)).addScaledVector(_chestDown, 0.7).addScaledVector(_fwd, -0.9).normalize();
    _lieDown.lerp(_down, 1 - this.onBack).normalize();

    // Where each link aims: its rest direction turned with the head (eased toward the chest lower
    // down), then swung toward gravity.
    // (The head's frame is scaled a little differently along each axis: its links are carried into
    // the world by the whole of it, so at rest they lie exactly where the hair is.)
    _m3.setFromMatrix4(_m);
    _rel.copy(_headQ).invert().premultiply(_chestQ);
    const sideLying = lying * (1 - this.onBack);
    for (let j = 0; j < L; j++) {
      const t = j / (L - 1);
      const follow = style.follow[0] + (style.follow[1] - style.follow[0]) * t;
      const hang = style.hang[0] + (style.hang[1] - style.hang[0]) * t;
      _fd.set(0, -1, 0).applyQuaternion(_headQ);
      _e.set(0, -1, 0).applyQuaternion(_chestQ);
      _fd.lerp(_e, follow).normalize();
      for (let k = 0; k < this.n; k++) {
        const i = k * (L + 1) + j;
        const li = k * L + j;
        const front = this.spec.front[k];
        _a.copy(this.restVec[li]).applyMatrix3(_m3);
        this.len[li] = _a.length();
        _a.multiplyScalar(1 / Math.max(1e-9, this.len[li]));
        _b.copy(_a).applyQuaternion(_rel);
        _g.setFromUnitVectors(_fd, front && lying > 0 && !style.short ? _lieDown : _down);
        // (The hair in front, by the temple, keeps to the head as it tilts: hung plumb from there it swung
        // in across the face. Lying on the side, the front hair on the upper side keeps to the head
        // too: let fall plumb it came down over the eye and cheek as a sheet.)
        let fall = front && j < 2 ? hang * (1 - 0.5 * (1 - lying)) : hang;
        if (front) fall *= 1 - SIDE_HOLD * sideLying;
        _q.copy(_id).slerp(_g, fall);
        this.aim[i].copy(_a).lerp(_b, follow).normalize().applyQuaternion(_q);
      }
    }
    // A hand raised beside the head sweeps the hair in front on its side back behind the shoulder: those
    // chains aim as the chain behind the shoulder next to them does. (Left in front, the hair was struck by
    // the arm coming up and flung out sideways from the shoulder, and the handset sat inside it.)
    // (Down behind the ear, back, and in toward the spine, so it goes over the back of the shoulder, not out over its top.)
    this.tuckHair();
    for (let k = 0; k < this.n; k++) {
      const w = this.tuck[k];
      if (w <= 0) continue;
      const inward = this.uniforms.rest[k * (L + 1)].x - this.spec.centre[0] > 0 ? -1 : 1;
      for (let j = 0; j < L; j++) {
        _e.copy(_chestDown).addScaledVector(_fwd, -RIG_TUCK_BACK[j]).addScaledVector(_right, inward * RIG_TUCK_IN[j]).normalize();
        this.aim[k * (L + 1) + j].lerp(_e, w).normalize();
      }
    }
    for (let k = 0; k < this.n; k++) this.anchor[k].copy(this.uniforms.rest[k * (L + 1)]).applyMatrix4(_m);
    if (style.pin) for (let i = 0; i < this.onChest.length; i++) this.onChestNow[i].copy(this.onChest[i]).applyMatrix4(this.chest.matrixWorld);

    // The walk: the body's pace over the ground and from side to side, smoothed (and once more, so the
    // hair swings a little after the hips), and the head's bob.
    if (this.started && dt > 1e-5) {
      _v.subVectors(_chestP, this.chestWas).multiplyScalar(1 / dt);
      const k1 = 1 - Math.exp(-dt / 0.09);
      this.latVel += (_v.dot(_right) - this.latVel) * k1;
      this.latLag += (this.latVel - this.latLag) * k1;
      this.pace += (Math.hypot(_v.x, _v.z) - this.pace) * (1 - Math.exp(-dt / 0.3));
      this.bobVel += ((_pos.y - this.bobWas) / dt - this.bobVel) * Math.min(1, dt * 12);
    }
    this.chestWas.copy(_chestP);
    this.bobWas = _pos.y;
    // (Walking, the fall is held less to the back, so it swings.)
    const pin = (style.pin ?? 0) * (1 - lying) * (1 - 0.5 * Math.min(1, this.pace / 1.3));
    // Lying on the back, the hair behind the shoulders lies where it was on the back, under the body. (Left
    // free, it was pushed out of the shoulders and up off the mattress, the only way open, and stood out
    // flat to either side of the shoulders like wings.)
    // (Only on the back: on the side the hair behind falls off the head onto the mattress, kept out of the body.)
    const pinBack = this.pinned ? Math.max(pin, 0.9 * this.onBack) : pin;

    if (!this.started) {
      this.started = true;
      this.hWas = RIG_STEP;
      this.latVel = this.latLag = this.pace = this.bobVel = 0;
      for (let k = 0; k < this.n; k++) {
        const o = k * (L + 1);
        this.p[o].copy(this.anchor[k]);
        for (let j = 0; j < L; j++) this.p[o + j + 1].copy(this.p[o + j]).addScaledVector(this.aim[o + j], this.len[k * L + j]);
      }
      this.capsAtStep(1, 1, true);
      for (let it = 0; it < 4; it++) {
        this.hold(s, 1 - lying);
        for (let k = 0; k < this.n; k++) {
          this.unfold(k);
          this.collide(k, s, lying, floorY, 0);
          if (!this.underBody(k)) this.unfold(k);
        }
      }
      for (let i = 0; i < this.p.length; i++) {
        this.prev[i].copy(this.p[i]);
        this.aimWas[i].copy(this.aim[i]);
        this.onChestWas[i].copy(this.onChestNow[i]);
      }
      for (let k = 0; k < this.n; k++) {
        this.anchorWas[k].copy(this.anchor[k]);
        this.frame[k].set(0, 0, 0);
      }
      for (const v of this.pushNow) v.set(0, 0, 0);
    } else if (dt > 1e-5) {
      // In even steps of about RIG_STEP that fill the frame exactly, so the hair moves the same at 20
      // frames a second as at 60, and as smoothly at 75 or 144 or an uneven rate (a fixed step that left
      // part of a step over from one frame to the next stuttered); never more than a tenth of a second
      // of it in one frame.
      const span = Math.min(dt, 0.1);
      const step = RIG_STEP / Math.min(1, Math.max(0.25, quality));
      const steps = Math.max(1, Math.min(Math.round(0.1 / step), Math.round(span / step)));
      const h = span / steps;
      // The wind on the person (none indoors), and its clock for the flutter of each lock.
      const windNow = localWind();
      const windX = windNow.x * HAIR_WIND * s * (1 - lying);
      const windZ = windNow.z * HAIR_WIND * s * (1 - lying);
      const windOn = windX * windX + windZ * windZ > 1e-10;
      const gustAt = windTime();
      for (let step = 0; step < steps; step++) {
        const scaleV = h / this.hWas;
        this.capsAtStep(step, steps, false);
        for (let k = 0; k < this.n; k++) {
          const o = k * (L + 1);
          // The root moves on through the frame in even steps; the whole chain is carried with it, and
          // only the change in its pace (no sharper than a body speeds up: a walk starts at full pace in
          // one frame) is felt as a swing. (Carried no faster than 2 m/s, the hair was dragged out behind
          // a run like a flag in a gale.)
          this.p[o].lerpVectors(this.anchorWas[k], this.anchor[k], (step + 1) / steps);
          _c.subVectors(this.anchor[k], this.anchorWas[k]).multiplyScalar(1 / steps);
          _e.copy(_c).multiplyScalar(1 / h).sub(this.frame[k]);
          const most = RIG_ACCEL * h * s;
          if (_e.lengthSq() > most * most) _e.setLength(most);
          this.frame[k].add(_e);
          // (What of the root's step the hair does not feel, it is carried by.)
          _c.addScaledVector(this.frame[k], -h);
          _fd.copy(this.frame[k]).multiplyScalar(h);
          for (let j = 1; j <= L; j++) {
            this.p[o + j].add(_c);
            this.prev[o + j].add(_c);
          }
          for (let j = 1; j <= L; j++) {
            const i = o + j;
            const p = this.p[i], prev = this.prev[i];
            const root = this.p[i - 1];
            const t = (j - 1) / (L - 1);
            const stiff = style.stiff[0] + (style.stiff[1] - style.stiff[0]) * t;
            const drag = style.drag[0] + (style.drag[1] - style.drag[0]) * t;
            // (The aim eased through the frame too, as the root is, so a few long frames move the hair as many short ones do.)
            _t.lerpVectors(this.aimWas[i - 1], this.aim[i - 1], (step + 1) / steps).normalize().multiplyScalar(this.len[k * L + j - 1]).add(root);
            // The walk sways the ends: back and forth with the bob, side to side after the hips.
            if (j >= 2) {
              const tip = t * t;
              if (style.sway) _t.addScaledVector(_fwd, -style.sway * this.bobVel * 0.12 * s * tip);
              if (style.swing) _t.addScaledVector(_right, -style.swing * this.latLag * s * tip * (1 - lying));
              // Blown along by the wind, each lock fluttering on its own beat; a light lift with it.
              if (windOn) {
                const flutter = 0.7 + 0.3 * Math.sin(gustAt * 8.1 + k * 1.7 + j * 0.9);
                const lift = Math.sqrt(windX * windX + windZ * windZ) * 0.25;
                _t.x += windX * tip * flutter;
                _t.y += lift * tip * flutter;
                _t.z += windZ * tip * flutter;
              }
            }
            // (Low down, eased toward where it lies on the body at rest: hair lying down the back stays
            // there when the head turns, twisting at the nape, instead of the whole fall swinging round
            // onto one shoulder; hair in front, hanging free, less so.)
            const pinK = this.spec.front[k] ? pin * 0.5 * (1 - this.tuck[k]) : pinBack;
            if (pinK > 0 && j >= 2) _t.lerp(_v.lerpVectors(this.onChestWas[i], this.onChestNow[i], (step + 1) / steps), pinK * Math.min(1, (j - 1) / (L - 2)));
            // Verlet: the velocity is what the last step moved (for a step of this length). Only motion
            // against the body is damped (the hair is not dragged back by the air at a steady walk; it
            // swings when the body changes pace).
            _e.subVectors(p, prev).multiplyScalar(scaleV).sub(_fd).multiplyScalar(Math.exp(-drag * h)).add(_fd);
            prev.copy(p);
            p.add(_e).addScaledVector(_t.sub(p), Math.min(0.5, stiff * h * h));
            // A link keeps its length.
            _e.subVectors(p, root);
            const l = _e.length();
            if (l > 1e-9) p.copy(root).addScaledVector(_e, this.len[k * L + j - 1] / l);
          }
        }
        this.hWas = h;
        this.hold(s, 1 - lying);
        for (let k = 0; k < this.n; k++) {
          this.unfold(k);
          this.collide(k, s, lying, floorY, steps);
          if (!this.underBody(k)) this.unfold(k);
        }
      }
      for (let k = 0; k < this.n; k++) this.anchorWas[k].copy(this.anchor[k]);
      for (let i = 0; i < this.aim.length; i++) {
        this.aimWas[i].copy(this.aim[i]);
        this.onChestWas[i].copy(this.onChestNow[i]);
      }
      this.capsAtStep(1, 1, true);
    }

    // To the shader, in head space: each link's turn, chained from the root so the links meet.
    _inv.copy(_m).invert();
    const u = this.uniforms;
    for (let k = 0; k < this.n; k++) {
      const o = k * (L + 1);
      u.joints[o].copy(u.rest[o]);
      for (let j = 0; j < L; j++) {
        _a.copy(this.p[o + j]).applyMatrix4(_inv);
        _b.copy(this.p[o + j + 1]).applyMatrix4(_inv);
        _c.subVectors(_b, _a);
        if (_c.lengthSq() < 1e-14) _c.copy(this.restDir[k * L + j]);
        _q.setFromUnitVectors(this.restDir[k * L + j], _c.normalize());
        // The shortest turn onto the link leaves the hair round it facing as the head does; turned
        // about the link as well, the way the sheet across it lies now (to the next chain of the same
        // sheet), a sheet the head turns away from stays across the back, never wrung side-on into a rope.
        // (Across both neighbours where it has two, so the chains of a sheet turn alike.)
        const hi = k + 1 < this.n && this.spec.joined[k] ? k + 1 : k;
        const lo = k > 0 && this.spec.joined[k - 1] ? k - 1 : k;
        // (Only hair held to the chest is wrung by a turn of the head: a bob turns with the head as it is.)
        if (hi !== lo && this.pinned) {
          const oh = hi * (L + 1), ol = lo * (L + 1);
          _e.addVectors(this.p[oh + j], this.p[oh + j + 1]).sub(this.p[ol + j]).sub(this.p[ol + j + 1]).transformDirection(_inv);
          _f.addVectors(u.rest[oh + j], u.rest[oh + j + 1]).sub(u.rest[ol + j]).sub(u.rest[ol + j + 1]).normalize().applyQuaternion(_q);
          _e.addScaledVector(_c, -_e.dot(_c));
          _f.addScaledVector(_c, -_f.dot(_c));
          if (_e.lengthSq() > 1e-10 && _f.lengthSq() > 1e-10 && _e.normalize().dot(_f.normalize()) > -0.9) {
            // (Turned right round, which way it went is not known: left as it is.)
            // (Not lying down: there the hair is laid on the pillow and chest, not hung from the chest.)
            _g.setFromUnitVectors(_f, _e).slerp(_id, lying);
            // (Never more than about a third of a turn in one link: a head turned far wrung the lower fall
            // open, a hole through to the back and a flap out at the shoulder.)
            const twist = 2 * Math.acos(Math.min(1, Math.abs(_g.w)));
            if (twist > RIG_TWIST) _g.slerp(_id, 1 - RIG_TWIST / twist);
            _q.premultiply(_g);
          }
        }
        const at = u.joints[o + j];
        const rest = u.rest[o + j];
        // (Carries the rest joint to where the joint is now: offset = now - turn(rest).)
        _d.copy(rest).applyQuaternion(_q);
        u.links[(k * L + j) * 2].set(_q.x, _q.y, _q.z, _q.w);
        u.links[(k * L + j) * 2 + 1].set(at.x - _d.x, at.y - _d.y, at.z - _d.z, 0);
        u.joints[o + j + 1].copy(this.restVec[k * L + j]).applyQuaternion(_q).add(at);
      }
    }
    for (let i = 0; i < this.capsW.length; i++) {
      const w = this.capsW[i];
      _a.copy(w.a).applyMatrix4(_inv);
      _b.copy(w.b).applyMatrix4(_inv);
      u.caps[i * 2].set(_a.x, _a.y, _a.z, w.r / s);
      u.caps[i * 2 + 1].set(_b.x, _b.y, _b.z, this.capsules[i].arm ? 2 : this.capsules[i].cheek ? 3 : 1);
    }
    _a.copy(_fwd).applyQuaternion(_q.copy(_headQ).invert());
    u.fwd.set(_a.x, _a.y, _a.z, 0);
    if (this.restW > 0) {
      // The backrest, in head space: the chest's forward, and its height along it.
      _d.copy(_fwd).applyQuaternion(_q.copy(_headQ).invert());
      _c.copy(_chestP).addScaledVector(_fwd, this.backD).applyMatrix4(_inv);
      u.floor.set(_d.x, _d.y, _d.z, _d.dot(_c) - (1 - this.restW) * 10);
    } else if (lying > 0) {
      // The pillow's up, in head space, and its height along it (eased in as the person lies down).
      _d.copy(_up).applyQuaternion(_q.copy(_headQ).invert());
      _c.set(_pos.x, floorY, _pos.z).applyMatrix4(_inv);
      u.floor.set(_d.x, _d.y, _d.z, _d.dot(_c) - (1 - lying) * 10);
    } else u.floor.set(0, 1, 0, -1e4);
    _chestInv.copy(this.chest.matrixWorld).invert();
    this.pushOut(Math.min(1, Math.max(0, dt) * 20), lying);
  }

  /**
   * Move the hair round each link out of the body as one: samples of the hair are bent as the shader
   * bends them, and each link is moved out by as much as the deepest of the hair that follows it lies in
   * a proxy. (Let go of slowly, by `ease`, as it clears, so it never jumps as the deepest point changes.)
   */
  private pushOut(ease: number, lying: number): void {
    const u = this.uniforms;
    const nc = this.capsules.length;
    const ns = this.samples.length / 8;
    const S = this.samples;
    const nl = this.n * L;
    for (let l = 0; l < nl; l++) _pushT[l].set(0, 0, 0);
    _pushLen.fill(0);
    _fwdH.set(u.fwd.x, u.fwd.y, u.fwd.z);
    for (let i = 0; i < ns; i++) {
      const o = i * 8;
      const link = this.sampleLink[i];
      if (link >= nl) continue;
      const front = bendSample(u, S[o + 3], S[o + 4], S[o + 5], S[o + 6], S[o], S[o + 1], S[o + 2], _sb);
      _sq.copy(_sb);
      for (let c = 0; c < nc; c++) {
        const ca = u.caps[c * 2], cb = u.caps[c * 2 + 1];
        if (cb.w < 0.5) continue;
        _sa.set(ca.x, ca.y, ca.z);
        _sc.set(cb.x, cb.y, cb.z);
        // (Kept only as far off as it lay at rest: hair high on the head lies in the skull's and the neck's
        // proxies, and is the head's own there.)
        const r = Math.min(ca.w + RIG_SKIN, this.sampleRoom[i * nc + c]);
        if (cb.w > 1.5 && cb.w < 2.5) pushAlong(_sq, _sa, _sc, r, _fwdH, Math.abs(front) < 0.2 ? 0 : Math.sign(front));
        else pushOutOfCapsule(_sq, _sa, _sc, r);
      }
      const f = u.floor;
      const above = _sq.x * f.x + _sq.y * f.y + _sq.z * f.z - f.w;
      if (above < 0) _sq.addScaledVector(_sa.set(f.x, f.y, f.z), -above);
      if (this.body) this.outOfBody(_sq);
      // (As far as the shader would push the point itself: none of it where the hair leaves the head.)
      const p0 = Math.min(1, Math.max(0, S[o + 6] / 0.3));
      _sq.sub(_sb).multiplyScalar(p0 * p0 * (3 - 2 * p0));
      // (What the link's own share of the point would have to move, for the point to clear.)
      const share = Math.max(0.5, this.sampleShare[i]);
      const need = _sq.length() / share;
      if (need > _pushLen[link]) {
        _pushLen[link] = need;
        _pushT[link].copy(_sq).multiplyScalar(1 / share);
      }
    }
    // (Spread to the links round each, a little less: a point of the hair is carried by up to four links,
    // and moved out by only the one that found it deep, it was moved only part of the way, and the rest
    // of it was pushed out vertex by vertex, flattened against what it lay in. Not lying down for the
    // hair in front: laid down the chest it rests on the body along all its length, and carried up off
    // it by the link above it stood off the chest.)
    for (let l = 0; l < nl; l++) _pushW[l].copy(_pushT[l]);
    for (let l = 0; l < nl; l++) {
      const k = Math.floor(l / L), j = l % L;
      const spread = this.spec.front[k] ? 0.6 * (1 - lying) : 0.6;
      let best = _pushT[l].lengthSq();
      const near = (m: number) => {
        const d = _pushW[m].lengthSq() * spread * spread;
        if (d > best) {
          best = d;
          _pushT[l].copy(_pushW[m]).multiplyScalar(spread);
        }
      };
      if (j > 0) near(l - 1);
      if (j < L - 1) near(l + 1);
      if (k > 0 && this.spec.joined[k - 1]) near(l - L);
      if (k + 1 < this.n && this.spec.joined[k]) near(l + L);
    }
    for (let l = 0; l < nl; l++) {
      const now = this.pushNow[l], want = _pushT[l];
      // (Never more than a few centimetres: deeper than that the chains are wrong, not the hair round them.)
      if (want.lengthSq() > RIG_PUSH * RIG_PUSH) want.setLength(RIG_PUSH);
      // (Nor, lying down, the long hair behind that lies under the body: see collide.)
      if (this.onBack > 0 && l % L > 0 && !this.spec.front[Math.floor(l / L)] && this.pinned) want.multiplyScalar(1 - this.onBack);
      // Out at once, as far as it must; back in slowly, as it clears.
      if (want.lengthSq() >= now.lengthSq()) now.copy(want);
      else now.lerp(want, ease);
      u.push[l].set(now.x, now.y, now.z, 0);
    }
  }

  /**
   * Move `q` (head space) out of the clothed body where the chest carries it (see HairRigBody), to a
   * couple of millimetres inside the cloth (hair laid on the cloth at rest is never moved).
   */
  private outOfBody(q: THREE.Vector3): void {
    const body = this.body!;
    _bw.copy(q).applyMatrix4(_m).applyMatrix4(_chestInv);
    _bw.x += body.chest[0];
    _bw.y += body.chest[1];
    _bw.z += body.chest[2];
    if (Math.abs(_bw.x) > body.half || _bw.y < body.low || _bw.y > body.high) return;
    const d = body.distance(_bw.x, _bw.y, _bw.z);
    if (d >= -RIG_INSIDE) return;
    // (Deep inside, the way out is not known: left as it is, out of sight.)
    if (d < -0.05) return;
    const e = 0.004;
    _bg.set(
      body.distance(_bw.x + e, _bw.y, _bw.z) - body.distance(_bw.x - e, _bw.y, _bw.z),
      body.distance(_bw.x, _bw.y + e, _bw.z) - body.distance(_bw.x, _bw.y - e, _bw.z),
      body.distance(_bw.x, _bw.y, _bw.z + e) - body.distance(_bw.x, _bw.y, _bw.z - e),
    );
    if (_bg.lengthSq() < 1e-12) return;
    // (Out onto the cloth, a hair's breadth clear of it: the hair between samples dipped back in.)
    _bw.addScaledVector(_bg.normalize(), RIG_INSIDE - d);
    _bw.x -= body.chest[0];
    _bw.y -= body.chest[1];
    _bw.z -= body.chest[2];
    q.copy(_bw).applyMatrix4(this.chest.matrixWorld).applyMatrix4(_inv);
  }

  /** The proxies at step `step` of `steps` through this frame; `keep`: and remember them as where they were. */
  private capsAtStep(step: number, steps: number, keep: boolean): void {
    for (let c = 0; c < this.capsW.length; c++) {
      const w = this.capsW[c], was = this.capsWas[c], at = this.capsAt[c];
      if (keep) {
        was.a.copy(w.a);
        was.b.copy(w.b);
      }
      at.a.lerpVectors(was.a, w.a, keep ? 1 : (step + 1) / steps);
      at.b.lerpVectors(was.b, w.b, keep ? 1 : (step + 1) / steps);
      at.r = w.r;
    }
  }

  /**
   * Neighbouring chains of one sheet stay near their rest spacing, so the sheet bends as one, never
   * tearing or crossing. (Not across the diagonals: a turn of the head shears the fall as it twists at
   * the nape, and held square it stood side-on and opened at the back.)
   */
  private hold(s: number, apart: number): void {
    for (let k = 0; k + 1 < this.n; k++) {
      for (let j = 1; j <= L; j++) {
        // (Across a parting the two sheets are let go only so far, standing: turned far, the head carried the
        // front sheet round and the back sheet's edge away from it, and a hole opened through to the back over
        // the shoulder blade. Lying down, or a sheet swept back by a hand, they part as they must.)
        const across = this.parting[k * (L + 1) + j];
        const rest = across >= 0 && apart > 0 ? across : this.spacing[k * (L + 1) + j];
        if (rest < 0) continue;
        if (across >= 0 && (this.tuck[k] > 0 || this.tuck[k + 1] > 0)) continue;
        const a = this.p[k * (L + 1) + j], b = this.p[(k + 1) * (L + 1) + j];
        _e.subVectors(b, a);
        const d = _e.length();
        const lo = across >= 0 ? 0 : rest * 0.85 * s, hi = across >= 0 ? (rest * RIG_PART + 0.01 / apart) * s : rest * 1.12 * s + 0.003 * s;
        const want = d > hi ? hi : d < lo ? lo : d;
        if (want === d || d < 1e-9) continue;
        _e.multiplyScalar((d - want) / d / 2);
        a.add(_e);
        b.sub(_e);
      }
    }
    // (And each link its length again.)
    for (let k = 0; k < this.n; k++) {
      for (let j = 1; j <= L; j++) {
        const i = k * (L + 1) + j;
        _e.subVectors(this.p[i], this.p[i - 1]);
        const l = _e.length();
        if (l > 1e-9) this.p[i].copy(this.p[i - 1]).addScaledVector(_e, this.len[k * L + j - 1] / l);
      }
    }
  }

  /**
   * Whether chain `k` is long hair behind, lying under the body on the back (see collide). Its bend is
   * kept before it is put there, never after: turned back out after, it went out past the shoulder again.
   * (Not on the side: there the back lies open, and the hair falls off the head onto the mattress, kept
   * out of the body as standing; under the body there, it was pinned to the back and the shoulder's wall,
   * which runs up and down on the side, let it lie through the upper arm and chest as a flat cape.)
   */
  private underBody(k: number): boolean {
    return this.onBack > 0.5 && !this.spec.front[k] && this.pinned;
  }

  /**
   * Keep each link of chain `k` from bending further from the link above it than the style allows
   * (beyond its bend at rest): turned back toward it about their common joint, the link keeping its length.
   */
  private unfold(k: number): void {
    const most = this.spec.style.bend ?? 1.2;
    const o = k * (L + 1);
    for (let j = 2; j <= L; j++) {
      const a = this.p[o + j - 2], b = this.p[o + j - 1], c = this.p[o + j];
      _a.subVectors(b, a);
      _b.subVectors(c, b);
      const la = _a.length(), lb = _b.length();
      if (la < 1e-9 || lb < 1e-9) continue;
      _a.multiplyScalar(1 / la);
      _b.multiplyScalar(1 / lb);
      const limit = this.restBend[k * L + j - 1] + most;
      const angle = Math.acos(Math.max(-1, Math.min(1, _a.dot(_b))));
      if (angle <= limit) continue;
      // (Straight back on itself the way round is not known: bent no further than the limit along whatever side it leans.)
      _c.copy(_b).addScaledVector(_a, -_a.dot(_b));
      if (_c.lengthSq() < 1e-12) continue;
      _c.normalize();
      c.copy(b).addScaledVector(_a, Math.cos(limit) * lb).addScaledVector(_c, Math.sin(limit) * lb);
    }
  }

  /** Keep the joints of chain `k` (and the middles of its links) out of the head, the body, and a pillow. */
  private collide(k: number, s: number, lying: number, floorY: number, steps: number): void {
    _c.copy(this.centre).applyMatrix4(_m);
    const front = this.spec.front[k];
    const fr = this.inFront(k);
    const style = this.spec.style;
    const nc = this.capsAt.length;
    const root = this.p[k * (L + 1)];
    const reach = this.reach[k] * s;
    // (A proxy beyond the chain's reach from its root is never touched: skipped.)
    for (let c = 0; c < nc; c++) {
      const w = this.capsAt[c];
      this.far[c] = distanceToSegment(root, w.a, w.b) > reach + w.r * this.room[(k * (L + 1) + L) * nc + c] + 0.01 ? 1 : 0;
    }
    for (let j = 1; j <= L; j++) {
      const i = k * (L + 1) + j;
      const p = this.p[i];
      let hit = false, still = false;
      _e.subVectors(p, _c);
      const d = _e.length();
      const headR = this.spec.radius * s * this.headRoom[i];
      if (d < headR) {
        p.copy(_c).addScaledVector(_e, headR / Math.max(d, 1e-6));
        hit = true;
      }
      // (Lying on the back, the long hair behind is under the body below the nape, out of sight: kept out
      // of the shoulders and the back it could go nowhere but out to the side, over the mattress.)
      const under = j >= 2 && this.underBody(k);
      for (let c = 0; c < nc && !under; c++) {
        if (this.far[c]) continue;
        // (Hair swept back by a raised hand goes over the arm raised under it, back over the shoulder:
        // caught in front of the arm, it was held out in front of the chest.)
        if (this.tuck[k] > 0.25 && this.capsules[c].arm) continue;
        const w = this.capsAt[c];
        const r = w.r * this.room[i * nc + c];
        // (And over the shoulder's top: pushed out of it every way, it was held in front of it.)
        const over = this.tuck[k] > 0.25 && c === this.bar;
        const out = (q: THREE.Vector3): boolean =>
          this.capsules[c].arm ? pushAlong(q, w.a, w.b, r, _fwd, fr ? 1 : -1) : over ? pushAlong(q, w.a, w.b, r, _chestUp, 1) : pushOutOfCapsule(q, w.a, w.b, r);
        // The middle of the link first (a link can cut across a shoulder with both its ends clear): what
        // the middle lies in, the end is moved out by twice over.
        _a.addVectors(p, this.p[i - 1]).multiplyScalar(0.5);
        _b.copy(_a);
        if (out(_b)) {
          p.addScaledVector(_b.sub(_a), 2);
          hit = true;
          still ||= Boolean(this.capsules[c].arm);
        }
        if (out(p)) {
          hit = true;
          still ||= Boolean(this.capsules[c].arm);
        }
      }
      // Hair hanging in front of the shoulders stays in front of them, and hair behind, behind: it never
      // swings up over a shoulder and drops down the other side (the chains would then stay there).
      if (j >= 2 && this.bar >= 0 && Math.abs(this.side[i]) > 0.01 && fr === this.side[i] > 0) {
        const w = this.capsAt[this.bar];
        _a.addVectors(w.a, w.b).multiplyScalar(0.5);
        const d = _fwd.dot(_b.subVectors(p, _a));
        // (Eased off as a raised hand sweeps the hair back over the shoulder.)
        const lim = 0.3 * this.side[i] * s * Math.max(0, 1 - 2 * this.tuck[k]);
        if (front ? d < lim : d > lim) {
          p.addScaledVector(_fwd, lim - d);
          hit = true;
        }
      }
      // Leaning back, the hair behind lies on the backrest, never through it.
      if (this.restW > 0 && !front) {
        const d = _fwd.dot(_b.subVectors(p, _chestP));
        if (d < this.backD) {
          p.addScaledVector(_fwd, (this.backD - d) * this.restW);
          hit = true;
        }
      }
      // (A bob's hair in front too: on the side the head is turned to, it went down beside the neck into the
      // pillow and was flattened there, vertex by vertex, into torn shards. Long hair in front lies down the chest.)
      if (lying > 0 && (!front || style.short) && p.y < floorY) {
        p.y += (floorY - p.y) * lying;
        hit = true;
      }
      // Keep the link's length (pushed out, a joint slides round what it lies on).
      _e.subVectors(p, this.p[i - 1]);
      const l = _e.length();
      if (l > 1e-9) p.copy(this.p[i - 1]).addScaledVector(_e, this.len[k * L + j - 1] / l);
      // (The hair in front too, lying on the back, lies on the chest and the tops of the shoulders, no
      // more than a few centimetres past the shoulder joints: let go, it spread out over the mattress
      // beside the shoulders as flat wings.)
      // (Swept back over the shoulder by a raised hand, likewise: wrapping round the shoulder's top, the
      // hair went out past it, sideways, as the arm came up.)
      if (under || (front && j >= 2 && ((this.onBack > 0.5 && this.pinned) || this.tuck[k] > 0.25))) {
        // (And no wider than the shoulder joints: carried round by a turned head it went out into the arm.
        // The link is turned in, not slid in and shortened: the hair is drawn at its own length along it,
        // and a link chopped short pointing out still drew it out past the shoulder.)
        let most = Infinity;
        for (let c = 0; c < nc; c++) if (this.capsules[c].arm) most = Math.min(most, Math.abs(_right.dot(_a.subVectors(this.capsAt[c].a, _chestP))));
        if (Number.isFinite(most)) {
          most = Math.max(0, most + (front ? 0.035 : -0.02) * s);
          const across = _right.dot(_a.subVectors(p, _chestP));
          if (Math.abs(across) > most) {
            const q = this.p[i - 1];
            const len = this.len[k * L + j - 1];
            const wall = Math.sign(across) * most;
            // (How far across the link may go: to the wall, or no further out than the joint above it.)
            const was = _right.dot(_a.subVectors(q, _chestP));
            const side = Math.abs(was) >= most ? 0 : Math.max(-len, Math.min(len, wall - was));
            // (On along the way the link above goes, never back up toward the head.)
            _e.subVectors(q, this.p[i - 2]);
            _e.addScaledVector(_right, -_right.dot(_e));
            if (_e.lengthSq() < 1e-12) _e.copy(_chestDown);
            _e.addScaledVector(_right, -_right.dot(_e)).normalize();
            p.copy(q).addScaledVector(_right, side).addScaledVector(_e, Math.sqrt(Math.max(0, len * len - side * side)));
            hit = true;
          }
        }
      }
      // Touching, the hair is slowed (it rubs on what it lies on); struck by a swinging arm, stilled,
      // so it is carried aside rather than flung.
      // (Slowed against the body, not the world: dragged back to a standstill in the world, the hair
      // touching the chest trailed behind a steady walk as if in a gale.)
      if (hit && steps > 0) this.prev[i].lerp(_v.copy(p).addScaledVector(this.frame[k], -this.hWas), still ? 0.85 : 0.5);
    }
  }
}

const _bw = new THREE.Vector3();
const _bg = new THREE.Vector3();
const _chestInv = new THREE.Matrix4();
/** How far inside the clothed body hair may lie before it is moved out of it (body metres). */
const RIG_INSIDE = 0.001;
const _pushT = Array.from({ length: RIG_CHAINS * RIG_LINKS }, () => new THREE.Vector3());
const _pushW = Array.from({ length: RIG_CHAINS * RIG_LINKS }, () => new THREE.Vector3());
const _pushLen = new Float32Array(RIG_CHAINS * RIG_LINKS);
const _sa = new THREE.Vector3();
const _sb = new THREE.Vector3();
const _sc = new THREE.Vector3();
const _sq = new THREE.Vector3();
const _sv = new THREE.Vector3();
const _fwdH = new THREE.Vector3();
const _sQ = new THREE.Quaternion();

/**
 * Bend one point of the hair (head space) as the shader does, before any push, into `out`.
 * Returns how far the point is hair in front (+1) or behind (-1). No allocation: for every frame.
 */
function bendSample(u: HairRigUniforms, k0: number, k1: number, share: number, h: number, x: number, y: number, z: number, out: THREE.Vector3): number {
  out.set(0, 0, 0);
  let front = 0;
  for (let n = 0; n < 2; n++) {
    const weight = n === 0 ? 1 - share : share;
    if (weight <= 0) continue;
    const k = Math.round(n === 0 ? k0 : k1);
    const e = u.ends[k >> 2].getComponent(k & 3);
    front += weight * (e < 0 ? 1 : -1);
    const f = (h / Math.max(1e-4, Math.abs(e))) * L;
    const g = Math.min(L - 1, Math.max(0, f - 0.5));
    const j0 = Math.min(L - 2, Math.floor(g));
    let t = g - j0;
    t = t * t * (3 - 2 * t);
    let a = Math.min(1, Math.max(0, f / 0.6));
    a = a * a * (3 - 2 * a);
    out.x += weight * (1 - a) * x;
    out.y += weight * (1 - a) * y;
    out.z += weight * (1 - a) * z;
    for (let m = 0; m < 2; m++) {
      const j = j0 + m;
      const w = weight * a * (m === 0 ? 1 - t : t);
      if (w <= 0) continue;
      const qa = u.links[(k * L + j) * 2], ta = u.links[(k * L + j) * 2 + 1];
      _sv.set(x, y, z).applyQuaternion(_sQ.set(qa.x, qa.y, qa.z, qa.w));
      out.x += w * (_sv.x + ta.x);
      out.y += w * (_sv.y + ta.y);
      out.z += w * (_sv.z + ta.z);
    }
  }
  return front;
}

/** One link's weights at `f` links down its chain: [the first link, the second, its share, how far from the head's own pose]. */
function linkAt(f: number): [number, number, number, number] {
  const g = Math.min(L - 1, Math.max(0, f - 0.5));
  const j0 = Math.min(L - 2, Math.floor(g));
  let t = g - j0;
  t = t * t * (3 - 2 * t);
  const a = Math.min(1, Math.max(0, f / 0.6));
  return [j0, j0 + 1, t, a * a * (3 - 2 * a)];
}

/** The same skinning the shader does, for one point (head space): for tests and measuring. Allocates: never per frame. */
export function deformHairPoint(u: HairRigUniforms, rig: [number, number, number, number], p: THREE.Vector3, out: THREE.Vector3, turn?: THREE.Quaternion): THREE.Vector3 {
  out.set(0, 0, 0);
  const qSum = new THREE.Vector4(0, 0, 0, 0);
  const ref = new THREE.Vector4();
  const q = new THREE.Quaternion();
  const v = new THREE.Vector3();
  const add4 = (x: THREE.Vector4, w: number) => {
    // (Turns are summed in one hemisphere, or two near-opposite ones cancel out.)
    const sign = ref.lengthSq() > 0 && ref.dot(x) < 0 ? -1 : 1;
    if (ref.lengthSq() === 0) ref.copy(x);
    qSum.addScaledVector(x, w * sign);
  };
  const ends = (k: number) => Math.abs(u.ends[k >> 2].getComponent(k & 3));
  let front = 0;
  for (const [index, weight] of [[rig[0], 1 - rig[2]], [rig[1], rig[2]]] as const) {
    if (weight <= 0) continue;
    const k = Math.round(index);
    const f = (rig[3] / Math.max(1e-4, ends(k))) * L;
    front += weight * (u.ends[k >> 2].getComponent(k & 3) < 0 ? 1 : -1);
    const [j0, j1, t, a] = linkAt(f);
    out.addScaledVector(p, weight * (1 - a));
    add4(new THREE.Vector4(0, 0, 0, 1), weight * (1 - a));
    for (const [j, w] of [[j0, 1 - t], [j1, t]] as const) {
      const qa = u.links[(k * L + j) * 2], ta = u.links[(k * L + j) * 2 + 1];
      const pu = u.push[k * L + j];
      v.copy(p).applyQuaternion(q.set(qa.x, qa.y, qa.z, qa.w)).add(new THREE.Vector3(ta.x + pu.x, ta.y + pu.y, ta.z + pu.z));
      out.addScaledVector(v, weight * a * w);
      add4(qa, weight * a * w);
    }
  }
  if (turn) turn.set(qSum.x, qSum.y, qSum.z, qSum.w).normalize();
  // What the chains leave a little into a body proxy (the hair round a chain reaches further than its
  // middle) is eased out of it, as far down the hair as it hangs free; lying down, the hair behind is kept
  // above the pillow.
  const p0 = Math.min(1, Math.max(0, rig[3] / 0.3));
  const push = p0 * p0 * (3 - 2 * p0);
  if (push > 0) {
    const q = out.clone();
    const a = new THREE.Vector3(), b = new THREE.Vector3();
    const fwd = new THREE.Vector3(u.fwd.x, u.fwd.y, u.fwd.z);
    for (let c = 0; c < RIG_CAPSULES; c++) {
      const ca = u.caps[c * 2], cb = u.caps[c * 2 + 1];
      if (cb.w < 0.5) continue;
      a.set(ca.x, ca.y, ca.z);
      b.set(cb.x, cb.y, cb.z);
      // (At a cheek, only as far out as the point lay at rest: its round is at the skin, so a lock
      // swung in at the face stays on it, while hair laid against the cheek at rest is left where it was.)
      const was = q.clone();
      if (cb.w > 2.5) pushOutOfCapsule(q, a, b, Math.min(ca.w + RIG_SKIN, distanceToSegment(p, a, b)));
      else if (cb.w > 1.5) pushAlong(q, a, b, ca.w + RIG_SKIN, fwd, Math.abs(front) < 0.2 ? 0 : Math.sign(front));
      else pushOutOfCapsule(q, a, b, ca.w + RIG_SKIN);
      const moved = q.distanceTo(was);
      if (moved > RIG_DEEP) q.lerpVectors(was, q, Math.max(0, (2 * RIG_DEEP - moved) / RIG_DEEP));
    }
    const f = u.floor;
    const above = q.x * f.x + q.y * f.y + q.z * f.z - f.w;
    if (above < 0) q.addScaledVector(v.set(f.x, f.y, f.z), -above);
    out.lerp(q, push);
  }
  return out;
}

/**
 * Hang the chains in a style's hair and bind each vertex to them: returns the chains' rest joints and,
 * per mesh, each vertex's `hairRig` (two neighbouring chains, the share of the second, and how far down
 * the hanging hair it lies, 0 where it leaves the head to 1 at the lowest hem).
 *
 * `hanging`: hair falling round the head from `from` down, cut from a combed surface: `col` is where
 * each vertex lies round it (`Ribbon.col`; NaN where unknown, as on the solid hair under the locks,
 * which takes the nearest lock's), and `parting` where the hair parts over the shoulder, if it does.
 * The chains are spread across it, the hair either side of a parting on chains of its own.
 * `tail`: hair falling from one place (a ponytail from its tie): one chain down the tail, and only
 * the vertices `free` marks move.
 */
export function fitRig(
  kind: "hanging" | "tail",
  meshes: { positions: ArrayLike<number>; free?: ArrayLike<number>; col?: ArrayLike<number> }[],
  from: number,
  options: { root?: V3; parting?: number } = {},
): { chains: V3[][]; ends: number[]; front: boolean[]; joined: boolean[]; rig: Float32Array[]; samples: Float32Array } {
  const AXIS_Z = -0.014;
  const rig = meshes.map((m) => new Float32Array((m.positions.length / 3) * 4));
  if (kind === "tail") {
    let lowest = Infinity;
    for (const m of meshes) for (let i = 0; i < m.positions.length / 3; i++) if (m.free?.[i]) lowest = Math.min(lowest, m.positions[i * 3 + 1]);
    const top = options.root ? options.root[1] : from;
    const length = Math.max(0.03, top - lowest);
    const sums = Array.from({ length: L + 1 }, () => new Float64Array(4));
    meshes.forEach((m, mi) => {
      for (let i = 0; i < m.positions.length / 3; i++) {
        const free = m.free?.[i] ?? 0;
        const h = free ? Math.min(1, Math.max(0, (top - m.positions[i * 3 + 1]) / length)) : 0;
        rig[mi].set([0, 0, 0, h], i * 4);
        if (!free) continue;
        const j = Math.round(h * L);
        if (Math.abs(h * L - j) > 0.2) continue;
        for (let a = 0; a < 3; a++) sums[j][a] += m.positions[i * 3 + a];
        sums[j][3] += 1;
      }
    });
    const r0 = options.root ?? [0, top, -0.1];
    const chain: V3[] = [r0];
    for (let j = 1; j <= L; j++) {
      const s = sums[j];
      const prev = chain[j - 1];
      chain.push(s[3] > 0 ? [s[0] / s[3], s[1] / s[3], s[2] / s[3]] : [prev[0], prev[1] - length / L, prev[2]]);
    }
    return { chains: [chain], ends: [1], front: [false], joined: [false], rig, samples: pickSamples(meshes, rig, [1], 1) };
  }
  let lowest = from;
  for (const m of meshes) for (let i = 1; i < m.positions.length; i += 3) lowest = Math.min(lowest, m.positions[i]);
  const length = Math.max(0.05, from - lowest - 0.004);
  // Where each vertex lies round the hair: as combed, or the nearest lock's, or (far from any) by its direction from the axis.
  const grid = new Map<string, number[]>();
  const CELL = 0.01;
  const keyOf = (x: number, y: number, z: number) => `${Math.floor(x / CELL)},${Math.floor(y / CELL)},${Math.floor(z / CELL)}`;
  for (const m of meshes) {
    if (!m.col) continue;
    for (let i = 0; i < m.positions.length / 3; i += 2) {
      if (!Number.isFinite(m.col[i])) continue;
      const key = keyOf(m.positions[i * 3], m.positions[i * 3 + 1], m.positions[i * 3 + 2]);
      let cell = grid.get(key);
      if (!cell) grid.set(key, (cell = []));
      cell.push(m.positions[i * 3], m.positions[i * 3 + 1], m.positions[i * 3 + 2], m.col[i]);
    }
  }
  // The chains across the hair: one down the middle of the back, then out either side; where the hair
  // parts over the shoulder, two either side of the parting, each on its own sheet.
  const parting = options.parting;
  const parted = parting !== undefined && Number.isFinite(parting) && parting > 0.2 && parting < 0.85;
  const half = parted ? [0, parting * 0.5, parting - 0.07, parting + 0.07, Math.min(0.95, (parting + 0.07 + 1) / 2 + 0.06)] : [0, 0.25, 0.5, 0.74, 0.95];
  const at = [...half.slice(1).reverse().map((t) => -t), ...half];
  const C = at.length;
  const joined = at.map((t, k) => k + 1 < C && !(parted && Math.min(Math.abs(t), Math.abs(at[k + 1])) < parting! && Math.max(Math.abs(t), Math.abs(at[k + 1])) > parting!));
  const front = at.map((t) => Math.abs(t) > (parted ? parting! : 0.6));
  // (Smoothed over the locks within a few centimetres, on the same side of a parting: where the
  // columns crowd together, as they do beside the face, the combed place round the head changes fast across
  // a lock, and its two edges were bent by different chains and torn apart.)
  const R = 0.025;
  const colOf = (m: (typeof meshes)[number], i: number): number => {
    const known = m.col?.[i];
    const has = known !== undefined && Number.isFinite(known);
    const x = m.positions[i * 3], y = m.positions[i * 3 + 1], z = m.positions[i * 3 + 2];
    const fore = has && parted && Math.abs(known) > parting!;
    let best = Infinity, col = NaN, sum = 0, weight = 0;
    const cx = Math.floor(x / CELL), cy = Math.floor(y / CELL), cz = Math.floor(z / CELL);
    for (let a = -2; a <= 2; a++) for (let b = -2; b <= 2; b++) for (let c = -2; c <= 2; c++) {
      const cell = grid.get(`${cx + a},${cy + b},${cz + c}`);
      if (!cell) continue;
      for (let q = 0; q < cell.length; q += 4) {
        const d2 = (cell[q] - x) ** 2 + (cell[q + 1] - y) ** 2 + (cell[q + 2] - z) ** 2;
        if (d2 < best) {
          best = d2;
          col = cell[q + 3];
        }
        if (!has || d2 >= R * R || (parted && Math.abs(cell[q + 3]) > parting! !== fore)) continue;
        const w = 1 - Math.sqrt(d2) / R;
        sum += cell[q + 3] * w;
        weight += w;
      }
    }
    if (has) return weight > 0 ? sum / weight : known;
    if (Number.isFinite(col)) return col;
    const az = Math.abs(Math.atan2(x, z - AXIS_Z));
    return (x >= 0 ? 1 : -1) * (1 - Math.min(1, Math.max(0, (az - 0.8) / (Math.PI + 0.06 - 0.8))));
  };
  const bind = (col: number): [number, number, number] => {
    if (col <= at[0]) return [0, 1, 0];
    if (col >= at[C - 1]) return [C - 2, C - 1, 1];
    let k = 0;
    while (k < C - 2 && col > at[k + 1]) k++;
    const f = (col - at[k]) / (at[k + 1] - at[k]);
    // (Across a parting the two sheets meet only over a narrow band, where the locks there end short of the shoulder.)
    const e = joined[k] ? f : Math.min(1, Math.max(0, (f - 0.3) / 0.4));
    return [k, k + 1, e * e * (3 - 2 * e)];
  };
  const hs: Float32Array[] = [];
  meshes.forEach((m, mi) => {
    const count = m.positions.length / 3;
    const hm = new Float32Array(count);
    for (let i = 0; i < count; i++) {
      const y = m.positions[i * 3 + 1];
      const h = Math.min(1, Math.max(0, (from - y) / length));
      const [k0, k1, w] = bind(colOf(m, i));
      rig[mi].set([k0, k1, w, h], i * 4);
      hm[i] = h;
    }
    hs.push(hm);
  });
  // Each chain down the middle of its hair (the locks, weighted by how much each follows it).
  const lockMesh = meshes[0];
  const lockRig = rig[0];
  const weightOf = (i: number, k: number) => (lockRig[i * 4] === k ? 1 - lockRig[i * 4 + 2] : 0) + (lockRig[i * 4 + 1] === k ? lockRig[i * 4 + 2] : 0);
  const chains: V3[][] = [];
  const ends: number[] = [];
  for (let k = 0; k < C; k++) {
    let end = 0;
    for (let i = 0; i < lockMesh.positions.length / 3; i++) if (weightOf(i, k) > 0.5) end = Math.max(end, hs[0][i]);
    end = Math.max(end, 0.05);
    ends.push(end);
    const sums = Array.from({ length: L + 1 }, () => new Float64Array(4));
    const win = (0.5 * end) / L;
    for (let i = 0; i < lockMesh.positions.length / 3; i++) {
      const w = weightOf(i, k);
      if (w < 0.25) continue;
      const h = hs[0][i], y = lockMesh.positions[i * 3 + 1];
      let j = Math.round((h / end) * L);
      if (h <= 0) j = y < from + 0.01 ? 0 : -1;
      else if (Math.abs((h / end) * L - j) * (end / L) > win * (j === 0 ? 0.4 : 1)) j = -1;
      if (j < 0 || j > L) continue;
      for (let a = 0; a < 3; a++) sums[j][a] += lockMesh.positions[i * 3 + a] * w * w;
      sums[j][3] += w * w;
    }
    const ang = Math.PI * (1 - Math.abs(at[k])) * 0.9 + 0.3;
    const chain: V3[] = [];
    for (let j = 0; j <= L; j++) {
      const s = sums[j];
      if (s[3] > 1) chain.push([s[0] / s[3], s[1] / s[3], s[2] / s[3]]);
      else if (j === 0) chain.push([Math.sign(at[k]) * Math.sin(ang) * 0.075, from, AXIS_Z + Math.cos(ang) * 0.085]);
      else {
        const p = chain[j - 1];
        chain.push([p[0], p[1] - (end * length) / L, p[2]]);
      }
    }
    chains.push(chain);
  }
  return { chains, ends, front, joined, rig, samples: pickSamples(meshes, rig, ends, C) };
}

/**
 * A few points of the hair for each link, spread over the hair that follows it (see HairRigSpec.samples):
 * eight numbers each, where it lies and its `hairRig`.
 */
function pickSamples(meshes: { positions: ArrayLike<number> }[], rig: Float32Array[], ends: number[], chains: number): Float32Array {
  // (Enough per link that the hair between two chains, cutting across a shoulder, is caught too.)
  const PER = [16, 10];
  const out: number[] = [];
  meshes.forEach((m, mi) => {
    const r = rig[mi];
    const buckets: number[][] = Array.from({ length: chains * L }, () => []);
    for (let i = 0; i < m.positions.length / 3; i++) {
      const h = r[i * 4 + 3];
      if (h < 0.08) continue;
      const k = Math.round(r[i * 4 + 2] >= 0.5 ? r[i * 4 + 1] : r[i * 4]);
      if (k < 0 || k >= chains) continue;
      const [j0, j1, t] = linkAt((h / Math.max(1e-4, ends[k] ?? 1)) * L);
      buckets[k * L + (t < 0.5 ? j0 : j1)].push(i);
    }
    const per = PER[Math.min(mi, PER.length - 1)];
    for (const b of buckets) {
      const n = Math.min(per, b.length);
      for (let q = 0; q < n; q++) {
        const i = b[Math.floor(((q + 0.5) * b.length) / n)];
        out.push(m.positions[i * 3], m.positions[i * 3 + 1], m.positions[i * 3 + 2], r[i * 4], r[i * 4 + 1], r[i * 4 + 2], r[i * 4 + 3], 0);
      }
    }
  });
  return new Float32Array(out);
}

/** The vertex shader's part: declarations (after <common>). */
export const RIG_DECLARE = `
attribute vec4 hairRig;
uniform vec4 uRigLink[${RIG_CHAINS * RIG_LINKS * 2}];
uniform vec4 uRigPush[${RIG_CHAINS * RIG_LINKS}];
uniform vec4 uRigEnd[${Math.ceil(RIG_CHAINS / 4)}];
uniform vec4 uRigFloor;
uniform vec4 uRigCaps[${RIG_CAPSULES * 2}];
uniform vec4 uRigFwd;
vec3 hairRigPos;
float hairRigFront;
vec4 hairRigQ;
vec4 hairRigRef;
vec3 rigTurn(vec4 q, vec3 v) { return v + 2.0 * cross(q.xyz, cross(q.xyz, v) + q.w * v); }
void rigAddQ(vec4 q, float w) {
  if (dot(hairRigRef, hairRigRef) == 0.0) hairRigRef = q;
  hairRigQ += (dot(hairRigRef, q) < 0.0 ? -w : w) * q;
}
void rigChain(int k, float weight, vec3 p) {
  vec4 e = uRigEnd[k / 4];
  int slot = k - (k / 4) * 4;
  float end = slot == 0 ? e.x : slot == 1 ? e.y : slot == 2 ? e.z : e.w;
  hairRigFront += weight * (end < 0.0 ? 1.0 : -1.0);
  float f = hairRig.w / max(abs(end), 1e-4) * ${L.toFixed(1)};
  float g = clamp(f - 0.5, 0.0, ${(L - 1).toFixed(1)});
  int j0 = min(${L - 2}, int(floor(g)));
  float t = smoothstep(0.0, 1.0, g - float(j0));
  float a = smoothstep(0.0, 0.6, f);
  hairRigPos += weight * (1.0 - a) * p;
  rigAddQ(vec4(0.0, 0.0, 0.0, 1.0), weight * (1.0 - a));
  for (int i = 0; i < 2; i++) {
    int j = j0 + i;
    float w = weight * a * (i == 0 ? 1.0 - t : t);
    vec4 q = uRigLink[(k * ${L} + j) * 2];
    vec3 o = uRigLink[(k * ${L} + j) * 2 + 1].xyz;
    hairRigPos += w * (rigTurn(q, p) + o + uRigPush[k * ${L} + j].xyz);
    rigAddQ(q, w);
  }
}
float rigDist(vec3 p, vec3 a, vec3 b) {
  vec3 e = b - a;
  float t = clamp(dot(p - a, e) / max(dot(e, e), 1e-12), 0.0, 1.0);
  return length(p - (a + e * t));
}
float rigShallow(float depth) {
  return depth <= ${RIG_DEEP.toFixed(4)} ? depth : depth * max(0.0, (${(2 * RIG_DEEP).toFixed(4)} - depth) / ${RIG_DEEP.toFixed(4)});
}
vec3 rigOut(vec3 p, vec3 a, vec3 b, float r) {
  vec3 e = b - a;
  float t = clamp(dot(p - a, e) / max(dot(e, e), 1e-12), 0.0, 1.0);
  vec3 d = p - (a + e * t);
  float l = length(d);
  return l < r ? p + (l > 1e-9 ? d / l : vec3(0.0, 0.0, 1.0)) * rigShallow(r - l) : p;
}
vec3 rigAlong(vec3 p, vec3 a, vec3 b, float r, vec3 dir, float sgn) {
  vec3 e = b - a;
  float l2 = max(dot(e, e), 1e-12);
  float t = clamp(dot(p - a, e) / l2, 0.0, 1.0);
  vec3 w = p - (a + e * t);
  if (dot(w, w) >= r * r) return p;
  vec3 n = e / sqrt(l2);
  w -= n * dot(w, n);
  vec3 d = dir - n * dot(dir, n);
  float dd = dot(d, d);
  if (dd < 1e-6) return p;
  float wd = dot(w, d);
  float sg = abs(sgn) < 0.2 ? (wd >= 0.0 ? 1.0 : -1.0) : sign(sgn);
  float s = (-wd + sg * sqrt(max(0.0, wd * wd - dd * (dot(w, w) - r * r)))) / dd;
  return p + dir * sign(s) * rigShallow(abs(s));
}
void hairRigDeform(vec3 p) {
  hairRigPos = vec3(0.0);
  hairRigQ = vec4(0.0);
  hairRigRef = vec4(0.0);
  hairRigFront = 0.0;
  if (hairRig.z < 1.0) rigChain(int(hairRig.x + 0.5), 1.0 - hairRig.z, p);
  if (hairRig.z > 0.0) rigChain(int(hairRig.y + 0.5), hairRig.z, p);
  hairRigQ = normalize(hairRigQ);
  float push = smoothstep(0.0, 0.3, hairRig.w);
  if (push > 0.0) {
    vec3 q = hairRigPos;
    for (int c = 0; c < ${RIG_CAPSULES}; c++) {
      vec4 ca = uRigCaps[c * 2], cb = uRigCaps[c * 2 + 1];
      if (cb.w > 2.5) q = rigOut(q, ca.xyz, cb.xyz, min(ca.w + ${RIG_SKIN.toFixed(4)}, rigDist(p, ca.xyz, cb.xyz)));
      else if (cb.w > 1.5) q = rigAlong(q, ca.xyz, cb.xyz, ca.w + ${RIG_SKIN.toFixed(4)}, uRigFwd.xyz, hairRigFront);
      else if (cb.w > 0.5) q = rigOut(q, ca.xyz, cb.xyz, ca.w + ${RIG_SKIN.toFixed(4)});
    }
    float above = dot(q, uRigFloor.xyz) - uRigFloor.w;
    if (above < 0.0) q -= uRigFloor.xyz * above;
    hairRigPos = mix(hairRigPos, q, push);
  }
}
`;
