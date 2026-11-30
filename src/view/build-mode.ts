import * as THREE from "three";
import { buildShelf, type ShelfEntry } from "../building/catalog.ts";
import { furniturePrice, openingPrice, pathPrice, railPrice, roofPrice, stairPrice, wallPrice, MARKS } from "../building/cost.ts";
import { hitWall, openingAt, roofAt, roomAt, snap, stairAt, furnitureAt, type Ray } from "../building/edit.ts";
import { cityToLocal } from "../building/geom.ts";
import {
  cloneModel,
  type FloorFinish,
  type HouseholdModel,
  type InteriorFinish,
  type Opening,
  type PieceFinish,
  type RoofForm,
  type Vec2,
} from "../building/model.ts";
import { applyEdit, redoEdit, undoEdit } from "../building/play.ts";
import {
  tryAddPath,
  tryAddRail,
  tryAddTerrain,
  tryClaimAddress,
  tryCopyRoom,
  tryJoinNeighbors,
  tryMoveFurniture,
  tryMoveOpeningAlong,
  tryMoveStair,
  tryMoveWallEnd,
  trySetChimney,
  trySetDormer,
  trySetFoundation,
  trySetInterior,
  trySetPieceFinish,
  trySetPlant,
  tryTurnFurniture,
  tryTurnStair,
} from "../building/revise.ts";
import { BuildingSession } from "../building/session.ts";
import { coverClosedRooms, raiseForStair } from "../building/stories.ts";
import { tryAddFurniture, tryAddOpening, tryAddRoof, tryAddRoom, tryAddStair, tryAddWall, tryRemoveFurniture, tryRemoveOpening, tryRemoveRoof, tryRemoveStair, tryRemoveWall, trySetExterior, trySetFloor, trySetRoofCovering, trySetRoofForm } from "../building/validate.ts";
import { addressRefusal, onSharedLane, publishHousehold, pursePort, toCity, adoptStructure } from "../sim/build-life";
import { insideClosedHouse } from "../sim/layout";
import type { World } from "../sim/types";

type HandId = "move" | "wall" | "room" | "sample" | "finish" | "clear" | "turn";
type Sample =
  | { kind: "floor"; floor: FloorFinish; label: string; color: string }
  | { kind: "exterior"; exterior: (typeof EXTERIORS)[number]; label: string; color: string }
  | { kind: "interior"; interior: InteriorFinish; label: string; color: string }
  | { kind: "piece"; finish: PieceFinish; label: string; color: string };

const HANDS: { id: HandId; label: string }[] = [
  { id: "move", label: "Move" },
  { id: "wall", label: "Draw wall" },
  { id: "room", label: "Draw room" },
  { id: "sample", label: "Sample" },
  { id: "finish", label: "Finish" },
  { id: "clear", label: "Clear" },
  { id: "turn", label: "Turn" },
];

const CATALOG = [
  { id: "shell", label: "Shell" },
  { id: "openings", label: "Openings" },
  { id: "cover", label: "Cover" },
  { id: "yard", label: "Yard" },
  { id: "lane", label: "Lane" },
  { id: "pieces", label: "Pieces" },
] as const;

const ICON: Record<string, string> = {
  move: `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 3v18M3 12h18M7 7l5-4 5 4M7 17l5 4 5-4" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round"/></svg>`,
  wall: `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 16 12 6l8 10" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linejoin="round"/><path d="M7 16h10" stroke="currentColor" stroke-width="1.7" stroke-linecap="round"/></svg>`,
  room: `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M5 8h14v10H5z" fill="none" stroke="currentColor" stroke-width="1.7"/></svg>`,
  sample: `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M9 4h4l1 6 4 8a4 4 0 0 1-7 0L9 10z" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linejoin="round"/></svg>`,
  finish: `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M5 16c4-1 6-6 8-8 1 3 3 4 6 4-2 4-6 6-10 6H5z" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linejoin="round"/></svg>`,
  clear: `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M5 16 14 5l5 4-9 11H5zM4 19h8" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linejoin="round"/></svg>`,
  turn: `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M7 8a6 6 0 1 1-1 6" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round"/><path d="M7 4v4h4" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linejoin="round"/></svg>`,
  undo: `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M8 8H4v4" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linejoin="round"/><path d="M5 11a7 7 0 1 0 2-5" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round"/></svg>`,
  redo: `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M16 8h4v4" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linejoin="round"/><path d="M19 11a7 7 0 1 1-2-5" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round"/></svg>`,
  up: `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M6 14l6-6 6 6" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round"/></svg>`,
  down: `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M6 10l6 6 6-6" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round"/></svg>`,
  camera: `<svg viewBox="0 0 24 24" aria-hidden="true"><rect x="4" y="7" width="16" height="11" rx="2" fill="none" stroke="currentColor" stroke-width="1.7"/><path d="M9 7l1.5-2h3L15 7" fill="none" stroke="currentColor" stroke-width="1.7"/></svg>`,
  shell: `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 18V10l8-6 8 6v8H4z" fill="none" stroke="currentColor" stroke-width="1.6"/></svg>`,
  openings: `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M8 4h8v16H8zM8 12h8" fill="none" stroke="currentColor" stroke-width="1.6"/></svg>`,
  cover: `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M3 14 12 6l9 8" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linejoin="round"/></svg>`,
  yard: `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 19V9M8 13c0-3 4-6 4-6s4 3 4 6" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round"/></svg>`,
  lane: `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 16c3-6 13-6 16 0" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round"/></svg>`,
  pieces: `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 14h16v4H4zM7 14V9h4v5" fill="none" stroke="currentColor" stroke-width="1.6"/></svg>`,
};

const FLOORS: FloorFinish[] = ["oak", "tile", "painted", "brick"];
const EXTERIORS = ["clapboard", "stone", "timber", "brick"] as const;
const INTERIORS: InteriorFinish[] = ["plaster", "limewash", "paper", "board"];
const CLOTHS: PieceFinish[] = ["oak", "walnut", "cloth", "paint"];
const ROOF_FORMS: RoofForm[] = ["gable", "shed", "hip"];
const GROUND = ["rise", "dip", "terrace"] as const;

export type BuildMode = {
  root: HTMLElement;
  active: () => boolean;
  toggle: () => void;
  reload: () => void;
  key: (event: KeyboardEvent) => boolean;
  pointerDown: (event: PointerEvent) => void;
  pointerMove: (event: PointerEvent) => void;
  pointerUp: (event: PointerEvent) => void;
};

export function attachBuildMode(options: {
  world: () => World;
  camera: () => THREE.Camera;
  dom: HTMLElement;
  propStems: readonly string[];
  toast: (text: string) => void;
  onChange: () => void;
  onGlance?: (state: { story: number; walls: "up" | "cut" | "down"; camera: "orbit" | "down" }) => void;
}): BuildMode {
  const root = document.createElement("section");
  root.className = "build-mode";
  root.hidden = true;
  root.innerHTML = `
    <div class="build-bar">
      <div class="build-brand">Build</div>
      <div class="build-tools" role="toolbar" aria-label="Build tools"></div>
      <div class="build-swatch" title="Sampled finish"></div>
      <div class="build-glance" aria-label="Story, walls, and camera">
        <button type="button" data-act="story-down" aria-label="Story down">${ICON.down}</button>
        <span class="build-story">Ground</span>
        <button type="button" data-act="story-up" aria-label="Story up">${ICON.up}</button>
        <button type="button" data-act="walls" aria-label="Walls">Cut</button>
        <button type="button" data-act="camera" aria-label="Lot camera">${ICON.camera}</button>
      </div>
      <p class="build-hint"></p>
    </div>
    <div class="build-catalog">
      <nav class="build-cats" aria-label="Catalog"></nav>
      <div class="build-thumbs"></div>
    </div>`;
  const tools = root.querySelector(".build-tools");
  const hint = root.querySelector(".build-hint");
  const thumbs = root.querySelector(".build-thumbs");
  const cats = root.querySelector(".build-cats");
  const storyLabel = root.querySelector(".build-story");
  const swatch = root.querySelector(".build-swatch");
  if (!(tools instanceof HTMLElement) || !(hint instanceof HTMLElement) || !(thumbs instanceof HTMLElement) || !(cats instanceof HTMLElement) || !(storyLabel instanceof HTMLElement) || !(swatch instanceof HTMLElement)) {
    throw new Error("Build shelf failed");
  }
  const shelf = buildShelf(options.propStems);
  for (const hand of HANDS) {
    const button = document.createElement("button");
    button.type = "button";
    button.dataset.hand = hand.id;
    button.setAttribute("aria-label", hand.label);
    button.innerHTML = ICON[hand.id] ?? "";
    tools.append(button);
  }
  const undoButton = document.createElement("button");
  undoButton.type = "button";
  undoButton.dataset.act = "undo";
  undoButton.setAttribute("aria-label", "Undo");
  undoButton.innerHTML = ICON.undo ?? "";
  const redoButton = document.createElement("button");
  redoButton.type = "button";
  redoButton.dataset.act = "redo";
  redoButton.setAttribute("aria-label", "Redo");
  redoButton.innerHTML = ICON.redo ?? "";
  tools.append(undoButton, redoButton);

  let session = new BuildingSession("cinder-lane", options.world().building);
  let open = false;
  let hand: HandId | "place" = "move";
  let tool: ShelfEntry | undefined;
  let category = "pieces";
  let yaw = 0;
  let draft: Vec2 | undefined;
  let serial = 1;
  let ground: (typeof GROUND)[number] = "rise";
  let level = 0;
  let walls: "up" | "cut" | "down" = "cut";
  let lotCamera: "orbit" | "down" = "orbit";
  let sample: Sample | null = null;
  let drag: { origin: HouseholdModel; apply: (point: Vec2) => ReturnType<typeof tryMoveFurniture> } | null = null;
  let selected: { kind: "furniture" | "stair"; id: string } | null = null;

  const glance = () => options.onGlance?.({ story: level, walls, camera: lotCamera });

  const paint = () => {
    const armed = hand === "place" ? tool?.id : hand;
    for (const button of tools.querySelectorAll("button")) {
      button.classList.toggle("is-on", button.dataset.hand === armed);
    }
    for (const button of cats.querySelectorAll("button")) {
      button.classList.toggle("is-on", button.dataset.cat === category);
    }
    for (const button of thumbs.querySelectorAll("button")) {
      button.classList.toggle("is-on", button.dataset.tool === tool?.id && hand === "place");
    }
    const wallsButton = root.querySelector('[data-act="walls"]');
    if (wallsButton) wallsButton.textContent = walls === "up" ? "Walls" : walls === "down" ? "Open" : "Cut";
    const cameraButton = root.querySelector('[data-act="camera"]');
    if (cameraButton) cameraButton.classList.toggle("is-on", lotCamera === "down");
    storyLabel.textContent = level === 0 ? "Ground" : level > 0 ? "Upstairs" : "Cellar";
    undoButton.disabled = !session.canUndo();
    redoButton.disabled = !session.canRedo();
    swatch.style.background = sample?.color ?? "transparent";
    swatch.hidden = !sample;
    hint.textContent = hand === "move" ? "Move" : hand === "sample" ? "Sample" : hand === "finish" ? "Finish" : (tool?.label ?? "Place");
  };

  const showCategory = (id: string) => {
    category = id;
    thumbs.replaceChildren();
    for (const entry of entriesIn(shelf, id)) {
      const button = document.createElement("button");
      button.type = "button";
      button.className = "build-card";
      button.dataset.tool = entry.id;
      button.innerHTML = `<span class="build-picture">${picture(entry.id, entry.kind)}</span><span>${entry.label}</span><em>${entry.price > 0 ? `${entry.price}` : ""}</em>`;
      thumbs.append(button);
    }
    paint();
  };

  for (const cat of CATALOG) {
    const button = document.createElement("button");
    button.type = "button";
    button.dataset.cat = cat.id;
    button.setAttribute("aria-label", cat.label);
    button.innerHTML = `${ICON[cat.id] ?? ""}<span>${cat.label}</span>`;
    cats.append(button);
  }
  showCategory("pieces");

  const chooseHand = (next: HandId | "place", entry?: ShelfEntry) => {
    hand = next;
    if (next === "place") tool = entry;
    draft = undefined;
    paint();
  };

  root.addEventListener("click", (event) => {
    const button = (event.target as HTMLElement).closest("button");
    if (!(button instanceof HTMLButtonElement)) return;
    const act = button.dataset.act;
    const handId = button.dataset.hand as HandId | undefined;
    const cat = button.dataset.cat;
    const pieceId = button.dataset.tool;
    if (handId) {
      const entry = shelf.find((item) => item.id === handId);
      chooseHand(entry ? "place" : handId, entry);
      return;
    }
    if (cat) {
      showCategory(cat);
      return;
    }
    if (pieceId) {
      const entry = shelf.find((item) => item.id === pieceId);
      if (!entry) return;
      if (pieceId === "rise" || pieceId === "dip" || pieceId === "terrace") ground = pieceId;
      chooseHand("place", entry.tool === "terrain" ? { ...entry, id: pieceId } : entry);
      return;
    }
    if (act === "undo") {
      if (undoEdit(session, purse())) sync("Undone");
      paint();
      return;
    }
    if (act === "redo") {
      if (redoEdit(session, purse())) sync("Redone");
      paint();
      return;
    }
    if (act === "story-down") level -= 1;
    if (act === "story-up") level += 1;
    if (act === "walls") walls = walls === "up" ? "cut" : walls === "cut" ? "down" : "up";
    if (act === "camera") lotCamera = lotCamera === "orbit" ? "down" : "orbit";
    if (act) {
      glance();
      paint();
    }
  });

  function applySample(point: Vec2, ray: Ray) {
    if (!sample) {
      options.toast("Sample a finish first");
      return;
    }
    const wallHit = hitWall(session.model, ray);
    if (sample.kind === "floor") {
      const room = roomAt(session.model, point);
      if (!room) return;
      commit(trySetFloor(session.model, room.id, sample.floor), sample.label);
      return;
    }
    if (sample.kind === "exterior" && wallHit) {
      commit(trySetExterior(session.model, wallHit.wallId, sample.exterior), sample.label);
      return;
    }
    if (sample.kind === "interior" && wallHit) {
      commit(trySetInterior(session.model, wallHit.wallId, sample.interior), sample.label);
      return;
    }
    if (sample.kind === "piece") {
      const piece = furnitureAt(session.model, point);
      if (!piece) return;
      commit(trySetPieceFinish(session.model, piece.id, sample.finish), sample.label);
    }
  }

  const sync = (message?: string) => {
    const world = options.world();
    world.building = session.model;
    world.buildRevision += 1;
    publishHousehold(world);
    options.onChange();
    paint();
    if (message) options.toast(message);
  };

  const purse = () => pursePort(options.world());
  const nextId = (prefix: string) => `${prefix}-${serial++}`;

  function commit(result: ReturnType<typeof tryAddWall>, message: string) {
    const applied = applyEdit(session, result, purse());
    if (!applied.ok) {
      options.toast(applied.issues.map((issue) => issue.message).join("; "));
      return;
    }
    sync(message);
  }

  function rayOf(event: PointerEvent): Ray | undefined {
    const rect = options.dom.getBoundingClientRect();
    if (rect.width < 1) return undefined;
    const ndc = new THREE.Vector2(((event.clientX - rect.left) / rect.width) * 2 - 1, -((event.clientY - rect.top) / rect.height) * 2 + 1);
    const raycaster = new THREE.Raycaster();
    raycaster.setFromCamera(ndc, options.camera());
    const origin = raycaster.ray.origin;
    const direction = raycaster.ray.direction;
    const city: Ray = {
      origin: { x: origin.x, y: origin.y, z: origin.z },
      direction: { x: direction.x, y: direction.y, z: direction.z },
    };
    const anchor = session.model.cityAnchor;
    const localOrigin = cityToLocal(anchor, city.origin);
    const yawCos = Math.cos(-anchor.yaw);
    const yawSin = Math.sin(-anchor.yaw);
    return {
      origin: { x: localOrigin.x, y: city.origin.y - (session.model.foundation?.height ?? 0), z: localOrigin.z },
      direction: {
        x: city.direction.x * yawCos + city.direction.z * yawSin,
        y: city.direction.y,
        z: -city.direction.x * yawSin + city.direction.z * yawCos,
      },
    };
  }

  function floorPoint(ray: Ray | undefined): Vec2 | undefined {
    if (!ray || Math.abs(ray.direction.y) < 1e-8) return undefined;
    const t = -ray.origin.y / ray.direction.y;
    if (t < 0) return undefined;
    return snap({ x: ray.origin.x + ray.direction.x * t, z: ray.origin.z + ray.direction.z * t });
  }

  function place(entry: ShelfEntry, point: Vec2, ray: Ray) {
    const wallHit = hitWall(session.model, ray);
    if (entry.tool === "wall") {
      if (!draft) {
        draft = point;
        options.toast("Wall started");
        return;
      }
      const wall = { id: nextId("wall"), a: draft, b: point, thickness: 0.22, height: 2.4, exterior: "clapboard" as const, interior: "plaster" as const, story: level, paid: 0 };
      wall.paid = wallPrice(wall);
      draft = undefined;
      commit(coverClosedRoomsResult(tryAddWall(session.model, wall)), "Wall placed");
      return;
    }
    if (entry.tool === "room") {
      if (!draft) {
        draft = point;
        return;
      }
      const id = nextId("room");
      let cursor = session.model;
      const added = tryAddRoom(cursor, { id, a: draft, b: point });
      draft = undefined;
      if (!added.ok) {
        options.toast(added.issues.map((issue) => issue.message).join("; "));
        return;
      }
      cursor = added.value;
      for (const wall of cursor.walls) {
        if (wall.id.startsWith(id)) {
        wall.story = level;
        if (wall.paid === undefined) wall.paid = wallPrice(wall);
      }
      }
      commit({ ok: true, value: coverClosedRooms(cursor) }, "Room closed");
      return;
    }
    if (entry.tool === "door" || entry.tool === "window") {
      if (!wallHit) return;
      const existing = openingAt(session.model, wallHit.wallId, wallHit.along);
      if (existing && existing.kind === (entry.tool === "door" ? "door" : "window")) {
        const style = existing.kind === "door" ? (existing.style === "plank" ? "glazed" : "plank") : existing.style === "casement" ? "sash" : "casement";
        const next = cloneModel(session.model);
        const opening = next.openings.find((item) => item.id === existing.id);
        if (opening) opening.style = style as Opening["style"];
        commit({ ok: true, value: next }, "Opening changed");
        return;
      }
      const opening: Opening = {
        id: nextId(entry.tool),
        wallId: wallHit.wallId,
        kind: entry.tool === "door" ? "door" : "window",
        along: Math.max(0.2, wallHit.along - (entry.tool === "door" ? 0.45 : 0.4)),
        width: entry.tool === "door" ? 0.9 : 0.8,
        height: entry.tool === "door" ? 2.05 : 1,
        sill: entry.tool === "door" ? 0 : 0.9,
        style: entry.tool === "door" ? "glazed" : "sash",
        paid: openingPrice({ kind: entry.tool === "door" ? "door" : "window" }),
      };
      commit(tryAddOpening(session.model, opening), entry.tool === "door" ? "Door placed" : "Window placed");
      return;
    }
    if (entry.tool === "stairs") {
      const stair = {
        id: nextId("stair"),
        position: point,
        rotation: yaw,
        width: 0.9,
        run: 2.2,
        rise: 2.4,
        steps: 12,
        form: "straight" as const,
        direction: level < 0 ? ("down" as const) : ("up" as const),
        story: level < 0 ? level + 1 : level,
        paid: stairPrice(),
      };
      const added = tryAddStair(session.model, stair);
      if (!added.ok) {
        options.toast(added.issues.map((issue) => issue.message).join("; "));
        return;
      }
      commit({ ok: true, value: raiseForStair(added.value) }, "Stair opens a story");
      return;
    }
    if (entry.kind) {
      const piece = {
        id: nextId(entry.kind),
        kind: entry.kind,
        position: point,
        rotation: yaw,
        footprint: entry.footprint ?? { width: 0.8, depth: 0.6 },
        catalog: entry.catalog,
        finish: "oak" as const,
        story: level,
        paid: furniturePrice(entry.kind),
      };
      const added = tryAddFurniture(session.model, piece);
      if (!added.ok) {
        options.toast(added.issues.map((issue) => issue.message).join("; "));
        return;
      }
      const joined = entry.kind === "counter" || entry.kind === "seat" || entry.kind === "bench" || entry.kind === "sofa" ? tryJoinNeighbors(added.value, piece.id) : added;
      commit(joined.ok ? joined : added, `${entry.label} placed`);
      return;
    }
    if (entry.tool === "roof") {
      const existing = roofAt(session.model, point);
      if (existing && !draft) {
        const form = ROOF_FORMS[(ROOF_FORMS.indexOf(existing.form ?? "gable") + 1) % ROOF_FORMS.length] ?? "gable";
        const formed = trySetRoofForm(session.model, existing.id, form);
        if (!formed.ok) return;
        const roof = formed.value.roofs.find((item) => item.id === existing.id);
        if (roof) roof.paid = roofPrice(roof);
        commit(formed, `Roof is a ${form}`);
        return;
      }
      if (!draft) {
        draft = point;
        return;
      }
      const roof = {
        id: nextId("roof"),
        a: draft,
        b: point,
        depth: 4,
        rise: 1.2,
        eave: (Math.max(0, level) + 1) * 2.4,
        story: Math.max(0, level),
        covering: "shingle" as const,
        form: "gable" as const,
        paid: 0,
      };
      roof.paid = roofPrice(roof);
      draft = undefined;
      commit(tryAddRoof(session.model, roof), "Roof placed");
      return;
    }
    if (entry.tool === "floor") {
      const room = roomAt(session.model, point);
      if (!room) return;
      const current = session.model.floorFinishes[room.id] ?? "oak";
      const finish = FLOORS[(FLOORS.indexOf(current) + 1) % FLOORS.length] ?? "oak";
      commit(trySetFloor(session.model, room.id, finish), `Floor is ${finish}`);
      return;
    }
    if (entry.tool === "exterior") {
      if (!wallHit) return;
      const wall = session.model.walls.find((item) => item.id === wallHit.wallId);
      const current = wall?.exterior ?? "clapboard";
      const finish = EXTERIORS[(EXTERIORS.indexOf(current) + 1) % EXTERIORS.length] ?? "clapboard";
      commit(trySetExterior(session.model, wallHit.wallId, finish), `Outside is ${finish}`);
      return;
    }
    if (entry.tool === "interior") {
      if (!wallHit) return;
      const wall = session.model.walls.find((item) => item.id === wallHit.wallId);
      const current = wall?.interior ?? "plaster";
      const finish = INTERIORS[(INTERIORS.indexOf(current) + 1) % INTERIORS.length] ?? "plaster";
      commit(trySetInterior(session.model, wallHit.wallId, finish), `Inside is ${finish}`);
      return;
    }
    if (entry.tool === "cloth") {
      const piece = furnitureAt(session.model, point);
      if (!piece) return;
      const finish = CLOTHS[(CLOTHS.indexOf(piece.finish ?? "oak") + 1) % CLOTHS.length] ?? "oak";
      commit(trySetPieceFinish(session.model, piece.id, finish), `Piece is ${finish}`);
      return;
    }
    if (entry.tool === "foundation") {
      const height = session.model.foundation?.height ? null : 0.4;
      const result = trySetFoundation(session.model, height);
      if (result.ok && result.value.foundation) result.value.foundation.paid = MARKS.foundation;
      commit(result, height ? "House lifted" : "Foundation removed");
      return;
    }
    if (entry.tool === "path" || entry.tool === "rail") {
      if (!draft) {
        draft = point;
        return;
      }
      const id = nextId(entry.tool);
      const city = (local: Vec2) => onSharedLane(toCity(session.model, local));
      const result =
        entry.tool === "path"
          ? tryAddPath(session.model, { id, a: draft, b: point, width: 0.9, paid: pathPrice() }, city)
          : tryAddRail(session.model, { id, a: draft, b: point, paid: railPrice() }, city);
      draft = undefined;
      commit(result, entry.tool === "path" ? "Path laid" : "Rail set");
      return;
    }
    if (entry.tool === "plant") {
      const result = trySetPlant(session.model, session.model.yard?.plant === "lawn" ? "herb" : "lawn");
      if (result.ok && result.value.yard) result.value.yard.plantPaid = MARKS.plant;
      commit(result, "Yard planted");
      return;
    }
    if (entry.tool === "terrain") {
      const city = toCity(session.model, point);
      const height = ground === "dip" ? -0.7 : ground === "terrace" ? 0.28 : 1.1;
      commit(
        tryAddTerrain(session.model, { id: nextId("ground"), kind: ground, x: city.x, z: city.z, radius: 3.2, height, paid: MARKS.terrain }),
        `Ground ${ground}`,
      );
      return;
    }
    if (entry.tool === "address") {
      const city = toCity(session.model, point);
      commit(
        tryClaimAddress(session.model, { id: nextId("address"), name: "New address", x: city.x, z: city.z, paid: MARKS.address }, addressRefusal),
        "Address claimed",
      );
      return;
    }
    if (entry.tool === "copy") {
      const room = roomAt(session.model, point);
      if (!room) return;
      commit(tryCopyRoom(session.model, room.id), "Room copied");
      return;
    }
    if (entry.tool === "erase") {
      const piece = furnitureAt(session.model, point);
      if (piece) {
        commit(tryRemoveFurniture(session.model, piece.id), "Removed");
        return;
      }
      const stair = stairAt(session.model, point);
      if (stair) {
        commit(tryRemoveStair(session.model, stair.id), "Stair removed");
        return;
      }
      const roof = roofAt(session.model, point);
      if (roof && !wallHit) {
        commit(tryRemoveRoof(session.model, roof.id), "Roof removed");
        return;
      }
      if (wallHit) {
        const opening = openingAt(session.model, wallHit.wallId, wallHit.along);
        if (opening) {
          commit(tryRemoveOpening(session.model, opening.id), "Opening removed");
          return;
        }
        commit(tryRemoveWall(session.model, wallHit.wallId), "Wall removed");
      }
    }
  }

  function coverClosedRoomsResult(result: ReturnType<typeof tryAddWall>) {
    if (!result.ok) return result;
    return { ok: true as const, value: coverClosedRooms(result.value) };
  }

  function beginDrag(point: Vec2): boolean {
    const furn = furnitureAt(session.model, point);
    if (furn) {
      const origin = cloneModel(session.model);
      selected = { kind: "furniture", id: furn.id };
      drag = { origin, apply: (at) => tryMoveFurniture(origin, furn.id, at, furn.rotation) };
      return true;
    }
    const stair = stairAt(session.model, point);
    if (stair) {
      const origin = cloneModel(session.model);
      selected = { kind: "stair", id: stair.id };
      drag = { origin, apply: (at) => tryMoveStair(origin, stair.id, at, stair.rotation) };
      return true;
    }
    let nearest: { id: string; end: "a" | "b"; distance: number } | undefined;
    for (const wall of session.model.walls) {
      for (const end of ["a", "b"] as const) {
        const distance = Math.hypot(wall[end].x - point.x, wall[end].z - point.z);
        if (distance < 0.45 && (!nearest || distance < nearest.distance)) nearest = { id: wall.id, end, distance };
      }
    }
    if (nearest) {
      const origin = cloneModel(session.model);
      const end = nearest.end;
      const id = nearest.id;
      drag = { origin, apply: (at) => tryMoveWallEnd(origin, id, end, at) };
      return true;
    }
    return false;
  }

  const api: BuildMode = {
    root,
    active: () => open,
    reload: () => {
      session = new BuildingSession("cinder-lane", options.world().building);
      drag = null;
      draft = undefined;
    },
    toggle: () => {
      open = !open;
      root.hidden = !open;
      if (!open) return;
      const world = options.world();
      session = new BuildingSession("cinder-lane", world.building);
      if (session.model.walls.length === 0) {
        const player = world.agents.find((agent) => agent.role === "player");
        const house = player ? insideClosedHouse(player.x, player.z) : null;
        if (house) {
          session.replace(adoptStructure(session.model, house.id));
          glance();
          paint();
          sync(`Editing ${house.name}`);
          return;
        }
      }
      glance();
      paint();
      options.toast("Editing the house");
    },
    key: (event) => {
      if (!open) return false;
      const key = event.key.toLowerCase();
      if (key === "z") {
        if (undoEdit(session, purse())) sync("Undone");
        else options.toast("Nothing to undo");
        return true;
      }
      if (key === "y") {
        if (redoEdit(session, purse())) sync("Redone");
        else options.toast("Nothing to redo");
        return true;
      }
      if (key === "r") {
        yaw += Math.PI / 2;
        if (selected?.kind === "furniture") {
          const piece = session.model.furniture.find((item) => item.id === selected?.id);
          if (piece) commit(tryTurnFurniture(session.model, piece.id, piece.rotation + Math.PI / 2), "Turned");
        } else if (selected?.kind === "stair") {
          const stair = session.model.stairs.find((item) => item.id === selected?.id);
          if (stair) commit(tryTurnStair(session.model, stair.id, stair.rotation + Math.PI / 2), "Turned");
        } else if (tool?.tool === "terrain") {
          ground = GROUND[(GROUND.indexOf(ground) + 1) % GROUND.length] ?? "rise";
          options.toast(ground);
        } else if (tool?.tool === "roof") {
          const roof = session.model.roofs.at(-1);
          if (roof) {
            const covering = roof.covering === "shingle" ? "slate" : "shingle";
            const changed = trySetRoofCovering(session.model, roof.id, covering);
            if (changed.ok) {
              const dormer = trySetDormer(changed.value, roof.id, !roof.dormer);
              commit(dormer.ok ? trySetChimney(dormer.value, roof.id, Boolean(roof.chimney)) : changed, covering);
            }
          }
        }
        return true;
      }
      if (key === "h" && tool?.tool === "roof") {
        const roof = session.model.roofs.at(-1);
        if (roof) commit(trySetRoofForm(session.model, roof.id, roof.form === "hip" ? "gable" : "hip"), "Hip");
        return true;
      }
      if (key === "c" && tool?.tool === "roof") {
        const roof = session.model.roofs.at(-1);
        if (roof) commit(trySetChimney(session.model, roof.id, !roof.chimney), roof.chimney ? "Chimney off" : "Chimney");
        return true;
      }
      if (key === "d" && event.altKey && tool?.tool === "roof") {
        const roof = session.model.roofs.at(-1);
        if (roof) commit(trySetDormer(session.model, roof.id, !roof.dormer), "Dormer");
        return true;
      }
      return false;
    },
    pointerDown: (event) => {
      if (!open || event.button !== 0) return;
      const ray = rayOf(event);
      const point = floorPoint(ray);
      if (!ray || !point) return;
      if (hand === "sample") {
        sample = readSample(session.model, ray, point);
        paint();
        options.toast(sample ? sample.label : "Nothing there to sample");
        return;
      }
      if (hand === "finish") {
        applySample(point, ray);
        return;
      }
      if (hand === "clear") {
        const erase = shelf.find((entry) => entry.id === "erase");
        if (erase) place(erase, point, ray);
        return;
      }
      if (hand === "turn") {
        const furn = furnitureAt(session.model, point);
        if (furn) {
          selected = { kind: "furniture", id: furn.id };
          commit(tryTurnFurniture(session.model, furn.id, furn.rotation + Math.PI / 2), "Turned");
          return;
        }
        const stair = stairAt(session.model, point);
        if (stair) {
          selected = { kind: "stair", id: stair.id };
          commit(tryTurnStair(session.model, stair.id, stair.rotation + Math.PI / 2), "Turned");
          return;
        }
        yaw += Math.PI / 2;
        options.toast("The next piece is turned");
        return;
      }
      if (hand === "move") {
        const wallHit = hitWall(session.model, ray);
        const opening = wallHit ? openingAt(session.model, wallHit.wallId, wallHit.along) : undefined;
        if (opening) {
          const origin = cloneModel(session.model);
          drag = { origin, apply: (at) => tryMoveOpeningAlong(origin, opening.id, Math.max(0.2, projectAlong(origin, opening.wallId, at))) };
          return;
        }
        if (!beginDrag(point)) options.toast("Nothing there to move");
        return;
      }
      if (!tool) return;
      place(tool, point, ray);
    },
    pointerMove: (event) => {
      if (!drag) return;
      const point = floorPoint(rayOf(event));
      if (!point) return;
      const moved = drag.apply(point);
      if (!moved.ok) return;
      session.replace(moved.value);
      sync();
    },
    pointerUp: () => {
      if (!drag) return;
      const final = cloneModel(session.model);
      session.replace(drag.origin);
      const moved = applyEdit(session, { ok: true, value: final }, purse());
      drag = null;
      if (!moved.ok) {
        options.toast(moved.issues.map((issue) => issue.message).join("; "));
        sync();
        return;
      }
      sync("Moved");
    },
  };
  return api;
}

function entriesIn(shelf: readonly ShelfEntry[], cat: string): ShelfEntry[] {
  const pick = (ids: readonly string[]) =>
    ids.flatMap((id) => {
      const found = shelf.find((entry) => entry.id === id);
      return found ? [found] : [];
    });
  if (cat === "shell") return pick(["foundation", "stairs", "copy"]);
  if (cat === "openings") return pick(["door", "window"]);
  if (cat === "cover") return pick(["roof"]);
  if (cat === "yard") return pick(["path", "rail", "plant"]);
  if (cat === "lane") {
    const terrain = shelf.find((entry) => entry.id === "terrain");
    const address = shelf.find((entry) => entry.id === "address");
    const grounds = (["rise", "dip", "terrace"] as const).flatMap((id) =>
      terrain ? [{ ...terrain, id, label: id === "rise" ? "Rise" : id === "dip" ? "Dip" : "Terrace" }] : [],
    );
    return address ? [...grounds, address] : grounds;
  }
  return shelf.filter((entry) => entry.kind !== undefined);
}

function picture(id: string, kind?: string): string {
  const art = PICTURE[id] ?? PICTURE[kind ?? ""] ?? PICTURE.prop;
  return art ?? "";
}

const PICTURE: Record<string, string> = {
  foundation: `<svg viewBox="0 0 72 56"><rect x="8" y="34" width="56" height="12" fill="#8d8478"/><rect x="14" y="22" width="44" height="14" fill="#e4d0bc"/></svg>`,
  stairs: `<svg viewBox="0 0 72 56"><path d="M10 46h14V34h14V22h14V10h10v36H10z" fill="#c4a574"/></svg>`,
  copy: `<svg viewBox="0 0 72 56"><rect x="8" y="16" width="26" height="22" fill="#e4d0bc" stroke="#2a211c"/><rect x="34" y="20" width="26" height="22" fill="#efe6c9" stroke="#2a211c"/></svg>`,
  door: `<svg viewBox="0 0 72 56"><rect x="24" y="8" width="24" height="40" fill="#6b4226"/><rect x="28" y="14" width="16" height="16" fill="#d7e4ea"/><circle cx="42" cy="34" r="1.6" fill="#efe6c9"/></svg>`,
  window: `<svg viewBox="0 0 72 56"><rect x="16" y="12" width="40" height="28" fill="#d7e4ea" stroke="#f4efe6" stroke-width="4"/><path d="M36 12v28M16 26h40" stroke="#f4efe6" stroke-width="3"/></svg>`,
  roof: `<svg viewBox="0 0 72 56"><path d="M6 40 36 12l30 28v6H6z" fill="#8a4034"/><rect x="40" y="16" width="8" height="14" fill="#6e5a52"/></svg>`,
  path: `<svg viewBox="0 0 72 56"><rect x="8" y="22" width="56" height="14" rx="2" fill="#c2b5a4"/><path d="M16 22v14M28 22v14M40 22v14M52 22v14" stroke="#a89886"/></svg>`,
  rail: `<svg viewBox="0 0 72 56"><path d="M12 40V22M24 40V18M48 40V18M60 40V22M10 24h52M12 34h48" stroke="#6b4a32" stroke-width="3" fill="none"/></svg>`,
  plant: `<svg viewBox="0 0 72 56"><rect x="8" y="36" width="56" height="8" fill="#6f8f4e"/><path d="M20 36c0-10 8-16 8-16s2 8-2 14M36 36c0-14 6-20 6-20s4 10 0 18M52 36c0-8 6-12 6-12s1 6-2 10" fill="#3f6b45"/></svg>`,
  rise: `<svg viewBox="0 0 72 56"><path d="M6 42c12-16 48-16 60 0" fill="#7f9a62"/></svg>`,
  dip: `<svg viewBox="0 0 72 56"><path d="M6 24c12 16 48 16 60 0" fill="#6d7c58"/></svg>`,
  terrace: `<svg viewBox="0 0 72 56"><path d="M8 40h56l-8-16H16z" fill="#c2b5a4"/></svg>`,
  address: `<svg viewBox="0 0 72 56"><path d="M16 46V20l20-10 20 10v26H16z" fill="#e4d0bc"/><rect x="30" y="30" width="12" height="16" fill="#6b4226"/></svg>`,
  bed: `<svg viewBox="0 0 72 56"><rect x="10" y="22" width="52" height="20" rx="3" fill="#efe6d8"/><rect x="10" y="18" width="16" height="12" rx="2" fill="#f7f3e6"/><rect x="8" y="38" width="56" height="6" fill="#6b4226"/></svg>`,
  food_storage: `<svg viewBox="0 0 72 56"><rect x="22" y="8" width="28" height="40" fill="#c4a574"/><path d="M26 20h20M26 32h20" stroke="#8a5a3a"/></svg>`,
  seat: `<svg viewBox="0 0 72 56"><rect x="16" y="16" width="40" height="10" rx="2" fill="#6e8f86"/><path d="M20 26v16M52 26v16M18 42h36" stroke="#6b4226" stroke-width="3"/></svg>`,
  table: `<svg viewBox="0 0 72 56"><rect x="12" y="18" width="48" height="8" fill="#c4922a"/><path d="M18 26v16M54 26v16" stroke="#6b4226" stroke-width="3"/></svg>`,
  desk: `<svg viewBox="0 0 72 56"><rect x="10" y="22" width="52" height="8" fill="#6b4226"/><rect x="14" y="30" width="16" height="12" fill="#c4a574"/><path d="M48 30v12" stroke="#6b4226" stroke-width="3"/></svg>`,
  sofa: `<svg viewBox="0 0 72 56"><rect x="8" y="24" width="56" height="16" rx="4" fill="#c47b7b"/><rect x="8" y="16" width="10" height="20" rx="3" fill="#a85e5e"/><rect x="54" y="16" width="10" height="20" rx="3" fill="#a85e5e"/></svg>`,
  cupboard: `<svg viewBox="0 0 72 56"><rect x="18" y="10" width="36" height="34" fill="#d9c7b0"/><path d="M36 10v34M22 28h8M42 28h8" stroke="#8a5a3a"/></svg>`,
  counter: `<svg viewBox="0 0 72 56"><rect x="8" y="20" width="56" height="8" fill="#efe6c9"/><rect x="10" y="28" width="52" height="14" fill="#c4a574"/></svg>`,
  bench: `<svg viewBox="0 0 72 56"><rect x="10" y="22" width="52" height="8" rx="2" fill="#6e8f86"/><path d="M16 30v12M56 30v12" stroke="#6b4226" stroke-width="3"/></svg>`,
  prop: `<svg viewBox="0 0 72 56"><rect x="20" y="16" width="32" height="26" fill="#c4a574"/><path d="M20 28h32" stroke="#8a5a3a"/></svg>`,
};

const FINISH_COLOR: Record<string, string> = {
  oak: "#c4922a",
  tile: "#d7ddd8",
  painted: "#efe6c9",
  brick: "#a85e4a",
  clapboard: "#e4d0bc",
  stone: "#b7b2a8",
  timber: "#6b4226",
  plaster: "#efe6d8",
  limewash: "#f7f3e6",
  paper: "#d9c7b0",
  board: "#c4a574",
  walnut: "#6b4226",
  cloth: "#6e8f86",
  paint: "#efe6c9",
};

function readSample(model: HouseholdModel, ray: Ray, point: Vec2): Sample | null {
  const piece = furnitureAt(model, point);
  if (piece?.finish) {
    return { kind: "piece", finish: piece.finish, label: piece.finish, color: FINISH_COLOR[piece.finish] ?? "#c4a574" };
  }
  const room = roomAt(model, point);
  const wallHit = hitWall(model, ray);
  if (wallHit && wallHit.y > 0.4) {
    const wall = model.walls.find((item) => item.id === wallHit.wallId);
    const exterior = wall?.exterior ?? "clapboard";
    const interior = wall?.interior ?? "plaster";
    if (wallHit.y > 1.2) return { kind: "exterior", exterior, label: exterior, color: FINISH_COLOR[exterior] ?? "#e4d0bc" };
    return { kind: "interior", interior, label: interior, color: FINISH_COLOR[interior] ?? "#efe6d8" };
  }
  if (room) {
    const floor = model.floorFinishes[room.id] ?? "oak";
    return { kind: "floor", floor, label: floor, color: FINISH_COLOR[floor] ?? "#c4922a" };
  }
  return null;
}

function projectAlong(model: HouseholdModel, wallId: string, point: Vec2): number {
  const wall = model.walls.find((item) => item.id === wallId);
  if (!wall) return 0.2;
  const dx = wall.b.x - wall.a.x;
  const dz = wall.b.z - wall.a.z;
  const len = Math.hypot(dx, dz) || 1;
  return ((point.x - wall.a.x) * dx + (point.z - wall.a.z) * dz) / len;
}
