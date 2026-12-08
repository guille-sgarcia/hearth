import type { World } from "../types";
import { ensureSociety, feelings } from "./model";
import type { SocialMark } from "./types";

/**
 * Yesterday's offers, refusals, and conversations, read on the next day.
 * Feelings themselves stay. This is only what the day changes about the next one.
 */

export function recordOffer(
  world: World,
  from: string,
  to: string,
  offerId: string,
  result: SocialMark["result"],
  instead?: string,
): void {
  ensureSociety(world);
  world.society.marks.push({ day: world.clock.day, from, to, offerId, result, instead });
  if (world.society.marks.length > 80) world.society.marks.shift();
}

function baseId(offerId: string): string {
  return offerId.startsWith("opening:") ? "opening" : offerId;
}

function refusedYesterday(world: World, from: string, to: string, offerId: string): boolean {
  const yesterday = world.clock.day - 1;
  const base = baseId(offerId);
  return world.society.marks.some(
    (mark) =>
      mark.day === yesterday &&
      mark.from === from &&
      mark.to === to &&
      mark.result === "refused" &&
      (mark.offerId === offerId || baseId(mark.offerId) === base),
  );
}

/** The offer to show today. A refusal yesterday replaces that invite. */
export function laterOffer(world: World, from: string, to: string, offer: { id: string; label: string }): { id: string; label: string } | null {
  ensureSociety(world);
  const base = baseId(offer.id);
  if (!refusedYesterday(world, from, to, offer.id)) {
    if (base === "chat" && world.society.marks.some((mark) => mark.day === world.clock.day - 1 && mark.from === from && mark.to === to && mark.result === "refused" && baseId(mark.offerId) !== "chat")) {
      return { id: "chat", label: "A short word" };
    }
    return offer;
  }
  if (base === "chat" || base === "leave" || base === "join" || base === "apology") return null;
  return { id: "chat", label: "A short word" };
}

/**
 * How yesterday should move today's choice of company.
 * Positive pulls them together. Negative sends them toward someone else.
 */
export function seekBias(world: World, actorId: string, otherId: string): number {
  if (actorId === otherId) return 0;
  ensureSociety(world);
  const mine = feelings(world, actorId, otherId);
  const theirs = feelings(world, otherId, actorId);
  // Shared warmth already sits in the affinity score. Direction is the part that is not shared.
  let score = (mine.friendship - theirs.friendship) * 0.04 + (mine.closeness - theirs.closeness) * 0.03 - mine.resentment * 0.08;
  const yesterday = world.clock.day - 1;
  for (const mark of world.society.marks) {
    if (mark.day !== yesterday) continue;
    const asked = mark.from === actorId && mark.to === otherId;
    const askedBack = mark.from === otherId && mark.to === actorId;
    if (!asked && !askedBack) continue;
    if (mark.result === "refused") score += asked ? -26 : -14;
    else score += 12;
  }
  for (const gathering of world.society.gatherings) {
    if (gathering.day !== yesterday) continue;
    if (!gathering.memberIds.includes(actorId) || !gathering.memberIds.includes(otherId)) continue;
    score += gathering.tone === "fight" ? -36 : 14;
  }
  return score;
}

export function refusedYesterdayOffer(world: World, from: string, to: string, offerId: string): boolean {
  ensureSociety(world);
  return refusedYesterday(world, from, to, offerId);
}
