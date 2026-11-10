import { CityRelationshipError } from './errors.ts'

export function assertId(id: unknown, label: string): asserts id is string {
  if (typeof id !== 'string' || id.length === 0 || id.length > 80 || id.trim() !== id) {
    throw new CityRelationshipError('invalid-id', `${label} must be a non-empty id up to 80 characters`)
  }
  if (/[\u0000-\u001f]/.test(id)) {
    throw new CityRelationshipError('invalid-id', `${label} cannot contain control characters`)
  }
}

export function assertMinute(minute: unknown, label: string): asserts minute is number {
  if (typeof minute !== 'number' || !Number.isFinite(minute) || minute < 0) {
    throw new CityRelationshipError('invalid-save', `${label} must be a non-negative finite number`)
  }
}

export function assertTraits(traits: unknown): asserts traits is Record<string, number> {
  if (typeof traits !== 'object' || traits === null || Array.isArray(traits)) {
    throw new CityRelationshipError('invalid-id', 'Traits must be an object of numbers from -1 to 1')
  }
  for (const [key, value] of Object.entries(traits)) {
    assertId(key, 'Trait name')
    if (typeof value !== 'number' || !Number.isFinite(value) || value < -1 || value > 1) {
      throw new CityRelationshipError('invalid-id', `Trait ${key} must be a number from -1 to 1`)
    }
  }
}
