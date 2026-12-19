# Run Hearth

Hearth plays in Godot 4.7 with C#. Run `game/tools/sync-models.sh`, open `game/project.godot`, and press Play. The simulation is `game/core` (`Hearth.Core`), stepped on its own thread. It does not step inside a web view.

You need the .NET 8 SDK and a Godot 4.7 editor built with .NET (`game/Hearth.csproj` targets 4.7.2). The renderer in `project.godot` is Forward+, so the window needs Vulkan, Direct3D 12, or Metal.

```bash
cd game
dotnet test tests
dotnet build
```

`dotnet test` runs the simulation and the other core tests. `dotnet build` compiles the game assembly. The editor is what opens the window. There is no export preset in this repository, so Play does not write an `.exe` or an `.app`. To render a still without the editor window, see the flags in [game/README.md](../game/README.md).

Save and Load (F5 and F9) write `save.json` in Godot's user data directory, schema version 2. Saves written by the earlier TypeScript build load too.

`npm run dev` does not start Hearth. The browser page, the Electron packager, and the Tauri shell are not shipped as the game.

The GitHub Actions workflows `godot` and `desktop` run `dotnet test` on `game/tests` and build `game/Hearth.csproj`. They do not produce a Tauri or Electron installer.
