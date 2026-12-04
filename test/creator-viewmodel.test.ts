import { describe, expect, it } from "vitest";
import { fakeLook, fakeMember, fakeSession, type FakeSession } from "../src/creator/fakes";
import {
  buildVM, initialUi, resetPart, applySavedOp, toggleFilter, framingFor, visibleShapes, EMPTY_FILTERS, TABS,
  type Action, type Section, type ShellVM, type UiState, type VMContext,
} from "../src/creator/ui/viewmodel";
import { FIXTURE_CATALOGUE, FIXTURE_PRESETS } from "../src/creator/ui/harness-fixture";
import { ZONES, type Member } from "../src/creator/contracts";
import { SHAPE_DEF } from "../src/sim/look/shape-keys";
import type { LookV2 } from "../src/sim/look/types";

const ctx = (over: Partial<VMContext> = {}, members: Member[] = []): VMContext => ({
  cat: FIXTURE_CATALOGUE, dev: false, presets: FIXTURE_PRESETS, initial: members.map((m) => structuredClone(m.look)), ...over,
});

function vmOf(s: FakeSession, ui: UiState = initialUi(), c: VMContext = ctx({}, s.draft().members)): ShellVM {
  return buildVM(s.draft(), {
    canUndo: s.canUndo(), canRedo: s.canRedo(), undoLabel: s.undoLabel(), redoLabel: s.redoLabel(), dirty: s.dirty(), touched: s.touched(),
  }, ui, c);
}

function run(s: FakeSession, a: Action): void {
  if (a.view) s.dispatch({ t: "view", view: a.view });
  for (const op of a.ops ?? []) s.dispatch(op, a.ops!.length > 1 ? "multi" : undefined);
  s.endGroup();
}

function go(s: FakeSession, zone: ShellVM["zones"][number]["id"], tab: string): ShellVM {
  s.dispatch({ t: "view", view: { zone, tab } });
  return vmOf(s);
}

function find<K extends Section["kind"]>(vm: ShellVM, kind: K, id?: string): Extract<Section, { kind: K }> {
  const sec = vm.drawer.sections.find((x) => x.kind === kind && (!id || x.id === id));
  if (!sec) throw new Error(`no ${kind} ${id ?? ""} in ${vm.drawer.zone}/${vm.drawer.tab}: ${vm.drawer.sections.map((x) => x.id).join(", ")}`);
  return sec as Extract<Section, { kind: K }>;
}

describe("creator viewmodel", () => {
  it("builds a drawer for every zone and visible tab without throwing", () => {
    for (const frame of ["feminine", "masculine"] as const) {
      for (const dev of [false, true]) {
        const s = fakeSession([fakeMember("Ada", "Marsh", frame)]);
        for (const zone of ZONES) {
          for (const tab of TABS[zone]) {
            s.dispatch({ t: "view", view: { zone, tab: tab.id } });
            const vm = vmOf(s, initialUi(), ctx({ dev }, s.draft().members));
            expect(vm.drawer.zone).toBe(zone);
            expect(vm.tabs.length).toBeGreaterThan(0);
            expect(vm.tabs.filter((t) => t.selected)).toHaveLength(1);
            expect(vm.drawer.sections.length).toBeGreaterThan(0);
          }
        }
      }
    }
  });

  it("Body > Shape has the fat × muscle pad, height and proportions; one pad release is one edit", () => {
    const s = fakeSession();
    const vm = go(s, "body", "build");
    const pad = find(vm, "pad");
    expect(pad.x.value).toBe(s.draft().members[0].look.person.shape.weight);
    expect(vm.drawer.sections.some((x) => x.kind === "sliders" && x.rows.some((r) => r.key === "height"))).toBe(true);
    const prop = find(vm, "sliders", "sl:proportions");
    expect(prop.rows.map((r) => r.key)).toEqual(["shoulders", "chest", "waist", "hips", "legs"]);
    expect(pad.preview(0.9, 0.8).person.shape.weight).toBe(0.9);
    run(s, pad.set(0.9, 0.8));
    expect(s.ops.filter((o) => o.op.t === "edit")).toHaveLength(1);
    expect(s.current().look.person.shape.muscle).toBe(0.8);
    expect(vmOf(s).top.canUndo).toBe(true);
  });

  it("undo and redo flags follow the session", () => {
    const s = fakeSession();
    let vm = vmOf(s);
    expect(vm.top.canUndo).toBe(false);
    expect(vm.top.canRedo).toBe(false);
    run(s, find(go(s, "body", "build"), "sliders", "sl:stature").rows[0].set(0.8));
    vm = vmOf(s);
    expect(vm.top.canUndo).toBe(true);
    expect(vm.top.undoTitle).toMatch(/shape/);
    s.undo();
    vm = vmOf(s);
    expect(vm.top.canUndo).toBe(false);
    expect(vm.top.canRedo).toBe(true);
  });

  it("the selected tile matches the draft and choosing another dispatches a wear edit", () => {
    const s = fakeSession();
    const vm = go(s, "clothes", "top");
    const tiles = find(vm, "tiles", "tiles:top");
    expect(tiles.tiles.filter((t) => t.selected).map((t) => t.id)).toEqual(["top.tee"]);
    const a = tiles.choose("top.hoodie");
    expect(a.ops).toHaveLength(1);
    const op = a.ops![0];
    expect(op.t === "edit" && op.edit.k === "wear" && op.edit.slot === "top" && op.edit.pick?.id).toBe("top.hoodie");
    expect(tiles.choose("top.tee")).toEqual({});
  });

  it("the selected swatch matches the item colour, and a custom hex shows as custom", () => {
    const look = fakeLook();
    const pal = FIXTURE_CATALOGUE.sets.cloth[2].hex;
    look.outfits.everyday[0].wear.top = { id: "top.tee", c: { primary: pal.toUpperCase() } };
    const s = fakeSession([{ ...fakeMember(), look }]);
    let row = find(go(s, "clothes", "top"), "swatches", "swatch:top:primary");
    expect(row.custom).toBe(false);
    expect(row.swatches.filter((x) => x.selected).map((x) => x.hex)).toEqual([pal]);
    const look2 = fakeLook();
    look2.outfits.everyday[0].wear.top = { id: "top.tee", c: { primary: "#123456" } };
    const s2 = fakeSession([{ ...fakeMember(), look: look2 }]);
    row = find(go(s2, "clothes", "top"), "swatches", "swatch:top:primary");
    expect(row.custom).toBe(true);
    expect(row.value).toBe("#123456");
    expect(row.swatches.some((x) => x.selected)).toBe(false);
    const a = row.choose("#abcdef");
    const op = a.ops![0];
    expect(op.t === "edit" && op.edit.k === "colour" && op.edit.hex).toBe("#abcdef");
  });

  it("hair colour stays one shared row and a custom hex is custom", () => {
    const s = fakeSession();
    run(s, { ops: [{ t: "edit", edit: { k: "hairColor", base: "#b5522a" } }] });
    let row = find(go(s, "hair", "hair"), "swatches", "swatch:hair");
    expect(row.swatches.find((x) => x.selected)?.hex).toBe("#b5522a");
    run(s, find(vmOf(s), "tiles", "tiles:hair").choose("hair.bob"));
    row = find(vmOf(s), "swatches", "swatch:hair");
    expect(row.value).toBe("#b5522a");
    run(s, row.choose("#ff00aa"));
    expect(find(vmOf(s), "swatches", "swatch:hair").custom).toBe(true);
  });

  it("planned items are hidden without dev mode and shown, marked, with it", () => {
    const s = fakeSession();
    s.dispatch({ t: "view", view: { zone: "clothes", tab: "full" } });
    const off = find(vmOf(s), "tiles", "tiles:full");
    expect(off.tiles.map((t) => t.id)).not.toContain("full.jumpsuit");
    const on = find(vmOf(s, initialUi(), ctx({ dev: true }, s.draft().members)), "tiles", "tiles:full");
    expect(on.tiles.find((t) => t.id === "full.jumpsuit")?.planned).toBe(true);
    // a planned variant option is hidden too
    s.dispatch({ t: "view", view: { tab: "top" } });
    const seg = vmOf(s).drawer.sections.find((x) => x.id === "variant:top:sleeve");
    expect(seg).toBeUndefined();
  });

  it("bust is hidden on the masculine frame (dev shows the other detail tabs)", () => {
    const fem = fakeSession([fakeMember("Ada", "Marsh", "feminine")]);
    const masc = fakeSession([fakeMember("Ben", "Marsh", "masculine")]);
    const devF = vmOf(fem, initialUi(), ctx({ dev: true }, fem.draft().members));
    const devM = vmOf(masc, initialUi(), ctx({ dev: true }, masc.draft().members));
    expect(devF.tabs.map((t) => t.id)).toContain("bust");
    expect(devM.tabs.map((t) => t.id)).not.toContain("bust");
    expect(devM.tabs.map((t) => t.id)).toContain("arms");
    // without dev, keys that are not live are hidden (every detail tab has live keys since the tier A bake;
    // neck length is tier C and still not live)
    expect(visibleShapes(["neckWidth", "neckLength"], "masculine", false)).toEqual(["neckWidth"]);
    expect(visibleShapes(["neckWidth", "neckLength"], "masculine", true)).toEqual(["neckWidth", "neckLength"]);
    expect(vmOf(masc).tabs.map((t) => t.id)).toContain("arms");
    // torso sliders never list a bust key on the masculine frame
    masc.dispatch({ t: "view", view: { zone: "body", tab: "torso" } });
    const rows = find(vmOf(masc, initialUi(), ctx({ dev: true }, masc.draft().members)), "sliders").rows;
    expect(rows.every((r) => !SHAPE_DEF.get(r.key as never)?.frames)).toBe(true);
  });

  it("the occasion strip shows every occasion and its outfits, with add/delete limits", () => {
    const s = fakeSession();
    let vm = go(s, "clothes", "overview");
    const strip = vm.strip!;
    expect(strip.occasions.map((o) => o.id)).toEqual(["everyday", "formal", "active", "sleep", "party", "swim"]);
    expect(strip.occasions.find((o) => o.selected)?.id).toBe("everyday");
    expect(strip.current.count).toBe(1);
    expect(strip.canDelete).toBe(false);
    expect(strip.canAdd).toBe(true);
    expect(strip.isDefault).toBe(true);
    const a = strip.select("party");
    expect(a.view).toEqual({ occasion: "party", outfit: "party-1" });
    run(s, a);
    vm = vmOf(s);
    expect(vm.strip!.current.occasion).toBe("party");
    const add = vm.strip!.add("copy", 7);
    expect(add.selectNew).toBe("party");
    const op = add.ops![0];
    expect(op.t === "edit" && op.edit.k === "outfitAdd" && op.edit.source).toBe("party-1");
    expect(vm.strip!.remove()).toEqual({});   // the last outfit cannot go
    expect(vm.strip!.step(1).view).toEqual({ occasion: "swim", outfit: "swim-1" });
    expect(vm.strip!.step(-1).view).toEqual({ occasion: "sleep", outfit: "sleep-1" });
    // body zones hide the strip
    expect(go(s, "body", "build").strip).toBeNull();
    // hair shows it only for "this outfit"
    expect(go(s, "hair", "hair").strip).toBeNull();
    s.dispatch({ t: "view", view: { scope: "outfit" } });
    expect(vmOf(s).strip).not.toBeNull();
  });

  it("a strip with several outfits can delete and make default", () => {
    const look = fakeLook();
    look.outfits.everyday.push({ ...structuredClone(look.outfits.everyday[0]), id: "everyday-2", name: "Weekend" });
    const s = fakeSession([{ ...fakeMember(), look, wearing: { occasion: "everyday", outfit: "everyday-2" } }]);
    const vm = go(s, "clothes", "top");
    const strip = vm.strip!;
    expect(strip.current).toMatchObject({ id: "everyday-2", name: "Weekend", index: 1, count: 2 });
    expect(strip.canDelete).toBe(true);
    expect(strip.isDefault).toBe(false);
    const del = strip.remove();
    expect(del.view).toEqual({ outfit: "everyday-1" });
    const mk = strip.makeDefault();
    const op = mk.ops![0];
    expect(op.t === "edit" && op.edit.k === "outfitMove" && op.edit.to).toBe(0);
  });

  it("a full-body piece marks tops as replaced", () => {
    const look = fakeLook();
    look.outfits.everyday[0].wear = { full: { id: "full.day-dress" }, shoes: { id: "shoe.flats" } };
    const s = fakeSession([{ ...fakeMember(), look }]);
    const vm = go(s, "clothes", "top");
    expect(find(vm, "note", "note:full").text).toMatch(/full-body/);
    expect(find(vm, "tiles", "tiles:top").tiles.some((t) => t.selected)).toBe(false);
    const dress = find(go(s, "clothes", "full"), "tiles", "tiles:full");
    expect(dress.tiles.find((t) => t.selected)?.id).toBe("full.day-dress");
    // three channels → a channel switcher
    expect(vmOf(s).drawer.sections.some((x) => x.id === "channel:full")).toBe(true);
  });

  it("earrings on both sides dispatch a left and a mirrored right edit", () => {
    const s = fakeSession();
    const vm = go(s, "extras", "ears");
    const tiles = find(vm, "tiles", "tiles:earL");
    const a = tiles.choose("ear.hoop");
    expect(a.ops!.map((o) => (o.t === "edit" && o.edit.k === "acc" ? `${o.edit.slot}:${o.edit.pick?.id}` : "?"))).toEqual(["earL:ear.hoop", "earR:ear.hoop.r"]);
    const ui = { ...initialUi(), sides: { earL: "right" as const } };
    const right = find(vmOf(s, ui), "tiles", "tiles:earR");
    expect(right.choose("ear.stud.r").ops).toHaveLength(1);
  });

  it("the shuffle menu leaves locked parts out", () => {
    const s = fakeSession();
    const ui = { ...initialUi(), locks: ["hair" as const] };
    const vm = vmOf(s, ui);
    expect(vm.shuffle.parts.find((p) => p.id === "hair")).toMatchObject({ locked: true, on: false });
    const op = vm.shuffle.run(5).ops![0];
    expect(op.t === "randomize" && op.parts.includes("hair")).toBe(false);
    expect(op.t === "randomize" && op.parts.includes("body")).toBe(true);
    // the drawer padlock toggles the part
    const hairVm = go(s, "hair", "hair");
    expect(hairVm.drawer.part).toBe("hair");
    expect(hairVm.drawer.toggleLock!.ui!.locks).toEqual(["hair"]);
  });

  it("section reset puts only that part back", () => {
    const s = fakeSession();
    const c = ctx({}, s.draft().members);
    s.dispatch({ t: "view", view: { zone: "body", tab: "build" } });
    expect(vmOf(s, initialUi(), c).drawer.canReset).toBe(false);
    run(s, { ops: [{ t: "edit", edit: { k: "shape", key: "weight", value: 0.95 } }, { t: "edit", edit: { k: "shape", key: "jaw", value: 0.1 } }] });
    const vm = vmOf(s, initialUi(), c);
    expect(vm.drawer.canReset).toBe(true);
    run(s, vm.drawer.reset!);
    const shape = s.current().look.person.shape;
    expect(shape.weight).toBe(c.initial[0]!.person.shape.weight);
    expect(shape.jaw).toBe(0.1);
    const back = resetPart(s.current().look, c.initial[0]!, "face", { occasion: "everyday", outfit: "everyday-1" });
    expect(back.person.shape.jaw).toBe(c.initial[0]!.person.shape.jaw);
  });

  it("presets: body tiles mark the matching preset and dispatch a body-scoped patch", () => {
    const s = fakeSession();
    const vm = go(s, "body", "presets");
    const pre = find(vm, "presets");
    expect(pre.presets.map((p) => p.id)).toContain("body.curvy");
    const a = pre.choose("body.athletic");
    const op = a.ops![0];
    expect(op.t === "edit" && op.edit.k === "shapes" && op.edit.reset).toBe("body");
    run(s, a);
    expect(find(vmOf(s), "presets").presets.find((p) => p.selected)?.id).toBe("body.athletic");
    // feminine-only presets are hidden on the other frame
    const m = fakeSession([fakeMember("Ben", "Marsh", "masculine")]);
    expect(find(go(m, "body", "presets"), "presets").presets.map((p) => p.id)).not.toContain("body.curvy");
    // feature presets on a face tab touch only their group
    const nose = find(go(s, "face", "nose"), "presets");
    const nop = nose.choose("nose.button").ops![0];
    expect(nop.t === "edit" && nop.edit.k === "shapes" && nop.edit.reset).toBe("nose");
  });

  it("zones jump the camera to their framing and remember their last tab", () => {
    expect(framingFor("face", "nose")).toBe("head");
    expect(framingFor("clothes", "shoes")).toBe("feet");
    expect(framingFor("extras", "rings")).toBe("hands");
    expect(framingFor("body", "legs")).toBe("legs");
    const s = fakeSession();
    const vm = vmOf(s);
    const a = vm.goZone("face");
    expect(a.view).toMatchObject({ zone: "face", framing: "head" });
    const ui = { ...initialUi(), lastTab: { clothes: "shoes" } };
    expect(vmOf(s, ui).goZone("clothes").view).toMatchObject({ tab: "shoes", framing: "feet" });
  });

  it("frame toggle passes the session's touched keys; names apply once", () => {
    const s = fakeSession();
    run(s, { ops: [{ t: "edit", edit: { k: "shape", key: "weight", value: 0.2 } }] });
    const vm = vmOf(s);
    const op = vm.top.setFrame("masculine").ops![0];
    expect(op.t === "edit" && op.edit.k === "frame" && [...op.edit.touched]).toContain("weight");
    expect(vm.top.setFrame("feminine")).toEqual({});
    expect(vm.top.setName("Ada", "Marsh")).toEqual({});
    expect(vm.top.setName(" Bea ", "")).toEqual({ ops: [{ t: "name", first: "Bea", family: "Marsh" }] });
    expect(vm.top.members[0]).toMatchObject({ initials: "AM", selected: true, isNew: true });
  });

  it("tattoos: the body map picks a zone, a design places it, the cap is respected", () => {
    const look: LookV2 = fakeLook();
    const s = fakeSession([{ ...fakeMember(), look }]);
    const c = ctx({ dev: true }, s.draft().members);
    s.dispatch({ t: "view", view: { zone: "skin", tab: "tattoo" } });
    const map = vmOf(s, initialUi(), c).drawer.sections.find((x) => x.kind === "bodymap");
    expect(map && map.kind === "bodymap" && map.regions.length).toBe(20);
    const ui = { ...initialUi(), tattooZone: "calfL" as const };
    const tiles = find(vmOf(s, ui, c), "tiles", "tiles:tattoo");
    const op = tiles.choose("tattoo.vine").ops![0];
    expect(op.t === "edit" && op.edit.k === "tattoo" && op.edit.zone).toBe("calfL");
    const full = fakeLook();
    for (const z of ["upperArmL", "upperArmR", "forearmL", "forearmR", "handL", "handR", "chestL", "chestR"] as const) {
      full.person.tattoos[z] = { id: "tattoo.vine", amount: 1, scale: 1, turn: 0 };
    }
    const s2 = fakeSession([{ ...fakeMember(), look: full }]);
    s2.dispatch({ t: "view", view: { zone: "skin", tab: "tattoo" } });
    const t2 = find(vmOf(s2, ui, ctx({ dev: true }, s2.draft().members)), "tiles", "tiles:tattoo");
    expect(t2.tiles.find((t) => t.id === "tattoo.vine")?.disabled).toBe(true);
    expect(t2.choose("tattoo.vine")).toEqual({});
  });

  it("filters toggle within groups and the hair grid narrows by facet", () => {
    let f = toggleFilter(EMPTY_FILTERS, "facet", "curly");
    expect(f.facets).toEqual(["curly"]);
    f = toggleFilter(f, "facet", "curly");
    expect(f.facets).toEqual([]);
    expect(toggleFilter(EMPTY_FILTERS, "lean", "fem").lean).toBe("fem");
    const s = fakeSession();
    s.dispatch({ t: "view", view: { zone: "hair", tab: "hair" } });
    const ui = { ...initialUi(), filters: { ...EMPTY_FILTERS, facets: ["short" as const] } };
    const vm = vmOf(s, ui);
    expect(vm.drawer.filters?.groups[0].options.find((o) => o.id === "short")?.on).toBe(true);
    const ids = find(vm, "tiles", "tiles:hair").tiles.map((t) => t.id);
    expect(ids).toContain("hair.crop");
    expect(ids).not.toContain("hair.long");
    const text = find(vmOf(s, { ...initialUi(), filters: { ...EMPTY_FILTERS, text: "curl" } }), "tiles", "tiles:hair").tiles.map((t) => t.id);
    expect(text).toEqual(["hair.curls"]);
  });

  it("library entries become the right ops", () => {
    const look = fakeLook();
    const at = { occasion: "party" as const, outfit: "party-1" };
    const person = applySavedOp({ kind: "person", id: "a", name: "A", savedAt: "", look }, look, at);
    expect(person?.t === "edit" && person.edit.k).toBe("replace");
    const asNew = applySavedOp({ kind: "person", id: "a", name: "A", savedAt: "", look }, look, at, true);
    expect(asNew?.t).toBe("member");
    const outfit = applySavedOp({ kind: "outfit", id: "b", name: "B", savedAt: "", occasion: "party", outfit: { wear: {}, acc: {} } }, look, at);
    expect(outfit?.t === "edit" && outfit.edit.k === "outfitPut" && outfit.edit.replace).toBe("party-1");
  });
});
