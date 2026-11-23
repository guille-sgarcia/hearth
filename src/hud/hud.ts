import type { Appearance, World } from "../sim/types";
import { formatClock, phaseLabel, phaseOf } from "../sim/time";
import { bondLabel, relationshipsFor } from "../sim/relationships";
import { moodLabel } from "../sim/needs";
import { chunkContaining } from "../sim/layout";

export type Hud = {
  root: HTMLElement;
  update: (world: World) => void;
  toast: (text: string) => void;
  onSave: (() => void) | null;
  onLoad: (() => void) | null;
  onLook: ((patch: Partial<Appearance>) => void) | null;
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
    <aside class="panel look" hidden>
      <h2>Look</h2>
      ${lookGroups()}
    </aside>
    <div class="journal">
      <button type="button" data-act="look">Look</button>
      <button type="button" data-act="save">Save</button>
      <button type="button" data-act="load">Load</button>
    </div>
    <p class="toast" hidden></p>
  `;
  const hud: Hud = { root, update: () => undefined, toast: () => undefined, onSave: null, onLoad: null, onLook: null };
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
  const lookPanel = root.querySelector(".look") as HTMLElement;
  root.querySelector("[data-act=look]")?.addEventListener("click", () => {
    lookPanel.hidden = !lookPanel.hidden;
  });
  lookPanel.addEventListener("click", (event) => {
    const button = (event.target as HTMLElement).closest("button[data-key]") as HTMLButtonElement | null;
    if (!button?.dataset.key || !button.dataset.value) return;
    hud.onLook?.({ [button.dataset.key]: button.dataset.value } as Partial<Appearance>);
  });
  if (new URLSearchParams(window.location.search).has("look")) lookPanel.hidden = false;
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

  const appearance = player.appearance;
  root.querySelectorAll(".look button[data-key]").forEach((node) => {
    const button = node as HTMLButtonElement;
    const key = button.dataset.key as keyof Appearance;
    button.classList.toggle("is-on", appearance[key] === button.dataset.value);
  });

  const prompt = root.querySelector(".prompt") as HTMLElement;
  const hint = promptFor(world, player.x, player.z);
  prompt.hidden = hint.length === 0;
  prompt.textContent = hint;
}

function lookGroups(): string {
  const choice = (key: string, options: [string, string][]) =>
    `<div class="choices">${options.map(([value, label]) => `<button type="button" data-key="${key}" data-value="${value}">${label}</button>`).join("")}</div>`;
  const swatch = (key: string, colors: string[]) =>
    `<div class="choices swatches">${colors.map((color) => `<button type="button" data-key="${key}" data-value="${color}" style="background:${color}" aria-label="${color}"></button>`).join("")}</div>`;
  const row = (title: string, body: string) => `<section><h3>${title}</h3>${body}</section>`;
  return [
    row("Height", choice("height", [["short", "Short"], ["average", "Average"], ["tall", "Tall"]])),
    row("Sex", choice("sex", [["female", "Female"], ["male", "Male"]])),
    row("Fat", choice("fat", [["lean", "Lean"], ["average", "Average"], ["heavy", "Heavy"]])),
    row("Muscle", choice("muscle", [["soft", "Soft"], ["fit", "Fit"], ["muscular", "Muscular"]])),
    row("Shoulders", choice("shoulders", [["narrow", "Narrow"], ["average", "Average"], ["wide", "Wide"]])),
    row("Chest", choice("chest", [["flat", "Flat"], ["average", "Average"], ["full", "Full"]])),
    row("Waist", choice("waist", [["narrow", "Narrow"], ["average", "Average"], ["wide", "Wide"]])),
    row("Hips", choice("hips", [["narrow", "Narrow"], ["average", "Average"], ["wide", "Wide"]])),
    row("Skin", swatch("skin", ["#f0c7a8", "#e0a882", "#c68658", "#8c5a3c", "#5c3b2e"])),
    row("Face", choice("face", [["round", "Round"], ["soft", "Soft"], ["angular", "Angular"]])),
    row("Eyes", choice("eyes", [["narrow", "Narrow"], ["round", "Round"], ["wide", "Wide"]])),
    row("Eye color", swatch("eye", ["#3d6b4f", "#4a6a8a", "#6a4328", "#2a2420"])),
    row("Nose", choice("nose", [["button", "Button"], ["straight", "Straight"], ["strong", "Strong"]])),
    row("Mouth", choice("mouth", [["small", "Small"], ["soft", "Soft"], ["full", "Full"]])),
    row("Hair", choice("hair", [["bob", "Bob"], ["crop", "Long"], ["waves", "Waves"], ["tie", "Bun"]])),
    row("Hair color", swatch("hairColor", ["#1c1a1a", "#3a2a24", "#6b3a28", "#d8a15a", "#efe6d6"])),
    row("Clothes", choice("clothes", [["tee", "Tee"], ["collar", "Collar"], ["wrap", "Wrap"]])),
    row("Top", swatch("top", ["#c4533a", "#2c3e6b", "#2f6f6a", "#241910", "#f4f1ec"])),
  ].join("");
}

function promptFor(world: World, x: number, z: number): string {
  let best = 2.4;
  let text = "";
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
