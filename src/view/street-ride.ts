import * as THREE from "three";
import type { World } from "../sim/types";

const ROOT = "street-rides";

function cabMesh(): THREE.Group {
  const cab = new THREE.Group();
  cab.name = "lane-cab";
  const body = new THREE.Mesh(
    new THREE.BoxGeometry(1.15, 0.48, 2.55),
    new THREE.MeshStandardMaterial({ color: "#c4552a", roughness: 0.62, metalness: 0.08 }),
  );
  body.position.set(0, 0.48, 0);
  body.castShadow = true;
  body.receiveShadow = true;
  const cabin = new THREE.Mesh(
    new THREE.BoxGeometry(0.96, 0.62, 1.15),
    new THREE.MeshStandardMaterial({ color: "#efe6d4", roughness: 0.84, metalness: 0.02 }),
  );
  cabin.position.set(0, 0.92, -0.12);
  cabin.castShadow = true;
  const roof = new THREE.Mesh(
    new THREE.BoxGeometry(1.08, 0.06, 1.28),
    new THREE.MeshStandardMaterial({ color: "#163828", roughness: 0.68 }),
  );
  roof.position.set(0, 1.26, -0.12);
  roof.castShadow = true;
  const lamp = new THREE.Mesh(
    new THREE.BoxGeometry(0.18, 0.1, 0.08),
    new THREE.MeshStandardMaterial({ color: "#e6c56a", roughness: 0.35, metalness: 0.4, emissive: "#a67c2d", emissiveIntensity: 0.35 }),
  );
  lamp.position.set(0, 0.72, 1.22);
  const pennant = new THREE.Mesh(
    new THREE.BoxGeometry(0.06, 0.55, 0.36),
    new THREE.MeshStandardMaterial({ color: "#f0c94a", roughness: 0.55, emissive: "#8a6a18", emissiveIntensity: 0.25 }),
  );
  pennant.position.set(0, 1.62, -0.7);
  pennant.castShadow = true;
  const wheelGeo = new THREE.CylinderGeometry(0.28, 0.28, 0.12, 14);
  const wheelMat = new THREE.MeshStandardMaterial({ color: "#1a1c1e", roughness: 0.9 });
  const wheels: THREE.Mesh[] = [];
  for (const [x, z] of [[0.52, 0.72], [-0.52, 0.72], [0.52, -0.72], [-0.52, -0.72]] as const) {
    const wheel = new THREE.Mesh(wheelGeo.clone(), wheelMat.clone());
    wheel.rotation.order = "ZYX";
    wheel.rotation.z = Math.PI / 2;
    wheel.position.set(x, 0.28, z);
    wheel.castShadow = true;
    wheels.push(wheel);
    cab.add(wheel);
  }
  wheelGeo.dispose();
  wheelMat.dispose();
  cab.add(body, cabin, roof, lamp, pennant);
  cab.userData.wheels = wheels;
  return cab;
}

/**
 * One cab per person who is riding, on the carriageway where they are.
 * The mesh is built here. It does not use the person model.
 */
export function syncStreetRides(scene: THREE.Scene, world: World, dt: number): void {
  let root = scene.getObjectByName(ROOT) as THREE.Group | undefined;
  if (!root) {
    root = new THREE.Group();
    root.name = ROOT;
    scene.add(root);
  }
  const seen = new Set<string>();
  for (const agent of world.agents) {
    if (agent.action?.type !== "ride") continue;
    seen.add(agent.id);
    let cab = root.getObjectByName(`ride-${agent.id}`) as THREE.Group | undefined;
    if (!cab) {
      cab = cabMesh();
      cab.name = `ride-${agent.id}`;
      root.add(cab);
    }
    cab.visible = true;
    cab.position.set(agent.x, 0, agent.z);
    cab.rotation.y = agent.yaw;
    const wheels = cab.userData.wheels as THREE.Mesh[] | undefined;
    const spin = (Number(cab.userData.spin) || 0) + dt * 5.4;
    cab.userData.spin = spin;
    for (const wheel of wheels ?? []) wheel.rotation.y = spin;
  }
  for (const child of [...root.children]) {
    const id = child.name.startsWith("ride-") ? child.name.slice(5) : "";
    if (seen.has(id)) continue;
    child.removeFromParent();
    child.traverse((node) => {
      const mesh = node as THREE.Mesh;
      if (!mesh.isMesh) return;
      mesh.geometry.dispose();
      const material = mesh.material;
      if (Array.isArray(material)) for (const item of material) item.dispose();
      else material.dispose();
    });
  }
}
