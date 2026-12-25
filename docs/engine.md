# Engine and stack

The game is Godot 4.7 with C#. `game/core` (`Hearth.Core`) is the simulation (homes, needs, relationships, jobs, economy, building, looks, saves). `game/src` is the view. `dotnet test` runs the simulation without opening a window. The Godot project uses the Forward+ renderer on Vulkan: signed-distance-field global illumination, screen-space occlusion and reflections, volumetric fog, a physical sky, and the AgX tonemap. Jolt runs the physics.

The simulation does not import Godot. A different view can attach later without rewriting needs or saves.

## Earlier TypeScript view

The playable project is Godot. `npm run dev` does not start a window. The Three.js sources under `src/` are not a way to play, and the Tauri and Electron shells are not shipped.

Unreal Engine 5 was the first visual target. The Godot build replaced it and the web view.

## What the Godot view draws

`game/src/View` loads `cinder-lane.glb` (copied from `public/models` by `game/tools/sync-models.sh`) and reads its Blender extras: structures, walls, roofs, doors, sockets, lanterns, panes, and furniture. The clinic and the reading room, past the end of the baked lane, are Sculta shells from `public/models/shells`. People are built from the MakeHuman asset in `human.bin`, with clothes and hair cut from the body's field and hair and hems swinging on extra bones. `person.glb` is not edited and is not loaded. Lamps follow the clock, doors swing on springs, the walls of the house in view cut away, and rain wets the street. See [game/README.md](../game/README.md) for each part.

## What the earlier view draws

`GLTFLoader` loads `public/models/cinder-lane.glb`. `public/models/person.glb` stays in the tree and this view does not load it. Figures come from `public/models/human.bin`. If a load fails, the page shows the error. It does not invent a replacement mesh.

People in that view are morphed from the MakeHuman asset, not from `person.glb`. Limb joints swing from the walk, and a bed or seat changes the pose. Those poses are driven in that view. The surfaces are not.

The sky, sun, fog, image-based ambient light, and point lights are lighting, not city models. The ground painting is packed inside the Blender ground material. A larger field mesh, also from Blender, continues the lawn so the neighborhood does not end in a hole.

One directional sun casts a shadow. Interior and street sockets hold point lights that do not. Ash's bedside lamp is a shorter, warmer one of those lights, and it stays on during the day so the bed reads as lit. The other sockets follow the clock. The occupied roof, its ceiling, and the exterior walls facing the camera hide while the player is inside a closed house, so the room stays readable. Other roofs stay visible. The follow distance eases when the wheel moves. Doors yaw open when someone stands near the hinge.

## Art path

Sources:

- `art/blender/characters/person.blend`
- `art/blender/furniture/furniture.blend`
- `art/blender/city/cinder-lane.blend`

`npm run assets` runs `art/blender/build_assets.py` in background Blender and exports glTF. The city file contains the placed neighborhood: Ash, Birch, Cedar, Maple, Willow, Moss, Orchard, and Cinder Green, on one street. The furniture file is the same builders as a library row. Pieces in the city are copies from that script, not Blender links. That is a pipeline limit to fix when the meshes are sculpted by hand.

Blender is Z-up. The script places props with `(worldX, -worldZ, up)` so a Y-up glTF export keeps the sim's X/Z ground plane. Characters face Blender -Y, which becomes world +Z.

Hard-surface GLBs (buildings, furniture, the city, and props) are authored with [Sculta](https://github.com/wrong-nebula/sculta) Sculta-Pipe via `npx -y sculta-3d eval --strict`, in metres, and previewed with its renderer (`--render`). People are not modeled this way. Sculta is GPL-3.0-or-later. Call the published `sculta-3d` package. Do not vendor its source, WASM, or binary.

`npm run model:umbrella` rebuilds the held umbrella (`public/models/props/outdoor/umbrella.glb`) from `art/sculta/umbrella.sculta`. `npm run model:step-stool` rebuilds `src/building/assets/step-stool.glb` from `art/sculta/step-stool.sculta`. The mesh bottom is local y = 0. The world lifts a placed piece onto the floor. The published CLI (sculta-3d 0.4.6) rejects `--pivot`. Build the bottom with `z0=0`. The glTF export is Y-up, so the mesh sits on y = 0.
