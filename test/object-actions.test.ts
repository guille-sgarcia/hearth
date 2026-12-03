import { beforeAll, describe, expect, it } from "vitest";
import { cancelAction, dropQueued, queueUse } from "../src/sim/actions";
import { sampleClip } from "../src/view/action-clip";
import { loadHumanAsset } from "../src/view/figure/human";
import { poseFigure, sitCushion } from "../src/view/character";
import { foldSeat } from "../src/view/seat-contact";
import { figureFor, inGroup, posedVertices, wrapped } from "./posed-figure";
import { outlineTargets } from "../src/view/pick-object";
import { EXIT_SECONDS, approachOf, offersFor } from "../src/sim/object-actions";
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
    const seat = find("ash-seat");
    expect(approachOf(world, find("ash-television"), "mira")).toEqual({ x: seat.useX, z: seat.useZ });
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
});
