/**
 * The top bar: household members (pick, add, copy, remove), the person's names and frame,
 * undo/redo, shuffle, saved looks, Cancel and Done. A name edit is one undo step, on blur or Enter.
 */
import { el, icon, nextId, type Hooks } from "./dom";
import { createShuffleMenu, type ShuffleMenu } from "./shuffle-menu";
import { fmt, TEXT, type ShellVM, type UiState } from "./viewmodel";

export type TopbarActions = { done(): void; cancel(): void; undo(): void; redo(): void; looks(): void; removeMember(i: number): void };
export type Topbar = { root: HTMLElement; shuffle: ShuffleMenu; render(vm: ShellVM, ui: UiState): void; closeMenus(): boolean; dispose(): void };

export function createTopbar(hooks: Hooks, act: TopbarActions): Topbar {
  let last: ShellVM | null = null;
  let addOpen = false;

  // members
  const members = el("div", { class: "cr-members", role: "tablist", "aria-label": "Household" });
  const addBtn = el("button", { type: "button", class: "cr-member-add", "aria-label": TEXT.addPerson, title: TEXT.addPerson, "aria-haspopup": "true", "aria-expanded": "false" }, [icon("plus")]);
  const addMenu = el("div", { class: "cr-menu cr-add-menu", hidden: true, role: "menu" });
  const memberWrap = el("div", { class: "cr-members-wrap" }, [members, el("div", { class: "cr-add-wrap" }, [addBtn, addMenu])]);
  addBtn.addEventListener("click", () => { addOpen = !addOpen; drawAdd(); });
  addMenu.addEventListener("keydown", (e) => { if (e.key === "Escape") { e.stopPropagation(); addOpen = false; drawAdd(); addBtn.focus(); } });
  function drawAdd(): void {
    addMenu.hidden = !addOpen;
    addBtn.setAttribute("aria-expanded", addOpen ? "true" : "false");
    if (!addOpen || !last) return;
    const vm = last;
    const fresh = el("button", { type: "button", role: "menuitem", class: "cr-menu-item" }, [icon("person"), TEXT.newPerson]);
    fresh.addEventListener("click", () => { addOpen = false; drawAdd(); hooks.run(vm.top.addMember(false)); });
    const copy = el("button", { type: "button", role: "menuitem", class: "cr-menu-item" }, [icon("copy"), fmt(TEXT.copyPerson, vm.top.first)]);
    copy.addEventListener("click", () => { addOpen = false; drawAdd(); hooks.run(vm.top.addMember(true)); });
    addMenu.replaceChildren(fresh, copy);
    fresh.focus();
  }
  const outside = (e: PointerEvent): void => {
    if (addOpen && !memberWrap.contains(e.target as Node)) { addOpen = false; drawAdd(); }
  };
  document.addEventListener("pointerdown", outside, true);

  // names and frame
  const firstId = nextId("cr-first"), familyId = nextId("cr-family");
  const first = el("input", { id: firstId, class: "cr-name-input", type: "text", maxlength: 24, autocomplete: "off", spellcheck: "false" });
  const family = el("input", { id: familyId, class: "cr-name-input is-family", type: "text", maxlength: 24, autocomplete: "off", spellcheck: "false" });
  const commitName = (): void => { if (last) hooks.run(last.top.setName(first.value, family.value)); };
  for (const input of [first, family]) {
    input.addEventListener("blur", commitName);
    input.addEventListener("keydown", (e) => {
      if (e.key === "Enter") { e.preventDefault(); input.blur(); }
      if (e.key === "Escape" && last) { e.stopPropagation(); first.value = last.top.first; family.value = last.top.family; input.blur(); }
    });
  }
  const frameSeg = el("div", { class: "cr-seg is-small", role: "radiogroup", "aria-label": TEXT.frame });
  const names = el("div", { class: "cr-names" }, [
    el("label", { class: "cr-sr", for: firstId, text: TEXT.firstName }), first,
    el("label", { class: "cr-sr", for: familyId, text: TEXT.familyName }), family,
    frameSeg,
  ]);

  // history and actions
  const undo = el("button", { type: "button", class: "cr-icon-btn is-bar", "aria-keyshortcuts": "Control+Z" }, [icon("undo")]);
  const redo = el("button", { type: "button", class: "cr-icon-btn is-bar", "aria-keyshortcuts": "Control+Shift+Z" }, [icon("redo")]);
  undo.addEventListener("click", act.undo);
  redo.addEventListener("click", act.redo);
  const shuffle = createShuffleMenu(hooks);
  const looks = el("button", { type: "button", class: "cr-btn is-quiet", title: TEXT.looks }, [icon("looks"), el("span", { class: "cr-hide-narrow", text: TEXT.looks })]);
  looks.addEventListener("click", act.looks);
  const cancel = el("button", { type: "button", class: "cr-btn is-quiet", text: TEXT.cancel });
  const done = el("button", { type: "button", class: "cr-btn is-primary" }, [icon("check"), TEXT.done]);
  cancel.addEventListener("click", act.cancel);
  done.addEventListener("click", act.done);

  const root = el("header", { class: "cr-top" }, [
    el("div", { class: "cr-top-left" }, [memberWrap]),
    el("div", { class: "cr-top-mid" }, [names]),
    el("div", { class: "cr-top-right" }, [
      el("div", { class: "cr-history" }, [undo, redo]), shuffle.root, looks, el("span", { class: "cr-top-sep", "aria-hidden": "true" }), cancel, done,
    ]),
  ]);

  return {
    root, shuffle,
    render(vm, ui) {
      last = vm;
      const t = vm.top;
      const focusedMember = members.contains(document.activeElement) ? (document.activeElement as HTMLElement).getAttribute("data-fk") : null;
      members.replaceChildren(...t.members.map((m) => {
        const pick = el("button", {
          type: "button", role: "tab", class: `cr-member${m.selected ? " is-on" : ""}`, "aria-selected": m.selected ? "true" : "false",
          title: `${m.first} ${m.family}`, "data-fk": `member:${m.index}`,
        }, [el("span", { class: "cr-avatar", style: `--c:${m.tone}`, text: m.initials }), el("span", { class: "cr-member-name", text: m.first })]);
        pick.addEventListener("click", () => hooks.run(t.selectMember(m.index)));
        const wrap = el("div", { class: "cr-member-wrap" }, [pick]);
        if (m.selected && t.canRemove) {
          const rm = el("button", { type: "button", class: "cr-member-rm", "aria-label": fmt(TEXT.removePerson, m.first), title: fmt(TEXT.removePerson, m.first), "data-fk": `member-rm:${m.index}` }, [icon("close")]);
          rm.addEventListener("click", () => act.removeMember(m.index));
          wrap.append(rm);
        }
        return wrap;
      }));
      if (focusedMember) members.querySelector<HTMLElement>(`[data-fk="${focusedMember}"]`)?.focus();
      if (document.activeElement !== first) first.value = t.first;
      if (document.activeElement !== family) family.value = t.family;

      const frameFocus = frameSeg.contains(document.activeElement);
      frameSeg.replaceChildren(...(["feminine", "masculine"] as const).map((f) => {
        const on = t.frame === f;
        const b = el("button", { type: "button", role: "radio", "aria-checked": on ? "true" : "false", class: `cr-seg-opt${on ? " is-on" : ""}`, tabindex: on ? 0 : -1, text: f === "feminine" ? TEXT.frameFeminine : TEXT.frameMasculine, title: TEXT.frame });
        b.addEventListener("click", () => hooks.run(t.setFrame(f)));
        b.addEventListener("keydown", (e) => {
          if (e.key === "ArrowLeft" || e.key === "ArrowRight") { e.preventDefault(); e.stopPropagation(); hooks.run(t.setFrame(f === "feminine" ? "masculine" : "feminine")); }
        });
        return b;
      }));
      if (frameFocus) frameSeg.querySelector<HTMLElement>(".is-on")?.focus();

      undo.disabled = !t.canUndo;
      redo.disabled = !t.canRedo;
      undo.title = `${t.undoTitle} (Ctrl+Z)`;
      redo.title = `${t.redoTitle} (Ctrl+Shift+Z)`;
      undo.setAttribute("aria-label", t.undoTitle);
      redo.setAttribute("aria-label", t.redoTitle);
      looks.classList.toggle("is-on", vm.drawer.zone === "looks");
      shuffle.render(vm, ui);
    },
    closeMenus() {
      if (addOpen) { addOpen = false; drawAdd(); return true; }
      return shuffle.close();
    },
    dispose() {
      document.removeEventListener("pointerdown", outside, true);
      shuffle.dispose();
    },
  };
}
