# Engine and stack

The game is Godot 4.7 with C#. `sim/Hearth.Sim` is the simulation (homes, needs, affinity, jobs, building, saves). `godot/` is the view. `dotnet test` runs the simulation without opening a window. The Godot project uses the GL Compatibility renderer, so Play does not need Vulkan.

The simulation does not import Godot. A different view can attach later without rewriting needs or saves.

## Earlier TypeScript view

`src/` is still TypeScript. Its view is Three.js r170 (WebGL2). `src-tauri/` is a Tauri 2 window around that page. Vite bundles the page. That tree is not what you open to play. Its tick can still run on a worker, and Vitest still tests it.

Unreal Engine 5 was the first visual target. It is not installed here, and this machine has no Vulkan device, so Godot Forward+ is not the renderer in `project.godot`. GL Compatibility is. That is not a claim that the slice matches a Lumen scene, and it is not a frame-rate measurement.

## What the Godot view draws

`Main.cs` loads `public/models/cinder-lane.glb` when that file is present. It does not edit `person.glb` and it does not load it. People are markers standing at y = 0.34 indoors, y = 0.00 on the street, and y = 2.88 on an upper floor. If the city mesh is missing, the scene draws the house footprints at those heights. One directional light follows the clock.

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

`npm run model:step-stool` rebuilds `src/building/assets/step-stool.glb` from `art/sculta/step-stool.sculta`. The mesh bottom is local y = 0. The world lifts a placed piece onto the floor. The published CLI (sculta-3d 0.4.6) rejects `--pivot`. Build the bottom with `z0=0`. The glTF export is Y-up, so the mesh sits on y = 0.
