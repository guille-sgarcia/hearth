import { centroid } from './geom.ts';
import { storeFood } from './interact.ts';
import { cloneModel, type HouseholdModel, type Opening, type WallSegment } from './model.ts';
import { deriveRooms } from './rooms.ts';
import { tryAddFurniture, tryAddOpening, tryAddStair, tryAddWall } from './validate.ts';

/**
 * The Ellison house on Cinder Lane, at the residence already on the city plane
 * (origin, within the 16 m place radius). Walls include a diagonal sunroom.
 * The yard fence is freeform and does not start another scene.
 */
const HEIGHT = 2.4;
const THICK = 0.22;

function wall(id: string, x1: number, z1: number, x2: number, z2: number, height = HEIGHT, thickness = THICK): WallSegment {
  return { id, a: { x: x1, z: z1 }, b: { x: x2, z: z2 }, thickness, height };
}

function must<T>(result: { ok: true; value: T } | { ok: false; issues: { message: string }[] }, step: string): T {
  if (!result.ok) {
    throw new Error(`${step}: ${result.issues.map((item) => item.message).join('; ')}`);
  }
  return result.value;
}

export function createHousehold(id: string, residencePlaceId: string): HouseholdModel {
  return {
    schema: 1,
    id,
    residencePlaceId,
    cityAnchor: { x: 0, z: 0, yaw: 0 },
    walls: [],
    openings: [],
    furniture: [],
    stairs: [],
    floorFinishes: {},
    storage: {},
    beds: {},
  };
}

export function sampleHousehold(): HouseholdModel {
  let model = createHousehold('ellison-house', 'cinder-lane-house');
  const walls = [
    wall('south', -4, -3, 4, -3),
    wall('north', -4, 3, 4, 3),
    wall('west', -4, -3, -4, 3),
    wall('east-south', 4, -3, 4, -1),
    wall('east-mid', 4, -1, 4, 1),
    wall('east-north', 4, 1, 4, 3),
    wall('bay-a', 4, -1, 6, 0),
    wall('bay-b', 6, 0, 4, 1),
    wall('partition', -4, 0, 4, 0),
    wall('yard-fence', -7, -1, -5, 2, 1, 0.16),
  ];
  for (const item of walls) model = must(tryAddWall(model, item), item.id);

  const openings: Opening[] = [
    { id: 'front-door', wallId: 'south', kind: 'door', along: 3.5, width: 1, height: 2.05, sill: 0 },
    { id: 'front-window', wallId: 'south', kind: 'window', along: 0.5, width: 1.2, height: 1, sill: 1 },
    { id: 'north-window', wallId: 'north', kind: 'window', along: 1, width: 1.5, height: 1, sill: 1 },
    { id: 'west-window', wallId: 'west', kind: 'window', along: 3.5, width: 1, height: 1, sill: 1 },
    { id: 'bay-door', wallId: 'east-mid', kind: 'door', along: 0.25, width: 0.7, height: 2.05, sill: 0 },
    { id: 'bay-window-a', wallId: 'bay-a', kind: 'window', along: 0.5, width: 1, height: 1, sill: 1 },
    { id: 'bay-window-b', wallId: 'bay-b', kind: 'window', along: 0.5, width: 1, height: 1, sill: 1 },
    { id: 'hall-door', wallId: 'partition', kind: 'door', along: 3, width: 1, height: 2.05, sill: 0 },
  ];
  for (const opening of openings) model = must(tryAddOpening(model, opening), opening.id);

  model = must(
    tryAddFurniture(model, {
      id: 'bed',
      kind: 'bed',
      position: { x: -1, z: 1.7 },
      rotation: Math.PI,
      footprint: { width: 2, depth: 1.2 },
    }),
    'bed',
  );
  model = must(
    tryAddFurniture(model, {
      id: 'pantry',
      kind: 'food_storage',
      position: { x: -2.5, z: -1.5 },
      rotation: 0,
      footprint: { width: 0.8, depth: 0.6 },
    }),
    'pantry',
  );
  model = must(storeFood(model, 'pantry', { id: 'loaf', name: 'Oat loaf', portions: 4 }), 'loaf');
  model = must(storeFood(model, 'pantry', { id: 'apples', name: 'Orchard apples', portions: 3 }), 'apples');
  model = must(
    tryAddFurniture(model, {
      id: 'kitchen-table',
      kind: 'table',
      position: { x: 1.4, z: -1.7 },
      rotation: 0,
      footprint: { width: 1.1, depth: 0.7 },
    }),
    'table',
  );
  model = must(
    tryAddFurniture(model, {
      id: 'bedroom-seat',
      kind: 'seat',
      position: { x: -2.45, z: 2.35 },
      rotation: 0,
      footprint: { width: 0.48, depth: 0.48 },
    }),
    'seat',
  );
  model = must(
    tryAddStair(model, {
      id: 'hall-stair',
      position: { x: 2.15, z: 1.55 },
      rotation: 0,
      width: 0.9,
      run: 2.2,
      rise: 1.6,
      steps: 8,
    }),
    'stair',
  );
  for (const room of deriveRooms(model)) {
    const center = centroid(room.polygon);
    model.floorFinishes[room.id] = center.x > 4.1 ? 'tile' : center.z > 0.2 ? 'oak' : 'painted';
  }
  return model;
}

export function emptySave(model: HouseholdModel): string {
  return JSON.stringify(cloneModel(model));
}
