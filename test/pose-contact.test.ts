import { beforeAll, describe, expect, it } from "vitest";
import * as THREE from "three";
import { readFileSync } from "node:fs";
import { GLTFLoader } from "three/examples/jsm/loaders/GLTFLoader.js";
import { makeAppearance, type Appearance } from "../src/sim/appearance";
import type { Agent, ClipId, SimObject, UseStage, World } from "../src/sim/types";
import { createWorld } from "../src/sim/world";
import { EXIT_SECONDS, ENTER_SECONDS } from "../src/sim/object-actions";
import { useOffset } from "../src/sim/build-life";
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
  place(id: string, mesh: string, kind: string, fixture: string, x: number, z: number, yaw: number, use: { x: number; z: number }): SimObject {
    const root = KIT.get(mesh)!.clone(true);
    root.position.set(x, surfaceY(x, z, 0), z);
    root.rotation.y = yaw;
    this.scene.add(root);
    this.scene.updateMatrixWorld(true);
    this.roots.set(id, root);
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

void _v;
