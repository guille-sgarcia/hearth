/**
 * Canonical text encodings of tattoos and skin details for the flat render keys `tattoos` and
 * `marks`. Canonical means: slot/zone order is fixed and numbers are rounded, so two equal looks
 * always encode to the same string whatever order their entries were inserted in (the figure keys
 * its caches on these strings).
 *
 * tattoos: "zone=design,ink,amount,scale,turn,mirror;..."  (design = item id, mirror 0|1)
 * marks:   "slot=style,colour,amount;..."                   (style = item id, colour "" if none)
 * Freckles are not in `marks`: they keep their own v1 key.
 */
import type { Catalogue, CatalogueItem, ChannelId, DetailSlot, Hex, PersonLook, Pick, TattooZone } from "./types";
import { DETAIL_SLOTS, TATTOO_ZONES, isColor } from "./types";

export type DecodedTattoo = { zone: TattooZone; design: string; ink: Hex; amount: number; scale: number; turn: number; mirror: boolean };
export type DecodedMark = { slot: DetailSlot; style: string; colour: Hex; amount: number };

const ZONES: ReadonlySet<string> = new Set(TATTOO_ZONES);
const MARK_SLOTS: ReadonlySet<string> = new Set(DETAIL_SLOTS.filter((s) => s !== "freckles"));

function num(value: number, lo: number, hi: number): string {
  const v = Number.isFinite(value) ? Math.min(hi, Math.max(lo, value)) : lo;
  return String(Math.round(v * 1000) / 1000);
}

function colourOf(pick: Pick, ch: ChannelId, item: CatalogueItem | undefined): Hex {
  const own = pick.c?.[ch];
  if (isColor(own)) return own.toLowerCase();
  const def = item?.channels.find((c) => c.id === ch)?.default;
  return isColor(def) ? def.toLowerCase() : "";
}

/** Canonical, zone order. */
export function encodeTattoos(t: PersonLook["tattoos"], cat: Catalogue): string {
  const parts: string[] = [];
  for (const zone of TATTOO_ZONES) {
    const tat = t[zone];
    if (!tat) continue;
    const ink = colourOf(tat, "ink", cat.byId.get(tat.id));
    parts.push(`${zone}=${tat.id},${ink},${num(tat.amount, 0, 1)},${num(tat.scale, 0.5, 1.5)},${num(tat.turn, -1, 1)},${tat.mirror ? 1 : 0}`);
  }
  return parts.join(";");
}

export function decodeTattoos(s: string): DecodedTattoo[] {
  if (!s) return [];
  const out: DecodedTattoo[] = [];
  for (const part of s.split(";")) {
    const [zone, rest] = part.split("=");
    if (!ZONES.has(zone) || rest === undefined) continue;
    const [design, ink, amount, scale, turn, mirror] = rest.split(",");
    out.push({
      zone: zone as TattooZone, design, ink: ink ?? "",
      amount: Number(amount), scale: Number(scale), turn: Number(turn), mirror: mirror === "1",
    });
  }
  return out;
}

export function encodeMarks(d: PersonLook["details"], cat: Catalogue): string {
  const parts: string[] = [];
  for (const slot of DETAIL_SLOTS) {
    if (!MARK_SLOTS.has(slot)) continue;
    const layer = d[slot];
    if (!layer) continue;
    const colour = colourOf(layer, "primary", cat.byId.get(layer.id));
    parts.push(`${slot}=${layer.id},${colour},${num(layer.amount, 0, 1)}`);
  }
  return parts.join(";");
}

export function decodeMarks(s: string): DecodedMark[] {
  if (!s) return [];
  const out: DecodedMark[] = [];
  for (const part of s.split(";")) {
    const [slot, rest] = part.split("=");
    if (!MARK_SLOTS.has(slot) || rest === undefined) continue;
    const [style, colour, amount] = rest.split(",");
    out.push({ slot: slot as DetailSlot, style, colour: colour ?? "", amount: Number(amount) });
  }
  return out;
}
