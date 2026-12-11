/**
 * The stage's build queue: at most one figure build runs (a stage at a time, within a time budget
 * per frame) and at most one waits; a newer request replaces the waiting one. The old figure stays
 * on screen until a build finishes, then they swap in one frame.
 *
 * Builds are never abandoned half way: a running build always finishes (its result is still shown,
 * being closer to the newest look than the old figure) and the waiting one starts next. (An
 * abandoned `figureSteps` generator would hold no GPU memory, since three.js uploads at the first
 * render, but finishing keeps a long drag from starving the screen of any update.)
 *
 * Generic over what is built so it can be tested without three.js.
 */
export type PumpOptions<L, F> = {
  /** Start a build: each `next()` runs one stage; "wait" means it is waiting on a worker. */
  start(look: L): Generator<string, F, void>;
  /** A build finished: show it (the pump forgets it). */
  ready(figure: F, look: L): void;
  /** Milliseconds of build steps per `step()` call (or a function giving it); at least one step always runs. */
  budget?: number | (() => number);
  now?: () => number;
};

export type Pump<L> = {
  request(look: L): void;
  /** Run build steps for up to the budget. Returns true while anything is running or waiting. */
  step(): boolean;
  /** When the running build started (ms), or null when idle. */
  busySince(): number | null;
  /** The look being built, then the one waiting. */
  queue(): { running: L | null; waiting: L | null };
  /**
   * Forget the waiting request (when `only` is given, only if it is that look). For a request the
   * figure on screen already shows: a change a fast path covered, or the look just built. Called
   * from `ready`, it stops the next build from starting. Returns whether one was dropped.
   */
  drop(only?: L): boolean;
  /** Drop the waiting request and stop stepping (a running generator is let go unrendered). */
  dispose(): void;
};

export function createPump<L, F>(opts: PumpOptions<L, F>): Pump<L> {
  const now = opts.now ?? (() => performance.now());
  const budget = (): number => (typeof opts.budget === "function" ? opts.budget() : opts.budget ?? 20);
  let running: { look: L; steps: Generator<string, F, void>; since: number } | null = null;
  let waiting: L | null = null;
  let disposed = false;

  const begin = (): void => {
    if (running || waiting === null) return;
    const look = waiting;
    waiting = null;
    running = { look, steps: opts.start(look), since: now() };
  };

  return {
    request(look) {
      if (disposed) return;
      waiting = look;
      begin();
    },
    step() {
      if (disposed) return false;
      begin();
      const t0 = now();
      let first = true;
      const limit = budget();
      while (running && (first || now() - t0 < limit)) {
        first = false;
        const step = running.steps.next();
        if (!step.done) {
          if (step.value === "wait") break;
          continue;
        }
        const done = running;
        running = null;
        opts.ready(step.value, done.look);
        begin();
      }
      return running !== null || waiting !== null;
    },
    busySince: () => running?.since ?? null,
    queue: () => ({ running: running?.look ?? null, waiting }),
    drop(only) {
      if (waiting === null || (only !== undefined && waiting !== only)) return false;
      waiting = null;
      return true;
    },
    dispose() {
      disposed = true;
      running = null;
      waiting = null;
    },
  };
}
