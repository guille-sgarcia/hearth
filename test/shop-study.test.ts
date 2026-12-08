import { describe, expect, it } from "vitest";
import { beginIntent } from "../src/sim/actions";
import { chooseIntent } from "../src/sim/decisions";
import { insideClosedHouse } from "../src/sim/layout";
import { purseMarks } from "../src/sim/link";
import { operateShop, shopHourlyMarks, shopOpen, SHOP_KEEPER_ID } from "../src/sim/lane-shop";
import { deserializeWorld, serializeWorld } from "../src/sim/save";
import { simulate } from "../src/sim/simulate";
import { inTrainingRoom, practiceSkill, readingSkill, SKILL_FADE_PER_MINUTE, SKILL_GAIN_PER_MINUTE, STUDENT_ID, TRAINING_ROOM } from "../src/sim/study";
import { createWorld } from "../src/sim/world";
import { workSiteById } from "../src/sim/workplaces";

function settled(world: ReturnType<typeof createWorld>, id: string) {
  const agent = world.agents.find((item) => item.id === id);
  if (!agent) throw new Error(id);
  agent.needs = { hunger: 92, energy: 92, social: 92, purpose: 95 };
  agent.motives = { fun: 92, hygiene: 92, comfort: 92 };
  agent.socialCooldown = 40;
  agent.action = null;
  agent.thinkAt = 0;
  return agent;
}

describe("Ellison stall", () => {
  it("pays its keeper while the player and the keeper are in the house", () => {
    const world = createWorld(1);
    const mira = world.agents.find((agent) => agent.id === "mira")!;
    const jonah = world.agents.find((agent) => agent.id === "jonah")!;
    mira.x = 8;
    mira.z = 6;
    jonah.x = 10;
    jonah.z = 8;
    expect(insideClosedHouse(mira.x, mira.z)?.id).toBe("ash-house");
    expect(insideClosedHouse(jonah.x, jonah.z)?.id).toBe("ash-house");
    expect(shopOpen(world.clock.minute)).toBe(true);
    expect(workSiteById("ellison-stall")?.name).toBe("Ellison stall");

    const before = purseMarks(world);
    const paid = operateShop(world, 60);
    expect(paid).toBe(shopHourlyMarks());
    expect(shopHourlyMarks()).toBe(3);
    expect(purseMarks(world)).toBe(before + paid);
    expect(jonah.money).toBe(before + paid);
    expect(mira.money).toBe(before + paid);
    expect(mira.x).toBe(8);
    expect(jonah.x).toBe(10);
    expect(jonah.memory.some((item) => item.text === "The Ellison stall paid 3 marks")).toBe(true);

    world.clock.minute = 22 * 60;
    expect(shopOpen(world.clock.minute)).toBe(false);
    expect(operateShop(world, 90)).toBe(0);
    expect(purseMarks(world)).toBe(before + paid);
  });

  it("banks stall time on the play clock without walking the player out of the house", () => {
    const world = createWorld(1);
    const mira = world.agents.find((agent) => agent.id === "mira")!;
    const jonah = world.agents.find((agent) => agent.id === "jonah")!;
    mira.x = 8;
    mira.z = 6;
    jonah.x = 10;
    jonah.z = 8;
    jonah.action = { type: "talk", partnerId: "mira", remaining: 500 };
    simulate(world, 2);
    expect(world.shopBank).toBeCloseTo(3 * 60, 5);
    expect(purseMarks(world)).toBe(40);
    expect(insideClosedHouse(mira.x, mira.z)?.id).toBe("ash-house");
    expect(jonah.x).toBe(10);
  });

  it("sends the keeper to the stall when nothing more urgent is waiting", () => {
    const world = createWorld(3);
    const jonah = settled(world, SHOP_KEEPER_ID);
    jonah.x = 10;
    jonah.z = 8;
    expect(chooseIntent(world, jonah)).toEqual({ type: "tend" });
    beginIntent(world, jonah, { type: "tend" });
    expect(jonah.action?.type).toBe("go");
    if (jonah.action?.type !== "go") return;
    const last = jonah.action.waypoints[jonah.action.waypoints.length - 1];
    const stall = workSiteById("ellison-stall")!;
    expect(last).toBeTruthy();
    expect(Math.hypot(last!.x - stall.useX, last!.z - stall.useZ)).toBeLessThan(1.5);
  });
});

describe("reading room", () => {
  it("sends the student to the bookcase and raises the page tick only while they are there", () => {
    const world = createWorld(4);
    const adele = settled(world, STUDENT_ID);
    const sofa = world.objects.find((object) => object.id === "ash-sofa");
    if (sofa?.occupantId === adele.id) sofa.occupantId = null;
    adele.x = 12;
    adele.z = 6;
    expect(inTrainingRoom(adele)).toBe(false);
    expect(chooseIntent(world, adele)).toEqual({ type: "study" });
    beginIntent(world, adele, { type: "study" });
    expect(adele.action).toMatchObject({
      type: "go",
      next: { type: "use", objectId: TRAINING_ROOM.objectId, clip: "read" },
    });

    adele.x = TRAINING_ROOM.x;
    adele.z = TRAINING_ROOM.z;
    practiceSkill(world, 10);
    const learned = readingSkill(adele);
    expect(learned?.part).toBe("page");
    expect(learned?.tick).toBeCloseTo(10 * SKILL_GAIN_PER_MINUTE, 5);

    const mira = world.agents.find((agent) => agent.id === "mira")!;
    mira.x = TRAINING_ROOM.x;
    mira.z = TRAINING_ROOM.z;
    practiceSkill(world, 5);
    expect(mira.skills).toBeUndefined();
    expect(readingSkill(adele)?.tick).toBeCloseTo(15, 5);

    adele.x = 28;
    adele.z = 1;
    expect(inTrainingRoom(adele)).toBe(false);
    practiceSkill(world, 10);
    const faded = readingSkill(adele)?.tick ?? 0;
    expect(faded).toBeCloseTo(15 - 10 * SKILL_FADE_PER_MINUTE, 5);
    expect(15 - faded).toBeLessThan(10 * SKILL_GAIN_PER_MINUTE);

    practiceSkill(world, 10_000);
    expect(readingSkill(adele)?.tick).toBe(0);
    adele.x = TRAINING_ROOM.x;
    adele.z = TRAINING_ROOM.z;
    practiceSkill(world, 250);
    expect(readingSkill(adele)?.tick).toBe(100);
  });

  it("keeps the stall bank and the page tick in a save", () => {
    const world = createWorld(5);
    const adele = world.agents.find((agent) => agent.id === STUDENT_ID)!;
    adele.x = TRAINING_ROOM.x;
    adele.z = TRAINING_ROOM.z;
    practiceSkill(world, 6);
    operateShop(world, 20);
    const raw = serializeWorld(world, "2026-12-07T00:00:00.000Z");
    const loaded = deserializeWorld(raw);
    expect(loaded.shopBank).toBeCloseTo(world.shopBank ?? 0, 5);
    expect(readingSkill(loaded.agents.find((agent) => agent.id === STUDENT_ID)!)).toEqual(
      readingSkill(adele),
    );

    const parsed = JSON.parse(raw) as {
      world: { shopBank: number; agents: { id: string; skills?: { id: string; part: string; tick: number }[] }[] };
    };
    parsed.world.shopBank = -8;
    const student = parsed.world.agents.find((agent) => agent.id === STUDENT_ID);
    if (!student) throw new Error("student missing");
    student.skills = [
      { id: "reading", part: "page", tick: 4 },
      { id: "sword", part: "edge", tick: 9 },
    ];
    const cleaned = deserializeWorld(JSON.stringify(parsed));
    expect(cleaned.shopBank).toBe(0);
    expect(cleaned.agents.find((agent) => agent.id === STUDENT_ID)?.skills).toEqual([
      { id: "reading", part: "page", tick: 4 },
    ]);
  });
});
