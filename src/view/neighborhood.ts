import * as THREE from "three";
import { GLTFLoader } from "three/addons/loaders/GLTFLoader.js";
import { RoomEnvironment } from "three/addons/environments/RoomEnvironment.js";
import { EffectComposer } from "three/addons/postprocessing/EffectComposer.js";
import { RenderPass } from "three/addons/postprocessing/RenderPass.js";
import { UnrealBloomPass } from "three/addons/postprocessing/UnrealBloomPass.js";
import { OutputPass } from "three/addons/postprocessing/OutputPass.js";
import { BUILDING_ASSET_FILES, loadBuildingAssets, type BuildingAssets } from "../building/assets.ts";
import { localToCity } from "../building/geom.ts";
import { syncHouseholdView } from "../building/view.ts";
import { terrainHeight } from "../building/occupy.ts";
import type { World } from "../sim/types";
import { insideClosedHouse } from "../sim/layout";
import { insideWorkplace } from "../sim/workplaces";
import { darkness, sunDirection } from "../sim/time";
import { bindCharacter, updateCharacter, type Rig } from "./character";
import { createCamera, updateCamera, type CameraRig } from "./camera";
import { createActiveCrystal, spinActiveCrystal } from "./crystal";

export type View = {
  renderer: THREE.WebGLRenderer;
  composer: EffectComposer;
  scene: THREE.Scene;
  camera: CameraRig;
  characters: Map<string, Rig>;
  sun: THREE.DirectionalLight;
  fill: THREE.DirectionalLight;
  lamps: THREE.PointLight[];
  sky: THREE.ShaderMaterial;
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
  terrain: THREE.Group;
  mark: THREE.Group;
  markSpin: number;
  /** Tops of the thin floors and rugs the city already drew. */
  floorPads: THREE.Box3[];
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
function restFeet(root: THREE.Object3D, pads: readonly THREE.Box3[]) {
  root.updateMatrixWorld(true);
  const found: THREE.Object3D[] = [];
  root.traverse((obj) => {
    if (isFloorPiece(obj)) found.push(obj);
  });
  const pieces = found.filter((obj) => !ancestorIn(obj, new Set(found)));
  const walls = plasterAndBoards(root);
  for (const piece of pieces) {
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

  const sky = new THREE.ShaderMaterial({
    side: THREE.BackSide,
    depthWrite: false,
    uniforms: {
      uZenith: { value: new THREE.Color("#79b7e6") },
      uHorizon: { value: new THREE.Color("#f2d7be") },
      uSun: { value: new THREE.Vector3(0, 1, 0) },
    },
    vertexShader: `
      varying vec3 vPos;
      void main() {
        vPos = position;
        gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0);
      }
    `,
    fragmentShader: `
      varying vec3 vPos;
      uniform vec3 uZenith;
      uniform vec3 uHorizon;
      uniform vec3 uSun;
      void main() {
        vec3 dir = normalize(vPos);
        float h = clamp(dir.y * 0.5 + 0.5, 0.0, 1.0);
        vec3 col = mix(uHorizon, uZenith, pow(h, 0.65));
        float sun = pow(max(dot(dir, normalize(uSun)), 0.0), 900.0);
        col += vec3(1.0, 0.82, 0.55) * sun * 1.4;
        gl_FragColor = vec4(col, 1.0);
      }
    `,
  });
  const skyDome = new THREE.Mesh(new THREE.SphereGeometry(160, 24, 16), sky);
  skyDome.frustumCulled = false;
  scene.add(skyDome);

  const city = await loadModel("/models/cinder-lane.glb");
  scene.add(city);
  const floorPads = collectFloorPads(city);
  restFeet(city, floorPads);

  const solids: THREE.Object3D[] = [];
  const walls: THREE.Object3D[] = [];
  const roofs: THREE.Object3D[] = [];
  const doors: THREE.Object3D[] = [];
  const chunks = new Map<string, THREE.Object3D>();
  const lamps: THREE.PointLight[] = [];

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
    if (kind === "roof" || kind === "ceiling") roofs.push(obj);
    if (kind === "door") doors.push(obj);
    if (kind === "chunk") {
      const id = String(obj.userData.hearth_chunk ?? "");
      if (id) chunks.set(id, obj);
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
      obj.add(light);
      lamps.push(light);
    }
  });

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

  const hemi = new THREE.HemisphereLight("#d5e8f8", "#d2c2a8", 0.42);
  scene.add(hemi);
  const fill = new THREE.DirectionalLight("#ffe0c2", 0.16);
  fill.position.set(-12, 8, 6);
  scene.add(fill);

  const mark = createActiveCrystal();
  mark.visible = false;
  scene.add(mark);

  const camera = createCamera(window.innerWidth / window.innerHeight);
  const composer = new EffectComposer(renderer);
  composer.addPass(new RenderPass(scene, camera.camera));
  composer.addPass(new UnrealBloomPass(new THREE.Vector2(window.innerWidth, window.innerHeight), 0.04, 0.35, 0.92));
  composer.addPass(new OutputPass());

  const tools = new THREE.Group();
  tools.name = "street-tools";
  scene.add(tools);
  const terrain = new THREE.Group();
  terrain.name = "shaped-ground";
  scene.add(terrain);
  const kit = await loadKit();

  return { renderer, composer, scene, camera, characters, sun, fill, lamps, sky, solids, walls, roofs, doors, chunks, tools, toolRevision: -1, mark, markSpin: 0, kit, editing: false, wallCut: "cut", editStory: 0, lookAt: null, terrain, floorPads };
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
    const extras = ["hip", "dormer", "chimney", "foundation", "path", "rail", "plant", "desk", "sofa", "cupboard", "counter", "bench", "larder"] as const;
    for (const name of extras) {
      const response = await fetch(`/src/building/assets/${name}.glb`);
      if (!response.ok) continue;
      const parsed = await loader.parseAsync(await response.arrayBuffer(), "");
      if (name === "foundation") assets.foundationPad = parsed.scene;
      else assets[name] = parsed.scene;
    }
    const appliances = ["fridge", "range", "wall-oven", "dishwasher", "microwave", "sink", "hood", "bin"] as const;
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

const _pos = new THREE.Vector3();
const _cam = new THREE.Vector3();
const _focus = new THREE.Vector3();

function paintStreetTools(view: View, world: World): void {
  if (view.toolRevision === world.buildRevision) return;
  view.toolRevision = world.buildRevision;
  view.tools.clear();
  view.terrain.clear();
  const previous = view.scene.getObjectByName("hearth-household");
  if (previous) previous.removeFromParent();
  if (view.kit && world.building.walls.length > 0) {
    syncHouseholdView(view.scene, world.building, view.kit);
    const shell = view.scene.getObjectByName("hearth-household");
    if (shell) restFeet(shell, view.floorPads);
  }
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

export function updateView(view: View, world: World, dt: number): void {
  for (const agent of world.agents) {
    const rig = view.characters.get(agent.id);
    if (!rig) continue;
    updateCharacter(rig, agent, world, dt);
    for (const child of rig.wrapper.children) {
      if (child.type === "Sprite") child.visible = agent.role !== "player";
    }
  }

  const player = world.agents.find((agent) => agent.role === "player");
  const playerRig = player ? view.characters.get(player.id) : undefined;
  view.mark.visible = Boolean(playerRig);
  if (playerRig) {
    const head = playerRig.nodes.get("head");
    if (head) head.getWorldPosition(_pos);
    else _pos.set(playerRig.wrapper.position.x, playerRig.wrapper.position.y + 1.7, playerRig.wrapper.position.z);
    const bob = Math.sin(view.markSpin * 2.1) * 0.045;
    view.mark.position.set(_pos.x, _pos.y + 0.42 + bob, _pos.z);
    view.markSpin = spinActiveCrystal(view.mark, dt, view.markSpin);
  }
  paintStreetTools(view, world);

  for (const [id, chunk] of view.chunks) {
    chunk.visible = world.activeChunks.includes(id);
  }

  const house = player ? insideClosedHouse(player.x, player.z) : null;
  const shop = player && !house ? insideWorkplace(player.x, player.z) : null;
  const insideId = house?.id ?? shop?.id ?? null;
  view.camera.camera.getWorldPosition(_cam);

  const adopted = world.building.adoptedStructureId;
  if (adopted) {
    for (const wall of view.walls) {
      if (wall.userData.hearth_structure === adopted) wall.visible = false;
    }
    for (const roof of view.roofs) {
      if (roof.userData.hearth_structure === adopted) roof.visible = false;
    }
  }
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
      const story = child.userData.hearth_story as number | undefined;
      if (typeof story === "number" && story !== view.editStory && kind !== "roof") {
        child.visible = false;
        return;
      }
      if (kind === "roof") {
        child.visible = view.wallCut === "up";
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
    shell.traverse((child) => {
      if (child.userData.hearth_build === "wall" || child.userData.hearth_build === "roof") child.visible = true;
    });
  }

  for (const wall of view.walls) {
    if (adopted && wall.userData.hearth_structure === adopted) continue;
    wall.visible = true;
    if (!insideId || wall.userData.hearth_structure !== insideId || Number(wall.userData.hearth_exterior) !== 1) continue;
    const facing = FACING[String(wall.userData.hearth_facing)] ?? FACING.n;
    // The street wall of a workplace is the one between the station and the lane.
    if (shop && String(wall.userData.hearth_facing) === "s") {
      wall.visible = false;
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
    wall.visible = dot < 0.25;
  }
  for (const roof of view.roofs) {
    const structure = String(roof.userData.hearth_structure ?? "");
    if (adopted && structure === adopted) {
      roof.visible = false;
      continue;
    }
    roof.visible = !(insideId && structure === insideId);
  }
  for (const door of view.doors) {
    const structure = String(door.userData.hearth_structure ?? "");
    door.getWorldPosition(_pos);
    const open = world.agents.some((agent) => Math.hypot(agent.x - _pos.x, agent.z - _pos.z) < 2.3);
    const hidden = Boolean(insideId && structure === insideId && _cam.z < _pos.z);
    door.visible = !hidden;
    const target = open && door.visible ? -1.15 : 0;
    door.rotation.y += (target - door.rotation.y) * Math.min(1, dt * 7);
  }

  const minute = world.clock.minute;
  const sunDir = sunDirection(minute);
  const dark = darkness(minute);
  const anchorX = player?.x ?? 0;
  const anchorZ = player?.z ?? 4;
  const lift = Math.max(sunDir.y, -0.15);
  view.sun.target.position.set(anchorX, 0, anchorZ);
  view.sun.position.set(anchorX + sunDir.x * 48, lift * 48, anchorZ + sunDir.z * 48);
  view.sun.target.updateMatrixWorld();
  view.sun.intensity = sunDir.y > 0 ? 0.45 + sunDir.y * 0.85 : 0.04;
  view.sun.color.set(sunDir.y > 0.45 ? "#fff6ea" : "#ffb07a");
  view.fill.intensity = 0.08 + (1 - dark) * 0.1;
  const lampPower = 0.6 + dark * 11;
  for (const lamp of view.lamps) {
    lamp.intensity = lamp.userData.hearth_lamp === "bed" ? 8 : lamp.userData.hearth_lamp === "work" ? 2.8 : lampPower;
  }

  const zenith = view.sky.uniforms.uZenith.value as THREE.Color;
  const horizon = view.sky.uniforms.uHorizon.value as THREE.Color;
  if (dark > 0.75) {
    zenith.set("#10182c");
    horizon.set("#243044");
  } else if (sunDir.y < 0.15) {
    zenith.set("#5d7198");
    horizon.set("#e48962");
  } else {
    zenith.set("#79b7e6");
    horizon.set("#f2d7be").lerp(new THREE.Color("#d5e6f4"), Math.min(1, sunDir.y));
  }
  (view.sky.uniforms.uSun.value as THREE.Vector3).set(sunDir.x, sunDir.y, sunDir.z);
  const fog = view.scene.fog as THREE.Fog;
  fog.color.copy(horizon);

  if (player) {
    const rig = view.characters.get(player.id);
    const life = rig ? rig.wrapper.position.clone().add(new THREE.Vector3(0, 1.15, 0)) : new THREE.Vector3(player.x, 1.2, player.z);
    let focus = view.lookAt ? view.lookAt.clone() : life;
    if (!view.lookAt && view.editing && world.building.walls.length > 0) {
      let sx = 0;
      let sz = 0;
      for (const wall of world.building.walls) {
        sx += wall.a.x + wall.b.x;
        sz += wall.a.z + wall.b.z;
      }
      const count = world.building.walls.length * 2 || 1;
      const anchor = world.building.cityAnchor;
      const yaw = anchor.yaw;
      const lx = sx / count;
      const lz = sz / count;
      focus = new THREE.Vector3(
        anchor.x + lx * Math.cos(yaw) + lz * Math.sin(yaw),
        (world.building.foundation?.height ?? 0) + 1.2,
        anchor.z - lx * Math.sin(yaw) + lz * Math.cos(yaw),
      );
    }
    const blocked = view.editing ? [] : insideId ? view.solids.filter((obj) => obj.userData.hearth_structure !== insideId) : view.solids;
    updateCamera(view.camera, focus, dt, blocked);
  }
}

const PORTRAIT_LAYER = 1;
let portraitTarget: THREE.WebGLRenderTarget | null = null;
let portraitCamera: THREE.PerspectiveCamera | null = null;
let portraitPixels: Uint8Array | null = null;
const _head = new THREE.Vector3();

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
  const yaw = rig.wrapper.rotation.y + 0.32;
  _head.y += 0.085;
  camera.position.set(_head.x + Math.sin(yaw) * 1.02, _head.y + 0.04, _head.z + Math.cos(yaw) * 1.02);
  camera.lookAt(_head);

  const renderer = view.renderer;
  const shadows = renderer.shadowMap.autoUpdate;
  const clear = renderer.getClearAlpha();
  const background = view.scene.background;
  const fog = view.scene.fog;
  renderer.shadowMap.autoUpdate = false;
  view.scene.background = null;
  view.scene.fog = null;
  renderer.setClearAlpha(0);
  renderer.setRenderTarget(portraitTarget);
  renderer.clear();
  renderer.render(view.scene, camera);
  renderer.readRenderTargetPixels(portraitTarget, 0, 0, width, height, portraitPixels!);
  renderer.setRenderTarget(null);
  renderer.setClearAlpha(clear);
  renderer.shadowMap.autoUpdate = shadows;
  view.scene.background = background;
  view.scene.fog = fog;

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
  view.composer.setSize(width, height);
}
