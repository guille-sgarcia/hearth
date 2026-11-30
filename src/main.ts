import "./style.css";
import { createWorld } from "./sim/world";
import { simulate } from "./sim/simulate";
import { deserializeWorld, serializeWorld } from "./sim/save";
import { createView, renderPortrait, resizeView, updateView } from "./view/neighborhood";
import { callStreetTool } from "./sim/link";
import { createHud } from "./hud/hud";
import { wishFromCamera } from "./view/camera";
import { DEFAULT_TIMESCALE, PACE_SCALE } from "./sim/time";
import { loadHumanAsset } from "./view/figure/human";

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
  // People are built on the baked MakeHuman mesh; it must be loaded before the first figure.
  await loadHumanAsset();
  const view = await createView(app, world);
  const hud = createHud();
  hud.onPace = setPace;
  app.appendChild(hud.root);
  boot.remove();

  let dragging = false;
  let lastX = 0;
  let lastY = 0;
  view.renderer.domElement.addEventListener("pointerdown", (event) => {
    dragging = true;
    lastX = event.clientX;
    lastY = event.clientY;
  });
  window.addEventListener("pointerup", () => {
    dragging = false;
  });
  window.addEventListener("pointermove", (event) => {
    if (!dragging) return;
    view.camera.yaw -= (event.clientX - lastX) * 0.005;
    view.camera.pitch = Math.min(1.05, Math.max(0.34, view.camera.pitch + (event.clientY - lastY) * 0.0035));
    lastX = event.clientX;
    lastY = event.clientY;
  });
  view.renderer.domElement.addEventListener(
    "wheel",
    (event) => {
      event.preventDefault();
      view.camera.targetDistance = Math.min(16, Math.max(3.6, view.camera.targetDistance + Math.sign(event.deltaY) * 0.45));
    },
    { passive: false },
  );
  window.addEventListener("resize", () => resizeView(view));
  window.addEventListener("contextmenu", (event) => event.preventDefault());

  window.addEventListener("keydown", (event) => {
    if (event.repeat || event.key.toLowerCase() !== "b") return;
    hud.toast(callStreetTool(world));
  });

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
