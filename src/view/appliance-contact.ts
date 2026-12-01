import * as THREE from "three";

/**
 * Floor appliances rest on the finished floor. The hood is not one of them:
 * it hangs on the plaster directly above the range.
 */
const FLOOR_APPLIANCES = new Set(["fridge", "range", "wall-oven", "dishwasher", "sink", "bin"]);

const _point = new THREE.Vector3();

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
  if (delta.lengthSq() < 1e-10) return;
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

function worldPoints(obj: THREE.Object3D): THREE.Vector3[] {
  const points: THREE.Vector3[] = [];
  obj.updateMatrixWorld(true);
  obj.traverse((child) => {
    const mesh = child as THREE.Mesh;
    const attr = mesh.geometry?.getAttribute("position");
    if (!mesh.isMesh || !attr) return;
    for (let i = 0; i < attr.count; i += 1) {
      _point.fromBufferAttribute(attr as THREE.BufferAttribute, i);
      points.push(mesh.localToWorld(_point.clone()));
    }
  });
  return points;
}

/**
 * Height of the base that should meet the floor. A wide cabinet bottom wins
 * over a narrow foot or pedal, which otherwise leaves the body floating.
 */
function baseY(points: readonly THREE.Vector3[]): number {
  let minY = Infinity;
  let maxY = -Infinity;
  let maxX = -Infinity;
  let minX = Infinity;
  for (const point of points) {
    if (point.y < minY) minY = point.y;
    if (point.y > maxY) maxY = point.y;
    if (point.x > maxX) maxX = point.x;
    if (point.x < minX) minX = point.x;
  }
  const width = maxX - minX;
  if (width < 0.05) return minY;
  const need = width * 0.8;
  for (let y = minY; y <= Math.min(maxY, minY + 0.25); y += 0.005) {
    let bandMax = -Infinity;
    let bandMin = Infinity;
    let bandY = Infinity;
    for (const point of points) {
      if (point.y < y || point.y > y + 0.02) continue;
      if (point.x > bandMax) bandMax = point.x;
      if (point.x < bandMin) bandMin = point.x;
      if (point.y < bandY) bandY = point.y;
    }
    if (bandMax - bandMin >= need) return bandY;
  }
  return minY;
}

/**
 * World Z of the canopy's back. The lowest rear edge can touch the wall while
 * the body above it still sits forward, so use the most forward wide band.
 */
function canopyBackZ(points: readonly THREE.Vector3[]): number {
  let minX = Infinity;
  let maxX = -Infinity;
  let minY = Infinity;
  let maxY = -Infinity;
  let maxZ = -Infinity;
  for (const point of points) {
    if (point.x < minX) minX = point.x;
    if (point.x > maxX) maxX = point.x;
    if (point.y < minY) minY = point.y;
    if (point.y > maxY) maxY = point.y;
    if (point.z > maxZ) maxZ = point.z;
  }
  const width = maxX - minX;
  let rear = Infinity;
  for (let y = minY; y <= maxY; y += 0.04) {
    let spanMax = -Infinity;
    let spanMin = Infinity;
    let bandZ = -Infinity;
    let count = 0;
    for (const point of points) {
      if (point.y < y || point.y >= y + 0.04) continue;
      count += 1;
      if (point.x > spanMax) spanMax = point.x;
      if (point.x < spanMin) spanMin = point.x;
      if (point.z > bandZ) bandZ = point.z;
    }
    if (count < 8 || spanMax - spanMin < width * 0.45) continue;
    if (bandZ < rear) rear = bandZ;
  }
  return Number.isFinite(rear) ? rear : maxZ;
}

/** South plaster face the piece should meet, including one it already intersects. */
function plasterBehind(anchor: THREE.Box3, walls: readonly THREE.Box3[]): number | null {
  let face: number | null = null;
  let nearest = Infinity;
  for (const wall of walls) {
    if (wall.max.x < anchor.min.x || wall.min.x > anchor.max.x) continue;
    const south = wall.min.z;
    if (south < anchor.min.z - 0.05) continue;
    const gap = Math.abs(south - anchor.max.z);
    if (gap > 0.35) continue;
    if (gap < nearest) {
      nearest = gap;
      face = south;
    }
  }
  return face;
}

/**
 * Put fridge, range, wall oven, dishwasher, sink, and bin bases on the
 * finished floor under them. Seat the hood on the plaster above the range.
 * The microwave stays on the counter.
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

  let range: THREE.Object3D | undefined;
  for (const piece of pieces) {
    const kind = applianceKind(piece);
    if (!kind || kind === "hood" || !FLOOR_APPLIANCES.has(kind)) continue;
    const points = worldPoints(piece);
    if (points.length === 0) continue;
    if (kind === "range") range = piece;
    const box = new THREE.Box3().setFromPoints(points);
    const top = floorTopAt(pads, (box.min.x + box.max.x) / 2, (box.min.z + box.max.z) / 2);
    if (top <= 0.02) continue;
    shiftWorld(piece, new THREE.Vector3(0, top - baseY(points), 0));
  }

  const hood = pieces.find((piece) => applianceKind(piece) === "hood");
  if (!hood) return;
  const hoodPoints = worldPoints(hood);
  if (hoodPoints.length === 0) return;
  const hoodBox = new THREE.Box3().setFromPoints(hoodPoints);
  const anchor = range ? new THREE.Box3().setFromObject(range) : hoodBox;
  const face = plasterBehind(anchor, walls) ?? plasterBehind(hoodBox, walls);
  if (face === null) return;
  const centerX = range ? (anchor.min.x + anchor.max.x) / 2 - (hoodBox.min.x + hoodBox.max.x) / 2 : 0;
  // Keep the canopy over the cooktop instead of up in the open wall.
  const drop = range ? anchor.max.y + 0.42 - hoodBox.min.y : 0;
  shiftWorld(hood, new THREE.Vector3(centerX, drop, face - canopyBackZ(hoodPoints)));
}
