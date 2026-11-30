import type { BudgetShares, Envelopes, EnvelopeId, Household, Marks } from './types.ts';

const ENVELOPES: readonly EnvelopeId[] = ['shelter', 'provisions', 'leisure'];

export function envelopeSum(envelopes: Envelopes): Marks {
  return envelopes.shelter + envelopes.provisions + envelopes.leisure;
}

/** Split `amount` across envelopes. Shares are percents and must sum to 100. */
export function allocate(amount: Marks, shares: BudgetShares): Envelopes {
  if (!Number.isSafeInteger(amount) || amount < 0) {
    throw new Error('amount must be a non-negative integer');
  }
  const weights = ENVELOPES.map((id) => shares[id]);
  if (weights.some((weight) => !Number.isSafeInteger(weight) || weight < 0)) {
    throw new Error('budget shares must be non-negative integers');
  }
  if (weights.reduce((sum, weight) => sum + weight, 0) !== 100) {
    throw new Error('budget shares must sum to 100');
  }

  const floors = weights.map((weight) => Math.floor((amount * weight) / 100));
  const remainders = weights.map((weight, index) => ({
    index,
    remainder: (amount * weight) % 100,
  }));
  remainders.sort((a, b) => b.remainder - a.remainder || a.index - b.index);

  const marks = [...floors];
  let used = floors.reduce((sum, value) => sum + value, 0);
  let cursor = 0;
  while (used < amount) {
    const target = remainders[cursor % remainders.length];
    if (!target) break;
    marks[target.index] = (marks[target.index] ?? 0) + 1;
    used += 1;
    cursor += 1;
  }

  return {
    shelter: marks[0] ?? 0,
    provisions: marks[1] ?? 0,
    leisure: marks[2] ?? 0,
  };
}

export function addEnvelopes(left: Envelopes, right: Envelopes): Envelopes {
  return {
    shelter: left.shelter + right.shelter,
    provisions: left.provisions + right.provisions,
    leisure: left.leisure + right.leisure,
  };
}

export function assertFunds(household: Household): void {
  if (envelopeSum(household.envelopes) !== household.marks) {
    throw new Error(`household ${household.id} envelopes do not match its marks`);
  }
  if (household.marks < 0 || household.arrears < 0) {
    throw new Error(`household ${household.id} has negative funds`);
  }
}

/** Put marks back into shelter, the envelope a house is bought from. */
export function creditMarks(household: Household, amount: Marks): Household {
  if (!Number.isSafeInteger(amount) || amount < 0) {
    throw new Error('credit amount must be a non-negative integer');
  }
  const next: Household = {
    ...household,
    marks: household.marks + amount,
    envelopes: { ...household.envelopes, shelter: household.envelopes.shelter + amount },
  };
  assertFunds(next);
  return next;
}

/** Take marks from shelter, then provisions, then leisure. Shortfall is unpaid. */
export function drawMarks(household: Household, amount: Marks): { household: Household; paid: Marks; unpaid: Marks } {
  if (!Number.isSafeInteger(amount) || amount < 0) {
    throw new Error('draw amount must be a non-negative integer');
  }
  let remaining = amount;
  const envelopes = { ...household.envelopes };
  for (const envelope of ENVELOPES) {
    const take = Math.min(envelopes[envelope], remaining);
    envelopes[envelope] -= take;
    remaining -= take;
  }
  const paid = amount - remaining;
  const next: Household = { ...household, envelopes, marks: household.marks - paid };
  assertFunds(next);
  return { household: next, paid, unpaid: remaining };
}

export interface HouseholdDraft {
  id: string;
  residencePlaceId: string;
  memberIds: string[];
  marks: Marks;
  weeklyRentMarks: Marks;
  budgetShares: BudgetShares;
  employments: Household['employments'];
  arrears?: Marks;
}

export function buildHousehold(draft: HouseholdDraft): Household {
  const household: Household = {
    id: draft.id,
    residencePlaceId: draft.residencePlaceId,
    memberIds: [...draft.memberIds],
    marks: draft.marks,
    arrears: draft.arrears ?? 0,
    weeklyRentMarks: draft.weeklyRentMarks,
    budgetShares: { ...draft.budgetShares },
    envelopes: allocate(draft.marks, draft.budgetShares),
    employments: draft.employments.map((job) => ({ ...job })),
  };
  assertFunds(household);
  return household;
}
