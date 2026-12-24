# Light, sky, ground and materials of the lane

What draws the street's look since this round. New files are in `game/src/View/Look/`; the vertex maths is in `game/core/View/Creases.cs`.

## What it does

- **Hard edges back (`Creases`, `CrispMeshes`).** The lane file's boxes share each corner's normal between three faces, so flat walls, sills and slabs were lit as swollen shapes and read as metal, and gables went black. As the lane loads, each mesh is split wherever its faces turn more than 14 degrees (walls and roofs) or 46 degrees (the rest) apart. Leaves are left soft.
- **Colours as picked.** The file's plain colours were screen colours written down as linear light, so everything was pale. `LaneMaterials` reads them as picked (`SrgbToLinear` once, for materials without a texture).
- **Finishes (`Finish`, `FinishShader`).** Clapboard, upright boards, clay tile, slate, plaster, brick, pavement slabs, flagstones and mown grass are worked out in the shader from the point's place in the world. The finish rides on the vertices (`CUSTOM1.b`), so `LanePaint` still draws them all in one batch per structure. The 28 siding and roof textures are only read once, for their colour. Each line is drawn as the share of the pixel it covers, so nothing shimmers far away. The same shader with uniforms in place of vertex data (`LanePaint.Lone`) is on the lane's own nodes, for when a batch stands aside.
- **One glass (`WindowGlass`).** All panes share a material: dark and clear by day, sky at a slant, lit rooms at night in different warm shades, some curtained, some dark.
- **The land (`Land`).** One mesh and one material for the ground: the road (wheel runs, patches, cracks, gutters, worn dashes, puddles in rain), the green's flags and front paths, grass, then fields, hedges and wooded hills, and a beach and the sea past the street's end. The file's `ground` and `field` sheets stay for collision and footstep sounds only. It takes snow itself, so it needs no second pass.
- **Grass near the eye (`Tufts`).** One draw call of small tufts round the camera on High (15 m) and Medium (8 m), none on Low or from higher than 11 m.
- **The sky and the hour (`SkyLight`, `LaneSky`, `Atmosphere`).** One table keyed on the sun's height gives the sky's colours, the sun's colour and strength, clouds, haze and exposure; a weather greys it. The haze takes the horizon's own colour, so the hills and sea go into it. The drawn sun leans off the vertical so walls catch light at noon; its rising and setting are still the sim's.
- **The noise (`Grain`).** One 256-pixel, four-channel texture made in code; every shader above reads it.

## Looking at it

`scenes/LookPreview.tscn` is the lane with nobody on it:

```bash
godot --path . res://scenes/LookPreview.tscn -- --out=/abs/look [--views="NAME@HOUR,SKY,X,Z,Y,YAW,PITCH,DISTANCE;..."] \
  [--picture=low|medium|high] [--scale=0.7] [--frames=40] [--snow=0..1] [--year=0..1] [--in=X,Z] [--batches=off]
```

It prints each still's draw calls and triangles.
