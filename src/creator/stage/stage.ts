/**
 * The creator's stage: its own studio scene drawn with the game's renderer, one figure on a
 * turntable (drag to turn, wheel to zoom, eased framings), poses, and — when asked — sculpt drags
 * and hotspots. Figures are built with the game's staged build (`figureSteps`) through a pump that
 * keeps the old figure on screen until the new one is ready; colour-only changes repaint in place.
 */
import * as THREE from "three";
import { REST_JAW, lieSupport, poseFigure, seatFigure, swingFigure, walkRate } from "../../view/character";
import { FACE_MOVES, figureSteps, forgetBuilds, lastBuild, type Figure } from "../../view/figure/build";
import { previewShape } from "../../view/figure/preview";
import { BONE } from "../../view/figure/body";
import { changeStage } from "../../sim/look/stages";
import { LIVE_FAST } from "../../sim/look/support";
import type { RenderLook } from "../../sim/look/render";
import type { Framing } from "../../sim/look/types";
import type { HotRegion, Pose, RegionId, Stage } from "../contracts";
import { FRAMINGS } from "../framing";
import { HOT_PLACES, REGION, type Axes } from "../regions";
import { createHighlight } from "./highlight";
import { createDwell, pickHot } from "./hotspots";
import { createStudio } from "./lighting";
import { createPump } from "./pump";
import { cursorFor, pickRegion, startDrag, type Pick, type SculptDrag } from "./sculpt";
import { createTurntable } from "./turntable";

/** A build running longer than this shows "fitting…". */
export const FITTING_AFTER = 150;
/** The figure's hair meshes (build.ts names them). */
const HAIR_PARTS = ["hair", "hair-locks", "hair-fringe"] as const;
/** Pixels a press may travel and still be a click. */
const CLICK_SLOP = 5;

/** The stage, with what the creator's own glue needs beyond the contract. */
export type CreatorStage = Stage & {
  /** The axes of the region under the cursor in sculpt mode (null when none). */
  sculptAxes(): Axes | null;
  /** The figure on screen (null until the first build is done). */
  figure(): Figure | null;
  /** What the stage shows now, once built. */
  shown(): RenderLook | null;
  /** Turn the figure back to face the camera (key F). */
  front(): void;
};

type Defaults = Record<"hips" | "chest" | "head" | "knee" | "foot" | "hand", [number, number, number]>;
const AIM_DEFAULT: Defaults = {
  hips: [0, 0.92, 0], chest: [0, 1.3, 0], head: [0, 1.62, 0], knee: [0, 0.5, 0], foot: [0, 0.1, 0.05], hand: [-0.25, 0.85, 0],
};

const _v = new THREE.Vector3();
const _w = new THREE.Vector3();

function aimOf(figure: Figure | null, framing: Framing): [number, number, number] {
  const spec = FRAMINGS[framing];
  if (spec.height !== undefined) return [0, spec.height, 0];
  if (!figure) return AIM_DEFAULT[spec.aim];
  const at = (i: number) => figure.bones[i].getWorldPosition(_v);
  switch (spec.aim) {
    case "chest": {
      const p = at(BONE.chest);
      return [p.x, p.y + 0.02, p.z];
    }
    case "head": {
      // The face's middle is above the head joint (which sits at the top of the neck).
      _w.set(0, 0.09, 0.02);
      figure.bones[BONE.head].localToWorld(_w);
      return [_w.x, _w.y, _w.z];
    }
    case "knee": {
      const a = at(BONE.shinL).clone();
      const b = at(BONE.shinR);
      return [(a.x + b.x) / 2, (a.y + b.y) / 2, (a.z + b.z) / 2];
    }
    case "foot": {
      const a = at(BONE.footL).clone();
      const b = at(BONE.footR);
      return [(a.x + b.x) / 2, Math.max(0.06, (a.y + b.y) / 2 - 0.02), (a.z + b.z) / 2 + 0.04];
    }
    case "hand": {
      const p = at(BONE.handR);
      return [p.x, p.y - 0.04, p.z];
    }
    default:
      return AIM_DEFAULT[spec.aim];
  }
}

const _hairBox = new THREE.Box3();
const _bodyBox = new THREE.Box3();

/**
 * Does the figure's hair stay near its body (in the figure's own frame)? Hair hangs below the
 * shoulders and stands a little off the head, never a metre away or through the floor.
 */
export function hairInBounds(fig: Figure): boolean {
  const body = fig.group.getObjectByName("body");
  if (!body) return true;
  const parent = fig.group.parent;
  parent?.remove(fig.group);
  fig.group.updateMatrixWorld(true);
  _bodyBox.setFromObject(body);
  let ok = true;
  for (const name of HAIR_PARTS) {
    const part = fig.group.getObjectByName(name);
    if (!part) continue;
    _hairBox.setFromObject(part);
    if (_hairBox.isEmpty()) continue;
    const margin = 0.35 * fig.group.scale.y;
    if (![_hairBox.min.x, _hairBox.min.y, _hairBox.min.z, _hairBox.max.x, _hairBox.max.y, _hairBox.max.z].every(Number.isFinite)
      || _hairBox.min.y < Math.max(0, _bodyBox.min.y) + 0.02
      || _hairBox.max.y > _bodyBox.max.y + margin
      || _hairBox.min.x < _bodyBox.min.x - margin || _hairBox.max.x > _bodyBox.max.x + margin
      || _hairBox.min.z < _bodyBox.min.z - margin || _hairBox.max.z > _bodyBox.max.z + margin) ok = false;
  }
  parent?.add(fig.group);
  return ok;
}

export function createStage(renderer: THREE.WebGLRenderer, host: HTMLElement): CreatorStage {
  /** Looks already built a second time after a hair bounds failure (never loop). */
  const rebuiltFor = new WeakSet<RenderLook>();
  const canvas = renderer.domElement;
  // The canvas moves into the stage's host while the creator is open, and back afterwards.
  const home = { parent: canvas.parentElement, next: canvas.nextSibling };
  const before = { size: renderer.getSize(new THREE.Vector2()), cursor: canvas.style.cursor, touch: canvas.style.touchAction };
  host.appendChild(canvas);
  canvas.style.touchAction = "none";

  const studio = createStudio(renderer);
  const camera = new THREE.PerspectiveCamera(28, 1, 0.05, 80);
  const wrapper = new THREE.Group();
  wrapper.name = "figure";
  studio.stand.add(wrapper);
  const highlight = createHighlight();
  studio.scene.add(highlight.object);
  const turntable = createTurntable("full");

  const fittingNote = document.createElement("div");
  fittingNote.className = "creator-fitting";
  fittingNote.setAttribute("role", "status");
  fittingNote.textContent = "Fitting…";
  fittingNote.hidden = true;
  Object.assign(fittingNote.style, {
    position: "absolute", left: "50%", bottom: "18%", transform: "translateX(-50%)", padding: "6px 14px",
    borderRadius: "999px", background: "rgba(40, 30, 24, 0.62)", color: "#f7efe4", font: "600 13px system-ui, sans-serif",
    pointerEvents: "none", zIndex: "1",
  } satisfies Partial<CSSStyleDeclaration>);
  if (getComputedStyle(host).position === "static") host.style.position = "relative";
  host.appendChild(fittingNote);

  let figure: Figure | null = null;
  let shown: RenderLook | null = null;
  let requested: RenderLook | null = null;
  let pose: Pose = "stand";
  let phase = 0;
  let blinkIn = 2.4;
  let blinkHold = 0;
  let sculpt: { on: boolean; scope: "body" | "face" } = { on: false, scope: "body" };
  let hover: Pick | null = null;
  let hoverHot: HotRegion | null = null;
  let drag: { kind: "turn"; x: number; y: number; travel: number; id: number } | { kind: "sculpt"; drag: SculptDrag; last: { h: number; v: number }; id: number } | null = null;
  let snapped = false;
  let frameMs = 16;
  let raf = 0;
  let last = performance.now();
  let disposed = false;
  /** The shape the shell wants shown live (null: none), and the one the figure on screen is morphed to. */
  let morphWanted: RenderLook | null = null;
  let morphed: RenderLook | null = null;

  const pump = createPump<RenderLook, Figure>({
    start: (look) => figureSteps(look),
    // (Builds get about as much time as drawing takes, so a slow renderer still builds.)
    budget: () => Math.min(400, Math.max(20, frameMs)),
    ready(next, look) {
      if (disposed) {
        next.dispose();
        return;
      }
      console.debug(`creator figure built in ${lastBuild.total} ms`, JSON.stringify(lastBuild));
      if (!hairInBounds(next) && !rebuiltFor.has(look)) {
        // A hair fit from a stale cache once ran a pole through the floor: drop the caches and
        // build this look again from scratch (once), keeping the old figure on screen meanwhile.
        console.warn("creator: hair outside the figure's bounds; building again without caches");
        rebuiltFor.add(look);
        next.dispose();
        forgetBuilds();
        const again = { ...look };
        rebuiltFor.add(again);
        pump.request(again);
        return;
      }
      if (figure) {
        wrapper.remove(figure.group);
        figure.dispose();
      }
      figure = next;
      wrapper.add(next.group);
      next.group.traverse((obj) => {
        const mesh = obj as THREE.Mesh;
        if (mesh.isMesh) {
          mesh.castShadow = true;
          mesh.receiveShadow = true;
        }
      });
      shown = look;
      morphed = null;
      if (requested && requested !== look) {
        // A change that arrived during the build and only needs a repaint or new jewellery.
        const st = changeStage(look, requested);
        if ((st === "colour" && next.recolor(requested)) || (st === "jewel" && next.dress(requested))) shown = requested;
      }
      // The waiting request (show() queued it while this build ran) needs no build of its own when
      // the figure now shows it: repainted or re-dressed just above, or the very look just built.
      // (Building it again cost a whole build, about 2.5 s on software GL.)
      const waiting = pump.queue().waiting;
      if (waiting && (waiting === shown || changeStage(shown, waiting) === null)) pump.drop(waiting);
    },
  });

  /** Bring the figure on screen in line with the newest request without a build, when it can be. */
  function fastPath(fig: Figure, from: RenderLook, render: RenderLook, hint?: "instant" | "fit"): boolean {
    const st = changeStage(from, render);
    if (st === null) return true;
    if (st === "colour" || (hint === "instant" && LIVE_FAST.has(st))) {
      if (fig.recolor(render)) return true;
    }
    if (st === "jewel" || st === "colour") return fig.dress(render);
    return false;
  }

  const screen = () => ({ width: canvas.clientWidth || host.clientWidth || 1, height: canvas.clientHeight || host.clientHeight || 1 });

  function resize(): void {
    const w = Math.max(1, host.clientWidth), h = Math.max(1, host.clientHeight);
    renderer.setSize(w, h);
    camera.aspect = w / h;
    camera.updateProjectionMatrix();
  }
  const observer = typeof ResizeObserver !== "undefined" ? new ResizeObserver(resize) : null;
  observer?.observe(host);
  window.addEventListener("resize", resize);
  resize();

  // ── pointer ──
  const local = (event: PointerEvent | WheelEvent) => {
    const rect = canvas.getBoundingClientRect();
    return { x: event.clientX - rect.left, y: event.clientY - rect.top };
  };

  function setHover(pick: Pick | null): void {
    const changed = pick?.region !== hover?.region || pick?.axes.h !== hover?.axes.h || pick?.axes.v !== hover?.axes.v;
    hover = pick;
    canvas.style.cursor = pick ? cursorFor(pick.axes) : sculpt.on ? "default" : "grab";
    if (changed) stage.onHover?.(pick?.region ?? null, pick?.axes ?? null);
  }

  const dwell = createDwell((hot, at) => stage.onHotspot?.(hot, at));

  function onDown(event: PointerEvent): void {
    if (event.button !== 0 && event.pointerType === "mouse") return;
    const { x, y } = local(event);
    canvas.setPointerCapture?.(event.pointerId);
    if (sculpt.on && figure) {
      const pick = pickRegion(figure, camera, screen(), x, y, sculpt.scope, shown?.frame ?? "feminine");
      if (pick) {
        setHover(pick);
        if (event.altKey) {
          // Alt-click: put the region back (NaN deltas on "end" mean reset).
          stage.onSculpt?.(pick.region, { h: 0, v: 0 }, "start");
          stage.onSculpt?.(pick.region, { h: Number.NaN, v: Number.NaN }, "end");
          return;
        }
        drag = { kind: "sculpt", drag: startDrag(pick, x, y), last: { h: 0, v: 0 }, id: event.pointerId };
        stage.onSculpt?.(pick.region, { h: 0, v: 0 }, "start");
        return;
      }
    }
    drag = { kind: "turn", x, y, travel: 0, id: event.pointerId };
    canvas.style.cursor = "grabbing";
  }

  function onMove(event: PointerEvent): void {
    const { x, y } = local(event);
    if (drag?.kind === "turn") {
      turntable.drag(x - drag.x);
      drag.travel += Math.hypot(x - drag.x, y - drag.y);
      drag.x = x;
      drag.y = y;
      return;
    }
    if (drag?.kind === "sculpt") {
      drag.last = drag.drag.move(x, y);
      stage.onSculpt?.(drag.drag.pick.region, drag.last, "move");
      return;
    }
    if (!figure) return;
    if (sculpt.on) {
      setHover(pickRegion(figure, camera, screen(), x, y, sculpt.scope, shown?.frame ?? "feminine"));
    } else {
      const hit = pickHot(figure, camera, screen(), x, y);
      hoverHot = hit?.hot ?? null;
      dwell.hover(hit, performance.now());
      canvas.style.cursor = "grab";
    }
  }

  function onUp(event: PointerEvent): void {
    if (!drag || drag.id !== event.pointerId) return;
    const was = drag;
    drag = null;
    canvas.releasePointerCapture?.(event.pointerId);
    if (was.kind === "sculpt") {
      stage.onSculpt?.(was.drag.pick.region, was.last, "end");
      return;
    }
    canvas.style.cursor = sculpt.on ? "default" : "grab";
    if (was.travel <= CLICK_SLOP && !sculpt.on && figure) {
      const { x, y } = local(event);
      const hit = pickHot(figure, camera, screen(), x, y);
      if (hit) stage.onHotspot?.(hit.hot, hit.at);
    }
  }

  function onLeave(): void {
    if (drag) return;
    setHover(null);
    hoverHot = null;
    dwell.reset();
  }

  function onWheel(event: WheelEvent): void {
    event.preventDefault();
    turntable.zoom(event.deltaY);
  }

  canvas.addEventListener("pointerdown", onDown);
  canvas.addEventListener("pointermove", onMove);
  canvas.addEventListener("pointerup", onUp);
  canvas.addEventListener("pointercancel", onUp);
  canvas.addEventListener("pointerleave", onLeave);
  canvas.addEventListener("wheel", onWheel, { passive: false });
  canvas.style.cursor = "grab";

  /** The top of the studio's lying bench (lighting.ts). */
  const BENCH_TOP = 0.5;

  // ── each frame ──
  function animate(fig: Figure, dt: number): void {
    // Lying down is the game's sleep pose: it lays the body on its back about the hips itself,
    // so the wrapper only turns it along the bench and sets the hips and heels on the bench top
    // (as a bed does in play). Pitching the wrapper as well turned the body over.
    const bodyPose = pose === "stand" ? "idle" : pose === "lie" ? "sleep" : pose;
    if (pose === "walk") phase += dt * walkRate(fig, 1.1);
    else phase += dt;
    poseFigure(fig, bodyPose, phase, pose === "walk" ? 0.5 : 0, 0);
    studio.stool.visible = pose === "sit";
    studio.bench.visible = pose === "lie";
    if (pose === "sit") {
      seatFigure(fig, 0.46);
      wrapper.rotation.set(0, turntable.yaw(), 0);
      wrapper.position.set(0, 0, -0.12);
      studio.stool.position.set(0, 0, 0);
    } else if (pose === "lie") {
      const turn = turntable.yaw() + Math.PI / 2;
      wrapper.rotation.set(0, turn, 0);
      wrapper.position.set(0, 0, 0);
      wrapper.updateMatrixWorld(true);
      const support = lieSupport(fig);
      const cos = Math.cos(turn);
      const sin = Math.sin(turn);
      // The hips over the middle of the bench, the seat and heels on its top.
      wrapper.position.set(-(support.hipX * cos + support.hipZ * sin), BENCH_TOP - support.y, -(-support.hipX * sin + support.hipZ * cos));
      studio.bench.rotation.y = turn;
    } else {
      wrapper.rotation.set(0, turntable.yaw(), 0);
      wrapper.position.set(0, 0, 0);
    }
    for (const move of FACE_MOVES) fig.express(move, move === "jaw" ? REST_JAW : move === "smile" ? 0.15 : 0);
    blinkIn -= dt;
    let closed = 0;
    if (blinkIn <= 0) {
      blinkHold += dt;
      closed = 1;
      if (blinkHold > 0.12) {
        blinkIn = 2.2 + Math.random() * 3;
        blinkHold = 0;
      }
    }
    fig.blink(closed);
    fig.gaze(0, 0);
    swingFigure(fig, wrapper, turntable.yaw(), dt);
  }

  function frame(now: number): void {
    if (disposed) return;
    raf = requestAnimationFrame(frame);
    const dt = Math.min(0.1, Math.max(0, (now - last) / 1000));
    last = now;
    pump.step();
    if (figure) {
      if (morphWanted && morphWanted !== morphed) {
        if (previewShape(figure, morphWanted)) morphed = morphWanted;
      } else if (!morphWanted && morphed) {
        const q = pump.queue();
        if (!q.running && !q.waiting) {
          previewShape(figure, null);
          morphed = null;
        }
      }
      animate(figure, dt);
      // (Seeing to the ears, long hair would hide them: it is set aside while the ear framing is on.)
      const hideHair = turntable.framing() === "ear";
      for (const name of HAIR_PARTS) {
        const part = figure.group.getObjectByName(name);
        if (part) part.visible = !hideHair;
      }
    }
    wrapper.updateMatrixWorld(true);
    const aim = aimOf(figure, turntable.framing());
    const camPose = snapped ? turntable.step(dt, aim) : turntable.snap(aim);
    snapped = true;
    camera.position.set(...camPose.position);
    camera.lookAt(camPose.target[0], camPose.target[1], camPose.target[2]);
    if (figure && sculpt.on && hover) {
      const region = REGION.get(hover.region);
      highlight.show(figure, region ? [{ at: region.at, sides: [1, -1] }] : null);
    } else if (figure && !sculpt.on && hoverHot && !drag) {
      highlight.show(figure, HOT_PLACES.filter((p) => p.hot === hoverHot).map((p) => ({ at: p.at, sides: [1, -1] as const })));
    } else {
      highlight.show(null, null);
    }
    dwell.tick(now);
    fittingNote.hidden = !stage.fitting();
    const t0 = performance.now();
    renderer.setRenderTarget(null);
    renderer.render(studio.scene, camera);
    frameMs = frameMs * 0.8 + (performance.now() - t0) * 0.2;
  }

  const stage: CreatorStage = {
    canvas,
    show(render, hint) {
      if (disposed) return;
      if (requested && render === requested) return;
      requested = render;
      const running = pump.queue();
      // A colour-only change repaints the figure on screen in place, and new jewellery is put on
      // without building the person again (when no build is under way).
      if (figure && shown && !running.running && !running.waiting) {
        if (fastPath(figure, shown, render, hint)) {
          shown = render;
          return;
        }
      }
      pump.request(render);
    },
    previewShape(render) {
      // A live morph of the skin on screen (applied once per frame, so a fast drag costs one morph
      // a frame). Null ends the preview: the morph stays until the rebuilt figure replaces it, or
      // is put back when no build follows.
      morphWanted = render;
    },
    frame(f, profile = false) {
      turntable.setFraming(f, profile);
    },
    turn(delta) {
      turntable.turn(delta);
    },
    pose(p) {
      pose = p;
    },
    fitting() {
      const since = pump.busySince();
      return since !== null && performance.now() - since > FITTING_AFTER;
    },
    setSculpt(on, scope) {
      sculpt = { on, scope };
      setHover(null);
      hoverHot = null;
      dwell.reset();
    },
    onSculpt: null,
    onHover: null,
    onHotspot: null,
    sculptAxes: () => hover?.axes ?? null,
    figure: () => figure,
    shown: () => shown,
    front: () => turntable.front(),
    dispose() {
      if (disposed) return;
      disposed = true;
      cancelAnimationFrame(raf);
      pump.dispose();
      observer?.disconnect();
      window.removeEventListener("resize", resize);
      canvas.removeEventListener("pointerdown", onDown);
      canvas.removeEventListener("pointermove", onMove);
      canvas.removeEventListener("pointerup", onUp);
      canvas.removeEventListener("pointercancel", onUp);
      canvas.removeEventListener("pointerleave", onLeave);
      canvas.removeEventListener("wheel", onWheel);
      if (figure) {
        wrapper.remove(figure.group);
        figure.dispose();
        figure = null;
      }
      highlight.dispose();
      studio.dispose();
      fittingNote.remove();
      canvas.style.cursor = before.cursor;
      canvas.style.touchAction = before.touch;
      if (home.parent) home.parent.insertBefore(canvas, home.next && home.next.parentNode === home.parent ? home.next : null);
      renderer.setSize(before.size.x, before.size.y);
    },
  };
  raf = requestAnimationFrame(frame);
  return stage;
}

export type { RegionId };
