/**
 * The creator's bridge to the look model and the world: members from a household, projection to
 * the flat RenderLook, edits, validation and the write back on Done. Every call goes through the
 * look model (wornLook, editLook, validateLook, lookFromV1, setLook, setWearing, randomize, newLook).
 */
import { DEFAULT_APPEARANCE, type Frame } from "../sim/appearance";
import type { Agent, World } from "../sim/types";
import { addBondPerson } from "../sim/link";
import { ensureSociety } from "../sim/social/model";
import { setLook, setWearing } from "../sim/look/apply";
import { CATALOGUE } from "../sim/look/catalogue";
import { newLook } from "../sim/look/defaults";
import { editLook, type LookEdit } from "../sim/look/edit";
import { lookFromV1 } from "../sim/look/migrate";
import { wornLook } from "../sim/look/project";
import { randomize } from "../sim/look/random";
import { streamFrom } from "../sim/look/rand";
import type { RenderLook } from "../sim/look/render";
import type { Catalogue, LookV2, Occasion, RandomPart, Wearing } from "../sim/look/types";
import { validateLook, validateWearing } from "../sim/look/validate";
import type { Member } from "./contracts";

// ── the look model, through its real functions ─────────────────────────────

export function project(look: LookV2, wearing: Wearing, cat: Catalogue = CATALOGUE): RenderLook {
  return wornLook(look, wearing, cat);
}

export function edit(look: LookV2, e: LookEdit, cat: Catalogue = CATALOGUE): LookV2 {
  return editLook(look, e, cat);
}

/** Re-roll `parts`; `keep` are the padlocked parts, which survive even inside a wider part. */
export function shuffle(
  look: LookV2, parts: ReadonlySet<RandomPart>, at: Wearing, seed: number, cat: Catalogue = CATALOGUE, keep?: ReadonlySet<RandomPart>,
): LookV2 {
  return randomize(look, parts, at, cat, streamFrom(seed).next, true, keep);
}

export function freshLook(frame: Frame, seed: number, cat: Catalogue = CATALOGUE): LookV2 {
  return newLook(frame, cat, streamFrom(seed).next);
}

/** The member as the world gets it: look and wearing validated, the session's marks dropped. */
export function validated(member: Member, cat: Catalogue = CATALOGUE): Member {
  const look = validateLook(member.look, cat).value;
  const wearing = validateWearing(member.wearing, look);
  const { touched: _touched, ...rest } = member;
  void _touched;
  return { ...rest, look, wearing };
}

// ── members and the world ───────────────────────────────────────────────────

function splitName(name: string): { first: string; family: string } {
  const parts = name.trim().split(/\s+/);
  const first = parts.shift() ?? "";
  return { first, family: parts.join(" ") };
}

/** The agent's saved look, or one made from its flat appearance. */
export function lookOf(agent: Agent, cat: Catalogue = CATALOGUE): LookV2 {
  const own = (agent as Partial<Pick<Agent, "look">>).look;
  if (own) return structuredClone(own);
  let seed = 7;
  for (const ch of agent.id) seed = (seed * 31 + ch.charCodeAt(0)) >>> 0;
  return lookFromV1(agent.appearance, cat, streamFrom(seed).next);
}

export function memberOf(agent: Agent, cat: Catalogue = CATALOGUE): Member {
  const look = lookOf(agent, cat);
  const { first, family } = splitName(agent.name);
  const own = (agent as Partial<Pick<Agent, "wearing">>).wearing;
  const wearing = own ? { ...own } : { occasion: "everyday" as Occasion, outfit: look.outfits.everyday[0]?.id ?? "everyday-1" };
  return { agentId: agent.id, first, family, look, wearing };
}

/** The household's members as deep copies, in household order. */
export function membersOf(world: World, householdId: string, cat: Catalogue = CATALOGUE): Member[] {
  const home = world.households.find((h) => h.id === householdId);
  const ids = home?.memberIds ?? world.agents.filter((a) => a.householdId === householdId).map((a) => a.id);
  return ids
    .map((id) => world.agents.find((a) => a.id === id))
    .filter((a): a is Agent => !!a)
    .map((a) => memberOf(a, cat));
}

/** Give the agent its look and what it wears, through setLook/setWearing (the only writers of `agent.appearance`). */
export function dressAgent(agent: Agent, look: LookV2, wearing: Wearing, cat: Catalogue = CATALOGUE): void {
  setLook(agent, look, cat);
  setWearing(agent, wearing, cat);
}

function freeId(world: World, first: string): string {
  const base = first.toLowerCase().normalize("NFD").replace(/[^a-z0-9]+/g, "") || "person";
  let id = base;
  for (let n = 2; world.agents.some((a) => a.id === id); n++) id = `${base}-${n}`;
  return id;
}

/** A new resident of the household, standing beside `template`, wearing the member's look. */
export function addAgent(world: World, householdId: string, member: Member, cat: Catalogue = CATALOGUE): Agent | null {
  const home = world.households.find((h) => h.id === householdId);
  const template = world.agents.find((a) => a.householdId === householdId) ?? world.agents[0];
  if (!home || !template) return null;
  const copy = structuredClone(template);
  const offset = home.memberIds.length * 0.7;
  const agent: Agent = {
    ...copy,
    id: freeId(world, member.first),
    name: [member.first, member.family].filter(Boolean).join(" ") || "New person",
    role: "resident",
    householdId: home.id,
    homeChunkId: home.homeChunkId,
    x: template.x + 0.8 + offset * 0.2,
    z: template.z + 0.6,
    action: null,
    memory: [],
    socialCooldown: 0,
    thinkAt: 0,
    money: 0,
    appearance: { ...DEFAULT_APPEARANCE, frame: member.look.person.frame },
  };
  // What the template was made to wear is its own, not the newcomer's.
  delete agent.dressLock;
  delete agent.lastWorn;
  // Nor is what the template was in the middle of: its walk, queue, the bed or sofa it holds, the
  // food in its hand, its trip to work, its plans and mood. The newcomer starts with a free body.
  delete agent.channels;
  delete agent.queue;
  delete agent.hands;
  delete agent.carried;
  delete agent.commute;
  delete agent.goals;
  delete agent.emotion;
  delete agent.lastAct;
  delete agent.dawn;
  agent.story = template.story;
  world.agents.push(agent);
  addBondPerson(world, agent);
  home.memberIds.push(agent.id);
  for (const other of home.memberIds) {
    if (other === agent.id) continue;
    const [a, b] = [agent.id, other].sort();
    world.relationships.push({ a, b, affinity: 30, talks: 0 });
  }
  ensureSociety(world);
  dressAgent(agent, member.look, member.wearing, cat);
  return agent;
}

/**
 * Done: every member's look, what they wear and their name go to the world. Members without an
 * agent become new residents (returned, so the view can draw them).
 */
export function commitMembers(world: World, householdId: string, members: readonly Member[], cat: Catalogue = CATALOGUE): Agent[] {
  // 1. Prepare every member before anything is written: what each will wear is worked out (this
  //    is where a bad look throws), so one bad member cannot leave the others half changed.
  const plans = members.map((m) => {
    const wearing = validateWearing(m.wearing, m.look);
    wornLook(m.look, wearing, cat);
    return { m, agent: m.agentId ? world.agents.find((a) => a.id === m.agentId) : undefined };
  });

  // 2. Write. Should a write still fail, the members' looks and names, and the residents, homes
  //    and relationships added, are put back before the error goes on (a bond-graph entry for a
  //    newcomer may stay; it is harmless).
  const home = world.households.find((h) => h.id === householdId);
  const undo = plans.filter((p) => p.agent).map(({ agent }) => {
    const a = agent as unknown as Record<string, unknown>;
    const was = { look: a.look, wearing: a.wearing, appearance: a.appearance, name: a.name };
    return () => {
      for (const [k, v] of Object.entries(was)) {
        if (v === undefined) delete a[k];
        else a[k] = v;
      }
    };
  });
  const counts = { agents: world.agents.length, members: home?.memberIds.length ?? 0, relationships: world.relationships.length };
  const added: Agent[] = [];
  try {
    for (const { m, agent } of plans) {
      if (!agent) {
        const made = addAgent(world, householdId, m, cat);
        if (made) added.push(made);
        continue;
      }
      dressAgent(agent, m.look, m.wearing, cat);
      const name = [m.first.trim(), m.family.trim()].filter(Boolean).join(" ");
      if (name) agent.name = name;
    }
  } catch (error) {
    for (const put of undo) put();
    world.agents.length = counts.agents;
    if (home) home.memberIds.length = counts.members;
    world.relationships.length = counts.relationships;
    throw error;
  }
  return added;
}
