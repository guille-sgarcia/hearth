/**
 * Skin details, one stacking layer per slot. Freckles are today's freckles (amount → `freckles`);
 * the rest are planned and draw through the encoded `marks` key (encode.ts).
 */
import type { CatalogueItem, DetailSlot } from "../types";
import { item, none, planned } from "./types-helpers";

const NONE_LABEL: Record<DetailSlot, string> = {
  freckles: "No freckles", moles: "No moles", beautyMark: "No beauty mark", birthmark: "No birthmark",
  lines: "No lines", underEye: "No under-eye shadow", scar: "No scar",
};
const KEBAB: Record<DetailSlot, string> = {
  freckles: "freckles", moles: "moles", beautyMark: "beauty-mark", birthmark: "birthmark", lines: "lines", underEye: "under-eye", scar: "scar",
};

export const DETAILS: readonly CatalogueItem[] = [
  ...(Object.keys(NONE_LABEL) as DetailSlot[]).map((slot) => none(`detail.none-${KEBAB[slot]}`, slot, NONE_LABEL[slot])),
  item({ id: "detail.freckles", slot: "freckles", label: "Sun freckles", words: ["spots"], icon: { kind: "glyph", glyph: "freckles" } }),
  planned({ id: "detail.moles", slot: "moles", label: "Scattered moles", words: ["spots"], icon: { kind: "glyph", glyph: "moles" } }),
  planned({ id: "detail.beauty-mark", slot: "beautyMark", label: "Cheek mark", words: ["mole", "spot"], icon: { kind: "glyph", glyph: "beauty-mark" } }),
  planned({ id: "detail.birthmark", slot: "birthmark", label: "Birthmark", words: ["patch"], icon: { kind: "glyph", glyph: "birthmark" } }),
  planned({ id: "detail.lines", slot: "lines", label: "Laugh lines", words: ["wrinkles", "age"], icon: { kind: "glyph", glyph: "lines" } }),
  planned({ id: "detail.under-eye", slot: "underEye", label: "Tired eyes", words: ["shadows", "bags"], icon: { kind: "glyph", glyph: "under-eye" } }),
  planned({ id: "detail.scar-cheek", slot: "scar", label: "Cheek scar", words: ["mark"], icon: { kind: "glyph", glyph: "scar-cheek" } }),
  planned({ id: "detail.scar-brow", slot: "scar", label: "Brow nick", words: ["mark"], icon: { kind: "glyph", glyph: "scar-brow" } }),
];
