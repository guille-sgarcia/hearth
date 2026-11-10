/** Mulberry32. State is a uint32 stored on the world so saves resume the same stream. */
export function nextRng(state: number): { value: number; state: number } {
  let a = state >>> 0;
  a = (a + 0x6d2b79f5) >>> 0;
  let t = Math.imul(a ^ (a >>> 15), 1 | a);
  t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
  const value = ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  return { value, state: a };
}

export function rangeRng(state: number, min: number, max: number): { value: number; state: number } {
  const roll = nextRng(state);
  return { value: min + (max - min) * roll.value, state: roll.state };
}
