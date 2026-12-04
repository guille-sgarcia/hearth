/** Stacked layers (skin details, placed tattoos): one row each, with strength, select and remove. */
import { el, icon, type Hooks } from "./dom";
import { sliderRow } from "./slider";
import { TEXT, type Section } from "./viewmodel";

type LayersVM = Extract<Section, { kind: "layers" }>;

export function layerList(vm: LayersVM, hooks: Hooks): HTMLElement {
  const sec = el("section", { class: "cr-sec cr-sec-layers" }, [
    el("div", { class: "cr-sec-head" }, [el("h3", { class: "cr-sec-title", text: vm.title }), el("span", { class: "cr-scope", text: String(vm.rows.length) })]),
  ]);
  if (!vm.rows.length) {
    sec.append(el("p", { class: "cr-empty", text: vm.empty }));
    return sec;
  }
  const list = el("ul", { class: "cr-layers" });
  for (const r of vm.rows) {
    const pick = el("button", { type: "button", class: "cr-layer-pick", "data-fk": `layer:${vm.id}:${r.id}`, "aria-pressed": r.selected ? "true" : "false" }, [
      el("span", { class: "cr-layer-dot", style: r.colour ? `--c:${r.colour}` : "", "aria-hidden": "true" }),
      el("span", { class: "cr-layer-text" }, [el("strong", { text: r.label }), el("span", { text: r.detail })]),
    ]);
    pick.addEventListener("click", () => hooks.run(r.select));
    const rm = el("button", { type: "button", class: "cr-icon-btn", "aria-label": `${TEXT.remove}: ${r.label}`, title: TEXT.remove, "data-fk": `layer-rm:${vm.id}:${r.id}` }, [icon("trash")]);
    rm.addEventListener("click", () => hooks.run(r.remove));
    list.append(el("li", { class: `cr-layer${r.selected ? " is-on" : ""}` }, [el("div", { class: "cr-layer-top" }, [pick, rm]), sliderRow(r.amount, hooks)]));
  }
  sec.append(list);
  return sec;
}
