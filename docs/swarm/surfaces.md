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
- **`FacePaint`**: `Base` is 256 px of soft tone (alpha: how oily); `Fine` is a 1024 x 384 strip over the eyes and brows, two channels packed as BC5 (`Blocks`): brow
  hairs, and the lash line with the lower lashes; `Over` (makeup in its own colour) is made only when worn. `FacePaint.Form` is how much painted light and
  shade is kept now the sculpt carries the form: take it down further as the sculpt gets finer.

## Age

`Person.Age` runs from 0 to 1 and is not part of the look or the save: `PeopleView` sets it from the sim's life stage (elder 1, adult 0.3, else 0). It brings lines, brown spots, less even skin and grey hairs.

## Studio flags

`--age=0,0.3,1` (each figure in turn) and `--light=sun|shade|lamp`.

