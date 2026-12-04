/**
 * Shuffle: the button re-rolls the ticked parts at once; the caret opens the list of parts.
 * Parts padlocked in their drawer show locked and are never shuffled.
 */
import { el, icon, type Hooks } from "./dom";
import { TEXT, type ShellVM, type UiState } from "./viewmodel";
import { RANDOM_PARTS } from "../../sim/look/types";

export type ShuffleMenu = { root: HTMLElement; render(vm: ShellVM, ui: UiState): void; close(): boolean; run(): void; dispose(): void };

export function createShuffleMenu(hooks: Hooks): ShuffleMenu {
  let open = false;
  let last: { vm: ShellVM; ui: UiState } | null = null;
  const go = el("button", { type: "button", class: "cr-btn is-split-main", title: `${TEXT.shuffle} (R)`, "aria-keyshortcuts": "R" }, [icon("dice"), el("span", { class: "cr-hide-narrow", text: TEXT.shuffle })]);
  const caret = el("button", { type: "button", class: "cr-btn is-split-caret", "aria-haspopup": "true", "aria-expanded": "false", "aria-label": TEXT.shuffleTitle, title: TEXT.shuffleTitle }, [icon("chevron")]);
  const menu = el("div", { class: "cr-menu cr-shuffle-menu", role: "group", "aria-label": TEXT.shuffleTitle, hidden: true });
  const root = el("div", { class: "cr-split" }, [go, caret, menu]);

  const run = (): void => { if (last) hooks.run(last.vm.shuffle.run((Math.random() * 2 ** 31) >>> 0)); };
  go.addEventListener("click", run);
  caret.addEventListener("click", () => { open = !open; if (last) draw(); if (open) menu.querySelector<HTMLElement>("input")?.focus(); });
  menu.addEventListener("keydown", (e) => { if (e.key === "Escape") { e.stopPropagation(); open = false; draw(); caret.focus(); } });
  const outside = (e: PointerEvent): void => {
    if (open && !root.contains(e.target as Node)) { open = false; draw(); }
  };
  document.addEventListener("pointerdown", outside, true);

  function draw(): void {
    menu.hidden = !open;
    caret.setAttribute("aria-expanded", open ? "true" : "false");
    if (!open || !last) return;
    const { vm, ui } = last;
    const setParts = (parts: UiState["shuffleParts"]): void => hooks.run({ ui: { shuffleParts: parts } });
    const rows = vm.shuffle.parts.map((p) => {
      const cb = el("input", { type: "checkbox", checked: p.on, disabled: p.locked, "data-fk": `shuffle:${p.id}` });
      cb.addEventListener("change", () => setParts(cb.checked ? [...ui.shuffleParts, p.id] : ui.shuffleParts.filter((x) => x !== p.id)));
      return el("label", { class: `cr-check${p.locked ? " is-locked" : ""}`, title: p.locked ? TEXT.shuffleLocked : undefined }, [
        cb, el("span", { text: p.label }), p.locked ? icon("lock", "cr-ico is-faint") : null,
      ]);
    });
    const all = el("button", { type: "button", class: "cr-link", text: TEXT.shuffleAll });
    all.addEventListener("click", () => setParts([...RANDOM_PARTS]));
    const none = el("button", { type: "button", class: "cr-link", text: TEXT.shuffleNone });
    none.addEventListener("click", () => setParts([]));
    const now = el("button", { type: "button", class: "cr-btn is-primary is-block" }, [icon("dice"), TEXT.shuffleRun]);
    now.addEventListener("click", run);
    const focused = (document.activeElement as HTMLElement | null)?.getAttribute("data-fk");
    menu.replaceChildren(
      el("div", { class: "cr-menu-head" }, [el("strong", { text: TEXT.shuffleTitle }), el("span", {}, [all, none])]),
      el("div", { class: "cr-menu-grid" }, rows), now,
    );
    if (focused) menu.querySelector<HTMLElement>(`[data-fk="${focused}"]`)?.focus();
  }

  return {
    root,
    render(vm, ui) { last = { vm, ui }; draw(); },
    close() { if (!open) return false; open = false; draw(); return true; },
    run,
    dispose() { document.removeEventListener("pointerdown", outside, true); },
  };
}
