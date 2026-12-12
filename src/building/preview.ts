import * as THREE from 'three';

import { BUILDING_ASSET_FILES, KIT_RETURN, KIT_ROOF, KIT_STAIR, KIT_WALL, loadBuildingAssets, type BuildingAssets } from './assets.ts';
import { cycleFinish, furnitureAt, hitWall, nextExterior, openingAt, rayOnFloor, ridgeDistance, roofAt, roomAt, snap, stairAt, type Ray } from './edit.ts';
import { nearestFurniture, pointBlockedInCity, slideInCity } from './index.ts';
import type { BuildTool, FloorFinish, FurnitureKind, Opening, RoofCovering, RoofSpan, StairRun, Vec2 } from './model.ts';
import { brickHouse, sampleHousehold, stoneNeighbor, timberHouse } from './sample.ts';
import { roomFinish } from './rooms.ts';
import { BuildingSession } from './session.ts';
import { syncHouseholdView } from './view.ts';

const session = new BuildingSession('cinder-reach', sampleHousehold());
const neighborHouse = stoneNeighbor();
const timberLane = timberHouse();
const brickLane = brickHouse();
const actorId = 'resident';

const scene = new THREE.Scene();
scene.name = 'cinder-reach';
scene.background = new THREE.Color('#9ec4de');
scene.fog = new THREE.Fog('#9ec4de', 48, 140);

const camera = new THREE.PerspectiveCamera(56, 1, 0.1, 400);
const renderer = new THREE.WebGLRenderer({ antialias: true, powerPreference: 'high-performance' });
renderer.outputColorSpace = THREE.SRGBColorSpace;
renderer.toneMapping = THREE.ACESFilmicToneMapping;
renderer.toneMappingExposure = 0.8;
renderer.shadowMap.enabled = true;
renderer.shadowMap.type = THREE.PCFSoftShadowMap;
document.body.prepend(renderer.domElement);

const sun = new THREE.DirectionalLight('#ffe2c2', 1.2);
sun.castShadow = true;
sun.shadow.mapSize.set(2048, 2048);
sun.shadow.bias = -0.00015;
sun.shadow.normalBias = 0.04;
sun.shadow.camera.near = 1;
sun.shadow.camera.far = 120;
sun.shadow.camera.left = -40;
sun.shadow.camera.right = 40;
sun.shadow.camera.top = 40;
sun.shadow.camera.bottom = -40;
scene.add(sun);
scene.add(sun.target);
scene.add(new THREE.HemisphereLight('#c5d4ea', '#e4c8a4', 0.32));
const fill = new THREE.DirectionalLight('#9eb4d4', 0.2);
fill.position.set(-10, 7, 12);
scene.add(fill);
const bounce = new THREE.DirectionalLight('#f2c9a2', 0.12);
bounce.position.set(2, 1.4, -12);
scene.add(bounce);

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

const lamp = new THREE.PointLight('#ffd8b0', 2.4, 8, 1.6);
lamp.position.set(0, 2.05, 0);
scene.add(lamp);
const readingLamp = new THREE.PointLight('#ffc98a', 1.6, 4, 2);
readingLamp.position.set(1.15, 1.45, 1.65);
scene.add(readingLamp);

const walker = new THREE.Group();
walker.name = 'walker';
walker.position.set(1.35, 0, -5.7);
scene.add(walker);

const keys = new Set<string>();
const status = document.querySelector('#status');
const clock = new THREE.Clock();
let assets: BuildingAssets | undefined;
let note = 'Loading the Blender house on Cinder Lane.';

function say(text: string) {
  note = text;
}

const hints: Record<BuildTool, string> = {
  walk: 'Walk the lane. The house stays in this city.',
  wall: 'Click the start of a wall, then the end. Any angle, on a 0.25 m grid.',
  room: 'Click two corners. That stamps four walls and closes a room.',
  roof: 'Click two points for a roof. Click a roof to change it. R cycles gable shingle, gable slate, and a shed.',
  exterior: 'Click a wall to cycle clapboard, stone, timber, and brick.',
  floor: 'Click a room to change its floor. Oak, tile, painted boards, then brick.',
  door: 'Click a wall to set a door. Click a door to switch glazed and plank. R chooses the next door.',
  window: 'Click a wall to set a window. Click a window to switch sash and casement. R chooses the next window.',
  stairs: 'Click a floor to set a stair. Click a stair to switch straight and return. R chooses the next stair.',
  bed: 'Click a floor to set a bed. R turns it.',
  seat: 'Click a floor to set a chair. R turns it.',
  table: 'Click a floor to set a table. R turns it.',
  pantry: 'Click a floor to set a pantry. R turns it.',
  erase: 'Click a wall, door, window, stair, furniture, or a roof ridge.',
  desk: 'Click a floor to set a desk.',
  counter: 'Click a floor to set a counter. One that meets another joins along the edge.',
  bench: 'Click a floor to set a bench.',
  cupboard: 'Click a floor to set a cupboard.',
  sofa: 'Click a floor to set a lounge.',
  prop: 'Click a floor to set a prop from the shelf.',
  foundation: 'Lift the house onto a foundation. The lane stays the shared street.',
  path: 'Click two points for a yard path.',
  rail: 'Click two points for a low rail.',
  picket: 'Click two points for a picket fence. The posts go into the ground.',
  'wood-fence': 'Click two points for a low wood fence. The posts go into the ground.',
  hedge: 'Click two points for a trimmed hedge.',
  plant: 'Plant the yard.',
  terrain: 'Shape the shared ground. A steep face changes the route.',
  address: 'Claim empty lane ground. It becomes an address other households can walk to.',
  copy: 'Click a finished room to copy it beside itself.',
  interior: 'Click a wall to change the inside finish.',
  cloth: 'Click a piece to change its wood or cloth.',
};

let covering: RoofCovering = 'shingle';
let roofForm: RoofSpan['form'] = 'gable';
let doorStyle: Opening['style'] = 'glazed';
let windowStyle: Opening['style'] = 'sash';
let stairForm: StairRun['form'] = 'straight';

let serial = 1;
let yaw = 0;
let draft: Vec2 | undefined;
const raycaster = new THREE.Raycaster();

function nextId(prefix: string) {
  serial += 1;
  return `${prefix}-${serial}`;
}

function markTool(tool: BuildTool) {
  document.querySelectorAll('button[data-tool]').forEach((button) => {
    button.classList.toggle('active', button.getAttribute('data-tool') === tool);
  });
}

function localRay(event: PointerEvent): Ray | undefined {
  const group = scene.getObjectByName('hearth-household');
  const rect = renderer.domElement.getBoundingClientRect();
  if (!group || rect.width < 1 || rect.height < 1) return undefined;
  const ndc = new THREE.Vector2(
    ((event.clientX - rect.left) / rect.width) * 2 - 1,
    -((event.clientY - rect.top) / rect.height) * 2 + 1,
  );
  raycaster.setFromCamera(ndc, camera);
  group.updateWorldMatrix(true, false);
  const inverse = new THREE.Matrix4().copy(group.matrixWorld).invert();
  const origin = raycaster.ray.origin.clone().applyMatrix4(inverse);
  const direction = raycaster.ray.direction.clone().transformDirection(inverse);
  return {
    origin: { x: origin.x, y: origin.y, z: origin.z },
    direction: { x: direction.x, y: direction.y, z: direction.z },
  };
}

function clearGhost() {
  scene.getObjectByName('hearth-household')?.getObjectByName('ghost')?.removeFromParent();
}

function fadeGhost(object: THREE.Object3D) {
  object.name = 'ghost';
  object.traverse((child) => {
    const mesh = child as THREE.Mesh;
    if (!mesh.isMesh) return;
    const source = Array.isArray(mesh.material) ? mesh.material : [mesh.material];
    const faded = source.map((material) => {
      const copy = material.clone();
      copy.transparent = true;
      copy.opacity = 0.42;
      copy.depthWrite = false;
      return copy;
    });
    mesh.material = faded.length === 1 ? faded[0]! : faded;
  });
}

function showRoofGhost(start: Vec2, end: Vec2) {
  clearGhost();
  if (!assets) return;
  const group = scene.getObjectByName('hearth-household');
  if (!group) return;
  const dx = end.x - start.x;
  const dz = end.z - start.z;
  const length = Math.hypot(dx, dz);
  if (length < 0.4) return;
  const piece = assets.roof.clone(true);
  piece.position.set(start.x, 2.4, start.z);
  piece.rotation.y = Math.atan2(-dz, dx);
  piece.scale.set(length / KIT_ROOF.length, 1.5 / KIT_ROOF.rise, 6 / KIT_ROOF.depth);
  fadeGhost(piece);
  group.add(piece);
}

function showWallGhost(start: Vec2, end: Vec2) {
  clearGhost();
  if (!assets) return;
  const group = scene.getObjectByName('hearth-household');
  if (!group) return;
  const dx = end.x - start.x;
  const dz = end.z - start.z;
  const length = Math.hypot(dx, dz);
  if (length < 0.2) return;
  const piece = assets.wall.clone(true);
  piece.position.set(start.x, 0, start.z);
  piece.rotation.y = Math.atan2(-dz, dx);
  piece.scale.set(length / KIT_WALL.length, 1, 1);
  fadeGhost(piece);
  group.add(piece);
}

function showPieceGhost(point: Vec2, kind: 'stair' | FurnitureKind) {
  clearGhost();
  if (!assets) return;
  const group = scene.getObjectByName('hearth-household');
  if (!group) return;
  const template =
    kind === 'stair'
      ? stairForm === 'return'
        ? assets.returnStair
        : assets.stair
      : kind === 'bed'
        ? assets.bed
        : kind === 'food_storage'
          ? assets.pantry
          : kind === 'seat'
            ? assets.seat
            : assets.table;
  const piece = template.clone(true);
  piece.position.set(point.x, 0, point.z);
  piece.rotation.y = yaw;
  if (kind === 'stair') piece.scale.set(1, 1, 1);
  fadeGhost(piece);
  group.add(piece);
}

function refresh() {
  if (!assets) return;
  syncHouseholdView(scene, session.model, assets);
  syncHouseholdView(scene, neighborHouse, assets, { groupName: 'hearth-neighbor', house: assets.stoneHouse });
  syncHouseholdView(scene, timberLane, assets, { groupName: 'hearth-timber', house: assets.timberHouse });
  syncHouseholdView(scene, brickLane, assets, { groupName: 'hearth-brick', house: assets.brickHouse });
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
    if (session.model.beds[found.id]?.occupantId === actorId) {
      session.wake(found.id, actorId);
      say('The resident got up.');
    } else {
      const slept = session.sleep(found.id, actorId, 30);
      say(slept.ok ? `Slept in place. Rest +${slept.value.energyRestored.toFixed(0)}.` : 'The bed is taken.');
    }
  } else if (found.kind === 'food_storage') {
    const stored = session.store(found.id, { id: 'loaf', name: 'Oat loaf', portions: 1 });
    if (stored.ok) say('Stored a loaf in the pantry.');
    else {
      const taken = session.take(found.id, 'loaf', 1);
      say(taken.ok ? 'Took a loaf from the pantry.' : 'The pantry cannot take that.');
    }
  } else if (found.kind === 'seat') {
    say('A chair. Turn it with R while the seat tool is on, or erase it and place another.');
  } else {
    say('A table. Use the floor tool on this room to change the boards under it.');
  }
  refresh();
}

function placeResult(ok: boolean, issues: { message: string }[] | undefined, success: string) {
  say(ok ? success : (issues?.[0]?.message ?? 'That does not fit.'));
  refresh();
}

function furnish(kind: FurnitureKind, point: Vec2) {
  const footprint =
    kind === 'bed'
      ? { width: 2, depth: 1.2 }
      : kind === 'food_storage'
        ? { width: 0.8, depth: 0.6 }
        : kind === 'table'
          ? { width: 1.1, depth: 0.7 }
          : { width: 0.48, depth: 0.48 };
  const added = session.addFurniture({
    id: nextId(kind),
    kind,
    position: point,
    rotation: yaw,
    footprint,
  });
  placeResult(added.ok, added.ok ? undefined : added.issues, `Placed a ${kind === 'food_storage' ? 'pantry' : kind}.`);
}

renderer.domElement.addEventListener('pointermove', (event) => {
  if (!assets) return;
  const ray = localRay(event);
  const floor = ray ? rayOnFloor(ray) : undefined;
  if (!floor) return;
  const point = snap(floor);
  if ((session.tool === 'wall' || session.tool === 'room') && draft) showWallGhost(draft, point);
  else if (session.tool === 'roof' && draft) showRoofGhost(draft, point);
  else if (session.tool === 'stairs') showPieceGhost(point, 'stair');
  else if (session.tool === 'bed' || session.tool === 'seat' || session.tool === 'table') showPieceGhost(point, session.tool);
  else if (session.tool === 'pantry') showPieceGhost(point, 'food_storage');
});

renderer.domElement.addEventListener('pointerdown', (event) => {
  if (!assets || event.button !== 0) return;
  const tool = session.tool;
  if (tool === 'walk') return;
  const ray = localRay(event);
  if (!ray) return;
  const floor = rayOnFloor(ray);
  const point = floor ? snap(floor) : undefined;

  if (tool === 'wall' && point) {
    if (!draft) {
      draft = point;
      say('Click the other end.');
      return;
    }
    const added = session.addWall({
      id: nextId('wall'),
      a: draft,
      b: point,
      thickness: 0.22,
      height: 2.4,
    });
    draft = undefined;
    clearGhost();
    placeResult(added.ok, added.ok ? undefined : added.issues, 'Drew a wall in this city.');
    return;
  }

  if (tool === 'room' && point) {
    if (!draft) {
      draft = point;
      say('Click the opposite corner.');
      return;
    }
    const added = session.addRoom(nextId('room'), draft, point);
    draft = undefined;
    clearGhost();
    placeResult(added.ok, added.ok ? undefined : added.issues, 'Closed a room on this street.');
    return;
  }

  if (tool === 'roof' && point && floor) {
    const existing = draft ? undefined : roofAt(session.model, floor);
    if (existing) {
      if (existing.form === 'shed') {
        const formed = session.setRoofForm(existing.id, 'gable');
        const changed = formed.ok ? session.setRoofCovering(existing.id, 'shingle') : formed;
        placeResult(changed.ok, changed.ok ? undefined : changed.issues, 'That roof is a gable in shingle.');
        return;
      }
      const nextCovering: RoofCovering = existing.covering === 'slate' ? 'shingle' : 'slate';
      const changed = session.setRoofCovering(existing.id, nextCovering);
      placeResult(changed.ok, changed.ok ? undefined : changed.issues, `That roof is now ${nextCovering}.`);
      return;
    }
    if (!draft) {
      draft = point;
      say(`Click the other end. This one will be ${covering}.`);
      return;
    }
    const added = session.addRoof({
      id: nextId('roof'),
      a: draft,
      b: point,
      depth: 6,
      rise: 1.5,
      eave: 2.4,
      covering,
      form: roofForm,
    });
    draft = undefined;
    clearGhost();
    placeResult(added.ok, added.ok ? undefined : added.issues, `Set a ${roofForm ?? 'gable'} ${covering} roof.`);
    return;
  }

  if (tool === 'exterior') {
    const hit = hitWall(session.model, ray);
    if (!hit) {
      say('Click a wall.');
      refresh();
      return;
    }
    const wall = session.model.walls.find((item) => item.id === hit.wallId);
    const nextSkin = nextExterior(wall?.exterior);
    const changed = session.setExterior(hit.wallId, nextSkin);
    placeResult(changed.ok, changed.ok ? undefined : changed.issues, `That wall is now ${nextSkin}.`);
    return;
  }

  if ((tool === 'door' || tool === 'window')) {
    const hit = hitWall(session.model, ray);
    const wall = hit ? session.model.walls.find((item) => item.id === hit.wallId) : undefined;
    if (!hit || !wall) {
      say('Click a wall.');
      refresh();
      return;
    }
    const existing = openingAt(session.model, wall.id, hit.along);
    if (tool === 'door' && existing?.kind === 'door') {
      const nextStyle: Opening['style'] = existing.style === 'plank' ? 'glazed' : 'plank';
      const changed = session.setOpeningStyle(existing.id, nextStyle);
      placeResult(changed.ok, changed.ok ? undefined : changed.issues, `That door is now ${nextStyle}.`);
      return;
    }
    if (tool === 'window' && existing?.kind === 'window') {
      const nextStyle: Opening['style'] = existing.style === 'casement' ? 'sash' : 'casement';
      const changed = session.setOpeningStyle(existing.id, nextStyle);
      placeResult(changed.ok, changed.ok ? undefined : changed.issues, `That window is now ${nextStyle}.`);
      return;
    }
    if (tool === 'door') {
      const width = 0.9;
      const added = session.addOpening({
        id: nextId('door'),
        wallId: wall.id,
        kind: 'door',
        along: Math.max(0.08, hit.along - width / 2),
        width,
        height: 2.05,
        sill: 0,
        style: doorStyle,
      });
      placeResult(added.ok, added.ok ? undefined : added.issues, `Set a ${doorStyle} door.`);
      return;
    }
    const width = 1.1;
    const height = 1.05;
    const sill = Math.max(0.7, Math.min(hit.y - height / 2, wall.height - height - 0.12));
    const added = session.addOpening({
      id: nextId('window'),
      wallId: wall.id,
      kind: 'window',
      along: Math.max(0.08, hit.along - width / 2),
      width,
      height,
      sill,
      style: windowStyle,
    });
    placeResult(added.ok, added.ok ? undefined : added.issues, `Set a ${windowStyle} window.`);
    return;
  }

  if (tool === 'floor' && floor) {
    const room = roomAt(session.model, floor);
    if (!room) {
      say('Click inside a room.');
      refresh();
      return;
    }
    const finish: FloorFinish = cycleFinish(roomFinish(session.model, room));
    const changed = session.setFloor(room.id, finish);
    placeResult(changed.ok, changed.ok ? undefined : changed.issues, `This room is now ${finish}.`);
    return;
  }

  if (tool === 'stairs' && point) {
    const existing = stairAt(session.model, point);
    if (existing) {
      const nextForm: StairRun['form'] = existing.form === 'return' ? 'straight' : 'return';
      const changed = session.setStairForm(existing.id, nextForm);
      placeResult(changed.ok, changed.ok ? undefined : changed.issues, changed.ok ? `That stair is now a ${nextForm} run.` : 'That stair does not fit as a return.');
      return;
    }
    const returning = stairForm === 'return';
    const added = session.addStair({
      id: nextId('stair'),
      position: point,
      rotation: yaw,
      width: returning ? KIT_RETURN.width : KIT_STAIR.width,
      run: returning ? KIT_RETURN.run : KIT_STAIR.run,
      rise: returning ? KIT_RETURN.rise : KIT_STAIR.rise,
      steps: 8,
      form: returning ? 'return' : 'straight',
    });
    placeResult(added.ok, added.ok ? undefined : added.issues, returning ? 'Set a return stair.' : 'Set a stair.');
    return;
  }

  if ((tool === 'bed' || tool === 'seat' || tool === 'table' || tool === 'pantry') && point) {
    furnish(tool === 'pantry' ? 'food_storage' : tool, point);
    return;
  }

  if (tool === 'erase') {
    const hit = hitWall(session.model, ray);
    if (hit) {
      const opening = openingAt(session.model, hit.wallId, hit.along);
      if (opening) {
        const removed = session.removeOpening(opening.id);
        placeResult(removed.ok, removed.ok ? undefined : removed.issues, `Removed ${opening.kind}.`);
        return;
      }
      const removed = session.removeWall(hit.wallId);
      placeResult(removed.ok, removed.ok ? undefined : removed.issues, 'Removed that wall.');
      return;
    }
    if (floor) {
      const piece = furnitureAt(session.model, floor);
      if (piece) {
        const removed = session.removeFurniture(piece.id);
        placeResult(removed.ok, removed.ok ? undefined : removed.issues, 'Removed that piece.');
        return;
      }
      const stair = stairAt(session.model, floor);
      if (stair) {
        const removed = session.removeStair(stair.id);
        placeResult(removed.ok, removed.ok ? undefined : removed.issues, 'Removed that stair.');
        return;
      }
      const roof = roofAt(session.model, floor);
      if (roof && ridgeDistance(roof, floor) < 0.55) {
        const removed = session.removeRoof(roof.id);
        placeResult(removed.ok, removed.ok ? undefined : removed.issues, 'Removed that roof.');
        return;
      }
    }
    say('Nothing there to erase.');
    refresh();
  }
});

document.querySelectorAll('button[data-tool]').forEach((button) => {
  button.addEventListener('click', () => {
    const tool = button.getAttribute('data-tool') as BuildTool;
    session.setTool(tool);
    draft = undefined;
    clearGhost();
    markTool(tool);
    say(hints[tool]);
    refresh();
  });
});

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
  if (event.code === 'KeyR' && session.tool === 'roof') {
    if (roofForm === 'shed') {
      roofForm = 'gable';
      covering = 'shingle';
    } else if (covering === 'shingle') {
      covering = 'slate';
    } else {
      roofForm = 'shed';
      covering = 'shingle';
    }
    say(`Next roof is a ${roofForm} in ${covering}.`);
    event.preventDefault();
  } else if (event.code === 'KeyR' && session.tool === 'door') {
    doorStyle = doorStyle === 'plank' ? 'glazed' : 'plank';
    say(`Next door is ${doorStyle}.`);
    event.preventDefault();
  } else if (event.code === 'KeyR' && session.tool === 'window') {
    windowStyle = windowStyle === 'casement' ? 'sash' : 'casement';
    say(`Next window is ${windowStyle}.`);
    event.preventDefault();
  } else if (event.code === 'KeyR' && session.tool === 'stairs') {
    stairForm = stairForm === 'return' ? 'straight' : 'return';
    say(`Next stair is a ${stairForm} run.`);
    event.preventDefault();
  } else if (event.code === 'KeyR' && session.tool !== 'walk') {
    yaw += Math.PI / 12;
    say(`Turned to ${Math.round((yaw * 180) / Math.PI) % 360} degrees.`);
    event.preventDefault();
  }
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
  const resident = assets.person.clone(true);
  resident.name = 'resident';
  walker.add(resident);
  note = 'Cinder Lane. Draw on the house. There is no lot to load.';
  refresh();
}

loadHousehold().catch((error: unknown) => {
  note = error instanceof Error ? error.message : 'Could not load the Blender household.';
  if (status) status.textContent = note;
});

camera.fov = 62;
const look = new THREE.Vector3(0.35, 2.45, 1.85);
camera.position.set(0.15, 3.85, -0.55);
camera.lookAt(look);
camera.updateProjectionMatrix();

function revealInterior() {
  const group = scene.getObjectByName('hearth-household');
  if (!group) return;
  const local = group.worldToLocal(camera.position.clone());
  const close = local.y > 0.4 && local.y < 5.2 && local.x > -5.5 && local.x < 6.8 && local.z > -6 && local.z < 3.8;
  const hideFront = close && local.z < -2.35;
  const show = (name: string, visible: boolean) => {
    const object = group.getObjectByName(name);
    if (object) object.visible = visible;
  };
  show('Wall.south', !hideFront);
  show('Door.front-door', !hideFront);
  show('Window.front-window', !hideFront);
  group.traverse((child) => {
    if (child.name === 'Porch.front' || child.name.startsWith('Porch.front.')) child.visible = !hideFront;
  });
  show('Wall.partition', !close);
  show('Door.hall-door', !close);
  for (const roof of session.model.roofs) {
    const hidden = close && (roof.id === 'main' || roof.id === 'bay');
    show(`Roof.${roof.id}`, !hidden);
    const shingle = group.getObjectByName(`Roof.${roof.id}.shingle`);
    const slate = group.getObjectByName(`Roof.${roof.id}.slate`);
    if (shingle) shingle.visible = !hidden && roof.covering !== 'slate';
    if (slate) slate.visible = !hidden && roof.covering === 'slate';
  }
  const south = session.model.walls.find((wall) => wall.id === 'south');
  const skin = south?.exterior ?? 'clapboard';
  const showSkin = (suffix: string, active: boolean) => {
    const object = group.getObjectByName(`Wall.south.${suffix}`);
    if (object) object.visible = !hideFront && active;
  };
  showSkin('clapboard', skin === 'clapboard');
  showSkin('stone', skin === 'stone');
  showSkin('timber', skin === 'timber');
  showSkin('brick', skin === 'brick');
}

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
    const from = { x: walker.position.x, z: walker.position.z };
    let next = slideInCity(session.model, from, { x: mx * scale, z: mz * scale }, 0.22);
    if (pointBlockedInCity(neighborHouse, next, 0.22) || pointBlockedInCity(timberLane, next, 0.22) || pointBlockedInCity(brickLane, next, 0.22)) {
      next = from;
    }
    walker.position.x = next.x;
    walker.position.z = next.z;
    walker.rotation.y = Math.atan2(mx, mz);
    camera.position.set(walker.position.x + 8.5, 7.2, walker.position.z + 9.5);
    camera.lookAt(walker.position.x, 1, walker.position.z);
  }
  sun.position.set(walker.position.x + 8, 16, walker.position.z - 14);
  sun.target.position.set(walker.position.x, 0, walker.position.z);
  revealInterior();
  renderer.render(scene, camera);
  requestAnimationFrame(frame);
}

renderer.render(scene, camera);
requestAnimationFrame(frame);
