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

export function updateCamera(rig: CameraRig, focus: THREE.Vector3, dt: number, solids: THREE.Object3D[]): void {
  rig.distance += (rig.targetDistance - rig.distance) * Math.min(1, dt * 8);
  const planar = Math.cos(rig.pitch);
  const offset = new THREE.Vector3(
    Math.sin(rig.yaw) * planar * rig.distance,
    Math.sin(rig.pitch) * rig.distance,
    Math.cos(rig.yaw) * planar * rig.distance,
  );
  const desired = focus.clone().add(offset);
  const direction = offset.clone().normalize();
  const ray = new THREE.Raycaster(focus, direction, 0.4, rig.distance);
  const hits = ray.intersectObjects(solids, false);
  let goal = desired;
  if (hits.length > 0 && hits[0].distance < rig.distance - 0.3) {
    // Never into a head-and-shoulders close-up: the house the person is at is cut away instead
    // (the caller leaves its walls out of `solids`), so only a neighbour's wall pulls in at all.
    goal = focus.clone().addScaledVector(direction, Math.max(MIN_PULL, hits[0].distance - 0.4));
  }
  const blend = 1 - Math.pow(0.0008, dt);
  if (rig.camera.position.distanceTo(goal) > 8) rig.camera.position.copy(goal);
  else rig.camera.position.lerp(goal, blend);
  rig.camera.lookAt(focus.x, focus.y + 0.05, focus.z);
}

export function wishFromCamera(yaw: number, keys: ReadonlySet<string>): { x: number; z: number } {
  const lookX = -Math.sin(yaw);
  const lookZ = -Math.cos(yaw);
  const rightX = Math.cos(yaw);
  const rightZ = -Math.sin(yaw);
  let x = 0;
  let z = 0;
  if (keys.has("w") || keys.has("arrowup")) {
    x += lookX;
    z += lookZ;
  }
  if (keys.has("s") || keys.has("arrowdown")) {
    x -= lookX;
    z -= lookZ;
  }
  if (keys.has("d") || keys.has("arrowright")) {
    x += rightX;
    z += rightZ;
  }
  if (keys.has("a") || keys.has("arrowleft")) {
    x -= rightX;
    z -= rightZ;
  }
  const length = Math.hypot(x, z);
  if (length < 0.001) return { x: 0, z: 0 };
  return { x: x / length, z: z / length };
}
