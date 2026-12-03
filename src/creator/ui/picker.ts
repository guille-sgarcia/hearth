/**
 * The free colour picker: a hue ring around a saturation/brightness square, a hex field, a
 * "recent" row (8 colours, kept per browser) and a "from this outfit" row. Nothing is applied
 * until "Use" (or Enter), so exploring never floods the undo history.
 */
import { el, icon } from "./dom";
import { TEXT } from "./viewmodel";
import type { Hex } from "../../sim/look/types";

const RECENT_KEY = "hearth.creator.recent";

// ── colour maths (HSV, the model the square shows) ──────────────────────────
export function hexToHsv(hex: Hex): [number, number, number] {
  const n = parseInt(/^#[0-9a-f]{6}$/i.test(hex) ? hex.slice(1) : "888888", 16);
  const r = (n >> 16) / 255, g = ((n >> 8) & 255) / 255, b = (n & 255) / 255;
  const max = Math.max(r, g, b), min = Math.min(r, g, b), d = max - min;
  let h = 0;
  if (d > 0) {
    if (max === r) h = ((g - b) / d) % 6;
    else if (max === g) h = (b - r) / d + 2;
    else h = (r - g) / d + 4;
    h *= 60;
    if (h < 0) h += 360;
  }
  return [h, max === 0 ? 0 : d / max, max];
}

export function hsvToHex(h: number, s: number, v: number): Hex {
  const c = v * s, x = c * (1 - Math.abs(((h / 60) % 2) - 1)), m = v - c;
  const [r, g, b] = h < 60 ? [c, x, 0] : h < 120 ? [x, c, 0] : h < 180 ? [0, c, x] : h < 240 ? [0, x, c] : h < 300 ? [x, 0, c] : [c, 0, x];
  const to = (u: number): string => Math.round((u + m) * 255).toString(16).padStart(2, "0");
  return `#${to(r)}${to(g)}${to(b)}`;
}

export function readRecent(): Hex[] {
  try {
    const raw = JSON.parse(localStorage.getItem(RECENT_KEY) ?? "[]");
    return Array.isArray(raw) ? raw.filter((x): x is string => typeof x === "string" && /^#[0-9a-f]{6}$/i.test(x)).slice(0, 8) : [];
  } catch {
    return [];
  }
}

function pushRecent(hex: Hex): void {
  try {
    const next = [hex.toLowerCase(), ...readRecent().filter((x) => x.toLowerCase() !== hex.toLowerCase())].slice(0, 8);
    localStorage.setItem(RECENT_KEY, JSON.stringify(next));
  } catch {
    /* storage off: the row just stays empty */
  }
}

export type Picker = {
  open(anchor: HTMLElement, value: Hex, label: string, outfit: readonly Hex[], onPick: (hex: Hex) => void): void;
  close(): void;
  isOpen(): boolean;
  dispose(): void;
};

export function createPicker(host: HTMLElement): Picker {
  let hsv: [number, number, number] = [0, 0, 0.5];
  let start: Hex = "#888888";
  let done: ((hex: Hex) => void) | null = null;
  let anchorEl: HTMLElement | null = null;

  const ringDot = el("div", { class: "cr-pick-ringdot" });
  const ring = el("div", { class: "cr-pick-ring", tabindex: 0, role: "slider", "aria-label": "Hue", "aria-valuemin": 0, "aria-valuemax": 360 }, [ringDot]);
  const sqDot = el("div", { class: "cr-pick-sqdot" });
  const square = el("div", { class: "cr-pick-square", tabindex: 0, role: "slider", "aria-label": "Depth and brightness" }, [sqDot]);
  const wheel = el("div", { class: "cr-pick-wheel" }, [ring, square]);
  const hexIn = el("input", { class: "cr-pick-hex", type: "text", maxlength: 7, spellcheck: "false", "aria-label": TEXT.hex });
  const before = el("span", { class: "cr-pick-before", title: "Before" });
  const after = el("span", { class: "cr-pick-after", title: "New" });
  const recentRow = el("div", { class: "cr-pick-row" });
  const outfitRow = el("div", { class: "cr-pick-row" });
  const title = el("h3", { class: "cr-pick-title" });
  const useBtn = el("button", { type: "button", class: "cr-btn is-primary", text: TEXT.apply });
  const closeBtn = el("button", { type: "button", class: "cr-icon-btn", "aria-label": TEXT.close, title: TEXT.close }, [icon("close")]);
  const pop = el("div", { class: "cr-picker", role: "dialog", "aria-modal": "false", "aria-label": TEXT.addColour, hidden: true }, [
    el("div", { class: "cr-pick-head" }, [title, closeBtn]),
    wheel,
    el("div", { class: "cr-pick-hexrow" }, [el("span", { class: "cr-pick-compare" }, [before, after]), hexIn, useBtn]),
    el("div", { class: "cr-pick-sub", text: TEXT.recent }), recentRow,
    el("div", { class: "cr-pick-sub", text: TEXT.fromOutfit }), outfitRow,
  ]);
  host.append(pop);

  const paint = (): void => {
    const [h, s, v] = hsv;
    const hex = hsvToHex(h, s, v);
    pop.style.setProperty("--hue", `hsl(${h} 100% 50%)`);
    const a = (h - 90) * (Math.PI / 180);
    ringDot.style.left = `${50 + Math.cos(a) * 44}%`;
    ringDot.style.top = `${50 + Math.sin(a) * 44}%`;
    sqDot.style.left = `${s * 100}%`;
    sqDot.style.top = `${(1 - v) * 100}%`;
    sqDot.style.background = hex;
    after.style.background = hex;
    ring.setAttribute("aria-valuenow", String(Math.round(h)));
    square.setAttribute("aria-valuetext", `${Math.round(s * 100)}%, ${Math.round(v * 100)}%`);
    if (document.activeElement !== hexIn) hexIn.value = hex;
  };
  const chips = (row: HTMLElement, list: readonly Hex[]): void => {
    row.replaceChildren(...(list.length ? list.map((hex) => {
      const b = el("button", { type: "button", class: "cr-swatch is-small", style: `--c:${hex}`, "aria-label": hex, title: hex });
      b.addEventListener("click", () => { hsv = hexToHsv(hex); paint(); });
      return b;
    }) : [el("span", { class: "cr-pick-none", text: "—" })]));
  };
  const drag = (target: HTMLElement, fn: (e: PointerEvent, r: DOMRect) => void): void => {
    let on = false;
    target.addEventListener("pointerdown", (e) => { on = true; target.setPointerCapture(e.pointerId); fn(e, target.getBoundingClientRect()); e.preventDefault(); e.stopPropagation(); });
    target.addEventListener("pointermove", (e) => { if (on) fn(e, target.getBoundingClientRect()); });
    target.addEventListener("pointerup", () => { on = false; });
    target.addEventListener("pointercancel", () => { on = false; });
  };
  drag(ring, (e, r) => {
    const a = Math.atan2(e.clientY - (r.top + r.height / 2), e.clientX - (r.left + r.width / 2));
    hsv = [((a * 180) / Math.PI + 90 + 360) % 360, hsv[1], hsv[2]];
    paint();
  });
  drag(square, (e, r) => {
    hsv = [hsv[0], Math.min(1, Math.max(0, (e.clientX - r.left) / r.width)), Math.min(1, Math.max(0, 1 - (e.clientY - r.top) / r.height))];
    paint();
  });
  ring.addEventListener("keydown", (e) => {
    const d = e.key === "ArrowRight" || e.key === "ArrowUp" ? 1 : e.key === "ArrowLeft" || e.key === "ArrowDown" ? -1 : 0;
    if (!d) return;
    hsv = [(hsv[0] + d * (e.shiftKey ? 15 : 3) + 360) % 360, hsv[1], hsv[2]];
    paint();
    e.preventDefault();
  });
  square.addEventListener("keydown", (e) => {
    const st = e.shiftKey ? 0.1 : 0.02;
    const m: Record<string, [number, number]> = { ArrowLeft: [-st, 0], ArrowRight: [st, 0], ArrowUp: [0, st], ArrowDown: [0, -st] };
    const d = m[e.key];
    if (!d) return;
    hsv = [hsv[0], Math.min(1, Math.max(0, hsv[1] + d[0])), Math.min(1, Math.max(0, hsv[2] + d[1]))];
    paint();
    e.preventDefault();
  });
  hexIn.addEventListener("input", () => {
    const v = hexIn.value.trim();
    const full = v.startsWith("#") ? v : `#${v}`;
    if (/^#[0-9a-f]{6}$/i.test(full)) { hsv = hexToHsv(full); paint(); }
  });
  const apply = (): void => {
    const hex = hsvToHex(...hsv);
    const fn = done;
    pushRecent(hex);
    picker.close();
    fn?.(hex);
  };
  useBtn.addEventListener("click", apply);
  pop.addEventListener("keydown", (e) => {
    if (e.key === "Enter" && e.target !== useBtn && e.target !== closeBtn) { apply(); e.preventDefault(); }
  });
  closeBtn.addEventListener("click", () => picker.close());
  const outside = (e: PointerEvent): void => {
    if (!pop.hidden && !pop.contains(e.target as Node) && e.target !== anchorEl && !anchorEl?.contains(e.target as Node)) picker.close();
  };
  document.addEventListener("pointerdown", outside, true);

  const picker: Picker = {
    open(anchor, value, label, outfit, onPick) {
      anchorEl = anchor;
      start = /^#[0-9a-f]{6}$/i.test(value) ? value : "#888888";
      hsv = hexToHsv(start);
      done = onPick;
      title.textContent = label;
      before.style.background = start;
      chips(recentRow, readRecent());
      chips(outfitRow, outfit);
      pop.hidden = false;
      paint();
      // place beside the anchor, kept on screen
      const hostR = host.getBoundingClientRect();
      const a = anchor.getBoundingClientRect();
      const w = pop.offsetWidth || 280, h = pop.offsetHeight || 380;
      let left = a.left - hostR.left - w - 12;
      if (left < 8) left = Math.min(hostR.width - w - 8, a.right - hostR.left + 12);
      let top = a.top - hostR.top - h / 2;
      top = Math.max(8, Math.min(hostR.height - h - 8, top));
      pop.style.left = `${Math.max(8, left)}px`;
      pop.style.top = `${top}px`;
      square.focus({ preventScroll: true });
    },
    close() {
      if (pop.hidden) return;
      pop.hidden = true;
      done = null;
      const back = anchorEl;
      anchorEl = null;
      if (back && back.isConnected) back.focus({ preventScroll: true });
    },
    isOpen: () => !pop.hidden,
    dispose() {
      document.removeEventListener("pointerdown", outside, true);
      pop.remove();
    },
  };
  return picker;
}
