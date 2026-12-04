/**
 * A small stand-in catalogue and preset set for the creator UI's own harness page and its tests.
 * Development only: the game uses CATALOGUE (WP2). Every label here is our own wording.
 */
import { CLOTH_COLORS, EYE_COLORS, HAIR_COLORS, LIP_COLORS, SKIN_TONES } from "../../sim/appearance";
import { makeCatalogue } from "../../sim/look/catalogue";
import type {
  Catalogue, CatalogueItem, Channel, ColourFamily, Facet, IconSpec, Lean, Mood, Occasion, ShapePreset, Slot, Status,
  StyledLook, Swatch, SwatchSetId, VariantAxis,
} from "../../sim/look/types";
import type { RenderLook } from "../../sim/look/render";

type Opt = {
  status?: Status; occasions?: readonly Occasion[] | "all"; moods?: readonly Mood[]; lean?: Lean; formality?: 0 | 1 | 2 | 3;
  facets?: readonly Facet[]; channels?: readonly Channel[]; variants?: readonly VariantAxis[]; clears?: readonly Slot[];
  none?: true; icon?: IconSpec; words?: readonly string[];
};

function item(id: string, slot: Slot, label: string, wear: Partial<RenderLook>, o: Opt = {}): CatalogueItem {
  const it: CatalogueItem = {
    id, slot, label, status: o.status ?? "live", occasions: o.occasions ?? "all", moods: o.moods ?? ["casual"],
    lean: o.lean ?? "any", formality: o.formality ?? 1, wear, channels: o.channels ?? [],
    icon: o.icon ?? { kind: "glyph", glyph: slot },
  };
  if (o.facets) it.facets = o.facets;
  if (o.variants) it.variants = o.variants;
  if (o.clears) it.clears = o.clears;
  if (o.none) it.none = true;
  if (o.words) it.words = o.words;
  return it;
}

const main = (key: Channel["key"], def: string, sw: Channel["swatches"] = "cloth"): Channel => ({ id: "primary", key, label: "Main", swatches: sw, default: def });
const trim = (def: string): Channel => ({ id: "accent", key: "topAccent", label: "Trim", swatches: "cloth", default: def });
const metal = (key: Channel["key"], def = "#d4b26a"): Channel => ({ id: "metal", key, label: "Metal", swatches: "metal", default: def });

const PRINT: VariantAxis = {
  id: "print", label: "Print", default: "none", options: [
    { id: "none", label: "Plain", wear: { print: "none" } }, { id: "stripes", label: "Stripes", wear: { print: "stripes" } },
    { id: "dots", label: "Dots", wear: { print: "dots" } }, { id: "star", label: "Star", wear: { print: "star" } },
  ],
};
const SLEEVE: VariantAxis = {
  id: "sleeve", label: "Sleeves", default: "std", options: [
    { id: "std", label: "Short", wear: {} }, { id: "long", label: "Long", status: "planned", wear: { topSleeve: "long" } },
  ],
};

const EVERY: readonly Occasion[] = ["everyday", "formal", "active", "sleep", "party", "swim"];

const ITEMS: CatalogueItem[] = [
  // tops
  item("top.tee", "top", "Plain tee", { topStyle: "tee" }, { occasions: ["everyday", "active", "sleep"], facets: ["plain"], channels: [main("top", "#e8e2d6"), trim("#3b3f4a")], variants: [PRINT, SLEEVE], clears: ["full"], icon: { kind: "garment", shape: "tee", sleeve: 0.3 } }),
  item("top.tank", "top", "Easy tank", { topStyle: "tank" }, { occasions: ["everyday", "active", "sleep", "swim"], moods: ["sporty"], channels: [main("top", "#5d7f8f"), trim("#f4f1ec")], variants: [PRINT], clears: ["full"], icon: { kind: "garment", shape: "tank" } }),
  item("top.sweater", "top", "Soft knit", { topStyle: "sweater" }, { occasions: ["everyday", "formal"], moods: ["cosy"], channels: [main("top", "#b36b4a"), trim("#f4f1ec")], clears: ["full"], icon: { kind: "garment", shape: "knit", sleeve: 1 } }),
  item("top.croptop", "top", "Short top", { topStyle: "croptop" }, { occasions: ["everyday", "party", "swim"], lean: "fem", moods: ["bold"], channels: [main("top", "#d98a7e"), trim("#2b2b30")], clears: ["full"], icon: { kind: "garment", shape: "crop" } }),
  item("top.cardigan", "top", "Open layer", { topStyle: "cardigan" }, { occasions: ["everyday", "formal"], moods: ["classic"], channels: [main("top", "#6c7a5a"), trim("#f4f1ec")], clears: ["full"], icon: { kind: "garment", shape: "open", sleeve: 1 } }),
  item("top.collar", "top", "Button shirt", { topStyle: "collar" }, { occasions: ["everyday", "formal", "party"], formality: 2, moods: ["smart"], channels: [main("top", "#f4f1ec"), trim("#3b3f4a")], clears: ["full"], icon: { kind: "garment", shape: "shirt", sleeve: 1 } }),
  item("top.hoodie", "top", "Hooded top", { topStyle: "hoodie" }, { occasions: ["everyday", "active"], moods: ["sporty", "cosy"], channels: [main("top", "#3f4a5c"), trim("#f4f1ec")], clears: ["full"], icon: { kind: "garment", shape: "hood", sleeve: 1 } }),
  // bottoms
  item("bottom.jeans", "bottom", "Straight jeans", { bottomStyle: "jeans" }, { occasions: ["everyday", "party"], channels: [main("bottom", "#3f5f8a", "denim")], clears: ["full"], icon: { kind: "garment", shape: "jeans" } }),
  item("bottom.trousers", "bottom", "Pressed trousers", { bottomStyle: "trousers" }, { occasions: ["everyday", "formal", "party"], formality: 2, channels: [main("bottom", "#2b2b30")], clears: ["full"], icon: { kind: "garment", shape: "trousers" } }),
  item("bottom.leggings", "bottom", "Stretch leggings", { bottomStyle: "leggings" }, { occasions: ["everyday", "active", "sleep"], moods: ["sporty"], channels: [main("bottom", "#1f1d22")], clears: ["full"], icon: { kind: "garment", shape: "leggings" } }),
  item("bottom.shorts", "bottom", "Shorts", { bottomStyle: "shorts" }, { occasions: ["everyday", "active", "sleep", "swim"], channels: [main("bottom", "#7a8a6a")], clears: ["full"], icon: { kind: "garment", shape: "shorts" } }),
  item("bottom.mini", "bottom", "Short skirt", { bottomStyle: "mini" }, { occasions: ["everyday", "party", "swim"], lean: "fem", channels: [main("bottom", "#2b2b30")], clears: ["full"], icon: { kind: "garment", shape: "mini" } }),
  item("bottom.skirt", "bottom", "Swing skirt", { bottomStyle: "skirt" }, { occasions: ["everyday", "formal", "party"], lean: "fem", formality: 2, channels: [main("bottom", "#8a3d52")], clears: ["full"], icon: { kind: "garment", shape: "skirt" } }),
  // full
  item("full.day-dress", "full", "Day dress", { topStyle: "dress" }, { occasions: ["everyday", "formal", "party"], lean: "fem", formality: 2, moods: ["romantic"], channels: [main("top", "#b5534a"), trim("#f4f1ec"), { id: "under", key: "bottom", label: "Under", swatches: "cloth", default: "#2b2b30" }], variants: [{ id: "under", label: "Underneath", default: "leggings", options: [{ id: "leggings", label: "Leggings", wear: { bottomStyle: "leggings" } }, { id: "shorts", label: "Shorts", wear: { bottomStyle: "shorts" } }] }], clears: ["top", "bottom"], icon: { kind: "garment", shape: "dress" } }),
  item("full.jumpsuit", "full", "One-piece", { topStyle: "dress" }, { status: "planned", occasions: ["everyday", "party"], channels: [main("top", "#3f4a5c")], clears: ["top", "bottom"], icon: { kind: "garment", shape: "dress" } }),
  // shoes
  item("shoe.sneakers", "shoes", "Trainers", { shoeStyle: "sneakers" }, { occasions: ["everyday", "active"], channels: [main("shoes", "#f4f1ec")], icon: { kind: "garment", shape: "shoe" } }),
  item("shoe.flats", "shoes", "Flat pumps", { shoeStyle: "flats" }, { occasions: ["everyday", "formal"], channels: [main("shoes", "#2b2b30", "leather")], icon: { kind: "garment", shape: "flat" } }),
  item("shoe.heels", "shoes", "Heeled shoes", { shoeStyle: "heels" }, { occasions: ["formal", "party"], lean: "fem", formality: 3, channels: [main("shoes", "#1f1d22", "leather")], icon: { kind: "garment", shape: "heel" } }),
  item("shoe.boots", "shoes", "Ankle boots", { shoeStyle: "boots" }, { occasions: ["everyday", "formal", "party"], channels: [main("shoes", "#5a3a22", "leather")], icon: { kind: "garment", shape: "boot" } }),
  item("shoe.bare", "shoes", "Barefoot", { shoeStyle: "barefoot" }, { occasions: EVERY, icon: { kind: "garment", shape: "bare" } }),
  // legwear
  item("sock.none", "socks", "No socks", {}, { none: true, icon: { kind: "glyph", glyph: "none" } }),
  item("sock.crew", "socks", "Crew socks", { socks: "crew" }, { status: "planned", channels: [main("socksColor", "#f4f1ec")], icon: { kind: "garment", shape: "sock" } }),
  item("tights.none", "tights", "No tights", {}, { none: true, icon: { kind: "glyph", glyph: "none" } }),
  // hair
  ...([
    ["long", "Long and loose", ["long", "straight"], "fem"], ["waves", "Loose waves", ["long", "wavy"], "fem"], ["bob", "Rounded bob", ["medium", "straight", "hatSafe"], "fem"],
    ["pony", "High tail", ["long", "tied", "hatSafe"], "fem"], ["tie", "Low knot", ["medium", "tied", "hatSafe"], "any"], ["curls", "Springy curls", ["medium", "curly"], "any"],
    ["crop", "Short crop", ["short", "straight", "hatSafe"], "masc"], ["sidepart", "Side sweep", ["short", "straight", "hatSafe"], "masc"],
    ["buzz", "Close clip", ["short", "hatSafe"], "masc"], ["bald", "Shaved", ["short", "hatSafe"], "any"],
  ] as const).map(([style, label, facets, lean]) => item(`hair.${style}`, "hair", label, { hair: style }, { facets, lean, icon: { kind: "hair", style } })),
  // brows and facial hair
  item("brow.natural", "brows", "As grown", { browShape: "natural" }, { channels: [main("browColor", "#3a2619", "hair")], icon: { kind: "glyph", glyph: "brow" } }),
  item("brow.arched", "brows", "High arch", { browShape: "arched" }, { status: "planned", icon: { kind: "glyph", glyph: "brow" } }),
  item("beard.none", "facialHair", "Clean shaven", {}, { none: true, icon: { kind: "glyph", glyph: "none" } }),
  item("beard.stubble", "facialHair", "Shadow", { facialHair: "stubble" }, { status: "planned", lean: "masc", icon: { kind: "glyph", glyph: "beard" } }),
  // makeup
  item("makeup.blush", "blush", "Soft flush", { blush: 0.3 }, { channels: [{ id: "primary", key: "blushColor", label: "Colour", swatches: "blush", default: "#d98a7e" }], icon: { kind: "glyph", glyph: "blush" } }),
  item("makeup.liner", "liner", "Fine line", { liner: 0.4 }, { channels: [], icon: { kind: "glyph", glyph: "liner" } }),
  item("makeup.lips", "lips", "Lip tint", { lipTint: 0.4 }, { channels: [{ id: "primary", key: "lipColor", label: "Colour", swatches: "lip", default: "#b8615c" }], icon: { kind: "glyph", glyph: "lips" } }),
  item("makeup.shadow-wash", "shadow", "All-over wash", { shadowStyle: "wash" }, { status: "planned", channels: [{ id: "primary", key: "shadowColor", label: "Colour", swatches: "shadow", default: "#8a6a5a" }], icon: { kind: "glyph", glyph: "shadow" } }),
  // details
  item("detail.freckles", "freckles", "Sun freckles", { freckles: 0.4 }, { icon: { kind: "glyph", glyph: "freckles" } }),
  item("detail.mole", "moles", "Cheek mole", { marks: "m" }, { status: "planned", icon: { kind: "glyph", glyph: "mole" } }),
  // tattoos (planned)
  item("tattoo.vine", "tattoo", "Climbing vine", { tattoos: "v" }, { status: "planned", channels: [{ id: "ink", key: "tattoos", label: "Ink", swatches: "ink", default: "#1f2a33" }], icon: { kind: "glyph", glyph: "vine" } }),
  item("tattoo.wave", "tattoo", "Rolling wave", { tattoos: "w" }, { status: "planned", channels: [{ id: "ink", key: "tattoos", label: "Ink", swatches: "ink", default: "#1f2a33" }], icon: { kind: "glyph", glyph: "wave" } }),
  // jewellery
  item("neck.none", "neck", "No necklace", {}, { none: true, icon: { kind: "glyph", glyph: "none" } }),
  item("neck.chain", "neck", "Fine chain", { necklace: "chain" }, { moods: ["minimal"], icon: { kind: "glyph", glyph: "chain" } }),
  item("neck.pendant", "neck", "Drop pendant", { necklace: "pendant" }, { moods: ["classic"], icon: { kind: "glyph", glyph: "pendant" } }),
  item("neck.pearls", "neck", "Pearl strand", { necklace: "pearls" }, { formality: 2, moods: ["classic"], icon: { kind: "glyph", glyph: "pearls" } }),
  item("ear.none", "earL", "Bare", {}, { none: true, icon: { kind: "glyph", glyph: "none" } }),
  item("ear.none.r", "earR", "Bare", {}, { none: true, icon: { kind: "glyph", glyph: "none" } }),
  item("ear.stud", "earL", "Small stud", { earL: "stud" }, { channels: [metal("earLColor")], icon: { kind: "glyph", glyph: "stud" } }),
  item("ear.stud.r", "earR", "Small stud", { earR: "stud" }, { channels: [metal("earRColor")], icon: { kind: "glyph", glyph: "stud" } }),
  item("ear.hoop", "earL", "Round hoop", { earL: "hoop" }, { channels: [metal("earLColor")], icon: { kind: "glyph", glyph: "hoop" } }),
  item("ear.hoop.r", "earR", "Round hoop", { earR: "hoop" }, { channels: [metal("earRColor")], icon: { kind: "glyph", glyph: "hoop" } }),
  item("belt.none", "belt", "No belt", {}, { none: true, icon: { kind: "glyph", glyph: "none" } }),
  item("belt.plain", "belt", "Plain belt", { belt: "brown" }, { variants: [{ id: "colour", label: "Colour", default: "brown", options: (["brown", "black", "white", "pink"] as const).map((c) => ({ id: c, label: c[0].toUpperCase() + c.slice(1), wear: { belt: c } })) }], icon: { kind: "glyph", glyph: "belt" } }),
  item("hat.none", "hat", "No hat", {}, { none: true, icon: { kind: "glyph", glyph: "none" } }),
  item("hat.knit", "hat", "Knit cap", { hat: "knit" }, { status: "planned", channels: [main("hatColor", "#2c3e6b")], icon: { kind: "glyph", glyph: "hat" } }),
  item("glasses.none", "glasses", "No glasses", {}, { none: true, icon: { kind: "glyph", glyph: "none" } }),
  item("glasses.round", "glasses", "Round frames", { glasses: "round" }, { status: "planned", channels: [main("glassesColor", "#1f1d22")], icon: { kind: "glyph", glyph: "glasses" } }),
  item("wrist.none", "wristL", "Bare", {}, { none: true, icon: { kind: "glyph", glyph: "none" } }),
  item("wrist.none.r", "wristR", "Bare", {}, { none: true, icon: { kind: "glyph", glyph: "none" } }),
  item("ring.none", "ringL", "Bare", {}, { none: true, icon: { kind: "glyph", glyph: "none" } }),
  item("ring.none.r", "ringR", "Bare", {}, { none: true, icon: { kind: "glyph", glyph: "none" } }),
  // piercings
  ...(["earUpL", "earUpR", "noseL", "noseR", "septum", "browL", "browR", "lip"] as const).map((slot) => item(`pierce.none${slot.endsWith("R") ? ".r" : ""}.${slot.toLowerCase()}`, slot, "None", {}, { none: true, icon: { kind: "glyph", glyph: "none" } })),
  item("pierce.nose-stud", "noseL", "Side stud", { noseL: "stud" }, { status: "planned", channels: [metal("facePierceColor", "#c9ccd2")], icon: { kind: "glyph", glyph: "stud" } }),
  item("pierce.nose-stud.r", "noseR", "Side stud", { noseR: "stud" }, { status: "planned", channels: [metal("facePierceColor", "#c9ccd2")], icon: { kind: "glyph", glyph: "stud" } }),
];

function fam(hex: string): ColourFamily {
  const n = parseInt(hex.slice(1), 16);
  const r = n >> 16, g = (n >> 8) & 255, b = n & 255;
  const max = Math.max(r, g, b), min = Math.min(r, g, b);
  if (max < 60) return "dark";
  if (min > 200) return "light";
  if (max - min < 30) return "neutral";
  if (r >= g && r >= b) return g > 120 && b < 120 ? "orange" : b > g ? "pink" : r - g < 90 ? "brown" : "red";
  if (g >= r && g >= b) return "green";
  return r > g ? "purple" : "blue";
}
const set = (hexes: readonly string[]): Swatch[] => hexes.map((hex, i) => ({ key: `c${i + 1}`, hex, family: fam(hex) }));
const METALS = ["#d4b26a", "#e2c98f", "#c9ccd2", "#b88a6e", "#8a8f99", "#2a2a2e"];

export const FIXTURE_SETS: Record<SwatchSetId, readonly Swatch[]> = {
  cloth: set(CLOTH_COLORS), clothBright: set(CLOTH_COLORS), denim: set(["#3f5f8a", "#2a3d5c", "#6b8bb5", "#1f2633", "#a9bcd6"]),
  leather: set(["#2b2b30", "#5a3a22", "#8a5a2e", "#b5884f", "#f4f1ec"]), knit: set(CLOTH_COLORS), metal: set(METALS),
  hair: set(HAIR_COLORS), eyes: set(EYE_COLORS), skin: set(SKIN_TONES), lip: set(LIP_COLORS), shadow: set(["#8a6a5a", "#5a6a8a", "#6a8a5a", "#a87a9a"]),
  liner: set(["#1f1d22", "#3a2619", "#2c3e6b"]), blush: set(["#d98a7e", "#e06a8c", "#c97a5a"]), nail: set(LIP_COLORS),
  ink: set(["#1f2a33", "#5a2a2a", "#2a4a3a"]), lens: set(["#a8b8c8", "#3a3a3a"]), paint: set(["#f4f1ec", "#2c3e6b", "#c9416b"]),
};

export const FIXTURE_CATALOGUE: Catalogue = makeCatalogue(ITEMS, FIXTURE_SETS);

export const FIXTURE_PRESETS: { body: ShapePreset[]; face: ShapePreset[]; features: ShapePreset[]; styled: StyledLook[] } = {
  body: [
    { id: "body.slight", label: "Slight", scope: "body", patch: { weight: 0.2, muscle: 0.3, shoulders: 0.4 } },
    { id: "body.even", label: "Even", scope: "body", patch: {} },
    { id: "body.sturdy", label: "Sturdy", scope: "body", patch: { weight: 0.7, muscle: 0.6, shoulders: 0.6 } },
    { id: "body.athletic", label: "Athletic", scope: "body", patch: { weight: 0.35, muscle: 0.85, shoulders: 0.65, waist: 0.4 } },
    { id: "body.soft", label: "Soft", scope: "body", patch: { weight: 0.85, muscle: 0.3, hips: 0.65 } },
    { id: "body.curvy", label: "Curvy", scope: "body", frames: ["feminine"], patch: { weight: 0.6, chest: 0.7, hips: 0.75, waist: 0.4 } },
  ],
  face: [
    { id: "face.calm", label: "Calm", scope: "face", patch: { jaw: 0.45, eyeSize: 0.55 } },
    { id: "face.bright", label: "Bright", scope: "face", patch: { eyeSize: 0.7, smile: 0.7, cheeks: 0.6 } },
  ],
  features: [
    { id: "nose.button", label: "Button", scope: "feature", group: "nose", patch: { noseSize: 0.3, noseWidth: 0.45 } },
    { id: "nose.strong", label: "Strong", scope: "feature", group: "nose", patch: { noseSize: 0.75, noseWidth: 0.6 } },
    { id: "eyes.wide", label: "Wide set", scope: "feature", group: "eyes", patch: { eyeSpacing: 0.75 } },
  ],
  styled: [
    {
      id: "styled.market", label: "Market morning", moods: ["casual"], hair: { id: "hair.tie" },
      outfits: { everyday: { wear: { top: { id: "top.sweater", c: { primary: "#6c7a5a" } }, bottom: { id: "bottom.jeans" }, shoes: { id: "shoe.boots" } }, acc: {} } },
    },
    {
      id: "styled.harbour", label: "Harbour evening", moods: ["smart"],
      outfits: { party: { wear: { top: { id: "top.collar" }, bottom: { id: "bottom.trousers" }, shoes: { id: "shoe.boots" } }, acc: { neck: { id: "neck.chain" } } } },
    },
  ],
};
