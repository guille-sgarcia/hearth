/**
 * Preset tiles (bodies, faces, features, styled looks) and the loader that finds the preset
 * tables of src/sim/look/presets/ (WP2). The loader takes whatever arrays those modules export
 * and sorts them by shape, so the UI does not depend on their export names.
 */
import { arrowNav, el, gridColumns, type Hooks } from "./dom";
import { bodySvg } from "./tiles";
import { NO_PRESETS, type Presets, type Section } from "./viewmodel";
import type { ShapePreset, StyledLook } from "../../sim/look/types";
import * as BODY_MOD from "../../sim/look/presets/body";
import * as FACE_MOD from "../../sim/look/presets/face";
import * as FEATURES_MOD from "../../sim/look/presets/features";
import * as STYLED_MOD from "../../sim/look/presets/styled";

const isShapePreset = (x: unknown): x is ShapePreset =>
  !!x && typeof x === "object" && typeof (x as ShapePreset).id === "string" && typeof (x as ShapePreset).label === "string" &&
  ["body", "face", "feature"].includes((x as ShapePreset).scope) && typeof (x as ShapePreset).patch === "object";
const isStyled = (x: unknown): x is StyledLook =>
  !!x && typeof x === "object" && typeof (x as StyledLook).id === "string" && typeof (x as StyledLook).label === "string" &&
  Array.isArray((x as StyledLook).moods) && typeof (x as StyledLook).outfits === "object";

/** Collect presets from any module values (arrays of presets, or objects holding such arrays). */
export function collectPresets(modules: readonly Record<string, unknown>[]): Presets {
  const body: ShapePreset[] = [], face: ShapePreset[] = [], features: ShapePreset[] = [], styled: StyledLook[] = [];
  const seen = new Set<string>();
  const take = (v: unknown, depth: number): void => {
    if (Array.isArray(v)) {
      for (const x of v) {
        if (isShapePreset(x) && !seen.has(`s:${x.id}`)) {
          seen.add(`s:${x.id}`);
          (x.scope === "body" ? body : x.scope === "face" ? face : features).push(x);
        } else if (isStyled(x) && !seen.has(`l:${x.id}`)) {
          seen.add(`l:${x.id}`);
          styled.push(x);
        } else if (depth < 2) take(x, depth + 1);
      }
    } else if (v && typeof v === "object" && depth < 2 && !isShapePreset(v) && !isStyled(v)) {
      for (const x of Object.values(v)) take(x, depth + 1);
    }
  };
  for (const m of modules) for (const v of Object.values(m)) take(v, 0);
  return { body, face, features, styled };
}

const MODULES: Record<string, Record<string, unknown>> = { body: BODY_MOD, face: FACE_MOD, features: FEATURES_MOD, styled: STYLED_MOD };

/** The game's presets, or none while the preset tables have not landed. */
export function loadPresets(): Presets {
  try {
    return collectPresets(Object.values(MODULES));
  } catch {
    return NO_PRESETS;
  }
}

type PresetsVM = Extract<Section, { kind: "presets" }>;

export function presetGrid(vm: PresetsVM, hooks: Hooks): HTMLElement {
  const sec = el("section", { class: "cr-sec cr-sec-presets" }, [el("div", { class: "cr-sec-head" }, [el("h3", { class: "cr-sec-title", text: vm.title })])]);
  if (!vm.presets.length) {
    sec.append(el("p", { class: "cr-empty", text: vm.empty }));
    return sec;
  }
  const grid = el("div", { class: vm.body ? "cr-tiles is-tall" : "cr-pills", role: "listbox", "aria-label": vm.title });
  const buttons = vm.presets.map((p) => {
    const b = el("button", {
      type: "button", class: `${vm.body ? "cr-tile" : "cr-pill"}${p.selected ? " is-on" : ""}`, role: "option", "aria-selected": p.selected ? "true" : "false",
      "aria-label": `${vm.title}: ${p.label}`, "data-fk": `preset:${p.id}`, tabindex: p.selected ? 0 : -1, title: p.label,
    }, vm.body
      ? [el("span", { class: "cr-tile-art is-body", html: bodySvg(p.patch, p.frame) }), el("span", { class: "cr-tile-name", text: p.label }), p.selected ? el("span", { class: "cr-tile-tick", "aria-hidden": "true" }) : null]
      : [el("span", { class: "cr-pill-dot", "aria-hidden": "true" }), p.label]);
    b.addEventListener("click", () => hooks.run(vm.choose(p.id)));
    return b;
  });
  if (!vm.presets.some((p) => p.selected) && buttons[0]) buttons[0].tabIndex = 0;
  grid.append(...buttons);
  grid.addEventListener("keydown", (e) => arrowNav(e, buttons, gridColumns(grid)));
  sec.append(grid);
  return sec;
}
