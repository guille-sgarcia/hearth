import * as THREE from "three";
import { GLTFLoader } from "three/addons/loaders/GLTFLoader.js";
import type { CameraRig } from "./camera";

const loader = new GLTFLoader();

/** Garage and driveway meshes, authored for Cinder Lane and dropped on the origin. */
export async function placeGarageAndDriveway(scene: THREE.Scene): Promise<void> {
  const [garage, driveway] = await Promise.all([
    loader.loadAsync("/models/garage.glb"),
    loader.loadAsync("/models/driveway.glb"),
  ]);
  for (const gltf of [garage, driveway]) {
    gltf.scene.traverse((obj) => {
      const mesh = obj as THREE.Mesh;
      if (!mesh.isMesh) return;
      mesh.castShadow = true;
      mesh.receiveShadow = true;
    });
    scene.add(gltf.scene);
  }
}

/** Play framing for the lane side of the garage. Only when the page asks for it. */
export function frameGarage(camera: CameraRig, lookAt: THREE.Vector3 | null): THREE.Vector3 | null {
  if (typeof location === "undefined") return lookAt;
  if (new URLSearchParams(location.search).get("frame") !== "garage") return lookAt;
  camera.yaw = Math.PI;
  camera.pitch = 0.46;
  camera.distance = 8.4;
  camera.targetDistance = 8.4;
  return new THREE.Vector3(2.05, 1.15, 1.55);
}
