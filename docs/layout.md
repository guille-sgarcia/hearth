# Repo layout

```
game/                 Godot 4.7 C# game (project.godot, Hearth.csproj, scenes/, ui/)
game/src/             Godot nodes: view, people, HUD, build mode, creator, play
game/core/            Hearth.Core: simulation, economy, building model, relationships,
                      character mind, looks, saves. Never references Godot
game/tests/           dotnet test for Hearth.Core, with fixtures in tests/fixtures
game/tools/           sync-models.sh (copies public/models into game/models), fixture scripts
art/blender/          .blend sources and the authoring script
art/sculta/           Sculta-Pipe sources for hard-surface props and workplace shells
art/manifest.json     lists those sources; status is "stylized"
public/models/        glTF. game/tools/sync-models.sh copies it into game/models; person.glb is not edited
docs/                 this design set
src/                  earlier TypeScript sources. Not a way to play
src-tauri/            Tauri shell. Not shipped
character-mind/       TypeScript package. Decisions run in game/core/CharacterMind
relationships/        TypeScript package. Directed feelings run in game/core/Relationships
build/                Electron packager. Not shipped
test/                 Vitest suites for the TypeScript tree
```

`game/core` has no Godot import, so `dotnet test` runs it headless. The view reads snapshots of the world from the sim thread and never decides for the sim. `game/models/` is git-ignored: Godot writes import files beside its sources, so the art is copied in rather than imported from `public/`.

`src/sim` is the earlier TypeScript simulation that `game/core` was ported from. It is no longer the reference: the golden traces in `game/tests/fixtures` are C#-owned snapshots.

Streaming entry points are `nextActiveChunks` and `applyStream` (`Streams` in `game/core/Sim`). A bigger city should keep that gate and add simulation LOD behind it, not a second world.
