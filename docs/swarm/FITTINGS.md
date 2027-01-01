# Hearth furniture trials

These fifteen models are original work in art/fittings. The reference screenshot guided the size and variety of details. No parts or textures were taken from it. Run from the repository root with Python 3, then sync and import as usual.

```sh
python3 -B art/fittings/build.py
python3 -B art/fittings/kitchen.py
python3 -B art/fittings/bath.py
python3 -B art/fittings/study.py
python3 -B art/fittings/phone.py
python3 -B art/fittings/rowan.py
python3 -B art/fittings/cold.py
python3 -B art/fittings/rooms.py
python3 -B art/fittings/appliances.py
python3 -B art/fittings/bathroom.py
python3 -B art/fittings/check.py --all
node scripts/home-inventory.mjs > docs/swarm/HOME-INVENTORY.md
bash game/tools/sync-models.sh
```

The Python sources supersede the original Blender exports for these fifteen paths only. The desks, the open bookshelf, the basin vanity, the linen column, the larder and the plain chair come from rooms.py, the kit's machines, the bin, the padded chairs, the study guitar and five held tools from appliances.py. The long counter and the stove of the Rowan kitchen come from rowan.py, the fridges of six houses from cold.py (their doors, and the right leaf of the cupboards, are nodes that open: DoorLow and DoorTop, hung on +X), the arched mirror from bathroom.py. Run this generator last if rebuilding the older library. The catalog double bed is separate from the single beds baked into cinder-lane.glb. The three Ash bookcases share a model. The bedroom instance is scaled to 70 percent.

## Work from the silhouette inward

1. Check the local axes and floor before making a part. Piece works in metres, Y up and Z toward the user. Pass sideways=True for a +X front like the washer and bookcase. It turns the geometry at export. Keep placement, footprint, price, use point and story data in the game unchanged.
2. Start with the plinth, case, reveals and top. Use the real material behind any recess. A dark backing 10–30 mm behind the face of a drawer reads at 6 m. A 6–12 mm bevel catches the window light on wood. Use 12–23 mm on appliance shells, 4–8 mm on pulls and 50–96 mm on cushions. Leave flat trims square when a bevel would be smaller than one pixel.
3. Piece.box makes rails, panels, drawer fronts and book blocks. Piece.turn revolves an ordered profile from rear to front and back through the bore. Use 48 divisions on a large porthole, 12–16 for taps and feet. Piece.tube follows a centre line for hoses and welts. Piece.grid carries normals, UVs and corner shade over a continuous fabric or pressed surface. Keep horizontal support surfaces solid and sample them from above.
4. Use broad warm and cool colour groups. Vary book widths, heights, spine bands, offsets and stacks with a fixed seed. Repeat the wood tone on a stepped cornice, with darker recesses under it. Preserve wood and textile words used by HouseholdView.TintProp. Give hard fittings their own material so the brass and paper keep their colours.
5. Use one primitive per material per moving part. Vertex paint gives the book spines and small fittings their colours. Wood and linen relief tiles are 128 square at 256 texels/m on box faces, grain parallel to the longest dimension. Roughness ranges from 0.11 on the washer window through 0.23–0.29 on metal and 0.48–0.52 on oak to 0.86–0.92 on cloth. A separate 128 square quilt print travels with the sleeper via DuvetView's UV mapping. Keep its whole surface within 250 mm of its top so Duvet.Of can lift it. The mattress top stays at 0.674 m.
6. HomeCopies takes over at 12 m, keyed by stem and finish. Build it under the unscaled source model before turning the holder into a placed piece. The far mesh keeps vertex paint, drops glass and does not sample normal maps, the grain tile or the quilt print. Shadow and far stand-ins are excluded from sleeper measurement. Check both the original lane and an adopted house.

## Shower animation contract

Coordinates below are local to the kit root, in metres. Ash places it at (13.55, floor, 11.85) turned by π, with the approach at (13.55, 10.9) in world XZ.

- The entrance faces +Z. Stand at (0, 0.073, 0), facing −Z. The drain cap is 73 mm above the floor. The tray falls from 91 to 65 mm, the anti-slip pads rise about 4 mm and the rim reaches 131 mm. Lift feet over the lip.
- The spray face is at (0, 2.010, −0.150), pointing down. The mixer is centred at (0, 0.947, −0.320). The shelf is on the right at (0.294, 1.177, −0.309).
- Find the child named ShowerDoor. Its origin is the left hinge at (−0.431, 0.140, 0.428). Closed yaw is zero. Rotate about local Y toward −π/2 for an outward swing into +Z. The grip centre is (0.344, 1.002, 0.444) in the closed kit frame. Leave 0.88 m clear in front during the swing. The door is rigged here. The washing action owns playback.

## Asset costs

Model | Previous triangles / materials | Trial triangles / materials | 128 square images
---|---:|---:|---:
Washer | 436 / 5 | 6,944 / 5 | 1
Shower | 364 / 4 | 6,730 / 6 | 0
Bookcase | 288 / 17 | 6,684 / 3 | 2
Double bed | 16,092 / 8 | 11,100 / 4 | 4

The seven embedded images use at most 598 KiB as RGBA8 including mipmaps before compression, counting identical images in different files separately. Four unique tiles take 342 KiB with mipmaps. These are texture estimates only. Runtime vertex buffers, collision and shadow copies are separate. The door has its own surfaces so it can swing.

## Kitchen and bathroom

The Ash fridge keeps the lane root and its interaction ID. LaneFurniture replaces the old mesh children. The graded appliances in home/ remain separate. The cabinet and inset sink share a frame, grain and toe kick. Each carries two 128 square images, adding at most 342 KiB between them before deduplication.

Model | Triangles | Materials
---|---:|---:
Dryer | 4,240 | 5
Fridge | 3,464 | 3
Range | 6,584 | 4
Counter | 4,852 | 4
Kitchen sink | 6,544 | 4
Compact kitchen sink | 4,760 | 4
Bathroom sink | 3,588 | 3
Toilet | 3,348 | 3
Tub | 4,052 | 3

Counts above include all indexed triangles. The compact sink has 4,268 non-degenerate triangles. Across all fifteen models, including the telephone, the 83,212 indexed triangles use 17 embedded images. These cost at most 1.42 MiB including mipmaps, or 427 KiB for the five distinct tiles.

The narrow kitchen/sink prop used in all seven furnished homes fits 0.78 × 0.52 m. Its countertop is 0.90 m above the floor, with a closed bowl at 0.745 m and a strainer at 0.752 m. Its two oak tiles add at most 171 KiB including mipmaps before deduplication.

Use bath.py for the tub after any legacy Blender export. Of 81 vertical probes inside the central 80% of the footprint, the old tub missed 28 and the old shower missed 49. Both now cover all 81. Inspect the inside corners and the join under the taps by eye too.

## Study and room props

The freestanding study/bookshelf is 0.98 × 1.82 × 0.37 m, with shelves at 0.509, 0.939 and 1.369 m. Its case uses walnut by default. The wood and paint finishes only change the case. The flat books have separate cover boards, spines and page blocks. Keep the top ten rows of the 128 × 128 cloth atlas free for the blank cloth and ruled paper samples. The other rows have eight 16-pixel-wide strips. Count 5,386 triangles, one mesh, three materials and 171 KiB of RGBA8 with mipmaps. The old file had 28,580 triangles, 627 mesh nodes and 21 materials.

The dining hutch also receives a walnut back with paired oak frames during the merge. The one-time static merge in art/fittings/join.py consumes the original room set at 36eec74f. The source for the rebuilt study case is separate. For a clean reproduction, start with the 72 input files in study, dining and decor from that revision, then run the merge with the current script. Check the [census](MODEL-COSTS.md) for per-file costs. A change to an original rig needs a fresh review of named pivots before the merge.

## Built-in trim

HouseholdView.Joinery creates the rails, reveals and catches in the existing sash frame and adds hardware to the swinging leaf. The fixed casing belongs to the head above it. Curtain panels share a single fabric mesh on each window. Their closed edges are 8 mm thick, increasing to 14 mm at the hem. The four rings per panel, brackets and turned finials share the original rod mesh. Keep both originals in the wall cutaway group. Stair treads retain the walking height and round down from that height into the nosing. These additions are generated on the existing scene nodes and have no separate GLB.

## Noon daylight check

Run a fresh game for each house so that a previous camera cannot warm the indirect lighting cache. With a Linux export, set HEARTH to its executable and OUT to the output directory.

```sh
set -e
for house in ash birch cedar maple willow moss orchard; do
  mkdir -p "$OUT/$house"
  "$HEARTH" --render-thread safe --resolution 1920x1080 --audio-driver Dummy --disable-vsync -- \
    --walls=cut --hud=off --picture=medium --bench="$OUT/$house/report.json" \
    --bench-shots="$OUT/$house" --bench-stops="$house-play" --bench-frames=42,4
done
```

The report records `wall_luma` and `wall_paint_luma` even without `--bench-shots`. It exits nonzero below 24 percent of the paint luminance, with a lower bound of 18 and a cap of 45 out of 255. These are Rec. 709 weights on the displayed RGB values. The old black Maple wall measured 8–15. The seven repaired first views measured 81–149. If a window or a tall piece moves, inspect the new frame and keep the sampling rectangle on bare plaster or wallpaper. Repeat on High when changing indirect lighting.

## Ash sitting room

The oak phone stand keeps its 320 mm square top and the handset pivot at (0, 0.86, 0). The dock supports the angled handset. Both use one distance copy. The stand and phone together cost 4,936 indexed triangles (4,856 non-degenerate), four materials and two shared 128 square oak tiles.

When the upholstered kit sofa is registered in HomeCopies, Ash replaces the old mesh children on the existing sofa root. The height scale of 390/445 restores the original cushion height. The two seat positions, rotation, interaction ID and floor placement stay with the original root.
