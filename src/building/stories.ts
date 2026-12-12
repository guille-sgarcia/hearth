import { centroid, dist, distToSegment, pointInPolygon } from './geom.ts';
import { cloneModel, type FloorSpan, type HouseholdModel, type RoofSpan, type StairRun, type Vec2, type WallSegment } from './model.ts';
import { deriveRooms, roomById, storiesOf, type Room } from './rooms.ts';
import { roofPrice } from './cost.ts';
import { tryAddRoof, tryAddWall } from './validate.ts';

export const STORY_HEIGHT = 2.4;

/** Top of the finished ground floor inside a closed house. Ash House is this height. */
export const FINISHED_FLOOR = 0.34;

/** The lot outside a floor. People stand on this when they are not on a slab. */
export const EXTERIOR_GROUND = 0;

/** Structure between the top of one story's walls and the finished floor of the next. */
export const SLAB_THICKNESS = 0.18;

/**
 * Top of the ground walls the first upper slab bears on.
 * 2.70 m of wall plus the 0.18 m slab is the upper slab top, 2.88 m.
 */
export const GROUND_WALL_TOP = 2.7;

/** Finished surface of the first upper floor. */
export const UPPER_SLAB_TOP = GROUND_WALL_TOP + SLAB_THICKNESS;

/** Ground is story 0. Story 2 is the third story a player can add. */
export const MAX_STORY = 2;

export function storyOf(value: number | undefined): number {
  return value ?? 0;
}

/**
 * Top of the full-height walls on a story. Fences and rails stay out of it.
 * A run set above the story module does not lift the floor.
 */
export function storyWallHeight(model: HouseholdModel, story: number): number {
  let top = 0;
  for (const wall of model.walls) {
    if (storyOf(wall.story) !== story || wall.height < 2 || wall.height > GROUND_WALL_TOP) continue;
    top = Math.max(top, wall.height);
  }
  return top > 0 ? top : STORY_HEIGHT;
}

export function groundWallTop(model: HouseholdModel): number {
  return storyWallHeight(model, 0);
}

/**
 * Finished floor a person stands on.
 * Story 0 is the closed-house floor. Each story above sits on a slab that
 * bears on the walls below, so the next finished floor is that slab's top.
 */
export function finishedFloorY(story: number, groundTop = STORY_HEIGHT): number {
  if (story <= 0) return FINISHED_FLOOR + story * STORY_HEIGHT;
  let y = groundTop + SLAB_THICKNESS;
  for (let level = 1; level < story; level += 1) y += STORY_HEIGHT + SLAB_THICKNESS;
  return y;
}

/** World height where a story's walls begin. Upper walls stand on the slab. */
export function storyBaseY(story: number, groundTop = STORY_HEIGHT): number {
  if (story <= 0) return story * STORY_HEIGHT;
  return finishedFloorY(story, groundTop);
}

export function flightRise(from: number, to: number, groundTop = STORY_HEIGHT): number {
  return Math.abs(finishedFloorY(to, groundTop) - finishedFloorY(from, groundTop));
}

/** Whole steps whose risers stay near 18 cm, so a foot can rest on each tread. */
export function flightSteps(rise: number): number {
  return Math.min(16, Math.max(8, Math.round(rise / 0.18)));
}

/** Rectangle of a straight run, in the same plane as the stair's position. */
export function stairOpening(stair: Pick<StairRun, 'position' | 'rotation' | 'run' | 'width'>, margin = 0.02): Vec2[] {
  const hx = stair.run / 2 + margin;
  const hz = stair.width / 2 + margin;
  const yaw = stair.rotation;
  const c = Math.cos(yaw);
  const s = Math.sin(yaw);
  const corners = [
    { x: -hx, z: -hz },
    { x: hx, z: -hz },
    { x: hx, z: hz },
    { x: -hx, z: hz },
  ];
  return corners.map((point) => ({
    x: stair.position.x + point.x * c + point.z * s,
    z: stair.position.z - point.x * s + point.z * c,
  }));
}

/**
 * Height of the surface a moved piece rests on, above the shell origin.
 * The ground story is the closed-house finished floor. A story above that is
 * the finished floor on its slab, where people stand.
 */
export function floorRest(story = 0, groundTop = STORY_HEIGHT): number {
  return finishedFloorY(story, groundTop);
}

export function destinationStory(stair: StairRun): number {
  return storyOf(stair.story) + (stair.direction === 'down' ? -1 : 1);
}

/**
 * Finished floor a player-built slab uses.
 * Story 0 is the interior floor (0.34). Story 1 is the upper slab (2.88).
 * Each story after that sits one wall and one slab higher.
 */
export function canonicalFloorY(story: number): number {
  if (story <= 0) return FINISHED_FLOOR + story * STORY_HEIGHT;
  return finishedFloorY(story, GROUND_WALL_TOP);
}

/** Height a person stands on for this story: a placed floor wins, otherwise the walls. */
export function storySurfaceY(model: HouseholdModel, story: number): number {
  if ((model.floors ?? []).some((floor) => storyOf(floor.story) === story)) return canonicalFloorY(story);
  return finishedFloorY(story, groundWallTop(model));
}

/** Opposite corners become a rectangle, wound on the ground plane. */
export function floorPolygon(span: Pick<FloorSpan, 'a' | 'b'>): Vec2[] {
  const minX = Math.min(span.a.x, span.b.x);
  const maxX = Math.max(span.a.x, span.b.x);
  const minZ = Math.min(span.a.z, span.b.z);
  const maxZ = Math.max(span.a.z, span.b.z);
  return [
    { x: minX, z: minZ },
    { x: maxX, z: minZ },
    { x: maxX, z: maxZ },
    { x: minX, z: maxZ },
  ];
}

/** Closed rooms and player-placed floors a person can stand on at this story. */
export function walkablePolygons(model: HouseholdModel, story: number): Vec2[][] {
  const placed = (model.floors ?? []).filter((floor) => storyOf(floor.story) === story).map((floor) => floorPolygon(floor));
  const rooms = deriveRooms(model, story).map((room) => room.polygon);
  return [...placed, ...rooms];
}

export function onWalkableFloor(model: HouseholdModel, story: number, point: Vec2): boolean {
  return walkablePolygons(model, story).some((polygon) => pointInPolygon(point, polygon));
}

/** Foot and landing in household-local meters. Local +X climbs, so the foot is the low end. */
export function stairEnds(stair: Pick<StairRun, 'position' | 'rotation' | 'run'>): { foot: Vec2; land: Vec2 } {
  const reach = stair.run / 2 + 0.45;
  const yaw = stair.rotation;
  const at = (along: number): Vec2 => ({
    x: stair.position.x + along * Math.cos(yaw),
    z: stair.position.z - along * Math.sin(yaw),
  });
  return { foot: at(-reach), land: at(reach) };
}

/**
 * Rails around a stair hole on the upper floor. The end the flight arrives
 * through stays open so a person can step off onto that floor.
 */
export function stairGuardRails(
  stair: Pick<StairRun, 'position' | 'rotation' | 'run' | 'width'>,
  openHigh: boolean,
): { a: Vec2; b: Vec2 }[] {
  const hx = stair.run / 2 + 0.08;
  const hz = stair.width / 2 + 0.08;
  const c = Math.cos(stair.rotation);
  const s = Math.sin(stair.rotation);
  const at = (x: number, z: number): Vec2 => ({
    x: stair.position.x + x * c + z * s,
    z: stair.position.z - x * s + z * c,
  });
  const edges: [Vec2, Vec2][] = [
    [at(-hx, -hz), at(hx, -hz)],
    [at(-hx, hz), at(hx, hz)],
  ];
  if (openHigh) edges.push([at(-hx, -hz), at(-hx, hz)]);
  else edges.push([at(hx, -hz), at(hx, hz)]);
  return edges.map(([a, b]) => ({ a, b }));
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

function eaveFor(model: HouseholdModel, story: number, foundation: number): number {
  if (story <= 0) return Math.min(14, Math.max(0.8, STORY_HEIGHT + foundation));
  const meet = finishedFloorY(story, groundWallTop(model)) + storyWallHeight(model, story) + foundation;
  return Math.min(14, Math.max(0.8, meet));
}

function roofOver(model: HouseholdModel, room: Room, foundation: number): RoofSpan {
  const box = bounds(room.polygon);
  const width = Math.max(1.2, box.maxX - box.minX);
  const depth = Math.max(1.2, box.maxZ - box.minZ);
  const alongX = width >= depth;
  const midX = (box.minX + box.maxX) / 2;
  const midZ = (box.minZ + box.maxZ) / 2;
  const eave = eaveFor(model, room.story, foundation);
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
    roof.eave = eaveFor(next, top, foundation);
    roof.story = top;
  }
  let cursor = next;
  for (const room of deriveRooms(cursor, top)) {
    const center = centroid(room.polygon);
    const covered = (cursor.roofs ?? []).some((roof) => storyOf(roof.story) === top && roofCovers(roof, center));
    if (covered) continue;
    const span = roofOver(cursor, room, foundation);
    // Never reuse a roof id (a save's `roof-room-0` may still stand over another room).
    const ids = new Set((cursor.roofs ?? []).map((roof) => roof.id));
    for (let n = 2; ids.has(span.id); n += 1) span.id = `roof-${room.id}-${n}`;
    const added = tryAddRoof(cursor, span);
    if (added.ok) {
      cursor = added.value;
      const roof = cursor.roofs.find((item) => item.id === span.id);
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
