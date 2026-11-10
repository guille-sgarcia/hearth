import * as THREE from 'three';

import { BUILDING_ASSET_FILES, loadBuildingAssets, type BuildingAssets } from './assets.ts';
import { nearestFurniture, slideInCity } from './index.ts';
import { sampleHousehold } from './sample.ts';
import { BuildingSession } from './session.ts';
import { syncHouseholdView } from './view.ts';

const session = new BuildingSession('cinder-reach', sampleHousehold());
const actorId = 'resident';

const scene = new THREE.Scene();
scene.name = 'cinder-reach';
scene.background = new THREE.Color('#9ec4de');
scene.fog = new THREE.Fog('#9ec4de', 48, 140);

const camera = new THREE.PerspectiveCamera(48, 1, 0.1, 400);
const renderer = new THREE.WebGLRenderer({ antialias: true, powerPreference: 'high-performance' });
renderer.outputColorSpace = THREE.SRGBColorSpace;
renderer.toneMapping = THREE.ACESFilmicToneMapping;
renderer.toneMappingExposure = 1.05;
renderer.shadowMap.enabled = true;
renderer.shadowMap.type = THREE.PCFSoftShadowMap;
document.body.prepend(renderer.domElement);

const sun = new THREE.DirectionalLight('#fff0dc', 3.15);
sun.castShadow = true;
sun.shadow.mapSize.set(2048, 2048);
sun.shadow.bias = -0.00015;
sun.shadow.normalBias = 0.04;
sun.shadow.camera.near = 1;
sun.shadow.camera.far = 80;
sun.shadow.camera.left = -24;
sun.shadow.camera.right = 24;
sun.shadow.camera.top = 24;
sun.shadow.camera.bottom = -24;
scene.add(sun);
scene.add(sun.target);
scene.add(new THREE.HemisphereLight('#d5e6ff', '#c4b29a', 1.15));

const grass = new THREE.Mesh(
  new THREE.PlaneGeometry(220, 220),
  new THREE.MeshStandardMaterial({ color: '#7ea35b', roughness: 0.96 }),
);
grass.rotation.x = -Math.PI / 2;
grass.position.y = -0.02;
grass.receiveShadow = true;
grass.name = 'city-grass';
scene.add(grass);

const street = new THREE.Mesh(
  new THREE.BoxGeometry(90, 0.08, 5.2),
  new THREE.MeshStandardMaterial({ color: '#5e646c', roughness: 0.88 }),
);
street.position.set(8, 0.02, -8.2);
street.receiveShadow = true;
street.name = 'cinder-lane';
scene.add(street);

const sidewalk = new THREE.Mesh(
  new THREE.BoxGeometry(28, 0.06, 2.5),
  new THREE.MeshStandardMaterial({ color: '#d9d3c8', roughness: 0.8 }),
);
sidewalk.position.set(0, 0.03, -4.55);
sidewalk.receiveShadow = true;
scene.add(sidewalk);

function tree(x: number, z: number) {
  const group = new THREE.Group();
  const trunk = new THREE.Mesh(
    new THREE.CylinderGeometry(0.12, 0.16, 0.9, 8),
    new THREE.MeshStandardMaterial({ color: '#6b4a32', roughness: 0.85 }),
  );
  trunk.position.y = 0.45;
  trunk.castShadow = true;
  const crown = new THREE.Mesh(
    new THREE.SphereGeometry(0.9, 18, 14),
    new THREE.MeshStandardMaterial({ color: '#2f6b45', roughness: 0.9 }),
  );
  crown.position.y = 1.45;
  crown.scale.y = 1.15;
  crown.castShadow = true;
  group.add(trunk, crown);
  group.position.set(x, 0, z);
  return group;
}

scene.add(tree(-8.2, 2.4));
scene.add(tree(8.4, 3.2));
scene.add(tree(-7.4, -6.2));

const lamp = new THREE.PointLight('#ffd8b0', 18, 18, 1.6);
lamp.position.set(0, 2.05, 0);
scene.add(lamp);

const walker = new THREE.Group();
walker.name = 'walker';
const coat = new THREE.Mesh(
  new THREE.CapsuleGeometry(0.22, 0.55, 6, 10),
  new THREE.MeshStandardMaterial({ color: '#355f7a', roughness: 0.75 }),
);
coat.position.y = 0.85;
coat.castShadow = true;
const head = new THREE.Mesh(
  new THREE.SphereGeometry(0.16, 16, 12),
  new THREE.MeshStandardMaterial({ color: '#e6b89c', roughness: 0.65 }),
);
head.position.y = 1.4;
head.castShadow = true;
walker.add(coat, head);
walker.position.set(0, 0, -4.3);
scene.add(walker);

const keys = new Set<string>();
const status = document.querySelector('#status');
const clock = new THREE.Clock();
let assets: BuildingAssets | undefined;
let note = 'Loading the Blender house on Cinder Lane.';

function say(text: string) {
  note = text;
}

function refresh() {
  if (!assets) return;
  syncHouseholdView(scene, session.model, assets);
  const food = session.model.storage.pantry?.items.map((item) => `${item.portions} ${item.name}`).join(', ') ?? 'empty';
  const asleep = session.model.beds.bed?.occupantId;
  if (status) {
    status.textContent = `${note} Pantry: ${food}. ${asleep ? `${asleep} is asleep.` : 'The bed is empty.'} WASD walks the lane.`;
  }
}

function useNearest() {
  const found = nearestFurniture(session.model, { x: walker.position.x, z: walker.position.z }, 1.8);
  if (!found) {
    say('Step closer to the bed or the pantry.');
    refresh();
    return;
  }
  if (found.kind === 'bed') {
    if (session.model.beds.bed?.occupantId === actorId) {
      session.wake('bed', actorId);
      say('The resident got up.');
    } else {
      const slept = session.sleep('bed', actorId, 30);
      say(slept.ok ? `Slept in place. Rest +${slept.value.energyRestored.toFixed(0)}.` : 'The bed is taken.');
    }
  } else {
    const stored = session.store('pantry', { id: 'loaf', name: 'Oat loaf', portions: 1 });
    if (stored.ok) say('Stored a loaf in the pantry.');
    else {
      const taken = session.take('pantry', 'loaf', 1);
      say(taken.ok ? 'Took a loaf from the pantry.' : 'The pantry cannot take that.');
    }
  }
  refresh();
}

document.querySelectorAll('button[data-act]').forEach((button) => {
  button.addEventListener('click', () => {
    const act = button.getAttribute('data-act');
    if (act === 'store') {
      const stored = session.store('pantry', { id: 'loaf', name: 'Oat loaf', portions: 1 });
      say(stored.ok ? 'Stored a loaf.' : 'The pantry is full.');
    } else if (act === 'take') {
      const taken = session.take('pantry', 'loaf', 1);
      say(taken.ok ? 'Took a loaf.' : 'No loaf to take.');
    } else if (act === 'sleep') {
      const slept = session.sleep('bed', actorId, 20);
      say(slept.ok ? `Asleep in the same room. Rest +${slept.value.energyRestored.toFixed(0)}.` : 'Already occupied.');
    } else if (act === 'wake') {
      const woke = session.wake('bed', actorId);
      say(woke.ok ? 'Awake.' : 'Nobody to wake.');
    } else if (act === 'yard') {
      if (session.model.walls.some((item) => item.id === 'extra-yard')) {
        session.removeWall('extra-yard');
        say('Removed the yard wall. Still Cinder Lane.');
      } else {
        const added = session.addWall({
          id: 'extra-yard',
          a: { x: 6.4, z: -2.2 },
          b: { x: 7.8, z: -0.4 },
          thickness: 0.16,
          height: 1,
        });
        say(added.ok ? 'Added a freeform yard wall in this city.' : 'That wall does not fit.');
      }
    } else if (act === 'use') {
      useNearest();
      return;
    }
    refresh();
  });
});

window.addEventListener('keydown', (event) => {
  keys.add(event.code);
  if (event.code === 'KeyE') useNearest();
  if (event.code.startsWith('Arrow') || event.code === 'Space') event.preventDefault();
});
window.addEventListener('keyup', (event) => keys.delete(event.code));

function resize() {
  const width = window.innerWidth;
  const height = window.innerHeight;
  camera.aspect = width / Math.max(1, height);
  camera.updateProjectionMatrix();
  renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 2));
  renderer.setSize(width, height, false);
}

window.addEventListener('resize', resize);
resize();

async function loadHousehold() {
  const buffers = Object.fromEntries(
    await Promise.all(
      Object.entries(BUILDING_ASSET_FILES).map(async ([key, file]) => {
        const response = await fetch(`/src/building/assets/${file}`);
        if (!response.ok) throw new Error(`Missing Blender asset ${file}`);
        return [key, await response.arrayBuffer()] as const;
      }),
    ),
  ) as Record<keyof typeof BUILDING_ASSET_FILES, ArrayBuffer>;
  assets = await loadBuildingAssets(buffers);
  note = 'Cinder Lane. Build tools edit this house. There is no lot to load.';
  refresh();
}

loadHousehold().catch((error: unknown) => {
  note = error instanceof Error ? error.message : 'Could not load the Blender household.';
  if (status) status.textContent = note;
});

const look = new THREE.Vector3(0.3, 0.2, 0.2);
camera.position.set(7.2, 14.8, -8.6);
camera.lookAt(look);

function frame() {
  const dt = Math.min(0.05, clock.getDelta());
  const forward = new THREE.Vector3();
  camera.getWorldDirection(forward);
  forward.y = 0;
  if (forward.lengthSq() > 0) forward.normalize();
  const right = new THREE.Vector3().crossVectors(forward, new THREE.Vector3(0, 1, 0));
  let mx = 0;
  let mz = 0;
  if (keys.has('KeyW') || keys.has('ArrowUp')) {
    mx += forward.x;
    mz += forward.z;
  }
  if (keys.has('KeyS') || keys.has('ArrowDown')) {
    mx -= forward.x;
    mz -= forward.z;
  }
  if (keys.has('KeyD') || keys.has('ArrowRight')) {
    mx += right.x;
    mz += right.z;
  }
  if (keys.has('KeyA') || keys.has('ArrowLeft')) {
    mx -= right.x;
    mz -= right.z;
  }
  const moving = Math.hypot(mx, mz) > 0;
  if (moving) {
    const scale = (2.3 * dt) / Math.hypot(mx, mz);
    const next = slideInCity(session.model, { x: walker.position.x, z: walker.position.z }, { x: mx * scale, z: mz * scale }, 0.22);
    walker.position.x = next.x;
    walker.position.z = next.z;
    walker.rotation.y = Math.atan2(mx, mz);
    camera.position.set(walker.position.x + 8.5, 7.2, walker.position.z + 9.5);
    camera.lookAt(walker.position.x, 1, walker.position.z);
  }
  sun.position.set(walker.position.x + 8, 16, walker.position.z - 14);
  sun.target.position.set(walker.position.x, 0, walker.position.z);
  renderer.render(scene, camera);
  requestAnimationFrame(frame);
}

renderer.render(scene, camera);
requestAnimationFrame(frame);
