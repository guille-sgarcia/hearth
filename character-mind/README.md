# @hearth/character-mind

Earlier TypeScript package. The game you open is the Godot 4 C# project in `godot/`, and its needs, schedules, and jobs live in `sim/Hearth.Sim`. This folder is not that project. `npm run life` still serves a browser preview of this package. It is not how you play Hearth.

Needs, goals, schedules, and street pathing for people who live in one continuous city. A choice is a utility score over the actions the world offers. Nothing in this module calls a language model.

Homes, workplaces, shops, and commons sit on one ground plane (`x` and `z` in meters, Y up). The clock is sim seconds, 3600 to the hour. A schedule names a place anywhere in that city. `findRoute` walks the directed street graph from the door of the place someone is standing in to the destination's radius. With no streets yet, the walk is the straight line on the same plane. A map that carries a lot or scene key is rejected.

An action may name a `spotId` (a bed, pantry, desk, or chair). The walk then continues through that building's doorways and stops on the spot, not on the place radius. `src/lane.ts` is one such neighborhood: Ash House, Birch House, a workshop, and a market. Decisions there send people to sleep, eat, work, and visit.

Household marks stay with the economy module. Pass `marks` and, when you have them, `spendableActionIds`. Relationships can pass `socialBias` per action id. This module does not store purses or friendships.

## Run

Node 22.18 or newer. One TypeScript package, no native addons, for macOS Apple Silicon and Windows.

```bash
cd character-mind
npm install
npm test
npm run check
npm run life
```

`npm test` lists each file on the command line so the script does not depend on shell globbing. `npm run life` serves the lane preview at http://127.0.0.1:4177/life/ . Mira sleeps, Jonah eats, Ada works the morning shift, and Bo walks over to Birch House. Add `?seconds=40` to open on that moment.

`runDay` plays the same rooms and streets from midnight to the next midnight. Needs and schedules choose the stops: breakfast at the Ash pantry, a shift at the workshop, lunch or supper at the market counter, a visit to the Birch parlor, and sleep in the Ash bedroom. The lane preview is unchanged.

## What a caller does

```ts
import { advanceMind, createMind } from '@hearth/character-mind';

const mind = createMind({ personId, homePlaceId, x, z });
const { state, events } = advanceMind(mind, simSecond, elapsedSeconds, {
  city,
  actions,
  schedule,
});
```

`serializeMind` / `parseMind` use schema version 1.

## Verified here

On this Linux x64 host, Node v22.23.4:

- `npm test`: 41 tests passed
- `npm run check`: `tsc --noEmit` passed
- The lane test walks four people through doorways until they are sleeping, eating, working, and visiting
- Two people, one simulated hour: 28.7 ms
- Two people, one simulated day: 1812.6 ms

The Apple Silicon and Windows binaries were not launched from this machine. The suite is plain Node and TypeScript, with no platform-specific code.
