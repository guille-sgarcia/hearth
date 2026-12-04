/**
 * Pieces that hang: an earring's hoop, drop or chain, a necklace's pendant. Each hangs from a
 * pivot on its bone (the head, the chest) and is turned, every frame, toward where a short damped
 * pendulum from that pivot points: straight down along the world's gravity at rest, whatever the
 * head or the body is doing, swinging a little when the bone carrying it moves, and kept out of
 * the body by a plane in the bone's own frame (the skin's side under a lobe, the chest under a
 * pendant).
 *
 * Cheap enough for a crowd: a few vector operations per piece per step, nothing allocated.
 */
import * as THREE from "three";

export type Hanger = {
  /** Turned about its own origin (the pin), its child piece made hanging along -Y. */
  pivot: THREE.Object3D;
  /** The pendulum's length for its swing (body metres): longer is slower. */
  length: number;
  /** In the bone's frame, the piece's direction keeps dot(direction, normal) >= min. */
  normal: THREE.Vector3;
  min: number;
  /** The pendulum: tip relative to the pivot, now and a step ago (world units). */
  tip: THREE.Vector3;
  last: THREE.Vector3;
  /** The pivot in the world at the last update, and its velocity over the update before. */
  at: THREE.Vector3;
  vel: THREE.Vector3;
  ready: number;
};

export function makeHanger(pivot: THREE.Object3D, length: number, normal: THREE.Vector3, min = 0): Hanger {
  // (What it is kept from, on the pivot too, for anyone checking it.)
  pivot.userData.keepOut = { normal: normal.clone().normalize(), min };
  return { pivot, length: Math.max(length, 0.03), normal: normal.clone().normalize(), min, tip: new THREE.Vector3(), last: new THREE.Vector3(), at: new THREE.Vector3(), vel: new THREE.Vector3(), ready: 0 };
}

/** Gravity, world metres per second squared. */
const GRAVITY = 9.8;
/** How fast a swing dies away (per second, on the velocity). */
const DRAG = 5.5;
/** The longest step taken at once; a frame is cut into steps no longer than this. */
const STEP = 1 / 120;
/**
 * A pivot that jumps further than this (world metres) in a frame, plus what a run covers in the
 * frame's time, was moved, not swung: start again. (A fixed 0.4 m reset every update of a walk at
 * a low frame rate, and nothing swung.)
 */
const JUMP = 0.3;
const RUN = 4;
/**
 * The most of the pivot's acceleration a piece feels (m/s²): a stumble, not a hitch in the frames.
 * (At 8 a pose snapped by the game, a seat or a turn, flung every hoop and pendant 40-60 degrees.)
 */
const MOST = 3;
/**
 * The most the pivot's velocity can change the piece's in one update (m/s): a pose snapped across
 * in one frame (a seat, a turn) is a push and its undoing a frame apart, each held to this, so it
 * nudges the piece a few degrees, whatever the frame rate.
 */
const KICK = 0.035;

const _pos = new THREE.Vector3();
const _scale = new THREE.Vector3();
const _q = new THREE.Quaternion();
const _qi = new THREE.Quaternion();
const _g = new THREE.Vector3();
const _acc = new THREE.Vector3();
const _v = new THREE.Vector3();
const _vel = new THREE.Vector3();
const _dir = new THREE.Vector3();
const _down = new THREE.Vector3(0, -1, 0);
const _pivotWorld = new THREE.Vector3();

/** The direction (in the bone's frame) kept off the body by the hanger's plane; true if it was moved. */
function keepOut(h: Hanger, dir: THREE.Vector3): boolean {
  const d = dir.dot(h.normal);
  if (d >= h.min) return false;
  // Onto the cone's edge: the part along the plane kept, the part across it set to `min`.
  dir.addScaledVector(h.normal, -d);
  const along = dir.length();
  if (along < 1e-6) dir.set(0, -1, 0).addScaledVector(h.normal, h.normal.y);
  dir.normalize().multiplyScalar(Math.sqrt(1 - h.min * h.min)).addScaledVector(h.normal, h.min);
  return true;
}

/**
 * Advance every hanger by `dt` seconds (0 only re-aims them, as after a pose set by hand) and turn
 * each pivot to its pendulum. The bones' world matrices are brought up to date here.
 */
export function hangAll(hangers: readonly Hanger[], dt: number): void {
  let parent: THREE.Object3D | null = null;
  for (const h of hangers) {
    const bone = h.pivot.parent;
    if (!bone) continue;
    if (bone !== parent) {
      bone.updateWorldMatrix(true, false);
      bone.matrixWorld.decompose(_pos, _q, _scale);
      _qi.copy(_q).invert();
      parent = bone;
    }
    const length = h.length * _scale.x;
    _pivotWorld.copy(h.pivot.position).applyMatrix4(bone.matrixWorld);
    const jumped = h.ready > 0 && _pivotWorld.distanceTo(h.at) > JUMP + RUN * Math.max(0, dt);
    if (h.ready === 0 || jumped) {
      // At rest: straight down the world, or as near it as the body lets it hang.
      _dir.copy(_down).applyQuaternion(_qi);
      keepOut(h, _dir);
      h.tip.copy(_dir).applyQuaternion(_q).multiplyScalar(length);
      h.last.copy(h.tip);
      h.at.copy(_pivotWorld);
      h.vel.set(0, 0, 0);
      h.ready = 1;
    } else if (dt > 0) {
      const frame = Math.min(dt, 0.1);
      // The pivot's acceleration is felt by the piece as a push the other way. Each update's
      // velocity is its own move over its own time, and the acceleration the change between two of
      // them over this one's: frames of uneven length (a hitch) then give no false kick, and a pose
      // changed once over several steps gives a push and its undoing at once, both held small.
      _vel.copy(_pivotWorld).sub(h.at).divideScalar(Math.max(dt, 1e-4));
      if (h.ready >= 2) {
        _acc.copy(_vel).sub(h.vel).divideScalar(frame);
        const most = Math.min(MOST, KICK / frame);
        if (_acc.lengthSq() > most * most) _acc.setLength(most);
      } else _acc.set(0, 0, 0);
      h.vel.copy(_vel);
      h.at.copy(_pivotWorld);
      h.ready = 2;
      const steps = Math.min(8, Math.ceil(frame / STEP));
      const step = frame / steps;
      const keep = Math.exp(-DRAG * step);
      _g.set(0, -GRAVITY, 0).sub(_acc).multiplyScalar(step * step);
      for (let i = 0; i < steps; i++) {
        _v.copy(h.tip).sub(h.last).multiplyScalar(keep);
        h.last.copy(h.tip);
        h.tip.add(_v).add(_g).setLength(length);
      }
    }
    // Into the bone's frame, out of the body, and the pivot turned to it.
    _dir.copy(h.tip).applyQuaternion(_qi).normalize();
    if (keepOut(h, _dir)) {
      h.tip.copy(_dir).applyQuaternion(_q).multiplyScalar(length);
      // (Against the body it stops: what speed it had into it is gone.)
      h.last.lerp(h.tip, 0.6);
    } else if (Math.abs(h.tip.length() - length) > 1e-9) h.tip.setLength(length);
    h.pivot.quaternion.setFromUnitVectors(_down, _dir);
  }
}
