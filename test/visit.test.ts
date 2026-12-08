import { describe, expect, it } from "vitest";
import { offerSocial } from "../src/sim/actions";
import { chooseIntent } from "../src/sim/decisions";
import { insideClosedHouse, pointBlocked } from "../src/sim/layout";
import { deserializeWorld, serializeWorld } from "../src/sim/save";
import { simulate } from "../src/sim/simulate";
import { feelings } from "../src/sim/social/model";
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

function park(world: World, keep: string): void {
  for (const agent of world.agents) {
    agent.action = null;
    agent.queue = [];
    agent.channels = undefined;
    if (agent.id === keep) continue;
    agent.x = agent.id === "mira" ? 14 : 80;
    agent.z = agent.id === "mira" ? 10 : 20;
    agent.needs = { hunger: 92, energy: 92, social: 92, purpose: 92 };
    agent.motives = { fun: 92, hygiene: 92, comfort: 92 };
    agent.socialCooldown = 400;
    agent.thinkAt = 1e9;
  }
}

describe("asking a neighbor in", () => {
  it("asks in someone the household knows, and not someone it does not", () => {
    const world = createWorld(4);
    park(world, "nia");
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
    expect(nia.visit).toBeUndefined();

    feelings(world, "mira", "nia").familiarity = 28;
    expect(socialMenu(world, mira, jonah).offers.map((item) => item.id)).not.toContain("ask-in");
    expect(socialMenu(world, mira, nia).offers).toContainEqual({ id: "ask-in", label: "Ask in" });
    expect(offerSocial(world, mira, nia.id, "ask-in")).toBe("Nia comes in.");
    expect(nia.visit).toEqual({ homeChunkId: "ash-house" });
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
    park(world, "nia");
    const mira = person(world, "mira");
    const nia = person(world, "nia");
    feelings(world, "mira", "nia").familiarity = 28;
    mira.x = 14;
    mira.z = 10;
    nia.x = 10;
    nia.z = 5;
    nia.visit = { homeChunkId: "ash-house" };
    nia.needs = { hunger: 92, energy: 92, social: 92, purpose: 92 };
    nia.motives = { fun: 92, hygiene: 92, comfort: 92 };
    nia.socialCooldown = 400;
    nia.thinkAt = 1e9;
    nia.action = null;

    offerSocial(world, nia, mira.id, "leave");
    expect(doing(nia)).toBe("go");
    expect(nia.visit?.homeChunkId).toBe("ash-house");

    let left = false;
    for (let step = 0; step < 80 && !left; step += 1) {
      simulate(world, 0.5);
      left = insideClosedHouse(nia.x, nia.z)?.id !== "ash-house";
    }
    expect(left).toBe(true);
    expect(nia.visit).toBeUndefined();
    expect(pointBlocked(nia.x, nia.z)).toBe(false);
    expect(doing(nia)).not.toBe("ride");

    nia.visit = { homeChunkId: "ash-house" };
    const loaded = deserializeWorld(serializeWorld(world, "2026-12-08T00:00:00.000Z"));
    expect(person(loaded, "nia").visit).toEqual({ homeChunkId: "ash-house" });
  });
});
