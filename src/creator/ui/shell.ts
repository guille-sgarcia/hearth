/**
 * The creator's DOM shell (WP4): top bar, zone rail, stage frame with its controls, drawer and
 * occasion strip, wired to a Session and a Stage (contracts.ts). `createShell(deps)` is the only
 * call the game makes into this package. The shell owns no look state: every change goes through
 * `session.dispatch`, and everything shown is rebuilt from the session's draft via viewmodel.ts.
 */
import "./creator.css";
import { CATALOGUE } from "../../sim/look/catalogue";
import type { Catalogue, LookV2 } from "../../sim/look/types";
import { SHAPE_DEF, shapeDefault, type ShapeKey } from "../../sim/look/shape-keys";
import { changeStage, KEY_STAGE } from "../../sim/look/stages";
import { RENDER_KEYS, type RenderLook } from "../../sim/look/render";
import { project } from "../draft";
import { REGION } from "../regions";
import type { HotRegion, Op, Pose, Shell, ShellDeps, View } from "../contracts";
import { confirmDialog, dialogOpen, promptDialog } from "./confirm";
import { el, icon, typing, type Hooks } from "./dom";
import { createDrawer } from "./drawer";
import { saveFlow, storeFrom } from "./library-panel";
import { createStrip } from "./occasions";
import { createPicker } from "./picker";
import { loadPresets } from "./presets";
import { createRail } from "./rail";
import { createTopbar } from "./topbar";
import {
  buildVM, EMPTY_FILTERS, fmt, HOTSPOT_CHIPS, initialUi, TEXT, type Action, type Presets, type ShellVM, type UiState,
} from "./viewmodel";

export type ShellOptions = {
  /** The item catalogue (default: the game's CATALOGUE). */
  catalogue?: Catalogue;
  /** Presets (default: whatever src/sim/look/presets exports). */
  presets?: Presets;
  /** Show planned items and sliders (default: `?create=dev` in the URL). */
  dev?: boolean;
};

const FRAMINGS = ["full", "upper", "head", "legs", "feet", "hands"] as const;
const POSES: readonly Pose[] = ["stand", "walk", "sit", "lie"];
const TURN = Math.PI / 6;
/** A second Esc within this many ms leaves an unchanged creator. */
const ESC_AGAIN_MS = 1500;

/** Only body and face shape differ: the stage can show it by morphing the skin, with no build. */
export function morphOnly(a: RenderLook, b: RenderLook): boolean {
  for (const key of RENDER_KEYS) {
    if (a[key] === b[key]) continue;
    if (key === "frame") return false;
    const st = KEY_STAGE[key];
    if (st !== "shape" && st !== "head") return false;
  }
  return true;
}

export function createShell(deps: ShellDeps, opts: ShellOptions = {}): Shell {
  const { session, stage } = deps;
  const cat = opts.catalogue ?? CATALOGUE;
  const presets = opts.presets ?? loadPresets();
  const dev = opts.dev ?? (typeof location !== "undefined" && /[?&]create=dev\b/.test(location.search));
  const store = storeFrom(deps.library);
  let ui: UiState = initialUi();
  let pose: Pose = "stand";

  // the looks each member had when the creator opened (for section reset)
  const start = session.draft().members;
  const initialById = new Map<string, LookV2>();
  for (const m of start) if (m.agentId) initialById.set(m.agentId, structuredClone(m.look));
  const initialByIndex = start.map((m) => structuredClone(m.look));
  const initialFor = (): (LookV2 | undefined)[] => session.draft().members.map((m, i) =>
    (m.agentId ? initialById.get(m.agentId) : session.draft().members.length === start.length && start[i]?.agentId === null ? initialByIndex[i] : undefined));

  // ── layout ──────────────────────────────────────────────────────────────
  const root = el("div", { class: "cr-root", role: "region", "aria-label": TEXT.title });
  const toastEl = el("div", { class: "cr-toast", role: "status", "aria-live": "polite" });
  const hooks: Hooks = {
    run: (a, group) => run(a, group),
    endGroup: () => session.endGroup(),
    preview: (look) => session.preview(look),
    pick: (anchor, value, label, onPick) => picker.open(anchor, value, label, lastVm?.outfitColours ?? [], onPick),
    confirm: (o) => confirmDialog(root, o),
    prompt: (o) => promptDialog(root, o),
    toast: (text) => toast(text),
  };
  const topbar = createTopbar(hooks, {
    done: () => { if (deps.onExit(true) === false) toast(TEXT.doneFailed); },
    cancel: () => void cancel(),
    undo: () => { session.undo(); },
    redo: () => { session.redo(); },
    looks: () => { if (lastVm) run({ ...lastVm.goZone("looks"), view: { zone: "looks", tab: "library", framing: "full" } }); },
    removeMember: (i) => void removeMember(i),
  });
  const rail = createRail(hooks);
  const drawer = createDrawer(hooks);
  const strip = createStrip(hooks, {
    saveOutfit: () => {
      const d = session.draft();
      const m = d.members[d.view.member];
      void saveFlow({ store, cat, look: m.look, wearing: { occasion: d.view.occasion, outfit: d.view.outfit }, who: `${m.first} ${m.family}`.trim(), kind: "outfit", hooks });
    },
  });

  // stage frame and its controls
  const stageSlot = el("div", { class: "cr-stage-slot" });
  const owned = !stage.canvas.parentElement;
  if (owned) stageSlot.append(stage.canvas);
  stage.canvas.classList.add("cr-canvas");
  const fitting = el("div", { class: "cr-fitting", role: "status", "aria-live": "polite", hidden: true }, [el("span", { class: "cr-fitting-ring", "aria-hidden": "true" }), TEXT.fitting]);
  const hint = el("div", { class: "cr-stage-hint", hidden: true });
  const hotChips = el("div", { class: "cr-hot", hidden: true, role: "menu" });
  const framingBar = el("div", { class: "cr-seg is-small is-glass", role: "radiogroup", "aria-label": "Camera" });
  const poseBar = el("div", { class: "cr-seg is-small is-glass", role: "radiogroup", "aria-label": TEXT.poses });
  const turnL = el("button", { type: "button", class: "cr-icon-btn is-glass", "aria-label": TEXT.turnLeft, title: `${TEXT.turnLeft} (←)` }, [icon("turnL")]);
  const turnR = el("button", { type: "button", class: "cr-icon-btn is-glass", "aria-label": TEXT.turnRight, title: `${TEXT.turnRight} (→)` }, [icon("turnR")]);
  const front = el("button", { type: "button", class: "cr-icon-btn is-glass", "aria-label": TEXT.front, title: `${TEXT.front} (F)` }, [icon("front")]);
  const sculpt = el("button", { type: "button", class: "cr-btn is-glass is-small", "aria-pressed": "false" }, [icon("sculpt"), TEXT.sculpt]);
  turnL.addEventListener("click", () => stage.turn(-TURN));
  turnR.addEventListener("click", () => stage.turn(TURN));
  front.addEventListener("click", () => faceFront());
  sculpt.addEventListener("click", () => {
    const v = session.draft().view;
    const on = !v.sculpt;
    // (Seen whole, the body's parts are small targets: shaping by hand starts closer in.)
    const framing = on && v.zone === "body" && (v.framing === "full" || v.framing === "back") ? "upper" : undefined;
    run({ view: framing ? { sculpt: on, framing } : { sculpt: on } });
  });
  const stageEl = el("main", { class: `cr-stage${owned ? "" : " is-behind"}`, "aria-label": "Preview" }, [
    stageSlot, hint, hotChips, fitting,
    el("div", { class: "cr-stage-top" }, [framingBar, sculpt]),
    el("div", { class: "cr-stage-bottom" }, [el("div", { class: "cr-turn" }, [turnL, front, turnR]), poseBar]),
    toastEl,
  ]);
  const sheetBtn = el("button", { type: "button", class: "cr-sheet-handle", "aria-label": TEXT.sheetGrow, "aria-expanded": "false" }, [el("span", { "aria-hidden": "true" })]);
  sheetBtn.addEventListener("click", () => {
    const tall = !root.classList.contains("is-sheet-tall");
    root.classList.toggle("is-sheet-tall", tall);
    sheetBtn.setAttribute("aria-expanded", tall ? "true" : "false");
    sheetBtn.setAttribute("aria-label", tall ? TEXT.sheetShrink : TEXT.sheetGrow);
  });
  drawer.root.prepend(sheetBtn);
  root.append(topbar.root, el("div", { class: "cr-main" }, [rail.root, stageEl, drawer.root]), strip.root);
  const picker = createPicker(root);
  if (!root.isConnected && typeof document !== "undefined") document.body.append(root);

  // ── running actions ─────────────────────────────────────────────────────
  let batching = false;
  let lastVm: ShellVM | null = null;
  let renderedDraft: unknown = null;
  let groupSeq = 0;

  function run(a: Action, group?: string): void {
    batching = true;
    try {
      const before = session.draft();
      const opsList: Op[] = a.ops ?? [];
      const g = group ?? (opsList.length > 1 ? `multi:${++groupSeq}` : undefined);
      const oldIds = a.selectNew ? new Set(before.members[before.view.member].look.outfits[a.selectNew].map((o) => o.id)) : null;
      for (const op of opsList) session.dispatch(op, g);
      if (opsList.length > 1 && !group) session.endGroup();
      let view: Partial<View> | undefined = a.view;
      if (a.selectNew && oldIds) {
        const after = session.draft();
        const fresh = after.members[after.view.member].look.outfits[a.selectNew].find((o) => !oldIds.has(o.id));
        if (fresh) view = { ...view, occasion: a.selectNew, outfit: fresh.id };
      }
      if (view) {
        const cur = session.draft().view;
        const zone = view.zone ?? cur.zone;
        if (cur.sculpt && zone !== "body" && zone !== "face" && view.sculpt === undefined) view = { ...view, sculpt: false };
        if ((view.zone && view.zone !== cur.zone) || (view.tab && view.tab !== cur.tab)) ui = { ...ui, filters: { ...EMPTY_FILTERS } };
        session.dispatch({ t: "view", view });
      }
      if (a.ui) ui = { ...ui, ...a.ui };
      if (a.toast) toast(a.toast);
    } finally {
      batching = false;
    }
    render();
  }

  // ── rendering ───────────────────────────────────────────────────────────
  let shownKey = "";
  let lastFraming = "";
  let lastSculpt = "";
  let previewTimer: ReturnType<typeof setTimeout> | null = null;

  function syncStage(preview: boolean): void {
    const cur = session.current();
    if (preview) {
      const d = session.draft();
      const m = d.members[Math.min(d.view.member, d.members.length - 1)];
      const base = project(m.look, cur.wearing, cat);
      if (changeStage(base, cur.render) === null) { syncStage(false); return; }
      if (previewTimer) { clearTimeout(previewTimer); previewTimer = null; }
      if (morphOnly(base, cur.render)) {
        // A shape drag (pad, slider, sculpt): the skin follows the cursor; the person is built
        // once, when the drag is let go.
        stage.previewShape(cur.render);
        return;
      }
      stage.previewShape(null);
      previewTimer = setTimeout(() => { previewTimer = null; showNow(); }, 250);
      return;
    }
    if (previewTimer) { clearTimeout(previewTimer); previewTimer = null; }
    stage.previewShape(null);
    showNow();
  }
  function showNow(): void {
    const cur = session.current();
    const key = JSON.stringify(cur.render);
    if (key === shownKey) return;
    shownKey = key;
    stage.show(cur.render, "fit");
  }

  function render(): void {
    const d = session.draft();
    renderedDraft = d;
    const vm = buildVM(d, {
      canUndo: session.canUndo(), canRedo: session.canRedo(), undoLabel: session.undoLabel(), redoLabel: session.redoLabel(),
      dirty: session.dirty(), touched: session.touched(),
    }, ui, { cat, dev, presets, initial: initialFor() });
    lastVm = vm;
    const m = d.members[Math.min(d.view.member, d.members.length - 1)];
    root.dataset.zone = vm.drawer.zone;
    topbar.render(vm, ui);
    rail.render(vm);
    drawer.render(vm, {
      ui,
      library: { store, cat, look: m.look, wearing: { occasion: d.view.occasion, outfit: d.view.outfit }, who: `${m.first} ${m.family}`.trim(), where: ui.styledWhere },
    });
    strip.render(vm.strip);
    root.classList.toggle("has-strip", !!vm.strip);

    // stage controls
    const f = d.view.framing;
    framingBar.replaceChildren(...FRAMINGS.map((x) => {
      const b = el("button", { type: "button", role: "radio", "aria-checked": x === f ? "true" : "false", class: `cr-seg-opt${x === f ? " is-on" : ""}`, text: TEXT.framings[x] });
      b.addEventListener("click", () => run({ view: { framing: x } }));
      return b;
    }));
    poseBar.replaceChildren(...POSES.map((p) => {
      const b = el("button", { type: "button", role: "radio", "aria-checked": p === pose ? "true" : "false", class: `cr-seg-opt${p === pose ? " is-on" : ""}`, text: TEXT.poseNames[p] });
      b.addEventListener("click", () => { pose = p; stage.pose(p); render(); });
      return b;
    }));
    const canSculpt = vm.drawer.zone === "body" || vm.drawer.zone === "face";
    sculpt.hidden = !canSculpt;
    sculpt.classList.toggle("is-on", d.view.sculpt);
    sculpt.setAttribute("aria-pressed", d.view.sculpt ? "true" : "false");
    const sculptKey = `${d.view.sculpt && canSculpt}:${vm.drawer.zone === "face" ? "face" : "body"}`;
    if (sculptKey !== lastSculpt) {
      lastSculpt = sculptKey;
      stage.setSculpt(d.view.sculpt && canSculpt, vm.drawer.zone === "face" ? "face" : "body");
      hint.hidden = !(d.view.sculpt && canSculpt);
      hint.textContent = d.view.zone === "face" ? TEXT.sculptHintFace : TEXT.sculptHint;
    }
    const frameKey = `${f}:${d.view.profile}`;
    if (frameKey !== lastFraming) {
      lastFraming = frameKey;
      stage.frame(f, d.view.profile);
    }
    syncStage(false);
  }

  const unsubscribe = session.subscribe((d) => {
    if (batching) return;
    if (d === renderedDraft) syncStage(true);   // a preview: only the stage changes
    else render();
  });

  // ── stage callbacks ─────────────────────────────────────────────────────
  let sculptStart: { region: string; h?: ShapeKey; v?: ShapeKey; h0: number; v0: number } | null = null;
  let hoverAxes: { h?: ShapeKey; v?: ShapeKey } | null = null;
  stage.onHover = (region, axes) => {
    hoverAxes = axes;
    if (!session.draft().view.sculpt) return;
    const label = (k?: ShapeKey): string => (k ? SHAPE_DEF.get(k)?.label ?? (k as string) : "");
    hint.hidden = false;
    const name = region ? REGION.get(region)?.label ?? region : "";
    hint.textContent = region && axes
      ? [name, axes.h ? `↔ ${label(axes.h)}: ${TEXT.sculptOut}` : "", axes.v ? `↕ ${label(axes.v)}: ${TEXT.sculptUp}` : ""].filter(Boolean).join("   ·   ")
      : session.draft().view.zone === "face" ? TEXT.sculptHintFace : TEXT.sculptHint;
  };
  /** Open the drawer tab that holds a sculpted region's sliders (the camera stays put). */
  const openTabFor = (axes: { h?: ShapeKey; v?: ShapeKey }): void => {
    const key = axes.h ?? axes.v;
    const group = key ? SHAPE_DEF.get(key)?.group : undefined;
    if (!group || !lastVm) return;
    const tab = group === "chin" ? "jaw" : group === "forehead" ? "head" : group;
    if (tab === session.draft().view.tab || !lastVm.tabs.some((t) => t.id === tab)) return;
    run({ view: { tab } });
  };
  // (The shell is the only handler of the stage's sculpt drags.)
  stage.onSculpt = (region, delta, phase) => {
    const committed = (): LookV2 => { const d = session.draft(); return d.members[Math.min(d.view.member, d.members.length - 1)].look; };
    if (phase === "start") {
      const look = committed();
      const ax = hoverAxes ?? {};
      sculptStart = { region, h: ax.h, v: ax.v, h0: ax.h ? look.person.shape[ax.h] : 0, v0: ax.v ? look.person.shape[ax.v] : 0 };
      if (!Number.isNaN(delta.h)) openTabFor(ax);
      return;
    }
    if (!sculptStart) return;
    if (phase === "end" && Number.isNaN(delta.h)) {
      // Alt-click: every key of the region (front and side) back to its default.
      const r = REGION.get(region);
      const patch: Partial<Record<ShapeKey, number>> = {};
      for (const axes of r ? [r.front, r.profile] : []) for (const key of [axes.h, axes.v]) if (key) patch[key] = shapeDefault(key);
      sculptStart = null;
      if (!Object.keys(patch).length) return;
      run({ ops: [{ t: "edit", edit: { k: "shapes", patch } }], toast: r ? fmt(TEXT.sculptReset, r.label) : undefined }, `sculpt:${region}`);
      session.endGroup();
      return;
    }
    const patch: Partial<Record<ShapeKey, number>> = {};
    const clamp = (x: number): number => Math.min(1, Math.max(0, x));
    if (sculptStart.h) patch[sculptStart.h] = clamp(sculptStart.h0 + delta.h);
    if (sculptStart.v) patch[sculptStart.v] = clamp(sculptStart.v0 + delta.v);
    if (!Object.keys(patch).length) return;
    if (phase === "move") {
      const base = committed();
      session.preview({ ...base, person: { ...base.person, shape: { ...base.person.shape, ...patch } } });
    } else {
      const base = committed();
      sculptStart = null;
      const changed = Object.entries(patch).some(([k, v]) => base.person.shape[k as ShapeKey] !== v);
      if (!changed) { session.preview(null); return; }
      run({ ops: [{ t: "edit", edit: { k: "shapes", patch } }] }, `sculpt:${region}`);
      session.endGroup();
    }
  };
  stage.onHotspot = (hot: HotRegion, at) => {
    const chips = HOTSPOT_CHIPS[hot] ?? [];
    hotChips.replaceChildren(...chips.map((c) => {
      const b = el("button", { type: "button", role: "menuitem", class: "cr-hot-chip", text: c.label });
      b.addEventListener("click", () => { hotChips.hidden = true; run({ view: { zone: c.zone, tab: c.tab } }); });
      return b;
    }));
    const r = stageEl.getBoundingClientRect();
    const x = at.x > r.width ? at.x - r.left : at.x;
    const y = at.y > r.height ? at.y - r.top : at.y;
    hotChips.style.left = `${Math.max(8, Math.min(r.width - 160, x + 12))}px`;
    hotChips.style.top = `${Math.max(8, Math.min(r.height - 120, y - 12))}px`;
    hotChips.hidden = chips.length === 0;
  };
  const hideHot = (e: PointerEvent): void => { if (!hotChips.hidden && !hotChips.contains(e.target as Node)) hotChips.hidden = true; };
  document.addEventListener("pointerdown", hideHot, true);

  // fitting ring, shown after 150 ms of building
  let fitSince = 0;
  const fitTimer = setInterval(() => {
    const now = performance.now();
    if (stage.fitting()) {
      if (!fitSince) fitSince = now;
      fitting.hidden = now - fitSince < 150;
    } else {
      fitSince = 0;
      fitting.hidden = true;
    }
  }, 60);

  // ── flows ───────────────────────────────────────────────────────────────
  function faceFront(): void {
    const v = session.draft().view;
    lastFraming = "";
    run({ view: { profile: false, framing: v.framing === "back" ? "full" : v.framing } });
  }

  async function cancel(): Promise<void> {
    if (session.dirty()) {
      const ok = await confirmDialog(root, { title: TEXT.cancelQ, body: TEXT.cancelBody, ok: TEXT.discard, cancel: TEXT.keepEditing, danger: true });
      if (!ok) return;
    }
    deps.onExit(false);
  }

  async function removeMember(i: number): Promise<void> {
    const m = session.draft().members[i];
    if (!m || !lastVm) return;
    const ok = await confirmDialog(root, { title: fmt(TEXT.removePersonQ, m.first), body: TEXT.removePersonBody, ok: TEXT.confirmRemove, danger: true });
    if (ok && lastVm) run(lastVm.top.removeMember(i));
  }

  let toastTimer: ReturnType<typeof setTimeout> | null = null;
  function toast(text: string): void {
    toastEl.textContent = text;
    toastEl.classList.add("is-on");
    if (toastTimer) clearTimeout(toastTimer);
    toastTimer = setTimeout(() => toastEl.classList.remove("is-on"), 2600);
  }

  // ── keys: everything stops at the creator ────────────────────────────────
  let escAt = 0;
  function shortcut(e: KeyboardEvent): boolean {
    if (dialogOpen()) return false;
    const mod = e.ctrlKey || e.metaKey;
    const k = e.key;
    if (mod && !e.altKey && (k === "z" || k === "Z")) {
      if (typing(e)) return false;
      if (e.shiftKey) session.redo(); else session.undo();
      return true;
    }
    if (mod && (k === "y" || k === "Y")) {
      if (typing(e)) return false;
      session.redo();
      return true;
    }
    if (k === "Escape") {
      if (picker.isOpen()) { picker.close(); return true; }
      if (!hotChips.hidden) { hotChips.hidden = true; return true; }
      if (topbar.closeMenus()) return true;
      if (typing(e)) { (e.target as HTMLElement).blur(); return true; }
      if (e.repeat) return true;
      // (With nothing changed a stray Esc would leave at once: a second one, soon after, is asked for.)
      const now = Date.now();
      if (!session.dirty() && now - escAt > ESC_AGAIN_MS) {
        escAt = now;
        toast(TEXT.escAgain);
        return true;
      }
      escAt = 0;
      void cancel();
      return true;
    }
    if (mod || e.altKey || typing(e) || e.defaultPrevented) return false;
    const t = e.target as HTMLElement | null;
    const inControl = !!t && t instanceof HTMLElement && (t.closest("[role=slider],[role=radiogroup],[role=listbox],[role=tablist],select,input") !== null);
    if (k >= "1" && k <= "8" && lastVm) {
      const z = lastVm.zones[Number(k) - 1];
      if (z) run(lastVm.goZone(z.id));
      return true;
    }
    if ((k === "r" || k === "R") && !e.repeat) { topbar.shuffle.run(); return true; }
    if ((k === "f" || k === "F") && !e.repeat) { faceFront(); return true; }
    if (!inControl && (k === "ArrowLeft" || k === "ArrowRight")) { stage.turn(k === "ArrowLeft" ? -TURN : TURN); return true; }
    if ((k === "," || k === ".") && lastVm?.strip) { run(lastVm.strip.step(k === "," ? -1 : 1)); return true; }
    return false;
  }
  const onRootKey = (e: KeyboardEvent): void => {
    if (shortcut(e)) e.preventDefault();
    e.stopPropagation();
  };
  const onRootKeyUp = (e: KeyboardEvent): void => { e.stopPropagation(); };
  root.addEventListener("keydown", onRootKey);
  root.addEventListener("keyup", onRootKeyUp);
  // keys aimed at the page (focus outside the creator) are handled here and kept from the game
  const onWindowKey = (e: KeyboardEvent): void => {
    if (root.contains(e.target as Node)) return;
    if (e.type === "keydown" && shortcut(e)) e.preventDefault();
    e.stopPropagation();
  };
  window.addEventListener("keydown", onWindowKey, true);
  window.addEventListener("keyup", onWindowKey, true);

  render();
  return {
    root,
    dispose() {
      unsubscribe();
      clearInterval(fitTimer);
      if (previewTimer) clearTimeout(previewTimer);
      if (toastTimer) clearTimeout(toastTimer);
      window.removeEventListener("keydown", onWindowKey, true);
      window.removeEventListener("keyup", onWindowKey, true);
      document.removeEventListener("pointerdown", hideHot, true);
      stage.onHover = null; stage.onSculpt = null; stage.onHotspot = null;
      topbar.dispose();
      picker.dispose();
      stage.canvas.classList.remove("cr-canvas");
      root.remove();
    },
  };
}
