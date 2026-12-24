# The soak, saves and known faults

What went wrong for a player, why, and what now watches for it.

## The soak

`game/tests/Sim/Soak.cs` is a lane left running with a player who does anything: uses, walks, talks, stops, drops and
raises what is listed, changes clothes, goals, homes and pace, buys, builds, plays somebody else. Every sim hour it asks
whether what must always hold still does (needs in range, nobody stuck, nobody in two talks or homes, lists that drain,
pieces held only by someone who wants them), every day whether the purses add up, and every few days it saves, loads, and
plays the original and the copy on for six hours with the same choices: the two must stay the same.

- Short, in the suite: `SoakTests.AnythingThePlayerDoesLeavesTheLaneSound` (two seeds, four days).
- Long, a tool: `game/tools/soak.sh [DAYS=28] [SEEDS=1-20]`. `SOAK_BUILT=1` skips the build. `QUEUE=cmd` goes before `dotnet`.
- `HEARTH_PARTING=days:from-to` with `SoakTests.WhereASaveParts` steps a world and its loaded copy a second at a time and
  names the first value that parts: use it when the soak says "goes on".

## Saves

- A save goes to `save.json`, and the one it replaces is kept as `save.previous.json`. One that cannot be read is put aside
  as `save.damaged.json` and the one before it opened, with a word to the player (`AppSave.OpenSave`).
- `SaveFormat.LoadWorld` either gives a world that plays or throws `InvalidDataException`. `SaveDamageTests` spoils one
  thing at a time; `HEARTH_DAMAGE=all` spoils every place in every way (about nine minutes).
- What the sim keeps beside a person rather than in them is noted in the save (`RunNote`). Anything new kept in a
  `ConditionalWeakTable` and read by the sim belongs there too, or a loaded day goes another way.
- A scripted player (`--script`) saves in its own folder, `user://scripted`, not over the player's day.

## The sim's thread

A command that throws is dropped and reported (`SimThread.TakeFault`); the day goes on. A step that throws holds the day,
says so, refuses to save it, and still answers commands, so F9 brings the last save back.

## Scripts

In `game/scripts`, each with its command line in the first lines: `first-hour.txt` (guide, eat, talk, build, sleep, save, load) and
`build.txt` (a bed put down, undone, kept, and a visit cancelled). In build mode `click ground x,z` aims through build
mode's own camera. They run with `--headless` too (no stills then).

## People out of sight

`Away.AdvanceAway` moves someone's walk apart from the rest of what they do. While it does, their list is held back, or the list
would take them for free. `SaveMidwayTests.SomeoneOutOfSightDoesTheirListOneByOneAndLetsGoOfEachPiece` watches it.

## Walks that get nowhere

A walk is given up after eight seconds without getting nearer, and then often the same thing is chosen again: to a player,
someone pressed against a wall for hours. When the soak says "stuck", look at the route, not at the giving up. What it was:

- A wall 0.22 m thick on the edge of a grid cell touches neither cell's centre, so routes in an adopted house went through
  it (`Grid.WallBetween`), and someone in a blocked cell was started from the nearest free one, even outdoors (`NearestFreeFrom`).
- A cell no body fits in was dear, not shut (`Grid.Squeezes`), and one where a body fits only off the centre was aimed at by its
  centre (`Actions.Roomy`).
- On waking, a bench or a shift left somewhere else was taken up again: a person was put on a bench across the lane, still marked
  as upstairs, or worked a shift in a bedroom, in everyone's way (`Actions.Commit`).
- A walk to a happening is weighed again every three minutes and began afresh each time, by way of the walker's own door, so
  someone still near it went to and fro (`Actions.BeginEvent`).
- Ash House's lawn had the web build's flower beds and pot as obstacles, with nothing to see (`Layout.UNDRAWN`).

`StuckWalkTests` holds each. All of it is for the lane (`Rhythm.On`); the parity world keeps its recorded traces.

A load puts the house's own pieces where the shell has them without anyone letting go (`BuildLife.SyncBuiltins`, `loading`).

## Known faults

- Three of 20 seeds in 28 days still have a walk that gets nowhere for two hours or more, causes not looked into: seed 3 day 20
  (Mira, a visit, at 6.82,-8.84), seed 9 day 25 (Nia, to Maple's sink, at 13.27,-15.61), seed 14 day 6 (Nia, to a placed sink or
  desk, at 6.16,-17.86).
- A household whose only bed was cleared does not sleep: they stay exhausted and take one short wash after another all night.
- For one step after a purse is spent from late in it, the money shown is the old amount; the next step puts it right.
- `first-hour.txt` has no shift in it.
- `--pick=raised` (it runs `--headless` with `--build="adopt;done"`): a click at the middle of the plant goes past it to the floor.
