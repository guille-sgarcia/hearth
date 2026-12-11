import { describe, expect, it } from "vitest";
import { offerSocial } from "../src/sim/actions";
import { chooseIntent } from "../src/sim/decisions";
import { isGuest } from "../src/sim/households";
import { insideClosedHouse, pointBlocked } from "../src/sim/layout";
import { simulate } from "../src/sim/simulate";
import { answerOffer, socialMenu } from "../src/sim/social/offers";
import { createWorld } from "../src/sim/world";
import type { Agent, World } from "../src/sim/types";

function person(world: World, id: string): Agent {
  const agent = world.agents.find((item) => item.id === id);
  if (!agent) throw new Error(id);
  return agent;
}

function doing(agent: Agent): string {
  return agent.action?.type ?? "still";
}

function know(world: World, a: string, b: string, affinity: number): void {
  const [lo, hi] = a < b ? [a, b] : [b, a];
  const rel = world.relationships.find((item) => item.a === lo && item.b === hi);
  if (rel) rel.affinity = affinity;
  else world.relationships.push({ a: lo, b: hi, affinity, talks: 1 });
}

function park(world: World): void {
  for (const agent of world.agents) {
    agent.action = null;
    agent.queue = [];
    agent.channels = undefined;
    if (agent.id === "mira" || agent.id === "nia") continue;
    agent.x = 80;
    agent.z = 20;
    agent.needs = { hunger: 92, energy: 92, social: 92, purpose: 92 };
    agent.motives = { fun: 92, hygiene: 92, comfort: 92 };
    agent.socialCooldown = 400;
    agent.thinkAt = 1e9;
  }
}

describe("asking a neighbor in", () => {
  it("asks in someone the household knows, and not someone it does not", () => {
    const world = createWorld(4);
    park(world);
    const mira = person(world, "mira");
    const nia = person(world, "nia");
    const jonah = person(world, "jonah");
    mira.x = 10;
    mira.z = 6;
    nia.x = 10;
    nia.z = 2.2;
    nia.action = null;
    jonah.x = 12;
    jonah.z = 6;

    expect(socialMenu(world, mira, nia).offers.map((item) => item.id)).not.toContain("ask-in");
    expect(answerOffer(world, mira, nia, "ask-in").kind).toBe("refuse");
    expect(offerSocial(world, mira, nia.id, "ask-in")).toBe("Nia is not asked in.");
    expect(isGuest(world, "nia", "ash")).toBe(false);

    know(world, "mira", "nia", 20);
    expect(socialMenu(world, mira, jonah).offers.map((item) => item.id)).not.toContain("ask-in");
    expect(socialMenu(world, mira, nia).offers).toContainEqual({ id: "ask-in", label: "Ask in" });
    expect(offerSocial(world, mira, nia.id, "ask-in")).toBe("Nia comes in.");
    expect(isGuest(world, "nia", "ash")).toBe(true);
    expect(doing(nia)).toBe("go");

    nia.x = 6.55;
    nia.z = 4.15;
    nia.needs = { hunger: 12, energy: 90, social: 90, purpose: 90 };
    nia.socialCooldown = 400;
    nia.action = null;
    const intent = chooseIntent(world, nia);
    expect(intent).toMatchObject({ type: "eat" });
    if (intent.type === "eat") {
      const piece = world.objects.find((object) => object.id === intent.objectId);
      expect(piece?.chunkId).toBe("ash-house");
    }
  });

  it("ends the visit when they leave and does not leave them inside", () => {
    const world = createWorld(4);
    park(world);
    const mira = person(world, "mira");
    const nia = person(world, "nia");
    know(world, "mira", "nia", 20);
    mira.x = 14;
    mira.z = 10;
    nia.x = 10;
    nia.z = 5;
    nia.needs = { hunger: 92, energy: 92, social: 92, purpose: 92 };
    nia.motives = { fun: 92, hygiene: 92, comfort: 92 };
    nia.socialCooldown = 400;
    nia.thinkAt = 1e9;
    nia.action = null;
    expect(offerSocial(world, mira, nia.id, "ask-in")).toBe("Nia comes in.");
    expect(isGuest(world, "nia", "ash")).toBe(true);

    offerSocial(world, nia, mira.id, "leave");
    expect(isGuest(world, "nia", "ash")).toBe(false);
    expect(doing(nia)).toBe("go");

    let left = false;
    for (let step = 0; step < 80 && !left; step += 1) {
      simulate(world, 0.5);
      left = insideClosedHouse(nia.x, nia.z)?.id !== "ash-house";
    }
    expect(left).toBe(true);
    expect(pointBlocked(nia.x, nia.z)).toBe(false);
    expect(doing(nia)).not.toBe("ride");
  });
});
