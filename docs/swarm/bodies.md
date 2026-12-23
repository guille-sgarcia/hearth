# Bodies and clothes in motion: second round

## What it is

- **Holes and hems.** Skirts are held off the legs they were cut into, so no slits open over the thighs.
- **Sleepers go under the duvet** (`People/Duvet.cs`, `DuvetView.cs`). `Duvet` finds the surface that covers most of the bed's middle, puts it aside and measures the bed without it. It lays a 33 x 41 grid of the same outline over capsules of the whole body (`BodyShell.ForCover`), with a turned-back edge. `Covers` times it: drawn up shortly after they lie still, turned down as they get up. `DuvetView` hides the bed's own duvet meanwhile, or, where a bed is one mesh, shows a stand-in without that surface; it gives the made bed back when they leave. No GLB is edited. Under a cover the legs bend to fit the bed's length. The HUD's portrait does not see the cover.
- **No jolts.**
  - A crossfade turned about on the way (`Mixer`) carries on at the speed it had.
  - A foot held by IK (`Posing.PlaceFoot`) starts from the leg as posed and keeps the knee's own plane; near full stretch it gives way softly.
  - A foot coming down is brought to a stop over a few frames; one let go carries on as it went (`Puppet.Stand`).
  - A sudden stop settles like a spring (`Motion.Track`): from a run the body overshoots by a few centimetres.
  - The lean of sitting and rising runs on its own clock (`Animator.Begin`).
  - Arms are turned out of the body quickly and let back at leisure (`ArmRoom`).
  - `Placing`: people go down while they back onto a seat, and are up before they leave it.
- **Seated cloth.** Only points pinched between the sitter and the seat creep to rest (`ClothSolver`); the rest of the hem falls freely, so a fold no longer freezes in the air.
- **Life in tops** (`People/Dangles.cs`). A hoodie's two cords are strings of three links on the same solver. Slack in long sleeves gathers in slanting, uneven folds.

## Bone order

0-16 the body; 17-20 elbows and knees; then, for a hoodie, `cord0_0`..`cord1_2` (six bones, the left string from the top down, then the right; the first link of each is a child of the chest); then the skirt's grid; then the hair. `Outfit.BoneCount` knows the number before anything is cut.

## Tools

`dotnet run -c Release --project tools/motion -- COMMAND`:

- `pops --looks= --motions= --over=MM`: every frame where a joint's path kinks by more than that.
- `holes`: skin seen through gaps in a skirt, from eight sides. `meter`, `cost`, `sheet`, `feet` as before.
- `rest`: which cloth points still move. `offset`: the drawn cloth against its grid.
- `bed --beds=single,double,kit,ash --looks=`: a sleeper under the cover, drawn on the CPU.

Studio: `--bed=res://...glb` (sit, lie, get up; with `--cols`), `--packed` (meshes as in play), `--live=KEY:VALUE@TIME` (a creator drag during a film).

The "sit" script now moves the person as `Placing` does; it used to teleport them 0.35 m. Jolt figures for "sit" from before are from the old script.

## Known faults

- Under a cover, a tall sleeper in a short bed has high knees, which make a tent.
- A bed's posts or trim can pass through the cover's corners.
- Seated minis leave the upper thighs bare.
- A cardigan's fronts do not swing. Tried on the same strings: a corner went into the leggings and tore out of them in a run, so it was taken out.
- Dress, tee and shirt hems do not swing on their own.
- Long hair can sink into a cardigan's thickness.
- A dead stop from a run is still the roughest motion.
