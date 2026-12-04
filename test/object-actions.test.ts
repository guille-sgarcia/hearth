import { beforeAll, describe, expect, it } from "vitest";
import { cancelAction, dropQueued, queueUse } from "../src/sim/actions";
import { sampleClip } from "../src/view/action-clip";
import { loadHumanAsset } from "../src/view/figure/human";
import { placeClip, poseFigure, sitCushion } from "../src/view/character";
import { applyUseNeeds, NAP_ENERGY } from "../src/sim/needs";
import { foldSeat } from "../src/view/seat-contact";
import { figureFor, inGroup, posedVertices, wrapped } from "./posed-figure";
import { outlineTargets } from "../src/view/pick-object";
import { EXIT_SECONDS, approachOf, offersFor, seatBeside, seatFaces, seatFacing } from "../src/sim/object-actions";
import { createWorld } from "../src/sim/world";
import { simulate } from "../src/sim/simulate";
import { pointBlocked, PROP_TEMPLATES, WALLS } from "../src/sim/layout";
import type { World } from "../src/sim/types";

beforeAll(async () => {
  await loadHumanAsset();
});

function playerOf(world: World) {
  const player = world.agents.find((agent) => agent.role === "player");
  if (!player) throw new Error("missing player");
  return player;
}

/** Keep the other residents from taking the bed while the test drives the player. */
function parkOthers(world: World, exceptId: string): void {
  for (const agent of world.agents) {
    if (agent.id === exceptId) continue;
    agent.action = { type: "talk", partnerId: exceptId, remaining: 8000 };
    agent.socialCooldown = 400;
    agent.queue = [];
  }
  for (const object of world.objects) {
    if (object.occupantId && object.occupantId !== exceptId) object.occupantId = null;
  }
}

describe("object actions", () => {
  it("offers the life-sim actions for each piece, and the clips stay on the object", () => {
    const world = createWorld(1);
    const find = (id: string) => {
      const object = world.objects.find((item) => item.id === id);
      if (!object) throw new Error(`missing ${id}`);
      return object;
    };
    expect(offersFor(find("ash-bed")).map((offer) => offer.label)).toEqual(["Sleep", "Nap", "Make bed"]);
    expect(offersFor(find("ash-seat")).map((offer) => offer.label)).toEqual(["Sit"]);
    expect(offersFor(find("ash-sofa")).map((offer) => offer.label)).toEqual(["Sit", "Nap"]);
    expect(offersFor(find("cedar-bench")).map((offer) => offer.label)).toEqual(["Sit"]);
    expect(offersFor(find("ash-table")).map((offer) => offer.label)).toEqual(["Eat"]);
    expect(offersFor(find("ash-desk")).map((offer) => offer.label)).toEqual(["Sit", "Work", "Use computer"]);
    expect(offersFor(find("ash-fridge")).map((offer) => offer.label)).toEqual(["Get a snack"]);
    expect(offersFor(find("green-counter")).map((offer) => offer.label)).toEqual(["Prepare a meal"]);
    expect(offersFor(find("birch-cupboard")).map((offer) => offer.label)).toEqual(["Grab a dish"]);
    expect(offersFor(find("ash-washer")).map((offer) => offer.label)).toEqual(["Wash clothes"]);
    expect(offersFor(find("ash-dryer")).map((offer) => offer.label)).toEqual(["Dry clothes"]);
    expect(offersFor(find("ash-lamp")).map((offer) => offer.label)).toEqual(["Turn off"]);
    expect(offersFor(find("ash-grill")).map((offer) => offer.label)).toEqual(["Cook out"]);
    expect(offersFor(find("ash-grill"))[0]?.clip).toBe("cook");
    expect(offersFor(find("ash-yard-bench")).map((offer) => offer.label)).toEqual(["Sit"]);
    expect(offersFor(find("ash-toilet")).map((offer) => offer.label)).toEqual(["Use"]);
    expect(offersFor(find("ash-sink")).map((offer) => offer.label)).toEqual(["Wash"]);
    expect(offersFor(find("ash-shower")).map((offer) => offer.label)).toEqual(["Wash up"]);
    expect(offersFor(find("ash-tub")).map((offer) => offer.label)).toEqual(["Wash up"]);
    expect(offersFor(find("ash-television")).map((offer) => offer.label)).toEqual(["Watch"]);
    // The dining chair faces the table, not the screen, so the television is watched standing.
    const tv = find("ash-television");
    expect(approachOf(world, tv, "mira")).toEqual({ x: tv.useX, z: tv.useZ });
    expect(offersFor(find("ash-counter")).map((offer) => offer.label)).toEqual(["Prepare a meal"]);
    expect(offersFor(find("ash-counter"))[0]?.clip).toBe("cook");
    expect(offersFor(find("ash-phone")).map((offer) => offer.label)).toEqual(["Chat"]);
    expect(offersFor(find("ash-bookcase")).map((offer) => offer.label)).toEqual(["Read"]);
    expect(offersFor(find("ash-stereo")).map((offer) => offer.label)).toEqual(["Listen"]);

    const standing = sampleClip("sleep", 0);
    const lying = sampleClip("sleep", 1);
    const edge = sampleClip("sleep", 0.3);
    expect(standing.pitch).toBeLessThan(0.05);
    expect(standing.lie).toBe(true);
    expect(edge.to).toBe("sit");
    expect(edge.drop).toBeGreaterThan(0.8);
    expect(lying.to).toBe("sleep");
    expect(lying.pitch).toBeGreaterThan(1.3);
    expect(lying.pitch).toBeLessThan(1.5);
    expect(sampleClip("nap", 1).to).toBe("curl");
    expect(sampleClip("nap", 1).pitch).toBeGreaterThan(1.25);
    expect(sampleClip("nap", 1).pitch).toBeLessThan(1.5);
    const tidy = sampleClip("tidy", 1);
    expect(tidy.pitch).toBeLessThan(0);
    expect(tidy.pitch).toBeGreaterThan(-0.6);
    expect(tidy.lie).toBe(false);
    const sit = sampleClip("sit", 1);
    expect(sit.to).toBe("sit");
    expect(sit.drop).toBe(1);
    expect(sit.pitch).toBe(0);
    expect(sampleClip("recline", 1).to).toBe("recline");
    expect(sampleClip("work", 1).to).toBe("type");
    expect(sampleClip("eat", 1).lie).toBe(false);
    expect(sampleClip("cook", 1).to).toBe("chop");
    expect(sampleClip("snack", 1).to).toBe("bite");
    expect(sampleClip("dish", 1).to).toBe("bite");
    const wash = sampleClip("wash", 1);
    expect(wash.to).toBe("reach");
    expect(wash.lie).toBe(false);
    expect(wash.drop).toBe(0);
    const dry = sampleClip("dry", 1);
    expect(dry.to).toBe("chop");
    expect(dry.lie).toBe(false);
    expect(dry.drop).toBe(0);
    expect(sampleClip("toilet", 1).to).toBe("sit");
    expect(sampleClip("toilet", 1).lie).toBe(false);
    expect(sampleClip("bathe", 1).lie).toBe(false);
    expect(sampleClip("soak", 1).to).toBe("recline");
    expect(sampleClip("soak", 1).lie).toBe(false);
    expect(sampleClip("rinse", 1).to).toBe("rinse");
    expect(sampleClip("rinse", 1).lie).toBe(false);
    const watch = sampleClip("watch", 1);
    expect(watch.to).toBe("sit");
    expect(watch.drop).toBe(1);
    expect(watch.lie).toBe(false);
    expect(sampleClip("call", 1).to).toBe("call");
    expect(sampleClip("call", 1).lie).toBe(false);
    expect(sampleClip("answer", 1).to).toBe("answer");
    expect(sampleClip("answer", 1).onto).toBe(0);
    expect(sampleClip("read", 0.42).to).toBe("reach");
    expect(sampleClip("read", 1).to).toBe("read");
    expect(sampleClip("read", 1).drop).toBe(0);
    const listen = sampleClip("listen", 1);
    expect(listen.to).toBe("listen");
    expect(listen.lie).toBe(false);
    expect(listen.drop).toBe(0);
    expect(listen.pitch).toBeLessThan(0);
  });

  it("traces the hovered piece and the open menu, and nothing while building", () => {
    expect(outlineTargets("ash-bed", null, false)).toEqual(["ash-bed"]);
    expect(outlineTargets(null, "ash-bed", false)).toEqual(["ash-bed"]);
    expect(outlineTargets("ash-seat", "ash-bed", false)).toEqual(["ash-seat", "ash-bed"]);
    expect(outlineTargets("ash-bed", "ash-bed", false)).toEqual(["ash-bed"]);
    expect(outlineTargets("ash-bed", "ash-seat", true)).toEqual([]);
    expect(outlineTargets(null, null, false)).toEqual([]);
  });

  it("queues a use, occupies the object, and frees it when cancelled", () => {
    const world = createWorld(2);
    const mira = playerOf(world);
    parkOthers(world, mira.id);
    cancelAction(world, mira);
    const bed = world.objects.find((object) => object.id === "ash-bed");
    const sofa = world.objects.find((object) => object.id === "ash-sofa");
    if (!bed || !sofa) throw new Error("missing ash furniture");
    mira.x = bed.useX;
    mira.z = bed.useZ;
    mira.story = bed.story ?? 0;

    const slept = queueUse(world, mira, bed.id, "sleep");
    expect(slept.ok).toBe(true);
    expect(bed.occupantId).toBe(mira.id);
    expect(mira.action?.type === "go" || mira.action?.type === "use").toBe(true);

    const waited = queueUse(world, mira, sofa.id, "sit");
    expect(waited.ok).toBe(true);
    expect(mira.queue?.map((item) => item.label)).toEqual(["Sit"]);
    expect(sofa.occupantId).toBeNull();
    expect(bed.occupantId).toBe(mira.id);

    const guest = world.agents.find((agent) => agent.id === "jonah");
    if (!guest) throw new Error("missing jonah");
    const refused = queueUse(world, guest, bed.id, "nap");
    expect(refused.ok).toBe(false);

    simulate(world, 0.25);
    expect(bed.occupantId).toBe(mira.id);
    expect(mira.action?.type).toBe("use");
    if (mira.action?.type === "use") expect(mira.action.stage).toBe("enter");

    dropQueued(mira, 0);
    expect(mira.queue).toEqual([]);
    expect(bed.occupantId).toBe(mira.id);

    cancelAction(world, mira);
    expect(mira.action).toBeNull();
    expect(mira.queue).toEqual([]);
    expect(bed.occupantId).toBeNull();
    expect(sofa.occupantId).toBeNull();
  });

  it("turns the house lamp off and on without walking over", () => {
    const world = createWorld(4);
    const mira = playerOf(world);
    const lamp = world.objects.find((object) => object.id === "ash-lamp");
    if (!lamp) throw new Error("missing lamp");
    expect(lamp.lit).toBe(true);
    const off = queueUse(world, mira, lamp.id, "turn-off");
    expect(off.ok).toBe(true);
    expect(lamp.lit).toBe(false);
    expect(mira.action).toBeNull();
    expect(offersFor(lamp).map((offer) => offer.label)).toEqual(["Turn on"]);
    const on = queueUse(world, mira, lamp.id, "turn-on");
    expect(on.ok).toBe(true);
    expect(lamp.lit).toBe(true);
    expect(offersFor(lamp).map((offer) => offer.label)).toEqual(["Turn off"]);
    expect(queueUse(world, mira, lamp.id, "turn-on").ok).toBe(false);
  });

  it("keeps the bed while the sleeper gets up, then frees it", () => {
    const world = createWorld(3);
    const mira = playerOf(world);
    parkOthers(world, mira.id);
    const bed = world.objects.find((object) => object.id === "ash-bed");
    if (!bed) throw new Error("missing bed");
    bed.occupantId = mira.id;
    mira.x = bed.useX;
    mira.z = bed.useZ;
    mira.action = {
      type: "use",
      objectId: bed.id,
      verb: "sleep",
      label: "Nap",
      remaining: 0.04,
      stage: "hold",
      stageTime: 0,
      untilRested: false,
    };
    simulate(world, 0.2);
    expect(bed.occupantId).toBe(mira.id);
    expect(mira.action?.type).toBe("use");
    if (mira.action?.type === "use") expect(mira.action.stage).toBe("exit");
    simulate(world, EXIT_SECONDS.sleep + 0.15);
    expect(mira.action).toBeNull();
    expect(bed.occupantId).toBeNull();
  });

  it("holds the phone, and someone in the house answers", () => {
    const world = createWorld(5);
    const mira = playerOf(world);
    parkOthers(world, mira.id);
    const phone = world.objects.find((object) => object.id === "ash-phone");
    if (!phone) throw new Error("missing phone");
    phone.occupantId = mira.id;
    mira.x = phone.useX;
    mira.z = phone.useZ;
    mira.action = {
      type: "use",
      objectId: phone.id,
      verb: "sit",
      clip: "call",
      label: "Chat",
      remaining: 5,
      stage: "enter",
      stageTime: 0,
    };
    simulate(world, 1.1);
    expect(mira.action?.type).toBe("use");
    if (mira.action?.type === "use") expect(mira.action.stage).toBe("hold");
    const answering = world.agents.find((agent) => agent.action?.type === "use" && agent.action.clip === "answer");
    expect(answering?.id).toBe("adele");
    expect(phone.occupantId).toBe(mira.id);
  });

  it("keeps the bathroom fixtures off the walls, and sit and wash on the porcelain", () => {
    const local: Record<string, { minX: number; maxX: number; minZ: number; maxZ: number }> = {
      "ash-toilet": { minX: -0.197, maxX: 0.197, minZ: -0.3, maxZ: 0.3 },
      "ash-sink": { minX: -0.266, maxX: 0.266, minZ: -0.18, maxZ: 0.22 },
      "ash-shower": { minX: -0.5, maxX: 0.5, minZ: -0.46, maxZ: 0.46 },
      "ash-tub": { minX: -0.85, maxX: 0.85, minZ: -0.41, maxZ: 0.41 },
    };
    const walls = WALLS.filter((wall) => wall.structureId === "ash-house").map((wall) => ({
      minX: wall.x - wall.sx / 2,
      maxX: wall.x + wall.sx / 2,
      minZ: wall.z - wall.sz / 2,
      maxZ: wall.z + wall.sz / 2,
    }));
    const partition = [
      { minX: 12.64, maxX: 12.86, minZ: 9.9, maxZ: 10.35 },
      { minX: 12.64, maxX: 12.86, minZ: 11.25, maxZ: 12.5 },
    ];
    const apart = (
      a: { minX: number; maxX: number; minZ: number; maxZ: number },
      b: { minX: number; maxX: number; minZ: number; maxZ: number },
    ) => {
      const overlapX = Math.min(a.maxX, b.maxX) - Math.max(a.minX, b.minX);
      const overlapZ = Math.min(a.maxZ, b.maxZ) - Math.max(a.minZ, b.minZ);
      if (overlapX > 0 && overlapZ > 0) return -Math.min(overlapX, overlapZ);
      const dx = Math.max(0, a.minX - b.maxX, b.minX - a.maxX);
      const dz = Math.max(0, a.minZ - b.maxZ, b.minZ - a.maxZ);
      return Math.hypot(dx, dz);
    };
    for (const id of Object.keys(local)) {
      const prop = PROP_TEMPLATES.find((item) => item.id === id);
      if (!prop?.block) throw new Error(`missing ${id}`);
      const box = local[id];
      const c = Math.cos(prop.yaw);
      const s = Math.sin(prop.yaw);
      let minX = Infinity;
      let maxX = -Infinity;
      let minZ = Infinity;
      let maxZ = -Infinity;
      for (const x of [box.minX, box.maxX]) {
        for (const z of [box.minZ, box.maxZ]) {
          const wx = prop.x + x * c + z * s;
          const wz = prop.z - x * s + z * c;
          minX = Math.min(minX, wx);
          maxX = Math.max(maxX, wx);
          minZ = Math.min(minZ, wz);
          maxZ = Math.max(maxZ, wz);
        }
      }
      const mesh = { minX, maxX, minZ, maxZ };
      const solid = {
        minX: prop.x - prop.block.sx / 2,
        maxX: prop.x + prop.block.sx / 2,
        minZ: prop.z - prop.block.sz / 2,
        maxZ: prop.z + prop.block.sz / 2,
      };
      for (const wall of walls) {
        expect(apart(mesh, wall), id).toBeGreaterThan(0.16);
        expect(apart(solid, wall), `${id} block`).toBeGreaterThan(0.16);
      }
      for (const wall of partition) {
        expect(apart(mesh, wall), id).toBeGreaterThan(0.1);
        expect(apart(solid, wall), `${id} block`).toBeGreaterThan(0.1);
      }
      expect(pointBlocked(prop.useX, prop.useZ), id).toBe(false);
      expect(
        Math.abs(prop.useX - prop.x) > prop.block.sx / 2 || Math.abs(prop.useZ - prop.z) > prop.block.sz / 2,
      ).toBe(true);
    }

    const home = createWorld(1);
    const mira = playerOf(home);
    // Seated on the toilet, the seat of the clothes rests on the rim.
    const toilet = home.objects.find((item) => item.id === "ash-toilet");
    if (!toilet) throw new Error("missing toilet");
    const figure = figureFor("toilet-mira", mira.appearance);
    wrapped(figure);
    poseFigure(figure, "sit", 0, 0, 0);
    foldSeat(figure.bones, figure.plan, sitCushion(toilet, "toilet"));
    const marks = figure.plan.marks;
    let butt = Infinity;
    for (const vertex of posedVertices(figure)) {
      const { x, y, z } = vertex.rest;
      if (y < marks.hipY - 0.09 || y > marks.hipY + 0.05 || Math.abs(x) > marks.hipHalf + 0.02 || z > 0.04) continue;
      butt = Math.min(butt, inGroup(figure, vertex.world).y);
    }
    expect(butt).toBeGreaterThan(0.45);
    expect(butt).toBeLessThan(0.5);
    const sink = PROP_TEMPLATES.find((item) => item.id === "ash-sink");
    if (!sink) throw new Error("missing sink");
    const reach = Math.hypot(sink.x - sink.useX, sink.z - sink.useZ);
    const washStop = 0.4;
    const basinFront = 0.22;
    expect(reach).toBeGreaterThan(washStop);
    expect(washStop).toBeGreaterThan(basinFront);
  }, 120000);
  it("walks to every Ash House piece from the player's spot and starts using it", () => {
    const ids = createWorld(1).objects.filter((object) => object.id.startsWith("ash-")).map((object) => object.id);
    for (const id of ids) {
      const world = createWorld(1);
      const player = playerOf(world);
      // The others stay out of the way, far off, so only the furniture and the walls are in the path.
      for (const agent of world.agents) if (agent !== player) agent.x += 60;
      parkOthers(world, player.id);
      const object = world.objects.find((item) => item.id === id);
      const offer = object ? offersFor(object)[0] : undefined;
      if (!object || !offer) throw new Error(`missing ${id}`);
      // A lamp switch is flipped at once; nothing to walk to.
      if (offer.light !== undefined) continue;
      expect(queueUse(world, player, id, offer.id), id).toEqual({ ok: true });
      let held = false;
      for (let i = 0; i < 1600 && !held; i += 1) {
        simulate(world, 0.05);
        const action = player.action;
        if (action?.type === "use" && action.objectId === id && action.stage === "hold") held = true;
        if (!action) break;
      }
      expect(held, `${id} from (${player.x.toFixed(2)}, ${player.z.toFixed(2)})`).toBe(true);
    }
  }, 120000);

  it("faces the desk from the desk chair, and turns the back to a sofa or a toilet", () => {
    const world = createWorld(1);
    const mira = playerOf(world);
    const find = (id: string) => {
      const object = world.objects.find((item) => item.id === id);
      if (!object) throw new Error(`missing ${id}`);
      return object;
    };
    const facingAt = (id: string, clip: "sit" | "toilet") => {
      const object = find(id);
      const action = { type: "use" as const, objectId: id, verb: "sit" as const, clip, remaining: 5, stage: "hold" as const, stageTime: 0 };
      const placed = placeClip(action, object, mira, null, world);
      return { x: Math.sin(placed.yaw), z: Math.cos(placed.yaw), at: placed };
    };
    const chair = find("ash-desk-chair");
    const desk = find("ash-desk");
    expect(offersFor(chair).map((offer) => offer.label)).toEqual(["Sit"]);
    const sat = facingAt("ash-desk-chair", "sit");
    expect(sat.x * (desk.x - chair.x) + sat.z * (desk.z - chair.z)).toBeGreaterThan(0);
    for (const [id, clip] of [["ash-sofa", "sit"], ["ash-toilet", "toilet"]] as const) {
      const piece = find(id);
      const face = facingAt(id, clip);
      // Back to the piece: facing out toward where they walked up from.
      expect(face.x * (piece.useX - piece.x) + face.z * (piece.useZ - piece.z), id).toBeGreaterThan(0);
    }
  });

  it("soaks along the tub with the feet inside it, and sits across the yard bench with the feet off it", () => {
    const world = createWorld(1);
    const mira = playerOf(world);
    const find = (id: string) => {
      const object = world.objects.find((item) => item.id === id);
      if (!object?.block) throw new Error(`missing ${id}`);
      return object as typeof object & { block: NonNullable<typeof object.block> };
    };
    const inside = (object: ReturnType<typeof find>, x: number, z: number, margin = 0) =>
      Math.abs(x - object.x) <= object.block.sx / 2 - margin && Math.abs(z - object.z) <= object.block.sz / 2 - margin;
    const hold = (object: ReturnType<typeof find>, clip: "sit" | "soak") =>
      placeClip({ type: "use", objectId: object.id, verb: "sit", clip, remaining: 5, stage: "hold", stageTime: 0 }, object, mira, null, world);

    const tub = find("ash-tub");
    const soak = hold(tub, "soak");
    const fx = Math.sin(soak.yaw);
    const fz = Math.cos(soak.yaw);
    // Lying along the tub's long side, not across it.
    const long = tub.block.sx >= tub.block.sz ? [1, 0] : [0, 1];
    expect(Math.abs(fx * long[0] + fz * long[1])).toBeGreaterThan(0.95);
    expect(inside(tub, soak.x, soak.z, 0.1)).toBe(true);
    // Legs a body's thigh and shin long, toward the end the person faces: still in the tub.
    expect(inside(tub, soak.x + fx * 0.85, soak.z + fz * 0.85)).toBe(true);
    // And the back against the far end, inside it too.
    expect(inside(tub, soak.x - fx * 0.3, soak.z - fz * 0.3)).toBe(true);

    const bench = find("ash-yard-bench");
    const sat = hold(bench, "sit");
    const bx = Math.sin(sat.yaw);
    const bz = Math.cos(sat.yaw);
    // Across the seat (facing out of its long side), the hips on it, the feet in front of it.
    const across = bench.block.sx >= bench.block.sz ? [0, 1] : [1, 0];
    expect(Math.abs(bx * across[0] + bz * across[1])).toBeGreaterThan(0.95);
    expect(inside(bench, sat.x, sat.z)).toBe(true);
    expect(inside(bench, sat.x + bx * 0.4, sat.z + bz * 0.4)).toBe(false);
    // Along the seat, the hips stay well within its length (not on its end).
    expect(Math.abs(sat.x - bench.x)).toBeLessThan(bench.block.sx / 2 - 0.3);
  });

  it("remembers a nap as a nap, and a nap rests less than a night's sleep", () => {
    const world = createWorld(1);
    const mira = playerOf(world);
    parkOthers(world, mira.id);
    mira.memory = [];
    mira.needs.energy = 20;
    mira.action = { type: "use", objectId: "ash-bed", verb: "sleep", clip: "nap", label: "Nap", remaining: 0.01, stage: "exit", stageTime: 0 };
    simulate(world, EXIT_SECONDS.nap + 0.2);
    expect(mira.memory.map((item) => item.text)).toContain("Napped");
    expect(mira.memory.map((item) => item.text)).not.toContain("Slept");

    const napper = { ...mira, needs: { ...mira.needs, energy: 20 } };
    const sleeper = { ...mira, needs: { ...mira.needs, energy: 20 } };
    applyUseNeeds(napper, "sleep", "nap", 10);
    applyUseNeeds(sleeper, "sleep", "sleep", 10);
    expect(napper.needs.energy).toBeCloseTo(20 + NAP_ENERGY * 10, 5);
    expect(sleeper.needs.energy).toBeGreaterThan(napper.needs.energy);
  });
});

describe("watching the television", () => {
  it("sits only on a seat that faces the screen, and keeps that seat's facing", () => {
    const world = createWorld(1);
    const mira = playerOf(world);
    parkOthers(world, mira.id);
    const find = (id: string) => world.objects.find((item) => item.id === id)!;
    const tv = find("ash-television");
    const chair = find("ash-seat");
    // The dining chair is drawn up to the table: someone on it faces the table (north is -z here).
    expect(seatFacing(chair).z).toBeLessThan(-0.99);
    expect(seatFaces(chair, tv)).toBe(false);
    expect(seatBeside(world, tv, mira.id)).toBeNull();
    // A meal at the table still sits on it.
    expect(seatBeside(world, find("ash-table"), mira.id, 1.3)?.id).toBe("ash-seat");

    // Watching with no facing seat: standing at the screen's use point, facing the screen.
    mira.x = tv.useX;
    mira.z = tv.useZ;
    const action = { type: "use" as const, objectId: tv.id, verb: "sit" as const, clip: "watch" as const, label: "Watch", remaining: 10, stage: "hold" as const, stageTime: 0 };
    const stand = placeClip(action, tv, mira, null, world);
    expect(stand.seatId).toBeNull();
    expect(Math.hypot(stand.x - tv.useX, stand.z - tv.useZ)).toBeLessThan(0.01);
    expect(Math.cos(stand.yaw - Math.atan2(tv.x - tv.useX, tv.z - tv.useZ))).toBeGreaterThan(0.99);

    // Turn the lounge to face the screen, a couple of metres back from it: now it is sat on, and
    // the body keeps the lounge's own facing rather than turning sideways on it.
    const lounge = find("ash-sofa");
    Object.assign(lounge, { x: 11.9, z: 10.2, useX: 11.9, useZ: 10.95 });
    expect(seatFaces(lounge, tv)).toBe(true);
    expect(seatBeside(world, tv, mira.id)?.id).toBe("ash-sofa");
    const sat = placeClip(action, tv, mira, null, world);
    expect(sat.seatId).toBe("ash-sofa");
    const facing = seatFacing(lounge);
    expect(Math.cos(sat.yaw - Math.atan2(facing.x, facing.z))).toBeGreaterThan(0.99);
  });
});
