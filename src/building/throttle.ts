/**
 * Runs `run` on the newest value at most once every `ms`. Values pushed in between are not
 * dropped: the newest waits for the next slot, and `flush` runs it at once (a drag's release).
 */
export interface LatestThrottle<T> {
  push(value: T): void;
  /** Run the pending value now, if there is one. Returns it. */
  flush(): T | undefined;
  /** Hand back the pending value without running it, and forget it. */
  take(): T | undefined;
  /** Forget the pending value and start the next push afresh. */
  cancel(): void;
  pending(): boolean;
}

export interface ThrottleClock {
  now(): number;
  setTimeout(callback: () => void, ms: number): unknown;
  clearTimeout(handle: unknown): void;
}

const systemClock: ThrottleClock = {
  now: () => (typeof performance !== 'undefined' ? performance.now() : Date.now()),
  setTimeout: (callback, ms) => setTimeout(callback, ms),
  clearTimeout: (handle) => clearTimeout(handle as ReturnType<typeof setTimeout>),
};

export function latestThrottle<T>(run: (value: T) => void, ms: number, clock: ThrottleClock = systemClock): LatestThrottle<T> {
  let last = -Infinity;
  let waiting: { value: T } | undefined;
  let timer: unknown;
  const stopTimer = () => {
    if (timer !== undefined) clock.clearTimeout(timer);
    timer = undefined;
  };
  const fire = (): T | undefined => {
    stopTimer();
    const held = waiting;
    waiting = undefined;
    if (!held) return undefined;
    last = clock.now();
    run(held.value);
    return held.value;
  };
  return {
    push(value) {
      waiting = { value };
      const wait = ms - (clock.now() - last);
      if (wait <= 0) fire();
      else if (timer === undefined) timer = clock.setTimeout(fire, wait);
    },
    flush: fire,
    take() {
      stopTimer();
      const held = waiting;
      waiting = undefined;
      return held?.value;
    },
    cancel() {
      stopTimer();
      waiting = undefined;
      last = -Infinity;
    },
    pending: () => waiting !== undefined,
  };
}
