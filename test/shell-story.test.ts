import { afterEach, describe, expect, it } from "vitest";

import { applyEdit } from "../src/building/play.ts";
import { plateTopAt, publishModel, setWalkField } from "../src/building/occupy.ts";
import { localToCity } from "../src/building/geom.ts";
import { BuildingSession } from "../src/building/session.ts";
import { createHousehold } from "../src/building/sample.ts";
import {
  canonicalFloorY,
  EXTERIOR_GROUND,
  FINISHED_FLOOR,
  groundWallTop,
  UPPER_SLAB_TOP,
} from "../src/building/stories.ts";
import {
  tryAddFloor,
  tryAddOpening,
  tryAddRoof,
  tryAddWall,
  trySetStoryRoofColor,
  trySetStoryRoofCovering,
  trySetStoryRoofForm,
  trySetWallRunHeight,
  wallRun,
} from "../src/building/validate.ts";
import type { FloorSpan, HouseholdModel, RoofSpan, WallSegment } from "../src/building/model.ts";

function must<T>(result: { ok: true; value: T } | { ok: false; issues: { message: string }[] }): T {
  if (!result.ok) throw new Error(result.issues.map((issue) => issue.message).join("; "));
  return result.value;
}

function wall(id: string, x1: number, z1: number, x2: number, z2: number, story = 0, height = 2.4): WallSegment {
  return { id, a: { x: x1, z: z1 }, b: { x: x2, z: z2 }, thickness: 0.22, height, story };
}

function roof(id: string, story: number, covering: RoofSpan["covering"], form: RoofSpan["form"]): RoofSpan {
  return {
    id,
    a: { x: 0, z: 0 },
    b: { x: 6, z: 0 },
    depth: 4,
    rise: 1.2,
    eave: 2.4 + story * 2.6,
    covering,
    form,
    story,
  };
}

describe("wall height and the roof on the story being viewed", () => {
  afterEach(() => setWalkField(null));

  it("raises a straight run at once and leaves the corner, the other story, and the floors", () => {
    let model = createHousehold("run", "run");
    model = must(tryAddWall(model, wall("south-a", 0, 0, 3, 0)));
    model = must(tryAddWall(model, wall("south-b", 3, 0, 6, 0)));
    model = must(tryAddWall(model, wall("east", 6, 0, 6, 4)));
    model = must(tryAddWall(model, wall("fence", 0, 0, -2, 0, 0, 1.05)));
    model = must(tryAddWall(model, wall("up", 0, 0, 3, 0, 1)));
    const floor: FloorSpan = { id: "ground", a: { x: 0, z: 0 }, b: { x: 6, z: 4 }, story: 0, finish: "oak", paid: 8 };
    model = must(tryAddFloor(model, floor));
    model = must(tryAddFloor(model, { ...floor, id: "slab", story: 1 }));
    expect(wallRun(model, "south-a").sort()).toEqual(["south-a", "south-b"]);

    const session = new BuildingSession("lane", model);
    const purse = {
      marks: 40,
      charge(amount: number) {
        if (this.marks < amount) return false;
        this.marks -= amount;
        return true;
      },
      refund(amount: number) {
        this.marks += amount;
      },
    };
    const applied = applyEdit(session, trySetWallRunHeight(model, "south-a", 3.6), purse);
    expect(applied.ok).toBe(true);
    expect(purse.marks).toBe(40);
    const raised = session.model;
    expect(raised.walls.find((item) => item.id === "south-a")?.height).toBe(3.6);
    expect(raised.walls.find((item) => item.id === "south-b")?.height).toBe(3.6);
    expect(raised.walls.find((item) => item.id === "east")?.height).toBe(2.4);
    expect(raised.walls.find((item) => item.id === "fence")?.height).toBe(1.05);
    expect(raised.walls.find((item) => item.id === "up")?.height).toBe(2.4);
    expect(model.walls.find((item) => item.id === "south-a")?.height).toBe(2.4);

    expect(EXTERIOR_GROUND).toBe(0);
    expect(FINISHED_FLOOR).toBe(0.34);
    expect(UPPER_SLAB_TOP).toBeCloseTo(2.88, 5);
    expect(canonicalFloorY(0)).toBe(0.34);
    expect(canonicalFloorY(1)).toBeCloseTo(2.88, 5);
    expect(groundWallTop(raised)).toBe(2.4);
    publishModel(raised);
    const inside = localToCity(raised.cityAnchor, { x: 2, z: 2 });
    expect(plateTopAt(inside.x, inside.z, 0)).toBeCloseTo(0.34, 5);
    expect(plateTopAt(inside.x, inside.z, 1)).toBeCloseTo(2.88, 5);

    const door = must(tryAddOpening(raised, { id: "front", wallId: "south-a", kind: "door", along: 0.4, width: 0.9, height: 2.05, sill: 0 }));
    const low = trySetWallRunHeight(door, "south-a", 1.1);
    expect(low.ok).toBe(false);
    expect(door.walls.find((item) => item.id === "south-a")?.height).toBe(3.6);
  });

  it("changes material or shape only on the story being viewed", () => {
    let model: HouseholdModel = createHousehold("roofs", "roofs");
    model = must(tryAddRoof(model, roof("ground", 0, "shingle", "gable")));
    model = must(tryAddRoof(model, roof("bay", 0, "shingle", "gable")));
    model = must(tryAddRoof(model, { ...roof("upper", 1, "slate", "shed"), a: { x: 0, z: 8 }, b: { x: 6, z: 8 } }));

    const tiled = must(trySetStoryRoofCovering(model, 0, "tile"));
    expect(tiled.roofs.find((item) => item.id === "ground")?.covering).toBe("tile");
    expect(tiled.roofs.find((item) => item.id === "bay")?.covering).toBe("tile");
    expect(tiled.roofs.find((item) => item.id === "upper")?.covering).toBe("slate");

    const dark = must(trySetStoryRoofColor(tiled, 1, "slate-dark"));
    expect(dark.roofs.find((item) => item.id === "upper")?.color).toBe("slate-dark");
    expect(dark.roofs.find((item) => item.id === "upper")?.covering).toBe("slate");
    expect(dark.roofs.find((item) => item.id === "ground")?.covering).toBe("tile");
    expect(dark.roofs.find((item) => item.id === "ground")?.color).toBe("tile");

    const flat = must(trySetStoryRoofForm(dark, 1, "flat"));
    expect(flat.roofs.find((item) => item.id === "upper")?.form).toBe("flat");
    expect(flat.roofs.find((item) => item.id === "ground")?.form).toBe("gable");
    expect(flat.roofs.find((item) => item.id === "bay")?.form).toBe("gable");
    expect(canonicalFloorY(1)).toBeCloseTo(2.88, 5);
    expect(trySetStoryRoofForm(flat, 2, "hip").ok).toBe(false);
  });
});
