import * as THREE from "three";
import { STRUCTURES, type Structure } from "../sim/layout";

/** Stroke boxes for one digit, in a cell about 0.09 wide and 0.15 tall. */
const DIGITS: Record<string, readonly [number, number, number, number][]> = {
  "1": [[0.034, 0, 0.022, 0.15]],
  "2": [
    [0.006, 0.128, 0.078, 0.02],
    [0.064, 0.078, 0.02, 0.07],
    [0.006, 0.064, 0.078, 0.02],
    [0.006, 0.012, 0.02, 0.072],
    [0.006, 0, 0.078, 0.02],
  ],
};

const NUMBERS: Record<string, string> = {
  "ash-house": "12",
  "birch-house": "18",
  "cedar-house": "24",
  "maple-house": "11",
  "willow-house": "17",
  "moss-house": "23",
  "orchard-house": "30",
};

const WALL = 0.22;

/**
 * A small painted board with raised numerals, built here rather than loaded.
 * Local −Z is the street face.
 */
export function houseNumberPlaque(label: string): THREE.Group {
  const group = new THREE.Group();
  group.name = "house-number";
  group.userData.hearth_kind = "house_number";
  const wood = new THREE.MeshStandardMaterial({ color: "#6a4a32", roughness: 0.62 });
  const cream = new THREE.MeshStandardMaterial({ color: "#f6f1e6", roughness: 0.48 });
  const ink = new THREE.MeshStandardMaterial({ color: "#2a2420", roughness: 0.4 });
  const board = new THREE.Mesh(new THREE.BoxGeometry(0.38, 0.24, 0.028), wood);
  board.name = "house-number-board";
  board.castShadow = true;
  board.receiveShadow = true;
  group.add(board);
  const face = new THREE.Mesh(new THREE.BoxGeometry(0.32, 0.18, 0.008), cream);
  face.name = "house-number-face";
  face.position.z = -0.016;
  face.castShadow = true;
  group.add(face);
  const glyphs = label.split("");
  const cell = 0.09;
  const gap = 0.018;
  const span = glyphs.length * cell + (glyphs.length - 1) * gap;
  let cursor = -span / 2;
  for (const glyph of glyphs) {
    const strokes = DIGITS[glyph];
    if (strokes) {
      for (const [x, y, w, h] of strokes) {
        const bar = new THREE.Mesh(new THREE.BoxGeometry(w, h, 0.01), ink);
        // Street cameras look along +Z at this face, which puts +X on the left.
        bar.position.set(-(cursor + x + w / 2), y + h / 2 - 0.075, -0.024);
        bar.castShadow = true;
        group.add(bar);
      }
    }
    cursor += cell + gap;
  }
  return group;
}

/** Mount one plaque on the exterior wall, just beside each front door, below the porch sconce. */
export function mountHouseNumbers(root: THREE.Object3D): void {
  const byId = new Map<string, Structure>(STRUCTURES.map((item) => [item.id, item]));
  root.updateMatrixWorld(true);
  const hinge = new THREE.Vector3();
  root.traverse((obj) => {
    if (String(obj.userData.hearth_kind ?? "") !== "door") return;
    const id = String(obj.userData.hearth_structure ?? "");
    const house = byId.get(id);
    const label = NUMBERS[id];
    if (!house || house.doorX === null || !label) return;
    obj.getWorldPosition(hinge);
    const south = hinge.z < (house.minZ + house.maxZ) / 2;
    const plaque = houseNumberPlaque(label);
    const outward = south ? -1 : 1;
    plaque.position.set(hinge.x + 1.78, 1.36, hinge.z + outward * (WALL / 2 + 0.02));
    if (!south) plaque.rotation.y = Math.PI;
    root.add(plaque);
  });
}
