import { test } from 'node:test';
import assert from 'node:assert/strict';
import { advance, createEconomy, WEEK_SIM_SECONDS } from '../../src/economy/index.ts';

test('back rent is paid off once wages come in again', () => {
  let state = createEconomy();
  const ellison = () => state.households.find((household) => household.id === 'ellison')!;
  // A week with nobody at work: the rent falls short.
  state = advance(state, [], WEEK_SIM_SECONDS);
  assert.ok(ellison().arrears > 0);
  const desk = state.city.places.find((place) => place.id === 'harbor-desk')!;
  const press = state.city.places.find((place) => place.id === 'press-room')!;
  state = advance(
    state,
    [
      { characterId: 'mira-ellison', x: desk.x, z: desk.z },
      { characterId: 'jonah-ellison', x: press.x, z: press.z },
    ],
    WEEK_SIM_SECONDS * 3 - 10,
  );
  assert.equal(ellison().arrears, 0);
  assert.ok(ellison().marks >= 0);
});
