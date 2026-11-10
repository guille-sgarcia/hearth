import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import { blankNeeds, decayNeeds, needUrgency } from '../src/needs.ts';
import { HOUR_SIM_SECONDS } from '../src/types.ts';

describe('needs', () => {
  it('decays at the configured rate and clamps at empty', () => {
    const start = blankNeeds(80);
    const faded = decayNeeds(start, 10, {
      appetite: 0.5,
      stamina: 0,
      relief: 0,
      freshness: 0,
      company: 0,
      spark: 0,
      comfort: 0,
      purpose: 0,
    });
    assert.equal(faded.appetite, 75);
    assert.equal(faded.stamina, 80);
    assert.equal(start.appetite, 80);

    const empty = decayNeeds(blankNeeds(3), 10, { relief: 1 });
    assert.equal(empty.relief, 0);
  });

  it('uses the hourly defaults as a per-second rate', () => {
    const afterHour = decayNeeds(blankNeeds(80), HOUR_SIM_SECONDS);
    assert.ok(Math.abs(afterHour.appetite - 75) < 1e-9);
    assert.ok(Math.abs(afterHour.comfort - 78) < 1e-9);
  });

  it('treats an empty need as fully urgent and a full need as quiet', () => {
    assert.equal(needUrgency(0), 1);
    assert.equal(needUrgency(100), 0);
    assert.equal(needUrgency(50), 0.25);
  });
});
