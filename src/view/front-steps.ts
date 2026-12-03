import * as THREE from "three";
import { HOUSE_FLOOR, frontFlights, OWN_ENTRY, type StepBox } from "../sim/steps";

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
 * Houses with their own entry (Ash's covered stoop, the seated Birch and Cedar
 * paths) keep it; their step objects are not touched.
 */
export function seatFrontSteps(city: THREE.Object3D): void {
  const flights = frontFlights().filter((flight) => !OWN_ENTRY.has(flight.id));
  const ids = new Set(flights.map((flight) => flight.id));
  const drop: THREE.Object3D[] = [];
  city.traverse((obj) => {
    if (!/(^|_)step($|_)/.test(obj.name)) return;
    const owner = [...ids].find((id) => obj.name.startsWith(`${id}_`));
    if (owner) drop.push(obj);
  });
  for (const obj of drop) obj.removeFromParent();

  // The upper tread shares its top with the finished floor and the sill; the offset
  // lets those draw over it instead of flickering.
  const stone = new THREE.MeshStandardMaterial({
    color: "#8d7b6c",
    roughness: 0.84,
    polygonOffset: true,
    polygonOffsetFactor: 1,
    polygonOffsetUnits: 1,
  });
  const group = new THREE.Group();
  group.name = "front-steps";
  for (const flight of flights) {
    addBox(group, stone, `${flight.id}_step_ground`, flight.ground);
    addBox(group, stone, `${flight.id}_step_floor`, flight.floor);
  }
  city.add(group);

  city.updateMatrixWorld(true);
  for (const flight of flights) {
    const hinge = city.getObjectByName(`${flight.id}_door`);
    if (!hinge) continue;
    const box = new THREE.Box3().setFromObject(hinge);
    const lift = HOUSE_FLOOR - box.min.y;
    if (lift > 0.005) hinge.position.y += lift;
  }
}
