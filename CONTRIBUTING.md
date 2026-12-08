# Contributing to Hearth

Thanks for your interest. Bug reports, ideas, and pull requests are welcome.

## Before you start

- For anything larger than a small fix, open an issue first so we can agree on the approach.
- Read [docs/status.md](docs/status.md) and [docs/architecture.md](docs/architecture.md) to see what exists and what is still open.
- Follow the [Code of Conduct](CODE_OF_CONDUCT.md).

## Development setup

You need Node.js 22.18 or newer and Rust (the game runs in a native window). Blender is only needed if you change the meshes.

```bash
npm install
npm test          # Vitest suites in test/
npm run dev       # opens the Hearth window
```

Other checks, depending on what you touch:

| You changed | Run |
| --- | --- |
| Anything in `src/` | `npm test` and `npm run build` (type-check plus bundle) |
| `src/economy` | `npm run test:economy` |
| `src/building` | `npm run test:building` |
| `character-mind/` | `npm install && npm test` in that directory |
| `relationships/` | `npm install && npm test` in that directory |
| `src-tauri/` (desktop window) | `npm test`, `npm run build`, and `cargo check --manifest-path src-tauri/Cargo.toml` |
| `build/` (earlier Electron packager) | `npm ci && npm test` in that directory |
| `art/blender/build_assets.py` | `npm run assets`, then commit the regenerated `.blend` and `public/models/*.glb` files |

The `desktop` GitHub Actions workflow typechecks the game, checks the Tauri shell, and builds the unsigned macOS app and Windows installer on every pull request. It does not need a signing certificate.

## Pull requests

1. Fork the repo and create a branch from `main`.
2. Keep each pull request focused on one change, with tests where the change has behavior to test.
3. Make sure the checks above pass.
4. Describe what changed and how you verified it. For visual changes, include a screenshot.

## License of contributions

Hearth is source-available under the [PolyForm Noncommercial License 1.0.0](LICENSE). By submitting a contribution, you agree that it is licensed under the same terms as the project.

The maintainer, Guillermo Sanchez Garcia, also offers separate commercial licenses for Hearth (see [COMMERCIAL.md](COMMERCIAL.md)). By contributing, you agree that your contribution may be included in the project as distributed under those commercial licenses as well. If you do not agree with this, please say so in your pull request before it is merged.
