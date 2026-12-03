import { describe, expect, it, afterEach } from "vitest";
import { publishModel, setWalkField, stairVisual } from "../src/building/occupy";
import { finishedFloorY, groundWallTop } from "../src/building/stories";
import { sampleHousehold } from "../src/building/sample";
import { STRUCTURES } from "../src/sim/layout";
import {
  FOUNDATION_LIP,
  FOUNDATION_TOP,
  HOUSE_FLOOR,
  frontContact,
  frontFlights,
  onFrontTread,
  type StepBox,
} from "../src/sim/steps";

function overlap(a: StepBox, b: StepBox): number {
  const x = Math.min(a.maxX, b.maxX) - Math.max(a.minX, b.minX);
  const y = Math.min(a.top, b.top) - Math.max(a.bottom, b.bottom);
  const z = Math.min(a.maxZ, b.maxZ) - Math.max(a.minZ, b.minZ);
  if (x <= 1e-4 || y <= 1e-4 || z <= 1e-4) return 0;
  return x * y * z;
}

function foundationBox(id: string): StepBox {
  const structure = STRUCTURES.find((item) => item.id === id);
  if (!structure) throw new Error(id);
  return {
    minX: structure.minX - FOUNDATION_LIP,
    maxX: structure.maxX + FOUNDATION_LIP,
    minZ: structure.minZ - FOUNDATION_LIP,
    maxZ: structure.maxZ + FOUNDATION_LIP,
    bottom: 0,
    top: FOUNDATION_TOP,
  };
}

describe("front steps meet the ground and the floor", () => {
  const flights = frontFlights();

  it("gives every closed house a flight and leaves the pavilion alone", () => {
    expect(flights.map((flight) => flight.id).sort()).toEqual(
      ["ash-house", "birch-house", "cedar-house", "maple-house", "moss-house", "orchard-house", "willow-house"].sort(),
    );
  });

  it("starts on the ground and ends flush with the finished floor", () => {
    for (const flight of flights) {
      expect(flight.ground.bottom).toBe(0);
      expect(flight.ground.top).toBe(FOUNDATION_TOP);
      expect(flight.floor.bottom).toBe(FOUNDATION_TOP);
      expect(flight.floor.top).toBe(HOUSE_FLOOR);
      expect(flight.floor.top).toBe(flight.slab.top);
      expect(overlap(flight.ground, flight.floor)).toBe(0);
      expect(overlap(flight.ground, foundationBox(flight.id))).toBe(0);
      expect(overlap(flight.floor, foundationBox(flight.id))).toBe(0);
      expect(overlap(flight.ground, flight.slab)).toBe(0);
      const meetsFloor = flight.floor.maxZ > flight.slab.minZ && flight.floor.minZ < flight.slab.maxZ;
      expect(meetsFloor).toBe(true);
    }
  });

  it("plants a walker on each Ash tread and on the floor", () => {
    const ash = flights.find((flight) => flight.id === "ash-house");
    if (!ash) throw new Error("ash");
    const x = (ash.ground.minX + ash.ground.maxX) / 2;
    const lowerZ = (ash.ground.minZ + ash.ground.maxZ) / 2;
    const upperZ = (ash.floor.minZ + Math.min(ash.floor.maxZ, ash.ground.maxZ)) / 2;
    const floorZ = (ash.slab.minZ + ash.slab.maxZ) / 2;
    expect(onFrontTread(x, lowerZ)).toBe(true);
    expect(frontContact(x, lowerZ)).toBe(FOUNDATION_TOP);
    expect(frontContact(x, upperZ)).toBe(HOUSE_FLOOR);
    expect(onFrontTread(x, floorZ)).toBe(false);
    expect(frontContact(x, floorZ)).toBe(HOUSE_FLOOR);
    expect(frontContact(x, ash.ground.minZ - 0.2)).toBeUndefined();
  });
});

describe("interior stairs", () => {
  afterEach(() => setWalkField(null));

  it("uses level treads from the lower finished floor to the upper one", () => {
    const model = sampleHousehold();
    publishModel(model);
    const stair = model.stairs[0];
    if (!stair) throw new Error("stair");
    // The flight climbs from the ground finished floor to the slab top above the ground walls.
    const groundTop = groundWallTop(model);
    const fromY = finishedFloorY(0, groundTop);
    const toY = finishedFloorY(1, groundTop);
    const FLIGHT_TREADS = Math.max(1, stair.steps);
    const tops = new Set<number>([fromY, toY]);
    for (let tread = 1; tread <= FLIGHT_TREADS; tread += 1) {
      tops.add(fromY + (tread / FLIGHT_TREADS) * (toY - fromY));
    }
    const run = stair.run;
    let lowest = Infinity;
    let highest = -Infinity;
    for (let step = 0; step <= 32; step += 1) {
      const x = stair.position.x - run / 2 - 0.15 + (step / 32) * (run + 0.3);
      const height = stairVisual(x, stair.position.z, 0);
      expect(height).toBeTypeOf("number");
      if (height === undefined) continue;
      expect([...tops].some((top) => Math.abs(top - height) < 1e-6)).toBe(true);
      lowest = Math.min(lowest, height);
      highest = Math.max(highest, height);
    }
    expect(lowest).toBeCloseTo(fromY, 6);
    expect(highest).toBeCloseTo(toY, 6);

    const first = stair.position.x - run / 2 + run / FLIGHT_TREADS / 2;
    const last = stair.position.x + run / 2 - run / FLIGHT_TREADS / 2;
    expect(stairVisual(first, stair.position.z, 0)).toBeCloseTo(fromY + (toY - fromY) / FLIGHT_TREADS, 6);
    expect(stairVisual(last, stair.position.z, 0)).toBeCloseTo(toY, 6);
  });
});
