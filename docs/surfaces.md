# People's surfaces: skin, eyes, hair, cloth

Everything here is shader code and patterns drawn by code: no photographs, scans or bought textures. It lives in
`game/src/People/Surface/`; `Materials.cs` makes the materials, `FacePaint.cs` and `SkinPaint.cs` paint a person's own face and body.

## What is where

- **`SurfaceMaps`**: patterns shared by every person, drawn once on first use and kept on the card once: skin relief
  (pores, creases, blotches), the iris and the white's veins, hair strands, an old face's lines, five weaves. All have mipmaps, so
  a pattern finer than the screen fades to its mean instead of sparkling.
- **`SkinShader`**: painted colour, then blood and pigment variation, pores, lips' folds, age. Each colour of light wraps the form by its own
  reach (red furthest) and sees the relief blurred by its own amount; two glosses lie over it at skin's true strength (F0 0.028).
  Ears glow when lit from behind (`CUSTOM1.w`, painted by `SkinPaint`). It does not use Godot's screen-space scattering, so the
  renderer's scattering pass and its full-screen buffers are not made for people.
- **`EyeBall`**: an eye is one mesh and one material (it was five of each). The look is bent by the cornea and lands on an iris set
  behind it; the white is shaded by the lids, whose edges are fitted to this person's own eyelid loop.
  Nothing is tuned to an eye size: positions and sizes come from the measured marks. `Figure.Gaze` tells the shader where the ball has turned.
- **`HairShader`**: a pale glint off the strand, a coloured one through it, and a glow from behind, broken up strand by strand. Also the lashes, drawn as
  hairs on the strip `Parts.Lashes` makes.
- **`ClothShader`**: weave relief and colour by kind (plain, denim, knit, jersey, leather), fuzz that catches light at a skimming look, small rumples. Relief needs no tangents:
  slopes are given in the rest pose and bent onto the drawn normal through screen derivatives.
- **`FacePaint`**: `Base` is 256 px of soft colour (alpha: how oily): redder nose, cheeks and ears, cooler jaw, sallow round the eyes, laid out by the measured face.
  The sculpt carries the form, so no planes or shadows of the face are painted, only small dark places (nostril, lip corner, lid fold). `Fine` is a strip over the eyes
  and brows, two channels packed as BC5 (`Blocks`): brow hairs, and the lash line with the lower lashes. `Over` (makeup in its own colour) and `Art` (face paint) are made only when worn.

## Hair

- **`Hairline`** is one line round the head, the same in C# and in the shaders. The volume (`HairBuilder`) thins to nothing at it, the locks root behind it, and `SkinShader` shows roots through the scalp along it.
- A lock is a flat ribbon, two or three points across, with a ring only where it bends, turns or narrows by more than 0.8 mm. `HairShader` cuts its hairs out of it. Vertex colour: red is half its shade, green how far across it, blue how thinly
  its hairs are spread, alpha its shine. Hairs too fine for the pixels hold together as wisps, cut from the tuft channel; cutting them by each hair's own number after filtering was the speckle on long hair.
- Hanging hair is laid like strings over the shoulder, onto the chest or down the back (`HairLocks.Drape`), just off what is worn there; waves share their phase with their neighbours. Behind it the volume stops
  short of the locks' ends and of the neck's side, so neither its foot nor its front edge shows.
- Curls are flat ribbons wound round a path, eight steps a turn.
- Between short tufts the volume shows, so it is lit as they are (the head's round mass) and both shine along the same line at the sides: lit apart, a high sun drew a scalloped edge round the temple and ear.
  A bob's locks are cut straight (`Lock.Blunt`). Short tufts throw no shadow of their own (`NoShade`): the volume does.
- **`HairFar`** is hair from far off, worked out on the build's threads with no renderer. Volume and hats: points in a cube of space become one. Along the hairline the cubes stay small. A buzz's last two cuts are lifted 2 and 3 mm, or the scalp shows through. Locks and beards: fewer rings, then only a ribbon's sides,
  then a few hundred broad ones with points of their own. The third cut (6.6 mm) is what stands in at the first of `FigureCut.Tiers`, the last (19 mm) at the second. Lashes are not drawn from there on.
  `MeshData.LodSizes` says how far each cut's shape is off, for a shadow; `NoShade` (beards) that a piece needs none of its own.

## Worn on the face and head

- **`FaceSpots`** measures the face once (lips' edges, nose, chin, ears). **`Beard`** is a cover function shared with the skin's shader (stubble is only that) and, for longer styles, tufts of alpha-cut hair.
  Beards and piercings carry the body vertex each point follows (`MeshData.Follow`), so they take the face's moves as blend shapes; the lighter copies drop these.
- **`Jewellery`**: each ear has its own earring, upper ears, nose, brows and lip their own piercings. Earrings are rigid on the head: they do not swing.
- **`Hat`**: knit, cap and brim; the hair under one is pressed to the head. Random looks never deal a hat (only ever chosen).

## Age

The look's `aged` (0 to 1) brings lines, brown spots, less even skin and grey hairs; brows and beards grey with the hair.

## Studio flags

`--age=0,0.3,1` (each figure in turn), `--light=sun|shade|lamp`, `--tier=1|2` (a lighter copy at any distance), `--stages` (triangles per piece, times), `--spacing=` (metres between figures),
`--blinks=300` (steps the first figure five minutes and prints how often, how far and how long its eyes shut).

With no renderer: `tools/motion` has `hair` (triangles, megabytes, build time and far cuts of each style; `--with=facialHair:full,hat:cap`) and `heads` (a sheet of heads from all round).
In the lane's own light: `LookPreview --people="X,Y,Z,HEADING@KEY:VALUE,...;..."`.

## What a person costs

Measured in the studio (nearest copy). Triangles, volume and locks together: buzz 19k, crop 33k, side part 35k, tied 34k, bob 33k, long 62k, curls 73k, waves 76k.
From 9 m on a head of hair is 0.8k (buzz) to 3.4k (waves), a hat 0.6k more and a beard 0.9k; from 26 m on 0.4k to 1.3k, 0.3k and 0.45k.
Body 42k, a full set of clothes about 90k, a full beard 13k, a hat 8k to 14k. Meshes take about 25 MB a person with short hair and 40 MB with long hair, of which the face's and body's
blend shapes are 8 to 10 MB. The face's own textures are 853 KB (about 150 KB more with face paint); the patterns all share are 3.6 MB once.

## Known faults

- A buzz still ends a little hard before the ear. A few tufts of dark short hair show singly over the ear's top.
- Curls lose their coils at the far cuts and read as tufts.
- An old man's grey brows run together into a smudge; tufts of a pale beard show singly over dark skin.
- Lock normals are authored outward and the engine's turning-over on back faces is undone in the shader: keep that line, or locks go black in the sun.
