import type { HouseholdModel } from './model.ts';
import { deriveRooms } from './rooms.ts';

/** Layout handed to Blender. Blender builds the meshes; this file does not. */
export function householdLayout(model: HouseholdModel) {
  return {
    id: model.id,
    residencePlaceId: model.residencePlaceId,
    cityAnchor: model.cityAnchor,
    walls: model.walls,
    openings: model.openings,
    rooms: deriveRooms(model).map((room) => ({ id: room.id, polygon: room.polygon })),
    furniture: model.furniture,
    stairs: model.stairs,
    floors: model.floors ?? [],
    roofs: model.roofs,
    floorFinishes: model.floorFinishes,
    storage: model.storage,
    beds: model.beds,
  };
}
