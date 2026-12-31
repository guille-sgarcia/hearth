# Contributing to Hearth

For new 3D assets, follow the [model standard](docs/MODEL-STANDARD.md).

Thanks for your interest. Bug reports, ideas, and pull requests are welcome.

## Before you start

- For anything larger than a small fix, open an issue first so we can agree on the approach.
- Read [docs/status.md](docs/status.md) and [docs/architecture.md](docs/architecture.md) to see what exists and what is still open.
- Follow the [Code of Conduct](CODE_OF_CONDUCT.md).

## Development setup

The game is the Godot 4.7 C# project in `game/`. You need the .NET 8 SDK and a Godot 4.7 .NET editor (4.7.2). Blender is only needed if you change the meshes.

```bash
cd game
dotnet test tests
dotnet build
```

Run `game/tools/sync-models.sh`, then open `game/project.godot` and press Play to run the window. [game/README.md](game/README.md) describes each part of the project and the flags for rendering a still.

The golden traces and the sim-made saves in `game/tests/fixtures` are C#-owned snapshots. When a change to the simulation is meant to change them, rewrite them and read the diff before committing:

```bash
cd game
HEARTH_REGEN_GOLDEN=1 dotnet test tests --filter "FullyQualifiedName~GoldenTests|FullyQualifiedName~SaveTests"
```

The `save-seed*.json` fixtures were written by the earlier TypeScript build. They stay as they are, so old saves keep loading.

Other checks, depending on what you touch:

| You changed | Run |
| --- | --- |
| `game/` | `dotnet test tests` and `dotnet build` in `game/` |
| `public/models/` or `src/building/assets/` | `game/tools/sync-models.sh`, then open the project or render a still to look |
| Anything in `src/` (earlier TypeScript view) | `npm test` and `npm run build` |
| `src/economy` | `npm run test:economy` |
| `src/building` | `npm run test:building` |
| `character-mind/` | `npm install && npm test` in that directory |
| `relationships/` | `npm install && npm test` in that directory |
| `src-tauri/` (earlier window) | `npm test`, `npm run build`, and `cargo check --manifest-path src-tauri/Cargo.toml` |
| `build/` (earlier Electron packager) | `npm ci && npm test` in that directory |
| `art/blender/build_assets.py` | `npm run assets`, then commit the regenerated `.blend` and `public/models/*.glb` files |

The `godot` and `desktop` GitHub Actions workflows run `dotnet test` on `game/tests` and build `game/Hearth.csproj`. They do not package a Tauri or Electron app. `npm run dev` does not start the game.

## Pull requests

1. Fork the repo and create a branch from `main`.
2. Keep each pull request focused on one change, with tests where the change has behavior to test.
3. Make sure the checks above pass.
4. Describe what changed and how you verified it. For visual changes, include a screenshot.

## License of contributions

Hearth is source-available under the [PolyForm Noncommercial License 1.0.0](LICENSE). By submitting a contribution, you agree that it is licensed under the same terms as the project.

The maintainer, Guillermo Sanchez Garcia, also offers separate commercial licenses for Hearth (see [COMMERCIAL.md](COMMERCIAL.md)). By contributing, you agree that your contribution may be included in the project as distributed under those commercial licenses as well. If you do not agree with this, please say so in your pull request before it is merged.
