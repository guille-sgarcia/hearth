export function clamp(n: number, min: number, max: number): number {
  return Math.min(max, Math.max(min, n))
}

export function round2(n: number): number {
  const rounded = Math.round(n * 100) / 100
  return rounded === 0 ? 0 : rounded
}

export function round4(n: number): number {
  const rounded = Math.round(n * 10000) / 10000
  return rounded === 0 ? 0 : rounded
}

/** Positive pushes soften near the top. Losses apply in full. */
export function nudge(current: number, delta: number): number {
  if (delta === 0) return round2(current)
  const factor = delta > 0 && current > 80 ? Math.max(0, (100 - current) / 20) : 1
  return round2(clamp(current + delta * factor, 0, 100))
}

export function moveToward(current: number, target: number, step: number): number {
  if (step <= 0 || current === target) return round2(current)
  if (current < target) return round2(Math.min(target, current + step))
  return round2(Math.max(target, current - step))
}
