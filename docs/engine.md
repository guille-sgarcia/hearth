# Engine and stack

TypeScript for the simulation. Three.js r170 (WebGL2) for the view. The product is a Tauri window; Vite only bundles the page that window hosts. The simulation tick runs in a worker so the view can draw while the world steps. Vitest runs the headless simulation tests.

## Why this, here

Unreal Engine 5 was the first choice for the visual bar. It is not installed in this environment, and the machine has no Vulkan device, so a native Forward+ project cannot be built or run here. Godot 4's Forward+ renderer has the same wall. WebGL2 can. The same build runs on Apple Silicon through ANGLE on Metal and on Windows through ANGLE on D3D. That is the portability claim. It is not a claim that this slice already matches a Lumen scene, and it is not a frame-rate measurement on those machines.

The renderer is a client of the world, not the world. A native renderer can attach later without rewriting needs, pathing, or saves.

The desktop window is that renderer. [Tauri 2](../src-tauri) hosts this WebGL2 page in the system webview: WebView2 on Windows, WKWebView on macOS. See [Desktop](desktop.md). The worker steps `simulate`; the window applies each tick and draws.

## What the view actually draws

`GLTFLoader` loads `public/models/cinder-lane.glb` and `public/models/person.glb`. If a load fails, the page shows the error. It does not invent a replacement mesh.

People are clones of the Blender person. Material slots (Skin, Hair, Top, Bottom, Shoes, Eye) are tinted per character. Hair meshes stay in the file and the view shows the one that matches `appearance.hair`. Limb joints swing from the walk, and a bed or seat changes the pose. Those poses are driven in the engine. The surfaces are not.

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
