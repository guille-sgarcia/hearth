import * as THREE from "three";
import type { SimObject } from "../sim/types";

const HEIGHT: Record<SimObject["kind"], number> = {
  bed: 0.55,
  fridge: 1.05,
  cupboard: 0.95,
  desk: 0.8,
  counter: 0.78,
  sofa: 0.62,
  bench: 0.55,
  washer: 0.95,
  dryer: 0.95,
  lamp: 0.72,
  grill: 0.72,
  toilet: 0.75,
  sink: 1.0,
  shower: 1.9,
  tub: 0.6,
  television: 0.55,
  phone: 0.9,
  bookcase: 0.86,
};

const _box = new THREE.Box3();
const _hit = new THREE.Vector3();
const _matrix = new THREE.Matrix4();
const _ray = new THREE.Ray();

/**
 * The pieces to trace. The one under the pointer, and the one whose menu is
 * open. Build mode draws none. A caller only passes objects that have actions.
 */
export function outlineTargets(hover: string | null, selected: string | null, editing: boolean): string[] {
  if (editing) return [];
  const ids: string[] = [];
  if (hover) ids.push(hover);
  if (selected && selected !== hover) ids.push(selected);
  return ids;
}

/** The use piece under a click, or null when the ray misses every footprint. */
export function pickObject(ray: THREE.Ray, objects: readonly SimObject[]): SimObject | null {
  let best: SimObject | null = null;
  let bestDist = Infinity;
  for (const object of objects) {
    if (object.id.includes("address-")) continue;
    const distance = footprintDistance(ray, object);
    if (distance === null || distance >= bestDist) continue;
    best = object;
    bestDist = distance;
  }
  return best;
}

function footprintDistance(ray: THREE.Ray, object: SimObject): number | null {
  const hx = Math.max(0.42, (object.block?.sx ?? 0.8) / 2);
  const hz = Math.max(0.42, (object.block?.sz ?? 0.8) / 2);
  const hy = HEIGHT[object.kind];
  _matrix.makeRotationY(object.yaw);
  _matrix.setPosition(object.x, hy, object.z);
  _matrix.invert();
  _ray.copy(ray).applyMatrix4(_matrix);
  _box.min.set(-hx, -hy, -hz);
  _box.max.set(hx, hy, hz);
  if (!_ray.intersectBox(_box, _hit)) return null;
  return _ray.origin.distanceTo(_hit);
}
