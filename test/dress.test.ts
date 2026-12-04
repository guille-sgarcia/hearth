import { describe, expect, it } from "vitest";
import { cancelAction, progressAction } from "../src/sim/actions";
import { changeInto, occasionFor, redress } from "../src/sim/dress";
import { setLook } from "../src/sim/look/apply";
import { CATALOGUE } from "../src/sim/look/catalogue";
import { editLook } from "../src/sim/look/edit";
import { beginShift } from "../src/sim/shift";
import type { Agent, World } from "../src/sim/types";
import { createWorld } from "../src/sim/world";
import { WORK_SITES } from "../src/sim/workplaces";
import { seq } from "./look-fixture";

function setup(seed = 1): { world: World; mira: Agent } {
  const world = createWorld(seed);
  const mira = world.agents.find((a) => a.id === "mira")!;
  return { world, mira };
}

/** Give the agent n outfits for an occasion (copies) and random rotation. */
function many(agent: Agent, occasion: "sleep" | "everyday", n: number): void {
  let look = agent.look;
  for (let i = 1; i < n; i++) look = editLook(look, { k: "outfitAdd", occasion, from: "copy", next: seq(i) }, CATALOGUE);
  setLook(agent, { ...look, rotate: "random" });
}

const bed = (world: World) => world.objects.find((o) => o.kind === "bed")!;

describe("dress", () => {
  it("changes into sleepwear for bed and back to everyday on waking", () => {
    const { world, mira } = setup();
    const before = mira.appearance;
    mira.action = { type: "use", objectId: bed(world).id, verb: "sleep", remaining: 1 };
    expect(occasionFor(world, mira)).toBe("sleep");
    expect(redress(world, mira)).toBe(true);
    expect(mira.wearing.occasion).toBe("sleep");
    expect(mira.appearance.shoeStyle).toBe("barefoot");
    progressAction(world, mira, 0.1, 5);   // the sleep ends: the get-up clip plays, still in sleepwear
    expect(mira.action?.type === "use" && mira.action.stage).toBe("exit");
    expect(mira.wearing.occasion).toBe("sleep");
    for (let i = 0; i < 100 && mira.action; i++) progressAction(world, mira, 0.1, 0);
    expect(mira.action).toBeNull();
    expect(mira.wearing.occasion).toBe("everyday");
    expect(mira.appearance).toEqual(before);
  });

  it("wakes into everyday when sleep is cancelled", () => {
    const { world, mira } = setup();
    mira.action = { type: "use", objectId: bed(world).id, verb: "sleep", remaining: 60 };
    redress(world, mira);
    cancelAction(world, mira);
    expect(mira.wearing.occasion).toBe("everyday");
  });

  it("wears active clothes for a physical shift and everyday for a desk one", () => {
    const { world, mira } = setup();
    const physical = WORK_SITES.find((s) => s.dress === "active")!;
    const desk = WORK_SITES.find((s) => !s.dress)!;
    beginShift(mira, physical.id, world);
    expect(mira.wearing.occasion).toBe("active");
    cancelAction(world, mira);
    expect(mira.wearing.occasion).toBe("everyday");
    beginShift(mira, desk.id, world);
    expect(mira.wearing.occasion).toBe("everyday");
  });

  it("respects a player's choice until the next sleep", () => {
    const { world, mira } = setup();
    expect(changeInto(world, mira, "party", "player")).toBe(true);
    expect(mira.wearing.occasion).toBe("party");
    mira.action = { type: "use", objectId: "ash-fridge", verb: "eat", remaining: 5 };
    expect(redress(world, mira)).toBe(false);
    expect(mira.wearing.occasion).toBe("party");
    mira.action = { type: "use", objectId: bed(world).id, verb: "sleep", remaining: 5 };
    expect(redress(world, mira)).toBe(true);
    expect(mira.wearing.occasion).toBe("sleep");
    expect(mira.dressLock).toBeUndefined();
    // the lock also runs out on its own
    changeInto(world, mira, "formal", "player");
    world.clock.day += 2;
    mira.action = null;
    expect(redress(world, mira)).toBe(true);
    expect(mira.wearing.occasion).toBe("everyday");
  });

  it("does not repeat the last outfit when there is a choice", () => {
    const { world, mira } = setup();
    many(mira, "sleep", 3);
    let last = "";
    for (let i = 0; i < 30; i++) {
      changeInto(world, mira, "sleep", "sleep");
      expect(mira.wearing.outfit).not.toBe(last);
      last = mira.wearing.outfit;
      changeInto(world, mira, "everyday", "wake");
    }
  });

  it("is deterministic through the world rng, and draws nothing with one outfit", () => {
    const run = () => {
      const { world, mira } = setup(9);
      many(mira, "sleep", 4);
      const picks: string[] = [];
      for (let i = 0; i < 10; i++) {
        changeInto(world, mira, "sleep", "sleep");
        picks.push(mira.wearing.outfit);
        changeInto(world, mira, "everyday", "wake");
      }
      return { picks, rng: world.rng };
    };
    expect(run()).toEqual(run());
    const { world, mira } = setup(9);
    const rng = world.rng;
    changeInto(world, mira, "sleep", "sleep");
    expect(world.rng).toBe(rng);
  });

  it("is a no-op when already dressed for the occasion", () => {
    const { world, mira } = setup();
    expect(changeInto(world, mira, "everyday", "context")).toBe(false);
    expect(redress(world, mira)).toBe(false);
    changeInto(world, mira, "sleep", "sleep");
    const appearance = mira.appearance;
    expect(changeInto(world, mira, "sleep", "sleep")).toBe(false);
    expect(mira.appearance).toBe(appearance);
  });

  it("can change into a named outfit", () => {
    const { world, mira } = setup();
    many(mira, "everyday", 2);
    const second = mira.look.outfits.everyday[1].id;
    expect(changeInto(world, mira, "everyday", "player", second)).toBe(true);
    expect(mira.wearing).toEqual({ occasion: "everyday", outfit: second });
  });
});
