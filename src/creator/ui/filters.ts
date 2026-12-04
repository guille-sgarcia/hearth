/** Search and filters over the drawer's item grid: text, every occasion, cut, mood, facets, colour. */
import { el, icon, nextId, type Hooks } from "./dom";
import { EMPTY_FILTERS, TEXT, toggleFilter, type FilterState, type FiltersVM } from "./viewmodel";

export function filterBar(vm: FiltersVM, state: FilterState, open: boolean, setOpen: (o: boolean) => void, hooks: Hooks): HTMLElement {
  const set = (f: FilterState): void => hooks.run({ ui: { filters: f } });
  const sid = nextId("cr-search");
  const search = el("input", {
    id: sid, type: "search", class: "cr-search-input", placeholder: TEXT.search, value: vm.text, "data-fk": "filter:search",
    autocomplete: "off", spellcheck: "false",
  });
  search.addEventListener("input", () => set({ ...state, text: search.value }));
  search.addEventListener("keydown", (e) => { if (e.key === "Escape" && search.value) { e.stopPropagation(); set({ ...state, text: "" }); } });
  const panelId = nextId("cr-filters");
  const toggle = el("button", {
    type: "button", class: `cr-chip-btn${vm.active ? " is-active" : ""}`, "aria-expanded": open ? "true" : "false", "aria-controls": panelId,
    "data-fk": "filter:toggle",
  }, [icon("filter"), TEXT.filters, vm.active ? el("span", { class: "cr-count", text: String(vm.active) }) : null]);
  toggle.addEventListener("click", () => setOpen(!open));
  const bar = el("div", { class: "cr-filterbar" }, [
    el("label", { class: "cr-search", for: sid }, [icon("search"), el("span", { class: "cr-sr", text: TEXT.search }), search]),
    toggle,
  ]);
  const wrap = el("div", { class: "cr-filters" }, [bar]);
  if (!open) return wrap;
  const panel = el("div", { class: "cr-filter-panel", id: panelId });
  if (vm.everything !== null) {
    const cb = el("input", { type: "checkbox", checked: vm.everything, "data-fk": "filter:everything" });
    cb.addEventListener("change", () => set({ ...state, everything: cb.checked }));
    panel.append(el("label", { class: "cr-check" }, [cb, el("span", { text: TEXT.showEverything })]));
  }
  for (const g of vm.groups) {
    const row = el("div", { class: `cr-filter-opts${g.id === "family" ? " is-dots" : ""}`, role: "group", "aria-label": g.label });
    for (const o of g.options) {
      const b = el("button", {
        type: "button", class: `cr-filter-opt${o.on ? " is-on" : ""}`, "aria-pressed": o.on ? "true" : "false", "data-fk": `filter:${g.id}:${o.id}`,
        title: o.label, "aria-label": g.id === "family" ? `${g.label}: ${o.label}` : undefined, style: o.hex ? `--c:${o.hex}` : undefined,
      }, g.id === "family" ? [] : [o.label, o.count !== undefined ? el("span", { class: "cr-count is-soft", text: String(o.count) }) : null]);
      b.addEventListener("click", () => set(toggleFilter(state, g.id, o.id)));
      row.append(b);
    }
    panel.append(el("div", { class: "cr-filter-group" }, [el("span", { class: "cr-filter-label", text: g.label }), row]));
  }
  const clear = el("button", { type: "button", class: "cr-link", text: TEXT.clearFilters, disabled: !vm.active && !vm.text ? true : undefined });
  clear.addEventListener("click", () => set({ ...EMPTY_FILTERS }));
  panel.append(clear);
  wrap.append(panel);
  return wrap;
}
