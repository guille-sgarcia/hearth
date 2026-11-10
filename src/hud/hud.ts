import type { World } from "../sim/types";
import { formatClock, phaseLabel, phaseOf } from "../sim/time";
import { bondLabel, relationshipsFor } from "../sim/relationships";
import { moodLabel } from "../sim/needs";
import { chunkContaining } from "../sim/layout";
import { nearestWorkSite, siteContains, wageOf, WORK_REACH, workSiteById } from "../sim/workplaces";

export type Hud = {
  root: HTMLElement;
  update: (world: World) => void;
  toast: (text: string) => void;
  onSave: (() => void) | null;
  onLoad: (() => void) | null;
};

const NEED_LABELS = [
  ["hunger", "Hunger"],
  ["energy", "Rest"],
  ["social", "Company"],
  ["purpose", "Purpose"],
] as const;

export function createHud(): Hud {
  const root = document.createElement("div");
  root.className = "hud";
  root.innerHTML = `
    <section class="panel clock">
      <div class="time"></div>
      <div class="phase"></div>
    </section>
    <section class="panel funds">
      <span class="coin" aria-hidden="true"></span>
      <span>
        <span class="purse-label">Funds</span>
        <span class="purse-value"></span>
      </span>
    </section>
    <aside class="panel life">
      <header class="who">
        <canvas class="portrait" width="72" height="72"></canvas>
        <div>
          <div class="name"></div>
          <div class="mood"></div>
        </div>
      </header>
      <div class="needs"></div>
      <h2>Bonds</h2>
      <ul class="bonds"></ul>
    </aside>
    <p class="prompt" hidden></p>
    <div class="journal">
      <button type="button" data-act="save">Save</button>
      <button type="button" data-act="load">Load</button>
    </div>
    <p class="toast" hidden></p>
  `;
  const hud: Hud = { root, update: () => undefined, toast: () => undefined, onSave: null, onLoad: null };
  const toastEl = root.querySelector(".toast") as HTMLElement;
  let toastTimer = 0;
  hud.toast = (text: string) => {
    toastEl.hidden = false;
    toastEl.textContent = text;
    window.clearTimeout(toastTimer);
    toastTimer = window.setTimeout(() => {
      toastEl.hidden = true;
    }, 2200);
  };
  root.querySelector("[data-act=save]")?.addEventListener("click", () => hud.onSave?.());
  root.querySelector("[data-act=load]")?.addEventListener("click", () => hud.onLoad?.());
  const portrait = root.querySelector(".portrait") as HTMLCanvasElement;
  hud.update = (world: World) => paint(root, portrait, world);
  return hud;
}

function paint(root: HTMLElement, portrait: HTMLCanvasElement, world: World): void {
  const player = world.agents.find((agent) => agent.role === "player") ?? world.agents[0];
  const name = root.querySelector(".name") as HTMLElement;
  const mood = root.querySelector(".mood") as HTMLElement;
  const time = root.querySelector(".time") as HTMLElement;
  const phase = root.querySelector(".phase") as HTMLElement;
  name.textContent = player.name;
  mood.textContent = moodLabel(player);
  time.textContent = formatClock(world.clock.minute);
  const place = chunkContaining(player.x, player.z)?.name ?? "Cinder Lane";
  phase.textContent = `${phaseLabel(phaseOf(world.clock.minute))} · Day ${world.clock.day} · ${place}`;
  (root.querySelector(".purse-value") as HTMLElement).textContent = String(Math.floor(player.money));
  drawPortrait(portrait, player.appearance.skin, player.appearance.hairColor, player.appearance.top);

  const needs = root.querySelector(".needs") as HTMLElement;
  needs.innerHTML = NEED_LABELS.map(([key, label]) => {
    const value = Math.round(player.needs[key]);
    return `<label data-need="${key}" class="${value < 28 ? "is-low" : ""}"><span>${label}</span><span class="bar"><span style="width:${value}%"></span></span></label>`;
  }).join("");

  const list = root.querySelector(".bonds") as HTMLElement;
  list.innerHTML = relationshipsFor(world, player.id)
    .map((row) => `<li><span>${row.other.name.split(" ")[0]}</span><em>${bondLabel(row.affinity)}</em></li>`)
    .join("");

  const prompt = root.querySelector(".prompt") as HTMLElement;
  const hint = promptFor(world, player.x, player.z);
  prompt.hidden = hint.length === 0;
  prompt.textContent = hint;
}

function promptFor(world: World, x: number, z: number): string {
  const player = world.agents.find((agent) => agent.role === "player");
  if (player?.action?.type === "shift") {
    const site = workSiteById(player.action.workplaceId);
    if (site) return `On shift · ${site.name} · ${wageOf(site)} marks an hour`;
  }
  let best = WORK_REACH;
  let text = "";
  const site = nearestWorkSite(x, z, WORK_REACH);
  if (site) {
    const distance = siteContains(site, x, z) ? 0 : Math.hypot(site.useX - x, site.useZ - z);
    if (distance <= best) {
      best = distance;
      text = `E · Start shift · ${site.name}`;
    }
  }
  for (const object of world.objects) {
    const distance = Math.min(Math.hypot(object.x - x, object.z - z), Math.hypot(object.useX - x, object.useZ - z));
    if (distance < best) {
      best = distance;
      const verb =
        object.kind === "bed" ? "Rest" : object.kind === "fridge" || object.kind === "cupboard" ? "Eat" : object.kind === "desk" ? "Work" : "Sit";
      text = object.servings === 0 ? `${object.label} is empty` : `E · ${verb} · ${object.label}`;
    }
  }
  for (const agent of world.agents) {
    if (agent.role === "player") continue;
    const distance = Math.hypot(agent.x - x, agent.z - z);
    if (distance < best) {
      best = distance;
      text = `E · Talk with ${agent.name.split(" ")[0]}`;
    }
  }
  return text;
}

function drawPortrait(canvas: HTMLCanvasElement, skin: string, hair: string, top: string): void {
  const ctx = canvas.getContext("2d");
  if (!ctx) return;
  ctx.clearRect(0, 0, 72, 72);
  ctx.fillStyle = "rgba(246, 239, 228, 0.08)";
  ctx.beginPath();
  ctx.arc(36, 36, 32, 0, Math.PI * 2);
  ctx.fill();
  ctx.fillStyle = top;
  ctx.beginPath();
  ctx.arc(36, 62, 22, Math.PI, 0);
  ctx.fill();
  ctx.fillStyle = skin;
  ctx.beginPath();
  ctx.arc(36, 32, 16, 0, Math.PI * 2);
  ctx.fill();
  ctx.fillStyle = hair;
  ctx.beginPath();
  ctx.arc(36, 26, 16, Math.PI, 0);
  ctx.fill();
  ctx.fillStyle = "#243028";
  ctx.beginPath();
  ctx.arc(30, 32, 2, 0, Math.PI * 2);
  ctx.arc(42, 32, 2, 0, Math.PI * 2);
  ctx.fill();
}
