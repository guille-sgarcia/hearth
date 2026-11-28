import {
  BODY_SLIDERS, BOTTOM_STYLES, CLOTH_COLORS, EYE_COLORS, FACE_SLIDERS, HAIR_COLORS, HAIR_STYLES, LIP_COLORS,
  BELTS, EARRINGS, MAKEUP_SLIDERS, NECKLACES, PRINTS, SHOE_STYLES, SKIN_TONES, SLIDER_LABELS, TOP_STYLES, randomAppearance,
  type Appearance, type Slider,
} from "../sim/appearance";

/**
 * The look panel: every slider, style, and colour of a person's appearance.
 * It only reports choices; the caller owns the appearance.
 */
export type LookPanel = {
  root: HTMLElement;
  /** Show the current appearance on the controls. */
  sync: (look: Appearance) => void;
  onChange: ((patch: Partial<Appearance>) => void) | null;
  onToggle: ((open: boolean) => void) | null;
  toggle: (open?: boolean) => void;
};

const NAMES: Record<string, string> = {
  feminine: "Feminine", masculine: "Masculine",
  long: "Long", waves: "Waves", bob: "Bob", pony: "Ponytail", tie: "Bun", curls: "Curls", crop: "Crop", sidepart: "Side part", buzz: "Buzz", bald: "Bald",
  tee: "Tee", tank: "Tank", sweater: "Sweater", croptop: "Cropped V-neck", cardigan: "Cardigan", collar: "Shirt", hoodie: "Hoodie", dress: "Dress",
  jeans: "Jeans", trousers: "Trousers", leggings: "Leggings", shorts: "Shorts", mini: "Mini skirt", skirt: "Check skirt",
  none: "None", stripes: "Stripes", dots: "Dots", heart: "Heart", star: "Star",
  brown: "Brown", black: "Black", white: "White", pink: "Pink",
  chain: "Chain", pendant: "Pendant", pearls: "Pearls", studs: "Studs", hoops: "Hoops",
  sneakers: "Sneakers", flats: "Flats", heels: "Heels", boots: "Boots", barefoot: "Barefoot",
};

const SHOE_COLORS = ["#f4f1ec", "#1f1d22", "#5a3a22", "#8a5a3a", "#c8202c", "#f2a7c0", "#c9416b", "#2c3e6b"] as const;

function choices(key: keyof Appearance, options: readonly string[]): string {
  return `<div class="choices">${options.map((value) => `<button type="button" data-key="${key}" data-value="${value}">${NAMES[value] ?? value}</button>`).join("")}</div>`;
}

function swatches(key: keyof Appearance, colors: readonly string[]): string {
  return `<div class="choices swatches">${colors.map((color) => `<button type="button" data-key="${key}" data-value="${color}" style="background:${color}" aria-label="${color}"></button>`).join("")}<label class="custom" title="Any colour"><input type="color" data-key="${key}" aria-label="Any colour" /></label></div>`;
}

function sliders(keys: readonly Slider[]): string {
  return keys.map((key) => `<label class="slide"><span>${SLIDER_LABELS[key]}</span><input type="range" min="0" max="1" step="0.01" data-key="${key}" /></label>`).join("");
}

function group(title: string, body: string): string {
  return `<section><h3>${title}</h3>${body}</section>`;
}

const PAGES: [id: string, title: string, body: string][] = [
  ["body", "Body", [
    group("Frame", choices("frame", ["feminine", "masculine"])),
    group("Skin", swatches("skin", SKIN_TONES)),
    group("Shape", sliders(BODY_SLIDERS)),
  ].join("")],
  ["face", "Face", [
    group("Features", sliders(FACE_SLIDERS)),
    group("Eyes", swatches("eye", EYE_COLORS)),
    group("Makeup", sliders(MAKEUP_SLIDERS) + swatches("lipColor", LIP_COLORS)),
  ].join("")],
  ["hair", "Hair", [
    group("Style", choices("hair", HAIR_STYLES)),
    group("Colour", swatches("hairColor", HAIR_COLORS)),
  ].join("")],
  ["outfit", "Outfit", [
    group("Top", choices("topStyle", TOP_STYLES) + swatches("top", CLOTH_COLORS)),
    group("Print, trim and layer", choices("print", PRINTS) + swatches("topAccent", CLOTH_COLORS)),
    group("Bottom", choices("bottomStyle", BOTTOM_STYLES) + swatches("bottom", CLOTH_COLORS)),
    group("Belt", choices("belt", BELTS)),
    group("Shoes", choices("shoeStyle", SHOE_STYLES) + swatches("shoes", SHOE_COLORS)),
    group("Necklace", choices("necklace", NECKLACES)),
    group("Earrings", choices("earrings", EARRINGS)),
  ].join("")],
];

export function createLookPanel(): LookPanel {
  const root = document.createElement("aside");
  root.className = "panel look";
  root.hidden = true;
  root.setAttribute("aria-label", "Look");
  root.innerHTML = `
    <header>
      <h2>Look</h2>
      <button type="button" data-look="shuffle">Shuffle</button>
      <button type="button" data-look="done">Done</button>
    </header>
    <nav class="look-tabs" role="tablist">
      ${PAGES.map(([id, title], i) => `<button type="button" role="tab" data-tab="${id}" aria-selected="${i === 0}">${title}</button>`).join("")}
    </nav>
    ${PAGES.map(([id, , body], i) => `<div class="look-page" data-page="${id}"${i === 0 ? "" : " hidden"}>${body}</div>`).join("")}
  `;

  const panel: LookPanel = {
    root,
    sync: () => undefined,
    onChange: null,
    onToggle: null,
    toggle: (open) => {
      const next = open ?? root.hidden;
      if (next === !root.hidden) return;
      root.hidden = !next;
      panel.onToggle?.(next);
    },
  };

  root.addEventListener("click", (event) => {
    const target = event.target as HTMLElement;
    const tab = target.closest<HTMLButtonElement>("[data-tab]");
    if (tab) {
      root.querySelectorAll<HTMLButtonElement>("[data-tab]").forEach((item) => item.setAttribute("aria-selected", String(item === tab)));
      root.querySelectorAll<HTMLElement>("[data-page]").forEach((page) => {
        page.hidden = page.dataset.page !== tab.dataset.tab;
      });
      return;
    }
    const act = target.closest<HTMLButtonElement>("[data-look]");
    if (act?.dataset.look === "done") panel.toggle(false);
    if (act?.dataset.look === "shuffle") panel.onChange?.(randomAppearance(Math.random));
    const pick = target.closest<HTMLButtonElement>("button[data-key]");
    if (pick?.dataset.key && pick.dataset.value) panel.onChange?.({ [pick.dataset.key]: pick.dataset.value } as Partial<Appearance>);
  });
  // A figure is rebuilt when a slider is let go, not while it is dragged.
  root.addEventListener("change", (event) => {
    const input = event.target as HTMLInputElement;
    const key = input.dataset.key;
    if (!key) return;
    const value = input.type === "range" ? Number(input.value) : input.value;
    panel.onChange?.({ [key]: value } as Partial<Appearance>);
  });
  // Keys typed into the panel are not movement.
  root.addEventListener("keydown", (event) => event.stopPropagation());

  panel.sync = (look) => {
    if (root.hidden) return;
    root.querySelectorAll<HTMLButtonElement>("button[data-key]").forEach((button) => {
      button.classList.toggle("is-on", look[button.dataset.key as keyof Appearance] === button.dataset.value);
    });
    root.querySelectorAll<HTMLInputElement>("input[data-key]").forEach((input) => {
      if (input === document.activeElement) return;
      const value = String(look[input.dataset.key as keyof Appearance]);
      if (input.value !== value) input.value = value;
    });
  };
  return panel;
}
