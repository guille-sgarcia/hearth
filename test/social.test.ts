import { describe, expect, it } from "vitest";
import { offerSocial } from "../src/sim/actions";
import { createWorld } from "../src/sim/world";
import { simulate } from "../src/sim/simulate";
import { deserializeWorld, serializeWorld } from "../src/sim/save";
import { affinityBetween } from "../src/sim/relationships";
import { chooseIntent } from "../src/sim/decisions";
import { answerOffer, socialMenu } from "../src/sim/social/offers";
import { seekBias } from "../src/sim/social/day";
import {
  bondWord,
  closeGroup,
  feelings,
  groupOf,
  isKin,
  nudge,
  postureOf,
  ringSlots,
  sharedGroup,
} from "../src/sim/social/model";
import type { Agent, World } from "../src/sim/types";

function world(): World {
  return createWorld(4);
}

function person(w: World, id: string): Agent {
  const agent = w.agents.find((item) => item.id === id);
  if (!agent) throw new Error(id);
  return agent;
}

function clear(w: World): void {
  for (const agent of w.agents) {
    agent.action = null;
    agent.queue = [];
  }
  for (const object of w.objects) if (object.occupantId) object.occupantId = null;
}

describe("directional relationships", () => {
  it("keeps every feeling different in each direction", () => {
    const w = world();
    const to = feelings(w, "jonah", "mira");
    const back = feelings(w, "mira", "jonah");
    for (const axis of ["friendship", "trust", "respect", "attraction", "familiarity", "closeness", "resentment"] as const) {
      expect(to[axis]).not.toBe(back[axis]);
    }
    nudge(w, "jonah", "mira", { friendship: 40, resentment: -100 });
    expect(feelings(w, "jonah", "mira").friendship).toBeGreaterThan(feelings(w, "mira", "jonah").friendship);
    expect(bondWord(feelings(w, "jonah", "mira"))).not.toBe(bondWord({ ...feelings(w, "jonah", "mira"), resentment: 80, friendship: 10 }));
  });

  it("names Mira and Jonah as siblings and nobody else in the house", () => {
    const w = world();
    expect(isKin(w, "mira", "jonah", "sibling")).toBe(true);
    expect(isKin(w, "adele", "ren")).toBe(false);
    expect(isKin(w, "mira", "adele")).toBe(false);
  });
});

describe("social menu", () => {
  it("changes with feelings, mood, place, and what both people are doing", () => {
    const w = world();
    clear(w);
    const mira = person(w, "mira");
    const jonah = person(w, "jonah");
    mira.x = 28;
    mira.z = 8;
    jonah.x = 29;
    jonah.z = 8;
    nudge(w, "mira", "jonah", { friendship: -100, trust: -100, familiarity: -100, closeness: -100, resentment: -100, attraction: -100 });
    nudge(w, "jonah", "mira", { friendship: -100, trust: -100, familiarity: -100, closeness: -100, resentment: -100, attraction: -100 });
    const distant = socialMenu(w, mira, jonah).offers.map((item) => item.id);
    expect(distant).toContain("chat");
    expect(distant).not.toContain("confide");
    expect(distant).not.toContain("fond");

    nudge(w, "mira", "jonah", { friendship: 70, trust: 70, familiarity: 40, closeness: 40, respect: 40 });
    nudge(w, "jonah", "mira", { trust: 60, friendship: 50, familiarity: 40, closeness: 80, resentment: -100 });
    mira.x = 8;
    mira.z = 8;
    jonah.x = 9;
    jonah.z = 8;
    const home = socialMenu(w, mira, jonah).offers.map((item) => item.id);
    expect(home).toContain("confide");

    jonah.needs = { hunger: 10, energy: 90, social: 40, purpose: 80 };
    jonah.action = { type: "use", objectId: "ash-table", verb: "eat", clip: "eat", remaining: 6, stage: "hold", label: "Eat" };
    const eating = socialMenu(w, mira, jonah);
    expect(eating.note).toContain("Hungry");
    expect(eating.note).toContain("Eating");
    expect(eating.offers.map((item) => item.id)).toContain("meal");
    expect(eating.offers.map((item) => item.id)).toContain("walk");

    jonah.action = { type: "use", objectId: "ash-bed", verb: "sleep", clip: "sleep", remaining: 20, stage: "hold" };
    jonah.needs.energy = 10;
    expect(socialMenu(w, mira, jonah).offers).toEqual([]);
  });
});

describe("accept, refuse, and change", () => {
  it("refuses a distant chat, accepts a warm one, and changes a walk into staying", () => {
    const w = world();
    clear(w);
    const mira = person(w, "mira");
    const ren = person(w, "ren");
    mira.x = 28;
    mira.z = 8;
    ren.x = 29;
    ren.z = 8.2;
    ren.needs = { hunger: 80, energy: 80, social: 90, purpose: 80 };
    nudge(w, "ren", "mira", { friendship: -100, resentment: -20 });
    expect(answerOffer(w, mira, ren, "chat").kind).toBe("refuse");

    nudge(w, "ren", "mira", { friendship: 80 });
    expect(answerOffer(w, mira, ren, "chat").kind).toBe("accept");

    ren.action = { type: "use", objectId: "ash-sofa", verb: "sit", clip: "sit", remaining: 20, stage: "hold", label: "Sit" };
    const changed = answerOffer(w, mira, ren, "walk");
    expect(changed.kind).toBe("change");
    if (changed.kind === "change") expect(changed.offerId).toBe("sit");
  });

  it("keeps a seated person in the chair when they accept", () => {
    const w = world();
    clear(w);
    const mira = person(w, "mira");
    const adele = person(w, "adele");
    const sofa = w.objects.find((object) => object.id === "ash-sofa")!;
    adele.x = sofa.useX;
    adele.z = sofa.useZ;
    adele.action = { type: "use", objectId: sofa.id, verb: "sit", clip: "sit", remaining: 30, stage: "hold", label: "Sit" };
    sofa.occupantId = adele.id;
    mira.x = sofa.x + 1.2;
    mira.z = sofa.z;
    nudge(w, "adele", "mira", { friendship: 70, resentment: -40 });
    const before = { x: adele.x, z: adele.z };
    offerSocial(w, mira, adele.id, "chat");
    expect(adele.action?.type).toBe("use");
    expect(postureOf(adele)).toBe("sit");
    expect(sharedGroup(w, mira.id, adele.id)?.mode).toBe("sit");
    // Before the morning trip. A shift would stand her up; the chat should not.
    w.clock.minute = 3 * 60;
    simulate(w, 1.2);
    expect(adele.x).toBeCloseTo(before.x, 5);
    expect(adele.z).toBeCloseTo(before.z, 5);
    expect(adele.action?.type).toBe("use");
    expect(groupOf(w, adele.id)?.memberIds).toContain("mira");
  });

  it("lets a walker keep walking while the talk goes on", () => {
    const w = world();
    clear(w);
    const mira = person(w, "mira");
    const jonah = person(w, "jonah");
    mira.x = 28;
    mira.z = 8;
    jonah.x = 30;
    jonah.z = 8;
    jonah.action = { type: "go", waypoints: [{ x: 34, z: 8 }], next: { type: "idle" }, stuck: 0 };
    nudge(w, "jonah", "mira", { friendship: 70, resentment: -40 });
    const reply = answerOffer(w, mira, jonah, "chat");
    expect(reply.kind).toBe("change");
    offerSocial(w, mira, jonah.id, "chat");
    expect(jonah.action?.type).toBe("go");
    expect(sharedGroup(w, mira.id, jonah.id)?.mode).toBe("walk");
    simulate(w, 0.6);
    expect(["go", "talk"]).toContain(jonah.action?.type);
  });
});

describe("conversation groups", () => {
  it("shares a center and shifts the ring when someone joins or leaves", () => {
    const center = { x: 10, z: 4 };
    const pair = ringSlots(center, ["mira", "jonah"]);
    const three = ringSlots(center, ["mira", "jonah", "ren"]);
    expect(pair).toHaveLength(2);
    expect(three).toHaveLength(3);
    for (const slot of three) {
      expect(Math.hypot(slot.x - center.x, slot.z - center.z)).toBeCloseTo(0.95, 5);
    }
    expect(three.find((slot) => slot.id === "mira")).not.toEqual(pair.find((slot) => slot.id === "mira"));

    const w = world();
    clear(w);
    const mira = person(w, "mira");
    const jonah = person(w, "jonah");
    const ren = person(w, "ren");
    mira.x = 28;
    mira.z = 8;
    jonah.x = 29.1;
    jonah.z = 8;
    ren.x = 28.4;
    ren.z = 11;
    for (const id of ["jonah", "ren"] as const) {
      nudge(w, id, "mira", { friendship: 80, resentment: -50 });
      nudge(w, "mira", id, { friendship: 70, resentment: -50 });
    }
    nudge(w, "jonah", "ren", { friendship: 70, resentment: -40 });
    offerSocial(w, mira, jonah.id, "chat");
    const group = sharedGroup(w, "mira", "jonah");
    expect(group).toBeTruthy();
    const before = group!.slots.map((slot) => ({ ...slot }));
    offerSocial(w, ren, mira.id, "join");
    const after = groupOf(w, "mira");
    expect(after?.memberIds).toEqual(expect.arrayContaining(["mira", "jonah", "ren"]));
    expect(after!.slots.find((slot) => slot.id === "mira")).not.toEqual(before.find((slot) => slot.id === "mira"));
    const renAt = { x: ren.x, z: ren.z };
    simulate(w, 1.5);
    const moved = Math.hypot(ren.x - renAt.x, ren.z - renAt.z) > 0.05 || ren.action?.type === "go" || jonah.action?.type === "go";
    expect(moved).toBe(true);
    offerSocial(w, ren, mira.id, "leave");
    expect(groupOf(w, "ren")).toBeUndefined();
    expect(groupOf(w, "mira")?.memberIds).not.toContain("ren");
    expect(groupOf(w, "mira")?.slots).toHaveLength(2);
  });
});

describe("news and reputation", () => {
  it("carries a fight to the family and not to a stranger", () => {
    const w = world();
    clear(w);
    const adele = person(w, "adele");
    const mira = person(w, "mira");
    adele.x = 28;
    adele.z = 8;
    mira.x = 29;
    mira.z = 8;
    nudge(w, "mira", "adele", { resentment: 55, friendship: 20, closeness: 10, trust: 20 });
    nudge(w, "adele", "mira", { resentment: 20, friendship: 30 });
    const trust = feelings(w, "jonah", "adele").trust;
    offerSocial(w, adele, mira.id, "argue");
    const news = w.society.news.find((item) => item.kind === "fight");
    expect(news?.heardBy).toContain("jonah");
    expect(news?.heardBy).not.toContain("ren");
    expect(feelings(w, "jonah", "adele").trust).toBeLessThan(trust);
    expect(person(w, "jonah").memory.some((item) => item.text.includes("had it out"))).toBe(true);
  });

  it("lets a friend introduce an opening without touching money", () => {
    const w = world();
    clear(w);
    const jonah = person(w, "jonah");
    const mira = person(w, "mira");
    const adele = person(w, "adele");
    jonah.x = 28;
    jonah.z = 8;
    mira.x = 29;
    mira.z = 8;
    nudge(w, "mira", "jonah", { trust: 70, friendship: 60, resentment: -40 });
    nudge(w, "jonah", "adele", { friendship: 80 });
    const economy = JSON.stringify(w.economy);
    const purse = mira.money;
    offerSocial(w, jonah, mira.id, "opening:harbor-hands");
    expect(w.society.openings.find((item) => item.id === "harbor-hands")?.knownBy).toEqual(expect.arrayContaining(["jonah", "mira", "adele"]));
    expect(w.society.news.some((item) => item.kind === "opening" && item.heardBy.includes("adele"))).toBe(true);
    expect(JSON.stringify(w.economy)).toBe(economy);
    expect(mira.money).toBe(purse);
    expect(adele.action?.type === "shift").toBe(false);

    adele.x = 31;
    adele.z = 8;
    const ren = person(w, "ren");
    ren.x = 32;
    ren.z = 8;
    nudge(w, "adele", "ren", { friendship: 55, trust: 40 });
    nudge(w, "ren", "adele", { trust: 50, friendship: 40, resentment: -30 });
    expect(socialMenu(w, adele, ren).offers.some((item) => item.id === "opening:harbor-hands")).toBe(true);
    offerSocial(w, adele, ren.id, "opening:harbor-hands");
    expect(w.society.openings.find((item) => item.id === "harbor-hands")?.knownBy).toContain("ren");
    expect(JSON.stringify(w.economy)).toBe(economy);
  });
});

describe("the next day", () => {
  it("turns a refused invite into a different offer and a cooler approach", () => {
    const w = world();
    clear(w);
    const jonah = person(w, "jonah");
    const ren = person(w, "ren");
    const mira = person(w, "mira");
    jonah.x = 28;
    jonah.z = 8;
    ren.x = 30;
    ren.z = 8;
    mira.x = 26;
    mira.z = 8;
    for (const agent of w.agents) {
      agent.needs = { hunger: 90, energy: 90, social: 90, purpose: 90 };
      agent.socialCooldown = 40;
      if (agent.id !== "jonah" && agent.id !== "ren" && agent.id !== "mira") {
        agent.x = 80;
        agent.z = 20;
        agent.action = { type: "use", objectId: "ash-bed", verb: "sleep", clip: "sleep", remaining: 30, stage: "hold" };
      }
    }
    jonah.needs.social = 12;
    jonah.socialCooldown = 0;
    feelings(w, "ren", "jonah").friendship = 10;
    feelings(w, "ren", "jonah").resentment = 0;
    feelings(w, "ren", "jonah").closeness = 8;
    const friendship = feelings(w, "ren", "jonah").friendship;
    const before = seekBias(w, "jonah", "ren");
    expect(answerOffer(w, jonah, ren, "walk").kind).toBe("refuse");
    offerSocial(w, jonah, ren.id, "walk");
    expect(feelings(w, "ren", "jonah").friendship).toBeLessThan(friendship);
    expect(feelings(w, "ren", "jonah").resentment).toBeGreaterThan(0);
    expect(socialMenu(w, jonah, ren).offers.some((item) => item.id === "walk")).toBe(true);

    w.clock.day += 1;
    jonah.socialCooldown = 0;
    const tomorrow = socialMenu(w, jonah, ren);
    expect(tomorrow.offers.some((item) => item.id === "walk")).toBe(false);
    expect(tomorrow.offers.some((item) => item.id === "chat" && item.label === "A short word")).toBe(true);
    expect(seekBias(w, "jonah", "ren")).toBeLessThan(before);
    expect(answerOffer(w, jonah, ren, "walk").kind).toBe("change");
    expect(chooseIntent(w, jonah)).toMatchObject({ type: "seek", partnerId: "mira" });
  });

  it("makes yesterday's conversation pull those two together", () => {
    const w = world();
    clear(w);
    const mira = person(w, "mira");
    const jonah = person(w, "jonah");
    mira.x = 28;
    mira.z = 8;
    jonah.x = 29;
    jonah.z = 8;
    nudge(w, "jonah", "mira", { friendship: 70, resentment: -40 });
    nudge(w, "mira", "jonah", { friendship: 60, resentment: -30 });
    offerSocial(w, mira, jonah.id, "chat");
    const group = sharedGroup(w, "mira", "jonah");
    expect(group).toBeTruthy();
    closeGroup(w, group!.id);
    const sameDay = seekBias(w, "mira", "jonah");
    w.clock.day += 1;
    expect(seekBias(w, "mira", "jonah")).toBeGreaterThan(sameDay);
  });

  it("still carries a fight to the family, who keep their distance the next day", () => {
    const w = world();
    clear(w);
    const adele = person(w, "adele");
    const mira = person(w, "mira");
    adele.x = 28;
    adele.z = 8;
    mira.x = 29;
    mira.z = 8;
    nudge(w, "mira", "adele", { resentment: 55, friendship: 20, closeness: 10, trust: 20 });
    const before = seekBias(w, "jonah", "adele");
    offerSocial(w, adele, mira.id, "argue");
    expect(w.society.news.some((item) => item.kind === "fight" && item.heardBy.includes("jonah"))).toBe(true);
    expect(isKin(w, "jonah", "mira", "sibling")).toBe(true);
    w.clock.day += 1;
    expect(seekBias(w, "jonah", "adele")).toBeLessThan(before);
  });
});

describe("social save", () => {
  it("round-trips feelings, family, and an opening someone has learned", () => {
    const w = world();
    feelings(w, "mira", "jonah").friendship = 91;
    feelings(w, "mira", "jonah").resentment = 3;
    offerSocial(w, person(w, "jonah"), "mira", "opening:harbor-hands");
    const raw = serializeWorld(w, "2026-12-07T00:00:00.000Z");
    const loaded = deserializeWorld(raw);
    expect(feelings(loaded, "mira", "jonah").friendship).toBe(91);
    expect(feelings(loaded, "jonah", "mira").friendship).not.toBe(91);
    expect(isKin(loaded, "mira", "jonah")).toBe(true);
    expect(loaded.society.openings.find((item) => item.id === "harbor-hands")?.knownBy).toContain("mira");
    expect(affinityBetween(loaded, "mira", "jonah")).toBe(affinityBetween(w, "mira", "jonah"));
  });
});
