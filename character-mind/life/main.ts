/// <reference lib="dom" />
import { advanceMind, createMind } from '../src/advance.ts';
import {
  LANE_MORNING,
  LANE_WALLS,
  laneActions,
  laneCity,
  laneResidents,
  type LaneResident,
} from '../src/lane.ts';
import type { MindState, NeedValues, SolidWall } from '../src/types.ts';

const QUIET: NeedValues = {
  appetite: 0,
  stamina: 0,
  relief: 0,
  freshness: 0,
  company: 0,
  spark: 0,
  comfort: 0,
  purpose: 0,
};

const VERB: Record<string, string> = {
  sleep: 'sleeping',
  cook: 'eating',
  'work-shift': 'working',
  'visit-birch': 'visiting Birch House',
};

const ROOM_FILL: Record<string, string> = {
  'ash-hall': '#efe4d4',
  'ash-bedroom': '#e7d3c2',
  'ash-kitchen': '#e3ead6',
  'birch-hall': '#efe4d4',
  'birch-parlor': '#e4dcea',
  'work-room': '#d5e2ea',
  'market-room': '#f0e2c4',
};

interface Walker {
  resident: LaneResident;
  mind: MindState;
  trail: { x: number; z: number }[];
}

const city = laneCity();
const actions = laneActions();
const walkers: Walker[] = laneResidents().map((resident) => ({
  resident,
  mind: createMind({
    personId: resident.id,
    homePlaceId: resident.homePlaceId,
    x: resident.x,
    z: resident.z,
    needs: resident.needs,
  }),
  trail: [],
}));

let simSecond = LANE_MORNING;

const canvasEl = document.querySelector<HTMLCanvasElement>('#lane');
const clockEl = document.querySelector<HTMLElement>('#clock');
const peopleEl = document.querySelector<HTMLElement>('#people');
if (!canvasEl || !clockEl || !peopleEl) throw new Error('lane page is missing its nodes');
const canvas: HTMLCanvasElement = canvasEl;
const clock: HTMLElement = clockEl;
const people: HTMLElement = peopleEl;
const context = canvas.getContext('2d');
if (!context) throw new Error('canvas is unavailable');
const draw: CanvasRenderingContext2D = context;

const minX = -1;
const maxX = 36;
const minZ = -14;
const maxZ = 16;
const pad = 36;

function project(x: number, z: number): { x: number; y: number } {
  return {
    x: pad + ((x - minX) / (maxX - minX)) * (canvas.width - pad * 2),
    y: pad + ((maxZ - z) / (maxZ - minZ)) * (canvas.height - pad * 2),
  };
}

function line(x0: number, z0: number, x1: number, z1: number): void {
  const a = project(x0, z0);
  const b = project(x1, z1);
  draw.beginPath();
  draw.moveTo(a.x, a.y);
  draw.lineTo(b.x, b.y);
  draw.stroke();
}

function fillRect(x0: number, z0: number, x1: number, z1: number, color: string): void {
  const a = project(x0, z1);
  const b = project(x1, z0);
  draw.fillStyle = color;
  draw.fillRect(a.x, a.y, b.x - a.x, b.y - a.y);
}

function strokeWall(wall: SolidWall): void {
  const gaps = [...wall.gaps].sort((left, right) => left[0] - right[0]);
  let cursor = wall.from;
  const paint = (from: number, to: number): void => {
    if (to - from < 0.05) return;
    if (wall.axis === 'z') line(from, wall.at, to, wall.at);
    else line(wall.at, from, wall.at, to);
  };
  for (const gap of gaps) {
    paint(cursor, gap[0]);
    cursor = gap[1];
  }
  paint(cursor, wall.to);
}

function activity(mind: MindState): string {
  if (mind.phase === 'perform' && mind.actionId) return VERB[mind.actionId] ?? mind.actionId;
  if (mind.phase === 'travel' && mind.actionId) {
    const verb = VERB[mind.actionId] ?? mind.actionId;
    return `on the way, ${verb}`;
  }
  return 'pausing';
}

function clockLabel(second: number): string {
  const tod = ((second % 86400) + 86400) % 86400;
  const hour = Math.floor(tod / 3600);
  const minute = Math.floor((tod % 3600) / 60);
  return `${String(hour).padStart(2, '0')}:${String(minute).padStart(2, '0')}`;
}

function step(): void {
  for (const walker of walkers) {
    const result = advanceMind(walker.mind, simSecond, 1, {
      city,
      actions,
      schedule: walker.resident.schedule,
      decayPerSecond: QUIET,
    });
    walker.mind = result.state;
    walker.trail.push({ x: walker.mind.x, z: walker.mind.z });
    if (walker.trail.length > 48) walker.trail.shift();
  }
  simSecond += 1;
}

function render(): void {
  draw.clearRect(0, 0, canvas.width, canvas.height);
  fillRect(minX, minZ, maxX, maxZ, '#c9d3b8');
  fillRect(3.2, 0.35, 30.6, 1.75, '#d7cbb8');
  fillRect(3.3, -2.5, 4.9, 1.75, '#d7cbb8');
  fillRect(19.2, -2.5, 20.9, 1.75, '#d7cbb8');

  const rooms = city.interiors?.rooms ?? [];
  for (const room of rooms) {
    fillRect(room.minX, room.minZ, room.maxX, room.maxZ, ROOM_FILL[room.id] ?? '#efe6d8');
  }

  draw.strokeStyle = '#3a332b';
  draw.lineWidth = 3;
  draw.lineCap = 'butt';
  for (const wall of LANE_WALLS) strokeWall(wall);

  draw.font = '15px Palatino, serif';
  draw.fillStyle = '#5c5348';
  const labels: [string, number, number][] = [
    ['Ash House', 5, 15.2],
    ['Birch House', 29, 15.2],
    ['Workshop', 4, -13.2],
    ['Market', 20, -13.2],
  ];
  for (const [label, x, z] of labels) {
    const at = project(x, z);
    draw.textAlign = 'center';
    draw.fillText(label, at.x, at.y);
  }

  for (const spot of city.interiors?.spots ?? []) {
    const at = project(spot.x, spot.z);
    draw.fillStyle = '#8a8175';
    draw.fillRect(at.x - 4, at.y - 4, 8, 8);
  }

  for (const walker of walkers) {
    const first = walker.trail[0];
    if (walker.trail.length > 1 && first) {
      draw.beginPath();
      const start = project(first.x, first.z);
      draw.moveTo(start.x, start.y);
      for (const point of walker.trail) {
        const at = project(point.x, point.z);
        draw.lineTo(at.x, at.y);
      }
      draw.strokeStyle = walker.resident.color;
      draw.globalAlpha = 0.35;
      draw.lineWidth = 2;
      draw.stroke();
      draw.globalAlpha = 1;
    }
    const at = project(walker.mind.x, walker.mind.z);
    draw.beginPath();
    draw.fillStyle = walker.resident.color;
    draw.arc(at.x, at.y, 8, 0, Math.PI * 2);
    draw.fill();
    draw.lineWidth = 2;
    draw.strokeStyle = '#f7f1e6';
    draw.stroke();
    draw.fillStyle = '#241e18';
    draw.font = '600 14px Palatino, serif';
    draw.textAlign = 'center';
    draw.fillText(walker.resident.name, at.x, at.y - 14);
  }

  clock.textContent = `${clockLabel(simSecond)} on the lane`;
  people.replaceChildren(
    ...walkers.map((walker) => {
      const item = document.createElement('li');
      const name = document.createElement('span');
      name.className = 'name';
      name.textContent = walker.resident.name;
      item.append(name, ` ${activity(walker.mind)}`);
      return item;
    }),
  );
}

const skipped = Number(new URLSearchParams(location.search).get('seconds') ?? '0');
if (Number.isFinite(skipped) && skipped > 0) {
  const count = Math.min(600, Math.floor(skipped));
  for (let index = 0; index < count; index += 1) step();
}

let last = performance.now();
let bank = 0;
function frame(now: number): void {
  bank += now - last;
  last = now;
  let advanced = 0;
  while (bank >= 100 && advanced < 4) {
    step();
    bank -= 100;
    advanced += 1;
  }
  render();
  requestAnimationFrame(frame);
}

render();
requestAnimationFrame(frame);
