/**
 * The drawer: header (where you are, section dice, padlock, reset), the zone's tabs, filters and
 * the section list. It is rebuilt from the view model on every change; focus, caret and scroll
 * position are carried across by each control's `data-fk` key.
 */
import { arrowNav, el, icon, type Hooks } from "./dom";
import { bodyMap } from "./bodymap";
import { filterBar } from "./filters";
import { layerList } from "./layers";
import { libraryPanel, type LibKind, type LibraryDeps } from "./library-panel";
import { padView } from "./pad";
import { presetGrid } from "./presets";
import { sliderRow } from "./slider";
import { swatchRow } from "./swatches";
import { tileGrid } from "./tiles";
import { TEXT, type Section, type ShellVM, type UiState } from "./viewmodel";

export type DrawerEnv = { ui: UiState; library: Omit<LibraryDeps, "kind" | "setKind" | "hooks"> };

function segmented(s: Extract<Section, { kind: "segmented" }>, hooks: Hooks): HTMLElement {
  const opts: HTMLButtonElement[] = [];
  const row = el("div", { class: "cr-seg", role: "radiogroup", "aria-label": s.label || s.id });
  for (const o of s.options) {
    const b = el("button", {
      type: "button", role: "radio", class: `cr-seg-opt${o.selected ? " is-on" : ""}${o.planned ? " is-planned" : ""}`,
      "aria-checked": o.selected ? "true" : "false", tabindex: o.selected ? 0 : -1, "data-fk": `seg:${s.id}:${o.id}`, disabled: o.disabled ? true : undefined,
    }, [o.label, o.planned ? el("span", { class: "cr-soon", text: TEXT.soon }) : null]);
    b.addEventListener("click", () => hooks.run(s.choose(o.id)));
    opts.push(b);
    row.append(b);
  }
  if (!s.options.some((o) => o.selected) && opts[0]) opts[0].tabIndex = 0;
  row.addEventListener("keydown", (e) => {
    if (arrowNav(e, opts)) (document.activeElement as HTMLElement).click();
  });
  return el("section", { class: "cr-sec cr-sec-seg" }, [s.label ? el("span", { class: "cr-field-label", text: s.label }) : null, row]);
}

function toggle(s: Extract<Section, { kind: "toggle" }>, hooks: Hooks): HTMLElement {
  const b = el("button", { type: "button", role: "switch", class: `cr-switch${s.on ? " is-on" : ""}`, "aria-checked": s.on ? "true" : "false", "data-fk": `toggle:${s.id}` }, [
    el("span", { class: "cr-switch-track", "aria-hidden": "true" }, [el("span", { class: "cr-switch-knob" })]),
    el("span", { text: s.label }),
  ]);
  b.addEventListener("click", () => hooks.run(s.set(!s.on)));
  return el("section", { class: "cr-sec cr-sec-toggle" }, [b]);
}

function section(s: Section, hooks: Hooks, env: DrawerEnv, lib: { kind: LibKind; setKind(k: LibKind): void }): HTMLElement {
  switch (s.kind) {
    case "note": return el("p", { class: `cr-note${s.tone ? ` is-${s.tone}` : ""}`, text: s.text });
    case "heading": return el("div", { class: "cr-sec-head is-heading" }, [el("h3", { class: "cr-sec-title", text: s.text }), s.scope ? el("span", { class: "cr-scope", text: s.scope }) : null]);
    case "pad": return el("section", { class: "cr-sec" }, [padView(s, hooks)]);
    case "sliders": return el("section", { class: "cr-sec cr-sec-sliders" }, [
      s.title ? el("div", { class: "cr-sec-head" }, [el("h3", { class: "cr-sec-title", text: s.title })]) : null,
      ...s.rows.map((r) => sliderRow(r, hooks)),
      s.rows.length ? null : el("p", { class: "cr-empty", text: TEXT.nothingYet }),
    ]);
    case "tiles": return tileGrid(s, hooks);
    case "segmented": return segmented(s, hooks);
    case "swatches": return swatchRow(s, hooks);
    case "toggle": return toggle(s, hooks);
    case "presets": return presetGrid(s, hooks);
    case "layers": return layerList(s, hooks);
    case "bodymap": return bodyMap(s, hooks);
    case "chips": {
      const list = el("div", { class: "cr-chips" });
      for (const c of s.chips) {
        const b = el("button", { type: "button", class: "cr-piece", "data-fk": `chip:${c.id}` }, [
          el("span", { class: "cr-layer-dot", style: c.colour ? `--c:${c.colour}` : "", "aria-hidden": "true" }),
          el("span", { class: "cr-piece-text" }, [el("small", { text: c.label }), el("strong", { text: c.value })]),
          icon("right", "cr-ico is-faint"),
        ]);
        b.addEventListener("click", () => hooks.run(c.go));
        list.append(b);
      }
      return el("section", { class: "cr-sec" }, [el("div", { class: "cr-sec-head" }, [el("h3", { class: "cr-sec-title", text: s.title })]), list]);
    }
    case "buttons": {
      const row = el("div", { class: "cr-btn-row" });
      for (const b of s.buttons) {
        const btn = el("button", { type: "button", class: "cr-btn is-small is-quiet", text: b.label, disabled: b.disabled ? true : undefined, "data-fk": `btn:${s.id}:${b.id}` });
        btn.addEventListener("click", () => hooks.run(b.act));
        row.append(btn);
      }
      return el("section", { class: "cr-sec" }, [row]);
    }
    case "library": return libraryPanel({ ...env.library, kind: lib.kind, setKind: lib.setKind, hooks });
  }
}

export type Drawer = { root: HTMLElement; render(vm: ShellVM, env: DrawerEnv): void; focusTabs(): void };

export function createDrawer(hooks: Hooks): Drawer {
  let filtersOpen = false;
  let libKind: LibKind = "person";
  let last: { vm: ShellVM; env: DrawerEnv } | null = null;
  let lastPlace = "";

  const crumb = el("span", { class: "cr-crumb" });
  const title = el("h2", { class: "cr-drawer-title", id: "cr-drawer-title" });
  const dice = el("button", { type: "button", class: "cr-icon-btn", "aria-label": TEXT.sectionShuffle, title: TEXT.sectionShuffle, "data-fk": "drawer:dice" }, [icon("dice")]);
  const lock = el("button", { type: "button", class: "cr-icon-btn", "data-fk": "drawer:lock" });
  const reset = el("button", { type: "button", class: "cr-icon-btn", "aria-label": TEXT.sectionReset, title: TEXT.sectionReset, "data-fk": "drawer:reset" }, [icon("reset")]);
  const tabs = el("div", { class: "cr-tabs", role: "tablist", "aria-labelledby": "cr-drawer-title" });
  const filters = el("div", { class: "cr-drawer-filters" });
  const body = el("div", { class: "cr-drawer-body", role: "tabpanel", "aria-labelledby": "cr-drawer-title" });
  const root = el("aside", { class: "cr-drawer", "aria-label": "Options" }, [
    el("header", { class: "cr-drawer-head" }, [
      el("div", { class: "cr-drawer-where" }, [crumb, title]),
      el("div", { class: "cr-drawer-tools" }, [dice, lock, reset]),
    ]),
    tabs, filters, body,
  ]);

  dice.addEventListener("click", () => { const s = last?.vm.drawer.shuffle; if (s) hooks.run(s((Math.random() * 2 ** 31) >>> 0)); });
  lock.addEventListener("click", () => { const a = last?.vm.drawer.toggleLock; if (a) hooks.run(a); });
  reset.addEventListener("click", () => { const a = last?.vm.drawer.reset; if (a) hooks.run(a); });

  function render(vm: ShellVM, env: DrawerEnv): void {
    last = { vm, env };
    const d = vm.drawer;
    const place = `${d.zone}/${d.tab}`;
    // remember focus and scroll
    const active = document.activeElement as HTMLElement | null;
    const fk = active && root.contains(active) ? active.getAttribute("data-fk") : null;
    const caret = active instanceof HTMLInputElement && active.type === "search" ? active.selectionStart : null;
    const scroll = place === lastPlace ? body.scrollTop : 0;
    if (place !== lastPlace) filtersOpen = false;
    lastPlace = place;

    crumb.textContent = d.crumb;
    title.textContent = d.title;
    dice.hidden = !d.shuffle;
    lock.hidden = !d.part;
    reset.hidden = !d.part;
    reset.toggleAttribute("disabled", !d.canReset);
    lock.replaceChildren(icon(d.locked ? "lock" : "unlock"));
    lock.classList.toggle("is-on", d.locked);
    lock.setAttribute("aria-pressed", d.locked ? "true" : "false");
    lock.setAttribute("aria-label", d.locked ? TEXT.sectionUnlock : TEXT.sectionLock);
    lock.title = d.locked ? TEXT.sectionUnlock : TEXT.sectionLock;

    const tabButtons = vm.tabs.map((t) => {
      const b = el("button", {
        type: "button", role: "tab", class: `cr-tab${t.selected ? " is-on" : ""}`, "aria-selected": t.selected ? "true" : "false",
        tabindex: t.selected ? 0 : -1, "data-fk": `tab:${t.id}`, text: t.label,
      });
      b.addEventListener("click", () => hooks.run(vm.goTab(t.id)));
      return b;
    });
    tabs.replaceChildren(...tabButtons);
    tabs.hidden = vm.tabs.length < 2;
    tabs.onkeydown = (e) => { if (arrowNav(e, tabButtons)) (document.activeElement as HTMLElement).click(); };
    tabButtons.find((b) => b.classList.contains("is-on"))?.scrollIntoView?.({ block: "nearest", inline: "nearest" });

    filters.replaceChildren(d.filters ? filterBar(d.filters, env.ui.filters, filtersOpen, (o) => { filtersOpen = o; if (last) render(last.vm, last.env); }, hooks) : "");
    const libState = { kind: libKind, setKind: (k: LibKind) => { libKind = k; if (last) render(last.vm, last.env); } };
    body.replaceChildren(...d.sections.map((s) => section(s, hooks, env, libState)));
    body.scrollTop = scroll;

    if (fk) {
      const again = root.querySelector<HTMLElement>(`[data-fk="${CSS.escape(fk)}"]`);
      if (again) {
        again.focus({ preventScroll: true });
        if (caret !== null && again instanceof HTMLInputElement) again.setSelectionRange(caret, caret);
      }
    }
  }

  return {
    root, render,
    focusTabs() { tabs.querySelector<HTMLElement>(".cr-tab.is-on")?.focus(); },
  };
}
