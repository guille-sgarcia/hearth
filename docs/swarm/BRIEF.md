# Swarm brief

For new 3D assets, follow the [model standard](../MODEL-STANDARD.md).

Read this first, then `docs/successor-plan.md`. Hearth is a native Mac and Windows life sim (Godot 4.7.2 .NET, C#, .NET 8). The game is `game/`; never touch `src/`, `src-tauri/`, `build/`, `character-mind/`, `relationships/` (retired).

Goal: a game people love more than The Sims 4. Its promise: *they remember, they react, and you can see why.*

## Working rules
- Branch from `origin/swarm/base` in the checkout you were given: `git fetch origin && git switch -C swarm/<stream> origin/swarm/base`. Push only your own `swarm/<stream>` branch. Never push to `main`, `swarm/base` or another stream, never force-push, never open or merge a PR.
- Commit often in small commits with plain messages. Push at every working milestone so nothing is lost. End commit messages with a `Co-Authored-By:` line for the tool you are.
- Stay in your stream's files. If you must touch a shared file (`Types.cs`, `Save.cs`, `World.cs`, `Simulate.cs`, `Main.cs`, `PlaySession.cs`, `Hud*`), make the smallest additive edit and list it in your report.
- New saved fields are optional, repaired on load, and old saves must still load. Only the `homes` stream may bump the save schema.
- Finish what you start. A smaller thing that works beats a larger thing half wired. No placeholder, no "coming soon", no dead buttons.
- New rules get tests in `game/tests`. If goldens move because of an intended rule change, regenerate them (`HEARTH_REGEN_GOLDEN=1`, see `game/PORT-STATUS.md`) and say why.
- Romance and anything like it is adults only, through `Grown`. Keep that gate intact.
- Report honestly: what works and how you saw it, what you did not check, what is weak.
- Do the work yourself, without subagents.

## Look
Anything visible is checked in a real picture, not only in code. Look at your own stills and fix what is ugly before you report.

## Machines
Heavy means a full test run, a game run, an export or an import. One heavy job at a time per machine. Prefer `dotnet test --filter` while working and one full run at the end.

**Tower (Linux, GTX 1050 Ti, 8 GB, shared).** `. /srv/bulk/artifacts/hearth-tools/env.sh` gives `dotnet` and `$GODOT`. Run every heavy command as `flock -o /srv/bulk/artifacts/hearth-tools/heavy.lock <command>`. Run the game with `DISP=<your own number 80-96> /srv/bulk/artifacts/hearth-tools/xrun.sh $GODOT --path game ...` and set `XDG_DATA_HOME=/srv/bulk/artifacts/hearth-tools/ud-<stream>`. Pictures and output go to `/srv/bulk/artifacts/hearth-swarm/<stream>`, never the system disk.

**MacBook Air and Windows desktop.** Portable tools go in `~/tower-work/tools`, shared by all jobs; check there before downloading. .NET 8 SDK: Microsoft's `dotnet-install` script with an install dir. Godot: `Godot_v4.7.2-stable_mono_*` from `github.com/godotengine/godot-builds/releases/tag/4.7.2-stable`, checked against its `SHA512-SUMS.txt`. Install nothing system-wide, change no system or security setting, and leave every other folder alone. Take a lock for heavy work: create the directory `~/tower-work/heavy.lock` (creation fails if held; wait and retry), and remove it afterwards, also on failure. The desktop has little memory: no game runs there, and `dotnet test` with `-m:1`. Delete large output when done, but leave the tools.

First run in a checkout: `game/tools/sync-models.sh`, `dotnet build game/Hearth.csproj`, and for the game `$GODOT --headless --path game --import`.

## Final report
Branch and commit, what a player will notice, files touched outside your stream, tests run with numbers, paths of stills, known faults.
