import type { CityPlace } from "../economy/types.ts";
import { WORK_SITES, type WorkSite } from "./workplaces.ts";

/** One job at a workplace that already stands on Cinder Lane. */
export type LaneJob = {
  characterId: string;
  careerId: string;
  workplaceId: string;
};

/**
 * The Ash household's jobs. Each one is a building on the east end of the lane:
 * Mira keeps the harbor ledger, Jonah bakes, Adele runs the press, Ren stirs the vats.
 */
export const LANE_JOBS: readonly LaneJob[] = [
  { characterId: "mira", careerId: "harbor-clerk", workplaceId: "harbor" },
  { characterId: "jonah", careerId: "bakery", workplaceId: "bakery" },
  { characterId: "adele", careerId: "print-shop", workplaceId: "press" },
  { characterId: "ren", careerId: "dye-works", workplaceId: "dye-works" },
];

/** The station, as a city place. Standing here is being at the job. The sidewalk is outside the radius. */
export function workplacePlace(site: WorkSite): CityPlace {
  return {
    id: site.id,
    name: site.name,
    kind: "workplace",
    x: site.useX,
    z: site.useZ,
    radius: 2.2,
  };
}

export const WORKPLACE_PLACES: readonly CityPlace[] = WORK_SITES.map(workplacePlace);
