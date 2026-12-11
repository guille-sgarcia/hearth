# Repo layout

```
art/blender/          .blend sources and the authoring script
art/sculta/           Sculta-Pipe sources for hard-surface props
art/manifest.json     lists those sources; status is "stylized"
public/models/        glTF the game loads
src/sim/              world, time, needs, decisions, actions, pathing, streaming, save
src/view/             camera, character rig driver, neighborhood loader, active-person crystal
src/hud/              portrait, needs, household funds, clock, pace, bonds, save and load
src/main.ts           input and the frame loop
test/                 headless simulation tests and the glTF art-path test
docs/                 this design set
src-tauri/            Tauri 2 window around the Vite app
```

`src/sim` has no Three.js import. Appearance colors and hair styles live on the agent so a later create-a-person screen can write them without a renderer change. Household membership is already a list. Money is a number on the agent. Neither is an economy or a family tree yet.

Streaming entry points are `nextActiveChunks` and `applyStream`. A bigger city should keep that gate and add simulation LOD behind it, not a second world.
