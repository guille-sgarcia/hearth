/**
 * Snapshot undo for the creator. Each step keeps the whole state before and after it, so an undo
 * also restores what the state carries besides the look (the creator keeps its view in it: the
 * member, zone, occasion and outfit being edited). States are treated as immutable.
 *
 * - `push` records a step. A push in the same group as the last step, while that group is still
 *   open, replaces the step's `after` instead (one slider drag = one step).
 * - `set` changes the present without a step (view changes); the next push starts from it.
 * - At most `limit` steps are kept; the oldest are dropped.
 */
export type Step<T> = { label: string; group: string | null; before: T; after: T };

export type History<T> = {
  present(): T;
  /** Change the present without recording a step. */
  set(state: T): void;
  push(label: string, after: T, group?: string | null): void;
  /** Close the open group: the next push is a new step even in the same group. */
  endGroup(): void;
  /** Returns false when there was nothing to undo. */
  undo(): boolean;
  redo(): boolean;
  canUndo(): boolean;
  canRedo(): boolean;
  undoLabel(): string | null;
  redoLabel(): string | null;
  /** Steps that can be undone. */
  depth(): number;
  /** True once a step has fallen off the far end (the start can no longer be reached). */
  trimmed(): boolean;
};

export const HISTORY_LIMIT = 200;

export function createHistory<T>(initial: T, limit = HISTORY_LIMIT): History<T> {
  let present = initial;
  const past: Step<T>[] = [];
  const future: Step<T>[] = [];
  let open: string | null = null;
  let lost = false;

  return {
    present: () => present,
    set(state) {
      present = state;
    },
    push(label, after, group = null) {
      const last = past[past.length - 1];
      if (group !== null && open === group && last && last.group === group && future.length === 0) {
        last.after = after;
      } else {
        past.push({ label, group, before: present, after });
        while (past.length > Math.max(1, limit)) {
          past.shift();
          lost = true;
        }
      }
      open = group;
      future.length = 0;
      present = after;
    },
    endGroup() {
      open = null;
    },
    undo() {
      const step = past.pop();
      open = null;
      if (!step) return false;
      future.push(step);
      present = step.before;
      return true;
    },
    redo() {
      const step = future.pop();
      open = null;
      if (!step) return false;
      past.push(step);
      present = step.after;
      return true;
    },
    canUndo: () => past.length > 0,
    canRedo: () => future.length > 0,
    undoLabel: () => past[past.length - 1]?.label ?? null,
    redoLabel: () => future[future.length - 1]?.label ?? null,
    depth: () => past.length,
    trimmed: () => lost,
  };
}
