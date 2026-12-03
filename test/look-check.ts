/**
 * Test helper (WP2): a strict structural check of a LookV2 against the catalogue, so look tests
 * can assert "valid" on their own. When WP1's validateLook is implemented, `validIssues` also runs
 * it and reports its issues; until then it reports only this checker's findings.
 */
import { validateLook } from "../src/sim/look/validate";
import { itemLive } from "../src/sim/look/support";
import { SHAPE_KEYS } from "../src/sim/look/shape-keys";
import {
  ACCESSORY_SLOTS, GARMENT_SLOTS, MAX_OUTFITS, MAX_TATTOOS, MIN_OUTFITS, OCCASIONS, isColor,
  type Catalogue, type LookV2, type Outfit, type Pick, type Slot,
} from "../src/sim/look/types";

/** Words that belong to the reference game or its item names; none of our labels may use them. */
export const DENY: readonly RegExp[] = [
  /\bsims?\b/i, /\bcas\b/i, /create[- ]a[- ]sim/i, /plumbob/i, /simoleon/i, /\bmaxis\b/i, /\bllama\b/i, /sul sul/i,
  /\bsimlish\b/i, /willow ?creek/i, /oasis springs/i, /newcrest/i, /\bwoohoo\b/i, /\bbuild mode\b/i, /\bgallery\b/i,
  /\bmoodlet/i, /\bcc\b/i, /\bea\b/i, /electronic arts/i,
];

export function denied(text: string): boolean {
  return DENY.some((re) => re.test(text));
}

export function pickIssues(pick: Pick | undefined | null, slot: Slot, cat: Catalogue, path: string, liveOnly: boolean): string[] {
  if (!pick) return [];
  const out: string[] = [];
  const item = cat.byId.get(pick.id);
  if (!item) return [`${path}: unknown item ${pick.id}`];
  if (item.slot !== slot) out.push(`${path}: ${pick.id} is a ${item.slot}, not ${slot}`);
  if (liveOnly && !itemLive(item, pick.v)) out.push(`${path}: ${pick.id} is not live`);
  for (const [ch, hex] of Object.entries(pick.c ?? {})) {
    if (!isColor(hex)) out.push(`${path}.c.${ch}: bad colour ${String(hex)}`);
    if (!item.channels.some((c) => c.id === ch)) out.push(`${path}.c.${ch}: no such channel on ${pick.id}`);
  }
  for (const [axis, opt] of Object.entries(pick.v ?? {})) {
    const a = item.variants?.find((x) => x.id === axis);
    if (!a || !a.options.some((o) => o.id === opt)) out.push(`${path}.v.${axis}: unknown option ${opt}`);
  }
  return out;
}

export function outfitIssues(o: Omit<Outfit, "id">, cat: Catalogue, path: string, liveOnly: boolean): string[] {
  const out: string[] = [];
  for (const [slot, pick] of Object.entries(o.wear)) {
    if (!(GARMENT_SLOTS as readonly string[]).includes(slot)) out.push(`${path}.wear.${slot}: not a garment slot`);
    out.push(...pickIssues(pick, slot as Slot, cat, `${path}.wear.${slot}`, liveOnly));
  }
  for (const [slot, pick] of Object.entries(o.acc)) {
    if (!(ACCESSORY_SLOTS as readonly string[]).includes(slot)) out.push(`${path}.acc.${slot}: not an accessory slot`);
    out.push(...pickIssues(pick, slot as Slot, cat, `${path}.acc.${slot}`, liveOnly));
  }
  if (o.wear.full && (o.wear.top || o.wear.bottom)) out.push(`${path}: full with separates`);
  if (!o.wear.full && !(o.wear.top && o.wear.bottom)) out.push(`${path}: not dressed (needs top and bottom, or full)`);
  if (!o.wear.shoes) out.push(`${path}: no shoes`);
  return out;
}

export function lookIssues(look: LookV2, cat: Catalogue, liveOnly = true): string[] {
  const out: string[] = [];
  if (look.v !== 2) out.push("v");
  const p = look.person;
  for (const key of SHAPE_KEYS) {
    const v = p.shape[key];
    if (typeof v !== "number" || !(v >= 0 && v <= 1)) out.push(`shape.${key}: ${v}`);
  }
  if (!isColor(p.skin.tone) || !(p.skin.shade >= 0 && p.skin.shade <= 1)) out.push("skin");
  if (!isColor(p.eyes.iris) || (p.eyes.irisR !== undefined && !isColor(p.eyes.irisR))) out.push("eyes");
  if (!isColor(p.hairColor.base)) out.push("hairColor");
  out.push(...pickIssues(p.hair, "hair", cat, "person.hair", liveOnly));
  out.push(...pickIssues(p.brows, "brows", cat, "person.brows", liveOnly));
  out.push(...pickIssues(p.facialHair, "facialHair", cat, "person.facialHair", liveOnly));
  for (const [layer, l] of Object.entries(p.makeup)) {
    out.push(...pickIssues(l, layer as Slot, cat, `person.makeup.${layer}`, liveOnly));
    if (l && !(l.amount >= 0 && l.amount <= 1)) out.push(`person.makeup.${layer}.amount`);
  }
  for (const [slot, l] of Object.entries(p.details)) out.push(...pickIssues(l, slot as Slot, cat, `person.details.${slot}`, liveOnly));
  for (const [zone, t] of Object.entries(p.tattoos)) out.push(...pickIssues(t, "tattoo", cat, `person.tattoos.${zone}`, liveOnly));
  if (Object.keys(p.tattoos).length > MAX_TATTOOS) out.push("too many tattoos");
  for (const [slot, pick] of Object.entries(p.piercings)) out.push(...pickIssues(pick, slot as Slot, cat, `person.piercings.${slot}`, liveOnly));
  for (const occ of OCCASIONS) {
    const list = look.outfits[occ];
    if (!Array.isArray(list) || list.length < MIN_OUTFITS || list.length > MAX_OUTFITS) {
      out.push(`outfits.${occ}: count`);
      continue;
    }
    const ids = new Set<string>();
    list.forEach((o, i) => {
      if (ids.has(o.id)) out.push(`outfits.${occ}[${i}]: duplicate id`);
      ids.add(o.id);
      out.push(...outfitIssues(o, cat, `outfits.${occ}[${i}]`, liveOnly));
    });
  }
  return out;
}

/** This checker's issues, plus WP1's validateLook issues once it is implemented. */
export function validIssues(look: LookV2, cat: Catalogue): string[] {
  const out = lookIssues(look, cat);
  let wp1: { issues: { path: string; code: string }[] } | null = null;
  try {
    wp1 = validateLook(look, cat);
  } catch (e) {
    if (!(e instanceof Error) || !e.message.startsWith("not implemented")) throw e;
  }
  if (wp1) out.push(...wp1.issues.map((i) => `validateLook ${i.path}: ${i.code}`));
  return out;
}
