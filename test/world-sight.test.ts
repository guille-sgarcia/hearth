import * as THREE from "three";
import { describe, expect, it } from "vitest";
import { queueUse, stairWay, stopAction } from "../src/sim/actions";
import { deserializeWorld, serializeWorld } from "../src/sim/save";
import { adoptStructure, publishHousehold } from "../src/sim/build-life";
import { simulate } from "../src/sim/simulate";
import type { Agent, SimObject, World } from "../src/sim/types";
import { createWorld } from "../src/sim/world";
import { createCamera, playFocus, updateCamera } from "../src/view/camera";
import { canopyHides, easeWallPicture, isCanopy, setStub, SHORT_STUB, sightTargets, STUB_RISE } from "../src/view/neighborhood";
import { pickUseMesh } from "../src/view/pick-object";
import { walkField } from "../src/building/occupy";
import { BODY_RADIUS, bodyBlocked, findPath } from "../src/sim/grid";
import { pointBlocked } from "../src/sim/layout";

const FLOOR = 0.34;
const player = (world: World): Agent => world.agents.find((agent) => agent.role === "player")!;
const piece = (world: World, id: string): SimObject => world.objects.find((object) => object.id === id)!;

/** Where the play camera stands, at its defaults, for a person standing at (x, z) on the ground floor. */
function defaultCamera(x: number, z: number): THREE.Vector3 {
  const rig = createCamera(1.6);
  const planar = Math.cos(rig.pitch) * rig.distance;
  return new THREE.Vector3(x + Math.sin(rig.yaw) * planar, FLOOR + 1.15 + Math.sin(rig.pitch) * rig.distance, z + Math.cos(rig.yaw) * planar);
}

/** True when the straight line from a to b passes through the box. */
function crosses(a: THREE.Vector3, b: THREE.Vector3, box: THREE.Box3): boolean {
  const dir = b.clone().sub(a);
  const reach = dir.length();
  const ray = new THREE.Ray(a, dir.normalize());
  const hit = new THREE.Vector3();
  return ray.intersectBox(box, hit) !== null && hit.distanceTo(a) < reach;
}

function blockBox(object: SimObject, height: number): THREE.Box3 {
  const sx = object.block!.sx / 2;
  const sz = object.block!.sz / 2;
  return new THREE.Box3(new THREE.Vector3(object.x - sx, FLOOR, object.z - sz), new THREE.Vector3(object.x + sx, FLOOR + height, object.z + sz));
}

function quiet(world: World, keep: string): void {
  for (const agent of world.agents) {
    agent.action = null;
    agent.queue = [];
    agent.socialCooldown = 400;
    agent.needs = { hunger: 95, energy: 95, social: 95, purpose: 95 };
    agent.motives = { fun: 95, hygiene: 95 };
    if (agent.id !== keep) agent.x += 60;
  }
  for (const object of world.objects) object.occupantId = null;
}

describe("the camera while someone walks", () => {
  it("keeps the orbit on them, and eases past a wall instead of yanking", () => {
    const rig = createCamera(1.6);
    const focus = new THREE.Vector3(10, 1.5, 8);
    updateCamera(rig, focus, 1, []);
    const offset = rig.camera.position.clone().sub(focus);
    const walked = new THREE.Vector3(11.4, 1.5, 8.3);
    updateCamera(rig, walked, 0.016, []);
    expect(rig.camera.position.clone().sub(walked).distanceTo(offset)).toBeLessThan(0.08);

    const dist = rig.camera.position.distanceTo(walked);
    const wall = new THREE.Mesh(new THREE.BoxGeometry(3, 3, 3));
    wall.position.copy(walked).add(offset.clone().normalize().multiplyScalar(dist * 0.45));
    wall.updateMatrixWorld(true);
    updateCamera(rig, walked, 0.016, [wall]);
    const pulled = dist - rig.camera.position.distanceTo(walked);
    expect(pulled).toBeGreaterThan(0);
    expect(pulled).toBeLessThan(0.45);
  });

  it("keeps a free orbit where the player set it while someone walks, and follow returns to them", () => {
    const rig = createCamera(1.6);
    const orbit = new THREE.Vector3(4, 1.5, 2);
    const life = new THREE.Vector3(4, 1.5, 2);
    const home = playFocus(false, orbit, life);
    updateCamera(rig, home, 1, []);
    const offset = rig.camera.position.clone().sub(home);
    life.set(9, 1.6, 6);
    const stayed = playFocus(false, orbit, life);
    updateCamera(rig, stayed, 0.016, []);
    expect(stayed.x).toBe(4);
    expect(stayed.z).toBe(2);
    expect(orbit.y).toBe(1.5);
    expect(rig.camera.position.clone().sub(stayed).distanceTo(offset)).toBeLessThan(0.02);
    const back = playFocus(true, orbit, life);
    expect(back.x).toBe(life.x);
    expect(back.z).toBe(life.z);
    expect(orbit.x).toBe(life.x);
    expect(orbit.y).toBe(life.y);
  });
});

describe("the reader at a bookcase", () => {
  it("is in sight of the default camera: the shelves never stand between it and her head", () => {
    const world = createWorld(1);
    for (const id of ["ash-bookcase", "ash-bedroom-bookcase"]) {
      const shelves = piece(world, id);
      const head = new THREE.Vector3(shelves.useX, FLOOR + 1.6, shelves.useZ);
      const camera = defaultCamera(shelves.useX, shelves.useZ);
      // The kit bookcase stands about 1.9 m tall.
      expect(crosses(camera, head, blockBox(shelves, 1.95)), id).toBe(false);
    }
  });
});

describe("the garage and the porch caps", () => {
  it("are put away while they stand between the default camera and someone at the washer", () => {
    const world = createWorld(1);
    const washer = piece(world, "ash-washer");
    const me = player(world);
    me.x = washer.useX;
    me.z = washer.useZ;
    me.action = { type: "use", objectId: washer.id, verb: "work", clip: "wash", remaining: 6, stage: "hold", stageTime: 0 };
    // The garage west of Ash House, as the scene tags it when it loads.
    const garage = new THREE.Group();
    garage.userData.hearth_canopy = true;
    const roof = new THREE.Mesh(new THREE.BoxGeometry(3.4, 1.2, 4.2));
    roof.name = "Garage_1";
    roof.position.set(1.9, 3.0, 4.9);
    garage.add(roof);
    garage.updateMatrixWorld(true);
    expect(isCanopy(roof)).toBe(true);
    const box = new THREE.Box3().setFromObject(roof);
    const camera = defaultCamera(me.x, me.z);
    const targets = sightTargets(world, me, { x: me.x, y: FLOOR, z: me.z });
    expect(targets.some((target) => canopyHides(box, camera.x, camera.y, camera.z, target.x, target.y, target.z))).toBe(true);
    // A plain mesh with no tag and no canopy name is not one.
    expect(isCanopy(new THREE.Mesh(new THREE.BoxGeometry(1, 1, 1)))).toBe(false);
  });

  it("are tested against the piece in use at hand height, not only the head", () => {
    const world = createWorld(1);
    const grill = piece(world, "ash-grill");
    const me = player(world);
    me.action = { type: "use", objectId: grill.id, verb: "work", clip: "cook", remaining: 6, stage: "hold", stageTime: 0 };
    const targets = sightTargets(world, me, { x: grill.useX, y: 0.02, z: grill.useZ });
    expect(targets.some((target) => Math.abs(target.x - grill.x) < 1e-6 && Math.abs(target.z - grill.z) < 1e-6 && target.y > 0.8 && target.y < 1.2)).toBe(true);
    expect(targets.some((target) => target.y < 0.8)).toBe(true);
  });
});

describe("picking a piece", () => {
  function camera(from: THREE.Vector3, at: THREE.Vector3): THREE.Raycaster {
    const ray = new THREE.Raycaster();
    ray.set(from, at.clone().sub(from).normalize());
    return ray;
  }

  it("clicks through a shower's glass to the toilet behind it", () => {
    const world = createWorld(1);
    const toilet = piece(world, "ash-toilet");
    const shower = piece(world, "ash-shower");
    const glass = new THREE.Mesh(new THREE.PlaneGeometry(2, 2.2), new THREE.MeshStandardMaterial({ transparent: true, opacity: 0.35, side: THREE.DoubleSide }));
    glass.position.set(toilet.x - 0.6, 1.2, toilet.z);
    glass.rotation.y = Math.PI / 2;
    const screen = new THREE.Group();
    screen.add(glass);
    const bowl = new THREE.Mesh(new THREE.BoxGeometry(0.4, 0.8, 0.6), new THREE.MeshStandardMaterial());
    bowl.position.set(toilet.x, FLOOR + 0.4, toilet.z);
    screen.updateMatrixWorld(true);
    bowl.updateMatrixWorld(true);
    const meshes = new Map<string, THREE.Object3D>([
      [shower.id, screen],
      [toilet.id, bowl],
    ]);
    const ray = camera(new THREE.Vector3(toilet.x - 5, 3, toilet.z), new THREE.Vector3(toilet.x, FLOOR + 0.5, toilet.z));
    expect(pickUseMesh(ray, meshes, world.objects)?.id).toBe("ash-toilet");
    // An opaque panel in the same place still takes the click.
    (glass.material as THREE.MeshStandardMaterial).transparent = false;
    (glass.material as THREE.MeshStandardMaterial).opacity = 1;
    expect(pickUseMesh(ray, meshes, world.objects)?.id).toBe("ash-shower");
  });

  it("opens a lamp's menu from a click on its stem or the stand under it, not only its shade", () => {
    const world = createWorld(1);
    const lamp = piece(world, "ash-lamp");
    const shade = new THREE.Mesh(new THREE.CylinderGeometry(0.15, 0.18, 0.2), new THREE.MeshStandardMaterial());
    shade.position.set(lamp.x, 1.02, lamp.z);
    shade.updateMatrixWorld(true);
    const meshes = new Map<string, THREE.Object3D>([[lamp.id, shade]]);
    // Aimed below the shade, at the nightstand it stands on.
    const ray = camera(new THREE.Vector3(lamp.x - 4, 3, lamp.z), new THREE.Vector3(lamp.x, 0.55, lamp.z));
    expect(pickUseMesh(ray, meshes, world.objects)?.id).toBe("ash-lamp");
  });
});

describe("pieces placed in build mode, by reach", () => {
  it("are marked unreachable when walls close them in, however much room is inside", () => {
    const world = createWorld(1);
    const model = adoptStructure(world.building, "ash-house");
    // A closed 2.4 m pen in the open living room, a chair in the middle of it.
    const corners = [
      { x: 6.0, z: 8.9 },
      { x: 8.6, z: 8.9 },
      { x: 8.6, z: 10.6 },
      { x: 6.0, z: 10.6 },
    ];
    corners.forEach((a, index) => {
      const b = corners[(index + 1) % corners.length];
      model.walls.push({ id: `pen-${index}`, a, b, thickness: 0.12, height: 2.4, interior: "plaster", story: 0, paid: 0 });
    });
    model.furniture = [
      { id: "penned", kind: "seat", position: { x: 7.3, z: 9.75 }, rotation: 0, footprint: { width: 0.5, depth: 0.5 } },
      // (The kit seat's backrest stands on its local +z side: unturned, it faces -z.)
      { id: "free", kind: "seat", position: { x: 12.2, z: 10.0 }, rotation: 0, footprint: { width: 0.5, depth: 0.5 } },
    ];
    world.building = model;
    world.buildRevision += 1;
    publishHousehold(world);
    const penned = piece(world, "raised-penned");
    const free = piece(world, "raised-free");
    expect(penned.unreachable).toBe(true);
    expect(free.unreachable).toBeFalsy();
    // The free chair is used from its front (it faces -z), not from its side.
    expect(free.useZ).toBeLessThan(free.z - 0.3);
    expect(Math.abs(free.useX - free.x)).toBeLessThan(0.35);
    const result = queueUse(world, player(world), penned.id, "sit");
    expect(result.ok).toBe(false);
  });
});

describe("a meal off the grill", () => {
  it("is eaten: a full Cook out puts the meal on the list and it feeds the cook", () => {
    const world = createWorld(1);
    const me = player(world);
    quiet(world, me.id);
    const grill = piece(world, "ash-grill");
    me.x = grill.useX;
    me.z = grill.useZ;
    me.needs.hunger = 30;
    expect(queueUse(world, me, grill.id, "cook-out").ok).toBe(true);
    let sawMeal = false;
    for (let t = 0; t < 400 && !sawMeal; t += 0.05) {
      simulate(world, 0.05);
      const now = me.action;
      const next = now?.type === "go" && now.next.type === "use" ? now.next : now?.type === "use" ? now : null;
      if (next && next.objectId !== grill.id && next.label === "Eat the meal") sawMeal = true;
    }
    expect(sawMeal).toBe(true);
    const start = me.needs.hunger;
    for (let t = 0; t < 400 && me.action; t += 0.05) simulate(world, 0.05);
    expect(me.needs.hunger).toBeGreaterThan(start + 20);
  });

  it("is not served after a cook the player stopped part way", () => {
    const world = createWorld(1);
    const me = player(world);
    quiet(world, me.id);
    const grill = piece(world, "ash-grill");
    me.x = grill.useX;
    me.z = grill.useZ;
    expect(queueUse(world, me, grill.id, "cook-out").ok).toBe(true);
    for (let t = 0; t < 60; t += 0.05) {
      simulate(world, 0.05);
      if (me.action?.type === "use" && me.action.stage === "hold") break;
    }
    const cooking = me.action;
    if (cooking?.type === "use") cooking.stage = "exit";
    for (let t = 0; t < 30 && me.action; t += 0.05) simulate(world, 0.05);
    expect(me.queue ?? []).toEqual([]);
  });
});

function until(world: World, ready: () => boolean, seconds = 45): boolean {
  for (let t = 0; t < seconds && !ready(); t += 0.25) simulate(world, 0.25);
  return ready();
}

describe("food in hand", () => {
  it("keeps fridge food in hand until a later meal, then leaves the dish dirty until it is washed", () => {
    const world = createWorld(1);
    const me = player(world);
    quiet(world, me.id);
    const fridge = piece(world, "ash-fridge");
    const before = fridge.servings ?? 0;
    me.x = fridge.useX;
    me.z = fridge.useZ;
    me.story = fridge.story ?? 0;
    me.needs.hunger = 30;
    expect(queueUse(world, me, fridge.id, "snack").ok).toBe(true);
    expect(until(world, () => me.carried?.kind === "food")).toBe(true);
    expect(me.carried).toEqual({ kind: "food", from: "fridge" });
    expect(fridge.servings).toBe(before - 1);
    expect(me.needs.hunger).toBeLessThan(34);
    expect(until(world, () => me.carried?.kind === "dish" && me.action === null)).toBe(true);
    expect(me.carried).toEqual({ kind: "dish", dirty: true });
    expect(me.needs.hunger).toBeGreaterThan(45);

    const loaded = deserializeWorld(serializeWorld(world));
    expect(loaded.agents.find((agent) => agent.id === me.id)?.carried).toEqual({ kind: "dish", dirty: true });
    const raw = JSON.parse(serializeWorld(world)) as { world: { agents: { id: string; carried?: unknown }[] } };
    const saved = raw.world.agents.find((agent) => agent.id === me.id);
    if (saved) saved.carried = { kind: "spoon" };
    const cleaned = deserializeWorld(JSON.stringify(raw));
    expect(cleaned.agents.find((agent) => agent.id === me.id)?.carried).toBeUndefined();

    const sink = piece(world, "ash-sink");
    me.x = sink.useX;
    me.z = sink.useZ;
    me.story = sink.story ?? 0;
    expect(queueUse(world, me, sink.id, "wash").ok).toBe(true);
    expect(until(world, () => me.carried === undefined && me.action === null)).toBe(true);
    expect(me.carried).toBeUndefined();
  });

  it("keeps a meal from the counter in hand, and eating it is the next action", () => {
    const world = createWorld(1);
    const me = player(world);
    quiet(world, me.id);
    const counter = piece(world, "ash-counter");
    me.x = counter.useX;
    me.z = counter.useZ;
    me.story = counter.story ?? 0;
    me.needs.hunger = 40;
    expect(queueUse(world, me, counter.id, "cook").ok).toBe(true);
    expect(until(world, () => me.carried?.kind === "food")).toBe(true);
    expect(me.carried).toEqual({ kind: "food", from: "counter" });
    expect(me.needs.hunger).toBeLessThan(44);
    const eating =
      me.queue?.some((item) => item.label === "Eat the meal") ||
      (me.action?.type === "go" && me.action.next.type === "use" && me.action.next.label === "Eat the meal") ||
      (me.action?.type === "use" && me.action.label === "Eat the meal");
    expect(eating).toBe(true);
  });

  it("does not take food when a snack is stopped, and a stopped wash leaves the dish dirty", () => {
    const world = createWorld(1);
    const me = player(world);
    quiet(world, me.id);
    const fridge = piece(world, "ash-fridge");
    const before = fridge.servings;
    me.x = fridge.useX;
    me.z = fridge.useZ;
    me.story = fridge.story ?? 0;
    expect(queueUse(world, me, fridge.id, "snack").ok).toBe(true);
    expect(until(world, () => me.action?.type === "use" && me.action.stage === "hold")).toBe(true);
    stopAction(world, me);
    expect(until(world, () => me.action === null)).toBe(true);
    expect(me.carried).toBeUndefined();
    expect(fridge.servings).toBe(before);

    me.carried = { kind: "dish", dirty: true };
    const sink = piece(world, "ash-sink");
    me.x = sink.useX;
    me.z = sink.useZ;
    expect(queueUse(world, me, sink.id, "wash").ok).toBe(true);
    expect(until(world, () => me.action?.type === "use" && me.action.stage === "hold")).toBe(true);
    stopAction(world, me);
    expect(until(world, () => me.action === null)).toBe(true);
    expect(me.carried).toEqual({ kind: "dish", dirty: true });
  });
});

describe("the house phone, answered from across the house", () => {
  it("brings a free member of the household over to answer when nobody stands by", () => {
    const world = createWorld(1);
    const me = player(world);
    quiet(world, me.id);
    const phone = piece(world, "ash-phone");
    const adele = world.agents.find((agent) => agent.id === "adele")!;
    // Adele is home, in the kitchen, rooms from the phone, chatting with Ren (who is out).
    const ren = world.agents.find((agent) => agent.id === "ren")!;
    adele.x = 7.5;
    adele.z = 6.2;
    adele.story = 0;
    adele.action = { type: "talk", partnerId: ren.id, remaining: 999 };
    ren.action = { type: "talk", partnerId: adele.id, remaining: 999 };
    me.x = phone.useX;
    me.z = phone.useZ;
    expect(queueUse(world, me, phone.id, "chat").ok).toBe(true);
    let answered = false;
    for (let t = 0; t < 90 && !answered; t += 0.05) {
      simulate(world, 0.05);
      const now = adele.action as Agent["action"];
      if (now?.type === "use" && now.clip === "answer") answered = true;
    }
    expect(answered).toBe(true);
    expect(Math.hypot(adele.x - me.x, adele.z - me.z)).toBeLessThan(1.6);
    expect(Math.hypot(adele.x - me.x, adele.z - me.z)).toBeGreaterThan(0.6);
    // The phone stays the caller's.
    expect(phone.occupantId).toBe(me.id);
  });
});

describe("the stairs' card", () => {
  it("is anchored at the end of the stair on the person's own floor", () => {
    const world = createWorld(1);
    const me = player(world);
    const stair = walkField().stairs[0];
    me.story = 0;
    const up = stairWay(me, stair.id)!;
    expect(up.here.x).toBeCloseTo(stair.foot.x, 5);
    expect(up.here.y).toBeCloseTo(stair.fromY, 5);
    me.story = stair.toStory;
    const down = stairWay(me, stair.id)!;
    expect(down.here.x).toBeCloseTo(stair.land.x, 5);
    expect(down.here.z).toBeCloseTo(stair.land.z, 5);
    expect(down.here.y).toBeCloseTo(stair.toY, 5);
  });
});

describe("cut walls", () => {
  function wall(length: number, base: number, height: number): THREE.Mesh {
    const mesh = new THREE.Mesh(new THREE.BoxGeometry(length, height, 0.14), new THREE.MeshStandardMaterial({ color: "#f4e4d0" }));
    mesh.position.set(0, base + height / 2, 0);
    const parent = new THREE.Group();
    parent.add(mesh);
    parent.updateMatrixWorld(true);
    return mesh;
  }

  it("come down to a stub of a darker shade, and stand back up in their own colour", () => {
    const mesh = wall(3, FLOOR, 2.4);
    const own = mesh.material;
    setStub(mesh, true, FLOOR);
    mesh.updateMatrixWorld(true);
    const box = new THREE.Box3().setFromObject(mesh);
    expect(box.max.y).toBeCloseTo(FLOOR + STUB_RISE, 3);
    expect(mesh.visible).toBe(true);
    const cut = (mesh.material as THREE.MeshStandardMaterial).color;
    expect(cut.getHSL({ h: 0, s: 0, l: 0 }).l).toBeLessThan((own as THREE.MeshStandardMaterial).color.getHSL({ h: 0, s: 0, l: 0 }).l);
    setStub(mesh, false);
    expect(mesh.material).toBe(own);
  });

  it("eases cut, hide, and show instead of jumping the wall", () => {
    const mesh = wall(3, FLOOR, 2.4);
    const full = mesh.scale.y;
    const fullPos = mesh.position.y;
    easeWallPicture(mesh, "cut", 0.016, FLOOR);
    expect(mesh.visible).toBe(true);
    expect(mesh.scale.y).toBeLessThan(full);
    expect(mesh.scale.y).toBeGreaterThan(full * 0.7);
    for (let i = 0; i < 70; i++) easeWallPicture(mesh, "cut", 0.016, FLOOR);
    mesh.updateMatrixWorld(true);
    expect(new THREE.Box3().setFromObject(mesh).max.y).toBeCloseTo(FLOOR + STUB_RISE, 2);

    const stubScale = mesh.scale.y;
    easeWallPicture(mesh, "hide", 0.016);
    expect(mesh.visible).toBe(true);
    expect(mesh.scale.y).toBeLessThan(stubScale);
    for (let i = 0; i < 70; i++) easeWallPicture(mesh, "hide", 0.016);
    expect(mesh.visible).toBe(false);

    easeWallPicture(mesh, "show", 0.016);
    expect(mesh.visible).toBe(true);
    expect(mesh.scale.y).toBeLessThan(full * 0.5);
    for (let i = 0; i < 80; i++) easeWallPicture(mesh, "show", 0.016);
    expect(mesh.scale.y).toBeCloseTo(full, 2);
    expect(mesh.position.y).toBeCloseTo(fullPos, 2);
    expect(mesh.visible).toBe(true);
  });

  it("put away a sliver too short to read as a wall, and window trim that starts above the stub", () => {
    const sliver = wall(SHORT_STUB - 0.2, FLOOR, 2.4);
    setStub(sliver, true, FLOOR);
    expect(sliver.visible).toBe(false);
    setStub(sliver, false);
    expect(sliver.visible).toBe(true);
    const trim = wall(1.4, 0.78, 1.3);
    setStub(trim, true, FLOOR);
    expect(trim.visible).toBe(false);
  });
});

describe("the loft", () => {
  it("has a den to use up there: its pieces stand on the upper floor and block it, not the ground", () => {
    const world = createWorld(1);
    for (const id of ["ash-loft-sofa", "ash-loft-bookcase"]) {
      const den = piece(world, id);
      expect(den.story, id).toBe(1);
      expect(bodyBlocked(den.x, den.z, 0.05, 1), id).toBe(true);
      expect(bodyBlocked(den.useX, den.useZ, BODY_RADIUS, 1), id).toBe(false);
    }
    const sofa = piece(world, "ash-loft-sofa");
    expect(bodyBlocked(sofa.x, sofa.z, 0.05, 1)).toBe(true);
    expect(bodyBlocked(sofa.x, sofa.z + 0.3, 0.05, 0)).toBe(false);
  });

  it("is reached from the kitchen by the stairs, and its sofa is sat on up there", () => {
    const world = createWorld(1);
    const me = player(world);
    quiet(world, me.id);
    me.x = 7.5;
    me.z = 6.2;
    me.story = 0;
    expect(queueUse(world, me, "ash-loft-sofa", "sit").ok).toBe(true);
    let held = false;
    for (let t = 0; t < 120 && !held; t += 0.05) {
      simulate(world, 0.05);
      const now = me.action as Agent["action"];
      held = now?.type === "use" && now.objectId === "ash-loft-sofa" && now.stage === "hold";
    }
    expect(held).toBe(true);
    expect(me.story).toBe(1);
    // Seated on the sofa's own spot, not on the nearest cell centre short of it.
    const sofa = piece(world, "ash-loft-sofa");
    expect(Math.hypot(me.x - sofa.useX, me.z - sofa.useZ)).toBeLessThan(0.05);
  });

  it("ends an upstairs walk on its exact point even over a solid on the ground below", () => {
    createWorld(1);
    // (7.2, 11.2) is inside the living-room sofa downstairs and open floor in the loft.
    expect(pointBlocked(7.2, 11.2)).toBe(true);
    expect(bodyBlocked(7.2, 11.2, 0, 1)).toBe(false);
    const path = findPath(9.0, 10.0, 7.2, 11.2, 1);
    expect(path).not.toBeNull();
    expect(path![path!.length - 1]).toMatchObject({ x: 7.2, z: 11.2 });
  });
});
