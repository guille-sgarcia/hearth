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
}): BuildMode {
  const root = document.createElement("section");
  root.className = "build-shelf";
  root.hidden = true;
  root.innerHTML = `<header><strong>Build</strong><span class="build-hint"></span></header><div class="build-tools"></div>`;
  const tools = root.querySelector(".build-tools");
  const hint = root.querySelector(".build-hint");
  if (!(tools instanceof HTMLElement) || !(hint instanceof HTMLElement)) throw new Error("Build shelf failed");
  const shelf = buildShelf(options.propStems);
  for (const entry of shelf) {
    const button = document.createElement("button");
    button.type = "button";
    button.dataset.tool = entry.id;
    button.textContent = entry.price > 0 ? `${entry.label} ${entry.price}` : entry.label;
    tools.append(button);
  }
  let session = new BuildingSession("cinder-lane", options.world().building);
  let open = false;
  let tool: ShelfEntry | undefined = shelf[0];
  let yaw = 0;
  let draft: Vec2 | undefined;
  let serial = 1;
  let ground: (typeof GROUND)[number] = "rise";
  let drag: { origin: HouseholdModel; apply: (point: Vec2) => ReturnType<typeof tryMoveFurniture> } | null = null;
  let selected: { kind: "furniture" | "stair"; id: string } | null = null;

  const mark = (entry: ShelfEntry | undefined) => {
    tool = entry;
    for (const button of tools.querySelectorAll("button")) {
      button.classList.toggle("is-on", button.dataset.tool === entry?.id);
    }
    hint.textContent = entry ? entry.label : "Walk";
  };
  mark(shelf.find((entry) => entry.id === "wall"));

  tools.addEventListener("click", (event) => {
    const button = (event.target as HTMLElement).closest("button");
    const id = button?.dataset.tool;
    if (!id) return;
    mark(shelf.find((entry) => entry.id === id));
    draft = undefined;
  });

  const sync = (message?: string) => {
    const world = options.world();
    world.building = session.model;
    world.buildRevision += 1;
    publishHousehold(world);
    options.onChange();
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
      const wall = { id: nextId("wall"), a: draft, b: point, thickness: 0.22, height: 2.4, exterior: "clapboard" as const, interior: "plaster" as const, paid: 0 };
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
        if (wall.id.startsWith(id) && wall.paid === undefined) wall.paid = wallPrice(wall);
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
        direction: "up" as const,
        story: 0,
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
        eave: 2.4,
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
          sync(`Editing ${house.name}`);
          return;
        }
      }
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
      if (!ray || !point || !tool) return;
      const wallHit = hitWall(session.model, ray);
      const opening = wallHit ? openingAt(session.model, wallHit.wallId, wallHit.along) : undefined;
      if (opening) {
        const origin = cloneModel(session.model);
        drag = { origin, apply: (at) => tryMoveOpeningAlong(origin, opening.id, Math.max(0.2, projectAlong(origin, opening.wallId, at))) };
        return;
      }
      if (beginDrag(point)) return;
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

function projectAlong(model: HouseholdModel, wallId: string, point: Vec2): number {
  const wall = model.walls.find((item) => item.id === wallId);
  if (!wall) return 0.2;
  const dx = wall.b.x - wall.a.x;
  const dz = wall.b.z - wall.a.z;
  const len = Math.hypot(dx, dz) || 1;
  return ((point.x - wall.a.x) * dx + (point.z - wall.a.z) * dz) / len;
}
