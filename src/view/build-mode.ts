import * as THREE from "three";
import type { BuildingAssets } from "../building/assets.ts";
import { buildShelf, type ShelfEntry } from "../building/catalog.ts";
import { fencePrice, floorPrice, furniturePrice, hedgePrice, openingPrice, pathPrice, railPrice, roofPrice, stairPrice, wallPrice, MARKS } from "../building/cost.ts";
import { EXTERIOR_COLOR, EXTERIOR_MATERIALS, INTERIOR_COLOR, INTERIOR_PAINTS, WALL_LABEL } from "../building/wall-materials.ts";
import { floorAt, hitWall, openingAt, roofAt, roomAt, snap, stairAt, furnitureAt, type Ray } from "../building/edit.ts";
import { cityToLocal } from "../building/geom.ts";
import {
  cloneModel,
  type Exterior,
  type FloorFinish,
  type HouseholdModel,
  type InteriorFinish,
  type Opening,
  type PieceFinish,
  type RoofColor,
  type RoofForm,
  type Vec2,
} from "../building/model.ts";
import { applyEdit, redoEdit, undoEdit } from "../building/play.ts";
import {
  tryAddPath,
  tryAddFence,
  tryAddHedge,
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
import { canonicalFloorY, coverClosedRooms, flightRise, flightSteps, groundWallTop, MAX_STORY, raiseForStair, storyOf } from "../building/stories.ts";
import { tryAddFloor, tryAddFurniture, tryAddOpening, tryAddRoof, tryAddRoom, tryAddStair, tryAddWall, tryRemoveFloor, tryRemoveFurniture, tryRemoveOpening, tryRemoveRoof, tryRemoveStair, tryRemoveWall, trySetExterior, trySetFloor, trySetRoofForm, trySetStoryRoofColor, trySetStoryRoofCovering, trySetStoryRoofForm, trySetWallRunHeight } from "../building/validate.ts";
import { latestThrottle } from "../building/throttle.ts";
import { addressRefusal, onSharedLane, publishHousehold, pursePort, toCity, adoptStructure } from "../sim/build-life";
import { insideClosedHouse } from "../sim/layout";
import type { World } from "../sim/types";
import { cardMesh, renderCard } from "./thumbs.ts";
import { pickObject } from "./pick-object.ts";

type HandId = "move" | "wall" | "room" | "sample" | "finish" | "clear" | "turn";
type ArmedTool = ShelfEntry & { covering?: "shingle" | "tile"; color?: RoofColor; form?: RoofForm; runHeight?: number };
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
  { id: "walls", label: "Walls" },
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
  walls: `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M5 5h6v6H5zM13 5h6v6h-6zM5 13h6v6H5zM13 13h6v6h-6z" fill="currentColor"/></svg>`,
  openings: `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M8 4h8v16H8zM8 12h8" fill="none" stroke="currentColor" stroke-width="1.6"/></svg>`,
  cover: `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M3 14 12 6l9 8" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linejoin="round"/></svg>`,
  yard: `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 19V9M8 13c0-3 4-6 4-6s4 3 4 6" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round"/></svg>`,
  lane: `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 16c3-6 13-6 16 0" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round"/></svg>`,
  pieces: `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 14h16v4H4zM7 14V9h4v5" fill="none" stroke="currentColor" stroke-width="1.6"/></svg>`,
};

const FLOORS: FloorFinish[] = ["oak", "tile", "painted", "brick"];
const EXTERIORS = EXTERIOR_MATERIALS;
const INTERIORS: InteriorFinish[] = [...INTERIOR_PAINTS];
const CLOTHS: PieceFinish[] = ["oak", "walnut", "cloth", "paint"];
const ROOF_FORMS: RoofForm[] = ["gable", "shed", "hip"];
const GROUND = ["rise", "dip", "terrace"] as const;

/** Fastest a drag re-validates and re-syncs the world while the pointer moves, in ms. */
const DRAG_SYNC_MS = 100;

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
  kit: BuildingAssets | null;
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
  let tool: ArmedTool | undefined;
  let category = "pieces";
  let yaw = 0;
  let draft: Vec2 | undefined;
  let serial = 1;
  let ground: (typeof GROUND)[number] = "rise";
  let level = 0;
  let runHeight = 2.4;
  let walls: "up" | "cut" | "down" = "cut";
  let lotCamera: "orbit" | "down" = "orbit";
  let sample: Sample | null = null;
  let drag: { origin: HouseholdModel; apply: (point: Vec2) => ReturnType<typeof tryMoveFurniture> } | null = null;
  let selected: { kind: "furniture" | "stair"; id: string } | null = null;
  /** Move a dragged piece to `point`. False when the move is refused. */
  const applyDragPoint = (point: Vec2): boolean => {
    if (!drag) return false;
    const moved = drag.apply(point);
    if (!moved.ok) return false;
    session.replace(moved.value);
    return true;
  };
  // Validation (rooms, wall splitting) and a sync (walk field, household view) are heavy: during
  // a drag they run at most every DRAG_SYNC_MS, on the newest point. The release applies the last.
  const dragMoves = latestThrottle<Vec2>((point) => {
    if (applyDragPoint(point)) sync();
  }, DRAG_SYNC_MS);

  const dropDrag = () => {
    dragMoves.cancel();
    drag = null;
  };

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
    storyLabel.textContent = level === 0 ? "Ground" : level === 1 ? "Second" : "Third";
    undoButton.disabled = !session.canUndo();
    redoButton.disabled = !session.canRedo();
    swatch.style.background = sample?.color ?? "transparent";
    swatch.hidden = !sample;
    const placing = hand === "place" ? tool?.tool : undefined;
    hint.textContent =
      hand === "move"
        ? "Move"
        : hand === "sample"
          ? "Sample"
          : hand === "finish"
            ? "Finish"
            : placing === "slab"
              ? "Click two corners. Ground, second, and third."
              : placing === "stairs"
                ? "Click a floor. The stair meets the floor above."
                : placing === "wall-height"
                  ? "Click a wall on this story. The run changes height."
                  : placing === "roof" && (tool?.form || tool?.covering || tool?.color)
                    ? "Click. This story's roof changes."
                    : (tool?.label ?? "Place");
  };

  const showCategory = (id: string) => {
    category = id;
    thumbs.replaceChildren();
    for (const entry of entriesIn(shelf, id)) {
      const button = document.createElement("button");
      button.type = "button";
      button.className = "build-card";
      button.dataset.tool = entry.id;
      const chip = wallChip(entry.id);
      const mesh = chip ? null : options.kit ? cardMesh(options.kit, entry) : null;
      const shot = mesh ? renderCard(mesh) : null;
      if (!chip && !shot) continue;
      const picture = document.createElement("span");
      picture.className = "build-picture";
      picture.append(chip ?? shot!);
      const name = document.createElement("span");
      name.textContent = entry.label;
      button.append(picture, name);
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

  const chooseHand = (next: HandId | "place", entry?: ArmedTool) => {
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
      const entry =
        shelf.find((item) => item.id === pieceId) ??
        FLOOR_CARDS.find((item) => item.id === pieceId) ??
        WALL_HEIGHT_CARDS.find((item) => item.id === pieceId) ??
        WALL_CARDS.find((item) => item.id === pieceId) ??
        ROOF_CARDS.find((item) => item.id === pieceId);
      if (!entry) return;
      chooseHand("place", entry);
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
    if (act === "story-down") level = Math.max(0, level - 1);
    if (act === "story-up") level = Math.min(MAX_STORY, level + 1);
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
  /** Every id in the house, and the prefixes of the walls a room tool made (`room-3` of `room-3-south`). */
  const takenIds = (): Set<string> => {
    const ids = new Set<string>();
    for (const value of Object.values(session.model)) {
      if (!Array.isArray(value)) continue;
      for (const item of value) {
        const id = (item as { id?: unknown } | null)?.id;
        if (typeof id !== "string") continue;
        ids.add(id);
        const cut = id.lastIndexOf("-");
        if (cut > 0) ids.add(id.slice(0, cut));
      }
    }
    return ids;
  };
  // (A loaded save already holds wall-1, room-3-south: the counter steps past whatever is taken.)
  const nextId = (prefix: string) => {
    const taken = takenIds();
    let id = `${prefix}-${serial++}`;
    while (taken.has(id)) id = `${prefix}-${serial++}`;
    return id;
  };

  function commit(result: ReturnType<typeof tryAddWall>, message: string) {
    const applied = applyEdit(session, result, purse());
    if (!applied.ok) {
      options.toast(applied.issues.map((issue) => issue.message).join("; "));
      return;
    }
    sync(message);
  }

  /** The last pointer ray in the city's own frame, where the house's own pieces stand. */
  const lastCityRay = new THREE.Ray();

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
    lastCityRay.copy(raycaster.ray);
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
    // Ground edits meet the lot. An upper story meets that floor, so the click lands where it looks.
    const plane = level > 0 ? canonicalFloorY(level) : 0;
    const t = (plane - ray.origin.y) / ray.direction.y;
    if (t < 0) return undefined;
    return snap({ x: ray.origin.x + ray.direction.x * t, z: ray.origin.z + ray.direction.z * t });
  }

  function place(entry: ArmedTool, point: Vec2, ray: Ray) {
    const wallHit = hitWall(session.model, ray);
    if (entry.tool === "wall-height") {
      if (entry.runHeight) runHeight = entry.runHeight;
      const onStory = hitWall(session.model, ray, level);
      if (!onStory) {
        options.toast("Click a wall on this story");
        return;
      }
      commit(trySetWallRunHeight(session.model, onStory.wallId, runHeight), `Wall is ${runHeight} m`);
      return;
    }
    if (entry.tool === "wall") {
      if (!draft) {
        draft = point;
        options.toast("Wall started");
        return;
      }
      const wall = { id: nextId("wall"), a: draft, b: point, thickness: 0.22, height: runHeight, exterior: "clapboard" as const, interior: "plaster" as const, story: level, paid: 0 };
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
      const added = tryAddRoom(cursor, { id, a: draft, b: point, height: runHeight, story: level });
      draft = undefined;
      if (!added.ok) {
        options.toast(added.issues.map((issue) => issue.message).join("; "));
        return;
      }
      cursor = added.value;
      for (const wall of cursor.walls) {
        if (wall.id.startsWith(`${id}-`)) {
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
    if (entry.tool === "slab") {
      if (!draft) {
        draft = point;
        options.toast(level === 0 ? "Ground floor started" : level === 1 ? "Second floor started" : "Third floor started");
        return;
      }
      const span = { id: nextId("floor"), a: draft, b: point, story: level, finish: "oak" as const, paid: 0 };
      span.paid = floorPrice(span);
      draft = undefined;
      commit(tryAddFloor(session.model, span), level === 0 ? "Ground floor placed" : level === 1 ? "Second floor placed" : "Third floor placed");
      return;
    }
    if (entry.tool === "stairs") {
      if (level >= MAX_STORY) {
        options.toast("The third story is the top. Place the stair on the floor below.");
        return;
      }
      const from = level;
      const to = from + 1;
      const usesFloors = (session.model.floors ?? []).some((floor) => (floor.story ?? 0) === from || (floor.story ?? 0) === to);
      const rise = usesFloors ? Math.abs(canonicalFloorY(to) - canonicalFloorY(from)) : flightRise(from, to, groundWallTop(session.model));
      const stair = {
        id: nextId("stair"),
        position: point,
        rotation: yaw,
        width: 1,
        run: 3.2,
        rise,
        steps: flightSteps(rise),
        form: "straight" as const,
        direction: "up" as const,
        story: from,
        paid: stairPrice(),
      };
      const added = tryAddStair(session.model, stair);
      if (!added.ok) {
        options.toast(added.issues.map((issue) => issue.message).join("; "));
        return;
      }
      commit(usesFloors ? added : { ok: true, value: raiseForStair(added.value) }, usesFloors ? "Stair connects the floors" : "Stair opens a story");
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
      const onStory = existing && storyOf(existing.story) === level ? existing : undefined;
      const choice = ROOF_CARDS.find((card) => card.id === entry.id);
      if (choice && (choice.form || choice.color || choice.covering)) {
        if (!(session.model.roofs ?? []).some((roof) => storyOf(roof.story) === level)) {
          options.toast("This story has no roof");
          return;
        }
        if (choice.form) {
          const formed = trySetStoryRoofForm(session.model, level, choice.form);
          if (formed.ok) {
            for (const roof of formed.value.roofs) {
              if (storyOf(roof.story) === level) roof.paid = roofPrice(roof);
            }
          }
          commit(formed, `Roof is ${choice.form}`);
          return;
        }
        if (choice.color) {
          commit(trySetStoryRoofColor(session.model, level, choice.color), `Roof is ${choice.label.toLowerCase()}`);
          return;
        }
        if (choice.covering) {
          commit(trySetStoryRoofCovering(session.model, level, choice.covering), `Roof is ${choice.covering}`);
          return;
        }
      }
      if (onStory && !draft) {
        const form = ROOF_FORMS[(ROOF_FORMS.indexOf(onStory.form ?? "gable") + 1) % ROOF_FORMS.length] ?? "gable";
        const formed = trySetRoofForm(session.model, onStory.id, form);
        if (!formed.ok) return;
        const roof = formed.value.roofs.find((item) => item.id === onStory.id);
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
      const named = entry.id.startsWith("floor-") ? entry.id.slice("floor-".length) : "";
      const finish = named === "tile" || named === "painted" || named === "brick" || named === "oak"
        ? named
        : (FLOORS[(FLOORS.indexOf(session.model.floorFinishes[room.id] ?? "oak") + 1) % FLOORS.length] ?? "oak");
      commit(trySetFloor(session.model, room.id, finish), `Floor is ${finish}`);
      return;
    }
    if (entry.tool === "exterior") {
      if (!wallHit) return;
      const named = namedExterior(entry.id);
      const wall = session.model.walls.find((item) => item.id === wallHit.wallId);
      const current = wall?.exterior ?? "clapboard";
      const finish = named ?? (EXTERIORS[(EXTERIORS.indexOf(current) + 1) % EXTERIORS.length] ?? "clapboard");
      commit(trySetExterior(session.model, wallHit.wallId, finish), `Outside is ${WALL_LABEL[finish]}`);
      return;
    }
    if (entry.tool === "interior") {
      if (!wallHit) return;
      const named = namedInterior(entry.id);
      const wall = session.model.walls.find((item) => item.id === wallHit.wallId);
      const current = wall?.interior ?? "plaster";
      const finish = named ?? (INTERIORS[(INTERIORS.indexOf(current) + 1) % INTERIORS.length] ?? "plaster");
      commit(trySetInterior(session.model, wallHit.wallId, finish), `Inside is ${WALL_LABEL[finish]}`);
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
    if (entry.tool === "path" || entry.tool === "rail" || entry.tool === "picket" || entry.tool === "wood-fence" || entry.tool === "hedge") {
      if (!draft) {
        draft = point;
        return;
      }
      const id = nextId(entry.tool);
      const city = (local: Vec2) => onSharedLane(toCity(session.model, local));
      const kind = entry.tool === "picket" ? "picket" : "wood";
      const result =
        entry.tool === "path"
          ? tryAddPath(session.model, { id, a: draft, b: point, width: 0.9, paid: pathPrice() }, city)
          : entry.tool === "rail"
            ? tryAddRail(session.model, { id, a: draft, b: point, paid: railPrice() }, city)
            : entry.tool === "hedge"
              ? tryAddHedge(session.model, { id, a: draft, b: point, paid: hedgePrice() }, city)
              : tryAddFence(session.model, { id, a: draft, b: point, kind, paid: fencePrice(kind) }, city);
      draft = undefined;
      const said =
        entry.tool === "path"
          ? "Path laid"
          : entry.tool === "rail"
            ? "Rail set"
            : entry.tool === "hedge"
              ? "Hedge planted"
              : entry.tool === "picket"
                ? "Picket fence set"
                : "Wood fence set";
      commit(result, said);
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
      if (!wallHit) {
        const floor = floorAt(session.model, point, level);
        if (floor) {
          commit(tryRemoveFloor(session.model, floor.id), "Floor removed");
          return;
        }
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
    // A piece the house came with (the bed, the desk, the bath) is not a household piece: say so,
    // rather than grabbing a wall end behind it or doing nothing.
    // (The piece the pointer is on, not the floor point behind it: a bed's top is well in front
    // of the floor the ray meets past it.)
    const pieces = options.world().objects.filter((object) => object.block !== null && (object.story ?? 0) === level);
    const fixed =
      pickObject(lastCityRay, pieces) ??
      pieces.find(
        (object) =>
          object.block !== null &&
          Math.abs(point.x - object.x) <= object.block.sx / 2 + 0.05 &&
          Math.abs(point.z - object.z) <= object.block.sz / 2 + 0.05,
      );
    if (fixed) {
      options.toast(`The ${fixed.label.toLowerCase()} came with the house and can't be moved`);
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
      dropDrag();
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
      // A key in the middle of a drag first puts the dragged piece back: undone mid-drag, its release
      // applied the move again on the undone house and refunded the same price twice.
      if (drag && (key === "z" || key === "y" || key === "r" || key === "h")) {
        session.replace(drag.origin);
        dropDrag();
        sync();
      }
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
          const roof = [...session.model.roofs].reverse().find((item) => storyOf(item.story) === level);
          if (roof) {
            const covering = roof.covering === "shingle" ? "slate" : "shingle";
            const changed = trySetStoryRoofCovering(session.model, level, covering);
            if (changed.ok) {
              const dormer = trySetDormer(changed.value, roof.id, !roof.dormer);
              commit(dormer.ok ? trySetChimney(dormer.value, roof.id, Boolean(roof.chimney)) : changed, covering);
            }
          }
        }
        return true;
      }
      if (key === "h" && tool?.tool === "roof") {
        const roof = [...session.model.roofs].reverse().find((item) => storyOf(item.story) === level);
        if (roof) commit(trySetStoryRoofForm(session.model, level, roof.form === "hip" ? "gable" : "hip"), "Hip");
        return true;
      }
      if (key === "c" && tool?.tool === "roof") {
        const roof = [...session.model.roofs].reverse().find((item) => storyOf(item.story) === level);
        if (roof) commit(trySetChimney(session.model, roof.id, !roof.chimney), roof.chimney ? "Chimney off" : "Chimney");
        return true;
      }
      if (key === "d" && event.altKey && tool?.tool === "roof") {
        const roof = [...session.model.roofs].reverse().find((item) => storyOf(item.story) === level);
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
      dragMoves.push(point);
    },
    pointerUp: () => {
      if (!drag) return;
      const last = dragMoves.take();
      if (last) applyDragPoint(last);
      const final = cloneModel(session.model);
      session.replace(drag.origin);
      const moved = applyEdit(session, { ok: true, value: final }, purse());
      dropDrag();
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
  if (cat === "shell") return [...pick(["wall", "slab", "foundation", "stairs", "copy"]), ...FLOOR_CARDS];
  if (cat === "walls") return [...WALL_HEIGHT_CARDS, ...WALL_CARDS];
  if (cat === "openings") return pick(["door", "window"]);
  if (cat === "cover") return [...pick(["roof"]), ...ROOF_CARDS];
  if (cat === "yard") return pick(["path", "rail", "picket", "wood-fence", "hedge", "plant", "garden-bench"]);
  if (cat === "lane") return pick(["address"]);
  return shelf.filter((entry) => entry.kind !== undefined);
}

const WALL_HEIGHT_CARDS: ArmedTool[] = [
  { id: "wall-low", label: "Low", group: "structure", tool: "wall-height", price: 0, runHeight: 1.1 },
  { id: "wall-story", label: "Story", group: "structure", tool: "wall-height", price: 0, runHeight: 2.4 },
  { id: "wall-tall", label: "Tall", group: "structure", tool: "wall-height", price: 0, runHeight: 2.7 },
  { id: "wall-high", label: "High", group: "structure", tool: "wall-height", price: 0, runHeight: 3.6 },
];

const WALL_CARDS: ShelfEntry[] = [
  ...EXTERIOR_MATERIALS.map((finish) => ({
    id: `exterior-${finish}`,
    label: WALL_LABEL[finish],
    group: "structure" as const,
    tool: "exterior" as const,
    price: 0,
  })),
  ...INTERIOR_PAINTS.map((finish) => ({
    id: `interior-${finish}`,
    label: WALL_LABEL[finish],
    group: "structure" as const,
    tool: "interior" as const,
    price: 0,
  })),
];

const ROOF_CARDS: ArmedTool[] = [
  { id: "roof-shingle", label: "Shingle", group: "structure", tool: "roof", price: 0, covering: "shingle" },
  { id: "roof-tile", label: "Tile", group: "structure", tool: "roof", price: 0, covering: "tile" },
  { id: "roof-slate", label: "Slate", group: "structure", tool: "roof", price: 0, color: "slate" },
  { id: "roof-gable", label: "Gable", group: "structure", tool: "roof", price: 0, form: "gable" },
  { id: "roof-shed", label: "Shed", group: "structure", tool: "roof", price: 0, form: "shed" },
  { id: "roof-hip", label: "Hip", group: "structure", tool: "roof", price: 0, form: "hip" },
  { id: "roof-flat", label: "Flat", group: "structure", tool: "roof", price: 0, form: "flat" },
  { id: "roof-shingle-dark", label: "Dark shingle", group: "structure", tool: "roof", price: 0, color: "shingle-dark" },
  { id: "roof-grout", label: "Dark tile", group: "structure", tool: "roof", price: 0, color: "grout" },
];

const FLOOR_CARDS: ShelfEntry[] = [
  { id: "floor-oak", label: "Oak", group: "structure", tool: "floor", price: 0 },
  { id: "floor-tile", label: "Tile", group: "structure", tool: "floor", price: 0 },
  { id: "floor-painted", label: "Paint", group: "structure", tool: "floor", price: 0 },
  { id: "floor-brick", label: "Brick", group: "structure", tool: "floor", price: 0 },
];

const FINISH_COLOR: Record<string, string> = {
  oak: "#c4922a",
  tile: "#d7ddd8",
  painted: "#efe6c9",
  brick: "#a85e4a",
  clapboard: EXTERIOR_COLOR.clapboard,
  stone: EXTERIOR_COLOR.stone,
  timber: EXTERIOR_COLOR.timber,
  plaster: INTERIOR_COLOR.plaster,
  limewash: INTERIOR_COLOR.limewash,
  paper: INTERIOR_COLOR.paper,
  board: INTERIOR_COLOR.board,
  clay: INTERIOR_COLOR.clay,
  sage: INTERIOR_COLOR.sage,
  milk: INTERIOR_COLOR.milk,
  soot: INTERIOR_COLOR.soot,
  ochre: INTERIOR_COLOR.ochre,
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

function namedExterior(id: string): Exterior | undefined {
  if (!id.startsWith("exterior-")) return undefined;
  const finish = id.slice("exterior-".length);
  return EXTERIOR_MATERIALS.find((item) => item === finish);
}

function namedInterior(id: string): InteriorFinish | undefined {
  if (!id.startsWith("interior-")) return undefined;
  const finish = id.slice("interior-".length);
  return INTERIOR_PAINTS.find((item) => item === finish);
}

/** Oak boards, so the Floor tool has a card before a kit mesh is ready. */
function floorChip(): HTMLCanvasElement {
  const canvas = document.createElement("canvas");
  canvas.width = 256;
  canvas.height = 176;
  const pen = canvas.getContext("2d");
  if (!pen) return canvas;
  pen.fillStyle = "#f3ecdf";
  pen.fillRect(0, 0, 256, 176);
  pen.fillStyle = "#c4a574";
  pen.fillRect(28, 36, 200, 104);
  pen.strokeStyle = "rgba(42, 33, 28, 0.35)";
  pen.lineWidth = 2;
  for (let x = 28; x <= 228; x += 25) {
    pen.beginPath();
    pen.moveTo(x, 36);
    pen.lineTo(x, 140);
    pen.stroke();
  }
  return canvas;
}

/** A flat chip for a wall height. The bar is the run, measured from the floor line. */
function riseChip(portion: number): HTMLCanvasElement {
  const canvas = document.createElement("canvas");
  canvas.width = 256;
  canvas.height = 176;
  const pen = canvas.getContext("2d");
  if (!pen) return canvas;
  pen.fillStyle = "#f3ecdf";
  pen.fillRect(0, 0, 256, 176);
  const top = 156 - Math.round(124 * portion);
  pen.fillStyle = "#e4d0bc";
  pen.fillRect(78, top, 100, 156 - top);
  pen.strokeStyle = "rgba(42, 33, 28, 0.45)";
  pen.lineWidth = 2;
  pen.strokeRect(78, top, 100, 156 - top);
  pen.beginPath();
  pen.moveTo(48, 156);
  pen.lineTo(208, 156);
  pen.stroke();
  return canvas;
}

/** A flat chip for a wall skin or an inside paint. Original marks, not a copied texture. */
function wallChip(id: string): HTMLCanvasElement | null {
  if (id === "slab") return floorChip();
  const rise = id === "wall-low" ? 0.42 : id === "wall-story" ? 0.66 : id === "wall-tall" ? 0.78 : id === "wall-high" ? 0.92 : 0;
  if (rise > 0) return riseChip(rise);
  const exterior = namedExterior(id);
  const interior = namedInterior(id);
  const color = exterior ? EXTERIOR_COLOR[exterior] : interior ? INTERIOR_COLOR[interior] : "";
  if (!color) return null;
  const canvas = document.createElement("canvas");
  canvas.width = 256;
  canvas.height = 176;
  const pen = canvas.getContext("2d");
  if (!pen) return canvas;
  pen.fillStyle = "#f3ecdf";
  pen.fillRect(0, 0, 256, 176);
  pen.fillStyle = color;
  pen.fillRect(28, 18, 200, 140);
  pen.strokeStyle = "rgba(42, 33, 28, 0.35)";
  pen.lineWidth = 2;
  if (exterior === "clapboard") {
    for (let y = 36; y < 150; y += 16) {
      pen.beginPath();
      pen.moveTo(28, y);
      pen.lineTo(228, y);
      pen.stroke();
    }
  } else if (exterior === "stone") {
    pen.strokeRect(48, 36, 70, 48);
    pen.strokeRect(118, 36, 86, 48);
    pen.strokeRect(40, 84, 90, 52);
    pen.strokeRect(130, 84, 78, 52);
  } else if (exterior === "timber") {
    pen.strokeRect(48, 34, 160, 108);
    pen.beginPath();
    pen.moveTo(48, 34);
    pen.lineTo(208, 142);
    pen.moveTo(208, 34);
    pen.lineTo(48, 142);
    pen.stroke();
  } else if (exterior === "brick") {
    for (let row = 0; row < 6; row += 1) {
      const y = 28 + row * 20;
      const offset = row % 2 === 0 ? 28 : 48;
      for (let x = offset; x < 220; x += 40) {
        pen.strokeRect(x, y, 36, 16);
      }
    }
  }
  return canvas;
}

function projectAlong(model: HouseholdModel, wallId: string, point: Vec2): number {
  const wall = model.walls.find((item) => item.id === wallId);
  if (!wall) return 0.2;
  const dx = wall.b.x - wall.a.x;
  const dz = wall.b.z - wall.a.z;
  const len = Math.hypot(dx, dz) || 1;
  return ((point.x - wall.a.x) * dx + (point.z - wall.a.z) * dz) / len;
}
