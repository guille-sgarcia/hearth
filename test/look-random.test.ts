import { describe, expect, it } from "vitest";
import { CATALOGUE } from "../src/sim/look/catalogue";
import { newLook } from "../src/sim/look/defaults";
import { streamFrom } from "../src/sim/look/rand";
import { RANDOM_PARTS, randomLook, randomPick, randomize, type RandomPart } from "../src/sim/look/random";
import { BODY_KEYS, SHAPE_DEF } from "../src/sim/look/shape-keys";
import { itemLive, shapeLive } from "../src/sim/look/support";
import { OCCASIONS, type LookV2, type Outfit, type Pick } from "../src/sim/look/types";
import { lookIssues, validIssues } from "./look-check";

const AT = { occasion: "everyday" as const, outfit: "everyday-1" };
const parts = (...p: RandomPart[]): ReadonlySet<RandomPart> => new Set(p);

function allPicks(look: LookV2): Pick[] {
  const p = look.person;
  const out: Pick[] = [p.hair, p.brows];
  if (p.facialHair) out.push(p.facialHair);
  out.push(...Object.values(p.makeup), ...Object.values(p.details), ...Object.values(p.tattoos), ...Object.values(p.piercings));
  for (const occ of OCCASIONS) for (const o of look.outfits[occ]) out.push(...Object.values(o.wear), ...Object.values(o.acc));
  return out.filter((x): x is Pick => Boolean(x));
}

/** The part of a look a randomizer part owns. */
function partOf(look: LookV2, part: RandomPart): unknown {
  const p = look.person;
  switch (part) {
    case "body": return BODY_KEYS.map((k) => p.shape[k]);
    case "face": return Object.entries(p.shape).filter(([k]) => !(BODY_KEYS as readonly string[]).includes(k));
    case "skin": return p.skin;
    case "eyes": return p.eyes;
    case "hair": return [p.hair, p.hairColor];
    case "brows": return p.brows;
    case "facialHair": return p.facialHair;
    case "makeup": return p.makeup;
    case "details": return p.details;
    case "tattoos": return p.tattoos;
    case "piercings": return p.piercings;
    case "accessories": return OCCASIONS.map((o) => look.outfits[o].map((x) => x.acc));
    case "outfits": return OCCASIONS.map((o) => look.outfits[o].map((x) => x.wear));
    case "currentOutfit": return look.outfits.everyday[0];
  }
}

describe("randomize", () => {
  it("leaves locked or unchosen parts exactly as they were", () => {
    for (let seed = 1; seed <= 40; seed++) {
      const base = randomLook(CATALOGUE, streamFrom(seed).next);
      // Two outfits in one occasion, so per-outfit rules are exercised.
      base.outfits.party = [...base.outfits.party, { ...base.outfits.party[0], id: "party-2", name: "Second" }];
      const chosen = RANDOM_PARTS.filter((_, i) => (seed >> (i % 5)) & 1 || i % 3 === seed % 3);
      const after = randomize(base, new Set(chosen), AT, CATALOGUE, streamFrom(seed + 1000).next);
      for (const part of RANDOM_PARTS) {
        if (chosen.includes(part)) continue;
        // currentOutfit is covered by outfits/accessories when those are chosen.
        if (part === "currentOutfit" && (chosen.includes("outfits") || chosen.includes("accessories"))) continue;
        if ((part === "outfits" || part === "accessories") && chosen.includes("currentOutfit")) {
          // Only the current outfit may change; the rest stay.
          for (const occ of OCCASIONS) {
            base.outfits[occ].forEach((o, i) => {
              if (occ === "everyday" && i === 0) return;
              const key = part === "outfits" ? "wear" : "acc";
              expect(after.outfits[occ][i][key], `${part} ${occ}[${i}]`).toEqual(o[key]);
            });
          }
          continue;
        }
        expect(partOf(after, part), `seed ${seed} part ${part}`).toEqual(partOf(base, part));
      }
      expect(after.person.frame).toBe(base.person.frame);
      expect(after.person.wearPref).toBe(base.person.wearPref);
    }
  });

  it("only outfits ticked: shape, face, hair unchanged; ids, names and overrides kept", () => {
    const base = randomLook(CATALOGUE, streamFrom(7).next);
    const withName: Outfit = { ...base.outfits.party[0], name: "Night out", hair: { id: "hair.bob" } };
    base.outfits.party = [withName];
    const after = randomize(base, parts("outfits"), AT, CATALOGUE, streamFrom(8).next);
    expect(after.person).toBe(base.person);
    expect(after.outfits.party[0].id).toBe(withName.id);
    expect(after.outfits.party[0].name).toBe("Night out");
    expect(after.outfits.party[0].hair).toEqual({ id: "hair.bob" });
    expect(after.outfits.party[0].acc).toEqual(withName.acc);
  });

  it("produces looks that validate with no issues", () => {
    for (let seed = 1; seed <= 120; seed++) {
      const look = randomLook(CATALOGUE, streamFrom(seed).next);
      expect(validIssues(look, CATALOGUE), `seed ${seed}`).toEqual([]);
      const again = randomize(look, new Set(RANDOM_PARTS), { occasion: "party", outfit: "party-1" }, CATALOGUE, streamFrom(seed * 3).next);
      expect(validIssues(again, CATALOGUE), `seed ${seed} again`).toEqual([]);
    }
  });

  it("is deterministic per seed and does not mutate its input", () => {
    const base = newLook("masculine", CATALOGUE, streamFrom(3).next);
    const copy = JSON.parse(JSON.stringify(base));
    const a = randomize(base, new Set(RANDOM_PARTS), AT, CATALOGUE, streamFrom(11).next);
    const b = randomize(base, new Set(RANDOM_PARTS), AT, CATALOGUE, streamFrom(11).next);
    expect(a).toEqual(b);
    expect(base).toEqual(copy);
    expect(randomLook(CATALOGUE, streamFrom(5).next)).toEqual(randomLook(CATALOGUE, streamFrom(5).next));
  });

  it("leans hair and clothes toward the wear preference (>80% over 500 seeds)", () => {
    for (const frame of ["feminine", "masculine"] as const) {
      const against = frame === "feminine" ? "masc" : "fem";
      let ok = 0;
      let total = 0;
      for (let seed = 1; seed <= 500; seed++) {
        const look = randomLook(CATALOGUE, streamFrom(seed).next, frame);
        if (look.person.wearPref !== frame) continue;
        const items = [look.person.hair, ...Object.values(look.outfits.everyday[0].wear)].map((p) => CATALOGUE.byId.get(p!.id)!);
        for (const it of items) {
          total++;
          if (it.lean !== against) ok++;
        }
      }
      expect(ok / total, frame).toBeGreaterThan(0.8);
    }
  });

  it("uses one metal per outfit at least 80% of the time", () => {
    let multi = 0;
    let same = 0;
    for (let seed = 1; seed <= 400; seed++) {
      const look = randomLook(CATALOGUE, streamFrom(seed).next, "feminine");
      for (const occ of OCCASIONS) {
        const metals = Object.values(look.outfits[occ][0].acc).map((p) => p?.c?.metal).filter(Boolean);
        if (metals.length < 2) continue;
        multi++;
        if (new Set(metals).size === 1) same++;
      }
    }
    expect(multi).toBeGreaterThan(50);
    expect(same / multi).toBeGreaterThanOrEqual(0.8);
  });

  it("keeps shapes within the spread around the centre", () => {
    const values: number[] = [];
    for (let seed = 1; seed <= 300; seed++) {
      const look = randomLook(CATALOGUE, streamFrom(seed).next);
      for (const key of BODY_KEYS) {
        if (!shapeLive(key)) {
          expect(look.person.shape[key]).toBe(0.5);
          continue;
        }
        const v = look.person.shape[key];
        expect(v).toBeGreaterThanOrEqual(0.08);
        expect(v).toBeLessThanOrEqual(0.92);
        if (key === "weight") values.push(v);
      }
    }
    const mean = values.reduce((a, b) => a + b, 0) / values.length;
    const sd = Math.sqrt(values.reduce((a, b) => a + (b - mean) ** 2, 0) / values.length);
    expect(Math.abs(mean - 0.5)).toBeLessThan(0.03);
    expect(sd).toBeGreaterThan(SHAPE_DEF.get("weight")!.spread * 0.75);
    expect(sd).toBeLessThan(SHAPE_DEF.get("weight")!.spread * 1.25);
  });

  it("never draws planned items when liveOnly", () => {
    for (let seed = 1; seed <= 200; seed++) {
      const look = randomLook(CATALOGUE, streamFrom(seed).next);
      for (const pick of allPicks(look)) expect(itemLive(CATALOGUE.byId.get(pick.id)!, pick.v), pick.id).toBe(true);
    }
  });

  it("may draw planned items when liveOnly is false, still structurally sound", () => {
    let planned = 0;
    for (let seed = 1; seed <= 60; seed++) {
      const look = randomize(newLook("feminine", CATALOGUE, streamFrom(seed).next), new Set(RANDOM_PARTS), AT, CATALOGUE, streamFrom(seed).next, false);
      expect(lookIssues(look, CATALOGUE, false)).toEqual([]);
      planned += allPicks(look).filter((p) => !itemLive(CATALOGUE.byId.get(p.id)!, p.v)).length;
    }
    expect(planned).toBeGreaterThan(0);
  });

  it("piercings follow their odds now they are live; tattoos stay off until they are live", () => {
    const counts = [0, 0, 0];
    for (let seed = 1; seed <= 500; seed++) {
      const look = randomLook(CATALOGUE, streamFrom(seed).next);
      const n = Object.keys(look.person.piercings).length;
      expect(n).toBeLessThanOrEqual(2);
      counts[n] += 1;
      for (const pick of Object.values(look.person.piercings)) expect(itemLive(CATALOGUE.byId.get(pick!.id)!), pick!.id).toBe(true);
      expect(look.person.tattoos).toEqual({});
    }
    // 0 for 70%, 1 for 20%, 2 for 10% (wide bands: 500 draws)
    expect(counts[0] / 500).toBeGreaterThan(0.6);
    expect(counts[0] / 500).toBeLessThan(0.8);
    expect(counts[1]).toBeGreaterThan(counts[2]);
    expect(counts[2]).toBeGreaterThan(0);
  });

  it("randomPick gives a live item for a slot, or null when nothing fits", () => {
    const person = newLook("feminine", CATALOGUE, streamFrom(1).next).person;
    for (let seed = 1; seed <= 30; seed++) {
      const top = randomPick("top", person, "everyday", CATALOGUE, streamFrom(seed).next);
      expect(CATALOGUE.byId.get(top!.id)!.slot).toBe("top");
      const shoes = randomPick("shoes", person, "sleep", CATALOGUE, streamFrom(seed).next);
      expect(shoes!.id).toBe("shoe.bare");
      // Wrist pieces are still planned: nothing live fits.
      expect(randomPick("wristL", person, "everyday", CATALOGUE, streamFrom(seed).next)).toBeNull();
    }
  });
});
