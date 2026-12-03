/**
 * Item search and filters for the creator drawers.
 *
 * Groups combine with AND; values inside a group (moods, facets) combine with OR. Text matches the
 * label, the extra words and the facets, ignoring case and diacritics; every typed word must be
 * the start of some word of the item. The "none" tile is always kept and always first.
 *
 * `facetCounts` returns, for each value of each group, how many items would show if that value
 * were the group's only choice (the other groups as queried). Keys are prefixed by group:
 * "facet:<Facet>", "mood:<Mood>", "lean:<Lean>", "family:<ColourFamily>", plus "total".
 */
import { familyOf } from "./colour";
import { OCCASION_TEMPLATE } from "./defaults";
import { itemLive } from "./support";
import type { Catalogue, CatalogueItem, ColourFamily, Facet, Lean, Mood, Occasion, Slot } from "./types";
import { MOODS } from "./types";

export type ItemQuery = {
  slot: Slot; occasion?: Occasion; everything?: boolean;   // everything ignores occasion
  lean?: Lean; moods?: readonly Mood[]; facets?: readonly Facet[];   // OR within a group, AND across groups
  family?: ColourFamily; text?: string;                    // label + words + facets; case/diacritic-insensitive, word prefix
  liveOnly: boolean;
};

export const FACETS: readonly Facet[] = ["short", "medium", "long", "straight", "wavy", "curly", "coily", "tied", "hatSafe", "plain", "pattern", "warm", "cool"];
export const LEANS: readonly Lean[] = ["fem", "masc", "any"];
export const FAMILIES: readonly ColourFamily[] = ["red", "orange", "yellow", "green", "teal", "blue", "purple", "pink", "brown", "neutral", "dark", "light"];

/** Lower case, no diacritics, words split on anything that is not a letter or digit. */
export function fold(text: string): string {
  return text.normalize("NFD").replace(/[̀-ͯ]/g, "").toLowerCase();
}

function words(text: string): string[] {
  return fold(text).split(/[^a-z0-9]+/).filter(Boolean);
}

function itemWords(item: CatalogueItem): string[] {
  const facetWords = (item.facets ?? []).flatMap((f) => (f === "hatSafe" ? ["hat", "safe", "hatsafe"] : [f]));
  return [...words(item.label), ...(item.words ?? []).flatMap(words), ...facetWords];
}

function textMatch(item: CatalogueItem, text: string | undefined): boolean {
  const want = words(text ?? "");
  if (!want.length) return true;
  const have = itemWords(item);
  return want.every((w) => have.some((h) => h.startsWith(w)));
}

function familyMatch(item: CatalogueItem, family: ColourFamily | undefined): boolean {
  if (!family) return true;
  return item.channels.some((c) => c.id !== "metal" && familyOf(c.default) === family);
}

function occasionMatch(item: CatalogueItem, q: ItemQuery): boolean {
  if (q.everything || !q.occasion) return true;
  return item.occasions === "all" || item.occasions.includes(q.occasion);
}

function leanMatch(item: CatalogueItem, lean: Lean | undefined): boolean {
  return !lean || lean === "any" || item.lean === "any" || item.lean === lean;
}

type Group = "lean" | "moods" | "facets" | "family" | "text";

/** Every test except the groups named in `skip`. None tiles always pass (they are filtered by slot and liveness only). */
function matches(item: CatalogueItem, q: ItemQuery, skip: ReadonlySet<Group> = new Set()): boolean {
  if (item.slot !== q.slot) return false;
  if (q.liveOnly && !itemLive(item)) return false;
  if (item.none) return true;
  if (!occasionMatch(item, q)) return false;
  if (!skip.has("lean") && !leanMatch(item, q.lean)) return false;
  if (!skip.has("moods") && q.moods?.length && !q.moods.some((m) => item.moods.includes(m))) return false;
  if (!skip.has("facets") && q.facets?.length && !q.facets.some((f) => item.facets?.includes(f))) return false;
  if (!skip.has("family") && !familyMatch(item, q.family)) return false;
  if (!skip.has("text") && !textMatch(item, q.text)) return false;
  return true;
}

function centre(occasion: Occasion | undefined): number | null {
  if (!occasion) return null;
  const [lo, hi] = OCCASION_TEMPLATE[occasion].formality;
  return (lo + hi) / 2;
}

/** None first; then items for the current occasion (when showing everything); then closeness of formality; then label. */
export function filterItems(cat: Catalogue, q: ItemQuery): CatalogueItem[] {
  const list = (cat.bySlot.get(q.slot) ?? []).filter((item) => matches(item, q));
  const mid = centre(q.occasion);
  const suits = (i: CatalogueItem): number => (!q.occasion || i.occasions === "all" || i.occasions.includes(q.occasion) ? 0 : 1);
  return list.slice().sort((a, b) => {
    if (Boolean(a.none) !== Boolean(b.none)) return a.none ? -1 : 1;
    const s = suits(a) - suits(b);
    if (s) return s;
    if (mid !== null) {
      const d = Math.abs(a.formality - mid) - Math.abs(b.formality - mid);
      if (d) return d;
    }
    return a.label.localeCompare(b.label);
  });
}

export function facetCounts(cat: Catalogue, q: ItemQuery): Record<string, number> {
  const items = (cat.bySlot.get(q.slot) ?? []).filter((i) => !i.none);
  const out: Record<string, number> = {};
  const count = (skip: Group, test: (i: CatalogueItem) => boolean): number => {
    const s = new Set<Group>([skip]);
    return items.filter((i) => matches(i, q, s) && test(i)).length;
  };
  for (const f of FACETS) out[`facet:${f}`] = count("facets", (i) => Boolean(i.facets?.includes(f)));
  for (const m of MOODS) out[`mood:${m}`] = count("moods", (i) => i.moods.includes(m));
  for (const l of LEANS) out[`lean:${l}`] = count("lean", (i) => leanMatch(i, l));
  for (const fam of FAMILIES) out[`family:${fam}`] = count("family", (i) => familyMatch(i, fam));
  out.total = items.filter((i) => matches(i, q)).length;
  return out;
}
