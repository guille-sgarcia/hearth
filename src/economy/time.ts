export const HOUR_SIM_SECONDS = 60 * 60;
export const DAY_SIM_SECONDS = 24 * HOUR_SIM_SECONDS;
export const WEEK_SIM_SECONDS = 7 * DAY_SIM_SECONDS;

/**
 * Sim seconds inside [from, to) that also fall in each day's shift window.
 * The window is half-open and does not wrap past midnight.
 */
export function shiftSecondsInInterval(
  from: number,
  to: number,
  shiftStartSeconds: number,
  shiftEndSeconds: number,
): number {
  if (to <= from) return 0;
  let total = 0;
  const firstDay = Math.floor(from / DAY_SIM_SECONDS);
  const lastDay = Math.floor((to - 1) / DAY_SIM_SECONDS);
  for (let day = firstDay; day <= lastDay; day += 1) {
    const open = day * DAY_SIM_SECONDS + shiftStartSeconds;
    const close = day * DAY_SIM_SECONDS + shiftEndSeconds;
    const lo = Math.max(from, open);
    const hi = Math.min(to, close);
    if (hi > lo) total += hi - lo;
  }
  return total;
}

/** Due instants in (from, to]. The first due is one period after zero, not at zero. */
export function rentDueTimes(from: number, to: number, period: number): number[] {
  if (!Number.isSafeInteger(period) || period <= 0 || to <= from) return [];
  const times: number[] = [];
  let due = (Math.floor(from / period) + 1) * period;
  while (due <= to) {
    if (due > from) times.push(due);
    due += period;
  }
  return times;
}
