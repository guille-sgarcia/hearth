import * as THREE from "three";

/**
 * Floor appliances rest on the finished floor. The hood is not one of them:
 * it hangs on the plaster above the range, flush with that face.
 */
const FLOOR_APPLIANCES = new Set(["fridge", "range", "wall-oven", "dishwasher", "sink", "bin"]);

/** A hood this far from a plaster face, or buried in it, is seated on that face. */
const PLASTER_REACH = 0.25;

function applianceKind(obj: THREE.Object3D): string | null {
  const id = String(obj.userData.hearth_id ?? "");
  const mark = "ash-kitchen-";
  return id.startsWith(mark) ? id.slice(mark.length) : null;
}

function floorTopAt(pads: readonly THREE.Box3[], x: number, z: number): number {
  let top = 0;
  for (const box of pads) {
    if (x < box.min.x || x > box.max.x || z < box.min.z || z > box.max.z) continue;
    if (box.max.y > top) top = box.max.y;
  }
  return top;
}

/** Move `obj` by a world-space delta, even when its parent is rotated. */
function shiftWorld(obj: THREE.Object3D, delta: THREE.Vector3): void {
  if (delta.lengthSq() < 1e-12) return;
  const parent = obj.parent;
  if (!parent) {
    obj.position.add(delta);
    obj.updateMatrixWorld(true);
    return;
  }
  parent.updateMatrixWorld(true);
  const inverse = new THREE.Matrix4().copy(parent.matrixWorld).invert();
  const from = new THREE.Vector3().setFromMatrixPosition(obj.matrixWorld).applyMatrix4(inverse);
  const to = new THREE.Vector3().setFromMatrixPosition(obj.matrixWorld).add(delta).applyMatrix4(inverse);
  obj.position.add(to.sub(from));
  obj.updateMatrixWorld(true);
}

/**
 * South face of the plaster the hood is already against.
 * A face across the room is left alone.
 */
function plasterFace(hood: THREE.Box3, walls: readonly THREE.Box3[]): number | null {
  let face: number | null = null;
  let nearest = Infinity;
  for (const wall of walls) {
    if (wall.max.x < hood.min.x || wall.min.x > hood.max.x) continue;
    if (wall.max.y < hood.min.y || wall.min.y > hood.max.y) continue;
    const south = wall.min.z;
    if (south < hood.min.z - PLASTER_REACH) continue;
    const gap = Math.abs(south - hood.max.z);
    const buried = hood.max.z > south + 1e-4 && hood.min.z < wall.max.z;
    if (gap > PLASTER_REACH && !buried) continue;
    if (gap < nearest) {
      nearest = gap;
      face = south;
    }
  }
  return face;
}

/**
 * Put fridge, range, wall oven, dishwasher, sink, and bin bases on the
 * finished floor under them. Seat the hood's back on the plaster and do
 * not leave it inside the wall. The microwave stays on the counter.
 */
export function seatApplianceContact(root: THREE.Object3D, pads: readonly THREE.Box3[]): void {
  root.updateMatrixWorld(true);
  const walls: THREE.Box3[] = [];
  root.traverse((obj) => {
    const mesh = obj as THREE.Mesh;
    if (!mesh.isMesh || String(obj.userData.hearth_kind ?? "") !== "wall") return;
    walls.push(new THREE.Box3().setFromObject(mesh));
  });

  const pieces: THREE.Object3D[] = [];
  root.traverse((obj) => {
    if (applianceKind(obj)) pieces.push(obj);
  });

  const box = new THREE.Box3();
  const center = new THREE.Vector3();
  for (const piece of pieces) {
    const kind = applianceKind(piece);
    if (!kind) continue;
    box.setFromObject(piece);
    if (kind === "hood") {
      const face = plasterFace(box, walls);
      if (face === null) continue;
      shiftWorld(piece, new THREE.Vector3(0, 0, face - box.max.z));
      continue;
    }
    if (!FLOOR_APPLIANCES.has(kind)) continue;
    box.getCenter(center);
    const top = floorTopAt(pads, center.x, center.z);
    if (top <= 0.02) continue;
    shiftWorld(piece, new THREE.Vector3(0, top - box.min.y, 0));
  }
}
