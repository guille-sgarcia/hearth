import * as THREE from "three";
import type { BuildingAssets } from "../building/assets.ts";
import type { ShelfEntry } from "../building/catalog.ts";

const WIDTH = 256;
const HEIGHT = 176;

let renderer: THREE.WebGLRenderer | null = null;
let scene: THREE.Scene | null = null;
let camera: THREE.PerspectiveCamera | null = null;

function stage(): { renderer: THREE.WebGLRenderer; scene: THREE.Scene; camera: THREE.PerspectiveCamera } | null {
  if (renderer && scene && camera) return { renderer, scene, camera };
  try {
    renderer = new THREE.WebGLRenderer({ antialias: true, alpha: false, preserveDrawingBuffer: true });
  } catch {
    return null;
  }
  renderer.setSize(WIDTH, HEIGHT, false);
  renderer.outputColorSpace = THREE.SRGBColorSpace;
  renderer.toneMapping = THREE.ACESFilmicToneMapping;
  renderer.toneMappingExposure = 1.05;
  scene = new THREE.Scene();
  scene.background = new THREE.Color("#f4efe6");
  scene.add(new THREE.HemisphereLight("#fff4e4", "#c4a574", 0.9));
  const key = new THREE.DirectionalLight("#ffe2c2", 1.45);
  key.position.set(2.4, 4.2, 3.2);
  scene.add(key);
  const fill = new THREE.DirectionalLight("#f3c9a4", 0.38);
  fill.position.set(-3.2, 2.1, -1.4);
  scene.add(fill);
  camera = new THREE.PerspectiveCamera(26, WIDTH / HEIGHT, 0.02, 80);
  return { renderer, scene, camera };
}

function hideNamed(root: THREE.Object3D, parts: readonly string[]) {
  root.traverse((child) => {
    if (parts.some((part) => child.name.includes(part))) child.visible = false;
  });
}

function clapboard(wall: THREE.Object3D): THREE.Object3D {
  const piece = wall.clone(true);
  hideNamed(piece, [".stone", ".timber", ".brick"]);
  return piece;
}

function shingle(roof: THREE.Object3D): THREE.Object3D {
  const piece = roof.clone(true);
  hideNamed(piece, [".slate"]);
  return piece;
}

function materialNamed(root: THREE.Object3D, name: string): THREE.Material | undefined {
  let found: THREE.Material | undefined;
  root.traverse((child) => {
    const mesh = child as THREE.Mesh;
    if (found || !mesh.isMesh) return;
    const list = Array.isArray(mesh.material) ? mesh.material : [mesh.material];
    found = list.find((entry) => entry.name === name);
  });
  return found;
}

function paintSlope(root: THREE.Object3D, source: THREE.Material | undefined): THREE.Object3D {
  if (!source) return root;
  root.traverse((child) => {
    const mesh = child as THREE.Mesh;
    if (!mesh.isMesh || child.name.includes(".slate")) return;
    const list = Array.isArray(mesh.material) ? mesh.material : [mesh.material];
    const clones = list.map(() => source.clone());
    mesh.material = clones.length === 1 ? clones[0]! : clones;
  });
  return root;
}

function bareBed(bed: THREE.Object3D): THREE.Object3D {
  const piece = bed.clone(true);
  hideNamed(piece, ["Sleeper"]);
  return piece;
}

function bareStored(piece: THREE.Object3D): THREE.Object3D {
  const copy = piece.clone(true);
  hideNamed(copy, ["Food", "Sleeper"]);
  return copy;
}

function floorPatch(tile: THREE.Object3D): THREE.Object3D {
  const group = new THREE.Group();
  for (const x of [-0.25, 0.25]) {
    for (const z of [-0.25, 0.25]) {
      const piece = tile.clone(true);
      piece.position.set(x, 0, z);
      group.add(piece);
    }
  }
  return group;
}

function walled(assets: BuildingAssets, withRoof: boolean): THREE.Object3D {
  const group = new THREE.Group();
  const span = 1.7;
  const place = (x: number, z: number, yaw: number) => {
    const wall = clapboard(assets.wall);
    wall.scale.set(span, 0.72, 1);
    wall.position.set(x, 0, z);
    wall.rotation.y = yaw;
    group.add(wall);
  };
  place(-span / 2, -span / 2, 0);
  place(span / 2, -span / 2, -Math.PI / 2);
  place(span / 2, span / 2, Math.PI);
  place(-span / 2, span / 2, Math.PI / 2);
  for (const x of [-0.25, 0.25]) {
    for (const z of [-0.25, 0.25]) {
      const tile = assets.floor.clone(true);
      tile.position.set(x, 0.02, z);
      group.add(tile);
    }
  }
  if (withRoof) {
    const roof = shingle(assets.roof);
    roof.position.set(-span / 2, 1.55, 0);
    roof.scale.set(span, 0.7, 0.55);
    group.add(roof);
    const door = assets.door.clone(true);
    door.position.set(-0.35, 0, -span / 2);
    door.scale.set(0.7, 0.7, 1);
    group.add(door);
  }
  return group;
}

/** The mesh this card will place, in the finish the tool uses. */
export function cardMesh(assets: BuildingAssets, entry: ShelfEntry): THREE.Object3D | null {
  if (entry.id === "wall") return clapboard(assets.wall);
  if (entry.id === "floor-oak") return floorPatch(assets.floor);
  if (entry.id === "floor-tile") return floorPatch(assets.tile);
  if (entry.id === "floor-painted") return floorPatch(assets.painted);
  if (entry.id === "floor-brick") return floorPatch(assets.brickFloor);
  if (entry.id === "door") return assets.door.clone(true);
  if (entry.id === "window") return assets.window.clone(true);
  if (entry.id === "roof" || entry.id === "roof-shingle" || entry.id === "roof-gable") {
    const roof = shingle(assets.roof);
    roof.rotation.y = -0.65;
    return roof;
  }
  if (entry.id === "roof-shed") {
    const roof = shingle(assets.shed);
    roof.rotation.y = -0.65;
    return roof;
  }
  if (entry.id === "roof-hip") {
    const roof = shingle(assets.hip ?? assets.roof);
    roof.rotation.y = -0.65;
    return roof;
  }
  if (entry.id === "roof-tile") {
    const roof = paintSlope(shingle(assets.roof), materialNamed(assets.tile, "Tile"));
    roof.rotation.y = -0.65;
    return roof;
  }
  if (entry.id === "roof-flat") {
    const roof = shingle(assets.roof);
    roof.scale.y = 0.14;
    roof.rotation.y = -0.65;
    return roof;
  }
  if (entry.id === "roof-shingle-dark") {
    const roof = paintSlope(shingle(assets.roof), materialNamed(assets.roof, "ShingleDark"));
    roof.rotation.y = -0.65;
    return roof;
  }
  if (entry.id === "roof-slate") {
    const roof = assets.roof.clone(true);
    hideNamed(roof, [".shingle"]);
    roof.rotation.y = -0.65;
    return roof;
  }
  if (entry.id === "roof-grout") {
    const roof = paintSlope(shingle(assets.roof), materialNamed(assets.tile, "Grout"));
    roof.rotation.y = -0.65;
    return roof;
  }
  if (entry.id === "stairs") return assets.stair.clone(true);
  if (entry.id === "foundation") return assets.foundationPad ? assets.foundationPad.clone(true) : null;
  if (entry.id === "path") return assets.path ? assets.path.clone(true) : null;
  if (entry.id === "rail") return assets.rail ? assets.rail.clone(true) : null;
  if (entry.id === "picket") return assets.picketFence ? assets.picketFence.clone(true) : null;
  if (entry.id === "wood-fence") return assets.woodFence ? assets.woodFence.clone(true) : null;
  if (entry.id === "hedge") return assets.hedge ? assets.hedge.clone(true) : null;
  if (entry.id === "plant") return assets.plant ? assets.plant.clone(true) : null;
  if (entry.id === "copy") return walled(assets, false);
  if (entry.id === "address") return walled(assets, true);
  if (entry.kind === "prop") {
    const prop = entry.catalog ? assets.props?.[entry.catalog] : undefined;
    return prop ? prop.clone(true) : null;
  }
  if (entry.kind === "bed" || entry.catalog === "bed") return bareBed(assets.bed);
  if (entry.catalog === "larder") return bareStored(assets.larder ?? assets.pantry);
  if (entry.kind === "food_storage") return bareStored(assets.pantry);
  if (entry.kind === "cupboard" || entry.catalog === "cupboard") return (assets.cupboard ?? assets.pantry).clone(true);
  if (entry.kind === "seat") return assets.seat.clone(true);
  if (entry.kind === "sofa" || entry.catalog === "sofa") return (assets.sofa ?? assets.seat).clone(true);
  if (entry.kind === "bench" || entry.catalog === "bench") return (assets.bench ?? assets.seat).clone(true);
  if (entry.kind === "desk" || entry.catalog === "desk") return (assets.desk ?? assets.table).clone(true);
  if (entry.kind === "counter" || entry.catalog === "counter") return (assets.counter ?? assets.table).clone(true);
  if (entry.kind === "table") return assets.table.clone(true);
  return null;
}

/** One warm three-quarter render. The same camera and lights for every card. */
export function renderCard(subject: THREE.Object3D): HTMLCanvasElement | null {
  const rig = stage();
  if (!rig) return null;
  const { renderer: draw, scene: world, camera: lens } = rig;
  const held = world.children.filter((child) => !(child instanceof THREE.Light));
  for (const child of held) world.remove(child);
  const piece = subject.clone(true);
  world.add(piece);
  piece.updateMatrixWorld(true);
  const box = new THREE.Box3().setFromObject(piece);
  if (box.isEmpty()) {
    world.remove(piece);
    return null;
  }
  const center = box.getCenter(new THREE.Vector3());
  const size = box.getSize(new THREE.Vector3());
  piece.position.sub(center);
  const radius = Math.max(size.x, size.y, size.z) * 0.62;
  const direction = new THREE.Vector3(0.82, 0.58, 1.02).normalize();
  const distance = (radius / Math.sin(THREE.MathUtils.degToRad(13))) * 0.92;
  lens.position.copy(direction.multiplyScalar(Math.max(distance, 0.4)));
  lens.near = Math.max(0.01, distance * 0.02);
  lens.far = distance * 8;
  lens.lookAt(0, size.y * 0.02, 0);
  lens.updateProjectionMatrix();
  draw.render(world, lens);
  world.remove(piece);
  const shot = document.createElement("canvas");
  shot.width = WIDTH;
  shot.height = HEIGHT;
  shot.getContext("2d")?.drawImage(draw.domElement, 0, 0);
  return shot;
}
