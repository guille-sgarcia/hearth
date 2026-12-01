import * as THREE from "three";
import "./style.css";
import { createWorld } from "./sim/world";
import { simulate } from "./sim/simulate";
import { deserializeWorld, serializeWorld } from "./sim/save";
import { createView, renderPortrait, resizeView, updateView } from "./view/neighborhood";
import { attachBuildMode } from "./view/build-mode";
import { discoveredProps } from "./view/prop-files";
import { createHud } from "./hud/hud";
import { wishFromCamera } from "./view/camera";
import { DEFAULT_TIMESCALE, PACE_SCALE } from "./sim/time";

const SAVE_KEY = "hearth.save.v1";

declare global {
  interface Window {
    __hearth?: { fps: number; ready: boolean };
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
let paceMemory = DEFAULT_TIMESCALE;
const keys = new Set<string>();

function setPace(scale: number): void {
  world.clock.timeScale = scale;
  if (scale > 0) paceMemory = scale;
}

window.addEventListener("keydown", (event) => {
  if (event.repeat) return;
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
  const view = await createView(app, world);
  const hud = createHud();
  hud.onPace = setPace;
  app.appendChild(hud.root);
  boot.remove();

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
  hud.root.append(build.root);
  window.addEventListener("keydown", (event) => {
    if (event.repeat) return;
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
      player.action = { type: "use", objectId: bed.id, verb: rest, remaining: 40 };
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
  view.renderer.domElement.addEventListener("pointerdown", (event) => {
    if (build.active() && event.button === 0) {
      build.pointerDown(event);
      return;
    }
    dragging = true;
    lastX = event.clientX;
    lastY = event.clientY;
  });
  window.addEventListener("pointerup", (event) => {
    dragging = false;
    if (build.active()) build.pointerUp(event);
  });
  window.addEventListener("pointermove", (event) => {
    if (build.active()) build.pointerMove(event);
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
      event.preventDefault();
      const far = build.active() ? 28 : 16;
      const near = build.active() ? 4 : 3.6;
      view.camera.targetDistance = Math.min(far, Math.max(near, view.camera.targetDistance + Math.sign(event.deltaY) * 0.45));
    },
    { passive: false },
  );
  window.addEventListener("resize", () => resizeView(view));
  window.addEventListener("contextmenu", (event) => event.preventDefault());

  hud.onLook = (patch) => {
    const player = world.agents.find((agent) => agent.role === "player");
    if (!player) return;
    Object.assign(player.appearance, patch);
  };
  // While the look panel is open the camera comes round to face the person.
  let roaming = { yaw: view.camera.yaw, pitch: view.camera.pitch, distance: view.camera.targetDistance };
  hud.onLookOpen = (open) => {
    const player = world.agents.find((agent) => agent.role === "player");
    if (open && player) {
      roaming = { yaw: view.camera.yaw, pitch: view.camera.pitch, distance: view.camera.targetDistance };
      view.camera.yaw = player.yaw + 0.25;
      view.camera.pitch = 0.1;
      view.camera.targetDistance = 3.1;
    } else if (!open) {
      view.camera.yaw = roaming.yaw;
      view.camera.pitch = roaming.pitch;
      view.camera.targetDistance = roaming.distance;
    }
  };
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
  window.__hearth = { fps: 0, ready: true };

  const frame = (now: number) => {
    const dt = Math.min(0.05, (now - last) / 1000);
    last = now;
    const wish = wishFromCamera(view.camera.yaw, keys);
    world.control.wishX = wish.x;
    world.control.wishZ = wish.z;
    simulate(world, dt);
    updateView(view, world, dt);
    hud.update(world);
    // The portrait is a real view of the person, refreshed a few times a second.
    if (now - portraitStamp > 350) {
      portraitStamp = now;
      hud.livePortrait = renderPortrait(view, world, hud.portrait);
    }
    view.composer.render();
    frames += 1;
    if (now - fpsStamp > 1000) {
      window.__hearth = { fps: Math.round((frames * 1000) / (now - fpsStamp)), ready: true };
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
