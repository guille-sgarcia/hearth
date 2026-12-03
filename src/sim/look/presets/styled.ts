/**
 * Styled looks: our own ready-made styles. Each replaces hair, makeup and the listed occasions'
 * outfits; it never touches shape, skin, eyes, piercings or tattoos. Only live items are used.
 */
import type { Hex, Layer, Outfit, PersonLook, Pick, StyledLook } from "../types";

type Fit = Omit<Outfit, "id">;

const p = (id: string, primary?: Hex, accent?: Hex, v?: Record<string, string>): Pick => {
  const out: Pick = { id };
  if (primary || accent) out.c = { ...(primary ? { primary } : {}), ...(accent ? { accent } : {}) };
  if (v) out.v = v;
  return out;
};
const metal = (id: string, hex: Hex): Pick => ({ id, c: { metal: hex } });
const GOLD = "#d4b26a";
const SILVER = "#c9ccd2";

function separates(top: Pick, bottom: Pick, shoes: Pick, acc: Fit["acc"] = {}): Fit {
  return { wear: { top, bottom, shoes }, acc };
}
function dress(full: Pick, shoes: Pick, acc: Fit["acc"] = {}): Fit {
  return { wear: { full, shoes }, acc };
}
function ears(id: "ear.stud" | "ear.hoop", hex: Hex): Fit["acc"] {
  return { earL: metal(id, hex), earR: metal(`${id}.r`, hex) };
}
function makeup(blush: number, liner: number, lips: number, lipColour: Hex): PersonLook["makeup"] {
  const out: Record<string, Layer> = {};
  if (blush > 0) out.blush = { id: "makeup.blush", amount: blush };
  if (liner > 0) out.liner = { id: "makeup.liner", amount: liner };
  if (lips > 0) out.lips = { id: "makeup.lips", amount: lips, c: { primary: lipColour } };
  return out;
}

export const STYLED_LOOKS: readonly StyledLook[] = Object.freeze([
  {
    id: "styled.market-morning", label: "Market morning", moods: ["casual", "boho"],
    hair: { id: "hair.waves" }, makeup: makeup(0.35, 0.2, 0.3, "#d98a7e"),
    outfits: {
      everyday: separates(p("top.cardigan", "#d9cdb8", "#f4f1ec"), p("bottom.jeans", "#6f8bab"), p("shoe.boots", "#8a5a3a"),
        { neck: metal("neck.pendant", GOLD) }),
    },
  },
  {
    id: "styled.harbour-evening", label: "Harbour evening", frames: ["feminine"], moods: ["romantic", "smart"],
    hair: { id: "hair.tie" }, makeup: makeup(0.4, 0.55, 0.7, "#a8323a"),
    outfits: {
      party: dress(p("full.day-dress", "#2c3e6b", "#f4f1ec", { under: "skirt" }), p("shoe.heels", "#1f1d22"),
        { ...ears("ear.hoop", GOLD), neck: metal("neck.chain", GOLD) }),
      formal: dress(p("full.day-dress", "#1f1d22", "#d4b26a", { under: "skirt" }), p("shoe.flats", "#1f1d22"),
        { neck: metal("neck.pearls", GOLD), ...ears("ear.stud", GOLD) }),
    },
  },
  {
    id: "styled.workshop", label: "Workshop day", moods: ["utility", "casual"],
    hair: { id: "hair.crop" }, makeup: {},
    outfits: {
      everyday: separates(p("top.hoodie", "#6b7f5a", "#f4f1ec"), p("bottom.jeans", "#2f4a6f"), p("shoe.boots", "#5a3a22"),
        { belt: { id: "belt.plain", v: { colour: "black" } } }),
    },
  },
  {
    id: "styled.quiet-office", label: "Quiet office", moods: ["smart", "minimal"],
    hair: { id: "hair.sidepart" }, makeup: {},
    outfits: {
      formal: separates(p("top.collar", "#f4f1ec", "#f4f1ec"), p("bottom.trousers", "#2b2b30"), p("shoe.boots", "#1f1d22"),
        { belt: { id: "belt.plain", v: { colour: "black" } } }),
      everyday: separates(p("top.collar", "#9fb4c8", "#f4f1ec"), p("bottom.trousers", "#8a7a66"), p("shoe.sneakers", "#f4f1ec")),
    },
  },
  {
    id: "styled.morning-run", label: "Morning run", moods: ["sporty"],
    hair: { id: "hair.pony" }, makeup: {},
    outfits: {
      active: separates(p("top.tank", "#2fa4e0", "#f4f1ec"), p("bottom.leggings", "#1f1d22"), p("shoe.sneakers", "#f4f1ec")),
    },
  },
  {
    id: "styled.park-bench", label: "Park bench", moods: ["casual", "cosy"],
    hair: { id: "hair.curls" }, makeup: makeup(0.25, 0, 0.2, "#d98a7e"),
    outfits: {
      everyday: separates(p("top.sweater", "#cfe0c9", "#f4f1ec"), p("bottom.shorts", "#8a7a66"), p("shoe.sneakers", "#f4f1ec")),
    },
  },
  {
    id: "styled.opening-night", label: "Opening night", moods: ["bold", "minimal"],
    hair: { id: "hair.bob" }, hairColor: { base: "#17120f" }, makeup: makeup(0.2, 0.7, 0.8, "#c8202c"),
    outfits: {
      party: separates(p("top.collar", "#1f1d22", "#1f1d22"), p("bottom.trousers", "#1f1d22"), p("shoe.boots", "#1f1d22"),
        ears("ear.stud", SILVER)),
    },
  },
  {
    id: "styled.summer-fair", label: "Summer fair", frames: ["feminine"], moods: ["romantic", "boho"],
    hair: { id: "hair.long" }, makeup: makeup(0.45, 0.25, 0.4, "#e06a8c"),
    outfits: {
      everyday: dress(p("full.day-dress", "#f0c94a", "#f4f1ec", { under: "mini", print: "dots" }), p("shoe.flats", "#b07a4a"),
        { ...ears("ear.hoop", GOLD) }),
    },
  },
  {
    id: "styled.lazy-sunday", label: "Lazy Sunday", moods: ["cosy", "minimal"],
    hair: { id: "hair.tie" }, makeup: {},
    outfits: {
      sleep: separates(p("top.tee", "#c9d6e0", "#f4f1ec"), p("bottom.shorts", "#c9d6e0"), p("shoe.bare")),
      everyday: separates(p("top.sweater", "#efe6d8", "#d9cdb8"), p("bottom.leggings", "#4a5a7a"), p("shoe.sneakers", "#f4f1ec")),
    },
  },
  {
    id: "styled.beach-day", label: "Beach day", moods: ["sporty", "bold"],
    hair: { id: "hair.waves" }, makeup: {},
    outfits: {
      swim: separates(p("top.tank", "#ff7a3d", "#f4f1ec"), p("bottom.shorts", "#1fb58f"), p("shoe.bare")),
    },
  },
  {
    id: "styled.night-market", label: "Night market", moods: ["bold", "casual"],
    hair: { id: "hair.buzz" }, makeup: {},
    outfits: {
      party: separates(p("top.tee", "#1f1d22", "#e83f3f", { print: "star" }), p("bottom.jeans", "#1d1d22"), p("shoe.sneakers", "#e83f3f"),
        { neck: metal("neck.chain", SILVER) }),
    },
  },
  {
    id: "styled.reading-room", label: "Reading room", moods: ["classic", "cosy"],
    hair: { id: "hair.bob" }, makeup: makeup(0.2, 0.3, 0.3, "#b8615c"),
    outfits: {
      everyday: separates(p("top.cardigan", "#7a2a2a", "#f4f1ec"), p("bottom.skirt", "#8a7a66"), p("shoe.flats", "#5a3a22"),
        { neck: metal("neck.pearls", GOLD) }),
    },
  },
  {
    id: "styled.first-light", label: "First light", moods: ["minimal", "classic"],
    hair: { id: "hair.long" }, makeup: makeup(0.3, 0.3, 0.35, "#d98a7e"),
    outfits: {
      everyday: separates(p("top.tee", "#f4f1ec", "#3b3f4a", { print: "stripes" }), p("bottom.jeans", "#9fb4c8"), p("shoe.sneakers", "#f4f1ec"),
        ears("ear.stud", GOLD)),
    },
  },
  {
    id: "styled.wedding-guest", label: "Wedding guest", moods: ["smart", "romantic"],
    hair: { id: "hair.sidepart" }, makeup: {},
    outfits: {
      formal: separates(p("top.collar", "#f4f1ec", "#c9a46a"), p("bottom.trousers", "#2c3e6b"), p("shoe.boots", "#3a2619"),
        { belt: { id: "belt.plain", v: { colour: "brown" } } }),
      party: separates(p("top.collar", "#c9d6e0", "#f4f1ec"), p("bottom.trousers", "#2c3e6b"), p("shoe.boots", "#3a2619")),
    },
  },
] satisfies StyledLook[]);
