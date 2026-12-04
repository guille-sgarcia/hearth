import * as THREE from "three";

/**
 * The controlled person's marker: a low ember ring on the floor round their feet, three arcs
 * with gaps that turn slowly, over a faint warm glow. Drawn from primitives in the house's
 * colours (an ember of the hearth), on the ground rather than over the head.
 */
export function createHearthMark(): THREE.Group {
  const group = new THREE.Group();
  group.name = "hearth-mark";
  const ember = new THREE.MeshBasicMaterial({
    color: "#f08a43",
    transparent: true,
    opacity: 0.9,
    depthWrite: false,
    side: THREE.DoubleSide,
  });
  const glow = new THREE.MeshBasicMaterial({
    color: "#ffb36b",
    transparent: true,
    opacity: 0.16,
    depthWrite: false,
    side: THREE.DoubleSide,
  });
  const arcs = new THREE.Group();
  arcs.name = "hearth-mark-arcs";
  const gap = (Math.PI * 2) / 3;
  for (let i = 0; i < 3; i++) {
    const arc = new THREE.Mesh(new THREE.RingGeometry(0.4, 0.46, 32, 1, i * gap + 0.18, gap - 0.36), ember);
    arc.rotation.x = -Math.PI / 2;
    arcs.add(arc);
  }
  const disc = new THREE.Mesh(new THREE.CircleGeometry(0.4, 40), glow);
  disc.rotation.x = -Math.PI / 2;
  disc.position.y = -0.002;
  group.add(disc, arcs);
  group.traverse((child) => {
    const mesh = child as THREE.Mesh;
    if (!mesh.isMesh) return;
    mesh.castShadow = false;
    mesh.receiveShadow = false;
    // Drawn over the floor it lies on, never fighting it.
    mesh.renderOrder = 2;
  });
  return group;
}

/** Turn the arcs and breathe the glow. Returns the advanced phase. */
export function stirHearthMark(mark: THREE.Group, dt: number, phase: number): number {
  const next = phase + dt;
  const arcs = mark.getObjectByName("hearth-mark-arcs");
  if (arcs) arcs.rotation.y = next * 0.6;
  const breath = 0.5 + 0.5 * Math.sin(next * 2.2);
  mark.scale.setScalar(0.96 + breath * 0.06);
  return next;
}
