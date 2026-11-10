# @hearth/character-mind

Needs, goals, schedules, and street pathing for people who live in one continuous city. A choice is a utility score over the actions the world offers. Nothing in this module calls a language model.

Homes, workplaces, shops, and commons sit on one ground plane (`x` and `z` in meters, Y up). The clock is sim seconds, 3600 to the hour. A schedule names a place anywhere in that city. `findRoute` walks the directed street graph from the door of the place someone is standing in to the destination's radius. With no streets yet, the walk is the straight line on the same plane. A map that carries a lot or scene key is rejected.

Arriving inside a place radius means the person is there. Room-to-room steering inside a building is not this module.

Household marks stay with the economy module. Pass `marks` and, when you have them, `spendableActionIds`. Relationships can pass `socialBias` per action id. This module does not store purses or friendships.

## Run

Node 22.18 or newer. One TypeScript package, no native addons, for macOS Apple Silicon and Windows.

```bash
cd character-mind
npm install
npm test
npm run check
```

`npm test` lists each file on the command line so the script does not depend on shell globbing.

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

- `npm test`: 32 tests passed
- `npm run check`: `tsc --noEmit` passed
- Two people, one simulated hour: 28.7 ms
- Two people, one simulated day: 1812.6 ms

The Apple Silicon and Windows binaries were not launched from this machine. The suite is plain Node and TypeScript, with no platform-specific code.
