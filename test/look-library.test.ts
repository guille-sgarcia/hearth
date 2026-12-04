import { describe, expect, it } from "vitest";
import { CATALOGUE } from "../src/sim/look/catalogue";
import { newLook } from "../src/sim/look/defaults";
import {
  exportLook, importLook, loadLibrary, removeFromLibrary, saveToLibrary, storageStore, styledFrom, type LibraryStore,
} from "../src/sim/look/library";
import { STYLED_LOOKS } from "../src/sim/look/presets/styled";
import { streamFrom } from "../src/sim/look/rand";
import { LIBRARY_KEY, type SavedLook } from "../src/sim/look/types";

function memoryStore(initial: string | null = null): LibraryStore & { text: string | null; writes: number } {
  const s = {
    text: initial,
    writes: 0,
    read: () => s.text,
    write: (t: string) => {
      s.text = t;
      s.writes++;
    },
  };
  return s;
}

const NOW = new Date("2026-12-03T10:00:00Z");
const look = newLook("feminine", CATALOGUE, streamFrom(1).next);

describe("library", () => {
  it("saves, loads and removes people, outfits and styles", () => {
    const store = memoryStore();
    expect(loadLibrary(store, CATALOGUE)).toEqual([]);
    const p = saveToLibrary(store, { kind: "person", name: "Ada", look, displayName: "Ada Marsh" }, NOW);
    const o = saveToLibrary(store, { kind: "outfit", name: "Night", occasion: "party", outfit: { wear: look.outfits.party[0].wear, acc: {} } }, NOW);
    const s = saveToLibrary(store, { kind: "styled", name: "Mine", styled: STYLED_LOOKS[0] }, NOW);
    expect(new Set([p.id, o.id, s.id]).size).toBe(3);
    expect(p.savedAt).toBe(NOW.toISOString());
    const loaded = loadLibrary(store, CATALOGUE);
    expect(loaded.map((e) => e.kind)).toEqual(["person", "outfit", "styled"]);
    expect(loaded[0]).toEqual(p);
    expect((loaded[0] as Extract<SavedLook, { kind: "person" }>).look).toEqual(look);
    removeFromLibrary(store, o.id);
    expect(loadLibrary(store, CATALOGUE).map((e) => e.id)).toEqual([p.id, s.id]);
    removeFromLibrary(store, "missing");
    expect(loadLibrary(store, CATALOGUE)).toHaveLength(2);
  });

  it("saved entries are copies, not aliases", () => {
    const store = memoryStore();
    const mine = JSON.parse(JSON.stringify(look));
    saveToLibrary(store, { kind: "person", name: "Copy", look: mine }, NOW);
    mine.person.hair.id = "hair.bob";
    const loaded = loadLibrary(store, CATALOGUE)[0] as Extract<SavedLook, { kind: "person" }>;
    expect(loaded.look.person.hair.id).toBe(look.person.hair.id);
  });

  it("reads a corrupt store as empty and drops broken entries", () => {
    expect(loadLibrary(memoryStore("{not json"), CATALOGUE)).toEqual([]);
    expect(loadLibrary(memoryStore("42"), CATALOGUE)).toEqual([]);
    expect(loadLibrary(memoryStore(JSON.stringify({ v: 1, looks: "x" })), CATALOGUE)).toEqual([]);
    const good = { kind: "outfit", id: "a", name: "A", savedAt: NOW.toISOString(), occasion: "everyday", outfit: { wear: look.outfits.everyday[0].wear, acc: {} } };
    const broken = [
      null, 3, "x", { kind: "person", id: "b", name: "B", savedAt: "t", look: { v: 2 } },
      { kind: "outfit", id: "c", name: "C", savedAt: "t", occasion: "nowhere", outfit: good.outfit },
      { kind: "outfit", id: "d", name: "D", savedAt: "t", occasion: "everyday", outfit: { wear: { top: { id: "top.nope" } }, acc: {} } },
      { kind: "outfit", id: "e", name: "E", savedAt: "t", occasion: "everyday", outfit: { wear: { shoes: { id: "shoe.boots" } }, acc: {} } },
      { kind: "styled", id: "f", name: "F", savedAt: "t", styled: { id: "x" } },
      { kind: "elsewhere", id: "g", name: "G", savedAt: "t" },
      { ...good }, // duplicate id
    ];
    const loaded = loadLibrary(memoryStore(JSON.stringify({ v: 1, looks: [good, ...broken] })), CATALOGUE);
    expect(loaded.map((e) => e.id)).toEqual(["a"]);
  });

  it("survives a store that throws", () => {
    const throwing: LibraryStore = {
      read: () => { throw new Error("denied"); },
      write: () => { throw new Error("full"); },
    };
    expect(loadLibrary(throwing, CATALOGUE)).toEqual([]);
    expect(() => saveToLibrary(throwing, { kind: "styled", name: "x", styled: STYLED_LOOKS[1] }, NOW)).toThrow("full");
    expect(() => removeFromLibrary(throwing, "x")).not.toThrow();
  });

  it("wraps Web Storage under the library key", () => {
    const map = new Map<string, string>();
    const fake = {
      getItem: (k: string) => map.get(k) ?? null,
      setItem: (k: string, v: string) => void map.set(k, v),
    } as unknown as Storage;
    const store = storageStore(fake);
    saveToLibrary(store, { kind: "styled", name: "x", styled: STYLED_LOOKS[2] }, NOW);
    expect(map.has(LIBRARY_KEY)).toBe(true);
    expect(loadLibrary(storageStore(null), CATALOGUE)).toEqual([]);
    expect(() => storageStore(null).write("x")).toThrow();
  });

  it("exports and imports as text, round trip", () => {
    const store = memoryStore();
    const entries = [
      saveToLibrary(store, { kind: "person", name: "Zoë Ångström", look }, NOW),
      saveToLibrary(store, { kind: "outfit", name: "Run", occasion: "active", outfit: { wear: look.outfits.active[0].wear, acc: {} } }, NOW),
      saveToLibrary(store, { kind: "styled", name: "Fair", styled: STYLED_LOOKS[7] }, NOW),
    ];
    for (const e of entries) {
      const text = exportLook(e);
      expect(text.startsWith("hearth-look:")).toBe(true);
      expect(text).toMatch(/^hearth-look:[A-Za-z0-9_-]+$/);
      expect(importLook(text, CATALOGUE)).toEqual(e);
      expect(importLook(`  ${text}\n`, CATALOGUE)).toEqual(e);
    }
    expect(importLook("hello", CATALOGUE)).toHaveProperty("error");
    expect(importLook("hearth-look:!!!!", CATALOGUE)).toHaveProperty("error");
    expect(importLook("hearth-look:" + btoa("{}"), CATALOGUE)).toHaveProperty("error");
  });

  it("makes a style from what the person wears", () => {
    const l = JSON.parse(JSON.stringify(look));
    l.outfits.party[0].hair = { id: "hair.bob" };
    l.outfits.party[0].makeup = { blush: null, lips: { id: "makeup.lips", amount: 0.9, c: { primary: "#a8323a" } } };
    const s = styledFrom(l, { occasion: "party", outfit: l.outfits.party[0].id });
    expect(s.hair).toEqual({ id: "hair.bob" });
    expect(s.makeup?.blush).toBeUndefined();
    expect(s.makeup?.lips?.amount).toBe(0.9);
    expect(s.makeup?.liner).toEqual(l.person.makeup.liner);
    expect(Object.keys(s.outfits)).toEqual(["party"]);
    expect(s.outfits.party).toEqual({ wear: l.outfits.party[0].wear, acc: l.outfits.party[0].acc });
    expect(Object.prototype.hasOwnProperty.call(s, "shape")).toBe(false);
    // Saved as a style, it loads back.
    const store = memoryStore();
    saveToLibrary(store, { kind: "styled", name: "Mine", styled: s }, NOW);
    expect(loadLibrary(store, CATALOGUE)).toHaveLength(1);
  });
});
