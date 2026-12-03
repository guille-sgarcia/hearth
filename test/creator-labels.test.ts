import { readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { fakeMember, fakeSession } from "../src/creator/fakes";
import { allLabels, buildVM, initialUi, TABS, type UiState, type VMContext } from "../src/creator/ui/viewmodel";
import { FIXTURE_CATALOGUE, FIXTURE_PRESETS } from "../src/creator/ui/harness-fixture";
import { ZONES } from "../src/creator/contracts";

/** Words that belong to another game's creator. None of them may reach a player. */
const DENY: readonly RegExp[] = [
  /\bSims?\b/, /\bCAS\b/, /\bCreate[- ]a[- ]Sim\b/i, /\bPlumbob/i, /\bSimoleon/i, /\bMaxis\b/i, /\bTownies?\b/i,
  /\bGallery\b/i, /\bLlama/i, /\bSul ?Sul\b/i, /\bSimlish\b/i, /\bWillow ?Creek\b/i, /\bNewcrest\b/i, /\bCAS[- ]?Full ?Edit/i,
];

const offending = (s: string): RegExp | undefined => DENY.find((re) => re.test(s));

/** Every string inside a value (functions are skipped). */
function strings(v: unknown, out: string[] = [], seen = new Set<unknown>()): string[] {
  if (typeof v === "string") out.push(v);
  else if (v && typeof v === "object" && !seen.has(v)) {
    seen.add(v);
    for (const x of Object.values(v)) strings(x, out, seen);
  }
  return out;
}

describe("creator labels", () => {
  it("every UI label is non-empty and free of borrowed names", () => {
    const labels = allLabels();
    expect(labels.length).toBeGreaterThan(150);
    for (const l of labels) {
      expect(l.trim().length, "empty label").toBeGreaterThan(0);
      expect(offending(l), l).toBeUndefined();
    }
  });

  it("fixture items and presets use original names", () => {
    for (const item of FIXTURE_CATALOGUE.items) expect(offending(item.label), item.label).toBeUndefined();
    for (const s of strings(FIXTURE_PRESETS)) expect(offending(s), s).toBeUndefined();
  });

  it("every drawer the viewmodel builds stays clean", () => {
    const s = fakeSession([fakeMember(), fakeMember("Ben", "Marsh", "masculine")]);
    const ctx: VMContext = { cat: FIXTURE_CATALOGUE, dev: true, presets: FIXTURE_PRESETS, initial: s.draft().members.map((m) => structuredClone(m.look)) };
    const flags = { canUndo: s.canUndo(), canRedo: s.canRedo(), undoLabel: s.undoLabel(), redoLabel: s.redoLabel(), dirty: s.dirty(), touched: s.touched() };
    let checked = 0;
    for (const zone of ZONES) {
      for (const tab of TABS[zone] ?? []) {
        const view = { ...s.draft().view, zone, tab: tab.id };
        const draft = { ...s.draft(), view };
        const ui: UiState = initialUi();
        const vm = buildVM(draft, flags, ui, ctx);
        for (const str of strings(vm)) expect(offending(str), `${zone}/${tab.id}: ${str}`).toBeUndefined();
        checked++;
      }
    }
    expect(checked).toBeGreaterThan(20);
  });

  it("the creator's source text has no borrowed names", () => {
    const dir = join(__dirname, "../src/creator/ui");
    for (const f of readdirSync(dir)) {
      if (!/\.(ts|css|html)$/.test(f)) continue;
      const text = readFileSync(join(dir, f), "utf8");
      for (const re of DENY) expect(re.test(text), `${f} matches ${re}`).toBe(false);
    }
  });
});
