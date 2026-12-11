import * as THREE from "three";
import { GLTFLoader } from "three/addons/loaders/GLTFLoader.js";
import { RoomEnvironment } from "three/addons/environments/RoomEnvironment.js";
import { EffectComposer } from "three/addons/postprocessing/EffectComposer.js";
import { RenderPass } from "three/addons/postprocessing/RenderPass.js";
import { UnrealBloomPass } from "three/addons/postprocessing/UnrealBloomPass.js";
import { OutputPass } from "three/addons/postprocessing/OutputPass.js";
import { OutlinePass } from "three/addons/postprocessing/OutlinePass.js";
import type { ShaderPass } from "three/addons/postprocessing/ShaderPass.js";
import { createGradePass, createRain, createSky, fitShadow, shadowReach, stirRain, stirSky, type Rain, type SkyUniforms } from "./atmosphere";
import { stirWind, windNow } from "./wind";
import { BUILDING_ASSET_FILES, loadBuildingAssets, type BuildingAssets } from "../building/assets.ts";
import { localToCity } from "../building/geom.ts";
import { ASH_LOFT_PIECES, ashSlabTop } from "../building/ash-loft.ts";
import { settlePieceBase } from "../building/settle.ts";
import { syncHouseholdView } from "../building/view.ts";
import { mountAshUpper } from "./ash-upper.ts";
import { terrainHeight } from "../building/occupy.ts";
import { storySurfaceY } from "../building/stories.ts";
import { dutyFaces } from "../sim/duties";
import type { World } from "../sim/types";
import { ASH_BENCH_SHRUB_SHIFT, ASH_FLOWER_BEDS, ASH_FRONT_HEDGES, BOOKCASE, insideClosedHouse, insidePavilion, PROP_TEMPLATES, seatFootprint, STRUCTURES, WALLS, type Facing } from "../sim/layout";
import { insideWorkplace, WORK_SITES, workBlocks } from "../sim/workplaces";
import { darkness, sunDirection } from "../sim/time";
import { skyLook, weatherAt } from "../sim/weather";
import { syncStreetRides } from "./street-ride";
import { seatApplianceContact } from "./appliance-contact";
import { bindCharacter, holdPhoneToEar, surfaceY, unbindCharacter, updateCharacter, type Rig } from "./character";
import { hairQuality } from "./figure/hairrig";
import { createContactProbe, type ContactProbe } from "./contact-probe";
import { clipAmount } from "./action-clip";
import { frameGarage, placeGarageAndDriveway } from "./garage";
import { seatFrontSteps } from "./front-steps";
import { createCamera, playFocus, updateCamera, type CameraRig } from "./camera";
import { createHearthMark, stirHearthMark } from "./hearth-mark";
import { mountHouseNumbers } from "./house-number";
import { tuneMaterials } from "./graphics";
import { dressYard } from "./yard-contact.ts";

export type View = {
  renderer: THREE.WebGLRenderer;
  composer: EffectComposer;
  scene: THREE.Scene;
  camera: CameraRig;
  characters: Map<string, Rig>;
  sun: THREE.DirectionalLight;
  fill: THREE.DirectionalLight;
  lamps: THREE.PointLight[];
  /** Exterior sconces beside front doors. Glass brightens with the night. */
  porchLights: THREE.PointLight[];
  porchGlass: THREE.MeshStandardMaterial[];
  /** Shared lantern glass. Intensity follows the night. */
  streetGlow: THREE.MeshStandardMaterial[];
  sky: THREE.ShaderMaterial & { uniforms: SkyUniforms };
  /** Sky and ground light; it follows the sky's colours and dims at night. */
  hemi: THREE.HemisphereLight;
  bloom: UnrealBloomPass;
  grade: ShaderPass;
  solids: THREE.Object3D[];
  walls: THREE.Object3D[];
  roofs: THREE.Object3D[];
  doors: THREE.Object3D[];
  chunks: Map<string, THREE.Object3D>;
  tools: THREE.Group;
  toolRevision: number;
  kit: BuildingAssets | null;
  /** When set, the build camera looks here instead of the whole shell. */
  lookAt: THREE.Vector3 | null;
  editing: boolean;
  /** How much of the shell stays between the camera and the work. */
  wallCut: "up" | "cut" | "down";
  /** Story the build camera is looking at. Ground is 0. */
  editStory: number;
  /** Play camera tracks the selected person. Panning turns this off. */
  follow: boolean;
  /** Where the camera looks while it is not following. */
  orbit: THREE.Vector3;
  /** Floor the play camera is opened onto. Null follows the person's own story. */
  floorWatch: number | null;
  /** Play-mode walls: the usual cut, hidden, or left standing. */
  playWalls: "cut" | "down" | "up";
  terrain: THREE.Group;
  mark: THREE.Group;
  markSpin: number;
  /** Tops of the thin floors and rugs the city already drew. */
  floorPads: THREE.Box3[];
  /** Furniture roots the play picker can trace. Keyed by the simulation id. */
  useMeshes: Map<string, THREE.Object3D>;
  outline: OutlinePass;
  /** Shade meshes whose glow follows a lamp switch. */
  shades: THREE.Mesh[];
  /** Rain around the camera. Hidden in clear weather. */
  rain: Rain;
  /** Picture settings, once the graphics control is attached. */
  graphics?: { syncSize: () => void; refresh?: () => void; settings: { highQuality: boolean } };
};

const FACING: Record<string, THREE.Vector3> = {
  n: new THREE.Vector3(0, 0, 1),
  s: new THREE.Vector3(0, 0, -1),
  e: new THREE.Vector3(1, 0, 0),
  w: new THREE.Vector3(-1, 0, 0),
};

const loader = new GLTFLoader();

async function loadModel(url: string): Promise<THREE.Group> {
  const gltf = await loader.loadAsync(url);
  return gltf.scene;
}

/** Beside the east wall, clear of the eave and the tree at the green. */
const ASH_PATIO = { x: 17.25, z: 6.15 };

/** Pad on the ground, then the table and chairs so restFeet can set their feet on it. */
async function placeAshPatio(city: THREE.Group): Promise<void> {
  const pad = new THREE.Mesh(
    new THREE.BoxGeometry(1.85, 0.06, 2.35),
    new THREE.MeshStandardMaterial({ color: "#c2b5a4", roughness: 0.94 }),
  );
  pad.name = "Patio.pad";
  pad.userData.hearth_kind = "floor";
  pad.position.set(ASH_PATIO.x, 0.03, ASH_PATIO.z);
  pad.receiveShadow = true;
  city.add(pad);

  const [tableFile, chairFile] = await Promise.all([
    loader.loadAsync("/src/building/assets/patio-table.glb"),
    loader.loadAsync("/src/building/assets/patio-chair.glb"),
  ]);
  const table = tableFile.scene;
  table.name = "Patio.table";
  table.position.set(ASH_PATIO.x, 0, ASH_PATIO.z);
  table.userData.hearth_kind = "prop";
  city.add(table);

  const seat = (z: number, yaw: number, name: string) => {
    const chair = chairFile.scene.clone(true);
    chair.name = name;
    chair.position.set(ASH_PATIO.x, 0, z);
    chair.rotation.y = yaw;
    chair.userData.hearth_kind = "prop";
    city.add(chair);
  };
  seat(ASH_PATIO.z - 0.68, 0, "Patio.chair.south");
  seat(ASH_PATIO.z + 0.68, Math.PI, "Patio.chair.north");

  for (const name of ["Patio.table", "Patio.chair.south", "Patio.chair.north"]) {
    city.getObjectByName(name)?.traverse((child) => {
      const mesh = child as THREE.Mesh;
      if (!mesh.isMesh) return;
      mesh.castShadow = true;
      mesh.receiveShadow = true;
    });
  }
}

/**
 * Two yard trees and a shrub on the east lawn of Ash House.
 * The east wall is x 16. The floor stays inside the walls. The street is z ≤ 2.7.
 * Trunks stay at y = 0, on the grass.
 */
async function placeAshYardPlants(scene: THREE.Scene): Promise<void> {
  const [treeFile, shrubFile] = await Promise.all([
    fetch("/src/building/assets/yard-tree.glb"),
    fetch("/src/building/assets/shrub.glb"),
  ]);
  if (!treeFile.ok || !shrubFile.ok) return;
  const [treeGltf, shrubGltf] = await Promise.all([
    loader.parseAsync(await treeFile.arrayBuffer(), ""),
    loader.parseAsync(await shrubFile.arrayBuffer(), ""),
  ]);
  const yard = new THREE.Group();
  yard.name = "ash-yard-plants";
  const spots: { source: THREE.Object3D; x: number; z: number; yaw: number; scale: number }[] = [
    { source: treeGltf.scene, x: 17.55, z: 8.0, yaw: 0.6, scale: 1.05 },
    { source: treeGltf.scene, x: 17.7, z: 11.15, yaw: 2.2, scale: 0.98 },
    { source: shrubGltf.scene, x: 17.25, z: 9.5, yaw: 1.0, scale: 1.15 },
  ];
  for (const spot of spots) {
    const plant = spot.source.clone(true);
    plant.position.set(spot.x, 0, spot.z);
    plant.rotation.y = spot.yaw;
    plant.scale.setScalar(spot.scale);
    plant.traverse((child) => {
      const mesh = child as THREE.Mesh;
      if (!mesh.isMesh) return;
      mesh.castShadow = true;
      mesh.receiveShadow = true;
    });
    yard.add(plant);
  }
  scene.add(yard);
}

/** Door leaf's outer face on Ash: the foundation face just south of the wall at z 3. */
const ASH_STOOP = { x: 10, y: 0, z: 2.965 };
/** Ash's finished floor stands on a raised foundation; the stoop's deck climbs to it. */
const ASH_THRESHOLD = 0.335;
/** Top of the porch deck as authored in porch.glb (landing 0.18 plus a 6 cm deck). */
const STOOP_DECK_TOP = 0.24;

/** Covered stoop on Ash's front door. Steps run from that face down to the yard. */
async function placeAshFront(city: THREE.Object3D): Promise<void> {
  const [steps, porch] = await Promise.all([
    loadModel("/src/building/assets/front-steps.glb"),
    loadModel("/src/building/assets/porch.glb"),
  ]);
  const ash = city.getObjectByName("chunk_ash-house") ?? city;
  const stoop = new THREE.Group();
  stoop.name = "ash-front";
  stoop.position.set(ASH_STOOP.x, ASH_STOOP.y, ASH_STOOP.z);
  // Treads and deck are solid from the ground, so stretching them keeps them seated
  // while the top landing meets the raised threshold. Posts and roof keep their size.
  const lift = ASH_THRESHOLD / STOOP_DECK_TOP;
  // The glTF loader drops the dot from node names, so match either spelling.
  const lifted = new Set(["Steps.front", "Stepsfront", "Porch.deck", "Porchdeck"]);
  for (const piece of [steps, porch]) {
    piece.traverse((child) => {
      if (lifted.has(child.name)) child.scale.y *= lift;
    });
  }
  for (const piece of [steps, porch]) {
    piece.traverse((child) => {
      const mesh = child as THREE.Mesh;
      if (!mesh.isMesh) return;
      mesh.castShadow = true;
      mesh.receiveShadow = true;
    });
    stoop.add(piece);
  }
  ash.add(stoop);
  const oldStep = city.getObjectByName("ash-house_step");
  if (oldStep) oldStep.visible = false;
}

/** Ash House's right front windows, which carry the authored planter mesh. */
const FRONT_BOX_SILLS = [
  { id: "front-a", x: 12.4675, z: 2.785 },
  { id: "front-b", x: 14.5825, z: 2.785 },
];

/**
 * Two boxes on the sills of Ash House's right front windows.
 * The mesh origin is the bottom center of the trough.
 */
async function addFrontWindowBoxes(city: THREE.Object3D): Promise<void> {
  try {
    const response = await fetch("/src/building/assets/window-box.glb");
    if (!response.ok) return;
    const gltf = await loader.parseAsync(await response.arrayBuffer(), "");
    for (const sill of FRONT_BOX_SILLS) {
      const box = gltf.scene.clone(true);
      box.name = `WindowBox.${sill.id}`;
      // The deeper sill board tops out at 0.955 and runs from z 2.74 to 2.90,
      // with the siding face at about 2.89. The trough is 0.21 deep, so this
      // center rests it on the board with its back against the siding.
      box.position.set(sill.x, 0.955, 2.785);
      box.traverse((child) => {
        const mesh = child as THREE.Mesh;
        if (!mesh.isMesh) return;
        mesh.castShadow = true;
        mesh.receiveShadow = true;
      });
      city.add(box);
    }
  } catch {
    // The street still loads if the planter mesh is missing.
  }
}

const _seat = new THREE.Vector3();
const _local = new THREE.Vector3();
/** glTF node names lose their dots once Three binds them, so the authored name is kept too. */
const FLOOR_PIECE = /^(Seat|Table|Stand|Desk|Bed|Pantry|Larder|Sofa|Bench|Cupboard|Counter|Bookcase|Bookshelf)(?:\.kit|kit)/;
/** Beds, sofas, tables, bookcases, and desks stay off the plaster and the baseboard. */
const WALL_CLEAR = /bed|sofa|table|desk|cupboard|bookcase|bookshelf|larder/i;
const WALL_GAP = 0.04;

function sourceName(obj: THREE.Object3D): string {
  return String(obj.userData.name ?? obj.name);
}

/** Thin floors and rugs, in world space, so feet can meet the surface they draw. */
function collectFloorPads(root: THREE.Object3D): THREE.Box3[] {
  const pads: THREE.Box3[] = [];
  root.updateMatrixWorld(true);
  root.traverse((obj) => {
    const mesh = obj as THREE.Mesh;
    if (!mesh.isMesh) return;
    const kind = String(obj.userData.hearth_kind ?? "");
    const name = sourceName(obj);
    if (kind !== "floor" && !/rug/i.test(name) && !/rug/i.test(obj.name)) return;
    const box = new THREE.Box3().setFromObject(mesh);
    if (box.max.y - box.min.y > 0.25) return;
    pads.push(box);
  });
  return pads;
}

function floorTopAt(pads: readonly THREE.Box3[], x: number, z: number): number {
  let top = 0;
  for (const box of pads) {
    if (x < box.min.x || x > box.max.x || z < box.min.z || z > box.max.z) continue;
    if (box.max.y > top) top = box.max.y;
  }
  return top;
}

function isFloorPiece(obj: THREE.Object3D): boolean {
  const kind = String(obj.userData.hearth_kind ?? "");
  const build = String(obj.userData.hearth_build ?? "");
  const parentKind = String(obj.parent?.userData.hearth_kind ?? "");
  if (parentKind === "prop") return false;
  if (kind === "prop" || build === "piece") return true;
  return FLOOR_PIECE.test(sourceName(obj)) || FLOOR_PIECE.test(obj.name);
}

function ancestorIn(obj: THREE.Object3D, set: ReadonlySet<THREE.Object3D>): boolean {
  let parent = obj.parent;
  while (parent) {
    if (set.has(parent)) return true;
    parent = parent.parent;
  }
  return false;
}

function moveWorld(obj: THREE.Object3D, dx: number, dy: number, dz: number): void {
  obj.getWorldPosition(_local);
  _local.x += dx;
  _local.y += dy;
  _local.z += dz;
  if (obj.parent) obj.parent.worldToLocal(_local);
  obj.position.copy(_local);
}

function finiteBox(obj: THREE.Object3D): THREE.Box3 | null {
  const box = new THREE.Box3().setFromObject(obj);
  if (!Number.isFinite(box.min.y) || !Number.isFinite(box.max.y)) return null;
  return box;
}

/** A lamp or other small object standing on the piece, not the room around it. */
function ridersOf(root: THREE.Object3D, piece: THREE.Object3D, pieceBox: THREE.Box3): THREE.Object3D[] {
  const found: THREE.Object3D[] = [];
  const deck = pieceBox.max.y;
  root.traverse((obj) => {
    if (obj === piece || ancestorIn(obj, new Set([piece]))) return;
    const kind = String(obj.userData.hearth_kind ?? "");
    if (kind !== "furniture" && kind !== "light_socket") return;
    if (kind === "light_socket") {
      obj.getWorldPosition(_seat);
      if (_seat.y < deck - 0.08 || _seat.y > deck + 0.85) return;
      if (_seat.x < pieceBox.min.x - 0.02 || _seat.x > pieceBox.max.x + 0.02) return;
      if (_seat.z < pieceBox.min.z - 0.02 || _seat.z > pieceBox.max.z + 0.02) return;
      found.push(obj);
      return;
    }
    const box = finiteBox(obj);
    if (!box || box.min.y < deck - 0.08 || box.min.y > deck + 0.85) return;
    const cx = (box.min.x + box.max.x) / 2;
    const cz = (box.min.z + box.max.z) / 2;
    if (cx < pieceBox.min.x - 0.02 || cx > pieceBox.max.x + 0.02) return;
    if (cz < pieceBox.min.z - 0.02 || cz > pieceBox.max.z + 0.02) return;
    found.push(obj);
  });
  return found.filter((obj) => !found.some((other) => other !== obj && ancestorIn(obj, new Set([other]))));
}

function plasterAndBoards(root: THREE.Object3D): THREE.Box3[] {
  const boxes: THREE.Box3[] = [];
  root.traverse((obj) => {
    const mesh = obj as THREE.Mesh;
    if (!mesh.isMesh) return;
    const kind = String(obj.userData.hearth_kind ?? "");
    const name = sourceName(obj);
    const board = kind === "trim" && /_base/.test(name);
    if (kind !== "wall" && !board) return;
    const box = finiteBox(mesh);
    if (box) boxes.push(box);
  });
  return boxes;
}

/** Slide a piece out of the plaster and the baseboard until a small gap shows. */
function easeOffWalls(piece: THREE.Object3D, riders: readonly THREE.Object3D[], walls: readonly THREE.Box3[]): void {
  if (!WALL_CLEAR.test(sourceName(piece)) && !WALL_CLEAR.test(piece.name)) return;
  for (let pass = 0; pass < 4; pass += 1) {
    piece.updateWorldMatrix(true, true);
    const box = finiteBox(piece);
    if (!box) return;
    let pushX = 0;
    let pushZ = 0;
    let deepest = 0;
    const cx = (box.min.x + box.max.x) / 2;
    const cz = (box.min.z + box.max.z) / 2;
    for (const wall of walls) {
      const overlapX = Math.min(box.max.x, wall.max.x) - Math.max(box.min.x, wall.min.x);
      const overlapY = Math.min(box.max.y, wall.max.y) - Math.max(box.min.y, wall.min.y);
      const overlapZ = Math.min(box.max.z, wall.max.z) - Math.max(box.min.z, wall.min.z);
      if (overlapX <= 0.001 || overlapY <= 0.001 || overlapZ <= 0.001) continue;
      const wx = (wall.min.x + wall.max.x) / 2;
      const wz = (wall.min.z + wall.max.z) / 2;
      if (overlapX < overlapZ) {
        if (overlapX <= deepest) continue;
        deepest = overlapX;
        pushX = (cx < wx ? -1 : 1) * (overlapX + WALL_GAP);
        pushZ = 0;
      } else {
        if (overlapZ <= deepest) continue;
        deepest = overlapZ;
        pushZ = (cz < wz ? -1 : 1) * (overlapZ + WALL_GAP);
        pushX = 0;
      }
    }
    if (deepest <= 0) return;
    moveWorld(piece, pushX, 0, pushZ);
    for (const rider of riders) moveWorld(rider, pushX, 0, pushZ);
  }
}

/**
 * Sit a floor-standing piece on the finished floor (or the rug on it).
 * The mesh bottom is the feet, not the object origin. A hood or a microwave
 * that already lives well above the boards is left where it was hung.
 */
const _box = new THREE.Box3();

/** Floor-standing pieces, matched by kind, build flag, or authored (dotted or dotless) name. */
function standsOnFloor(obj: THREE.Object3D): boolean {
  return isFloorPiece(obj);
}

/** Asphalt and paint that share the lane plane, a hair above the lawn so the lines stay on the road. */
function layRoad(parent: THREE.Object3D) {
  const x0 = -40;
  const x1 = 120;
  const z0 = -9.5;
  // Matches NORTH_LIP in build_assets.py, where the gutter starts.
  const z1 = -3.18;
  const length = x1 - x0;
  const width = z1 - z0;
  const cx = (x0 + x1) / 2;
  const cz = (z0 + z1) / 2;
  const y = 0.018;

  const canvas = document.createElement("canvas");
  canvas.width = 512;
  canvas.height = 64;
  const ctx = canvas.getContext("2d");
  if (!ctx) return;
  ctx.fillStyle = "#3a3e44";
  ctx.fillRect(0, 0, canvas.width, canvas.height);
  for (let i = 0; i < 2200; i += 1) {
    const tone = 42 + Math.floor(Math.random() * 36);
    ctx.fillStyle = `rgba(${tone},${tone + 1},${tone + 3},0.35)`;
    ctx.fillRect(Math.random() * canvas.width, Math.random() * canvas.height, 2, 1);
  }
  const map = new THREE.CanvasTexture(canvas);
  map.wrapS = THREE.RepeatWrapping;
  map.wrapT = THREE.RepeatWrapping;
  map.repeat.set(48, 3);
  map.colorSpace = THREE.SRGBColorSpace;
  map.anisotropy = 4;

  const group = new THREE.Group();
  group.name = "lane-road";
  const asphalt = new THREE.Mesh(
    new THREE.PlaneGeometry(length, width),
    new THREE.MeshStandardMaterial({
      map,
      roughness: 0.94,
      metalness: 0.03,
      polygonOffset: true,
      polygonOffsetFactor: -1,
      polygonOffsetUnits: -1,
    }),
  );
  asphalt.rotation.x = -Math.PI / 2;
  asphalt.position.set(cx, y, cz);
  asphalt.receiveShadow = true;
  asphalt.renderOrder = 1;
  group.add(asphalt);

  const white = new THREE.MeshStandardMaterial({
    color: "#f4f1e8",
    roughness: 0.62,
    polygonOffset: true,
    polygonOffsetFactor: -4,
    polygonOffsetUnits: -4,
  });
  const yellow = white.clone();
  yellow.color.set("#e2c04a");

  const edgeInset = 0.28;
  for (const z of [z0 + edgeInset, z1 - edgeInset]) {
    const edge = new THREE.Mesh(new THREE.PlaneGeometry(length - 0.8, 0.12), white);
    edge.rotation.x = -Math.PI / 2;
    edge.position.set(cx, y + 0.004, z);
    edge.receiveShadow = true;
    edge.renderOrder = 2;
    group.add(edge);
  }

  const dash = 1.7;
  const gap = 1.5;
  const centerZ = (z0 + z1) / 2;
  for (let x = x0 + 0.8; x < x1 - 0.6; x += dash + gap) {
    const span = Math.min(dash, x1 - 0.4 - x);
    if (span < 0.4) break;
    const mark = new THREE.Mesh(new THREE.PlaneGeometry(span, 0.14), yellow);
    mark.rotation.x = -Math.PI / 2;
    mark.position.set(x + span / 2, y + 0.004, centerZ);
    mark.receiveShadow = true;
    mark.renderOrder = 2;
    group.add(mark);
  }
  parent.add(group);
}

function restFeet(root: THREE.Object3D, pads: readonly THREE.Box3[]) {
  root.updateMatrixWorld(true);
  const found: THREE.Object3D[] = [];
  root.traverse((obj) => {
    if (isFloorPiece(obj)) found.push(obj);
  });
  const pieces = found.filter((obj) => !ancestorIn(obj, new Set(found)));
  const walls = plasterAndBoards(root);
  for (const piece of pieces) {
    if (String(piece.userData.hearth_build ?? "") === "piece") {
      // A piece moved in build mode settles by its mesh base, up or down, onto the finished floor.
      settlePieceBase(piece, Number(piece.userData.hearth_story ?? 0));
      continue;
    }
    const box = finiteBox(piece);
    if (!box) continue;
    piece.getWorldPosition(_seat);
    const top = floorTopAt(pads, _seat.x, _seat.z);
    if (top <= 0.02) continue;
    const delta = top - box.min.y;
    const settle = delta > 0.01 || (delta < -0.01 && delta > -0.15);
    const clear = WALL_CLEAR.test(sourceName(piece)) || WALL_CLEAR.test(piece.name);
    const riders = settle || clear ? ridersOf(root, piece, box) : [];
    if (settle) {
      moveWorld(piece, 0, delta, 0);
      for (const rider of riders) moveWorld(rider, 0, delta, 0);
      root.updateMatrixWorld(true);
    }
    if (clear) easeOffWalls(piece, riders, walls);
  }
}

/** Move authored pieces onto the seated plan, then build the bookcase there. */
function placeSeatedProps(root: THREE.Object3D) {
  for (const prop of PROP_TEMPLATES) {
    const node = root.getObjectByName(prop.id);
    if (node) {
      node.position.x = prop.x;
      node.position.z = prop.z;
      continue;
    }
    if (prop.id !== "ash-bedroom-bookcase") continue;
    const caseMesh = makeBookcase();
    caseMesh.position.set(prop.x, 0, prop.z);
    root.add(caseMesh);
  }
}

function makeBookcase(): THREE.Group {
  const group = new THREE.Group();
  group.name = "ash-bedroom-bookcase";
  group.userData.hearth_kind = "prop";
  group.userData.hearth_use = "ash-bedroom-bookcase";
  const wood = new THREE.MeshStandardMaterial({ color: "#c49a62", roughness: 0.62 });
  const backMat = new THREE.MeshStandardMaterial({ color: "#a67c48", roughness: 0.7 });
  const { sx, sz } = BOOKCASE;
  const height = 1.68;
  const thick = 0.028;
  const add = (w: number, h: number, d: number, x: number, y: number, z: number, material: THREE.Material) => {
    const mesh = new THREE.Mesh(new THREE.BoxGeometry(w, h, d), material);
    mesh.position.set(x, y, z);
    mesh.castShadow = true;
    mesh.receiveShadow = true;
    group.add(mesh);
  };
  add(thick, height, sz, sx / 2 - thick / 2, height / 2, 0, backMat);
  add(sx, height, thick, 0, height / 2, sz / 2 - thick / 2, wood);
  add(sx, height, thick, 0, height / 2, -sz / 2 + thick / 2, wood);
  const shelfCount = 5;
  for (let i = 0; i < shelfCount; i += 1) {
    const y = 0.05 + (i * (height - 0.1)) / (shelfCount - 1);
    add(sx - 0.02, 0.02, sz - thick * 2, -0.006, y, 0, wood);
  }
  const colors = ["#6ea8c9", "#d36b8a", "#7d9a62", "#efe4c8", "#c9844a", "#3f5e86", "#b5523a", "#8a6bb5"];
  const shelfY = [0.05, 0.44, 0.83, 1.22];
  shelfY.forEach((base, row) => {
    let z = -sz / 2 + 0.08;
    for (let n = 0; n < 4; n += 1) {
      const w = 0.06 + ((row + n) % 3) * 0.012;
      const h = 0.22 + ((row * 3 + n) % 4) * 0.02;
      const color = colors[(row * 3 + n) % colors.length] ?? "#efe4c8";
      add(0.05, h, w, -0.04, base + 0.02 + h / 2, z + w / 2, new THREE.MeshStandardMaterial({ color, roughness: 0.55 }));
      z += w + 0.012;
    }
  });
  return group;
}

/** Pull a mesh that still intersects a wall back into the room. */
function clearWalls(root: THREE.Object3D) {
  root.updateMatrixWorld(true);
  const moved: THREE.Object3D[] = [];
  root.traverse((obj) => {
    if (moved.some((parent) => obj.parent === parent || parent === obj)) return;
    const kind = String(obj.userData.hearth_kind ?? "");
    const plant = kind === "furniture" && /plant$/i.test(obj.name);
    if (!standsOnFloor(obj) && !plant) return;
    if (/curtain|rod|banner/i.test(obj.name)) return;
    _box.setFromObject(obj);
    if (_box.isEmpty()) return;
    const sx = _box.max.x - _box.min.x;
    const sz = _box.max.z - _box.min.z;
    const cx = (_box.min.x + _box.max.x) / 2;
    const cz = (_box.min.z + _box.max.z) / 2;
    const shell = STRUCTURES.find((item) => cx >= item.minX - 0.2 && cx <= item.maxX + 0.2 && cz >= item.minZ - 0.2 && cz <= item.maxZ + 0.2);
    if (!shell) return;
    const next = seatFootprint(cx, cz, sx, sz, shell.id);
    const dx = next.x - cx;
    const dz = next.z - cz;
    if (Math.abs(dx) < 0.005 && Math.abs(dz) < 0.005) return;
    obj.position.x += dx;
    obj.position.z += dz;
    moved.push(obj);
  });
}

const OUTWARD: Record<Facing, [number, number]> = {
  n: [0, 1],
  s: [0, -1],
  e: [1, 0],
  w: [-1, 0],
};

/**
 * A planted trough on every exterior sill. It sits on the sill rail, between
 * the jambs, and in front of the glass, with its back a few millimetres into
 * the siding.
 */
function plantWindowBoxes(city: THREE.Object3D): void {
  const holder = new THREE.Group();
  holder.name = "window-boxes";
  const wood = new THREE.MeshStandardMaterial({ color: "#a24b2e", roughness: 0.7 });
  const soilMat = new THREE.MeshStandardMaterial({ color: "#3d2a1c", roughness: 0.95 });
  const leaf = new THREE.MeshStandardMaterial({ color: "#2f7a34", roughness: 0.55 });
  const leafDeep = new THREE.MeshStandardMaterial({ color: "#1f5a32", roughness: 0.6 });
  const bloom = new THREE.MeshStandardMaterial({ color: "#e24b62", roughness: 0.45 });
  const boxGeo = new THREE.BoxGeometry(1, 1, 1);
  const ball = new THREE.SphereGeometry(0.1, 12, 8);
  // Matches windowed_wall in art/blender/build_assets.py: the sill board is
  // 0.055 thick with its base 0.02 under the opening, and the jambs are 0.08.
  const sill = 0.92;
  const sillTop = sill - 0.02 + 0.055;
  const jamb = 0.08;
  const winW = 0.92;
  const boxW = winW - jamb * 2;
  const boxD = 0.2;
  const boxH = 0.22;

  for (const wall of WALLS) {
    if (!wall.exterior || !wall.window || wall.surface !== "plaster") continue;
    // Birch and Cedar shells stand on a foundation; their seat node carries that lift.
    const seat = city.getObjectByName(`${wall.structureId}_seat`);
    const ledge = sillTop + (seat ? seat.position.y : 0);
    const along = wall.sx >= wall.sz;
    const length = along ? wall.sx : wall.sz;
    if (length < 2.2) continue;
    const margin = 0.36;
    const usable = Math.max(0.4, length - margin * 2);
    const count = Math.max(1, Math.min(4, Math.floor(usable / 1.45)));
    const slot = usable / count;
    const thick = along ? wall.sz : wall.sx;
    const out = thick * 0.5 - 0.008 + boxD * 0.5;
    const [ox, oz] = OUTWARD[wall.facing];
    for (let i = 0; i < count; i++) {
      const local = -length * 0.5 + margin + slot * (i + 0.5);
      const x = (along ? wall.x + local : wall.x) + ox * out;
      const z = (along ? wall.z : wall.z + local) + oz * out;
      // The authored planter already sits on these sills.
      if (FRONT_BOX_SILLS.some((front) => Math.hypot(front.x - x, front.z - z) < 0.4)) continue;
      const trough = new THREE.Mesh(boxGeo, wood);
      trough.scale.set(along ? boxW : boxD, boxH, along ? boxD : boxW);
      trough.position.set(x, ledge + boxH * 0.5, z);
      trough.castShadow = true;
      trough.receiveShadow = true;
      trough.name = `WindowBox.${wall.structureId}.${wall.facing}.${i}`;
      holder.add(trough);

      const soil = new THREE.Mesh(boxGeo, soilMat);
      const soilH = 0.045;
      soil.scale.set(along ? boxW - 0.08 : boxD - 0.06, soilH, along ? boxD - 0.06 : boxW - 0.08);
      soil.position.set(x, ledge + boxH - soilH * 0.35, z);
      holder.add(soil);

      const plants: [number, number, THREE.Material][] = [
        [-0.24, 0.13, leaf],
        [0.02, 0.18, leafDeep],
        [0.22, 0.12, bloom],
      ];
      for (const [alongOff, radius, material] of plants) {
        const plant = new THREE.Mesh(ball, material);
        const scale = radius / 0.1;
        plant.scale.setScalar(scale);
        plant.position.set(
          x + (along ? alongOff : ox * 0.02),
          ledge + boxH + radius * 0.55,
          z + (along ? oz * 0.02 : alongOff),
        );
        plant.castShadow = true;
        holder.add(plant);
      }
    }
  }
  city.add(holder);
}

export async function createView(host: HTMLElement, world: World): Promise<View> {
  const renderer = new THREE.WebGLRenderer({ antialias: true, powerPreference: "high-performance" });
  renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 1.5));
  renderer.setSize(window.innerWidth, window.innerHeight);
  renderer.shadowMap.enabled = true;
  renderer.shadowMap.type = THREE.PCFSoftShadowMap;
  renderer.toneMapping = THREE.ACESFilmicToneMapping;
  renderer.toneMappingExposure = 0.92;
  renderer.outputColorSpace = THREE.SRGBColorSpace;
  host.appendChild(renderer.domElement);

  const scene = new THREE.Scene();
  const pmrem = new THREE.PMREMGenerator(renderer);
  scene.environment = pmrem.fromScene(new RoomEnvironment(), 0.04).texture;
  scene.environmentIntensity = 0.4;
  scene.fog = new THREE.Fog("#d5e4f2", 48, 120);

  const sky = createSky();
  const skyDome = new THREE.Mesh(new THREE.SphereGeometry(160, 48, 24), sky);
  skyDome.name = "sky-dome";
  skyDome.frustumCulled = false;
  scene.add(skyDome);
  const rain = createRain();
  scene.add(rain);

  const city = await loadModel("/models/cinder-lane.glb");
  mountHouseNumbers(city);
  scene.add(city);
  dressPlainWorkplaces(scene);
  dressDutyFaces(scene, world);
  seatFrontSteps(city);
  await placeComputer(city);
  await placeAshPatio(city);
  await hangBalcony(city);
  const beforeGarage = new Set(scene.children);
  await placeGarageAndDriveway(scene);
  // The garage stands west of Ash House, right under the play camera's default line into the
  // kitchen and laundry: it is put away like a porch canopy while it hides the person.
  for (const child of scene.children) if (!beforeGarage.has(child)) child.userData.hearth_canopy = true;
  await placeAshYardPlants(scene);
  await placeAshFront(city);
  layRoad(scene);
  await addFrontWindowBoxes(city);
  plantWindowBoxes(city);
  const floorPads = collectFloorPads(city);
  placeSeatedProps(city);
  restFeet(city, floorPads);
  clearWalls(city);
  restFeet(city, floorPads);
  seatApplianceContact(city, floorPads);
  const laundry = await placeLaundry();
  if (laundry) scene.add(laundry);
  await placeLeaningBicycle(scene);

  const solids: THREE.Object3D[] = [];
  const walls: THREE.Object3D[] = [];
  const roofs: THREE.Object3D[] = [];
  const doors: THREE.Object3D[] = [];
  const chunks = new Map<string, THREE.Object3D>();
  const lamps: THREE.PointLight[] = [];
  const shades: THREE.Mesh[] = [];
  const streetGlow: THREE.MeshStandardMaterial[] = [];

  city.traverse((obj) => {
    const kind = String(obj.userData.hearth_kind ?? "");
    const mesh = obj as THREE.Mesh;
    if (mesh.isMesh) {
      mesh.castShadow = kind !== "ground" && kind !== "floor" && kind !== "ceiling";
      mesh.receiveShadow = true;
      const mat = mesh.material as THREE.MeshStandardMaterial;
      if (mat && mat.transparent && mat.opacity < 0.7) mesh.castShadow = false;
      if (kind === "wall" && Number(obj.userData.hearth_exterior) === 1) solids.push(mesh);
    }
    if (kind === "wall") walls.push(obj);
    if (kind === "roof" || kind === "ceiling" || kind === "awning") roofs.push(obj);
    if (kind === "door") doors.push(obj);
    if (kind === "chunk") {
      const id = String(obj.userData.hearth_chunk ?? "");
      if (id) chunks.set(id, obj);
    }
    if (obj.name === "ash_lamp" && mesh.isMesh) {
      obj.userData.hearth_use = "ash-lamp";
      const material = mesh.material;
      if (!Array.isArray(material) && material instanceof THREE.MeshStandardMaterial) {
        material.userData.restEmissive = material.emissive.clone();
        shades.push(mesh);
      }
    }
    if (kind === "light_socket") {
      const lampKind = String(obj.userData.hearth_lamp ?? "");
      const light =
        lampKind === "bed"
          ? new THREE.PointLight("#ffb060", 0, 3.6, 2)
          : lampKind === "work"
            ? new THREE.PointLight("#ffe6c4", 2.4, 7.5, 2)
            : new THREE.PointLight("#ffd2a8", 0, 14, 2);
      light.castShadow = false;
      light.userData.hearth_lamp = lampKind === "bed" || lampKind === "work" ? lampKind : "";
      if (lampKind === "bed") light.userData.hearth_switch = "ash-lamp";
      obj.add(light);
      lamps.push(light);
    }
    if (mesh.isMesh && String(obj.userData.hearth_glow ?? "") === "street") {
      const mats = Array.isArray(mesh.material) ? mesh.material : [mesh.material];
      for (const mat of mats) {
        if (mat instanceof THREE.MeshStandardMaterial && !streetGlow.includes(mat)) streetGlow.push(mat);
      }
    }
  });

  // The model's beds are about 1.72 m long, shorter than their place in the world (the bed's
  // block) and shorter than a tall sleeper: each is stretched along its length to fill its block.
  for (const object of world.objects) {
    if (object.kind !== "bed" || !object.block) continue;
    const bed = city.getObjectByName(object.id);
    if (!bed) continue;
    const box = new THREE.Box3().setFromObject(bed);
    const size = box.getSize(new THREE.Vector3());
    const long = size.z >= size.x ? "z" : "x";
    const want = Math.max(object.block.sx, object.block.sz);
    if (size[long] > 0.5 && size[long] < want) {
      const centre = box.getCenter(new THREE.Vector3());
      const k = want / size[long];
      // (Scaled about the bed's middle in the world, whatever its own origin.)
      bed.updateMatrixWorld(true);
      // (The bed's own axis that lies along the world's long one, if it or its parents are turned.)
      const q = bed.getWorldQuaternion(new THREE.Quaternion());
      const alongX = Math.abs(new THREE.Vector3(1, 0, 0).applyQuaternion(q)[long]);
      const own = alongX > 0.7 ? "x" : "z";
      bed.scale[own] *= k;
      bed.updateMatrixWorld(true);
      const moved = new THREE.Box3().setFromObject(bed).getCenter(new THREE.Vector3());
      const shift = bed.parent ? bed.parent.worldToLocal(centre.clone()).sub(bed.parent.worldToLocal(moved)) : centre.clone().sub(moved);
      bed.position.add(shift);
      bed.updateMatrixWorld(true);
    }
  }

  const loft = mountAshUpper(city);
  walls.push(...loft.walls);
  roofs.push(...loft.roofs);

  const characters = new Map<string, Rig>();
  for (const agent of world.agents) {
    const rig = bindCharacter(agent);
    characters.set(agent.id, rig);
    scene.add(rig.wrapper);
  }

  const sun = new THREE.DirectionalLight("#fff4e2", 1.15);
  sun.castShadow = true;
  sun.shadow.mapSize.set(2048, 2048);
  sun.shadow.camera.left = -48;
  sun.shadow.camera.right = 48;
  sun.shadow.camera.top = 36;
  sun.shadow.camera.bottom = -28;
  sun.shadow.camera.near = 1;
  sun.shadow.camera.far = 110;
  sun.shadow.bias = -0.00025;
  sun.shadow.normalBias = 0.04;
  sun.target.position.set(0, 0, 4);
  scene.add(sun, sun.target);

  const hemi = new THREE.HemisphereLight("#d5e8f8", "#d2c2a8", HEMI_DAY);
  scene.add(hemi);
  const fill = new THREE.DirectionalLight("#ffe0c2", 0.16);
  fill.position.set(-12, 8, 6);
  scene.add(fill);

  const mark = createHearthMark();
  mark.visible = false;
  scene.add(mark);

  const camera = createCamera(window.innerWidth / window.innerHeight);
  const composer = new EffectComposer(renderer);
  composer.addPass(new RenderPass(scene, camera.camera));
  const bloom = new UnrealBloomPass(new THREE.Vector2(window.innerWidth, window.innerHeight), 0.04, 0.35, 0.92);
  composer.addPass(bloom);
  const outline = new OutlinePass(new THREE.Vector2(window.innerWidth, window.innerHeight), scene, camera.camera);
  // Full resolution, no glow: a thin solid white line around the whole mesh.
  outline.downSampleRatio = 1;
  outline.edgeStrength = 6;
  outline.edgeGlow = 0;
  outline.edgeThickness = 1;
  outline.pulsePeriod = 0;
  outline.visibleEdgeColor.set("#ffffff");
  outline.hiddenEdgeColor.set("#ffffff");
  outline.setSize(window.innerWidth, window.innerHeight);
  composer.addPass(outline);
  composer.addPass(new OutputPass());
  const grade = createGradePass();
  composer.addPass(grade);
  const useMeshes = new Map<string, THREE.Object3D>();
  indexUseMeshes(city, useMeshes);
  indexUseMeshes(scene, useMeshes);

  const tools = new THREE.Group();
  tools.name = "street-tools";
  scene.add(tools);
  const terrain = new THREE.Group();
  terrain.name = "shaped-ground";
  scene.add(terrain);
  const kit = await loadKit();
  seatAshChimney(city, kit?.chimney, roofs);
  // The export's bare foliage ball in the Ash bedroom hall (its pot sat under the raised floor):
  // it read as a stray green ball in the way, and nobody walked round it.
  city.getObjectByName("ash_plant")?.removeFromParent();
  tuckAshPlanters(city);
  trimCornerShrub(city);
  clearBenchFront(city);
  placeAshYard(chunks.get("ash-house") ?? scene, kit);
  if (kit) walls.push(...placeBathroom(scene, kit));
  await placeTelevision(scene, useMeshes);
  placeKitchenCounter(scene, useMeshes);
  groupDiningSet(city, useMeshes);
  const spot = world.objects.find((object) => object.id === "ash-phone");
  if (kit?.phone && spot) {
    const placed = kit.phone.clone(true);
    placed.traverse((child) => {
      const original = child.userData.name;
      if (typeof original === "string" && original.length > 0) child.name = original;
    });
    placed.name = "Phone.kit";
    placed.position.set(spot.x, 0, spot.z);
    placed.rotation.y = spot.yaw;
    placed.userData.hearth_use = spot.id;
    placed.traverse((child) => {
      const mesh = child as THREE.Mesh;
      if (!mesh.isMesh) return;
      mesh.castShadow = true;
      mesh.receiveShadow = true;
    });
    scene.add(placed);
    indexUseMeshes(placed, useMeshes);
  }
  placeBookcase(scene, kit, useMeshes);
  placeLoftDen(scene, kit, useMeshes);
  indexUseMeshes(scene, useMeshes);
  const porch = await mountPorchLights(scene);
  await plantAshFlowerBeds(scene, city);
  // Seat the yard set on the grass inside the fence. Pieces the street already has are kept where they stand.
  await dressYard(city, async (url) => (await loader.loadAsync(url)).scene, scene);
  await swapAshFrontDoor(doors, city, solids, walls);
  if (kit?.hedge) plantTrimmedHedges(city, kit.hedge);
  await placeLivingRoomStereo(scene, floorPads);
  indexUseMeshes(scene, useMeshes);
  if (kit?.frontGate) placeFrontGates(city, kit.frontGate);

  const lookAt = frameGarage(camera, null);
  return { renderer, composer, scene, camera, characters, sun, fill, lamps, streetGlow, porchLights: porch.lights, porchGlass: porch.glass, sky, solids, walls, roofs, doors, chunks, tools, toolRevision: -1, mark, markSpin: 0, kit, editing: false, wallCut: "cut", editStory: 0, follow: true, orbit: new THREE.Vector3(10, 1.5, 8), floorWatch: null, playWalls: "cut", lookAt, terrain, floorPads, useMeshes, outline, shades, rain, hemi, bloom, grade };
}

/** Sets the computer on the writing desk. The desk mesh itself stays as exported. */
async function placeComputer(city: THREE.Object3D): Promise<void> {
  try {
    const response = await fetch("/src/building/assets/computer.glb");
    if (!response.ok) return;
    const parsed = await loader.parseAsync(await response.arrayBuffer(), "");
    const template = parsed.scene;
    city.traverse((obj) => {
      const id = String(obj.userData.hearth_id ?? "");
      if (obj.name !== "ash-desk" && id !== "ash-desk") return;
      const computer = template.clone(true);
      computer.name = "Computer.ash-desk";
      obj.add(computer);
    });
  } catch {
    // The desk still works if the computer file is missing.
  }
}

/** The masonry stack from chimney.glb, seated on the Ash House ridge. */
function seatAshChimney(city: THREE.Object3D, chimney: THREE.Object3D | undefined, roofs: THREE.Object3D[]): void {
  const block = city.getObjectByName("ash-house_chimney");
  if (!chimney) return;
  if (block) {
    const index = roofs.indexOf(block);
    if (index >= 0) roofs.splice(index, 1);
    block.removeFromParent();
  }
  const stack = chimney.clone(true);
  stack.name = "ash-house_masonry_chimney";
  stack.userData.hearth_kind = "roof";
  stack.userData.hearth_structure = "ash-house";
  stack.traverse((child) => {
    const mesh = child as THREE.Mesh;
    if (!mesh.isMesh) return;
    mesh.castShadow = true;
    mesh.receiveShadow = true;
  });
  const x = 14.4;
  const z = 8;
  const surfaces = roofs.filter((roof) => roof.userData.hearth_structure === "ash-house" && (roof as THREE.Mesh).isMesh);
  city.updateMatrixWorld(true);
  const hits = new THREE.Raycaster(new THREE.Vector3(x, 12, z), new THREE.Vector3(0, -1, 0)).intersectObjects(surfaces, false);
  const seat = hits[0]?.point.y ?? 4.02;
  stack.position.set(x, seat - 0.18, z);
  city.add(stack);
  roofs.push(stack);
}

/** The two long beds sit on the sidewalk. Slide them onto the grass behind the fence, beside the path. */
function tuckAshPlanters(city: THREE.Object3D): void {
  const lift = 0.73;
  for (const name of ["ash-house_bed_l", "ash-house_bed_r", "ash-house_bloom_l", "ash-house_bloom_r"]) {
    const bed = city.getObjectByName(name);
    if (!bed) continue;
    bed.position.z += lift;
  }
}

/**
 * The west corner shrub stood where the garage front and the driveway now run.
 * Shrink it in place and set it in the gap between the fence end, the house
 * corner, the garage, and the driveway edge.
 */
function trimCornerShrub(city: THREE.Object3D): void {
  const parts = ["ash-house_shrub_w_leaf", "ash-house_shrub_w_bloom"]
    .map((name) => city.getObjectByName(name))
    .filter((part): part is THREE.Object3D => part != null);
  const leaf = parts[0];
  if (!leaf || leaf.name !== "ash-house_shrub_w_leaf") return;
  city.updateMatrixWorld(true);
  const box = new THREE.Box3().setFromObject(leaf);
  const pivot = new THREE.Vector3((box.min.x + box.max.x) / 2, box.min.y, (box.min.z + box.max.z) / 2);
  const target = new THREE.Vector3(3.66, pivot.y, 2.58);
  const k = 0.6;
  for (const part of parts) {
    const parent = part.parent;
    if (!parent) continue;
    const world = part.getWorldPosition(new THREE.Vector3());
    world.sub(pivot).multiplyScalar(k).add(target);
    part.position.copy(parent.worldToLocal(world));
    part.scale.multiplyScalar(k);
  }
}

/**
 * The two front shrubs west of the walk stood on the old fence line, right in front of the yard
 * bench, where a person stands to sit down. They move toward the street by the same distance
 * as SHRUBS has them (ASH_BENCH_SHRUB_SHIFT), still in the lawn behind the verge.
 */
function clearBenchFront(city: THREE.Object3D): void {
  for (const id of ["ash-house_shrub_0", "ash-house_shrub_1"]) {
    const parts: THREE.Object3D[] = [];
    city.traverse((obj) => {
      if (obj.name === id || obj.name.startsWith(`${id}_`)) parts.push(obj);
    });
    for (const part of parts) {
      // Only the outermost: a child moves with its parent.
      if (parts.includes(part.parent as THREE.Object3D)) continue;
      part.position.z -= ASH_BENCH_SHRUB_SHIFT;
    }
  }
}

/** Grill, planter, and bench on the grass behind the fence. Feet stay at y = 0. */
function placeAshYard(parent: THREE.Object3D, kit: BuildingAssets | null): void {
  if (!kit?.grill || !kit.planter || !kit.yardBench) return;
  const yard = new THREE.Group();
  yard.name = "ash-yard";
  const pieces: { mesh: THREE.Object3D; name: string; x: number; z: number; yaw: number }[] = [
    { mesh: kit.grill, name: "ash-grill", x: 13.35, z: 2.6, yaw: 0 },
    { mesh: kit.planter, name: "ash-planter", x: 6.55, z: 2.6, yaw: 0.1 },
    { mesh: kit.yardBench, name: "ash-yard-bench", x: 5.35, z: 2.6, yaw: PROP_TEMPLATES.find((prop) => prop.id === "ash-yard-bench")?.yaw ?? 0 },
  ];
  for (const piece of pieces) {
    const object = piece.mesh.clone(true);
    object.name = piece.name;
    object.position.set(piece.x, 0, piece.z);
    object.rotation.y = piece.yaw;
    object.userData.hearth_kind = "prop";
    object.traverse((child) => {
      const mesh = child as THREE.Mesh;
      if (mesh.isMesh) {
        mesh.castShadow = true;
        mesh.receiveShadow = true;
      }
    });
    yard.add(object);
  }
  parent.add(yard);
}

const BATH_MESH = {
  "ash-toilet": "toilet",
  "ash-sink": "sink",
  "ash-shower": "shower",
  "ash-tub": "tub",
} as const;

/** Finished oak in the Ash House. Fixtures stand on this, not on the joists. */
const FINISHED_FLOOR = 0.34;

/** Drop a fixture until its lowest vertex meets the finished floor. */
function seatOnFloor(mesh: THREE.Object3D): void {
  mesh.position.y = FINISHED_FLOOR;
  mesh.updateMatrixWorld(true);
  const box = new THREE.Box3().setFromObject(mesh);
  const gap = box.min.y - FINISHED_FLOOR;
  if (Math.abs(gap) > 0.0005) mesh.position.y -= gap;
}

/** The Ash bathroom: four fixtures on the finished floor, and the wall that closes the room. */
function placeBathroom(scene: THREE.Scene, kit: BuildingAssets): THREE.Object3D[] {
  const partition: THREE.Object3D[] = [];
  const group = new THREE.Group();
  group.name = "ash-bathroom";
  for (const prop of PROP_TEMPLATES) {
    const key = BATH_MESH[prop.id as keyof typeof BATH_MESH];
    const source = key ? kit[key] : undefined;
    if (!source) continue;
    const mesh = source.clone(true);
    mesh.name = prop.id;
    mesh.userData.hearth_kind = "prop";
    mesh.userData.hearth_use = prop.id;
    mesh.position.set(prop.x, FINISHED_FLOOR, prop.z);
    mesh.rotation.y = prop.yaw;
    group.add(mesh);
  }
  const plaster = new THREE.MeshStandardMaterial({ color: "#f7f3ec", roughness: 0.92 });
  for (const span of [
    [9.9, 10.35],
    [11.25, 12.5],
  ] as const) {
    const length = span[1] - span[0];
    const piece = new THREE.Mesh(new THREE.BoxGeometry(0.22, 2.15, length), plaster);
    piece.position.set(12.75, FINISHED_FLOOR + 1.075, (span[0] + span[1]) / 2);
    piece.name = "bathroom-wall";
    // A partition like the baked ones, so the cutaway takes it down between camera and person.
    piece.userData.hearth_kind = "wall";
    piece.userData.hearth_structure = "ash-house";
    piece.userData.hearth_exterior = 0;
    piece.userData.hearth_facing = "e";
    partition.push(piece);
    piece.castShadow = true;
    piece.receiveShadow = true;
    group.add(piece);
  }
  scene.add(group);
  group.updateMatrixWorld(true);
  for (const mesh of group.children) {
    if (mesh.userData.hearth_use == null) continue;
    seatOnFloor(mesh);
  }
  return partition;
}

/** The living-room set, standing on the 34 cm floor with its screen toward the seat. */
async function placeTelevision(scene: THREE.Scene, useMeshes: Map<string, THREE.Object3D>): Promise<void> {
  try {
    const response = await fetch("/src/building/assets/television.glb");
    if (!response.ok) return;
    const parsed = await loader.parseAsync(await response.arrayBuffer(), "");
    const set = parsed.scene;
    set.name = "ash-television";
    set.userData.hearth_kind = "prop";
    set.userData.hearth_use = "ash-television";
    set.position.set(11.9, 0.34, 12.25);
    set.rotation.y = Math.PI;
    set.traverse((child) => {
      const mesh = child as THREE.Mesh;
      if (!mesh.isMesh) return;
      mesh.castShadow = true;
      mesh.receiveShadow = true;
    });
    scene.add(set);
    indexUseMeshes(set, useMeshes);
  } catch {
    // The house still plays if the set cannot be read.
  }
}

/**
 * The Ash kitchen counter and range, along the kitchen side of the partition: a run of white
 * cupboards under a wooden worktop, a four-ring hob let into it, and a low upstand at the back.
 * Its footprint is the sim's ash-counter block, cooked at from the kitchen floor in front.
 */
function placeKitchenCounter(scene: THREE.Scene, useMeshes: Map<string, THREE.Object3D>): void {
  const prop = PROP_TEMPLATES.find((item) => item.id === "ash-counter");
  if (!prop?.block) return;
  const { sx, sz } = prop.block;
  const group = new THREE.Group();
  group.name = "ash-counter";
  group.userData.hearth_kind = "prop";
  group.userData.hearth_use = prop.id;
  group.position.set(prop.x, FINISHED_FLOOR, prop.z);
  // The front (doors and knobs) faces the use point.
  const front = Math.sign(prop.useZ - prop.z) || -1;
  const cupboard = new THREE.MeshStandardMaterial({ color: "#f2eee6", roughness: 0.7 });
  const worktop = new THREE.MeshStandardMaterial({ color: "#a8784e", roughness: 0.5 });
  const steel = new THREE.MeshStandardMaterial({ color: "#3a3a3c", roughness: 0.35, metalness: 0.4 });
  const ring = new THREE.MeshStandardMaterial({ color: "#1c1c1e", roughness: 0.6 });
  const knob = new THREE.MeshStandardMaterial({ color: "#c9c3b8", roughness: 0.4, metalness: 0.3 });
  const add = (w: number, h: number, d: number, x: number, y: number, z: number, material: THREE.Material): THREE.Mesh => {
    const mesh = new THREE.Mesh(new THREE.BoxGeometry(w, h, d), material);
    mesh.position.set(x, y, z);
    mesh.castShadow = true;
    mesh.receiveShadow = true;
    group.add(mesh);
    return mesh;
  };
  const top = 0.9;
  const plinth = 0.08;
  add(sx - 0.04, plinth, sz - 0.1, 0, plinth / 2, -front * 0.03, steel);
  add(sx, top - plinth - 0.04, sz - 0.02, 0, plinth + (top - plinth - 0.04) / 2, 0, cupboard);
  add(sx + 0.02, 0.04, sz + 0.02, 0, top - 0.02, 0, worktop);
  add(sx + 0.02, 0.12, 0.03, 0, top + 0.06, -front * (sz / 2 - 0.005), worktop);
  // Two cupboard doors on the left, the oven door under the hob on the right.
  const face = front * (sz / 2 - 0.01) + front * 0.012;
  for (const x of [-sx / 2 + 0.17, -sx / 2 + 0.5]) {
    add(0.3, top - plinth - 0.14, 0.012, x, plinth + (top - plinth - 0.04) / 2, face, cupboard);
    add(0.02, 0.1, 0.02, x + 0.11, top - 0.2, face + front * 0.015, knob);
  }
  const hobX = sx / 2 - 0.34;
  add(0.56, 0.5, 0.012, hobX, plinth + 0.33, face, steel);
  add(0.4, 0.03, 0.02, hobX, plinth + 0.55, face + front * 0.015, knob);
  add(0.58, 0.012, sz - 0.14, hobX, top + 0.006, front * 0.02, steel);
  for (const [dx, dz] of [[-0.13, -0.1], [0.13, -0.1], [-0.13, 0.12], [0.13, 0.12]] as const) {
    const burner = new THREE.Mesh(new THREE.CylinderGeometry(0.075, 0.075, 0.01, 18), ring);
    burner.position.set(hobX + dx, top + 0.016, dz);
    group.add(burner);
  }
  for (const dx of [-0.2, -0.07, 0.07, 0.2]) {
    const dial = new THREE.Mesh(new THREE.CylinderGeometry(0.02, 0.02, 0.02, 10), knob);
    dial.rotation.x = Math.PI / 2;
    dial.position.set(hobX + dx, top - 0.09, face + front * 0.02);
    group.add(dial);
  }
  scene.add(group);
  indexUseMeshes(group, useMeshes);
}

/**
 * The baked dining table and the chair drawn up to it are separate meshes in the city export:
 * each is gathered under one group named for its sim piece, so a click on the chair is the
 * chair's (Sit) and one on the table the table's (Eat), and the outline traces the whole piece.
 */
function groupDiningSet(city: THREE.Object3D, useMeshes: Map<string, THREE.Object3D>): void {
  const sets: [string, RegExp][] = [
    ["ash-table", /^ash_table_(top|leg_\d+)$/],
    ["ash-seat", /^ash_table_chair(_back)?$/],
  ];
  for (const [id, pattern] of sets) {
    const parts: THREE.Object3D[] = [];
    city.traverse((obj) => {
      if (pattern.test(obj.name)) parts.push(obj);
    });
    const parent = parts[0]?.parent;
    if (!parent) continue;
    const group = new THREE.Group();
    group.name = id;
    group.userData.hearth_use = id;
    parent.add(group);
    group.updateMatrixWorld(true);
    for (const part of parts) group.attach(part);
    indexUseMeshes(group, useMeshes);
  }
}

/** Ash living room, against the kitchen partition, standing on the 34 cm floor, open side toward the room. */
function placeBookcase(scene: THREE.Scene, kit: BuildingAssets | null, useMeshes: Map<string, THREE.Object3D>): void {
  const source = kit?.bookcase;
  if (!source) return;
  const piece = source.clone(true);
  piece.name = "Bookcase.kit";
  // Stand it on the seated footprint, clear of the baseboard, where the sim uses it.
  const seat = PROP_TEMPLATES.find((prop) => prop.id === "ash-bookcase");
  piece.position.set(seat?.x ?? 5.35, 0.34, seat?.z ?? 8.62);
  // The kit authors its open side to +x; turned a quarter it faces into the room (+z).
  piece.rotation.y = -Math.PI / 2;
  piece.traverse((child) => {
    const mesh = child as THREE.Mesh;
    if (!mesh.isMesh) return;
    mesh.castShadow = true;
    mesh.receiveShadow = true;
  });
  piece.userData.hearth_kind = "prop";
  piece.userData.hearth_use = "ash-bookcase";
  scene.add(piece);
  indexUseMeshes(piece, useMeshes);
}

/**
 * The loft den: the kit sofa and bookcase on the loft floor where the sim has them. Kept apart
 * from the loft's shell (which an adopted house replaces with its own), and cut with the loft.
 */
function placeLoftDen(scene: THREE.Scene, kit: BuildingAssets | null, useMeshes: Map<string, THREE.Object3D>): void {
  const den = new THREE.Group();
  den.name = "ash-loft-den";
  den.userData.hearth_upper = 1;
  den.userData.hearth_structure = "ash-house";
  const floor = ashSlabTop();
  for (const piece of ASH_LOFT_PIECES) {
    const source = piece.kind === "sofa" ? kit?.sofa : kit?.bookcase;
    if (!source) continue;
    const mesh = source.clone(true);
    mesh.name = piece.id;
    // The kit sofa faces +z at no turn, the kit bookcase +x: each is turned to face its use point.
    const facing = Math.atan2(piece.useX - piece.x, piece.useZ - piece.z);
    mesh.rotation.y = piece.kind === "sofa" ? facing : facing - Math.PI / 2;
    mesh.position.set(piece.x, floor, piece.z);
    mesh.traverse((child) => {
      const part = child as THREE.Mesh;
      if (!part.isMesh) return;
      part.castShadow = true;
      part.receiveShadow = true;
    });
    mesh.userData.hearth_kind = "prop";
    mesh.userData.hearth_use = piece.id;
    den.add(mesh);
  }
  scene.add(den);
  indexUseMeshes(den, useMeshes);
}

const PLAIN_SHELL: Record<string, { wall: string; roof: string; floor: string }> = {
  clinic: { wall: "#f4f1ea", roof: "#5e8a84", floor: "#d9cbb8" },
  "reading-room": { wall: "#efe4cf", roof: "#3e4c66", floor: "#c4a574" },
};

function signBoard(name: string, stripe: string): THREE.Mesh {
  const canvas = document.createElement("canvas");
  canvas.width = 256;
  canvas.height = 64;
  const ctx = canvas.getContext("2d");
  if (ctx) {
    ctx.fillStyle = "#f7f3ec";
    ctx.fillRect(0, 0, 256, 64);
    ctx.fillStyle = stripe;
    ctx.fillRect(0, 54, 256, 10);
    ctx.fillStyle = "#2a211c";
    ctx.font = "600 28px sans-serif";
    ctx.textAlign = "center";
    ctx.textBaseline = "middle";
    ctx.fillText(name, 128, 28);
  }
  const texture = new THREE.CanvasTexture(canvas);
  texture.colorSpace = THREE.SRGBColorSpace;
  return new THREE.Mesh(
    new THREE.BoxGeometry(1.5, 0.38, 0.06),
    new THREE.MeshStandardMaterial({ map: texture, roughness: 0.55 }),
  );
}

/** Rooms that are not in the baked lane yet: a floor, a shell, a counter, and a sign. */
function dressPlainWorkplaces(scene: THREE.Scene): void {
  const group = new THREE.Group();
  group.name = "plain-work";
  const ground = new THREE.Mesh(
    new THREE.BoxGeometry(26, 0.05, 12),
    new THREE.MeshStandardMaterial({ color: "#c8bfb2", roughness: 0.96 }),
  );
  ground.position.set(125, -0.02, 4.2);
  ground.receiveShadow = true;
  group.add(ground);
  for (const site of WORK_SITES) {
    if (!site.plain) continue;
    const tone = PLAIN_SHELL[site.id] ?? { wall: "#f4f1ea", roof: "#5e8a84", floor: "#d9cbb8" };
    const wallMat = new THREE.MeshStandardMaterial({ color: tone.wall, roughness: 0.9 });
    const floor = new THREE.Mesh(
      new THREE.BoxGeometry(site.maxX - site.minX - 0.28, 0.06, site.maxZ - site.minZ - 0.28),
      new THREE.MeshStandardMaterial({ color: tone.floor, roughness: 0.86 }),
    );
    floor.position.set((site.minX + site.maxX) / 2, 0.03, (site.minZ + site.maxZ) / 2);
    floor.receiveShadow = true;
    group.add(floor);
    for (const block of workBlocks(site)) {
      if (Math.min(block.sx, block.sz) > 0.3) continue;
      const mesh = new THREE.Mesh(new THREE.BoxGeometry(block.sx, 2.7, block.sz), wallMat);
      mesh.position.set(block.x, 1.35, block.z);
      mesh.castShadow = true;
      mesh.receiveShadow = true;
      group.add(mesh);
    }
    const roof = new THREE.Mesh(
      new THREE.BoxGeometry(site.maxX - site.minX + 0.35, 0.12, site.maxZ - site.minZ + 0.35),
      new THREE.MeshStandardMaterial({ color: tone.roof, roughness: 0.78 }),
    );
    roof.position.set((site.minX + site.maxX) / 2, 2.72, (site.minZ + site.maxZ) / 2);
    roof.castShadow = true;
    group.add(roof);
    const sign = signBoard(site.name, tone.roof);
    sign.position.set(site.doorX, 2.32, site.minZ - 0.1);
    group.add(sign);
    const counter = new THREE.Mesh(
      new THREE.BoxGeometry(1.15, 0.76, 0.6),
      new THREE.MeshStandardMaterial({ color: "#8a5a3a", roughness: 0.7 }),
    );
    counter.position.set(site.focusX, 0.38, site.focusZ);
    counter.castShadow = true;
    group.add(counter);
  }
  scene.add(group);
}

/** A coworker or customer standing inside each workplace. Not a steered character. */
function dressDutyFaces(scene: THREE.Scene, world: World): void {
  const group = new THREE.Group();
  group.name = "duty-faces";
  const skin = new THREE.MeshStandardMaterial({ color: "#e2ab85", roughness: 0.62 });
  const cloth = new THREE.MeshStandardMaterial({ color: "#2f5c49", roughness: 0.75 });
  const legsMat = new THREE.MeshStandardMaterial({ color: "#3d342c", roughness: 0.8 });
  for (const { face } of dutyFaces(world)) {
    const person = new THREE.Group();
    person.name = `duty-${face.name}`;
    const legs = new THREE.Mesh(new THREE.CylinderGeometry(0.09, 0.1, 0.42, 8), legsMat);
    legs.position.y = 0.21;
    const torso = new THREE.Mesh(new THREE.CylinderGeometry(0.16, 0.2, 0.72, 10), cloth);
    torso.position.y = 0.74;
    const head = new THREE.Mesh(new THREE.SphereGeometry(0.13, 12, 10), skin);
    head.position.y = 1.24;
    for (const part of [legs, torso, head]) {
      part.castShadow = true;
      person.add(part);
    }
    person.position.set(face.x, 0, face.z);
    group.add(person);
  }
  scene.add(group);
}

/** Two wall sconces flanking each front door. Local +Z of the mesh points away from the wall. */
async function mountPorchLights(scene: THREE.Scene): Promise<{ lights: THREE.PointLight[]; glass: THREE.MeshStandardMaterial[] }> {
  const lights: THREE.PointLight[] = [];
  const glass: THREE.MeshStandardMaterial[] = [];
  const response = await fetch("/src/building/assets/porch-light.glb");
  if (!response.ok) return { lights, glass };
  const parsed = await loader.parseAsync(await response.arrayBuffer(), "");
  const template = parsed.scene;
  template.traverse((child) => {
    const mesh = child as THREE.Mesh;
    if (!mesh.isMesh) return;
    mesh.castShadow = true;
    mesh.receiveShadow = true;
    const materials = Array.isArray(mesh.material) ? mesh.material : [mesh.material];
    for (const material of materials) {
      if (!(material instanceof THREE.MeshStandardMaterial)) continue;
      if (child.name.includes("glass") && !glass.includes(material)) glass.push(material);
    }
  });

  const group = new THREE.Group();
  group.name = "porch-lights";
  const place = (x: number, faceZ: number, yaw: number) => {
    for (const side of [-1.18, 1.18]) {
      const fixture = template.clone(true);
      fixture.position.set(x + side, 1.72, faceZ);
      fixture.rotation.y = yaw;
      const light = new THREE.PointLight("#ffd2a8", 0, 5.2, 2);
      light.position.set(0, 0.02, 0.2);
      light.castShadow = false;
      fixture.add(light);
      lights.push(light);
      group.add(fixture);
    }
  };
  for (const structure of STRUCTURES) {
    if (structure.kind !== "house" || structure.doorX == null) continue;
    const north = (structure.minZ + structure.maxZ) / 2 < 0;
    if (north) place(structure.doorX, structure.maxZ + 0.12, 0);
    else place(structure.doorX, structure.minZ - 0.12, Math.PI);
  }
  for (const site of WORK_SITES) place(site.doorX, site.minZ - 0.12, Math.PI);
  scene.add(group);
  return { lights, glass };
}

/** Rail height of src/building/assets/balcony.glb. Deck top is local y = 0. */
const BALCONY_RAIL = 0.68;

/**
 * A small balcony on the front of Ash House. The deck top sits on the second-story
 * floor when there is one. With only a ground story, the rail stays clear under
 * the south eave so it does not meet the roof.
 */
async function hangBalcony(city: THREE.Object3D): Promise<void> {
  const response = await fetch("/src/building/assets/balcony.glb");
  if (!response.ok) return;
  const gltf = await loader.parseAsync(await response.arrayBuffer(), "");
  const balcony = gltf.scene;
  balcony.traverse((child) => {
    const mesh = child as THREE.Mesh;
    if (!mesh.isMesh) return;
    mesh.castShadow = true;
    mesh.receiveShadow = true;
  });

  const spans: THREE.Box3[] = [];
  const floors: THREE.Box3[] = [];
  const roofs: THREE.Box3[] = [];
  let chunk: THREE.Object3D | undefined;
  let eaveBox: THREE.Box3 | undefined;
  city.updateMatrixWorld(true);
  city.traverse((obj) => {
    if (String(obj.userData.hearth_chunk ?? "") === "ash-house") chunk = obj;
    if (String(obj.userData.hearth_structure ?? "") !== "ash-house") return;
    if (obj.name === "ash-house_eave_s") eaveBox = new THREE.Box3().setFromObject(obj);
    const kind = String(obj.userData.hearth_kind ?? "");
    if (kind === "floor") floors.push(new THREE.Box3().setFromObject(obj));
    if (kind === "roof") roofs.push(new THREE.Box3().setFromObject(obj));
    if (kind === "wall" && obj.userData.hearth_facing === "s" && Number(obj.userData.hearth_exterior) === 1 && obj.name.endsWith("_solid")) {
      const box = new THREE.Box3().setFromObject(obj);
      if (box.max.y - box.min.y > 1.5) spans.push(box);
    }
  });
  const ash = chunk;
  const eave = eaveBox;
  if (!ash || !eave || spans.length === 0) return;

  const southRoofs = roofs.filter((box) => box.min.y > 1.2 && box.min.z < eave.max.z + 0.4);
  const roofBottom = southRoofs.reduce((lowest, box) => Math.min(lowest, box.min.y), eave.min.y);
  const upper = floors.filter((box) => box.min.y > 1.5);
  const underEave = roofBottom - BALCONY_RAIL - 0.4;
  const deckY = upper.length > 0 ? Math.min(Math.min(...upper.map((box) => box.max.y)), underEave) : underEave;
  const span = spans.reduce((best, box) => (box.min.x < best.min.x ? box : best));
  const half = 0.42;
  const centerX = Math.min(span.max.x - half, Math.max(span.min.x + half, (span.min.x + span.max.x) / 2));
  balcony.name = "Balcony.ash";
  // Local z = 0 sits inside the clapboard, and the floor runs further in from there.
  balcony.position.set(centerX, deckY, span.min.z + 0.12);
  balcony.rotation.y = Math.PI;
  city.add(balcony);
  ash.attach(balcony);
}

/** Planters along Ash House's south face (laid out, and made solid, by the sim's layout). */
export { ASH_FLOWER_BEDS };

/**
 * The soil boxes (older exports) or clay pots the city export plants beside the path.
 * The timber beds replace them on Ash; the pots would otherwise sit on the mailbox and curb bin.
 */
const OLD_SOIL_BEDS = ["ash-house_bed_l", "ash-house_bed_r", "ash-house_bloom_l", "ash-house_bloom_r", "ash-house_planter_l", "ash-house_planter_r"];

async function plantAshFlowerBeds(scene: THREE.Scene, city?: THREE.Object3D): Promise<void> {
  const response = await fetch("/src/building/assets/flower-bed.glb");
  if (!response.ok) return;
  const parsed = await loader.parseAsync(await response.arrayBuffer(), "");
  for (const name of OLD_SOIL_BEDS) city?.getObjectByName(name)?.removeFromParent();
  const beds = new THREE.Group();
  beds.name = "ash-flower-beds";
  for (const spot of ASH_FLOWER_BEDS) {
    const bed = parsed.scene.clone(true);
    bed.position.set(spot.x, 0, spot.z);
    bed.traverse((child) => {
      const mesh = child as THREE.Mesh;
      if (!mesh.isMesh) return;
      mesh.castShadow = true;
      mesh.receiveShadow = true;
    });
    beds.add(bed);
  }
  scene.add(beds);
}

/** Ash's street opening is 2.1 m wide, centered at x=10 on the south wall (z=3). The flat slab sat in the middle of that hole. */
const ASH_DOOR = { x: 10, z: 3, hingeX: 9.04 };

/**
 * Plaster jambs and a head the city export uses to close the opening around its plain
 * slab. The framed door fills the whole 2.1 m opening itself, so they come out with it.
 */
const ASH_OPENING_FILL = ["ash-house_jamb_l", "ash-house_jamb_r", "ash-house_door_head"];

async function swapAshFrontDoor(doors: THREE.Object3D[], city?: THREE.Object3D, solids?: THREE.Object3D[], walls?: THREE.Object3D[]) {
  const hinge = doors.find((door) => String(door.userData.hearth_structure ?? "") === "ash-house");
  if (!hinge?.parent) return;
  const response = await fetch("/src/building/assets/front-door.glb");
  if (!response.ok) return;
  const parsed = await loader.parseAsync(await response.arrayBuffer(), "");
  const frame = parsed.scene.getObjectByName("FrontDoorFrame");
  const leaf = parsed.scene.getObjectByName("FrontDoorLeaf");
  if (!frame || !leaf) return;
  parsed.scene.traverse((child) => {
    const mesh = child as THREE.Mesh;
    if (!mesh.isMesh) return;
    const glass = child.name.includes("glass");
    mesh.castShadow = !glass;
    mesh.receiveShadow = true;
    const list = Array.isArray(mesh.material) ? mesh.material : [mesh.material];
    for (const material of list) {
      material.side = THREE.DoubleSide;
      if (glass && material instanceof THREE.MeshStandardMaterial) {
        material.transparent = true;
        material.depthWrite = false;
      }
    }
  });
  for (const child of hinge.children) child.visible = false;
  for (const name of ASH_OPENING_FILL) {
    const fill = city?.getObjectByName(name);
    if (!fill) continue;
    for (const list of [solids, walls]) {
      if (!list) continue;
      for (let i = list.length - 1; i >= 0; i--) {
        let node: THREE.Object3D | null = list[i];
        while (node && node !== fill) node = node.parent;
        if (node) list.splice(i, 1);
      }
    }
    fill.removeFromParent();
  }
  frame.position.set(ASH_DOOR.x, 0, ASH_DOOR.z);
  hinge.parent.add(frame);
  hinge.userData.hearth_frame = frame;
  hinge.position.set(ASH_DOOR.hingeX, 0, ASH_DOOR.z);
  hinge.rotation.set(0, 0, 0);
  hinge.add(leaf);
}

/** Floor stereo in Ash's living room. The use point is the open floor in front of it. */
async function placeLivingRoomStereo(scene: THREE.Scene, pads: readonly THREE.Box3[]): Promise<void> {
  try {
    const response = await fetch("/src/building/assets/stereo.glb");
    if (!response.ok) return;
    const parsed = await loader.parseAsync(await response.arrayBuffer(), "");
    const stereo = parsed.scene;
    stereo.name = "ash-stereo";
    stereo.userData.hearth_kind = "prop";
    stereo.position.set(7.8, 0, 9.55);
    stereo.rotation.y = 0;
    scene.add(stereo);
    restFeet(stereo, pads);
  } catch {
    // The lane still plays if the mesh is missing. The Listen action stays on the object.
  }
}

/** The picket run breaks for the front walk. The gate fills that gap, posts in the ground. */
function placeFrontGates(city: THREE.Object3D, gate: THREE.Object3D): void {
  city.updateMatrixWorld(true);
  const spans: { id: string; z: number; minX: number; maxX: number; minY: number; facing: "n" | "s" }[] = [];
  city.traverse((obj) => {
    const split = obj.name.indexOf("_fence_");
    if (split < 0) return;
    // Ash's picket line is gone (plantTrimmedHedges keeps only a short hedge east of
    // the walk), so a gate there would stand alone across the stone path.
    if (obj.name.slice(0, split) === "ash-house") return;
    const box = new THREE.Box3().setFromObject(obj);
    if (box.isEmpty()) return;
    spans.push({
      id: obj.name.slice(0, split),
      z: (box.min.z + box.max.z) / 2,
      minX: box.min.x,
      maxX: box.max.x,
      minY: box.min.y,
      facing: obj.name.includes("_fence_n_") ? "n" : "s",
    });
  });
  const groups = new Map<string, typeof spans>();
  for (const span of spans) {
    const key = `${span.id}@${span.z.toFixed(2)}`;
    const list = groups.get(key) ?? [];
    list.push(span);
    groups.set(key, list);
  }
  for (const list of groups.values()) {
    list.sort((a, b) => a.minX - b.minX);
    for (let i = 0; i < list.length - 1; i += 1) {
      const gap = list[i + 1].minX - list[i].maxX;
      if (gap < 1.2 || gap > 3.2) continue;
      const mesh = gate.clone(true);
      mesh.name = `FrontGate.${list[i].id}`;
      // A few centimeters toward the street, so the sidewalk lip does not
      // cover the bottoms of the pickets.
      const outward = list[i].facing === "n" ? 0.08 : -0.08;
      const center = new THREE.Vector3((list[i].maxX + list[i + 1].minX) / 2, list[i].minY, list[i].z + outward);
      mesh.position.copy(city.worldToLocal(center));
      if (Math.abs(gap - 2.5) > 0.05) mesh.scale.x = gap / 2.5;
      mesh.traverse((child) => {
        const part = child as THREE.Mesh;
        if (!part.isMesh) return;
        part.castShadow = true;
        part.receiveShadow = true;
      });
      city.add(mesh);
    }
  }
}

/**
 * Parked against Ash House's west wall. The mesh is upright with both tires
 * on y = 0; rolling it around its length keeps those two points on the ground
 * while the frame leans into the wall.
 */
async function placeLeaningBicycle(scene: THREE.Scene): Promise<void> {
  const response = await fetch("/src/building/assets/bicycle.glb");
  if (!response.ok) return;
  const parsed = await loader.parseAsync(await response.arrayBuffer(), "");
  const bike = parsed.scene;
  bike.name = "bicycle";
  const lean = new THREE.Group();
  lean.rotation.x = 0.58;
  lean.add(bike);
  const stand = new THREE.Group();
  stand.name = "yard-bicycle";
  // Length runs north–south on the west lawn. Local +Z leans east, into the wall.
  // Both tire bottoms are on the mesh origin, so a roll about X leaves them on the ground.
  // The garage fills the lawn up to z 7.07, so the bike stands north of it (z 8.6 to 10.6).
  stand.rotation.y = Math.PI / 2;
  stand.position.set(3.22, 0, 9.6);
  stand.add(lean);
  scene.add(stand);
}

async function loadKit(): Promise<BuildingAssets | null> {
  try {
    const files = {} as Record<keyof typeof BUILDING_ASSET_FILES, ArrayBuffer>;
    for (const [key, name] of Object.entries(BUILDING_ASSET_FILES) as [keyof typeof BUILDING_ASSET_FILES, string][]) {
      const response = await fetch(`/src/building/assets/${name}`);
      if (!response.ok) return null;
      files[key] = await response.arrayBuffer();
    }
    const assets = await loadBuildingAssets(files);
    const extras = ["hip", "dormer", "chimney", "foundation", "path", "rail", "hedge", "plant", "desk", "sofa", "cupboard", "counter", "bench", "larder", "grill", "planter", "yard-bench", "toilet", "bathroom-sink", "shower", "tub", "phone", "bookcase", "front-gate"] as const;
    for (const name of extras) {
      const response = await fetch(`/src/building/assets/${name}.glb`);
      if (!response.ok) continue;
      const parsed = await loader.parseAsync(await response.arrayBuffer(), "");
      if (name === "foundation") assets.foundationPad = parsed.scene;
      else if (name === "yard-bench") assets.yardBench = parsed.scene;
      else if (name === "bathroom-sink") assets.sink = parsed.scene;
      else if (name === "front-gate") assets.frontGate = parsed.scene;
      else assets[name] = parsed.scene;
    }
    const fences = [
      ["picket-fence", "picketFence"],
      ["wood-fence", "woodFence"],
    ] as const;
    for (const [file, key] of fences) {
      const response = await fetch(`/src/building/assets/${file}.glb`);
      if (!response.ok) continue;
      const parsed = await loader.parseAsync(await response.arrayBuffer(), "");
      assets[key] = parsed.scene;
    }
    const appliances = ["fridge", "range", "wall-oven", "dishwasher", "microwave", "sink", "hood", "bin", "garden-bench", "lidded-grill", "step-stool"] as const;
    assets.props = { ...assets.props };
    for (const name of appliances) {
      const response = await fetch(`/src/building/assets/${name}.glb`);
      if (!response.ok) continue;
      const parsed = await loader.parseAsync(await response.arrayBuffer(), "");
      assets.props[name] = parsed.scene;
    }
    return assets;
  } catch {
    return null;
  }
}

const _hedgeBox = new THREE.Box3();
const _hedgeSize = new THREE.Vector3();
const _hedgeCenter = new THREE.Vector3();

/** The street kit used pickets. Play uses the trimmed mesh, sitting on the ground. */
function plantTrimmedHedges(city: THREE.Object3D, hedge: THREE.Object3D): void {
  city.updateMatrixWorld(true);
  const found: THREE.Object3D[] = [];
  city.traverse((obj) => {
    if (obj.userData.hearth_kind === "hedge") found.push(obj);
  });
  for (const obj of found) {
    _hedgeBox.setFromObject(obj);
    obj.visible = false;
    if (String(obj.userData.hearth_structure ?? "") === "ash-house") continue;
    if (_hedgeBox.isEmpty()) continue;
    _hedgeBox.getSize(_hedgeSize);
    _hedgeBox.getCenter(_hedgeCenter);
    const alongX = _hedgeSize.x >= _hedgeSize.z;
    const length = Math.max(0.4, alongX ? _hedgeSize.x : _hedgeSize.z);
    layHedge(city, hedge, _hedgeCenter.x, _hedgeCenter.z, alongX ? 0 : Math.PI / 2, length, String(obj.userData.hearth_structure ?? ""));
  }
  // A short run on the Ash lawn, in front of the south rooms, on the old fence line.
  // It starts east of the grill (which is cooked at from the lawn) and stays south of the
  // flower beds (z 2.36), so it ends at 15.4.
  for (const run of ASH_FRONT_HEDGES) layHedge(city, hedge, (run.x0 + run.x1) / 2, run.z, 0, run.x1 - run.x0, "ash-house");
}

function layHedge(
  city: THREE.Object3D,
  hedge: THREE.Object3D,
  x: number,
  z: number,
  rotation: number,
  length: number,
  structure: string,
): void {
  let source: THREE.Mesh | undefined;
  hedge.traverse((child) => {
    const mesh = child as THREE.Mesh;
    if (mesh.isMesh && !source) source = mesh;
  });
  const copy = (source ?? hedge).clone(true);
  copy.position.set(x, 0, z);
  copy.rotation.y = rotation;
  copy.scale.set(length, 1.15, 1);
  copy.frustumCulled = false;
  copy.traverse((child) => {
    child.userData.hearth_kind = "hedge";
    child.userData.hearth_structure = structure;
    child.frustumCulled = false;
    const mesh = child as THREE.Mesh;
    if (mesh.isMesh) {
      mesh.castShadow = true;
      mesh.receiveShadow = true;
    }
  });
  city.add(copy);
}



const _pos = new THREE.Vector3();
const _cam = new THREE.Vector3();
const _focus = new THREE.Vector3();
const _sight = new THREE.Ray();
const _hit = new THREE.Vector3();

/** Porch roofs and awnings: low, flat, outside any house's cut, and right over the front path. */
let canopies: { mesh: THREE.Object3D; box: THREE.Box3 }[] | null = null;

/** Window boxes, curtains and their rods, corner trims and downspouts, each with the exterior walls it hangs on. */
let dressings: { mesh: THREE.Object3D; walls: THREE.Object3D[] }[] | null = null;

/** The flight up to the Ash loft, found once. */
let ashStair: THREE.Object3D | null | undefined;

/** True when the stair (its treads, not just its box) lies between the camera and any of the points. */
export function stairHides(stair: THREE.Object3D, cam: THREE.Vector3, points: readonly THREE.Vector3[]): boolean {
  return points.some((point) => meshHides(stair, cam, point.x, point.y, point.z));
}

/** The furniture up in the Ash loft (one group), found once. */
let loftDen: THREE.Object3D | null | undefined;

/**
 * What hangs on an exterior wall and must go when the wall comes down to its stub: a window box,
 * a curtain or its rod (inside, on the window), a corner trim (on two walls) or a downspout.
 */
export function isWallDressing(name: string): boolean {
  return /^WindowBox\./.test(name) || /_curtain_[a-z]_\d+(_rod)?$/.test(name) || /_corner_\d+$/.test(name) || /_downspout$/.test(name);
}

function findDressings(scene: THREE.Object3D, walls: readonly THREE.Object3D[]): { mesh: THREE.Object3D; walls: THREE.Object3D[] }[] {
  const found: { mesh: THREE.Object3D; walls: THREE.Object3D[] }[] = [];
  const faces = walls
    .filter((wall) => Number(wall.userData.hearth_exterior) === 1 && /_solid$/.test(wall.name))
    .map((wall) => ({ wall, box: new THREE.Box3().setFromObject(wall).expandByScalar(0.45) }));
  const center = new THREE.Vector3();
  scene.traverse((obj) => {
    if (!isWallDressing(obj.name)) return;
    new THREE.Box3().setFromObject(obj).getCenter(center);
    const on = faces.filter((item) => item.box.containsPoint(center)).map((item) => item.wall);
    if (on.length > 0) found.push({ mesh: obj, walls: on });
  });
  return found;
}

export function isCanopy(obj: THREE.Object3D): boolean {
  if (!(obj as THREE.Mesh).isMesh) return false;
  if (/porch ?(roof|posts)|awning|canopy|bay ?(cap|roof)/i.test(obj.name)) return true;
  for (let at: THREE.Object3D | null = obj; at; at = at.parent) if (at.userData.hearth_canopy) return true;
  return false;
}

function findCanopies(scene: THREE.Object3D): { mesh: THREE.Object3D; box: THREE.Box3 }[] {
  const found: { mesh: THREE.Object3D; box: THREE.Box3 }[] = [];
  scene.traverse((obj) => {
    if (!isCanopy(obj)) return;
    obj.updateWorldMatrix(true, false);
    const box = new THREE.Box3().setFromObject(obj);
    // A little skirt round it: a head just past the edge is still hidden by it from above.
    box.expandByVector(new THREE.Vector3(0.3, 0.05, 0.3));
    found.push({ mesh: obj, box });
  });
  return found;
}

/**
 * A canopy goes when it stands between the camera and the person's head (so the yard under
 * and beside a porch stays in sight), and comes back when they move on.
 */
export function canopyHides(box: THREE.Box3, camX: number, camY: number, camZ: number, x: number, y: number, z: number): boolean {
  _sight.origin.set(camX, camY, camZ);
  _sight.direction.set(x - camX, y - camY, z - camZ);
  const reach = _sight.direction.length();
  if (reach < 1e-6) return false;
  _sight.direction.multiplyScalar(1 / reach);
  const at = _sight.intersectBox(box, _hit);
  return Boolean(at) && _hit.distanceTo(_sight.origin) < reach;
}

type WallSpan = { cx: number; cz: number; nx: number; nz: number; half: number; cap: "gable" | "cap" | null };

/** A wall's plan footprint, measured once and kept on the object. */
function wallSpanOf(wall: THREE.Object3D): WallSpan {
  const cached = wall.userData.hearth_span as WallSpan | undefined;
  if (cached) return cached;
  const box = new THREE.Box3().setFromObject(wall);
  const sx = box.max.x - box.min.x;
  const sz = box.max.z - box.min.z;
  const alongZ = sx < sz;
  const name = wall.name;
  const span: WallSpan = {
    cx: (box.min.x + box.max.x) / 2,
    cz: (box.min.z + box.max.z) / 2,
    nx: alongZ ? 1 : 0,
    nz: alongZ ? 0 : 1,
    half: (alongZ ? sz : sx) / 2,
    cap: /_gable_/.test(name) ? "gable" : /_(coping|crown)_/.test(name) ? "cap" : null,
  };
  wall.userData.hearth_span = span;
  return span;
}

/** "gable" for a ground-story gable end, "cap" for a wall-top coping or crown, else null. */
export function wallCap(wall: THREE.Object3D): "gable" | "cap" | null {
  return wallSpanOf(wall).cap;
}

/** The finished floor of a house's ground story. */
const FLOOR_TOP = 0.34;

/** How high above its floor a cut wall stands: a low stub that still draws the room's outline. */
export const STUB_RISE = 0.36;

type Rest = { sy: number; py: number; base: number; top: number; parentY: number; span: number };

type WallGoal = { kind: "cut"; floorY?: number } | { kind: "hide" } | { kind: "show" };

/** Goals for this frame. Null applies a cut at once, which the tests and build mode rely on. */
let pictured: Map<THREE.Object3D, WallGoal> | null = null;

/**
 * Lower a wall to a stub (or stand it back up): the mesh is squashed toward its own foot, so its
 * bottom stays where it was and its top comes down to a little above the floor it stands on.
 */
export function setStub(obj: THREE.Object3D, on: boolean, floorY?: number): void {
  if (pictured) {
    // A wall that is already standing is left alone. One that is down, or on its way, keeps a goal.
    if (!on && !obj.userData.hearth_stubbed && !obj.userData.hearth_easing && !awayFromRest(obj)) return;
    pictured.set(obj, on ? { kind: "cut", floorY } : { kind: "show" });
    if (on) obj.userData.hearth_stubbed = true;
    return;
  }
  let rest = obj.userData.hearth_rest as Rest | undefined;
  if (!on) {
    if (rest && obj.userData.hearth_stubbed) {
      obj.scale.y = rest.sy;
      obj.position.y = rest.py;
      obj.userData.hearth_stubbed = false;
      if (obj.userData.hearth_stub_hidden) {
        obj.visible = true;
        obj.userData.hearth_stub_hidden = false;
      }
      paintCut(obj, false);
    }
    return;
  }
  if (obj.userData.hearth_stubbed) return;
  if (!rest) {
    obj.updateWorldMatrix(true, true);
    const box = new THREE.Box3().setFromObject(obj);
    if (box.isEmpty()) return;
    if (obj.parent) obj.parent.getWorldPosition(_stubParent);
    const span = Math.max(box.max.x - box.min.x, box.max.z - box.min.z);
    rest = { sy: obj.scale.y, py: obj.position.y, base: box.min.y, top: box.max.y, parentY: obj.parent ? _stubParent.y : 0, span };
    obj.userData.hearth_rest = rest;
  }
  obj.userData.hearth_stubbed = true;
  // Window trim, sill and glass (anything that starts above the stub's top) and a sliver of
  // wall too short to read as one (a jamb, a stub beside a door) go away rather than being
  // squashed into a floating sill or a loose block on the floor.
  if ((floorY !== undefined && rest.base > floorY + STUB_RISE - 0.04) || rest.span < SHORT_STUB) {
    obj.visible = false;
    obj.userData.hearth_stub_hidden = true;
    return;
  }
  const floor = Math.max(rest.base, floorY ?? rest.base);
  const k = Math.min(1, Math.max(0.02, (floor + STUB_RISE - rest.base) / Math.max(0.01, rest.top - rest.base)));
  obj.scale.y = rest.sy * k;
  obj.position.y = (rest.base - rest.parentY) * (1 - k) + k * rest.py;
  paintCut(obj, true);
}
const _stubParent = new THREE.Vector3();

/** A cut wall shorter than this along its run is put away, not kept as a block. */
export const SHORT_STUB = 0.6;

/** How fast a wall in view eases toward cut, hide, or show. About half a second to settle. */
const PICTURE_RATE = 5.5;

function openWallPicture(): void {
  pictured = new Map();
}

function awayFromRest(obj: THREE.Object3D): boolean {
  const rest = obj.userData.hearth_rest as Rest | undefined;
  if (!rest) return false;
  return Math.abs(obj.scale.y - rest.sy) > 0.001 || Boolean(obj.userData.hearth_stub_hidden);
}

function restOf(obj: THREE.Object3D): Rest | null {
  const known = obj.userData.hearth_rest as Rest | undefined;
  if (known) return known;
  obj.updateWorldMatrix(true, true);
  const box = new THREE.Box3().setFromObject(obj);
  if (box.isEmpty()) return null;
  if (obj.parent) obj.parent.getWorldPosition(_stubParent);
  const span = Math.max(box.max.x - box.min.x, box.max.z - box.min.z);
  const rest: Rest = { sy: obj.scale.y, py: obj.position.y, base: box.min.y, top: box.max.y, parentY: obj.parent ? _stubParent.y : 0, span };
  obj.userData.hearth_rest = rest;
  return rest;
}

function blendToward(obj: THREE.Object3D, sy: number, py: number, step: number): boolean {
  obj.scale.y += (sy - obj.scale.y) * step;
  obj.position.y += (py - obj.position.y) * step;
  if (Math.abs(obj.scale.y - sy) < 0.012 && Math.abs(obj.position.y - py) < 0.012) {
    obj.scale.y = sy;
    obj.position.y = py;
    return true;
  }
  return false;
}

function stepWall(obj: THREE.Object3D, goal: WallGoal, step: number): void {
  const rest = restOf(obj);
  if (!rest) return;
  if (goal.kind === "hide") {
    const k = 0.02;
    const sy = rest.sy * k;
    const py = (rest.base - rest.parentY) * (1 - k) + k * rest.py;
    obj.userData.hearth_stub_hidden = true;
    const there = blendToward(obj, sy, py, step);
    obj.userData.hearth_easing = !there;
    obj.visible = !there;
    if (there) paintCut(obj, false);
    return;
  }
  if (goal.kind === "show") {
    const there = blendToward(obj, rest.sy, rest.py, step);
    obj.visible = true;
    paintCut(obj, false);
    obj.userData.hearth_easing = !there;
    if (there) {
      obj.userData.hearth_stubbed = false;
      obj.userData.hearth_stub_hidden = false;
    }
    return;
  }
  const floor = Math.max(rest.base, goal.floorY ?? rest.base);
  const putAway = (goal.floorY !== undefined && rest.base > goal.floorY + STUB_RISE - 0.04) || rest.span < SHORT_STUB;
  if (putAway) {
    obj.visible = false;
    obj.userData.hearth_stubbed = true;
    obj.userData.hearth_stub_hidden = true;
    obj.userData.hearth_easing = false;
    return;
  }
  const k = Math.min(1, Math.max(0.02, (floor + STUB_RISE - rest.base) / Math.max(0.01, rest.top - rest.base)));
  const sy = rest.sy * k;
  const py = (rest.base - rest.parentY) * (1 - k) + k * rest.py;
  const there = blendToward(obj, sy, py, step);
  obj.visible = true;
  obj.userData.hearth_stubbed = true;
  obj.userData.hearth_easing = !there;
  paintCut(obj, true);
}

/** Ease one wall toward cut, hide, or show. A short step does not finish the move. */
export function easeWallPicture(obj: THREE.Object3D, picture: "cut" | "hide" | "show", dt: number, floorY?: number): void {
  const goal: WallGoal = picture === "cut" ? { kind: "cut", floorY } : picture === "hide" ? { kind: "hide" } : { kind: "show" };
  stepWall(obj, goal, 1 - Math.exp(-Math.max(0, dt) * PICTURE_RATE));
}

function closeWallPicture(dt: number): void {
  const goals = pictured;
  pictured = null;
  if (!goals) return;
  const step = 1 - Math.exp(-Math.max(0, dt) * PICTURE_RATE);
  for (const [obj, goal] of goals) stepWall(obj, goal, step);
}

/** Put a wall away. While a picture is open, it lowers instead of vanishing. */
function hideWall(obj: THREE.Object3D): void {
  if (!pictured) {
    obj.visible = false;
    return;
  }
  pictured.set(obj, { kind: "hide" });
}

/** True once a cut or a hide has brought the wall down, so trim leaves with the picture. */
function wallLowered(wall: THREE.Object3D): boolean {
  if (!wall.visible) return true;
  const rest = wall.userData.hearth_rest as Rest | undefined;
  const marked = Boolean(wall.userData.hearth_stubbed || wall.userData.hearth_stub_hidden);
  if (!marked) return false;
  if (!rest) return true;
  return wall.scale.y < rest.sy * 0.62;
}

/** The colour a cut wall's stub takes on: a shade toward walnut, so it reads as cut, not as a bench. */
const CUT_TINT = new THREE.Color("#8a7766");
const cutMaterials = new WeakMap<THREE.Material, THREE.Material>();
/** A stubbed mesh's own material(s), while it wears the cut colour. */
const uncut = new WeakMap<THREE.Mesh, THREE.Material | THREE.Material[]>();

function cutOf(material: THREE.Material): THREE.Material {
  let cut = cutMaterials.get(material);
  if (!cut) {
    cut = material.clone();
    const color = (cut as THREE.MeshStandardMaterial).color as THREE.Color | undefined;
    if (color) color.lerp(CUT_TINT, 0.55);
    cutMaterials.set(material, cut);
  }
  return cut;
}

/** Give a stubbed wall the cut colour (or its own back). */
function paintCut(obj: THREE.Object3D, cut: boolean): void {
  obj.traverse((child) => {
    const mesh = child as THREE.Mesh;
    if (!mesh.isMesh) return;
    const own = uncut.get(mesh);
    if (cut) {
      if (own) return;
      uncut.set(mesh, mesh.material);
      mesh.material = Array.isArray(mesh.material) ? mesh.material.map(cutOf) : cutOf(mesh.material);
    } else if (own) {
      mesh.material = own;
      uncut.delete(mesh);
    }
  });
}

/** The interior door jambs of a house, which stand and fall with the partitions they frame. */
const jambsOf = new Map<string, THREE.Object3D[]>();
function houseJambs(scene: THREE.Object3D, structure: string): THREE.Object3D[] {
  const known = jambsOf.get(structure);
  if (known) return known;
  const found: THREE.Object3D[] = [];
  const chunk = scene.getObjectByName(`chunk_${structure}`);
  chunk?.traverse((obj) => {
    if ((obj as THREE.Mesh).isMesh && /_jamb_/.test(obj.name) && obj.userData.hearth_kind === "trim") found.push(obj);
  });
  jambsOf.set(structure, found);
  return found;
}

/**
 * True for a wall on the far side of a house from the camera: on the house's outline, with its
 * outer face turned away from the camera (as an authored exterior wall that is left standing).
 */
function standsAtBack(wall: THREE.Object3D, house: { minX: number; maxX: number; minZ: number; maxZ: number }, cam: THREE.Vector3): boolean {
  const span = wallSpanOf(wall);
  const edge = 0.6;
  let ox = 0;
  let oz = 0;
  if (span.nx === 1) {
    if (Math.abs(span.cx - house.minX) < edge) ox = -1;
    else if (Math.abs(span.cx - house.maxX) < edge) ox = 1;
  } else {
    if (Math.abs(span.cz - house.minZ) < edge) oz = -1;
    else if (Math.abs(span.cz - house.maxZ) < edge) oz = 1;
  }
  if (ox === 0 && oz === 0) return false;
  return ox * (cam.x - span.cx) + oz * (cam.z - span.cz) < 0.25;
}

/** Heights above the feet sighted at (knees, chest, crown) when deciding what hides a person. */
const SIGHT_HEIGHTS = [0.5, 1.2, 1.75];

/** Height above the floor of the hands at work on a piece (a grill's grate, a counter, a washer's lid). */
const HANDS_HEIGHT = 1.0;

/**
 * The points a canopy, the garage or a porch cap must never hide: the person (knees, hands,
 * chest and crown, over where the body is drawn) and, while they use a piece, the piece itself
 * at hand height, so the work shows as well as the head.
 */
export function sightTargets(
  world: Pick<World, "objects">,
  player: Pick<World["agents"][number], "x" | "z" | "action">,
  body: { x: number; y: number; z: number } | null,
): THREE.Vector3[] {
  const bx = body ? body.x : player.x;
  const bz = body ? body.z : player.z;
  const feet = body ? body.y : 0;
  const points = [0.5, HANDS_HEIGHT, 1.5, 1.75].map((h) => new THREE.Vector3(bx, feet + h, bz));
  const use = player.action?.type === "use" ? player.action : null;
  const piece = use ? world.objects.find((object) => object.id === use.objectId) : undefined;
  if (piece) points.push(new THREE.Vector3(piece.x, feet + HANDS_HEIGHT, piece.z));
  return points;
}

/** The house whose yard the point is in (within a few metres of its walls), if any. */
export function houseBeside(x: number, z: number): string | null {
  for (const structure of STRUCTURES) {
    if (structure.kind !== "house") continue;
    if (x > structure.minX - YARD_REACH && x < structure.maxX + YARD_REACH && z > structure.minZ - YARD_REACH && z < structure.maxZ + YARD_REACH) return structure.id;
  }
  return null;
}
const YARD_REACH = 4;

/** True when the camera stands over the house's footprint (within a little of its walls). */
function cameraOver(id: string, cam: THREE.Vector3): boolean {
  const structure = STRUCTURES.find((entry) => entry.id === id);
  if (!structure) return false;
  const pad = 0.4;
  return cam.x > structure.minX - pad && cam.x < structure.maxX + pad && cam.z > structure.minZ - pad && cam.z < structure.maxZ + pad;
}

const _meshRay = new THREE.Raycaster();
/** True when the mesh itself (not just its box) lies on the line from the camera to the point. */
function meshHides(mesh: THREE.Object3D, cam: THREE.Vector3, x: number, y: number, z: number): boolean {
  _meshDir.set(x - cam.x, y - cam.y, z - cam.z);
  const reach = _meshDir.length();
  if (reach < 1e-6) return false;
  _meshRay.set(cam, _meshDir.multiplyScalar(1 / reach));
  _meshRay.far = reach - 0.05;
  // The box first (measured once, at full height): most roofs and loft pieces are nowhere near
  // the line, and a triangle trace of each, every frame, is dear on a slow renderer.
  let box = mesh.userData.hearth_sight_box as THREE.Box3 | undefined;
  if (!box) {
    box = new THREE.Box3().setFromObject(mesh);
    // (A wall that is down to its stub just now is measured again next time, not kept short.)
    if (!mesh.userData.hearth_stubbed) mesh.userData.hearth_sight_box = box;
  }
  if (box.isEmpty()) return false;
  const at = _meshRay.ray.intersectBox(box, _hit);
  if (!at || _hit.distanceTo(cam) > reach) return false;
  return _meshRay.intersectObject(mesh, true).length > 0;
}
const _meshDir = new THREE.Vector3();

/** How far past a partition's end the sightline may cross and still have it cut. */
const CUT_MARGIN = 1.6;

/**
 * True when the partition stands between the camera and the person: they are on opposite
 * sides of its plane, and the line from one to the other crosses the plane along the wall
 * (or within a little of its ends, so a doorway beside the person does not frame a stub).
 */
export function cutsSightline(wall: THREE.Object3D, camX: number, camZ: number, x: number, z: number): boolean {
  const span = wallSpanOf(wall);
  const sideCam = (camX - span.cx) * span.nx + (camZ - span.cz) * span.nz;
  const sidePerson = (x - span.cx) * span.nx + (z - span.cz) * span.nz;
  if (sideCam * sidePerson >= 0 || Math.abs(sidePerson) < 0.05) return false;
  const t = sideCam / (sideCam - sidePerson);
  const px = camX + (x - camX) * t;
  const pz = camZ + (z - camZ) * t;
  // Along the wall: the axis is the normal turned a quarter.
  const along = (px - span.cx) * span.nz + (pz - span.cz) * span.nx;
  return Math.abs(along) <= span.half + CUT_MARGIN;
}

/**
 * The authored floors of an adopted house. Once a finish is chosen in build mode the rebuilt
 * house lays its own floors at the same height, so these are put away. Until then the authored
 * floor stays and the rebuilt ground floor is the one hidden (the two would z-fight).
 */
const coveredFloors: THREE.Object3D[] = [];

function paintStreetTools(view: View, world: World): void {
  if (view.toolRevision === world.buildRevision) return;
  view.toolRevision = world.buildRevision;
  // Their meshes are made here, one geometry and material each: let the GPU have them back.
  disposeChildren(view.tools);
  disposeChildren(view.terrain);
  const previous = view.scene.getObjectByName("hearth-household");
  if (previous) previous.removeFromParent();
  const yard = world.building.yard;
  const hasBuild =
    world.building.walls.length > 0 ||
    (yard?.fences?.length ?? 0) > 0 ||
    (yard?.paths?.length ?? 0) > 0 ||
    (yard?.rails?.length ?? 0) > 0;
  if (view.kit && hasBuild) {
    syncHouseholdView(view.scene, world.building, view.kit);
    const shell = view.scene.getObjectByName("hearth-household");
    if (shell) restFeet(shell, view.floorPads);
  }
  for (const floor of coveredFloors) floor.visible = true;
  coveredFloors.length = 0;
  const adopted = world.building.adoptedStructureId;
  if (adopted && view.scene.getObjectByName("hearth-household") && Object.keys(world.building.floorFinishes).length > 0) {
    view.scene.traverse((obj) => {
      if (obj.userData.hearth_kind === "floor" && obj.userData.hearth_structure === adopted) coveredFloors.push(obj);
    });
  }
  indexUseMeshes(view.scene, view.useMeshes);
  for (const patch of world.building.terrain ?? []) {
    const mesh = new THREE.Mesh(
      new THREE.SphereGeometry(patch.radius, 18, 10, 0, Math.PI * 2, 0, Math.PI / 2),
      new THREE.MeshStandardMaterial({
        color: patch.kind === "dip" ? "#6d7c58" : patch.kind === "terrace" ? "#c2b5a4" : "#7f9a62",
        roughness: 0.95,
      }),
    );
    mesh.scale.y = Math.max(0.08, Math.abs(patch.height) / patch.radius);
    mesh.position.set(patch.x, terrainHeight(patch.x, patch.z) * 0.15, patch.z);
    if (patch.kind === "dip") mesh.rotation.x = Math.PI;
    view.terrain.add(mesh);
  }
  const model = world.building;
  if (model.walls.length === 0 || view.kit) return;
  const wallMat = new THREE.MeshStandardMaterial({ color: "#e4d0bc", roughness: 0.86 });
  const floorMat = new THREE.MeshStandardMaterial({ color: "#c4a574", roughness: 0.9 });
  const seatMat = new THREE.MeshStandardMaterial({ color: "#2f6f6a", roughness: 0.7 });
  const tableMat = new THREE.MeshStandardMaterial({ color: "#8a5a3a", roughness: 0.75 });
  const room = model.floorFinishes;
  const finish = Object.values(room)[0];
  if (finish === "tile") floorMat.color.set("#d7ddd8");
  if (finish === "painted") floorMat.color.set("#efe6c9");
  const floor = new THREE.Mesh(new THREE.BoxGeometry(3, 0.06, 3), floorMat);
  const center = localToCity(model.cityAnchor, { x: 2, z: 2 });
  floor.position.set(center.x, 0.03, center.z);
  floor.receiveShadow = true;
  view.tools.add(floor);
  for (const wall of model.walls) {
    const a = localToCity(model.cityAnchor, wall.a);
    const b = localToCity(model.cityAnchor, wall.b);
    const length = Math.hypot(b.x - a.x, b.z - a.z);
    const mesh = new THREE.Mesh(new THREE.BoxGeometry(wall.thickness, wall.height, length), wallMat);
    mesh.position.set((a.x + b.x) / 2, wall.height / 2, (a.z + b.z) / 2);
    mesh.rotation.y = Math.atan2(b.x - a.x, b.z - a.z);
    mesh.castShadow = true;
    view.tools.add(mesh);
  }
  for (const piece of model.furniture) {
    const at = localToCity(model.cityAnchor, piece.position);
    const height = piece.kind === "table" ? 0.72 : 0.46;
    const mesh = new THREE.Mesh(new THREE.BoxGeometry(piece.footprint.width, height, piece.footprint.depth), piece.kind === "table" ? tableMat : seatMat);
    mesh.position.set(at.x, height / 2, at.z);
    mesh.rotation.y = piece.rotation;
    mesh.castShadow = true;
    view.tools.add(mesh);
  }
}

function disposeChildren(group: THREE.Object3D): void {
  group.traverse((obj) => {
    const mesh = obj as THREE.Mesh;
    if (!mesh.isMesh) return;
    mesh.geometry.dispose();
    for (const material of Array.isArray(mesh.material) ? mesh.material : [mesh.material]) material.dispose();
  });
  group.clear();
}

/**
 * Make the drawn people match the world's agents: rigs for agents that have none (a loaded save
 * with residents made in the creator) and none for agents that are gone (an older save).
 */
export function syncCharacters(view: View, world: World): void {
  const ids = new Set(world.agents.map((a) => a.id));
  for (const [id, rig] of view.characters) {
    if (ids.has(id)) continue;
    unbindCharacter(rig);
    view.characters.delete(id);
  }
  for (const agent of world.agents) {
    if (view.characters.has(agent.id)) continue;
    const rig = bindCharacter(agent);
    view.characters.set(agent.id, rig);
    view.scene.add(rig.wrapper);
  }
}


function lampLit(world: World, id: string): boolean {
  if (!id) return true;
  const piece = world.objects.find((object) => object.id === id);
  return piece ? piece.lit !== false : true;
}

/** The shade keeps its authored glow while the switch is on, and goes dark when it is off. */
function paintShade(mesh: THREE.Mesh, on: boolean): void {
  const material = mesh.material;
  if (Array.isArray(material) || !(material instanceof THREE.MeshStandardMaterial)) return;
  const rest = material.userData.restEmissive as THREE.Color | undefined;
  if (!rest) return;
  if (on) {
    material.emissive.copy(rest);
    material.emissiveIntensity = 1.4;
  } else {
    material.emissive.setRGB(0, 0, 0);
    material.emissiveIntensity = 0;
  }
}

function syncHeldPhone(view: View, world: World): void {
  const table = view.scene.getObjectByName("Phone.kit");
  const source = table?.getObjectByName("Phone.handset");
  let callerHolding = false;
  for (const agent of world.agents) {
    const rig = view.characters.get(agent.id);
    if (!rig?.figure) continue;
    const action = agent.action;
    const calling = action?.type === "use" && action.clip === "call";
    const show = calling && clipAmount("call", action.stage, action.stageTime ?? 0) > 0.45;
    if (show) callerHolding = true;
    const existing = rig.figure.group.getObjectByName("held-phone");
    if (!show) {
      existing?.removeFromParent();
      continue;
    }
    if (!source || existing) continue;
    const held = source.clone(true);
    held.name = "held-phone";
    held.visible = true;
    held.traverse((child) => {
      child.visible = true;
    });
    // (At the ear, placed by the head: hung on the hand it rode at the wrist, never near the ear.)
    holdPhoneToEar(rig.figure, held);
  }
  if (source) source.visible = !callerHolding;
}

/** Each view's probe of the drawn furniture, for the people's contact with it. */
const PROBES = new WeakMap<View, { probe: ContactProbe; world: World }>();

function probeOf(view: View, world: World): ContactProbe {
  let entry = PROBES.get(view);
  if (!entry) {
    const made: { probe: ContactProbe; world: World } = {
      world,
      probe: createContactProbe(
        view.scene,
        (id) => view.useMeshes.get(id),
        () => [...view.characters.values()].map((rig) => rig.wrapper),
        // (The world can be replaced by a load: the piece's stand is read from the current one.)
        (id) => made.world.objects.find((object) => object.id === id),
        () => made.world.buildRevision,
      ),
    };
    entry = made;
    PROBES.set(view, entry);
  }
  entry.world = world;
  return entry.probe;
}

const _hairAt = new THREE.Vector3();


let tuneTick = 0;
const HEMI_DAY = 0.42;
const HEMI_GROUND = "#d2c2a8";
const MOON_POWER = 0.34;
const MOON_COLOR = "#9fb3e2";
/** How far the moon is lifted above the point opposite the sun (shared with the sky's drawing of it). */
const MOON_LIFT = 0.25;
const _lightDir = new THREE.Vector3();
const _shadowAt = new THREE.Vector3();
const _white = new THREE.Color("#ffffff");
const _moonSky = new THREE.Color("#3d4f78");
const _nightGround = new THREE.Color("#3a3530");

function smoothRange(lo: number, hi: number, value: number): number {
  const t = Math.min(1, Math.max(0, (value - lo) / (hi - lo)));
  return t * t * (3 - 2 * t);
}

/** Door hinge stiffness (1/s²) and damping (1/s): a quick swing with one small overshoot. */
const DOOR_STIFF = 90;
const DOOR_DAMP = 11;

/**
 * One step of a door swinging on a sprung hinge toward `target` (radians).
 * Returns the new angle and angular speed. Stable at any frame time: long frames
 * are taken in short steps.
 */
export function swingDoor(angle: number, speed: number, target: number, dt: number): { angle: number; speed: number } {
  let a = angle;
  let v = Number.isFinite(speed) ? speed : 0;
  const total = Math.min(Math.max(dt, 0), 0.1);
  const steps = Math.max(1, Math.ceil(total / 0.01));
  const h = total / steps;
  for (let i = 0; i < steps; i++) {
    v += ((target - a) * DOOR_STIFF - v * DOOR_DAMP) * h;
    a += v * h;
  }
  // (A door does not swing on past its stop into the frame.)
  if (a > 0.04) {
    a = 0.04;
    v = Math.min(0, v) * -0.3;
  }
  return { angle: a, speed: v };
}

export function updateView(view: View, world: World, dt: number): void {
  const probe = probeOf(view, world);
  for (const agent of world.agents) {
    const rig = view.characters.get(agent.id);
    if (!rig) continue;
    // (The hair stepped finely only where it is seen up close: see hairQuality.)
    let quality: number | undefined;
    const head = rig.figure?.bones[4];
    if (head) quality = hairQuality(head.getWorldPosition(_hairAt), view.camera.camera, view.renderer.domElement.clientHeight || 720);
    updateCharacter(rig, agent, world, dt, probe, quality);
    for (const child of rig.wrapper.children) {
      // (No tag until the person is built: a tag over nobody read as a ghost.)
      if (child.type === "Sprite") child.visible = agent.role !== "player" && rig.figure !== null;
    }
  }
  syncHeldPhone(view, world);
  syncStreetRides(view.scene, world, dt);

  const player = world.agents.find((agent) => agent.role === "player");
  const playerRig = player ? view.characters.get(player.id) : undefined;
  // No ring over nobody: it waits for the person's figure to be built.
  view.mark.visible = Boolean(playerRig?.figure);
  if (playerRig && player) {
    // On the floor round the person's body: where they stand, or, while they use a piece, under
    // where the clip has put them (on the sofa, in the chair), not at the walk's end beside it.
    const using = player.action?.type === "use";
    const mx = using ? playerRig.wrapper.position.x : player.x;
    const mz = using ? playerRig.wrapper.position.z : player.z;
    view.mark.position.set(mx, surfaceY(mx, mz, player.story ?? 0) + 0.015, mz);
    view.markSpin = stirHearthMark(view.mark, dt, view.markSpin);
  }
  paintStreetTools(view, world);
  // (New meshes pick up the sharper materials within a second or so: a walk over the whole scene
  // every frame cost more than it was worth.)
  if (view.graphics?.settings.highQuality && (tuneTick = (tuneTick + 1) % 45) === 0) tuneMaterials(view, true);

  for (const [id, chunk] of view.chunks) {
    chunk.visible = world.activeChunks.includes(id);
  }

  const house = player ? insideClosedHouse(player.x, player.z) : null;
  const pavilion = player && !house ? insidePavilion(player.x, player.z) : null;
  const shop = player && !house && !pavilion ? insideWorkplace(player.x, player.z) : null;
  const insideId = house?.id ?? pavilion?.id ?? shop?.id ?? null;
  const watchedStory = view.editing ? null : view.floorWatch;
  view.camera.camera.getWorldPosition(_cam);
  // Out in a yard beside a house, the camera may stand over that house (looking out at the
  // person past it): then the house is cut away as it is for someone inside, so the camera looks
  // down through its rooms rather than at a loft floor or a ceiling from above.
  const beside = !insideId && player && !view.editing ? houseBeside(player.x, player.z) : null;
  let viewId = insideId ?? (beside && cameraOver(beside, _cam) ? beside : null);
  if (watchedStory !== null) viewId = "ash-house";

  const adopted = world.building.adoptedStructureId;
  const loft = view.scene.getObjectByName("ash-upper");
  if (loft) loft.visible = adopted !== "ash-house";
  for (const floor of coveredFloors) floor.visible = false;
  if (adopted) {
    for (const wall of view.walls) {
      if (wall.userData.hearth_structure === adopted) wall.visible = false;
    }
    for (const roof of view.roofs) {
      if (roof.userData.hearth_structure === adopted) roof.visible = false;
    }
  }
  if (view.editing) pictured = null;
  else openWallPicture();
  const shell = view.scene.getObjectByName("hearth-household");
  if (shell && view.editing) {
    view.camera.camera.getWorldPosition(_cam);
    let sx = 0;
    let sz = 0;
    let count = 0;
    for (const wall of world.building.walls) {
      if ((wall.story ?? 0) !== view.editStory) continue;
      sx += (wall.a.x + wall.b.x) / 2;
      sz += (wall.a.z + wall.b.z) / 2;
      count += 1;
    }
    for (const floor of world.building.floors ?? []) {
      if ((floor.story ?? 0) !== view.editStory) continue;
      sx += (floor.a.x + floor.b.x) / 2;
      sz += (floor.a.z + floor.b.z) / 2;
      count += 1;
    }
    const anchor = world.building.cityAnchor;
    const lx = count > 0 ? sx / count : 0;
    const lz = count > 0 ? sz / count : 0;
    const yaw = anchor.yaw;
    _focus.set(
      anchor.x + lx * Math.cos(yaw) + lz * Math.sin(yaw),
      1.2,
      anchor.z - lx * Math.sin(yaw) + lz * Math.cos(yaw),
    );
    shell.traverse((child) => {
      const kind = child.userData.hearth_build as string | undefined;
      if (!kind) return;
      // Build mode shows walls whole (its own cut modes hide or show them).
      if (kind === "wall") setStub(child, false);
      const story = child.userData.hearth_story as number | undefined;
      if (typeof story === "number" && story !== view.editStory && kind !== "roof") {
        child.visible = false;
        return;
      }
      if (kind === "roof") {
        child.visible = view.wallCut === "up";
        return;
      }
      if (kind === "floor" && adopted && story === 0 && coveredFloors.length === 0) {
        child.visible = false;
        return;
      }
      if (kind !== "wall") {
        child.visible = true;
        return;
      }
      if (view.wallCut === "down") {
        child.visible = false;
        return;
      }
      if (view.wallCut === "up") {
        child.visible = true;
        return;
      }
      child.getWorldPosition(_pos);
      const between = (_cam.x - _pos.x) * (_focus.x - _pos.x) + (_cam.z - _pos.z) * (_focus.z - _pos.z) < 0;
      child.visible = !between;
    });
  } else if (shell) {
    // A rebuilt house the player is in is cut away as an authored one is: its roofs, and the
    // stories above the one they stand on, are off, and on their own story every wall but the
    // ones on the far side of the house comes down to a stub (a door or window in it goes too).
    const within = Boolean(adopted && insideId === adopted);
    const standing = player?.story ?? 0;
    const bounds = adopted ? STRUCTURES.find((structure) => structure.id === adopted) : undefined;
    const lowered = new Set<string>();
    shell.traverse((child) => {
      const kind = child.userData.hearth_build as string | undefined;
      if (!kind) return;
      const story = child.userData.hearth_story as number | undefined;
      const authoredFloor = adopted && kind === "floor" && story === 0 && coveredFloors.length === 0;
      if (kind === "wall") setStub(child, false);
      if (authoredFloor || (within && (kind === "roof" || (typeof story === "number" && story > standing)))) {
        child.visible = false;
        return;
      }
      if (kind === "wall" || kind === "roof" || typeof story === "number") child.visible = true;
      if (kind === "wall" && within && (story ?? 0) === standing && !(bounds && standsAtBack(child, bounds, _cam))) {
        setStub(child, true, standing === 0 ? FLOOR_TOP : undefined);
        lowered.add(String(child.userData.hearth_wall_id ?? ""));
      }
    });
    if (lowered.size > 0) {
      shell.traverse((child) => {
        if (child.userData.hearth_build === "opening" && lowered.has(String(child.userData.hearth_wall_id ?? ""))) child.visible = false;
      });
    }
  }

  for (const wall of view.walls) {
    if (adopted && wall.userData.hearth_structure === adopted) continue;
    wall.visible = true;
    setStub(wall, false);
    if (!viewId || wall.userData.hearth_structure !== viewId || Number(wall.userData.hearth_exterior) !== 1) continue;
    const facing = FACING[String(wall.userData.hearth_facing)] ?? FACING.n;
    // The street wall of a workplace is the one between the station and the lane.
    if (shop && String(wall.userData.hearth_facing) === "s") {
      hideWall(wall);
      continue;
    }
    // Windowed wall pieces keep their vertices in place and their object
    // origin at the chunk, so the object position is not the wall.
    const center = wall.userData.hearth_center as THREE.Vector3 | undefined;
    if (center) _pos.copy(center);
    else {
      const box = new THREE.Box3().setFromObject(wall);
      wall.userData.hearth_center = box.getCenter(new THREE.Vector3());
      _pos.copy(wall.userData.hearth_center as THREE.Vector3);
    }
    const dot = facing.x * (_cam.x - _pos.x) + facing.z * (_cam.z - _pos.z);
    // A wall the camera looks in through comes down to a stub: the rooms show, the house keeps
    // its outline. The walls on the far side stand.
    if (dot >= 0.25) {
      if (wallCap(wall)) hideWall(wall);
      else setStub(wall, true, wall.userData.hearth_upper === 1 ? undefined : FLOOR_TOP);
    }
  }
  // The cutaway: inside a house, a partition between the camera and the person is down too,
  // and the ground story's gable ends and wall caps (which would stand in the loft or over the
  // rooms) are hidden with its roof.
  // Every partition of the floor they are on comes down to a stub, so neither the person nor a
  // piece in the next room is ever behind one; the jambs of its doorways come down with it.
  const cutHouse = viewId && player && !(adopted && viewId === adopted) ? viewId : null;
  for (const [structure, jambs] of jambsOf) {
    if (structure !== cutHouse) for (const jamb of jambs) setStub(jamb, false);
  }
  if (cutHouse && player) {
    for (const wall of view.walls) {
      if (wall.userData.hearth_structure !== cutHouse) continue;
      if (wall.userData.hearth_upper === 1) continue;
      if (Number(wall.userData.hearth_exterior) === 1) {
        if (wallCap(wall)) hideWall(wall);
        continue;
      }
      setStub(wall, true, FLOOR_TOP);
    }
    for (const jamb of houseJambs(view.scene, cutHouse)) setStub(jamb, true, FLOOR_TOP);
  }
  if (loft?.visible) {
    // The ground story's gables and caps never show beside the loft: the loft walls stand there.
    for (const wall of view.walls) {
      if (wall.userData.hearth_structure === "ash-house" && wall.userData.hearth_upper !== 1 && wallCap(wall) === "gable") hideWall(wall);
    }
  }
  for (const roof of view.roofs) {
    const structure = String(roof.userData.hearth_structure ?? "");
    if (structure === "ash-house" && roof.userData.hearth_upper !== 1) {
      roof.visible = false;
      continue;
    }
    if (adopted && structure === adopted) {
      roof.visible = false;
      continue;
    }
    roof.visible = !(viewId && structure === viewId);
  }
  // Downstairs in Ash House the loft above is cut away (its floor, walls and roof), as the roof
  // is for any house the player is in: otherwise the camera looks at the loft's underside
  // (in build mode, while the ground story is being edited.)
  if (loft?.visible) {
    const below = view.editing ? view.editStory === 0 : watchedStory !== null ? watchedStory === 0 : viewId === "ash-house" && (player?.story ?? 0) === 0;
    for (const child of loft.children) {
      if (child.name !== "ash-loft-slab" && child.userData.hearth_upper !== 1) continue;
      // Up there, the walls and the roof keep the cut the loops above gave them (the roof is
      // off and the walls toward the camera are down while the person is in the loft), and in
      // build mode on the upper story the roof is off unless the walls are all up.
      if (below) child.visible = false;
      else if (child.name === "ash-loft-slab" || child.userData.hearth_kind === "trim") child.visible = true;
      else if (view.editing && child.userData.hearth_kind === "roof") child.visible = view.wallCut === "up";
      else if (view.editing && child.userData.hearth_kind === "wall") {
        if (view.wallCut === "down") child.visible = false;
        else if (view.wallCut === "cut") {
          const facing = FACING[String(child.userData.hearth_facing)] ?? FACING.n;
          const span = wallSpanOf(child);
          child.visible = facing.x * (_cam.x - span.cx) + facing.z * (_cam.z - span.cz) < 0.25;
        }
      }
    }
  }
  // The loft's den goes with the loft floor: away while the person (or build mode) is below.
  if (loftDen === undefined) loftDen = view.scene.getObjectByName("ash-loft-den") ?? null;
  if (loftDen) loftDen.visible = view.editing ? view.editStory === 1 : watchedStory !== null ? watchedStory > 0 : !(viewId === "ash-house" && (player?.story ?? 0) === 0);
  // Out in a yard beside a house: any wall, loft wall or roof of it that stands between the
  // camera and the person is put away (as a porch canopy is), so the camera never has to pull in
  // to a close-up or look at plaster.
  if (beside && player) {
    const feet = playerRig ? playerRig.wrapper.position.y : 0;
    for (const wall of view.walls) {
      if (wall.userData.hearth_structure !== beside || !wall.visible || wall.userData.hearth_stubbed) continue;
      if (adopted && beside === adopted) continue;
      const box = (wall.userData.hearth_box as THREE.Box3 | undefined) ?? new THREE.Box3().setFromObject(wall).expandByScalar(0.05);
      wall.userData.hearth_box = box;
      if (!SIGHT_HEIGHTS.some((h) => canopyHides(box, _cam.x, _cam.y, _cam.z, player.x, feet + h, player.z))) continue;
      // Seen from over the house, the wall the person stands behind comes down to its stub, as
      // the near walls have; from out in the yard it is simply put away.
      if (viewId === beside && !wallCap(wall)) setStub(wall, true, wall.userData.hearth_upper === 1 ? undefined : FLOOR_TOP);
      else hideWall(wall);
    }
    for (const roof of view.roofs) {
      if (String(roof.userData.hearth_structure ?? "") !== beside || !roof.visible) continue;
      if (SIGHT_HEIGHTS.some((h) => meshHides(roof, _cam, player.x, feet + h, player.z))) roof.visible = false;
    }
    // The loft over Ash House (its floor slab, walls and roof) likewise, when the camera looks
    // down on a yard past it.
    if (beside === "ash-house" && loft?.visible) {
      for (const child of loft.children) {
        if (!child.visible) continue;
        if (SIGHT_HEIGHTS.some((h) => meshHides(child, _cam, player.x, feet + h, player.z))) child.visible = false;
      }
    }
  }
  canopies ??= findCanopies(view.scene);
  const targets = player && !view.editing ? sightTargets(world, player, playerRig ? playerRig.wrapper.position : null) : [];
  for (const canopy of canopies) {
    canopy.mesh.visible = !targets.some((target) => canopyHides(canopy.box, _cam.x, _cam.y, _cam.z, target.x, target.y, target.z));
  }
  // The flight up to the Ash loft stands in the bedroom: downstairs, when it is between the camera
  // and the person (asleep in the bed, at the desk, in the tub), it is put away as a canopy is,
  // unless they are on it or at its foot.
  if (ashStair === undefined) ashStair = view.scene.getObjectByName("Stair.ash-stair") ?? null;
  if (ashStair) {
    ashStair.visible = true;
    const downstairs = !view.editing && viewId === "ash-house" && (player?.story ?? 0) === 0;
    if (downstairs && player && loft?.visible) {
      const foot = (ashStair.userData.hearth_plan_box as THREE.Box3 | undefined) ?? new THREE.Box3().setFromObject(ashStair).expandByVector(new THREE.Vector3(0.35, 0, 0.35));
      ashStair.userData.hearth_plan_box = foot;
      const bx = playerRig ? playerRig.wrapper.position.x : player.x;
      const bz = playerRig ? playerRig.wrapper.position.z : player.z;
      const onIt = (x: number, z: number) => x >= foot.min.x && x <= foot.max.x && z >= foot.min.z && z <= foot.max.z;
      if (!onIt(player.x, player.z) && !onIt(bx, bz) && stairHides(ashStair, _cam, targets)) ashStair.visible = false;
    }
  }
  for (const door of view.doors) {
    const structure = String(door.userData.hearth_structure ?? "");
    door.getWorldPosition(_pos);
    const open = world.agents.some((agent) => Math.hypot(agent.x - _pos.x, agent.z - _pos.z) < 2.3);
    const hidden = Boolean(insideId && structure === insideId && _cam.z < _pos.z);
    door.visible = !hidden;
    const frame = door.userData.hearth_frame as THREE.Object3D | undefined;
    if (frame) frame.visible = door.visible;
    const target = open && door.visible ? -1.15 : 0;
    // A door on a spring hinge: it swings, overshoots a little, and settles.
    const swing = swingDoor(door.rotation.y, Number(door.userData.hearth_swing ?? 0), target, dt);
    door.rotation.y = swing.angle;
    door.userData.hearth_swing = swing.speed;
  }

  const minute = world.clock.minute;
  const sunDir = sunDirection(minute);
  const dark = darkness(minute);
  const weather = weatherAt(world.seed, world.clock.day, minute);
  const look = skyLook(minute, weather);
  stirWind(dt, weather.kind);
  const wind = windNow();
  const anchorX = player?.x ?? 0;
  const anchorZ = player?.z ?? 4;
  // By day the sun casts the shadows; once it is down, a cool moon does, from the other side.
  // The one shadow-casting light hands over at the horizon, where both are dark: the sun fades out
  // as it sets and the moon fades in as the sun sinks below, so the shadows never jump sides lit.
  const sunUp = smoothRange(0, 0.07, sunDir.y);
  const moonUp = smoothRange(0, 0.12, -sunDir.y);
  const moonPower = MOON_POWER * moonUp * (weather.wet ? 0.35 : weather.kind === "cloudy" || weather.kind === "fog" ? 0.6 : 1);
  if (sunDir.y <= 0) {
    // (Where the sky draws the moon: opposite the sun, lifted.)
    _lightDir.set(-sunDir.x, Math.abs(sunDir.y) + MOON_LIFT, -sunDir.z).normalize();
    view.sun.intensity = moonPower;
    view.sun.color.set(MOON_COLOR);
  } else {
    _lightDir.set(sunDir.x, Math.max(sunDir.y, 0.06), sunDir.z).normalize();
    view.sun.intensity = look.sun * sunUp;
    view.sun.color.set(look.sunColor);
  }
  // The shadow map is spent where the camera looks: a near, steep view gets crisp shadows.
  const reach = shadowReach(view.camera.distance, view.camera.pitch);
  const camYaw = view.camera.yaw;
  _shadowAt.set(anchorX - Math.sin(camYaw) * reach * 0.3, 0, anchorZ - Math.cos(camYaw) * reach * 0.3);
  if (view.lookAt) _shadowAt.set(view.lookAt.x, 0, view.lookAt.z);
  fitShadow(view.sun, _shadowAt, _lightDir, reach);
  view.fill.intensity = look.fill * (1 - dark * 0.6);
  view.renderer.toneMappingExposure = 0.92 * look.exposure;
  // Night takes the daylight out of the ambient: the sky's own glow and the environment's reflections.
  const nightAmbient = 1 - dark * 0.72;
  view.scene.environmentIntensity = 0.4 * look.exposure * nightAmbient;
  view.hemi.intensity = HEMI_DAY * nightAmbient * (0.85 + 0.15 * look.exposure);
  view.hemi.color.set(look.zenith).lerp(_white, 0.55 * (1 - dark)).lerp(_moonSky, dark * 0.6);
  view.hemi.groundColor.set(HEMI_GROUND).lerp(_nightGround, dark);
  const lampPower = 0.6 + dark * 11;
  for (const lamp of view.lamps) {
    const switched = String(lamp.userData.hearth_switch ?? "");
    const on = switched === "" || lampLit(world, switched);
    const bed = lamp.userData.hearth_lamp === "bed" ? 8 : lamp.userData.hearth_lamp === "work" ? 2.8 : lampPower;
    lamp.intensity = on ? bed : 0;
  }
  for (const shade of view.shades) {
    paintShade(shade, lampLit(world, String(shade.userData.hearth_use ?? "")));
  }
  const porchGlow = dark * 2.6;
  for (const material of view.porchGlass) material.emissiveIntensity = porchGlow;
  for (const light of view.porchLights) light.intensity = dark * 7.5;
  const glow = 0.12 + dark * 5.5;
  for (const glass of view.streetGlow) {
    glass.emissive.set("#ffb15a");
    glass.emissiveIntensity = glow;
  }
  // Lamps bloom at night; by day only the brightest highlights do.
  view.bloom.strength = 0.04 + dark * 0.32;
  view.bloom.radius = 0.35 + dark * 0.25;
  view.bloom.threshold = 0.92 - dark * 0.12;
  const grade = view.grade.uniforms;
  grade.uTime.value = (grade.uTime.value + dt) % 1000;
  // Golden at dusk and lamplit evenings, a little cool in the dead of night.
  grade.uWarmth.value = Math.max(0, 1 - Math.abs(dark - 0.5) * 2.4) * (weather.wet ? 0.4 : 1) - smoothRange(0.85, 1, dark) * 0.6;
  grade.uVignette.value = 0.2 + dark * 0.12;

  const zenith = view.sky.uniforms.uZenith.value;
  const horizon = view.sky.uniforms.uHorizon.value;
  zenith.set(look.zenith);
  horizon.set(look.horizon);
  if (look.horizonTo) horizon.lerp(new THREE.Color(look.horizonTo), look.horizonT);
  view.sky.uniforms.uSun.value.set(sunDir.x, sunDir.y, sunDir.z);
  view.sky.uniforms.uSunColor.value.set(look.sunColor);
  stirSky(view.sky, dt, weather.kind, smoothRange(0.6, 0.95, dark), wind);
  const fog = view.scene.fog as THREE.Fog;
  fog.color.copy(horizon);
  fog.near = look.fogNear;
  fog.far = look.fogFar;
  view.rain.visible = look.wet;
  if (look.wet) stirRain(view.rain, _cam.x, _cam.z, dt, look.storm, wind);

  // Play mode can open a floor or put the walls away without entering build mode.
  if (!view.editing && view.playWalls !== "cut" && viewId) {
    const upper = view.scene.getObjectByName("ash-upper");
    if (view.playWalls === "down") {
      for (const wall of view.walls) {
        if (wall.userData.hearth_structure === viewId) hideWall(wall);
      }
      if (upper && viewId === "ash-house") {
        for (const child of upper.children) {
          if (child.userData.hearth_kind === "wall") hideWall(child);
        }
      }
    } else {
      for (const wall of view.walls) {
        if (wall.userData.hearth_structure !== viewId) continue;
        setStub(wall, false);
        wall.visible = true;
      }
      if (upper && viewId === "ash-house") {
        for (const child of upper.children) {
          if (child.userData.hearth_kind !== "wall") continue;
          setStub(child, false);
          child.visible = true;
        }
      }
    }
  }
  closeWallPicture(dt);
  // A window box hangs on its wall: when the wall is down to its stub (or put away), so is the box.
  // Read after the picture eases, so the box leaves with the wall instead of a frame early.
  dressings ??= findDressings(view.scene, view.walls);
  for (const dressing of dressings) {
    const structure = dressing.walls[0].userData.hearth_structure;
    // An adopted house's authored walls are put away for the rebuilt ones: its boxes stay up
    // from outside and go with the cut from inside. A corner goes when either of its walls does.
    dressing.mesh.visible = adopted && structure === adopted ? insideId !== adopted : dressing.walls.every((wall) => !wallLowered(wall));
  }

  if (player) {
    const rig = view.characters.get(player.id);
    const life = rig ? rig.wrapper.position.clone().add(new THREE.Vector3(0, 1.15, 0)) : new THREE.Vector3(player.x, 1.2, player.z);
    const asleep = player.action?.type === "use" && player.action.verb === "sleep" ? player.action : null;
    if (asleep && !view.lookAt) {
      const lying = (asleep.stage ?? "hold") !== "enter" || (asleep.stageTime ?? 0) > 0.75;
      const bed = lying ? world.objects.find((object) => object.id === asleep.objectId) : undefined;
      if (bed) {
        life.x += (bed.x - life.x) * 0.72;
        life.z += (bed.z - life.z) * 0.72;
        life.y -= 0.72;
      }
    }
    let focus: THREE.Vector3;
    if (view.lookAt) focus = view.lookAt.clone();
    else if (view.editing) focus = life;
    else focus = playFocus(view.follow, view.orbit, life);
    if (!view.lookAt && view.editing && (world.building.walls.length > 0 || (world.building.floors?.length ?? 0) > 0)) {
      let sx = 0;
      let sz = 0;
      for (const wall of world.building.walls) {
        sx += wall.a.x + wall.b.x;
        sz += wall.a.z + wall.b.z;
      }
      for (const floor of world.building.floors ?? []) {
        sx += floor.a.x + floor.b.x;
        sz += floor.a.z + floor.b.z;
      }
      const count = world.building.walls.length * 2 + (world.building.floors?.length ?? 0) * 2 || 1;
      const anchor = world.building.cityAnchor;
      const yaw = anchor.yaw;
      const lx = sx / count;
      const lz = sz / count;
      focus = new THREE.Vector3(
        anchor.x + lx * Math.cos(yaw) + lz * Math.sin(yaw),
        // On an upper story the camera looks at that floor, not at the slab under it from below.
        (world.building.foundation?.height ?? 0) + (view.editStory > 0 ? storySurfaceY(world.building, view.editStory) : 0) + 1.2,
        anchor.z - lx * Math.sin(yaw) + lz * Math.cos(yaw),
      );
    }
    // The house the person is in or beside never pulls the camera in: its walls are cut instead.
    const own = insideId ?? beside;
    const blocked = view.editing ? [] : own ? view.solids.filter((obj) => obj.userData.hearth_structure !== own) : view.solids;
    updateCamera(view.camera, focus, dt, blocked);
  }
}

const PORTRAIT_LAYER = 1;
let portraitTarget: THREE.WebGLRenderTarget | null = null;
let portraitCamera: THREE.PerspectiveCamera | null = null;
let portraitPixels: Uint8Array | null = null;
const _head = new THREE.Vector3();
const _headTurn = new THREE.Quaternion();
const _face = new THREE.Vector3();
const _faceUp = new THREE.Vector3();
const faceAxes = new WeakMap<object, { forward: THREE.Vector3; up: THREE.Vector3 }>();

/**
 * Draw the controlled person's head and shoulders into the HUD's canvas, as
 * they look right now. Only that person is on the portrait's layer, so the
 * room behind them is left out.
 */
export function renderPortrait(view: View, world: World, canvas: HTMLCanvasElement): boolean {
  const player = world.agents.find((agent) => agent.role === "player");
  const rig = player ? view.characters.get(player.id) : undefined;
  const head = rig?.nodes.get("head");
  const ctx = canvas.getContext("2d");
  if (!player || !rig || !head || !ctx) return false;
  const width = canvas.width, height = canvas.height;
  if (!portraitTarget || portraitTarget.width !== width || portraitTarget.height !== height) {
    portraitTarget?.dispose();
    portraitTarget = new THREE.WebGLRenderTarget(width, height, { samples: 4 });
    portraitCamera = new THREE.PerspectiveCamera(24, width / height, 0.05, 10);
    portraitCamera.layers.set(PORTRAIT_LAYER);
    portraitPixels = new Uint8Array(width * height * 4);
    // Lights must share the layer to reach the portrait.
    view.scene.traverse((obj) => {
      if ((obj as THREE.Light).isLight) obj.layers.enable(PORTRAIT_LAYER);
    });
  }
  const camera = portraitCamera!;
  for (const [id, other] of view.characters) {
    other.wrapper.traverse((obj) => {
      if (obj.type === "Sprite") return;
      if (id === player.id) obj.layers.enable(PORTRAIT_LAYER);
      else obj.layers.disable(PORTRAIT_LAYER);
    });
  }
  head.getWorldPosition(_head);
  head.getWorldQuaternion(_headTurn);
  // The face's own forward and up, in the head bone's frame, measured once while the person
  // stands upright: from then on the portrait is taken from in front of the face however the
  // head is turned (reading with the back to the room, lying in bed), not from a fixed side.
  let axes = rig.figure ? faceAxes.get(rig.figure) : undefined;
  const upright = !player.action || player.action.type === "go";
  if (!axes && rig.figure && upright) {
    const yaw = rig.wrapper.rotation.y;
    const inverse = _headTurn.clone().invert();
    axes = {
      forward: new THREE.Vector3(Math.sin(yaw), 0, Math.cos(yaw)).applyQuaternion(inverse),
      up: new THREE.Vector3(0, 1, 0).applyQuaternion(inverse),
    };
    faceAxes.set(rig.figure, axes);
  }
  if (axes) {
    _face.copy(axes.forward).applyQuaternion(_headTurn);
    _faceUp.copy(axes.up).applyQuaternion(_headTurn);
    // A little to the person's side of straight on, as the fixed framing was.
    _face.applyAxisAngle(_faceUp, 0.32).normalize();
    _head.addScaledVector(_faceUp, 0.085);
    camera.up.copy(_faceUp);
    camera.position.copy(_head).addScaledVector(_face, 1.02).addScaledVector(_faceUp, 0.04);
  } else {
    const yaw = rig.wrapper.rotation.y + 0.32;
    _head.y += 0.085;
    camera.up.set(0, 1, 0);
    camera.position.set(_head.x + Math.sin(yaw) * 1.02, _head.y + 0.04, _head.z + Math.cos(yaw) * 1.02);
  }
  camera.lookAt(_head);

  const renderer = view.renderer;
  const shadows = renderer.shadowMap.autoUpdate;
  const clear = renderer.getClearAlpha();
  const background = view.scene.background;
  // (The fog stays on: it starts metres beyond the portrait's camera, and turning it off and on
  // again re-compiled every material of the person, a few times a second.)
  renderer.shadowMap.autoUpdate = false;
  view.scene.background = null;
  renderer.setClearAlpha(0);
  renderer.setRenderTarget(portraitTarget);
  renderer.clear();
  renderer.render(view.scene, camera);
  renderer.readRenderTargetPixels(portraitTarget, 0, 0, width, height, portraitPixels!);
  renderer.setRenderTarget(null);
  renderer.setClearAlpha(clear);
  renderer.shadowMap.autoUpdate = shadows;
  view.scene.background = background;

  // The target holds linear light, bottom row first. Tone it, encode it, and flip it.
  const image = ctx.createImageData(width, height);
  const src = portraitPixels!;
  for (let y = 0; y < height; y++) {
    const from = (height - 1 - y) * width * 4;
    const to = y * width * 4;
    for (let x = 0; x < width * 4; x += 4) {
      const alpha = src[from + x + 3];
      for (let c = 0; c < 3; c++) {
        const linear = (src[from + x + c] / 255) * 1.25;
        image.data[to + x + c] = Math.round(255 * Math.pow(linear / (1 + linear * 0.25), 1 / 2.2));
      }
      image.data[to + x + 3] = alpha;
    }
  }
  const wash = ctx.createLinearGradient(0, 0, 0, height);
  wash.addColorStop(0, "#f7f1e8");
  wash.addColorStop(1, "#e6d5c2");
  ctx.fillStyle = wash;
  ctx.fillRect(0, 0, width, height);
  const layer = document.createElement("canvas");
  layer.width = width;
  layer.height = height;
  layer.getContext("2d")?.putImageData(image, 0, 0);
  ctx.drawImage(layer, 0, 0);
  return true;
}

export function resizeView(view: View): void {
  const width = window.innerWidth;
  const height = window.innerHeight;
  view.camera.camera.aspect = width / Math.max(1, height);
  view.camera.camera.updateProjectionMatrix();
  view.renderer.setSize(width, height);
  // (The composer sizes every pass, the outline included, at the pixel ratio: sized again here in CSS
  // pixels, the outline went coarse on a high-density screen after any resize.)
  view.composer.setSize(width, height);
  // The window may have moved to a screen of another density: the pixel ratio is set again.
  if (view.graphics?.refresh) view.graphics.refresh();
  else view.graphics?.syncSize();
}

const KIT_NAME = /^(?:Bed|Sofa|Desk|Larder|Seat|Table|Bench|Cupboard|Counter|Washer|Dryer|Phone)\.kit/;

/** Raised house floor the person already stands on. The pair sits on that surface. */
const LAUNDRY_FLOOR = 0.34;

const LAUNDRY = [
  { file: "washer.glb", id: "ash-washer", x: 4.55, z: 5.45 },
  { file: "dryer.glb", id: "ash-dryer", x: 4.55, z: 6.15 },
] as const;

async function placeLaundry(): Promise<THREE.Group | null> {
  const group = new THREE.Group();
  group.name = "laundry";
  for (const piece of LAUNDRY) {
    const response = await fetch(`/src/building/assets/${piece.file}`);
    if (!response.ok) return null;
    const parsed = await loader.parseAsync(await response.arrayBuffer(), "");
    const root = parsed.scene;
    root.name = piece.id;
    root.userData.hearth_kind = "prop";
    root.position.set(piece.x, LAUNDRY_FLOOR, piece.z);
    root.traverse((child) => {
      const mesh = child as THREE.Mesh;
      if (!mesh.isMesh) return;
      mesh.castShadow = true;
      mesh.receiveShadow = true;
    });
    group.add(root);
  }
  return group;
}

/** Remember a furniture root so a play highlight can follow its mesh. */
function indexUseMeshes(root: THREE.Object3D, map: Map<string, THREE.Object3D>): void {
  root.traverse((obj) => {
    const kind = String(obj.userData.hearth_kind ?? "");
    if (kind === "prop" && obj.name) map.set(obj.name, obj);
    const piece = obj.userData.hearth_use;
    if (typeof piece === "string" && piece) map.set(piece, obj);
  });
}

/**
 * Draw a thin white contour around the furniture under the pointer, or the
 * one whose menu is open. An id with no mesh is left alone. Build mode clears it.
 */
export function setUseOutline(view: View, world: { objects: { id: string; x: number; z: number }[] }, ids: readonly string[], editing: boolean): void {
  if (editing || ids.length === 0) {
    view.outline.selectedObjects = [];
    return;
  }
  const selected: THREE.Object3D[] = [];
  for (const id of ids) {
    const known = view.useMeshes.get(id);
    const object = world.objects.find((item) => item.id === id);
    const root = known ?? (object ? looseKitNear(view.scene, object.x, object.z) : null);
    if (root) {
      view.useMeshes.set(id, root);
      selected.push(root);
    }
  }
  view.outline.selectedObjects = selected;
}

/** A kit mesh that is not parented under a named prop, matched by where it stands. */
function looseKitNear(scene: THREE.Object3D, x: number, z: number): THREE.Object3D | null {
  let best: THREE.Object3D | null = null;
  let bestD = 0.8;
  scene.traverse((obj) => {
    if (!KIT_NAME.test(obj.name) || obj.parent?.userData.hearth_kind === "prop") return;
    obj.getWorldPosition(_seat);
    const distance = Math.hypot(_seat.x - x, _seat.z - z);
    if (distance < bestD) {
      best = obj;
      bestD = distance;
    }
  });
  return best;
}
