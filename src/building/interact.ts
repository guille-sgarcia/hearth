import { cityToLocal, dist } from './geom.ts';
import { cloneModel, fail, type BuildingResult, type FurniturePiece, type HouseholdModel, type StoredFood, type Vec2 } from './model.ts';

export interface SleepValue {
  model: HouseholdModel;
  energyRestored: number;
  occupantId: string;
}

export interface TakeValue {
  model: HouseholdModel;
  item: StoredFood;
}

function portionsOf(items: readonly StoredFood[]): number {
  return items.reduce((sum, item) => sum + item.portions, 0);
}

/** Lie down. A second person cannot take an occupied bed. The same sleeper may continue. */
export function sleepInBed(model: HouseholdModel, bedId: string, actorId: string, minutes: number): BuildingResult<SleepValue> {
  const piece = model.furniture.find((item) => item.id === bedId);
  if (!piece || piece.kind !== 'bed') return fail('not-found', `No bed ${bedId}`);
  if (!actorId.trim()) return fail('actor', 'Sleep needs a resident');
  if (!Number.isFinite(minutes) || minutes <= 0) return fail('duration', 'Sleep needs a positive duration');
  const bed = model.beds[bedId];
  if (!bed) return fail('not-found', `No bed ${bedId}`);
  if (bed.occupantId && bed.occupantId !== actorId) return fail('occupied', `${bed.occupantId} is already asleep in ${bedId}`);
  const next = cloneModel(model);
  const state = next.beds[bedId];
  if (!state) return fail('not-found', `No bed ${bedId}`);
  state.occupantId = actorId;
  return {
    ok: true,
    value: { model: next, energyRestored: minutes * state.restPerMinute, occupantId: actorId },
  };
}

export function wakeFromBed(model: HouseholdModel, bedId: string, actorId: string): BuildingResult<HouseholdModel> {
  const bed = model.beds[bedId];
  if (!bed) return fail('not-found', `No bed ${bedId}`);
  if (bed.occupantId !== actorId) return fail('occupied', `${actorId} is not asleep in ${bedId}`);
  const next = cloneModel(model);
  const state = next.beds[bedId];
  if (!state) return fail('not-found', `No bed ${bedId}`);
  state.occupantId = null;
  return { ok: true, value: next };
}

/** Put food into a pantry. Portions past capacity stay out. */
export function storeFood(model: HouseholdModel, storageId: string, item: StoredFood): BuildingResult<HouseholdModel> {
  const piece = model.furniture.find((entry) => entry.id === storageId);
  if (!piece || piece.kind !== 'food_storage') return fail('not-found', `No food storage ${storageId}`);
  const bin = model.storage[storageId];
  if (!bin) return fail('not-found', `No food storage ${storageId}`);
  if (!item.id.trim() || !item.name.trim()) return fail('food', 'Food needs an id and a name');
  if (!Number.isFinite(item.portions) || item.portions <= 0) return fail('food', 'Food portions must be positive');
  if (portionsOf(bin.items) + item.portions > bin.capacity) {
    return fail('capacity', `${storageId} holds ${bin.capacity} portions`);
  }
  const next = cloneModel(model);
  const stored = next.storage[storageId];
  if (!stored) return fail('not-found', `No food storage ${storageId}`);
  const existing = stored.items.find((entry) => entry.id === item.id);
  if (existing) existing.portions += item.portions;
  else stored.items.push({ id: item.id, name: item.name, portions: item.portions });
  return { ok: true, value: next };
}

export function takeFood(model: HouseholdModel, storageId: string, itemId: string, portions: number): BuildingResult<TakeValue> {
  const bin = model.storage[storageId];
  if (!bin) return fail('not-found', `No food storage ${storageId}`);
  if (!Number.isFinite(portions) || portions <= 0) return fail('food', 'Take a positive number of portions');
  const existing = bin.items.find((entry) => entry.id === itemId);
  if (!existing || existing.portions < portions) return fail('empty', `${storageId} does not have that much ${itemId}`);
  const next = cloneModel(model);
  const stored = next.storage[storageId];
  if (!stored) return fail('not-found', `No food storage ${storageId}`);
  const item = stored.items.find((entry) => entry.id === itemId);
  if (!item) return fail('empty', `${storageId} does not have that much ${itemId}`);
  item.portions -= portions;
  if (item.portions <= 0) stored.items = stored.items.filter((entry) => entry.id !== itemId);
  return { ok: true, value: { model: next, item: { id: itemId, name: existing.name, portions } } };
}

export function nearestFurniture(model: HouseholdModel, cityPoint: Vec2, maxDistance: number): FurniturePiece | undefined {
  const local = cityToLocal(model.cityAnchor, cityPoint);
  let best: FurniturePiece | undefined;
  let bestDist = maxDistance;
  for (const piece of model.furniture) {
    const gap = dist(local, piece.position);
    if (gap <= bestDist) {
      best = piece;
      bestDist = gap;
    }
  }
  return best;
}
