/**
 * Small builders the catalogue data files share, so rows stay short and consistent.
 * Nothing here knows about a particular family.
 */
import type { RenderKey, RenderLook } from "../render";
import type {
  Channel, ChannelId, CatalogueItem, Hex, IconSpec, Lean, Mood, Occasion, Slot, Status, SwatchSetId, VariantAxis,
  VariantOption,
} from "../types";

export type ItemRow = Omit<CatalogueItem, "status" | "occasions" | "moods" | "lean" | "formality" | "channels" | "wear"> & {
  status?: Status;
  occasions?: CatalogueItem["occasions"];
  moods?: readonly Mood[];
  lean?: Lean;
  formality?: CatalogueItem["formality"];
  channels?: readonly Channel[];
  wear?: Partial<RenderLook>;
};

/** Fill the common defaults of a row: live, every occasion, no mood, any lean, formality 1. */
export function item(row: ItemRow): CatalogueItem {
  return {
    status: "live",
    occasions: "all",
    moods: [],
    lean: "any",
    formality: 1,
    channels: [],
    wear: {},
    ...row,
  };
}

/** A planned item (hidden until the figure can draw it). */
export function planned(row: ItemRow): CatalogueItem {
  return item({ ...row, status: "planned" });
}

export function channel(id: ChannelId, key: RenderKey, label: string, swatches: SwatchSetId | readonly Hex[], def: Hex): Channel {
  return { id, key, label, swatches, default: def };
}

export function axis(id: string, label: string, def: string, options: readonly VariantOption[]): VariantAxis {
  return { id, label, default: def, options };
}

export function option(id: string, label: string, wear: Partial<RenderLook>, status?: Status): VariantOption {
  return status ? { id, label, status, wear } : { id, label, wear };
}

/** The "none" tile of an optional slot. */
export function none(id: string, slot: Slot, label: string, icon: IconSpec = { kind: "glyph", glyph: "none" }): CatalogueItem {
  return item({ id, slot, label, none: true, weight: 0, formality: 1, icon, words: ["none", "off", "bare"] });
}

export const EVERY: readonly Occasion[] = ["everyday", "formal", "active", "sleep", "party", "swim"];

// ── sides ───────────────────────────────────────────────────────────────────

/** Left slot → right slot. */
export const RIGHT_SLOT: Partial<Record<Slot, Slot>> = {
  earL: "earR", earUpL: "earUpR", noseL: "noseR", browL: "browR", wristL: "wristR", ringL: "ringR",
};

/** Left render key → right render key (keys without an entry are shared by both sides). */
export const RIGHT_KEY: Partial<Record<RenderKey, RenderKey>> = {
  earL: "earR", earLColor: "earRColor", earUpL: "earUpR", noseL: "noseR", browPierceL: "browPierceR",
  wristL: "wristR", wristLColor: "wristRColor", ringL: "ringR",
};

function mirrorWear(wear: Partial<RenderLook>): Partial<RenderLook> {
  const out: Record<string, unknown> = {};
  for (const [key, value] of Object.entries(wear)) out[RIGHT_KEY[key as RenderKey] ?? key] = value;
  return out as Partial<RenderLook>;
}

/**
 * Authors write sided items once, for the left slot. This emits the right-hand copy:
 * "pierce.nose-stud" (slot noseL) → "pierce.nose-stud.r" (slot noseR, keys mirrored).
 */
export function mirrored(left: CatalogueItem): CatalogueItem {
  const slot = RIGHT_SLOT[left.slot];
  if (!slot) throw new Error(`no right side for slot ${left.slot}`);
  const out: CatalogueItem = {
    ...left,
    id: `${left.id}.r`,
    slot,
    wear: mirrorWear(left.wear),
    channels: left.channels.map((c) => ({ ...c, key: RIGHT_KEY[c.key] ?? c.key })),
  };
  if (left.variants) {
    out.variants = left.variants.map((a) => ({ ...a, options: a.options.map((o) => ({ ...o, wear: mirrorWear(o.wear) })) }));
  }
  // The v1 index points at the left item only (the v1 projection reads both ears from the pair).
  delete out.v1;
  return out;
}

/** Both sides of every sided item. */
export function bothSides(lefts: readonly CatalogueItem[]): CatalogueItem[] {
  return lefts.flatMap((l) => [l, mirrored(l)]);
}
