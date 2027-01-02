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

- Every save is a slot in `saves/` (`SaveSlots`): the player's named ones, and for each game its own quick save (`quick-GAME`) and three
  autosaves (`auto-GAME-1` to `3`). The old `save.json` all games shared still opens and is never written again.
- A save is written whole and flushed under a name of its own before anything else is touched. The bytes of the save it
  replaces are put beside it, the new one takes its place, and only then do they become `ID.previous.json` if they were sound, or
  `ID.damaged.json` if not. So the slot always holds a whole save, and a save that fails leaves the older backup as it was. Sound means that its own check fits (below); for a save from before there was one, that its SHA-256 is the one on its card, or that it loads (`AppSave.WriteSave`). All of it
  happens on a worker.
- A save carries its own check (`SaveCheck`): it begins with `"check"`, the SHA-256 of all that follows, and ends with `"checked": true`. One changed
  digit is found, with or without the card. A save with neither is from before and opens as it did. So a save edited by hand counts as damaged,
  unless both are taken out of it.
- A question about a save is about the very one the player saw (`SaveSlot.Mark`: length, time and checksum). Delete, rename, load and save-over take
  that, not a slot's name, and do nothing if another stands there by then (`SaveChangedException`); the list is then made again.
- The list does not read a file that has the length and time its card has; damage that keeps both is found when it is opened. It is made off the
  drawing thread. A folder that cannot be listed is said on the title screen, and the game goes on.
- Not to be read is not damaged. A file another program holds (a virus scanner, a cloud folder) is tried again for some two seconds;
  then the save fails, says so and has moved nothing. The list shows such a slot from its card.
- A damaged save opens as the one before it, with a word to the player. Opening moves nothing.
- The card and the picture only dress the list. If they cannot be written the save has still succeeded, and a card that is not of its
  save (another checksum) is not believed.
- Several copies of the game may be open: a change to the saves holds `saves.lock`, for ten seconds at the most.
- A save from before games had names gets one from its own text, the same each time. A named save opened while a later named one of the
  same game exists goes on under a new name, so the two ways the game went keep autosaves of their own.
- Nobody leaves past an unfinished save (`SaveDesk`). Quit, the title screen and the window's own button take one road: "Saving the
  day…", after six seconds a choice to wait on or go without it, and a choice when it failed. The end of the process waits for the
  saves without a limit, unless the player gave them up; only then does `WayOut`'s watchdog start.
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
- A cell no body fits in was dear, not shut, and one where a body fits only off the centre was aimed at by its
  centre (`Actions.Roomy`).
- A cell counted as open when a body fits somewhere in it, though only at one end: the way between a placed sink and the wall was
  tried until the net ended it. Now a body has to get from the side it came in by to the side it leaves by (`Grid.GoesThrough`).
- On waking, a bench or a shift left somewhere else was taken up again: a person was put on a bench across the lane, still marked
  as upstairs, or worked a shift in a bedroom, in everyone's way (`Actions.Commit`).
- A walk to a happening is weighed again every three minutes and began afresh each time, by way of the walker's own door, so
  someone still near it went to and fro (`Actions.BeginEvent`).
- Ash House's lawn had the web build's flower beds and pot as obstacles, with nothing to see (`Layout.UNDRAWN`).

- Someone creeping sideways along a corner was always a hair nearer, so no way round was looked for (`Actions.ProgressGo`: a
  tenth of the step at least).
- Out of sight at night, whoever is not in bed chooses afresh on the hour, and a long walk home to eat was dropped each time
  (`Away.CatchUpDay`): someone hungry on the way to a meal is let get there.
- Not every "stuck" is a walk that is blocked. The soak looks once an hour, and someone going to and fro can be at the same
  spot each time. Replay the save made before it, a substep at a time. Nia, exhausted in a house with no bed, had every wash
  broken off for being exhausted; Mira went from one empty friend's house to the other; a stranger asked to a party was turned
  away at the door and came back.

`StuckWalkTests` and `HeadwayTests` hold each. All of it is for the lane (`Rhythm.On`); the parity world keeps its recorded traces.

### The net

`Headway` watches each resident's walk once a sim minute, across however many times it is given up and begun again. After 15
minutes walking within a metre of one spot, or that long (and the time a detour takes) without less way left to go, the errand
is let go and left out of what they choose from: two hours for a piece, a visit or a happening, half an hour for a person or
work. Nobody is moved, and the player's person is left alone. A use means something else is wrong, so each is kept
(`Headway.UsesOf`) and the soak prints it as a line with `net` in it. It is not counted as a fault.

## A night without a bed

`Makeshift`: with no bed at home that can be reached and is not slept in, the sofa, else a chair, else the floor. Energy stops
at 80, 65 and 55, and the mood says why. The player finds the first two on the piece's own menu.
On the floor they lie where the whole body has room (`Makeshift.LyingRoom`). `no-bed.txt` takes stills of a chair and the floor.

A load puts the house's own pieces where the shell has them without anyone letting go (`BuildLife.SyncBuiltins`, `loading`).

## Known faults

- Two people standing idle in a passage someone needs still stop them until the net does (seed 17, in Ash House's kitchen).
- In a soak a played person once began the orchard's shift in the street, how is not known. An arrival now has to be at the workplace.
- `first-hour.txt` has no shift in it.
- `--pick=raised` (it runs `--headless` with `--build="adopt;done"`): a click at the middle of the plant goes past it to the floor.
