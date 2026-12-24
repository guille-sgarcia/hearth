# Bodies and clothes in motion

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

## Third round

- **Braking.** Someone stopping dead from a run takes braking steps (`Motion`, in `Person.cs`); a walker is where the sim has them.
- **Laps.** `ClothSolver.Loosen` gives a skirt's front some slack over a lap (`give` in `SkirtCloth`: mini 0.6, skirt and dress 0.25), so it bridges the thighs. The body under a mini is cut away nearly to its hem.
- **Turning on the spot.** The sim turns people in one step. The heading's aim comes round at no more than 14 rad/s (`Puppet.TurnRate`) and the spring follows that; set straight at the new heading, it started at full force and the hands jumped 31-34 mm in a frame (now 11).
- **Short beds.** With less leg room than 0.96 of a leg, a sleeper lies on one side (`Posing.LieOnSide`), turned to the bed's middle (`BedShape.Toward`). All of it is measured from the body.
- **In and out of bed.** `Puppet.SitUpOn` moves the hips between the bed's foot and the pillow. `Posing.LegsUp` (0..1) blends the legs from lying on the mattress to hanging over its foot; past the foot they stand. `Puppet.OverTheBed` keeps the ankles above the mattress.
- **The cover** falls at no more than 3 m/s, rises at 4 m/s and its edge is held clear of the body while drawn.
- **Hair lies on the clothes.** The groom and `BodyShell.ForHair` add the worn garment's thickness (`Outfit.Worn`).
- **The portrait** is aimed at the end of the frame, from the pose.

## Bone order

0-16 the body; 17-20 elbows and knees; then, for a hoodie, `cord0_0`..`cord1_2` (six bones, the left string from the top down, then the right; the first link of each is a child of the chest); then the skirt's grid; then the hair. `Outfit.BoneCount` knows the number before anything is cut.

## Tools

`dotnet run -c Release --project tools/motion -- COMMAND`:

- `pops --looks= --motions= --over=MM`: every frame where a joint's path kinks by more than that.
- `holes`: skin seen through gaps in a skirt, from eight sides. With `--closed`, only skin that cloth closes in all round; without it, a knee under the front hem counts too where the sides hang lower.
- `pops` measures joints in the world; `meter`'s pop column measures them against the hips, so a turn hardly shows there. Never compare one with the other.
- `meter`, `cost`, `sheet`, `feet` as before.
- `rest`: which cloth points still move. `offset`: the drawn cloth against its grid.
- `bed --beds=single,double,kit,ash --looks=`: a sleeper under the cover, drawn on the CPU.

- `bared`: thigh showing past the hem, seated. `sunk`: hair inside the clothes. `bed` also takes `--steps --bones --bare --stripped`.

Studio: `--bed=res://...glb` (sit, lie, get up; with `--cols`), `--packed` (meshes as in play), `--live=KEY:VALUE@TIME` (a creator drag during a film).

The "sit" script now moves the person as `Placing` does; it used to teleport them 0.35 m. Jolt figures for "sit" from before are from the old script.

## Known faults

- A top's hem sinks into a V in the lap over lifted thighs, and a skirt's waist shows two small bumps. Weights drawn off the thighs were tried for both: the layer underneath came through three to ten times as much.
- As someone sits down in a mini, a patch of thigh (up to about 6 cm2) comes through its front for a few frames.
- A dead stop from a run still jolts by about 61 mm, as much as the run itself.
- A bed's posts or trim can pass through the cover's corners; a hand can come through it for a moment as someone sits up.
- A seated mini's sides stand off the thighs, and it bunches when sat up in bed.
- A cardigan's fronts do not swing. Tried on the same strings: a corner went into the leggings and tore out of them in a run, so they stay sewn.
- Dress, tee and shirt hems do not swing on their own.
- About a fifth to a quarter of long hair on the chest and back is still inside the clothes, mostly behind the shoulders.
