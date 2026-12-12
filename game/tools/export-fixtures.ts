/**
 * Writes saves made by the TypeScript build into game/tests/fixtures/, for the C# port to read and
 * write back byte for byte (game/tests/Fixtures/FixtureTests.cs replays the same steps in C#).
 *
 * Run from the repo root:
 *   node --experimental-strip-types game/tools/export-fixtures.ts
 * (or `npx tsx game/tools/export-fixtures.ts`).
 *
 * It imports the building modules one by one, not src/building/index.ts, so Three.js is not needed.
 * `serializeBuilding` is `JSON.stringify(model)`; it is written out here for the same reason.
 */
import { mkdirSync, writeFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

import { addAshLoft } from '../../src/building/ash-loft.ts';
import { sleepInBed, storeFood } from '../../src/building/interact.ts';
import type { BuildingResult, HouseholdModel } from '../../src/building/model.ts';
import {
  tryAddPath,
  tryAddFence,
  tryAddHedge,
  tryAddTerrain,
  tryClaimAddress,
  trySetFoundation,
  trySetInterior,
  trySetPlant,
} from '../../src/building/revise.ts';
import { deriveRooms } from '../../src/building/rooms.ts';
import { brickHouse, createHousehold, sampleHousehold, stoneNeighbor, timberHouse } from '../../src/building/sample.ts';
import { coverClosedRooms, raiseForStair } from '../../src/building/stories.ts';
import {
  tryAddFurniture,
  tryAddOpening,
  tryAddRoom,
  tryAddStair,
  trySetFloor,
  trySetOpeningStyle,
  trySetRoofColor,
} from '../../src/building/validate.ts';
import {
  advance,
  createEconomy,
  DAY_SIM_SECONDS,
  ellisonHousehold,
  HOUR_SIM_SECONDS,
  keelHousehold,
  trySpend,
  tryMoveHome,
  WEEK_SIM_SECONDS,
} from '../../src/economy/index.ts';
import type { EconomyState } from '../../src/economy/index.ts';

const out = resolve(dirname(fileURLToPath(import.meta.url)), '../tests/fixtures');
mkdirSync(out, { recursive: true });

function write(name: string, value: unknown): void {
  writeFileSync(resolve(out, name), JSON.stringify(value));
}

function must(result: BuildingResult<HouseholdModel>): HouseholdModel {
  if (!result.ok) throw new Error(result.issues.map((item) => item.message).join('; '));
  return result.value;
}

/** Every edit the save format carries: stories, stairs, floors, roofs, yard, ground, addresses. */
export function editedHouse(): HouseholdModel {
  let m = createHousehold('fixture', 'cinder-lane-house');
  m = must(tryAddRoom(m, { id: 'hall', a: { x: 0, z: 0 }, b: { x: 6, z: 5 } }));
  m = must(tryAddRoom(m, { id: 'loft', a: { x: 0, z: 0 }, b: { x: 6, z: 5 }, height: 2.2, story: 1 }));
  m = coverClosedRooms(m);
  m = must(tryAddOpening(m, { id: 'door', wallId: 'hall-south', kind: 'door', along: 1, width: 0.9, height: 2.05, sill: 0 }));
  m = must(trySetOpeningStyle(m, 'door', 'plank'));
  m = must(
    tryAddFurniture(m, { id: 'bed', kind: 'bed', position: { x: 1.2, z: 3.5 }, rotation: 0, footprint: { width: 1.4, depth: 2 } }),
  );
  m = must(
    tryAddFurniture(m, { id: 'pantry', kind: 'food_storage', position: { x: 5.4, z: 0.6 }, rotation: Math.PI / 2, footprint: { width: 0.8, depth: 0.6 } }),
  );
  m = must(tryAddStair(m, { id: 'stair', position: { x: 4, z: 3.5 }, rotation: 0, width: 0.9, run: 2.4, rise: 2.88, steps: 16 }));
  m = raiseForStair(m);
  const ground = deriveRooms(m).find((room) => room.story === 0);
  if (!ground) throw new Error('no ground room');
  m = must(trySetFloor(m, ground.id, 'tile'));
  m = must(trySetInterior(m, 'hall-north', 'limewash'));
  if (m.roofs[0]) m = must(trySetRoofColor(m, m.roofs[0].id, 'slate-dark'));
  const street = () => false;
  m = must(tryAddPath(m, { id: 'walk', a: { x: 1.45, z: -0.5 }, b: { x: 1.45, z: -4 }, width: 1.1 }, street));
  m = must(tryAddFence(m, { id: 'pickets', a: { x: -2, z: -4 }, b: { x: 0.5, z: -4 }, kind: 'picket' }, street));
  m = must(tryAddHedge(m, { id: 'box', a: { x: 3, z: -4 }, b: { x: 6, z: -4 } }, street));
  m = must(trySetPlant(m, 'lawn'));
  m = must(trySetPlant(m, null));
  m = must(tryAddTerrain(m, { id: 'mound', kind: 'rise', x: 10, z: 10, radius: 3, height: 0.5 }));
  m = must(tryClaimAddress(m, { id: 'addr', name: 'Ash Row', x: 20, z: 0 }, () => null));
  m = must(trySetFoundation(m, 0.4));
  m = must(trySetFoundation(m, null));
  m.storage.pantry = { capacity: 10, items: [] };
  m.beds.bed = { occupantId: null, restPerMinute: 3 };
  m = must(storeFood(m, 'pantry', { id: 'loaf', name: 'Oat loaf', portions: 3 }));
  const slept = sleepInBed(m, 'bed', 'resident', 12);
  if (!slept.ok) throw new Error('sleep');
  return slept.value.model;
}

/** A week of the default city with the stall staffed, a few purchases, and a move. */
export function economyWeek(): EconomyState {
  let state = createEconomy({ households: [ellisonHousehold(), keelHousehold()] });
  const place = (id: string) => {
    const found = state.city.places.find((item) => item.id === id);
    if (!found) throw new Error(id);
    return found;
  };
  const desk = place('harbor-desk');
  const press = place('press-room');
  const stall = place('ellison-stall');
  const market = place('kiln-market');
  const working = [
    { characterId: 'mira-ellison', x: desk.x, z: desk.z },
    { characterId: 'jonah-ellison', x: press.x, z: press.z },
    { characterId: 'bram-keel', x: stall.x, z: stall.z },
  ];
  for (let day = 0; day < 7; day += 1) {
    state = advance(state, [], 8 * HOUR_SIM_SECONDS);
    state = advance(state, working, 8 * HOUR_SIM_SECONDS);
    if (day === 2 || day === 5) {
      const bread = trySpend(state, 'mira-ellison', 'buy-bread', { x: market.x, z: market.z });
      if (bread.accepted) state = bread.state;
      const broth = trySpend(state, 'jonah-ellison', 'stall-broth', { x: stall.x, z: stall.z });
      if (broth.accepted) state = broth.state;
    }
    state = advance(state, [], DAY_SIM_SECONDS - 16 * HOUR_SIM_SECONDS);
  }
  const moved = tryMoveHome(state, 'ellison', 'orchard-house');
  if (moved.accepted) state = moved.state;
  state = advance(state, [], WEEK_SIM_SECONDS);
  return state;
}

write('building-sample.json', sampleHousehold());
write('building-stone.json', stoneNeighbor());
write('building-timber.json', timberHouse());
write('building-brick.json', brickHouse());
write('building-ash-loft.json', addAshLoft(sampleHousehold()));
write('building-edited.json', editedHouse());
write('economy-start.json', createEconomy());
write('economy-week.json', economyWeek());
console.log(`fixtures written to ${out}`);
