// Earlier TypeScript and Three.js view. Open godot/project.godot to play.
import * as THREE from "three";
import "./style.css";
import { createWorld } from "./sim/world";
import { readSave, writeSave } from "./sim/app-save";
import { applyTick } from "./sim/live-tick";
import { startSimThread, type SimThread } from "./sim/sim-thread";
import { deserializeWorld, serializeWorld } from "./sim/save";
import { createView, renderPortrait, resizeView, setUseOutline, syncCharacters, updateView } from "./view/neighborhood";
import { attachGraphics } from "./view/graphics";
import { attachBuildMode } from "./view/build-mode";
import { discoveredProps } from "./view/prop-files";
import { createActionMenu } from "./hud/action-menu";
import { createHud } from "./hud/hud";
import { ashSlabTop } from "./building/ash-loft.ts";
import { FINISHED_FLOOR } from "./building/stories.ts";
import { dropQueued, offerSocial, performDuty, queueUse, queueWalk, stopAction, takeStairs } from "./sim/actions";
import { settleLay } from "./sim/duties";
import { offersFor } from "./sim/object-actions";
import { PERSON_TARGET } from "./sim/social/offers";
import { menuPiece, outlineTargets, pickFloor, pickStair, pickUseMesh, STAIR_TARGET } from "./view/pick-object";
import { pickPerson } from "./view/pick-person";
import { DEFAULT_TIMESCALE, PACE_SCALE } from "./sim/time";
import { weatherAt } from "./sim/weather";
import { loadHumanAsset } from "./view/figure/human";
import { createCreatorMode } from "./creator/mode";
import { changeInto } from "./sim/dress";
import { setTenure, switchHousehold } from "./sim/housing";
import { frameStage, holdStage, stageAct, stagedPiece } from "./stage-frame";

/** The sim worker, once the world has been staged. Null while booting. */
const play: { sim: SimThread | null } = { sim: null };

declare global {
  interface Window {
    __hearth?: {
      fps: number;
      ready: boolean;
      mode?: "live" | "create";
      project?: (x: number, y: number, z: number) => { x: number; y: number } | null;
      play?: {
        x: number;
        z: number;
        verb: string | null;
        stage: string | null;
        queue: string[];
        bed: string | null;
        minute: number;
        scale: number;
      };
    };
  }
}

const appQuery = document.querySelector("#app");
if (!(appQuery instanceof HTMLElement)) throw new Error("Missing #app");
const app: HTMLElement = appQuery;

const boot = document.createElement("div");
boot.className = "boot";
boot.textContent = "Opening Cinder Lane…";
document.body.appendChild(boot);

let world = createWorld(1);
stageBathroomFrame(world);
stageAct(world);
let paceMemory = DEFAULT_TIMESCALE;

/** A held use in the Ash bathroom, for a play frame. Ordinary play never calls this. */
function stageBathroomFrame(target: typeof world): void {
  if (new URLSearchParams(location.search).get("frame") !== "bathroom") return;
  target.clock.timeScale = 0;
  const player = target.agents.find((agent) => agent.role === "player");
  const toilet = target.objects.find((object) => object.id === "ash-toilet");
  if (!player || !toilet) return;
  player.x = toilet.useX;
  player.z = toilet.useZ;
  player.yaw = Math.atan2(toilet.x - toilet.useX, toilet.z - toilet.useZ);
  player.action = {
    type: "use",
    objectId: toilet.id,
    verb: "sit",
    clip: "toilet",
    remaining: 30,
    stage: "hold",
    stageTime: 0,
    label: "Use",
  };
  toilet.occupantId = player.id;
  const sofa = target.objects.find((object) => object.id === "ash-sofa");
  if (sofa) sofa.occupantId = null;
  for (const agent of target.agents) {
    if (agent.id === player.id) continue;
    agent.action = { type: "talk", partnerId: player.id, remaining: 400 };
    agent.x = 6.2;
    agent.z = 5.2;
  }
}
/** "create" while the person creator is open: the sim is held and game keys do nothing. */
let mode: "live" | "create" = "live";

/** The play camera's range (build mode has its own, farther and steeper). */
const PLAY_FAR = 16;
const PLAY_NEAR = 3.6;
const PLAY_PITCH_MAX = 1.05;
const PLAY_PITCH_MIN = 0.34;

function setPace(scale: number): void {
  world.clock.timeScale = scale;
  if (scale > 0) paceMemory = scale;
  play.sim?.pace(scale);
}

/** A key the game should leave alone: held with a modifier (the system's shortcuts), or typed into a field. */
function notForGame(event: KeyboardEvent): boolean {
  if (event.ctrlKey || event.metaKey || event.altKey) return true;
  const target = event.target as HTMLElement | null;
  return Boolean(target && (target.isContentEditable || /^(INPUT|TEXTAREA|SELECT)$/.test(target.tagName)));
}

window.addEventListener("keydown", (event) => {
  if (event.repeat || mode === "create" || notForGame(event)) return;
  const key = event.key.toLowerCase();
  // The body is never driven from the keyboard. These keys used to walk; they do nothing now.
  if (key === "w" || key === "a" || key === "s" || key === "d" || event.key.startsWith("Arrow")) {
    event.preventDefault();
    return;
  }
  if (key === " " || key === "1" || key === "2" || key === "3") {
    event.preventDefault();
    if (key === " ") setPace(world.clock.timeScale <= 0 ? paceMemory : 0);
    else {
      const index = Number(key);
      const scale = PACE_SCALE[index];
      if (scale !== undefined) setPace(scale);
    }
    return;
  }
  if (key === "e") {
    event.preventDefault();
    if (!play.sim || play.sim.paused) world.control.interact = true;
    else play.sim.interact();
  }
});

async function bootGame(): Promise<void> {
  // People are built on the baked MakeHuman mesh; it must be loaded before the first figure.
  await loadHumanAsset();
  const params = new URLSearchParams(location.search);
  if (params.has("birdbath")) {
    const mira = world.agents.find((agent) => agent.id === "mira");
    if (mira) {
      mira.x = 3.15;
      mira.z = 5.1;
      mira.yaw = Math.PI;
    }
    world.clock.timeScale = 0;
  }
  const loft = params.has("loft");
  if (loft) {
    const player = world.agents.find((agent) => agent.role === "player");
    if (player) {
      player.x = 15.28;
      player.z = 7.59;
      player.story = 0;
      player.yaw = Math.PI;
      player.action = null;
    }
    world.clock.timeScale = 0;
  }
  const view = await createView(app, world);
  const graphics = attachGraphics(view);
  // ?debug: the live world and view for a test script. Ordinary play never sets it.
  if (params.has("debug")) (window as unknown as { __hearthDebug: unknown }).__hearthDebug = { world: () => world, view, THREE };
  if (loft) {
    view.camera.yaw = -1.91;
    view.camera.pitch = 0.48;
    view.camera.distance = 4.6;
    view.camera.targetDistance = 4.6;
  }
  const hud = createHud();
  hud.onPace = setPace;
  hud.onGraphics = (settings) => graphics.apply(settings);
  hud.onDuty = (order) => {
    const player = world.agents.find((agent) => agent.role === "player");
    if (!player) return;
    if (!play.sim || play.sim.paused) {
      performDuty(world, player, order);
      return;
    }
    play.sim.duty(order);
  };
  app.appendChild(hud.root);
  boot.remove();
  if (new URLSearchParams(location.search).get("frame") === "bathroom") {
    view.camera.yaw = -2.2;
    view.camera.pitch = 0.62;
    view.camera.distance = 4.8;
    view.camera.targetDistance = 4.8;
  }

  const build = attachBuildMode({
    world: () => world,
    camera: () => view.camera.camera,
    dom: view.renderer.domElement,
    propStems: discoveredProps().map((prop) => prop.stem),
    kit: view.kit,
    toast: (text) => hud.toast(text),
    onChange: () => {
      view.editing = build.active();
    },
    onGlance: (state) => {
      view.editing = true;
      view.editStory = state.story;
      view.wallCut = state.walls;
      if (view.lookAt) return;
      if (state.camera === "down") {
        view.camera.pitch = 1.15;
        view.camera.targetDistance = 16;
      } else {
        view.camera.pitch = 0.72;
        view.camera.targetDistance = 11;
      }
    },
  });
  const menu = createActionMenu({
    onChoose: (objectId, actionId) => {
      const player = world.agents.find((agent) => agent.role === "player");
      if (!player) return;
      if (objectId.startsWith(PERSON_TARGET)) {
        const targetId = objectId.slice(PERSON_TARGET.length);
        if (!play.sim || play.sim.paused) offerSocial(world, player, targetId, actionId);
        else play.sim.social(player.id, targetId, actionId);
        return;
      }
      if (!play.sim || play.sim.paused) {
        if (objectId.startsWith(STAIR_TARGET)) {
          takeStairs(world, player, objectId.slice(STAIR_TARGET.length));
          return;
        }
        const result = queueUse(world, player, objectId, actionId);
        if (!result.ok) hud.toast(result.reason);
        return;
      }
      if (objectId.startsWith(STAIR_TARGET)) {
        play.sim.stairs(player.id, objectId.slice(STAIR_TARGET.length));
        return;
      }
      play.sim.use(player.id, objectId, actionId);
    },
    onStop: () => {
      const player = world.agents.find((agent) => agent.role === "player");
      if (!player) return;
      if (!play.sim || play.sim.paused) stopAction(world, player);
      else play.sim.stop(player.id);
    },
    onStopAgent: (agentId) => {
      const agent = world.agents.find((person) => person.id === agentId);
      if (!agent) return;
      if (!play.sim || play.sim.paused) stopAction(world, agent);
      else play.sim.stop(agent.id);
    },
    onDrop: (index) => {
      const player = world.agents.find((agent) => agent.role === "player");
      if (!player) return;
      if (!play.sim || play.sim.paused) dropQueued(player, index);
      else play.sim.drop(player.id, index);
    },
    onGoHere: (x, z, story) => {
      const player = world.agents.find((agent) => agent.role === "player");
      if (!player) return;
      if (!play.sim || play.sim.paused) {
        const result = queueWalk(world, player, x, z, story);
        if (!result.ok) hud.toast(result.reason);
        return;
      }
      play.sim.walk(player.id, x, z, story);
    },
  });
  hud.root.append(build.root, menu.root);
  const projectPoint = (x: number, y: number, z: number) => {
    const width = view.renderer.domElement.clientWidth;
    const height = view.renderer.domElement.clientHeight;
    const point = new THREE.Vector3(x, y, z).project(view.camera.camera);
    if (point.z > 1) return null;
    return { x: (point.x * 0.5 + 0.5) * width, y: (-point.y * 0.5 + 0.5) * height };
  };
  window.addEventListener("keydown", (event) => {
    if (event.repeat || mode === "create" || notForGame(event)) return;
    const key = event.key.toLowerCase();
    if (key === "b") {
      event.preventDefault();
      const entering = !build.active();
      if (entering) play.sim?.pause();
      build.toggle();
      view.editing = build.active();
      if (build.active()) {
        view.camera.pitch = 0.85;
        view.camera.targetDistance = 12;
      } else {
        settleLay(world);
        play.sim?.replace(serializeWorld(world));
        // Back to play's own camera range: build mode lets the view go farther and steeper.
        view.camera.targetDistance = Math.min(PLAY_FAR, Math.max(PLAY_NEAR, view.camera.targetDistance));
        view.camera.pitch = Math.min(PLAY_PITCH_MAX, Math.max(PLAY_PITCH_MIN, view.camera.pitch));
      }
      return;
    }
    if (build.key(event)) event.preventDefault();
  });
  if (new URLSearchParams(location.search).has("yard")) {
    const player = world.agents.find((agent) => agent.role === "player");
    if (player) {
      player.x = 10;
      player.z = 1.45;
      player.yaw = 0;
      player.action = null;
    }
    view.camera.yaw = Math.PI;
    view.camera.pitch = 0.95;
    view.camera.distance = 11;
    view.camera.targetDistance = 11;
    view.lookAt = new THREE.Vector3(10, 0.3, 2.35);
  }
  if (new URLSearchParams(location.search).has("sky")) {
    // A wet dusk, so the clock's light and the weather can be seen together.
    world.clock.timeScale = 0;
    world.clock.minute = 17 * 60 + 45;
    for (let day = 1; day < 80; day++) {
      world.clock.day = day;
      if (weatherAt(world.seed, day, world.clock.minute).wet) break;
    }
    view.camera.pitch = 0.32;
    view.camera.yaw = 0.45;
    view.camera.distance = 16;
    view.camera.targetDistance = 16;
    view.lookAt = new THREE.Vector3(8, 1.4, -2.4);
  }
  if (new URLSearchParams(location.search).has("night")) {
    world.clock.minute = 22 * 60;
    world.clock.timeScale = 0;
    view.lookAt = new THREE.Vector3(16, 1.7, -3.2);
    view.camera.yaw = Math.PI;
    view.camera.pitch = 0.22;
    view.camera.distance = 11;
    view.camera.targetDistance = 11;
  }
  if (new URLSearchParams(location.search).has("build")) {
    build.toggle();
    view.editing = build.active();
    view.wallCut = "down";
    view.editStory = 0;
    view.camera.pitch = 0.16;
    view.camera.yaw = -1.15;
    view.camera.targetDistance = 2.2;
    view.lookAt = new THREE.Vector3(14.55, 0.42, 7.15);
  }
  if (new URLSearchParams(location.search).has("plaque")) {
    const mira = world.agents.find((agent) => agent.role === "player");
    if (mira) {
      mira.x = 10.2;
      mira.z = 1.35;
      mira.yaw = 0.15;
    }
    view.camera.yaw = 2.85;
    view.camera.pitch = 0.4;
    view.camera.distance = 3.4;
    view.camera.targetDistance = 3.4;
    view.lookAt = new THREE.Vector3(10.7, 1.45, 2.72);
    hud.root.style.display = "none";
  }
  if (new URLSearchParams(location.search).has("porch")) {
    const player = world.agents.find((agent) => agent.role === "player");
    if (player) {
      player.x = 14.2;
      player.z = 0.6;
      player.yaw = Math.PI;
    }
    view.lookAt = new THREE.Vector3(7.05, 1.28, 2.25);
    view.camera.yaw = -2.25;
    view.camera.pitch = 0.16;
    view.camera.distance = 5.1;
    view.camera.targetDistance = 5.1;
  }
  if (new URLSearchParams(location.search).has("patio")) {
    view.camera.pitch = 0.48;
    view.camera.yaw = 1.35;
    view.camera.distance = 6.4;
    view.camera.targetDistance = 6.4;
    view.lookAt = new THREE.Vector3(17.25, 0.7, 6.15);
  }
  if (new URLSearchParams(location.search).has("balcony")) {
    const player = world.agents.find((agent) => agent.role === "player");
    const balcony = view.scene.getObjectByName("Balcony.ash");
    if (player && balcony) {
      const box = new THREE.Box3().setFromObject(balcony);
      const center = box.getCenter(new THREE.Vector3());
      player.x = center.x + 16;
      player.z = 0.4;
      player.yaw = Math.PI;
      view.lookAt = new THREE.Vector3(center.x, box.max.y - 0.45, box.min.z + 0.25);
      view.camera.yaw = Math.PI + 0.48;
      view.camera.pitch = 0.12;
      view.camera.distance = 5.4;
      view.camera.targetDistance = 5.4;
    }
  }
  if (new URLSearchParams(location.search).has("front")) {
    const player = world.agents.find((agent) => agent.role === "player");
    if (player) {
      player.x = 16.8;
      player.z = 1.05;
      player.yaw = Math.PI;
    }
    world.clock.timeScale = 0;
    view.camera.pitch = 0.4;
    view.camera.yaw = Math.PI;
    view.camera.distance = 8.4;
    view.camera.targetDistance = 8.4;
    view.lookAt = new THREE.Vector3(10, 0.7, 2.05);
  }
  if (new URLSearchParams(location.search).has("beds")) {
    view.camera.pitch = 0.48;
    view.camera.yaw = Math.PI;
    view.camera.distance = 12;
    view.camera.targetDistance = 12;
    view.lookAt = new THREE.Vector3(10, 0.45, 2.7);
  }
  if (new URLSearchParams(location.search).has("grill")) {
    // The yard grill stands east of the path, on the grass strip inside the fence.
    view.camera.pitch = 0.48;
    view.camera.yaw = -1.57;
    view.camera.distance = 2.8;
    view.camera.targetDistance = 2.8;
    view.lookAt = new THREE.Vector3(13.35, 0.5, 2.6);
  }
  if (new URLSearchParams(location.search).has("backyard")) {
    // The outdoor table and chairs on the back-yard grass.
    view.camera.pitch = 0.62;
    view.camera.yaw = 0;
    view.camera.distance = 6.4;
    view.camera.targetDistance = 6.4;
    view.lookAt = new THREE.Vector3(10, 0.45, 14.2);
  }
  if (new URLSearchParams(location.search).has("road")) {
    view.camera.pitch = 0.62;
    view.camera.yaw = 0.35;
    view.camera.distance = 16;
    view.camera.targetDistance = 16;
    view.lookAt = new THREE.Vector3(6, 0.35, -6.2);
  }
  if (new URLSearchParams(location.search).has("door")) {
    view.camera.pitch = 0.38;
    view.camera.yaw = Math.PI;
    view.camera.distance = 5.4;
    view.camera.targetDistance = 5.4;
    view.lookAt = new THREE.Vector3(10, 0.45, 2.6);
  }
  if (params.has("birdbath")) {
    view.camera.pitch = 0.42;
    view.camera.yaw = Math.PI;
    view.camera.distance = 3.6;
    view.camera.targetDistance = 3.6;
    view.lookAt = new THREE.Vector3(3.15, 0.42, 3.7);
  }
  if (new URLSearchParams(location.search).has("hose")) {
    world.clock.timeScale = 0;
    const player = world.agents.find((agent) => agent.role === "player");
    if (player) {
      player.x = 20.5;
      player.z = 14.5;
    }
    view.camera.pitch = 0.42;
    view.camera.yaw = 2.55;
    view.camera.distance = 3.2;
    view.camera.targetDistance = 3.2;
    view.lookAt = new THREE.Vector3(16.37, 0.32, 8.15);
  }
  if (new URLSearchParams(location.search).has("gate")) {
    // Ash has no picket line any more; this frames the Maple House gate from the street.
    world.clock.timeScale = 0;
    view.camera.yaw = 0;
    view.camera.pitch = 0.16;
    view.camera.distance = 2.8;
    view.camera.targetDistance = 2.8;
    view.lookAt = new THREE.Vector3(10, 0.4, -11.3);
  }
  if (new URLSearchParams(location.search).has("bicycle")) {
    const mira = world.agents.find((agent) => agent.id === "mira");
    if (mira) {
      mira.x = 2.35;
      mira.z = 11.7;
      mira.yaw = 2.4;
    }
    view.camera.pitch = 0.38;
    view.camera.yaw = -0.9;
    view.camera.distance = 5.5;
    view.camera.targetDistance = 5.5;
    view.lookAt = new THREE.Vector3(3.5, 0.55, 9.6);
  }
  // (?yardrow: a second yard framing, kept apart from ?yard above so each still frames its own view.)
  if (new URLSearchParams(location.search).has("yardrow")) {
    world.clock.timeScale = 0;
    const player = world.agents.find((agent) => agent.role === "player");
    if (player) {
      player.x = 22;
      player.z = 0.4;
    }
    // West of the row, looking across it so every piece and its feet are in frame.
    view.camera.pitch = 0.55;
    view.camera.yaw = -Math.PI / 2;
    view.camera.distance = 3.4;
    view.camera.targetDistance = 3.4;
    view.camera.camera.fov = 80;
    view.camera.camera.updateProjectionMatrix();
    view.lookAt = new THREE.Vector3(3.0, 0.28, 6.2);
  }
  const frameStaged = (params: URLSearchParams): void => {
    const piece = stagedPiece();
    if (!piece) return;
    // Framed across the use: `cam=<side|front|back|other>[,distance[,pitch[,height]]]`, where front
    // looks back at the person from the piece's side and side looks across the line of approach.
    const object = world.objects.find((item) => item.id === piece);
    if (object) {
      const [aim, far, tilt, high] = (params.get("cam") ?? "side").split(",");
      const length = Math.hypot(object.x - object.useX, object.z - object.useZ) || 1;
      const dx = (object.x - object.useX) / length;
      const dz = (object.z - object.useZ) / length;
      const turn = aim === "front" ? 0 : aim === "back" ? Math.PI : aim === "other" ? -Math.PI / 2 : Number.isFinite(Number(aim)) ? Number(aim) : Math.PI / 2;
      const ox = dx * Math.cos(turn) + dz * Math.sin(turn);
      const oz = -dx * Math.sin(turn) + dz * Math.cos(turn);
      const distance = Number(far) || 2.6;
      view.camera.yaw = Math.atan2(ox, oz);
      view.camera.pitch = Number(tilt) || 0.32;
      view.camera.distance = distance;
      view.camera.targetDistance = distance;
      const floor = (object.story ?? 0) > 0 ? 2.9 * (object.story ?? 0) : 0;
      view.lookAt = new THREE.Vector3((object.x + object.useX) / 2, floor + (Number(high) || 0.75), (object.z + object.useZ) / 2);
    }
    hud.root.style.display = "none";
  };
  frameStaged(params);
  // (A pose frame can be staged again without a reload: `__poseFrame("act=...&at=...&cam=...")`.)
  if (stagedPiece()) {
    // (And the scene, for measuring a piece against the body in a pose frame.)
    Object.assign(window, { __poseScene: { THREE, view, world: () => world } });
    (window as unknown as { __poseFrame: (query: string) => void }).__poseFrame = (query: string) => {
      const next = new URLSearchParams(query);
      for (const agent of world.agents) if (agent.role === "player") agent.action = null;
      stageAct(world, next);
      frameStaged(next);
    };
  }
  const rest = new URLSearchParams(location.search).get("rest");
  if (rest === "sleep" || rest === "nap") {
    const player = world.agents.find((agent) => agent.role === "player");
    const bed = world.objects.find((object) => object.id === "ash-bed");
    if (player && bed) {
      for (const agent of world.agents) {
        if (agent.id === player.id) continue;
        if (agent.action?.type === "use" && agent.action.objectId === bed.id) {
          agent.action = null;
          agent.x = 10.2;
          agent.z = 8.4;
        }
      }
      bed.occupantId = player.id;
      // Settled in the clip's hold, so the body lies on the mattress at once.
      player.action = { type: "use", objectId: bed.id, verb: "sleep", clip: rest, remaining: 40, stage: "hold", stageTime: 0, untilRested: false };
      player.x = bed.useX;
      player.z = bed.useZ;
      world.clock.timeScale = 0;
      view.camera.yaw = 0.35;
      view.camera.pitch = 1.02;
      view.camera.distance = 4.6;
      view.camera.targetDistance = 4.6;
      view.lookAt = new THREE.Vector3(bed.x, 0.7, bed.z);
    }
  }
  if (new URLSearchParams(location.search).has("kitchen")) {
    build.toggle();
    view.editing = build.active();
    view.wallCut = "up";
    view.editStory = 0;
    view.camera.pitch = 0.26;
    view.camera.yaw = 2.5;
    view.camera.distance = 3.5;
    view.camera.targetDistance = 3.5;
    view.lookAt = new THREE.Vector3(6.3, 1.0, 7.2);
  }

  let dragging = false;
  let dragButton = -1;
  let lastX = 0;
  let lastY = 0;
  let pressX = 0;
  let pressY = 0;
  let pressed = false;
  let hoveredId: string | null = null;
  let hoverAt: { x: number; y: number } | null = null;
  const rayFrom = (clientX: number, clientY: number) => {
    const rect = view.renderer.domElement.getBoundingClientRect();
    const ndc = new THREE.Vector2(
      ((clientX - rect.left) / rect.width) * 2 - 1,
      -((clientY - rect.top) / rect.height) * 2 + 1,
    );
    const raycaster = new THREE.Raycaster();
    raycaster.setFromCamera(ndc, view.camera.camera);
    return raycaster;
  };
  const aim = (raycaster: THREE.Raycaster) => {
    const person = pickPerson(raycaster, world.agents, view.characters);
    const hit = pickUseMesh(raycaster, view.useMeshes, world.objects);
    const piece = hit ? menuPiece(world, hit) : null;
    let objectDist = Infinity;
    if (piece && offersFor(piece).length > 0) {
      const root = view.useMeshes.get(piece.id);
      const hits = root ? raycaster.intersectObject(root, true) : [];
      objectDist = hits[0]?.distance ?? raycaster.ray.origin.distanceTo(new THREE.Vector3(piece.x, 0.6, piece.z));
    }
    if (person && person.distance <= objectDist) return `${PERSON_TARGET}${person.id}`;
    if (piece && offersFor(piece).length > 0) return piece.id;
    // The stairs are no piece of furniture, but a click on them offers the way up or down.
    return pickStair(raycaster.ray);
  };
  const panBy = (dx: number, dy: number) => {
    const yaw = view.camera.yaw;
    const forwardX = -Math.sin(yaw);
    const forwardZ = -Math.cos(yaw);
    const rightX = Math.cos(yaw);
    const rightZ = -Math.sin(yaw);
    const scale = Math.max(2.2, view.camera.distance) * 0.0022;
    view.orbit.x += (-dx * rightX + dy * forwardX) * scale;
    view.orbit.z += (-dx * rightZ + dy * forwardZ) * scale;
    view.follow = false;
    hud.setFollow(false);
  };
  view.renderer.domElement.addEventListener("pointerdown", (event) => {
    if (mode === "create") return;
    if (build.active() && event.button === 0) {
      build.pointerDown(event);
      return;
    }
    if (event.button === 0) {
      pressed = true;
      pressX = event.clientX;
      pressY = event.clientY;
    }
    if (event.button !== 0 && event.button !== 1 && event.button !== 2) return;
    // One pointer drives the camera; a second finger does not restart the drag (the view jumped).
    if (!event.isPrimary) return;
    dragging = true;
    dragButton = event.button;
    lastX = event.clientX;
    lastY = event.clientY;
    // Keep the drag's moves and its release even off the window's edge.
    try {
      view.renderer.domElement.setPointerCapture(event.pointerId);
    } catch {
      // (Some pointers cannot be captured; the window still hears their release.)
    }
  });
  // A drag cut short (Alt-Tab, a lost touch, a release the page never heard) must not leave the camera turning.
  const endDrag = () => {
    pressed = false;
    dragging = false;
    dragButton = -1;
  };
  window.addEventListener("pointercancel", endDrag);
  window.addEventListener("blur", endDrag);
  window.addEventListener("pointerup", (event) => {
    const click = pressed && Math.hypot(event.clientX - pressX, event.clientY - pressY) < 6;
    pressed = false;
    dragging = false;
    dragButton = -1;
    if (build.active()) {
      build.pointerUp(event);
      menu.close();
      return;
    }
    if (!click || event.button !== 0) return;
    const raycaster = rayFrom(event.clientX, event.clientY);
    hoveredId = aim(raycaster);
    if (hoveredId) menu.open(hoveredId);
    else {
      const player = world.agents.find((agent) => agent.role === "player");
      const watched = view.floorWatch ?? player?.story ?? 0;
      const floor = pickFloor(raycaster.ray, watched);
      if (floor) menu.openGround(floor);
      else menu.close();
    }
  });
  window.addEventListener("pointermove", (event) => {
    if (mode === "create") return;
    if (build.active()) {
      hoveredId = null;
      build.pointerMove(event);
    } else if (!dragging) {
      // Traced once a frame at most (a mouse sends many moves between two frames).
      hoverAt = { x: event.clientX, y: event.clientY };
    }
    if (!dragging) return;
    if (event.buttons === 0) {
      endDrag();
      return;
    }
    const dx = event.clientX - lastX;
    const dy = event.clientY - lastY;
    lastX = event.clientX;
    lastY = event.clientY;
    // Right or middle drag slides the view. Left drag only turns it. Neither drives the body.
    if (!build.active() && (dragButton === 1 || dragButton === 2)) {
      panBy(dx, dy);
      return;
    }
    view.camera.yaw -= dx * 0.005;
    const pitchMax = build.active() ? 1.35 : PLAY_PITCH_MAX;
    const pitchMin = build.active() ? 0.15 : PLAY_PITCH_MIN;
    view.camera.pitch = Math.min(pitchMax, Math.max(pitchMin, view.camera.pitch + dy * 0.0035));
  });
  view.renderer.domElement.addEventListener(
    "wheel",
    (event) => {
      if (mode === "create") return;
      event.preventDefault();
      const far = build.active() ? 28 : PLAY_FAR;
      const near = build.active() ? 4 : PLAY_NEAR;
      // In pixels whatever the device reports; a wheel notch (about 100 px) is the old 0.45 m step,
      // and a trackpad's many small scrolls add up to the same per distance swiped.
      const pixels = event.deltaY * (event.deltaMode === 1 ? 33 : event.deltaMode === 2 ? 600 : 1);
      const step = Math.max(-1.2, Math.min(1.2, pixels * 0.0045));
      // (Farther out, a step goes farther, so the zoom feels even across the range.)
      const scaled = step * Math.max(0.6, view.camera.targetDistance / 8);
      view.camera.targetDistance = Math.min(far, Math.max(near, view.camera.targetDistance + scaled));
    },
    { passive: false },
  );
  window.addEventListener("resize", () => {
    if (mode !== "create") resizeView(view);
  });
  // The game's own right-drag: the page's menu stays away from the view, not from text fields.
  window.addEventListener("contextmenu", (event) => {
    const target = event.target as HTMLElement | null;
    if (target && (target.isContentEditable || /^(INPUT|TEXTAREA)$/.test(target.tagName))) return;
    event.preventDefault();
  });

  // The person creator ("Make over", a member's "Change look", ?create, and ?look as an alias).
  const creator = createCreatorMode({
    world: () => world,
    renderer: view.renderer,
    pace: () => world.clock.timeScale,
    setPace,
    hideGame(hidden) {
      mode = hidden ? "create" : "live";
      dragging = false;
      world.control.wishX = 0;
      world.control.wishZ = 0;
      if (hidden) play.sim?.pause();
      else play.sim?.replace(serializeWorld(world));
      hud.setHidden(hidden);
      if (hidden) {
        if (build.active()) {
          build.toggle();
          view.editing = false;
        }
        menu.close();
        hoveredId = null;
        pressed = false;
      }
      if (window.__hearth) window.__hearth.mode = mode;
    },
    agentsAdded() {
      syncCharacters(view, world);
    },
    restoreView: () => resizeView(view),
    toast: (text) => hud.toast(text),
  });
  hud.onTenure = () => {
    const player = world.agents.find((agent) => agent.role === "player");
    const home = world.households.find((item) => item.id === player?.householdId);
    if (!home) return;
    const result = setTenure(world, home.id, home.tenure === "own" ? "rent" : "own");
    hud.toast(result.ok ? result.detail : result.reason);
    if (result.ok && play.sim && !play.sim.paused) play.sim.replace(serializeWorld(world));
  };
  hud.onSwitchHome = () => {
    const player = world.agents.find((agent) => agent.role === "player");
    const other = world.households.find((item) => item.id !== player?.householdId);
    if (!other) return;
    const result = switchHousehold(world, other.id);
    hud.toast(result.ok ? result.detail : result.reason);
    if (result.ok && play.sim && !play.sim.paused) play.sim.replace(serializeWorld(world));
  };
  // Money mode or the played home changed on the window's side: the sim's copy must follow.
  hud.onWorldChanged = () => {
    if (play.sim && !play.sim.paused) play.sim.replace(serializeWorld(world));
  };
  hud.onMakeOver = (agentId) => creator.enter(undefined, agentId ?? undefined);
  hud.onChangeInto = (agentId, occasion) => {
    const agent = world.agents.find((item) => item.id === agentId);
    if (!agent) return;
    if (!play.sim || play.sim.paused) changeInto(world, agent, occasion, "player");
    else play.sim.dress(agent.id, occasion);
    hud.toast(`${agent.name.split(" ")[0]} changed`);
  };
  const query = new URLSearchParams(window.location.search);
  if (query.has("create") || query.has("look")) creator.enter();

  hud.onFollow = (on) => {
    view.follow = on;
    if (on) view.floorWatch = null;
  };
  hud.onFloor = (story) => {
    view.follow = false;
    view.floorWatch = story;
    const y = (story > 0 ? ashSlabTop() : FINISHED_FLOOR) + 1.2;
    view.orbit.set(10, y, 8);
  };
  hud.onWalls = (mode) => {
    view.playWalls = mode;
  };
  hud.onSave = () => {
    void writeSave(serializeWorld(world)).then(
      () => hud.toast("Saved"),
      (error: unknown) => hud.toast(error instanceof Error ? error.message : "Could not save"),
    );
  };
  hud.onLoad = () => {
    void readSave().then(
      (raw) => {
        if (!raw) {
          hud.toast("No saved day yet");
          return;
        }
        try {
          world = deserializeWorld(raw);
          syncCharacters(view, world);
          build.reload();
          paceMemory = world.clock.timeScale > 0 ? world.clock.timeScale : DEFAULT_TIMESCALE;
          play.sim?.replace(serializeWorld(world));
          hud.toast("Loaded");
        } catch (error) {
          hud.toast(error instanceof Error ? error.message : "Could not read that save");
        }
      },
      (error: unknown) => hud.toast(error instanceof Error ? error.message : "Could not read that save"),
    );
  };

  let frames = 0;
  let portraitStamp = -1000;
  let fpsStamp = performance.now();
  let last = performance.now();
  let seenIds = "";
  window.__hearth = { fps: 0, ready: true, mode };

  play.sim = startSimThread(serializeWorld(world), build.active() || mode === "create" || stagedPiece() !== null);
  play.sim.onTick((tick) => {
    const scale = world.clock.timeScale;
    const stamp = play.sim?.paceStamp ?? 0;
    applyTick(world, tick);
    if (tick.paceStamp < stamp) world.clock.timeScale = scale;
    const ids = world.agents.map((agent) => agent.id).join("\n");
    if (ids !== seenIds) {
      seenIds = ids;
      syncCharacters(view, world);
    }
    for (const line of tick.notices) hud.toast(line);
    if (world.duties?.posts.some((post) => post.wantsBuild) && !build.active()) {
      play.sim?.pause();
      build.toggle();
      view.editing = true;
      view.camera.pitch = 0.85;
      view.camera.targetDistance = 12;
    }
  });
  play.sim.onResult((result) => {
    if (!result.ok) hud.toast(result.reason);
  });

  let frameFault = 0;
  const frame = (now: number) => {
    try {
      step(now);
    } catch (error) {
      // One bad frame must not stop the game for good: say so (once in a while) and carry on.
      console.error(error);
      if (now - frameFault > 10000) {
        frameFault = now;
        hud.toast("Something went wrong drawing the street; it carries on");
      }
      requestAnimationFrame(frame);
    }
  };
  const step = (now: number) => {
    const dt = Math.min(0.05, (now - last) / 1000);
    last = now;
    if (mode === "create") {
      // The creator's stage draws itself; the world is held and not drawn.
      requestAnimationFrame(frame);
      return;
    }
    const cam = view.camera.camera.position;
    play.sim?.watch(cam.x, cam.z);
    holdStage(world);
    frameStage(view, world);
    holdStage(world);
    updateView(view, world, dt);
    if (hoverAt && !build.active() && !dragging) hoveredId = aim(rayFrom(hoverAt.x, hoverAt.y));
    hoverAt = null;
    hud.update(world);
    if (build.active()) {
      menu.close();
      hoveredId = null;
    }
    menu.sync(world, projectPoint);
    setUseOutline(view, world, outlineTargets(hoveredId, menu.target(), build.active()), build.active());
    const player = world.agents.find((agent) => agent.role === "player");
    const bed = world.objects.find((object) => object.id === "ash-bed");
    const use = player?.action?.type === "use" ? player.action : player?.action?.type === "go" && player.action.next.type === "use" ? player.action.next : null;
    window.__hearth = {
      ...(window.__hearth ?? { fps: 0, ready: true }),
      mode,
      project: projectPoint,
      play: {
        x: player?.x ?? 0,
        z: player?.z ?? 0,
        verb: use && "verb" in use ? use.verb : null,
        stage: player?.action?.type === "use" ? (player.action.stage ?? "hold") : player?.action?.type === "go" ? "walk" : null,
        queue: (player?.queue ?? []).map((item) => item.label),
        bed: bed?.occupantId ?? null,
        minute: world.clock.minute,
        scale: world.clock.timeScale,
      },
    };
    // The portrait is a real view of the person, refreshed a few times a second.
    if (now - portraitStamp > 350) {
      portraitStamp = now;
      hud.livePortrait = renderPortrait(view, world, hud.portrait);
    }
    view.composer.render();
    frames += 1;
    if (now - fpsStamp > 1000) {
      window.__hearth = { ...(window.__hearth ?? { ready: true }), fps: Math.round((frames * 1000) / (now - fpsStamp)), ready: true, mode };
      frames = 0;
      fpsStamp = now;
    }
    requestAnimationFrame(frame);
  };
  requestAnimationFrame(frame);
}

bootGame().catch((error: unknown) => {
  boot.className = "fail";
  boot.textContent = error instanceof Error ? error.message : "The neighborhood failed to open";
  window.__hearth = { fps: 0, ready: false };
});
