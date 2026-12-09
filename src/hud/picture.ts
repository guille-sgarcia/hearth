import { applyPreset, DEFAULT_GRAPHICS, type AaMode, type GraphicsSettings } from "../view/graphics";

export type PicturePanel = {
  root: HTMLElement;
  toggle: (open?: boolean) => void;
  onChange: ((settings: GraphicsSettings) => void) | null;
};

const MODES: [AaMode, string][] = [
  ["off", "Off"],
  ["fxaa", "FXAA"],
  ["msaa", "MSAA"],
];

type Flag = "fullResolution" | "highQuality" | "ambientOcclusion";

export function createPicturePanel(): PicturePanel {
  const root = document.createElement("aside");
  root.className = "panel picture";
  root.hidden = true;
  root.setAttribute("aria-label", "Picture");
  root.innerHTML = `
    <header>
      <h2>Picture</h2>
      <button type="button" data-act="close" aria-label="Close picture">Close</button>
    </header>
    <section>
      <h3>Resolution</h3>
      <button type="button" data-flag="fullResolution" aria-pressed="false">Full resolution</button>
    </section>
    <section>
      <h3>Anti-aliasing</h3>
      <div class="aa" role="group" aria-label="Anti-aliasing">
        ${MODES.map(([mode, label]) => `<button type="button" data-aa="${mode}" aria-pressed="false">${label}</button>`).join("")}
      </div>
    </section>
    <section>
      <h3>Shading</h3>
      <button type="button" data-flag="ambientOcclusion" aria-pressed="false">Ambient occlusion</button>
      <p>Soft shadows in corners and under furniture.</p>
    </section>
    <section>
      <h3>Preset</h3>
      <button type="button" data-flag="highQuality" aria-pressed="false">High quality</button>
      <p>Full resolution, MSAA, ambient occlusion, sharper shadows, and tighter materials.</p>
    </section>
  `;
  let settings: GraphicsSettings = { ...DEFAULT_GRAPHICS };
  const panel: PicturePanel = { root, toggle: () => undefined, onChange: null };
  const paint = () => {
    root.querySelectorAll<HTMLButtonElement>("[data-flag]").forEach((button) => {
      const flag = button.dataset.flag as Flag;
      button.setAttribute("aria-pressed", settings[flag] ? "true" : "false");
    });
    root.querySelectorAll<HTMLButtonElement>("[data-aa]").forEach((button) => {
      button.setAttribute("aria-pressed", button.dataset.aa === settings.antialias ? "true" : "false");
    });
  };
  const commit = (next: Partial<GraphicsSettings>) => {
    settings = applyPreset(settings, next);
    paint();
    panel.onChange?.(settings);
  };
  panel.toggle = (open?: boolean) => {
    root.hidden = open === undefined ? !root.hidden : !open;
  };
  root.querySelector("[data-act=close]")?.addEventListener("click", () => panel.toggle(false));
  root.querySelectorAll<HTMLButtonElement>("[data-flag]").forEach((button) => {
    button.addEventListener("click", () => {
      const flag = button.dataset.flag as Flag;
      commit({ [flag]: !settings[flag] });
    });
  });
  root.querySelectorAll<HTMLButtonElement>("[data-aa]").forEach((button) => {
    button.addEventListener("click", () => commit({ antialias: button.dataset.aa as AaMode }));
  });
  paint();
  return panel;
}
