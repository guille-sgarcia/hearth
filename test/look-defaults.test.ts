import { describe, expect, it } from "vitest";
import { CATALOGUE } from "../src/sim/look/catalogue";
import { OCCASION_TEMPLATE, defaultOutfit, defaultOutfits, defaultPerson, newLook } from "../src/sim/look/defaults";
import { streamFrom } from "../src/sim/look/rand";
import { OCCASIONS, type CatalogueItem, type Outfit } from "../src/sim/look/types";
import { lookIssues, validIssues } from "./look-check";

const item = (id: string | undefined): CatalogueItem => CATALOGUE.byId.get(id ?? "")!;
const pieces = (o: Outfit): CatalogueItem[] => [...Object.values(o.wear), ...Object.values(o.acc)].map((p) => item(p!.id));

describe("default outfits", () => {
  it("fills all six occasions with one valid outfit each, for both frames", () => {
    for (const frame of ["feminine", "masculine"] as const) {
      for (let seed = 1; seed <= 40; seed++) {
        const look = newLook(frame, CATALOGUE, streamFrom(seed).next);
        expect(Object.keys(look.outfits).sort()).toEqual([...OCCASIONS].sort());
        for (const occ of OCCASIONS) {
          expect(look.outfits[occ]).toHaveLength(1);
          expect(look.outfits[occ][0].id).toBe(`${occ}-1`);
        }
        expect(validIssues(look, CATALOGUE), `${frame} ${seed}`).toEqual([]);
      }
    }
  });

  it("dresses sleep and swim barefoot", () => {
    for (let seed = 1; seed <= 60; seed++) {
      const look = newLook(seed % 2 ? "feminine" : "masculine", CATALOGUE, streamFrom(seed).next);
      expect(look.outfits.sleep[0].wear.shoes?.id).toBe("shoe.bare");
      expect(look.outfits.swim[0].wear.shoes?.id).toBe("shoe.bare");
      for (const occ of ["everyday", "formal", "active", "party"] as const) expect(look.outfits[occ][0].wear.shoes?.id).not.toBe("shoe.bare");
    }
  });

  it("picks pieces that suit the occasion, inside its formality range and within one step of each other", () => {
    for (const frame of ["feminine", "masculine"] as const) {
      const person = defaultPerson(frame);
      for (let seed = 1; seed <= 80; seed++) {
        for (const occ of OCCASIONS) {
          const o = defaultOutfit(person, occ, CATALOGUE, streamFrom(seed * 7 + 1).next, "x");
          const [lo, hi] = OCCASION_TEMPLATE[occ].formality;
          const garments = Object.values(o.wear).map((p) => item(p!.id));
          for (const it of pieces(o)) {
            expect(it.occasions === "all" || it.occasions.includes(occ), `${occ}: ${it.id}`).toBe(true);
            expect(it.formality, `${occ}: ${it.id}`).toBeGreaterThanOrEqual(lo);
            expect(it.formality, `${occ}: ${it.id}`).toBeLessThanOrEqual(hi);
          }
          const main = item((o.wear.full ?? o.wear.top)?.id);
          for (const g of garments) expect(Math.abs(g.formality - main.formality), `${occ}: ${g.id} vs ${main.id}`).toBeLessThanOrEqual(1);
        }
      }
    }
  });

  it("is deterministic for a seed", () => {
    const a = newLook("feminine", CATALOGUE, streamFrom(99).next);
    const b = newLook("feminine", CATALOGUE, streamFrom(99).next);
    expect(a).toEqual(b);
    const c = newLook("feminine", CATALOGUE, streamFrom(100).next);
    expect(c).not.toEqual(a);
  });

  it("keeps occasions passed in `keep` and fills the rest", () => {
    const person = defaultPerson("masculine");
    const kept: Outfit = { id: "mine", wear: { top: { id: "top.tee" }, bottom: { id: "bottom.jeans" }, shoes: { id: "shoe.boots" } }, acc: {} };
    const out = defaultOutfits(person, CATALOGUE, streamFrom(5).next, { party: [kept] });
    expect(out.party).toEqual([kept]);
    expect(out.everyday[0].id).toBe("everyday-1");
  });

  it("a fresh person is today's default person", () => {
    const look = newLook("feminine", CATALOGUE, streamFrom(1).next);
    expect(look.person.hair.id).toBe("hair.long");
    expect(look.person.brows).toEqual({ id: "brow.natural", follow: true });
    expect(look.person.makeup.lips?.c?.primary).toBe("#c2525a");
    expect(lookIssues(newLook("masculine", CATALOGUE, streamFrom(2).next), CATALOGUE)).toEqual([]);
  });

  it("leans clothing toward the wear preference", () => {
    let fem = 0;
    let total = 0;
    for (let seed = 1; seed <= 300; seed++) {
      const look = newLook("masculine", CATALOGUE, streamFrom(seed).next);
      for (const occ of OCCASIONS) {
        for (const p of Object.values(look.outfits[occ][0].wear)) {
          total++;
          if (item(p!.id).lean === "fem") fem++;
        }
      }
    }
    expect(fem / total).toBeLessThan(0.15);
  });
});

describe("occasion defaults look the part", () => {
  it("swim, sleep and dressy outfits draw from fitting pieces", () => {
    const swimTops = new Set(["top.tank", "full.swimsuit"]);
    const sleepTops = new Set(["top.tee", "top.tank", "full.sleep-set"]);
    for (const frame of ["feminine", "masculine"] as const) {
      for (let seed = 1; seed <= 60; seed++) {
        const look = newLook(frame, CATALOGUE, streamFrom(seed).next);
        const swim = look.outfits.swim[0].wear;
        expect(swimTops.has((swim.full ?? swim.top)!.id), `swim ${seed}`).toBe(true);
        expect(swim.shoes?.id).toBe("shoe.bare");
        const sleep = look.outfits.sleep[0].wear;
        expect(sleepTops.has((sleep.full ?? sleep.top)!.id), `sleep ${seed}`).toBe(true);
        const formal = look.outfits.formal[0].wear;
        expect(formal.top?.id, `formal top ${seed}`).not.toBe("top.cardigan");
        expect(formal.shoes?.id, `formal shoes ${seed}`).not.toBe("shoe.boots");
      }
    }
  });
});
