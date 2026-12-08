import { centroid } from './geom.ts';
import { storeFood } from './interact.ts';
import { cloneModel, type Exterior, type HouseholdModel, type Opening, type WallSegment } from './model.ts';
import { deriveRooms } from './rooms.ts';
import { tryAddFurniture, tryAddOpening, tryAddRoof, tryAddStair, tryAddWall } from './validate.ts';

/**
 * The Ellison house on Cinder Lane, at the residence already on the city plane
 * (origin, within the 16 m place radius). Walls include a diagonal sunroom.
 * A fenced side yard sits west of the cottage, with a gate, and does not start another scene.
 */
const HEIGHT = 2.4;
const STORY = 4.15;
const THICK = 0.22;

function wall(
  id: string,
  x1: number,
  z1: number,
  x2: number,
  z2: number,
  height = HEIGHT,
  thickness = THICK,
  exterior: Exterior = 'clapboard',
): WallSegment {
  return { id, a: { x: x1, z: z1 }, b: { x: x2, z: z2 }, thickness, height, exterior };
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
    floors: [],
    roofs: [],
    floorFinishes: {},
    storage: {},
    beds: {},
  };
}

export function sampleHousehold(): HouseholdModel {
  let model = createHousehold('ellison-house', 'cinder-lane-house');
  const walls = [
    wall('south', -4, -3, 4, -3, STORY),
    wall('north', -4, 3, 4, 3, STORY),
    wall('west', -4, -3, -4, 3, STORY),
    wall('east-south', 4, -3, 4, -1, STORY),
    wall('east-mid', 4, -1, 4, 1, STORY),
    wall('east-north', 4, 1, 4, 3, STORY),
    wall('bay-a', 4, -1, 6, 0),
    wall('bay-b', 6, 0, 4, 1),
    wall('partition', -4, 0, 4, 0),
    wall('yard-fence', -7.5, -2.4, -5.7, -2.4, 1.05, 0.1),
    wall('yard-south', -4.9, -2.4, -4.35, -2.4, 1.05, 0.1),
    wall('yard-east', -4.35, -2.4, -4.35, 3.55, 1.05, 0.1),
    wall('yard-north', -7.5, 3.55, -4.35, 3.55, 1.05, 0.1),
    wall('yard-west', -7.5, -2.4, -7.5, 3.55, 1.05, 0.1),
  ];
  for (const item of walls) model = must(tryAddWall(model, item), item.id);

  const openings: Opening[] = [
    { id: 'front-door', wallId: 'south', kind: 'door', along: 3.5, width: 1, height: 2.05, sill: 0 },
    { id: 'front-window', wallId: 'south', kind: 'window', along: 0.5, width: 1.2, height: 1, sill: 1 },
    { id: 'north-window', wallId: 'north', kind: 'window', along: 1, width: 1.5, height: 1, sill: 1 },
    { id: 'upstairs-window', wallId: 'north', kind: 'window', along: 3.4, width: 1.4, height: 1.15, sill: 2.62 },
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
      rise: 2.2,
      steps: 10,
    }),
    'stair',
  );
  model = must(
    tryAddRoof(model, {
      id: 'main',
      a: { x: -4.75, z: 0 },
      b: { x: 4.75, z: 0 },
      depth: 7.7,
      rise: 1.35,
      eave: 4.15,
      covering: 'shingle',
    }),
    'main-roof',
  );
  model = must(
    tryAddRoof(model, {
      id: 'bay',
      a: { x: 4.7, z: -1.25 },
      b: { x: 4.7, z: 1.25 },
      depth: 3.7,
      rise: 0.85,
      eave: 2.4,
      covering: 'shingle',
    }),
    'bay-roof',
  );
  for (const room of deriveRooms(model)) {
    const center = centroid(room.polygon);
    model.floorFinishes[room.id] = center.x > 4.1 ? 'tile' : center.z > 0.2 ? 'oak' : 'painted';
  }
  return model;
}

/**
 * A smaller stone house further east on the same street.
 * Steeper slate roof and a chimney, so it does not repeat the clapboard cottage.
 */
export function stoneNeighbor(): HouseholdModel {
  let model = createHousehold('masonry-house', 'cinder-lane-masonry');
  model.cityAnchor = { x: 12.5, z: -1.2, yaw: 0 };
  const walls = [
    wall('n-south', 0, 0, 5.5, 0, 2.7, 0.26, 'stone'),
    wall('n-north', 0, 4.2, 5.5, 4.2, 2.7, 0.26, 'stone'),
    wall('n-west', 0, 0, 0, 4.2, 2.7, 0.26, 'stone'),
    wall('n-east', 5.5, 0, 5.5, 4.2, 2.7, 0.26, 'stone'),
  ];
  for (const item of walls) model = must(tryAddWall(model, item), item.id);
  const openings: Opening[] = [
    { id: 'n-door', wallId: 'n-south', kind: 'door', along: 2.15, width: 0.9, height: 2.05, sill: 0 },
    { id: 'n-window-street', wallId: 'n-south', kind: 'window', along: 0.35, width: 0.85, height: 1.15, sill: 1.05 },
    { id: 'n-window-west', wallId: 'n-west', kind: 'window', along: 1.5, width: 0.9, height: 1.2, sill: 1.1 },
    { id: 'n-window-east', wallId: 'n-east', kind: 'window', along: 1.7, width: 1.15, height: 1.05, sill: 1.15 },
  ];
  for (const opening of openings) model = must(tryAddOpening(model, opening), opening.id);
  model = must(
    tryAddRoof(model, {
      id: 'n-main',
      a: { x: 2.75, z: -0.6 },
      b: { x: 2.75, z: 4.8 },
      depth: 7.2,
      rise: 2.05,
      eave: 2.7,
      covering: 'slate',
      chimney: true,
    }),
    'neighbor-roof',
  );
  return model;
}

/**
 * A narrow half-timber house west of the cottage. Beams over plaster, a steep gable.
 * It stands on the same street. It is not a copy of the clapboard or the ashlar.
 */
export function timberHouse(): HouseholdModel {
  let model = createHousehold('timber-house', 'cinder-lane-timber');
  model.cityAnchor = { x: -16, z: 0.8, yaw: 0.18 };
  const walls = [
    wall('t-south', 0, 0, 6, 0, 3.05, 0.2, 'timber'),
    wall('t-north', 0, 4.2, 6, 4.2, 3.05, 0.2, 'timber'),
    wall('t-west', 0, 0, 0, 4.2, 3.05, 0.2, 'timber'),
    wall('t-east', 6, 0, 6, 4.2, 3.05, 0.2, 'timber'),
  ];
  for (const item of walls) model = must(tryAddWall(model, item), item.id);
  const openings: Opening[] = [
    { id: 't-door', wallId: 't-south', kind: 'door', along: 2.3, width: 0.9, height: 2.05, sill: 0, style: 'plank' },
    { id: 't-window', wallId: 't-south', kind: 'window', along: 0.4, width: 0.9, height: 1.15, sill: 1.05, style: 'casement' },
    { id: 't-window-north', wallId: 't-north', kind: 'window', along: 2.1, width: 1.1, height: 1.05, sill: 1.15 },
  ];
  for (const opening of openings) model = must(tryAddOpening(model, opening), opening.id);
  model = must(
    tryAddRoof(model, {
      id: 't-main',
      a: { x: 0.2, z: 2.1 },
      b: { x: 5.8, z: 2.1 },
      depth: 5.0,
      rise: 1.9,
      eave: 3.05,
      covering: 'shingle',
    }),
    'timber-roof',
  );
  return model;
}

/**
 * A low brick row east of the stone house, with a shed roof instead of a gable.
 */
export function brickHouse(): HouseholdModel {
  let model = createHousehold('brick-row', 'cinder-lane-brick');
  model.cityAnchor = { x: 23, z: -0.4, yaw: -0.06 };
  const walls = [
    wall('b-south', 0, 0, 7.5, 0, 2.7, 0.24, 'brick'),
    wall('b-north', 0, 4.4, 7.5, 4.4, 2.7, 0.24, 'brick'),
    wall('b-west', 0, 0, 0, 4.4, 2.7, 0.24, 'brick'),
    wall('b-east', 7.5, 0, 7.5, 4.4, 2.7, 0.24, 'brick'),
  ];
  for (const item of walls) model = must(tryAddWall(model, item), item.id);
  const openings: Opening[] = [
    { id: 'b-door', wallId: 'b-south', kind: 'door', along: 3.1, width: 0.95, height: 2.05, sill: 0 },
    { id: 'b-window-west', wallId: 'b-south', kind: 'window', along: 0.45, width: 1.2, height: 1.1, sill: 1.0 },
    { id: 'b-window-east', wallId: 'b-south', kind: 'window', along: 5.2, width: 1.2, height: 1.1, sill: 1.0, style: 'casement' },
  ];
  for (const opening of openings) model = must(tryAddOpening(model, opening), opening.id);
  model = must(
    tryAddRoof(model, {
      id: 'b-main',
      a: { x: 0.2, z: 2.2 },
      b: { x: 7.3, z: 2.2 },
      depth: 5.2,
      rise: 0.9,
      eave: 2.7,
      covering: 'slate',
      form: 'shed',
    }),
    'brick-roof',
  );
  return model;
}

export function emptySave(model: HouseholdModel): string {
  return JSON.stringify(cloneModel(model));
}
