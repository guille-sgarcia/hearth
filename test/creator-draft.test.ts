import { describe, expect, it } from "vitest";
import { commitMembers, membersOf, project } from "../src/creator/draft";
import { lookFromV1 } from "../src/sim/look/migrate";
import { CATALOGUE } from "../src/sim/look/catalogue";
import { createSession } from "../src/creator/session";
import { createWorld } from "../src/sim/world";
import { simulate } from "../src/sim/simulate";
import { V1_KEYS } from "../src/sim/look/render";
import { normalizeAppearance, randomAppearance } from "../src/sim/appearance";
import { streamFrom } from "../src/sim/look/rand";
import { bondTitle, noteMeeting } from "../src/sim/link";
import { STYLED_LOOKS } from "../src/sim/look/presets/styled";
import { deserializeWorld, serializeWorld } from "../src/sim/save";

const pickV1 = (o: object) => Object.fromEntries(V1_KEYS.map((k) => [k, (o as Record<string, unknown>)[k]]));

describe("creator draft", () => {
  it("takes the household's members as deep copies, in order", () => {
    const world = createWorld(1);
    const members = membersOf(world, "ash");
    const home = world.households.find((h) => h.id === "ash")!;
    expect(members.map((m) => m.agentId)).toEqual(home.memberIds);
    const mira = members.find((m) => m.agentId === "mira")!;
    expect(mira.first).toBe("Mira");
    expect(mira.family).toBe("Ellison");
    expect(mira.wearing.occasion).toBe("everyday");
    mira.look.person.shape.weight = 0.99;
    expect(world.agents.find((a) => a.id === "mira")!.appearance.weight).not.toBe(0.99);
  });

  it("an untouched member projects to the look the person has now", () => {
    const world = createWorld(1);
    for (const m of membersOf(world, "ash")) {
      const agent = world.agents.find((a) => a.id === m.agentId)!;
      expect(pickV1(project(m.look, m.wearing))).toEqual(pickV1(normalizeAppearance(agent.appearance)));
    }
  });

  it("the creator's projection round-trips v1 looks", () => {
    const rng = streamFrom(11);
    for (let i = 0; i < 60; i++) {
      const a = normalizeAppearance(randomAppearance(rng.next));
      const look = lookFromV1(a, CATALOGUE, rng.next);
      expect(pickV1(project(look, { occasion: "everyday", outfit: "everyday-1" }))).toEqual(pickV1(a));
    }
  });

  it("Done writes looks and names back and adds new people who then live in the world", () => {
    const world = createWorld(1);
    const session = createSession(membersOf(world, "ash"));
    session.dispatch({ t: "edit", edit: { k: "shape", key: "muscle", value: 0.93 } });
    session.dispatch({ t: "name", family: "Ellison-Moor" });
    session.dispatch({ t: "member", op: "add" });
    session.dispatch({ t: "name", first: "Wren" });
    const before = world.agents.length;
    const added = commitMembers(world, "ash", session.commit());
    expect(added.length).toBe(1);
    expect(world.agents.length).toBe(before + 1);
    const mira = world.agents.find((a) => a.id === "mira")!;
    expect(mira.appearance.muscle).toBe(0.93);
    expect(mira.name).toBe("Mira Ellison-Moor");
    const wren = added[0];
    expect(wren.name.startsWith("Wren")).toBe(true);
    expect(wren.role).toBe("resident");
    expect(world.households.find((h) => h.id === "ash")!.memberIds).toContain(wren.id);
    // The world keeps running with them in it.
    for (let i = 0; i < 200; i++) simulate(world, 0.05);
    expect(world.agents.find((a) => a.id === wren.id)).toBeTruthy();
  });

  it("a new resident joins the bond graph, survives save/load and starts with no dress lock", () => {
    const world = createWorld(1);
    const player = world.agents.find((a) => a.role === "player") ?? world.agents[0];
    player.dressLock = 3444;
    player.lastWorn = { party: "party-1" };
    const session = createSession(membersOf(world, "ash"));
    session.dispatch({ t: "member", op: "add" });
    session.dispatch({ t: "name", first: "Sam" });
    const [sam] = commitMembers(world, "ash", session.commit());
    expect(sam.dressLock).toBeUndefined();
    expect(sam.lastWorn).toBeUndefined();
    expect(() => bondTitle(world, player.id, sam.id)).not.toThrow();
    expect(() => noteMeeting(world, sam.id, player.id)).not.toThrow();
    const loaded = deserializeWorld(serializeWorld(world));
    expect(() => bondTitle(loaded, player.id, sam.id)).not.toThrow();
    // A save made before the fix (the resident missing from the graph) is repaired on load.
    const broken = JSON.parse(serializeWorld(world));
    const city = broken.world?.bondCity ?? broken.bondCity;
    city.people = city.people.filter((p: { id: string }) => p.id !== sam.id);
    const repaired = deserializeWorld(JSON.stringify(broken));
    expect(repaired.bondCity.people.some((p) => p.id === sam.id)).toBe(true);
  });

  it("switching frame keeps the outfits of occasions a styled look changed", () => {
    const world = createWorld(1);
    const session = createSession(membersOf(world, "ash"));
    const wedding = STYLED_LOOKS.find((s) => s.id === "styled.wedding-guest")!;
    session.dispatch({ t: "edit", edit: { k: "styled", styled: wedding, where: "all" } });
    const before = session.draft().members[session.draft().view.member].look;
    const frame = before.person.frame === "feminine" ? "masculine" : "feminine";
    session.dispatch({ t: "edit", edit: { k: "frame", frame, touched: session.touched() } });
    const after = session.draft().members[session.draft().view.member].look;
    expect(after.outfits.formal).toEqual(before.outfits.formal);
    expect(after.outfits.party).toEqual(before.outfits.party);
    expect(after.outfits.everyday).not.toEqual(before.outfits.everyday);
  });

  it("Cancel (no commit) leaves the world untouched", () => {
    const world = createWorld(1);
    const snapshot = JSON.stringify(world.agents.map((a) => [a.name, a.appearance]));
    const session = createSession(membersOf(world, "ash"));
    session.dispatch({ t: "edit", edit: { k: "shape", key: "height", value: 0.1 } });
    session.dispatch({ t: "member", op: "add" });
    expect(JSON.stringify(world.agents.map((a) => [a.name, a.appearance]))).toBe(snapshot);
  });
});
