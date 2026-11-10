import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import { MindInputError } from '../src/errors.ts';
import { activeWindow } from '../src/schedule.ts';
import { DAY_SIM_SECONDS, HOUR_SIM_SECONDS, type ScheduleBlock } from '../src/types.ts';

const hour = HOUR_SIM_SECONDS;

function block(overrides: Partial<ScheduleBlock> = {}): ScheduleBlock {
  return {
    id: 'sleep',
    placeId: 'house-ash',
    actionTag: 'sleep',
    startSeconds: 23 * hour,
    endSeconds: 7 * hour,
    priority: 1,
    ...overrides,
  };
}

describe('schedules across midnight and weekdays', () => {
  it('is fully present inside a window and absent once the window closes', () => {
    const shift: ScheduleBlock = {
      id: 'shift',
      placeId: 'workshop',
      actionTag: 'work',
      startSeconds: 9 * hour,
      endSeconds: 17 * hour,
      priority: 1,
    };
    assert.equal(activeWindow(10 * hour, shift, undefined)?.presence, 1);
    assert.equal(activeWindow(17 * hour, shift, undefined), null);
  });

  it('ramps during the lead and wraps a night block into the next morning', () => {
    const sleep = block({ leadSeconds: hour });
    const lead = activeWindow(22 * hour + hour / 2, sleep, undefined);
    assert.ok(lead);
    assert.ok(Math.abs(lead.presence - 0.5) < 1e-9);

    const morning = 1 * DAY_SIM_SECONDS + hour;
    const hit = activeWindow(morning, sleep, undefined);
    assert.ok(hit);
    assert.equal(hit.presence, 1);
    assert.equal(hit.start, 23 * hour);

    const kept = activeWindow(morning, sleep, 23 * hour + 30 * 60);
    assert.equal(kept?.presence, 0);
  });

  it('keeps a wrapped block on the weekday it started', () => {
    const sleep = block({ days: [0, 1, 2, 3, 4] });
    const mondayEarly = 1 * DAY_SIM_SECONDS + hour;
    assert.equal(activeWindow(mondayEarly, sleep, undefined)?.presence, 1);

    const sundayStarted = 6 * DAY_SIM_SECONDS + 23 * hour;
    assert.equal(activeWindow(sundayStarted, sleep, undefined), null);

    const mondayNight = 1 * DAY_SIM_SECONDS + 23 * hour;
    assert.equal(activeWindow(mondayNight, sleep, undefined)?.presence, 1);
  });

  it('rejects an empty window', () => {
    assert.throws(() => activeWindow(0, block({ startSeconds: 0, endSeconds: 0 }), undefined), MindInputError);
  });
});
