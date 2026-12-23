# Families: what shipped, how it works, known faults

The design (what happens, how long, what the player decides) is in `docs/families.md`. This page is for whoever
folds it into README, PORT-STATUS and status.md, or builds on it.

## Where things are

- `core/Sim/Family/`: `Grown` (the one adults-only gate for romance), `Lifespan` (the calendar and its setting), `Expect` (wanting,
  asking, pregnancy, adoption, birth), `Care` (babies and toddlers), `Upbringing` (school, homework, what home leaves behind),
  `Passing` (birthdays, death, grief, what is left), `Lodging` (moving out, newcomers), `Family`/`FamilyTree` (kin and
  the tree), `FamilySave`, `LittleView` (what the view is told of the smallest). State: `LifeState.Family`, `AgentLife.Youth`.
- `core/Sim/Look/YoungLook.cs`: the body and clothes of someone under eighteen, laid over any finished look in `LookApply`. The
  render key `years` carries their age; grown people do not have it, so their figures are unchanged.
- `src/People/Growth.cs`: the same mesh and rig with shorter limbs, a larger head and a straight trunk. `person.glb` is untouched.
- `src/Play/LittleOnes.cs`: babies in the cot (a wrapped bundle), two to four year olds as small figures. In arms a baby is
  `Held` "baby" (`HeldProps`, `Posing.Cradle`).
- `src/Hud/FamilyPanel.cs`, `FamilyCapture.cs`: the Family sheet (F) and the question card.
- Props: `npm run model:cot`, `npm run model:baby` (Sculta), then `game/tools/sync-models.sh` and an import.

## Trying it

- Studio: `--row=ages` (5 to 17 and grown), `--variants="years:7;years:12"`, `--held=baby`.
- HudPreview: `--family --open=family` (the sheet), `--family=ask` (a partner asks).
- Play script: `given couple A B`, `given child A B YEARS [name]`, `given hungry ID`; `scripts/family.txt` runs the whole path.
- `HEARTH_MEASURE=1` with `--filter FamilyTests` prints a long run.

## For other work

- Ask `Grown.Is`, `Grown.Allows` or `LifeStages.RomanceFits` for anything romantic; never compare ages again elsewhere.
- Under-fives are not in `world.Agents`; from five they are, with `Life.Youth` set. Jobs must skip anyone `!Grown.Is`.
- `Family.Relation(world, a, b)` gives "daughter", "aunt"...; `Family.Private` marks memories that are not gossip.

