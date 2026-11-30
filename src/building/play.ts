import { chargedTotal } from './cost.ts';
import { fail, type BuildingResult, type HouseholdModel } from './model.ts';
import { BuildingSession } from './session.ts';

export interface PursePort {
  charge: (marks: number) => boolean;
  refund: (marks: number) => void;
}

/**
 * Apply an edit and move the purse by the change in marks already stored on the shell.
 * A placement the purse cannot cover does not land.
 */
export function applyEdit(
  session: BuildingSession,
  result: BuildingResult<HouseholdModel>,
  purse: PursePort,
): BuildingResult<HouseholdModel> {
  if (!result.ok) return result;
  const before = chargedTotal(session.model);
  const after = chargedTotal(result.value);
  const delta = after - before;
  if (delta > 0 && !purse.charge(delta)) return fail('purse', 'The purse cannot cover that');
  if (delta < 0) purse.refund(-delta);
  session.remember();
  session.replace(result.value);
  return result;
}

export function undoEdit(session: BuildingSession, purse: PursePort): boolean {
  if (!session.canUndo()) return false;
  const before = chargedTotal(session.model);
  session.undo();
  const delta = chargedTotal(session.model) - before;
  if (delta > 0 && !purse.charge(delta)) {
    session.redo();
    return false;
  }
  if (delta < 0) purse.refund(-delta);
  return true;
}

export function redoEdit(session: BuildingSession, purse: PursePort): boolean {
  if (!session.canRedo()) return false;
  const before = chargedTotal(session.model);
  session.redo();
  const delta = chargedTotal(session.model) - before;
  if (delta > 0 && !purse.charge(delta)) {
    session.undo();
    return false;
  }
  if (delta < 0) purse.refund(-delta);
  return true;
}
