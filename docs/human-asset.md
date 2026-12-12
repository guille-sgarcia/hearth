# The human asset (`public/models/human.bin`)

This note describes the earlier TypeScript figure path in `src/view/figure`. The Godot project does not morph `human.bin`, does not load `person.glb`, and does not edit it. Character sculpt stays paused.

Hearth's people are moving from the in-browser sculpt to the MakeHuman base
mesh, rig and targets. This file covers the baked asset and the runtime core
that reads it. The clothes, hair and face paint still use the old sculpted
body until the second stage of the move.

## Provenance and licence

- Source: the MakeHuman community data (`makehuman/data`): `3dobjs/base.obj`
  (basemesh hm08), `targets/**.target`, `rigs/default.mhskel` and
  `rigs/default_weights.mhw`.
- Licence: these assets were released as **CC0** in September 2020 by Data
  Collection AB, Joel Palmius and Jonas Hauquier. The original targets are
  (C) 2014 Manuel Bastioni and were transferred to them in 2016. The same note
  is in the JSON header of `human.bin` (`license`, `source`).
- Only CC0 data files are read. MakeHuman's Python, GLSL shaders and UI images
  are AGPL. Hearth ships none of them, and `scripts/bake-human.ts` was written
  for Hearth. It shares no code with MakeHuman.
- `human.bin` is committed because CI has no MakeHuman checkout. To rebuild it:

  ```
  MAKEHUMAN_DATA=/path/to/makehuman/data npm run bake:human
  ```

  The default path is `/home/user/makehumancommunity/makehuman/makehuman/data`.
  `ELBOW_UNBEND=0..1` controls how much of MakeHuman's elbow bend the rest
  pose removes. The default is 1, a straight arm.

## What the bake does

1. **Render mesh.** Only the body group is kept: welded vertices 0–13379 and quads 0–13377 (before the head subdivision, step 9).
   - Corners are split by (vertex, uv) into 14,517 render vertices.
   - Each quad is split along its shorter diagonal, giving 26,756 triangles.
   - The helper meshes (eyes, teeth, tongue, lashes, tights, skirt, hair) and the joint cubes are dropped from the output. They are used only to place joints and landmarks.
2. **Skin.**
   - The 163-bone default rig is merged into Hearth's 17 bones:
     - root and pelvis go to hips
     - spine05–03 go to spine
     - spine02–01, breasts, clavicles and shoulder01 go to chest
     - neck01–03 go to neck
     - head, jaw, eyes and every face bone go to head
     - upperarm go to arm, lowerarm to fore, and wrist, metacarpals and fingers to hand
     - upperleg go to leg, lowerleg to shin, and foot and toes to foot
   - Raw weights are normalised per vertex, summed per Hearth bone, cut to the top 4, and quantised to bytes that sum to 255. The worst loss on the body is 0.9%.
3. **Macros.**
   - Race is averaged at 1/3 each: `race-female` and `race-male` are the mean of the african/asian/caucasian `-young` targets.
   - Age is fixed at young adult (25).
   - Also baked:
     - all 16 non-empty `universal-{female,male}-young-{min,average,max}muscle-{...}weight` targets
     - all 18 `breast/female-young-*-{min,max}cup-averagefirmness` targets
4. **Detail targets.** The bake keeps the targets each Appearance slider needs (`SLIDER_TARGETS` in `human.ts`). Left and right targets are summed into one symmetric target. It also keeps the finer face targets the house face uses (`HOUSE_FACE`), among them the profile ones: `mouth-depth-{backward,forward}` (mouth-trans), `mouth-scale-depth`, `chin-prognathism`, `upperlip-ext`, `lowerlip-ext` and `cheek-trans`.
5. **Expression units.** These are race-averaged, with the helpers dropped:
   - `expr-jaw` (mouth-open)
   - `expr-smile` (mouth-corner-puller)
   - `expr-frown` (mouth-depression)
   - `expr-browUp` and `expr-browDown` (left and right eyebrow units summed)
   - `expr-pucker` (mouth-pursing)
   - `expr-protrude` (mouth-protusion)
   - `expr-blink` (both eye-closure units)
6. **Re-pose.** MakeHuman's rest pose has the upper arm 0.73 rad out and the elbow bent 0.75 rad forward. The bake moves it to Hearth's A-pose:
   - The upper arm goes to 0.56 rad out in the frontal plane.
   - The forearm is straightened, and the hand follows it.
   - The rotations are fixed per bone. They are found once, on the default human (gender 0.5).
   - They are applied with linear blend skinning using the merged weights. With fixed rotations, LBS is affine in the positions and the joints. Every target is re-posed as `repose(base + delta) - repose(base)`, so targets stay exactly additive in the new rest.
   - On the base mesh the upper arm ends at 0.52 rad. Per person it ranges from about 0.55 to 0.58 rad.
   - The hands are relaxed (`RELAXED`). Each finger is curled at its three joints (index 0.20/0.30/0.10 rad up to little finger 0.39/0.46/0.20) and drawn 85% of the way toward the middle finger's line. MakeHuman's thumb stands nearly square out of the palm; it is turned at its root onto a line in front of the index finger (`thumbAim`, in the hand's own frame), then bent at its outer joints, so its pad faces the index finger.
   - Three more hand shapes (`OPEN`, `FLAT`, `GRIP`) are baked the same way, one side at a time, and stored as expression targets `hand-{open,flat,grip}{L,R}`: how far each moves the hand from the relaxed rest on the default human. The runtime (`handMorph`, `figure.hands`) adds them on the CPU. `HAND_DEBUG=1` prints where the tips land. This uses MakeHuman's raw finger weights. The rotations are fixed, found on the default human, and each joint turns about its head as carried by the joint before it, so this step is affine too (`relaxFingers`).
   - The elbow is not fully straight for anyone. Nobody is built from the gender-0.5 shape the rotations are fitted on; every person is gender 0 or 1. Measured on the runtime morph across ten looks: feminine people keep an elbow bend of about 0.084 rad with the forearm turned slightly back; masculine people keep about 0.070 rad with it turned slightly forward. The header's `elbowUnbend: 1` and `armAngle: 0.56` are the targets of the fit, not these measured results. `test/human.test.ts` holds the bend under 0.09 rad. Fitting the rotations once per frame would remove the bend, but it needs the shared targets baked twice (about +0.6 MB raw). That was not done, because the bend does not show in renders.
7. **Joints and landmark points.**
   - Each point is the mean of its MakeHuman joint-vertex list, carried through the re-pose by its parent bone.
   - Each target stores a dense table of how far it moves every point.
   - The 33 points are:
     - the 17 bone heads
     - `headTop`
     - `eyeL/R` (eyeball centres)
     - `eyeFrontL/R` and `eyeTopL/R` (poles of the eye helper, so radius = |eyeTop - eye|)
     - `jaw`
     - `toeL/R`
     - `handTipL/R`
     - `teethUpper`, `teethUpperFront` and `teethLower` (helper teeth)
     - `mouth` (jaw tail)
8. **Landmark vertex lists.** These are welded indices, found from the uv islands and from targets:
   - `eyeLoopL/R`: the seam between the head island and the eye-socket island. It lies against the eyeball, behind the lids.
   - `eyeLidL/R`: the lid margin. This is the ring around that seam that reaches furthest forward. The blink closes it.
   - `lipLoop`: the seam with the mouth-interior island.
   - `mouthCorners`: the left and right ends of `lipLoop`.
   - `browL/R`: the vertices moved most by `eyebrows-trans-up`.
   - `earLobeL/R`: the vertices moved most by `{l,r}-ear-lobe-incr`.
   - `socketL/R` and `mouthInterior`: whole islands, for masks and for closing the body in an SDF bake.
   - Each loop is ordered by angle about its centre.
9. **Head subdivision.** The head, the eye sockets and the inside of the mouth (the four uv islands) are subdivided once by Catmull-Clark. Every new point is a fixed stencil over base vertices, so the same stencil carries the rest positions, every target delta and the dense skin weights (then cut to the top 4 again); targets stay exactly additive. Vertices on the edge of the region stay put and edge points there are midpoints; the neck faces next to the region are fanned from those midpoints, so there are no cracks or T-junctions. The loops (`eyeLoop`, `eyeLid`, `lipLoop`) take the midpoints of their edges, and the socket and mouth-interior lists take their new points. Welded vertices go from 13,380 to 25,704 (render 27,029, 51,404 triangles).
10. **Units.** Everything is converted from decimetres to metres. Feet are not grounded at bake time. The runtime puts each person's lowest vertex at y = 0.

## File layout (version 1, little-endian)

```
0   "HEARTHMH"            8-byte magic
8   u32 version (1)
12  u32 jsonLength
16  JSON header (utf-8), space-padded to a multiple of 4
..  binary chunks; header.chunks[name] = [byteOffset from the end of the padded JSON, byteLength]
```

The header holds:
- `bones`, `parents` (same as `BONE_NAMES` / `BONE_PARENT`)
- `joints` (point names)
- `regions`
- `targets` (`{name, group, offset, count, scale}`)
- `landmarks` (`name -> [offset, count]` into the landmark pool)
- the counts, `rest`, `source` and `license`

Chunks:

| chunk | type | size |
|---|---|---|
| positions | f32 | welded x 3 (re-posed rest, metres) |
| remap | u16 | render (render vertex -> welded vertex) |
| uvs | f32 | render x 2 (MakeHuman atlas) |
| region | u8 | render (index into `regions`: body, head, socketL/R, mouth, handL/R, footL/R) |
| index | u16 | triangles x 3 (render vertices) |
| skinIndex, skinWeight | u8 | welded x 4 (weights sum to 255) |
| jointBase | f32 | joints x 3 |
| targetIndex | u16 | all entries (welded vertex) |
| targetDelta | i16 | all entries x 3. The value is `delta * target.scale` metres |
| targetJoints | f32 | targets x joints x 3 |
| landmarks | u16 | landmark pool |

Size: about 5.1 MB raw and 2.7 MB gzip, holding 180 targets and 500k sparse entries. Besides the slider targets, finer face targets (nose tip, volume, hump, base; cupid's bow, lip heights, philtrum; lid heights, bags, fold, epicanthus; chin bones and jaw drop; head shapes; brow position; mouth position) are baked for the house face (`HOUSE_FACE`) and for slider variety.

## Runtime (`src/view/figure/human.ts`)

- `await loadHumanAsset()` runs once before any figure is built (`main.ts` and `studio.ts`). In the browser it fetches `models/human.bin`. Under Node (vitest) it reads `public/models/human.bin` from the working directory. After that, `humanAsset()` returns the cached asset synchronously.
- `lookWeights(look)` maps an Appearance to target weights:
  - **Gender:** feminine is 0 and masculine is 1 (`FRAME_GENDER`).
  - **Weight and muscle:** these use `macroValue`, where Hearth's default 0.4 maps to MakeHuman's 0.5, followed by MakeHuman's own min/average/max split and products.
  - **Chest:** the BreastSize macro on a feminine body, pectoral on a masculine one.
  - **Other sliders:** bipolar, with v = 2s - 1, scaled per slider.
  - **Paint only:** browWeight and the makeup keys.
  - **Height:** a uniform group scale, `tri(h, .92, 1, 1.08)`, as before.
- `morphHuman(look)` sums the targets into welded positions and joint points, grounds the soles, and computes smooth welded normals. It takes about 2 ms.
- `humanGeometry(m)` unwelds the result into a `BufferGeometry` with position, normal, uv, skinIndex and skinWeight. It also adds relative morphs for position and normal in `HUMAN_MOVES` order: jaw, smile, frown, browUp, browDown, pucker, blink.
- `humanBones(m)` builds Hearth's 17 bones as translation-only bones at the joints.
- `humanGeometry(m, gain)` scales the face moves by `gain`, the local scale of the house style.
- `src/view/figure/person.ts` and `headplan.ts` build on this for `buildFigure` (see `docs/architecture.md`): the house style, measured marks, the runtime body and head distance fields, cloth weights and head space.

Studio extras: `?pose=idle|walk|sit|...|rest`, `?phase=`, `?blink=1`, `?set=key:value,...`, `?vary=key:lo:hi` (three copies of one look across the row).
