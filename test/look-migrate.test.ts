import { describe, expect, it } from "vitest";
import {
  BELTS, BOTTOM_STYLES, DEFAULT_APPEARANCE, EARRINGS, HAIR_STYLES, NECKLACES, PRINTS, SHOE_STYLES, TOP_STYLES,
  makeAppearance, normalizeAppearance, randomAppearance, type Appearance,
} from "../src/sim/appearance";
import { CATALOGUE } from "../src/sim/look/catalogue";
import { itemForFlat, lookFromV1 } from "../src/sim/look/migrate";
import { wornLook } from "../src/sim/look/project";
import { DEFAULT_RENDER, RENDER_KEYS, V1_KEYS } from "../src/sim/look/render";
import { NEW_SHAPE_KEYS } from "../src/sim/look/shape-keys";
import { OCCASIONS, type Catalogue } from "../src/sim/look/types";
import { validateLook } from "../src/sim/look/validate";
import { createWorld } from "../src/sim/world";
import { FIXTURE, seq } from "./look-fixture";

function pickKeys(look: Record<string, unknown>): Appearance {
  return Object.fromEntries(V1_KEYS.map((key) => [key, look[key]])) as Appearance;
}

function roundTrip(a: Appearance, cat: Catalogue, seed = 1): Appearance {
  const look = lookFromV1(a, cat, seq(seed));
  return pickKeys(wornLook(look, { occasion: "everyday", outfit: look.outfits.everyday[0].id }, cat));
}

/** The four starting people as the world wrote them before looks (src/sim/world.ts at 9d165bb). */
const WORLD_PEOPLE: Partial<Appearance>[] = [
  { frame: "feminine", height: 0.48, weight: 0.42, muscle: 0.35, chest: 0.55, waist: 0.42, hips: 0.6, skin: "#e2ab85", eye: "#5d7a3c", hair: "long", hairColor: "#b5522a",
    eyeSize: 0.62, lips: 0.6, cheeks: 0.55, jaw: 0.42, browArch: 0.6, blush: 0.4, lipTint: 0.5, liner: 0.5, lipColor: "#b8615c",
    topStyle: "croptop", top: "#c8202c", topAccent: "#f4f1ec", bottomStyle: "jeans", bottom: "#4a5a7a", shoeStyle: "sneakers", shoes: "#f4f1ec",
    belt: "pink", necklace: "pendant", earrings: "studs", freckles: 0.7, smile: 0.6 },
  { frame: "masculine", height: 0.72, weight: 0.36, muscle: 0.7, shoulders: 0.68, chest: 0.6, waist: 0.42, hips: 0.4, skin: "#efc4a4", eye: "#4f7fae", hair: "sidepart", hairColor: "#d9a860",
    jaw: 0.62, chin: 0.6, browWeight: 0.6, noseSize: 0.55, lips: 0.45, blush: 0.05, lipTint: 0.05, liner: 0.05,
    topStyle: "tee", top: "#2f6f8f", topAccent: "#f4f1ec", print: "star", belt: "brown", bottomStyle: "trousers", bottom: "#4b4f44", shoeStyle: "sneakers", shoes: "#2a2a2e" },
  { frame: "feminine", height: 0.3, weight: 0.3, muscle: 0.45, shoulders: 0.4, chest: 0.4, waist: 0.4, hips: 0.45, skin: "#94603c", eye: "#4a2c17", hair: "bob", hairColor: "#17120f",
    jaw: 0.36, cheeks: 0.42, eyeSize: 0.55, eyeTilt: 0.62, noseWidth: 0.55, lips: 0.66, blush: 0.2, lipTint: 0.6, liner: 0.6, lipColor: "#8a3d52",
    topStyle: "collar", top: "#f4f1ec", topAccent: "#2c3e6b", bottomStyle: "skirt", bottom: "#2c3e6b", shoeStyle: "flats", shoes: "#1f1d22", necklace: "pearls", earrings: "hoops" },
  { frame: "masculine", height: 0.5, weight: 0.5, muscle: 0.4, shoulders: 0.5, chest: 0.45, waist: 0.52, hips: 0.5, skin: "#e8c4a4", eye: "#3f7f6a", hair: "crop", hairColor: "#3a2619",
    jaw: 0.5, cheeks: 0.58, eyeSize: 0.5, eyeTilt: 0.58, noseSize: 0.42, lips: 0.5, blush: 0.05, lipTint: 0.05, liner: 0.05,
    topStyle: "hoodie", top: "#f0c94a", topAccent: "#f4f1ec", bottomStyle: "shorts", bottom: "#4a5a7a", shoeStyle: "boots", shoes: "#5a3a22" },
  { frame: "feminine", height: 0.58, weight: 0.48, muscle: 0.4, shoulders: 0.46, chest: 0.5, waist: 0.46, hips: 0.55, skin: "#c48862", eye: "#6a3a28", hair: "pony", hairColor: "#1c140f",
    jaw: 0.4, cheeks: 0.5, eyeSize: 0.58, lips: 0.55, blush: 0.25, lipTint: 0.35,
    topStyle: "sweater", top: "#6e8f72", topAccent: "#f4f1ec", bottomStyle: "trousers", bottom: "#3d342c", shoeStyle: "flats", shoes: "#2a2420" },
];

/** Studio looks (src/studio.ts), the dress one included. */
const STUDIO: Partial<Appearance>[] = [
  { hair: "bob", hairColor: "#17120f", skin: "#f6d7c3", topStyle: "sweater", top: "#f2a7c0", bottomStyle: "mini", bottom: "#e86a9a", shoeStyle: "heels", shoes: "#c9416b", weight: 0.3, earrings: "hoops", print: "heart", topAccent: "#c9416b", lipColor: "#c9425a", lipTint: 0.75 },
  { weight: 0.8, skin: "#f6d7c3", chest: 0.8, hips: 0.8, hair: "long", hairColor: "#efe0b4", topStyle: "cardigan", top: "#f2a7c0", topAccent: "#f4f1ec", bottomStyle: "mini", bottom: "#1f1d22", shoeStyle: "heels", shoes: "#f2a7c0", necklace: "pearls", earrings: "studs" },
  { hair: "pony", topStyle: "dress", top: "#2c3e6b", topAccent: "#f0c94a", shoeStyle: "heels", shoes: "#1f1d22", skin: "#b57a4f", eyeSize: 0.7, lipColor: "#b8615c", lipTint: 0.55 },
  { frame: "masculine", hair: "buzz", topStyle: "collar", top: "#f4f1ec", topAccent: "#2c3e6b", bottomStyle: "jeans", shoeStyle: "boots", shoes: "#3a2619", ears: 0.65 },
];

/** Every v1 enum value at least once, the dress over every under-layer, barefoot and legacy words. */
function legacy(): unknown[] {
  const out: unknown[] = [];
  for (const b of BOTTOM_STYLES) out.push({ topStyle: "dress", bottomStyle: b, top: "#123456", topAccent: "#654321", bottom: "#abcdef", print: "stripes" });
  for (const t of TOP_STYLES) for (const p of PRINTS) out.push({ topStyle: t, print: p });
  for (const s of SHOE_STYLES) out.push({ shoeStyle: s, shoes: "#334455" });
  for (const h of HAIR_STYLES) out.push({ hair: h });
  for (const b of BELTS) out.push({ belt: b });
  for (const n of NECKLACES) out.push({ necklace: n });
  for (const e of EARRINGS) out.push({ earrings: e });
  out.push({ clothes: "wrap", sex: "male", fat: "heavy", height: "tall", face: "angular", eyes: "wide", nose: "button", mouth: "full" });
  out.push({ clothes: "tunic", build: "slight", lipTint: 0, blush: 0, liner: 0, freckles: 0 });
  out.push({ blush: 1, lipTint: 1, liner: 1, freckles: 1, lipColor: "#000000" });
  out.push(null, {}, { topStyle: "gown", hair: 3 });
  return out;
}

function cases(): Appearance[] {
  const out: Appearance[] = [DEFAULT_APPEARANCE];
  for (const p of [...WORLD_PEOPLE, ...STUDIO]) out.push(makeAppearance(p));
  for (const raw of legacy()) out.push(normalizeAppearance(raw));
  for (let seed = 1; seed <= 500; seed++) out.push(randomAppearance(seq(seed * 7919)));
  return out;
}

describe("lookFromV1", () => {
  for (const [name, cat] of [["the catalogue", CATALOGUE], ["the fixture", FIXTURE]] as const) {
    it(`round-trips every v1 key exactly with ${name}`, () => {
      for (const a of cases()) expect(roundTrip(a, cat)).toEqual(normalizeAppearance(a));
    });
  }

  it("puts the world's people back exactly as they were", () => {
    const world = createWorld(1);
    world.agents.forEach((agent, i) => {
      expect(pickKeys(agent.appearance)).toEqual(normalizeAppearance(makeAppearance(WORLD_PEOPLE[i])));
    });
  });

  it("leaves new keys at their defaults", () => {
    const a = randomAppearance(seq(42));
    const look = lookFromV1(a, CATALOGUE, seq(1));
    const r = wornLook(look, { occasion: "everyday", outfit: "everyday-1" }, CATALOGUE);
    // earL/earR carry the v1 earrings (the shim projects them back to `earrings`)
    for (const key of RENDER_KEYS) {
      if ((V1_KEYS as readonly string[]).includes(key) || key === "earL" || key === "earR") continue;
      expect([key, r[key]]).toEqual([key, DEFAULT_RENDER[key]]);
    }
    for (const key of NEW_SHAPE_KEYS) expect(look.person.shape[key]).toBe(DEFAULT_RENDER[key]);
  });

  it("is deterministic per seed, fills every occasion and validates cleanly", () => {
    const a = randomAppearance(seq(99));
    expect(lookFromV1(a, CATALOGUE, seq(5))).toEqual(lookFromV1(a, CATALOGUE, seq(5)));
    const look = lookFromV1(a, CATALOGUE, seq(5));
    for (const o of OCCASIONS) expect(look.outfits[o].length).toBeGreaterThanOrEqual(1);
    for (const o of ["sleep", "swim"] as const) {
      const r = wornLook(look, { occasion: o, outfit: look.outfits[o][0].id }, CATALOGUE);
      expect(r.shoeStyle).toBe("barefoot");
    }
    expect(validateLook(look, CATALOGUE).issues).toEqual([]);
  });

  it("maps a dress to a full piece and empty slots to nothing", () => {
    const dress = normalizeAppearance({ topStyle: "dress", bottomStyle: "shorts" });
    expect(itemForFlat("full", dress, CATALOGUE)?.id).toBe("full.day-dress");
    expect(itemForFlat("full", dress, CATALOGUE)?.v?.under).toBe("shorts");
    expect(itemForFlat("top", dress, CATALOGUE)).toBeNull();
    expect(itemForFlat("bottom", dress, CATALOGUE)).toBeNull();
    expect(itemForFlat("neck", DEFAULT_APPEARANCE, CATALOGUE)).toBeNull();
    expect(itemForFlat("belt", normalizeAppearance({ belt: "white" }), CATALOGUE)).toEqual({ id: "belt.plain", v: { colour: "white" } });
  });
});
