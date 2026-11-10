import { HOUR_SIM_SECONDS } from './time.ts';
import type { EconomyState, Marks, SpendAction } from './types.ts';

/**
 * Mean hourly wage of everyone who currently holds a job, in marks, rounded down.
 * The harbor stall prices from this. Other shops keep their listed cost.
 */
export function cityHourlyWage(state: EconomyState): Marks {
  let sum = 0;
  let count = 0;
  for (const household of state.households) {
    for (const job of household.employments) {
      const career = state.careers.find((item) => item.id === job.careerId);
      const step = career?.steps[job.stepIndex];
      if (!step || step.blockSimSeconds <= 0) continue;
      sum += Math.floor((step.marks * HOUR_SIM_SECONDS) / step.blockSimSeconds);
      count += 1;
    }
  }
  if (count === 0) return 0;
  return Math.floor(sum / count);
}

/** What a purchase costs right now. Harbor-stall goods follow the city wage. */
export function quotedPrice(state: EconomyState, action: SpendAction): Marks {
  if (action.wageHours === undefined) return action.cost;
  const hourly = cityHourlyWage(state);
  const rate = hourly > 0 ? hourly : 1;
  return action.wageHours * rate;
}
