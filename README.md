<p align="center">
  <img src="assets/logo.svg" alt="Hearth logo" width="112" height="112">
</p>

<h1 align="center">Hearth</h1>

<p align="center"><strong>An original life simulation in one continuous neighborhood.</strong></p>

<p align="center">
  <a href="LICENSE"><img alt="License: PolyForm Noncommercial 1.0.0" src="https://img.shields.io/badge/license-PolyForm%20Noncommercial%201.0.0-c4543a"></a>
  <img alt="Godot 4.7" src="https://img.shields.io/badge/Godot-4.7-478cbf?logo=godotengine&logoColor=white">
  <img alt="C#" src="https://img.shields.io/badge/C%23-12-512bd4?logo=csharp&logoColor=white">
  <img alt=".NET 8" src="https://img.shields.io/badge/.NET-8-512bd4?logo=dotnet&logoColor=white">
</p>

Hearth is a life simulation you play in [Godot 4.7](https://godotengine.org/) with C#. Households share one neighborhood, Cinder Lane, and the day moves because people get hungry, tired, or lonely and like or avoid each other. The simulation does not use the renderer. `sim/Hearth.Sim` steps the world. The Godot project in `godot/` draws it and reads that world.

People, buildings, furniture, yards, and the street are stylized meshes exported to glTF. Hard-surface props stay Sculta-authored GLBs. `public/models/person.glb` is not edited, and the Godot view does not load it. Character sculpt stays paused. Hearth is an early prototype. See [docs/status.md](docs/status.md) for what has been run.

## What the Godot project runs

- **One neighborhood.** Ash, Birch, Cedar, Maple, Willow, Moss, Orchard, and Cinder Green, plus the workplaces on the east end of the lane.
- **Needs.** Hunger, energy, fun, hygiene, and, for residents, company, purpose, and comfort. They decay on the same rates as the earlier simulation and recover from the matching action.
- **Social.** One affinity number between two people. A talk adds 7. Below 8, with company still above 55, a person declines. At 55 or higher, seeking that person scores higher.
- **Jobs.** Mira, Jonah, Adele, and Ren each have a workplace and an entry wage. Standing a shift during its hours banks time and pays whole hours.
- **Building.** Interior floors sit at y = 0.34, the street at y = 0.00, and the upper slab top at y = 2.88. Build mode places a floor or a wall and can undo it.
- **Movement.** Half-meter grid paths around house walls, door gaps, workplace shells, and furniture.
- **Weather and rides.** The sky is a function of the seed, the day, and a three-hour block. A long or wet trip to work is a cab along the lane. A trip that was left does not pay.
- **Duty cards, the stall, and study.** Workplaces show a choice. Jonah's stall pays while it is open. Adele's reading at the Ash bookcase raises a page skill.
- **Relationships.** A talk writes directed affection, trust, familiarity, and respect both ways, and still adds 7 to the shared affinity.
- **Decisions.** Character-mind scoring can send someone to the fridge, bed, or desk from need and distance.
- **Saves.** F5 writes `hearth-save.json` in Godot's user data folder. The envelope is `runtime: "godot"`, schema version 2, including the look. A save from another runtime is rejected.

## Open and run

You need [Godot 4.7 with .NET](https://godotengine.org/download/) and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

1. Open `godot/project.godot` in Godot.
2. Press Play (F5). Godot builds the C# project and starts Cinder Lane.

From a terminal, without opening the editor:

```bash
dotnet test sim/Hearth.Sim.Tests/Hearth.Sim.Tests.csproj
dotnet build godot/Hearth.csproj
```

`dotnet test` runs the simulation. `dotnet build` compiles the Godot assembly. Playing the window still needs the Godot editor. This repository does not ship an export preset, so a packaged `.exe` or `.app` is not produced here.

The neighborhood mesh is `public/models/cinder-lane.glb`. If that file is missing, the scene draws the house footprints at the same floor heights.

| Input | Action |
| --- | --- |
| Click the ground | Walk there |
| Drag with the right or middle button | Turn the camera |
| Mouse wheel | Zoom |
| E | Use the nearest object, or talk to the nearest person |
| Space | Pause or resume the day |
| 1, 2, 3 | Set the pace |
| B | Toggle build mode |
| C | Toggle the creator (height, hair, colours) |
| D | Choose on the nearest open duty card |
| H | Cycle hair in the creator |
| - = | Change height in the creator |
| U | In build mode, switch between the ground floor and the upper slab |
| Ctrl+Z / Ctrl+Y | Undo or redo a floor or wall |
| F5 / F9 | Save or load |

## Project layout

| Path | Contents |
| --- | --- |
| `godot/` | The Godot 4.7 C# game: `project.godot`, `Main.tscn`, `Main.cs` |
| `sim/Hearth.Sim/` | Simulation: homes, needs, social affinity, jobs, building, saves |
| `sim/Hearth.Sim.Tests/` | `dotnet test` for that simulation |
| `public/models/` | glTF the Godot view can load. `person.glb` is not edited |
| `art/`, `blender/` | Mesh sources. Hard-surface work stays on Sculta |
| `src/`, `src-tauri/`, `character-mind/`, `relationships/`, `build/` | Earlier TypeScript, Three.js, Tauri, and Electron tree. Not what you open to play |

## Docs

- [Vision](docs/vision.md)
- [Architecture](docs/architecture.md)
- [Engine and stack](docs/engine.md)
- [Repo layout](docs/layout.md)
- [How to run](docs/desktop.md)
- [Roadmap](docs/roadmap.md)
- [Vertical slice](docs/vertical-slice.md)
- [Risks](docs/risks.md)
- [Status](docs/status.md)
- [Human base mesh](docs/human-asset.md)

## What did not move

The Three.js mesh baker in `src/view/figure` (cloth fields, groomed hair, face paint) builds WebGL meshes. It is not the Godot view. `person.glb` is not edited and is not loaded. Character sculpt stays paused. Press C in Godot to edit the saved look (height, hair, colours). The figure on screen uses those numbers.

`npm run dev` does not start a game. The browser page, the Electron packager, and the Tauri window are not how you play.

## Contributing

Issues and pull requests are welcome. Read [CONTRIBUTING.md](CONTRIBUTING.md) first, and follow the [Code of Conduct](CODE_OF_CONDUCT.md).

## License

Hearth is **source-available**, not open source in the OSI sense.

- **Noncommercial use is free** under the [PolyForm Noncommercial License 1.0.0](LICENSE): personal projects, study, research, teaching, and noncommercial organizations.
- **Commercial use needs a separate written license** from Guillermo Sanchez Garcia, which includes a revenue or profit share. That covers using Hearth to make money or in a commercial product or service. See [COMMERCIAL.md](COMMERCIAL.md).

Copyright 2026 Guillermo Sanchez Garcia.

Third-party material keeps its own license. The human base mesh in `public/models/human.bin` is baked from MakeHuman data released as CC0 (see [docs/human-asset.md](docs/human-asset.md)). The earlier TypeScript view also depends on Three.js, under that project's license. The Godot project does not.
