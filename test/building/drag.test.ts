import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import { tryAddFurniture, tryAddRoom, tryCopyRoom, deriveRooms, type HouseholdModel } from '../../src/building/index.ts';
import { latestThrottle, type ThrottleClock } from '../../src/building/throttle.ts';

function fakeClock() {
  let time = 0;
  const timers: { at: number; run: () => void; id: number }[] = [];
  let next = 1;
  const clock: ThrottleClock = {
    now: () => time,
    setTimeout(callback, ms) {
      const id = next++;
      timers.push({ at: time + ms, run: callback, id });
      return id;
    },
    clearTimeout(handle) {
      const at = timers.findIndex((timer) => timer.id === handle);
      if (at >= 0) timers.splice(at, 1);
    },
  };
  const advance = (ms: number) => {
    time += ms;
    for (;;) {
      timers.sort((a, b) => a.at - b.at);
      const due = timers[0];
      if (!due || due.at > time) break;
      timers.shift();
      due.run();
    }
  };
  return { clock, advance };
}

describe('drag throttle', () => {
  it('runs the first move at once, then at most every 100 ms on the newest point', () => {
    const { clock, advance } = fakeClock();
    const ran: number[] = [];
    const moves = latestThrottle<number>((value) => ran.push(value), 100, clock);
    moves.push(1);
    assert.deepEqual(ran, [1]);
    for (let i = 2; i <= 10; i += 1) {
      advance(10);
      moves.push(i);
    }
    // 90 ms in: nothing more has run yet, and the newest point is waiting.
    assert.deepEqual(ran, [1]);
    advance(10);
    assert.deepEqual(ran, [1, 10]);
    advance(500);
    assert.deepEqual(ran, [1, 10]);
  });

  it('hands the last point to the release, so the drop lands where the pointer is', () => {
    const { clock, advance } = fakeClock();
    const ran: number[] = [];
    const moves = latestThrottle<number>((value) => ran.push(value), 100, clock);
    moves.push(1);
    advance(20);
    moves.push(2);
    assert.equal(moves.take(), 2);
    advance(200);
    assert.deepEqual(ran, [1]);
    moves.cancel();
    moves.push(3);
    assert.deepEqual(ran, [1, 3]);
  });
});

describe('copy room', () => {
  it('copies the furniture standing in the room, with the rooms worked out once', () => {
    let model: HouseholdModel = {
      schema: 1,
      id: 'test',
      residencePlaceId: 'cinder-lane-house',
      cityAnchor: { x: 0, z: 0, yaw: 0 },
      walls: [],
      openings: [],
      furniture: [],
      stairs: [],
      roofs: [],
      floorFinishes: {},
      storage: {},
      beds: {},
    };
    const room = tryAddRoom(model, { id: 'room-1', a: { x: 0, z: 0 }, b: { x: 6, z: 6 } });
    assert.equal(room.ok, true);
    if (!room.ok) return;
    model = room.value;
    for (let i = 0; i < 4; i += 1) {
      const added = tryAddFurniture(model, {
        id: `seat-${i}`,
        kind: 'seat',
        position: { x: 1 + i * 1.2, z: 3 },
        rotation: 0,
        footprint: { width: 0.6, depth: 0.6 },
      });
      assert.equal(added.ok, true);
      if (added.ok) model = added.value;
    }
    const roomId = deriveRooms(model)[0]?.id;
    assert.ok(roomId);
    const copied = tryCopyRoom(model, roomId);
    assert.equal(copied.ok, true, copied.ok ? '' : copied.issues.map((item) => item.message).join('; '));
    if (!copied.ok) return;
    assert.equal(copied.value.furniture.length, 8);
    assert.equal(deriveRooms(copied.value).length, 2);
  });
});
