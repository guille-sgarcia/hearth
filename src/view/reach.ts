import * as THREE from "three";

/**
 * Two-bone reach in world space: turn the upper arm and the forearm so the wrist meets `target`,
 * the elbow bending toward `pole` (a world direction). Bones' world matrices must be current; they
 * are left current for the arm on return. `weight` 0 leaves the arm as posed, 1 reaches all the way.
 * No allocations: called every frame for whoever is using something.
 */
const _s = new THREE.Vector3();
const _e = new THREE.Vector3();
const _w = new THREE.Vector3();
const _t = new THREE.Vector3();
const _d = new THREE.Vector3();
const _bend = new THREE.Vector3();
const _elbow = new THREE.Vector3();
const _from = new THREE.Vector3();
const _to = new THREE.Vector3();
const _turn = new THREE.Quaternion();
const _world = new THREE.Quaternion();
const _parent = new THREE.Quaternion();

/** Rotate `bone` (in world terms) by the turn taking direction `from` onto `to`, about its own pivot. */
function turnBone(bone: THREE.Object3D, from: THREE.Vector3, to: THREE.Vector3, weight: number): void {
  _turn.setFromUnitVectors(from, to);
  if (weight < 1) _turn.slerp(_world.identity(), 1 - weight);
  bone.getWorldQuaternion(_world);
  if (bone.parent) bone.parent.getWorldQuaternion(_parent);
  else _parent.identity();
  // local' = parent^-1 * turn * world
  bone.quaternion.copy(_parent.invert().multiply(_turn).multiply(_world));
  bone.updateMatrixWorld(true);
}

export function reachArm(arm: THREE.Object3D, fore: THREE.Object3D, hand: THREE.Object3D, target: THREE.Vector3, pole: THREE.Vector3, weight: number): void {
  if (weight <= 0.001) return;
  arm.getWorldPosition(_s);
  fore.getWorldPosition(_e);
  hand.getWorldPosition(_w);
  const upper = _e.distanceTo(_s);
  const lower = _w.distanceTo(_e);
  // The goal, eased in from where the hand is.
  _t.copy(_w).lerp(target, Math.min(1, weight));
  _d.copy(_t).sub(_s);
  const reach = Math.max(Math.abs(upper - lower) + 1e-3, Math.min(_d.length(), (upper + lower) * 0.995));
  _d.normalize();
  const along = (upper * upper - lower * lower + reach * reach) / (2 * reach);
  const h = Math.sqrt(Math.max(0, upper * upper - along * along));
  _bend.copy(pole).addScaledVector(_d, -pole.dot(_d));
  if (_bend.lengthSq() < 1e-8) _bend.set(0, -1, 0).addScaledVector(_d, _d.y);
  _bend.normalize();
  _elbow.copy(_s).addScaledVector(_d, along).addScaledVector(_bend, h);
  turnBone(arm, _from.copy(_e).sub(_s).normalize(), _to.copy(_elbow).sub(_s).normalize(), 1);
  fore.getWorldPosition(_e);
  hand.getWorldPosition(_w);
  _t.copy(_s).addScaledVector(_d, reach);
  turnBone(fore, _from.copy(_w).sub(_e).normalize(), _to.copy(_t).sub(_e).normalize(), 1);
}
