import { centroid, dist, distToSegment } from './geom.ts';
import { cloneModel, type HouseholdModel, type RoofSpan, type StairRun, type Vec2, type WallSegment } from './model.ts';
import { deriveRooms, roomById, storiesOf, type Room } from './rooms.ts';
import { roofPrice } from './cost.ts';
import { tryAddRoof, tryAddWall } from './validate.ts';

export const STORY_HEIGHT = 2.4;

/** The boards inside a house. The slab tops out here, above the mesh origin. */
export const FINISHED_FLOOR = 0.34;

export function storyOf(value: number | undefined): number {
  return value ?? 0;
}

/**
 * Height of the surface a moved piece rests on, above the shell origin.
 * The ground story is the finished floor. A story above that is the plane people stand on.
 */
export function floorRest(story = 0): number {
  return story * STORY_HEIGHT + (story === 0 ? FINISHED_FLOOR : 0);
}

export function destinationStory(stair: StairRun): number {
  return storyOf(stair.story) + (stair.direction === 'down' ? -1 : 1);
}

function bounds(polygon: readonly Vec2[]) {
  let minX = Infinity;
  let maxX = -Infinity;
  let minZ = Infinity;
  let maxZ = -Infinity;
  for (const point of polygon) {
    minX = Math.min(minX, point.x);
    maxX = Math.max(maxX, point.x);
    minZ = Math.min(minZ, point.z);
    maxZ = Math.max(maxZ, point.z);
  }
  return { minX, maxX, minZ, maxZ };
}

function roofCovers(roof: RoofSpan, point: Vec2): boolean {
  const dx = roof.b.x - roof.a.x;
  const dz = roof.b.z - roof.a.z;
  const len2 = dx * dx + dz * dz || 1;
  const t = ((point.x - roof.a.x) * dx + (point.z - roof.a.z) * dz) / len2;
  if (t < -0.05 || t > 1.05) return false;
  const px = roof.a.x + dx * Math.max(0, Math.min(1, t));
  const pz = roof.a.z + dz * Math.max(0, Math.min(1, t));
  return Math.hypot(point.x - px, point.z - pz) <= roof.depth / 2 + 0.2;
}

function roofOver(room: Room, foundation: number): RoofSpan {
  const box = bounds(room.polygon);
  const width = Math.max(1.2, box.maxX - box.minX);
  const depth = Math.max(1.2, box.maxZ - box.minZ);
  const alongX = width >= depth;
  const midX = (box.minX + box.maxX) / 2;
  const midZ = (box.minZ + box.maxZ) / 2;
  const eave = Math.min(14, Math.max(0.8, (room.story + 1) * STORY_HEIGHT + foundation));
  return {
    id: `roof-${room.id}`,
    a: alongX ? { x: box.minX, z: midZ } : { x: midX, z: box.minZ },
    b: alongX ? { x: box.maxX, z: midZ } : { x: midX, z: box.maxZ },
    depth: Math.max(2, Math.min(16, alongX ? depth : width)),
    rise: 1.2,
    eave,
    covering: 'shingle',
    form: 'gable',
    story: room.story,
    roomId: room.id,
  };
}

function wallBoundsRoom(wall: WallSegment, room: Room): boolean {
  const near = (point: Vec2) =>
    room.polygon.some((corner, index) => {
      const next = room.polygon[(index + 1) % room.polygon.length];
      if (!next) return false;
      return distToSegment(corner, next, point) < 0.45;
    });
  return near(wall.a) && near(wall.b);
}

/**
 * The highest story that has walls wears the roof. A new story lifts that roof
 * with the walls. Lower auto roofs come off so the ceiling is the floor above.
 */
export function coverClosedRooms(model: HouseholdModel): HouseholdModel {
  const next = cloneModel(model);
  const present = storiesOf(next).filter((story) => next.walls.some((wall) => storyOf(wall.story) === story));
  const top = present.length > 0 ? Math.max(...present) : 0;
  const foundation = next.foundation?.height ?? 0;
  next.roofs = (next.roofs ?? []).filter((roof) => !roof.roomId || storyOf(roof.story) === top);
  for (const roof of next.roofs) {
    if (!roof.roomId) continue;
    roof.eave = Math.min(14, Math.max(0.8, (storyOf(roof.story) + 1) * STORY_HEIGHT + foundation));
    roof.story = top;
  }
  let cursor = next;
  for (const room of deriveRooms(cursor, top)) {
    const center = centroid(room.polygon);
    const covered = (cursor.roofs ?? []).some((roof) => storyOf(roof.story) === top && roofCovers(roof, center));
    if (covered) continue;
    const added = tryAddRoof(cursor, roofOver(room, foundation));
    if (added.ok) {
      cursor = added.value;
      const roof = cursor.roofs.find((item) => item.id === `roof-${room.id}`);
      if (roof && roof.paid === undefined) roof.paid = roofPrice(roof);
    }
  }
  return cursor;
}

/** Copy the room a stair sits in onto the story it opens, then cover the top. */
export function raiseForStair(model: HouseholdModel): HouseholdModel {
  let next = cloneModel(model);
  for (const stair of model.stairs) {
    const from = storyOf(stair.story);
    const to = destinationStory(stair);
    const room = deriveRooms(next, from).find((item) => {
      const box = bounds(item.polygon);
      return (
        stair.position.x > box.minX &&
        stair.position.x < box.maxX &&
        stair.position.z > box.minZ &&
        stair.position.z < box.maxZ
      );
    });
    if (!room) continue;
    const hasStory = next.walls.some((wall) => storyOf(wall.story) === to && wallBoundsRoom(wall, room));
    if (hasStory) continue;
    for (const wall of next.walls) {
      if (storyOf(wall.story) !== from || !wallBoundsRoom(wall, room)) continue;
      const copy: WallSegment = {
        ...wall,
        id: `${wall.id}@${to}`,
        story: to,
        paid: 0,
        a: { ...wall.a },
        b: { ...wall.b },
      };
      if (dist(copy.a, copy.b) < 0.35) continue;
      const added = tryAddWall(next, copy);
      if (added.ok) next = added.value;
    }
  }
  return coverClosedRooms(next);
}

export function roomCenter(model: HouseholdModel, roomId: string): Vec2 | undefined {
  const room = roomById(model, roomId);
  if (!room) return undefined;
  return centroid(room.polygon);
}
