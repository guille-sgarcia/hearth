import { describe, expect, it } from "vitest";
import { CATALOGUE } from "../src/sim/look/catalogue";
import { facetCounts, filterItems, fold, type ItemQuery } from "../src/sim/look/filter";
import { itemLive } from "../src/sim/look/support";

const ids = (q: ItemQuery): string[] => filterItems(CATALOGUE, q).map((i) => i.id);

describe("filterItems", () => {
  it("returns only the slot's items, live only when asked", () => {
    const all = ids({ slot: "wristL", liveOnly: false });
    expect(all).toContain("wrist.bangle");
    expect(ids({ slot: "wristL", liveOnly: true })).toEqual(["wrist.none"]);
    for (const item of filterItems(CATALOGUE, { slot: "top", liveOnly: true })) {
      expect(item.slot).toBe("top");
      expect(itemLive(item)).toBe(true);
    }
  });

  it("keeps the none tile first, whatever the filters", () => {
    const list = ids({ slot: "neck", liveOnly: true, text: "zzz", moods: ["sporty"] });
    expect(list).toEqual(["neck.none"]);
    expect(ids({ slot: "earL", liveOnly: true })[0]).toBe("ear.none");
  });

  it("filters by occasion unless showing everything", () => {
    const sleep = ids({ slot: "shoes", occasion: "sleep", liveOnly: true });
    expect(sleep).toEqual(["shoe.bare"]);
    const every = ids({ slot: "shoes", occasion: "sleep", everything: true, liveOnly: true });
    expect(every.length).toBe(6);
    // Items for the occasion come first when showing everything.
    expect(every[0]).toBe("shoe.bare");
  });

  it("orders by closeness of formality, then label", () => {
    const formal = filterItems(CATALOGUE, { slot: "top", occasion: "formal", everything: true, liveOnly: true });
    const suiting = formal.filter((i) => i.occasions === "all" || i.occasions.includes("formal"));
    expect(formal.slice(0, suiting.length)).toEqual(suiting);
    for (let i = 1; i < suiting.length; i++) {
      const a = Math.abs(suiting[i - 1].formality - 2.5);
      const b = Math.abs(suiting[i].formality - 2.5);
      expect(a <= b).toBe(true);
    }
  });

  it("ORs within a group and ANDs across groups", () => {
    const short = ids({ slot: "hair", facets: ["short"], liveOnly: true });
    const curly = ids({ slot: "hair", facets: ["curly"], liveOnly: true });
    const either = ids({ slot: "hair", facets: ["short", "curly"], liveOnly: true });
    expect(new Set(either)).toEqual(new Set([...short, ...curly]));
    const shortMasc = ids({ slot: "hair", facets: ["short"], lean: "masc", liveOnly: true });
    expect(shortMasc.length).toBeGreaterThan(0);
    const longMasc = ids({ slot: "hair", facets: ["long"], lean: "masc", liveOnly: true });
    expect(longMasc).toEqual([]);
    const tiedLong = ids({ slot: "hair", facets: ["tied"], moods: ["sporty"], liveOnly: true });
    expect(tiedLong).toEqual(["hair.pony"]);
  });

  it("searches label, words and facets by word prefix, ignoring case and diacritics", () => {
    expect(ids({ slot: "top", text: "JUMP", liveOnly: true })).toEqual(["top.sweater"]);
    expect(ids({ slot: "top", text: "jümper", liveOnly: true })).toEqual(["top.sweater"]);
    expect(ids({ slot: "top", text: "hoodie", liveOnly: true })).toEqual(["top.hoodie"]);
    expect(ids({ slot: "hair", text: "hat safe", liveOnly: true }).length).toBeGreaterThan(3);
    // Prefix of a word, not a substring in the middle.
    expect(ids({ slot: "top", text: "umper", liveOnly: true })).toEqual([]);
    expect(fold("Crème Brûlée")).toBe("creme brulee");
  });

  it("filters by colour family of the item's colours", () => {
    const blue = ids({ slot: "bottom", family: "blue", liveOnly: true });
    expect(blue).toContain("bottom.jeans");
    expect(blue).not.toContain("bottom.shorts");
  });
});

describe("facetCounts", () => {
  it("counts each value as if it were its group's only choice", () => {
    const q: ItemQuery = { slot: "hair", liveOnly: true };
    const counts = facetCounts(CATALOGUE, q);
    expect(counts.total).toBe(10);
    expect(counts["facet:short"]).toBe(ids({ ...q, facets: ["short"] }).length);
    expect(counts["facet:hatSafe"]).toBe(6);
    expect(counts["lean:masc"]).toBe(ids({ ...q, lean: "masc" }).length);
    // Another group's choice narrows the counts; the group's own choice does not.
    const narrowed = facetCounts(CATALOGUE, { ...q, lean: "masc", facets: ["curly"] });
    expect(narrowed["facet:short"]).toBe(ids({ ...q, lean: "masc", facets: ["short"] }).length);
    expect(narrowed["facet:long"]).toBe(0);
    expect(narrowed.total).toBe(1);
  });

  it("has a count for every facet, mood, lean and family", () => {
    const counts = facetCounts(CATALOGUE, { slot: "top", occasion: "everyday", liveOnly: true });
    expect(Object.keys(counts).filter((k) => k.startsWith("facet:"))).toHaveLength(13);
    expect(Object.keys(counts).filter((k) => k.startsWith("mood:"))).toHaveLength(10);
    expect(Object.keys(counts).filter((k) => k.startsWith("lean:"))).toHaveLength(3);
    expect(Object.keys(counts).filter((k) => k.startsWith("family:"))).toHaveLength(12);
    expect(counts["mood:cosy"]).toBe(2);
  });
});
