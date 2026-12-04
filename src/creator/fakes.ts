/**
 * Fakes of the creator's Session and Stage, so the DOM shell (WP4) and its tests can be built
 * before the real session and stage (WP3) land. They follow the contracts in contracts.ts with
 * simple in-memory behaviour: history with grouping, view ops outside history, a stand-in
 * projection to RenderLook, and a stage that records its calls. Node-safe (no DOM needed).
 */
import { HAIR_STYLES, DEFAULT_APPEARANCE, type Frame } from "../sim/appearance";
import { CATALOGUE } from "../sim/look/catalogue";
import { editLook, type LookEdit } from "../sim/look/edit";
import { streamFrom } from "../sim/look/rand";
import { DEFAULT_RENDER, type RenderLook } from "../sim/look/render";
import { BODY_KEYS, FACE_KEYS, SHAPE_DEF, SHAPE_KEYS, shapeDefault, type ShapeKey } from "../sim/look/shape-keys";
import { OCCASIONS, type LookV2, type Occasion, type Outfit, type Wearing } from "../sim/look/types";
import type { Draft, Member, Op, Session, Stage, View } from "./contracts";

// ── a look without a catalogue ──────────────────────────────────────────────

function fakeOutfit(occasion: Occasion, frame: Frame): Outfit {
  const barefoot = occasion === "sleep" || occasion === "swim";
  const dressy = occasion === "formal" || occasion === "party";
  return {
    id: `${occasion}-1`,
    wear: {
      top: { id: dressy ? "top.collar" : occasion === "swim" ? "top.tank" : "top.tee" },
      bottom: { id: occasion === "sleep" || occasion === "swim" || occasion === "active" ? "bottom.shorts" : dressy ? "bottom.trousers" : "bottom.jeans" },
      shoes: { id: barefoot ? "shoe.bare" : dressy && frame === "feminine" ? "shoe.heels" : "shoe.sneakers" },
    },
    acc: {},
  };
}

/** A complete, plausible LookV2 built by hand (no catalogue needed). Item ids follow the plan's v1 ids. */
export function fakeLook(frame: Frame = "feminine"): LookV2 {
  const shape = Object.fromEntries(SHAPE_KEYS.map((key) => [key, shapeDefault(key)])) as Record<ShapeKey, number>;
  shape.weight = DEFAULT_APPEARANCE.weight;
  shape.muscle = DEFAULT_APPEARANCE.muscle;
  const outfits = Object.fromEntries(OCCASIONS.map((o) => [o, [fakeOutfit(o, frame)]])) as Record<Occasion, Outfit[]>;
  return {
    v: 2,
    person: {
      frame,
      wearPref: frame,
      shape,
      skin: { tone: DEFAULT_APPEARANCE.skin, shade: 0.5 },
      eyes: { iris: DEFAULT_APPEARANCE.eye },
      hair: { id: frame === "feminine" ? "hair.long" : "hair.crop" },
      hairColor: { base: DEFAULT_APPEARANCE.hairColor },
      brows: { id: "brow.natural", follow: true },
      facialHair: null,
      makeup: {
        blush: { id: "makeup.blush", amount: DEFAULT_APPEARANCE.blush },
        liner: { id: "makeup.liner", amount: DEFAULT_APPEARANCE.liner },
        lips: { id: "makeup.lips", amount: DEFAULT_APPEARANCE.lipTint, c: { primary: DEFAULT_APPEARANCE.lipColor } },
      },
      details: {},
      tattoos: {},
      piercings: {},
    },
    outfits,
    rotate: "first",
  };
}

export function fakeMember(first = "Ada", family = "Marsh", frame: Frame = "feminine"): Member {
  return { agentId: null, first, family, look: fakeLook(frame), wearing: { occasion: "everyday", outfit: "everyday-1" } };
}

/** A stand-in for wornLook: shape, frame, skin, eyes, hair colour and v1 hair style only. */
export function fakeRender(look: LookV2, _wearing?: Wearing): RenderLook {
  const out: RenderLook = { ...DEFAULT_RENDER };
  const p = look.person;
  out.frame = p.frame;
  for (const key of SHAPE_KEYS) out[key] = p.shape[key];
  out.skin = p.skin.tone;
  out.skinShade = p.skin.shade;
  out.eye = p.eyes.iris;
  out.hairColor = p.hairColor.base;
  const style = p.hair.id.replace(/^hair\./, "");
  if ((HAIR_STYLES as readonly string[]).includes(style)) out.hair = style as RenderLook["hair"];
  return out;
}

// ── fake session ────────────────────────────────────────────────────────────

const clamp01 = (v: number): number => Math.min(1, Math.max(0, v));

/** The few edits the fake can do itself while editLook is still a stub. */
function fallbackEdit(look: LookV2, e: LookEdit): LookV2 {
  const next: LookV2 = structuredClone(look);
  const p = next.person;
  switch (e.k) {
    case "shape": p.shape[e.key] = clamp01(e.value); break;
    case "shapes": {
      if (e.reset) {
        const keys = e.reset === "body" ? BODY_KEYS : e.reset === "face" ? FACE_KEYS : SHAPE_KEYS.filter((k) => SHAPE_DEF.get(k)?.group === e.reset);
        for (const key of keys) p.shape[key] = shapeDefault(key);
      }
      for (const [key, value] of Object.entries(e.patch)) p.shape[key as ShapeKey] = clamp01(value);
      break;
    }
    case "frame": p.frame = e.frame; break;
    case "wearPref": p.wearPref = e.pref; break;
    case "skin": if (e.tone) p.skin.tone = e.tone; if (e.shade !== undefined) p.skin.shade = clamp01(e.shade); break;
    case "eyes": if (e.iris) p.eyes.iris = e.iris; if (e.irisR === null) delete p.eyes.irisR; else if (e.irisR) p.eyes.irisR = e.irisR; break;
    case "hair": if (e.scope === "person" && e.pick) p.hair = e.pick; break;
    case "hairColor": if (e.base) p.hairColor.base = e.base; if (e.tips === null) delete p.hairColor.tips; else if (e.tips) p.hairColor.tips = e.tips; break;
    case "replace": return structuredClone(e.look);
    default: break;   // other edits are ignored by the fake
  }
  return next;
}

function applyEdit(look: LookV2, e: LookEdit): LookV2 {
  try {
    return editLook(look, e, CATALOGUE);
  } catch {
    return fallbackEdit(look, e);
  }
}

function touchedBy(e: LookEdit): string[] {
  switch (e.k) {
    case "shape": return [e.key];
    case "shapes": return Object.keys(e.patch);
    case "wear": case "acc": return [`${e.at.occasion}/${e.at.outfit}/${e.slot}`, `occasion:${e.at.occasion}`];
    case "hair": case "makeup": return [typeof e.scope === "string" ? e.k : `${e.scope.occasion}/${e.scope.outfit}/${e.k}`];
    default: return [e.k];
  }
}

const DEFAULT_VIEW: View = {
  member: 0, zone: "body", tab: "build", occasion: "everyday", outfit: "everyday-1",
  scope: "person", sculpt: false, framing: "full", profile: false,
};

type Step = { label: string; group: string | null; before: Draft; after: Draft };

export type FakeSession = Session & {
  /** Every op dispatched, in order (for assertions). */
  ops: { op: Op; group?: string }[];
};

/** An in-memory Session with real undo/redo, grouping, touched and dirty tracking. */
export function fakeSession(members: Member[] = [fakeMember()], opts: { focus?: number; limit?: number } = {}): FakeSession {
  const limit = opts.limit ?? 200;
  let state: Draft = { members: structuredClone(members), view: { ...DEFAULT_VIEW, member: opts.focus ?? 0 } };
  const first = state.members[state.view.member];
  if (first) state.view = { ...state.view, occasion: first.wearing.occasion, outfit: first.wearing.outfit };
  const past: Step[] = [];
  const future: Step[] = [];
  let openGroup: string | null = null;
  let preview: LookV2 | null = null;
  const touched = new Set<string>();
  const subs = new Set<(d: Draft) => void>();
  const ops: { op: Op; group?: string }[] = [];
  let changes = 0;

  const emit = (): void => { for (const fn of subs) fn(state); };
  const member = (d: Draft): Member => d.members[Math.min(d.view.member, d.members.length - 1)];

  function apply(d: Draft, op: Op): Draft {
    const next: Draft = { members: d.members.slice(), view: { ...d.view } };
    const at = Math.min(next.view.member, next.members.length - 1);
    switch (op.t) {
      case "edit": {
        const m = next.members[at];
        next.members[at] = { ...m, look: applyEdit(m.look, op.edit) };
        for (const key of touchedBy(op.edit)) touched.add(key);
        break;
      }
      case "randomize": {
        const m = next.members[at];
        const look = structuredClone(m.look);
        const rng = streamFrom(op.seed);
        const parts = new Set(op.parts);
        for (const key of SHAPE_KEYS) {
          const isBody = (BODY_KEYS as readonly string[]).includes(key);
          if ((isBody && parts.has("body")) || (!isBody && parts.has("face"))) {
            look.person.shape[key] = clamp01(0.5 + (rng.next() + rng.next() - 1) * 0.4);
          }
        }
        next.members[at] = { ...m, look };
        break;
      }
      case "member": {
        if (op.op === "add") {
          next.members.push({ ...fakeMember("New", member(d).family), look: op.look ? structuredClone(op.look) : fakeLook() });
          next.view.member = next.members.length - 1;
        } else if (op.op === "remove" && next.members.length > 1) {
          next.members.splice(op.index ?? at, 1);
          next.view.member = Math.min(next.view.member, next.members.length - 1);
        } else if (op.op === "duplicate") {
          const src = next.members[op.index ?? at];
          next.members.push({ ...structuredClone(src), agentId: null });
          next.view.member = next.members.length - 1;
        }
        break;
      }
      case "name": {
        const m = next.members[at];
        next.members[at] = { ...m, first: op.first ?? m.first, family: op.family ?? m.family };
        break;
      }
      case "view": next.view = { ...next.view, ...op.view }; break;
    }
    return next;
  }

  const labelOf = (op: Op): string => (op.t === "edit" ? op.edit.k : op.t === "member" ? `member ${op.op}` : op.t);

  const session: FakeSession = {
    ops,
    draft: () => state,
    dispatch(op, group) {
      ops.push({ op, group });
      if (op.t === "view") {
        state = apply(state, op);
        emit();
        return;
      }
      preview = null;
      const after = apply(state, op);
      const last = past[past.length - 1];
      if (group && openGroup === group && last && last.group === group) {
        last.after = after;
      } else {
        past.push({ label: labelOf(op), group: group ?? null, before: state, after });
        if (past.length > limit) past.shift();
      }
      openGroup = group ?? null;
      future.length = 0;
      state = after;
      changes++;
      emit();
    },
    endGroup() { openGroup = null; },
    preview(look) { preview = look; emit(); },
    undo() {
      const step = past.pop();
      if (!step) return;
      future.push(step);
      state = step.before;
      openGroup = null;
      changes++;
      emit();
    },
    redo() {
      const step = future.pop();
      if (!step) return;
      past.push(step);
      state = step.after;
      openGroup = null;
      changes++;
      emit();
    },
    canUndo: () => past.length > 0,
    canRedo: () => future.length > 0,
    undoLabel: () => past[past.length - 1]?.label ?? null,
    redoLabel: () => future[future.length - 1]?.label ?? null,
    dirty: () => changes > 0 && past.length > 0,
    touched: () => touched,
    current() {
      const m = member(state);
      const look = preview ?? m.look;
      const wearing = { occasion: state.view.occasion, outfit: state.view.outfit };
      return { look, wearing, render: fakeRender(look, wearing) };
    },
    subscribe(fn) {
      subs.add(fn);
      return () => { subs.delete(fn); };
    },
    commit: () => structuredClone(state.members),
  };
  return session;
}

// ── fake stage ──────────────────────────────────────────────────────────────

export type FakeStage = Stage & {
  /** Every call made, in order: [method, ...args]. */
  calls: [string, ...unknown[]][];
  /** The last look shown. */
  shown: RenderLook | null;
  disposed: boolean;
};

/** A Stage that draws nothing and records its calls. Uses a real canvas when a DOM exists. */
export function fakeStage(): FakeStage {
  const canvas = (typeof document !== "undefined" ? document.createElement("canvas") : ({} as HTMLCanvasElement));
  const stage: FakeStage = {
    calls: [],
    shown: null,
    disposed: false,
    canvas,
    show(render, hint) { stage.calls.push(["show", render, hint]); stage.shown = render; },
    previewShape(render) { stage.calls.push(["previewShape", render]); },
    frame(f, profile) { stage.calls.push(["frame", f, profile]); },
    turn(deltaYaw) { stage.calls.push(["turn", deltaYaw]); },
    pose(p) { stage.calls.push(["pose", p]); },
    fitting: () => false,
    setSculpt(on, scope) { stage.calls.push(["setSculpt", on, scope]); },
    onSculpt: null,
    onHover: null,
    onHotspot: null,
    dispose() { stage.calls.push(["dispose"]); stage.disposed = true; },
  };
  return stage;
}
