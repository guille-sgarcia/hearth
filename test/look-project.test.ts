import { describe, expect, it } from "vitest";
import { DEFAULT_APPEARANCE } from "../src/sim/appearance";
import { CATALOGUE } from "../src/sim/look/catalogue";
import { lookFromV1 } from "../src/sim/look/migrate";
import { lookFor, outfitOf, wornLook } from "../src/sim/look/project";
import { DEFAULT_RENDER, RENDER_KEYS, type RenderLook } from "../src/sim/look/render";
import { SHAPE_KEYS } from "../src/sim/look/shape-keys";
import type { LookV2, Outfit } from "../src/sim/look/types";
import { FIXTURE, seq } from "./look-fixture";

function deepFreeze<T>(value: T): T {
  if (value && typeof value === "object") {
    for (const v of Object.values(value)) deepFreeze(v);
    Object.freeze(value);
  }
  return value;
}

const fresh = (): LookV2 => lookFromV1(DEFAULT_APPEARANCE, FIXTURE, seq(1));
const at = { occasion: "everyday" as const, outfit: "everyday-1" };

function withOutfit(look: LookV2, patch: Partial<Outfit>): LookV2 {
  const ev = { ...look.outfits.everyday[0], ...patch };
  return { ...look, outfits: { ...look.outfits, everyday: [ev] } };
}

describe("wornLook", () => {
  it("projects the default look to DEFAULT_RENDER", () => {
    expect(wornLook(fresh(), at, FIXTURE)).toEqual(DEFAULT_RENDER);
    expect(wornLook(lookFromV1(DEFAULT_APPEARANCE, CATALOGUE, seq(2)), at, CATALOGUE)).toEqual(DEFAULT_RENDER);
  });

  it("writes channel colours and variant wears", () => {
    const look = withOutfit(fresh(), {
      wear: { top: { id: "top.fixture-tee", c: { primary: "#abcdef" }, v: { print: "dots" } }, bottom: { id: "bottom.jeans" }, shoes: { id: "shoe.boots" } },
    });
    const r = wornLook(look, at, FIXTURE);
    expect(r.topStyle).toBe("tee");
    expect(r.top).toBe("#abcdef");
    expect(r.topAccent).toBe("#222222");   // channel default
    expect(r.print).toBe("dots");
    expect(r.topSleeve).toBe("std");
    expect(r.shoeStyle).toBe("boots");
  });

  it("lets a full piece beat separates", () => {
    const look = withOutfit(fresh(), {
      wear: { full: { id: "full.fixture-gown" }, top: { id: "top.hoodie" }, bottom: { id: "bottom.shorts" }, shoes: { id: "shoe.flats" } },
    });
    const r = wornLook(look, at, FIXTURE);
    expect(r.topStyle).toBe("dress");
    expect(r.bottomStyle).toBe("leggings");
    expect(r.top).toBe("#333333");
  });

  it("uses an outfit hair override, and the person's hair without one", () => {
    const look = fresh();
    expect(wornLook(withOutfit(look, { hair: { id: "hair.bob" } }), at, FIXTURE).hair).toBe("bob");
    expect(wornLook(withOutfit(look, { hair: undefined }), at, FIXTURE).hair).toBe(look.person.hair.id.replace("hair.", ""));
  });

  it("compacts long hair under a compacting hat", () => {
    const look = withOutfit(fresh(), { acc: { hat: { id: "hat.fixture-knit" } } });
    expect(look.person.hair.id).toBe("hair.long");
    const r = wornLook(look, at, FIXTURE);
    expect(r.hair).toBe("tie");
    expect(r.hat).toBe("knit");
    expect(r.hatColor).toBe("#444444");
  });

  it("shims earrings from the two ears", () => {
    const both = withOutfit(fresh(), { acc: { earL: { id: "ear.hoop" }, earR: { id: "ear.hoop.r" } } });
    expect(wornLook(both, at, FIXTURE).earrings).toBe("hoops");
    const studs = withOutfit(fresh(), { acc: { earL: { id: "ear.stud" }, earR: { id: "ear.stud.r" } } });
    expect(wornLook(studs, at, FIXTURE).earrings).toBe("studs");
    const one = withOutfit(fresh(), { acc: { earL: { id: "ear.stud" } } });
    expect(wornLook(one, at, FIXTURE).earrings).toBe("none");
    const odd = withOutfit(fresh(), { acc: { earL: { id: "ear.fixture-drop" }, earR: { id: "ear.stud.r" } } });
    const r = wornLook(odd, at, FIXTURE);
    expect(r.earrings).toBe("none");
    expect(r.earL).toBe("drop");
  });

  it("falls back on a bad wearing", () => {
    const look = fresh();
    const good = wornLook(look, at, FIXTURE);
    expect(wornLook(look, { occasion: "everyday", outfit: "nope" }, FIXTURE)).toEqual(good);
    expect(wornLook(look, { occasion: "bogus" as never, outfit: "x" }, FIXTURE)).toEqual(good);
    expect(outfitOf(look, { occasion: "sleep", outfit: "nope" }).id).toBe(look.outfits.sleep[0].id);
  });

  it("never lets a recipe write a shape key", () => {
    const look = withOutfit(fresh(), { acc: { belt: { id: "belt.fixture-wide" } } });
    const r = wornLook(look, at, FIXTURE);
    expect(r.belt).toBe("black");
    expect(r.weight).toBe(look.person.shape.weight);
  });

  it("is pure (frozen input) and every render key is present", () => {
    const look = deepFreeze(fresh());
    const r = wornLook(look, at, FIXTURE);
    expect(Object.keys(r).sort()).toEqual([...RENDER_KEYS].sort());
    for (const key of SHAPE_KEYS) expect(r[key as keyof RenderLook]).toBe(look.person.shape[key]);
    expect(lookFor(look.person, look.outfits.sleep[0], FIXTURE).shoeStyle).toBe("barefoot");
  });

  it("projects 1000 looks in well under 50 ms", () => {
    const look = fresh();
    wornLook(look, at, FIXTURE);
    const start = performance.now();
    for (let i = 0; i < 1000; i++) wornLook(look, at, FIXTURE);
    expect(performance.now() - start).toBeLessThan(50);
  });
});
