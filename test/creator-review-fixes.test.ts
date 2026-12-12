/**
 * Regression tests for the person creator's review fixes (9 Dec 2026): padlocks in a whole
 * shuffle, per-member undoable outfit marks, saved styles and "Apply to", the Eyes tab's parts,
 * the stage pump's dropped request, plainLook's memo, the library cache and an atomic Done.
 */
import { describe, expect, it } from "vitest";
import { createSession } from "../src/creator/session";
import { commitMembers, membersOf } from "../src/creator/draft";
import { createPump } from "../src/creator/stage/pump";
import { libraryEntries, forgetLibrary } from "../src/creator/ui/library-panel";
import {
  applySavedAction, buildVM, initialUi, partFor, partsFor, type Action, type UiState, type VMContext,
} from "../src/creator/ui/viewmodel";
import { FIXTURE_PRESETS } from "../src/creator/ui/harness-fixture";
import type { Member, Session } from "../src/creator/contracts";
import { CATALOGUE } from "../src/sim/look/catalogue";
import { plainLook } from "../src/sim/look/migrate";
import { outfitOf } from "../src/sim/look/project";
import { streamFrom } from "../src/sim/look/rand";
import { EYE_SHAPE_KEYS, RANDOM_PARTS, randomLook, randomize, type RandomPart } from "../src/sim/look/random";
import { FACE_KEYS } from "../src/sim/look/shape-keys";
import { saveToLibrary, styledFrom, type LibraryStore } from "../src/sim/look/library";
import { MAX_OUTFITS, type LookV2, type SavedLook, type Wearing } from "../src/sim/look/types";
import { validateLook } from "../src/sim/look/validate";
import { createWorld } from "../src/sim/world";

const ctx = (s: Session): VMContext => ({
  cat: CATALOGUE, dev: false, presets: FIXTURE_PRESETS, initial: s.draft().members.map((m) => structuredClone(m.look)),
});
const vmOf = (s: Session, ui: UiState, c: VMContext = ctx(s)) => buildVM(s.draft(), {
  canUndo: s.canUndo(), canRedo: s.canRedo(), undoLabel: s.undoLabel(), redoLabel: s.redoLabel(), dirty: s.dirty(), touched: s.touched(),
}, ui, c);
function run(s: Session, a: Action): void {
  for (const op of a.ops ?? []) s.dispatch(op);
  if (a.view) s.dispatch({ t: "view", view: a.view });
}
const cur = (s: Session): Member => s.draft().members[s.draft().view.member];
const worn = (s: Session) => outfitOf(cur(s).look, { occasion: s.draft().view.occasion, outfit: s.draft().view.outfit });
const AT: Wearing = { occasion: "everyday", outfit: "everyday-1" };

describe("padlocks in a whole shuffle", () => {
  it("a locked current outfit survives a shuffle of every outfit", () => {
    const wholeParts = new Set<RandomPart>(RANDOM_PARTS.filter((p) => p !== "currentOutfit"));
    for (let seed = 1; seed <= 12; seed++) {
      const base = randomLook(CATALOGUE, streamFrom(seed).next);
      const after = randomize(base, wholeParts, AT, CATALOGUE, streamFrom(seed + 50).next, true, new Set(["currentOutfit"]));
      expect(after.outfits.everyday[0]).toEqual(base.outfits.everyday[0]);
      // (the other outfits are still shuffled)
      expect(after.outfits.formal[0].wear).not.toBe(base.outfits.formal[0].wear);
    }
  });

  it("re-rolling the current outfit keeps locked accessories", () => {
    let changed = 0;
    for (let seed = 1; seed <= 12; seed++) {
      const base = randomLook(CATALOGUE, streamFrom(seed).next);
      const after = randomize(base, new Set(["currentOutfit"]), AT, CATALOGUE, streamFrom(seed + 9).next, true, new Set(["accessories"]));
      expect(after.outfits.everyday[0].acc).toEqual(base.outfits.everyday[0].acc);
      if (JSON.stringify(after.outfits.everyday[0].wear) !== JSON.stringify(base.outfits.everyday[0].wear)) changed++;
    }
    expect(changed).toBeGreaterThan(0);
  });

  it("the Shuffle button passes the Clothes padlock to the session", () => {
    const s = createSession(membersOf(createWorld(1), "ash"));
    s.dispatch({ t: "view", view: { zone: "clothes", tab: "top" } });
    const ui = { ...initialUi(), locks: ["currentOutfit"] as RandomPart[] };
    const before = structuredClone(worn(s));
    const formal = structuredClone(cur(s).look.outfits.formal);
    run(s, vmOf(s, ui).shuffle.run(77));
    expect(worn(s)).toEqual(before);
    expect(cur(s).look.outfits.formal).not.toEqual(formal);
  });
});

describe("changed-outfit marks", () => {
  it("are kept per member: Mira's Dressy rename does not keep Jonah's Dressy on a frame switch", () => {
    const s = createSession(membersOf(createWorld(1), "ash"));
    expect(cur(s).first).toBe("Mira");
    s.dispatch({ t: "edit", edit: { k: "outfitRename", occasion: "formal", id: "formal-1", name: "Gala" } });
    expect(s.touched().has("occasion:formal")).toBe(true);
    s.dispatch({ t: "view", view: { member: 1 } });
    expect(cur(s).first).toBe("Jonah");
    expect(s.touched().has("occasion:formal")).toBe(false);
    const formal = structuredClone(cur(s).look.outfits.formal);
    s.dispatch({ t: "edit", edit: { k: "frame", frame: "feminine", touched: s.touched() } });
    expect(cur(s).look.outfits.formal).not.toEqual(formal);
  });

  it("are part of undo: undoing an outfit edit drops its occasion's mark", () => {
    const s = createSession(membersOf(createWorld(1), "ash"));
    s.dispatch({ t: "edit", edit: { k: "outfitRename", occasion: "party", id: "party-1", name: "Out" } });
    expect(s.touched().has("occasion:party")).toBe(true);
    s.undo();
    expect(s.touched().has("occasion:party")).toBe(false);
    s.redo();
    expect(s.touched().has("occasion:party")).toBe(true);
    // ...and the world never sees them.
    expect(s.commit().every((m) => m.touched === undefined)).toBe(true);
  });
});

describe("saved looks in the library", () => {
  const look = (): LookV2 => membersOf(createWorld(1), "ash")[0].look;

  it("a saved style respects \"Apply to\"", () => {
    const l = look();
    const style: SavedLook = { kind: "styled", id: "s", name: "S", savedAt: "", styled: styledFrom(l, { occasion: "party", outfit: "party-1" }) };
    const at: Wearing = { occasion: "everyday", outfit: "everyday-1" };
    const here = applySavedAction(style, l, at, { where: "here" });
    const op = here.ops?.[0];
    expect(op?.t === "edit" && op.edit.k === "styled" && op.edit.where).toEqual(at);
    // The style's party outfit goes on the outfit on show.
    expect(op?.t === "edit" && op.edit.k === "styled" && Object.keys(op.edit.styled.outfits)).toEqual(["everyday"]);
    expect(here.toast).toBeTruthy();
    const all = applySavedAction(style, l, at, { where: "all" });
    const op2 = all.ops?.[0];
    expect(op2?.t === "edit" && op2.edit.k === "styled" && op2.edit.where).toBe("all");
    expect(all.view?.occasion).toBe("party");
  });

  it("a saved outfit for another occasion is selected, and refused with a message when that occasion is full", () => {
    const l = look();
    const saved: SavedLook = { kind: "outfit", id: "o", name: "O", savedAt: "", occasion: "party", outfit: { wear: {}, acc: {} } };
    const ok = applySavedAction(saved, l, AT);
    expect(ok.selectNew).toBe("party");
    expect(ok.ops?.length).toBe(1);
    const full: LookV2 = { ...l, outfits: { ...l.outfits, party: Array.from({ length: MAX_OUTFITS }, (_, i) => ({ ...l.outfits.party[0], id: `party-${i + 1}` })) } };
    const no = applySavedAction(saved, full, AT);
    expect(no.ops).toBeUndefined();
    expect(no.toast).toMatch(/Going out/);
  });

  it("the library is read once until it is written", () => {
    let text: string | null = null;
    let reads = 0;
    const store: LibraryStore = { read: () => { reads++; return text; }, write: (t) => { text = t; } };
    saveToLibrary(store, { kind: "person", name: "A", look: look() }, new Date(0));
    reads = 0;
    const a = libraryEntries(store, CATALOGUE);
    const b = libraryEntries(store, CATALOGUE);
    expect(b).toBe(a);
    expect(reads).toBe(1);
    forgetLibrary(store);
    expect(libraryEntries(store, CATALOGUE).length).toBe(1);
    expect(reads).toBe(2);
  });
});

describe("the Eyes tab", () => {
  it("covers the eye shape and the eye colour; other tabs keep their one part", () => {
    expect(partsFor("face", "eyes")).toEqual(["eyeShape", "eyes"]);
    expect(partsFor("face", "nose")).toEqual([partFor("face", "nose")]);
    expect(partsFor("clothes", "top")).toEqual(["currentOutfit"]);
    expect(partsFor("looks", "library")).toEqual([]);
  });

  it("its dice, padlock and reset act on both", () => {
    const s = createSession(membersOf(createWorld(1), "ash"));
    s.dispatch({ t: "view", view: { zone: "face", tab: "eyes" } });
    const c = ctx(s);
    let ui = initialUi();
    const dice = vmOf(s, ui, c).drawer.shuffle!(5);
    const op = dice.ops?.[0];
    expect(op?.t === "randomize" && op.parts).toEqual(["eyeShape", "eyes"]);
    const before = structuredClone(cur(s).look.person);
    run(s, dice);
    const after = cur(s).look.person;
    expect([...EYE_SHAPE_KEYS].some((k) => after.shape[k] !== before.shape[k])).toBe(true);
    // Only the eyes: the nose and jaw stay.
    for (const k of FACE_KEYS) if (!EYE_SHAPE_KEYS.has(k)) expect(after.shape[k]).toBe(before.shape[k]);
    // Reset puts both back.
    const vm = vmOf(s, ui, c);
    expect(vm.drawer.canReset).toBe(true);
    run(s, vm.drawer.reset!);
    expect(cur(s).look.person.shape).toEqual(before.shape);
    expect(cur(s).look.person.eyes).toEqual(before.eyes);
    // The padlock locks both, and a whole shuffle then keeps the eyes while the face changes.
    ui = { ...ui, ...vmOf(s, ui, c).drawer.toggleLock!.ui };
    expect(ui.locks).toEqual(expect.arrayContaining(["eyeShape", "eyes"]));
    expect(vmOf(s, ui, c).drawer.locked).toBe(true);
    run(s, vmOf(s, ui, c).shuffle.run(99));
    const whole = cur(s).look.person;
    for (const k of EYE_SHAPE_KEYS) expect(whole.shape[k]).toBe(before.shape[k]);
    expect(whole.eyes).toEqual(before.eyes);
    expect(FACE_KEYS.some((k) => !EYE_SHAPE_KEYS.has(k) && whole.shape[k] !== before.shape[k])).toBe(true);
    // Unlocking takes both off.
    ui = { ...ui, ...vmOf(s, ui, c).drawer.toggleLock!.ui };
    expect(ui.locks.filter((p) => p === "eyes" || p === "eyeShape")).toEqual([]);
  });
});

describe("stage pump", () => {
  it("a waiting request the finished build already covers can be dropped from ready()", () => {
    const built: string[] = [];
    function* build(look: string): Generator<string, string, void> {
      built.push(look);
      yield "s";
      return look;
    }
    const pump = createPump<string, string>({
      start: build,
      ready: () => { pump.drop("b"); },
      budget: 1000,
    });
    pump.request("a");
    pump.request("b");
    expect(pump.queue()).toEqual({ running: "a", waiting: "b" });
    while (pump.step());
    expect(built).toEqual(["a"]);
    // drop(only) leaves any other waiting look alone
    pump.request("c");
    pump.request("d");
    expect(pump.drop("x")).toBe(false);
    expect(pump.queue().waiting).toBe("d");
  });
});

describe("plainLook", () => {
  it("is made once per frame and catalogue, frozen, and validation hands out copies", () => {
    const a = plainLook("feminine", CATALOGUE);
    expect(plainLook("feminine", CATALOGUE)).toBe(a);
    expect(plainLook("masculine", CATALOGUE)).not.toBe(a);
    expect(Object.isFrozen(a.person.shape)).toBe(true);
    const v = validateLook(null, CATALOGUE).value;
    expect(v).toEqual(a);
    v.person.shape.height = 0.1;
    expect(a.person.shape.height).not.toBe(0.1);
    const w = validateLook({ v: 2, person: { frame: "feminine" }, outfits: {} }, CATALOGUE).value;
    w.outfits.everyday[0].wear.top = { id: "x" };
    expect(a.outfits.everyday[0].wear.top?.id).not.toBe("x");
  });
});

describe("Done", () => {
  it("writes nothing when one member cannot be committed", () => {
    const world = createWorld(1);
    const members = membersOf(world, "ash");
    const mira = world.agents.find((a) => a.id === members[0].agentId)!;
    const was = JSON.stringify({ look: mira.look, appearance: mira.appearance, name: mira.name });
    members[0].look.person.shape.muscle = 0.93;
    members[0].first = "Changed";
    const broken = { ...members[1], look: {} as LookV2 };
    const agents = world.agents.length;
    expect(() => commitMembers(world, "ash", [members[0], broken, { ...members[0], agentId: null, first: "New" }])).toThrow();
    expect(JSON.stringify({ look: mira.look, appearance: mira.appearance, name: mira.name })).toBe(was);
    expect(world.agents.length).toBe(agents);
  });
});
