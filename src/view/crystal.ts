import * as THREE from "three";

/**
 * A green quartz-like marker over the controlled person.
 * Drawn here from primitives. It is not a copied gem, icon, or character mesh.
 */
export function createActiveCrystal(): THREE.Group {
  const group = new THREE.Group();
  group.name = "active-crystal";

  const outer = new THREE.MeshStandardMaterial({
    color: "#e9fff3",
    emissive: "#1ea85a",
    emissiveIntensity: 0.82,
    roughness: 0.14,
    metalness: 0.06,
    transparent: true,
    opacity: 0.94,
  });
  const coreMat = new THREE.MeshStandardMaterial({
    color: "#f7fff9",
    emissive: "#c8ffdf",
    emissiveIntensity: 0.7,
    roughness: 0.2,
    metalness: 0,
  });

  const body = new THREE.Mesh(new THREE.CylinderGeometry(0.07, 0.092, 0.2, 6), outer);
  const cap = new THREE.Mesh(new THREE.ConeGeometry(0.07, 0.15, 6), outer);
  cap.position.y = 0.16;
  const root = new THREE.Mesh(new THREE.ConeGeometry(0.052, 0.09, 6), outer);
  root.rotation.x = Math.PI;
  root.position.y = -0.13;
  const core = new THREE.Mesh(new THREE.CylinderGeometry(0.022, 0.028, 0.16, 6), coreMat);

  for (const mesh of [body, cap, root, core]) {
    mesh.castShadow = false;
    mesh.receiveShadow = false;
  }
  group.add(body, cap, root, core);

  const light = new THREE.PointLight("#8dffb4", 0.45, 1.5, 2);
  light.castShadow = false;
  group.add(light);
  group.scale.setScalar(1.35);
  return group;
}

export function spinActiveCrystal(mark: THREE.Group, dt: number, spin: number): number {
  const next = spin + dt;
  mark.rotation.y = next * 0.9;
  mark.rotation.z = Math.sin(next * 1.6) * 0.06;
  return next;
}
