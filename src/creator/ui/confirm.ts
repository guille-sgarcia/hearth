/** Modal confirm and rename dialogs: focus stays inside, Esc cancels, focus returns afterwards. */
import { el, nextId, type ConfirmOpts } from "./dom";
import { TEXT } from "./viewmodel";

let openCount = 0;
/** Is a modal dialog open (the shell's keys stand down while one is)? */
export function dialogOpen(): boolean {
  return openCount > 0;
}

function modal(host: HTMLElement, build: (close: (ok: boolean) => void, titleId: string) => { box: HTMLElement; first: HTMLElement }, onClose: (ok: boolean) => void): void {
  const back = document.activeElement as HTMLElement | null;
  const titleId = nextId("cr-dlg");
  const scrim = el("div", { class: "cr-scrim" });
  let closed = false;
  const close = (ok: boolean): void => {
    if (closed) return;
    closed = true;
    openCount -= 1;
    scrim.remove();
    if (back && back.isConnected) back.focus({ preventScroll: true });
    onClose(ok);
  };
  const { box, first } = build(close, titleId);
  box.setAttribute("role", "dialog");
  box.setAttribute("aria-modal", "true");
  box.setAttribute("aria-labelledby", titleId);
  scrim.append(box);
  scrim.addEventListener("pointerdown", (e) => { if (e.target === scrim) close(false); });
  scrim.addEventListener("keydown", (e) => {
    e.stopPropagation();
    if (e.key === "Escape") { e.preventDefault(); close(false); return; }
    if (e.key !== "Tab") return;
    const items = [...box.querySelectorAll<HTMLElement>("button, input, textarea, [tabindex='0']")].filter((x) => !x.hasAttribute("disabled"));
    if (!items.length) return;
    const i = items.indexOf(document.activeElement as HTMLElement);
    const j = e.shiftKey ? (i <= 0 ? items.length - 1 : i - 1) : (i === items.length - 1 ? 0 : i + 1);
    items[j].focus();
    e.preventDefault();
  });
  openCount += 1;
  host.append(scrim);
  first.focus();
}

export function confirmDialog(host: HTMLElement, o: ConfirmOpts): Promise<boolean> {
  return new Promise((resolve) => {
    modal(host, (close, titleId) => {
      const ok = el("button", { type: "button", class: `cr-btn ${o.danger ? "is-danger" : "is-primary"}`, text: o.ok });
      const no = el("button", { type: "button", class: "cr-btn", text: o.cancel ?? TEXT.keepEditing });
      ok.addEventListener("click", () => close(true));
      no.addEventListener("click", () => close(false));
      const box = el("div", { class: "cr-dialog" }, [
        el("h2", { id: titleId, class: "cr-dialog-title", text: o.title }),
        el("p", { class: "cr-dialog-body", text: o.body }),
        el("div", { class: "cr-dialog-actions" }, [no, ok]),
      ]);
      return { box, first: o.danger ? no : ok };
    }, resolve);
  });
}

export function promptDialog(host: HTMLElement, o: { title: string; label: string; value: string; ok: string }): Promise<string | null> {
  return new Promise((resolve) => {
    let value: string | null = null;
    modal(host, (close, titleId) => {
      const id = nextId("cr-in");
      const input = el("input", { id, type: "text", class: "cr-input", value: o.value, maxlength: 40 });
      const ok = el("button", { type: "button", class: "cr-btn is-primary", text: o.ok });
      const no = el("button", { type: "button", class: "cr-btn", text: TEXT.cancel });
      const submit = (): void => { value = input.value; close(true); };
      ok.addEventListener("click", submit);
      no.addEventListener("click", () => close(false));
      input.addEventListener("keydown", (e) => { if (e.key === "Enter") { e.preventDefault(); submit(); } });
      const box = el("div", { class: "cr-dialog" }, [
        el("h2", { id: titleId, class: "cr-dialog-title", text: o.title }),
        el("label", { for: id, class: "cr-field-label", text: o.label }), input,
        el("div", { class: "cr-dialog-actions" }, [no, ok]),
      ]);
      queueMicrotask(() => input.select());
      return { box, first: input };
    }, (ok) => resolve(ok ? value : null));
  });
}
