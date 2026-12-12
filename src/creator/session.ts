/**
 * The creator's session: a draft of the household's members (deep copies; the world is untouched
 * until Done), every change an undo step, hover/drag previews outside history, and the validated
 * members on commit. Node-safe: no DOM, no three.js.
 */
import { LIVE_FAST } from "../sim/look/support";
import { PREVIEWABLE, changeStage } from "../sim/look/stages";
import type { RenderLook } from "../sim/look/render";
import type { LookEdit } from "../sim/look/edit";
import type { LookV2, Occasion, Wearing } from "../sim/look/types";
import type { Draft, Member, Op, Session, View } from "./contracts";
import { edit, freshLook, project, shuffle, validated } from "./draft";
import { framingFor } from "./framing";
import { HISTORY_LIMIT, createHistory } from "./history";

export const DEFAULT_VIEW: View = {
  member: 0, zone: "body", tab: "shape", occasion: "everyday", outfit: "everyday-1",
  scope: "person", sculpt: false, framing: "full", profile: false,
};

const EDIT_LABELS: Record<LookEdit["k"], string> = {
  shape: "Shape", shapes: "Shape", frame: "Frame", wearPref: "Clothing pool", skin: "Skin", eyes: "Eyes",
  hair: "Hair", hairColor: "Hair colour", brows: "Brows", facialHair: "Facial hair", makeup: "Makeup",
  detail: "Skin detail", tattoo: "Tattoo", piercing: "Piercing", wear: "Clothes", acc: "Accessory",
  colour: "Colour", variant: "Style", amount: "Amount", outfitAdd: "Add outfit", outfitRemove: "Remove outfit",
  outfitMove: "Move outfit", outfitRename: "Rename outfit", outfitPut: "Outfit", styled: "Styled look", replace: "Whole look",
};

export function opLabel(op: Op): string {
  switch (op.t) {
    case "edit": return EDIT_LABELS[op.edit.k];
    case "randomize": return "Shuffle";
    case "member": return op.op === "add" ? "Add person" : op.op === "remove" ? "Remove person" : "Copy person";
    case "name": return "Name";
    case "view": return "View";
  }
}

/** Keys an edit touches: shape keys, `occasion:<o>` for outfit-owned changes, slot paths. */
export function touchedBy(e: LookEdit): string[] {
  const occ = (scope: "person" | Wearing): string[] => (typeof scope === "string" ? [] : [`occasion:${scope.occasion}`]);
  switch (e.k) {
    case "shape": return [e.key];
    case "shapes": return Object.keys(e.patch);
    case "wear": case "acc": return [`${e.at.occasion}/${e.at.outfit}/${e.slot}`, `occasion:${e.at.occasion}`];
    case "hair": case "makeup": return typeof e.scope === "string" ? [e.k] : [`${e.scope.occasion}/${e.scope.outfit}/${e.k}`, ...occ(e.scope)];
    case "colour": case "variant": case "amount":
      return typeof e.at.scope === "string" ? [e.at.slot] : [`${e.at.scope.occasion}/${e.at.scope.outfit}/${e.at.slot}`, ...occ(e.at.scope)];
    case "outfitAdd": case "outfitRemove": case "outfitMove": case "outfitRename": case "outfitPut": return [`occasion:${e.occasion}`];
    case "styled":
      return typeof e.where === "string"
        ? ["styled", ...Object.keys(e.styled.outfits).map((o) => `occasion:${o}`)]
        : ["styled", `occasion:${e.where.occasion}`];
    default: return [e.k];
  }
}

/** Is a hover preview from `a` to `b` cheap enough now (a previewable stage the figure has a fast path for)? */
export function previewAllowed(a: RenderLook, b: RenderLook): boolean {
  const stage = changeStage(a, b);
  return stage === null || (PREVIEWABLE.has(stage) && LIVE_FAST.has(stage));
}

const NO_MARKS: readonly string[] = [];

/** The member's marks with `keys` added (the same list when nothing is new). */
function marked(m: Member, keys: readonly string[]): readonly string[] {
  const have = m.touched ?? NO_MARKS;
  const fresh = keys.filter((k, i) => !have.includes(k) && keys.indexOf(k) === i);
  return fresh.length ? [...have, ...fresh] : have;
}

const at = (d: Draft): number => Math.max(0, Math.min(d.view.member, d.members.length - 1));

/** Point the view's outfit at one the member has (after an outfit was removed, or a member switch). */
function settleView(d: Draft): Draft {
  const m = d.members[at(d)];
  if (!m) return d;
  const list = m.look.outfits[d.view.occasion] ?? [];
  if (list.some((o) => o.id === d.view.outfit)) return d;
  return { ...d, view: { ...d.view, outfit: list[0]?.id ?? m.look.outfits.everyday[0]?.id ?? d.view.outfit } };
}

export function createSession(members: Member[], opts: { focus?: number; limit?: number } = {}): Session {
  if (members.length === 0) throw new Error("A session needs at least one member");
  const focus = Math.max(0, Math.min(opts.focus ?? 0, members.length - 1));
  const first = members[focus];
  const start: Draft = {
    members: structuredClone(members),
    view: { ...DEFAULT_VIEW, member: focus, occasion: first.wearing.occasion, outfit: first.wearing.outfit },
  };
  const history = createHistory<Draft>(settleView(start), opts.limit ?? HISTORY_LIMIT);
  const subs = new Set<(d: Draft) => void>();
  let preview: LookV2 | null = null;
  // Seeds for members added without a look (redo replays the stored state, so any seed is exact).
  let addSeed = 0x5eed + members.length * 7919;
  // touched() as a set, for the marks list it was made from.
  let touchedCache: { list: readonly string[]; set: ReadonlySet<string> } | null = null;
  // What current() last projected, by identity.
  let cache: { look: LookV2; occasion: Occasion; outfit: string; render: RenderLook } | null = null;

  const emit = (): void => {
    const d = history.present();
    for (const fn of [...subs]) fn(d);
  };

  function apply(d: Draft, op: Op): Draft {
    const i = at(d);
    const m = d.members[i];
    switch (op.t) {
      case "edit": {
        const look = edit(m.look, op.edit);
        // An edit that changes nothing (the colour already chosen, a pad click without a move) is no
        // step: it made an undo that undid nothing, and marked an unchanged creator as changed.
        if (look === m.look || JSON.stringify(look) === JSON.stringify(m.look)) return d;
        const members = d.members.slice();
        members[i] = { ...m, look, touched: marked(m, touchedBy(op.edit)) };
        return settleView({ members, view: d.view });
      }
      case "randomize": {
        const wearing: Wearing = { occasion: d.view.occasion, outfit: d.view.outfit };
        const keep = new Set(op.keep ?? []);
        const look = shuffle(m.look, new Set(op.parts), wearing, op.seed, undefined, keep);
        const keys = op.parts.map((part) => `random:${part}`);
        if (op.parts.includes("outfits")) keys.push(...Object.keys(m.look.outfits).map((o) => `occasion:${o}`));
        if (op.parts.includes("currentOutfit") && !keep.has("currentOutfit")) keys.push(`occasion:${d.view.occasion}`);
        const members = d.members.slice();
        members[i] = { ...m, look, touched: marked(m, keys) };
        return settleView({ members, view: d.view });
      }
      case "member": {
        const members = d.members.slice();
        if (op.op === "remove") {
          const index = op.index ?? i;
          // A person already living in the world is not removed here; only new ones can be.
          if (members.length <= 1 || !members[index] || members[index].agentId !== null) return d;
          members.splice(index, 1);
          const member = Math.min(index <= d.view.member ? Math.max(0, d.view.member - 1) : d.view.member, members.length - 1);
          const w = members[member].wearing;
          return settleView({ members, view: { ...d.view, member, occasion: w.occasion, outfit: w.outfit } });
        }
        let added: Member;
        if (op.op === "duplicate") {
          const src = members[op.index ?? i] ?? m;
          // (The copy keeps the source's marks: its outfits are the ones the player changed.)
          added = { ...structuredClone(src), agentId: null, first: src.first };
        } else {
          const look = op.look ? structuredClone(op.look) : freshLook(m.look.person.frame, addSeed++);
          added = { agentId: null, first: "", family: m.family, look, wearing: { occasion: "everyday", outfit: look.outfits.everyday[0]?.id ?? "everyday-1" } };
        }
        members.push(added);
        return settleView({ members, view: { ...d.view, member: members.length - 1, occasion: added.wearing.occasion, outfit: added.wearing.outfit } });
      }
      case "name": {
        const members = d.members.slice();
        members[i] = { ...m, first: op.first ?? m.first, family: op.family ?? m.family };
        return { members, view: d.view };
      }
      case "view": {
        const view: View = { ...d.view, ...op.view };
        view.member = Math.max(0, Math.min(view.member, d.members.length - 1));
        if (op.view.member !== undefined && op.view.member !== d.view.member && op.view.occasion === undefined) {
          const w = d.members[view.member].wearing;
          view.occasion = w.occasion;
          view.outfit = w.outfit;
        }
        if (op.view.occasion !== undefined && op.view.outfit === undefined && op.view.occasion !== d.view.occasion) {
          view.outfit = d.members[view.member].look.outfits[view.occasion]?.[0]?.id ?? view.outfit;
        }
        if ((op.view.zone !== undefined || op.view.tab !== undefined) && op.view.framing === undefined) {
          view.framing = framingFor(view.zone, view.tab);
        }
        return settleView({ members: d.members, view });
      }
    }
  }

  const session: Session = {
    draft: () => history.present(),
    dispatch(op, group) {
      const before = history.present();
      if (op.t === "view") {
        const after = apply(before, op);
        // (A member switch drops a preview of the old member.)
        if (after.view.member !== before.view.member) {
          preview = null;
          // Nudges of one member never merge into the same undo step as nudges of another.
          history.endGroup();
        }
        history.set(after);
        emit();
        return;
      }
      preview = null;
      const after = apply(before, op);
      if (after === before) {
        emit();
        return;
      }
      history.push(opLabel(op), after, group ?? null);
      emit();
    },
    endGroup() {
      history.endGroup();
    },
    preview(look) {
      if (look === preview) return;
      preview = look;
      emit();
    },
    undo() {
      preview = null;
      if (history.undo()) emit();
    },
    redo() {
      preview = null;
      if (history.redo()) emit();
    },
    canUndo: () => history.canUndo(),
    canRedo: () => history.canRedo(),
    undoLabel: () => history.undoLabel(),
    redoLabel: () => history.redoLabel(),
    dirty: () => history.depth() > 0 || history.trimmed(),
    touched() {
      const d = history.present();
      const list = d.members[at(d)]?.touched ?? NO_MARKS;
      if (!touchedCache || touchedCache.list !== list) touchedCache = { list, set: new Set(list) };
      return touchedCache.set;
    },
    current() {
      const d = history.present();
      const m = d.members[at(d)];
      const look = preview ?? m.look;
      const wearing: Wearing = { occasion: d.view.occasion, outfit: d.view.outfit };
      if (!cache || cache.look !== look || cache.occasion !== wearing.occasion || cache.outfit !== wearing.outfit) {
        cache = { look, occasion: wearing.occasion, outfit: wearing.outfit, render: project(look, wearing) };
      }
      return { look, wearing, render: cache.render };
    },
    subscribe(fn) {
      subs.add(fn);
      return () => {
        subs.delete(fn);
      };
    },
    commit: () => history.present().members.map((m) => validated(structuredClone(m))),
  };
  return session;
}
