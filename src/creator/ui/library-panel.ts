/**
 * "My library": saved people, outfits and styles in this browser. Save, use, add as a new person,
 * copy as text, paste, delete. Storage and the library services (WP2) may be missing: every call
 * is guarded and the panel says so instead of failing.
 */
import { el, icon, type Hooks } from "./dom";
import { applySavedAction, fmt, TEXT } from "./viewmodel";
import { exportLook, importLook, loadLibrary, removeFromLibrary, saveToLibrary, styledFrom, type LibraryStore } from "../../sim/look/library";
import { LIBRARY_KEY, OCCASION_LABELS, type Catalogue, type LookV2, type SavedLook, type Wearing } from "../../sim/look/types";
import { outfitOf } from "../../sim/look/project";

export type LibKind = SavedLook["kind"];
/** A library entry before it has an id and a date (distributes over the three kinds). */
type NewEntry = SavedLook extends infer T ? (T extends SavedLook ? Omit<T, "id" | "savedAt"> : never) : never;

export function storeFrom(storage: Storage | null): LibraryStore | null {
  if (!storage) return null;
  try {
    storage.getItem(LIBRARY_KEY);
  } catch {
    return null;
  }
  return {
    read: () => { try { return storage.getItem(LIBRARY_KEY); } catch { return null; } },
    write: (text) => { storage.setItem(LIBRARY_KEY, text); },
  };
}

export type LibraryDeps = {
  store: LibraryStore | null; cat: Catalogue; look: LookV2; wearing: Wearing; who: string;
  kind: LibKind; setKind(k: LibKind): void; hooks: Hooks;
  /** The Looks tab's "Apply to" for saved styles (default: everywhere). */
  where?: "all" | "here";
};

/** Ask for a name and save the person, the current outfit or the style (hair, makeup, clothes). */
export async function saveFlow(d: Omit<LibraryDeps, "setKind" | "store"> & { store: LibraryStore | null }): Promise<void> {
  const { hooks } = d;
  if (!d.store) { hooks.toast(TEXT.libNoStore); return; }
  const outfit = outfitOf(d.look, d.wearing);
  const saveLabel = d.kind === "person" ? TEXT.libSavePerson : d.kind === "outfit" ? TEXT.libSaveOutfit : TEXT.libSaveStyle;
  const suggestion = d.kind === "person" ? d.who : d.kind === "outfit" ? `${OCCASION_LABELS[d.wearing.occasion]}: ${outfit.name ?? d.who}` : `${d.who}, style`;
  const name = await hooks.prompt({ title: saveLabel, label: TEXT.libName, value: suggestion, ok: TEXT.save });
  if (!name?.trim()) return;
  try {
    const { id: _id, ...rest } = outfit;
    void _id;
    const entry: NewEntry =
      d.kind === "person" ? { kind: "person", name: name.trim(), look: structuredClone(d.look), displayName: d.who }
        : d.kind === "outfit" ? { kind: "outfit", name: name.trim(), occasion: d.wearing.occasion, outfit: structuredClone(rest) }
          : { kind: "styled", name: name.trim(), styled: styledFrom(d.look, d.wearing) };
    saveToLibrary(d.store, entry, new Date());
    forgetLibrary(d.store);
    hooks.toast(TEXT.libSaved);
  } catch {
    hooks.toast(TEXT.libUnavailable);
  }
  hooks.run({});
}

/**
 * The saved looks, read and validated once and kept until this panel saves, deletes or imports
 * (the drawer renders on every change; reading storage and validating every saved person each
 * time was most of a render).
 */
const loaded = new WeakMap<LibraryStore, { cat: Catalogue; entries: SavedLook[] }>();

export function libraryEntries(store: LibraryStore, cat: Catalogue): SavedLook[] {
  const hit = loaded.get(store);
  if (hit && hit.cat === cat) return hit.entries;
  let entries: SavedLook[];
  try {
    entries = loadLibrary(store, cat);
  } catch {
    entries = [];
  }
  loaded.set(store, { cat, entries });
  return entries;
}

/** Read the library again on the next render (after a write). */
export function forgetLibrary(store: LibraryStore): void {
  loaded.delete(store);
}

export function libraryPanel(d: LibraryDeps): HTMLElement {
  const { hooks } = d;
  const sec = el("section", { class: "cr-sec cr-library" });
  const kinds: [LibKind, string][] = [["person", TEXT.libPeople], ["outfit", TEXT.libOutfits], ["styled", TEXT.libStyles]];
  const tabs = el("div", { class: "cr-seg", role: "tablist", "aria-label": TEXT.looks });
  for (const [k, label] of kinds) {
    const b = el("button", { type: "button", role: "tab", class: `cr-seg-opt${k === d.kind ? " is-on" : ""}`, "aria-selected": k === d.kind ? "true" : "false", "data-fk": `lib:kind:${k}`, text: label });
    b.addEventListener("click", () => d.setKind(k));
    tabs.append(b);
  }
  sec.append(tabs);
  if (!d.store) {
    sec.append(el("p", { class: "cr-empty", text: TEXT.libNoStore }));
    return sec;
  }
  const store = d.store;
  const saveLabel = d.kind === "person" ? TEXT.libSavePerson : d.kind === "outfit" ? TEXT.libSaveOutfit : TEXT.libSaveStyle;
  const save = el("button", { type: "button", class: "cr-btn is-primary is-block", "data-fk": `lib:save:${d.kind}` }, [icon("save"), saveLabel]);
  save.addEventListener("click", () => void saveFlow({ ...d, store }));
  sec.append(save);

  if (d.kind === "styled") {
    const where = d.where ?? "all";
    const row = el("div", { class: "cr-seg", role: "radiogroup", "aria-label": TEXT.styledApplyTo });
    for (const [id, label] of [["all", TEXT.styledAll], ["here", TEXT.styledHere]] as const) {
      const b = el("button", {
        type: "button", role: "radio", class: `cr-seg-opt${id === where ? " is-on" : ""}`, "aria-checked": id === where ? "true" : "false",
        "data-fk": `lib:where:${id}`, text: label,
      });
      b.addEventListener("click", () => hooks.run({ ui: { styledWhere: id } }));
      row.append(b);
    }
    sec.append(el("section", { class: "cr-sec cr-sec-seg" }, [el("span", { class: "cr-field-label", text: TEXT.styledApplyTo }), row]));
  }

  const entries = libraryEntries(store, d.cat).filter((e) => e.kind === d.kind);
  if (!entries.length) sec.append(el("p", { class: "cr-empty", text: TEXT.libEmpty }));
  const list = el("ul", { class: "cr-lib-list" });
  for (const e of entries) {
    const when = (() => { try { return new Date(e.savedAt).toLocaleDateString(); } catch { return ""; } })();
    const sub = e.kind === "outfit" ? OCCASION_LABELS[e.occasion] : when;
    const use = el("button", { type: "button", class: "cr-btn is-small", text: TEXT.libApply, "data-fk": `lib:use:${e.id}` });
    use.addEventListener("click", () => {
      hooks.run(applySavedAction(e, d.look, d.wearing, { where: d.where }));
    });
    const actions: HTMLElement[] = [use];
    if (e.kind === "person") {
      const add = el("button", { type: "button", class: "cr-icon-btn", "aria-label": `${TEXT.libAddMember}: ${e.name}`, title: TEXT.libAddMember }, [icon("person")]);
      add.addEventListener("click", () => {
        hooks.run(applySavedAction(e, d.look, d.wearing, { asNewMember: true }));
      });
      actions.push(add);
    }
    const exp = el("button", { type: "button", class: "cr-icon-btn", "aria-label": `${TEXT.libExport}: ${e.name}`, title: TEXT.libExport }, [icon("copy")]);
    exp.addEventListener("click", async () => {
      let text: string;
      try {
        text = exportLook(e);
      } catch {
        hooks.toast(TEXT.libUnavailable);
        return;
      }
      try {
        await navigator.clipboard.writeText(text);
        hooks.toast(TEXT.libCopied);
      } catch {
        await hooks.prompt({ title: TEXT.libExport, label: e.name, value: text, ok: TEXT.close });
      }
    });
    const del = el("button", { type: "button", class: "cr-icon-btn", "aria-label": `${TEXT.libDelete}: ${e.name}`, title: TEXT.libDelete }, [icon("trash")]);
    del.addEventListener("click", async () => {
      if (!(await hooks.confirm({ title: fmt(TEXT.libDeleteQ, e.name), body: TEXT.libDeleteBody, ok: TEXT.confirmDelete, danger: true }))) return;
      try { removeFromLibrary(store, e.id); } catch { hooks.toast(TEXT.libUnavailable); }
      forgetLibrary(store);
      hooks.run({});
    });
    actions.push(exp, del);
    list.append(el("li", { class: "cr-lib-item" }, [
      el("div", { class: "cr-lib-text" }, [el("strong", { text: e.name }), el("span", { text: sub })]),
      el("div", { class: "cr-lib-actions" }, actions),
    ]));
  }
  sec.append(list);

  const ta = el("textarea", { class: "cr-input is-area", rows: 2, placeholder: TEXT.libImportHint, "aria-label": TEXT.libImport, spellcheck: "false" });
  const go = el("button", { type: "button", class: "cr-btn is-small", text: TEXT.libImportGo });
  go.addEventListener("click", () => {
    const res = importLook(ta.value.trim(), d.cat);
    if ("error" in res) { hooks.toast(res.error); return; }
    try {
      const { id: _i, savedAt: _s, ...rest } = res;
      void _i; void _s;
      saveToLibrary(store, rest, new Date());
      forgetLibrary(store);
      hooks.toast(TEXT.libSaved);
      hooks.run({ ui: {} });
    } catch {
      hooks.toast(TEXT.libUnavailable);
    }
  });
  sec.append(el("details", { class: "cr-lib-import" }, [el("summary", { text: TEXT.libImport }), ta, go]));
  return sec;
}
