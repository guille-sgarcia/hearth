import { householdOf, rentBlocksPurchase, weeklyJobIncome } from './housing.ts';
import { assertFunds } from './money.ts';
import { quotedPrice } from './prices.ts';
import { isInsidePlace, placeById } from './places.ts';
import type { EconomyState, Household, Point, SpendAction, SpendRefusal, SpendResult } from './types.ts';

function locate(state: EconomyState, household: Household, action: SpendAction, where: Point) {
  if (action.shopPlaceId !== undefined) {
    const shop = placeById(state.city, action.shopPlaceId);
    if (!shop || !isInsidePlace(shop, where)) return undefined;
    return shop;
  }
  if (action.placeKind === 'residence') {
    const home = placeById(state.city, household.residencePlaceId);
    if (!home || !isInsidePlace(home, where)) return undefined;
    return home;
  }
  return state.city.places.find((place) => place.kind === action.placeKind && isInsidePlace(place, where));
}

export function blockReason(
  state: EconomyState,
  characterId: string,
  actionId: string,
  where: Point,
): SpendRefusal | undefined {
  const household = householdOf(state, characterId);
  if (!household) return 'unknown-character';
  const action = state.actions.find((item) => item.id === actionId);
  if (!action) return 'unknown-action';
  if (action.homePlaceId !== undefined && household.residencePlaceId !== action.homePlaceId) return 'home';
  if (!locate(state, household, action, where)) return 'away';
  if (action.shopPlaceId !== undefined) {
    const stall = state.stalls.find((item) => item.placeId === action.shopPlaceId);
    if (stall && !stall.open) return 'closed';
  }
  if (action.minWeeklyIncome !== undefined && weeklyJobIncome(state, household) < action.minWeeklyIncome) return 'job';
  if (!action.essential && rentBlocksPurchase(state, household)) return 'rent';
  if (!action.essential && household.arrears > 0) return 'arrears';
  const price = quotedPrice(state, action);
  if (household.marks < price) return 'purse';
  if (household.envelopes[action.envelope] < price) return 'budget';
  return undefined;
}

/** Actions this character can take here. Decisions elsewhere should filter on this. */
export function openActions(state: EconomyState, characterId: string, where: Point): string[] {
  return state.actions
    .filter((action) => blockReason(state, characterId, action.id, where) === undefined)
    .map((action) => action.id);
}

/** Spend household marks. A refusal returns the same state. */
export function trySpend(state: EconomyState, characterId: string, actionId: string, where: Point): SpendResult {
  const reason = blockReason(state, characterId, actionId, where);
  if (reason) return { accepted: false, reason, state };

  const household = householdOf(state, characterId);
  const action = state.actions.find((item) => item.id === actionId);
  if (!household || !action) return { accepted: false, reason: 'unknown-action', state };
  const place = locate(state, household, action, where);
  if (!place) return { accepted: false, reason: 'away', state };
  const price = quotedPrice(state, action);

  const envelopes = {
    ...household.envelopes,
    [action.envelope]: household.envelopes[action.envelope] - price,
  };
  const nextHousehold: Household = { ...household, marks: household.marks - price, envelopes };
  assertFunds(nextHousehold);
  const stalls = state.stalls.map((stall) =>
    stall.placeId === place.id && stall.open ? { ...stall, purse: stall.purse + price } : stall,
  );

  return {
    accepted: true,
    state: {
      ...state,
      stalls,
      households: state.households.map((item) => (item.id === household.id ? nextHousehold : item)),
      ledger: state.ledger.concat({
        kind: 'spend',
        at: state.clockSimSeconds,
        householdId: household.id,
        characterId,
        actionId,
        placeId: place.id,
        marks: price,
      }),
    },
  };
}
