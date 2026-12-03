/**
 * One labelled slider. `input` previews (shape keys only) and `change` commits one undo step
 * (group "drag:<key>"), so a whole drag, or a run of arrow-key nudges, is a single change.
 */
import { el, nextId, type Hooks } from "./dom";
import { TEXT, type SliderVM } from "./viewmodel";

/** The number shown beside a slider: centred keys read −50…+50, one-sided keys 0…100. */
export function sliderText(vm: Pick<SliderVM, "key" | "min" | "max" | "unipolar">, v: number): string {
  if (vm.key.endsWith(":scale")) return `${Math.round(v * 100)}%`;
  if (vm.key.endsWith(":turn")) return `${Math.round(v * 90)}°`;
  if (vm.unipolar || vm.min !== 0 || vm.max !== 1 || vm.key.startsWith("amount") || vm.key.includes(":amount") || vm.key.startsWith("detail") || vm.key.startsWith("tattoo")) {
    return String(Math.round(((v - vm.min) / (vm.max - vm.min)) * 100));
  }
  const n = Math.round((v - 0.5) * 100);
  return n > 0 ? `+${n}` : String(n);
}

/** Arrow-key nudges this close together are one undo step. */
export const NUDGE_MERGE_MS = 600;
let nudgeTimer: ReturnType<typeof setTimeout> | null = null;

/**
 * A keyboard nudge: one step in `group`, left open for a moment so the next nudge joins it. A
 * mouse change (or any other run) closes it at once.
 */
export function nudge(hooks: Hooks, run: () => void): void {
  if (nudgeTimer) clearTimeout(nudgeTimer);
  run();
  nudgeTimer = setTimeout(() => { nudgeTimer = null; hooks.endGroup(); }, NUDGE_MERGE_MS);
}
export function endNudge(hooks: Hooks): void {
  if (!nudgeTimer) return;
  clearTimeout(nudgeTimer);
  nudgeTimer = null;
  hooks.endGroup();
}

export function sliderRow(vm: SliderVM, hooks: Hooks): HTMLElement {
  const id = nextId("cr-sl");
  const centred = !vm.unipolar && vm.min === 0 && vm.max === 1 && vm.def === 0.5;
  const input = el("input", {
    type: "range", id, min: vm.min, max: vm.max, step: vm.step, value: vm.value, "data-fk": `slider:${vm.key}`,
    "aria-valuetext": sliderText(vm, vm.value),
  });
  const out = el("output", { for: id, class: "cr-slider-val", text: sliderText(vm, vm.value) });
  const label = el("label", { for: id, class: "cr-slider-label", title: "Double-click to reset" }, [vm.label, vm.planned ? el("span", { class: "cr-soon", text: TEXT.soon }) : null]);
  const row = el("div", { class: `cr-slider${vm.planned ? " is-planned" : ""}${centred ? " is-centred" : ""}` }, [
    el("div", { class: "cr-slider-head" }, [label, out]),
    el("div", { class: "cr-slider-track" }, [input]),
  ]);
  const paint = (v: number): void => {
    const p = ((v - vm.min) / (vm.max - vm.min)) * 100;
    row.style.setProperty("--p", `${p}%`);
    out.textContent = sliderText(vm, v);
    input.setAttribute("aria-valuetext", out.textContent);
  };
  paint(vm.value);
  input.addEventListener("input", () => {
    const v = Number(input.value);
    paint(v);
    const look = vm.preview(v);
    if (look) hooks.preview(look);
  });
  let keyed = false;
  input.addEventListener("keydown", (e) => { keyed = /^(Arrow|Page|Home|End)/.test(e.key); });
  input.addEventListener("pointerdown", () => { keyed = false; });
  input.addEventListener("change", () => {
    const group = `drag:${vm.key}`;
    if (keyed) {
      nudge(hooks, () => hooks.run(vm.set(Number(input.value)), group));
      return;
    }
    endNudge(hooks);
    hooks.run(vm.set(Number(input.value)), group);
    hooks.endGroup();
  });
  label.addEventListener("dblclick", () => {
    input.value = String(vm.def);
    paint(vm.def);
    hooks.run(vm.set(vm.def));
  });
  return row;
}
