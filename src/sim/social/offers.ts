import { homeDoor } from "../commute";
import { leaveTalk } from "../actions";
import { bodyBlocked } from "../grid";
import { arriveGuest, isGuest, leaveGuest } from "../households";
import { chunkContaining, insideClosedHouse } from "../layout";
import { noteMeeting } from "../link";
import { moodLabel } from "../needs";
import { shiftAffinity } from "../relationships";
import type { Agent, World } from "../types";
import { canAskIn, doorInside } from "../visit";
import { laterOffer, recordOffer, refusedYesterdayOffer } from "./day";
import {
  feelings,
  formGroup,
  groupOf,
  isKin,
  learnOpening,
  nudge,
  openingsFor,
  placeGroup,
  postureOf,
  recall,
  ringSlots,
  sharedGroup,
  spreadNews,
} from "./model";
import type { TalkMode, TalkTone } from "./types";

export const PERSON_TARGET = "person:";

export type SocialOffer = { id: string; label: string };

export type SocialMenu = {
  name: string;
  note: string;
  offers: SocialOffer[];
};

export type SocialReply =
  | { kind: "accept"; line: string }
  | { kind: "refuse"; line: string; snub?: boolean }
  | { kind: "change"; offerId: string; line: string };

export type SocialMove = {
  agentId: string;
  kind: "talk" | "go";
  x: number;
  z: number;
  story: number;
  partnerId: string;
  minutes: number;
  /** A walk home stops at the door. Anything else arrives as a talk. */
  arrive?: "idle";
};

export type SocialResult = {
  line: string;
  tell: boolean;
  refused: boolean;
  releaseIds: string[];
  moves: SocialMove[];
};

function first(agent: Agent): string {
  return agent.name.split(" ")[0] || agent.name;
}

function atHome(agent: Agent): boolean {
  return chunkContaining(agent.x, agent.z)?.kind === "house";
}

function doing(agent: Agent): string {
  const pose = postureOf(agent);
  if (pose === "sleep") return "Asleep";
  if (pose === "wash") return "Busy";
  if (pose === "eat") return "Eating";
  if (pose === "sit") return "Sitting";
  if (pose === "walk") return "Walking";
  if (pose === "work") return "At the desk";
  if (pose === "talk") return "Talking";
  return "Free";
}

function willing(world: World, actor: Agent, target: Agent): boolean {
  if (target.role === "player" && Math.abs(world.control.wishX) + Math.abs(world.control.wishZ) > 0.2) return false;
  if (target.needs.energy < 18 || target.needs.hunger < 16) return false;
  const friendship = feelings(world, target.id, actor.id).friendship;
  if (friendship >= 48) return true;
  if (target.needs.social < 48) return true;
  if (friendship < 12 && target.needs.social > 55) return false;
  return target.needs.social < 70;
}

/** What one person would answer, from how they feel, who they are, and what they are doing. */
export function answerOffer(world: World, actor: Agent, target: Agent, offerId: string): SocialReply {
  const name = first(target);
  const toward = feelings(world, target.id, actor.id);
  const pose = postureOf(target);
  const mood = moodLabel(target);
  const base = offerId.startsWith("opening:") ? "opening" : offerId;
  if (base === "ask-in") {
    return canAskIn(world, actor, target)
      ? { kind: "accept", line: `${name} comes in.` }
      : { kind: "refuse", line: `${name} is not asked in.` };
  }
  if (pose === "sleep") return { kind: "refuse", line: `${name} is asleep.` };
  if (pose === "wash") return { kind: "refuse", line: `${name} is not free.` };
  if (refusedYesterdayOffer(world, actor.id, target.id, base)) {
    if (base === "chat" || base === "leave" || base === "join" || base === "apology") {
      return { kind: "refuse", line: `${name} still wants some space.` };
    }
    return { kind: "change", offerId: "chat", line: `${name} remembers yesterday: "Not that again. A short word."` };
  }
  if (target.role === "player" && Math.abs(world.control.wishX) + Math.abs(world.control.wishZ) > 0.2) {
    return { kind: "refuse", line: `${name} is on the way somewhere.` };
  }
  if (mood === "Worn out" && base !== "chat" && base !== "apology") {
    return base === "walk" || base === "meal" || base === "sit"
      ? { kind: "change", offerId: "chat", line: `${name} is worn out: "Just a short word."` }
      : { kind: "refuse", line: `${name} is too tired for that.` };
  }
  if (pose === "work" && base !== "chat" && base !== "opening") {
    return { kind: "change", offerId: "chat", line: `${name} is at the desk: "Only a quick word."` };
  }
  if ((base === "walk" || base === "sit") && pose === "eat") {
    return { kind: "change", offerId: "meal", line: `${name} is eating: "Stay and talk."` };
  }
  if (base === "chat" && pose === "eat") {
    return { kind: "change", offerId: "meal", line: `${name} is eating: "Pull up and talk."` };
  }
  if (base === "walk" && pose === "sit") {
    return { kind: "change", offerId: "sit", line: `${name} stays seated: "Sit with me instead."` };
  }
  if (base === "sit" && pose === "walk") {
    return { kind: "change", offerId: "walk", line: `${name} keeps walking: "Come with me."` };
  }
  if (base === "chat" && pose === "walk") {
    const coming = target.action?.type === "go" && target.action.next.type === "talk";
    if (coming) return { kind: "accept", line: `${name} is in.` };
    return { kind: "change", offerId: "walk", line: `${name} keeps walking: "Walk with me."` };
  }
  if (base === "walk" && mood === "Hungry" && pose !== "eat") {
    return { kind: "change", offerId: "meal", line: `${name} is hungry: "Not a walk. I'd rather eat."` };
  }
  if (base === "confide" && toward.trust < 42) {
    return toward.friendship > 48
      ? { kind: "change", offerId: "chat", line: `${name} would rather keep it light.` }
      : { kind: "refuse", line: `${name} doesn't know you well enough for that.`, snub: true };
  }
  if (base === "confide" && !atHome(target) && toward.closeness < 70) {
    return { kind: "change", offerId: "chat", line: `${name} glances around: "Not out here."` };
  }
  if (base === "fond" && toward.attraction < 42) {
    return toward.friendship > 36
      ? { kind: "change", offerId: "joke", line: `${name} smiles it off: "A joke would land better."` }
      : { kind: "refuse", line: `${name} lets that pass.`, snub: true };
  }
  if (base === "argue") {
    if (toward.resentment < 22 && toward.closeness > 55) {
      return { kind: "change", offerId: "confide", line: `${name} would rather talk than fight.` };
    }
    if (mood === "Content" && toward.resentment < 36) return { kind: "refuse", line: `${name} has nothing to fight about.`, snub: true };
    return { kind: "accept", line: `${name} squares up.` };
  }
  if (base === "opening") {
    if (toward.trust < 32 && !isKin(world, actor.id, target.id)) {
      return { kind: "refuse", line: `${name} would rather hear that from someone closer.`, snub: true };
    }
    if (pose === "eat") return { kind: "change", offerId: offerId, line: `${name} listens between bites.` };
    return { kind: "accept", line: `${name} listens.` };
  }
  if (base === "apology") {
    return toward.resentment > 18
      ? { kind: "accept", line: `${name} hears you out.` }
      : { kind: "change", offerId: "chat", line: `${name} shrugs: "There's nothing to apologize for."` };
  }
  if (base === "joke" && target.traits.sociability < 0.4 && toward.friendship < 50) {
    return { kind: "refuse", line: `${name} is not in the mood.`, snub: true };
  }
  if ((base === "chat" || base === "joke" || base === "meal" || base === "sit" || base === "walk" || base === "kind") && !willing(world, actor, target)) {
    if (pose === "walk") return { kind: "change", offerId: "walk", line: `${name} doesn't stop, but you can walk along.` };
    return { kind: "refuse", line: `${name} keeps their distance.`, snub: true };
  }
  if (base === "meal" && pose !== "eat" && mood !== "Hungry") {
    return { kind: "change", offerId: "chat", line: `${name} isn't eating. "We can just talk."` };
  }
  return { kind: "accept", line: `${name} is in.` };
}

/** The paper card for one person. What shows depends on both of them and the place. */
export function socialMenu(world: World, actor: Agent, target: Agent): SocialMenu {
  const name = first(target);
  const mine = feelings(world, actor.id, target.id);
  const toward = feelings(world, target.id, actor.id);
  const pose = postureOf(target);
  const mood = moodLabel(target);
  const home = atHome(target);
  const word = mine.friendship >= 58 ? "Warm" : mine.resentment >= 48 ? "Sore" : mine.familiarity < 20 ? "New" : "Known";
  const note = `${word} · ${mood} · ${doing(target)}${home ? "" : " · Out"}`;
  if (pose === "sleep" || pose === "wash") {
    return { name, note: pose === "sleep" ? `${name} is asleep.` : `${name} is not free.`, offers: [] };
  }
  const offers: SocialOffer[] = [];
  const together = sharedGroup(world, actor.id, target.id);
  const theirs = groupOf(world, target.id);
  if (together) offers.push({ id: "leave", label: "Step away" });
  if (theirs && !together) offers.push({ id: "join", label: "Join in" });
  const quiet = pose === "work";
  if (!theirs || together) offers.push({ id: "chat", label: pose === "work" ? "A quick word" : "Talk" });
  if (canAskIn(world, actor, target)) offers.push({ id: "ask-in", label: "Ask in" });
  if (!quiet && mine.friendship >= 36 && actor.traits.sociability >= 0.4 && target.traits.sociability >= 0.35) {
    offers.push({ id: "joke", label: "Share a joke" });
  }
  if (!quiet && mine.friendship >= 34 && mine.respect >= 30) offers.push({ id: "kind", label: "Say something kind" });
  if (!quiet && toward.trust >= 42 && (home || mine.closeness >= 70)) {
    offers.push({ id: "confide", label: "Talk properly" });
  }
  if (pose !== "work") offers.push({ id: "walk", label: "Walk together" });
  if (pose === "sit") offers.push({ id: "sit", label: "Sit together" });
  if (pose === "eat" || (home && (mood === "Hungry" || moodLabel(actor) === "Hungry"))) {
    offers.push({ id: "meal", label: "Share the table" });
  }
  if (toward.resentment > 22) offers.push({ id: "apology", label: "Apologize" });
  if ((mine.resentment >= 40 || toward.resentment >= 40) && pose !== "work") offers.push({ id: "argue", label: "Have it out" });
  if (mine.attraction >= 48 && actor.traits.sociability >= 0.45 && mood !== "Grubby" && pose !== "work") {
    offers.push({ id: "fond", label: "Say you're fond of them" });
  }
  for (const opening of openingsFor(world, actor.id, target.id)) {
    if (mine.friendship >= 40 || isKin(world, actor.id, target.id)) {
      offers.push({ id: `opening:${opening.id}`, label: `Mention ${opening.place}` });
    }
  }
  const revised: SocialOffer[] = [];
  const seen = new Set<string>();
  for (const offer of offers) {
    const next = laterOffer(world, actor.id, target.id, offer);
    if (!next || seen.has(next.id)) continue;
    seen.add(next.id);
    revised.push(next);
  }
  return { name, note, offers: revised };
}

function slotFor(group: { slots: { id: string; x: number; z: number }[] }, id: string, fallback: Agent): { x: number; z: number } {
  return group.slots.find((slot) => slot.id === id) ?? { x: fallback.x, z: fallback.z };
}

function moveFor(agent: Agent, spot: { x: number; z: number }, story: number, partnerId: string, minutes: number): SocialMove {
  if (Math.hypot(agent.x - spot.x, agent.z - spot.z) < 0.55) {
    return { agentId: agent.id, kind: "talk", x: spot.x, z: spot.z, story, partnerId, minutes };
  }
  return { agentId: agent.id, kind: "go", x: spot.x, z: spot.z, story, partnerId, minutes };
}

function stroll(agent: Agent): { x: number; z: number } {
  const story = agent.story ?? 0;
  for (const turn of [0.4, -0.4, 1.2, -1.2, 2, -2, 2.8]) {
    for (const reach of [4.5, 3.2]) {
      const x = agent.x + Math.sin(agent.yaw + turn) * reach;
      const z = agent.z + Math.cos(agent.yaw + turn) * reach;
      if (!bodyBlocked(x, z, 0.2, story)) return { x, z };
    }
  }
  return { x: agent.x + 1.4, z: agent.z };
}

function enact(
  world: World,
  actor: Agent,
  target: Agent,
  offerId: string,
  line: string,
): SocialResult {
  const base = offerId.startsWith("opening:") ? "opening" : offerId;
  const pose = postureOf(target);
  let mode: TalkMode = "stand";
  let tone: TalkTone = "chat";
  let minutes = 12;
  const releaseIds: string[] = [];
  if (base === "meal") {
    mode = pose === "eat" || postureOf(actor) === "eat" ? "eat" : "stand";
    tone = "meal";
  } else if (base === "sit") {
    mode = pose === "sit" ? "sit" : "stand";
    tone = "sit";
  } else if (base === "walk") {
    mode = "walk";
    tone = "walk";
    minutes = 10;
  } else if (base === "fight" || base === "argue") {
    tone = "fight";
    minutes = 4;
    mode = pose === "sit" || pose === "eat" ? pose : "stand";
  } else if (base === "confide") {
    tone = "confide";
    minutes = 14;
    mode = pose === "sit" || pose === "eat" ? pose : "stand";
  } else if (base === "joke") {
    tone = "joke";
    mode = pose === "sit" || pose === "eat" || pose === "walk" ? (pose === "walk" ? "walk" : pose) : "stand";
  } else if (base === "kind") {
    tone = "kind";
    mode = pose === "sit" || pose === "eat" ? pose : "stand";
  } else if (base === "apology") {
    tone = "apology";
    minutes = 6;
    mode = pose === "sit" || pose === "eat" ? pose : "stand";
  } else if (base === "opening") {
    tone = "opening";
    minutes = 8;
    mode = pose === "sit" || pose === "eat" ? pose : pose === "walk" ? "walk" : "stand";
  } else if (pose === "sit" || pose === "eat") {
    mode = pose;
  } else if (pose === "walk" && !(target.action?.type === "go" && target.action.next.type === "talk")) {
    mode = "walk";
  }

  if (base === "argue") {
    nudge(world, target.id, actor.id, { resentment: 14, friendship: -10, trust: -8, closeness: -6 });
    nudge(world, actor.id, target.id, { resentment: 6, friendship: -6, trust: -3 });
    shiftAffinity(world, actor.id, target.id, -8);
    const place = chunkContaining(actor.x, actor.z)?.name ?? "the lane";
    spreadNews(world, {
      kind: "fight",
      text: `${first(actor)} and ${first(target)} had it out at ${place}.`,
      about: [actor.id, target.id],
      fromId: actor.id,
    });
    noteMeeting(world, actor.id, target.id, "argument");
  } else if (base === "apology") {
    nudge(world, target.id, actor.id, { resentment: -22, trust: 10, closeness: 6 });
    nudge(world, actor.id, target.id, { resentment: -8, closeness: 4, friendship: 3 });
    shiftAffinity(world, actor.id, target.id, 3);
    noteMeeting(world, actor.id, target.id, "apologize");
  } else if (base === "opening") {
    const openingId = offerId.slice("opening:".length);
    learnOpening(world, target.id, openingId);
    const opening = world.society.openings.find((item) => item.id === openingId);
    nudge(world, target.id, actor.id, { trust: 8, familiarity: 4, respect: 3 });
    nudge(world, actor.id, target.id, { familiarity: 3, friendship: 2 });
    const place = opening?.place ?? "a workplace";
    spreadNews(world, {
      kind: "opening",
      text: `${first(actor)} mentioned an opening at ${place}.`,
      about: [actor.id, target.id],
      fromId: actor.id,
      openingId,
    });
    noteMeeting(world, actor.id, target.id, "help");
    recall(world, target, `Heard about an opening at ${place}`);
  } else if (base === "kind") {
    nudge(world, target.id, actor.id, { respect: 6, friendship: 3 });
    nudge(world, actor.id, target.id, { friendship: 2 });
  }

  let group = sharedGroup(world, actor.id, target.id);
  if (!group) {
    const existing = groupOf(world, target.id);
    if (existing && mode !== "walk") {
      if (!existing.memberIds.includes(actor.id)) existing.memberIds.push(actor.id);
      existing.mode = mode === "stand" ? existing.mode : mode;
      existing.tone = tone;
      existing.remaining = Math.max(existing.remaining, minutes);
      existing.focusId = target.id;
      placeGroup(world, existing);
      group = existing;
    } else {
      group = formGroup(world, [actor.id, target.id], mode, tone, actor.id, target.id, minutes);
    }
  } else {
    group.mode = mode;
    group.tone = tone;
    group.remaining = Math.max(4, minutes);
    group.focusId = target.id;
  }

  if (mode === "walk") {
    const dest = pose === "walk" && target.action?.type === "go"
      ? target.action.waypoints[target.action.waypoints.length - 1] ?? { x: target.x, z: target.z }
      : stroll(target);
    group.leadId = target.id;
    group.mode = "walk";
    const spots = ringSlots(dest, group.memberIds);
    group.center = { x: dest.x, z: dest.z };
    group.slots = spots;
    group.revision += 1;
    group.story = target.story ?? 0;
    const moves: SocialMove[] = [];
    for (const id of group.memberIds) {
      const person = world.agents.find((agent) => agent.id === id);
      if (!person) continue;
      if (id === target.id && target.action?.type === "go") continue;
      const spot = spots.find((item) => item.id === id) ?? dest;
      if (id === target.id && (postureOf(person) === "sit" || postureOf(person) === "eat")) releaseIds.push(id);
      moves.push(moveFor(person, spot, group.story, id === actor.id ? target.id : actor.id, minutes));
    }
    return { line, tell: actor.role === "player", refused: false, releaseIds, moves };
  }

  if (group.memberIds.some((id) => !group.slots.some((slot) => slot.id === id))) placeGroup(world, group);
  const moves: SocialMove[] = [];
  for (const id of group.memberIds) {
    const person = world.agents.find((agent) => agent.id === id);
    if (!person) continue;
    const personPose = postureOf(person);
    if (personPose === "sit" || personPose === "eat" || personPose === "work" || personPose === "sleep" || personPose === "wash") continue;
    const partnerId = group.memberIds.find((item) => item !== id) ?? id;
    const partner = world.agents.find((agent) => agent.id === partnerId);
    const spot = slotFor(group, id, person);
    if (partner && Math.hypot(person.x - partner.x, person.z - partner.z) < 1.7) {
      moves.push({ agentId: id, kind: "talk", x: person.x, z: person.z, story: group.story, partnerId, minutes: group.remaining });
      continue;
    }
    moves.push(moveFor(person, spot, group.story, partnerId, group.remaining));
  }
  return { line, tell: actor.role === "player", refused: false, releaseIds, moves };
}

function joinIn(world: World, actor: Agent, target: Agent): SocialResult {
  const existing = groupOf(world, target.id);
  if (!existing) return enact(world, actor, target, "chat", `${first(target)} is in.`);
  if (!existing.memberIds.includes(actor.id)) existing.memberIds.push(actor.id);
  placeGroup(world, existing);
  const spot = slotFor(existing, actor.id, actor);
  const partnerId = existing.memberIds.find((id) => id !== actor.id) ?? target.id;
  const move = moveFor(actor, spot, existing.story, partnerId, existing.remaining);
  return {
    line: `You join ${first(target)}.`,
    tell: true,
    refused: false,
    releaseIds: [],
    moves: postureOf(actor) === "sit" || postureOf(actor) === "eat" ? [] : [move],
  };
}

/** The guest, when this leave is what ends their visit. */
function guestLeaving(world: World, actor: Agent, target: Agent): Agent | null {
  if (isGuest(world, actor.id, target.householdId)) return actor;
  if (isGuest(world, target.id, actor.householdId)) return target;
  return null;
}

function wayHome(world: World, guest: Agent, hostHouseholdId: string): SocialMove | null {
  const host = world.households.find((home) => home.id === hostHouseholdId);
  const inside = host !== undefined && insideClosedHouse(guest.x, guest.z)?.id === host.homeChunkId;
  leaveGuest(world, guest.id);
  if (!inside) return null;
  const door = homeDoor(guest);
  return { agentId: guest.id, kind: "go", x: door.x, z: door.z, story: 0, partnerId: guest.id, minutes: 0, arrive: "idle" };
}

function askInside(world: World, actor: Agent, target: Agent): SocialResult {
  const name = first(target);
  if (!canAskIn(world, actor, target)) {
    return { line: `${name} is not asked in.`, tell: actor.role === "player", refused: true, releaseIds: [], moves: [] };
  }
  if (!arriveGuest(world, target, actor.householdId)) {
    return { line: `${name} is not asked in.`, tell: actor.role === "player", refused: true, releaseIds: [], moves: [] };
  }
  recordOffer(world, actor.id, target.id, "ask-in", "accepted");
  const spot = doorInside(actor.homeChunkId);
  const already = insideClosedHouse(target.x, target.z)?.id === actor.homeChunkId;
  const moves: SocialMove[] =
    !spot || already
      ? []
      : [{ agentId: target.id, kind: "go", x: spot.x, z: spot.z, story: 0, partnerId: actor.id, minutes: 0, arrive: "idle" }];
  return { line: `${name} comes in.`, tell: actor.role === "player", refused: false, releaseIds: [], moves };
}

/** Ask, and let the other person accept, refuse, or change it. */
export function performSocial(world: World, actor: Agent, target: Agent, offerId: string): SocialResult {
  if (offerId === "leave") {
    // Out of the group and the chat through commit (leaveTalk), not by clearing the action.
    leaveTalk(world, actor);
    const guest = guestLeaving(world, actor, target);
    const home = guest ? wayHome(world, guest, guest === actor ? target.householdId : actor.householdId) : null;
    return {
      line: `You step away from ${first(target)}.`,
      tell: true,
      refused: false,
      releaseIds: [],
      moves: home ? [home] : [],
    };
  }
  if (offerId === "ask-in") return askInside(world, actor, target);
  if (offerId === "join") return joinIn(world, actor, target);
  const reply = answerOffer(world, actor, target, offerId);
  if (reply.kind === "refuse") {
    if (reply.snub) {
      nudge(world, target.id, actor.id, { friendship: -8, closeness: -6, resentment: 10, familiarity: 2 });
      nudge(world, actor.id, target.id, { friendship: -3, resentment: 4, familiarity: 1 });
      shiftAffinity(world, actor.id, target.id, -4);
      recordOffer(world, actor.id, target.id, offerId, "refused");
    } else {
      nudge(world, actor.id, target.id, { familiarity: 1 });
      nudge(world, target.id, actor.id, { familiarity: 1 });
    }
    recall(world, actor, `${first(target)} kept their distance`);
    return { line: reply.line, tell: actor.role === "player", refused: true, releaseIds: [], moves: [] };
  }
  const chosen = reply.kind === "change" ? reply.offerId : offerId;
  recordOffer(world, actor.id, target.id, offerId, reply.kind === "change" ? "changed" : "accepted", reply.kind === "change" ? chosen : undefined);
  if (chosen === "join") return joinIn(world, actor, target);
  return enact(world, actor, target, chosen, reply.line);
}
