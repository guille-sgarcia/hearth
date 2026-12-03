import * as THREE from "three";
import { GLTFLoader } from "three/addons/loaders/GLTFLoader.js";
import { RoomEnvironment } from "three/addons/environments/RoomEnvironment.js";
import { EffectComposer } from "three/addons/postprocessing/EffectComposer.js";
import { RenderPass } from "three/addons/postprocessing/RenderPass.js";
import { UnrealBloomPass } from "three/addons/postprocessing/UnrealBloomPass.js";
import { OutputPass } from "three/addons/postprocessing/OutputPass.js";
import { localToCity } from "../building/geom.ts";
import type { World } from "../sim/types";
import { insideClosedHouse } from "../sim/layout";
import { insideWorkplace } from "../sim/workplaces";
import { darkness, sunDirection } from "../sim/time";
import { bindCharacter, unbindCharacter, updateCharacter, type Rig } from "./character";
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
  mark: THREE.Group;
  markSpin: number;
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

  return { renderer, composer, scene, camera, characters, sun, fill, lamps, sky, solids, walls, roofs, doors, chunks, tools, toolRevision: -1, mark, markSpin: 0 };
}

const _pos = new THREE.Vector3();
const _cam = new THREE.Vector3();

function paintStreetTools(view: View, world: World): void {
  if (view.toolRevision === world.buildRevision) return;
  view.toolRevision = world.buildRevision;
  view.tools.clear();
  const model = world.building;
  if (model.walls.length === 0) return;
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

export function updateView(view: View, world: World, dt: number): void {
  for (const agent of world.agents) {
    const rig = view.characters.get(agent.id);
    if (!rig) continue;
    updateCharacter(rig, agent, world, dt);
    for (const child of rig.wrapper.children) {
      // (No tag until the person is built: a tag over nobody read as a ghost.)
      if (child.type === "Sprite") child.visible = agent.role !== "player" && rig.figure !== null;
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

  for (const wall of view.walls) {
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
    const focus = rig ? rig.wrapper.position.clone().add(new THREE.Vector3(0, 1.15, 0)) : new THREE.Vector3(player.x, 1.2, player.z);
    const blocked = insideId ? view.solids.filter((obj) => obj.userData.hearth_structure !== insideId) : view.solids;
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
