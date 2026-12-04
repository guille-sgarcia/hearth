/** Tiny DOM helpers and the creator's own line icons (drawn for Hearth; 24×24, stroke = currentColor). */

type Attrs = Record<string, string | number | boolean | null | undefined | EventListener>;
type Child = Node | string | null | undefined | false;

/** Create an element. `on*` attributes become listeners; `class` and `text` are shortcuts. */
export function el<K extends keyof HTMLElementTagNameMap>(tag: K, attrs: Attrs = {}, children: Child[] = []): HTMLElementTagNameMap[K] {
  const node = document.createElement(tag);
  for (const [key, value] of Object.entries(attrs)) {
    if (value === null || value === undefined || value === false) continue;
    if (key.startsWith("on") && typeof value === "function") node.addEventListener(key.slice(2), value as EventListener);
    else if (key === "text") node.textContent = String(value);
    else if (key === "html") node.innerHTML = String(value);
    else if (value === true) node.setAttribute(key, "");
    else node.setAttribute(key, String(value));
  }
  for (const child of children) if (child) node.append(child);
  return node;
}

/** An inline icon from the set below. */
export function icon(name: keyof typeof ICONS, cls = "cr-ico"): HTMLElement {
  const span = document.createElement("span");
  span.className = cls;
  span.setAttribute("aria-hidden", "true");
  span.innerHTML = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round">${ICONS[name]}</svg>`;
  return span;
}

export const ICONS = {
  // rail
  body: `<circle cx="12" cy="4.6" r="2.4"/><path d="M8.2 21v-6.4L6.5 13V9.6c0-1.3 1-2.3 2.3-2.3h6.4c1.3 0 2.3 1 2.3 2.3V13l-1.7 1.6V21"/><path d="M12 14.5V21"/>`,
  face: `<path d="M12 3c-4 0-6.5 3.1-6.5 7.4 0 4.8 3 9.6 6.5 9.6s6.5-4.8 6.5-9.6C18.5 6.1 16 3 12 3z"/><path d="M9.2 10.4h.01M14.8 10.4h.01"/><path d="M9.8 15c1.3 1 3.1 1 4.4 0"/>`,
  hair: `<path d="M5 20c-1-6 .5-11 3.2-13.6C10.4 4.3 14 4 16.4 6c2.6 2.2 3.2 7.6 2.4 14"/><path d="M9 20c-.6-4 .2-8 2.4-10.4M13.4 9.8c1.6 2.4 2 6.2 1.6 10.2"/>`,
  skin: `<path d="M12 3.2s-6 6.4-6 10.6a6 6 0 0 0 12 0C18 9.6 12 3.2 12 3.2z"/><path d="M9.2 14.6a3 3 0 0 0 2.6 2.6"/>`,
  makeup: `<path d="M9 21h6v-8.5H9z"/><path d="M9.8 12.5V8.7L14 5.4v7.1"/><path d="M9 16h6"/>`,
  clothes: `<path d="M12 6.4a1.8 1.8 0 1 1 1.8-1.8"/><path d="M12 6.4v1.4L3.6 13.6c-.9.6-.5 2 .6 2h15.6c1.1 0 1.5-1.4.6-2L12 7.8"/>`,
  extras: `<path d="M7.5 4h9l3 4.6L12 20 4.5 8.6z"/><path d="M4.5 8.6h15M9.6 4 8.4 8.6 12 20l3.6-11.4L14.4 4"/>`,
  looks: `<rect x="4" y="5" width="12" height="15" rx="2"/><path d="M8 3h10a2 2 0 0 1 2 2v13"/><path d="m10 10.2.9 1.9 2 .3-1.5 1.4.4 2-1.8-1-1.8 1 .4-2-1.5-1.4 2-.3z"/>`,
  // tools
  undo: `<path d="M9 14 4.5 9.5 9 5"/><path d="M4.8 9.5H14a5.5 5.5 0 0 1 0 11h-3"/>`,
  redo: `<path d="m15 14 4.5-4.5L15 5"/><path d="M19.2 9.5H10a5.5 5.5 0 0 0 0 11h3"/>`,
  dice: `<rect x="4" y="4" width="16" height="16" rx="3.5"/><path d="M8.5 8.5h.01M15.5 8.5h.01M12 12h.01M8.5 15.5h.01M15.5 15.5h.01" stroke-width="2.6"/>`,
  lock: `<rect x="5" y="10.5" width="14" height="10" rx="2.4"/><path d="M8.2 10.5V8a3.8 3.8 0 0 1 7.6 0v2.5"/>`,
  unlock: `<rect x="5" y="10.5" width="14" height="10" rx="2.4"/><path d="M8.2 10.5V8a3.8 3.8 0 0 1 7.3-1.5"/>`,
  reset: `<path d="M4.5 12a7.5 7.5 0 1 0 2.4-5.5"/><path d="M4.5 4.5v4h4"/>`,
  search: `<circle cx="10.5" cy="10.5" r="6"/><path d="m15 15 5 5"/>`,
  filter: `<path d="M4 6h16M7 12h10M10 18h4"/>`,
  plus: `<path d="M12 5v14M5 12h14"/>`,
  close: `<path d="m6 6 12 12M18 6 6 18"/>`,
  check: `<path d="m5 12.5 4.5 4.5L19 7.5"/>`,
  chevron: `<path d="m8 10 4 4 4-4"/>`,
  left: `<path d="M15 5 8 12l7 7"/>`,
  right: `<path d="m9 5 7 7-7 7"/>`,
  turnL: `<path d="M8 8.5a7 7 0 1 1-2.2 7.3"/><path d="M8.6 3.8 8 8.5l-4.6-.7"/>`,
  turnR: `<path d="M16 8.5a7 7 0 1 0 2.2 7.3"/><path d="m15.4 3.8.6 4.7 4.6-.7"/>`,
  front: `<circle cx="12" cy="12" r="8"/><circle cx="12" cy="12" r="2.4"/>`,
  sculpt: `<path d="M8.5 12.5V5.8a1.5 1.5 0 0 1 3 0v5.4"/><path d="M11.5 10.2V4.6a1.5 1.5 0 0 1 3 0v6"/><path d="M14.5 10.6V6.4a1.5 1.5 0 0 1 3 0v7.2c0 3.8-2.6 6.6-6 6.6-2.4 0-3.8-1-5.2-3.2l-2-3.2a1.5 1.5 0 0 1 2.4-1.8l1.3 1.4"/>`,
  save: `<path d="M5 4h11l3 3v13H5z"/><path d="M8 4v5h7V4M8 20v-6h8v6"/>`,
  copy: `<rect x="8" y="8" width="12" height="12" rx="2.2"/><path d="M16 8V6a2 2 0 0 0-2-2H6a2 2 0 0 0-2 2v8a2 2 0 0 0 2 2h2"/>`,
  trash: `<path d="M4.5 7h15M9.5 7V4.5h5V7M6.5 7l1 13h9l1-13"/>`,
  edit: `<path d="M5 19h3.5L19 8.5 15.5 5 5 15.5z"/><path d="m13.5 7 3.5 3.5"/>`,
  star: `<path d="m12 4 2.4 4.9 5.4.8-3.9 3.8.9 5.4-4.8-2.6-4.8 2.6.9-5.4L4.2 9.7l5.4-.8z"/>`,
  person: `<circle cx="12" cy="8" r="3.6"/><path d="M5 20c.8-3.8 3.6-6 7-6s6.2 2.2 7 6"/>`,
  more: `<path d="M6 12h.01M12 12h.01M18 12h.01" stroke-width="3"/>`,
  grip: `<path d="M9 7h6M9 12h6M9 17h6"/>`,
  dropper: `<path d="m14.5 5.5 4 4M6 18l1.5-4.5 7.8-7.8a1.6 1.6 0 0 1 2.3 0l.7.7a1.6 1.6 0 0 1 0 2.3l-7.8 7.8z"/>`,
  sparkle: `<path d="M12 4v4M12 16v4M4 12h4M16 12h4M7 7l2 2M15 15l2 2M7 17l2-2M15 9l2-2"/>`,
} as const;

/** Is a key event coming from a text-entry control (so letter shortcuts must not fire)? */
export function typing(e: Event): boolean {
  const t = e.target as HTMLElement | null;
  if (!t || !(t instanceof HTMLElement)) return false;
  if (t.isContentEditable) return true;
  if (t instanceof HTMLTextAreaElement) return true;
  if (t instanceof HTMLInputElement) return !["range", "checkbox", "radio", "button", "color"].includes(t.type);
  return t instanceof HTMLSelectElement;
}

/** Move focus among `items` with arrow keys (roving focus in a grid or row). */
export function arrowNav(e: KeyboardEvent, items: HTMLElement[], columns = 0): boolean {
  const i = items.indexOf(document.activeElement as HTMLElement);
  if (i < 0) return false;
  let j = i;
  if (e.key === "ArrowRight") j = i + 1;
  else if (e.key === "ArrowLeft") j = i - 1;
  else if (e.key === "ArrowDown") j = columns > 0 ? i + columns : i + 1;
  else if (e.key === "ArrowUp") j = columns > 0 ? i - columns : i - 1;
  else if (e.key === "Home") j = 0;
  else if (e.key === "End") j = items.length - 1;
  else return false;
  j = Math.max(0, Math.min(items.length - 1, j));
  items[j].focus();
  e.preventDefault();
  e.stopPropagation();
  return true;
}

/** Columns in a CSS grid right now (for arrow navigation). */
export function gridColumns(grid: HTMLElement): number {
  const cols = getComputedStyle(grid).gridTemplateColumns;
  return cols && cols !== "none" ? cols.split(" ").length : 1;
}

let uid = 0;
export function nextId(prefix: string): string {
  uid += 1;
  return `${prefix}-${uid}`;
}

// ── the shell's services, as the widgets see them ───────────────────────────
import type { Action } from "./viewmodel";
import type { Hex, LookV2 } from "../../sim/look/types";

export type ConfirmOpts = { title: string; body: string; ok: string; cancel?: string; danger?: boolean };
export type Hooks = {
  /** Run an action: session ops as one undo step (or one `group`), view and UI changes. */
  run(a: Action, group?: string): void;
  /** Close a drag group so the next change is a new undo step. */
  endGroup(): void;
  /** Live preview of the current member while dragging (null ends it). */
  preview(look: LookV2 | null): void;
  /** Open the free colour picker next to `anchor`. */
  pick(anchor: HTMLElement, value: Hex, label: string, onPick: (hex: Hex) => void): void;
  confirm(o: ConfirmOpts): Promise<boolean>;
  prompt(o: { title: string; label: string; value: string; ok: string }): Promise<string | null>;
  toast(text: string): void;
};
