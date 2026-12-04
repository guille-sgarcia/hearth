# Hearth

An original life simulation. One continuous neighborhood, not a stack of lots. People, buildings, furniture, yards, and the street are stylized Blender models, exported and loaded by the game. They are not finished sculpts.

## Run

```bash
npm install
npm test
npm run dev
```

Open http://127.0.0.1:5173. WASD or the arrow keys walk. Drag to look. The wheel zooms. E uses the nearest bed, fridge, desk, seat, or person. Space holds the day. 1, 2, and 3 set the pace. Save and Load keep a versioned snapshot in this browser. Look opens the panel that reshapes and dresses the person you control.

People are sculpted in the browser from sliders. http://127.0.0.1:5173/studio.html shows a row of them on a plain backdrop; add `?shot=face&who=0` for a close view.

Rebuild the meshes after editing `art/blender/build_assets.py`:

```bash
npm run assets
```

That runs Blender in the background and writes the `.blend` sources plus `public/models/*.glb`.

Desktop packages for Apple Silicon and Windows load those same glTF files. See [build/README.md](build/README.md).

## Docs

- [Vision](docs/vision.md)
- [Architecture](docs/architecture.md)
- [Engine and stack](docs/engine.md)
- [Repo layout](docs/layout.md)
- [Roadmap](docs/roadmap.md)
- [Vertical slice](docs/vertical-slice.md)
- [Risks](docs/risks.md)
- [Status](docs/status.md)

## Also in this tree

The app you run is this neighborhood. These modules stay beside it:

- `src/economy` — household wages, rent, and spending (`npm run test:economy`)
- `relationships/` — city-wide relationship graph (`npm test` in that directory)
- `character-mind/` — needs, schedules, and decisions (`npm test` in that directory)
- `src/building` — walls, floors, doors, windows, stairs, and furniture (`npm run test:building`)
- `build/` — desktop packaging for Apple Silicon and Windows ([build/README.md](build/README.md))
