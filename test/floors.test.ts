import { afterEach, describe, expect, it } from "vitest";

import { floorPrice } from "../src/building/cost.ts";
import { localToCity } from "../src/building/geom.ts";
import { liveBlocked, plateTopAt, publishModel, setWalkField, stairVisual } from "../src/building/occupy.ts";
import { createHousehold } from "../src/building/sample.ts";
import {
  canonicalFloorY,
  EXTERIOR_GROUND,
  FINISHED_FLOOR,
  flightSteps,
  UPPER_SLAB_TOP,
} from "../src/building/stories.ts";
import { tryAddFloor, tryAddOpening, tryAddStair, tryAddWall, tryRemoveFloor } from "../src/building/validate.ts";
import { progressAction, queueUse, takeNotices } from "../src/sim/actions.ts";
import type { Action } from "../src/sim/types.ts";
import { createWorld } from "../src/sim/world.ts";
import type { FloorSpan, HouseholdModel, StairRun, WallSegment } from "../src/building/model.ts";
import { surfaceY } from "../src/view/character.ts";

const ANCHOR = { x: 48, z: -28, yaw: 0 };
const RECT = { a: { x: 0, z: 0 }, b: { x: 10, z: 6 } };

function must<T>(result: { ok: true; value: T } | { ok: false; issues: { message: string }[] }): T {
  if (!result.ok) throw new Error(result.issues.map((issue) => issue.message).join("; "));
  return result.value;
}

function floor(story: number): FloorSpan {
  return { id: `floor-${story}`, ...RECT, a: { ...RECT.a }, b: { ...RECT.b }, story, finish: "oak", paid: floorPrice(RECT) };
}

function stair(id: string, x: number, story: number, rise: number): StairRun {
  return {
    id,
    position: { x, z: 3 },
    rotation: 0,
    width: 1,
    run: 3.2,
    rise,
    steps: flightSteps(rise),
    direction: "up",
    story,
    paid: 14,
  };
}

function stacked(): HouseholdModel {
  let model = createHousehold("stacked", "stacked-house");
  model.cityAnchor = { ...ANCHOR };
  for (const story of [0, 1, 2]) model = must(tryAddFloor(model, floor(story)));
  const rise01 = canonicalFloorY(1) - canonicalFloorY(0);
  const rise12 = canonicalFloorY(2) - canonicalFloorY(1);
  model = must(tryAddStair(model, stair("up-1", 2.6, 0, rise01)));
  model = must(tryAddStair(model, stair("up-2", 7.4, 1, rise12)));
  return model;
}

describe("player-built floors and stairs", () => {
  afterEach(() => setWalkField(null));

  it("keeps the interior floor, the lot, and the upper slab at the house heights", () => {
    expect(EXTERIOR_GROUND).toBe(0);
    expect(FINISHED_FLOOR).toBe(0.34);
    expect(canonicalFloorY(0)).toBe(FINISHED_FLOOR);
    expect(canonicalFloorY(1)).toBe(UPPER_SLAB_TOP);
    expect(UPPER_SLAB_TOP).toBeCloseTo(2.88, 5);
    expect(canonicalFloorY(2)).toBeGreaterThan(UPPER_SLAB_TOP);

    const model = stacked();
    publishModel(model);
    const inside = localToCity(model.cityAnchor, { x: 5, z: 3 });
    const outside = localToCity(model.cityAnchor, { x: 14, z: 3 });
    expect(plateTopAt(inside.x, inside.z, 0)).toBeCloseTo(0.34, 5);
    expect(plateTopAt(inside.x, inside.z, 1)).toBeCloseTo(2.88, 5);
    expect(plateTopAt(inside.x, inside.z, 2)).toBeCloseTo(canonicalFloorY(2), 5);
    expect(plateTopAt(outside.x, outside.z, 1)).toBeUndefined();
    expect(surfaceY(outside.x, outside.z, 0)).toBe(EXTERIOR_GROUND);
    expect(surfaceY(inside.x, inside.z, 0)).toBeCloseTo(0.34, 5);
    expect(surfaceY(inside.x, inside.z, 1)).toBeCloseTo(2.88, 5);
    expect(liveBlocked(inside, 1)).toBe(false);
    expect(liveBlocked(inside, 2)).toBe(false);
    expect(liveBlocked(outside, 1)).toBe(true);
    expect(liveBlocked(outside, 2)).toBe(true);
  });

  it("refuses a floor above the third story, a floor with nothing under it, and a stair that misses the next floor", () => {
    let model = createHousehold("lot", "lot");
    expect(tryAddFloor(model, floor(3)).ok).toBe(false);
    model = must(tryAddFloor(model, floor(0)));
    expect(tryAddFloor(model, floor(2)).ok).toBe(false);
    const missed = tryAddStair(model, stair("gap", 2.6, 0, canonicalFloorY(1) - canonicalFloorY(0)));
    expect(missed.ok).toBe(false);
    if (!missed.ok) expect(missed.issues.some((issue) => issue.code === "stair-floor")).toBe(true);
  });

  it("lets a stair be removed only after it is not holding the floors together", () => {
    const model = stacked();
    const held = tryRemoveFloor(model, "floor-1");
    expect(held.ok).toBe(false);
    const kept = must(tryRemoveFloor({ ...model, stairs: [] }, "floor-2"));
    expect(kept.floors?.some((span) => span.id === "floor-2")).toBe(false);
  });

  it("runs the treads from the lower finished floor up to the slab", () => {
    const model = stacked();
    publishModel(model);
    const flight = model.stairs[0];
    if (!flight) throw new Error("stair");
    const at = (along: number) => localToCity(model.cityAnchor, { x: flight.position.x - flight.run / 2 + along * flight.run, z: flight.position.z });
    const low = at(0.05);
    const high = at(0.95);
    expect(stairVisual(low.x, low.z, 0)).toBeCloseTo(canonicalFloorY(0) + (canonicalFloorY(1) - canonicalFloorY(0)) / flight.steps, 5);
    expect(stairVisual(high.x, high.z, 0)).toBeCloseTo(canonicalFloorY(1), 5);
  });

  it("walks from the ground floor to the third story by the stairs between them", () => {
    const model = stacked();
    const world = createWorld(3);
    world.building = model;
    world.buildRevision += 1;
    const spot = localToCity(model.cityAnchor, { x: 2, z: 1 });
    world.objects.push({
      id: "third-bench",
      kind: "bench",
      chunkId: "stacked-house",
      label: "Bench",
      fixture: "bench",
      x: spot.x,
      z: spot.z,
      yaw: 0,
      useX: spot.x,
      useZ: spot.z,
      block: null,
      servings: null,
      occupantId: null,
      story: 2,
    });
    const walker = world.agents.find((agent) => agent.id === "mira");
    if (!walker) throw new Error("mira");
    const start = localToCity(model.cityAnchor, { x: 2.6, z: 1.2 });
    walker.x = start.x;
    walker.z = start.z;
    walker.story = 0;
    walker.action = null;
    walker.queue = [];
    const sent = queueUse(world, walker, "third-bench", "sit");
    if (!sent.ok) throw new Error(sent.reason);
    const action = walker.action as { type: string; waypoints?: { story?: number }[] } | null;
    if (action?.type !== "go" || !action.waypoints) throw new Error(action?.type ?? "no walk");
    const stories = new Set(action.waypoints.map((point) => point.story ?? 0));
    expect(stories.has(0)).toBe(true);
    expect(stories.has(1)).toBe(true);
    expect(stories.has(2)).toBe(true);
  });

  it("walks through the door and both flights onto the third story", () => {
    let model = stacked();
    const edge = (id: string, x1: number, z1: number, x2: number, z2: number, story: number): WallSegment => ({
      id, a: { x: x1, z: z1 }, b: { x: x2, z: z2 }, thickness: 0.22, height: 2.4, story,
    });
    for (const story of [0, 1, 2]) {
      model = must(tryAddWall(model, edge(`s-${story}`, 0, 0, 10, 0, story)));
      model = must(tryAddWall(model, edge(`n-${story}`, 0, 6, 10, 6, story)));
      model = must(tryAddWall(model, edge(`w-${story}`, 0, 0, 0, 6, story)));
      model = must(tryAddWall(model, edge(`e-${story}`, 10, 0, 10, 6, story)));
    }
    model = must(tryAddOpening(model, { id: "door", wallId: "s-0", kind: "door", along: 4.2, width: 0.9, height: 2.05, sill: 0 }));
    const world = createWorld(3);
    world.building = model;
    world.buildRevision += 1;
    const spot = localToCity(model.cityAnchor, { x: 5, z: 4.5 });
    world.objects.push({
      id: "third-bench",
      kind: "bench",
      chunkId: "stacked-house",
      label: "Bench",
      fixture: "bench",
      x: spot.x,
      z: spot.z,
      yaw: 0,
      useX: spot.x,
      useZ: spot.z,
      block: null,
      servings: null,
      occupantId: null,
      story: 2,
    });
    const walker = world.agents.find((agent) => agent.id === "mira");
    if (!walker) throw new Error("mira");
    const start = localToCity(model.cityAnchor, { x: 5, z: -1.2 });
    walker.x = start.x;
    walker.z = start.z;
    walker.story = 0;
    walker.action = null;
    walker.queue = [];
    const sent = queueUse(world, walker, "third-bench", "sit");
    if (!sent.ok) throw new Error(sent.reason);
    let peak = 0;
    for (let i = 0; i < 1600; i += 1) {
      const going = walker.action as Action | null;
      if (!going || going.type !== "go") break;
      progressAction(world, walker, 0.05, 0);
      const still = walker.action as Action | null;
      if (still?.type === "go") peak = Math.max(peak, still.stuck);
    }
    expect(walker.story).toBe(2);
    expect((walker.action as Action | null)?.type).toBe("use");
    expect(peak).toBe(0);
    expect(takeNotices(world)).toEqual([]);
  });
});
