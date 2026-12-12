import { endTalk } from "../actions";
import { liveTalk } from "../channels";
import type { Agent, World } from "../types";
import {
  FEELINGS,
  type Conversation,
  type DirectedFeelings,
  type FeelingId,
  type KinKind,
  type NewsItem,
  type NewsKind,
  type Opening,
  type Society,
  type TalkMode,
  type TalkTone,
} from "./types";

const RING = 0.95;

const SPEAKING = new WeakSet<Agent>();

export function isSpeaking(agent: Agent): boolean {
  return SPEAKING.has(agent);
}

/** Who is in a conversation right now, so company can run beside a pose. */
export function markSpeaking(world: World): void {
  const voiced = new Set<string>();
  for (const group of world.society?.groups ?? []) {
    for (const id of group.memberIds) voiced.add(id);
  }
  for (const agent of world.agents) {
    if (voiced.has(agent.id)) SPEAKING.add(agent);
    else SPEAKING.delete(agent);
  }
}

function clamp(value: number): number {
  if (!Number.isFinite(value)) return 0;
  return Math.max(0, Math.min(100, Math.round(value)));
}

function mix(from: string, to: string, salt: number): number {
  let h = salt >>> 0 || 1;
  const text = `${from}>${to}:${salt}`;
  for (let i = 0; i < text.length; i++) h = Math.imul(h ^ text.charCodeAt(i), 16777619) >>> 0;
  return (h >>> 0) / 4294967296;
}

function blank(): Society {
  return { feelings: [], kin: [], openings: [], news: [], groups: [], marks: [], gatherings: [], nextId: 1 };
}

const OPENINGS: readonly Omit<Opening, "knownBy">[] = [
  {
    id: "harbor-hands",
    place: "the harbor desk",
    detail: "The harbor desk wants another pair of hands in the morning.",
  },
  {
    id: "print-morning",
    place: "the print shop",
    detail: "The print shop has a morning opening.",
  },
];

function openingSeed(id: string): string[] {
  if (id === "harbor-hands") return ["jonah"];
  if (id === "print-morning") return ["adele"];
  return [];
}

/** How someone stands, sits, eats, or walks. Speech can run on any of these. */
export function postureOf(agent: Agent): "stand" | "sit" | "eat" | "walk" | "work" | "sleep" | "wash" | "talk" {
  const action = agent.action;
  if (!action) return "stand";
  if (action.type === "talk") return "talk";
  if (action.type === "go") return "walk";
  if (action.type === "shift") return "work";
  if (action.type === "use") {
    if (action.verb === "sleep") return "sleep";
    if (action.verb === "eat") return "eat";
    if (action.verb === "work") return "work";
    const clip = action.clip;
    if (clip === "wash" || clip === "bathe" || clip === "soak" || clip === "toilet" || clip === "rinse" || clip === "dry") return "wash";
    if (clip === "cook" || clip === "dish" || clip === "tidy") return "work";
    if (action.verb === "sit") return "sit";
  }
  return "stand";
}

export function heldPose(agent: Agent): boolean {
  const pose = postureOf(agent);
  return pose === "sit" || pose === "eat" || pose === "sleep" || pose === "wash" || pose === "work";
}

function affinityOf(world: World, a: string, b: string): { affinity: number; talks: number } {
  const [lo, hi] = a < b ? [a, b] : [b, a];
  const rel = world.relationships.find((item) => item.a === lo && item.b === hi);
  return { affinity: rel?.affinity ?? 0, talks: rel?.talks ?? 0 };
}

function grow(world: World, from: Agent, to: Agent): DirectedFeelings {
  const { affinity, talks } = affinityOf(world, from.id, to.id);
  const bias = from.id < to.id ? 4 : -4;
  const lean = (from.traits.sociability - 0.5) * 8;
  const tilt = (mix(from.id, to.id, 3) - 0.5) * 12;
  const friendship = clamp(affinity + lean + tilt + bias);
  const respect = clamp(42 + from.traits.diligence * 24 + (mix(from.id, to.id, 5) - 0.5) * 14 + bias);
  const trust = clamp(friendship * 0.72 + respect * 0.18 + bias);
  const attraction = clamp(6 + mix(from.id, to.id, 9) * 22);
  const familiarity = clamp(10 + talks * 12 + mix(from.id, to.id, 4) * 8);
  const closeness = clamp(friendship * 0.62 + familiarity * 0.15 + bias * 0.5);
  const resentment = clamp(affinity < 14 ? 14 + mix(from.id, to.id, 6) * 10 : mix(from.id, to.id, 6) * 6);
  return { from: from.id, to: to.id, friendship, trust, respect, attraction, familiarity, closeness, resentment };
}

function pullApart(a: DirectedFeelings, b: DirectedFeelings): void {
  for (const axis of FEELINGS) {
    if (a[axis] === b[axis]) a[axis] = clamp(a[axis] + 1);
  }
}

/**
 * Fill in anyone the society does not know yet. Existing rows are kept, so a
 * save comes back as it was and a new resident only gains the missing pairs.
 */
export function ensureSociety(world: World): void {
  if (!world.society || !Array.isArray(world.society.feelings)) world.society = blank();
  const society = world.society;
  if (!Array.isArray(society.kin)) society.kin = [];
  if (!Array.isArray(society.news)) society.news = [];
  if (!Array.isArray(society.groups)) society.groups = [];
  if (!Array.isArray(society.marks)) society.marks = [];
  if (!Array.isArray(society.gatherings)) society.gatherings = [];
  if (!Array.isArray(society.openings)) society.openings = [];
  if (!Number.isFinite(society.nextId)) society.nextId = 1;
  society.feelings = society.feelings.filter((row) => row && typeof row.from === "string" && typeof row.to === "string" && row.from !== row.to);
  for (const row of society.feelings) {
    for (const axis of FEELINGS) row[axis] = clamp(row[axis]);
  }
  const ids = new Set(world.agents.map((agent) => agent.id));
  for (const spec of OPENINGS) {
    let opening = society.openings.find((item) => item.id === spec.id);
    if (!opening) {
      opening = { ...spec, knownBy: openingSeed(spec.id).filter((id) => ids.has(id)) };
      society.openings.push(opening);
    } else {
      opening.place = spec.place;
      opening.detail = spec.detail;
      opening.knownBy = opening.knownBy.filter((id) => ids.has(id));
    }
  }
  if (ids.has("mira") && ids.has("jonah") && !society.kin.some((link) => link.kind === "sibling" && samePair(link.a, link.b, "mira", "jonah"))) {
    society.kin.push({ a: "mira", b: "jonah", kind: "sibling" });
  }
  society.kin = society.kin.filter((link) => ids.has(link.a) && ids.has(link.b) && link.a !== link.b);
  society.groups = society.groups.filter((group) => group.memberIds.filter((id) => ids.has(id)).length >= 2);
  for (const group of society.groups) group.memberIds = group.memberIds.filter((id) => ids.has(id));
  for (const from of world.agents) {
    for (const to of world.agents) {
      if (from.id === to.id) continue;
      if (society.feelings.some((row) => row.from === from.id && row.to === to.id)) continue;
      society.feelings.push(grow(world, from, to));
    }
  }
  for (const from of world.agents) {
    for (const to of world.agents) {
      if (from.id >= to.id) continue;
      const ab = society.feelings.find((row) => row.from === from.id && row.to === to.id);
      const ba = society.feelings.find((row) => row.from === to.id && row.to === from.id);
      if (ab && ba) pullApart(ab, ba);
    }
  }
}

export function feelings(world: World, from: string, to: string): DirectedFeelings {
  ensureSociety(world);
  const found = world.society.feelings.find((row) => row.from === from && row.to === to);
  if (found) return found;
  const row: DirectedFeelings = {
    from,
    to,
    friendship: 0,
    trust: 0,
    respect: 0,
    attraction: 0,
    familiarity: 0,
    closeness: 0,
    resentment: 0,
  };
  world.society.feelings.push(row);
  return row;
}

export function nudge(world: World, from: string, to: string, delta: Partial<Record<FeelingId, number>>): void {
  const row = feelings(world, from, to);
  for (const axis of FEELINGS) {
    if (delta[axis] === undefined) continue;
    row[axis] = clamp(row[axis] + delta[axis]);
  }
}

export function bondWord(row: Pick<DirectedFeelings, FeelingId>): string {
  if (row.resentment >= 48 && row.resentment >= row.friendship - 8) return "Sore";
  if (row.attraction >= 64 && row.friendship >= 36) return "Fond";
  if (row.closeness >= 68 && row.friendship >= 55) return "Dear";
  if (row.friendship >= 58) return "Warm";
  if (row.trust < 28 && row.familiarity >= 22) return "Guarded";
  if (row.familiarity < 20) return "New";
  if (row.friendship >= 34) return "Known";
  return "Distant";
}

export function describeBond(world: World, from: string, to: string): { word: string; title: string } {
  const mine = bondWord(feelings(world, from, to));
  const theirs = bondWord(feelings(world, to, from));
  return { word: mine, title: mine === theirs ? mine : `You: ${mine}. Them: ${theirs}.` };
}

function samePair(a: string, b: string, c: string, d: string): boolean {
  return (a === c && b === d) || (a === d && b === c);
}

export function isKin(world: World, a: string, b: string, kind?: KinKind): boolean {
  ensureSociety(world);
  return world.society.kin.some((link) => samePair(link.a, link.b, a, b) && (kind === undefined || link.kind === kind));
}

export function kinIds(world: World, id: string): string[] {
  ensureSociety(world);
  const out: string[] = [];
  for (const link of world.society.kin) {
    if (link.a === id) out.push(link.b);
    else if (link.b === id) out.push(link.a);
  }
  return out;
}

export function recall(world: World, agent: Agent, text: string): void {
  agent.memory.push({ minute: world.clock.minute, day: world.clock.day, text });
  if (agent.memory.length > 10) agent.memory.shift();
}

export function knowsOpening(world: World, personId: string, openingId: string): boolean {
  ensureSociety(world);
  return world.society.openings.find((item) => item.id === openingId)?.knownBy.includes(personId) ?? false;
}

export function learnOpening(world: World, personId: string, openingId: string): void {
  ensureSociety(world);
  const opening = world.society.openings.find((item) => item.id === openingId);
  if (opening && !opening.knownBy.includes(personId)) opening.knownBy.push(personId);
}

export function openingsFor(world: World, from: string, to: string): Opening[] {
  ensureSociety(world);
  return world.society.openings.filter((item) => item.knownBy.includes(from) && !item.knownBy.includes(to));
}

/** Slots on a ring around one center. A new member changes every slot. */
export function ringSlots(center: { x: number; z: number }, ids: readonly string[], radius = RING): { id: string; x: number; z: number }[] {
  const n = ids.length;
  if (n === 0) return [];
  if (n === 1) return [{ id: ids[0], x: center.x, z: center.z }];
  return ids.map((id, index) => {
    // A different count turns the whole ring, so the people already there step aside.
    const angle = Math.PI / n + (index / n) * Math.PI * 2;
    return { id, x: center.x + Math.sin(angle) * radius, z: center.z + Math.cos(angle) * radius };
  });
}

export function groupOf(world: World, id: string): Conversation | undefined {
  return world.society?.groups.find((group) => group.memberIds.includes(id));
}

export function sharedGroup(world: World, a: string, b: string): Conversation | undefined {
  return world.society?.groups.find((group) => group.memberIds.includes(a) && group.memberIds.includes(b));
}

function members(world: World, group: Conversation): Agent[] {
  return group.memberIds.flatMap((id) => {
    const agent = world.agents.find((item) => item.id === id);
    return agent ? [agent] : [];
  });
}

/** Lay the ring out again from where people are. Seated people anchor it. */
export function placeGroup(world: World, group: Conversation, center?: { x: number; z: number }): void {
  const people = members(world, group);
  const seated = people.filter((agent) => postureOf(agent) === "sit" || postureOf(agent) === "eat");
  const basis = seated.length > 0 ? seated : people;
  if (!center) {
    if (basis.length === 0) return;
    center = {
      x: basis.reduce((sum, agent) => sum + agent.x, 0) / basis.length,
      z: basis.reduce((sum, agent) => sum + agent.z, 0) / basis.length,
    };
  }
  group.center = { x: center.x, z: center.z };
  group.story = (basis[0] ?? people[0])?.story ?? group.story ?? 0;
  group.slots = ringSlots(group.center, group.memberIds);
  group.revision += 1;
}

export function formGroup(
  world: World,
  memberIds: string[],
  mode: TalkMode,
  tone: TalkTone,
  startedBy: string,
  focusId: string,
  minutes: number,
): Conversation {
  ensureSociety(world);
  const unique = [...new Set(memberIds)];
  const group: Conversation = {
    id: `talk-${world.society.nextId++}`,
    memberIds: unique,
    center: { x: 0, z: 0 },
    story: 0,
    mode,
    tone,
    remaining: minutes,
    revision: 0,
    leadId: mode === "walk" ? focusId : null,
    startedBy,
    focusId,
    slots: [],
  };
  world.society.groups.push(group);
  placeGroup(world, group);
  return group;
}

/** Take someone out. Whoever is left shifts onto a smaller ring, or the talk ends. */
export function dropMember(world: World, id: string): void {
  const group = groupOf(world, id);
  if (!group) return;
  group.memberIds = group.memberIds.filter((member) => member !== id);
  if (group.leadId === id) group.leadId = group.memberIds[0] ?? null;
  if (group.memberIds.length < 2) {
    const last = group.memberIds[0];
    world.society.groups = world.society.groups.filter((item) => item.id !== group.id);
    const person = last ? world.agents.find((agent) => agent.id === last) : undefined;
    // Through commit (endTalk), so the talk leaves its channel and nothing it sat on stays taken.
    if (person) endTalk(world, person);
    return;
  }
  for (const memberId of group.memberIds) {
    const person = world.agents.find((agent) => agent.id === memberId);
    // The talk in its channel is the one the person runs: turn that one, in place.
    const talk = person ? liveTalk(person) : null;
    if (talk && !group.memberIds.includes(talk.partnerId)) {
      const other = group.memberIds.find((item) => item !== memberId);
      if (other) talk.partnerId = other;
    }
  }
  placeGroup(world, group);
}

export type GroupMove = {
  agentId: string;
  x: number;
  z: number;
  story: number;
  partnerId: string;
  yaw: number;
  hold: boolean;
  revision: number;
};

/**
 * Where each member should stand. Seated, eating, and the person leading a
 * walk stay put. Everyone else is given the slot they shifted to.
 */
export function conversationMoves(world: World): GroupMove[] {
  if (!world.society) return [];
  const moves: GroupMove[] = [];
  for (const group of world.society.groups) {
    if (group.mode === "walk" && group.leadId) {
      const lead = world.agents.find((agent) => agent.id === group.leadId);
      if (lead && Math.hypot(lead.x - group.center.x, lead.z - group.center.z) > 2.2) {
        placeGroup(world, group, { x: lead.x, z: lead.z });
      }
    }
    for (const slot of group.slots) {
      const agent = world.agents.find((item) => item.id === slot.id);
      if (!agent) continue;
      const pose = postureOf(agent);
      const hold =
        pose === "sit" ||
        pose === "eat" ||
        pose === "sleep" ||
        pose === "wash" ||
        pose === "work" ||
        (group.mode === "walk" && agent.id === group.leadId);
      const partnerId = group.memberIds.find((id) => id !== agent.id) ?? agent.id;
      moves.push({
        agentId: agent.id,
        x: slot.x,
        z: slot.z,
        story: group.story,
        partnerId,
        yaw: Math.atan2(group.center.x - agent.x, group.center.z - agent.z),
        hold,
        revision: group.revision,
      });
    }
  }
  return moves;
}

function gathered(world: World, group: Conversation): boolean {
  const people = members(world, group);
  if (people.length < 2) return false;
  if (people.every((agent) => postureOf(agent) === "sit" || postureOf(agent) === "eat")) return true;
  return group.slots.every((slot) => {
    const agent = people.find((item) => item.id === slot.id);
    return agent !== undefined && Math.hypot(agent.x - slot.x, agent.z - slot.z) < 1.15;
  });
}

/**
 * Company that is not its own action: social recovers, and a group with nobody
 * on a talk timer (two people eating, for instance) runs down on its own.
 * Returns groups whose time is up.
 */
export function tickConversations(world: World, simMinutes: number): string[] {
  if (!world.society) return [];
  const ended: string[] = [];
  for (const group of world.society.groups) {
    const people = members(world, group);
    const talking = people.some((agent) => agent.channels?.attention?.type === "talk" || agent.action?.type === "talk");
    for (const agent of people) {
      const onTalk = agent.channels?.attention?.type === "talk" || agent.action?.type === "talk";
      if (!onTalk) agent.needs.social = Math.min(100, agent.needs.social + 1.6 * simMinutes);
    }
    if (!talking && gathered(world, group)) {
      group.remaining -= simMinutes;
      if (group.remaining <= 0) ended.push(group.id);
    }
  }
  return ended;
}

export type GroupClose = {
  memberIds: string[];
  pairs: { a: string; b: string; delta: number; pleasant: boolean }[];
  tone: TalkTone;
};

/** End a group and write the directional result. Affinity is left to the caller. */
export function closeGroup(world: World, groupId: string): GroupClose | null {
  const group = world.society?.groups.find((item) => item.id === groupId);
  if (!group) return null;
  const memberIds = [...group.memberIds];
  world.society.gatherings.push({ day: world.clock.day, memberIds: [...memberIds], tone: group.tone });
  if (world.society.gatherings.length > 40) world.society.gatherings.shift();
  const pleasant = group.tone !== "fight" && group.tone !== "apology" && group.tone !== "opening";
  const delta = !pleasant ? 0 : memberIds.length <= 2 ? 7 : 4;
  const pairs: GroupClose["pairs"] = [];
  for (let i = 0; i < memberIds.length; i++) {
    for (let j = i + 1; j < memberIds.length; j++) {
      const a = memberIds[i];
      const b = memberIds[j];
      if (group.tone === "fight") {
        nudge(world, a, b, { familiarity: 2 });
        nudge(world, b, a, { familiarity: 2 });
      } else if (group.tone === "confide") {
        nudge(world, a, b, { friendship: 4, closeness: 8, trust: 5, familiarity: 6, resentment: -4 });
        nudge(world, b, a, { friendship: 3, closeness: 5, trust: 3, familiarity: 6, resentment: -3 });
      } else if (pleasant) {
        const listener = group.focusId;
        nudge(world, a, b, {
          friendship: b === listener ? 6 : 3,
          closeness: 4,
          familiarity: 6,
          resentment: -3,
          respect: group.tone === "kind" ? 3 : 1,
        });
        nudge(world, b, a, {
          friendship: a === listener ? 6 : 3,
          closeness: 4,
          familiarity: 5,
          resentment: -3,
          respect: 1,
        });
      }
      pairs.push({ a, b, delta: group.tone === "opening" ? 2 : delta, pleasant });
    }
  }
  world.society.groups = world.society.groups.filter((item) => item.id !== group.id);
  return { memberIds, pairs, tone: group.tone };
}

/**
 * News walks the network. Family of the people involved always hear.
 * A friend of the teller hears too, and can pass an opening on later.
 */
export function spreadNews(
  world: World,
  input: { kind: NewsKind; text: string; about: string[]; fromId: string; openingId?: string },
): NewsItem {
  ensureSociety(world);
  const item: NewsItem = {
    id: `news-${world.society.nextId++}`,
    kind: input.kind,
    text: input.text,
    about: input.about,
    fromId: input.fromId,
    heardBy: [...new Set([input.fromId, ...input.about])],
    openingId: input.openingId,
    minute: world.clock.minute,
    day: world.clock.day,
  };
  for (const person of world.agents) {
    if (item.heardBy.includes(person.id)) continue;
    const family = input.about.some((id) => isKin(world, person.id, id));
    const friend = feelings(world, input.fromId, person.id).friendship >= 64;
    if (!family && !friend) continue;
    item.heardBy.push(person.id);
    if (!input.about.includes(person.id)) recall(world, person, input.text);
    if (input.kind === "fight") {
      const aggressor = input.about[0];
      const other = input.about[1];
      if (person.id !== aggressor && other && (isKin(world, person.id, other) || feelings(world, person.id, other).friendship >= 50)) {
        nudge(world, person.id, aggressor, { trust: -8, resentment: 10, friendship: -4 });
      }
    }
    if (input.kind === "opening" && input.openingId && (family || friend)) learnOpening(world, person.id, input.openingId);
  }
  world.society.news.push(item);
  if (world.society.news.length > 24) world.society.news.shift();
  return item;
}
