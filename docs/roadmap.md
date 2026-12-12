# Roadmap

Each phase depends on the one before it. Later systems are named so the slice does not paint itself into a corner. They are not built yet.

## 1. Foundation and this slice

A deterministic world, one continuous neighborhood, Blender-to-glTF art path, a playable camera, and headless tests. The game you open is the Godot project. The earlier TypeScript view is still in `src/`. In progress. See [status](status.md) for what has actually been run.

## 2. Playable life sim

Depends on phase 1. Schedules that survive a day, needs that matter over more than a few minutes, servings that restock, and more than one household you can switch into. Appearance stays data. The create-a-person screen writes that data. It does not get its own simulation.

## 3. Social intelligence

Depends on phase 2 having stable needs and a saved relationship record. Split the single affinity into more than one axis, give memory a reason to change a score, and keep the choice local and cheap. Still no model call for a routine decision.

## 4. Construction and economy

Depends on phase 2's objects and the money field. Build mode edits the same world the agents walk. Careers spend time and pay into the same purse. Walls and props stay Blender meshes, placed by data, not a second procedural city.

## 5. World expansion

Depends on the streaming gate from phase 1 and on phase 4 if new lots are player-built. More of the city, with the simulation still one world. People and props stream. Crossing a chunk is not a lot load.

## 6. Polish

Depends on the systems that are actually in the game. The slice meshes are stylized and still simple. Finish them as real sculpts in the same Blender files, tune light, and only then talk about the visual bar as met. Performance numbers belong to the machines they were measured on.
