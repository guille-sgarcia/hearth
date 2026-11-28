import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import { dayPeople, formatDay, runDay, type DayLeg } from '../src/day.ts';
import { HOUR_SIM_SECONDS } from '../src/types.ts';

function clock(second: number): number {
  return second / HOUR_SIM_SECONDS;
}

function ids(legs: readonly DayLeg[]): string[] {
  return legs.map((leg) => leg.actionId);
}

describe('a full day on the lane', () => {
  const people = dayPeople();
  const diaries = new Map(people.map((person) => [person.id, runDay(person)]));

  for (const person of people) {
    it(`${person.name} keeps to rooms and streets`, () => {
      const legs = diaries.get(person.id);
      assert.ok(legs);
      assert.equal(
        legs.some((leg) => leg.crossesWall),
        false,
        formatDay(person, legs),
      );
      for (const leg of legs) {
        if (leg.actionId === 'sleep') assert.equal(leg.roomId, 'ash-bedroom');
        if (leg.actionId === 'cook') assert.equal(leg.roomId, 'ash-kitchen');
        if (leg.actionId === 'work-shift') assert.equal(leg.roomId, 'work-room');
        if (leg.actionId === 'market-lunch' || leg.actionId === 'market-supper') {
          assert.equal(leg.roomId, 'market-room');
        }
        if (leg.actionId === 'visit-birch') assert.equal(leg.roomId, 'birch-parlor');
      }
    });
  }

  it('gives each person a different route through the day', () => {
    const mira = diaries.get('mira');
    const jonah = diaries.get('jonah');
    const ada = diaries.get('ada');
    const bo = diaries.get('bo');
    assert.ok(mira && jonah && ada && bo);

    assert.deepEqual(ids(mira), ['sleep', 'cook', 'work-shift', 'market-lunch', 'work-shift', 'sleep']);
    assert.deepEqual(ids(jonah), ['sleep', 'cook', 'visit-birch', 'market-lunch', 'visit-birch', 'sleep']);
    assert.deepEqual(ids(ada), ['sleep', 'cook', 'work-shift', 'market-supper', 'sleep']);
    assert.deepEqual(ids(bo), ['sleep', 'cook', 'visit-birch', 'market-lunch', 'visit-birch', 'sleep']);

    const cook = (legs: DayLeg[]) => legs.find((leg) => leg.actionId === 'cook');
    for (const legs of [mira, jonah, ada, bo]) {
      const meal = cook(legs);
      assert.ok(meal);
      assert.equal(meal.throughDoor, true);
      assert.equal(meal.throughStreet, false);
      assert.ok(clock(meal.atSecond) >= 7 && clock(meal.atSecond) < 9);
    }

    const miraLunch = mira.find((leg) => leg.actionId === 'market-lunch');
    const miraReturn = mira.filter((leg) => leg.actionId === 'work-shift')[1];
    assert.ok(miraLunch && miraReturn);
    assert.equal(miraLunch.throughStreet, true);
    assert.equal(miraLunch.throughDoor, true);
    assert.equal(miraReturn.throughStreet, true);
    assert.ok(clock(miraReturn.atSecond) >= 13 && clock(miraReturn.atSecond) < 17);

    const jonahVisits = jonah.filter((leg) => leg.actionId === 'visit-birch');
    assert.equal(jonahVisits.length, 2);
    assert.equal(jonahVisits[0]?.throughStreet, true);
    assert.equal(jonahVisits[1]?.throughDoor, true);
    assert.ok(clock(jonahVisits[0]?.atSecond ?? 0) >= 10 && clock(jonahVisits[0]?.atSecond ?? 0) < 12);
    assert.ok(clock(jonahVisits[1]?.atSecond ?? 0) >= 15 && clock(jonahVisits[1]?.atSecond ?? 0) < 17);

    const adaSupper = ada.find((leg) => leg.actionId === 'market-supper');
    const adaSleep = ada.filter((leg) => leg.actionId === 'sleep')[1];
    assert.ok(adaSupper && adaSleep);
    assert.equal(adaSupper.throughStreet, true);
    assert.equal(adaSleep.throughStreet, true);
    assert.equal(adaSleep.throughDoor, true);
    assert.ok(clock(adaSleep.atSecond) >= 22);

    const boVisits = bo.filter((leg) => leg.actionId === 'visit-birch');
    const boLunch = bo.find((leg) => leg.actionId === 'market-lunch');
    assert.equal(boVisits.length, 2);
    assert.ok(boLunch);
    assert.ok((boVisits[0]?.atSecond ?? 0) < boLunch.atSecond);
    assert.ok(boLunch.atSecond < (boVisits[1]?.atSecond ?? 0));
    assert.equal(boVisits[0]?.throughStreet, true);
    assert.equal(boLunch.throughStreet, true);
    assert.equal(boVisits[1]?.throughDoor, true);
  });
});
