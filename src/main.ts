import * as THREE from "three";
import "./style.css";
import { createWorld } from "./sim/world";
import { simulate } from "./sim/simulate";
import { deserializeWorld, serializeWorld } from "./sim/save";
import { createView, renderPortrait, resizeView, setUseOutline, syncCharacters, updateView } from "./view/neighborhood";
import { attachGraphics } from "./view/graphics";
import { attachBuildMode } from "./view/build-mode";
import { discoveredProps } from "./view/prop-files";
import { createActionMenu } from "./hud/action-menu";
import { createHud } from "./hud/hud";
import { cancelAction, dropQueued, queueUse } from "./sim/actions";
import { ENTER_SECONDS, EXIT_SECONDS, offersFor } from "./sim/object-actions";
import { wishFromCamera } from "./view/camera";
import { outlineTargets, pickUseMesh } from "./view/pick-object";
import { DEFAULT_TIMESCALE, PACE_SCALE } from "./sim/time";
import { loadHumanAsset } from "./view/figure/human";
import { createCreatorMode } from "./creator/mode";
import { changeInto } from "./sim/dress";
import { setLook, setWearing } from "./sim/look/apply";

const SAVE_KEY = "hearth.save.v1";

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
let staged = stageUseFrame(world, new URLSearchParams(location.search));

/**
 * A use frozen at one moment of its clip, for a pose frame: `?act=<objectId>/<offerId>` with
 * `at=<enter|hold|exit>:<fraction of the stage>` and `who=<agentId>` (that person's look on the
 * player). Ordinary play never calls this.
 */
function stageUseFrame(target: typeof world, query: URLSearchParams): { objectId: string; stage: "enter" | "hold" | "exit"; time: number } | null {
  const act = query.get("act");
  if (!act) return null;
  const [objectId, offerId] = act.split("/");
  const object = target.objects.find((item) => item.id === objectId);
  const player = target.agents.find((agent) => agent.role === "player");
  if (!object || !player) return null;
  const offer = offersFor(object).find((item) => item.id === offerId) ?? offersFor(object)[0];
  if (!offer) return null;
  const who = target.agents.find((agent) => agent.id === query.get("who"));
  if (who && who !== player) {
    setLook(player, who.look);
    setWearing(player, who.wearing);
  }
  const [stageName, fraction] = (query.get("at") ?? "hold").split(":");
  const stage = stageName === "enter" || stageName === "exit" ? stageName : "hold";
  const amount = Number(fraction ?? 0) || 0;
  const time = stage === "enter" ? ENTER_SECONDS[offer.clip] * amount : stage === "exit" ? EXIT_SECONDS[offer.clip] * amount : 0;
  target.clock.timeScale = 0;
  for (const item of target.objects) if (item.occupantId) item.occupantId = null;
  for (const agent of target.agents) {
    if (agent === player) continue;
    agent.action = { type: "talk", partnerId: player.id, remaining: 1e6 };
    agent.x = 30 + agent.name.length;
    agent.z = 18;
  }
  player.x = object.useX;
  player.z = object.useZ;
  player.story = object.story ?? 0;
  player.yaw = Math.atan2(object.x - object.useX, object.z - object.useZ);
  object.occupantId = player.id;
  player.action = { type: "use", objectId: object.id, verb: offer.verb, clip: offer.clip, remaining: 1e6, stage, stageTime: time, label: offer.label, untilRested: false };
  return { objectId: object.id, stage, time };
}

/** Keep the staged use where it was frozen (the stage clock runs on real seconds). */
function holdStagedUse(): void {
  const held = staged;
  if (!held) return;
  const player = world.agents.find((agent) => agent.role === "player");
  const action = player?.action;
  if (!player || action?.type !== "use" || action.objectId !== held.objectId) return;
  action.stage = held.stage;
  action.stageTime = held.time;
  action.remaining = 1e6;
  const object = world.objects.find((item) => item.id === held.objectId);
  if (object) {
    player.x = object.useX;
    player.z = object.useZ;
  }
}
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
const keys = new Set<string>();
/** "create" while the person creator is open: the sim is held and game keys do nothing. */
let mode: "live" | "create" = "live";

function setPace(scale: number): void {
  world.clock.timeScale = scale;
  if (scale > 0) paceMemory = scale;
}

window.addEventListener("keydown", (event) => {
  if (event.repeat || mode === "create") return;
  const key = event.key.toLowerCase();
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
  keys.add(key);
  if (key === "e") world.control.interact = true;
});
window.addEventListener("keyup", (event) => {
  keys.delete(event.key.toLowerCase());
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
  if (loft) {
    view.camera.yaw = -1.91;
    view.camera.pitch = 0.48;
    view.camera.distance = 4.6;
    view.camera.targetDistance = 4.6;
  }
  const hud = createHud();
  hud.onPace = setPace;
  hud.onGraphics = (settings) => graphics.apply(settings);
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
      const result = queueUse(world, player, objectId, actionId);
      if (!result.ok) hud.toast(result.reason);
    },
    onStop: () => {
      const player = world.agents.find((agent) => agent.role === "player");
      if (player) cancelAction(world, player);
    },
    onDrop: (index) => {
      const player = world.agents.find((agent) => agent.role === "player");
      if (player) dropQueued(player, index);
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
    if (event.repeat || mode === "create") return;
    const key = event.key.toLowerCase();
    if (key === "b") {
      event.preventDefault();
      build.toggle();
      view.editing = build.active();
      if (build.active()) {
        view.camera.pitch = 0.85;
        view.camera.targetDistance = 12;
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
    const held = staged;
    if (!held) return;
    // Framed across the use: `cam=<side|front|back|other>[,distance[,pitch[,height]]]`, where front
    // looks back at the person from the piece's side and side looks across the line of approach.
    const object = world.objects.find((item) => item.id === held.objectId);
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
  if (staged) {
    // (And the scene, for measuring a piece against the body in a pose frame.)
    Object.assign(window, { __poseScene: { THREE, view, world: () => world } });
    (window as unknown as { __poseFrame: (query: string) => void }).__poseFrame = (query: string) => {
      const next = new URLSearchParams(query);
      for (const agent of world.agents) if (agent.role === "player") agent.action = null;
      staged = stageUseFrame(world, next);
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
  let lastX = 0;
  let lastY = 0;
  let pressX = 0;
  let pressY = 0;
  let pressed = false;
  let hoveredId: string | null = null;
  const aim = (clientX: number, clientY: number) => {
    const rect = view.renderer.domElement.getBoundingClientRect();
    const ndc = new THREE.Vector2(
      ((clientX - rect.left) / rect.width) * 2 - 1,
      -((clientY - rect.top) / rect.height) * 2 + 1,
    );
    const raycaster = new THREE.Raycaster();
    raycaster.setFromCamera(ndc, view.camera.camera);
    const hit = pickUseMesh(raycaster, view.useMeshes, world.objects);
    return hit && offersFor(hit).length > 0 ? hit.id : null;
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
    dragging = true;
    lastX = event.clientX;
    lastY = event.clientY;
  });
  window.addEventListener("pointerup", (event) => {
    const click = pressed && Math.hypot(event.clientX - pressX, event.clientY - pressY) < 6;
    pressed = false;
    dragging = false;
    if (build.active()) {
      build.pointerUp(event);
      menu.close();
      return;
    }
    if (!click || event.button !== 0) return;
    hoveredId = aim(event.clientX, event.clientY);
    if (hoveredId) menu.open(hoveredId);
    else menu.close();
  });
  window.addEventListener("pointermove", (event) => {
    if (mode === "create") return;
    if (build.active()) {
      hoveredId = null;
      build.pointerMove(event);
    } else if (!dragging) {
      hoveredId = aim(event.clientX, event.clientY);
    }
    if (!dragging) return;
    view.camera.yaw -= (event.clientX - lastX) * 0.005;
    const pitchMax = build.active() ? 1.35 : 1.05;
    const pitchMin = build.active() ? 0.15 : 0.34;
    view.camera.pitch = Math.min(pitchMax, Math.max(pitchMin, view.camera.pitch + (event.clientY - lastY) * 0.0035));
    lastX = event.clientX;
    lastY = event.clientY;
  });
  view.renderer.domElement.addEventListener(
    "wheel",
    (event) => {
      if (mode === "create") return;
      event.preventDefault();
      const far = build.active() ? 28 : 16;
      const near = build.active() ? 4 : 3.6;
      view.camera.targetDistance = Math.min(far, Math.max(near, view.camera.targetDistance + Math.sign(event.deltaY) * 0.45));
    },
    { passive: false },
  );
  window.addEventListener("resize", () => {
    if (mode !== "create") resizeView(view);
  });
  window.addEventListener("contextmenu", (event) => event.preventDefault());

  // The person creator ("Make over", a member's "Change look", ?create, and ?look as an alias).
  const creator = createCreatorMode({
    world: () => world,
    renderer: view.renderer,
    pace: () => world.clock.timeScale,
    setPace,
    hideGame(hidden) {
      mode = hidden ? "create" : "live";
      keys.clear();
      dragging = false;
      world.control.wishX = 0;
      world.control.wishZ = 0;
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
  hud.onMakeOver = (agentId) => creator.enter(undefined, agentId ?? undefined);
  hud.onChangeInto = (agentId, occasion) => {
    const agent = world.agents.find((item) => item.id === agentId);
    if (!agent) return;
    changeInto(world, agent, occasion, "player");
    hud.toast(`${agent.name.split(" ")[0]} changed`);
  };
  const query = new URLSearchParams(window.location.search);
  if (query.has("create") || query.has("look")) creator.enter();

  hud.onSave = () => {
    localStorage.setItem(SAVE_KEY, serializeWorld(world));
    hud.toast("Saved");
  };
  hud.onLoad = () => {
    const raw = localStorage.getItem(SAVE_KEY);
    if (!raw) {
      hud.toast("No saved day yet");
      return;
    }
    try {
      world = deserializeWorld(raw);
      syncCharacters(view, world);
      build.reload();
      paceMemory = world.clock.timeScale > 0 ? world.clock.timeScale : DEFAULT_TIMESCALE;
      hud.toast("Loaded");
    } catch (error) {
      hud.toast(error instanceof Error ? error.message : "Could not read that save");
    }
  };

  let frames = 0;
  let portraitStamp = -1000;
  let fpsStamp = performance.now();
  let last = performance.now();
  window.__hearth = { fps: 0, ready: true, mode };

  const frame = (now: number) => {
    const dt = Math.min(0.05, (now - last) / 1000);
    last = now;
    if (mode === "create") {
      // The creator's stage draws itself; the world is held and not drawn.
      requestAnimationFrame(frame);
      return;
    }
    const wish = wishFromCamera(view.camera.yaw, keys);
    world.control.wishX = wish.x;
    world.control.wishZ = wish.z;
    holdStagedUse();
    simulate(world, dt);
    holdStagedUse();
    updateView(view, world, dt);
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
