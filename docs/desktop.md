# Run Hearth

Hearth plays in Godot 4.7 with C#. Open `godot/project.godot` and press Play. The simulation is `sim/Hearth.Sim`. It does not step inside a web view.

You need the .NET 8 SDK and a Godot 4.7 editor built with .NET. The renderer in `project.godot` is GL Compatibility, so the window does not require Vulkan.

```bash
dotnet test sim/Hearth.Sim.Tests/Hearth.Sim.Tests.csproj
dotnet build godot/Hearth.csproj
```

`dotnet test` runs the simulation. `dotnet build` compiles the game assembly. The editor is what opens the window. There is no export preset in this repository, so Play does not write an `.exe` or an `.app`.

Save and Load (F5 and F9) write `hearth-save.json` in Godot's user data directory. The file is marked `runtime: "godot"` and schema version 1.

`npm run dev` does not start Hearth. The browser page, the Electron packager, and the Tauri shell are not shipped as the game.

The GitHub Actions workflows `godot` and `desktop` test the C# simulation and build the Godot project. They do not produce a Tauri or Electron installer.
