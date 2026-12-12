# Repo layout

```
godot/                Godot 4.7 C# game (project.godot, Main.cs)
sim/Hearth.Sim/       simulation the Godot project runs
sim/Hearth.Sim.Tests/ dotnet test for that simulation
art/blender/          .blend sources and the authoring script
art/sculta/           Sculta-Pipe sources for hard-surface props
art/manifest.json     lists those sources; status is "stylized"
public/models/        glTF. The Godot view loads cinder-lane.glb and does not edit person.glb
docs/                 this design set
src/                  TypeScript sources. Not a way to play
src-tauri/            Tauri shell. Not shipped
character-mind/       TypeScript package. Decisions run in sim/Hearth.Sim
relationships/        TypeScript package. Directed feelings run in sim/Hearth.Sim
build/                Electron packager. Not shipped
test/                 Vitest suites for the TypeScript tree
```

`src/sim` has no Three.js import. That is the earlier simulation. The one you run is `sim/Hearth.Sim`. Appearance colours in the TypeScript tree live on the agent. The Godot project does not run the creator. Household membership is a list. Money is a number on the person, and a shift pays into it.

Streaming entry points are `nextActiveChunks` and `applyStream`. A bigger city should keep that gate and add simulation LOD behind it, not a second world.
