import { CAREERS } from "../economy/catalog.ts";
import { depositWage, spendPurse } from "./link";
import { recordMemory } from "./memory";
import { ECONOMY_SECONDS_PER_SIM_MINUTE, minutesInShift } from "./shift";
import type { Agent, World } from "./types";
import { insideWorkplace, workSiteById } from "./workplaces";

/**
 * The Ellison stall already stands on Cinder Lane. Jonah keeps it.
 * While it is open it pays his household's one purse, including when the
 * player is inside a house. This is simple money: no second ledger, and this
 * module does not take rent.
 */
export const LANE_SHOP_ID = "ellison-stall";
export const SHOP_KEEPER_ID = "jonah";

const KEEPER_CAREER = "stall-keeper";

function keeperCareer() {
  return CAREERS.find((career) => career.id === KEEPER_CAREER);
}

/** Shop hours, in minutes after midnight. Closed when the career is missing. */
export function shopWindow(): { open: number; close: number } {
  const career = keeperCareer();
  if (!career) return { open: 0, close: 0 };
  return { open: career.shiftStartSeconds / 60, close: career.shiftEndSeconds / 60 };
}

export function shopOpen(minuteOfDay: number): boolean {
  const { open, close } = shopWindow();
  const minute = ((minuteOfDay % 1440) + 1440) % 1440;
  return minute >= open && minute < close;
}

/** Marks for one hour the stall is open. Zero when the career is missing. */
export function shopHourlyMarks(): number {
  return keeperCareer()?.steps[0]?.marks ?? 0;
}

/**
 * Buy one serving at the open stall. The price leaves the buyer's household purse.
 * A closed stall, a buyer who is not inside it, or a short purse changes nothing.
 * Returns the marks taken.
 */
export function buyFromOpenStall(world: World, agent: Agent): number {
  if (!shopOpen(world.clock.minute)) return 0;
  const site = workSiteById(LANE_SHOP_ID);
  if (!site || insideWorkplace(agent.x, agent.z)?.id !== site.id) return 0;
  const price = shopHourlyMarks();
  if (price <= 0 || !spendPurse(world, agent, price, site.id, "stall-broth")) return 0;
  return price;
}

/**
 * How much tending the stall appeals. Null when this person is not the keeper,
 * the stall is shut, or a meal or a sleep matters more.
 * Already standing the stall is not a new errand.
 */
export function tendOffer(world: World, agent: Agent): number | null {
  if (agent.id !== SHOP_KEEPER_ID || !shopOpen(world.clock.minute)) return null;
  if (agent.needs.hunger < 36 || agent.needs.energy < 30) return null;
  const site = workSiteById(LANE_SHOP_ID);
  if (!site) return null;
  const distance = Math.hypot(site.useX - agent.x, site.useZ - agent.z);
  if (distance < 1.4) return null;
  return 46 - distance * 0.02;
}

/**
 * Bank open-stall time and pay whole hours into the household purse.
 * The player can be in a house the whole time: the stall still pays.
 * Returns the marks just paid.
 */
export function operateShop(world: World, simMinutes: number): number {
  if (!(simMinutes > 0)) return 0;
  const career = keeperCareer();
  const step = career?.steps[0];
  const keeper = world.agents.find((agent) => agent.id === SHOP_KEEPER_ID);
  if (!career || !step || !keeper) return 0;
  // A shift already standing this stall pays the same hour. Do not pay it twice.
  if (world.agents.some((agent) => agent.action?.type === "shift" && agent.action.workplaceId === LANE_SHOP_ID)) return 0;
  const now = world.clock.day * 1440 + world.clock.minute;
  const worked = minutesInShift(now - simMinutes, simMinutes, career.shiftStartSeconds / 60, career.shiftEndSeconds / 60);
  if (worked <= 0) return 0;
  let banked = (world.shopBank ?? 0) + worked * ECONOMY_SECONDS_PER_SIM_MINUTE;
  let paid = 0;
  while (banked + 1e-2 >= step.blockSimSeconds) {
    banked -= step.blockSimSeconds;
    depositWage(world, keeper, step.marks);
    paid += step.marks;
  }
  world.shopBank = Math.max(0, banked);
  if (paid > 0) {
    recordMemory(world, keeper, {
      text: `The Ellison stall paid ${paid} marks`,
      place: LANE_SHOP_ID,
      weight: 20,
      slant: 0.2,
    });
  }
  return paid;
}
