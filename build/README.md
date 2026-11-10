# Hearth desktop builds

One simulation view, two native targets:

- macOS Apple Silicon (`darwin`, `arm64`)
- Windows x64 (`win32`, `x64`)

The renderer is real-time 3D (Three.js, WebGL, shadow maps, ACES tone mapping). Electron only supplies the native window and the platform binary. There is no second simulation and no 2D game.

## Engine

The playable-lot work had not been committed when this packaging landed. Its planning notes confirmed **Three.js** for the real-time 3D view after ruling out Unreal Engine 5 (not installed here) and setting Godot 4 aside for this environment. This branch packages that choice. If a published `world/layout.json` appears, the same binaries stream it.

## World

The city is one coordinate space in meters (Y up). Chunks stream by the walker's position. Entering a house does not load another scene. A layout with `mode` other than `stream-city`, or with lot/scene fields, fails the build.

`world/layout.json` at the repo root is the published layout. It was not in the repo yet, so the desktop shell ships `build/runtime/placeholder-layout.json`: a labeled placeholder with one street, three homes, and a plaza in the same world. Replace it by adding `world/layout.json`. Do not treat the placeholder as the neighborhood design.

## Meshes

Mac and Windows load glTF binaries exported by Blender. The package step rejects a mesh whose `asset.generator` does not name Blender, and it rejects any other mesh extension. The runtime does not build city geometry itself.

The placeholder source is `build/assets/city.blend`. Regenerate the glTF files with Blender 4.2:

```bash
blender --background --python build/blender/export_placeholder.py
```

Run that from the repo root. This machine used Blender 4.2.23 LTS, which wrote `Khronos glTF Blender I/O v4.2.83` into each file under `build/assets/meshes/`.

## Commands

From `build/`, with Node 22:

```bash
npm ci
npm test
node scripts/package-desktop.mjs --platform darwin --arch arm64
node scripts/package-desktop.mjs --platform win32 --arch x64
```

Outputs (gitignored):

- `build/out/Hearth-darwin-arm64/Hearth.app`
- `build/out/Hearth-win32-x64/Hearth.exe`

Both commands download a prebuilt Electron binary for that OS and arch, so a Linux builder can create the bundles. It cannot launch the Apple Silicon or Windows binary. The bundles are unsigned and not notarized. Gatekeeper and SmartScreen will warn until someone signs them on the target platform.

GitHub Actions (`.github/workflows/desktop.yml`) runs the same two package commands on `macos-14` and `windows-latest`.

## What this Linux x64 machine produced

Electron 33.4.11. `npm test` passed (5 tests). The package commands above were run here. The bundles are gitignored; they are not in the commit.

- Windows x64: `build/out/Hearth-win32-x64/Hearth.exe` (188,784,128 bytes). `file` reported `PE32+ executable (GUI) x86-64, for MS Windows`. The folder is 269 MB. Not launched.
- Apple Silicon: `build/out/Hearth-darwin-arm64/Hearth.app` (244 MB). `Contents/MacOS/Hearth` is a 50,472-byte Mach-O arm64 launcher. `Electron Framework` is a 156,276,256-byte Mach-O arm64 library. A helper executable in the bundle is also Mach-O arm64. Not launched. Unsigned and not notarized.

Both app archives contain the seven Blender glTF files under `renderer/meshes/`. The `.blend` source stays in the repo and is not copied into the app.

The same renderer was opened with Linux Electron on this host. The log printed `hearth-meshes-ready 1` before the process was stopped, so a streamed chunk loaded its Blender glTF. The GPU process failed to initialize and Chromium fell back to software WebGL. That launch is not the Apple Silicon or Windows binary.

GitHub Actions was not run from this machine. The workflow file is the same two package commands on `macos-14` and `windows-latest`.

Not in this branch: gameplay systems, a published `world/layout.json`, and a signed or notarized release. The packaged neighborhood is the labeled Blender placeholder.
