import * as THREE from "three";
import { HOUSE_FLOOR, frontFlights, type StepBox } from "../sim/steps";

function addBox(group: THREE.Group, stone: THREE.Material, name: string, box: StepBox): void {
  const mesh = new THREE.Mesh(
    new THREE.BoxGeometry(box.maxX - box.minX, box.top - box.bottom, box.maxZ - box.minZ),
    stone,
  );
  mesh.name = name;
  mesh.position.set((box.minX + box.maxX) / 2, (box.bottom + box.top) / 2, (box.minZ + box.maxZ) / 2);
  mesh.castShadow = true;
  mesh.receiveShadow = true;
  group.add(mesh);
}

/**
 * Replace the single buried stoop with the flight the walker stands on,
 * and sit each front door on the finished floor so it does not cut the tread.
 */
export function seatFrontSteps(city: THREE.Object3D): void {
  const drop: THREE.Object3D[] = [];
  city.traverse((obj) => {
    if (/(^|_)step($|_)/.test(obj.name)) drop.push(obj);
  });
  for (const obj of drop) obj.removeFromParent();

  const stone = new THREE.MeshStandardMaterial({ color: "#8d7b6c", roughness: 0.84 });
  const group = new THREE.Group();
  group.name = "front-steps";
  for (const flight of frontFlights()) {
    addBox(group, stone, `${flight.id}_step_ground`, flight.ground);
    addBox(group, stone, `${flight.id}_step_floor`, flight.floor);
  }
  city.add(group);

  city.updateMatrixWorld(true);
  for (const flight of frontFlights()) {
    const hinge = city.getObjectByName(`${flight.id}_door`);
    if (!hinge) continue;
    const box = new THREE.Box3().setFromObject(hinge);
    const lift = HOUSE_FLOOR - box.min.y;
    if (lift > 0.005) hinge.position.y += lift;
  }
}
