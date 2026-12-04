import { offersFor, reservedBy } from "../sim/object-actions";
import type { Agent, World } from "../sim/types";

export type ActionMenu = {
  root: HTMLElement;
  open: (objectId: string) => void;
  close: () => void;
  /** The object whose menu is open, if any. */
  target: () => string | null;
  sync: (world: World, project: (x: number, y: number, z: number) => { x: number; y: number } | null) => void;
};

/**
 * A short list of what one object can do, drawn beside it, plus the uses
 * already waiting. Original layout: a paper card, not a radial menu.
 */
export function createActionMenu(handlers: {
  onChoose: (objectId: string, actionId: string) => void;
  onStop: () => void;
  onDrop: (index: number) => void;
}): ActionMenu {
  const root = document.createElement("div");
  root.className = "action-menu";
  root.hidden = true;
  const queue = document.createElement("div");
  queue.className = "action-queue";
  queue.hidden = true;
  let objectId: string | null = null;
  let menuKey = "";
  let queueKey = "";

  root.addEventListener("click", (event) => {
    const button = event.target instanceof Element ? event.target.closest("button") : null;
    if (!(button instanceof HTMLButtonElement) || !objectId || button.disabled) return;
    const actionId = button.dataset.action;
    if (!actionId) return;
    handlers.onChoose(objectId, actionId);
    close();
  });
  queue.addEventListener("click", (event) => {
    const button = event.target instanceof Element ? event.target.closest("button") : null;
    if (!(button instanceof HTMLButtonElement)) return;
    if (button.dataset.stop !== undefined) handlers.onStop();
    else if (button.dataset.drop !== undefined) handlers.onDrop(Number(button.dataset.drop));
  });
  window.addEventListener("keydown", (event) => {
    if (event.key === "Escape") close();
  });

  function close(): void {
    objectId = null;
    root.hidden = true;
    menuKey = "";
  }

  function sync(world: World, project: (x: number, y: number, z: number) => { x: number; y: number } | null): void {
    paintQueue(world);
    if (!objectId) return;
    const object = world.objects.find((item) => item.id === objectId);
    const player = world.agents.find((agent) => agent.role === "player");
    if (!object || !player) {
      close();
      return;
    }
    const box = screenBox(object, project);
    if (!box) {
      root.hidden = true;
      return;
    }
    root.hidden = false;
    const margin = 8;
    const gap = 22;
    const width = 188;
    let left = box.right + gap;
    if (left + width > window.innerWidth - margin) left = box.left - width - gap;
    const top = Math.min(window.innerHeight - 180, Math.max(margin, box.top));
    root.style.left = `${Math.max(margin, left)}px`;
    root.style.top = `${top}px`;

    const taken = reservedBy(world, object.id, player.id);
    const offers = offersFor(object);
    const key = `${object.id}:${taken}:${object.servings}:${object.lit}:${offers.map((item) => item.id).join()}`;
    if (key === menuKey) return;
    menuKey = key;
    const note = taken ? "Someone is already there" : object.servings === 0 ? "Nothing left in it" : "";
    root.replaceChildren();
    const title = document.createElement("h3");
    title.textContent = object.label;
    root.append(title);
    if (note) {
      const line = document.createElement("p");
      line.textContent = note;
      root.append(line);
    }
    for (const offer of offers) {
      const button = document.createElement("button");
      button.type = "button";
      button.dataset.action = offer.id;
      button.textContent = offer.label;
      const empty = offer.verb === "eat" && object.servings !== null && object.servings <= 0;
      button.disabled = taken || empty;
      root.append(button);
    }
  }

  function paintQueue(world: World): void {
    const player = world.agents.find((agent) => agent.role === "player");
    if (!player) {
      queue.hidden = true;
      return;
    }
    const active = activeLabel(player);
    const pending = (player.queue ?? []).map((item) => item.label);
    if (!active && pending.length === 0) {
      queue.hidden = true;
      queueKey = "";
      return;
    }
    queue.hidden = false;
    const key = `${active ?? ""}|${pending.join("|")}`;
    if (key === queueKey) return;
    queueKey = key;
    queue.replaceChildren();
    if (active) {
      const button = document.createElement("button");
      button.type = "button";
      button.dataset.stop = "";
      button.textContent = active;
      button.title = "Stop";
      queue.append(button);
    }
    pending.forEach((label, index) => {
      const button = document.createElement("button");
      button.type = "button";
      button.dataset.drop = String(index);
      button.textContent = label;
      button.title = "Take this off the list";
      queue.append(button);
    });
  }

  return { root: wrap(root, queue), open: (id) => { objectId = id; menuKey = ""; }, close, target: () => objectId, sync };
}

/** Screen bounds of the piece, so the menu sits beside the mesh instead of on it. */
function screenBox(
  object: { x: number; z: number; yaw: number; block: { sx: number; sz: number } | null },
  project: (x: number, y: number, z: number) => { x: number; y: number } | null,
): { left: number; right: number; top: number } | null {
  const hx = Math.max(0.45, (object.block?.sx ?? 0.9) / 2);
  const hz = Math.max(0.45, (object.block?.sz ?? 0.9) / 2);
  const cos = Math.cos(object.yaw);
  const sin = Math.sin(object.yaw);
  let left = Infinity;
  let right = -Infinity;
  let top = Infinity;
  let seen = false;
  for (const [lx, lz] of [[hx, hz], [hx, -hz], [-hx, hz], [-hx, -hz]] as const) {
    const wx = object.x + lx * cos - lz * sin;
    const wz = object.z + lx * sin + lz * cos;
    for (const y of [0.2, 1.05]) {
      const spot = project(wx, y, wz);
      if (!spot) continue;
      seen = true;
      left = Math.min(left, spot.x);
      right = Math.max(right, spot.x);
      top = Math.min(top, spot.y);
    }
  }
  if (!seen) return null;
  return { left, right, top };
}

function wrap(menu: HTMLElement, queue: HTMLElement): HTMLElement {
  const host = document.createElement("div");
  host.className = "action-host";
  host.append(menu, queue);
  return host;
}

function activeLabel(agent: Agent): string | null {
  const action = agent.action;
  if (!action) return null;
  if (action.type === "use") return action.label ?? fallback(action.verb, action.clip);
  if (action.type === "go" && action.next.type === "use") return action.next.label ?? fallback(action.next.verb, action.next.clip);
  return null;
}

function fallback(verb: string, clip?: string): string {
  if (clip === "nap") return "Nap";
  if (verb === "sleep") return "Sleep";
  if (verb === "sit") return "Sit";
  if (verb === "eat") return "Eat";
  if (verb === "watch") return "Watch";
  return "Work";
}
