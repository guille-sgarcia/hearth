import assert from 'node:assert/strict';
import { describe, it } from 'node:test';

import {
  advance,
  buildHousehold,
  cityHourlyWage,
  createEconomy,
  DAY_SIM_SECONDS,
  DEFAULT_BUDGET_SHARES,
  hourlyMarks,
  HOUR_SIM_SECONDS,
  MILL_LOFT_RENT,
  placeById,
  quotedPrice,
  trySpend,
} from '../../src/economy/index.ts';
import type { CareerStep, EconomyState, Household } from '../../src/economy/index.ts';

const STARTING_MARKS = 40;

function household(state: EconomyState, id: string): Household {
  const found = state.households.find((item) => item.id === id);
  assert.ok(found);
  return found;
}

function worker(id: string, memberId: string, careerId: string, workplacePlaceId: string): Household {
  return buildHousehold({
    id,
    residencePlaceId: 'mill-loft',
    memberIds: [memberId],
    marks: STARTING_MARKS,
    weeklyRentMarks: MILL_LOFT_RENT,
    budgetShares: DEFAULT_BUDGET_SHARES,
    employments: [
      {
        characterId: memberId,
        careerId,
        workplacePlaceId,
        stepIndex: 0,
        blocksOnStep: 0,
        bankedSimSeconds: 0,
      },
    ],
  });
}

function stepAt(steps: readonly CareerStep[], index: number): CareerStep {
  const step = steps[index];
  assert.ok(step);
  return step;
}

/** Stand one character on their workplace for `hours` of that career's shift. */
function workHours(state: EconomyState, characterId: string, careerId: string, placeId: string, hours: number): EconomyState {
  const career = state.careers.find((item) => item.id === careerId);
  const place = placeById(state.city, placeId);
  assert.ok(career && place);
  const atWork = { characterId, x: place.x, z: place.z };
  let next = state;
  let left = hours * HOUR_SIM_SECONDS;
  while (left > 0) {
    const day = Math.floor(next.clockSimSeconds / DAY_SIM_SECONDS) * DAY_SIM_SECONDS;
    const into = next.clockSimSeconds - day;
    if (into < career.shiftStartSeconds) {
      next = advance(next, [], career.shiftStartSeconds - into);
      continue;
    }
    if (into >= career.shiftEndSeconds) {
      next = advance(next, [], DAY_SIM_SECONDS - into);
      continue;
    }
    const slice = Math.min(career.shiftEndSeconds - into, left);
    next = advance(next, [atWork], slice);
    left -= slice;
  }
  return next;
}

function wagesFor(state: EconomyState, characterId: string) {
  return state.ledger.filter(
    (entry) => entry.kind === 'wage' && entry.characterId === characterId,
  );
}

describe('more jobs and shops on the same city plane', () => {
  it('pays a bakery week across three steps and reprices the ferry pass from that wage', () => {
    const start = createEconomy({
      households: [worker('moss', 'lina-moss', 'bakery', 'bakery-oven')],
    });
    assert.equal(start.city.id, 'cinder-reach');
    const bakery = start.careers.find((item) => item.id === 'bakery');
    const loaf = start.actions.find((action) => action.id === 'morning-loaf');
    const cake = start.actions.find((action) => action.id === 'seed-cake');
    const tart = start.actions.find((action) => action.id === 'oven-tart');
    const pass = start.actions.find((action) => action.id === 'ferry-pass');
    const oven = placeById(start.city, 'bakery-oven');
    const counter = placeById(start.city, 'oven-counter');
    const kiosk = placeById(start.city, 'ferry-kiosk');
    assert.ok(bakery && loaf && cake && tart && pass && oven && counter && kiosk);
    const ovenHand = stepAt(bakery.steps, 0);
    const loafBaker = stepAt(bakery.steps, 1);
    const master = stepAt(bakery.steps, 2);
    const shiftHours = (bakery.shiftEndSeconds - bakery.shiftStartSeconds) / HOUR_SIM_SECONDS;
    const firstHours = ovenHand.blocksToPromote;
    const secondHours = loafBaker.blocksToPromote;
    assert.ok(firstHours && secondHours);
    const weekHours = shiftHours * 7;
    const thirdHours = weekHours - firstHours - secondHours;
    assert.ok(thirdHours > 0);
    assert.equal(master.blocksToPromote, null);

    const openingWage = hourlyMarks(ovenHand);
    assert.equal(cityHourlyWage(start), openingWage);
    assert.equal(quotedPrice(start, pass), openingWage * (pass.wageHours ?? 1));
    assert.equal(quotedPrice(start, tart), openingWage * (tart.wageHours ?? 1));
    assert.equal(tart.wageHours, 2);
    assert.equal(quotedPrice(start, loaf), loaf.cost);
    assert.equal(quotedPrice(start, cake), cake.cost);
    assert.notEqual(quotedPrice(start, pass), pass.cost);

    const boughtPass = trySpend(start, 'lina-moss', 'ferry-pass', { x: kiosk.x, z: kiosk.z });
    assert.equal(boughtPass.accepted, true);
    if (!boughtPass.accepted) return;
    assert.equal(household(boughtPass.state, 'moss').marks, STARTING_MARKS - openingWage);

    const state = workHours(boughtPass.state, 'lina-moss', 'bakery', 'bakery-oven', weekHours);
    const paid = wagesFor(state, 'lina-moss');
    assert.equal(paid.length, weekHours);
    assert.ok(paid.slice(0, firstHours).every((entry) => entry.kind === 'wage' && entry.marks === ovenHand.marks && entry.stepId === ovenHand.id && entry.placeId === 'bakery-oven'));
    assert.ok(
      paid
        .slice(firstHours, firstHours + secondHours)
        .every((entry) => entry.kind === 'wage' && entry.marks === loafBaker.marks && entry.stepId === loafBaker.id),
    );
    assert.ok(paid.slice(firstHours + secondHours).every((entry) => entry.kind === 'wage' && entry.marks === master.marks && entry.stepId === master.id));
    const earned =
      firstHours * ovenHand.marks + secondHours * loafBaker.marks + thirdHours * master.marks;
    assert.equal(
      paid.reduce((sum, entry) => sum + (entry.kind === 'wage' ? entry.marks : 0), 0),
      earned,
    );
    const job = household(state, 'moss').employments[0];
    assert.equal(job?.stepIndex, 2);
    assert.equal(job?.blocksOnStep, thirdHours);
    assert.equal(household(state, 'moss').marks, STARTING_MARKS - openingWage + earned);
    assert.equal(household(state, 'moss').residencePlaceId, 'mill-loft');

    const masterWage = hourlyMarks(master);
    assert.equal(cityHourlyWage(state), masterWage);
    assert.ok(masterWage > openingWage);
    assert.equal(quotedPrice(state, pass), masterWage);
    assert.equal(quotedPrice(state, tart), masterWage * 2);
    assert.equal(quotedPrice(state, loaf), loaf.cost);
    assert.equal(quotedPrice(state, cake), cake.cost);

    const beforeLoaf = household(state, 'moss').marks;
    const boughtLoaf = trySpend(state, 'lina-moss', 'morning-loaf', { x: counter.x, z: counter.z });
    assert.equal(boughtLoaf.accepted, true);
    if (!boughtLoaf.accepted) return;
    assert.equal(household(boughtLoaf.state, 'moss').marks, beforeLoaf - loaf.cost);
    const tartPrice = quotedPrice(boughtLoaf.state, tart);
    const boughtTart = trySpend(boughtLoaf.state, 'lina-moss', 'oven-tart', { x: counter.x, z: counter.z });
    assert.equal(boughtTart.accepted, true);
    if (!boughtTart.accepted) return;
    assert.equal(household(boughtTart.state, 'moss').marks, beforeLoaf - loaf.cost - tartPrice);
    assert.equal(tartPrice, masterWage * 2);
  });

  it('promotes the ferry and the dye works, and keeps the skein at its listed price', () => {
    const ferryStart = createEconomy({
      households: [worker('voss', 'edder-voss', 'ferry', 'ferry-shed')],
    });
    const ferry = ferryStart.careers.find((item) => item.id === 'ferry');
    const pass = ferryStart.actions.find((action) => action.id === 'ferry-pass');
    const skein = ferryStart.actions.find((action) => action.id === 'vat-skein');
    const kiosk = placeById(ferryStart.city, 'ferry-kiosk');
    const dyeStall = placeById(ferryStart.city, 'dye-stall');
    assert.ok(ferry && pass && skein && kiosk && dyeStall);
    const pole = stepAt(ferry.steps, 0);
    const coxswain = stepAt(ferry.steps, 1);
    const pilot = stepAt(ferry.steps, 2);
    const poleHours = pole.blocksToPromote;
    assert.ok(poleHours);
    assert.equal(cityHourlyWage(ferryStart), hourlyMarks(pole));
    assert.equal(quotedPrice(ferryStart, pass), hourlyMarks(pole));
    assert.equal(quotedPrice(ferryStart, skein), skein.cost);

    const ferried = workHours(ferryStart, 'edder-voss', 'ferry', 'ferry-shed', poleHours + 1);
    const ferryWages = wagesFor(ferried, 'edder-voss');
    assert.equal(ferryWages.length, poleHours + 1);
    assert.ok(ferryWages.slice(0, poleHours).every((entry) => entry.kind === 'wage' && entry.marks === pole.marks && entry.stepId === pole.id && entry.placeId === 'ferry-shed'));
    const lastFerry = ferryWages.at(-1);
    assert.ok(lastFerry && lastFerry.kind === 'wage');
    assert.equal(lastFerry.stepId, coxswain.id);
    assert.equal(lastFerry.marks, coxswain.marks);
    assert.equal(household(ferried, 'voss').employments[0]?.stepIndex, 1);
    assert.notEqual(lastFerry.stepId, pilot.id);
    const ferryEarned = poleHours * pole.marks + coxswain.marks;
    assert.equal(household(ferried, 'voss').marks, STARTING_MARKS + ferryEarned);
    assert.equal(cityHourlyWage(ferried), hourlyMarks(coxswain));
    assert.equal(quotedPrice(ferried, pass), hourlyMarks(coxswain));
    assert.ok(quotedPrice(ferried, pass) > quotedPrice(ferryStart, pass));
    assert.equal(quotedPrice(ferried, skein), skein.cost);

    const passPrice = quotedPrice(ferried, pass);
    const boughtPass = trySpend(ferried, 'edder-voss', 'ferry-pass', { x: kiosk.x, z: kiosk.z });
    assert.equal(boughtPass.accepted, true);
    if (!boughtPass.accepted) return;
    assert.equal(household(boughtPass.state, 'voss').marks, STARTING_MARKS + ferryEarned - passPrice);

    const dyeStart = createEconomy({
      households: [worker('quill', 'sera-quill', 'dye-works', 'dye-works')],
    });
    const dye = dyeStart.careers.find((item) => item.id === 'dye-works');
    assert.ok(dye);
    const vat = stepAt(dye.steps, 0);
    const colorist = stepAt(dye.steps, 1);
    const master = stepAt(dye.steps, 2);
    const vatHours = vat.blocksToPromote;
    assert.ok(vatHours);
    assert.equal(cityHourlyWage(dyeStart), hourlyMarks(vat));
    assert.equal(quotedPrice(dyeStart, skein), skein.cost);

    const dyed = workHours(dyeStart, 'sera-quill', 'dye-works', 'dye-works', vatHours + 1);
    const dyeWages = wagesFor(dyed, 'sera-quill');
    assert.equal(dyeWages.length, vatHours + 1);
    assert.ok(dyeWages.slice(0, vatHours).every((entry) => entry.kind === 'wage' && entry.marks === vat.marks && entry.stepId === vat.id && entry.placeId === 'dye-works'));
    const lastDye = dyeWages.at(-1);
    assert.ok(lastDye && lastDye.kind === 'wage');
    assert.equal(lastDye.stepId, colorist.id);
    assert.equal(lastDye.marks, colorist.marks);
    assert.equal(household(dyed, 'quill').employments[0]?.stepIndex, 1);
    assert.ok((colorist.blocksToPromote ?? 0) > 1);
    assert.ok(master.marks > colorist.marks);
    const dyeEarned = vatHours * vat.marks + colorist.marks;
    assert.equal(household(dyed, 'quill').marks, STARTING_MARKS + dyeEarned);
    assert.equal(quotedPrice(dyed, skein), skein.cost);
    assert.equal(cityHourlyWage(dyed), hourlyMarks(colorist));

    const boughtSkein = trySpend(dyed, 'sera-quill', 'vat-skein', { x: dyeStall.x, z: dyeStall.z });
    assert.equal(boughtSkein.accepted, true);
    if (!boughtSkein.accepted) return;
    assert.equal(household(boughtSkein.state, 'quill').marks, STARTING_MARKS + dyeEarned - skein.cost);
  });
});
