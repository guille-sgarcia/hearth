import { beforeAll, describe, expect, it } from "vitest";
import * as THREE from "three";
import { readFileSync } from "node:fs";
import { GLTFLoader } from "three/examples/jsm/loaders/GLTFLoader.js";
import { makeAppearance, type Appearance } from "../src/sim/appearance";
import type { Agent, ClipId, SimObject, UseStage, World } from "../src/sim/types";
import type { FurniturePiece } from "../src/building/model";
import { createWorld } from "../src/sim/world";
import { EXIT_SECONDS, ENTER_SECONDS } from "../src/sim/object-actions";
import { publishHousehold, useOffset } from "../src/sim/build-life";
import { callStreetTool } from "../src/sim/link";
import { setWalkField } from "../src/building/occupy";
import { FINISHED_FLOOR } from "../src/building/stories";
import { loadHumanAsset } from "../src/view/figure/human";
import { BONE } from "../src/view/figure/body";
import type { Figure } from "../src/view/figure/build";
import { REST_JAW, lookKeyOf, placeClip, surfaceY, updateCharacter, type Rig } from "../src/view/character";
import { planContact, planLie } from "../src/view/clip-contact";
import { createContactProbe, type ContactProbe } from "../src/view/contact-probe";
import { figureFor, posedVertices, wrapped } from "./posed-figure";

/**
 * Whole uses played on real figures against the drawn furniture (the kit's own meshes, measured
 * with the game's probe), checking the contact a person sees: on the mattress, between a lounge's
 * arms, the back to a chair's backrest, the head up when stooping, the hands where they work.
 */

const PEOPLE: { name: string; look: Appearance }[] = [
  { name: "mira", look: makeAppearance({ frame: "feminine", height: 0.48, weight: 0.42, hips: 0.6, shoeStyle: "sneakers" }) },
  { name: "jonah", look: makeAppearance({ frame: "masculine", height: 0.72, weight: 0.36, muscle: 0.7, shoulders: 0.68, hips: 0.4, shoeStyle: "sneakers" }) },
  { name: "adele", look: makeAppearance({ frame: "feminine", height: 0.3, weight: 0.3, hips: 0.45, shoeStyle: "flats" }) },
];

const KIT = new Map<string, THREE.Object3D>();

async function kit(name: string): Promise<THREE.Object3D> {
  const known = KIT.get(name);
  if (known) return known;
  const buf = readFileSync(`src/building/assets/${name}.glb`);
  const gltf = await new GLTFLoader().parseAsync(buf.buffer.slice(buf.byteOffset, buf.byteOffset + buf.byteLength), "");
  // (As the game prepares them: both faces of every mesh can be hit.)
  gltf.scene.traverse((child) => {
    const mesh = child as THREE.Mesh;
    if (mesh.isMesh) for (const material of [mesh.material].flat()) material.side = THREE.DoubleSide;
  });
  KIT.set(name, gltf.scene);
  return gltf.scene;
}

beforeAll(async () => {
  await loadHumanAsset();
  for (const name of ["bed", "sofa", "seat", "desk", "table", "grill"]) await kit(name);
});

/** A room of drawn pieces at the house floor, and the probe the game measures them with. */
class Room {
  scene = new THREE.Scene();
  roots = new Map<string, THREE.Object3D>();
  world: World = createWorld(1);
  probe: ContactProbe;
  constructor() {
    this.probe = createContactProbe(
      this.scene,
      (id) => this.roots.get(id),
      () => [],
      (id) => this.world.objects.find((object) => object.id === id),
    );
    // (The residents kept off the pieces.)
    for (const agent of this.world.agents) agent.action = null;
  }
  place(id: string, mesh: string, kind: string, fixture: string, x: number, z: number, yaw: number, use: { x: number; z: number }, y = surfaceY(x, z, 0)): SimObject {
    const root = KIT.get(mesh)!.clone(true);
    root.position.set(x, y, z);
    root.rotation.y = yaw;
    this.scene.add(root);
    this.scene.updateMatrixWorld(true);
    this.roots.set(id, root);
    const known = this.world.objects.find((object) => object.id === id);
    if (known) {
      // (A piece the sim already has, as build mode lists it: drawn where it stands.)
      Object.assign(known, { x, z, yaw, useX: use.x, useZ: use.z });
      return known;
    }
    const object = { id, kind, label: id, fixture, chunkId: "ash-house", x, z, yaw, useX: use.x, useZ: use.z, block: null, servings: null, occupantId: null, story: 0 } as unknown as SimObject;
    this.world.objects.push(object);
    return object;
  }
}

function playerOf(world: World): Agent {
  const player = world.agents.find((agent) => agent.role === "player");
  if (!player) throw new Error("no player");
  return player;
}

const RIGS = new Map<string, Rig>();

/** A rig holding the person's built figure, as the view keeps one. */
function rigFor(name: string, look: Appearance, agent: Agent): Rig {
  (agent as unknown as { appearance: Appearance }).appearance = look;
  let rig = RIGS.get(name);
  if (!rig) {
    const figure = figureFor(name, look);
    rig = {
      wrapper: wrapped(figure),
      figure,
      pending: null,
      nodes: new Map(),
      lookKey: lookKeyOf(look),
      phase: 1,
      manner: 0,
      look: { x: 0, y: 0 },
      glance: { x: 0, y: 0 },
      glanceAt: 1,
      face: { jaw: REST_JAW, smile: 0, frown: 0, browUp: 0, browDown: 0, pucker: 0 },
      blink: 100,
      blinkHold: 0,
      prevX: agent.x,
      prevZ: agent.z,
      visualY: 0,
      yaw: agent.yaw,
    };
    RIGS.set(name, rig);
  }
  rig.lookKey = lookKeyOf(look);
  return rig;
}

/** Play one moment of a use (frames at that moment so the eased turn and height settle). */
function play(room: Room, rig: Rig, agent: Agent, object: SimObject, clip: ClipId, stage: UseStage, time: number, frames = 30): void {
  const verb = clip === "sleep" || clip === "nap" ? "sleep" : clip === "eat" ? "eat" : clip === "work" ? "work" : "sit";
  agent.x = object.useX;
  agent.z = object.useZ;
  agent.story = 0;
  agent.action = { type: "use", objectId: object.id, verb, clip, remaining: 100, stage, stageTime: time } as Agent["action"];
  rig.prevX = agent.x;
  rig.prevZ = agent.z;
  for (let frame = 0; frame < frames; frame++) updateCharacter(rig, agent, room.world, 1 / 30, room.probe);
  rig.wrapper.updateMatrixWorld(true);
}

const _v = new THREE.Vector3();
function boneAt(figure: Figure, index: number): THREE.Vector3 {
  return figure.bones[index].getWorldPosition(new THREE.Vector3());
}

/** The lowest posed point among the vertices the hips move (the clothed seat). */
function seatLow(figure: Figure): number {
  let low = Infinity;
  for (const vertex of posedVertices(figure)) if (vertex.bone === "hips" && vertex.world.y < low) low = vertex.world.y;
  return low;
}

describe("placed beds", () => {
  for (const turn of [0, Math.PI / 2, Math.PI, -Math.PI / 2]) {
    it(`lies on a placed bed turned ${turn.toFixed(2)}, the hips on the mattress and the head at its head end`, () => {
      const room = new Room();
      const piece = { id: "tb", kind: "bed" as const, position: { x: 10, z: 7 }, rotation: turn, footprint: { width: 1.15, depth: 1.85 } };
      const use = useOffset(piece as never);
      const bed = room.place("raised-tb", "bed", "bed", "bed", 10, 7, turn, use);
      const floor = surfaceY(10, 7, 0);
      const plan = planLie(bed, room.probe, floor, false);
      expect(plan).not.toBeNull();
      if (!plan) return;
      expect(plan.bed - floor).toBeGreaterThan(0.45);
      expect(plan.bed - floor).toBeLessThan(0.62);
      // The kit bed's head is on its own -z side.
      expect((plan.headX - 10) * -Math.sin(turn) + (plan.headZ - 7) * -Math.cos(turn)).toBeGreaterThan(0.35);
      // Walked up to from a long side instead, it still lies head to the head end.
      const side = room.place("raised-ts", "bed", "bed", "bed", 10, 7, turn, { x: 10 + Math.cos(turn) * 1.1, z: 7 - Math.sin(turn) * 1.1 });
      const across = planLie(side, room.probe, floor, false);
      expect(across).not.toBeNull();
      if (across) expect((across.headX - 10) * -Math.sin(turn) + (across.headZ - 7) * -Math.cos(turn)).toBeGreaterThan(0.35);
      const agent = playerOf(room.world);
      const rig = rigFor("mira", PEOPLE[0].look, agent);
      for (const clip of ["sleep", "nap"] as const) {
        play(room, rig, agent, bed, clip, "hold", 0);
        const low = seatLow(rig.figure!);
        expect(Math.abs(low - plan.bed), `${clip} seat on the mattress`).toBeLessThan(0.03);
        // Getting in, the hips come down on the side edge at a seat's height, not on the headboard.
        play(room, rig, agent, bed, clip, "enter", ENTER_SECONDS[clip] * 0.62);
        expect(boneAt(rig.figure!, BONE.hips).y - floor).toBeLessThan(0.8);
      }
    }, 120000);
  }
});

describe("a desk without a chair", () => {
  it("is worked at standing, the hands on its top, with no seated fold", () => {
    const room = new Room();
    const desk = room.place("raised-td", "desk", "desk", "desk", 10, 7, 0, { x: 10, z: 7 + 0.29 + 0.45 });
    const floor = surfaceY(10, 7, 0);
    for (const clip of ["work", "sit"] as const) {
      const placed = placeClip({ type: "use", objectId: desk.id, verb: clip === "work" ? "work" : "sit", clip, remaining: 5, stage: "hold", stageTime: 0 }, desk, playerOf(room.world), null, room.world, room.probe);
      expect(placed.drop).toBe(0);
      expect(placed.to).not.toBe("type");
      expect(placed.hands.length).toBe(2);
      for (const hand of placed.hands) expect(Math.abs(hand.y - (floor + 0.75))).toBeLessThan(0.05);
      // The body stands in front of the desk, not in it.
      expect(placed.z).toBeGreaterThan(7 + 0.28);
    }
  });
});

describe("placed seats", () => {
  for (const turn of [0, Math.PI / 2, Math.PI, -Math.PI / 2]) {
    it(`sits on a placed seat turned ${turn.toFixed(2)} with the back toward its backrest`, () => {
      const room = new Room();
      const piece = { id: "tc", kind: "seat" as const, position: { x: 10, z: 7 }, rotation: turn, footprint: { width: 0.6, depth: 0.6 } };
      const use = useOffset(piece as never);
      const seat = room.place("raised-tc", "seat", "sofa", "seat", 10, 7, turn, use);
      const placed = placeClip({ type: "use", objectId: seat.id, verb: "sit", clip: "sit", remaining: 5, stage: "hold", stageTime: 0 }, seat, playerOf(room.world), null, room.world, room.probe);
      // The kit seat's backrest stands on its own +z side.
      const backX = 10 + Math.sin(turn) * 0.18;
      const backZ = 7 + Math.cos(turn) * 0.18;
      const ahead = (backX - placed.x) * Math.sin(placed.yaw) + (backZ - placed.z) * Math.cos(placed.yaw);
      expect(ahead).toBeLessThan(-0.05);
      expect(Math.hypot(placed.x - 10, placed.z - 7)).toBeLessThan(0.2);
      expect(placed.cushion).toBeGreaterThan(0.4);
    });
  }
});

describe("lounge nap", () => {
  for (const person of PEOPLE) {
    it(`${person.name} naps inside the lounge's arms and on its seat`, () => {
      const room = new Room();
      // The lounge as the house has it: its back to +z, sat on from -z.
      const sofa = room.place("ash-sofa-test", "sofa", "sofa", "lounge", 7.1, 11.35, Math.PI, { x: 7.1, z: 10.05 });
      const floor = surfaceY(7.1, 11.35, 0);
      const plan = planLie(sofa, room.probe, floor, true);
      expect(plan).not.toBeNull();
      if (!plan) return;
      // The arms' inner faces along the seat's middle line.
      const midZ = plan.headZ;
      let inner = [Infinity, -Infinity];
      for (let x = 7.1 - 1; x <= 7.1 + 1; x += 0.01) {
        const h = room.probe("ash-sofa-test", x, midZ, floor + 1.5, floor + 0.05);
        if (h !== null && h < plan.bed + 0.1) inner = [Math.min(inner[0], x), Math.max(inner[1], x)];
      }
      const agent = playerOf(room.world);
      const rig = rigFor(person.name, person.look, agent);
      play(room, rig, agent, sofa, "nap", "hold", 0);
      let outside = 0;
      let sunk = 0;
      for (const vertex of posedVertices(rig.figure!)) {
        if (vertex.world.x < inner[0] - 0.03 || vertex.world.x > inner[1] + 0.03) outside++;
        if (vertex.world.y < plan.bed - 0.04) sunk++;
      }
      expect(outside, "vertices past an arm").toBe(0);
      expect(sunk, "vertices under the seat").toBe(0);
    }, 120000);
  }
});

describe("a placed lounge turned", () => {
  for (const turn of [0, Math.PI / 2, -Math.PI / 2]) {
    it(`naps inside its arms when turned ${turn.toFixed(2)}`, () => {
      const room = new Room();
      const piece = { id: "tl", kind: "sofa" as const, position: { x: 10, z: 7 }, rotation: turn, footprint: { width: 1.7, depth: 0.72 } };
      const sofa = room.place("raised-tl", "sofa", "sofa", "lounge", 10, 7, turn, useOffset(piece as never));
      const floor = surfaceY(10, 7, 0);
      const plan = planLie(sofa, room.probe, floor, true)!;
      expect(plan).not.toBeNull();
      // The seat measured is its cushions' top, and its whole depth between the front and the back
      // (not the seam between two cushions, nor a cushion's rounded front lip).
      const cushions: number[] = [];
      for (let t = -0.15; t <= 0.15; t += 0.05) {
        for (const b of [-0.3, 0.3]) {
          const h = room.probe("raised-tl", plan.headX + plan.ax * (0.5 + b) + plan.sx * t, plan.headZ + plan.az * (0.5 + b) + plan.sz * t, floor + 1.5, floor + 0.05);
          if (h !== null) cushions.push(h);
        }
      }
      cushions.sort((p, q) => p - q);
      expect(Math.abs(plan.bed - cushions[cushions.length >> 1]), "the seat's top").toBeLessThan(0.03);
      expect(plan.far + plan.edge, "the seat's depth").toBeGreaterThan(0.4);
      // The lounge's long axis (its local x), and the arms' inner faces along it through the seat's
      // middle (the line the head is laid on).
      const ax = Math.cos(turn), az = -Math.sin(turn);
      const along = (plan.headX - 10) * ax + (plan.headZ - 7) * az;
      const ox = plan.headX - ax * along;
      const oz = plan.headZ - az * along;
      let inner = [Infinity, -Infinity];
      for (let d = -1.2; d <= 1.2; d += 0.01) {
        const h = room.probe("raised-tl", ox + ax * d, oz + az * d, floor + 1.5, floor + 0.05);
        if (h !== null && h < plan.bed + 0.1) inner = [Math.min(inner[0], d), Math.max(inner[1], d)];
      }
      const agent = playerOf(room.world);
      const rig = rigFor("mira", PEOPLE[0].look, agent);
      // (A lounge's nap is its recline clip, as the game plays it.)
      play(room, rig, agent, sofa, "recline", "hold", 0);
      let outside = 0;
      for (const vertex of posedVertices(rig.figure!)) {
        const d = (vertex.world.x - ox) * ax + (vertex.world.z - oz) * az;
        if (d < inner[0] - 0.05 || d > inner[1] + 0.05) outside++;
      }
      expect(outside, "vertices past an arm").toBe(0);
      expect(seatLow(rig.figure!) - plan.bed, "the seat on the cushion").toBeLessThan(0.04);
    }, 120000);
  }
});

describe("getting out of bed", () => {
  it("walks forward back to the use point, never backwards", () => {
    const room = new Room();
    const bed = room.place("raised-tx", "bed", "bed", "bed", 10, 7, 0, { x: 10, z: 7 + 1.375 });
    const agent = playerOf(room.world);
    const rig = rigFor("mira", PEOPLE[0].look, agent);
    play(room, rig, agent, bed, "sleep", "hold", 0);
    let last: THREE.Vector3 | null = null;
    let backward = 0;
    let moved = 0;
    const dt = 1 / 30;
    for (let t = 0; t <= EXIT_SECONDS.sleep; t += dt) {
      play(room, rig, agent, bed, "sleep", "exit", t, 1);
      const at = rig.wrapper.position.clone();
      if (last && t > 1.45) {
        const vx = (at.x - last.x) / dt;
        const vz = (at.z - last.z) / dt;
        if (Math.hypot(vx, vz) > 0.1) {
          moved++;
          if (vx * Math.sin(rig.wrapper.rotation.y) + vz * Math.cos(rig.wrapper.rotation.y) < -0.02) backward++;
        }
      }
      last = at;
    }
    expect(moved).toBeGreaterThan(5);
    expect(backward).toBe(0);
  }, 120000);

  it("walks round to the bedside at a walking pace", () => {
    const room = new Room();
    const bed = room.place("raised-ty", "bed", "bed", "bed", 10, 7, 0, { x: 10, z: 7 + 1.375 });
    const agent = playerOf(room.world);
    const rig = rigFor("mira", PEOPLE[0].look, agent);
    let last: THREE.Vector3 | null = null;
    let fastest = 0;
    const dt = 1 / 30;
    for (let t = 0; t <= ENTER_SECONDS.sleep * 0.5; t += dt) {
      play(room, rig, agent, bed, "sleep", "enter", t, 1);
      const at = rig.wrapper.position.clone();
      if (last) fastest = Math.max(fastest, Math.hypot(at.x - last.x, at.z - last.z) / dt);
      last = at;
    }
    expect(fastest).toBeLessThan(1.9);
  }, 120000);
});

describe("stooping to work", () => {
  for (const person of PEOPLE) {
    it(`${person.name} makes the bed and cooks with the head kept up`, () => {
      const room = new Room();
      const bed = room.place("raised-tt", "bed", "bed", "bed", 10, 7, 0, { x: 10, z: 7 + 1.375 });
      const grill = room.place("ash-grill-test", "grill", "grill", "grill", 12, 9, 0, { x: 11, z: 9 });
      const agent = playerOf(room.world);
      const rig = rigFor(person.name, person.look, agent);
      play(room, rig, agent, bed, "tidy", "hold", 0);
      const f = rig.figure!;
      expect(boneAt(f, BONE.head).y, "tidy").toBeGreaterThan(boneAt(f, BONE.hips).y + 0.3);
      play(room, rig, agent, grill, "cook", "hold", 0);
      expect(boneAt(f, BONE.head).y, "cook").toBeGreaterThan(boneAt(f, BONE.hips).y + 0.4);
      const top = surfaceY(12, 9, 0) + 0.7;
      for (const hand of [BONE.handL, BONE.handR]) {
        const at = boneAt(f, hand);
        expect(at.y).toBeGreaterThan(top - 0.02);
        expect(at.y).toBeLessThan(top + 0.22);
      }
    }, 120000);
  }
});

describe("a meal at a table", () => {
  it("eats with the hands at the table and a hand up to the mouth", () => {
    const room = new Room();
    // A table and a chair drawn up to its +z side, facing it.
    room.place("raised-tbl", "table", "counter", "table", 10, 7, 0, { x: 10, z: 7.8 });
    const chair = room.place("raised-ch", "seat", "sofa", "seat", 10, 7.62, 0, { x: 10, z: 7.62 + 0.75 });
    void chair;
    const table = room.world.objects.find((object) => object.id === "raised-tbl")!;
    const agent = playerOf(room.world);
    const rig = rigFor("mira", PEOPLE[0].look, agent);
    const placed = placeClip({ type: "use", objectId: table.id, verb: "eat", clip: "eat", remaining: 5, stage: "hold", stageTime: 0 }, table, agent, rig.figure, room.world, room.probe);
    expect(placed.hands.length).toBe(2);
    let nearest = Infinity;
    for (let step = 0; step < 40; step++) {
      rig.phase += 0.25;
      play(room, rig, agent, table, "eat", "hold", 0, 1);
      const mouth = boneAt(rig.figure!, BONE.head);
      nearest = Math.min(nearest, boneAt(rig.figure!, BONE.handR).distanceTo(mouth));
    }
    expect(nearest).toBeLessThan(0.2);
  }, 120000);
});

describe("a basin with a splashback", () => {
  it("puts the hands over the bowl, in front of the tap and under its top", () => {
    // A pedestal basin used from +z: front lip at z 0.2 (rim 0.82), bowl, a tap at z -0.08 (1.04)
    // and a splashback along the back.
    const FLOOR = 0.34;
    const boxes = [
      { x0: -0.27, x1: 0.27, z0: 0.12, z1: 0.22, top: 0.82 },
      { x0: -0.22, x1: 0.22, z0: -0.04, z1: 0.12, top: 0.78 },
      { x0: -0.03, x1: 0.03, z0: -0.11, z1: -0.05, top: 1.04 },
      { x0: -0.27, x1: 0.27, z0: -0.2, z1: -0.12, top: 1.1 },
    ];
    const probe: ContactProbe = (_id, x, z, from, to) => {
      let best: number | null = null;
      for (const box of boxes) {
        if (x < box.x0 || x > box.x1 || z < box.z0 || z > box.z1) continue;
        const top = box.top + FLOOR;
        if (top > from || top < to) continue;
        if (best === null || top > best) best = top;
      }
      return best;
    };
    const sink = { id: "sink", kind: "sink", label: "sink", x: 0, z: 0, useX: 0, useZ: 0.8 } as unknown as SimObject;
    const plan = planContact("rinse", sink, probe, FLOOR, Math.PI, { x: 0, z: 0.5 }, 0.12, false);
    expect(plan.hands.length).toBe(2);
    for (const hand of plan.hands) {
      expect(hand.y).toBeLessThan(FLOOR + 0.82 + 0.03);
      expect(hand.y).toBeGreaterThan(FLOOR + 0.72);
      expect(hand.z).toBeGreaterThan(-0.04);
      expect(hand.z).toBeLessThan(0.2);
    }
  });
});

describe("sitting down", () => {
  it("lowers onto a chair only once over it", () => {
    const room = new Room();
    const piece = { id: "tq", kind: "seat" as const, position: { x: 10, z: 7 }, rotation: 0, footprint: { width: 0.6, depth: 0.6 } };
    const seat = room.place("raised-tq", "seat", "sofa", "seat", 10, 7, 0, useOffset(piece as never));
    const agent = playerOf(room.world);
    const hold = placeClip({ type: "use", objectId: seat.id, verb: "sit", clip: "sit", remaining: 5, stage: "hold", stageTime: 0 }, seat, agent, null, room.world, room.probe);
    for (let k = 0; k <= 20; k++) {
      const t = (ENTER_SECONDS.sit * k) / 20;
      const placed = placeClip({ type: "use", objectId: seat.id, verb: "sit", clip: "sit", remaining: 5, stage: "enter", stageTime: t }, seat, agent, null, room.world, room.probe);
      const off = Math.hypot(placed.x - hold.x, placed.z - hold.z);
      if (off > 0.12) expect(placed.drop, `t ${t.toFixed(2)}: ${off.toFixed(2)} m short`).toBeLessThan(0.2);
    }
  });

  it("goes round a chair drawn up to a desk, not through its backrest", () => {
    const room = new Room();
    // A desk at z 7 used from +z, and its chair at z 7.55 facing it (backrest toward +z).
    const desk = room.place("raised-dk", "desk", "desk", "desk", 10, 7, 0, { x: 10, z: 7 + 1.25 });
    room.place("raised-dc", "seat", "sofa", "seat", 10, 7.55, 0, { x: 10, z: 7.55 - 0.75 });
    const agent = playerOf(room.world);
    let inside = 0;
    for (let k = 0; k <= 40; k++) {
      const t = (ENTER_SECONDS.work * k) / 40;
      const placed = placeClip({ type: "use", objectId: desk.id, verb: "work", clip: "work", remaining: 5, stage: "enter", stageTime: t }, desk, agent, null, room.world, room.probe);
      // The backrest's slab, widened by a body's half depth: the hips never pass through it.
      if (Math.abs(placed.x - 10) < 0.23 + 0.1 && placed.z > 7.55 + 0.15 && placed.z < 7.55 + 0.21 + 0.1) inside++;
    }
    expect(inside).toBe(0);
  });
});

/** A room walled and floored in build mode on the street lot, with `pieces` placed in it. */
function builtRoom(pieces: FurniturePiece[]): Room {
  const room = new Room();
  expect(callStreetTool(room.world)).toMatch(/Seat placed/);
  room.world.building = { ...room.world.building, furniture: pieces };
  publishHousehold(room.world);
  return room;
}

describe("a room built in build mode", () => {
  it("stands people on its tiled floor, not on the lot under it", () => {
    const room = builtRoom([{ id: "tb", kind: "bed", position: { x: 2, z: 2 }, rotation: 0, footprint: { width: 2, depth: 1.2 } }]);
    try {
      const bed = room.world.objects.find((object) => object.id === "raised-tb")!;
      expect(bed).toBeDefined();
      // (The build view tiles a ground-story room's floor at the finished floor.)
      expect(surfaceY(bed.useX, bed.useZ, 0)).toBeCloseTo(FINISHED_FLOOR, 3);
      expect(surfaceY(bed.x, bed.z, 0)).toBeCloseTo(FINISHED_FLOOR, 3);
      // Outside the walls, the lot's own ground.
      expect(surfaceY(bed.x, bed.z - 6, 0)).toBeLessThan(0.05);
    } finally {
      setWalkField(null);
    }
  });

  for (const person of PEOPLE.slice(0, 2)) {
    it(`${person.name} sleeps and naps on a kit bed placed in it, on the mattress with the head above the pillow`, () => {
      const room = builtRoom([{ id: "tb", kind: "bed", position: { x: 2, z: 2 }, rotation: 0, footprint: { width: 2, depth: 1.2 } }]);
      try {
        const object = room.world.objects.find((item) => item.id === "raised-tb")!;
        // Drawn as the build view draws it: on the tiled floor.
        const bed = room.place(object.id, "bed", "bed", "bed", object.x, object.z, object.yaw, { x: object.useX, z: object.useZ }, FINISHED_FLOOR);
        const plan = planLie(bed, room.probe, FINISHED_FLOOR, false)!;
        expect(plan).not.toBeNull();
        expect(plan.bed - FINISHED_FLOOR).toBeGreaterThan(0.45);
        const agent = playerOf(room.world);
        const rig = rigFor(person.name, person.look, agent);
        for (const clip of ["sleep", "nap"] as const) {
          play(room, rig, agent, bed, clip, "hold", 0);
          const f = rig.figure!;
          let low = Infinity;
          for (const vertex of posedVertices(f)) if (vertex.world.y < low) low = vertex.world.y;
          expect(low - plan.bed, `${clip}: lowest skin above the mattress`).toBeGreaterThan(-0.03);
          expect(seatLow(f) - plan.bed, `${clip}: the seat on the mattress`).toBeLessThan(0.03);
          expect(boneAt(f, BONE.head).y, `${clip}: head above the pillow`).toBeGreaterThan(plan.pillow - 0.02);
          // Lying on the side, the shoulder rests on the mattress too: the body is not propped up on it.
          let chest = Infinity;
          for (const vertex of posedVertices(f)) if (["chest", "armL", "armR"].includes(vertex.bone) && vertex.world.y < chest) chest = vertex.world.y;
          expect(chest - plan.bed, `${clip}: the chest or shoulder down on the mattress`).toBeLessThan(0.03);
        }
      } finally {
        setWalkField(null);
      }
    }, 120000);
  }

  it("works at a desk with no chair standing on its floor, the hands on the top", () => {
    const room = builtRoom([{ id: "td", kind: "desk", position: { x: 2, z: 2 }, rotation: 0, footprint: { width: 1.05, depth: 0.58 } }]);
    try {
      const object = room.world.objects.find((item) => item.id === "raised-td")!;
      const desk = room.place(object.id, "desk", "desk", "desk", object.x, object.z, object.yaw, { x: object.useX, z: object.useZ }, FINISHED_FLOOR);
      const placed = placeClip({ type: "use", objectId: desk.id, verb: "work", clip: "work", remaining: 5, stage: "hold", stageTime: 0 }, desk, playerOf(room.world), null, room.world, room.probe);
      expect(placed.drop).toBe(0);
      expect(placed.y).toBeCloseTo(FINISHED_FLOOR, 3);
      expect(placed.hands.length).toBe(2);
      for (const hand of placed.hands) expect(Math.abs(hand.y - (FINISHED_FLOOR + 0.75))).toBeLessThan(0.05);
    } finally {
      setWalkField(null);
    }
  });
});

describe("a piece drawn anew", () => {
  it("is measured anew, and plans made on the old drawing are let go", () => {
    const scene = new THREE.Scene();
    const roots = new Map<string, THREE.Object3D>();
    const box = (top: number): THREE.Object3D => {
      const mesh = new THREE.Mesh(new THREE.BoxGeometry(1, top, 1));
      mesh.position.y = top / 2;
      const root = new THREE.Group();
      root.add(mesh);
      scene.add(root);
      root.updateMatrixWorld(true);
      return root;
    };
    roots.set("p", box(0.4));
    const probe = createContactProbe(scene, (id) => roots.get(id), () => [], () => ({ x: 0, z: 0, yaw: 0 }));
    expect(probe("p", 0, 0, 2, 0.05)).toBeCloseTo(0.4, 3);
    const before = probe.generation;
    // (Turned or moved in build mode: the old root goes, a new one is drawn for the same piece.)
    scene.remove(roots.get("p")!);
    roots.set("p", box(0.7));
    expect(probe("p", 0, 0, 2, 0.05)).toBeCloseTo(0.7, 3);
    expect(probe.generation).not.toBe(before);
  });
});

describe("a tub", () => {
  it("keeps the soles on the bathroom floor until the body is over it, in and out", () => {
    const world = createWorld(1);
    const tub = { id: "tub-t", kind: "tub", label: "tub", fixture: "tub", chunkId: "ash-house", x: 10, z: 7, yaw: 0, useX: 10, useZ: 8, block: { sx: 0.8, sz: 1.6 }, servings: null, occupantId: null, story: 0 } as unknown as SimObject;
    world.objects.push(tub);
    const agent = playerOf(world);
    const floor = surfaceY(10, 8, 0);
    const begin = placeClip({ type: "use", objectId: tub.id, verb: "work", clip: "soak", remaining: 5, stage: "enter", stageTime: 0 }, tub, agent, null, world, null);
    expect(begin.y).toBeCloseTo(floor, 3);
    const end = placeClip({ type: "use", objectId: tub.id, verb: "work", clip: "soak", remaining: 5, stage: "exit", stageTime: EXIT_SECONDS.soak }, tub, agent, null, world, null);
    expect(end.y).toBeCloseTo(floor, 3);
    const hold = placeClip({ type: "use", objectId: tub.id, verb: "work", clip: "soak", remaining: 5, stage: "hold", stageTime: 0 }, tub, agent, null, world, null);
    expect(hold.y).toBeGreaterThan(floor + 0.05);
  });
});

describe("getting off a lounge or a bed", () => {
  for (const [what, mesh, fixture, clip, use] of [
    ["the lounge after a nap", "sofa", "lounge", "recline", { x: 7.1, z: 10.05 }],
    ["the bed after a nap", "bed", "bed", "nap", { x: 7.1, z: 11.35 + 1.375 }],
  ] as const) {
    it(`leaves ${what} with no slide or snap: the hips move less than 3 cm a sixtieth of a second`, () => {
      const room = new Room();
      const piece = room.place(`piece-${mesh}`, mesh, mesh === "sofa" ? "sofa" : "bed", fixture, 7.1, 11.35, mesh === "sofa" ? Math.PI : 0, use);
      const agent = playerOf(room.world);
      const rig = rigFor("jonah", PEOPLE[1].look, agent);
      play(room, rig, agent, piece, clip, "hold", 0);
      const total = EXIT_SECONDS[clip];
      let last: THREE.Vector3 | null = null;
      let worst = 0;
      let at = "";
      for (let t = 0; t <= total + 1e-6; t += 1 / 60) {
        play(room, rig, agent, piece, clip, "exit", Math.min(t, total), 1);
        const hips = boneAt(rig.figure!, BONE.hips);
        if (last) {
          const step = Math.hypot(hips.x - last.x, hips.z - last.z);
          if (step > worst) {
            worst = step;
            at = t.toFixed(3);
          }
        }
        last = hips;
      }
      expect(worst, `largest step at ${at} s`).toBeLessThan(0.03);
      // And it ends at the use point.
      expect(Math.hypot(rig.wrapper.position.x - use.x, rig.wrapper.position.z - use.z)).toBeLessThan(0.05);
    }, 120000);
  }
});

describe("getting up from a seat", () => {
  it("stands with the hips ahead of the seat, over the feet, never upright over the seat", () => {
    const room = new Room();
    const piece = { id: "tu", kind: "seat" as const, position: { x: 10, z: 7 }, rotation: 0, footprint: { width: 0.6, depth: 0.6 } };
    const seat = room.place("raised-tu", "seat", "sofa", "seat", 10, 7, 0, useOffset(piece as never));
    const agent = playerOf(room.world);
    const rig = rigFor("mira", PEOPLE[0].look, agent);
    const action = (stage: UseStage, t: number) => ({ type: "use", objectId: seat.id, verb: "sit", clip: "sit", remaining: 5, stage, stageTime: t }) as const;
    const hold = placeClip(action("hold", 0), seat, agent, rig.figure, room.world, room.probe);
    const fx = Math.sin(hold.yaw), fz = Math.cos(hold.yaw);
    let upright = 0;
    for (let k = 0; k <= 40; k++) {
      const placed = placeClip(action("exit", (EXIT_SECONDS.sit * k) / 40), seat, agent, rig.figure, room.world, room.probe);
      const ahead = (placed.x - hold.x) * fx + (placed.z - hold.z) * fz;
      // Nearly up, the hips (and the feet under them) are clear of the seat's front.
      if (placed.drop < 0.05 && ahead < 0.25) upright++;
    }
    expect(upright).toBe(0);
  });
});

describe("a lamp on a night table", () => {
  it("is switched standing in front of the table, a hand at the lamp's foot", () => {
    // A night table (top 0.55) and a lamp on it whose own meshes are only its shade.
    const FLOOR = 0.34;
    const table = { x0: -0.25, x1: 0.25, z0: -0.2, z1: 0.2, top: 0.55 };
    const shade = { x0: -0.12, x1: 0.12, z0: -0.12, z1: 0.12, top: 1.12, bottom: 0.85 };
    const probe: ContactProbe = (id, x, z, from, to) => {
      let best: number | null = null;
      const boxes = id === "lamp" ? [shade] : [table, shade];
      for (const box of boxes) {
        if (x < box.x0 || x > box.x1 || z < box.z0 || z > box.z1) continue;
        const top = box.top + FLOOR;
        if (top > from || top < to) continue;
        if (best === null || top > best) best = top;
      }
      return best;
    };
    const lamp = { id: "lamp", kind: "lamp", label: "lamp", fixture: "lamp", x: 0, z: 0, useX: 0, useZ: 0.85 } as unknown as SimObject;
    const plan = planContact("work", lamp, probe, FLOOR, Math.PI, { x: 0, z: 0.5 }, 0.12, true);
    expect(plan.standing).toBe(true);
    // The hips stand back from the table's front by more than the feet reach ahead of them.
    expect(plan.hipZ - table.z1).toBeGreaterThan(0.22);
    expect(plan.hands.length).toBeGreaterThan(0);
    const hand = plan.hands[0];
    expect(Math.hypot(hand.x - lamp.x, hand.z - lamp.z)).toBeLessThan(0.06);
    expect(hand.y).toBeGreaterThan(FLOOR + table.top);
    expect(hand.y).toBeLessThan(FLOOR + shade.bottom);
  });
});

describe("a chair drawn with its seat off its centre", () => {
  it("is sat on, not behind its backrest, and the meal is set on the table before it", () => {
    // As the house's dining chair is drawn: its seat ahead of where it stands, the backrest at its
    // centre, and the table beyond the seat. Used from behind the backrest, facing the table (-z).
    const boxes = [
      { x0: -0.22, x1: 0.22, z0: 10.7, z1: 11.0, top: 0.5 },
      { x0: -0.22, x1: 0.22, z0: 11.0, z1: 11.07, top: 0.92 },
      { x0: -0.6, x1: 0.6, z0: 9.8, z1: 10.7, top: 0.77 },
    ];
    const probe: ContactProbe = (_id, x, z, from, to) => {
      let best: number | null = null;
      for (const box of boxes) {
        if (x < box.x0 || x > box.x1 || z < box.z0 || z > box.z1) continue;
        if (box.top > from || box.top < to) continue;
        if (best === null || box.top > best) best = box.top;
      }
      return best;
    };
    const chair = { id: "chair", kind: "sofa", label: "chair", fixture: "seat", x: 0, z: 11.05, useX: 0, useZ: 11.62 } as unknown as SimObject;
    const plan = planContact("eat", chair, probe, 0, Math.PI, { x: 0, z: 11.15 }, 0.12, true);
    expect(plan.seat).toBeCloseTo(0.5, 2);
    expect(plan.hipZ).toBeGreaterThan(10.72);
    expect(plan.hipZ).toBeLessThan(11.0);
    expect(plan.hands.length).toBe(2);
    for (const hand of plan.hands) {
      expect(hand.z).toBeLessThan(10.7);
      expect(Math.abs(hand.y - 0.77)).toBeLessThan(0.06);
    }
  });
});

describe("swinging into bed", () => {
  for (const person of PEOPLE.slice(0, 2)) {
    it(`${person.name}'s shoes stay out of the mattress while lying down`, () => {
      const room = new Room();
      const bed = room.place("raised-sw", "bed", "bed", "bed", 10, 7, 0, { x: 10, z: 7 + 1.375 });
      const floor = surfaceY(10, 7, 0);
      const plan = planLie(bed, room.probe, floor, false)!;
      const agent = playerOf(room.world);
      const rig = rigFor(person.name, person.look, agent);
      for (const clip of ["nap", "sleep"] as const) {
        let worst = 0;
        let at = "";
        for (let k = 0; k <= 20; k++) {
          const t = ENTER_SECONDS[clip] * (0.5 + 0.5 * (k / 20));
          play(room, rig, agent, bed, clip, "enter", t, 1);
          for (const vertex of posedVertices(rig.figure!)) {
            if (vertex.bone !== "footL" && vertex.bone !== "footR") continue;
            const top = room.probe(bed.id, vertex.world.x, vertex.world.z, floor + 1.6, floor + 0.12);
            // (Inside the bed's footprint, under its top: through the mattress or the frame.)
            if (top === null || top > plan.bed + 0.05) continue;
            const under = top - 0.02 - vertex.world.y;
            if (under > worst) {
              worst = under;
              at = `${clip} ${t.toFixed(2)} s ${vertex.bone}`;
            }
          }
        }
        expect(worst, `deepest shoe point in the bed: ${at}`).toBeLessThan(0.03);
      }
    }, 120000);
  }
});

void _v;
