import type { Agent, Appearance, World } from "../sim/types";
import { lifeStageOf, stageLabel, yearsOf } from "../sim/aging";
import { blockToneLabel } from "../sim/block";
import { weekdayName } from "../sim/calendar";
import { PACE_SCALE, formatClock, matchingPace, phaseLabel, phaseOf } from "../sim/time";
import { describeBond } from "../sim/social/model";
import { weatherAt } from "../sim/weather";
import { relationshipsFor } from "../sim/relationships";
import { moodLabel, shownNeedIds, shownNeedValue, type ShownNeed } from "../sim/needs";
import { chunkContaining } from "../sim/layout";
import { offersFor, reservedBy } from "../sim/object-actions";
import { createPicturePanel } from "./picture";
import type { GraphicsSettings } from "../view/graphics";
import { dutyView, type Attendance, type DutyOrder } from "../sim/duties";
import { nearestHostDoor, switchHousehold } from "../sim/households";
import { jobFor, moneyModeOf, setMoneyMode } from "../sim/jobs";
import { purchaseMarks, rentMarks, rentNote, rentPeriodLabel } from "../sim/housing";
import { insideWorkplace, nearestWorkSite, WORK_REACH, WORK_SITES, workSiteById } from "../sim/workplaces";
import { OCCASIONS, OCCASION_LABELS, type Occasion, type Wearing } from "../sim/look/types";

export type Hud = {
  root: HTMLElement;
  update: (world: World) => void;
  toast: (text: string) => void;
  onSave: (() => void) | null;
  onLoad: (() => void) | null;
  onPace: ((scale: number) => void) | null;
  /** The portrait canvas. Once `livePortrait` is set, the HUD stops drawing on it. */
  portrait: HTMLCanvasElement;
  livePortrait: boolean;
  /** Open the person creator on a household member (null: the player). */
  onMakeOver: ((agentId: string | null) => void) | null;
  /** Have a household member change into an occasion's outfit now. */
  onChangeInto: ((agentId: string, occasion: Occasion) => void) | null;
  /** Buy the home the player lives in, or go back to renting it. */
  onTenure: (() => void) | null;
  /** Play the other household. The city stays loaded. */
  onSwitchHome: (() => void) | null;
  /** Show or hide the whole HUD (the creator hides it). */
  setHidden: (hidden: boolean) => void;
  /** Picture settings changed. */
  onGraphics: ((settings: GraphicsSettings) => void) | null;
  /** Camera follows the selected person. */
  onFollow: ((on: boolean) => void) | null;
  /** Look at the ground floor (0) or the upper floor (1). */
  onFloor: ((story: number) => void) | null;
  /** How much of the walls stay up: the usual cut, hidden, or shown. */
  onWalls: ((mode: "cut" | "down" | "up") => void) | null;
  /** The Follow button, when the camera is panned free or brought back. */
  setFollow: (on: boolean) => void;
  /** A workplace board: follow, assign, leave it, watch, skip, or choose. */
  onDuty: ((order: DutyOrder) => void) | null;
  /** The HUD changed the window's world directly (money mode, the played home): the sim must be sent it. */
  onWorldChanged: (() => void) | null;
};

/** Pop-up menus of the HUD. Opening one closes the others; Escape closes them all. */
const popups: ((open: boolean) => void)[] = [];
function closePopups(except?: (open: boolean) => void): void {
  for (const toggle of popups) if (toggle !== except) toggle(false);
}

const NEED_ROWS: Record<ShownNeed, [string, string]> = {
  hunger: ["Hunger", "#3c9a62"],
  energy: ["Energy", "#c4922a"],
  fun: ["Fun", "#d36b8a"],
  hygiene: ["Hygiene", "#4c86c8"],
  social: ["Social", "#c47a3a"],
  purpose: ["Purpose", "#6a8f3a"],
  comfort: ["Comfort", "#8a6a4a"],
};

const HOLD_GLYPH = `<svg viewBox="0 0 24 24" aria-hidden="true"><rect x="7" y="5" width="3.2" height="14" rx="1.1" fill="currentColor"/><rect x="13.8" y="5" width="3.2" height="14" rx="1.1" fill="currentColor"/></svg>`;

/** Sum of the marks already stored on each member. Does not move money. */
export function householdMarks(world: World, agentId: string): { household: string; marks: number } {
  const agent = world.agents.find((person) => person.id === agentId);
  const home = world.households.find((item) => item.id === agent?.householdId || item.memberIds.includes(agentId));
  const ids = new Set(home?.memberIds ?? (agent ? [agent.id] : []));
  // A household on the economy shares one purse; every member mirrors it.
  const shared = world.economy?.households.find((item) => item.id === home?.id);
  const marks = shared
    ? shared.marks
    : world.agents.reduce((sum, person) => (ids.has(person.id) ? sum + person.money : sum), 0);
  return { household: home?.name ?? "Household", marks: Math.floor(marks) };
}

export function createHud(): Hud {
  const root = document.createElement("div");
  root.className = "hud";
  root.innerHTML = `
    <div class="shelf">
      <section class="who" aria-label="Household">
        <div class="mood-word"></div>
        <div class="portrait-col">
          <canvas class="portrait" width="180" height="240"></canvas>
          <div class="funds">
            <span class="coin" aria-hidden="true"></span>
            <span class="purse-value"></span>
          </div>
        </div>
        <div class="identity">
          <div class="name"></div>
          <div class="job"></div>
          <div class="purse-label"></div>
          <div class="rent-note" hidden></div>
          <div class="home-row">
            <button type="button" data-act="tenure"></button>
            <button type="button" data-act="switch-home"></button>
          </div>
          <div class="needs"></div>
        </div>
      </section>
      <section class="timebar" aria-label="Time">
        <div class="paces">
          <button type="button" data-pace="0" aria-label="Hold the day">${HOLD_GLYPH}</button>
          <button type="button" data-pace="1" aria-label="Day pace">1</button>
          <button type="button" data-pace="2" aria-label="Hurry">2</button>
          <button type="button" data-pace="3" aria-label="Rush">3</button>
        </div>
        <div class="clock">
          <div class="time"></div>
          <div class="phase"></div>
          <div class="lane"></div>
        </div>
        <div class="glance" aria-label="Camera">
          <button type="button" data-cam="follow" aria-pressed="true">Follow</button>
          <button type="button" data-cam="floor">Upper</button>
          <button type="button" data-cam="walls" data-mode="cut">Cut</button>
        </div>
      </section>
      <aside class="side" aria-label="Bonds">
        <h2>Bonds</h2>
        <ul class="bonds"></ul>
        <div class="journal">
          <button type="button" data-act="homes" aria-haspopup="menu" aria-expanded="false">Homes</button>
          <button type="button" data-act="money">Tracked money</button>
          <button type="button" data-act="makeover">Make over</button>
          <button type="button" data-act="people" aria-haspopup="menu" aria-expanded="false">People</button>
          <button type="button" data-act="picture">Picture</button>
          <button type="button" data-act="save">Save</button>
          <button type="button" data-act="load">Load</button>
        </div>
      </aside>
    </div>
    <section class="duty" hidden></section>
    <p class="prompt" hidden></p>
    <p class="toast" role="status" aria-live="polite" hidden></p>
    <div class="people-menu" role="menu" aria-label="Household" hidden></div>
    <div class="homes-menu" role="menu" aria-label="Homes" hidden></div>
  `;
  const hud: Hud = {
    root,
    portrait: root.querySelector(".portrait") as HTMLCanvasElement,
    livePortrait: false,
    update: () => undefined,
    toast: () => undefined,
    onSave: null,
    onLoad: null,
    onPace: null,
    onMakeOver: null,
    onChangeInto: null,
    onFollow: null,
    onFloor: null,
    onWalls: null,
    setFollow: () => undefined,
    onTenure: null,
    onSwitchHome: null,
    setHidden: (hidden) => {
      root.style.display = hidden ? "none" : "";
    },
    onGraphics: null,
    onDuty: null,
    onWorldChanged: null,
  };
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
  const makeOver = root.querySelector("[data-act=makeover]") as HTMLButtonElement;
  makeOver.addEventListener("click", () => hud.onMakeOver?.(null));
  let lastWorld: World | null = null;
  const people = createPeopleMenu(root, () => lastWorld, hud);
  const homes = createHomesMenu(root, () => lastWorld, hud);
  const picture = createPicturePanel();
  root.appendChild(picture.root);
  picture.onChange = (settings) => hud.onGraphics?.(settings);
  const showPicture = (open: boolean) => {
    if (open) closePopups(showPicture);
    picture.toggle(open);
  };
  popups.push(showPicture);
  root.querySelector("[data-act=picture]")?.addEventListener("click", () => showPicture(picture.root.hidden));
  // Escape closes whatever pop-up is open, wherever the focus is.
  document.addEventListener("keydown", (event) => {
    if (event.key === "Escape") closePopups();
  });
  if (new URLSearchParams(window.location.search).has("picture")) window.setTimeout(() => picture.toggle(true), 0);
  root.querySelector("[data-act=money]")?.addEventListener("click", () => {
    if (!lastWorld) return;
    const next = moneyModeOf(lastWorld) === "tracked" ? "simple" : "tracked";
    setMoneyMode(lastWorld, next);
    hud.onWorldChanged?.();
    hud.toast(next === "simple" ? "Simple money: one purse" : "Tracked money: paid at the workplace");
  });
  root.addEventListener("click", (event) => {
    const button = (event.target as HTMLElement | null)?.closest("button");
    if (!button || !root.querySelector(".duty")?.contains(button)) return;
    event.stopPropagation();
    const order = dutyOrderFrom(button);
    if (!order) return;
    hud.onDuty?.(order);
  });
  root.querySelector("[data-act=save]")?.addEventListener("click", () => hud.onSave?.());
  root.querySelector("[data-act=load]")?.addEventListener("click", () => hud.onLoad?.());
  const followBtn = root.querySelector<HTMLButtonElement>("[data-cam=follow]")!;
  const floorBtn = root.querySelector<HTMLButtonElement>("[data-cam=floor]")!;
  const wallsBtn = root.querySelector<HTMLButtonElement>("[data-cam=walls]")!;
  const WALLS = ["cut", "down", "up"] as const;
  const WALL_LABEL = { cut: "Cut", down: "Hide", up: "Show" } as const;
  hud.setFollow = (on) => {
    followBtn.setAttribute("aria-pressed", on ? "true" : "false");
    if (on) floorBtn.textContent = "Upper";
  };
  followBtn.addEventListener("click", () => {
    const on = followBtn.getAttribute("aria-pressed") !== "true";
    hud.setFollow(on);
    hud.onFollow?.(on);
  });
  floorBtn.addEventListener("click", () => {
    const story = floorBtn.textContent === "Upper" ? 1 : 0;
    floorBtn.textContent = story === 1 ? "Ground" : "Upper";
    hud.setFollow(false);
    hud.onFloor?.(story);
  });
  wallsBtn.addEventListener("click", () => {
    const now = wallsBtn.dataset.mode === "down" || wallsBtn.dataset.mode === "up" ? wallsBtn.dataset.mode : "cut";
    const next = WALLS[(WALLS.indexOf(now) + 1) % WALLS.length];
    wallsBtn.dataset.mode = next;
    wallsBtn.textContent = WALL_LABEL[next];
    hud.onWalls?.(next);
  });
  root.querySelector("[data-act=tenure]")?.addEventListener("click", () => hud.onTenure?.());
  root.querySelector("[data-act=switch-home]")?.addEventListener("click", () => hud.onSwitchHome?.());
  root.querySelectorAll<HTMLButtonElement>("[data-pace]").forEach((button) => {
    button.addEventListener("click", () => {
      const index = Number(button.dataset.pace);
      const scale = PACE_SCALE[index];
      if (scale === undefined) return;
      hud.onPace?.(scale);
    });
  });
  const portrait = root.querySelector(".portrait") as HTMLCanvasElement;
  hud.update = (world: World) => {
    lastWorld = world;
    if (root.style.display === "none") return;
    paint(root, hud.livePortrait ? null : portrait, world);
    paintDuty(root, world);
    people.refresh();
    homes.refresh();
  };
  return hud;
}

/** What a member wears now, once agents carry it (look v2). */
function wearingOf(agent: Agent): Wearing | undefined {
  return (agent as Agent & { wearing?: Wearing }).wearing;
}

/**
 * The household menu: every member of the player's household, each with "Change look" (opens the
 * creator on them) and "Change into" (an occasion's outfit, now).
 */
function createPeopleMenu(root: HTMLElement, world: () => World | null, hud: Hud): { refresh: () => void } {
  const button = root.querySelector("[data-act=people]") as HTMLButtonElement;
  const menu = root.querySelector(".people-menu") as HTMLElement;
  Object.assign(menu.style, {
    position: "absolute", right: "16px", bottom: "92px", zIndex: "5", pointerEvents: "auto",
    padding: "12px 14px", borderRadius: "14px", background: "rgba(250, 246, 240, 0.97)", boxShadow: "0 8px 28px rgba(28, 22, 18, 0.18)",
    maxHeight: "60vh", overflow: "auto", maxWidth: "calc(100vw - 32px)", font: "12px/1.3 system-ui, sans-serif", color: "#2a211c",
  } satisfies Partial<CSSStyleDeclaration>);
  let key = "";
  const membersOf = (w: World): Agent[] => {
    const player = w.agents.find((agent) => agent.role === "player") ?? w.agents[0];
    const home = w.households.find((h) => h.id === player?.householdId);
    const ids = home?.memberIds ?? (player ? [player.id] : []);
    return ids.map((id) => w.agents.find((agent) => agent.id === id)).filter((agent): agent is Agent => !!agent);
  };
  const membersKey = (w: World): string => membersOf(w).map((agent) => `${agent.id}:${agent.name}:${wearingOf(agent)?.occasion ?? ""}`).join("|");
  const pill = "border:1px solid rgba(42,33,28,.18);background:#fffaf3;border-radius:999px;padding:3px 9px;font:inherit;cursor:pointer;color:inherit";
  const draw = (): void => {
    const w = world();
    if (!w) return;
    menu.innerHTML = membersOf(w).map((agent) => {
      const now = wearingOf(agent);
      return `<section data-agent="${agent.id}" style="display:grid;gap:5px;margin:0 0 10px">
        <div><strong>${escapeHtml(agent.name)}</strong>${now ? ` <em style="opacity:.6;font-style:normal">· ${OCCASION_LABELS[now.occasion]}</em>` : ""}</div>
        <div><button type="button" role="menuitem" data-person="look" style="${pill}">Change look</button></div>
        <div role="group" aria-label="Change into" style="display:flex;flex-wrap:wrap;gap:4px;align-items:center">
          <span style="opacity:.6">Change into</span>
          ${OCCASIONS.map((o) => `<button type="button" role="menuitem" data-into="${o}" aria-pressed="${now?.occasion === o}" style="${pill}">${OCCASION_LABELS[o]}</button>`).join("")}
        </div>
      </section>`;
    }).join("");
    key = membersKey(w);
  };
  const toggle = (open: boolean): void => {
    if (open) closePopups(toggle);
    menu.hidden = !open;
    button.setAttribute("aria-expanded", String(open));
    if (open) draw();
  };
  popups.push(toggle);
  button.addEventListener("click", (event) => {
    event.stopPropagation();
    toggle(menu.hidden);
  });
  menu.addEventListener("click", (event) => {
    event.stopPropagation();
    const target = (event.target as HTMLElement).closest<HTMLButtonElement>("button");
    const agentId = target?.closest<HTMLElement>("[data-agent]")?.dataset.agent;
    if (!target || !agentId) return;
    if (target.dataset.person === "look") {
      toggle(false);
      hud.onMakeOver?.(agentId);
    } else if (target.dataset.into) {
      hud.onChangeInto?.(agentId, target.dataset.into as Occasion);
      draw();
    }
  });
  menu.addEventListener("keydown", (event) => {
    event.stopPropagation();
    if (event.key === "Escape") toggle(false);
  });
  document.addEventListener("click", () => {
    if (!menu.hidden) toggle(false);
  });
  return {
    refresh() {
      const w = world();
      if (!menu.hidden && w && membersKey(w) !== key) draw();
    },
  };
}

/** Every household on the lane. Choosing one plays that home, in the same street. */
function createHomesMenu(root: HTMLElement, world: () => World | null, hud: Hud): { refresh: () => void } {
  const button = root.querySelector("[data-act=homes]") as HTMLButtonElement;
  const menu = root.querySelector(".homes-menu") as HTMLElement;
  Object.assign(menu.style, {
    position: "absolute", right: "16px", bottom: "92px", zIndex: "5", pointerEvents: "auto",
    padding: "12px 14px", borderRadius: "14px", background: "rgba(250, 246, 240, 0.97)", boxShadow: "0 8px 28px rgba(28, 22, 18, 0.18)",
    font: "12px/1.3 system-ui, sans-serif", color: "#2a211c", display: "grid", gap: "6px",
  } satisfies Partial<CSSStyleDeclaration>);
  const pill = "border:1px solid rgba(42,33,28,.18);background:#fffaf3;border-radius:999px;padding:4px 10px;font:inherit;cursor:pointer;color:inherit;text-align:left";
  let key = "";
  const draw = (): void => {
    const w = world();
    if (!w) return;
    const played = w.agents.find((agent) => agent.role === "player")?.householdId;
    menu.innerHTML = w.households.map((home) => {
      const on = home.id === played;
      return `<button type="button" role="menuitem" data-home="${home.id}" aria-pressed="${on}" style="${pill}${on ? ";font-weight:700" : ""}">${escapeHtml(home.name)}</button>`;
    }).join("");
    key = w.households.map((home) => `${home.id}:${home.id === played}`).join("|");
  };
  const toggle = (open: boolean): void => {
    if (open) closePopups(toggle);
    menu.hidden = !open;
    button.setAttribute("aria-expanded", String(open));
    if (open) draw();
  };
  popups.push(toggle);
  button.addEventListener("click", (event) => {
    event.stopPropagation();
    toggle(menu.hidden);
  });
  menu.addEventListener("click", (event) => {
    event.stopPropagation();
    const target = (event.target as HTMLElement).closest<HTMLButtonElement>("button");
    const homeId = target?.dataset.home;
    const w = world();
    if (!w || !homeId) return;
    const played = switchHousehold(w, homeId);
    toggle(false);
    if (played) hud.onWorldChanged?.();
    if (played) hud.toast(`Playing ${played.name.split(" ")[0]} at ${householdByName(w, homeId)}`);
  });
  menu.addEventListener("keydown", (event) => {
    event.stopPropagation();
    if (event.key === "Escape") toggle(false);
  });
  document.addEventListener("click", () => {
    if (!menu.hidden) toggle(false);
  });
  return {
    refresh() {
      const w = world();
      if (!w) return;
      const played = w.agents.find((agent) => agent.role === "player")?.householdId;
      const next = w.households.map((home) => `${home.id}:${home.id === played}`).join("|");
      if (!menu.hidden && next !== key) draw();
    },
  };
}

function householdByName(world: World, id: string): string {
  return world.households.find((home) => home.id === id)?.name ?? "home";
}

function escapeHtml(text: string): string {
  return text.replace(/[&<>"]/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" })[c] ?? c);
}

const DUTY_MODES: { id: Attendance; label: string; hint: string }[] = [
  { id: "follow", label: "Follow", hint: "Follow the shift" },
  { id: "assign", label: "Step in", hint: "Assign an objective and step in" },
  { id: "alone", label: "Alone", hint: "Let them work alone" },
  { id: "watch", label: "Watch", hint: "Watch" },
];

let dutyPick: string | null = null;
let dutyShown = "";
let dutyStamp = "";
let dutyHere = "";

function dutyOrderFrom(button: HTMLButtonElement): DutyOrder | null {
  const kind = button.dataset.duty;
  const workplaceId = button.dataset.place || dutyShown;
  if (!workplaceId) return null;
  if (kind === "prev" || kind === "next") {
    const ids = WORK_SITES.map((site) => site.id);
    const index = Math.max(0, ids.indexOf(dutyShown));
    const step = kind === "next" ? 1 : -1;
    dutyPick = ids[(index + step + ids.length) % ids.length];
    dutyStamp = "";
    return null;
  }
  if (kind === "attend" && button.dataset.mode) {
    return { kind: "attend", workplaceId, attendance: button.dataset.mode as Attendance };
  }
  if (kind === "skip") return { kind: "skip", workplaceId };
  if (kind === "choose" && button.dataset.choice) return { kind: "choose", workplaceId, choiceId: button.dataset.choice };
  return null;
}

function shownDutyId(world: World, player: Agent): string | null {
  const onShift = player.action?.type === "shift" ? player.action.workplaceId : null;
  const inside = insideWorkplace(player.x, player.z)?.id ?? null;
  const here = onShift ?? inside ?? "";
  if (here !== dutyHere) {
    dutyHere = here;
    if (here) dutyPick = here;
  }
  if (dutyPick && workSiteById(dutyPick)) return dutyPick;
  if (here) return here;
  const minute = ((world.clock.minute % 1440) + 1440) % 1440;
  if (minute >= 5 * 60 && minute < 19 * 60) return WORK_SITES[0]?.id ?? null;
  return null;
}

function paintDuty(root: HTMLElement, world: World): void {
  const panel = root.querySelector(".duty") as HTMLElement | null;
  if (!panel) return;
  const player = world.agents.find((agent) => agent.role === "player") ?? world.agents[0];
  const id = player ? shownDutyId(world, player) : null;
  const view = id ? dutyView(world, id) : null;
  if (!view) {
    dutyStamp = "";
    dutyShown = "";
    panel.hidden = true;
    return;
  }
  const stamp = [
    view.workplaceId,
    view.demand,
    view.attendance,
    view.routineDone ? "1" : "0",
    view.choice ?? "",
    view.running ? "1" : "0",
    view.open ? "1" : "0",
    view.faces.map((face) => face.name).join(","),
    view.laid ?? "",
  ].join("|");
  dutyShown = view.workplaceId;
  if (stamp === dutyStamp && !panel.hidden) return;
  dutyStamp = stamp;
  panel.hidden = false;
  const who = view.faces.map((face) => `${face.name}, ${face.role}`).join(" · ");
  const stance =
    view.attendance === "alone"
      ? "running without you"
      : view.attendance === "watch"
        ? "you are watching"
        : view.attendance === "assign"
          ? "you stepped in"
          : "you are on the shift";
  const state = [view.open ? "Open" : "Closed", stance, view.routineDone ? `${view.routine} is done` : view.routine].join(" · ");
  const modes = DUTY_MODES.map((mode) => {
    const pressed = view.attendance === mode.id ? "true" : "false";
    return `<button type="button" data-duty="attend" data-place="${view.workplaceId}" data-mode="${mode.id}" aria-pressed="${pressed}" title="${escapeHtml(mode.hint)}">${mode.label}</button>`;
  }).join("");
  const choices = view.choices.map((choice) => {
    const pressed = view.choice === choice.id ? "true" : "false";
    return `<button type="button" data-duty="choose" data-place="${view.workplaceId}" data-choice="${choice.id}" aria-pressed="${pressed}">${escapeHtml(choice.label)}</button>`;
  }).join("");
  const skip = view.routineDone
    ? ""
    : `<button type="button" data-duty="skip" data-place="${view.workplaceId}">Skip ${escapeHtml(view.routine.toLowerCase())}</button>`;
  panel.innerHTML = `
    <div class="duty-nav">
      <button type="button" data-duty="prev" aria-label="Previous workplace">‹</button>
      <h2>${escapeHtml(view.name)}</h2>
      <button type="button" data-duty="next" aria-label="Next workplace">›</button>
    </div>
    <p class="duty-demand">${escapeHtml(view.demand)}</p>
    <p class="duty-who">${escapeHtml(who)}</p>
    <p class="duty-state">${escapeHtml(state)}</p>
    <div class="duty-modes">${modes}</div>
    <div class="duty-choices">${choices}</div>
    ${skip}
  `;
}

function paint(root: HTMLElement, portrait: HTMLCanvasElement | null, world: World): void {
  const player = world.agents.find((agent) => agent.role === "player") ?? world.agents[0];
  const name = root.querySelector(".name") as HTMLElement;
  const moodWord = root.querySelector(".mood-word") as HTMLElement;
  const time = root.querySelector(".time") as HTMLElement;
  const phase = root.querySelector(".phase") as HTMLElement;
  const lane = root.querySelector(".lane") as HTMLElement;
  const mood = moodLabel(player);
  name.textContent = player.name;
  const jobLine = root.querySelector(".job") as HTMLElement | null;
  const ownJob = jobFor(player.id);
  const ownDuty = ownJob ? dutyView(world, ownJob.workplaceId) : null;
  if (jobLine) {
    const picked = ownDuty?.choices.find((choice) => choice.id === ownDuty.choice);
    jobLine.textContent = ownDuty ? (picked ? `${ownDuty.name} · ${picked.label}` : `${ownDuty.name} · choose the shift`) : "";
  }
  const moneyButton = root.querySelector("[data-act=money]") as HTMLButtonElement | null;
  if (moneyButton) moneyButton.textContent = moneyModeOf(world) === "tracked" ? "Simple money" : "Tracked money";
  moodWord.textContent = mood;
  moodWord.style.color = moodTone(mood);
  time.textContent = formatClock(world.clock.minute);
  const place = chunkContaining(player.x, player.z)?.name ?? "Cinder Lane";
  const sky = weatherAt(world.seed, world.clock.day, world.clock.minute);
  phase.textContent = `${weekdayName(world.clock.day)} · ${phaseLabel(phaseOf(world.clock.minute))} · ${sky.label} · Day ${world.clock.day} · ${place}`;
  const stage = stageLabel(player.lifeStage ?? lifeStageOf(yearsOf(player)));
  lane.textContent = world.neighborhood ? `${stage} · ${blockToneLabel(world.neighborhood.bustle)}` : stage;

  const purse = householdMarks(world, player.id);
  const funds = root.querySelector(".funds") as HTMLElement;
  const home = world.households.find((item) => item.id === player.householdId);
  const owned = home?.tenure === "own";
  const cadence = rentPeriodLabel(world.economy?.rentPeriodSimSeconds ?? 0);
  const rent = home ? rentMarks(home.homeChunkId) : 0;
  const billed = world.economy?.households.find((item) => item.id === home?.id)?.weeklyRentMarks ?? rent;
  const price = home ? purchaseMarks(home.homeChunkId) : 0;
  const due = home ? rentNote(world, home.id) : "";
  funds.setAttribute("aria-label", due ? `${purse.household} funds ${purse.marks}. ${due}` : `${purse.household} funds ${purse.marks}`);
  (root.querySelector(".purse-label") as HTMLElement).textContent = owned
    ? `${purse.household} · owns`
    : `${purse.household} · rents ${billed} ${cadence}`;
  const note = root.querySelector(".rent-note") as HTMLElement;
  note.hidden = due.length === 0;
  note.textContent = due;
  (root.querySelector(".purse-value") as HTMLElement).textContent = String(purse.marks);
  const tenureButton = root.querySelector("[data-act=tenure]") as HTMLButtonElement;
  tenureButton.textContent = owned ? `Rent · ${rent} ${cadence}` : `Buy · ${price}`;
  const other = world.households.find((item) => item.id !== player.householdId);
  const switchButton = root.querySelector("[data-act=switch-home]") as HTMLButtonElement;
  switchButton.hidden = !other;
  switchButton.textContent = other ? `Play ${other.name.replace(/ House$/, "")}` : "";
  if (portrait) drawPortrait(portrait, player.appearance);

  const active = matchingPace(world.clock.timeScale);
  root.querySelectorAll<HTMLButtonElement>("[data-pace]").forEach((button) => {
    button.setAttribute("aria-pressed", Number(button.dataset.pace) === active ? "true" : "false");
  });

  const needs = root.querySelector(".needs") as HTMLElement;
  // Rebuilt only when a shown value changes: reparsed every frame, the page did needless layout work
  // and a hover title never lasted long enough to show.
  const needsHtml = shownNeedIds(player).map((key) => {
    const [label, tone] = NEED_ROWS[key];
    const value = Math.round(shownNeedValue(player, key));
    const low = value < 28;
    const color = low ? "#c4543a" : tone;
    return `<div class="need${low ? " is-low" : ""}" data-need="${key}">
      <span class="need-name">${label}</span>
      <span class="meter" role="img" aria-label="${label} ${value}"><span class="meter-fill" style="width:${value}%;background:${color}"></span></span>
    </div>`;
  }).join("");
  if (shown.get(needs) !== needsHtml) {
    shown.set(needs, needsHtml);
    needs.innerHTML = needsHtml;
  }

  const list = root.querySelector(".bonds") as HTMLElement;
  const bondsHtml = relationshipsFor(world, player.id)
    .map((row) => {
      const bond = describeBond(world, player.id, row.other.id);
      // (Names come from the creator and from saves: never markup.)
      return `<li><span>${escapeHtml(row.other.name.split(" ")[0])}</span><em title="${escapeHtml(bond.title)}">${escapeHtml(bond.word)}</em></li>`;
    })
    .join("");
  if (shown.get(list) !== bondsHtml) {
    shown.set(list, bondsHtml);
    list.innerHTML = bondsHtml;
  }

  const prompt = root.querySelector(".prompt") as HTMLElement;
  const hint = promptFor(world, player);
  prompt.hidden = hint.length === 0;
  prompt.textContent = hint;
}

/** What each rebuilt part of the HUD last showed. */
const shown = new WeakMap<Element, string>();

function moodTone(label: string): string {
  if (label === "Content") return "#2f8a52";
  if (label === "Steady") return "#8a7344";
  return "#b5523a";
}

/** What E does from where the player stands: the same pick startPlayerUse makes. Quiet while busy. */
export function promptFor(world: World, player: Agent): string {
  const { x, z } = player;
  const ownJob = jobFor(player.id);
  if (player.action?.type === "shift") {
    const view = dutyView(world, player.action.workplaceId);
    if (view) {
      const picked = view.choices.find((choice) => choice.id === view.choice);
      return picked ? `${view.name} · ${picked.label}` : `${view.name} · ${view.demand}`;
    }
  }
  if (player.action || (player.queue?.length ?? 0) > 0) return "";
  const story = player.story ?? 0;
  let best = WORK_REACH;
  let text = "";
  const site = nearestWorkSite(x, z, WORK_REACH);
  if (site && ownJob && site.id === ownJob.workplaceId) {
    best = Math.hypot(site.useX - x, site.useZ - z);
    text = `E · ${site.verb} · ${site.name}`;
  }
  const door = nearestHostDoor(world, player, WORK_REACH);
  if (door) {
    const distance = Math.hypot(door.x - x, door.z - z);
    if (distance < best) {
      best = distance;
      text = `E · Visit ${door.name}`;
    }
  }
  for (const object of world.objects) {
    if (object.id.includes("address-") || (object.story ?? 0) !== story) continue;
    const distance = Math.min(Math.hypot(object.x - x, object.z - z), Math.hypot(object.useX - x, object.useZ - z));
    if (distance < best) {
      const first = offersFor(object)[0];
      if (!first) continue;
      best = distance;
      const taken = reservedBy(world, object.id, player.id);
      text = taken ? `${object.label} is in use` : object.servings === 0 ? `${object.label} is empty` : `E · ${first.label} · ${object.label}`;
    }
  }
  for (const agent of world.agents) {
    if (agent.role === "player" || (agent.story ?? 0) !== story) continue;
    const distance = Math.hypot(agent.x - x, agent.z - z);
    if (distance < best) {
      best = distance;
      text = `E · Talk with ${agent.name.split(" ")[0]}`;
    }
  }
  return text;
}

function drawPortrait(canvas: HTMLCanvasElement, look: Appearance): void {
  const ctx = canvas.getContext("2d");
  if (!ctx) return;
  const w = canvas.width;
  const h = canvas.height;
  const cx = w / 2;
  ctx.clearRect(0, 0, w, h);
  const wash = ctx.createLinearGradient(0, 0, 0, h);
  wash.addColorStop(0, "#f7f1e8");
  wash.addColorStop(1, "#e6d5c2");
  ctx.fillStyle = wash;
  ctx.fillRect(0, 0, w, h);

  const faceY = h * 0.4;
  const faceRx = w * (0.21 + 0.07 * look.jaw);
  const faceRy = h * (0.215 - 0.02 * look.jaw);

  ctx.fillStyle = look.top;
  ctx.beginPath();
  ctx.ellipse(cx, h * 1.05, w * 0.72, h * 0.42, 0, Math.PI, 0);
  ctx.fill();

  ctx.fillStyle = look.skin;
  ctx.beginPath();
  ctx.moveTo(cx - w * 0.07, faceY + faceRy * 0.75);
  ctx.lineTo(cx + w * 0.07, faceY + faceRy * 0.75);
  ctx.lineTo(cx + w * 0.11, h * 0.78);
  ctx.lineTo(cx - w * 0.11, h * 0.78);
  ctx.fill();

  ctx.fillStyle = look.hairColor;
  paintHairMass(ctx, cx, faceY, faceRx, faceRy, look.hair);

  ctx.fillStyle = look.skin;
  ctx.beginPath();
  ctx.ellipse(cx, faceY, faceRx, faceRy, 0, 0, Math.PI * 2);
  ctx.fill();

  ctx.fillStyle = look.hairColor;
  paintFringe(ctx, cx, faceY, faceRx, faceRy, look.hair);

  const eyeY = faceY + faceRy * 0.02;
  const eyeDx = faceRx * 0.38;
  ctx.fillStyle = "#fffaf6";
  ctx.beginPath();
  ctx.ellipse(cx - eyeDx, eyeY, w * 0.045, h * 0.022, 0, 0, Math.PI * 2);
  ctx.ellipse(cx + eyeDx, eyeY, w * 0.045, h * 0.022, 0, 0, Math.PI * 2);
  ctx.fill();
  ctx.fillStyle = look.eye;
  ctx.beginPath();
  ctx.arc(cx - eyeDx, eyeY, w * 0.022, 0, Math.PI * 2);
  ctx.arc(cx + eyeDx, eyeY, w * 0.022, 0, Math.PI * 2);
  ctx.fill();

  ctx.strokeStyle = "rgba(42, 28, 22, 0.5)";
  ctx.lineWidth = Math.max(1.6, w * 0.018);
  ctx.lineCap = "round";
  ctx.beginPath();
  ctx.moveTo(cx, eyeY + h * 0.03);
  ctx.quadraticCurveTo(cx - w * 0.012, faceY + faceRy * 0.32, cx - w * 0.02, faceY + faceRy * 0.4);
  ctx.stroke();
  ctx.beginPath();
  ctx.arc(cx, faceY + faceRy * 0.52, faceRx * 0.34, 0.15 * Math.PI, 0.85 * Math.PI);
  ctx.stroke();

  ctx.strokeStyle = "rgba(20, 12, 8, 0.22)";
  ctx.lineWidth = Math.max(2, w * 0.025);
  ctx.beginPath();
  ctx.moveTo(cx - w * 0.1, h * 0.8);
  ctx.lineTo(cx, h * 0.9);
  ctx.lineTo(cx + w * 0.1, h * 0.8);
  ctx.stroke();
}

function paintHairMass(
  ctx: CanvasRenderingContext2D,
  cx: number,
  faceY: number,
  faceRx: number,
  faceRy: number,
  hair: Appearance["hair"],
): void {
  if (hair === "bald") return;
  const big = hair === "curls" ? 1.2 : hair === "buzz" ? 0.86 : 1;
  ctx.beginPath();
  ctx.ellipse(cx, faceY - faceRy * 0.05, faceRx * 1.38 * big, faceRy * 1.2 * big, 0, 0, Math.PI * 2);
  ctx.fill();
  if (hair === "waves" || hair === "bob" || hair === "long") {
    const drop = hair === "bob" ? 0.72 : 1.3;
    ctx.beginPath();
    ctx.ellipse(cx - faceRx * 1.05, faceY + faceRy * drop * 0.9, faceRx * 0.48, faceRy * (0.4 + drop * 0.55), 0.1, 0, Math.PI * 2);
    ctx.ellipse(cx + faceRx * 1.05, faceY + faceRy * drop * 0.9, faceRx * 0.48, faceRy * (0.4 + drop * 0.55), -0.1, 0, Math.PI * 2);
    ctx.fill();
  }
  if (hair === "tie" || hair === "pony") {
    ctx.beginPath();
    ctx.arc(cx, faceY - faceRy * 1.2, faceRx * 0.4, 0, Math.PI * 2);
    ctx.fill();
  }
}

function paintFringe(
  ctx: CanvasRenderingContext2D,
  cx: number,
  faceY: number,
  faceRx: number,
  faceRy: number,
  hair: Appearance["hair"],
): void {
  if (hair === "bald") return;
  const lift = hair === "crop" || hair === "buzz" ? 0.62 : 0.8;
  ctx.beginPath();
  ctx.ellipse(cx, faceY - faceRy * lift, faceRx * 1.12, faceRy * 0.4, 0, Math.PI, 0);
  ctx.fill();
  if (hair === "waves" || hair === "sidepart") {
    ctx.beginPath();
    ctx.ellipse(cx + faceRx * 0.2, faceY - faceRy * 0.48, faceRx * 0.62, faceRy * 0.16, -0.35, 0, Math.PI * 2);
    ctx.fill();
  }
}
