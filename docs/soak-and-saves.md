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

## Known faults

- The long soak still tells of walks that get nowhere for two sim hours, on five of 20 seeds in
  28 days, one played person sent upstairs where there is no way back (seed 12), and lists of things that are over (a
  renovation or a meal of a home nobody lives in) being dropped by a load where the running day still has them.
- Ash House's yard boxes (`Layout.ASH_SOLIDS` but the kerb bin) block steps and are not pieces, so build mode cannot move them.
- `first-hour.txt` has no shift in it.
- `--pick=raised` (it runs `--headless` with `--build="adopt;done"`): a click at the middle of the plant goes past it to the floor.
