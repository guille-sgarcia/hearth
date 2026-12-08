/** Day 1 is Monday. A later day stays on that week. */
export const WEEKDAYS = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"] as const;

export function weekdayIndex(day: number): number {
  return ((Math.floor(day) - 1) % 7 + 7) % 7;
}

export function weekdayName(day: number): string {
  return WEEKDAYS[weekdayIndex(day)] ?? "Monday";
}

/** Hour and fraction on a 24-hour clock. 3.5 is half past three. */
export function hourClock(minute: number): number {
  const m = ((minute % 1440) + 1440) % 1440;
  return m / 60;
}

export type DayPlan = {
  weekend: boolean;
  /**
   * Added to sleep during dusk and night, in place of one flat night bonus.
   * Monday at 3 AM is a deep night. Saturday at 7 PM is not bedtime.
   */
  nightRest: number;
  work: number;
  social: number;
  fun: number;
  outing: number;
  home: number;
};

/**
 * What the hour is for. Weekday mornings match the old day shift, so a desk
 * at 9 AM still wins the same way. Nights, evenings, and weekends do not.
 */
export function dayPlan(day: number, minute: number): DayPlan {
  const weekend = weekdayIndex(day) >= 5;
  const h = hourClock(minute);
  const deepNight = h >= 22 || h < 6;
  const evening = h >= 17 && h < 22;
  const shift = !weekend && h >= 7 && h < 17;
  if (deepNight) {
    return { weekend, nightRest: weekend ? 26 : 36, work: -24, social: -16, fun: -8, outing: -14, home: 10 };
  }
  if (evening && weekend) {
    return { weekend, nightRest: -8, work: -22, social: 20, fun: 16, outing: 14, home: -2 };
  }
  if (evening) {
    return { weekend, nightRest: 12, work: -10, social: 6, fun: 8, outing: 2, home: 6 };
  }
  if (shift) {
    return { weekend, nightRest: 0, work: 0, social: 0, fun: 0, outing: 0, home: 0 };
  }
  if (weekend) {
    return { weekend, nightRest: 0, work: -16, social: 8, fun: 10, outing: 8, home: 2 };
  }
  return { weekend, nightRest: 0, work: 0, social: 0, fun: 0, outing: 0, home: 0 };
}

/** Shops and the green. Houses are not on this list: someone lives there, or does not. */
export function placeOpen(id: string, day: number, minute: number): boolean {
  const sunday = weekdayIndex(day) === 6;
  const weekend = weekdayIndex(day) >= 5;
  const h = hourClock(minute);
  if (id === "cinder-green") return h >= 8 && h < 21;
  if (sunday) return false;
  if (weekend) return (id === "bakery" || id === "kiln-market" || id === "ellison-stall") && h >= 9 && h < 16;
  if (id === "bakery") return h >= 5 && h < 13;
  return h >= 8 && h < 17;
}
