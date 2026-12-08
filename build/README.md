# Earlier Electron packager

The desktop app is the Tauri window in [docs/desktop.md](../docs/desktop.md). Run it with `npm run dev:desktop`. Package it with `npm run build:desktop:mac` or `npm run build:desktop:win`. Those commands do not use this folder.

What follows is the earlier Electron packager. It ships a copy of Chromium. The `desktop` workflow no longer builds it.

# Hearth desktop builds

One neighborhood, two native targets:

- macOS Apple Silicon (`darwin`, `arm64`)
- Windows x64 (`win32`, `x64`)

Electron only supplies the native window. The packaged page is the Cinder Lane app from `cursor/hearth-vertical-slice-1b29`. It loads the Blender glTF files named in `art/manifest.json`:

- `public/models/cinder-lane.glb`
- `public/models/person.glb`
- `public/models/furniture.glb`

The package step rejects a mesh whose `asset.generator` does not name Blender, and it refuses the old placeholder city (`build/assets/meshes`).

## Commands

From the repo root, with Node 22:

```bash
npm ci
npm test
```

From `build/`:

```bash
npm ci
npm test
node scripts/package-desktop.mjs --platform darwin --arch arm64
node scripts/package-desktop.mjs --platform win32 --arch x64
```

The package command builds the neighborhood with `npm run build`, then wraps `dist/`. Outputs are gitignored:

- `build/out/Hearth-darwin-arm64/Hearth.app`
- `build/out/Hearth-win32-x64/Hearth.exe`

A Linux machine can create both bundles. It cannot launch the Apple Silicon or Windows binary. The bundles are unsigned and not notarized.

Rebuild the meshes themselves with Blender, from the repo root:

```bash
npm run assets
```

That is `blender --background --python art/blender/build_assets.py`.

## What this Linux x64 machine produced

Electron 33.4.11. The package commands above were run here. The bundles are gitignored and were not launched on Apple Silicon or Windows.

- Windows x64: `build/out/Hearth-win32-x64/Hearth.exe` (188,784,128 bytes). `file` reported `PE32+ executable (GUI) x86-64, for MS Windows`. Not launched.
- Apple Silicon: `build/out/Hearth-darwin-arm64/Hearth.app`. `Contents/MacOS/Hearth` is a Mach-O 64-bit arm64 executable (50,472 bytes). Not launched. Unsigned and not notarized.

Both app archives contain `renderer/models/cinder-lane.glb`, `renderer/models/person.glb`, and `renderer/models/furniture.glb`. Each source file's generator is `Khronos glTF Blender I/O v4.0.44`. The placeholder city meshes are not in the archives.
