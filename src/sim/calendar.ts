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
  /** Added to a meal. Breakfast and lunch are not the same hour as the desk. */
  meal: number;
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
    return { weekend, nightRest: weekend ? 26 : 36, work: -24, social: -16, fun: -8, outing: -14, home: 10, meal: 0 };
  }
  if (evening && weekend) {
    return { weekend, nightRest: -8, work: -22, social: 20, fun: 16, outing: 14, home: -2, meal: 0 };
  }
  if (evening) {
    return { weekend, nightRest: 12, work: -10, social: 6, fun: 8, outing: 2, home: 6, meal: 8 };
  }
  // Breakfast at home, before the desk. A weekday at 9 still scores work the old way.
  if (!weekend && h >= 7 && h < 9) {
    return { weekend, nightRest: 0, work: -8, social: -4, fun: -4, outing: -10, home: 8, meal: 14 };
  }
  if (!weekend && h >= 12 && h < 13.5) {
    return { weekend, nightRest: 0, work: -6, social: 2, fun: 0, outing: 2, home: 4, meal: 16 };
  }
  if (shift) {
    return { weekend, nightRest: 0, work: 0, social: 0, fun: 0, outing: 0, home: 0, meal: 0 };
  }
  if (weekend) {
    const breakfast = h >= 7 && h < 10;
    return {
      weekend,
      nightRest: 0,
      work: -16,
      social: 8,
      fun: 10,
      outing: 8,
      home: breakfast ? 6 : 2,
      meal: breakfast ? 12 : 0,
    };
  }
  return { weekend, nightRest: 0, work: 0, social: 0, fun: 0, outing: 0, home: 0, meal: 0 };
}

/** Breakfast through late morning. The afternoon desk is outside this window. */
export function morningWindow(minute: number): boolean {
  const h = hourClock(minute);
  return h >= 5 && h < 11;
}

const MORNING_KINDS = ["eat", "wash", "fun", "work", "social", "comfort"] as const;

export type MorningLean = { up: (typeof MORNING_KINDS)[number]; down: (typeof MORNING_KINDS)[number] };

function mixId(n: number): number {
  let x = Math.imul(n >>> 0, 0x9e3779b1) >>> 0;
  x ^= x >>> 16;
  x = Math.imul(x, 0x85ebca6b) >>> 0;
  return (x ^ (x >>> 13)) >>> 0;
}

/**
 * Which kind of morning this person leans toward today.
 * The same person on the next date leans a different way. It does not change after breakfast.
 */
export function morningLean(seed: number, day: number, personId: string): MorningLean {
  let h = (Math.floor(seed) ^ Math.imul(Math.floor(day) || 1, 0x45d9f3b)) >>> 0;
  for (let i = 0; i < personId.length; i += 1) h = Math.imul(h ^ personId.charCodeAt(i), 16777619) >>> 0;
  const roll = mixId(h);
  const up = MORNING_KINDS[roll % MORNING_KINDS.length] ?? "eat";
  let down = MORNING_KINDS[(roll >>> 8) % MORNING_KINDS.length] ?? "wash";
  if (down === up) down = MORNING_KINDS[(MORNING_KINDS.indexOf(up) + 1) % MORNING_KINDS.length] ?? "wash";
  return { up, down };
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
