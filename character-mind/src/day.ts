import { advanceMind, createMind } from './advance.ts';
import { compileCity } from './city.ts';
import { laneCity, LANE_WALLS } from './lane.ts';
import { personalityFromTraits } from './personality.ts';
import { roomsAt, segmentHitsWall } from './rooms.ts';
import {
  DAY_SIM_SECONDS,
  HOUR_SIM_SECONDS,
  type Affordance,
  type MindEvent,
  type Personality,
  type Route,
  type ScheduleBlock,
} from './types.ts';

/**
 * One weekday on the lane that already exists: the same rooms, doors, and
 * streets. Schedules and needs choose the stops. Nothing here calls a model.
 */

const H = HOUR_SIM_SECONDS;

export interface DayPerson {
  id: string;
  name: string;
  x: number;
  z: number;
  personality: Personality;
  /** Action ids this person is offered. A job or a visit is not universal. */
  offered: readonly string[];
  schedule: readonly ScheduleBlock[];
}

export interface DayLeg {
  actionId: string;
  roomId: string;
  placeId: string;
  /** Sim second they reach the spot. */
  atSecond: number;
  throughStreet: boolean;
  throughDoor: boolean;
  crossesWall: boolean;
  route: Route;
}

function hours(start: number, end: number): { startSeconds: number; endSeconds: number } {
  return { startSeconds: start * H, endSeconds: end * H };
}

function block(
  id: string,
  placeId: string,
  actionTag: string,
  startHour: number,
  endHour: number,
  priority: number,
): ScheduleBlock {
  return { id, placeId, actionTag, ...hours(startHour, endHour), priority };
}

/** Errands on spots the lane already has. Opening hours keep each one in its part of the day. */
export function dayActions(): Affordance[] {
  return [
    {
      id: 'sleep',
      placeId: 'house-ash',
      spotId: 'ash-bed',
      tags: ['sleep'],
      durationSeconds: 90,
      effects: { stamina: 35, comfort: 8 },
      access: 'household',
      open: hours(22, 7),
    },
    {
      id: 'cook',
      placeId: 'house-ash',
      spotId: 'ash-pantry',
      tags: ['meal'],
      durationSeconds: 40,
      effects: { appetite: 45 },
      access: 'household',
      open: hours(7, 8.5),
    },
    {
      id: 'work-shift',
      placeId: 'workshop',
      spotId: 'work-desk',
      tags: ['work'],
      durationSeconds: 50,
      effects: { purpose: 16, stamina: -6 },
      open: hours(9, 17),
    },
    {
      id: 'market-lunch',
      placeId: 'market',
      spotId: 'market-counter',
      tags: ['meal'],
      durationSeconds: 30,
      effects: { appetite: 40, stamina: -2 },
      open: hours(12, 13),
    },
    {
      id: 'market-supper',
      placeId: 'market',
      spotId: 'market-counter',
      tags: ['meal'],
      durationSeconds: 30,
      effects: { appetite: 40, stamina: -2 },
      open: hours(17.5, 19),
    },
    {
      id: 'visit-birch',
      placeId: 'house-birch',
      spotId: 'birch-seat',
      tags: ['visit'],
      durationSeconds: 40,
      effects: { company: 30, stamina: -6 },
      open: hours(10, 20),
    },
  ];
}

const HOME = 'house-ash';

export function dayPeople(): DayPerson[] {
  const breakfast = (id: string): ScheduleBlock => block(`${id}-breakfast`, HOME, 'meal', 7, 8.5, 1.3);
  const sleep = (id: string): ScheduleBlock => block(`${id}-sleep`, HOME, 'sleep', 22, 7, 1.6);
  const lunch = (id: string): ScheduleBlock => block(`${id}-lunch`, 'market', 'meal', 12, 13, 1.5);
  return [
    {
      id: 'mira',
      name: 'Mira',
      x: 2.2,
      z: 11.2,
      personality: personalityFromTraits({ diligence: 0.7, sociability: 0 }),
      offered: ['sleep', 'cook', 'work-shift', 'market-lunch'],
      schedule: [
        sleep('mira'),
        breakfast('mira'),
        block('mira-morning', 'workshop', 'work', 9, 12, 1.4),
        lunch('mira'),
        block('mira-afternoon', 'workshop', 'work', 13, 17, 1.4),
      ],
    },
    {
      id: 'jonah',
      name: 'Jonah',
      x: 1.2,
      z: 11.5,
      personality: personalityFromTraits({ sociability: 0.35 }),
      offered: ['sleep', 'cook', 'market-lunch', 'visit-birch'],
      schedule: [
        sleep('jonah'),
        breakfast('jonah'),
        lunch('jonah'),
        block('jonah-visit', 'house-birch', 'visit', 15, 17, 1.4),
      ],
    },
    {
      id: 'ada',
      name: 'Ada',
      x: 2.4,
      z: 12.4,
      personality: personalityFromTraits({ diligence: 0.85, sociability: 0.1 }),
      offered: ['sleep', 'cook', 'work-shift', 'market-supper'],
      schedule: [
        sleep('ada'),
        breakfast('ada'),
        block('ada-morning', 'workshop', 'work', 9, 12, 1.5),
        block('ada-afternoon', 'workshop', 'work', 13, 17, 1.5),
        block('ada-supper', 'market', 'meal', 17.5, 19, 1.5),
      ],
    },
    {
      id: 'bo',
      name: 'Bo',
      x: 1.6,
      z: 12.6,
      personality: personalityFromTraits({ sociability: 0.8 }),
      offered: ['sleep', 'cook', 'visit-birch', 'market-lunch'],
      schedule: [
        sleep('bo'),
        breakfast('bo'),
        block('bo-visit', 'house-birch', 'visit', 10, 12, 1.5),
        lunch('bo'),
      ],
    },
  ];
}

function near(points: readonly { x: number; z: number }[], x: number, z: number, slack = 0.6): boolean {
  return points.some((point) => Math.abs(point.x - x) < slack && Math.abs(point.z - z) < slack);
}

function describeRoute(route: Route): { throughStreet: boolean; throughDoor: boolean; crossesWall: boolean } {
  const city = laneCity();
  const throughStreet = city.walk.some((node) => near(route.points, node.x, node.z));
  const throughDoor = (city.interiors?.doors ?? []).some((door) => near(route.points, door.x, door.z));
  const crossesWall = route.segments.some((segment) =>
    LANE_WALLS.some((wall) => segmentHitsWall(segment.from, segment.to, wall)),
  );
  return { throughStreet, throughDoor, crossesWall };
}

function legsFrom(events: readonly MindEvent[]): DayLeg[] {
  const compiled = compileCity(laneCity());
  const legs: DayLeg[] = [];
  let choiceAction: string | null = null;
  let choiceRoute: Route | null = null;
  let lastAction: string | null = null;

  const push = (event: MindEvent): void => {
    if (!choiceAction || !choiceRoute || choiceAction === lastAction) {
      choiceAction = null;
      return;
    }
    const rooms = roomsAt(compiled, event);
    const routeInfo = describeRoute(choiceRoute);
    legs.push({
      actionId: choiceAction,
      roomId: rooms[0] ?? 'outside',
      placeId: event.placeId ?? choiceRoute.destinationId ?? 'outside',
      atSecond: event.second,
      route: choiceRoute,
      ...routeInfo,
    });
    lastAction = choiceAction;
    choiceAction = null;
  };

  for (const event of events) {
    if (event.type === 'choose') {
      choiceAction = event.decision?.actionId ?? null;
      choiceRoute = event.decision?.route ?? null;
      continue;
    }
    if (event.type === 'arrive') push(event);
    else if (event.type === 'complete' && choiceAction) push(event);
  }
  return legs;
}

/** Advance one person from midnight through the following night. */
export function runDay(person: DayPerson): DayLeg[] {
  const actions = dayActions().filter((action) => person.offered.includes(action.id));
  const mind = createMind({
    personId: person.id,
    homePlaceId: HOME,
    x: person.x,
    z: person.z,
    needs: {
      stamina: 42,
      appetite: 74,
      company: 72,
      purpose: 58,
      comfort: 64,
    },
  });
  const { events } = advanceMind(mind, 0, DAY_SIM_SECONDS, {
    city: laneCity(),
    actions,
    schedule: person.schedule,
    personality: person.personality,
  });
  return legsFrom(events);
}

export function formatDay(person: DayPerson, legs: readonly DayLeg[]): string {
  const lines = legs.map((leg) => {
    const tod = leg.atSecond % DAY_SIM_SECONDS;
    const hour = Math.floor(tod / H);
    const minute = Math.floor((tod % H) / 60);
    const clock = `${String(hour).padStart(2, '0')}:${String(minute).padStart(2, '0')}`;
    const street = leg.throughStreet ? ' along the street' : '';
    const door = leg.throughDoor ? ' through a door' : '';
    return `${clock} ${person.name} ${leg.actionId} in ${leg.roomId}${street}${door}`;
  });
  return lines.join('\n');
}
