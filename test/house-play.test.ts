import { describe, expect, it } from "vitest";
import { queueUse, stopAction } from "../src/sim/actions";
import { adoptStructure, publishHousehold } from "../src/sim/build-life";
import { chooseIntent } from "../src/sim/decisions";
import { BODY_RADIUS, bodyBlocked } from "../src/sim/grid";
import { ASH_FRONT_HEDGES } from "../src/sim/layout";
import { motiveLevels, useGain } from "../src/sim/needs";
import { approachOf, offersFor, reservedBy, servingsHeld, spotMates, usedBy } from "../src/sim/object-actions";
import { deserializeWorld, serializeWorld } from "../src/sim/save";
import { simulate } from "../src/sim/simulate";
import type { Agent, World } from "../src/sim/types";
import { createWorld } from "../src/sim/world";
import { promptFor } from "../src/hud/hud";

const player = (world: World): Agent => world.agents.find((agent) => agent.role === "player")!;

/** Everyone but `keepId` is sent far off and kept busy talking, and every piece is let go. */
function clearHouse(world: World, keepId: string): void {
  for (const agent of world.agents) {
    if (agent.id === keepId) continue;
    agent.x += 60;
    agent.action = { type: "talk", partnerId: keepId, remaining: 8000 };
    agent.socialCooldown = 400;
  }
  for (const object of world.objects) if (object.occupantId !== keepId) object.occupantId = null;
}

/** Run until the use reaches its hold; report where they stood and whether a walk ran through a wall. */
function walkToHold(world: World, agent: Agent, seconds = 240): { held: boolean; at: { x: number; z: number }; scraped: number } {
  let scraped = 0;
  for (let t = 0; t < seconds; t += 0.05) {
    simulate(world, 0.05);
    const action = agent.action;
    if (action?.type === "go" && bodyBlocked(agent.x, agent.z, 0.2, agent.story ?? 0)) scraped++;
    if (action?.type === "use" && action.stage === "hold") return { held: true, at: { x: agent.x, z: agent.z }, scraped };
    if (!action) break;
  }
  return { held: false, at: { x: agent.x, z: agent.z }, scraped };
}

const ASH = createWorld(1).objects.filter((object) => object.id.startsWith("ash-"));

describe("Ash House, played with clicks", () => {
  it("has every use point clear of walls and furniture for a whole body", () => {
    for (const object of ASH) {
      expect(bodyBlocked(object.useX, object.useZ, BODY_RADIUS, object.story ?? 0), object.id).toBe(false);
    }
  });

  it("leaves the front-yard strip wide enough to walk, with the hedge in two runs beside the walk", () => {
    expect(ASH_FRONT_HEDGES.length).toBe(2);
    // The garden bench and the grill are reached on foot, from the street side.
    for (const id of ["ash-yard-bench", "ash-grill"]) {
      const world = createWorld(1);
      const me = player(world);
      clearHouse(world, me.id);
      me.x = 10;
      me.z = 0.4;
      const piece = world.objects.find((object) => object.id === id)!;
      expect(queueUse(world, me, id, offersFor(piece)[0].id).ok).toBe(true);
      const run = walkToHold(world, me);
      expect(run.held, id).toBe(true);
      expect(run.scraped, id).toBe(0);
    }
  });

  it("walks to every piece from the bedroom, the street and the back garden, and stands on its use point", () => {
    const starts = [
      { x: 12.9, z: 6.45 },
      { x: 10, z: 0.4 },
      { x: 10, z: 14.5 },
    ];
    const misses: string[] = [];
    let walks = 0;
    for (const start of starts) {
      for (const piece of ASH) {
        const offer = offersFor(piece).find((item) => item.light === undefined);
        if (!offer) continue;
        const world = createWorld(1);
        const me = player(world);
        clearHouse(world, me.id);
        me.x = start.x;
        me.z = start.z;
        const result = queueUse(world, me, piece.id, offer.id);
        if (!result.ok) {
          misses.push(`${piece.id} from ${start.x},${start.z}: ${result.reason}`);
          continue;
        }
        const run = walkToHold(world, me);
        walks++;
        // (The television is watched, and a meal at the table eaten, from the seat by it: where the use begins.)
        const stand = approachOf(world, piece, me.id, offer.clip);
        const off = Math.hypot(run.at.x - stand.x, run.at.z - stand.z);
        if (!run.held || run.scraped > 0 || off > 0.05) {
          misses.push(`${piece.id} from ${start.x},${start.z}: held ${run.held} scraped ${run.scraped} off ${off.toFixed(2)}`);
        }
      }
    }
    expect(misses).toEqual([]);
    expect(walks).toBeGreaterThan(3 * 18);
  }, 240000);
});

describe("a person wedged against furniture", () => {
  it("walks out instead of standing stuck", () => {
    const world = createWorld(1);
    const me = player(world);
    clearHouse(world, me.id);
    // Up against the table's east end: closer than a body's width.
    me.x = 11;
    me.z = 10;
    expect(bodyBlocked(me.x, me.z, BODY_RADIUS, 0)).toBe(true);
    const tv = world.objects.find((object) => object.id === "ash-television")!;
    expect(queueUse(world, me, tv.id, offersFor(tv)[0].id).ok).toBe(true);
    expect(walkToHold(world, me).held).toBe(true);
  });
});

describe("needs from use", () => {
  it("feeds the motive the use is about", () => {
    expect(useGain("sit", "watch").fun).toBeGreaterThan(1);
    expect(useGain("sit", "rinse").hygiene).toBeGreaterThan(3);
    expect(useGain("sit", "rinse").purpose ?? 0).toBe(0);
    expect(useGain("sit", "sit").social ?? 0).toBe(0);
    expect(useGain("sit", "work").fun).toBeGreaterThan(1);
  });

  it("raises fun watching the television and hygiene in the shower", () => {
    for (const [id, motive] of [["ash-television", "fun"], ["ash-shower", "hygiene"]] as const) {
      const world = createWorld(1);
      const me = player(world);
      clearHouse(world, me.id);
      me.motives = { fun: 30, hygiene: 30 };
      const piece = world.objects.find((object) => object.id === id)!;
      me.x = piece.useX;
      me.z = piece.useZ;
      expect(queueUse(world, me, id, offersFor(piece)[0].id).ok).toBe(true);
      for (let t = 0; t < 30; t += 0.05) simulate(world, 0.05);
      expect(motiveLevels(me)[motive], id).toBeGreaterThan(40);
    }
  });

  it("saves fun and hygiene, and still loads a save written before they were kept", () => {
    const world = createWorld(2);
    world.agents[0].motives = { fun: 17, hygiene: 64 };
    const loaded = deserializeWorld(serializeWorld(world));
    expect(loaded.agents[0].motives).toEqual({ fun: 17, hygiene: 64 });

    const old = JSON.parse(serializeWorld(world));
    for (const agent of old.world.agents) delete agent.motives;
    const fromOld = deserializeWorld(JSON.stringify(old));
    for (const agent of fromOld.agents) {
      expect(Number.isFinite(motiveLevels(agent).fun)).toBe(true);
      expect(Number.isFinite(motiveLevels(agent).hygiene)).toBe(true);
    }

    const broken = JSON.parse(serializeWorld(world));
    broken.world.agents[0].motives = { fun: "lots", hygiene: 900 };
    const mended = deserializeWorld(JSON.stringify(broken));
    expect(Number.isFinite(motiveLevels(mended.agents[0]).fun)).toBe(true);
    expect(motiveLevels(mended.agents[0]).hygiene).toBeLessThanOrEqual(100);
  });

  it("restocks the fridge over time, up to what it holds", () => {
    const world = createWorld(1);
    const fridge = world.objects.find((object) => object.id === "ash-fridge")!;
    fridge.servings = 0;
    clearHouse(world, "nobody");
    for (const agent of world.agents) agent.needs.hunger = 100;
    world.clock.timeScale = 6;
    for (let t = 0; t < 120; t += 0.05) simulate(world, 0.05);
    expect(fridge.servings).toBeGreaterThan(0);
    expect(fridge.servings).toBeLessThanOrEqual(servingsHeld(fridge));
  });
});

describe("sharing pieces", () => {
  it("treats the desk and its chair as one spot", () => {
    const world = createWorld(2);
    const desk = world.objects.find((object) => object.id === "ash-desk")!;
    expect(spotMates(world, desk).map((object) => object.id)).toContain("ash-desk-chair");
    const other = world.agents.find((agent) => agent.role !== "player")!;
    const me = player(world);
    other.action = { type: "use", objectId: "ash-desk-chair", verb: "sit", clip: "work", remaining: 30, stage: "hold", stageTime: 0 } as Agent["action"];
    expect(reservedBy(world, "ash-desk", me.id)).toBe(true);
    expect(usedBy(world, "ash-desk", me.id)?.id).toBe(other.id);
    expect(queueUse(world, me, "ash-desk", offersFor(desk)[0].id).ok).toBe(false);
  });

  it("gets up with the get-up clip when stopped, and drops the rest of the list", () => {
    const world = createWorld(1);
    const me = player(world);
    clearHouse(world, me.id);
    const seat = world.objects.find((object) => object.id === "ash-seat")!;
    me.x = seat.useX;
    me.z = seat.useZ;
    expect(queueUse(world, me, seat.id, offersFor(seat)[0].id).ok).toBe(true);
    expect(walkToHold(world, me).held).toBe(true);
    expect(queueUse(world, me, "ash-fridge", offersFor(world.objects.find((object) => object.id === "ash-fridge")!)[0].id).ok).toBe(true);
    stopAction(world, me);
    expect(me.action?.type).toBe("use");
    expect(me.action?.type === "use" && me.action.stage).toBe("exit");
    expect(me.queue ?? []).toEqual([]);
    for (let t = 0; t < 10 && me.action; t += 0.05) simulate(world, 0.05);
    expect(me.action).toBeNull();
  });

  it("keeps the prompt quiet while the player is busy, and names what E does", () => {
    const world = createWorld(1);
    const me = player(world);
    clearHouse(world, me.id);
    const fridge = world.objects.find((object) => object.id === "ash-fridge")!;
    me.x = fridge.useX;
    me.z = fridge.useZ;
    me.action = null;
    me.queue = [];
    expect(promptFor(world, me)).toBe(`E · ${offersFor(fridge)[0].label} · ${fridge.label}`);
    queueUse(world, me, fridge.id, offersFor(fridge)[0].id);
    expect(promptFor(world, me)).toBe("");
  });
});

describe("autonomy", () => {
  it("goes for something fun when bored, and a wash when grubby, at home", () => {
    for (const [motive, type] of [["fun", "fun"], ["hygiene", "wash"]] as const) {
      const world = createWorld(3);
      const resident = world.agents.find((agent) => agent.role !== "player" && agent.homeChunkId === "ash-house") ?? world.agents.find((agent) => agent.role !== "player")!;
      resident.needs = { hunger: 95, energy: 95, social: 95, purpose: 95 };
      resident.motives = { fun: 95, hygiene: 95, [motive]: 5 };
      resident.socialCooldown = 400;
      const intent = chooseIntent(world, resident);
      expect(intent.type, motive).toBe(type);
      if (intent.type !== type) continue;
      const piece = world.objects.find((object) => object.id === intent.objectId)!;
      const offer = offersFor(piece).find((item) => item.id === intent.offerId)!;
      expect(useGain(offer.verb, offer.clip)[motive] ?? 0).toBeGreaterThan(1);
      expect(piece.chunkId === resident.homeChunkId || !piece.chunkId.endsWith("-house")).toBe(true);
    }
  });

  it("lives a busy stretch with nobody standing inside anybody and no seat shared", () => {
    const world = createWorld(3);
    world.clock.timeScale = 6;
    let overlaps = 0;
    let shared = 0;
    for (let step = 0; step < 6 * 60 * 20; step++) {
      simulate(world, 0.05);
      if (step % 4) continue;
      for (const a of world.agents) {
        for (const b of world.agents) {
          if (a.id >= b.id || (a.story ?? 0) !== (b.story ?? 0)) continue;
          const seated = a.action?.type === "use" && b.action?.type === "use";
          if (!seated && Math.hypot(a.x - b.x, a.z - b.z) < 0.4) overlaps++;
          if (a.action?.type === "use" && b.action?.type === "use" && a.action.clip !== "answer" && b.action.clip !== "answer") {
            const piece = world.objects.find((object) => a.action?.type === "use" && object.id === a.action.objectId);
            if (piece && spotMates(world, piece).some((object) => b.action?.type === "use" && object.id === b.action.objectId)) shared++;
          }
        }
      }
    }
    expect(overlaps).toBe(0);
    expect(shared).toBe(0);
  }, 240000);
});

describe("furniture placed in build mode", () => {
  function withSeat(world: World, position: { x: number; z: number }) {
    const model = adoptStructure(world.building, "ash-house");
    model.furniture = [
      { id: "new-seat", kind: "seat", position, rotation: 0, footprint: { width: 0.5, depth: 0.5 } },
      { id: "new-vase", kind: "prop", catalog: "no-such-use", position: { x: 6, z: 9 }, rotation: 0, footprint: { width: 0.3, depth: 0.3 } },
    ];
    world.building = model;
    world.buildRevision += 1;
    publishHousehold(world);
  }

  it("is a usable piece, and a decorative prop is not", () => {
    const world = createWorld(1);
    withSeat(world, { x: 7, z: 10.5 });
    const seat = world.objects.find((object) => object.id === "raised-new-seat");
    expect(seat).toBeDefined();
    expect(offersFor(seat!).length).toBeGreaterThan(0);
    expect(world.objects.some((object) => object.id === "raised-new-vase")).toBe(false);
  });

  it("lets go of whoever is headed for a piece that is moved or taken away", () => {
    const world = createWorld(1);
    const me = player(world);
    clearHouse(world, me.id);
    withSeat(world, { x: 7, z: 10.5 });
    me.x = 12.9;
    me.z = 6.45;
    const seat = world.objects.find((object) => object.id === "raised-new-seat")!;
    expect(queueUse(world, me, seat.id, offersFor(seat)[0].id).ok).toBe(true);
    expect(me.action?.type).toBe("go");
    world.building = { ...world.building, furniture: world.building.furniture.map((piece) => (piece.id === "new-seat" ? { ...piece, position: { x: 7.6, z: 10.5 } } : piece)) };
    publishHousehold(world);
    expect(me.action).toBeNull();
    expect(me.queue ?? []).toEqual([]);
  });
});
