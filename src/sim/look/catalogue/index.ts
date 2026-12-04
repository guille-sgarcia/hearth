/**
 * The item catalogue: assembled, frozen and indexed from one data module per family.
 * Items whose geometry the figure cannot draw yet carry `status: "planned"` (or write keys that
 * are not live); `support.ts` decides what the creator shows.
 */
import type { Catalogue, CatalogueItem, ItemId, Slot, Swatch, SwatchSetId } from "../types";
import { BOTTOMS } from "./bottoms";
import { DETAILS } from "./details";
import { FACE } from "./face";
import { FULL } from "./full";
import { HAIR } from "./hair";
import { HEADWEAR } from "./headwear";
import { JEWELLERY } from "./jewellery";
import { LEGWEAR } from "./legwear";
import { MAKEUP } from "./makeup";
import { PIERCINGS } from "./piercings";
import { SHOES } from "./shoes";
import { SWATCHES } from "./swatches";
import { TATTOOS } from "./tattoos";
import { TOPS } from "./tops";

function deepFreeze<T>(value: T): T {
  if (value && typeof value === "object" && !Object.isFrozen(value)) {
    Object.freeze(value);
    for (const v of Object.values(value as object)) deepFreeze(v);
  }
  return value;
}

/** Index a list of items into a Catalogue. None tiles sort first within their slot. */
export function makeCatalogue(items: readonly CatalogueItem[], sets: Readonly<Record<SwatchSetId, readonly Swatch[]>>): Catalogue {
  const byId = new Map<ItemId, CatalogueItem>();
  const bySlot = new Map<Slot, CatalogueItem[]>();
  for (const item of items) {
    if (byId.has(item.id)) throw new Error(`duplicate catalogue id ${item.id}`);
    byId.set(item.id, item);
    const list = bySlot.get(item.slot) ?? [];
    list.push(item);
    bySlot.set(item.slot, list);
  }
  for (const list of bySlot.values()) list.sort((a, b) => Number(Boolean(b.none)) - Number(Boolean(a.none)));
  const nones = new Map<Slot, CatalogueItem>();
  for (const [slot, list] of bySlot) {
    const n = list.find((item) => item.none);
    if (n) nones.set(slot, n);
  }
  return {
    items,
    byId,
    bySlot,
    sets,
    none: (slot) => nones.get(slot),
  };
}

/** Every item, family by family. */
export const ALL_ITEMS: readonly CatalogueItem[] = deepFreeze([
  ...TOPS, ...BOTTOMS, ...FULL, ...SHOES, ...LEGWEAR, ...HAIR, ...FACE, ...MAKEUP, ...DETAILS, ...TATTOOS,
  ...JEWELLERY, ...PIERCINGS, ...HEADWEAR,
]);

export const CATALOGUE: Catalogue = makeCatalogue(ALL_ITEMS, SWATCHES);

/** The hex colours a channel offers (a named swatch set or an inline list). */
export function channelSwatches(cat: Catalogue, swatches: SwatchSetId | readonly string[]): readonly string[] {
  return typeof swatches === "string" ? cat.sets[swatches].map((s) => s.hex) : swatches;
}
