/**
 * The build pad: one dot on a square, softness across and muscle up. Dragging previews; letting
 * go is one undo step. Arrow keys nudge (Shift for bigger steps); the two sliders below are its
 * keyboard and screen-reader twins.
 */
import { el, type Hooks } from "./dom";
import { endNudge, nudge } from "./slider";
import { TEXT, type Section } from "./viewmodel";

type PadVM = Extract<Section, { kind: "pad" }>;

/** The puck's radius plus its ring, in pixels. */
const PAD_INSET = 16;

export function padView(vm: PadVM, hooks: Hooks): HTMLElement {
  let x = vm.x.value, y = vm.y.value;
  const puck = el("div", {
    class: "cr-pad-puck", tabindex: 0, role: "slider", "data-fk": "pad", "aria-label": TEXT.pad,
    "aria-valuemin": 0, "aria-valuemax": 100,
  });
  const ghost = el("div", { class: "cr-pad-ghost", "aria-hidden": "true" });
  const area = el("div", { class: "cr-pad-area" }, [
    el("span", { class: "cr-pad-corner is-tl", text: TEXT.toned }), el("span", { class: "cr-pad-corner is-tr", text: "Powerful" }),
    el("span", { class: "cr-pad-corner is-bl", text: TEXT.slight }), el("span", { class: "cr-pad-corner is-br", text: TEXT.heavy }),
    ghost, puck,
  ]);
  const wrap = el("div", { class: "cr-pad" }, [
    el("div", { class: "cr-pad-y", "aria-hidden": "true", text: `${TEXT.padY} ↑` }),
    area,
    el("div", { class: "cr-pad-x", "aria-hidden": "true", text: `${TEXT.padX} →` }),
    el("p", { class: "cr-hint", text: TEXT.padHint }),
  ]);
  // (The puck's centre keeps its radius inside the square, so at the corners it stays in the box.)
  const place = (el2: HTMLElement, px: number, py: number): void => {
    el2.style.left = `calc(${PAD_INSET}px + (100% - ${2 * PAD_INSET}px) * ${px.toFixed(4)})`;
    el2.style.top = `calc(${PAD_INSET}px + (100% - ${2 * PAD_INSET}px) * ${(1 - py).toFixed(4)})`;
  };
  const paint = (): void => {
    place(puck, x, y);
    puck.setAttribute("aria-valuenow", String(Math.round(y * 100)));
    puck.setAttribute("aria-valuetext", `${TEXT.padX} ${Math.round(x * 100)}, ${TEXT.padY} ${Math.round(y * 100)}`);
  };
  place(ghost, vm.x.value, vm.y.value);
  paint();

  const fromEvent = (e: PointerEvent): void => {
    const r = area.getBoundingClientRect();
    const w = Math.max(1, r.width - 2 * PAD_INSET), h = Math.max(1, r.height - 2 * PAD_INSET);
    x = Math.min(1, Math.max(0, (e.clientX - r.left - PAD_INSET) / w));
    y = Math.min(1, Math.max(0, 1 - (e.clientY - r.top - PAD_INSET) / h));
    paint();
    hooks.preview(vm.preview(x, y));
  };
  let dragging = false;
  area.addEventListener("pointerdown", (e) => {
    dragging = true;
    area.setPointerCapture(e.pointerId);
    wrap.classList.add("is-dragging");
    puck.focus({ preventScroll: true });
    fromEvent(e);
    e.preventDefault();
  });
  area.addEventListener("pointermove", (e) => { if (dragging) fromEvent(e); });
  const end = (e: PointerEvent): void => {
    if (!dragging) return;
    dragging = false;
    wrap.classList.remove("is-dragging");
    if (area.hasPointerCapture(e.pointerId)) area.releasePointerCapture(e.pointerId);
    endNudge(hooks);
    hooks.run(vm.set(x, y), "drag:pad");
    hooks.endGroup();
  };
  area.addEventListener("pointerup", end);
  area.addEventListener("pointercancel", end);
  puck.addEventListener("keydown", (e) => {
    const step = e.shiftKey ? 0.1 : 0.02;
    const d: Record<string, [number, number]> = { ArrowLeft: [-step, 0], ArrowRight: [step, 0], ArrowUp: [0, step], ArrowDown: [0, -step] };
    const m = d[e.key];
    if (!m) return;
    e.preventDefault();
    e.stopPropagation();
    x = Math.min(1, Math.max(0, x + m[0]));
    y = Math.min(1, Math.max(0, y + m[1]));
    paint();
    nudge(hooks, () => hooks.run(vm.set(x, y), "drag:pad"));
  });
  return wrap;
}
