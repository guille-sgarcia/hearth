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

Hearth is a life simulation you play in [Godot 4.7](https://godotengine.org/) with C#. Households share one neighborhood, Cinder Lane, and the day moves because people get hungry, tired, or lonely and like or avoid each other. The simulation does not use the renderer. `game/core` (`Hearth.Core`) steps the world on its own thread. The Godot project in `game/` draws it and reads that world.

People, buildings, furniture, yards, and the street are stylized meshes exported to glTF. Hard-surface props stay Sculta-authored GLBs. `public/models/person.glb` is not edited, and the Godot view does not load it. People are built from the MakeHuman base mesh in `public/models/human.bin`. How people are shaped is in [docs/people-shape.md](docs/people-shape.md). Hearth is an early prototype. See [docs/status.md](docs/status.md) for what has been run.

## What the Godot project runs

- **One neighborhood.** Ash, Birch, Cedar, Maple, Willow, Moss, Orchard, and Cinder Green, plus the workplaces on the east end of the lane. Nine people live there: Mira and Jonah at Ash, Adele and Ren at Birch, Nia at Maple, Soren at Cedar, Maren at Willow, Tess at Moss, and Hugo at Orchard.
- **Needs.** Hunger, energy, fun, hygiene, and, for residents, company, purpose, and comfort. They decay per sim-minute and recover from the matching action. A resident who gets hungry on shift eats lunch there.
- **Families.** Couples can have or adopt a child. Children take after both parents, go to school, grow up and move out; old people die, are grieved, and leave something behind. How long a life lasts is a setting. Romance is for adults only, checked in one place.
- **Social.** A shared affinity between two people, plus directed affection, trust, familiarity, and respect. A talk writes both. Memories of what happened color their mood.
- **Jobs.** Every workplace on the lane has someone whose job it is: harbor, bakery, print shop, dye works, ferry, orchard, kiln market, clinic, and reading room. Jonah also keeps the Ellison stall. Residents commute on their own, walking or taking a cab when the trip is long or wet, and a shift pays whole hours into the household purse.
- **Economy.** Each household has a purse, rent or ownership, a ledger, and a budget. Ash rents. A missed payment shows inside the home.
- **Building.** Build mode edits the played household's house: walls, rooms, doors and windows, roofs, stairs and stories, floors, furniture, paths, fences, hedges, and terrain, with a live cost and a refusal when a piece does not fit.
- **Make a Person.** The creator shapes a body and face, makeup, hair, outfits for each occasion, and a library of saved looks.
- **Weather and light.** The sky is a function of the seed, the day, and a three-hour block. The sun and moon follow the clock. Lamps switch on at dusk. Rain wets the street.
- **Duty cards, the stall, and study.** Workplaces show a choice. Jonah's stall pays while it is open. Adele's reading at the Ash bookcase raises a page skill.
- **Saves.** F5 writes `save.json` in Godot's user data folder, schema version 2. The save before it is kept as `save.previous.json` and opened if the newest cannot be read ([docs/soak-and-saves.md](docs/soak-and-saves.md)). Saves from before the lane had nine residents still load, with the five people they had.

## Open and run

You need [Godot 4.7 with .NET](https://godotengine.org/download/) (4.7.2 is what `game/Hearth.csproj` targets) and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). The renderer is Forward+, so the window needs Vulkan, Direct3D 12, or Metal.

1. Copy the shared art into the project: `game/tools/sync-models.sh`. Godot writes import files beside its sources, so it does not import straight from `public/models`.
2. Open `game/project.godot` in Godot.
3. Press Play (F5). Godot builds the C# project and starts Cinder Lane.

From a terminal, without opening the editor:

```bash
cd game
dotnet test tests
dotnet build
```

`dotnet test` runs the simulation, economy, building, relationships, character mind, and creator tests. `dotnet build` compiles the Godot assembly. Playing the window still needs the Godot editor. This repository does not ship an export preset, so a packaged `.exe` or `.app` is not produced here. [game/README.md](game/README.md) has the flags for rendering a still from the command line.

| Input | Action |
| --- | --- |
| Click a person, a piece, or the floor | Open its card: offers, talk, or walk there |
| Tab / Shift+Tab | Play the next or previous household member |
| Drag with the right or middle button | Turn the camera |
| Mouse wheel | Zoom |
| Space or P | Pause or resume the day |
| 1, 2, 3 | Set the pace |
| B | Open build mode (the day holds) |
| Esc | Close the open pop-up |
| F5 / F9 | Save or load |
| F3 | Show frame rate, sim time, and the agents |

In build mode: drag to draw a wall (Shift for free angles), R rotates, Z and Y undo and redo, H cycles walls, C adds a chimney, Alt+D a dormer, PageUp and PageDown change story, T switches to the plan camera, and Esc leaves. In the creator: Ctrl+Z and Ctrl+Y undo and redo, 1 to 8 pick a zone, R shuffles, F faces the figure front, and the arrow keys turn it.

## Project layout

| Path | Contents |
| --- | --- |
| `game/` | The Godot 4.7 C# game: `project.godot`, `Hearth.csproj`, scenes, and the view, people, HUD, build mode, and creator in `src/` |
| `game/core/` | `Hearth.Core`: simulation, economy, building model, relationships, character mind, looks, and saves. It never references Godot |
| `game/tests/` | `dotnet test` for `Hearth.Core` |
| `public/models/` | glTF the Godot view loads through `game/tools/sync-models.sh`. `person.glb` is not edited |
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

`npm run dev` does not start a game. The browser page, the Electron packager, and the Tauri window are not how you play. The earlier TypeScript sources stay in the tree for reference. They are no longer the reference for the C# simulation.

## Contributing

Issues and pull requests are welcome. Read [CONTRIBUTING.md](CONTRIBUTING.md) first, and follow the [Code of Conduct](CODE_OF_CONDUCT.md).

## License

Hearth is **source-available**, not open source in the OSI sense.

- **Noncommercial use is free** under the [PolyForm Noncommercial License 1.0.0](LICENSE): personal projects, study, research, teaching, and noncommercial organizations.
- **Commercial use needs a separate written license** from Guillermo Sanchez Garcia, which includes a revenue or profit share. That covers using Hearth to make money or in a commercial product or service. See [COMMERCIAL.md](COMMERCIAL.md).

Copyright 2026 Guillermo Sanchez Garcia.

Third-party material keeps its own license. The human base mesh in `public/models/human.bin` is baked from MakeHuman data released as CC0 (see [docs/human-asset.md](docs/human-asset.md)). The earlier TypeScript view also depends on Three.js, under that project's license. The Godot project does not. The interface fonts in `game/ui/fonts` (Outfit and Bricolage Grotesque) are under the SIL Open Font License, and the icons in `game/ui/icons` are from Phosphor Icons, under the MIT license.
