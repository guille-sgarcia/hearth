import { describe, expect, it } from "vitest";
import { EARRINGS, BELTS, BOTTOM_STYLES, HAIR_STYLES, NECKLACES, PRINTS, SHOE_STYLES, TOP_STYLES } from "../src/sim/appearance";
import { CATALOGUE } from "../src/sim/look/catalogue";
import { RENAMES, resolveId } from "../src/sim/look/catalogue/renames";
import { NATURAL_HAIR } from "../src/sim/look/catalogue/swatches";
import { COLOUR_KEYS, COLOUR_MAY_BE_EMPTY, RENDER_ENUMS, RENDER_KEYS, type RenderKey } from "../src/sim/look/render";
import { SHAPE_KEYS } from "../src/sim/look/shape-keys";
import { itemLive } from "../src/sim/look/support";
import { DENY } from "./look-check";
import {
  OCCASIONS, SLOTS, SLOT_RULES, SWATCH_SETS, isColor, type CatalogueItem, type Lean, type Slot,
} from "../src/sim/look/types";

const ID = /^[a-z]+(\.[a-z0-9-]+)+$/;

/** Which id prefixes each slot may use. */
const PREFIX: Record<Slot, string> = {
  top: "top", bottom: "bottom", full: "full", shoes: "shoe", socks: "sock", tights: "tights",
  hat: "hat", glasses: "glasses", earL: "ear", earR: "ear", neck: "neck", wristL: "wrist", wristR: "wrist",
  ringL: "ring", ringR: "ring", belt: "belt",
  earUpL: "earup", earUpR: "earup", noseL: "pierce", noseR: "pierce", septum: "pierce", browL: "pierce", browR: "pierce", lip: "pierce",
  hair: "hair", brows: "brow", facialHair: "beard",
  shadow: "makeup", liner: "makeup", blush: "makeup", lips: "makeup", contour: "makeup", paint: "makeup", nails: "makeup",
  freckles: "detail", moles: "detail", beautyMark: "detail", birthmark: "detail", lines: "detail", underEye: "detail", scar: "detail",
  tattoo: "tattoo",
};


function allStrings(item: CatalogueItem): string[] {
  return [
    item.label, ...(item.words ?? []), ...item.channels.map((c) => c.label),
    ...(item.variants ?? []).flatMap((a) => [a.label, ...a.options.map((o) => o.label)]),
  ];
}

/** The shipped ids. Removing one is only allowed through renames.ts. */
const SHIPPED = [
  "top.tee", "top.tank", "top.sweater", "top.croptop", "top.cardigan", "top.collar", "top.hoodie",
  "bottom.jeans", "bottom.trousers", "bottom.leggings", "bottom.shorts", "bottom.mini", "bottom.skirt",
  "full.day-dress", "full.jumpsuit", "full.gown", "full.sleep-set", "full.swimsuit",
  "shoe.sneakers", "shoe.flats", "shoe.heels", "shoe.boots", "shoe.bare", "shoe.sandals", "shoe.slippers",
  "sock.none", "sock.trainer", "sock.crew", "sock.knee", "sock.over", "tights.none", "tights.sheer", "tights.opaque",
  "hair.long", "hair.waves", "hair.bob", "hair.pony", "hair.tie", "hair.curls", "hair.crop", "hair.sidepart", "hair.buzz", "hair.bald",
  "brow.natural", "brow.straight", "brow.arched", "brow.angled", "brow.thin", "brow.full", "brow.bare",
  "beard.none", "beard.stubble", "beard.moustache", "beard.goatee", "beard.strap", "beard.sideburns", "beard.short", "beard.full",
  "makeup.none-shadow", "makeup.shadow-wash", "makeup.shadow-crease", "makeup.shadow-halo", "makeup.shadow-smoky", "makeup.shadow-cut",
  "makeup.none-liner", "makeup.liner", "makeup.liner-tight", "makeup.liner-wing", "makeup.liner-graphic", "makeup.liner-lower",
  "makeup.none-blush", "makeup.blush", "makeup.none-lips", "makeup.lips", "makeup.none-contour", "makeup.contour",
  "makeup.none-paint", "makeup.paint-stripes", "makeup.paint-dots", "makeup.paint-stars", "makeup.paint-band", "makeup.paint-freckles",
  "makeup.none-nails", "makeup.nails",
  "detail.none-freckles", "detail.none-moles", "detail.none-beauty-mark", "detail.none-birthmark", "detail.none-lines",
  "detail.none-under-eye", "detail.none-scar", "detail.freckles", "detail.moles", "detail.beauty-mark", "detail.birthmark",
  "detail.lines", "detail.under-eye", "detail.scar-cheek", "detail.scar-brow",
  "tattoo.none", "tattoo.wave", "tattoo.fern", "tattoo.star-points", "tattoo.moon", "tattoo.crane", "tattoo.dot-band",
  "tattoo.heart", "tattoo.peaks", "tattoo.bloom", "tattoo.knot",
  "neck.none", "neck.chain", "neck.pendant", "neck.pearls",
  "ear.none", "ear.none.r", "ear.stud", "ear.stud.r", "ear.hoop", "ear.hoop.r", "ear.drop", "ear.drop.r", "ear.huggie", "ear.huggie.r",
  "ear.chain", "ear.chain.r",
  "wrist.none", "wrist.none.r", "wrist.bangle", "wrist.bangle.r", "wrist.cuff", "wrist.cuff.r", "wrist.beads", "wrist.beads.r",
  "wrist.watch-round", "wrist.watch-round.r", "wrist.watch-square", "wrist.watch-square.r",
  "ring.none", "ring.none.r", "ring.band", "ring.band.r", "ring.gem", "ring.gem.r", "belt.none", "belt.plain",
  "earup.none", "earup.none.r", "earup.helix", "earup.helix.r", "earup.cuff", "earup.cuff.r", "earup.tragus", "earup.tragus.r",
  "pierce.none-nose", "pierce.none-nose.r", "pierce.nose-stud", "pierce.nose-stud.r", "pierce.nose-ring", "pierce.nose-ring.r",
  "pierce.none-brow", "pierce.none-brow.r", "pierce.brow-bar", "pierce.brow-bar.r", "pierce.brow-ring", "pierce.brow-ring.r",
  "pierce.none-septum", "pierce.septum-ring", "pierce.septum-stud", "pierce.none-lip", "pierce.lip-stud", "pierce.lip-ring", "pierce.lip-side",
  "hat.none", "hat.knit", "hat.cap", "hat.brim", "glasses.none", "glasses.round", "glasses.rect", "glasses.cat", "glasses.aviator",
];

function checkWearValue(key: RenderKey, value: unknown): string | null {
  if (!(RENDER_KEYS as readonly string[]).includes(key)) return `unknown key ${key}`;
  if ((SHAPE_KEYS as readonly string[]).includes(key)) return `writes shape key ${key}`;
  const allowed = RENDER_ENUMS[key];
  if (allowed) return allowed.includes(value as string) ? null : `${key}=${String(value)} not in enum`;
  if (COLOUR_KEYS.has(key)) return isColor(value) || (value === "" && COLOUR_MAY_BE_EMPTY.has(key)) ? null : `${key} bad colour`;
  if (typeof value === "number") return value >= 0 && value <= 1 ? null : `${key} out of range`;
  if (typeof value === "string") return null; // encoded strings (marks, tattoos)
  return `${key} bad value`;
}

const live = (slot: Slot): CatalogueItem[] => (CATALOGUE.bySlot.get(slot) ?? []).filter((i) => !i.none && itemLive(i));
const leanOk = (i: CatalogueItem, lean: Lean): boolean => i.lean === "any" || i.lean === lean;
const suits = (i: CatalogueItem, o: (typeof OCCASIONS)[number]): boolean => i.occasions === "all" || i.occasions.includes(o);

describe("catalogue", () => {
  it("has unique ids that match the id rule and their slot's prefix", () => {
    const ids = CATALOGUE.items.map((i) => i.id);
    expect(new Set(ids).size).toBe(ids.length);
    for (const item of CATALOGUE.items) {
      expect(item.id, item.id).toMatch(ID);
      expect(item.id.split(".")[0], item.id).toBe(PREFIX[item.slot]);
      expect(CATALOGUE.byId.get(item.id)).toBe(item);
    }
  });

  it("is frozen", () => {
    expect(Object.isFrozen(CATALOGUE.items)).toBe(true);
    expect(Object.isFrozen(CATALOGUE.byId.get("top.tee"))).toBe(true);
  });

  it("fills only colour keys from channels, with valid defaults and known swatch sets", () => {
    for (const item of CATALOGUE.items) {
      const ids = item.channels.map((c) => c.id);
      expect(new Set(ids).size, item.id).toBe(ids.length);
      for (const c of item.channels) {
        // Tattoo ink is written into the encoded `tattoos` key by encode.ts, not into a plain colour key.
        if (item.slot === "tattoo") expect(c.key).toBe("tattoos");
        else expect(COLOUR_KEYS.has(c.key), `${item.id}.${c.id} → ${c.key}`).toBe(true);
        expect(isColor(c.default), `${item.id}.${c.id}`).toBe(true);
        if (typeof c.swatches === "string") expect(SWATCH_SETS).toContain(c.swatches);
        else for (const h of c.swatches) expect(isColor(h)).toBe(true);
      }
    }
  });

  it("writes only valid values in every wear and variant wear, and never a shape key", () => {
    const problems: string[] = [];
    for (const item of CATALOGUE.items) {
      for (const [k, v] of Object.entries(item.wear)) {
        const p = checkWearValue(k as RenderKey, v);
        if (p) problems.push(`${item.id}: ${p}`);
      }
      for (const axis of item.variants ?? []) {
        expect(axis.options.some((o) => o.id === axis.default), `${item.id}.${axis.id} default`).toBe(true);
        expect(new Set(axis.options.map((o) => o.id)).size).toBe(axis.options.length);
        for (const o of axis.options) {
          for (const [k, v] of Object.entries(o.wear)) {
            const p = checkWearValue(k as RenderKey, v);
            if (p) problems.push(`${item.id}.${axis.id}.${o.id}: ${p}`);
          }
        }
      }
    }
    expect(problems).toEqual([]);
  });

  it("has exactly one v1 item per v1 enum value", () => {
    const v1 = CATALOGUE.items.filter((i) => i.v1);
    const one = (key: "hair" | "topStyle" | "bottomStyle" | "shoeStyle" | "necklace", values: readonly string[]): void => {
      for (const value of values) {
        if (value === "none") continue;
        const hits = v1.filter((i) => (i.wear as Record<string, unknown>)[key] === value);
        expect(hits.map((i) => i.id), `${key}=${value}`).toHaveLength(1);
        expect(itemLive(hits[0]), hits[0].id).toBe(true);
      }
    };
    one("hair", HAIR_STYLES);
    one("topStyle", TOP_STYLES);
    one("bottomStyle", BOTTOM_STYLES);
    one("shoeStyle", SHOE_STYLES);
    one("necklace", NECKLACES);
    // Earrings: one v1 item per v1 value, written for the left ear (the right copy mirrors it).
    const ear = { studs: "stud", hoops: "hoop" } as const;
    for (const value of EARRINGS) {
      if (value === "none") continue;
      const hits = v1.filter((i) => i.slot === "earL" && i.wear.earL === ear[value]);
      expect(hits, value).toHaveLength(1);
      expect(CATALOGUE.byId.get(`${hits[0].id}.r`)?.wear.earR).toBe(ear[value]);
    }
    // Belt colours are variant options of the one v1 belt; prints are a variant on every v1 top and the dress.
    const belt = v1.filter((i) => i.slot === "belt");
    expect(belt).toHaveLength(1);
    const beltValues = belt[0].variants!.flatMap((a) => a.options.map((o) => o.wear.belt));
    expect(new Set(beltValues)).toEqual(new Set(BELTS.filter((b) => b !== "none")));
    for (const item of v1.filter((i) => i.slot === "top" || i.slot === "full")) {
      const print = item.variants?.find((a) => a.id === "print");
      expect(print?.options.map((o) => o.wear.print), item.id).toEqual([...PRINTS]);
    }
    // The dress keeps every v1 under-layer.
    const dress = CATALOGUE.byId.get("full.day-dress")!;
    expect(dress.variants!.find((a) => a.id === "under")!.options.map((o) => o.wear.bottomStyle)).toEqual([...BOTTOM_STYLES]);
  });

  it("has exactly one none tile per optional slot, and none for required slots", () => {
    for (const slot of SLOTS) {
      const nones = (CATALOGUE.bySlot.get(slot) ?? []).filter((i) => i.none);
      const combination = slot === "top" || slot === "bottom" || slot === "full";
      if (SLOT_RULES[slot].required || combination) expect(nones, slot).toHaveLength(0);
      else {
        expect(nones, slot).toHaveLength(1);
        expect(CATALOGUE.none(slot)).toBe(nones[0]);
        expect(itemLive(nones[0])).toBe(true);
        expect(nones[0].weight).toBe(0);
        expect((CATALOGUE.bySlot.get(slot) ?? [])[0]).toBe(nones[0]);
      }
    }
  });

  it("can dress every occasion for each lean from live items", () => {
    for (const lean of ["fem", "masc"] as const) {
      for (const occasion of OCCASIONS) {
        const ok = (slot: Slot): boolean => live(slot).some((i) => leanOk(i, lean) && suits(i, occasion));
        expect(ok("shoes"), `${occasion} shoes ${lean}`).toBe(true);
        expect((ok("top") && ok("bottom")) || ok("full"), `${occasion} clothes ${lean}`).toBe(true);
        expect(ok("hair"), `hair ${lean}`).toBe(true);
        expect(ok("brows"), `brows ${lean}`).toBe(true);
      }
    }
    // Sleep and swim are barefoot today: no live shoe but barefoot suits them.
    for (const occasion of ["sleep", "swim"] as const) {
      expect(live("shoes").filter((i) => suits(i, occasion)).map((i) => i.id)).toEqual(["shoe.bare"]);
    }
  });

  it("hides planned items through support", () => {
    const planned = CATALOGUE.items.filter((i) => i.status === "planned");
    // (Was > 50 before piercings, glasses, brows, beards, extra earrings and makeup styles went live.)
    expect(planned.length).toBeGreaterThan(40);
    for (const item of planned) expect(itemLive(item), item.id).toBe(false);
    // Tattoos, hats, wrists and rings are still waiting on the figure.
    for (const slot of ["tattoo", "hat", "wristL", "ringL"] as const) {
      expect(live(slot), slot).toEqual([]);
    }
    // Piercings and glasses are drawn by the figure (src/view/figure/wear) and their items are live.
    for (const slot of ["noseL", "septum", "lip", "earUpL", "glasses"] as const) {
      expect(live(slot).length, slot).toBeGreaterThan(0);
    }
  });

  it("mirrors sided items onto the right slot", () => {
    for (const item of CATALOGUE.items.filter((i) => i.id.endsWith(".r"))) {
      const left = CATALOGUE.byId.get(item.id.slice(0, -2))!;
      expect(left, item.id).toBeDefined();
      expect(SLOT_RULES[left.slot].pair).toBe(item.slot);
      expect(item.v1).toBeUndefined();
      expect(item.label).toBe(left.label);
    }
    expect(CATALOGUE.byId.get("pierce.brow-bar.r")!.wear).toEqual({ browPierceR: "stud" });
    expect(CATALOGUE.byId.get("ear.hoop.r")!.channels[0].key).toBe("earRColor");
  });

  it("keeps every shipped id (removals only through renames.ts)", () => {
    for (const id of SHIPPED) {
      const current = resolveId(id);
      expect(CATALOGUE.byId.has(current), `${id} was removed without a rename`).toBe(true);
    }
    for (const [from, to] of Object.entries(RENAMES)) {
      expect(CATALOGUE.byId.has(from)).toBe(false);
      expect(CATALOGUE.byId.has(resolveId(to))).toBe(true);
    }
  });

  it("uses only our own words (label deny-list)", () => {
    const bad: string[] = [];
    for (const item of CATALOGUE.items) {
      for (const s of allStrings(item)) if (DENY.some((re) => re.test(s))) bad.push(`${item.id}: ${s}`);
      expect(item.label.trim().length, item.id).toBeGreaterThan(0);
    }
    expect(bad).toEqual([]);
  });

  it("has every swatch set filled with unique hex colours, keeping the v1 palettes first", () => {
    for (const id of SWATCH_SETS) {
      const set = CATALOGUE.sets[id];
      expect(set.length, id).toBeGreaterThan(3);
      expect(new Set(set.map((s) => s.hex)).size).toBe(set.length);
      for (const s of set) expect(isColor(s.hex)).toBe(true);
    }
    expect(CATALOGUE.sets.hair.slice(0, 10).map((s) => s.hex)).toEqual(
      ["#17120f", "#3a2619", "#5a3a22", "#8a5a2e", "#b5522a", "#d9a860", "#efe0b4", "#8c8c92", "#c9416b", "#3f6fb0"]);
    expect(CATALOGUE.sets.hair.length).toBe(18);
    for (const h of NATURAL_HAIR) expect(CATALOGUE.sets.hair.some((s) => s.hex === h)).toBe(true);
  });
});
