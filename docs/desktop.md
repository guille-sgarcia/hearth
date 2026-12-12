# Run Hearth

Hearth plays in Godot 4.7 with C#. Open `godot/project.godot` and press Play. The simulation is `sim/Hearth.Sim`. It does not step inside a web view.

You need the .NET 8 SDK and a Godot 4.7 editor built with .NET. The renderer in `project.godot` is GL Compatibility, so the window does not require Vulkan.

```bash
dotnet test sim/Hearth.Sim.Tests/Hearth.Sim.Tests.csproj
dotnet build godot/Hearth.csproj
```

`dotnet test` runs the simulation. `dotnet build` compiles the game assembly. The editor is what opens the window. There is no export preset in this repository, so Play does not write an `.exe` or an `.app`.

Save and Load (F5 and F9) write `hearth-save.json` in Godot's user data directory. The file is marked `runtime: "godot"` and schema version 1.

## Earlier Tauri window

`src-tauri/` is still a Tauri 2 shell around the TypeScript and Three.js view. It is not the game you open. `npm run dev` still starts it, on WebView2 on Windows and WKWebView on macOS. Its save is a different file, written for `com.hearth.desktop`.

That window needs Node.js 22.18 or newer, Rust stable, and the system webview (WebKitGTK 4.1 on Linux for the shell check). Packaging commands, still for that earlier window only:

```bash
npm install
npm run build:desktop:mac
npm run build:desktop:win
```

Those write an unsigned macOS `.app` and `.dmg`, or a Windows NSIS installer, under `src-tauri/target/release/bundle/`. They do not package the Godot project.

The GitHub Actions workflow `desktop` typechecks that TypeScript view, checks the Rust shell, and builds those unsigned installers. The workflow `godot` tests and builds the C# game.
