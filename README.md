<p align="center">
  <img src="assets/logo.svg" alt="Hearth logo" width="112" height="112">
</p>

<h1 align="center">Hearth</h1>

<p align="center"><strong>An original life simulation in one continuous neighborhood.</strong></p>

<p align="center">
  <a href="LICENSE"><img alt="License: PolyForm Noncommercial 1.0.0" src="https://img.shields.io/badge/license-PolyForm%20Noncommercial%201.0.0-c4543a"></a>
  <img alt="TypeScript" src="https://img.shields.io/badge/TypeScript-5-3178c6?logo=typescript&logoColor=white">
  <img alt="Three.js r170" src="https://img.shields.io/badge/three.js-r170-2a211c?logo=threedotjs&logoColor=white">
  <img alt="Node 22.18 or newer" src="https://img.shields.io/badge/node-%E2%89%A522.18-1f6b45?logo=nodedotjs&logoColor=white">
</p>

Hearth is a life simulation that runs in the browser. Households share one neighborhood, Cinder Lane, and you walk from a kitchen to the street to a public green without a lot switch or a loading screen. Days drift because people get hungry, tired, or lonely and like or avoid each other; stories come from that state rather than from scripted scenes.

The simulation is TypeScript. The view is Three.js (WebGL2). People, buildings, furniture, yards, and the street are stylized Blender models exported to glTF. They are simple forms, not finished sculpts. Hearth is an early, actively developed prototype; see [docs/status.md](docs/status.md) for what has been verified and what is still open.

## Features

- **One continuous neighborhood.** Several homes, yards, and a shared green on one street, with no lot switch.
- **Simulated people.** Needs, schedules, and utility-scored decisions drive what each person does next.
- **Play a resident.** Walk, look around, and use the nearest bed, fridge, desk, seat, or person. Pause and change the pace of the day.
- **Person creator.** Shape a person's body and face, pick hair, outfits for each occasion, accessories, and makeup.
- **Build mode.** Edit a house's floors, interior, exterior, roof, and furniture, with undo and redo.
- **Relationships and money.** A city-wide relationship graph and a household economy of wages, rent, and spending.
- **Saves.** Save and Load keep a versioned snapshot in the browser.
- **Blender asset pipeline.** Meshes are built by scripts in `art/blender/` and exported as glTF.
- **Desktop window.** A Tauri 2 shell for macOS and Windows. The game is still the Vite app. See [docs/desktop.md](docs/desktop.md).

## Quick start

Requires [Node.js](https://nodejs.org/) 22.18 or newer.

```bash
git clone https://github.com/guille-sgarcia/hearth.git
cd hearth
npm install
npm test
npm run dev
```

Open <http://127.0.0.1:5173>.

To open that same world in a native window (no browser chrome), install [Rust](https://rustup.rs/) and run `npm run dev:desktop`. macOS and Windows package commands are in [docs/desktop.md](docs/desktop.md).

| Input | Action |
| --- | --- |
| WASD or arrow keys | Walk |
| Drag | Look around |
| Mouse wheel | Zoom |
| E | Use the nearest bed, fridge, desk, seat, or person |
| Space | Pause or resume the day |
| 1, 2, 3 | Set the pace |
| B | Toggle build mode |

**Look** opens the panel that reshapes and dresses the person you control. <http://127.0.0.1:5173/studio.html> shows a row of people on a plain backdrop; add `?shot=face&who=0` for a close view.

### Other commands

| Command | What it does |
| --- | --- |
| `npm run dev:desktop` | Open the Vite app in a native window |
| `npm run build` | Type-check and build the production bundle into `dist/` |
| `npm run build:desktop:mac` | Unsigned macOS `.app` and `.dmg` (run on a Mac) |
| `npm run build:desktop:win` | Unsigned Windows installer (run on Windows) |
| `npm run preview` | Serve the production build locally |
| `npm run test:economy` | Run the household economy tests |
| `npm run test:building` | Run the building module tests |
| `npm run assets` | Rebuild meshes with Blender (needs `blender` on your `PATH`) |

`npm run assets` runs `art/blender/build_assets.py` in background Blender and writes the `.blend` sources plus `public/models/*.glb`.

## Project layout

| Path | Contents |
| --- | --- |
| `src/` | The app: simulation (`sim`), view (`view`), HUD, person creator, building, economy |
| `character-mind/` | Needs, schedules, decisions, and street pathing (own `npm test`) |
| `relationships/` | City-wide relationship graph (own `npm test`) |
| `art/`, `blender/`, `scripts/` | Blender sources and asset build scripts |
| `public/models/` | Exported glTF models loaded by the game |
| `src-tauri/` | Native window (Tauri 2) around the Vite app |
| `build/` | Earlier Electron packager. The desktop app is `src-tauri/` |
| `test/` | Vitest and Node test suites |
| `docs/` | Design and status notes |

## Docs

- [Vision](docs/vision.md)
- [Architecture](docs/architecture.md)
- [Engine and stack](docs/engine.md)
- [Repo layout](docs/layout.md)
- [Roadmap](docs/roadmap.md)
- [Vertical slice](docs/vertical-slice.md)
- [Risks](docs/risks.md)
- [Status](docs/status.md)
- [Human base mesh](docs/human-asset.md)
- [Desktop](docs/desktop.md)

## Contributing

Issues and pull requests are welcome. Read [CONTRIBUTING.md](CONTRIBUTING.md) first, and follow the [Code of Conduct](CODE_OF_CONDUCT.md).

## License

Hearth is **source-available**, not open source in the OSI sense.

- **Noncommercial use is free** under the [PolyForm Noncommercial License 1.0.0](LICENSE): personal projects, study, research, teaching, and noncommercial organizations.
- **Commercial use needs a separate written license** from Guillermo Sanchez Garcia, which includes a revenue or profit share. That covers using Hearth to make money or in a commercial product or service. See [COMMERCIAL.md](COMMERCIAL.md).

Copyright 2026 Guillermo Sanchez Garcia.

Third-party material keeps its own license: the human base mesh in `public/models/human.bin` is baked from MakeHuman data released as CC0 (see [docs/human-asset.md](docs/human-asset.md)), and npm dependencies such as Three.js are under their own licenses.
