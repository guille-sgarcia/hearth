/**
 * The body map: a small front-and-back figure whose parts are buttons. In tattoo mode each part
 * is a tattoo zone (marked when inked); in regions mode the parts jump to a drawer.
 * Front view mirrors the person: their left side is on the viewer's right.
 */
import { arrowNav, el, type Hooks } from "./dom";
import type { Section } from "./viewmodel";

type MapVM = Extract<Section, { kind: "bodymap" }>;
type Shape = string;   // SVG markup for one part

const r = (x: number, y: number, w: number, h: number, rx = 4): Shape => `<rect x="${x}" y="${y}" width="${w}" height="${h}" rx="${rx}"/>`;
const c = (x: number, y: number, rad: number): Shape => `<circle cx="${x}" cy="${y}" r="${rad}"/>`;
const e = (x: number, y: number, rx: number, ry: number): Shape => `<ellipse cx="${x}" cy="${y}" rx="${rx}" ry="${ry}"/>`;

const FRONT = {
  head: c(50, 20, 12), earR: c(37.5, 21, 3), earL: c(62.5, 21, 3), neck: r(44, 32, 12, 11, 3), neckSide: r(56.5, 32, 5, 10, 2),
  chestR: r(32, 44, 17.5, 22), chestL: r(50.5, 44, 17.5, 22), ribsR: r(32, 67, 17.5, 22), ribsL: r(50.5, 67, 17.5, 22),
  upperArmR: r(20, 46, 10, 32, 5), upperArmL: r(70, 46, 10, 32, 5), forearmR: r(18, 79, 10, 30, 5), forearmL: r(72, 79, 10, 30, 5),
  wristR: r(18, 104, 10, 6, 3), wristL: r(72, 104, 10, 6, 3),
  handR: e(23, 117, 5, 7), handL: e(77, 117, 5, 7), pelvis: r(33, 90, 34, 19, 6),
  thighR: r(34, 108, 15, 41, 6), thighL: r(51, 108, 15, 41, 6), calfR: r(35, 150, 13, 38, 6), calfL: r(52, 150, 13, 38, 6),
  ankleR: r(36, 189, 11, 8, 3), ankleL: r(53, 189, 11, 8, 3), footR: e(41, 201, 7, 4), footL: e(59, 201, 7, 4),
};
const BX = 120;
const BACK = {
  head: c(50 + BX, 20, 12), nape: r(44 + BX, 32, 12, 11, 3), upperBack: r(32 + BX, 44, 36, 24), lowerBack: r(32 + BX, 69, 36, 21),
  armL: r(20 + BX, 46, 10, 63, 5), armR: r(70 + BX, 46, 10, 63, 5), handL: e(23 + BX, 117, 5, 7), handR: e(77 + BX, 117, 5, 7),
  pelvis: r(33 + BX, 90, 34, 19, 6), legL: r(34 + BX, 108, 15, 89, 6), legR: r(51 + BX, 108, 15, 89, 6),
};

const TATTOO: Record<string, Shape> = {
  upperArmL: FRONT.upperArmL, upperArmR: FRONT.upperArmR, forearmL: FRONT.forearmL, forearmR: FRONT.forearmR,
  handL: FRONT.handL, handR: FRONT.handR, chestL: FRONT.chestL, chestR: FRONT.chestR, ribsL: FRONT.ribsL, ribsR: FRONT.ribsR,
  upperBack: BACK.upperBack, lowerBack: BACK.lowerBack, nape: BACK.nape, neckSide: FRONT.neckSide,
  thighL: FRONT.thighL, thighR: FRONT.thighR, calfL: FRONT.calfL, calfR: FRONT.calfR, ankleL: FRONT.ankleL, ankleR: FRONT.ankleR,
};
const REGIONS: Record<string, Shape> = {
  head: FRONT.head, ears: FRONT.earL + FRONT.earR, neck: FRONT.neck, torso: r(32, 44, 36, 46), bust: FRONT.chestL + FRONT.chestR,
  arms: FRONT.upperArmL + FRONT.upperArmR + FRONT.forearmL + FRONT.forearmR, wrists: FRONT.wristL + FRONT.wristR,
  "hands-feet": FRONT.handL + FRONT.handR + FRONT.footL + FRONT.footR, legs: FRONT.thighL + FRONT.thighR + FRONT.calfL + FRONT.calfR,
  feet: FRONT.footL + FRONT.footR,
};

export function bodyMap(vm: MapVM, hooks: Hooks): HTMLElement {
  const back = vm.mode === "tattoo";
  const ns = "http://www.w3.org/2000/svg";
  const svg = document.createElementNS(ns, "svg");
  svg.setAttribute("viewBox", back ? "0 0 220 222" : "0 0 100 210");
  svg.setAttribute("class", "cr-map-svg");
  svg.setAttribute("role", "group");
  const base = document.createElementNS(ns, "g");
  base.setAttribute("class", "cr-map-base");
  base.setAttribute("aria-hidden", "true");
  base.innerHTML = Object.values(FRONT).join("") + (back ? Object.values(BACK).join("") : "");
  svg.append(base);
  if (back) {
    const labels = document.createElementNS(ns, "g");
    labels.setAttribute("class", "cr-map-cap");
    labels.setAttribute("aria-hidden", "true");
    labels.innerHTML = `<text x="50" y="220">Front</text><text x="${50 + BX}" y="220">Back</text>`;
    svg.append(labels);
  }
  const caption = el("p", { class: "cr-map-caption", "aria-live": "polite" });
  const sel = vm.regions.find((x) => x.selected);
  caption.textContent = sel?.label ?? "";
  const parts: HTMLElement[] = [];
  const table = back ? TATTOO : REGIONS;
  // larger parts first so small ones (ears, wrists, neck side) sit on top
  const order = [...vm.regions].sort((a, b) => (table[b.id]?.length ?? 0) - (table[a.id]?.length ?? 0));
  for (const reg of order) {
    const shape = table[reg.id];
    if (!shape) continue;
    const g = document.createElementNS(ns, "g");
    g.setAttribute("class", `cr-map-part${reg.selected ? " is-on" : ""}${reg.marked ? " is-marked" : ""}`);
    g.setAttribute("role", "button");
    g.setAttribute("tabindex", reg.selected || (!sel && reg === order[0]) ? "0" : "-1");
    g.setAttribute("aria-label", reg.label);
    g.setAttribute("aria-pressed", reg.selected ? "true" : "false");
    g.setAttribute("data-fk", `map:${vm.id}:${reg.id}`);
    g.innerHTML = `<title>${reg.label}</title>${shape}`;
    const go = (): void => hooks.run(reg.go);
    g.addEventListener("click", go);
    g.addEventListener("keydown", (ev) => {
      if (ev.key === "Enter" || ev.key === " ") { ev.preventDefault(); go(); }
    });
    g.addEventListener("pointerenter", () => { caption.textContent = reg.label; });
    g.addEventListener("pointerleave", () => { caption.textContent = sel?.label ?? ""; });
    g.addEventListener("focus", () => { caption.textContent = reg.label; });
    parts.push(g as unknown as HTMLElement);
    svg.append(g);
  }
  svg.addEventListener("keydown", (ev) => arrowNav(ev as KeyboardEvent, parts));
  return el("section", { class: `cr-sec cr-map${back ? " is-tattoo" : ""}` }, [svg as unknown as HTMLElement, caption]);
}
