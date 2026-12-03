/** The zone rail: eight sections with our own line icons; keys 1–8 jump to them. */
import { arrowNav, el, icon, type Hooks } from "./dom";
import type { ShellVM } from "./viewmodel";

export type Rail = { root: HTMLElement; render(vm: ShellVM): void };

export function createRail(hooks: Hooks): Rail {
  const list = el("div", { class: "cr-rail-list" });
  const root = el("nav", { class: "cr-rail", "aria-label": "Sections" }, [list]);
  let buttons: HTMLButtonElement[] = [];
  list.addEventListener("keydown", (e) => arrowNav(e, buttons));
  return {
    root,
    render(vm) {
      const focused = buttons.findIndex((b) => b === document.activeElement);
      buttons = vm.zones.map((z) => {
        const b = el("button", {
          type: "button", class: `cr-rail-btn${z.selected ? " is-on" : ""}`, "aria-current": z.selected ? "page" : undefined,
          "aria-keyshortcuts": z.key, title: `${z.label} (${z.key})`, "data-fk": `zone:${z.id}`,
        }, [icon(z.id as never, "cr-ico cr-rail-ico"), el("span", { class: "cr-rail-label", text: z.label })]);
        b.addEventListener("click", () => hooks.run(vm.goZone(z.id)));
        return b;
      });
      list.replaceChildren(...buttons);
      if (focused >= 0) buttons[focused]?.focus({ preventScroll: true });
    },
  };
}
