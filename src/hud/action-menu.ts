import { alreadyListed, stairWay } from "../sim/actions";
import { commuteLabel } from "../sim/commute";
import { activitiesOf, readChannels } from "../sim/channels";
import { offersFor, reservedBy, spotMates, usedBy } from "../sim/object-actions";
import { PERSON_TARGET, socialMenu } from "../sim/social/offers";
import type { Action, Agent, World } from "../sim/types";

/** The id a stair's card goes by, as the picker gives it. */
const STAIR_PREFIX = "stair:";

export type FloorSpot = { x: number; y: number; z: number; story: number };

export type ActionMenu = {
  root: HTMLElement;
  open: (objectId: string) => void;
  /** A one-line card on the floor: Go here. */
  openGround: (spot: FloorSpot) => void;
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
  onGoHere: (x: number, z: number, story: number) => void;
  onStop: () => void;
  /** Stop one household member's trip. The shift does not pay if they had not arrived. */
  onStopAgent?: (agentId: string) => void;
  onDrop: (index: number) => void;
}): ActionMenu {
  const root = document.createElement("div");
  root.className = "action-menu";
  root.hidden = true;
  const queue = document.createElement("div");
  queue.className = "action-queue";
  queue.hidden = true;
  let objectId: string | null = null;
  let ground: FloorSpot | null = null;
  let menuKey = "";
  let queueKey = "";

  root.addEventListener("click", (event) => {
    const button = event.target instanceof Element ? event.target.closest("button") : null;
    if (!(button instanceof HTMLButtonElement) || !objectId || button.disabled) return;
    const actionId = button.dataset.action;
    if (!actionId) return;
    if (ground && actionId === "go") handlers.onGoHere(ground.x, ground.z, ground.story);
    else handlers.onChoose(objectId, actionId);
    close();
  });
  queue.addEventListener("click", (event) => {
    const button = event.target instanceof Element ? event.target.closest("button") : null;
    if (!(button instanceof HTMLButtonElement)) return;
    if (button.dataset.stop !== undefined) {
      const agentId = button.dataset.agent;
      if (agentId && handlers.onStopAgent) handlers.onStopAgent(agentId);
      else handlers.onStop();
    }
    else if (button.dataset.drop !== undefined) handlers.onDrop(Number(button.dataset.drop));
  });
  window.addEventListener("keydown", (event) => {
    if (event.key === "Escape") close();
  });

  function close(): void {
    objectId = null;
    ground = null;
    root.classList.remove("is-here");
    root.hidden = true;
    menuKey = "";
  }

  function sync(world: World, project: (x: number, y: number, z: number) => { x: number; y: number } | null): void {
    paintQueue(world);
    if (ground && objectId === "ground") {
      paintGround(project);
      return;
    }
    if (!objectId) return;
    const player = world.agents.find((agent) => agent.role === "player");
    if (objectId.startsWith(STAIR_PREFIX)) {
      if (player) paintStair(player, objectId, project);
      else close();
      return;
    }
    if (objectId.startsWith(PERSON_TARGET)) {
      if (player) paintPerson(world, player, objectId.slice(PERSON_TARGET.length), project);
      else close();
      return;
    }
    const object = world.objects.find((item) => item.id === objectId);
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
    const holder = taken ? usedBy(world, object.id, player.id) : null;
    const offers = offersFor(object);
    const mine = alreadyListed(world, player, object.id);
    const key = `${object.id}:${object.unreachable}:${taken}:${holder?.id ?? ""}:${mine}:${object.servings}:${object.lit}:${offers.map((item) => item.id).join()}`;
    if (key === menuKey) return;
    menuKey = key;
    const empty = object.servings !== null && object.servings <= 0;
    // Why the uses are greyed out, in words: who has it, or that it is empty.
    const note = object.unreachable
      ? "Nowhere to stand to use it"
      : taken
      ? holder
        ? `${holder.name.split(" ")[0]} ${holderVerb(holder, spotMates(world, object).map((item) => item.id))}`
        : "Someone is already using it"
      : empty
        ? "Nothing left in it for now"
        : mine
          ? "Already on your list"
          : "";
    root.replaceChildren();
    const title = document.createElement("h3");
    title.textContent = object.label;
    root.append(title);
    if (note) {
      const line = document.createElement("p");
      line.className = "action-note";
      line.textContent = note;
      root.append(line);
    }
    for (const offer of offers) {
      const button = document.createElement("button");
      button.type = "button";
      button.dataset.action = offer.id;
      button.textContent = offer.label;
      const hungry = offer.verb === "eat" && empty;
      // A switch is flipped from anywhere; anything else already on the list is not asked twice.
      button.disabled = (offer.light === undefined && (taken || mine || object.unreachable === true)) || hungry;
      if (button.disabled) button.title = hungry && !taken ? "Nothing left in it for now" : note;
      root.append(button);
    }
  }

  /** The card beside a person: what you can ask, given who you both are and what you're doing. */
  function paintPerson(
    world: World,
    player: Agent,
    personId: string,
    project: (x: number, y: number, z: number) => { x: number; y: number } | null,
  ): void {
    const person = world.agents.find((agent) => agent.id === personId);
    const y = (person?.story ?? 0) > 0 ? 4.4 : 1.6;
    const spot = person ? project(person.x, y, person.z) : null;
    if (!person || !spot) {
      root.hidden = true;
      return;
    }
    root.hidden = false;
    root.classList.remove("is-here");
    const margin = 8;
    const width = 188;
    let left = spot.x + 28;
    if (left + width > window.innerWidth - margin) left = spot.x - width - 28;
    root.style.left = `${Math.max(margin, left)}px`;
    root.style.top = `${Math.min(window.innerHeight - 220, Math.max(margin, spot.y - 36))}px`;
    const menu = socialMenu(world, player, person);
    const key = `${person.id}:${menu.note}:${menu.offers.map((item) => item.id).join()}`;
    if (key === menuKey) return;
    menuKey = key;
    root.replaceChildren();
    const title = document.createElement("h3");
    title.textContent = menu.name;
    root.append(title);
    if (menu.note) {
      const line = document.createElement("p");
      line.className = "action-note";
      line.textContent = menu.note;
      root.append(line);
    }
    for (const offer of menu.offers) {
      const button = document.createElement("button");
      button.type = "button";
      button.dataset.action = offer.id;
      button.textContent = offer.label;
      root.append(button);
    }
  }

  /** A small card on the floor itself, with the one offer: walk there. */
  function paintGround(project: (x: number, y: number, z: number) => { x: number; y: number } | null): void {
    if (!ground) return;
    const spot = project(ground.x, ground.y + 0.2, ground.z);
    if (!spot) {
      root.hidden = true;
      return;
    }
    root.hidden = false;
    root.classList.add("is-here");
    const margin = 8;
    const width = 132;
    let left = spot.x + 14;
    if (left + width > window.innerWidth - margin) left = spot.x - width - 14;
    root.style.left = `${Math.max(margin, left)}px`;
    root.style.top = `${Math.min(window.innerHeight - 80, Math.max(margin, spot.y - 18))}px`;
    if (menuKey === "ground") return;
    menuKey = "ground";
    root.replaceChildren();
    const button = document.createElement("button");
    button.type = "button";
    button.dataset.action = "go";
    button.textContent = "Go here";
    root.append(button);
  }

  /** The stairs' card: the one way they go from the floor the person is on. */
  function paintStair(player: Agent, id: string, project: (x: number, y: number, z: number) => { x: number; y: number } | null): void {
    const way = stairWay(player, id.slice(STAIR_PREFIX.length));
    // Beside the end of the stair on the person's own floor (the foot below, the landing above).
    const spot = way ? project(way.here.x, way.here.y + 0.9, way.here.z) : null;
    if (!way || !spot) {
      root.hidden = true;
      return;
    }
    root.hidden = false;
    const margin = 8;
    const width = 188;
    let left = spot.x + 22;
    if (left + width > window.innerWidth - margin) left = spot.x - width - 22;
    root.style.left = `${Math.max(margin, left)}px`;
    root.style.top = `${Math.min(window.innerHeight - 180, Math.max(margin, spot.y - 40))}px`;
    const busy = player.action?.type === "use" || player.action?.type === "shift";
    const key = `${id}:${way.label}:${busy}`;
    if (key === menuKey) return;
    menuKey = key;
    root.replaceChildren();
    const title = document.createElement("h3");
    title.textContent = "Stairs";
    root.append(title);
    const note = busy ? "Stop what you are doing first" : "";
    if (note) {
      const line = document.createElement("p");
      line.className = "action-note";
      line.textContent = note;
      root.append(line);
    }
    const button = document.createElement("button");
    button.type = "button";
    button.dataset.action = "travel";
    button.textContent = way.label;
    button.disabled = busy;
    if (busy) button.title = note;
    root.append(button);
  }

  function paintQueue(world: World): void {
    const player = world.agents.find((agent) => agent.role === "player");
    if (!player) {
      queue.hidden = true;
      return;
    }
    const name = (id: string | null) => (id ? world.objects.find((item) => item.id === id)?.label ?? "" : "");
    const body = readChannels(player);
    const currents = [body.posture, body.hands, body.attention]
      .map((action) => (action ? describeRunning(world, player, action, name) : null))
      .filter((item): item is { label: string; place: string; stage: string } => item !== null);
    const pending = (player.queue ?? []).map((item) => ({ label: item.label, place: name(item.objectId) }));
    const trips = world.agents
      .filter((agent) => agent.id !== player.id)
      .flatMap((agent) => {
        const action = agent.channels?.posture ?? agent.action;
        const label = action ? commuteLabel(action) : null;
        return label ? [{ id: agent.id, label, who: agent.name.split(" ")[0] }] : [];
      });
    if (currents.length === 0 && pending.length === 0 && trips.length === 0) {
      queue.hidden = true;
      queueKey = "";
      queue.replaceChildren();
      return;
    }
    queue.hidden = false;
    const key = `${currents.map((item) => `${item.label}@${item.place}:${item.stage}`).join("+")}|${pending.map((item) => `${item.label}@${item.place}`).join("|")}|${trips.map((item) => item.id + item.label).join(",")}`;
    if (key === queueKey) return;
    queueKey = key;
    queue.replaceChildren();
    for (const current of currents) {
      const button = pill(current.label, current.place);
      button.dataset.stop = "";
      button.dataset.agent = player.id;
      // Getting up already: the pill stays until they are on their feet, but there is no Stop.
      const leaving = current.stage === "exit";
      button.disabled = leaving;
      button.title = leaving ? "Getting up" : current.stage === "walk" || current.stage === "ride" ? "Stop the trip" : current.stage === "talk" ? "End the chat" : "Stop";
      queue.append(button);
    }
    for (const trip of trips) {
      const button = pill(trip.label, trip.who);
      button.dataset.stop = "";
      button.dataset.agent = trip.id;
      button.title = "Stop the trip. Leaving before they arrive means the shift will not pay.";
      queue.append(button);
    }
    pending.forEach((item, index) => {
      const button = pill(item.label, item.place);
      button.dataset.drop = String(index);
      button.title = "Take this off the list";
      queue.append(button);
    });
  }

  function pill(label: string, place: string): HTMLButtonElement {
    const button = document.createElement("button");
    button.type = "button";
    const what = document.createElement("span");
    what.textContent = label;
    button.append(what);
    if (place && place !== label) {
      const where = document.createElement("small");
      where.textContent = place;
      button.append(where);
    }
    return button;
  }

  return {
    root: wrap(root, queue),
    open: (id) => {
      objectId = id;
      ground = null;
      root.classList.remove("is-here");
      menuKey = "";
    },
    openGround: (spot) => {
      objectId = "ground";
      ground = spot;
      menuKey = "";
    },
    close,
    target: () => objectId,
    sync,
  };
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

/** What the person is doing to the one who asks: using it, or on their way to it (or its spot). */
function holderVerb(holder: Agent, ids: readonly string[]): string {
  for (const action of activitiesOf(holder)) {
    if (action.type === "use" && ids.includes(action.objectId)) return "is using it";
    if (action.type === "go" && action.next.type === "use" && ids.includes(action.next.objectId)) return "is on the way to it";
  }
  if (holder.queue?.some((item) => ids.includes(item.objectId))) return "is about to use it";
  return "is using it";
}

function describeRunning(
  world: World,
  agent: Agent,
  action: Action,
  name: (id: string | null) => string,
): { label: string; place: string; stage: string } | null {
  const trip = commuteLabel(action);
  if (trip) return { label: trip, place: "", stage: action.type === "ride" ? "ride" : "walk" };
  if (action.type === "talk") {
    const partner = world.agents.find((item) => item.id === action.partnerId);
    return { label: "Chat", place: partner?.name.split(" ")[0] ?? "", stage: "talk" };
  }
  if (action.type === "go" && action.next.type === "idle") {
    const last = action.waypoints[action.waypoints.length - 1];
    const story = agent.story ?? 0;
    if (last?.story !== undefined && last.story !== story) {
      return { label: last.story > story ? "Go upstairs" : "Go downstairs", place: "", stage: "walk" };
    }
    if (action.next.label) return { label: action.next.label, place: "", stage: "walk" };
    return null;
  }
  if (action.type === "go" && action.next.type === "use") {
    return { label: action.next.label ?? fallback(action.next.verb, action.next.clip), place: name(action.next.objectId), stage: "walk" };
  }
  if (action.type === "use") return { label: action.label ?? fallback(action.verb, action.clip), place: name(action.objectId), stage: action.stage ?? "hold" };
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
