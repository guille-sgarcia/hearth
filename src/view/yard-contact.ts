/**
 * Yard props rest on the grass inside the fence.
 * The public sidewalk is the street side of the hedge. Nothing in this set
 * stays there, and nothing is left floating above the grass or sunk into it.
 * Lawn pieces are flat on y = 0.
 */
import * as THREE from "three";
import { STRUCTURES } from "../sim/layout.ts";

export type Lot = {
  id: string;
  minX: number;
  maxX: number;
  minZ: number;
  maxZ: number;
  doorX: number;
  doorSide: "s" | "n";
};

export type Span = { minX: number; maxX: number; minZ: number; maxZ: number };

/** Hedge center is this far outside the street wall. Matches houseWalls. */
export const HEDGE_OFFSET = 0.7;
/** Half the hedge thickness, plus a little so a prop is not left in the pickets. */
export const HEDGE_HALF = 0.03;
const FOUNDATION_PAD = 0.09;
const FOUNDATION_TOP = 0.18;
const STEP_OUT = 0.45;
const STEP_HALF_X = 0.75;
const STEP_HALF_Z = 0.35;

const NORTH = new Set(["maple-house", "willow-house", "moss-house", "orchard-house"]);

export function yardLots(): Lot[] {
  const lots: Lot[] = [];
  for (const structure of STRUCTURES) {
    if (structure.kind !== "house" || structure.doorX == null) continue;
    lots.push({
      id: structure.id,
      minX: structure.minX,
      maxX: structure.maxX,
      minZ: structure.minZ,
      maxZ: structure.maxZ,
      doorX: structure.doorX,
      doorSide: NORTH.has(structure.id) ? "n" : "s",
    });
  }
  return lots;
}

export function hedgeZ(lot: Lot): number {
  return lot.doorSide === "s" ? lot.minZ - HEDGE_OFFSET : lot.maxZ + HEDGE_OFFSET;
}

/** The grass side of the hedge. Streetward of this line is the public sidewalk. */
export function innerHedge(lot: Lot): number {
  return lot.doorSide === "s" ? hedgeZ(lot) + HEDGE_HALF : hedgeZ(lot) - HEDGE_HALF;
}

export function foundationBox(lot: Lot): Span & { top: number } {
  return {
    minX: lot.minX - FOUNDATION_PAD,
    maxX: lot.maxX + FOUNDATION_PAD,
    minZ: lot.minZ - FOUNDATION_PAD,
    maxZ: lot.maxZ + FOUNDATION_PAD,
    top: FOUNDATION_TOP,
  };
}

export function stepBox(lot: Lot): Span & { top: number } {
  const z = lot.doorSide === "s" ? lot.minZ - STEP_OUT : lot.maxZ + STEP_OUT;
  return {
    minX: lot.doorX - STEP_HALF_X,
    maxX: lot.doorX + STEP_HALF_X,
    minZ: z - STEP_HALF_Z,
    maxZ: z + STEP_HALF_Z,
    top: 0.12,
  };
}

export function onSidewalk(x: number, z: number, lot: Lot): boolean {
  if (x < lot.minX - 2 || x > lot.maxX + 2) return false;
  return lot.doorSide === "s" ? z < innerHedge(lot) : z > innerHedge(lot);
}

function overlaps(a: Span, b: Span): boolean {
  return a.maxX > b.minX + 1e-4 && a.minX < b.maxX - 1e-4 && a.maxZ > b.minZ + 1e-4 && a.minZ < b.maxZ - 1e-4;
}

function shift(box: Span, x: number, z: number): Span {
  return { minX: box.minX + x, maxX: box.maxX + x, minZ: box.minZ + z, maxZ: box.maxZ + z };
}

function crossesHedge(box: Span, lot: Lot): boolean {
  return lot.doorSide === "s" ? box.minZ < innerHedge(lot) - 1e-4 : box.maxZ > innerHedge(lot) + 1e-4;
}

/** One corrective slide. Zero when the span is on grass inside the fence. */
export function pushOnce(box: Span, lot: Lot): { x: number; z: number } {
  const inner = innerHedge(lot);
  if (lot.doorSide === "s" && box.minZ < inner - 1e-4) return { x: 0, z: inner - box.minZ };
  if (lot.doorSide === "n" && box.maxZ > inner + 1e-4) return { x: 0, z: inner - box.maxZ };

  const found = foundationBox(lot);
  if (overlaps(box, found)) {
    const exits = [
      { x: found.minX - box.maxX - 0.02, z: 0 },
      { x: found.maxX - box.minX + 0.02, z: 0 },
      { x: 0, z: found.minZ - box.maxZ - 0.02 },
      { x: 0, z: found.maxZ - box.minZ + 0.02 },
    ];
    const safe = exits
      .map((exit) => ({ ...exit, abs: Math.abs(exit.x) + Math.abs(exit.z), next: shift(box, exit.x, exit.z) }))
      .filter((exit) => !crossesHedge(exit.next, lot))
      .sort((a, b) => a.abs - b.abs);
    if (safe.length > 0) return { x: safe[0].x, z: safe[0].z };
    const mid = (box.minX + box.maxX) / 2;
    if (mid < lot.doorX) return { x: found.minX - 0.04 - box.maxX, z: 0 };
    return { x: found.maxX + 0.04 - box.minX, z: 0 };
  }

  const step = stepBox(lot);
  if (overlaps(box, step)) {
    const mid = (box.minX + box.maxX) / 2;
    return mid < lot.doorX ? { x: step.minX - box.maxX - 0.02, z: 0 } : { x: step.maxX - box.minX + 0.02, z: 0 };
  }
  return { x: 0, z: 0 };
}

/** Slide a span onto grass inside the fence. The returned y is the grass plane. */
export function restSpan(box: Span, lot: Lot): { x: number; z: number; y: number } {
  let here = box;
  let dx = 0;
  let dz = 0;
  for (let i = 0; i < 16; i += 1) {
    const push = pushOnce(here, lot);
    if (push.x === 0 && push.z === 0) break;
    here = shift(here, push.x, push.z);
    dx += push.x;
    dz += push.z;
  }
  const found = foundationBox(lot);
  const step = stepBox(lot);
  let y = 0;
  if (overlaps(here, found)) y = found.top;
  else if (overlaps(here, step)) y = step.top;
  return { x: dx, z: dz, y };
}

export function lotFor(x: number, z: number, lots: readonly Lot[]): Lot | undefined {
  let best: Lot | undefined;
  let score = Infinity;
  for (const lot of lots) {
    if (x < lot.minX - 3 || x > lot.maxX + 3) continue;
    const front = hedgeZ(lot);
    if (lot.doorSide === "s") {
      if (z < front - 2.5 || z > lot.maxZ + 2.2) continue;
    } else if (z > front + 2.5 || z < lot.minZ - 2.2) continue;
    const near = Math.abs(z - front);
    if (near < score) {
      score = near;
      best = lot;
    }
  }
  return best;
}

export type LawnPiece = { name: string; x: number; z: number; sx: number; sz: number; y: number };

/** Flat grass inside the Ash fence, split around the front step. y is 0. */
export function lawnPieces(lot: Lot): LawnPiece[] {
  if (lot.id !== "ash-house") return [];
  const found = foundationBox(lot);
  const inner = innerHedge(lot) + 0.02;
  const frontFar = found.minZ - 0.04;
  const step = stepBox(lot);
  const west = found.minX - 0.06;
  const east = found.maxX + 0.06;
  const outerW = lot.minX - 1.45;
  const outerE = lot.maxX + 1.45;
  const backNear = found.maxZ + 0.02;
  const backFar = lot.maxZ + 2.05;
  const pieces: LawnPiece[] = [];
  const add = (name: string, minX: number, maxX: number, minZ: number, maxZ: number) => {
    if (maxX - minX < 0.2 || maxZ - minZ < 0.2) return;
    pieces.push({
      name,
      x: (minX + maxX) / 2,
      z: (minZ + maxZ) / 2,
      sx: maxX - minX,
      sz: maxZ - minZ,
      y: 0,
    });
  };
  add("ash_lawn_front_w", west, step.minX - 0.08, inner, frontFar);
  add("ash_lawn_front_e", step.maxX + 0.08, east, inner, frontFar);
  add("ash_lawn_west", outerW, west, inner, backFar);
  add("ash_lawn_east", east, outerE, inner, backFar);
  add("ash_lawn_back", outerW, outerE, backNear, backFar);
  return pieces;
}

type PropSpec = {
  name: string;
  file?: string;
  chair?: boolean;
  x: number;
  z: number;
  yaw: number;
  /** Mesh bounds around the object origin, feet at y = 0. */
  local: Span;
};

/** Where each Ash yard prop is set down, before the contact pass. */
export function ashProps(): PropSpec[] {
  return [
    { name: "Outdoor.chair.l", chair: true, x: 2.8, z: 3.9, yaw: 0, local: { minX: -0.23, maxX: 0.23, minZ: -0.21, maxZ: 0.21 } },
    { name: "AshFront.mailbox", file: "mailbox.glb", x: 3.15, z: 4.83, yaw: 0, local: { minX: -0.23, maxX: 0.39, minZ: -0.24, maxZ: 0.07 } },
    { name: "AshYard.pot.l", file: "planter-pot.glb", x: 3.2, z: 5.21, yaw: 0, local: { minX: -0.232, maxX: 0.232, minZ: -0.228, maxZ: 0.228 } },
    { name: "AshYard.grill", file: "lidded-grill.glb", x: 3.2, z: 5.83, yaw: 0, local: { minX: -0.305, maxX: 0.305, minZ: -0.305, maxZ: 0.305 } },
    { name: "Outdoor.chair.r", chair: true, x: 2.8, z: 6.42, yaw: 0, local: { minX: -0.23, maxX: 0.23, minZ: -0.21, maxZ: 0.21 } },
    { name: "AshHose.reel", file: "hose-reel.glb", x: 3.05, z: 6.98, yaw: 0, local: { minX: 0.02, maxX: 0.439, minZ: -0.27, maxZ: 0.2 } },
    { name: "AshYard.pot.r", file: "planter-pot.glb", x: 3.2, z: 7.49, yaw: 0, local: { minX: -0.232, maxX: 0.232, minZ: -0.228, maxZ: 0.228 } },
    { name: "AshYard.bird-bath", file: "bird-bath.glb", x: 3.2, z: 8.13, yaw: 0, local: { minX: -0.33, maxX: 0.33, minZ: -0.33, maxZ: 0.33 } },
  ];
}

export function propSpan(prop: PropSpec): Span {
  return {
    minX: prop.x + prop.local.minX,
    maxX: prop.x + prop.local.maxX,
    minZ: prop.z + prop.local.minZ,
    maxZ: prop.z + prop.local.maxZ,
  };
}

function spanOf(object: THREE.Object3D): Span {
  object.updateMatrixWorld(true);
  const box = new THREE.Box3().setFromObject(object);
  return { minX: box.min.x, maxX: box.max.x, minZ: box.min.z, maxZ: box.max.z };
}

/** Move a placed object until its feet meet the grass, off the sidewalk. */
export function seatOnGrass(object: THREE.Object3D, lot: Lot): void {
  for (let i = 0; i < 16; i += 1) {
    const push = pushOnce(spanOf(object), lot);
    if (push.x === 0 && push.z === 0) break;
    object.position.x += push.x;
    object.position.z += push.z;
  }
  object.updateMatrixWorld(true);
  const box = new THREE.Box3().setFromObject(object);
  const found = foundationBox(lot);
  const step = stepBox(lot);
  const span = { minX: box.min.x, maxX: box.max.x, minZ: box.min.z, maxZ: box.max.z };
  const y = overlaps(span, found) ? found.top : overlaps(span, step) ? step.top : 0;
  object.position.y += y - box.min.y;
}

function paint(object: THREE.Object3D): void {
  object.traverse((child) => {
    const mesh = child as THREE.Mesh;
    if (!mesh.isMesh) return;
    mesh.castShadow = true;
    mesh.receiveShadow = true;
  });
}

function parkAshBed(bed: THREE.Object3D, lot: Lot): void {
  bed.visible = false;
  bed.position.z = foundationBox(lot).maxZ + 1.05;
  bed.position.y = 0;
  seatOnGrass(bed, lot);
}

function stackBloom(bloom: THREE.Object3D, bed: THREE.Object3D): void {
  bloom.position.x = bed.position.x;
  bloom.position.z = bed.position.z;
  bloom.position.y = 0;
  bloom.updateMatrixWorld(true);
  bed.updateMatrixWorld(true);
  const bloomBox = new THREE.Box3().setFromObject(bloom);
  const bedBox = new THREE.Box3().setFromObject(bed);
  bloom.position.y += bedBox.max.y - bloomBox.min.y;
}

/** Flower boxes that were left on the sidewalk move inside and sit on the grass. */
export function clearSidewalkBeds(city: THREE.Object3D, lots: readonly Lot[]): void {
  const named: THREE.Object3D[] = [];
  city.traverse((object) => {
    if (/_bed_[lr]$/.test(object.name) || /_bloom_[lr]$/.test(object.name)) named.push(object);
  });
  for (const bed of named) {
    if (!/_bed_[lr]$/.test(bed.name)) continue;
    const lot = lotFor(bed.position.x, bed.position.z, lots);
    if (!lot) continue;
    const bloom = named.find((object) => object.name === bed.name.replace("_bed_", "_bloom_"));
    if (lot.id === "ash-house") {
      parkAshBed(bed, lot);
      if (bloom) {
        bloom.visible = false;
        stackBloom(bloom, bed);
      }
      continue;
    }
    const beforeX = bed.position.x;
    const beforeZ = bed.position.z;
    seatOnGrass(bed, lot);
    if (!bloom) continue;
    bloom.position.x += bed.position.x - beforeX;
    bloom.position.z += bed.position.z - beforeZ;
    stackBloom(bloom, bed);
  }
}

/**
 * Pieces of the yard set the street may already hold under another name. When any
 * of these stands in the scene, that piece is in the yard and is not added again.
 */
export const YARD_ALIASES: Record<string, readonly string[]> = {
  "Outdoor.chair.l": ["Patio.chair.south", "Seat.kit.002"],
  "Outdoor.chair.r": ["Patio.chair.north", "Seat.kit.003"],
  "AshYard.pot.l": ["ash-planter"],
  "AshYard.pot.r": ["ash-flower-beds"],
  "AshYard.grill": ["ash-grill"],
};

function present(roots: readonly THREE.Object3D[], name: string): boolean {
  const names = [name, ...(YARD_ALIASES[name] ?? [])];
  return roots.some((root) => names.some((entry) => root.getObjectByName(entry) !== undefined));
}

/**
 * Lay the Ash lawn and stand the grill, hose reel, pots, chairs, mailbox,
 * and bird bath on the grass inside the fence. Pieces the street already
 * holds (by name, or under one of YARD_ALIASES) keep their own spot, so
 * nothing is doubled; only missing ones are added and seated.
 */
export async function dressYard(
  city: THREE.Object3D,
  load: (url: string) => Promise<THREE.Object3D>,
  scene?: THREE.Object3D,
): Promise<void> {
  const lots = yardLots();
  const ash = lots.find((lot) => lot.id === "ash-house");
  if (!ash) return;
  const roots = scene ? [city, scene] : [city];

  const yard = new THREE.Group();
  yard.name = "yard-contact";
  const grass = new THREE.MeshStandardMaterial({
    color: "#5c8a3a",
    roughness: 0.96,
    polygonOffset: true,
    polygonOffsetFactor: -2,
    polygonOffsetUnits: -2,
  });
  for (const piece of lawnPieces(ash)) {
    if (present(roots, piece.name)) continue;
    const mesh = new THREE.Mesh(new THREE.PlaneGeometry(piece.sx, piece.sz), grass);
    mesh.name = piece.name;
    mesh.rotation.x = -Math.PI / 2;
    mesh.position.set(piece.x, piece.y, piece.z);
    mesh.receiveShadow = true;
    mesh.userData.hearth_kind = "ground";
    yard.add(mesh);
  }

  const chair = city.getObjectByName("Seat.kit.001");
  for (const spec of ashProps()) {
    if (present(roots, spec.name)) continue;
    const object = spec.chair ? chair?.clone(true) : await load(`/src/building/assets/${spec.file}`);
    if (!object) continue;
    object.name = spec.name;
    object.rotation.set(0, spec.yaw, 0);
    object.position.set(spec.x, 0, spec.z);
    object.userData.hearth_kind = "yard";
    paint(object);
    yard.add(object);
    seatOnGrass(object, ash);
  }
  if (yard.children.length > 0) city.add(yard);
  clearSidewalkBeds(city, lots);
  // In the yard play frame the front shrubs hide the feet from the camera.
  if (typeof location !== "undefined" && new URLSearchParams(location.search).has("yard")) {
    city.traverse((object) => {
      if (!object.name.startsWith("ash-house_shrub_")) return;
      object.updateMatrixWorld(true);
      const box = new THREE.Box3().setFromObject(object);
      if (box.max.z < 4) object.visible = false;
    });
  }
}
