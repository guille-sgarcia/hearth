import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import { advanceMind, createMind } from '../src/advance.ts';
import { compileCity } from '../src/city.ts';
import { decide } from '../src/decide.ts';
import { MindInputError } from '../src/errors.ts';
import { LANE_MORNING, LANE_WALLS, laneActions, laneCity, laneResidents } from '../src/lane.ts';
import { findRoomRoute } from '../src/pathing.ts';
import { roomsAt, segmentHitsWall } from '../src/rooms.ts';
import type { MindState, NeedValues, Route } from '../src/types.ts';

const QUIET: NeedValues = {
  appetite: 0,
  stamina: 0,
  relief: 0,
  freshness: 0,
  company: 0,
  spark: 0,
  comfort: 0,
  purpose: 0,
};

function near(point: { x: number; z: number } | undefined, x: number, z: number, slack = 1e-6): boolean {
  if (!point) return false;
  return Math.abs(point.x - x) < slack && Math.abs(point.z - z) < slack;
}

function hitsAnyWall(route: Route): boolean {
  return route.segments.some((segment) => LANE_WALLS.some((wall) => segmentHitsWall(segment.from, segment.to, wall)));
}

function arrive(
  person: ReturnType<typeof laneResidents>[number],
): { state: MindState; route: Route } {
  let state = createMind({
    personId: person.id,
    homePlaceId: person.homePlaceId,
    x: person.x,
    z: person.z,
    needs: person.needs,
  });
  const ctx = {
    city: laneCity(),
    actions: laneActions(),
    schedule: person.schedule,
    decayPerSecond: QUIET,
  };
  let route: Route | null = null;
  for (let step = 0; step < 180; step += 1) {
    const result = advanceMind(state, LANE_MORNING + step, 1, ctx);
    const choice = result.events.find((event) => event.type === 'choose');
    if (choice?.decision?.route && choice.decision.route.meters > 0) route = choice.decision.route;
    state = result.state;
    if (result.events.some((event) => event.type === 'arrive')) {
      if (!route) throw new Error(`${person.id} arrived without a route`);
      return { state, route };
    }
  }
  throw new Error(`${person.id} did not reach a spot`);
}

describe('room routes', () => {
  it('rejects a door that is not on a room wall', () => {
    const city = laneCity();
    const doors = city.interiors?.doors.map((door) => ({ ...door })) ?? [];
    const front = doors.find((door) => door.id === 'ash-front');
    assert.ok(front);
    front.z = 6;
    city.interiors = { ...city.interiors!, doors };
    assert.throws(() => compileCity(city), MindInputError);
  });

  it('walks through the bedroom door instead of the partition', () => {
    const city = compileCity(laneCity());
    const route = findRoomRoute(city, { x: 6, z: 1 }, 'ash-bed');
    assert.ok(route);
    assert.equal(route.spotId, 'ash-bed');
    assert.ok(route.points.some((point) => near(point, 5, 4)));
    assert.ok(route.points.some((point) => near(point, 2.5, 9)));
    assert.equal(hitsAnyWall(route), false);
    const straight = { from: { x: 6, z: 6 }, to: { x: 1.5, z: 12 } };
    assert.equal(
      LANE_WALLS.some((wall) => segmentHitsWall(straight.from, straight.to, wall)),
      true,
    );
  });

  it('keeps the kitchen and the parlor on their own floors', () => {
    const city = compileCity(laneCity());
    assert.deepEqual(roomsAt(city, { x: 8, z: 12 }), ['ash-kitchen']);
    assert.deepEqual(roomsAt(city, { x: 1.5, z: 12 }), ['ash-bedroom']);
    assert.deepEqual(roomsAt(city, { x: 27, z: 12 }), ['birch-parlor']);
    const kitchen = findRoomRoute(city, { x: 3, z: 1.4 }, 'ash-pantry');
    const parlor = findRoomRoute(city, { x: 12, z: 1 }, 'birch-seat');
    assert.ok(kitchen && parlor);
    assert.ok(kitchen.points.some((point) => near(point, 7.5, 9)));
    assert.ok(parlor.points.some((point) => near(point, 29, 4)));
    assert.ok(parlor.points.some((point) => near(point, 29, 9)));
    assert.equal(hitsAnyWall(kitchen), false);
    assert.equal(hitsAnyWall(parlor), false);
  });
});

describe('visible lane life', () => {
  it('sends each person through rooms to sleep, eat, work, or a visit', () => {
    const people = laneResidents();
    const mira = arrive(people[0]!);
    const jonah = arrive(people[1]!);
    const ada = arrive(people[2]!);
    const bo = arrive(people[3]!);

    assert.equal(mira.state.actionId, 'sleep');
    assert.equal(mira.state.phase, 'perform');
    assert.ok(Math.hypot(mira.state.x - 1.5, mira.state.z - 12) < 0.05);
    assert.ok(mira.state.z > 11);

    assert.equal(jonah.state.actionId, 'cook');
    assert.ok(Math.hypot(jonah.state.x - 8, jonah.state.z - 12) < 0.05);
    assert.ok(jonah.route.points.some((point) => near(point, 7.5, 9)));

    assert.equal(ada.state.actionId, 'work-shift');
    assert.ok(Math.hypot(ada.state.x - 4, ada.state.z - -9) < 0.05);
    assert.ok(ada.route.points.some((point) => near(point, 4, -6)));

    assert.equal(bo.state.actionId, 'visit-birch');
    assert.ok(Math.hypot(bo.state.x - 27, bo.state.z - 12) < 0.05);
    assert.ok(bo.route.points.some((point) => point.x >= 24 && point.z >= 4 && point.z <= 9));
    assert.equal(hitsAnyWall(bo.route), false);

    const choice = decide(createMind({ personId: 'ada', homePlaceId: 'house-ash', x: 4, z: -0.5 }), {
      simSecond: LANE_MORNING,
      city: laneCity(),
      actions: laneActions(),
      schedule: people[2]!.schedule,
    });
    assert.equal(choice.actionId, 'work-shift');
    assert.equal(choice.route.spotId, 'work-desk');
  });
});
