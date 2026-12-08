import type { FurniturePiece } from "../building/model.ts";
import { CAREERS } from "../economy/catalog.ts";
import { depositWage } from "./link";
import { LANE_JOBS } from "./lane-jobs";
import { recordMemory } from "./memory";
import type { Agent, World } from "./types";
import { wageOf, WORK_SITES, workSiteById, type WorkSite } from "./workplaces";

/**
 * Work that comes from a place on Cinder Lane.
 * A desk, a counter, a clinic, a class, a design yard, and a shop the owner can leave
 * running all use this board. Routine copying finishes itself. The choice sticks until tomorrow.
 */

export type Attendance = "follow" | "assign" | "alone" | "watch";

export type DutyKind = "desk" | "counter" | "clinic" | "design" | "class" | "shop" | "craft" | "crossing" | "press";

export type DutyPost = {
  workplaceId: string;
  attendance: Attendance;
  /** Choice id from the previous day. It writes today's board. */
  carried: string | null;
  routineDone: boolean;
  /** The choice made today. Null until someone decides. */
  choice: string | null;
  /** What the player asked the place to do, before or instead of standing there. */
  objective: string | null;
  /** The place is in its working hours, whether or not the player is inside. */
  running: boolean;
  /** Sim-minutes the place has been open today. */
  worked: number;
  /** Unpaid sim-minutes toward the next hour while nobody is standing the shift. */
  banked: number;
  /** The design job is waiting for a piece placed in build mode. */
  wantsBuild: boolean;
  /** Furniture kind last set out for the kiln. */
  laid: string | null;
  /** How many furniture pieces were on the lot when the layout was asked for. */
  layFrom: number;
  /** Stay past the usual close. Set by a choice, cleared at midnight. */
  late: boolean;
};

export type DutyState = {
  posts: DutyPost[];
};

export type DutyFace = {
  name: string;
  role: string;
  /** Standing spot inside the room, clear of the station. */
  x: number;
  z: number;
};

export type DutyChoice = {
  id: string;
  label: string;
};

export type DutyView = {
  workplaceId: string;
  name: string;
  kind: DutyKind;
  attendance: Attendance;
  routine: string;
  routineDone: boolean;
  demand: string;
  faces: DutyFace[];
  choices: DutyChoice[];
  choice: string | null;
  running: boolean;
  open: boolean;
  laid: string | null;
};

export type DutyOrder =
  | { kind: "attend"; workplaceId: string; attendance: Attendance }
  | { kind: "skip"; workplaceId: string }
  | { kind: "choose"; workplaceId: string; choiceId: string };

const ATTENDANCE: readonly Attendance[] = ["follow", "assign", "alone", "watch"];

const KIND: Record<string, DutyKind> = {
  harbor: "desk",
  bakery: "counter",
  clinic: "clinic",
  "kiln-market": "design",
  "reading-room": "class",
  "ellison-stall": "shop",
  "dye-works": "craft",
  "orchard-rows": "craft",
  ferry: "crossing",
  press: "press",
};

/** How long routine work takes to finish on its own, in sim-minutes. */
const ROUTINE_MINUTES = 4;
/** How long an unattended place waits before the coworker decides. */
const ALONE_MINUTES = 8;
/** Extra minutes when a choice says to stay late. */
const LATE_MINUTES = 90;

type Board = {
  routine: string;
  faces: { name: string; role: string; side: number }[];
  choices: DutyChoice[];
  /** Steady pick when the player left the place to itself. */
  alone: string;
  text: (carried: string | null, laid: string | null) => string;
};

const BOARDS: Record<string, Board> = {
  harbor: {
    routine: "Copy the slips",
    faces: [
      { name: "Nia", role: "customer", side: -1.55 },
      { name: "Cal", role: "coworker", side: 1.55 },
    ],
    choices: [
      { id: "clear", label: "Clear Nia's slip" },
      { id: "hold", label: "Stay for the late boat" },
    ],
    alone: "clear",
    text: (carried) => {
      if (carried === "clear") return "Yesterday's slip is filed. A coaster left a new one. Nia is not back.";
      if (carried === "hold") return "The late boat's slip is still open. Nia came back for it.";
      return "A slip from the morning boat is on the desk. Nia is waiting at the counter.";
    },
  },
  bakery: {
    routine: "Keep the oven",
    faces: [
      { name: "Ludo", role: "customer", side: -1.55 },
      { name: "Sera", role: "customer", side: 1.55 },
    ],
    choices: [
      { id: "ludo", label: "Serve Ludo" },
      { id: "sera", label: "Serve Sera" },
    ],
    alone: "ludo",
    text: (carried) => {
      if (carried === "ludo") return "Ludo is back, and brought a neighbor. Sera left a note and did not stay.";
      if (carried === "sera") return "Sera is back for another tart. Ludo took a loaf from the stall instead.";
      return "Ludo is asking for a loaf. Sera wants the tart. The oven is hot.";
    },
  },
  clinic: {
    routine: "Write the visit",
    faces: [{ name: "Perrin", role: "patient", side: 1.4 }],
    choices: [
      { id: "see", label: "See Perrin now" },
      { id: "home", label: "Send Perrin home with a wrap" },
    ],
    alone: "see",
    text: (carried) => {
      if (carried === "see") return "Perrin is walking. Ivo is in the chair with a cut hand.";
      if (carried === "home") return "Perrin is back. The ankle is worse than yesterday.";
      return "Perrin is in the chair with a turned ankle.";
    },
  },
  "kiln-market": {
    routine: "Tend the fire",
    faces: [{ name: "Bess", role: "client", side: -1.45 }],
    choices: [
      { id: "lay", label: "Set a piece in the yard" },
      { id: "again", label: "Fire yesterday's form" },
    ],
    alone: "again",
    text: (carried, laid) => {
      if (carried === "lay") return `Bess wants another ${laid ?? "piece"} like the one set out yesterday.`;
      if (carried === "again") return "Bess wants a change. Yesterday's form is still on the yard.";
      return "Bess is waiting on a form for tomorrow's firing.";
    },
  },
  "reading-room": {
    routine: "Take the roll",
    faces: [{ name: "Nell", role: "student", side: 1.45 }],
    choices: [
      { id: "tides", label: "Teach the tide tables" },
      { id: "oven", label: "Teach the oven book" },
    ],
    alone: "tides",
    text: (carried) => {
      if (carried === "tides") return "Nell asked to go further on the tide tables.";
      if (carried === "oven") return "Nell asked to go further on the oven book.";
      return "Nell and two others are in the seats. The hour has not started.";
    },
  },
  "ellison-stall": {
    routine: "Count the purse",
    faces: [{ name: "Bram", role: "keeper", side: 1.35 }],
    choices: [
      { id: "stay", label: "Stay and serve" },
      { id: "leave", label: "Leave Bram running" },
    ],
    alone: "leave",
    text: (carried) => {
      if (carried === "stay") return "You served the lane yesterday. Bram has the morning off, and the pot is yours.";
      if (carried === "leave") return "Bram sold through yesterday. The pot is on again, and the purse is ahead.";
      return "Bram is at the stall. The broth pot is on.";
    },
  },
  "dye-works": {
    routine: "Stir the vats",
    faces: [{ name: "Rue", role: "coworker", side: -1.5 }],
    choices: [
      { id: "blue", label: "Set the blue vat" },
      { id: "rust", label: "Set the rust vat" },
    ],
    alone: "blue",
    text: (carried) => {
      if (carried === "blue") return "The stall asked for the blue skein again.";
      if (carried === "rust") return "The stall asked for the rust skein again.";
      return "Two vats are hot. The order has not named a color.";
    },
  },
  "orchard-rows": {
    routine: "Sort the fruit",
    faces: [{ name: "Tam", role: "coworker", side: 1.5 }],
    choices: [
      { id: "apples", label: "Send the apples to the bakery" },
      { id: "pears", label: "Send the pears to the stall" },
    ],
    alone: "apples",
    text: (carried) => {
      if (carried === "apples") return "The bakery asked for apples again. The pears are still in the crate.";
      if (carried === "pears") return "The stall asked for pears again. The apples are still in the crate.";
      return "An apple crate and a pear crate are on the table.";
    },
  },
  ferry: {
    routine: "Check the lines",
    faces: [{ name: "Odell", role: "passenger", side: -1.45 }],
    choices: [
      { id: "take", label: "Take Odell across" },
      { id: "hold", label: "Hold for the next boat" },
    ],
    alone: "take",
    text: (carried) => {
      if (carried === "take") return "Odell crossed yesterday. A new passenger, Wynn, is at the rail.";
      if (carried === "hold") return "Odell is still at the rail. The boat they wanted has gone.";
      return "Odell is at the rail with a bag, waiting to cross.";
    },
  },
  press: {
    routine: "Ink the plate",
    faces: [{ name: "Wes", role: "coworker", side: 1.5 }],
    choices: [
      { id: "notice", label: "Run the lane notice" },
      { id: "tide", label: "Run the tide table" },
    ],
    alone: "notice",
    text: (carried) => {
      if (carried === "notice") return "The lane notice is stacked by the door. Wes has a fresh plate.";
      if (carried === "tide") return "The tide table is stacked by the door. Wes has a fresh plate.";
      return "A plate is locked. Wes is at the feed, waiting on which sheet.";
    },
  },
};

export function dutyKind(workplaceId: string): DutyKind {
  return KIND[workplaceId] ?? "craft";
}

export function blankPost(workplaceId: string): DutyPost {
  return {
    workplaceId,
    attendance: "watch",
    carried: null,
    routineDone: false,
    choice: null,
    objective: null,
    running: false,
    worked: 0,
    banked: 0,
    wantsBuild: false,
    laid: null,
    layFrom: 0,
    late: false,
  };
}

export function seedDuties(): DutyState {
  return { posts: WORK_SITES.map((site) => blankPost(site.id)) };
}

/** Keep a save's choices and fill any place added since it was written. */
export function ensureDuties(state: DutyState | undefined): DutyState {
  const saved = new Map((state?.posts ?? []).map((post) => [post.workplaceId, post]));
  return {
    posts: WORK_SITES.map((site) => {
      const was = saved.get(site.id);
      if (!was) return blankPost(site.id);
      const attendance = ATTENDANCE.includes(was.attendance) ? was.attendance : "watch";
      return {
        ...blankPost(site.id),
        ...was,
        workplaceId: site.id,
        attendance,
        carried: typeof was.carried === "string" ? was.carried : null,
        choice: typeof was.choice === "string" ? was.choice : null,
        objective: typeof was.objective === "string" ? was.objective : null,
        laid: typeof was.laid === "string" ? was.laid : null,
      };
    }),
  };
}

export function dutyPost(world: World, workplaceId: string): DutyPost | undefined {
  return world.duties?.posts.find((post) => post.workplaceId === workplaceId);
}

function boardOf(workplaceId: string): Board | undefined {
  return BOARDS[workplaceId];
}

function standingSpot(site: WorkSite, side: number): { x: number; z: number } {
  return { x: site.doorX + side, z: site.minZ + 1.35 };
}

/** Minutes past midnight, folded into one day. */
export function minuteOfDay(minute: number): number {
  return ((minute % 1440) + 1440) % 1440;
}

/** Open and close, in minutes past midnight. `late` holds the door an hour and a half. */
export function dutyWindow(workplaceId: string, late: boolean): { open: number; close: number } | null {
  const site = workSiteById(workplaceId);
  const career = CAREERS.find((item) => item.id === site?.careerId);
  if (!career) return null;
  const open = career.shiftStartSeconds / 60;
  let close = career.shiftEndSeconds / 60;
  if (late) close = Math.min(1440, close + LATE_MINUTES);
  return { open, close };
}

export function dutyOpen(world: World, workplaceId: string, late = false): boolean {
  const window = dutyWindow(workplaceId, late);
  if (!window) return false;
  const minute = minuteOfDay(world.clock.minute);
  return minute >= window.open && minute < window.close;
}

export function dutyView(world: World, workplaceId: string): DutyView | null {
  const site = workSiteById(workplaceId);
  const board = boardOf(workplaceId);
  const post = dutyPost(world, workplaceId);
  if (!site || !board || !post) return null;
  return {
    workplaceId,
    name: site.name,
    kind: dutyKind(workplaceId),
    attendance: post.attendance,
    routine: board.routine,
    routineDone: post.routineDone,
    demand: board.text(post.carried, post.laid),
    faces: dayFaces(site, board, post.carried),
    choices: dayChoices(post.workplaceId, board, post.choice ? null : post.carried),
    choice: post.choice,
    running: post.running,
    open: dutyOpen(world, workplaceId, post.late),
    laid: post.laid,
  };
}

/** Every face standing in a workplace, for the street view. */
export function dutyFaces(world: World): { workplaceId: string; face: DutyFace }[] {
  const listed: { workplaceId: string; face: DutyFace }[] = [];
  for (const site of WORK_SITES) {
    const view = dutyView(world, site.id);
    if (!view) continue;
    for (const face of view.faces) listed.push({ workplaceId: site.id, face });
  }
  return listed;
}

function playerOf(world: World): Agent | undefined {
  return world.agents.find((agent) => agent.role === "player");
}

function note(world: World, workplaceId: string, text: string): void {
  const player = playerOf(world);
  if (!player) return;
  recordMemory(world, player, { text, place: workplaceId, weight: 28, slant: 0.15 });
}

export function markAttendance(world: World, workplaceId: string, attendance: Attendance): void {
  const post = dutyPost(world, workplaceId);
  if (!post || !ATTENDANCE.includes(attendance)) return;
  post.attendance = attendance;
}

export function skipRoutine(world: World, workplaceId: string): void {
  const post = dutyPost(world, workplaceId);
  if (!post) return;
  post.routineDone = true;
}

function applyChoice(world: World, post: DutyPost, choiceId: string): void {
  const board = boardOf(post.workplaceId);
  if (!board || !board.choices.some((choice) => choice.id === choiceId)) return;
  post.objective = choiceId;
  if (choiceId === "lay") {
    post.wantsBuild = true;
    post.layFrom = world.building?.furniture?.length ?? 0;
    post.choice = null;
    return;
  }
  post.choice = choiceId;
  post.wantsBuild = false;
  if ((post.workplaceId === "harbor" || post.workplaceId === "ferry") && choiceId === "hold") post.late = true;
  if (post.workplaceId === "ellison-stall" && choiceId === "leave") post.attendance = "alone";
  const label = board.choices.find((choice) => choice.id === choiceId)?.label ?? choiceId;
  const site = workSiteById(post.workplaceId);
  note(world, post.workplaceId, `${label} at the ${site?.name ?? "workplace"}.`);
}

export function chooseDuty(world: World, workplaceId: string, choiceId: string): void {
  const post = dutyPost(world, workplaceId);
  if (!post) return;
  applyChoice(world, post, choiceId);
}

/** After build mode closes, the newest piece is what the kiln fires. */
export function settleLay(world: World): void {
  for (const post of world.duties?.posts ?? []) {
    if (!post.wantsBuild && post.objective !== "lay") continue;
    if (post.choice === "lay") {
      post.wantsBuild = false;
      continue;
    }
    const pieces = world.building?.furniture ?? [];
    const added = pieces.slice(Math.max(0, post.layFrom));
    post.wantsBuild = false;
    if (added.length === 0) continue;
    const piece: FurniturePiece = added[added.length - 1];
    const name = (piece.catalog ?? piece.kind).replaceAll("_", " ");
    post.laid = name;
    post.choice = "lay";
    post.objective = "lay";
    const site = workSiteById(post.workplaceId);
    note(world, post.workplaceId, `Set a ${name} out for ${site?.name ?? "the firing"}.`);
  }
}

/** What yesterday's pick is called today. The id stays, so the place still knows which thread it is. */
const NEXT_LABEL: Record<string, Record<string, Record<string, string>>> = {
  harbor: {
    clear: { clear: "File the new coaster slip", hold: "Wait on Nia" },
    hold: { clear: "Close the late slip", hold: "Hold the boat again" },
  },
  bakery: {
    ludo: { ludo: "Serve Ludo and the neighbor", sera: "Answer Sera's note" },
    sera: { sera: "Bake Sera another tart", ludo: "Send a loaf after Ludo" },
  },
  ferry: {
    take: { take: "Take Wynn across", hold: "Hold the rail" },
    hold: { take: "Take Odell on the next boat", hold: "Hold again" },
  },
  press: {
    notice: { notice: "Run the notice again", tide: "Set the tide table" },
    tide: { tide: "Run the tide table again", notice: "Set the lane notice" },
  },
  "dye-works": {
    blue: { blue: "Run the blue skein again", rust: "Switch the vat to rust" },
    rust: { rust: "Run the rust skein again", blue: "Switch the vat to blue" },
  },
  "orchard-rows": {
    apples: { apples: "Send apples to the bakery again", pears: "Send the pears this time" },
    pears: { pears: "Send pears to the stall again", apples: "Send the apples this time" },
  },
};

function dayChoices(workplaceId: string, board: Board, carried: string | null): DutyChoice[] {
  const labels = carried ? NEXT_LABEL[workplaceId]?.[carried] : undefined;
  if (!labels) return board.choices;
  return board.choices.map((choice) => ({ id: choice.id, label: labels[choice.id] ?? choice.label }));
}

function dayFaces(site: WorkSite, board: Board, carried: string | null): DutyFace[] {
  return board.faces.flatMap((face) => {
    if (site.id === "bakery" && carried === "sera" && face.name === "Ludo") return [];
    if (site.id === "bakery" && carried === "ludo" && face.name === "Sera") return [];
    if (site.id === "ferry" && carried === "take" && face.name === "Odell") {
      return [{ name: "Wynn", role: "passenger", side: face.side }];
    }
    if (site.id === "ferry" && carried === "hold") return [face];
    return [face];
  }).map((face) => {
    const spot = standingSpot(site, face.side);
    return { name: face.name, role: face.role, x: spot.x, z: spot.z };
  });
}

/** Midnight: yesterday's choice is what the place asks for today. A held boat stays late. */
export function rollDuties(world: World): void {
  for (const post of world.duties?.posts ?? []) {
    if (post.choice) post.carried = post.choice;
    const carried = post.carried;
    post.choice = null;
    post.objective = null;
    post.routineDone = false;
    post.worked = 0;
    post.banked = 0;
    post.wantsBuild = false;
    const held = (post.workplaceId === "harbor" || post.workplaceId === "ferry") && carried === "hold";
    post.late = held;
  }
}

function someoneStanding(world: World, workplaceId: string): boolean {
  return world.agents.some((agent) => agent.action?.type === "shift" && agent.action.workplaceId === workplaceId);
}

/**
 * The place keeps its hours when the player is elsewhere.
 * Routine work finishes itself. A place left alone makes the steady choice and still pays.
 * Standing a shift is paid by `accrueShift`, so this does not pay a second time.
 */
export function advanceDuties(world: World, simMinutes: number): void {
  if (!(simMinutes > 0) || !world.duties) return;
  for (const post of world.duties.posts) {
    const open = dutyOpen(world, post.workplaceId, post.late);
    post.running = open;
    if (!open) continue;
    post.worked += simMinutes;
    if (!post.routineDone && post.worked >= ROUTINE_MINUTES) post.routineDone = true;
    if (post.attendance === "alone" && !post.choice && post.worked >= ALONE_MINUTES) {
      const board = boardOf(post.workplaceId);
      const pick = post.objective ?? board?.alone;
      if (pick && pick !== "lay") applyChoice(world, post, pick);
    }
    // The Ellison stall already pays through the lane shop. A second wage would double the hour.
    if (post.workplaceId === "ellison-stall") continue;
    if (post.attendance !== "alone" || someoneStanding(world, post.workplaceId)) continue;
    const site = workSiteById(post.workplaceId);
    const wage = site ? wageOf(site) : 0;
    if (wage <= 0) continue;
    const holderId = LANE_JOBS.find((job) => job.workplaceId === post.workplaceId)?.characterId;
    const holder = world.agents.find((agent) => agent.id === holderId);
    if (!holder) continue;
    post.banked += simMinutes;
    while (post.banked + 1e-2 >= 60) {
      post.banked -= 60;
      depositWage(world, holder, wage);
    }
  }
}

export function applyDuty(world: World, order: DutyOrder): void {
  if (order.kind === "attend") {
    markAttendance(world, order.workplaceId, order.attendance);
    return;
  }
  if (order.kind === "skip") {
    skipRoutine(world, order.workplaceId);
    return;
  }
  chooseDuty(world, order.workplaceId, order.choiceId);
}
