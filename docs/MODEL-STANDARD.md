# Hearth model standard

A player at 6 m should know what the object does, what it is made of and how to use it. At arm’s length the construction should make sense. At night a handle or seat should still be easy to find. Past 12 m keep the silhouette and colour groups in a cheaper copy.

## Start a piece

Use Python 3.10+, the project's .NET SDK and Godot .NET on a machine with a display. Set GODOT to the engine executable. From the repository root run

```sh
python3 -B art/fittings/new.py field-case furniture --out field-case.png
python3 -B art/fittings/check.py --all --runtime
bash game/tools/sync-models.sh
python3 -B art/fittings/sheet.py src/building/assets/washer.glb washer.png
```

The first command creates an editable example in art/fittings, its GLB and a .model.json beside the GLB. Replace the case with an original design and rebuild from source. Use kit.py for the common bevels, profiles, relief tiles and hardware. Other tools can export a self-contained GLB with named nodes, applied rotation and scale, metres, Y up, +Z front, pivot on the floor or grip, and indexed or unindexed triangles. Record the source, class, contact coordinates in local metres, front and far drawing in the sidecar. Keep all sources and licences. No copied designs, protected assets or real brands.

## Review in this order

1. **Play.** Block out the profile, base, openings and negative spaces. Give plain pieces simple joinery, good pieces shaped panels and better fittings, fine pieces distinct proportions and construction. Changing only the colour will not do.
2. **Near.** Check the back, underside and contact with the ground. Close basins and trays. Add feet, hinges, reveals, catches and seals where construction requires them. Use 6–12 mm wood bevels, 12–23 mm rolled enamel, 4–8 mm pulls. Shade recesses softly and keep broad colour groups. Give cloth weight, wood directional grain and metal its own roughness. Vary spacing and wear with a fixed seed. Reject bare cylinders, flat boxes and single-colour surfaces.
3. **Night.** Check the controls against the body and the silhouette against the room. Try the piece in the actual game. Test the door swing, use point, seat, hand grip or wearable attachment, swatches and saved placement. Keep stair treads and walk clearances exact.
4. **Far.** Compare with play. Reject a white copy, a missing roof or a floating accessory. Register the stem in HomeCopies.Has and declare HomeCopies in the sidecar. A new distance system needs its own runtime audit before adoption. Match the four HUD-free views on every revision. For buildings, vehicles and large street pieces also inspect a doorway or moving joint up close.

Buildings may declare `far: levels` and `maxFarShare` up to 0.5. Each imported group must have mesh levels and retain its paint at distance.
Count every surface against the triangle share, including unsimplified trim. Hide Rooms and its fittings from outside.

## Near budgets

Class | Triangles | Materials | Softened corners
---|---:|---:|---:
accessory (including worn items) | 120–3,000 | 3 | 2.5%
held (including tools) | 300–4,500 | 4 | 2.5%
garden | 240–6,500 | 5 | 1.5%
street | 500–9,000 | 5 | 2.5%
furniture and appliances | 3,000–12,000 | 6 | 2.5%
vehicle | 4,000–24,000 | 8 | 2%
building | 3,000–60,000 | 12 | 1%

Use shared tiles at roughly 256 texels/m. Reserve geometry for edges visible in play. Use vertex paint for small variations and a diffuse tile for patterns that move. Keep repeated pieces instanced. Compare frame time, GPU time, draws, triangles and memory on matched cameras before merging.

The game does not show the corner colours of the first coloured surface of a mesh: Godot's importer drops them, and the surface shows its base colour alone, which is white unless you set one. Put a surface of one tone first, with that tone as its base colour or in its tile, and finish with `Piece.first(material)` from kit.py. The check fails a model that would lose colours. The older models that do are named in art/fittings/colours-lost.json. Take a path off when you mend it. Never add one.

Every material says what a swatch does with it: `wood`, `cloth`, `body` (painted where a piece has neither) or `none`. Iron, brass, rubber, glass, stone, paper and leaves are `none`. The usual materials are listed in `art/fittings/paint.py`; say it for a new one with `Piece.part(material, word)`. In the game a swatch takes the place of the painted colour and only the shading of it stays (`SwatchPaint.cs`), so paint a part in any tone you like. Write the words of a new piece into `art/fittings/paint-words.json` too: the audit compares every piece with that list, and refuses a word that would paint iron, brass, glass or rubber. (It prints the line to add.)

The audit paints every piece the player can colour in every swatch there is, since the sampler carries any swatch to any piece, and the pieces the houses came with through the town's own drawing of them. The main part has to come out within 24 levels of the swatch, nothing marked `none` may move, at least a tenth of the piece has to change, the copy drawn from afar has to match, and a house's piece has to be as it was once the swatch is taken off. A piece on which everything is `none` keeps its own colours, and its card may offer no swatches.

Join fixed surfaces by material. Each mesh placement counts, even when nodes share a mesh. The limit is one placement per used material plus one per moving part. For a scripted pivot, add its unique node name to the `moving_parts` array in the sidecar. Animation targets count automatically. Keep working hinges, wheels, lids and hand attachments separate. The [legacy census](swarm/MODEL-COSTS.md) records the earlier exceptions.

GitHub checks every push. The runtime check compares the combined copy with the authored surface groups in Godot. It compares four unlit projections in 12-pixel regions, measures bounds, point coverage and mean colour and verifies that the near meshes share one visibility parent. Hidden, shifted and white bookcase copies must all fail. Models without a separate copy keep their original surfaces at distance. The validator counts non-degenerate faces, estimates bevel coverage from the angle between neighbouring geometric faces, probes occupied columns from both directions, checks declared contacts against bounds and detects unused resources. A sharp cube with a 25 × 25 grid per face and alternating 1.4 mm bumps can pass the bevel estimate. Check the silhouette and outer edges by eye. The validator cannot judge the design or exercise an animation. Keep the [fitting examples](swarm/FITTINGS.md) and [home inventory](swarm/HOME-INVENTORY.md) handy. Remove a rebuilt path from art/fittings/legacy.json. Never add a path to that list.

If your branch predates this guide, merge the standard, add a .model.json and source for each new GLB, fix every reported issue and keep legacy.json limited to its existing entries.

## Four examples in Ash House

Before on the left, after on the right. Compare each pair at play distance first (top), then inspect the closer view below it.

![Washer with a layered door, controls and laundry](swarm/model-standard/washer.jpg)
![Bookcase with grouped spines, uneven stacks, a picture and drawers](swarm/model-standard/books.jpg)
![Double bed with a folded quilt and inset headboard](swarm/model-standard/double.jpg)
![Shower with a solid tray, drain and privacy band](swarm/model-standard/shower.jpg)
