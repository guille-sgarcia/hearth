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

`game/tools/export.sh OUT windows macos linux` makes them from Linux, with the .NET SDK, a Godot 4.7.2 .NET editor (`$GODOT`) and its
export templates. It also cuts the lane's first residents, so that a new player sees them at once. The version is
`config/version` in `game/project.godot`; the commit goes in beside it.

The GitHub Actions workflow `builds` runs the tests, then makes both and keeps them for two weeks on the run's page as
`Hearth-windows` and `Hearth-macos`. It runs on pull requests, on `main` and on `swarm/**`.

Neither is signed. Windows shows "Windows protected your PC" (More info, Run anyway). macOS will not open it until it is allowed in
System Settings, Privacy & Security, Open Anyway.

## Saves

Save and Load (F5 and F9) write this game's own quick save (`saves/quick-GAME.json` in Godot's user data directory, schema version 2; the older `save.json` still opens). Saves written by the earlier TypeScript build load too.

`npm run dev` does not start Hearth. The browser page, the Electron packager, and the Tauri shell are not shipped as the game.
