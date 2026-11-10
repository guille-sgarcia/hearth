import { assertId, assertTraits } from './check.ts'
import { round2 } from './num.ts'

/** Trait values are -1..1. Unspecified traits are neutral (0). The result is symmetric. */
export function compatibilityFromTraits(
  a: Record<string, number>,
  b: Record<string, number>,
): number {
  assertTraits(a)
  assertTraits(b)
  const keys = [...new Set([...Object.keys(a), ...Object.keys(b)])].sort()
  if (keys.length === 0) return 50
  let sum = 0
  for (const key of keys) {
    const left = a[key] ?? 0
    const right = b[key] ?? 0
    sum += 1 - Math.abs(left - right) / 2
  }
  return round2((sum / keys.length) * 100)
}

export function copyTraits(traits: Record<string, number> | undefined): Record<string, number> {
  const source = traits ?? {}
  assertTraits(source)
  const copy: Record<string, number> = {}
  for (const key of Object.keys(source).sort()) {
    const value = source[key]
    if (value === undefined) continue
    copy[key] = value
  }
  return copy
}

export function initialAttraction(compatibility: number): number {
  return round2(Math.min(100, Math.max(0, 8 + compatibility * 0.2)))
}

export function orderedPair(a: string, b: string): [string, string] {
  assertId(a, 'Person id')
  assertId(b, 'Person id')
  return a < b ? [a, b] : [b, a]
}
