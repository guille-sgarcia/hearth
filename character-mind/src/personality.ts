import { MindInputError } from './errors.ts';
import {
  DEFAULT_CRITICAL,
  DEFAULT_STICKINESS,
  DEFAULT_TRAVEL_WEIGHT,
  DEFAULT_WALK_METERS_PER_SECOND,
  NEED_IDS,
  type Personality,
  type ResolvedPersonality,
} from './types.ts';

function unit(value: number | undefined, fallback: number, label: string): number {
  const resolved = value ?? fallback;
  if (!Number.isFinite(resolved) || resolved < 0 || resolved > 1) {
    throw new MindInputError(`${label} must be a finite number from 0 to 1`);
  }
  return resolved;
}

function nonNegative(value: number | undefined, fallback: number, label: string): number {
  const resolved = value ?? fallback;
  if (!Number.isFinite(resolved) || resolved < 0) {
    throw new MindInputError(`${label} must be a non-negative finite number`);
  }
  return resolved;
}

export function resolvePersonality(personality: Personality | undefined): ResolvedPersonality {
  const weights = {} as ResolvedPersonality['needWeights'];
  for (const id of NEED_IDS) {
    const weight = personality?.needWeights?.[id] ?? 1;
    if (!Number.isFinite(weight) || weight < 0) {
      throw new MindInputError(`need weight for ${id} must be a non-negative finite number`);
    }
    weights[id] = weight;
  }
  const threshold = personality?.criticalThreshold ?? DEFAULT_CRITICAL;
  if (!Number.isFinite(threshold) || threshold < 0 || threshold > 100) {
    throw new MindInputError('criticalThreshold must be a finite number from 0 to 100');
  }
  return {
    needWeights: weights,
    scheduleWeight: nonNegative(personality?.scheduleWeight, 1, 'scheduleWeight'),
    stickiness: nonNegative(personality?.stickiness, DEFAULT_STICKINESS, 'stickiness'),
    criticalThreshold: threshold,
    travelWeight: nonNegative(personality?.travelWeight, DEFAULT_TRAVEL_WEIGHT, 'travelWeight'),
    nightOwl: unit(personality?.nightOwl, 0, 'nightOwl'),
  };
}

export function personalityFromTraits(traits: {
  sociability?: number;
  diligence?: number;
  nightOwl?: number;
}): Personality {
  const sociability = unit(traits.sociability, 0, 'sociability');
  const diligence = unit(traits.diligence, 0, 'diligence');
  return {
    needWeights: {
      company: 1 + sociability,
      purpose: 1 + diligence,
    },
    scheduleWeight: 1 + diligence,
    nightOwl: unit(traits.nightOwl, 0, 'nightOwl'),
  };
}

export function resolveWalkSpeed(value: number | undefined): number {
  const speed = value ?? DEFAULT_WALK_METERS_PER_SECOND;
  if (!Number.isFinite(speed) || speed <= 0) {
    throw new MindInputError('walkMetersPerSecond must be a finite number greater than 0');
  }
  return speed;
}
