# Run Hearth

Hearth plays in Godot 4.7 with C#. Run `game/tools/sync-models.sh`, open `game/project.godot`, and press Play. The simulation is `game/core` (`Hearth.Core`), stepped on its own thread. It does not step inside a web view.

You need the .NET 8 SDK and a Godot 4.7 editor built with .NET (`game/Hearth.csproj` targets 4.7.2). The renderer in `project.godot` is Forward+, so the window needs Vulkan, Direct3D 12, or Metal.

```bash
cd game
dotnet test tests
dotnet build
```

`dotnet test` runs the simulation and the other core tests. `dotnet build` compiles the game assembly. The editor is what opens the window. To render a still without the editor window, see the flags in [game/README.md](../game/README.md).

## Downloads for Windows and macOS

`game/tools/export.sh OUT windows linux` makes them from Linux, with the .NET SDK, a Godot 4.7.2 .NET editor (`$GODOT`) and its
export templates; `export.sh OUT macos` needs a Mac (see "The first start" below). It also cuts the lane's first residents, so that a new player sees them at once. The version is
`config/version` in `game/project.godot`; the commit goes in beside it.

The GitHub Actions workflow `builds` runs the tests and makes both, the Mac's on a Mac. Each is then started on the system it is for, without a window
(`game/tools/starts.sh`): a new game, a save, that save loaded, a second start from it, closed by its window's button. Only
a build that did all that and ended well is kept, for two weeks on the run's page, as `Hearth-windows` or `Hearth-macos`; `untried-windows` is
the one before that, for the workflow's own use. It runs on pull requests, on `main` and on `swarm/**`. No window is opened there. For
the picture, a job of its own draws the title and the house with the Windows build on Direct3D 12's software device (`Windows-pictures`).

Told to end by the system (`SIGTERM`: a restart, `kill`), the game saves the day into the autosave, asks nothing and closes. `game/tools/told.sh` checks it on
macOS in every build. A log-off, restart or shut-down by the player comes another way: Windows sends the window two messages, and a Mac the same Quit as the
player's own, with a reason in it. The engine ends unsaved on the one and calls the log-out off on the other, so the game hears both itself (`LogOff.cs`): the day is on
the disk before the system has its answer, and a log-off that is called off changes nothing. `game/tools/logoff.sh` sends a game with a window those very messages.

Both runners are set to Spanish first, where 1.06 is written "1,06", and the start fails if anyone who lives on the lane is cut anew. Numbers are written
one way everywhere (`Neutral.cs`); a test reads the compiled code for places that are not (`CultureTests`). The log says for each person
"came with the game", "kept from before" or "cut here", when the house was first drawn, and when everybody was in it. Nobody waits for them: people who must be cut
walk in later.

The export rewrites `GodotSharp.dll`, Godot's C# side (`game/tools/keep-alive`). As it comes, a call hands the engine an array, a name or an object and
lets go of it, and the garbage collector may free it while the engine reads it: the game crashed in play, now and then. And it frees an array, a name or a variant by
its address inside the C# object, which the collector may be moving at that moment: the engine then frees whatever lies there. The tool has the value copied out first. An export whose
copy is not, byte for byte, what the tool is known to make fails (the two sums are in its `Program.cs`; `check.sh` tests the tool). The editor's own copy is compiled unoptimised and cannot do this, so a run from the editor says nothing about it. Drop the tool once
the game is on a Godot with https://github.com/godotengine/godot/pull/124820.

Ending badly now and then is not seen in one run. `game/tools/quits.sh 100 GAME` saves and quits a hundred times, `game/tools/cold.sh 20 90 GAME -- --new --watch`
starts as on a new machine, and the flag `--strain` collects garbage all the time, which brings such faults out within seconds. Use them with a window
(`QUITS_DRAW="--resolution 640x360"`) to learn anything about a player's game: the renderer of `--headless` is another one and has faults of its own
(`NoScreen.cs`). Every script that starts the game gives it a data folder of its own (`apart.sh`) and does not start it without one.

Closing waits for the save, then for work of our own (eight seconds at most), and then ends its own process with the game's exit code (`WayOut.cs`). The engine's own end is not waited for: it hands every shader back to the driver one by one, which held the window for more than four
seconds on a Windows laptop with an NVIDIA card, every time a game was closed soon after a first start. The system takes it all back at once. What the driver made of the
shaders is written for that (`ShaderKeep.cs`; `user://vulkan`, Windows and Linux). Writing costs one long picture, so it happens only where nobody sees it: in a pause, when the building tools, the creator or another
day are opened, and while another window is in front. A game closed with new shaders and none of those before waits,
out of sight, five seconds at most; at a log-off it does not, nor when the game is started again meanwhile. Shaders made since the last of those moments are lost by a crash, a kill or
a log-off, and the next start makes them again. The flag `--full-end` (or `--full-end=60`, the seconds it may take) lets the engine
end by itself, as before: what it says of things left over, and an end that crashes, are only seen so. On Windows the last forty of the hundred quits run with it. Whoever ends the game with
another code than 0 does it through `WayOut.Quit`.

A game closed while it is still being opened (the window's button, or the system's word) goes at once: nobody has played yet, so there is no day to save, and only what was still being
written is waited for. The street is put together in one go with the engine's loop standing still, so the window is listened to between two pieces (`StillOpening.cs`).

A game the system told to end and whose day could not be saved ends with code 87 and says "Closed: the day could not be saved" (`told.sh`).

If the way out hangs all the same, the process is ended from a thread of its own: exit code 86, "Way out: cut short", and a line in `way-out.txt` in the game's folder. `quits.sh`, `loads.sh` and the bench count that as a
failure (`--hang-at-end` makes one). With `--full-end` the shaders still being made are waited for first: Godot 4.7.2 cannot end while its workers have something queued, it waits for ever for one that went to sleep too early
(`WorkerThreadPool::exit_languages_threads`).

The Mac app is signed on a Mac (`game/tools/sign-macos.sh`, with Apple's `codesign` and `game/tools/macos.entitlements`). The signature
Godot writes itself passes `codesign --verify`, but macOS 26 kills the app at once: "failed parsing DER entitlements". So
an app straight from `export.sh` must go through that script before it runs. It has the hardened runtime and two entitlements, `allow-jit` and
`disable-library-validation`; .NET does not start without them, and needs no others.

### The first start

What a card draws with is made for that card and system by its driver, at a build's first start. On a Mac that took minutes (171 s on an M4 with
nothing else to do) and a window without a picture; it is 13 now. Four things do it, and each can be lost without anything failing but the wait:

- **Only what is needed.** By itself Godot has a Mac compile every variant of every shader as it loads, four times what is drawn. The preset's
  `additional_plist_content` sets `GODOT_MTL_SHADER_LOAD_STRATEGY=lazy`, which holds for an app opened from the Finder. (Started from a terminal, set it yourself.)
- **Compiled ahead.** Godot's shader baker (`shader_baker/enabled`) puts the shaders into the build in Metal's own form. That works on a Mac only, with a
  window (with `--headless` it does nothing and says nothing) and with Xcode's Metal compiler (`xcrun metal`; `export.sh` stops without it, and
  `HEARTH_BAKE=half` lets it go on with half the gain). It takes twenty minutes on GitHub's runner and adds 166 MB to the download.
- **All of the game's shaders.** The baker sees only materials that are saved, and nearly all of Hearth's are made in code. `game/tools/gather-shaders.sh` plays
  through the game and writes them to `game/warm`, which is kept in git. **Run it when a material's shader or a kind of mesh is new, and after every merge of a
  branch that brings some (the interface, objects, terrain, the club, crime, speed), and commit what changed.** It is one command, needs the project built and
  imported but neither a screen nor a card, and takes some minutes. `gather-shaders.sh --check` writes nothing and fails when one is missing, naming it and whose it
  is; the workflow `builds` does that, so a build that lacks one fails. A shader that a material has only until its settings are changed counts too: whoever changes a material
  that a mesh may already wear calls `ShaderGather.Passing` just before.
- **For the right picture.** Godot makes ready for the anti-aliasing and shadow depth of the project's settings, not for what the window has.
  `PictureRecipe.Announce` keeps the two alike; whoever adds a setting that changes how a pixel is stored must tell it there.

The Windows and the Linux build have their shaders translated ahead too, from the same `game/warm`. Translating (from Godot's words to the form a driver takes) is the same for
every card, and is the longer part of a first start there; what the driver makes of it is still made on the player's computer. It needs no Mac but something that draws: a
card and a screen, or `xvfb-run` and mesa's software Vulkan, which `export.sh` takes by itself when there is no screen. It stops when too few came out. This adds three
minutes to the export and 38 MB to the download.

What is left is done behind the loading page, once for each build: `prepared.txt` in the game's folder says for which.

### The loading page

`LoadingPage.cs` (`game/src/Menu`) is the one page for any long work: the game's name, a bar, what is being done, and a line for what the player should know. `Up` puts it up, `Far` says how far the work is,
`Say` what it is, `Lift` takes it away once what is behind it can be looked at. It draws everything by hand and at once: in the middle of long work the engine lays out no
containers and no labels. Work that holds the main thread calls `Between` between its pieces, which draws the page and listens to the window; that should be every half second.

Every start with a window has it (`Preparing.cs`), a first start also says that it is long. Behind it is a picture of the lane with the sheet and the
name already on it (`ui/boot/hearth.png`). The engine shows that same file before any of our code runs, so nothing jumps when the page follows. `game/tools/boot-picture.py` makes it from a still; it and
`LoadingPage.cs` share their measures. Until the page is there a Mac's Godot does not listen: a slow Mac stands there for half a minute after an update.

On Windows and Linux a first start works in another order. There a card makes in a minute what a Mac did not in three, and making all of it before the
street held up play. So the street is built at once behind the page, its shaders are made beside that for its own surfaces, and the page goes when the
picture runs smoothly: two seconds with thirty pictures each and no gap of over a fifth of a second (at the latest after 25 s). Look at real pictures of the screen after a change: the log
cannot tell.

When opening directly into a day, the page waits for the same `Main.Ready` checks as a day opened from a menu.
They cover the player and portrait, residents and passers-by, the lane, the lighting and the HUD.
With a window, the lighting needs 24 drawn frames after the street first becomes visible behind the page
or after the latest world change, even at the same hour with the clock paused. The ten frames in the picture
settings control bounced light alone. With `--verbose`, compare the frame numbers in `Light: reset` and
`Light: ready`. Once the day is ready, the frame
check has three seconds. An incomplete day has a 90-second limit. Look for `Start: ready after` in the log to see
what was still missing when the page lifted. The title has no played day to wait for.

On a Mac the materials then take the very shaders
that were prepared (`OneShader.cs`): the engine makes everything again for a second shader of the same words. The log says how long each part took, how long the page was up and how long it stood still. `cold.sh` empties the game's folder, but not the system's own store of shaders, which macOS keeps for each app: only an app identifier
that a Mac has never seen starts as a new player's does.

The Mac app needs macOS 14, on Intel too: older ones cannot take some of the baked shaders, and a build made for macOS 13 ended at its start. The system refuses to
open it there: "You can’t use this version of the application “Hearth” with this version of macOS", and which one it needs. It goes by `LSMinimumSystemVersion`, which stands in the
preset's `additional_plist_content`; the versions for each processor that Godot writes (`application/min_macos_version_*`) are not heeded, but the baker goes by the one for
`arm64`. Keep all three alike, and do not lower them: `export.sh` stops when a shader does not fit, `sign-macos.sh` when the key is missing.

### Opening it the first time

**Windows** shows "Windows protected your PC": More info, then Run anyway. The build is not signed.

**macOS** (14 or later): unpack `Hearth.zip`, move Hearth to Applications and open it. The app is signed ad hoc and not notarised by Apple, so macOS says that it
could not check it for malware and offers only Done or Move to Trash. Choose **Done**, open **System Settings, Privacy & Security**,
scroll down to the line about Hearth, choose **Open Anyway** and confirm with your password or fingerprint. That line is there for about an hour after the
attempt; if it is gone, try to open Hearth again. This is needed once for each download. (Control-click and Open no longer
gets round it since macOS 15.) Without the question altogether it would take a paid Apple developer account.

## Saves

Save and Load (F5 and F9) write this game's own quick save (`saves/quick-GAME.json` in Godot's user data directory, schema version 2; the older `save.json` still opens). Saves written by the earlier TypeScript build load too.

`npm run dev` does not start Hearth. The browser page, the Electron packager, and the Tauri shell are not shipped as the game.
