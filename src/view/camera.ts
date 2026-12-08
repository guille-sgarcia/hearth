import * as THREE from "three";

export type CameraRig = {
  camera: THREE.PerspectiveCamera;
  yaw: number;
  pitch: number;
  distance: number;
  targetDistance: number;
};

export function createCamera(aspect: number): CameraRig {
  const camera = new THREE.PerspectiveCamera(50, aspect, 0.12, 260);
  // High enough to look into the rooms over the cut walls, near enough to read the person.
  return { camera, yaw: -1.752, pitch: 0.62, distance: 6.2, targetDistance: 6.2 };
}

/** The nearest a wall may pull the camera to the person. */
export const MIN_PULL = 3.2;

/**
 * Where the play camera looks.
 * Free keeps the orbit the player set, even while someone walks.
 * Follow puts that orbit back on the selected person.
 */
export function playFocus(follow: boolean, orbit: THREE.Vector3, life: THREE.Vector3): THREE.Vector3 {
  if (follow) {
    orbit.copy(life);
    return life;
  }
  return orbit;
}

/** Distance last written here, so a framed shot that sets `distance` directly is honoured. */
const writtenDistance = new WeakMap<CameraRig, number>();
/** Offset actually used. Zoom eases. A wall eases in. The orbit itself does not lag behind a walk. */
const framedDistance = new WeakMap<CameraRig, number>();

export function updateCamera(rig: CameraRig, focus: THREE.Vector3, dt: number, solids: THREE.Object3D[]): void {
  const written = writtenDistance.get(rig);
  let framed = framedDistance.get(rig) ?? rig.distance;
  if (written !== undefined && Math.abs(rig.distance - written) > 0.05) framed = rig.distance;
  rig.distance += (rig.targetDistance - rig.distance) * Math.min(1, Math.max(0, dt) * 8);
  const planar = Math.cos(rig.pitch);
  const direction = new THREE.Vector3(Math.sin(rig.yaw) * planar, Math.sin(rig.pitch), Math.cos(rig.yaw) * planar);
  if (direction.lengthSq() < 1e-8) direction.set(0, 0.2, 1);
  direction.normalize();
  // The orbit stays on the yaw and pitch the player chose, glued to whoever is walking.
  // Lerping the camera through world space while the focus moved made the view swing.
  let limit = rig.distance;
  const ray = new THREE.Raycaster(focus, direction, 0.4, Math.max(0.5, rig.distance));
  const hits = ray.intersectObjects(solids, false);
  if (hits.length > 0 && hits[0].distance < rig.distance - 0.3) {
    // Never into a head-and-shoulders close-up: the house the person is at is cut away instead
    // (the caller leaves its walls out of `solids`), so only a neighbour's wall pulls in at all.
    // The pull eases. A wall beside a walking person does not yank the zoom for one frame.
    limit = Math.max(MIN_PULL, hits[0].distance - 0.4);
  }
  const gap = limit - framed;
  const rate = gap < -1.2 ? 6 : gap < 0 ? 3.2 : 1.8;
  framed += gap * Math.min(1, Math.max(0, dt) * rate);
  framedDistance.set(rig, framed);
  writtenDistance.set(rig, rig.distance);
  rig.camera.position.copy(focus).addScaledVector(direction, Math.max(0.4, framed));
  rig.camera.lookAt(focus.x, focus.y + 0.05, focus.z);
}
