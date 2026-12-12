import { sleepInBed, storeFood, takeFood, wakeFromBed } from './interact.ts';
import { cloneModel } from './model.ts';
import { migrateRoomIds } from './rooms.ts';
import type {
  BuildTool,
  BuildingResult,
  Exterior,
  FloorFinish,
  FurniturePiece,
  HouseholdModel,
  Opening,
  RoofCovering,
  RoofSpan,
  StairRun,
  Vec2,
  StoredFood,
  WallSegment,
} from './model.ts';
import {
  tryAddFurniture,
  tryAddOpening,
  tryAddRoof,
  tryAddStair,
  tryAddRoom,
  tryAddWall,
  tryRemoveFurniture,
  tryRemoveOpening,
  tryRemoveRoof,
  tryRemoveStair,
  tryRemoveWall,
  trySetExterior,
  trySetFloor,
  trySetOpeningStyle,
  trySetRoofCovering,
  trySetRoofForm,
  trySetStairForm,
} from './validate.ts';

/**
 * Edits one residence without leaving the city.
 * `worldId` is the city. It does not change when the tool or the shell changes.
 */
export class BuildingSession {
  readonly worldId: string;
  model: HouseholdModel;
  tool: BuildTool;
  private past: HouseholdModel[] = [];
  private future: HouseholdModel[] = [];

  constructor(worldId: string, model: HouseholdModel) {
    this.worldId = worldId;
    // A save from before stable room ids: move its floor finishes and roof rooms to the new ids
    // before any edit renumbers the rooms under them.
    migrateRoomIds(model);
    this.model = model;
    this.tool = 'walk';
  }

  private keep<T extends HouseholdModel>(result: BuildingResult<T>): BuildingResult<T> {
    if (!result.ok) return result;
    this.past.push(cloneModel(this.model));
    if (this.past.length > 60) this.past.shift();
    this.future = [];
    this.model = result.value;
    return result;
  }

  /** Remember the shell as it is, then swap in a model the caller already priced. */
  remember(): void {
    this.past.push(cloneModel(this.model));
    if (this.past.length > 60) this.past.shift();
    this.future = [];
  }

  replace(model: HouseholdModel): void {
    this.model = model;
  }

  canUndo(): boolean {
    return this.past.length > 0;
  }

  canRedo(): boolean {
    return this.future.length > 0;
  }

  undo(): boolean {
    const prev = this.past.pop();
    if (!prev) return false;
    this.future.push(cloneModel(this.model));
    this.model = prev;
    return true;
  }

  redo(): boolean {
    const next = this.future.pop();
    if (!next) return false;
    this.past.push(cloneModel(this.model));
    this.model = next;
    return true;
  }

  setTool(tool: BuildTool) {
    this.tool = tool;
  }

  addRoom(id: string, a: Vec2, b: Vec2): BuildingResult<HouseholdModel> {
    const result = tryAddRoom(this.model, { id, a, b });
    return this.keep(result);
  }

  addWall(wall: WallSegment): BuildingResult<HouseholdModel> {
    const result = tryAddWall(this.model, wall);
    return this.keep(result);
  }

  removeWall(wallId: string): BuildingResult<HouseholdModel> {
    const result = tryRemoveWall(this.model, wallId);
    return this.keep(result);
  }

  addOpening(opening: Opening): BuildingResult<HouseholdModel> {
    const result = tryAddOpening(this.model, opening);
    return this.keep(result);
  }

  removeOpening(openingId: string): BuildingResult<HouseholdModel> {
    const result = tryRemoveOpening(this.model, openingId);
    return this.keep(result);
  }

  addStair(stair: StairRun): BuildingResult<HouseholdModel> {
    const result = tryAddStair(this.model, stair);
    return this.keep(result);
  }

  removeStair(stairId: string): BuildingResult<HouseholdModel> {
    const result = tryRemoveStair(this.model, stairId);
    return this.keep(result);
  }

  addRoof(roof: RoofSpan): BuildingResult<HouseholdModel> {
    const result = tryAddRoof(this.model, roof);
    return this.keep(result);
  }

  removeRoof(roofId: string): BuildingResult<HouseholdModel> {
    const result = tryRemoveRoof(this.model, roofId);
    return this.keep(result);
  }

  setOpeningStyle(openingId: string, style: Opening['style']): BuildingResult<HouseholdModel> {
    const result = trySetOpeningStyle(this.model, openingId, style);
    return this.keep(result);
  }

  setRoofForm(roofId: string, form: RoofSpan['form']): BuildingResult<HouseholdModel> {
    const result = trySetRoofForm(this.model, roofId, form);
    return this.keep(result);
  }

  setStairForm(stairId: string, form: StairRun['form']): BuildingResult<HouseholdModel> {
    const result = trySetStairForm(this.model, stairId, form);
    return this.keep(result);
  }

  setRoofCovering(roofId: string, covering: RoofCovering): BuildingResult<HouseholdModel> {
    const result = trySetRoofCovering(this.model, roofId, covering);
    return this.keep(result);
  }

  setExterior(wallId: string, exterior: Exterior): BuildingResult<HouseholdModel> {
    const result = trySetExterior(this.model, wallId, exterior);
    return this.keep(result);
  }

  setFloor(roomId: string, finish: FloorFinish): BuildingResult<HouseholdModel> {
    const result = trySetFloor(this.model, roomId, finish);
    return this.keep(result);
  }

  addFurniture(piece: FurniturePiece): BuildingResult<HouseholdModel> {
    const result = tryAddFurniture(this.model, piece);
    return this.keep(result);
  }

  removeFurniture(furnitureId: string): BuildingResult<HouseholdModel> {
    const result = tryRemoveFurniture(this.model, furnitureId);
    return this.keep(result);
  }

  sleep(bedId: string, actorId: string, minutes: number) {
    const result = sleepInBed(this.model, bedId, actorId, minutes);
    if (result.ok) this.model = result.value.model;
    return result;
  }

  wake(bedId: string, actorId: string) {
    const result = wakeFromBed(this.model, bedId, actorId);
    return this.keep(result);
  }

  store(storageId: string, item: StoredFood) {
    const result = storeFood(this.model, storageId, item);
    return this.keep(result);
  }

  take(storageId: string, itemId: string, portions: number) {
    const result = takeFood(this.model, storageId, itemId, portions);
    if (result.ok) this.model = result.value.model;
    return result;
  }
}
