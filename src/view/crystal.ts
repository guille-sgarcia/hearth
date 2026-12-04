import * as THREE from "three";

/**
 * The mark over the controlled person: a small ember-coloured ring lying level over the head, with a
 * spark of flame standing in it (the house's hearth fire). Drawn here from primitives.
 */
export function createActiveCrystal(): THREE.Group {
  const group = new THREE.Group();
  group.name = "active-crystal";

  const ringMat = new THREE.MeshStandardMaterial({
    color: "#ffd9a8",
    emissive: "#e8742a",
    emissiveIntensity: 0.85,
    roughness: 0.3,
    metalness: 0.1,
  });
  const flameMat = new THREE.MeshStandardMaterial({
    color: "#fff1d6",
    emissive: "#ffb347",
    emissiveIntensity: 0.9,
    roughness: 0.25,
    metalness: 0,
    transparent: true,
    opacity: 0.95,
  });

  const ring = new THREE.Mesh(new THREE.TorusGeometry(0.1, 0.016, 8, 28), ringMat);
  ring.rotation.x = Math.PI / 2;
  // The spark: a rounded drop drawn up to a point, standing in the ring.
  const drop = new THREE.Mesh(new THREE.SphereGeometry(0.04, 12, 10), flameMat);
  drop.position.y = 0.035;
  const tip = new THREE.Mesh(new THREE.ConeGeometry(0.034, 0.08, 12), flameMat);
  tip.position.y = 0.1;

  for (const mesh of [ring, drop, tip]) {
    mesh.castShadow = false;
    mesh.receiveShadow = false;
  }
  group.add(ring, drop, tip);

  const light = new THREE.PointLight("#ffb46b", 0.45, 1.5, 2);
  light.castShadow = false;
  group.add(light);
  group.scale.setScalar(1.35);
  return group;
}

export function spinActiveCrystal(mark: THREE.Group, dt: number, spin: number): number {
  const next = spin + dt;
  // (No tumbling gem: the ring stays level, turns slowly, and glows up and down a little like a banked fire.)
  mark.rotation.y = next * 0.6;
  mark.rotation.z = 0;
  mark.scale.setScalar(1.35 * (1 + Math.sin(next * 2.2) * 0.04));
  return next;
}
