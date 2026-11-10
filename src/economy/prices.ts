import { HOUR_SIM_SECONDS } from './time.ts';
import type { CareerStep, EconomyState, Marks, SpendAction } from './types.ts';

/** Marks per hour of a career step, rounded down. */
export function hourlyMarks(step: CareerStep): Marks {
  if (step.blockSimSeconds <= 0) return 0;
  return Math.floor((step.marks * HOUR_SIM_SECONDS) / step.blockSimSeconds);
}

/**
 * Mean hourly wage of everyone currently earning, in marks, rounded down.
 * That is each household job, plus the keeper of every stall that is still open.
 * Wage-priced goods follow this. Other shops keep their listed cost.
 */
export function cityHourlyWage(state: EconomyState): Marks {
  let sum = 0;
  let count = 0;
  const add = (step: CareerStep | undefined) => {
    if (!step) return;
    const hourly = hourlyMarks(step);
    if (hourly <= 0) return;
    sum += hourly;
    count += 1;
  };
  for (const household of state.households) {
    for (const job of household.employments) {
      const career = state.careers.find((item) => item.id === job.careerId);
      add(career?.steps[job.stepIndex]);
    }
  }
  for (const stall of state.stalls) {
    if (!stall.open) continue;
    const career = state.careers.find((item) => item.id === stall.careerId);
    add(career?.steps[stall.stepIndex]);
  }
  if (count === 0) return 0;
  return Math.floor(sum / count);
}

/** What a purchase costs right now. Goods with wage hours follow the city wage. */
export function quotedPrice(state: EconomyState, action: SpendAction): Marks {
  if (action.wageHours === undefined) return action.cost;
  const hourly = cityHourlyWage(state);
  const rate = hourly > 0 ? hourly : 1;
  return action.wageHours * rate;
}
