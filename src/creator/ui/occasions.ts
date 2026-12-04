/**
 * The occasion strip: six occasions, each with 1–5 numbered outfits (the first is the default),
 * and the current outfit's actions: new, duplicate, rename, make default, shuffle, save, delete.
 * Below 900 px the occasions fold into one dropdown.
 */
import { el, icon, type Hooks } from "./dom";
import { fmt, TEXT, type StripVM } from "./viewmodel";
import { OCCASION_LABELS } from "../../sim/look/types";

export type StripActions = { saveOutfit(): void };
export type Strip = { root: HTMLElement; render(vm: StripVM | null): void };

export function createStrip(hooks: Hooks, act: StripActions): Strip {
  const root = el("footer", { class: "cr-strip", "aria-label": TEXT.outfitList });
  let last: StripVM | null = null;
  const seed = (): number => (Math.random() * 2 ** 31) >>> 0;

  function iconBtn(name: Parameters<typeof icon>[0], label: string, fn: () => void, disabled = false, fk = ""): HTMLButtonElement {
    const b = el("button", { type: "button", class: "cr-icon-btn", "aria-label": label, title: label, disabled: disabled ? true : undefined, "data-fk": fk || `strip:${label}` }, [icon(name)]);
    b.addEventListener("click", fn);
    return b;
  }

  function render(vm: StripVM | null): void {
    last = vm;
    root.hidden = !vm;
    if (!vm) { root.replaceChildren(); return; }
    const focused = root.contains(document.activeElement) ? (document.activeElement as HTMLElement).getAttribute("data-fk") : null;

    const occ = el("div", { class: "cr-occasions", role: "group", "aria-label": TEXT.outfitList });
    for (const o of vm.occasions) {
      const pips = o.outfits.map((p) => {
        const b = el("button", {
          type: "button", class: `cr-pip${p.selected ? " is-on" : ""}${p.isDefault ? " is-default" : ""}`, "aria-pressed": p.selected ? "true" : "false",
          "aria-label": `${o.label}, ${p.name}${p.isDefault ? `, ${TEXT.outfitIsDefault}` : ""}`, title: p.name, "data-fk": `pip:${o.id}:${p.id}`,
        }, [p.label]);
        b.addEventListener("click", () => hooks.run(vm.select(o.id, p.id)));
        return b;
      });
      const name = el("button", { type: "button", class: "cr-occ-name", "data-fk": `occ:${o.id}`, "aria-pressed": o.selected ? "true" : "false", text: o.label });
      name.addEventListener("click", () => hooks.run(vm.select(o.id)));
      const group = el("div", { class: `cr-occ${o.selected ? " is-on" : ""}` }, [name, el("div", { class: "cr-pips" }, pips)]);
      if (o.selected && vm.canAdd) {
        const add = el("button", { type: "button", class: "cr-pip is-add", "aria-label": `${TEXT.outfitAdd}: ${TEXT.outfitAddFresh}`, title: `${TEXT.outfitAdd}: ${TEXT.outfitAddFresh}`, "data-fk": "strip:add" }, [icon("plus")]);
        add.addEventListener("click", () => hooks.run(vm.add("default", seed())));
        group.querySelector(".cr-pips")!.append(add);
      }
      occ.append(group);
    }

    // narrow: one dropdown
    const select = el("select", { class: "cr-occ-select", "aria-label": TEXT.outfitList, "data-fk": "strip:select" });
    for (const o of vm.occasions) {
      const g = el("optgroup", { label: o.label });
      for (const p of o.outfits) g.append(el("option", { value: `${o.id}|${p.id}`, selected: p.selected ? true : undefined, text: `${o.label} · ${p.name}` }));
      select.append(g);
    }
    select.addEventListener("change", () => {
      const [o, id] = select.value.split("|");
      hooks.run(vm.select(o as StripVM["current"]["occasion"], id));
    });

    const cur = vm.current;
    const title = el("div", { class: "cr-strip-current" }, [
      el("small", { text: OCCASION_LABELS[cur.occasion] }),
      el("strong", { text: cur.name }),
      vm.isDefault && cur.count > 1 ? el("span", { class: "cr-badge is-soft", text: TEXT.outfitIsDefault }) : null,
    ]);
    const actions = el("div", { class: "cr-strip-actions" }, [
      iconBtn("copy", TEXT.outfitDuplicate, () => hooks.run(vm.add("copy", seed())), !vm.canAdd, "strip:dup"),
      iconBtn("edit", TEXT.outfitRename, async () => {
        const name = await hooks.prompt({ title: TEXT.outfitRename, label: TEXT.outfitName, value: cur.name, ok: TEXT.outfitRename });
        if (name !== null && last) hooks.run(last.rename(name));
      }, false, "strip:rename"),
      iconBtn("star", vm.isDefault ? TEXT.outfitIsDefault : TEXT.outfitDefault, () => hooks.run(vm.makeDefault()), vm.isDefault, "strip:default"),
      iconBtn("dice", TEXT.outfitReroll, () => hooks.run(vm.reroll(seed())), false, "strip:reroll"),
      iconBtn("save", TEXT.outfitSave, act.saveOutfit, false, "strip:save"),
      iconBtn("trash", TEXT.outfitDelete, async () => {
        const ok = await hooks.confirm({ title: TEXT.deleteOutfitQ, body: fmt(TEXT.deleteOutfitBody, cur.name, OCCASION_LABELS[cur.occasion]), ok: TEXT.confirmDelete, danger: true });
        if (ok && last) hooks.run(last.remove());
      }, !vm.canDelete, "strip:delete"),
    ]);
    root.replaceChildren(occ, select, el("div", { class: "cr-strip-side" }, [title, actions]));
    if (focused) root.querySelector<HTMLElement>(`[data-fk="${CSS.escape(focused)}"]`)?.focus({ preventScroll: true });
  }

  return { root, render };
}
