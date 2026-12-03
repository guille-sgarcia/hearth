/**
 * Item ids are permanent once shipped. When an item is renamed or removed, its old id maps here to
 * the id that replaces it, so saved looks keep working. Empty today: nothing has been retired.
 */
import type { ItemId } from "../types";

export const RENAMES: Readonly<Record<ItemId, ItemId>> = Object.freeze({});

/** The current id for a possibly retired one (follows chains, stops on loops). */
export function resolveId(id: ItemId): ItemId {
  let current = id;
  const seen = new Set<ItemId>();
  while (Object.prototype.hasOwnProperty.call(RENAMES, current) && !seen.has(current)) {
    seen.add(current);
    current = RENAMES[current];
  }
  return current;
}
