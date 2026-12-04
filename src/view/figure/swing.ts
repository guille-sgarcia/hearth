import * as THREE from "three";

/**
 * Hair and loose cloth as pendulums.
 *
 * Each lock of hair is two weights hung in a chain from the head; each side of
 * a skirt is one weight hung from the hips. The weights live in the world, so
 * they have real inertia: they trail when the person sets off, swing through
 * when the person stops, fly outward on a turn, and bounce with each step.
 * A spring pulls each weight back to where it hangs at rest, and the links
 * keep their length, so the motion is a swing and not a stretch.
 */

type Weight = { p: THREE.Vector3; v: THREE.Vector3; rest: THREE.Vector3; home: THREE.Vector3 };

export type Chain = {
  /** Where the chain hangs from, in the anchor's own frame, and each weight below it. */
  root: THREE.Vector3;
  weights: Weight[];
  /** How far each weight is from where it would hang, in the anchor's frame. Read by the surface. */
  offsets: THREE.Vector3[];
  /** Keeps a weight out of the body: called with the offset, in the anchor's frame, to correct it. */
  limit?: (offset: THREE.Vector3) => void;
  /** Below 1 the chain is looser and slower than its neighbours; above 1, tighter. */
  soft: number;
};

export function makeChain(root: THREE.Vector3, hang: THREE.Vector3[], limit?: Chain["limit"], soft = 1): Chain {
  return {
    root,
    weights: hang.map((rest) => ({ p: new THREE.Vector3(), v: new THREE.Vector3(), rest, home: new THREE.Vector3() })),
    offsets: hang.map(() => new THREE.Vector3()),
    limit,
    soft,
  };
}

// Softer and less damped toward the free end, so the tip trails further and swings through.
const STIFF = [150, 62];
const DRAG = [8, 4.2];
const _anchor = new THREE.Vector3();
const _link = new THREE.Vector3();
const _turn = new THREE.Quaternion();
const _back = new THREE.Quaternion();
const _yAxis = new THREE.Vector3(0, 1, 0);

export class Swing {
  private started = false;
  /** Called with each update's `dt` before the chains move (the figure's clock for its other swinging pieces). */
  onUpdate: ((dt: number) => void) | null = null;
  constructor(readonly chains: Chain[]) {}

  /**
   * Advance by `dt` seconds. `place` is where the anchor is in the world,
   * `yaw` is which way the person faces, and `scale` turns the chain's metres
   * into the world's.
   */
  update(dt: number, place: THREE.Vector3, yaw: number, scale: number): void {
    this.onUpdate?.(dt);
    if (!this.chains.length) return;
    _turn.setFromAxisAngle(_yAxis, yaw);
    _back.copy(_turn).invert();
    for (const chain of this.chains) {
      for (const w of chain.weights) w.home.copy(w.rest).multiplyScalar(scale).applyQuaternion(_turn).add(place);
    }
    if (!this.started) {
      this.started = true;
      for (const chain of this.chains) for (const w of chain.weights) w.p.copy(w.home);
    }
    // Small fixed steps keep the springs stable whatever the frame rate.
    const steps = Math.max(1, Math.min(8, Math.ceil(dt / 0.008)));
    const h = dt / steps;
    for (let step = 0; step < steps; step++) {
      for (const chain of this.chains) {
        _anchor.copy(chain.root).multiplyScalar(scale).applyQuaternion(_turn).add(place);
        chain.weights.forEach((w, i) => {
          const stiff = STIFF[Math.min(i, STIFF.length - 1)] * chain.soft;
          const drag = DRAG[Math.min(i, DRAG.length - 1)] * Math.sqrt(chain.soft);
          w.v.x += ((w.home.x - w.p.x) * stiff - w.v.x * drag) * h;
          w.v.y += ((w.home.y - w.p.y) * stiff * 1.6 - w.v.y * drag) * h;
          w.v.z += ((w.home.z - w.p.z) * stiff - w.v.z * drag) * h;
          w.p.addScaledVector(w.v, h);
          // A link does not stretch: put the weight back on the sphere around the one above.
          const above = i === 0 ? _anchor : chain.weights[i - 1].p;
          const length = (i === 0 ? w.rest.distanceTo(chain.root) : w.rest.distanceTo(chain.weights[i - 1].rest)) * scale;
          _link.copy(w.p).sub(above);
          const now = _link.length();
          if (now > 1e-6) w.p.copy(above).addScaledVector(_link, length / now);
        });
      }
    }
    for (const chain of this.chains) {
      chain.weights.forEach((w, i) => {
        const offset = chain.offsets[i];
        offset.copy(w.p).sub(w.home).applyQuaternion(_back).divideScalar(scale);
        if (chain.limit) {
          const before = _link.copy(offset);
          chain.limit(offset);
          if (!before.equals(offset)) {
            // The body stopped it: put the weight where it was allowed to go and kill its speed into the body.
            w.p.copy(offset).multiplyScalar(scale).applyQuaternion(_turn).add(w.home);
            w.v.multiplyScalar(0.4);
          }
        }
      });
    }
  }
}
