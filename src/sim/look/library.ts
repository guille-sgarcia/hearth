/**
 * The player's saved looks (people, outfits, styles), kept as one JSON text under LIBRARY_KEY.
 * Storage is injected (`LibraryStore`), so tests run in node and the browser passes localStorage
 * through `storageStore`. Reading never throws: broken entries are dropped, a broken store reads
 * as empty.
 *
 * People are checked with WP1's `validateLook` (which repairs); while that is not available the
 * library falls back to its own structural check, which keeps sound entries and drops the rest.
 */
import { validateLook } from "./validate";
import type { Catalogue, GarmentSlot, LookV2, Occasion, Outfit, PersonLook, Pick, SavedLook, Slot, StyledLook, Wearing } from "./types";
import { GARMENT_SLOTS, LIBRARY_KEY, OCCASIONS, ACCESSORY_SLOTS, isColor } from "./types";
import { SHAPE_KEYS } from "./shape-keys";
import { outfitOf } from "./project";

export type LibraryStore = { read(): string | null; write(text: string): void };

/**
 * What a caller passes to save: a SavedLook without its id and time. Distributive over the kinds
 * (a plain `Omit<SavedLook, ...>` on the union would keep only the fields all kinds share).
 */
export type NewSavedLook = SavedLook extends infer T ? (T extends SavedLook ? Omit<T, "id" | "savedAt"> : never) : never;

/** A LibraryStore over a Web Storage (localStorage); null storage reads empty and refuses writes. */
export function storageStore(storage: Storage | null, key: string = LIBRARY_KEY): LibraryStore {
  return {
    read: () => (storage ? storage.getItem(key) : null),
    write: (text) => {
      if (!storage) throw new Error("No storage is available in this browser.");
      storage.setItem(key, text);
    },
  };
}

const PREFIX = "hearth-look:";
const KINDS = ["person", "outfit", "styled"] as const;

const isObj = (v: unknown): v is Record<string, unknown> => Boolean(v) && typeof v === "object" && !Array.isArray(v);
const isStr = (v: unknown): v is string => typeof v === "string";

// ── structural checks ───────────────────────────────────────────────────────

function pickOk(raw: unknown, slot: Slot, cat: Catalogue): raw is Pick {
  if (!isObj(raw) || !isStr(raw.id)) return false;
  const item = cat.byId.get(raw.id);
  if (!item || item.slot !== slot) return false;
  if (raw.c !== undefined && (!isObj(raw.c) || !Object.values(raw.c).every(isColor))) return false;
  if (raw.v !== undefined && (!isObj(raw.v) || !Object.values(raw.v).every(isStr))) return false;
  return true;
}

function outfitOk(raw: unknown, cat: Catalogue): raw is Omit<Outfit, "id"> {
  if (!isObj(raw) || !isObj(raw.wear) || !isObj(raw.acc)) return false;
  for (const [slot, pick] of Object.entries(raw.wear)) {
    if (!(GARMENT_SLOTS as readonly string[]).includes(slot) || !pickOk(pick, slot as GarmentSlot, cat)) return false;
  }
  for (const [slot, pick] of Object.entries(raw.acc)) {
    if (!(ACCESSORY_SLOTS as readonly string[]).includes(slot) || !pickOk(pick, slot as Slot, cat)) return false;
  }
  const wear = raw.wear as Outfit["wear"];
  const dressed = wear.full ? !wear.top && !wear.bottom : Boolean(wear.top && wear.bottom);
  if (!dressed || !wear.shoes) return false;
  if (raw.hair !== undefined && !pickOk(raw.hair, "hair", cat)) return false;
  if (raw.name !== undefined && !isStr(raw.name)) return false;
  return true;
}

/** A light structural check of a whole look (the fallback while validateLook is unavailable). */
export function lookLooksSound(raw: unknown, cat: Catalogue): raw is LookV2 {
  if (!isObj(raw) || raw.v !== 2 || !isObj(raw.person) || !isObj(raw.outfits)) return false;
  const p = raw.person as Record<string, unknown>;
  if (p.frame !== "feminine" && p.frame !== "masculine") return false;
  if (!isObj(p.shape) || !SHAPE_KEYS.every((k) => typeof (p.shape as Record<string, unknown>)[k] === "number")) return false;
  if (!isObj(p.skin) || !isColor(p.skin.tone) || !isObj(p.eyes) || !isColor(p.eyes.iris)) return false;
  if (!pickOk(p.hair, "hair", cat) || !isObj(p.hairColor) || !isColor(p.hairColor.base)) return false;
  if (!pickOk(p.brows, "brows", cat)) return false;
  for (const o of OCCASIONS) {
    const list = (raw.outfits as Record<string, unknown>)[o];
    if (!Array.isArray(list) || !list.length || !list.every((x) => outfitOk(x, cat) && isStr((x as Outfit).id))) return false;
  }
  return true;
}

function styledOk(raw: unknown, cat: Catalogue): raw is StyledLook {
  if (!isObj(raw) || !isStr(raw.id) || !isStr(raw.label) || !Array.isArray(raw.moods) || !isObj(raw.outfits)) return false;
  if (raw.hair !== undefined && !pickOk(raw.hair, "hair", cat)) return false;
  for (const [occ, o] of Object.entries(raw.outfits)) {
    if (!(OCCASIONS as readonly string[]).includes(occ) || !outfitOk(o, cat)) return false;
  }
  return true;
}

function checkPerson(raw: unknown, cat: Catalogue): LookV2 | null {
  try {
    // The validator repairs small damage; an entry without a person or outfits at all is junk, not a look.
    if (!isObj(raw) || raw.v !== 2 || !isObj(raw.person) || !isObj(raw.outfits)) return null;
    const { value, issues } = validateLook(raw, cat);
    // Junk only when the look itself, its person or its outfits are not there: a bad frame or rotate
    // flag is repaired by the validator, and dropping the saved person for it lost them silently.
    const fatal = (i: { path: string; code: string }) =>
      i.code === "bad-version" || (i.code === "not-object" && (i.path === "" || i.path === "person" || i.path === "outfits"));
    return issues.some(fatal) ? null : value;
  } catch {
    // validateLook not available yet (WP1 stub): keep only looks that are already sound.
    return lookLooksSound(raw, cat) ? (JSON.parse(JSON.stringify(raw)) as LookV2) : null;
  }
}

/** One entry, checked and deep-copied; null when it cannot be used. */
export function checkEntry(raw: unknown, cat: Catalogue): SavedLook | null {
  if (!isObj(raw) || !isStr(raw.id) || !isStr(raw.name) || !isStr(raw.savedAt)) return null;
  if (!(KINDS as readonly unknown[]).includes(raw.kind)) return null;
  const head = { id: raw.id, name: raw.name, savedAt: raw.savedAt };
  if (raw.kind === "person") {
    const look = checkPerson(raw.look, cat);
    if (!look) return null;
    return { kind: "person", ...head, look, ...(isStr(raw.displayName) ? { displayName: raw.displayName } : {}) };
  }
  if (raw.kind === "outfit") {
    if (!(OCCASIONS as readonly unknown[]).includes(raw.occasion) || !outfitOk(raw.outfit, cat)) return null;
    return { kind: "outfit", ...head, occasion: raw.occasion as Occasion, outfit: JSON.parse(JSON.stringify(raw.outfit)) };
  }
  if (!styledOk(raw.styled, cat)) return null;
  return { kind: "styled", ...head, styled: JSON.parse(JSON.stringify(raw.styled)) };
}

// ── store ───────────────────────────────────────────────────────────────────

function readRaw(store: LibraryStore): unknown[] {
  try {
    const text = store.read();
    if (!text) return [];
    const parsed: unknown = JSON.parse(text);
    if (Array.isArray(parsed)) return parsed;
    if (isObj(parsed) && Array.isArray(parsed.looks)) return parsed.looks;
    return [];
  } catch {
    return [];
  }
}

function writeAll(store: LibraryStore, looks: readonly unknown[]): void {
  store.write(JSON.stringify({ v: 1, looks }));
}

/** Validates; drops broken entries; never throws. */
export function loadLibrary(store: LibraryStore, cat: Catalogue): SavedLook[] {
  const out: SavedLook[] = [];
  const seen = new Set<string>();
  for (const raw of readRaw(store)) {
    const entry = checkEntry(raw, cat);
    if (entry && !seen.has(entry.id)) {
      seen.add(entry.id);
      out.push(entry);
    }
  }
  return out;
}

/** Adds an entry and writes the library. Throws if the store cannot be written (the caller tells the player). */
export function saveToLibrary(store: LibraryStore, e: NewSavedLook, now: Date): SavedLook {
  const existing = readRaw(store);
  const ids = new Set(existing.filter(isObj).map((x) => x.id));
  const base = `${e.kind}-${now.getTime().toString(36)}`;
  let id = base;
  for (let n = 2; ids.has(id); n++) id = `${base}-${n}`;
  const entry = JSON.parse(JSON.stringify({ ...e, id, savedAt: now.toISOString() })) as SavedLook;
  writeAll(store, [...existing, entry]);
  return entry;
}

export function removeFromLibrary(store: LibraryStore, id: string): void {
  const existing = readRaw(store);
  const kept = existing.filter((x) => !(isObj(x) && x.id === id));
  if (kept.length !== existing.length) writeAll(store, kept);
}

// ── text export ─────────────────────────────────────────────────────────────

function toBase64Url(text: string): string {
  const bytes = new TextEncoder().encode(text);
  let bin = "";
  for (const b of bytes) bin += String.fromCharCode(b);
  return btoa(bin).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
}

function fromBase64Url(text: string): string {
  const b64 = text.replace(/-/g, "+").replace(/_/g, "/");
  const bin = atob(b64 + "=".repeat((4 - (b64.length % 4)) % 4));
  const bytes = Uint8Array.from(bin, (c) => c.charCodeAt(0));
  return new TextDecoder("utf-8", { fatal: true }).decode(bytes);
}

/** "hearth-look:" + base64url(JSON). */
export function exportLook(e: SavedLook): string {
  return PREFIX + toBase64Url(JSON.stringify(e));
}

export function importLook(text: string, cat: Catalogue): SavedLook | { error: string } {
  const trimmed = (text ?? "").trim();
  if (!trimmed.startsWith(PREFIX)) return { error: "That text is not a saved look." };
  let raw: unknown;
  try {
    raw = JSON.parse(fromBase64Url(trimmed.slice(PREFIX.length)));
  } catch {
    return { error: "That saved look is damaged and cannot be read." };
  }
  const entry = checkEntry(raw, cat);
  return entry ?? { error: "That saved look uses pieces this game does not have." };
}

/** The style of what the person wears now: hair, colour, facial hair, makeup and that outfit. */
export function styledFrom(look: LookV2, at: Wearing): StyledLook {
  const p: PersonLook = look.person;
  const outfit = outfitOf(look, at);
  const occasion = (OCCASIONS as readonly string[]).includes(at.occasion) ? at.occasion : "everyday";
  const makeup: PersonLook["makeup"] = { ...p.makeup };
  for (const [layer, value] of Object.entries(outfit.makeup ?? {})) {
    if (value === null) delete makeup[layer as keyof PersonLook["makeup"]];
    else if (value) makeup[layer as keyof PersonLook["makeup"]] = value;
  }
  const { id: _id, hair: _hair, makeup: _makeup, ...rest } = outfit;
  const styled: StyledLook = {
    id: `mine.${occasion}`,
    label: outfit.name ?? "My style",
    frames: [p.frame],
    moods: [],
    hair: outfit.hair ?? p.hair,
    hairColor: p.hairColor,
    facialHair: p.facialHair,
    makeup,
    outfits: { [occasion]: rest },
  };
  return JSON.parse(JSON.stringify(styled)) as StyledLook;
}
