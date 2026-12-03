/**
 * A swatch row: a radio group of colours from the item's set, a "custom" chip when the chosen
 * colour is not in the set, and a last "+" chip that opens the free colour picker.
 */
import { arrowNav, el, icon, type Hooks } from "./dom";
import { TEXT, type Section } from "./viewmodel";

type RowVM = Extract<Section, { kind: "swatches" }>;

function chip(hex: string, label: string, on: boolean, fk: string, onPick: () => void, extra = ""): HTMLButtonElement {
  const b = el("button", {
    type: "button", role: "radio", "aria-checked": on ? "true" : "false", "aria-label": label, title: label,
    class: `cr-swatch${on ? " is-on" : ""}${extra}`, "data-fk": fk, tabindex: on ? 0 : -1, style: `--c:${hex}`,
  });
  b.addEventListener("click", onPick);
  return b;
}

export function swatchRow(vm: RowVM, hooks: Hooks): HTMLElement {
  const radios: HTMLButtonElement[] = [];
  const row = el("div", { class: "cr-swatches", role: "radiogroup", "aria-label": vm.label || TEXT.colourLabel });
  const groupAt = new Map((vm.groups ?? []).map((g) => [g.from, g.label]));
  vm.swatches.forEach((s, i) => {
    const label = groupAt.get(i);
    if (label) row.append(el("span", { class: "cr-swatch-group", text: label }));
    const b = chip(s.hex, s.label, s.selected, `swatch:${vm.id}:${s.hex}`, () => hooks.run(vm.choose(s.hex)));
    radios.push(b);
    row.append(b);
  });
  if (vm.custom) {
    const b = chip(vm.value, `${TEXT.custom} ${vm.value}`, true, `swatch:${vm.id}:custom`, () => undefined, " is-custom");
    radios.push(b);
    row.append(b);
  }
  if (!radios.some((r) => r.tabIndex === 0) && radios[0]) radios[0].tabIndex = 0;
  const add = el("button", { type: "button", class: "cr-swatch is-add", "aria-label": TEXT.addColour, title: TEXT.addColour, "data-fk": `swatch:${vm.id}:add` }, [icon("plus")]);
  add.addEventListener("click", () => hooks.pick(add, vm.value || "#888888", vm.label || TEXT.colourLabel, (hex) => hooks.run(vm.choose(hex))));
  row.append(add);
  row.addEventListener("keydown", (e) => arrowNav(e, radios));
  return el("section", { class: "cr-sec cr-sec-swatches" }, [
    el("div", { class: "cr-sec-head" }, [
      el("h3", { class: "cr-sec-title", text: vm.label }),
      vm.custom ? el("span", { class: "cr-scope", text: TEXT.custom }) : null,
    ]),
    row,
  ]);
}
