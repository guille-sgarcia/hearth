/**
 * Development harness for the creator UI (not part of the game): open
 * /src/creator/ui/harness.html on the dev server. It runs the real shell against the fake session
 * and stage (src/creator/fakes.ts) with the fixture catalogue, plus a stand-in for the look edits
 * that are still stubs, and draws a rough 2-D figure so changes are visible. `?dev` shows planned
 * items; `?narrow` is just a reminder to resize.
 */
import { fakeLook, fakeMember, fakeRender, fakeSession, fakeStage } from "../fakes";
import type { LookEdit } from "../../sim/look/edit";
import { outfitOf } from "../../sim/look/project";
import type { AccessorySlot, GarmentSlot, Layer, LookV2, Outfit, Pick, Wearing } from "../../sim/look/types";
import type { RenderLook } from "../../sim/look/render";
import type { Session } from "../contracts";
import { FIXTURE_CATALOGUE, FIXTURE_PRESETS } from "./harness-fixture";
import { createShell } from "./shell";

/** Look edits the stubbed editLook cannot do yet, done simply (no invariants beyond full/separates). */
function harnessEdit(look: LookV2, e: LookEdit): LookV2 | null {
  const next: LookV2 = structuredClone(look);
  const p = next.person;
  const find = (at: Wearing): Outfit =>
    next.outfits[at.occasion].find((o) => o.id === at.outfit) ?? next.outfits[at.occasion][0];
  const slotObj = (slot: string, scope: "person" | Wearing): Record<string, Pick | Layer | null | undefined> | null => {
    const at = (scope === "person" ? { occasion: "everyday", outfit: "" } : scope) as Wearing;
    if (["top", "bottom", "full", "shoes", "socks", "tights"].includes(slot)) return find(at).wear as never;
    if (["hat", "glasses", "earL", "earR", "neck", "wristL", "wristR", "ringL", "ringR", "belt"].includes(slot)) return find(at).acc as never;
    if (["earUpL", "earUpR", "noseL", "noseR", "septum", "browL", "browR", "lip"].includes(slot)) return p.piercings as never;
    if (["shadow", "liner", "blush", "lips", "contour", "paint", "nails"].includes(slot)) {
      if (scope === "person") return p.makeup as never;
      const o = find(scope as Wearing);
      o.makeup ??= {};
      return o.makeup as never;
    }
    if (["freckles", "moles", "beautyMark", "birthmark", "lines", "underEye", "scar"].includes(slot)) return p.details as never;
    if (slot === "hair") return { hair: scope === "person" ? p.hair : find(scope as Wearing).hair ?? p.hair } as never;
    if (slot === "brows") return { brows: p.brows } as never;
    if (slot === "facialHair") return { facialHair: p.facialHair } as never;
    return null;
  };
  switch (e.k) {
    case "wear": {
      const o = find(e.at);
      const slot: GarmentSlot = e.slot;
      if (e.pick) o.wear[slot] = e.pick; else delete o.wear[slot];
      if (slot === "full" && e.pick) { delete o.wear.top; delete o.wear.bottom; }
      if ((slot === "top" || slot === "bottom") && e.pick && o.wear.full) {
        delete o.wear.full;
        const other = slot === "top" ? "bottom" : "top";
        o.wear[other] = e.remembered?.[other] ?? { id: other === "top" ? "top.tee" : "bottom.jeans" };
      }
      return next;
    }
    case "acc": {
      const targets = e.everywhere ? Object.values(next.outfits).flat() : [find(e.at)];
      for (const o of targets) { const s: AccessorySlot = e.slot; if (e.pick) o.acc[s] = structuredClone(e.pick); else delete o.acc[s]; }
      return next;
    }
    case "piercing": if (e.pick) p.piercings[e.slot] = e.pick; else delete p.piercings[e.slot]; return next;
    case "hair": if (e.scope === "person") { if (e.pick) p.hair = e.pick; } else { const o = find(e.scope); if (e.pick) o.hair = e.pick; else delete o.hair; } return next;
    case "brows": if (e.pick) p.brows = { ...e.pick, follow: p.brows.follow }; if (e.follow !== undefined) p.brows.follow = e.follow; return next;
    case "facialHair": p.facialHair = e.pick; return next;
    case "makeup": {
      if (e.scope === "person") { if (e.value) p.makeup[e.layer] = e.value; else delete p.makeup[e.layer]; } else { const o = find(e.scope); o.makeup ??= {}; o.makeup[e.layer] = e.value; }
      return next;
    }
    case "detail": if (e.value) p.details[e.slot] = e.value; else delete p.details[e.slot]; return next;
    case "tattoo": if (e.value) p.tattoos[e.zone] = e.value; else delete p.tattoos[e.zone]; return next;
    case "colour": case "variant": case "amount": {
      const obj = slotObj(e.at.slot, e.at.scope);
      const pick = obj?.[e.at.slot] as Pick | Layer | undefined;
      if (!pick) return next;
      if (e.k === "colour") pick.c = { ...pick.c, [e.channel]: e.hex };
      else if (e.k === "variant") pick.v = { ...pick.v, [e.axis]: e.option };
      else (pick as Layer).amount = e.amount;
      return next;
    }
    case "outfitAdd": {
      const list = next.outfits[e.occasion];
      if (list.length >= 5) return next;
      const src = e.from === "copy" ? list.find((o) => o.id === e.source) ?? list[0] : list[0];
      let n = list.length + 1;
      while (list.some((o) => o.id === `${e.occasion}-${n}`)) n++;
      const copy: Outfit = { ...structuredClone(src), id: `${e.occasion}-${n}` };
      delete copy.name;
      if (e.from === "default") copy.acc = {};
      list.push(copy);
      return next;
    }
    case "outfitRemove": { const list = next.outfits[e.occasion]; if (list.length > 1) next.outfits[e.occasion] = list.filter((o) => o.id !== e.id); return next; }
    case "outfitMove": {
      const list = next.outfits[e.occasion];
      const i = list.findIndex((o) => o.id === e.id);
      if (i >= 0) { const [o] = list.splice(i, 1); list.splice(e.to, 0, o); }
      return next;
    }
    case "outfitRename": { const o = next.outfits[e.occasion].find((x) => x.id === e.id); if (o) o.name = e.name || undefined; return next; }
    case "outfitPut": {
      const list = next.outfits[e.occasion];
      const i = e.replace ? list.findIndex((o) => o.id === e.replace) : -1;
      if (i >= 0) list[i] = { ...structuredClone(e.outfit), id: list[i].id }; else if (list.length < 5) list.push({ ...structuredClone(e.outfit), id: `${e.occasion}-${list.length + 1}` });
      return next;
    }
    case "styled": {
      if (e.styled.hair) p.hair = e.styled.hair;
      if (e.styled.hairColor) p.hairColor = e.styled.hairColor;
      for (const [occ, o] of Object.entries(e.styled.outfits)) {
        const list = next.outfits[occ as keyof LookV2["outfits"]];
        list[0] = { ...structuredClone(o), id: list[0].id };
      }
      return next;
    }
    default: return null;
  }
}

/** The fake session, with the stand-in edits above for whatever editLook cannot do yet. */
function harnessSession(): Session {
  const params = new URLSearchParams(location.search);
  const members = [fakeMember("Ada", "Marsh", "feminine")];
  if (params.has("family")) members.push(fakeMember("Ben", "Marsh", "masculine"), { ...fakeMember("Cleo", "Marsh", "feminine"), agentId: "c" });
  const s = fakeSession(members);
  const base = s.dispatch.bind(s);
  s.dispatch = (op, group) => {
    if (op.t === "edit" && op.edit.k !== "replace") {
      const d = s.draft();
      const m = d.members[d.view.member];
      let handled: LookV2 | null = null;
      try {
        handled = harnessEdit(m.look, op.edit);
      } catch (err) {
        console.warn("harness edit failed", err);
      }
      if (handled && !["shape", "shapes", "skin", "eyes", "hairColor"].includes(op.edit.k)) {
        base({ t: "edit", edit: { k: "replace", look: handled } }, group);
        return;
      }
    }
    if (op.t === "member" && op.op === "add" && !op.look) { base({ ...op, look: fakeLook(Math.random() < 0.5 ? "feminine" : "masculine") }, group); return; }
    base(op, group);
  };
  return s;
}

/** The fake render plus clothes, hair and colours from the fixture catalogue (wornLook is still a stub). */
function harnessRender(look: LookV2, wearing: Wearing): RenderLook {
  const out = { ...fakeRender(look, wearing) } as Record<string, unknown>;
  const o = outfitOf(look, wearing);
  const picks: Pick[] = [...Object.values(o.wear), ...Object.values(o.acc), o.hair ?? look.person.hair].filter((x): x is Pick => !!x);
  for (const pick of picks) {
    const it = FIXTURE_CATALOGUE.byId.get(pick.id);
    if (!it) continue;
    Object.assign(out, it.wear);
    for (const axis of it.variants ?? []) Object.assign(out, axis.options.find((x) => x.id === (pick.v?.[axis.id] ?? axis.default))?.wear ?? {});
    for (const ch of it.channels) out[ch.key] = pick.c?.[ch.id] ?? ch.default;
  }
  if (!o.wear.full && out.topStyle === "dress") out.topStyle = "tee";
  return out as RenderLook;
}

/** A rough 2-D stand-in for the 3-D figure, so the harness shows changes. */
function drawFigure(canvas: HTMLCanvasElement, r: RenderLook, look: LookV2 | null): void {
  const dpr = Math.min(2, window.devicePixelRatio || 1);
  const w = canvas.clientWidth, h = canvas.clientHeight;
  if (!w || !h) return;
  canvas.width = w * dpr; canvas.height = h * dpr;
  const g = canvas.getContext("2d");
  if (!g) return;
  g.setTransform(dpr, 0, 0, dpr, 0, 0);
  g.clearRect(0, 0, w, h);
  const s = (h * 0.78) / 180 * (0.9 + r.height * 0.2);
  const cx = w / 2, foot = h * 0.88;
  const fat = r.weight, mus = r.muscle, fem = r.frame === "feminine";
  const shoulder = (16 + mus * 6 + r.shoulders * 6 + (fem ? 0 : 3)) * s;
  const waist = (10 + fat * 8 + r.waist * 4 - (fem ? 2 : 0)) * s;
  const hip = (13 + fat * 7 + r.hips * 4 + (fem ? 3 : 0)) * s;
  const y = (v: number): number => foot - v * s;
  g.fillStyle = r.skin;
  g.beginPath(); g.ellipse(cx, y(160), 11 * s, 13 * s, 0, 0, Math.PI * 2); g.fill();     // head
  g.fillRect(cx - 4 * s, y(148), 8 * s, 8 * s);                                         // neck
  // arms
  g.strokeStyle = r.skin; g.lineCap = "round"; g.lineWidth = (6 + mus * 3 + fat * 3) * s;
  g.beginPath(); g.moveTo(cx - shoulder + 3 * s, y(138)); g.lineTo(cx - shoulder - 4 * s, y(80)); g.stroke();
  g.beginPath(); g.moveTo(cx + shoulder - 3 * s, y(138)); g.lineTo(cx + shoulder + 4 * s, y(80)); g.stroke();
  // legs
  g.lineWidth = (9 + fat * 5 + mus * 2) * s; g.strokeStyle = r.bottom;
  const shortLegs = ["shorts", "mini"].includes(r.bottomStyle) || r.topStyle === "dress";
  for (const d of [-1, 1]) {
    g.beginPath(); g.moveTo(cx + d * hip * 0.5, y(88)); g.lineTo(cx + d * hip * 0.45, y(shortLegs ? 62 : 8)); g.stroke();
    if (shortLegs) { g.strokeStyle = r.skin; g.beginPath(); g.moveTo(cx + d * hip * 0.45, y(62)); g.lineTo(cx + d * hip * 0.42, y(8)); g.stroke(); g.strokeStyle = r.bottom; }
  }
  // torso / top
  g.fillStyle = r.top;
  g.beginPath();
  g.moveTo(cx - shoulder, y(142)); g.lineTo(cx + shoulder, y(142));
  g.quadraticCurveTo(cx + waist + 2 * s, y(112), cx + hip, y(r.topStyle === "dress" ? 50 : 86));
  g.lineTo(cx - hip, y(r.topStyle === "dress" ? 50 : 86));
  g.quadraticCurveTo(cx - waist - 2 * s, y(112), cx - shoulder, y(142));
  g.fill();
  if (r.print !== "none") { g.fillStyle = r.topAccent; for (let i = 0; i < 5; i++) g.fillRect(cx - waist, y(132 - i * 9), waist * 2, 2.5 * s); }
  // shoes
  g.fillStyle = r.shoeStyle === "barefoot" ? r.skin : r.shoes;
  for (const d of [-1, 1]) { g.beginPath(); g.ellipse(cx + d * hip * 0.45 + d * 3 * s, y(4), 8 * s, 4 * s, 0, 0, Math.PI * 2); g.fill(); }
  // hair
  if (r.hair !== "bald") {
    g.fillStyle = r.hairColor;
    g.beginPath(); g.ellipse(cx, y(166), 12.5 * s, 9 * s, 0, Math.PI, 0); g.fill();
    if (["long", "waves", "curls"].includes(r.hair)) g.fillRect(cx - 12.5 * s, y(166), 5 * s, 28 * s), g.fillRect(cx + 7.5 * s, y(166), 5 * s, 28 * s);
    if (r.hair === "bob") g.fillRect(cx - 12.5 * s, y(166), 25 * s, 6 * s);
  }
  // earrings / necklace from the look (the fake render does not project accessories)
  if (look) {
    const o = outfitOf(look, session.current().wearing);
    if (o.acc.neck) { g.strokeStyle = "#d4b26a"; g.lineWidth = 1.5 * s; g.beginPath(); g.arc(cx, y(146), 7 * s, 0.2, Math.PI - 0.2); g.stroke(); }
  }
}

const session = harnessSession();
const stage = fakeStage();
let fitUntil = 0;
const realShow = stage.show.bind(stage);
stage.show = (render, hint) => {
  realShow(render, hint);
  fitUntil = performance.now() + 450;
  setTimeout(() => { const c = session.current(); drawFigure(stage.canvas, harnessRender(c.look, c.wearing), c.look); }, 300);
};
stage.fitting = () => performance.now() < fitUntil;
stage.previewShape = (render) => { if (render) { const c = session.current(); drawFigure(stage.canvas, { ...harnessRender(c.look, c.wearing), weight: render.weight, muscle: render.muscle, height: render.height }, null); } };
stage.canvas.addEventListener("click", (e) => {
  const r = stage.canvas.getBoundingClientRect();
  const fy = (e.clientY - r.top) / r.height;
  const hot = fy < 0.25 ? "head" : fy < 0.5 ? "torso" : fy < 0.8 ? "legs" : "feet";
  stage.onHotspot?.(hot, { x: e.clientX - r.left, y: e.clientY - r.top });
});
new ResizeObserver(() => { const c = session.current(); drawFigure(stage.canvas, harnessRender(c.look, c.wearing), c.look); }).observe(stage.canvas);

const dev = new URLSearchParams(location.search).has("dev");
const shell = createShell({
  session, stage, library: (() => { try { return localStorage; } catch { return null; } })(),
  onExit(commit) {
    const note = document.createElement("p");
    note.className = "harness-exit";
    note.textContent = commit ? `Done: ${JSON.stringify(session.commit().map((m) => m.first))}` : "Cancelled";
    shell.dispose();
    document.body.append(note);
  },
}, { catalogue: FIXTURE_CATALOGUE, presets: FIXTURE_PRESETS, dev });
(window as unknown as { creator: unknown }).creator = { session, stage, shell };
// the fake render ignores clothes, so redraw on every change too
session.subscribe(() => setTimeout(() => { const c = session.current(); drawFigure(stage.canvas, harnessRender(c.look, c.wearing), c.look); }, 30));
