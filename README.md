# Hearth

An original life simulation. One continuous neighborhood, not a stack of lots. People, buildings, furniture, and the street are authored in Blender and loaded by the game. The meshes in this slice are labeled placeholders.

## Run

```bash
npm install
npm test
npm run dev
```

Open http://127.0.0.1:5173. WASD or the arrow keys walk. Drag to look. The wheel zooms. E uses the nearest bed, fridge, desk, seat, or person. Save and Load keep a versioned snapshot in this browser.

Rebuild the meshes after editing `art/blender/build_assets.py`:

```bash
npm run assets
```

That runs Blender in the background and writes the `.blend` sources plus `public/models/*.glb`.

## Docs

- [Vision](docs/vision.md)
- [Architecture](docs/architecture.md)
- [Engine and stack](docs/engine.md)
- [Repo layout](docs/layout.md)
- [Roadmap](docs/roadmap.md)
- [Vertical slice](docs/vertical-slice.md)
- [Risks](docs/risks.md)
- [Status](docs/status.md)
