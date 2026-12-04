import type { InteractionKind } from './types.ts'

export const BEHAVIOR_THRESHOLDS = {
  acceptWillingness: 0.36,
  seekWillingness: 0.5,
  avoidWillingness: 0.22,
  avoidResentment: 48,
  strainedResentment: 35,
  hostileResentment: 60,
  seekFamiliarity: 20,
  warmthFamiliarity: 20,
  warmthAffection: 45,
  warmthResentment: 20,
  warmthBonus: 8,
  togetherBonus: 4,
  memoryScale: 22,
  scarIntensity: 25,
  driftFamiliarity: 8,
} as const

export const BASE_FEELING = {
  affection: 20,
  trust: 25,
  respect: 35,
  familiarity: 0,
  resentment: 0,
} as const

/** Resentment points lost per simulated hour. */
export const RESENTMENT_DECAY_PER_HOUR = 2.5
/** Memory intensity lost per simulated hour. */
export const MEMORY_FADE_PER_HOUR = 4
/** Affection points drifted toward compatibility per simulated hour. */
export const AFFECTION_DRIFT_PER_HOUR = 0.35

export interface FeelingDelta {
  affection?: number
  trust?: number
  attraction?: number
  respect?: number
  familiarity?: number
  resentment?: number
}

export interface InteractionRule {
  actor: FeelingDelta
  target: FeelingDelta
  /** Applied once, to both directions, so compatibility stays symmetric. */
  compatibility?: number
  valence: number
  intensity: number
  note: string
}

export const INTERACTION_RULES: Record<InteractionKind, InteractionRule> = {
  greet: {
    actor: { affection: 1, trust: 0.5, familiarity: 4 },
    target: { affection: 1, trust: 0.5, familiarity: 4 },
    valence: 0.2,
    intensity: 12,
    note: 'Greeted',
  },
  pleasant_talk: {
    actor: { affection: 20, trust: 14, familiarity: 10, respect: 4 },
    target: { affection: 20, trust: 14, familiarity: 10, respect: 4 },
    valence: 0.6,
    intensity: 40,
    note: 'Talked',
  },
  deep_talk: {
    actor: { affection: 18, trust: 16, familiarity: 12, respect: 8, resentment: -3 },
    target: { affection: 18, trust: 16, familiarity: 12, respect: 8, resentment: -3 },
    compatibility: 0.5,
    valence: 0.8,
    intensity: 55,
    note: 'Talked at length',
  },
  argument: {
    actor: { affection: -6, trust: -4, familiarity: 5, respect: -3, resentment: 10 },
    target: { affection: -6, trust: -4, familiarity: 5, respect: -3, resentment: 10 },
    valence: -0.55,
    intensity: 48,
    note: 'Argued',
  },
  compliment: {
    actor: { familiarity: 2 },
    target: { affection: 6, respect: 4, familiarity: 2 },
    valence: 0.45,
    intensity: 28,
    note: 'Complimented',
  },
  insult: {
    actor: { familiarity: 2, resentment: 1 },
    target: { affection: -10, trust: -6, respect: -6, familiarity: 2, resentment: 16 },
    valence: -0.8,
    intensity: 60,
    note: 'Insulted',
  },
  help: {
    actor: { familiarity: 2, respect: 1 },
    target: { affection: 8, trust: 12, respect: 8, familiarity: 3, resentment: -6 },
    valence: 0.7,
    intensity: 50,
    note: 'Helped',
  },
  betray: {
    actor: { affection: -4, trust: -6, familiarity: 3, resentment: 2 },
    target: { affection: -18, trust: -30, respect: -10, familiarity: 4, resentment: 36 },
    compatibility: -6,
    valence: -1,
    intensity: 90,
    note: 'Broke a promise',
  },
  gift: {
    actor: { familiarity: 1 },
    target: { affection: 8, trust: 3, familiarity: 2 },
    valence: 0.5,
    intensity: 32,
    note: 'Gave a gift',
  },
  shared_meal: {
    actor: { affection: 8, trust: 4, familiarity: 8 },
    target: { affection: 8, trust: 4, familiarity: 8 },
    valence: 0.65,
    intensity: 42,
    note: 'Shared a meal',
  },
  shared_work: {
    actor: { affection: 2, trust: 5, respect: 6, familiarity: 7 },
    target: { affection: 2, trust: 5, respect: 6, familiarity: 7 },
    compatibility: 1,
    valence: 0.5,
    intensity: 40,
    note: 'Worked together',
  },
  flirt: {
    actor: {},
    target: {},
    valence: 0,
    intensity: 0,
    note: 'Flirted',
  },
  romance: {
    actor: {},
    target: {},
    valence: 0,
    intensity: 0,
    note: 'Began a romance',
  },
  marry: {
    actor: {},
    target: {},
    valence: 0,
    intensity: 0,
    note: 'Married',
  },
  breakup: {
    actor: {},
    target: {},
    valence: 0,
    intensity: 0,
    note: 'Ended the romance',
  },
  jealousy: {
    actor: {},
    target: {},
    valence: 0,
    intensity: 0,
    note: 'Jealous of a romance',
  },
  introduce: {
    actor: { familiarity: 2 },
    target: { familiarity: 2 },
    valence: 0.45,
    intensity: 28,
    note: 'Made an introduction',
  },
  snub: {
    actor: { familiarity: 1, resentment: 2 },
    target: { affection: -8, trust: -6, familiarity: 1, resentment: 12 },
    valence: -0.55,
    intensity: 40,
    note: 'Snubbed',
  },
  reassure: {
    actor: { familiarity: 2 },
    target: { familiarity: 2, resentment: -2 },
    valence: 0.7,
    intensity: 42,
    note: 'Reassured',
  },
  distance: {
    actor: { affection: -2, familiarity: 2 },
    target: { affection: -2, familiarity: 2 },
    valence: -0.2,
    intensity: 40,
    note: 'Took some space',
  },
  reach_out: {
    actor: { affection: 4, trust: 2, familiarity: 2 },
    target: { affection: 4, trust: 2, familiarity: 2 },
    valence: 0.55,
    intensity: 36,
    note: 'Reached out',
  },
  reject_advance: {
    actor: { attraction: -2, familiarity: 1 },
    target: { attraction: -8, affection: -2, familiarity: 1 },
    valence: -0.35,
    intensity: 36,
    note: 'Turned down a flirt',
  },
  apologize: {
    actor: { familiarity: 1 },
    target: {},
    valence: 0.45,
    intensity: 35,
    note: 'Apologized',
  },
  compete: {
    actor: { affection: -1, respect: 2, familiarity: 4 },
    target: { affection: -1, respect: 2, familiarity: 4 },
    valence: 0.05,
    intensity: 24,
    note: 'Competed',
  },
  support: {
    actor: { trust: 1, familiarity: 1 },
    target: { affection: 6, trust: 10, respect: 5, familiarity: 3, resentment: -5 },
    valence: 0.7,
    intensity: 45,
    note: 'Offered support',
  },
  ignore: {
    actor: { familiarity: -1 },
    target: { affection: -3, familiarity: 1, resentment: 6 },
    valence: -0.4,
    intensity: 30,
    note: 'Ignored',
  },
}

export const MEMORY_CAP_PER_PAIR = 24

export function situationFor(kind: InteractionKind): 'social' | 'meal' | 'work' | 'romance' | 'help' | 'conflict' {
  switch (kind) {
    case 'shared_meal':
      return 'meal'
    case 'shared_work':
      return 'work'
    case 'flirt':
    case 'romance':
    case 'marry':
    case 'reassure':
    case 'distance':
    case 'reach_out':
    case 'reject_advance':
      return 'romance'
    case 'breakup':
    case 'jealousy':
    case 'snub':
      return 'conflict'
    case 'introduce':
      return 'social'
    case 'argument':
    case 'insult':
    case 'betray':
      return 'conflict'
    case 'help':
    case 'support':
      return 'help'
    default:
      return 'social'
  }
}
