import { CAREERS } from "../economy/catalog.ts";
import { hourlyMarks } from "../economy/prices.ts";

/**
 * Storefronts on the east continuation of Cinder Lane. One street, no second town.
 * Wages are the entry step of the matching career in `src/economy`.
 * Keep these footprints in step with `build_workplaces` in art/blender/build_assets.py.
 */
export type WorkSite = {
  id: string;
  name: string;
  careerId: string;
  chunkId: string;
  minX: number;
  maxX: number;
  minZ: number;
  maxZ: number;
  useX: number;
  useZ: number;
  /** A stall is posts and a counter. The other sites are open-front shops. */
  open: boolean;
};

export const WORK_REACH = 2.4;

const ROW: Array<Omit<WorkSite, "useX" | "useZ">> = [
  { id: "harbor", name: "Harbor", careerId: "harbor-clerk", chunkId: "harbor", minX: 50, maxX: 56.4, minZ: 3.15, maxZ: 8.55, open: false },
  { id: "bakery", name: "Bakery", careerId: "bakery", chunkId: "bakery", minX: 58.4, maxX: 64.8, minZ: 3.15, maxZ: 8.55, open: false },
  { id: "ferry", name: "Ferry", careerId: "ferry", chunkId: "ferry", minX: 66.8, maxX: 73.2, minZ: 3.15, maxZ: 8.55, open: false },
  { id: "dye-works", name: "Dye works", careerId: "dye-works", chunkId: "dye-works", minX: 75.2, maxX: 81.6, minZ: 3.15, maxZ: 8.55, open: false },
  { id: "orchard-rows", name: "Orchard", careerId: "orchard", chunkId: "orchard-rows", minX: 83.6, maxX: 90, minZ: 3.15, maxZ: 8.55, open: false },
  { id: "kiln-market", name: "Kiln market", careerId: "kiln-tender", chunkId: "kiln-market", minX: 92, maxX: 98.4, minZ: 3.15, maxZ: 8.55, open: false },
  { id: "ellison-stall", name: "Ellison stall", careerId: "stall-keeper", chunkId: "ellison-stall", minX: 100.4, maxX: 106.8, minZ: 3.15, maxZ: 6.35, open: true },
  { id: "press", name: "Print shop", careerId: "print-shop", chunkId: "press", minX: 108.8, maxX: 115.2, minZ: 3.15, maxZ: 8.55, open: false },
];

export const WORK_SITES: WorkSite[] = ROW.map((site) => ({
  id: site.id,
  name: site.name,
  careerId: site.careerId,
  chunkId: site.chunkId,
  minX: site.minX,
  maxX: site.maxX,
  minZ: site.minZ,
  maxZ: site.maxZ,
  useX: (site.minX + site.maxX) / 2,
  useZ: 2,
  open: site.open,
}));

export type WorkBlock = { x: number; z: number; sx: number; sz: number };

const POST = 0.18;

/** Collision that matches the Blender shells: three walls, or stall posts, plus the counter. */
export function workBlocks(site: WorkSite): WorkBlock[] {
  const blocks: WorkBlock[] = [];
  const midZ = (site.minZ + site.maxZ) / 2;
  const depth = site.maxZ - site.minZ;
  blocks.push({
    x: site.useX,
    z: site.minZ + 1.05,
    sx: site.open ? 2.6 : 2.3,
    sz: 0.48,
  });
  if (site.open) {
    for (const x of [site.minX + 0.2, site.maxX - 0.2]) {
      for (const z of [site.minZ + 0.2, site.maxZ - 0.2]) {
        blocks.push({ x, z, sx: POST, sz: POST });
      }
    }
    return blocks;
  }
  blocks.push({ x: site.minX, z: midZ, sx: 0.22, sz: depth });
  blocks.push({ x: site.maxX, z: midZ, sx: 0.22, sz: depth });
  blocks.push({ x: site.useX, z: site.maxZ, sx: site.maxX - site.minX, sz: 0.22 });
  return blocks;
}

export function workSiteById(id: string): WorkSite | undefined {
  return WORK_SITES.find((site) => site.id === id);
}

export function siteContains(site: WorkSite, x: number, z: number): boolean {
  return x >= site.minX && x <= site.maxX && z >= site.minZ - 0.3 && z <= site.maxZ;
}

/** The workplace under the player, or the nearest one within reach of its sidewalk point. */
export function nearestWorkSite(x: number, z: number, reach = WORK_REACH): WorkSite | null {
  let best: WorkSite | null = null;
  let bestDistance = reach;
  for (const site of WORK_SITES) {
    if (siteContains(site, x, z)) return site;
    const distance = Math.hypot(site.useX - x, site.useZ - z);
    if (distance < bestDistance) {
      bestDistance = distance;
      best = site;
    }
  }
  return best;
}

/** Marks for one hour at this site's entry step. Zero when the career is missing. */
export function wageOf(site: WorkSite): number {
  const career = CAREERS.find((item) => item.id === site.careerId);
  const step = career?.steps[0];
  if (!step) return 0;
  return hourlyMarks(step);
}
