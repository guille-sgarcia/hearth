/** A `next()` stream over the world's mulberry32 state, so look code can share the world's rng. */
import { nextRng } from "../rng";

export function streamFrom(state: number): { next: () => number; state(): number } {
  let s = state >>> 0;
  return {
    next: () => {
      const roll = nextRng(s);
      s = roll.state;
      return roll.value;
    },
    state: () => s,
  };
}
