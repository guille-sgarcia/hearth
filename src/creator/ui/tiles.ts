/**
 * Item tiles: a listbox of buttons, each with a small drawing of the item. Drawings come from
 * src/creator/icons.ts (WP2) when it is present; until then a compact set of our own shapes is
 * used, so the grid never shows blank tiles.
 */
import { arrowNav, el, gridColumns, type Hooks } from "./dom";
import { TEXT, type Section, type TileVM } from "./viewmodel";
import type { Frame } from "../../sim/appearance";
import type { Hex, IconSpec, ShapePatch } from "../../sim/look/types";

import { iconSvg, silhouetteSvg } from "../icons";

type IconModule = {
  iconSvg?: (spec: IconSpec, colours: readonly Hex[]) => string;
  silhouetteSvg?: (patch: ShapePatch, frame: Frame) => string;
};
const ICON_MOD: IconModule = { iconSvg, silhouetteSvg };

/** The item drawing as SVG markup (the catalogue's own icons when available). */
export function itemSvg(spec: IconSpec, colours: readonly Hex[]): string {
  if (ICON_MOD.iconSvg) {
    try {
      return ICON_MOD.iconSvg(spec, colours);
    } catch {
      /* fall through to our own drawing */
    }
  }
  return fallbackSvg(spec, colours);
}

/** A body outline for body presets (the catalogue's own when available). */
export function bodySvg(patch: ShapePatch, frame: Frame): string {
  if (ICON_MOD.silhouetteSvg) {
    try {
      return ICON_MOD.silhouetteSvg(patch, frame);
    } catch {
      /* fall through */
    }
  }
  const w = patch.weight ?? 0.5, m = patch.muscle ?? 0.5, sh = patch.shoulders ?? 0.5, hip = patch.hips ?? 0.5, waist = patch.waist ?? 0.5;
  const fem = frame === "feminine";
  const s = 7 + sh * 4 + m * 2 + (fem ? 0 : 2);
  const wa = 4.5 + w * 4 + waist * 2 - (fem ? 1 : 0);
  const hp = 6 + w * 4 + hip * 3 + (fem ? 2 : 0);
  const legs = 3 + w * 2 + m;
  const path = `M${32 - s} 22 Q32 19 ${32 + s} 22 L${32 + wa + 1} 38 Q${32 + hp} 44 ${32 + hp - 1} 50 L${32 + legs + 2} 76 L${32 + 2} 76 L32 54 L${32 - 2} 76 L${32 - legs - 2} 76 L${32 - hp + 1} 50 Q${32 - hp} 44 ${32 - wa - 1} 38 Z`;
  return `<svg viewBox="0 0 64 80" xmlns="http://www.w3.org/2000/svg"><circle cx="32" cy="11" r="6" fill="currentColor" opacity=".9"/><path d="${path}" fill="currentColor" opacity=".9"/></svg>`;
}

function fallbackSvg(spec: IconSpec, colours: readonly Hex[]): string {
  const fill = colours[0] ?? "#cbbfae";
  const accent = colours[1] ?? "rgba(0,0,0,.25)";
  const wrap = (body: string): string => `<svg viewBox="0 0 48 48" xmlns="http://www.w3.org/2000/svg">${body}</svg>`;
  const line = `stroke="${accent}" stroke-width="1.6" stroke-linejoin="round" stroke-linecap="round"`;
  const o = `stroke="rgba(0,0,0,.35)" stroke-width="1.2" stroke-linejoin="round"`;
  if (spec.kind === "garment") {
    const sl = spec.sleeve ?? 0.3;
    switch (spec.shape) {
      case "tee": case "knit": case "shirt": case "hood": case "open": case "crop": case "tank": {
        const bottom = spec.shape === "crop" ? 30 : 40;
        const arm = spec.shape === "tank" ? 0 : 6 + sl * 10;
        const body = `M17 9 Q24 13 31 9 L${36 + arm * 0.4} 12 L${38 + arm * 0.5} ${14 + arm} L33 ${15 + arm * 0.6} L33 ${bottom} L15 ${bottom} L15 ${15 + arm * 0.6} L${10 - arm * 0.5} ${14 + arm} L${12 - arm * 0.4} 12 Z`;
        const tank = `M18 8 L20 8 Q24 15 28 8 L30 8 Q31 14 33 16 L33 40 L15 40 L15 16 Q17 14 18 8 Z`;
        let extra = "";
        if (spec.shape === "shirt") extra = `<path d="M24 12v26M20 9l4 5 4-5" fill="none" ${line}/>`;
        if (spec.shape === "open") extra = `<path d="M24 12v28" fill="none" ${line}/>`;
        if (spec.shape === "hood") extra = `<path d="M18 9 Q24 3 30 9" fill="none" ${line}/>`;
        if (spec.shape === "knit") extra = `<path d="M15 36h18" fill="none" ${line}/>`;
        return wrap(`<path d="${spec.shape === "tank" ? tank : body}" fill="${fill}" ${o}/>${extra}`);
      }
      case "dress":
        return wrap(`<path d="M18 7 L21 7 Q24 12 27 7 L30 7 L31 18 L38 42 L10 42 L17 18 Z" fill="${fill}" ${o}/><path d="M17 18h14" fill="none" ${line}/>`);
      case "skirt": case "mini": {
        const b = spec.shape === "mini" ? 28 : 40;
        return wrap(`<path d="M16 12 L32 12 L${spec.shape === "mini" ? 36 : 38} ${b} L${spec.shape === "mini" ? 12 : 10} ${b} Z" fill="${fill}" ${o}/><path d="M16 15h16" fill="none" ${line}/>`);
      }
      case "trousers": case "jeans": case "leggings": case "shorts": {
        const b = spec.shape === "shorts" ? 26 : 42;
        const flare = spec.shape === "leggings" ? 0 : 1.5;
        return wrap(`<path d="M15 8 L33 8 L${34 + flare} ${b} L26 ${b} L24 18 L22 ${b} L${14 - flare} ${b} Z" fill="${fill}" ${o}/>${spec.shape === "jeans" ? `<path d="M15 12h18" fill="none" ${line}/>` : ""}`);
      }
      case "shoe": case "flat": case "heel": case "boot": {
        if (spec.shape === "boot") return wrap(`<path d="M16 10 L26 10 L26 28 Q36 29 39 34 L39 38 L12 38 L13 30 Z" fill="${fill}" ${o}/>`);
        if (spec.shape === "heel") return wrap(`<path d="M8 32 Q20 22 30 28 Q36 31 40 30 L40 34 L30 34 L14 33 L12 40 L10 40 Z" fill="${fill}" ${o}/>`);
        return wrap(`<path d="M8 30 Q14 22 24 25 Q34 28 40 29 L40 35 L8 35 Z" fill="${fill}" ${o}/>${spec.shape === "shoe" ? `<path d="M8 32h32" fill="none" stroke="#fff" stroke-width="2"/>` : ""}`);
      }
      case "bare":
        return wrap(`<path d="M16 38 Q12 30 16 20 Q20 12 26 14 Q31 17 30 26 Q29 34 32 38 Z" fill="#e2b99a" ${o}/><circle cx="18" cy="12" r="2" fill="#e2b99a"/><circle cx="22.5" cy="10" r="2" fill="#e2b99a"/><circle cx="27" cy="11" r="1.8" fill="#e2b99a"/>`);
      case "sock":
        return wrap(`<path d="M18 6 L28 6 L28 28 Q38 30 38 36 L38 40 L20 40 Q16 40 17 34 Z" fill="${fill}" ${o}/>`);
      case "tights":
        return wrap(`<path d="M15 6 L33 6 L31 42 L26 42 L24 16 L22 42 L17 42 Z" fill="${fill}" ${o} opacity=".75"/>`);
    }
  }
  if (spec.kind === "hair") {
    const hair = colours[0] ?? "#5a3a22";
    const face = `<ellipse cx="24" cy="25" rx="8" ry="10" fill="#e8c4a6"/>`;
    const shapes: Record<string, string> = {
      long: `<path d="M13 24 Q12 10 24 9 Q36 10 35 24 L37 42 L30 42 L31 22 Q24 16 17 22 L18 42 L11 42 Z" fill="${hair}"/>`,
      waves: `<path d="M13 24 Q12 10 24 9 Q36 10 35 24 Q39 30 35 34 Q38 39 34 42 L30 42 L31 22 Q24 16 17 22 L18 42 L14 42 Q10 39 13 34 Q9 30 13 24 Z" fill="${hair}"/>`,
      bob: `<path d="M13 30 Q11 10 24 9 Q37 10 35 30 L31 31 L31 21 Q24 16 17 21 L17 31 Z" fill="${hair}"/>`,
      pony: `<path d="M15 22 Q14 10 24 10 Q34 10 33 22 Q24 15 15 22 Z" fill="${hair}"/><path d="M32 13 Q41 18 38 34" fill="none" stroke="${hair}" stroke-width="4" stroke-linecap="round"/>`,
      tie: `<path d="M15 22 Q14 10 24 10 Q34 10 33 22 Q24 15 15 22 Z" fill="${hair}"/><circle cx="24" cy="7" r="4" fill="${hair}"/>`,
      curls: `<g fill="${hair}"><circle cx="15" cy="17" r="5"/><circle cx="20" cy="11" r="5"/><circle cx="28" cy="11" r="5"/><circle cx="33" cy="17" r="5"/><circle cx="14" cy="25" r="4.5"/><circle cx="34" cy="25" r="4.5"/><circle cx="14" cy="32" r="4"/><circle cx="34" cy="32" r="4"/></g>`,
      crop: `<path d="M15 21 Q15 10 24 10 Q33 10 33 21 Q24 16 15 21 Z" fill="${hair}"/>`,
      sidepart: `<path d="M15 22 Q14 9 26 10 Q34 11 33 22 Q30 15 20 17 Z" fill="${hair}"/>`,
      buzz: `<path d="M16 19 Q17 12 24 12 Q31 12 32 19 Q24 16 16 19 Z" fill="${hair}" opacity=".7"/>`,
      bald: ``,
    };
    const back = shapes[spec.style] ?? shapes.crop;
    return wrap(`${face}${back}`);
  }
  if (spec.kind === "thumb") return wrap(`<rect x="8" y="8" width="32" height="32" rx="6" fill="${fill}"/>`);
  const g = spec.glyph;
  const metal = colours[0] ?? "#d4b26a";
  const glyphs: Record<string, string> = {
    none: `<circle cx="24" cy="24" r="11" fill="none" stroke="currentColor" stroke-width="1.8" opacity=".55"/><path d="M16 32 32 16" stroke="currentColor" stroke-width="1.8" opacity=".55"/>`,
    stud: `<circle cx="24" cy="24" r="5" fill="${metal}" stroke="rgba(0,0,0,.3)"/><circle cx="22.5" cy="22.5" r="1.4" fill="#fff" opacity=".7"/>`,
    hoop: `<circle cx="24" cy="26" r="9" fill="none" stroke="${metal}" stroke-width="3"/>`,
    chain: `<path d="M10 14 Q24 36 38 14" fill="none" stroke="${metal}" stroke-width="2" stroke-dasharray="2.4 1.6"/>`,
    pendant: `<path d="M10 12 Q24 32 38 12" fill="none" stroke="${metal}" stroke-width="1.6"/><path d="M24 26 l4 6 -4 6 -4 -6z" fill="${metal}"/>`,
    pearls: `<g fill="#f3efe6" stroke="rgba(0,0,0,.25)">${[0, 1, 2, 3, 4, 5, 6, 7, 8].map((i) => { const t = i / 8; const x = 10 + t * 28; const y = 14 + Math.sin(t * Math.PI) * 18; return `<circle cx="${x.toFixed(1)}" cy="${y.toFixed(1)}" r="2.4"/>`; }).join("")}</g>`,
    belt: `<rect x="6" y="20" width="36" height="8" rx="2" fill="${fill}"/><rect x="20" y="18" width="9" height="12" rx="1.5" fill="none" stroke="#d4b26a" stroke-width="2"/>`,
    hat: `<path d="M12 30 Q12 14 24 14 Q36 14 36 30 Z" fill="${fill}"/><rect x="9" y="29" width="30" height="5" rx="2.5" fill="${fill}"/>`,
    glasses: `<circle cx="16" cy="24" r="6" fill="none" stroke="${fill}" stroke-width="2.2"/><circle cx="32" cy="24" r="6" fill="none" stroke="${fill}" stroke-width="2.2"/><path d="M22 24h4" stroke="${fill}" stroke-width="2"/>`,
    brow: `<path d="M9 28 Q22 16 39 22" fill="none" stroke="${colours[0] ?? "#3a2619"}" stroke-width="4.5" stroke-linecap="round"/>`,
    beard: `<path d="M12 18 Q13 38 24 40 Q35 38 36 18 Q31 30 24 30 Q17 30 12 18 Z" fill="${colours[0] ?? "#3a2619"}" opacity=".8"/>`,
    blush: `<circle cx="24" cy="24" r="11" fill="${colours[0] ?? "#d98a7e"}" opacity=".55"/>`,
    liner: `<path d="M8 26 Q22 16 36 24 L42 18" fill="none" stroke="#1f1d22" stroke-width="2.4" stroke-linecap="round"/>`,
    lips: `<path d="M8 24 Q16 16 24 21 Q32 16 40 24 Q32 34 24 34 Q16 34 8 24 Z" fill="${colours[0] ?? "#b8615c"}"/><path d="M8 24 Q24 27 40 24" fill="none" stroke="rgba(0,0,0,.25)"/>`,
    shadow: `<path d="M8 28 Q24 12 40 28 Q24 22 8 28 Z" fill="${colours[0] ?? "#8a6a5a"}"/>`,
    freckles: `<g fill="#9a6a4a">${[[16, 20], [21, 24], [27, 21], [31, 26], [19, 29], [26, 28], [33, 20]].map(([x, y]) => `<circle cx="${x}" cy="${y}" r="1.3"/>`).join("")}</g>`,
    mole: `<circle cx="24" cy="24" r="3" fill="#5a3a2a"/>`,
    vine: `<path d="M14 40 Q20 30 16 22 Q12 14 22 8" fill="none" stroke="${colours[0] ?? "#1f2a33"}" stroke-width="2"/><path d="M17 30 q6 -2 6 -7M15 18 q-6 0 -7 -5" fill="none" stroke="${colours[0] ?? "#1f2a33"}" stroke-width="1.6"/>`,
    wave: `<path d="M6 28 Q12 18 18 28 T30 28 T42 28" fill="none" stroke="${colours[0] ?? "#1f2a33"}" stroke-width="2.4"/>`,
  };
  return wrap(glyphs[g] ?? `<path d="M24 10 L36 24 L24 38 L12 24 Z" fill="${metal}" opacity=".8"/>`);
}

function tile(t: TileVM, title: string, choose: () => void): HTMLElement {
  const b = el("button", {
    type: "button", class: `cr-tile${t.selected ? " is-on" : ""}${t.planned ? " is-planned" : ""}${t.none ? " is-none" : ""}`,
    role: "option", "aria-selected": t.selected ? "true" : "false", "aria-label": `${title}: ${t.label}${t.planned ? ` (${TEXT.soon})` : ""}`,
    "data-fk": `tile:${t.id}`, tabindex: t.selected ? 0 : -1, disabled: t.disabled ? true : undefined, title: t.label,
  }, [
    el("span", { class: "cr-tile-art", html: itemSvg(t.icon, t.colours) }),
    el("span", { class: "cr-tile-name", text: t.label }),
    t.planned ? el("span", { class: "cr-badge", text: TEXT.soon }) : null,
    t.selected ? el("span", { class: "cr-tile-tick", "aria-hidden": "true" }) : null,
  ]);
  b.addEventListener("click", choose);
  return b;
}

type TilesVM = Extract<Section, { kind: "tiles" }>;

export function tileGrid(vm: TilesVM, hooks: Hooks): HTMLElement {
  const grid = el("div", { class: "cr-tiles", role: "listbox", "aria-label": vm.title });
  const tiles = vm.tiles.map((t) => tile(t, vm.title, () => hooks.run(vm.choose(t.id))));
  if (!vm.tiles.some((t) => t.selected) && tiles[0]) tiles[0].tabIndex = 0;
  grid.append(...tiles);
  grid.addEventListener("keydown", (e) => arrowNav(e, tiles.filter((x) => !(x as HTMLButtonElement).disabled), gridColumns(grid)));
  const head = el("div", { class: "cr-sec-head" }, [
    el("h3", { class: "cr-sec-title", text: vm.title }),
    vm.scope ? el("span", { class: "cr-scope", text: vm.scope }) : null,
  ]);
  const realCount = vm.tiles.filter((t) => !t.none).length;
  return el("section", { class: "cr-sec cr-sec-tiles", "data-slot": vm.slot }, [
    head, grid, realCount === 0 ? el("p", { class: "cr-empty", text: vm.empty }) : null,
  ]);
}
