import * as THREE from "three";
import { walkField } from "../building/occupy.ts";
import { offersFor, spotMates } from "../sim/object-actions";
import type { SimObject, World } from "../sim/types";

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

function shown(object: THREE.Object3D | null): boolean {
  for (let at = object; at; at = at.parent) if (!at.visible) return false;
  return true;
}

/**
 * The use piece the ray meets first. A piece with a drawn mesh is hit on that mesh; one the
 * scene has no mesh for (a piece baked into the house) on its footprint box. A small piece in
 * front no longer takes a click meant for the one behind it.
 */
export function pickUseMesh(
  raycaster: THREE.Raycaster,
  meshes: ReadonlyMap<string, THREE.Object3D>,
  objects: readonly SimObject[],
): SimObject | null {
  const byId = new Map(objects.map((object) => [object.id, object] as const));
  const owner = new Map<THREE.Object3D, string>();
  const roots: THREE.Object3D[] = [];
  for (const [id, root] of meshes) {
    if (!byId.has(id) || id.includes("address-")) continue;
    owner.set(root, id);
    roots.push(root);
  }
  let best: SimObject | null = null;
  let bestDist = Infinity;
  for (const hit of raycaster.intersectObjects(roots, true)) {
    if (!shown(hit.object)) continue;
    let id: string | undefined;
    for (let at: THREE.Object3D | null = hit.object; at && !id; at = at.parent) id = owner.get(at);
    const object = id ? byId.get(id) : undefined;
    if (!object) continue;
    best = object;
    bestDist = hit.distance;
    break;
  }
  for (const object of objects) {
    if (object.id.includes("address-") || meshes.has(object.id)) continue;
    const distance = footprintDistance(raycaster.ray, object);
    if (distance === null || distance >= bestDist) continue;
    best = object;
    bestDist = distance;
  }
  return best;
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
  // The piece's own footprint: a padded box let a small piece in front cover a big one behind.
  const hx = object.block ? object.block.sx / 2 : 0.3;
  const hz = object.block ? object.block.sz / 2 : 0.3;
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

/**
 * The piece whose menu a click opens. Pieces used from one spot (a desk and the chair drawn up
 * to it) are one place: whichever is clicked, the menu with every use of the spot opens, which is
 * the mate with the most uses (the desk's Sit, Work and Use computer, not the chair's Sit alone).
 */
export function menuPiece(world: World, object: SimObject): SimObject {
  let best = object;
  for (const mate of spotMates(world, object)) {
    if (offersFor(mate).length > offersFor(best).length) best = mate;
  }
  return best;
}

/** A stair under the pointer, as the id its travel menu goes by ("stair:<id>"). */
export const STAIR_TARGET = "stair:";

/**
 * The stair the ray meets first, if it meets one before `nearest` (the distance to a piece it
 * already hit): its treads' box, turned with the flight, from the lower floor up to the upper.
 */
export function pickStair(ray: THREE.Ray, nearest = Infinity): string | null {
  let best: string | null = null;
  let bestDistance = nearest;
  for (const stair of walkField().stairs) {
    _matrix.makeRotationY(stair.rotation).setPosition(stair.position.x, 0, stair.position.z).invert();
    _ray.copy(ray).applyMatrix4(_matrix);
    _box.min.set(-stair.run / 2, stair.fromY, -stair.width / 2);
    _box.max.set(stair.run / 2, stair.toY, stair.width / 2);
    if (!_ray.intersectBox(_box, _hit)) continue;
    const distance = _hit.distanceTo(_ray.origin);
    if (distance < bestDistance) {
      bestDistance = distance;
      best = STAIR_TARGET + stair.id;
    }
  }
  return best;
}
